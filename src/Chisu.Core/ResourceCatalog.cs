using System.Collections.Concurrent;
using System.Security.Cryptography;
using System.Text;
using static Chisu.Core.DocumentLibrary;

namespace Chisu.Core;

/// <summary>将相对链接与图片映射为会话资源，并在打开资源时重新检查路径。</summary>
internal sealed class ResourceCatalog
{
    private static readonly Dictionary<string, string> ImageTypes = new(StringComparer.OrdinalIgnoreCase)
    {
        [".png"] = "image/png", [".jpg"] = "image/jpeg", [".jpeg"] = "image/jpeg",
        [".webp"] = "image/webp", [".gif"] = "image/gif", [".avif"] = "image/avif",
    };

    private readonly ConcurrentDictionary<string, (string Path, string Root)> assets = new();
    private readonly ConcurrentDictionary<string, string> links = new();

    public string ResolveLink(string id)
    {
        if (!links.TryGetValue(id, out var path) || !StringComparer.Ordinal.Equals(path, PhysicalPath(path)))
            throw new UnauthorizedAccessException("无法打开这份相对链接文档。");
        return path;
    }

    public Stream? OpenImage(string id, out string contentType)
    {
        contentType = "";
        // 渲染与加载图片之间，路径可能被换成符号链接，打开前再次检查实际目标。
        if (!assets.TryGetValue(id, out var asset) || !Inside(PhysicalPath(asset.Path), asset.Root))
            return null;
        contentType = ImageTypes[Path.GetExtension(asset.Path)];
        return File.OpenRead(asset.Path);
    }

    /// <summary>保留页内锚点和网页链接，本地资源通过目录检查后登记，其他地址统一标记为不可用。</summary>
    public string RewriteUrl(string url, bool image, string path, string root)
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
}
