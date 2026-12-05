using MarkdownNotes.Api.Services;

namespace MarkdownNotes.Tests.Unit;

public sealed class MarkdownRendererTests
{
    private readonly MarkdownRenderer _renderer = new();

    [Fact]
    public void RenderToSafeHtml_RendersGfmHeadingsTablesCodeAndTaskLists()
    {
        var markdown = """
            # Project Notes

            | Name | Status |
            | --- | --- |
            | Auth | Done |

            ```csharp
            var x = 42;
            ```

            - [x] Ship API
            - [ ] Add export

            Visit https://example.com
            """;

        var html = _renderer.RenderToSafeHtml(markdown);

        Assert.Contains("<h1", html);
        Assert.Contains("Project Notes", html);
        Assert.Contains("<table>", html);
        Assert.Contains("<td>Auth</td>", html);
        Assert.Contains("<pre><code class=\"language-csharp\">", html);
        Assert.Contains("var x = 42;", html);
        Assert.Contains("type=\"checkbox\"", html);
        Assert.Contains("disabled=\"disabled\"", html);
        Assert.Contains("checked=\"checked\"", html);
        Assert.Contains("href=\"https://example.com\"", html);
    }

    [Theory]
    [InlineData("<script>alert('xss')</script>Hello", "<script")]
    [InlineData("<img src=\"x\" onerror=\"alert(1)\" />", "onerror")]
    [InlineData("[click me](javascript:alert(1))", "javascript:")]
    [InlineData("<a href=\"javascript:alert(1)\">evil</a>", "javascript:")]
    [InlineData("<iframe src=\"https://evil.example\"></iframe>", "<iframe")]
    [InlineData("<input type=\"text\" value=\"phish\" />", "type=\"text\"")]
    public void RenderToSafeHtml_StripsXssPayloads(string maliciousMarkdown, string forbiddenSubstring)
    {
        var html = _renderer.RenderToSafeHtml(maliciousMarkdown);

        Assert.DoesNotContain(forbiddenSubstring, html, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public void RenderToSafeHtml_ReturnsEmptyForEmptyInput()
    {
        Assert.Equal(string.Empty, _renderer.RenderToSafeHtml(string.Empty));
    }
}
