namespace MarkdownNotes.Api.Services;

public interface IMarkdownRenderer
{
    string RenderToSafeHtml(string rawMarkdown);
}
