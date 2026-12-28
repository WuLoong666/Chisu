
/// <summary>首次启动时将内置样例复制到用户目录，兼容旧版样例路径。</summary>
internal static class SampleLibrary
{
    public static string Prepare(string bundledSamples, string appData, List<string> launchErrors)
    {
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
        return sampleFolder;
    }

    private static string PrepareSamples(string source, string destination)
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
                // 其他实例已先完成复制，沿用现有副本，由下方 finally 清理本次暂存目录。
            }
            return destination;
        }
        finally
        {
            if (Directory.Exists(staging))
                Directory.Delete(staging, recursive: true);
        }
    }

    /// <summary>将旧记录中的内置样例路径映射到用户副本，保留相对目录结构。</summary>
    public static string MapSamplePath(string path, string bundledSamples, string sampleFolder)
    {
        var fullPath = Path.GetFullPath(path);
        return fullPath.StartsWith(bundledSamples + Path.DirectorySeparatorChar, StringComparison.Ordinal)
            ? Path.Combine(sampleFolder, Path.GetRelativePath(bundledSamples, fullPath))
            : fullPath;
    }
}
