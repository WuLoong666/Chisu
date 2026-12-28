namespace Chisu.Tests;

// xUnit 为每个用例创建独立实例，避免并行测试共享授权和磁盘状态。
public abstract class TestWorkspace : IDisposable
{
    private readonly DirectoryInfo root = Directory.CreateTempSubdirectory("chisu-tests-");
    protected Reader Reader { get; } = new();
    protected string Shelf { get; }
    protected string Note => Path.Combine(Shelf, "测试 文档.md");
    protected string Root => root.FullName;

    protected TestWorkspace()
    {
        Shelf = Reader.AddFolder(root.CreateSubdirectory("藏笺").FullName);
    }

    public void Dispose() => root.Delete(recursive: true);
}
