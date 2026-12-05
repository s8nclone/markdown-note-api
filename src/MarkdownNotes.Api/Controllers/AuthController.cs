using System.IdentityModel.Tokens.Jwt;
using System.Security.Claims;
using MarkdownNotes.Api.Data;
using MarkdownNotes.Api.Dtos.Auth;
using MarkdownNotes.Api.Entities;
using MarkdownNotes.Api.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace MarkdownNotes.Api.Controllers;

[ApiController]
[Route("api/auth")]
[Produces("application/json")]
public sealed class AuthController(
    UserManager<ApplicationUser> userManager,
    SignInManager<ApplicationUser> signInManager,
    MarkdownNotesDbContext dbContext,
    ITokenService tokenService,
    TimeProvider timeProvider) : ControllerBase
{
    [HttpPost("register")]
    [AllowAnonymous]
    [ProducesResponseType(typeof(RegisterResponse), StatusCodes.Status201Created)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status400BadRequest)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status409Conflict)]
    public async Task<ActionResult<RegisterResponse>> Register(
        [FromBody] RegisterRequest request,
        CancellationToken cancellationToken)
    {
        var email = request.Email.Trim();

        var existingUser = await userManager.FindByEmailAsync(email);
        if (existingUser is not null)
        {
            return Problem(
                statusCode: StatusCodes.Status409Conflict,
                title: "Email already registered",
                detail: "An account with this email address already exists.");
        }

        var user = new ApplicationUser
        {
            UserName = email,
            Email = email,
            DisplayName = string.IsNullOrWhiteSpace(request.DisplayName)
                ? null
                : request.DisplayName.Trim()
        };

        var createResult = await userManager.CreateAsync(user, request.Password);
        if (!createResult.Succeeded)
        {
            if (createResult.Errors.Any(e => e.Code is "DuplicateEmail" or "DuplicateUserName"))
            {
                return Problem(
                    statusCode: StatusCodes.Status409Conflict,
                    title: "Email already registered",
                    detail: "An account with this email address already exists.");
            }

            foreach (var error in createResult.Errors)
            {
                ModelState.AddModelError(error.Code, error.Description);
            }

            return ValidationProblem(ModelState);
        }

        var tokens = await IssueTokenPairAsync(user, cancellationToken);
        var profile = new UserProfileResponse(user.Id, user.Email!, user.DisplayName);
        var response = new RegisterResponse(
            profile,
            tokens.AccessToken,
            tokens.AccessTokenExpiresAtUtc,
            tokens.RefreshToken,
            tokens.RefreshTokenExpiresAtUtc);

        return CreatedAtAction(nameof(Me), response);
    }

    [HttpPost("login")]
    [AllowAnonymous]
    [ProducesResponseType(typeof(AuthTokenResponse), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status401Unauthorized)]
    public async Task<ActionResult<AuthTokenResponse>> Login(
        [FromBody] LoginRequest request,
        CancellationToken cancellationToken)
    {
        var email = request.Email.Trim();
        var user = await userManager.FindByEmailAsync(email);
        if (user is null)
        {
            return UnauthorizedProblem("Invalid email or password.");
        }

        var signInResult = await signInManager.CheckPasswordSignInAsync(
            user,
            request.Password,
            lockoutOnFailure: true);

        if (!signInResult.Succeeded)
        {
            return UnauthorizedProblem("Invalid email or password.");
        }

        var tokens = await IssueTokenPairAsync(user, cancellationToken);
        return Ok(tokens);
    }

    [HttpPost("refresh")]
    [AllowAnonymous]
    [ProducesResponseType(typeof(AuthTokenResponse), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status401Unauthorized)]
    public async Task<ActionResult<AuthTokenResponse>> Refresh(
        [FromBody] RefreshRequest request,
        CancellationToken cancellationToken)
    {
        var incomingHash = tokenService.HashToken(request.RefreshToken);
        var now = timeProvider.GetUtcNow();

        await using var transaction = await dbContext.Database.BeginTransactionAsync(cancellationToken);

        var storedToken = await dbContext.RefreshTokens
            .Include(rt => rt.User)
            .FirstOrDefaultAsync(rt => rt.TokenHash == incomingHash, cancellationToken);

        if (storedToken is null)
        {
            return UnauthorizedProblem("Invalid refresh token.");
        }

        if (storedToken.IsRevoked)
        {
            // Reuse detection: revoke all active refresh tokens for this user
            var activeTokens = await dbContext.RefreshTokens
                .Where(rt => rt.UserId == storedToken.UserId && rt.RevokedAtUtc == null)
                .ToListAsync(cancellationToken);

            foreach (var activeToken in activeTokens)
            {
                activeToken.RevokedAtUtc = now;
            }

            await dbContext.SaveChangesAsync(cancellationToken);
            await transaction.CommitAsync(cancellationToken);

            return UnauthorizedProblem("Refresh token has been revoked.");
        }

        if (storedToken.IsExpired(now))
        {
            return UnauthorizedProblem("Refresh token has expired.");
        }

        var newAccess = tokenService.CreateAccessToken(storedToken.User);
        var newRefresh = tokenService.GenerateRefreshToken();

        storedToken.RevokedAtUtc = now;
        storedToken.ReplacedByTokenHash = newRefresh.TokenHash;

        dbContext.RefreshTokens.Add(new RefreshToken
        {
            Id = Guid.NewGuid(),
            UserId = storedToken.UserId,
            TokenHash = newRefresh.TokenHash,
            CreatedAtUtc = now,
            ExpiresAtUtc = newRefresh.ExpiresAtUtc
        });

        await dbContext.SaveChangesAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);

        return Ok(new AuthTokenResponse(
            newAccess.Token,
            newAccess.ExpiresAtUtc,
            newRefresh.RawToken,
            newRefresh.ExpiresAtUtc));
    }

    [HttpPost("logout")]
    [Authorize]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status401Unauthorized)]
    public async Task<IActionResult> Logout(
        [FromBody] LogoutRequest? request,
        CancellationToken cancellationToken)
    {
        var userId = GetCurrentUserId();
        if (userId is null)
        {
            return UnauthorizedProblem("User identity claim is missing.");
        }

        var now = timeProvider.GetUtcNow();

        if (request is null || request.RevokeAll || string.IsNullOrWhiteSpace(request.RefreshToken))
        {
            var activeTokens = await dbContext.RefreshTokens
                .Where(rt => rt.UserId == userId && rt.RevokedAtUtc == null)
                .ToListAsync(cancellationToken);

            foreach (var token in activeTokens)
            {
                token.RevokedAtUtc = now;
            }

            await dbContext.SaveChangesAsync(cancellationToken);
            return NoContent();
        }

        var tokenHash = tokenService.HashToken(request.RefreshToken);
        var targetToken = await dbContext.RefreshTokens
            .FirstOrDefaultAsync(
                rt => rt.TokenHash == tokenHash && rt.UserId == userId && rt.RevokedAtUtc == null,
                cancellationToken);

        if (targetToken is not null)
        {
            targetToken.RevokedAtUtc = now;
            await dbContext.SaveChangesAsync(cancellationToken);
        }

        return NoContent();
    }

    [HttpGet("me")]
    [Authorize]
    [ProducesResponseType(typeof(UserProfileResponse), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status401Unauthorized)]
    public async Task<ActionResult<UserProfileResponse>> Me()
    {
        var userId = GetCurrentUserId();
        if (userId is null)
        {
            return UnauthorizedProblem("User identity claim is missing.");
        }

        var user = await userManager.FindByIdAsync(userId);
        if (user is null)
        {
            return UnauthorizedProblem("User account not found.");
        }

        return Ok(new UserProfileResponse(user.Id, user.Email!, user.DisplayName));
    }

    private async Task<AuthTokenResponse> IssueTokenPairAsync(
        ApplicationUser user,
        CancellationToken cancellationToken)
    {
        var now = timeProvider.GetUtcNow();
        var accessToken = tokenService.CreateAccessToken(user);
        var refreshToken = tokenService.GenerateRefreshToken();

        dbContext.RefreshTokens.Add(new RefreshToken
        {
            Id = Guid.NewGuid(),
            UserId = user.Id,
            TokenHash = refreshToken.TokenHash,
            CreatedAtUtc = now,
            ExpiresAtUtc = refreshToken.ExpiresAtUtc
        });

        await dbContext.SaveChangesAsync(cancellationToken);

        return new AuthTokenResponse(
            accessToken.Token,
            accessToken.ExpiresAtUtc,
            refreshToken.RawToken,
            refreshToken.ExpiresAtUtc);
    }

    private string? GetCurrentUserId() =>
        User.FindFirstValue(ClaimTypes.NameIdentifier)
        ?? User.FindFirstValue(JwtRegisteredClaimNames.Sub);

    private ObjectResult UnauthorizedProblem(string detail) =>
        Problem(
            statusCode: StatusCodes.Status401Unauthorized,
            title: "Unauthorized",
            detail: detail);
}
