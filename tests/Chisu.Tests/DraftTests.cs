using System.Text.Json;

namespace Chisu.Tests;

public sealed class DraftTests : TestWorkspace
{
    private DraftRepository Store() => new(Path.Combine(Root, "Drafts"), new(JsonSerializerDefaults.Web));

    [Fact]
    public void RestartPreservesLatestDraftAndIsolatesBrokenFiles()
    {
        var first = new DraftWrite(Guid.NewGuid().ToString("N"), Note, "信.md", "1", "旧");
        var other = new DraftWrite(Guid.NewGuid().ToString("N"), null, "未命名.md", "", "空白");
        var store = Store();
        store.Save(first);
        store.Save(other);
        store.Save(first with { Text = "新正文" });
        File.WriteAllText(Path.Combine(Root, "Drafts", Guid.NewGuid().ToString("N") + ".json"), "{");
        var restored = Store();
        Assert.Equal("新正文", restored.Read(first.Id).Text);
        Assert.False(File.Exists(Note));
        restored.Remove(first.Id);
        var list = JsonSerializer.SerializeToElement(restored.List());
        Assert.Equal(1, list.GetProperty("skipped").GetInt32());
        Assert.Equal(1, list.GetProperty("items").GetArrayLength());
        Assert.Equal("空白", restored.Read(other.Id).Text);
        Assert.Throws<IOException>(() => restored.Remove("../x"));
    }
}
