using System.Text.Json;
using System.Text.RegularExpressions;
using Chisu.Core;

/// <summary>导出离线预览所需的目录、文档和链接索引，并将会话图片地址替换为本地相对路径。</summary>
internal static class Preview
{
    internal static void Export(string destination, Reader reader, string sampleFolder, string samplePath, string notesPath,
        JsonSerializerOptions json)
    {
        Directory.CreateDirectory(destination);
        var directories = new Dictionary<string, ShelfEntry[]>();
        var documents = new Dictionary<string, Document>();
        var links = new Dictionary<string, string>();
        var queue = new Queue<string>([sampleFolder]);
        while (queue.TryDequeue(out var folder))
        {
            var entries = reader.List(folder);
            directories.Add(folder, entries);
            foreach (var entry in entries)
            {
                if (entry.Directory)
                {
                    queue.Enqueue(entry.Path);
                    continue;
                }

                var document = reader.Read(entry.Path)!;
                foreach (Match match in Regex.Matches(document.Html, "chisu://document/([A-F0-9]{64})"))
                {
                    var id = match.Groups[1].Value;
                    links[id] = reader.ReadLink(id).Path;
                }
                var html = Regex.Replace(document.Html, "chisu://resource/([A-F0-9]{64})", match =>
                {
                    var id = match.Groups[1].Value;
                    using var image = reader.OpenImage(id, out _);
                    if (image is null)
                        return "chisu-blocked";
                    var name = id + ".jpg";
                    using var output = File.Create(Path.Combine(destination, name));
                    image.CopyTo(output);
                    return "./" + name;
                });
                documents.Add(entry.Path, document with { Html = html });
            }
        }
        File.WriteAllText(Path.Combine(destination, "preview.json"), JsonSerializer.Serialize(new
        {
            sampleFolder, samplePath, notesPath, directories, documents, links,
        }, json));
    }
}
