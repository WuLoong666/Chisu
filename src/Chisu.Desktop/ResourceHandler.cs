using Chisu.Core;

/// <summary>仅向 WebView 提供打包的前端文件与已登记的图片。</summary>
internal sealed class ResourceHandler(Reader reader, string frontend)
{
    public Stream? OpenResource(object _, string __, string address, out string contentType)
    {
        contentType = "";
        if (!Uri.TryCreate(address, UriKind.Absolute, out var uri))
            return null;
        try
        {
            if (uri.Host == "resource")
                return reader.OpenImage(uri.AbsolutePath.TrimStart('/'), out contentType);
            if (uri.Host != "reader")
                return null;

            // 前端静态文件按完整路径匹配白名单，只有匹配成功才拼接磁盘路径。
            contentType = uri.AbsolutePath switch
            {
                "/index.html" => "text/html",
                "/reader.css" => "text/css",
                "/reader.js" => "text/javascript",
                _ => "",
            };
            return contentType.Length == 0 ? null :
                File.OpenRead(Path.Combine(frontend, uri.AbsolutePath.TrimStart('/')));
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException)
        {
            return null;
        }
    }
}
