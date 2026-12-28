namespace Chisu.Core;

/// <summary>维护藏笺目录、单文件授权和只读范围，统一检查物理路径。</summary>
internal sealed class DocumentLibrary
{
    private readonly HashSet<string> folders = new(StringComparer.Ordinal);
    private readonly HashSet<string> files = new(StringComparer.Ordinal);
    private readonly string? readOnlyFolder;

    public DocumentLibrary(string? readOnlyFolder = null)
    {
        this.readOnlyFolder = readOnlyFolder is null ? null : PhysicalPath(readOnlyFolder);
    }

    public static bool IsMarkdown(string path) =>
        Path.GetExtension(path).ToLowerInvariant() is ".md" or ".markdown";

    public string AddFolder(string path)
    {
        var resolved = PhysicalPath(path);
        if (!Directory.Exists(resolved))
            throw new DirectoryNotFoundException("无法找到文件夹。");
        folders.Add(resolved);
        return resolved;
    }

    public string AllowFile(string path)
    {
        var resolved = PhysicalPath(path);
        if (!IsMarkdown(resolved))
            throw new IOException("请选择 .md 或 .markdown 文件。");
        files.Add(resolved);
        return resolved;
    }

    public void Trash(ShelfEntry entry, Func<string, bool> moveToTrash)
    {
        var path = entry.Path;
        if (path == "/" || PhysicalPath(path) != path || FindFolder(path) is null ||
            (readOnlyFolder != null && (Inside(path, readOnlyFolder) || Inside(readOnlyFolder, path))) ||
            (entry.Directory ? !Directory.Exists(path) : !File.Exists(path) || !IsMarkdown(path)))
            throw new InvalidOperationException("项目已变化或不允许删除，请刷新藏笺。");

        if (!moveToTrash(path))
            throw new IOException("无法移到废纸篓，请检查文件权限或磁盘是否支持废纸篓。");
        folders.RemoveWhere(folder => Inside(folder, path));
        files.RemoveWhere(file => Inside(file, path));
    }

    public ShelfEntry[] List(string path)
    {
        path = PhysicalPath(path);
        if (FindFolder(path) is null)
            throw new UnauthorizedAccessException("请先将文件夹添加到藏笺。");

        return new DirectoryInfo(path).EnumerateFileSystemInfos()
            .Where(entry => !entry.Name.StartsWith('.') &&
                (entry.Attributes & (FileAttributes.Hidden | FileAttributes.ReparsePoint)) == 0)
            .Where(entry => entry is DirectoryInfo || IsMarkdown(entry.Name))
            .Select(entry => new ShelfEntry(entry.FullName, entry.Name, entry is DirectoryInfo))
            .OrderByDescending(entry => entry.Directory)
            .ThenBy(entry => entry.Name, StringComparer.CurrentCultureIgnoreCase)
            .ToArray();
    }

    public bool IsReadOnly(string file) => readOnlyFolder is not null && Inside(file, readOnlyFolder);

    public void RegisterCreatedFile(string file) => files.Add(file);

    public (string File, string Root) ResolveDocument(string path)
    {
        var file = PhysicalPath(path);
        var root = FindFolder(file);
        if (!IsMarkdown(file) || (root is null && !files.Contains(file)))
            throw new UnauthorizedAccessException("请先通过打开文件或藏笺选择这份文档。");
        // 单独打开的文件以父目录为相对资源边界，不把该目录加入藏笺。
        return (file, root ?? Path.GetDirectoryName(file)!);
    }

    /// <summary>多个授权目录互相嵌套时，选择最具体的目录作为资源边界。</summary>
    public string? FindFolder(string path) => folders
        .Where(folder => Inside(path, folder)).MaxBy(folder => folder.Length);

    // 比较目录边界，避免把同名前缀的相邻目录误判为子目录。
    public static bool Inside(string path, string root) => path == root ||
        path.StartsWith(Path.TrimEndingDirectorySeparator(root) + (Path.EndsInDirectorySeparator(root) ? "" : "/"),
            StringComparison.Ordinal);

    /// <summary>逐段解析符号链接，因为中间目录也可能指向授权范围之外。</summary>
    public static string PhysicalPath(string path)
    {
        var full = Path.GetFullPath(path);
        var current = Path.GetPathRoot(full)!;
        foreach (var segment in full[current.Length..].Split(Path.DirectorySeparatorChar, StringSplitOptions.RemoveEmptyEntries))
        {
            current = Path.Combine(current, segment);
            var resolved = new FileInfo(current).ResolveLinkTarget(returnFinalTarget: true);
            if (resolved is not null)
                current = resolved.FullName;
        }
        return current;
    }
}
