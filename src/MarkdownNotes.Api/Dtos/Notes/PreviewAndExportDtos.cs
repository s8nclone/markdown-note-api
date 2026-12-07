using System.ComponentModel.DataAnnotations;

namespace MarkdownNotes.Api.Dtos.Notes;

public sealed class PreviewMarkdownRequest
{
    [Required]
    [MaxLength(262_144)] // 256 KB character cap
    public string RawMarkdown { get; set; } = string.Empty;
}

public sealed record PreviewMarkdownResponse(string RenderedHtml);

public enum NoteExportFormat
{
    Markdown,
    Html
}

public sealed record NoteExportResult(
    byte[] Content,
    string ContentType,
    string FileName);
