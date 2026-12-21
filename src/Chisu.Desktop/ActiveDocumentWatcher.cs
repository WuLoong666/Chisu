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
        if (now - updated < 300)
            return false;
        // A periodic read also catches saves when an editor replaces the containing directory.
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
