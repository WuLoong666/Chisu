namespace Chisu.Core;

/// <summary>文档快照。Source 是可编辑原文，Html 是预览结果，Revision 对应读取时的文件字节。</summary>
public sealed record Document(string Path, string Name, string Html, string Revision, string Encoding, string Source, bool CanEdit);
/// <summary>藏笺列表中的文件或目录。执行删除时仍需重新核对路径和类型。</summary>
public sealed record ShelfEntry(string Path, string Name, bool Directory);

/// <summary>为桌面端和离线预览提供统一入口。每个实例独立管理已授权路径与资源。</summary>
public sealed class Reader
{
    private readonly DocumentLibrary library;
    private readonly ResourceCatalog resources = new();
    private readonly MarkdownRenderer renderer;
    private readonly DocumentFileStore store;

    /// <summary>创建独立的阅读会话。可指定只读目录，保护应用包中的内置文件。</summary>
    public Reader(string? readOnlyFolder = null)
    {
        library = new DocumentLibrary(readOnlyFolder);
        renderer = new MarkdownRenderer(resources);
        store = new DocumentFileStore(library, renderer);
    }

    /// <summary>仅判断扩展名是否受支持，文件存在性和访问权限由后续操作检查。</summary>
    public static bool IsMarkdown(string path) => DocumentLibrary.IsMarkdown(path);
    /// <summary>授权浏览整个目录树，返回解析符号链接后的目录路径。</summary>
    public string AddFolder(string path) => library.AddFolder(path);
    /// <summary>仅登记指定的 Markdown 文件，返回物理路径，不授予父目录浏览权限。</summary>
    public string AllowFile(string path) => library.AllowFile(path);
    /// <summary>列出已授权目录的直接子项，目录排在文档之前，隐藏项和符号链接会被过滤。</summary>
    public ShelfEntry[] List(string path) => library.List(path);
    /// <summary>通过宿主提供的回调移入废纸篓，回调成功后才清理相关授权。</summary>
    public void Trash(ShelfEntry entry, Func<string, bool> moveToTrash) => library.Trash(entry, moveToTrash);

    /// <summary>文件版本与调用方一致时，返回 null 以跳过重复渲染。</summary>
    public Document? Read(string path, string? previousRevision = null) => store.Read(path, previousRevision);
    /// <summary>按打开时的版本保存原文。版本冲突时抛出 IOException，调用方应保留草稿。</summary>
    public Document Save(string path, string expectedRevision, string source) => store.Save(path, expectedRevision, source);
    /// <summary>以无 BOM 的 UTF-8 新建文档，遇到同名文件时拒绝覆盖。</summary>
    public Document Create(string path, string source, IReadOnlyCollection<string>? openPaths = null) =>
        store.Create(path, source, openPaths);

    /// <summary>打开当前会话渲染时登记的文档链接，参数为资源标识。</summary>
    public Document ReadLink(string id) => Read(AllowFile(resources.ResolveLink(id)))!;
    /// <summary>打开已登记的图片。未登记或越界时返回 null，成功时由调用方释放流。</summary>
    public Stream? OpenImage(string id, out string contentType) => resources.OpenImage(id, out contentType);

    /// <summary>渲染草稿，不写入磁盘。新文档尚无路径时传入 null，此时无法解析本地相对资源。</summary>
    public string PreviewDraft(string? path, string source)
    {
        if (path is null) return renderer.Render(source, "", "");
        var (file, root) = library.ResolveDocument(path);
        return renderer.Render(source, file, root);
    }

    /// <summary>只在调用时已授权的藏笺内检索，后台任务不访问可变的授权集合。</summary>
    public Task<SearchPage> SearchAsync(string[] folders, string term, CancellationToken token)
    {
        term = term.Trim();
        if (term.Length is 0 or > 128) throw new IOException("请输入 1 至 128 个字符。");
        var roots = folders.Where(path => !string.IsNullOrEmpty(path) && library.FindFolder(path) == path)
            .Distinct(StringComparer.Ordinal).ToArray();
        return Task.Run(() => FullTextSearch.Run(roots, term, token), token);
    }
}
