using System.IdentityModel.Tokens.Jwt;
using System.Security.Claims;
using MarkdownNotes.Api.Dtos.Common;
using MarkdownNotes.Api.Dtos.Notes;
using MarkdownNotes.Api.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace MarkdownNotes.Api.Controllers;

[ApiController]
[Authorize]
[Route("api/notes")]
[Produces("application/json")]
public sealed class NotesController(INoteService noteService) : ControllerBase
{
    [HttpPost]
    [ProducesResponseType(typeof(NoteResponse), StatusCodes.Status201Created)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status400BadRequest)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status401Unauthorized)]
    public async Task<ActionResult<NoteResponse>> Create(
        [FromBody] CreateNoteRequest request,
        CancellationToken cancellationToken)
    {
        var userId = GetCurrentUserId();
        if (userId is null)
        {
            return UnauthorizedProblem();
        }

        var created = await noteService.CreateAsync(userId, request, cancellationToken);
        return CreatedAtAction(nameof(GetById), new { id = created.Id }, created);
    }

    [HttpGet]
    [ProducesResponseType(typeof(PagedResponse<NoteSummaryResponse>), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status401Unauthorized)]
    public async Task<ActionResult<PagedResponse<NoteSummaryResponse>>> List(
        [FromQuery] NoteQueryParameters query,
        CancellationToken cancellationToken)
    {
        var userId = GetCurrentUserId();
        if (userId is null)
        {
            return UnauthorizedProblem();
        }

        var result = await noteService.ListAsync(userId, query, cancellationToken);
        return Ok(result);
    }

    [HttpGet("{id:guid}")]
    [ProducesResponseType(typeof(NoteResponse), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status404NotFound)]
    public async Task<ActionResult<NoteResponse>> GetById(
        Guid id,
        CancellationToken cancellationToken)
    {
        var userId = GetCurrentUserId();
        if (userId is null)
        {
            return UnauthorizedProblem();
        }

        var note = await noteService.GetByIdAsync(userId, id, cancellationToken);
        if (note is null)
        {
            return NoteNotFoundProblem();
        }

        return Ok(note);
    }

    [HttpPut("{id:guid}")]
    [ProducesResponseType(typeof(NoteResponse), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status400BadRequest)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status404NotFound)]
    public async Task<ActionResult<NoteResponse>> Update(
        Guid id,
        [FromBody] UpdateNoteRequest request,
        CancellationToken cancellationToken)
    {
        var userId = GetCurrentUserId();
        if (userId is null)
        {
            return UnauthorizedProblem();
        }

        var updated = await noteService.UpdateAsync(userId, id, request, cancellationToken);
        if (updated is null)
        {
            return NoteNotFoundProblem();
        }

        return Ok(updated);
    }

    [HttpPost("preview")]
    [ProducesResponseType(typeof(PreviewMarkdownResponse), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status400BadRequest)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status401Unauthorized)]
    public ActionResult<PreviewMarkdownResponse> Preview([FromBody] PreviewMarkdownRequest request)
    {
        var response = noteService.RenderPreview(request.RawMarkdown);
        return Ok(response);
    }

    [HttpGet("{id:guid}/export")]
    [ProducesResponseType(typeof(FileContentResult), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status400BadRequest)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status404NotFound)]
    public async Task<IActionResult> Export(
        Guid id,
        [FromQuery] string? format,
        CancellationToken cancellationToken)
    {
        var userId = GetCurrentUserId();
        if (userId is null)
        {
            return UnauthorizedProblem();
        }

        var normalizedFormat = string.IsNullOrWhiteSpace(format)
            ? "md"
            : format.Trim().ToLowerInvariant();

        NoteExportFormat exportFormat;
        switch (normalizedFormat)
        {
            case "md":
                exportFormat = NoteExportFormat.Markdown;
                break;
            case "html":
                exportFormat = NoteExportFormat.Html;
                break;
            default:
                return Problem(
                    statusCode: StatusCodes.Status400BadRequest,
                    title: "Invalid export format",
                    detail: "Supported export formats are 'md' and 'html'.");
        }

        var export = await noteService.ExportAsync(userId, id, exportFormat, cancellationToken);
        if (export is null)
        {
            return NoteNotFoundProblem();
        }

        return File(export.Content, export.ContentType, export.FileName);
    }

    [HttpDelete("{id:guid}")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status404NotFound)]
    public async Task<IActionResult> Delete(
        Guid id,
        CancellationToken cancellationToken)
    {
        var userId = GetCurrentUserId();
        if (userId is null)
        {
            return UnauthorizedProblem();
        }

        var deleted = await noteService.DeleteAsync(userId, id, cancellationToken);
        if (!deleted)
        {
            return NoteNotFoundProblem();
        }

        return NoContent();
    }

    private string? GetCurrentUserId() =>
        User.FindFirstValue(ClaimTypes.NameIdentifier)
        ?? User.FindFirstValue(JwtRegisteredClaimNames.Sub);

    private ObjectResult UnauthorizedProblem() =>
        Problem(
            statusCode: StatusCodes.Status401Unauthorized,
            title: "Unauthorized",
            detail: "User identity claim is missing.");

    private ObjectResult NoteNotFoundProblem() =>
        Problem(
            statusCode: StatusCodes.Status404NotFound,
            title: "Note not found",
            detail: "The requested note does not exist.");
}
