using System.Text.Json;
using Chisu.Core;
using Photino.NET;

var resources = Path.GetFullPath(Path.Combine(AppContext.BaseDirectory, "..", "Resources"));
var frontend = Path.Combine(resources, "reader");
var bundledSamples = Path.Combine(resources, "Samples");

var json = new JsonSerializerOptions(JsonSerializerDefaults.Web);
// 将应用包的 Contents 目录设为只读，用户编辑的是应用支持目录中的样例副本。
var reader = new Reader(Path.GetDirectoryName(resources));
// 导出预览只读取打包样例，提前返回以跳过用户会话和原生窗口初始化。
if (args is ["--export-preview", var destination])
{
    reader.AddFolder(bundledSamples);
    Preview.Export(destination, reader, bundledSamples, Path.Combine(bundledSamples, "随笔", "江南小记.md"),
        Path.Combine(bundledSamples, "笔记", "读书笔记.md"), json);
    return 0;
}

var appData = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "Chisu");
var settingsPath = Path.Combine(appData, "library.json");
var settings = new SettingsStore(settingsPath, json);
var session = new LibrarySession(reader, settings, bundledSamples, appData, args);
var resourcesHandler = new ResourceHandler(reader, frontend);

using var watch = new ActiveDocumentWatcher();
var window = new PhotinoWindow()
    .SetTitle("尺素 · CHISU")
    .SetSize(1280, 850)
    .SetMinSize(650, 450)
    .SetUseOsDefaultLocation(false)
    .Center()
    .SetJavascriptClipboardAccessEnabled(true);
var bridge = new DesktopBridge(window, session, watch, json, new DraftRepository(Path.Combine(appData, "Drafts"), json));
MacDocumentEvents.Install(bridge.ReceiveExternalPaths, bridge.CanClose);
window.RegisterCustomSchemeHandler("chisu", resourcesHandler.OpenResource);
window.RegisterWebMessageReceivedHandler((_, message) => bridge.Handle(message));
window.Load(new Uri("chisu://reader/index.html"));
window.WaitForClose();
GC.KeepAlive(bridge);
return 0;
