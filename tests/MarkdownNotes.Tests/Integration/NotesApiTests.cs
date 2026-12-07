using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using MarkdownNotes.Api.Dtos.Auth;
using MarkdownNotes.Api.Dtos.Common;
using MarkdownNotes.Api.Dtos.Notes;

namespace MarkdownNotes.Tests.Integration;

public sealed class NotesApiTests : IAsyncLifetime
{
    private readonly CustomWebApplicationFactory _factory = new();
    private HttpClient _client = null!;

    public async Task InitializeAsync()
    {
        await _factory.InitializeAsync();
        _client = _factory.CreateClient();
    }

    public async Task DisposeAsync()
    {
        _client.Dispose();
        await _factory.DisposeAsync();
    }

    [Fact]
    public async Task HealthEndpoint_ReturnsHealthyWithoutAuthentication()
    {
        var response = await _client.GetAsync("/health");
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);

        var body = await response.Content.ReadAsStringAsync();
        Assert.Equal("Healthy", body);
    }

    [Fact]
    public async Task NotesEndpoints_ReturnUnauthorizedWhenUnauthenticated()
    {
        var getResponse = await _client.GetAsync("/api/notes");
        Assert.Equal(HttpStatusCode.Unauthorized, getResponse.StatusCode);
        Assert.Equal("application/problem+json", getResponse.Content.Headers.ContentType?.MediaType);

        var postResponse = await _client.PostAsJsonAsync("/api/notes", new CreateNoteRequest
        {
            Title = "Anon",
            RawMarkdown = "# Hi"
        });
        Assert.Equal(HttpStatusCode.Unauthorized, postResponse.StatusCode);
    }

    [Fact]
    public async Task NotesCrudLifecycle_PersistsRawMarkdownAndSanitizedHtml()
    {
        var token = await RegisterAndGetAccessTokenAsync("usera@example.com");
        _client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);

        // Create
        var createResponse = await _client.PostAsJsonAsync("/api/notes", new CreateNoteRequest
        {
            Title = "My First Note",
            RawMarkdown = "# Hello\n\n**Bold** text <script>alert('xss')</script>"
        });
        Assert.Equal(HttpStatusCode.Created, createResponse.StatusCode);
        Assert.NotNull(createResponse.Headers.Location);

        var created = await createResponse.Content.ReadFromJsonAsync<NoteResponse>();
        Assert.NotNull(created);
        Assert.Equal("My First Note", created.Title);
        Assert.Contains("<script>", created.RawMarkdown);
        Assert.DoesNotContain("<script", created.RenderedHtml, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("<strong>Bold</strong>", created.RenderedHtml);

        // Get by ID
        var getResponse = await _client.GetAsync($"/api/notes/{created.Id}");
        Assert.Equal(HttpStatusCode.OK, getResponse.StatusCode);
        var fetched = await getResponse.Content.ReadFromJsonAsync<NoteResponse>();
        Assert.NotNull(fetched);
        Assert.Equal(created.Id, fetched.Id);
        Assert.Equal(created.RenderedHtml, fetched.RenderedHtml);

        // Update
        var updateResponse = await _client.PutAsJsonAsync($"/api/notes/{created.Id}", new UpdateNoteRequest
        {
            Title = "Updated Note",
            RawMarkdown = "## Updated\n\n<img src=x onerror=alert(1)>Safe content"
        });
        Assert.Equal(HttpStatusCode.OK, updateResponse.StatusCode);

        var updated = await updateResponse.Content.ReadFromJsonAsync<NoteResponse>();
        Assert.NotNull(updated);
        Assert.Equal("Updated Note", updated.Title);
        Assert.Contains("<h2", updated.RenderedHtml);
        Assert.DoesNotContain("onerror", updated.RenderedHtml, StringComparison.OrdinalIgnoreCase);
        Assert.True(updated.UpdatedAtUtc >= created.UpdatedAtUtc);

        // Delete
        var deleteResponse = await _client.DeleteAsync($"/api/notes/{created.Id}");
        Assert.Equal(HttpStatusCode.NoContent, deleteResponse.StatusCode);

        var afterDelete = await _client.GetAsync($"/api/notes/{created.Id}");
        Assert.Equal(HttpStatusCode.NotFound, afterDelete.StatusCode);
    }

    [Fact]
    public async Task NotesList_SupportsSearchSortingAndPagination()
    {
        var token = await RegisterAndGetAccessTokenAsync("searcher@example.com");
        _client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);

        await CreateNoteAsync("Alpha Guide", "C# and ASP.NET Core tips");
        await CreateNoteAsync("Beta Checklist", "Grocery items and chores");
        await CreateNoteAsync("Gamma Deep Dive", "Advanced ASP.NET Core middleware");

        // Search
        var searchResult = await _client.GetFromJsonAsync<PagedResponse<NoteSummaryResponse>>(
            "/api/notes?q=ASP.NET&sortBy=title&sortDir=asc");
        Assert.NotNull(searchResult);
        Assert.Equal(2, searchResult.TotalCount);
        Assert.Equal("Alpha Guide", searchResult.Items[0].Title);
        Assert.Equal("Gamma Deep Dive", searchResult.Items[1].Title);

        // Pagination
        var page1 = await _client.GetFromJsonAsync<PagedResponse<NoteSummaryResponse>>(
            "/api/notes?page=1&pageSize=2&sortBy=title&sortDir=asc");
        var page2 = await _client.GetFromJsonAsync<PagedResponse<NoteSummaryResponse>>(
            "/api/notes?page=2&pageSize=2&sortBy=title&sortDir=asc");

        Assert.NotNull(page1);
        Assert.NotNull(page2);
        Assert.Equal(3, page1.TotalCount);
        Assert.Equal(2, page1.TotalPages);
        Assert.Equal(2, page1.Items.Count);
        Assert.Single(page2.Items);
        Assert.Equal("Gamma Deep Dive", page2.Items[0].Title);
    }

    [Fact]
    public async Task CrossUserIsolation_UserBCannotAccessModifyOrDeleteUserANote()
    {
        var tokenA = await RegisterAndGetAccessTokenAsync("owner@example.com");
        var tokenB = await RegisterAndGetAccessTokenAsync("intruder@example.com");

        // User A creates a note
        _client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", tokenA);
        var noteA = await CreateNoteAsync("Private Secret", "Top secret content");

        // User B attempts GET, PUT, DELETE and list
        _client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", tokenB);

        var getAsB = await _client.GetAsync($"/api/notes/{noteA.Id}");
        Assert.Equal(HttpStatusCode.NotFound, getAsB.StatusCode);

        var putAsB = await _client.PutAsJsonAsync($"/api/notes/{noteA.Id}", new UpdateNoteRequest
        {
            Title = "Hacked",
            RawMarkdown = "Overwritten"
        });
        Assert.Equal(HttpStatusCode.NotFound, putAsB.StatusCode);

        var deleteAsB = await _client.DeleteAsync($"/api/notes/{noteA.Id}");
        Assert.Equal(HttpStatusCode.NotFound, deleteAsB.StatusCode);

        var listAsB = await _client.GetFromJsonAsync<PagedResponse<NoteSummaryResponse>>("/api/notes");
        Assert.NotNull(listAsB);
        Assert.Empty(listAsB.Items);

        // Verify User A's note is intact
        _client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", tokenA);
        var verifyAsA = await _client.GetFromJsonAsync<NoteResponse>($"/api/notes/{noteA.Id}");
        Assert.NotNull(verifyAsA);
        Assert.Equal("Private Secret", verifyAsA.Title);
    }

    [Fact]
    public async Task PreviewEndpoint_RequiresAuthAndReturnsSanitizedHtmlWithoutPersisting()
    {
        // Unauthenticated request returns 401
        var unauthResponse = await _client.PostAsJsonAsync("/api/notes/preview", new PreviewMarkdownRequest
        {
            RawMarkdown = "# Unauth"
        });
        Assert.Equal(HttpStatusCode.Unauthorized, unauthResponse.StatusCode);

        // Authenticated preview renders sanitized HTML without writing to DB
        var token = await RegisterAndGetAccessTokenAsync("previewer@example.com");
        _client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);

        var previewResponse = await _client.PostAsJsonAsync("/api/notes/preview", new PreviewMarkdownRequest
        {
            RawMarkdown = "# Live Preview\n\n**Safe** <script>alert(1)</script>"
        });
        Assert.Equal(HttpStatusCode.OK, previewResponse.StatusCode);

        var preview = await previewResponse.Content.ReadFromJsonAsync<PreviewMarkdownResponse>();
        Assert.NotNull(preview);
        Assert.Contains("<h1", preview.RenderedHtml);
        Assert.Contains("<strong>Safe</strong>", preview.RenderedHtml);
        Assert.DoesNotContain("<script", preview.RenderedHtml, StringComparison.OrdinalIgnoreCase);

        // Confirm nothing was persisted
        var list = await _client.GetFromJsonAsync<PagedResponse<NoteSummaryResponse>>("/api/notes");
        Assert.NotNull(list);
        Assert.Empty(list.Items);
    }

    [Fact]
    public async Task ExportEndpoint_ExportsMarkdownAndHtmlWithSafeFilenameAndUserIsolation()
    {
        var tokenA = await RegisterAndGetAccessTokenAsync("exporter@example.com");
        var tokenB = await RegisterAndGetAccessTokenAsync("otherexporter@example.com");

        _client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", tokenA);
        var note = await CreateNoteAsync("Q4 Report: <Draft> / Notes?", "# Heading\n\n**Bold** item");

        // Export as Markdown
        var mdResponse = await _client.GetAsync($"/api/notes/{note.Id}/export?format=md");
        Assert.Equal(HttpStatusCode.OK, mdResponse.StatusCode);
        Assert.Equal("text/markdown", mdResponse.Content.Headers.ContentType?.MediaType);
        Assert.Equal("attachment", mdResponse.Content.Headers.ContentDisposition?.DispositionType);
        Assert.Equal("Q4-Report-Draft-Notes.md", mdResponse.Content.Headers.ContentDisposition?.FileNameStar
            ?? mdResponse.Content.Headers.ContentDisposition?.FileName?.Trim('"'));
        Assert.Equal("# Heading\n\n**Bold** item", await mdResponse.Content.ReadAsStringAsync());

        // Export as HTML
        var htmlResponse = await _client.GetAsync($"/api/notes/{note.Id}/export?format=html");
        Assert.Equal(HttpStatusCode.OK, htmlResponse.StatusCode);
        Assert.Equal("text/html", htmlResponse.Content.Headers.ContentType?.MediaType);
        Assert.Equal("attachment", htmlResponse.Content.Headers.ContentDisposition?.DispositionType);
        Assert.Equal("Q4-Report-Draft-Notes.html", htmlResponse.Content.Headers.ContentDisposition?.FileNameStar
            ?? htmlResponse.Content.Headers.ContentDisposition?.FileName?.Trim('"'));

        var htmlBody = await htmlResponse.Content.ReadAsStringAsync();
        Assert.Contains("<!DOCTYPE html>", htmlBody);
        Assert.Contains("<title>Q4 Report: &lt;Draft&gt; / Notes?</title>", htmlBody);
        Assert.Contains("<strong>Bold</strong>", htmlBody);

        // Unsupported format returns 400 Bad Request
        var invalidFormatResponse = await _client.GetAsync($"/api/notes/{note.Id}/export?format=pdf");
        Assert.Equal(HttpStatusCode.BadRequest, invalidFormatResponse.StatusCode);

        // Cross-user export returns 404 Not Found
        _client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", tokenB);
        var otherUserExport = await _client.GetAsync($"/api/notes/{note.Id}/export?format=md");
        Assert.Equal(HttpStatusCode.NotFound, otherUserExport.StatusCode);
    }

    private async Task<string> RegisterAndGetAccessTokenAsync(string email)
    {
        var response = await _client.PostAsJsonAsync("/api/auth/register", new RegisterRequest
        {
            Email = email,
            Password = "password1!",
            DisplayName = email.Split('@')[0]
        });
        response.EnsureSuccessStatusCode();
        var payload = await response.Content.ReadFromJsonAsync<RegisterResponse>();
        return payload!.AccessToken;
    }

    private async Task<NoteResponse> CreateNoteAsync(string title, string rawMarkdown)
    {
        var response = await _client.PostAsJsonAsync("/api/notes", new CreateNoteRequest
        {
            Title = title,
            RawMarkdown = rawMarkdown
        });
        response.EnsureSuccessStatusCode();
        return (await response.Content.ReadFromJsonAsync<NoteResponse>())!;
    }
}
