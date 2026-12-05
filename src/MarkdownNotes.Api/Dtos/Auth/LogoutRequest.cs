namespace MarkdownNotes.Api.Dtos.Auth;

public sealed class LogoutRequest
{
    public string? RefreshToken { get; set; }

    public bool RevokeAll { get; set; }
}
