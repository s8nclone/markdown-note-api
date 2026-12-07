using MarkdownNotes.Api.Dtos.Common;
using MarkdownNotes.Api.Dtos.Notes;

namespace MarkdownNotes.Api.Services;

public interface INoteService
{
    Task<NoteResponse> CreateAsync(string userId, CreateNoteRequest request, CancellationToken cancellationToken = default);

    Task<PagedResponse<NoteSummaryResponse>> ListAsync(string userId, NoteQueryParameters query, CancellationToken cancellationToken = default);

    Task<NoteResponse?> GetByIdAsync(string userId, Guid id, CancellationToken cancellationToken = default);

    Task<NoteResponse?> UpdateAsync(string userId, Guid id, UpdateNoteRequest request, CancellationToken cancellationToken = default);

    Task<bool> DeleteAsync(string userId, Guid id, CancellationToken cancellationToken = default);

    PreviewMarkdownResponse RenderPreview(string rawMarkdown);

    Task<NoteExportResult?> ExportAsync(
        string userId,
        Guid id,
        NoteExportFormat format,
        CancellationToken cancellationToken = default);
}
