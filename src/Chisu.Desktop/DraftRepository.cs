using System.Text.Json;

internal sealed record DraftInfo(string Id, string? Path, string Name, string Revision, DateTime SavedAt);
internal sealed record DraftSnapshot(DraftInfo Info, string Text);
internal sealed record DraftWrite(string Id, string? Path, string Name, string Revision, string Text);

/// <summary>草稿只写入应用私有目录。原路径仅供恢复时匹配，不作为写入或授权依据。</summary>
internal sealed class DraftRepository(string directory, JsonSerializerOptions json)
{
    private string FileFor(string id)
    {
        if (!Guid.TryParseExact(id, "N", out var key)) throw new IOException("无效的草稿编号。");
        return Path.Combine(directory, key.ToString("N") + ".json");
    }

    public object? Save(DraftWrite draft)
    {
        var file = FileFor(draft.Id);
        var info = new DraftInfo(draft.Id, draft.Path, draft.Name, draft.Revision, DateTime.UtcNow);
        if (OperatingSystem.IsWindows()) Directory.CreateDirectory(directory);
        else Directory.CreateDirectory(directory, UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute);
        var temp = file + "." + Guid.NewGuid().ToString("N") + ".tmp";
        try
        {
            using (var stream = new FileStream(temp, FileMode.CreateNew, FileAccess.Write, FileShare.None))
            {
                JsonSerializer.Serialize(stream, new DraftSnapshot(info, draft.Text), json);
                stream.Flush(true);
            }
            File.Move(temp, file, true);
            return null;
        }
        finally { File.Delete(temp); }
    }

    public DraftSnapshot Read(string id)
    {
        using var stream = File.OpenRead(FileFor(id));
        var draft = JsonSerializer.Deserialize<DraftSnapshot>(stream, json);
        if (draft?.Info?.Id != id || draft.Text is null || draft.Info.Name is null || draft.Info.Revision is null)
            throw new JsonException();
        return draft;
    }

    public object List()
    {
        var items = new List<DraftInfo>();
        int skipped = 0;
        if (Directory.Exists(directory))
            foreach (var file in Directory.EnumerateFiles(directory, "*.json"))
            {
                try { items.Add(Read(Path.GetFileNameWithoutExtension(file)).Info); }
                catch (Exception e) when (e is IOException or UnauthorizedAccessException or JsonException)
                {
                    // 保留损坏的原件，不阻塞其他文档的恢复。
                    skipped++;
                }
            }
        return new { items = items.OrderByDescending(item => item.SavedAt), skipped };
    }

    public object? Remove(string id)
    {
        File.Delete(FileFor(id));
        return null;
    }
}
