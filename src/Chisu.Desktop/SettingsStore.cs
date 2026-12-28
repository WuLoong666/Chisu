using System.Text.Json;

/// <summary>读写本地配置。发现损坏后，在本次会话中阻止自动写回。</summary>
internal sealed class SettingsStore(string settingsPath, JsonSerializerOptions json)
{
    public bool IsBlocked { get; private set; }

    private static bool InRange(JsonElement value, int min, int max) =>
        value.ValueKind == JsonValueKind.Number && value.TryGetDouble(out var number)
        && number >= min && number <= max;

    public Settings Load(List<string> launchErrors)
    {
        try
        {
            var saved = JsonSerializer.Deserialize<Settings>(File.ReadAllText(settingsPath), json)
                ?? throw new JsonException();
            if (saved.Folders?.Any(string.IsNullOrWhiteSpace) == true ||
                saved.Recent?.Any(string.IsNullOrWhiteSpace) == true) throw new JsonException();
            if (saved.Preferences is { } prefs)
            {
                if (prefs.ValueKind != JsonValueKind.Object) throw new JsonException();
                // 只校验已知字段的结构，保留原始偏好对象，避免丢失新版本添加的字段。
                // Web 默认允许数字字符串，前端按 JSON 原始类型校验，必须在这里统一。
                var strict = new JsonSerializerOptions(json) {
                    NumberHandling = System.Text.Json.Serialization.JsonNumberHandling.Strict
                };
                var shape = prefs.Deserialize<PreferenceShape>(strict);
                foreach (var field in prefs.EnumerateObject())
                {
                    var value = field.Value;
                    var valid = field.Name switch
                    {
                        "fontSize" => InRange(value, 14, 26),
                        "width" => InRange(value, 520, 1100),
                        "theme" => value.ValueKind == JsonValueKind.String && value.GetString() is "paper" or "night",
                        "poetry" or "outline" or "glossarySeen" =>
                            value.ValueKind is JsonValueKind.True or JsonValueKind.False,
                        _ => true,
                    };
                    if (!valid) throw new JsonException($"偏好设置 {field.Name} 无效。");
                }
                if (shape?.History?.Any(string.IsNullOrWhiteSpace) == true ||
                    shape?.Bookmarks?.Any(string.IsNullOrWhiteSpace) == true ||
                    shape?.Session?.Paths?.Any(string.IsNullOrWhiteSpace) == true)
                    throw new JsonException();
            }
            return saved;
        }
        // 首次启动可能还没有目录或配置文件，此时允许后续保存默认设置。
        catch (Exception error) when (error is FileNotFoundException or DirectoryNotFoundException)
        {
            return new();
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or JsonException)
        {
            IsBlocked = true;
            Console.Error.WriteLine(error.Message);
            launchErrors.Add("无法读取 library.json，已保留原文件并暂停保存设置。修复后请重新启动尺素。");
            return new();
        }
    }

    /// <summary>先写入同目录临时文件，再替换配置。读取失败后禁止写回，防止默认值覆盖原始数据。</summary>
    public void Save(Settings updated)
    {
        if (IsBlocked)
            throw new IOException("原配置读取失败，已暂停保存设置。");
        Directory.CreateDirectory(Path.GetDirectoryName(settingsPath)!);
        var staging = settingsPath + "." + Guid.NewGuid().ToString("N") + ".tmp";
        try
        {
            File.WriteAllText(staging, JsonSerializer.Serialize(updated, json));
            File.Move(staging, settingsPath, overwrite: true);
        }
        finally
        {
            File.Delete(staging);
        }
    }
}

internal sealed record Settings(string[]? Folders = null, string[]? Recent = null, JsonElement? Preferences = null);

internal sealed record PreferenceShape(string[]? History, string[]? Bookmarks,
    Dictionary<string, double>? Positions, SessionShape? Session);
internal sealed record SessionShape(string[]? Paths, string? Active, string[]? SourcePaths,
    Dictionary<string, double>? SourcePositions);
