using Microsoft.AspNetCore.Identity;

namespace MarkdownNotes.Api.Entities;

public class ApplicationUser : IdentityUser
{
    public string? DisplayName { get; set; }

    public ICollection<Note> Notes { get; set; } = new List<Note>();

    public ICollection<RefreshToken> RefreshTokens { get; set; } = new List<RefreshToken>();
}
