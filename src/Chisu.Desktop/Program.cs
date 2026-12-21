using System.Diagnostics;
using System.Text.Json;
using Chisu.Core;
using Photino.NET;

var resources = Path.GetFullPath(Path.Combine(AppContext.BaseDirectory, "..", "Resources"));
var frontend = Path.Combine(resources, "reader");
var bundledSamples = Path.Combine(resources, "Samples");

var json = new JsonSerializerOptions(JsonSerializerDefaults.Web);
var reader = new Reader(Path.GetDirectoryName(resources));
if (args is ["--export-preview", var destination])
{
    reader.AddFolder(bundledSamples);
    Preview.Export(destination, reader, bundledSamples, Path.Combine(bundledSamples, "随笔", "江南小记.md"),
        Path.Combine(bundledSamples, "笔记", "读书笔记.md"), json);
    return 0;
}

var appData = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "Chisu");
var settingsPath = Path.Combine(appData, "library.json");
var launchErrors = new List<string>();
var sampleFolder = bundledSamples;
try
{
    sampleFolder = PrepareSamples(bundledSamples, Path.Combine(appData, "Samples"));
}
catch (Exception error) when (error is IOException or UnauthorizedAccessException)
{
    Console.Error.WriteLine(error);
    launchErrors.Add("无法创建可编辑的样例副本。仍可打开和编辑自己的 Markdown 文件。");
}
sampleFolder = reader.AddFolder(sampleFolder);
var samplePath = Path.Combine(sampleFolder, "随笔", "江南小记.md");
var notesPath = Path.Combine(sampleFolder, "笔记", "读书笔记.md");
var settings = LoadSettings();
var directories = new List<string>();
foreach (var path in settings.Folders ?? [])
{
    try { directories.Add(reader.AddFolder(path)); }
    catch (Exception error) when (error is IOException or UnauthorizedAccessException or ArgumentException)
    {
        Console.Error.WriteLine(error.Message);
    }
}
foreach (var path in settings.Recent ?? [])
{
    try { reader.AllowFile(MapSamplePath(path)); }
    catch (Exception error) when (error is IOException or UnauthorizedAccessException or ArgumentException)
    {
        Console.Error.WriteLine(error.Message);
    }
}

var startupPaths = args.Where(Reader.IsMarkdown).ToArray();
var startDocuments = new List<Document>();
foreach (var path in startupPaths)
{
    try { startDocuments.Add(reader.Read(reader.AllowFile(MapSamplePath(path)))!); }
    catch (Exception error) when (error is IOException or UnauthorizedAccessException or ArgumentException)
    {
        launchErrors.Add(FriendlyError(error));
    }
}

using var watch = new ActiveDocumentWatcher();
var ready = false;
var hasUnsavedDrafts = false;
var confirmedExit = false;
var pendingFiles = new List<string>();
var window = new PhotinoWindow()
    .SetTitle("尺素 · CHISU")
    .SetSize(1280, 850)
    .SetMinSize(650, 450)
    .SetUseOsDefaultLocation(false)
    .Center()
    .SetJavascriptClipboardAccessEnabled(true);
MacDocumentEvents.Install(ReceiveExternalPaths, CanClose);
window.RegisterCustomSchemeHandler("chisu", OpenResource);
window.RegisterWebMessageReceivedHandler((_, message) =>
{
    if (message.Length > 49 * 1024 * 1024)
        return;

    int id = 0;
    try
    {
        using var request = JsonDocument.Parse(message);
        var root = request.RootElement;
        id = root.GetProperty("id").GetInt32();
        var command = root.GetProperty("command").GetString();
        if (message.Length > 1024 * 1024 && command is not ("saveDocument" or "chooseSaveDocument" or "previewDraft"))
            throw new InvalidOperationException("请求内容过大。");
        var value = root.TryGetProperty("value", out var argument) ? argument : default;
        object? result = command switch
        {
            "initialize" => Initialize(),
            "ready" => DeliverPendingFiles(),
            "chooseFiles" => ReadFiles(window.ShowOpenFile("打开 Markdown", multiSelect: true,
                filters: [("Markdown", ["md", "markdown"])])),
            "chooseFolder" => window.ShowOpenFolder("添加文件夹到藏笺").Select(reader.AddFolder).FirstOrDefault(),
            "paste" => MacDocumentEvents.ChisuPaste(),
            "trash" => Trash(value),
            "list" => reader.List(value.GetString()!),
            "read" => reader.Read(MapSamplePath(value.GetString()!)),
            "readLink" => reader.ReadLink(value.GetString()!),
            "watch" => watch.SetPath(value.GetString()),
            "refresh" => Refresh(value),
            "save" => Save(value),
            "previewDraft" => reader.PreviewDraft(value.GetProperty("path").GetString(), value.GetProperty("source").GetString()!),
            "saveDocument" => SaveDocument(value),
            "chooseSaveDocument" => ChooseSaveDocument(value),
            "draftsChanged" => SetDraftStatus(value.GetBoolean()),
            "confirmExit" => null,
            "externalLink" => OpenLink(value.GetString()),
            _ => throw new InvalidOperationException("无法识别该操作。"),
        };
        Send(new { id, result });
        if (command == "confirmExit")
        {
            confirmedExit = true;
            window.Close();
        }
    }
    catch (Exception error)
    {
        Console.Error.WriteLine(error);
        Send(new { id, error = FriendlyError(error) });
    }
});
window.Load(new Uri("chisu://reader/index.html"));
window.WaitForClose();
return 0;

static string PrepareSamples(string source, string destination)
{
    if (Directory.Exists(destination))
        return destination;

    Directory.CreateDirectory(Path.GetDirectoryName(destination)!);
    var staging = destination + "." + Guid.NewGuid().ToString("N");
    Directory.CreateDirectory(staging);
    try
    {
        foreach (var file in Directory.EnumerateFiles(source, "*", SearchOption.AllDirectories))
        {
            var copy = Path.Combine(staging, Path.GetRelativePath(source, file));
            Directory.CreateDirectory(Path.GetDirectoryName(copy)!);
            File.Copy(file, copy);
        }

        try { Directory.Move(staging, destination); }
        catch (IOException) when (Directory.Exists(destination))
        {
            // Another instance completed the initial copy first.
        }
        return destination;
    }
    finally
    {
        if (Directory.Exists(staging))
            Directory.Delete(staging, recursive: true);
    }
}

string MapSamplePath(string path)
{
    var fullPath = Path.GetFullPath(path);
    return fullPath.StartsWith(bundledSamples + Path.DirectorySeparatorChar, StringComparison.Ordinal)
        ? Path.Combine(sampleFolder, Path.GetRelativePath(bundledSamples, fullPath))
        : fullPath;
}

Settings LoadSettings()
{
    try
    {
        return JsonSerializer.Deserialize<Settings>(File.ReadAllText(settingsPath), json) ?? new();
    }
    catch (Exception error) when (error is IOException or UnauthorizedAccessException or JsonException)
    {
        return new();
    }
}

object? Trash(JsonElement value)
{
    var entry = value.Deserialize<ShelfEntry>(json) ?? throw new InvalidOperationException("请选择藏笺项目。");
    if (entry.Path == sampleFolder || sampleFolder.StartsWith(entry.Path + "/", StringComparison.Ordinal))
        throw new InvalidOperationException("无法删除尺素数据目录。");
    reader.Trash(entry, MacDocumentEvents.ChisuTrashItem);
    return null;
}

object? Save(JsonElement value)
{
    var updated = value.Deserialize<Settings>(json) ?? new();
    Directory.CreateDirectory(Path.GetDirectoryName(settingsPath)!);
    var staging = settingsPath + "." + Environment.ProcessId + ".tmp";
    try
    {
        File.WriteAllText(staging, JsonSerializer.Serialize(updated, json));
        File.Move(staging, settingsPath, overwrite: true);
    }
    finally
    {
        File.Delete(staging);
    }
    return null;
}

Document[] ReadFiles(IEnumerable<string> paths)
{
    var documents = new List<Document>();
    var errors = new List<string>();
    foreach (var path in paths.Distinct(StringComparer.Ordinal))
    {
        try { documents.Add(reader.Read(reader.AllowFile(MapSamplePath(path)))!); }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or ArgumentException)
        {
            errors.Add(FriendlyError(error));
        }
    }
    if (errors.Count > 0)
        Send(new { eventName = "notice", text = string.Join(" ", errors) });
    return documents.ToArray();
}

object Initialize()
{
    if (pendingFiles.Count > 0)
    {
        startDocuments.AddRange(ReadFiles(pendingFiles));
        pendingFiles.Clear();
    }
    return new { sampleFolder, samplePath, notesPath, settings, directories, startDocuments, launchErrors };
}

object? DeliverPendingFiles()
{
    ready = true;
    if (pendingFiles.Count > 0)
    {
        OpenExternalDocuments(pendingFiles);
        pendingFiles.Clear();
    }
    return null;
}

void ReceiveExternalPaths(string[] paths)
{
    if (!ready)
        pendingFiles.AddRange(paths);
    else
        OpenExternalDocuments(paths);
}

void OpenExternalDocuments(IEnumerable<string> paths)
{
    try { Send(new { eventName = "open", documents = ReadFiles(paths) }); }
    catch (Exception error) { Console.Error.WriteLine(error); }
}

Document? Refresh(JsonElement value)
{
    var path = value.GetProperty("path").GetString()!;
    if (!watch.ShouldRead(path))
        return null;
    try { return reader.Read(path, value.GetProperty("revision").GetString()); }
    catch (IOException) { watch.Retry(); throw; }
    catch (UnauthorizedAccessException) { watch.Retry(); throw; }
}

object? SetDraftStatus(bool dirty)
{
    hasUnsavedDrafts = dirty;
    return null;
}

Document SaveDocument(JsonElement value)
{
    try
    {
        return reader.Save(value.GetProperty("path").GetString()!,
            value.GetProperty("revision").GetString()!, value.GetProperty("source").GetString()!);
    }
    catch (UnauthorizedAccessException error)
    {
        throw new IOException("没有权限修改此文件或其所在的文件夹。", error);
    }
}

Document? ChooseSaveDocument(JsonElement value)
{
    var source = value.GetString()!;
    var path = window.ShowSaveFile("保存 Markdown 文档",
        Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments),
        filters: [("Markdown", ["md", "markdown"])]);
    if (string.IsNullOrWhiteSpace(path))
        return null;
    return reader.Create(Reader.IsMarkdown(path) ? path : path + ".md", source);
}

bool CanClose()
{
    if (confirmedExit || !hasUnsavedDrafts)
        return true;
    Send(new { eventName = "exitRequested" });
    return false;
}

void Send(object payload) => window.SendWebMessage(JsonSerializer.Serialize(payload, json));

static object? OpenLink(string? address)
{
    if (!Uri.TryCreate(address, UriKind.Absolute, out var uri) || uri.Scheme is not ("http" or "https"))
        throw new InvalidOperationException("只可在默认浏览器打开网页链接。");
    Process.Start(new ProcessStartInfo("/usr/bin/open") { ArgumentList = { uri.AbsoluteUri } })?.Dispose();
    return null;
}

Stream? OpenResource(object _, string __, string address, out string contentType)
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

static string FriendlyError(Exception error) => error switch
{
    FileNotFoundException or DirectoryNotFoundException => "找不到文件或文件夹，可能已移动或正在被替换。",
    UnauthorizedAccessException => "没有权限读取此文件。请从藏笺或「打开文件」重新选择。",
    System.Text.DecoderFallbackException => "无法读取此文档的编码。请保存为 UTF-8 后重试。",
    System.Text.EncoderFallbackException => "当前文件编码无法保存这次修改。",
    IOException or InvalidOperationException => error.Message,
    _ => "此操作未能完成，请重试。",
};

internal sealed record Settings(string[]? Folders = null, string[]? Recent = null, JsonElement? Preferences = null);
