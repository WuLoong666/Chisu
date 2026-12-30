using System.Diagnostics;
using System.Text.Json;
using Chisu.Core;
using Photino.NET;

/// <summary>负责 Photino 消息收发、系统文件事件排队和退出确认。</summary>
internal sealed class DesktopBridge
{
    private readonly PhotinoWindow window;
    private readonly LibrarySession session;
    private readonly Reader reader;
    private readonly DraftRepository drafts;
    private readonly ActiveDocumentWatcher watch;
    private readonly JsonSerializerOptions json;
    // 保持原生异步回调存活，直到窗口的消息循环结束。
    private readonly MacDocumentEvents.DefaultReply defaultReply;
    private readonly List<string> pendingFiles = new();
    private bool ready;
    private bool hasUnsavedDrafts;
    private bool confirmedExit;

    public DesktopBridge(PhotinoWindow window, LibrarySession session, ActiveDocumentWatcher watch, JsonSerializerOptions json, DraftRepository drafts)
    {
        this.window = window;
        this.session = session;
        reader = session.Reader;
        this.watch = watch;
        this.json = json;
        this.drafts = drafts;
        defaultReply = OnDefaultReply;
    }

    private void OnDefaultReply(int id, int enabled, string message)
    {
        try { Send(new { id, result = new { enabled, message } }); }
        catch (Exception error) { Console.Error.WriteLine(error.Message); }
    }

    /// <summary>按请求编号回复。默认应用切换通过 AppKit 的异步回调单独回复。</summary>
    public void Handle(string message)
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
            if (message.Length > 1024 * 1024 && command is not ("saveDocument" or "chooseSaveDocument" or "previewDraft" or "cacheDraft"))
                throw new InvalidOperationException("请求内容过大。");
            var value = root.TryGetProperty("value", out var argument) ? argument : default;
            if (command is "markdownDefault" or "chooseMarkdownDefault")
            {
                var action = command == "markdownDefault" ? -1 : value.GetBoolean() ? 1 : 0;
                MacDocumentEvents.ChisuMarkdownDefault(id, action, defaultReply);
                return;
            }
            object? result = command switch
            {
                "searchShelf" => StartSearch(Parse<SearchRequest>(value)),
                "searchPage" => SearchPageFor(value.GetInt32()),
                "cancelSearch" => CancelSearch(),
                "listDrafts" => drafts.List(),
                "cacheDraft" => drafts.Save(Parse<DraftWrite>(value)),
                "readDraft" => drafts.Read(value.GetString()!),
                "deleteDraft" => drafts.Remove(value.GetString()!),
                "initialize" => Initialize(),
                "ready" => DeliverPendingFiles(),
                "chooseFiles" => ReadFiles(window.ShowOpenFile("打开 Markdown", multiSelect: true,
                    filters: [("Markdown", ["md", "markdown"])])),
                "chooseFolder" => window.ShowOpenFolder("添加文件夹到藏笺").Select(reader.AddFolder).FirstOrDefault(),
                "paste" => MacDocumentEvents.ChisuPaste(),
                "trash" => Trash(value),
                "list" => session.ListFolder(value.GetString()!),
                "read" => session.ReadDocument(value.GetString()!),
                "readLink" => reader.ReadLink(value.GetString()!),
                "watch" => watch.SetPath(value.GetString()),
                "refresh" => Refresh(Parse<RefreshRequest>(value)),
                "save" => Save(value),
                "previewDraft" => PreviewDraft(Parse<PreviewRequest>(value)),
                "saveDocument" => SaveDocument(Parse<SaveRequest>(value)),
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
            Send(new { id, error = DesktopErrors.FriendlyError(error) });
        }
    }

    // WebView 在主线程轮询完成状态，不从后台线程访问 Photino 窗口。
    private sealed record SearchRequest(string Term, string[] Folders);
    private CancellationTokenSource? searchCancellation;
    private Task<SearchPage>? searchTask;
    private int searchId;

    private object? CancelSearch()
    {
        searchCancellation?.Cancel();
        searchCancellation?.Dispose();
        searchCancellation = null;
        searchTask = null;
        return null;
    }

    private int StartSearch(SearchRequest query)
    {
        CancelSearch();
        searchCancellation = new();
        searchTask = reader.SearchAsync([session.SampleFolder, .. query.Folders], query.Term, searchCancellation.Token);
        return ++searchId;
    }

    private SearchPage? SearchPageFor(int id)
    {
        if (id != searchId || searchTask is null) throw new IOException("检索已取消。");
        if (!searchTask.IsCompleted) return null;
        try { return searchTask.GetAwaiter().GetResult(); }
        finally { CancelSearch(); }
    }

    private T Parse<T>(JsonElement value) where T : class =>
        value.Deserialize<T>(json) ?? throw new JsonException("请求缺少参数。");

    private object? Save(JsonElement value)
    {
        session.Save(Parse<Settings>(value));
        return null;
    }

    private object? Trash(JsonElement value)
    {
        session.Trash(Parse<ShelfEntry>(value), MacDocumentEvents.ChisuTrashItem);
        return null;
    }

    private Document[] ReadFiles(IEnumerable<string> paths)
    {
        var errors = new List<string>();
        var documents = session.ReadFiles(paths, errors);
        if (errors.Count > 0)
            Send(new { eventName = "notice", text = string.Join(" ", errors) });
        return documents;
    }

    // 首次响应带上此前收到的文件。前端完成初始化之前，新到的文件仍需排队。
    private StartupState Initialize()
    {
        var result = session.Initialize(pendingFiles);
        pendingFiles.Clear();
        return result;
    }

    // 前端已能接收事件，补发初始化响应之后积累的文件。
    private object? DeliverPendingFiles()
    {
        ready = true;
        if (pendingFiles.Count > 0)
        {
            OpenExternalDocuments(pendingFiles);
            pendingFiles.Clear();
        }
        return null;
    }

    public void ReceiveExternalPaths(string[] paths)
    {
        if (!ready)
            pendingFiles.AddRange(paths);
        else
            OpenExternalDocuments(paths);
    }

    private void OpenExternalDocuments(IEnumerable<string> paths)
    {
        try { Send(new { eventName = "open", documents = ReadFiles(paths) }); }
        catch (Exception error) { Console.Error.WriteLine(error); }
    }

    private sealed record RefreshRequest(string Path, string? Revision);
    private sealed record SaveRequest(string Path, string Revision, string Source);
    private sealed record PreviewRequest(string? Path, string Source);

    /// <summary>仅在监听器允许时读取。返回 null 表示本次无需更新界面，读取失败则安排重试。</summary>
    private Document? Refresh(RefreshRequest request)
    {
        var path = request.Path;
        if (!watch.ShouldRead(path))
            return null;
        try { return reader.Read(path, request.Revision); }
        catch (IOException) { watch.Retry(); throw; }
        catch (UnauthorizedAccessException) { watch.Retry(); throw; }
    }

    private object? SetDraftStatus(bool dirty)
    {
        hasUnsavedDrafts = dirty;
        return null;
    }

    private string PreviewDraft(PreviewRequest request) => reader.PreviewDraft(request.Path, request.Source);

    private Document SaveDocument(SaveRequest request)
    {
        try
        {
            return reader.Save(request.Path, request.Revision, request.Source);
        }
        catch (UnauthorizedAccessException error)
        {
            throw new IOException("没有权限修改此文件或其所在的文件夹。", error);
        }
    }

    private sealed record CreateRequest(string Source, string[] OpenPaths);

    private Document? ChooseSaveDocument(JsonElement value)
    {
        var draft = Parse<CreateRequest>(value);
        if (draft.OpenPaths is null || draft.Source is null) throw new JsonException();
        var path = window.ShowSaveFile("保存 Markdown 文档",
            Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments),
            filters: [("Markdown", ["md", "markdown"])]);
        if (string.IsNullOrWhiteSpace(path))
            return null;
        return reader.Create(Reader.IsMarkdown(path) ? path : path + ".md", draft.Source, draft.OpenPaths);
    }

    /// <summary>界面就绪后先拦截关闭请求，等前端处理草稿并确认退出，再放行后续关闭操作。</summary>
    public bool CanClose()
    {
        if (confirmedExit || (!ready && !hasUnsavedDrafts))
            return true;
        Send(new { eventName = "exitRequested" });
        return false;
    }

    private void Send(object payload) => window.SendWebMessage(JsonSerializer.Serialize(payload, json));

    private static object? OpenLink(string? address)
    {
        if (!Uri.TryCreate(address, UriKind.Absolute, out var uri) || uri.Scheme is not ("http" or "https"))
            throw new InvalidOperationException("只可在默认浏览器打开网页链接。");
        Process.Start(new ProcessStartInfo("/usr/bin/open") { ArgumentList = { uri.AbsoluteUri } })?.Dispose();
        return null;
    }
}
