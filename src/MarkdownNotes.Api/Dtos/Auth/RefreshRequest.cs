using System.ComponentModel.DataAnnotations;

namespace MarkdownNotes.Api.Dtos.Auth;

public sealed class RefreshRequest
{
    [Required]
    public string RefreshToken { get; set; } = string.Empty;
}
