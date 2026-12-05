namespace MarkdownNotes.Api.Dtos.Notes;

public sealed class NoteQueryParameters
{
    public const int DefaultPage = 1;
    public const int DefaultPageSize = 20;
    public const int MaxPageSize = 100;

    public string? Q { get; set; }

    public string? SortBy { get; set; } = "updatedAt";

    public string? SortDir { get; set; } = "desc";

    public int Page { get; set; } = DefaultPage;

    public int PageSize { get; set; } = DefaultPageSize;

    public int NormalizedPage => Page < 1 ? DefaultPage : Page;

    public int NormalizedPageSize => PageSize < 1
        ? DefaultPageSize
        : Math.Min(PageSize, MaxPageSize);
}
