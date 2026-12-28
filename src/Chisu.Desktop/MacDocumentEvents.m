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

#import <UniformTypeIdentifiers/UniformTypeIdentifiers.h>

typedef void (*DefaultReply)(int, int, const char *);
static BOOL changingDefault;

static BOOL IsChisu(NSURL *url)
{
    return url && [[[NSBundle bundleWithURL:url] bundleIdentifier]
                   isEqualToString:NSBundle.mainBundle.bundleIdentifier];
}

static void SetMarkdownHandler(NSURL *target, UTType *type, int request, DefaultReply reply)
    API_AVAILABLE(macos(12.0))
{
    [NSWorkspace.sharedWorkspace setDefaultApplicationAtURL:target toOpenContentType:type
        completionHandler:^(NSError *error) {
            dispatch_async(dispatch_get_main_queue(), ^{
                changingDefault = NO;
                NSURL *current = [NSWorkspace.sharedWorkspace URLForApplicationToOpenContentType:type];
                BOOL applied = [current.URLByResolvingSymlinksInPath isEqual:target.URLByResolvingSymlinksInPath];
                reply(request, IsChisu(current), error || !applied ? "系统未更改默认打开方式，请重试。" : "");
            });
        }];
}

void ChisuMarkdownDefault(int request, int action, DefaultReply reply)
{
    dispatch_async(dispatch_get_main_queue(), ^{
        if (@available(macOS 12.0, *)) {
            UTType *type = [UTType typeWithIdentifier:@"net.daringfireball.markdown"];
            if (!type) {
                reply(request, -1, "系统未识别 Markdown 类型。");
                return;
            }
            NSWorkspace *workspace = NSWorkspace.sharedWorkspace;
            NSURL *current = [workspace URLForApplicationToOpenContentType:type];
            BOOL enabled = IsChisu(current);
            if (action < 0 || enabled == action || changingDefault) {
                reply(request, enabled, "");
                return;
            }
            changingDefault = YES;
            NSUserDefaults *settings = NSUserDefaults.standardUserDefaults;
            NSString *key = @"ChisuPreviousMarkdownApp";
            if (action == 1) {
                NSString *identifier = current ? [NSBundle bundleWithURL:current].bundleIdentifier : nil;
                if (identifier) [settings setObject:identifier forKey:key];
                else [settings removeObjectForKey:key];
                SetMarkdownHandler(NSBundle.mainBundle.bundleURL, type, request, reply);
                return;
            }
            NSString *previous = [settings stringForKey:key];
            NSURL *target = previous ? [workspace URLForApplicationWithBundleIdentifier:previous] : nil;
            if (target && !IsChisu(target)) {
                SetMarkdownHandler(target, type, request, reply);
                return;
            }
            NSOpenPanel *panel = NSOpenPanel.openPanel;
            panel.directoryURL = [NSURL fileURLWithPath:@"/Applications"];
            panel.allowedContentTypes = @[UTTypeApplicationBundle];
            panel.message = @"请选择接替尺素打开 Markdown 文档的应用。";
            panel.prompt = @"设为默认";
            [panel beginWithCompletionHandler:^(NSModalResponse result) {
                if (result != NSModalResponseOK || !panel.URL || IsChisu(panel.URL)) {
                    changingDefault = NO;
                    reply(request, enabled, "已保留原来的打开方式。");
                    return;
                }
                SetMarkdownHandler(panel.URL, type, request, reply);
            }];
        } else {
            reply(request, -1, "此功能需要 macOS 12 或更高版本。");
        }
    });
}
