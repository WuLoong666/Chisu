using System.Runtime.InteropServices;
using System.Text.Json;

internal static class MacDocumentEvents
{
    private delegate void OpenDocumentsCallback([MarshalAs(UnmanagedType.LPUTF8Str)] string payload);
    [return: MarshalAs(UnmanagedType.I1)]
    private delegate bool CanCloseCallback();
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
