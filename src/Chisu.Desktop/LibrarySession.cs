using Chisu.Core;

/// <summary>持有单次运行的藏笺状态，恢复目录及文件授权，合并启动时收到的文件。</summary>
internal sealed class LibrarySession
{
    public Reader Reader { get; }
    private readonly SettingsStore store;
    private readonly Settings settings;
    private readonly string bundledSamples;
    private readonly string sampleFolder;
    public string SampleFolder => sampleFolder;
    private readonly List<string> launchErrors = new();
    private readonly List<string> directories = new();
    private readonly List<Document> startDocuments = new();
    private readonly HashSet<string> offlineFolders = new(StringComparer.Ordinal);
    private readonly HashSet<string> offlineFiles = new(StringComparer.Ordinal);

    public LibrarySession(Reader reader, SettingsStore store, string bundledSamples, string appData, string[] args)
    {
        Reader = reader;
        this.store = store;
        this.bundledSamples = bundledSamples;
        sampleFolder = Reader.AddFolder(SampleLibrary.Prepare(bundledSamples, appData, launchErrors));
        settings = store.Load(launchErrors);
        RestoreAccess();
        startDocuments.AddRange(ReadFiles(args.Where(Reader.IsMarkdown), launchErrors));
    }

    private void RestoreAccess()
    {
        foreach (var path in settings.Folders ?? [])
        {
            try { directories.Add(Reader.AddFolder(path)); }
            catch (Exception error) when (error is IOException or UnauthorizedAccessException or ArgumentException)
            {
                Console.Error.WriteLine(error.Message);
                if (Path.IsPathFullyQualified(path) && offlineFolders.Add(path)) directories.Add(path);
            }
        }
        foreach (var path in settings.Recent ?? [])
        {
            try { Reader.AllowFile(MapSamplePath(path)); }
            catch (Exception error) when (error is IOException or UnauthorizedAccessException or ArgumentException)
            {
                Console.Error.WriteLine(error.Message);
                if (Path.IsPathFullyQualified(path)) offlineFiles.Add(path);
            }
        }
    }

    private string MapSamplePath(string path) => SampleLibrary.MapSamplePath(path, bundledSamples, sampleFolder);

    public StartupState Initialize(IEnumerable<string> pendingFiles)
    {
        startDocuments.AddRange(ReadFiles(pendingFiles, launchErrors));
        var samplePath = Path.Combine(sampleFolder, "随笔", "江南小记.md");
        var notesPath = Path.Combine(sampleFolder, "笔记", "读书笔记.md");
        return new StartupState(sampleFolder, samplePath, notesPath, settings, store.IsBlocked,
            directories, startDocuments, launchErrors);
    }

    public void Save(Settings updated) => store.Save(updated);

    // 只对上次会话中暂时离线的路径重试授权，避免普通读取请求自行扩大访问范围。
    public ShelfEntry[] ListFolder(string path)
    {
        if (offlineFolders.Contains(path))
        {
            Reader.AddFolder(path);
            offlineFolders.Remove(path);
        }
        return Reader.List(path);
    }

    public Document? ReadDocument(string path)
    {
        var file = MapSamplePath(path);
        if (offlineFiles.Contains(path))
        {
            Reader.AllowFile(file);
            offlineFiles.Remove(path);
        }
        return Reader.Read(file);
    }

    public void Trash(ShelfEntry entry, Func<string, bool> moveToTrash)
    {
        if (entry.Path == sampleFolder || sampleFolder.StartsWith(entry.Path + "/", StringComparison.Ordinal))
            throw new InvalidOperationException("无法删除尺素数据目录。");
        Reader.Trash(entry, moveToTrash);
    }

    /// <summary>逐份打开文档并收集错误，使单个文件失效时其余文档仍能打开。</summary>
    public Document[] ReadFiles(IEnumerable<string> paths, List<string> errors)
    {
        var documents = new List<Document>();
        foreach (var path in paths.Distinct(StringComparer.Ordinal))
        {
            try { documents.Add(Reader.Read(Reader.AllowFile(MapSamplePath(path)))!); }
            catch (Exception error) when (error is IOException or UnauthorizedAccessException or ArgumentException)
            {
                errors.Add(DesktopErrors.FriendlyError(error));
            }
        }
        return documents.ToArray();
    }
}

internal sealed record StartupState(string SampleFolder, string SamplePath, string NotesPath,
    Settings Settings, bool SettingsBlocked, IReadOnlyList<string> Directories,
    IReadOnlyList<Document> StartDocuments, IReadOnlyList<string> LaunchErrors);
