using Markdig;
using Markdig.Extensions.AutoIdentifiers;
using Markdig.Renderers;
using Markdig.Renderers.Html;
using Markdig.Syntax;
using Markdig.Syntax.Inlines;

namespace Chisu.Core;

/// <summary>使用同一套 Markdown 规则渲染磁盘文档与未保存草稿，并标记源码行号。</summary>
internal sealed class MarkdownRenderer(ResourceCatalog resources)
{
    private static readonly MarkdownPipeline Pipeline = new MarkdownPipelineBuilder()
        .UseAutoIdentifiers(AutoIdentifierOptions.GitHub)
        .UsePipeTables()
        .UseTaskLists()
        .UseEmphasisExtras()
        .UseMathematics()
        .DisableHtml()
        .Build();

    public string Render(string source, string file, string root)
    {
        var markdown = Markdown.Parse(source, Pipeline);
        // 顶层块记录从零开始的源码行号，便于预览和原文之间定位。
        foreach (var block in markdown)
            block.GetAttributes().AddProperty("data-line", block.Line.ToString(System.Globalization.CultureInfo.InvariantCulture));
        foreach (var link in markdown.Descendants<LinkInline>())
        {
            var url = link.GetDynamicUrl?.Invoke() ?? link.Url ?? "";
            // 清除动态取址委托，确保渲染器使用下方检查并改写后的地址。
            link.GetDynamicUrl = null;
            link.Url = resources.RewriteUrl(url, link.IsImage, file, root);
        }

        using var html = new StringWriter();
        var renderer = new HtmlRenderer(html);
        Pipeline.Setup(renderer);
        renderer.Render(markdown);
        html.Flush();
        return html.ToString();
    }
}
