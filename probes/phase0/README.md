# 尺素 Phase 0 · macOS 环境验证

本样机用来验证 Apple Silicon 本机工具链、Photino 窗口、Vue 与 C# 消息往返，以及应用包的文档类型注册。项目使用 .NET SDK 10.0.403（允许同功能带补丁更新）、Node.js 26 LTS 和 npm。已检测到 Xcode Command Line Tools。

## 构建与启动

在仓库根目录运行以下命令。初次构建需要访问 npm 与 NuGet。前端使用已生成的 `frontend/package-lock.json` 还原依赖。

```zsh
bash probes/phase0/build-macos.sh
open "probes/phase0/artifacts/Chisu Phase 0.app"
```

脚本生成面向 `osx-arm64` 的自包含应用包，并进行本机临时签名。窗口应显示「Vue ↔ C# 消息往返成功」以及由 Markdig 生成的样例标题、表格与本地图片。

## Finder 打开验证

1. 用 Finder 对一个文件名含中文和空格的 `.md` 文件选择「打开方式」，并指定样机。
2. 分别验证应用退出时打开、运行中再次打开和批量打开，记录窗口是否启动、是否出现额外窗口以及 C# 是否收到了路径。
3. 可用以下命令单独验证进程参数。界面中的「进程启动参数」只显示启动命令的参数，Finder 通过原生事件交付的路径需要独立验证。样机只渲染随包附带的样例。

```zsh
open -n "probes/phase0/artifacts/Chisu Phase 0.app" --args "中文 路径.md"
```

## 环境状态

- 已验证 .NET 和 Node 均为 ARM64，NuGet 与 npm 可在可写缓存下还原，TypeScript、Vite 和 Photino 宿主构建通过。
- 已生成自包含 ARM64 应用包并通过本机签名验证。通过 macOS 图形会话启动后，窗口显示了 Vue 与 C# 消息往返成功、Markdig 标题、表格和本地相对图片。
- 终端执行环境调用 `open` 时，样机和用于对照的独立小应用均报 `kLSNoExecutableErr`。在图形会话可通过应用路径启动样机。
- 待验证 Finder 文档事件在冷启动、应用已运行和批量打开时能否传到 C#。当前 Photino 样机仅记录命令行参数，尚未接入原生文档事件回调。公式、代码高亮和 Mermaid 也留待后续验证。
