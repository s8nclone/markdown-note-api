using System.ComponentModel.DataAnnotations;

namespace MarkdownNotes.Api.Dtos.Notes;

public sealed class UpdateNoteRequest
{
    [Required]
    [MaxLength(200)]
    public string Title { get; set; } = string.Empty;

    [Required]
    [MaxLength(262_144)] // 256 KB character cap
    public string RawMarkdown { get; set; } = string.Empty;
}
