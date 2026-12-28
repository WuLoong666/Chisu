using System.Text.Json;

namespace Chisu.Tests;

/// <summary>使用临时配置和样例目录模拟首次启动、配置损坏及重启恢复。</summary>
public sealed class SettingsTests : TestWorkspace
{
    private string Config => Path.Combine(Root, "library.json");
    private SettingsStore NewStore() => new(Config, new JsonSerializerOptions(JsonSerializerDefaults.Web));

    [Fact]
    public void MissingSettingsAllowFirstSaveAndRetainPreferences()
    {
        var store = NewStore();
        var errors = new List<string>();
        Assert.Equal(new Settings(), store.Load(errors));
        Assert.Empty(errors);
        var preferences = JsonSerializer.SerializeToElement(new { bookmarks = new[] { Note }, theme = "night" });
        store.Save(new Settings([Shelf], [Note], preferences));
        var saved = NewStore().Load(errors);
        Assert.Equal(Note, Assert.Single(saved.Recent!));
        Assert.Equal("night", saved.Preferences!.Value.GetProperty("theme").GetString());
        Assert.Equal(Note, saved.Preferences.Value.GetProperty("bookmarks")[0].GetString());
        Assert.Empty(errors);
    }

    [Fact]
    public void InvalidFontFallsBackWithoutBlockingLaunchDocument()
    {
        const string damaged = """{"preferences":{"fontSize":"18"}}""";
        File.WriteAllText(Config, damaged);
        Reader.Create(Note, "启动正文");
        var bundle = Directory.CreateDirectory(Path.Combine(Root, "bundle")).FullName;
        var session = new LibrarySession(new Reader(), NewStore(), bundle, Path.Combine(Root, "data"), [Note]);
        var state = session.Initialize([]);
        Assert.True(state.SettingsBlocked);
        Assert.Single(state.LaunchErrors);
        Assert.Null(state.Settings.Preferences);
        Assert.Equal("启动正文", Assert.Single(state.StartDocuments).Source);
        Assert.Throws<IOException>(() => session.Save(new Settings()));
        Assert.Equal(damaged, File.ReadAllText(Config));
    }

    [Theory]
    [InlineData("{")]
    [InlineData("null")]
    [InlineData("""{"preferences":{"width":1200}}""")]
    [InlineData("""{"preferences":{"fontSize":0}}""")]
    [InlineData("""{"preferences":{"fontSize":"18"}}""")]
    [InlineData("""{"preferences":{"theme":"unknown"}}""")]
    [InlineData("""{"preferences":{"outline":1}}""")]
    [InlineData("""{"preferences":{"positions":{"a":"12"}}}""")]
    [InlineData("""{"folders":[null]}""")]
    [InlineData("""{"preferences":{"session":{"paths":[" "]}}}""")]
    [InlineData("""{"preferences":{"positions":{"a":"bad"}}}""")]
    public void InvalidConfigIsPreservedAndWritesAreBlocked(string damaged)
    {
        File.WriteAllText(Config, damaged);
        var store = NewStore();
        var errors = new List<string>();
        store.Load(errors);
        Assert.Single(errors);
        Assert.True(store.IsBlocked);
        Assert.Throws<IOException>(() => store.Save(new Settings()));
        Assert.Equal(damaged, File.ReadAllText(Config));
    }

    [Fact]
    public void StartupRestoresFolderAndMergesPendingDocumentsWithoutResettingSamples()
    {
        var bundle = Path.Combine(Root, "bundle");
        var data = Path.Combine(Root, "data");
        var essays = Directory.CreateDirectory(Path.Combine(bundle, "随笔"));
        File.WriteAllText(Path.Combine(essays.FullName, "江南小记.md"), "样例");
        Reader.Create(Note, "原文");
        var second = Reader.Create(Path.Combine(Shelf, "第二篇.md"), "正文");
        NewStore().Save(new Settings([Shelf], [Note]));
        var session = new LibrarySession(new Reader(), NewStore(), bundle, data, [Note]);
        var state = session.Initialize([second.Path]);
        Assert.Empty(state.LaunchErrors);
        Assert.Contains(Shelf, state.Directories);
        Assert.Equal(new[] { Note, second.Path }, state.StartDocuments.Select(d => d.Path));
        Assert.Equal("样例", File.ReadAllText(state.SamplePath));
        File.WriteAllText(state.SamplePath, "用户修改");
        var restarted = new LibrarySession(new Reader(), NewStore(), bundle, data, []);
        Assert.Equal("用户修改", restarted.ReadDocument(restarted.Initialize([]).SamplePath)?.Source);
        Assert.Equal("正文", restarted.ReadDocument(second.Path)?.Source);
    }
}
