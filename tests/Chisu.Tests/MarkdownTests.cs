using System.Text.RegularExpressions;

namespace Chisu.Tests;

/// <summary>验证草稿渲染和资源访问范围，包括不同阅读会话之间的隔离。</summary>
public sealed class MarkdownTests : TestWorkspace
{
    [Fact]
    public void PreviewRendersLineLocationsAndTablesWithoutSaving()
    {
        Reader.Create(Note, "原文");
        var html = Reader.PreviewDraft(Note, "# 标题\n\n| A | B |\n|---|---|\n| 1 | 2 |");
        Assert.Contains("data-line=\"0\"", html);
        Assert.Contains("<table", html);
        Assert.Equal("原文", File.ReadAllText(Note));
    }

    [Fact]
    public void RelativeLinksAndImagesBelongToCurrentReader()
    {
        Reader.Create(Note, "");
        var target = Reader.Create(Path.Combine(Shelf, "笔记.md"), "内容");
        File.WriteAllBytes(Path.Combine(Shelf, "图.png"), [137, 80, 78, 71]);
        var html = Reader.PreviewDraft(Note, "[文档](笔记.md) ![图片](图.png)");
        var link = ResourceId(html, "document");
        var image = ResourceId(html, "resource");
        Assert.Equal(target.Path, Reader.ReadLink(link).Path);
        using var stream = Reader.OpenImage(image, out var type);
        Assert.Equal("image/png", type);
        Assert.Equal(137, stream!.ReadByte());
        var other = new Reader();
        Assert.Null(other.OpenImage(image, out _));
        Assert.Throws<UnauthorizedAccessException>(() => other.ReadLink(link));
    }

    [Theory]
    [InlineData("[外部](../outside.md)")]
    [InlineData("![远程](https://example.org/test.png)")]
    public void DisallowedResourcesAreBlocked(string markdown)
    {
        Reader.Create(Note, "");
        File.WriteAllText(Path.Combine(Root, "outside.md"), "外部");
        Assert.Contains("chisu-blocked", Reader.PreviewDraft(Note, markdown));
    }

    private static string ResourceId(string html, string kind)
    {
        var match = Regex.Match(html, $"chisu://{kind}/([A-F0-9]+)");
        Assert.True(match.Success, html);
        return match.Groups[1].Value;
    }
}
