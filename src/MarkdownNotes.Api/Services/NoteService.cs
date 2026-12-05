using MarkdownNotes.Api.Data;
using MarkdownNotes.Api.Dtos.Common;
using MarkdownNotes.Api.Dtos.Notes;
using MarkdownNotes.Api.Entities;
using Microsoft.EntityFrameworkCore;

namespace MarkdownNotes.Api.Services;

public sealed class NoteService(
    MarkdownNotesDbContext dbContext,
    IMarkdownRenderer markdownRenderer,
    TimeProvider timeProvider) : INoteService
{
    public async Task<NoteResponse> CreateAsync(
        string userId,
        CreateNoteRequest request,
        CancellationToken cancellationToken = default)
    {
        var now = timeProvider.GetUtcNow();
        var renderedHtml = markdownRenderer.RenderToSafeHtml(request.RawMarkdown);

        var note = new Note
        {
            Id = Guid.NewGuid(),
            UserId = userId,
            Title = request.Title.Trim(),
            RawMarkdown = request.RawMarkdown,
            RenderedHtml = renderedHtml,
            CreatedAtUtc = now,
            UpdatedAtUtc = now
        };

        dbContext.Notes.Add(note);
        await dbContext.SaveChangesAsync(cancellationToken);

        return MapToResponse(note);
    }

    public async Task<PagedResponse<NoteSummaryResponse>> ListAsync(
        string userId,
        NoteQueryParameters query,
        CancellationToken cancellationToken = default)
    {
        var baseQuery = dbContext.Notes
            .AsNoTracking()
            .Where(n => n.UserId == userId);

        if (!string.IsNullOrWhiteSpace(query.Q))
        {
            var term = query.Q.Trim();
            var pattern = $"%{EscapeLikePattern(term)}%";
            baseQuery = baseQuery.Where(n =>
                EF.Functions.Like(n.Title, pattern, "\\") ||
                EF.Functions.Like(n.RawMarkdown, pattern, "\\"));
        }

        var isAscending = string.Equals(query.SortDir, "asc", StringComparison.OrdinalIgnoreCase);
        var sortBy = query.SortBy?.Trim().ToLowerInvariant();

        baseQuery = (sortBy, isAscending) switch
        {
            ("createdat", true) => baseQuery.OrderBy(n => n.CreatedAtUtc).ThenBy(n => n.Id),
            ("createdat", false) => baseQuery.OrderByDescending(n => n.CreatedAtUtc).ThenBy(n => n.Id),
            ("title", true) => baseQuery.OrderBy(n => n.Title).ThenBy(n => n.Id),
            ("title", false) => baseQuery.OrderByDescending(n => n.Title).ThenBy(n => n.Id),
            (_, true) => baseQuery.OrderBy(n => n.UpdatedAtUtc).ThenBy(n => n.Id),
            _ => baseQuery.OrderByDescending(n => n.UpdatedAtUtc).ThenBy(n => n.Id)
        };

        var totalCount = await baseQuery.CountAsync(cancellationToken);
        var page = query.NormalizedPage;
        var pageSize = query.NormalizedPageSize;
        var totalPages = totalCount == 0 ? 0 : (int)Math.Ceiling(totalCount / (double)pageSize);

        var items = await baseQuery
            .Skip((page - 1) * pageSize)
            .Take(pageSize)
            .Select(n => new NoteSummaryResponse(
                n.Id,
                n.Title,
                n.CreatedAtUtc,
                n.UpdatedAtUtc))
            .ToListAsync(cancellationToken);

        return new PagedResponse<NoteSummaryResponse>(
            items,
            page,
            pageSize,
            totalCount,
            totalPages);
    }

    public async Task<NoteResponse?> GetByIdAsync(
        string userId,
        Guid id,
        CancellationToken cancellationToken = default)
    {
        var note = await dbContext.Notes
            .AsNoTracking()
            .FirstOrDefaultAsync(n => n.Id == id && n.UserId == userId, cancellationToken);

        return note is null ? null : MapToResponse(note);
    }

    public async Task<NoteResponse?> UpdateAsync(
        string userId,
        Guid id,
        UpdateNoteRequest request,
        CancellationToken cancellationToken = default)
    {
        var note = await dbContext.Notes
            .FirstOrDefaultAsync(n => n.Id == id && n.UserId == userId, cancellationToken);

        if (note is null)
        {
            return null;
        }

        note.Title = request.Title.Trim();
        note.RawMarkdown = request.RawMarkdown;
        note.RenderedHtml = markdownRenderer.RenderToSafeHtml(request.RawMarkdown);
        note.UpdatedAtUtc = timeProvider.GetUtcNow();

        await dbContext.SaveChangesAsync(cancellationToken);

        return MapToResponse(note);
    }

    public async Task<bool> DeleteAsync(
        string userId,
        Guid id,
        CancellationToken cancellationToken = default)
    {
        var note = await dbContext.Notes
            .FirstOrDefaultAsync(n => n.Id == id && n.UserId == userId, cancellationToken);

        if (note is null)
        {
            return false;
        }

        dbContext.Notes.Remove(note);
        await dbContext.SaveChangesAsync(cancellationToken);
        return true;
    }

    private static NoteResponse MapToResponse(Note note) =>
        new(
            note.Id,
            note.Title,
            note.RawMarkdown,
            note.RenderedHtml,
            note.CreatedAtUtc,
            note.UpdatedAtUtc);

    private static string EscapeLikePattern(string input) =>
        input
            .Replace("\\", "\\\\", StringComparison.Ordinal)
            .Replace("%", "\\%", StringComparison.Ordinal)
            .Replace("_", "\\_", StringComparison.Ordinal);
}
