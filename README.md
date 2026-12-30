# 尺素 · CHISU

Apple Silicon macOS 本地 Markdown 阅读器。桌面界面以 Astra 的效果图为参考，包含三栏阅读布局、朱砂色选中状态、宋体标题和「笺语释义」浮层。内置的《江南小记》和《读书笔记》均由应用读取并渲染。

## 构建与运行

需要 .NET 10 SDK、Node.js 26、npm 和 Xcode 命令行工具。首次还原依赖需要网络。

```sh
./build-macos.sh
open "artifacts/Chisu.app"
```

构建产物是自包含的 ARM64 应用包，通过本机临时签名校验。也可在 Finder 中直接打开该应用。

- `⌘O` 打开 Markdown 文件。独立文件默认进入轻阅，可从工具栏展开藏笺。
- 点「新建」或按 `⌘N` 打开空白文档。首次保存时选择文件名和文件夹，再次保存写回该文件。关闭标签页或退出时，可以选择保存、放弃未保存的内容或继续编辑。
- `⇧⌘O` 将文件夹加入藏笺。侧栏支持展开目录、筛选文件名和手动刷新。
- `⌘F` 查找正文。按 Enter 或 Shift + Enter 跳到下一个或上一个匹配项。
- 点工具栏的「原文」即可编辑 Markdown，再用「保存」或 `⌘S` 写回文件。样例的修改保存在应用支持目录，重启后仍可继续编辑。外部修改发生时会保留草稿并提示冲突。
- 点篇目跳转对应章节。点 Aa 打开笺衣设置，支持素白、墨夜、字号和正文宽度。
- 点工具栏的静阅按钮收起辅助面板，按 Esc 退出。点状态栏的书签图标收藏当前文件。

记录与偏好保存在 macOS 应用支持目录内的 `Chisu/library.json`。文档保留原位置，编辑后需主动保存。代码高亮和 KaTeX 随应用离线打包。相对图片支持 PNG、JPEG、WebP、GIF 和 AVIF，远程图片默认不加载。当前版本用 JSON 保存轻量元数据。

## C# 自动化测试

在仓库根目录使用 .NET 10 SDK 运行，首次运行需要从 NuGet 还原依赖。

```sh
dotnet test Chisu.slnx -c Release
```

只运行文档读写测试可追加 `--filter FullyQualifiedName~DocumentFileTests`。生成测试报告可追加 `--logger trx --results-directory artifacts/TestResults`。

每个用例使用独立的临时目录，结束时清理。测试通过回调模拟移入废纸篓，不读写真实用户配置，也无需构建前端。原生窗口、快捷键和系统文件关联仍需在 macOS 上手动验收。

## 代码目录

| 路径 | 内容 |
| --- | --- |
| `src/Chisu.Core` | 目录扫描、Markdown 解析、标题锚点与相对资源 |
| `src/Chisu.Desktop` | Photino 宿主、AppKit 文档事件、文件监听、设置与样例 |
| `tests/Chisu.Tests` | xUnit 测试，覆盖文档读写、Markdown 渲染、藏笺、配置和启动恢复 |
| `src/frontend` | Vue 阅读界面、消息桥和排版 |
| `probes/phase0` | 桌面技术验证样机 |

## 前端自动化测试

在仓库根目录运行以下命令。首次安装或锁文件更新后执行第一条即可重新安装依赖。

```sh
npm --prefix src/frontend ci
npm --prefix src/frontend test
npm --prefix src/frontend run build
```

测试先通过 vue-tsc 检查类型，再用 Vitest 和 jsdom 运行。应用测试挂载真实的 App.vue，模拟桌面通信和浏览器动画接口。模块测试覆盖异步筛选、标签恢复、重复排版和默认应用请求。实际滚动位置、动画流畅度和 macOS 原生弹窗需在桌面端验收。

前端入口负责协调文档操作和生命周期。标签栏、右侧面板和状态栏位于 `src/frontend/src/components`，编辑、阅读、搜索、藏笺等逻辑位于 `src/frontend/src/composables`。

## 前端通信与样式维护

新增桌面命令时，同步更新 C# 的 `DesktopBridge.Handle`、前端 `src/frontend/src/protocol.ts` 中的参数、返回值和运行时检查。调用方使用 `request` 按命令推断返回类型。系统主动推送的事件通过 `subscribe` 接收。浏览器预览由 `previewBridge.ts` 读取离线样例。

`tests/bridge.test.ts` 用模拟宿主验证消息收发、异常处理和超时。`tests/protocol.types.ts` 由类型检查器验证错误调用会被拒绝。两者均由前端测试命令执行。

`src/frontend/src/reader.css` 按原顺序导入 `styles` 目录下的各模块。样式使用全局选择器，调整导入顺序时需检查主题、浮层和侧栏动画。

## 前端预览

从已构建的应用导出内置样例，使用同一套阅读界面预览布局。在浏览器预览中，文件选择与系统打开事件由桌面应用提供。

```sh
preview_dir="$(mktemp -d)"
ditto src/frontend/dist "$preview_dir"
artifacts/Chisu.app/Contents/MacOS/Chisu.Desktop --export-preview "$preview_dir"
python3 -m http.server 8080 --bind 127.0.0.1 --directory "$preview_dir"
```

通过 `http://127.0.0.1:8080` 打开预览。

## 续笺（0.2.0-alpha.1）

每篇文档停止编辑 2 秒后，尺素将草稿单独写入 macOS 应用支持目录下的 Chisu/Drafts。缓存是本地明文 JSON，包含原路径和正文。异常退出前最后一次缓存之后的输入可能无法找回。正常保存、撤销至原文或明确放弃后清除相关缓存。

启动时可恢复全部、稍后处理或二次确认放弃。稍后处理时可从右下角的「续笺」入口重新打开。若原文已改变、无法读取或当前已有不同修改，恢复为独立副本，保存时另选位置。恢复不会自动覆盖原文件。

## 寻笺（0.2.0-alpha.2）

点击侧栏「寻笺」或按 ⇧⌘F，在藏笺和内置样例中检索已保存的 .md、.markdown 文件。⌘F 仍只查找当前文档。输入停顿 250 毫秒开始后台扫描，修改关键词或退出面板会取消旧任务。按回车可重新检索。

按字面匹配文件名和原文（含标题），忽略大小写。结果按文档分组，同一行展示首个命中，最多 300 条。点击文件名打开文档，点击片段定位。排版未显示的内容可在原文定位。文本已改变时，请保存后重新检索。未保存草稿、单独打开且未加入藏笺的文件、隐藏项和符号链接不在检索范围。超过 8 MiB、无法读取或编码异常的文件会跳过。不创建全文索引。
