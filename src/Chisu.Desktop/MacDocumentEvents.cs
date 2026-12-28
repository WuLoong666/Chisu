using System.Runtime.InteropServices;
using System.Text.Json;

/// <summary>封装 macOS 原生接口，在 AppKit 与托管代码之间传递打开文档、退出确认及默认应用等请求。</summary>
internal static class MacDocumentEvents
{
    private delegate void OpenDocumentsCallback([MarshalAs(UnmanagedType.LPUTF8Str)] string payload);
    [return: MarshalAs(UnmanagedType.I1)]
    private delegate bool CanCloseCallback();
    // 原生端保存的是函数指针，托管端需持续持有委托，防止注册后被垃圾回收。
    private static OpenDocumentsCallback? callback;
    private static CanCloseCallback? closeCallback;

    [DllImport("libChisuDocumentEvents.dylib")]
    [return: MarshalAs(UnmanagedType.I1)]
    private static extern bool ChisuInstallOpenDocumentsHandler(OpenDocumentsCallback listener, CanCloseCallback canClose);

    [DllImport("libChisuDocumentEvents.dylib")]
    [return: MarshalAs(UnmanagedType.I1)]
    internal static extern bool ChisuTrashItem([MarshalAs(UnmanagedType.LPUTF8Str)] string path);

    [DllImport("libChisuDocumentEvents.dylib")]
    [return: MarshalAs(UnmanagedType.I1)]
    internal static extern bool ChisuPaste();

    internal delegate void DefaultReply(int id, int enabled, [MarshalAs(UnmanagedType.LPUTF8Str)] string message);

    [DllImport("libChisuDocumentEvents.dylib")]
    internal static extern void ChisuMarkdownDefault(int id, int action, DefaultReply reply);

    internal static void Install(Action<string[]> onOpen, Func<bool> canClose)
    {
        callback = payload =>
        {
            try
            {
                if (JsonSerializer.Deserialize<string[]>(payload) is { Length: > 0 } paths)
                    onOpen(paths);
            }
            catch (Exception error)
            {
                Console.Error.WriteLine(error);
            }
        };
        closeCallback = () =>
        {
            try { return canClose(); }
            catch (Exception error) { Console.Error.WriteLine(error); return false; }
        };
        NativeLibrary.Load(Path.Combine(AppContext.BaseDirectory, "Photino.Native.dylib"));
        if (!ChisuInstallOpenDocumentsHandler(callback, closeCallback))
            Console.Error.WriteLine("The Chisu AppKit document and close handlers could not all be installed.");
    }
}
