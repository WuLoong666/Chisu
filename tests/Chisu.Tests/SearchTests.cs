using System.Text;

namespace Chisu.Tests;

public sealed class SearchTests : TestWorkspace
{
    [Fact]
    public async Task MatchesNamesHeadingsAndBodyWithNormalizedOffsets()
    {
        File.WriteAllText(Note, "# 梅花\r\n落梅花", Encoding.Unicode);
        File.WriteAllText(Path.Combine(Shelf, "梅花.markdown"), "正文");
        File.WriteAllText(Path.Combine(Shelf, ".隐藏.md"), "梅花");
        File.WriteAllText(Path.Combine(Shelf, "坏.md"), "梅花");
        File.WriteAllBytes(Path.Combine(Shelf, "坏.md"), [255]);
        var result = await Reader.SearchAsync([Shelf, Shelf, Root], "梅花", default);
        Assert.Equal(2, result.Groups.Count);
        Assert.Single(result.Groups, g => g.NameMatch);
        Assert.Equal(new[] { 2, 6 }, result.Groups.Single(g => g.Path == Note).Hits.Select(h => h.Offset));
        Assert.Equal(1, result.Skipped);
        Assert.Empty((await Reader.SearchAsync([Root], "梅花", default)).Groups);
    }

    [Fact]
    public async Task SearchIsCancelableAndBounded()
    {
        File.WriteAllText(Note, string.Concat(Enumerable.Repeat("Vue\n", 400)));
        var result = await Reader.SearchAsync([Shelf], "vue", default);
        Assert.True(result.Limited);
        Assert.Equal(300, Assert.Single(result.Groups).Hits.Count);
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() =>
            Reader.SearchAsync([Shelf], "vue", new CancellationToken(true)));
    }
}
