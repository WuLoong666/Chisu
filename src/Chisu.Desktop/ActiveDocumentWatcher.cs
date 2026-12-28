/// <summary>只监听当前文档。文件事件仅更新时间戳，实际读取由桌面端响应刷新请求时触发。</summary>
internal sealed class ActiveDocumentWatcher : IDisposable
{
    private FileSystemWatcher? watcher;
    private string? activePath;
    private long lastEvent;
    private long lastRead;

    public object? SetPath(string? path)
    {
        if (path == activePath)
            return null;
        Dispose();
        activePath = path;
        lastRead = 0;
        if (path is null || !Directory.Exists(Path.GetDirectoryName(path)))
            return null;

        watcher = new FileSystemWatcher(Path.GetDirectoryName(path)!, Path.GetFileName(path));
        watcher.Changed += (_, _) => Retry();
        watcher.Created += (_, _) => Retry();
        watcher.Deleted += (_, _) => Retry();
        watcher.Renamed += (_, _) => Retry();
        watcher.Error += (_, _) => Retry();
        watcher.EnableRaisingEvents = true;
        return null;
    }

    public bool ShouldRead(string path)
    {
        if (path != activePath)
            return false;

        var now = Environment.TickCount64;
        var updated = Interlocked.Read(ref lastEvent);
        // 一次保存可能连续触发创建、重命名和修改事件，等最后一次事件过去 300 毫秒再读。
        if (now - updated < 300)
            return false;
        // 若目录被替换，监听器可能漏报。即使没有事件，距上次读取满 5 秒后也允许复查。
        if (updated <= lastRead && now - lastRead < 5000)
            return false;
        lastRead = now;
        return true;
    }

    public void Retry() => Interlocked.Exchange(ref lastEvent, Environment.TickCount64);

    public void Dispose()
    {
        watcher?.Dispose();
        watcher = null;
    }
}
