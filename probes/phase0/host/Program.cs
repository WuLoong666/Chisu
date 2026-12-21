using System.Text.Json;
using Markdig;
using Photino.NET;

var basePath = AppContext.BaseDirectory;
var readerPath = Path.Combine(basePath, "..", "Resources", "reader");
var samplePath = Path.Combine(basePath, "..", "Resources", "Sample.md");

if (!File.Exists(Path.Combine(readerPath, "index.html")) || !File.Exists(samplePath))
{
    Console.Error.WriteLine("请通过 Phase 0 打包脚本生成并启动应用。");
    return 1;
}

var pipeline = new MarkdownPipelineBuilder()
    .UsePipeTables()
    .DisableHtml()
    .Build();

var response = JsonSerializer.Serialize(new
{
    html = Markdown.ToHtml(File.ReadAllText(samplePath), pipeline),
    arguments = args,
});

var window = new PhotinoWindow();
window.SetTitle("尺素 · Phase 0");
window.RegisterCustomSchemeHandler("chisu", ReadReaderAsset);
window.RegisterWebMessageReceivedHandler((_, message) =>
{
    if (message == "load-sample")
    {
        window.SendWebMessage(response);
        Console.WriteLine("Phase 0: received load-sample and sent Markdown HTML.");
    }
});
window.Load(new Uri("chisu://reader/index.html"));
window.WaitForClose();
return 0;

Stream? ReadReaderAsset(object _, string __, string url, out string contentType)
{
    contentType = "";
    if (!Uri.TryCreate(url, UriKind.Absolute, out var uri) || uri.Host != "reader")
    {
        return null;
    }

    contentType = uri.AbsolutePath switch
    {
        "/index.html" => "text/html",
        "/reader.js" => "text/javascript",
        "/reader.css" => "text/css",
        "/sample.svg" => "image/svg+xml",
        _ => "",
    };

    return contentType.Length == 0
        ? null
        : File.OpenRead(Path.Combine(readerPath, uri.AbsolutePath[1..]));
}
