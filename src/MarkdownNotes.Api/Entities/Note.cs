namespace MarkdownNotes.Api.Entities;

public class Note
{
    public Guid Id { get; set; }

    public string UserId { get; set; } = string.Empty;

    public ApplicationUser User { get; set; } = null!;

    public string Title { get; set; } = string.Empty;

    public string RawMarkdown { get; set; } = string.Empty;

    public string RenderedHtml { get; set; } = string.Empty;

    public DateTimeOffset CreatedAtUtc { get; set; }

    public DateTimeOffset UpdatedAtUtc { get; set; }
}
