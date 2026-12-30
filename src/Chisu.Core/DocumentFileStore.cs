using System.Security.Cryptography;
using System.Text;
using static Chisu.Core.DocumentLibrary;
using static Chisu.Core.DocumentText;

namespace Chisu.Core;

/// <summary>负责读取快照、版本核对和同目录暂存写入。</summary>
internal sealed class DocumentFileStore(DocumentLibrary library, MarkdownRenderer renderer)
{
    private const int MaxSize = 8 * 1024 * 1024;

    public Document? Read(string path, string? previousRevision = null)
    {
        var (file, root) = library.ResolveDocument(path);
        using var content = OpenSnapshot(file, out var revision);
        if (revision == previousRevision)
            return null;

        return DecodeDocument(content, file, root, revision);
    }

    private Document DecodeDocument(MemoryStream content, string file, string root, string revision)
    {
        using var reader = OpenText(content);
        var source = reader.ReadToEnd();
        return new Document(file, Path.GetFileName(file), renderer.Render(source, file, root), revision, reader.CurrentEncoding.WebName, source,
            !library.IsReadOnly(file));
    }

    /// <summary>暂存文件通过解码和渲染后，再次检查磁盘版本并替换原件。</summary>
    public Document Save(string path, string expectedRevision, string source)
    {
        const string conflict = "文件已被外部修改。草稿仍在，请先复制修改内容，再放弃草稿并重新编辑。";
        var (file, root) = library.ResolveDocument(path);
        if (library.IsReadOnly(file))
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
        source = RestoreLineEndings(previous, source);
        if (preamble.Length + encoding.GetByteCount(source) > MaxSize)
            throw new IOException("保存后的文件超过 8 MB。");

        var staged = Path.Combine(Path.GetDirectoryName(file)!, $".chisu-{Guid.NewGuid():N}.tmp");
        try
        {
            if (OperatingSystem.IsWindows())
                File.WriteAllText(staged, source, encoding);
            else
            {
                // 暂存文件先限制为当前用户可读写，写完后再恢复原文件的权限位。
                var mode = File.GetUnixFileMode(file);
                using (var output = new FileStream(staged, new FileStreamOptions
                {
                    Mode = FileMode.CreateNew, Access = FileAccess.Write, UnixCreateMode = UnixFileMode.UserRead | UnixFileMode.UserWrite,
                }))
                using (var writer = new StreamWriter(output, encoding))
                    writer.Write(source);
                File.SetUnixFileMode(staged, mode);
            }
            // 先验证暂存内容能否解码和渲染，避免替换原件后才发现错误。
            using var pending = OpenSnapshot(staged, out var nextRevision);
            var document = DecodeDocument(pending, file, root, nextRevision);
            if (PhysicalPath(file) != file || !Inside(file, root))
                throw new IOException(conflict);
            // 暂存期间其他编辑器也可能写入。再次核对版本可缩小冲突窗口，但不等同于锁定文件。
            using var latest = OpenSnapshot(file, out var latestRevision);
            if (latestRevision != revision)
                throw new IOException(conflict);
            File.Move(staged, file, overwrite: true);
            return document;
        }
        finally
        {
            File.Delete(staged);
        }
    }

    public Document Create(string path, string source, IReadOnlyCollection<string>? openPaths)
    {
        var fullPath = Path.GetFullPath(path);
        var folder = PhysicalPath(Path.GetDirectoryName(fullPath)!);
        var file = Path.Combine(folder, Path.GetFileName(fullPath));
        // 磁盘原件可能已被移走，但旧标签仍以该物理路径保存草稿。
        if (openPaths?.Contains(file, StringComparer.Ordinal) == true)
            throw new IOException("这个路径已在标签中打开，请选择其他保存位置。");
        if (!IsMarkdown(file))
            throw new IOException("请选择 .md 或 .markdown 文件名。");
        if (library.IsReadOnly(file))
            throw new IOException("请选择应用包以外的保存位置。");

        var encoding = new UTF8Encoding(false, true);
        if (encoding.GetByteCount(source) > MaxSize)
            throw new IOException("保存后的文件超过 8 MB。");
        var staged = Path.Combine(folder, $".chisu-{Guid.NewGuid():N}.tmp");
        try
        {
            File.WriteAllText(staged, source, encoding);
            using var pending = OpenSnapshot(staged, out var revision);
            var document = DecodeDocument(pending, file, library.FindFolder(file) ?? folder, revision);
            // 直接在移动时禁止覆盖，防止检查重名后又有其他程序创建同名文件。
            try { File.Move(staged, file, overwrite: false); }
            catch (IOException error) when (File.Exists(file))
            {
                throw new IOException("此位置已有同名文件，请换一个文件名。", error);
            }
            library.RegisterCreatedFile(file);
            return document;
        }
        finally
        {
            File.Delete(staged);
        }
    }

    internal static MemoryStream OpenSnapshot(string path, out string revision, bool requireWriteAccess = false)
    {
        var access = requireWriteAccess ? FileAccess.ReadWrite : FileAccess.Read;
        using var stream = new FileStream(path, FileMode.Open, access, FileShare.ReadWrite | FileShare.Delete);
        var length = stream.Length;
        if (length > MaxSize)
            throw new IOException("这份文档超过了 8 MB 的阅读上限。");
        // 多读一个字节，用于发现获取长度后文件仍在增长的情况。
        var bytes = new byte[length + 1];
        var count = stream.ReadAtLeast(bytes, bytes.Length, false);
        if (count == bytes.Length)
            throw new IOException("文档正在写入，请稍后重试。");
        // 版本和解码器使用同一份原始字节，只有编码或换行发生变化也能识别。
        revision = Convert.ToHexString(SHA256.HashData(bytes.AsSpan(0, count)));
        return new MemoryStream(bytes, 0, count);
    }
}
