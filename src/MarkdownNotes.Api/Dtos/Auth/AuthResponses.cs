namespace MarkdownNotes.Api.Dtos.Auth;

public sealed record UserProfileResponse(
    string Id,
    string Email,
    string? DisplayName);

public sealed record AuthTokenResponse(
    string AccessToken,
    DateTimeOffset AccessTokenExpiresAtUtc,
    string RefreshToken,
    DateTimeOffset RefreshTokenExpiresAtUtc);

public sealed record RegisterResponse(
    UserProfileResponse User,
    string AccessToken,
    DateTimeOffset AccessTokenExpiresAtUtc,
    string RefreshToken,
    DateTimeOffset RefreshTokenExpiresAtUtc);
