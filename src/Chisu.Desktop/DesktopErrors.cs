
/// <summary>将桌面操作异常转换为面向用户的提示。</summary>
internal static class DesktopErrors
{
    public static string FriendlyError(Exception error) => error switch
    {
        FileNotFoundException or DirectoryNotFoundException => "找不到文件或文件夹，可能已移动或正在被替换。",
        UnauthorizedAccessException => "没有权限读取此文件。请从藏笺或「打开文件」重新选择。",
        System.Text.DecoderFallbackException => "文档含有无效编码，已停止读取。请先备份并检查原文件编码。",
        System.Text.EncoderFallbackException => "当前文件编码无法保存这次修改。",
        IOException or InvalidOperationException => error.Message,
        _ => "此操作未能完成，请重试。",
    };
}
