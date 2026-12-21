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

## 代码目录

| 路径 | 内容 |
| --- | --- |
| `src/Chisu.Core` | 目录扫描、Markdown 解析、标题锚点与相对资源 |
| `src/Chisu.Desktop` | Photino 宿主、AppKit 文档事件、文件监听、设置与样例 |
| `src/frontend` | Vue 阅读界面、消息桥和排版 |
| `probes/phase0` | 桌面技术验证样机 |

## 前端预览

从已构建的应用导出内置样例，使用同一套阅读界面预览布局。在浏览器预览中，文件选择与系统打开事件由桌面应用提供。

```sh
preview_dir="$(mktemp -d)"
ditto src/frontend/dist "$preview_dir"
artifacts/Chisu.app/Contents/MacOS/Chisu.Desktop --export-preview "$preview_dir"
python3 -m http.server 8080 --bind 127.0.0.1 --directory "$preview_dir"
```

通过 `http://127.0.0.1:8080` 打开预览。
