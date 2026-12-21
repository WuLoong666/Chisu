#import <AppKit/AppKit.h>
#import <objc/runtime.h>

typedef void (*OpenDocumentsCallback)(const char *);
typedef bool (*CanCloseCallback)(void);
static OpenDocumentsCallback onOpen;
static CanCloseCallback canClose;

static BOOL ChisuDeliverPaths(NSArray<NSString *> *paths)
{
    NSArray<NSString *> *markdown = [paths filteredArrayUsingPredicate:
        [NSPredicate predicateWithBlock:^BOOL(NSString *path, __unused NSDictionary *bindings) {
            NSString *extension = path.pathExtension.lowercaseString;
            return [extension isEqualToString:@"md"] || [extension isEqualToString:@"markdown"];
        }]];
    if (markdown.count == 0 || !onOpen)
        return NO;

    NSData *data = [NSJSONSerialization dataWithJSONObject:markdown options:0 error:nil];
    NSString *payload = [[NSString alloc] initWithData:data encoding:NSUTF8StringEncoding];
    if (!payload)
        return NO;
    onOpen(payload.UTF8String);
    return YES;
}

static BOOL ChisuOpenFile(__unused id self, __unused SEL selector, __unused NSApplication *application, NSString *path)
{
    return ChisuDeliverPaths(@[path]);
}

static void ChisuOpenFiles(__unused id self, __unused SEL selector, NSApplication *application, NSArray<NSString *> *paths)
{
    BOOL accepted = ChisuDeliverPaths(paths);
    [application replyToOpenOrPrint:accepted ? NSApplicationDelegateReplySuccess : NSApplicationDelegateReplyFailure];
}

static void ChisuOpenURLs(__unused id self, __unused SEL selector, __unused NSApplication *application, NSArray<NSURL *> *urls)
{
    NSMutableArray<NSString *> *paths = [NSMutableArray arrayWithCapacity:urls.count];
    for (NSURL *url in urls) {
        if (url.isFileURL && url.path) {
            [paths addObject:url.path];
        }
    }
    ChisuDeliverPaths(paths);
}

static BOOL ChisuWindowShouldClose(__unused id self, __unused SEL selector, __unused NSWindow *window)
{
    return !canClose || canClose();
}

static NSApplicationTerminateReply ChisuShouldTerminate(__unused id self, __unused SEL selector,
    __unused NSApplication *application)
{
    return !canClose || canClose() ? NSTerminateNow : NSTerminateCancel;
}

bool ChisuInstallOpenDocumentsHandler(OpenDocumentsCallback listener, CanCloseCallback closeListener)
{
    // Photino 4.0 owns the delegate. Add its missing optional AppKit methods
    // before NSApplication installs the delegate and caches its capabilities.
    Class photinoDelegate = objc_lookUpClass("AppDelegate");
    Class windowDelegate = objc_lookUpClass("WindowDelegate");
    if (!photinoDelegate || !windowDelegate)
        return false;

    onOpen = listener;
    canClose = closeListener;
    BOOL single = class_addMethod(photinoDelegate, @selector(application:openFile:), (IMP)ChisuOpenFile, "c@:@@");
    BOOL multiple = class_addMethod(photinoDelegate, @selector(application:openFiles:), (IMP)ChisuOpenFiles, "v@:@@");
    BOOL urls = class_addMethod(photinoDelegate, @selector(application:openURLs:), (IMP)ChisuOpenURLs, "v@:@@");
    BOOL windowClose = class_addMethod(windowDelegate, @selector(windowShouldClose:), (IMP)ChisuWindowShouldClose, "c@:@");
    BOOL terminate = class_addMethod(photinoDelegate, @selector(applicationShouldTerminate:), (IMP)ChisuShouldTerminate, "Q@:@");
    return single && multiple && urls && windowClose && terminate;
}

bool ChisuTrashItem(const char *path)
{
    @autoreleasepool {
        NSURL *url = [NSURL fileURLWithPath:[NSString stringWithUTF8String:path]];
        return [[NSFileManager defaultManager] trashItemAtURL:url resultingItemURL:NULL error:NULL];
    }
}

bool ChisuPaste(void)
{
    return [NSApp sendAction:@selector(paste:) to:nil from:nil];
}
