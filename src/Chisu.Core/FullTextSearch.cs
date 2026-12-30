using System.Text;

namespace Chisu.Core;

public sealed record SearchHit(int Line, int Offset, string Before, string Match, string After);
public sealed record SearchGroup(string Path, string Name, bool NameMatch, List<SearchHit> Hits);
public sealed record SearchPage(List<SearchGroup> Groups, int Skipped, bool Limited);

/// <summary>后台按行读取原文，行号与 Markdown 的 data-line 一样从零开始。</summary>
internal static class FullTextSearch
{
    public static SearchPage Run(string[] roots, string term, CancellationToken token)
    {
        var groups = new List<SearchGroup>();
        var seen = new HashSet<string>(StringComparer.Ordinal);
        var folders = new Queue<string>(roots);
        int skipped = 0, remaining = 300;
        const StringComparison comparison = StringComparison.OrdinalIgnoreCase;
        while (folders.TryDequeue(out var directory))
        {
            token.ThrowIfCancellationRequested();
            if (!seen.Add(directory)) continue;
            try
            {
                if (DocumentLibrary.PhysicalPath(directory) != directory) { skipped++; continue; }
                foreach (var entry in new DirectoryInfo(directory).EnumerateFileSystemInfos())
                {
                    token.ThrowIfCancellationRequested();
                    try
                    {
                        if (entry.Name.StartsWith('.') ||
                            (entry.Attributes & (FileAttributes.Hidden | FileAttributes.ReparsePoint)) != 0) continue;
                        if (entry is DirectoryInfo) { folders.Enqueue(entry.FullName); continue; }
                        if (!Reader.IsMarkdown(entry.Name) || !seen.Add(entry.FullName)) continue;
                        if (DocumentLibrary.PhysicalPath(entry.FullName) != entry.FullName) { skipped++; continue; }
                        using var bytes = DocumentFileStore.OpenSnapshot(entry.FullName, out _);
                        using var input = DocumentText.OpenText(bytes);
                        var hits = new List<SearchHit>();
                        bool nameMatch = entry.Name.Contains(term, comparison);
                        int line = 0, offset = 0;
                        while (hits.Count < remaining && input.ReadLine() is { } row)
                        {
                            token.ThrowIfCancellationRequested();
                            int index = row.IndexOf(term, comparison);
                            if (index >= 0)
                            {
                                int end = index + term.Length;
                                hits.Add(new(line, offset + index, row[Math.Max(0, index - 24)..index],
                                    row[index..end], row[end..Math.Min(row.Length, end + 32)]));
                            }
                            offset += row.Length + 1;
                            line++;
                        }
                        if (!nameMatch && hits.Count == 0) continue;
                        groups.Add(new(entry.FullName, entry.Name, nameMatch, hits));
                        remaining -= Math.Max(1, hits.Count);
                        if (remaining == 0) return new(groups, skipped, true);
                    }
                    catch (Exception e) when (e is IOException or UnauthorizedAccessException or DecoderFallbackException)
                    { skipped++; }
                }
            }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException) { skipped++; }
        }
        return new(groups, skipped, false);
    }
}
