using System.IdentityModel.Tokens.Jwt;
using System.Security.Claims;
using System.Text;
using MarkdownNotes.Api.Configuration;
using MarkdownNotes.Api.Entities;
using MarkdownNotes.Api.Services;
using Microsoft.Extensions.Options;
using Microsoft.IdentityModel.Tokens;

namespace MarkdownNotes.Tests.Unit;

public sealed class TokenServiceTests
{
    private static readonly DateTimeOffset FixedUtcNow = new(2026, 12, 1, 12, 0, 0, TimeSpan.Zero);

    private readonly JwtOptions _jwtOptions = new()
    {
        Issuer = "MarkdownNotes.TestIssuer",
        Audience = "MarkdownNotes.TestAudience",
        SigningKey = "super-secret-test-signing-key-at-least-32-chars!",
        AccessTokenMinutes = 15,
        RefreshTokenDays = 7
    };

    private TokenService CreateService() =>
        new(Options.Create(_jwtOptions), new FixedTimeProvider(FixedUtcNow));

    [Fact]
    public void CreateAccessToken_ReturnsValidSignedJwtWithExpectedClaimsAndExpiry()
    {
        var service = CreateService();
        var user = new ApplicationUser
        {
            Id = "user-123",
            Email = "alice@example.com",
            UserName = "alice@example.com",
            DisplayName = "Alice"
        };

        var result = service.CreateAccessToken(user);

        Assert.Equal(FixedUtcNow.AddMinutes(15), result.ExpiresAtUtc);

        var handler = new JwtSecurityTokenHandler();
        var validationParameters = new TokenValidationParameters
        {
            ValidateIssuer = true,
            ValidIssuer = _jwtOptions.Issuer,
            ValidateAudience = true,
            ValidAudience = _jwtOptions.Audience,
            ValidateLifetime = false, // Fixed clock in unit test
            ValidateIssuerSigningKey = true,
            IssuerSigningKey = new SymmetricSecurityKey(Encoding.UTF8.GetBytes(_jwtOptions.SigningKey))
        };

        var principal = handler.ValidateToken(result.Token, validationParameters, out var validatedToken);
        var jwt = Assert.IsType<JwtSecurityToken>(validatedToken);

        Assert.Equal(SecurityAlgorithms.HmacSha256, jwt.Header.Alg);
        Assert.Equal("user-123", principal.FindFirstValue(ClaimTypes.NameIdentifier));
        Assert.Equal("alice@example.com", principal.FindFirstValue(ClaimTypes.Email));
        Assert.Equal("Alice", principal.FindFirstValue("display_name"));
        Assert.Equal(FixedUtcNow.AddMinutes(15).UtcDateTime, jwt.ValidTo);
    }

    [Fact]
    public void GenerateRefreshToken_ProducesUniqueTokensAndDeterministicSha256Hash()
    {
        var service = CreateService();

        var token1 = service.GenerateRefreshToken();
        var token2 = service.GenerateRefreshToken();

        Assert.NotEqual(token1.RawToken, token2.RawToken);
        Assert.NotEqual(token1.TokenHash, token2.TokenHash);
        Assert.NotEqual(token1.RawToken, token1.TokenHash);
        Assert.Equal(64, token1.TokenHash.Length); // SHA-256 hex
        Assert.Equal(token1.TokenHash, service.HashToken(token1.RawToken));
        Assert.Equal(FixedUtcNow.AddDays(7), token1.ExpiresAtUtc);
    }

    private sealed class FixedTimeProvider(DateTimeOffset utcNow) : TimeProvider
    {
        public override DateTimeOffset GetUtcNow() => utcNow;
    }
}
