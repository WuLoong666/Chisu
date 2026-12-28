namespace Chisu.Tests;

/// <summary>验证藏笺筛选和授权边界。用回调模拟删除失败，避免调用系统废纸篓。</summary>
public sealed class LibraryTests : TestWorkspace
{
    [Fact]
    public void ShelfShowsFoldersFirstAndFiltersHiddenAndUnrelatedFiles()
    {
        Directory.CreateDirectory(Path.Combine(Shelf, "目录"));
        foreach (var name in new[] { "a.markdown", ".hidden.md", "b.txt" })
            File.WriteAllText(Path.Combine(Shelf, name), "");
        Assert.Collection(Reader.List(Shelf),
            folder => Assert.True(folder.Directory),
            file => Assert.Equal("a.markdown", file.Name));
    }

    [Fact]
    public void AllowingOneFileDoesNotAuthorizeItsFolder()
    {
        Reader.Create(Note, "");
        var other = new Reader();
        other.AllowFile(Note);
        Assert.NotNull(other.Read(Note));
        Assert.Throws<UnauthorizedAccessException>(() => other.List(Shelf));
    }

    [Fact]
    public void FailedTrashPreservesDocumentAndAccess()
    {
        Reader.Create(Note, "原文");
        var entry = Assert.Single(Reader.List(Shelf));
        Assert.Throws<IOException>(() => Reader.Trash(entry, _ => false));
        Assert.Equal("原文", Reader.Read(Note)?.Source);
    }
}
