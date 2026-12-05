namespace MarkdownNotes.Api.Dtos.Notes;

public sealed record NoteResponse(
    Guid Id,
    string Title,
    string RawMarkdown,
    string RenderedHtml,
    DateTimeOffset CreatedAtUtc,
    DateTimeOffset UpdatedAtUtc);

public sealed record NoteSummaryResponse(
    Guid Id,
    string Title,
    DateTimeOffset CreatedAtUtc,
    DateTimeOffset UpdatedAtUtc);
