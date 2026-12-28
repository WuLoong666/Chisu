using System.Text;

namespace Chisu.Core;

/// <summary>严格解码带 BOM 的文件，保存时恢复原文换行格式。</summary>
internal static class DocumentText
{
    // 小端 UTF-32 与 UTF-16 的字节顺序标记（BOM）前两字节相同，先匹配较长的标记。
    private static readonly Encoding[] StrictEncodings =
    [
        new UTF32Encoding(false, true, true), new UTF32Encoding(true, true, true),
        new UnicodeEncoding(false, true, true), new UnicodeEncoding(true, true, true),
        new UTF8Encoding(true, true)
    ];

    /// <summary>按 BOM 选择严格解码器，无 BOM 时按 UTF-8 读取。遇到非法字节立即报错，避免保存时丢失原文。</summary>
    public static StreamReader OpenText(MemoryStream content)
    {
        Span<byte> header = stackalloc byte[4];
        var prefix = header[..content.Read(header)];
        foreach (var encoding in StrictEncodings)
        {
            if (!prefix.StartsWith(encoding.Preamble)) continue;
            content.Position = 0;
            return new StreamReader(content, encoding, detectEncodingFromByteOrderMarks: false);
        }
        content.Position = 0;
        return new StreamReader(content, new UTF8Encoding(false, true), false);
    }

    public static string RestoreLineEndings(string previous, string source)
    {
        var normalized = source.Replace("\r\n", "\n").Replace("\r", "\n");
        var separator = GetLineEnding(previous);
        var uniform = previous.Replace("\r\n", "\n").Replace("\r", "\n").Replace("\n", separator);
        if (uniform == previous) return normalized.Replace("\n", separator);

        // 编辑框会统一换行符。混合换行按出现顺序恢复，超出原文的部分沿用首个换行符。
        var result = new StringBuilder(normalized.Length);
        var cursor = 0;
        foreach (var c in normalized)
        {
            if (c != '\n') { result.Append(c); continue; }
            var next = previous.IndexOfAny(['\r', '\n'], cursor);
            if (next < 0) { result.Append(separator); cursor = previous.Length; continue; }
            cursor = next + 1;
            if (previous[next] == '\r' && cursor < previous.Length && previous[cursor] == '\n') cursor++;
            result.Append(previous, next, cursor - next);
        }
        return result.ToString();
    }

    private static string GetLineEnding(string source)
    {
        var firstBreak = source.IndexOfAny(['\r', '\n']);
        if (firstBreak < 0 || source[firstBreak] == '\n')
            return "\n";
        return firstBreak + 1 < source.Length && source[firstBreak + 1] == '\n' ? "\r\n" : "\r";
    }
}
