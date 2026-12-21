using System.Collections.Concurrent;
using System.Security.Cryptography;
using System.Text;
using Markdig;
using Markdig.Extensions.AutoIdentifiers;
using Markdig.Renderers;
using Markdig.Renderers.Html;
using Markdig.Syntax;
using Markdig.Syntax.Inlines;

namespace Chisu.Core;

public sealed record Document(string Path, string Name, string Html, string Revision, string Encoding, string Source, bool CanEdit);
public sealed record ShelfEntry(string Path, string Name, bool Directory);

public sealed class Reader
{
    private const int MaxSize = 8 * 1024 * 1024;
    private static readonly MarkdownPipeline Pipeline = new MarkdownPipelineBuilder()
        .UseAutoIdentifiers(AutoIdentifierOptions.GitHub)
        .UsePipeTables()
        .UseTaskLists()
        .UseEmphasisExtras()
        .UseMathematics()
        .DisableHtml()
        .Build();

    private static readonly Dictionary<string, string> ImageTypes = new(StringComparer.OrdinalIgnoreCase)
    {
        [".png"] = "image/png", [".jpg"] = "image/jpeg", [".jpeg"] = "image/jpeg",
        [".webp"] = "image/webp", [".gif"] = "image/gif", [".avif"] = "image/avif",
    };

    private readonly HashSet<string> folders = new(StringComparer.Ordinal);
    private readonly HashSet<string> files = new(StringComparer.Ordinal);
    private readonly ConcurrentDictionary<string, (string Path, string Root)> assets = new();
    private readonly ConcurrentDictionary<string, string> links = new();
    private readonly string? readOnlyFolder;

    public Reader(string? readOnlyFolder = null)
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

    public Document? Read(string path, string? previousRevision = null)
    {
        var (file, root) = ResolveDocument(path);
        using var content = OpenSnapshot(file, out var revision);
        if (revision == previousRevision)
            return null;

        using var reader = OpenText(content);
        var source = reader.ReadToEnd();
        return new Document(file, Path.GetFileName(file), Render(source, file, root), revision, reader.CurrentEncoding.WebName, source,
            readOnlyFolder is null || !Inside(file, readOnlyFolder));
    }

    public string PreviewDraft(string? path, string source)
    {
        if (path is null) return Render(source, "", "");
        var (file, root) = ResolveDocument(path);
        return Render(source, file, root);
    }

    private string Render(string source, string file, string root)
    {
        var markdown = Markdown.Parse(source, Pipeline);
        foreach (var block in markdown)
            block.GetAttributes().AddProperty("data-line", block.Line.ToString());
        foreach (var link in markdown.Descendants<LinkInline>())
        {
            var url = link.GetDynamicUrl?.Invoke() ?? link.Url ?? "";
            link.GetDynamicUrl = null;
            link.Url = RewriteUrl(url, link.IsImage, file, root);
        }

        using var html = new StringWriter();
        var renderer = new HtmlRenderer(html);
        Pipeline.Setup(renderer);
        renderer.Render(markdown);
        html.Flush();
        return html.ToString();
    }

    public Document Save(string path, string expectedRevision, string source)
    {
        const string conflict = "文件已被外部修改。草稿仍在，请先复制修改内容，再放弃草稿并重新编辑。";
        var (file, root) = ResolveDocument(path);
        if (readOnlyFolder is not null && Inside(file, readOnlyFolder))
            throw new InvalidOperationException("应用内置样例为只读。");
        if (file != path)
            throw new IOException(conflict);

        using var snapshot = OpenSnapshot(file, out var revision, requireWriteAccess: true);
        if (revision != expectedRevision)
            throw new IOException(conflict);
        using var original = OpenText(snapshot);
        var previous = original.ReadToEnd();
        var encoding = original.CurrentEncoding;
        var preamble = encoding.GetPreamble();
        source = source.Replace("\r\n", "\n").Replace("\r", "\n").Replace("\n", GetLineEnding(previous));
        if (preamble.Length + encoding.GetByteCount(source) > MaxSize)
            throw new IOException("保存后的文件超过 8 MB。");

        var staged = Path.Combine(Path.GetDirectoryName(file)!, $".chisu-{Guid.NewGuid():N}.tmp");
        try
        {
            if (OperatingSystem.IsWindows())
                File.WriteAllText(staged, source, encoding);
            else
            {
                var mode = File.GetUnixFileMode(file);
                using (var output = new FileStream(staged, new FileStreamOptions
                {
                    Mode = FileMode.CreateNew, Access = FileAccess.Write, UnixCreateMode = UnixFileMode.UserRead | UnixFileMode.UserWrite,
                }))
                using (var writer = new StreamWriter(output, encoding))
                    writer.Write(source);
                File.SetUnixFileMode(staged, mode);
            }
            if (PhysicalPath(file) != file || !Inside(file, root))
                throw new IOException(conflict);
            using var latest = OpenSnapshot(file, out var latestRevision);
            if (latestRevision != revision)
                throw new IOException(conflict);
            File.Move(staged, file, overwrite: true);
        }
        finally
        {
            File.Delete(staged);
        }
        return Read(file)!;
    }

    public Document Create(string path, string source)
    {
        var fullPath = Path.GetFullPath(path);
        var folder = PhysicalPath(Path.GetDirectoryName(fullPath)!);
        var file = Path.Combine(folder, Path.GetFileName(fullPath));
        if (!IsMarkdown(file))
            throw new IOException("请选择 .md 或 .markdown 文件名。");
        if (readOnlyFolder is not null && Inside(file, readOnlyFolder))
            throw new IOException("请选择应用包以外的保存位置。");

        var encoding = new UTF8Encoding(false, true);
        if (encoding.GetByteCount(source) > MaxSize)
            throw new IOException("保存后的文件超过 8 MB。");
        var staged = Path.Combine(folder, $".chisu-{Guid.NewGuid():N}.tmp");
        try
        {
            File.WriteAllText(staged, source, encoding);
            try { File.Move(staged, file, overwrite: false); }
            catch (IOException error) when (File.Exists(file))
            {
                throw new IOException("此位置已有同名文件，请换一个文件名。", error);
            }
        }
        finally
        {
            File.Delete(staged);
        }

        files.Add(file);
        return Read(file)!;
    }

    private (string File, string Root) ResolveDocument(string path)
    {
        var file = PhysicalPath(path);
        var root = FindFolder(file);
        if (!IsMarkdown(file) || (root is null && !files.Contains(file)))
            throw new UnauthorizedAccessException("请先通过打开文件或藏笺选择这份文档。");
        return (file, root ?? Path.GetDirectoryName(file)!);
    }

    private static MemoryStream OpenSnapshot(string path, out string revision, bool requireWriteAccess = false)
    {
        var access = requireWriteAccess ? FileAccess.ReadWrite : FileAccess.Read;
        using var stream = new FileStream(path, FileMode.Open, access, FileShare.ReadWrite | FileShare.Delete);
        var length = stream.Length;
        if (length > MaxSize)
            throw new IOException("这份文档超过了 8 MB 的阅读上限。");
        var bytes = new byte[length + 1];
        var count = stream.ReadAtLeast(bytes, bytes.Length, false);
        if (count == bytes.Length)
            throw new IOException("文档正在写入，请稍后重试。");
        revision = Convert.ToHexString(SHA256.HashData(bytes.AsSpan(0, count)));
        return new MemoryStream(bytes, 0, count);
    }

    private static StreamReader OpenText(Stream content) =>
        new(content, new UTF8Encoding(false, true), detectEncodingFromByteOrderMarks: true);

    private static string GetLineEnding(string source)
    {
        var firstBreak = source.IndexOfAny(['\r', '\n']);
        if (firstBreak < 0 || source[firstBreak] == '\n')
            return "\n";
        return firstBreak + 1 < source.Length && source[firstBreak + 1] == '\n' ? "\r\n" : "\r";
    }

    public Document ReadLink(string id)
    {
        if (!links.TryGetValue(id, out var path) || !StringComparer.Ordinal.Equals(path, PhysicalPath(path)))
            throw new UnauthorizedAccessException("无法打开这份相对链接文档。");
        files.Add(path);
        return Read(path)!;
    }

    public Stream? OpenImage(string id, out string contentType)
    {
        contentType = "";
        if (!assets.TryGetValue(id, out var asset) || !Inside(PhysicalPath(asset.Path), asset.Root))
            return null;
        contentType = ImageTypes[Path.GetExtension(asset.Path)];
        return File.OpenRead(asset.Path);
    }

    private string RewriteUrl(string url, bool image, string path, string root)
    {
        const string unavailable = "chisu-blocked";
        if (!image && url.StartsWith('#'))
            return url;
        if (!image && Uri.TryCreate(url, UriKind.Absolute, out var uri) && uri.Scheme is "https" or "http")
            return uri.AbsoluteUri;
        if (path.Length == 0) return unavailable;
        var parts = url.Split('#', 2);
        var relative = Uri.UnescapeDataString(parts[0]);
        if (relative.Length == 0 || relative.Contains(':') || relative.Contains('\\') || Path.IsPathRooted(relative))
            return unavailable;

        string target;
        try
        {
            target = PhysicalPath(Path.Combine(Path.GetDirectoryName(path)!, relative));
        }
        catch (Exception error) when (error is IOException or ArgumentException or UnauthorizedAccessException)
        {
            return unavailable;
        }
        if (!Inside(target, root))
            return unavailable;

        var id = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(root + "\0" + target)));
        if (image && ImageTypes.ContainsKey(Path.GetExtension(target)))
        {
            assets[id] = (target, root);
            return "chisu://resource/" + id;
        }
        if (!image && IsMarkdown(target))
        {
            links[id] = target;
            return "chisu://document/" + id + (parts.Length == 2 ? "#" + parts[1] : "");
        }
        return unavailable;
    }

    private string? FindFolder(string path) => folders
        .Where(folder => Inside(path, folder)).MaxBy(folder => folder.Length);

    private static bool Inside(string path, string root) => path == root ||
        path.StartsWith(Path.TrimEndingDirectorySeparator(root) + (Path.EndsInDirectorySeparator(root) ? "" : "/"),
            StringComparison.Ordinal);

    private static string PhysicalPath(string path)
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
