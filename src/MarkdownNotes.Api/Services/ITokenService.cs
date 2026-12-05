using MarkdownNotes.Api.Entities;

namespace MarkdownNotes.Api.Services;

public sealed record AccessTokenResult(string Token, DateTimeOffset ExpiresAtUtc);

public sealed record GeneratedRefreshToken(string RawToken, string TokenHash, DateTimeOffset ExpiresAtUtc);

public interface ITokenService
{
    AccessTokenResult CreateAccessToken(ApplicationUser user);

    GeneratedRefreshToken GenerateRefreshToken();

    string HashToken(string rawToken);
}
