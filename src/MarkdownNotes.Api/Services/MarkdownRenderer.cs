using AngleSharp.Dom;
using Ganss.Xss;
using Markdig;

namespace MarkdownNotes.Api.Services;

public sealed class MarkdownRenderer : IMarkdownRenderer
{
    private readonly MarkdownPipeline _pipeline;
    private readonly HtmlSanitizerOptions _sanitizerOptions;

    public MarkdownRenderer()
    {
        _pipeline = new MarkdownPipelineBuilder()
            .UseAdvancedExtensions()
            .Build();

        _sanitizerOptions = new HtmlSanitizerOptions
        {
            AllowedTags = new HashSet<string>(HtmlSanitizerDefaults.AllowedTags, StringComparer.OrdinalIgnoreCase)
            {
                "input"
            },
            AllowedAttributes = new HashSet<string>(HtmlSanitizerDefaults.AllowedAttributes, StringComparer.OrdinalIgnoreCase)
            {
                "class",
                "type",
                "checked",
                "disabled"
            },
            AllowedSchemes = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
            {
                "http",
                "https",
                "mailto"
            }
        };
    }

    public string RenderToSafeHtml(string rawMarkdown)
    {
        if (string.IsNullOrEmpty(rawMarkdown))
        {
            return string.Empty;
        }

        var unsafeHtml = Markdown.ToHtml(rawMarkdown, _pipeline);

        var sanitizer = new HtmlSanitizer(_sanitizerOptions);
        sanitizer.PostProcessNode += (_, args) =>
        {
            // Permit <input> strictly for read-only Markdown task list checkboxes.
            if (args.Node is IElement element &&
                element.TagName.Equals("INPUT", StringComparison.OrdinalIgnoreCase))
            {
                var inputType = element.GetAttribute("type");
                if (!string.Equals(inputType, "checkbox", StringComparison.OrdinalIgnoreCase))
                {
                    element.Remove();
                }
                else
                {
                    element.SetAttribute("disabled", "disabled");
                }
            }
        };

        return sanitizer.Sanitize(unsafeHtml);
    }
}
