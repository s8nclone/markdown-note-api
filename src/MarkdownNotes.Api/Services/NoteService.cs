using System.Net;
using System.Text;
using System.Text.RegularExpressions;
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

    public PreviewMarkdownResponse RenderPreview(string rawMarkdown) =>
        new(markdownRenderer.RenderToSafeHtml(rawMarkdown));

    public async Task<NoteExportResult?> ExportAsync(
        string userId,
        Guid id,
        NoteExportFormat format,
        CancellationToken cancellationToken = default)
    {
        var note = await dbContext.Notes
            .AsNoTracking()
            .FirstOrDefaultAsync(n => n.Id == id && n.UserId == userId, cancellationToken);

        if (note is null)
        {
            return null;
        }

        var safeBaseName = SanitizeFileName(note.Title);

        return format switch
        {
            NoteExportFormat.Markdown => new NoteExportResult(
                Encoding.UTF8.GetBytes(note.RawMarkdown),
                "text/markdown; charset=utf-8",
                $"{safeBaseName}.md"),
            NoteExportFormat.Html => new NoteExportResult(
                Encoding.UTF8.GetBytes(BuildHtmlDocument(note.Title, note.RenderedHtml)),
                "text/html; charset=utf-8",
                $"{safeBaseName}.html"),
            _ => throw new ArgumentOutOfRangeException(nameof(format), format, "Unsupported export format.")
        };
    }

    internal static string SanitizeFileName(string title)
    {
        if (string.IsNullOrWhiteSpace(title))
        {
            return "note";
        }

        // Keep only safe ASCII filename characters; collapse spaces/dashes into single hyphens
        var cleaned = Regex.Replace(title.Trim(), @"[^a-zA-Z0-9\s\-_]", string.Empty);
        cleaned = Regex.Replace(cleaned, @"[\s\-]+", "-").Trim('-', '_');

        if (string.IsNullOrWhiteSpace(cleaned))
        {
            return "note";
        }

        return cleaned.Length > 80 ? cleaned[..80].TrimEnd('-', '_') : cleaned;
    }

    private static string BuildHtmlDocument(string title, string sanitizedBodyHtml)
    {
        var encodedTitle = WebUtility.HtmlEncode(title);
        return $$"""
            <!DOCTYPE html>
            <html lang="en">
            <head>
              <meta charset="utf-8" />
              <meta name="viewport" content="width=device-width, initial-scale=1" />
              <title>{{encodedTitle}}</title>
              <style>
                body { font-family: system-ui, -apple-system, sans-serif; line-height: 1.6; max-width: 760px; margin: 2rem auto; padding: 0 1rem; color: #1f2937; }
                pre { background: #f3f4f6; padding: 1rem; overflow-x: auto; border-radius: 6px; }
                code { font-family: ui-monospace, SFMono-Regular, Menlo, monospace; }
                table { border-collapse: collapse; width: 100%; }
                th, td { border: 1px solid #d1d5db; padding: 0.5rem 0.75rem; text-align: left; }
                blockquote { border-left: 4px solid #d1d5db; margin: 1rem 0; padding-left: 1rem; color: #4b5563; }
              </style>
            </head>
            <body>
              <main>
            {{sanitizedBodyHtml}}
              </main>
            </body>
            </html>
            """;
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
