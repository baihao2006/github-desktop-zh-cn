# GitHub Desktop 简体中文精准汉化工具

<p align="center">
  <strong>双击即运行 · 零外部依赖 · 单文件原生桌面端 · AST / SourceMap 全量精准汉化</strong>
</p>

一个面向 Windows 的 **GitHub Desktop 高品质简体中文汉化补丁工具**。无需安装 Python、Node.js 或额外运行库，下载单个 `GitHubDesktop-zh-CN.exe` 双击即可自动识别本机 GitHub Desktop 路径并完成近乎全字段、全按钮的精确汉化，同时保留官方 `GitHubDesktop.exe` 数字签名与完整的 SHA-256 原始备份，随时一键无损还原。

---

## 核心特性

- **零依赖单文件 `.exe`**：基于 Windows 10/11 系统内置的 `.NET Framework 4.8` 编译为原生 WPF 图形界面（自动跟随系统浅色/深色主题，支持高分屏 PerMonitorV2 DPI），单文件体积极小（**约 400 KB – 1 MB**），无任何伴随 DLL。
- **三层 AST / SourceMap 精准静态补丁**：
  - 直接利用 GitHub Desktop 解包目录自带的 `.js.map`（VLQ 精确映射），**仅处理 `app/src/` 业务代码**，**0 处改动 `node_modules`**。
  - 内置完整 ECMAScript 词法器（精确区分正则字面量与除号、支持任意深度嵌套模板字面量）与禁用语法位置硬拦截（绝不误伤对象键名、`===` 比较、`switch case`、`require()`、HTML 标签、`className`、IPC 通道名、Git CLI 参数与内部日志）。
  - 支持 **模板字面量占位符重排**（如 `Push ${0} to ${1}` → `向 ${1} 推送 ${0}`）与 **JSX 断句上下文锚定**，译文语序自然流畅。
  - 若未来版本移除 `.js.map`，自动切换为**无 SourceMap 安全降级模式**（仅替换白名单 UI 属性与 React 文本子节点）。
- **高品质、统一术语、近乎全覆盖**：
  - 遵循 GitHub 官方简体中文文档术语标准（详见 [`docs/GLOSSARY.md`](docs/GLOSSARY.md)）：`Stash` → 贮藏（绝不误译为“暂存”）、`Fetch` → 获取、`Rebase` → 变基、`Squash` → 压缩、`Cherry-pick` → 拣选、`Worktree` → 工作树、`Repository` → 仓库、`Branch` → 分支。
  - 完整覆盖顶部原生菜单（规范保留 Windows 加速键如 `文件(&F)`、`新建仓库(&R)…`）、右键菜单、工具栏、仓库管理、更改与提交面板、差异视图、分支与 Pull Request、Check Runs、历史记录与标签、多提交操作、偏好设置、仓库设置、Banner 提示、通知、引导教程、**GitHub Copilot 辅助提交/冲突解决/自带密钥 (BYOK) UI**、**Worktrees**、用户可见错误提示、CLI 帮助与崩溃恢复页。
- **可选中文字体优化**：默认在 `index.html`/`crash.html` 添加 `lang="zh-CN"`，并在 `--font-family-sans-serif` 中前置 `Microsoft YaHei UI`（**绝不修改 `--font-family-monospace`**，保持代码差异视图等宽字体原貌；可在界面取消勾选）。
- **安全可逆与幂等重打**：
  - 首次汉化前自动备份原始文件至 `<app-x.y.z>\.zh-cn-backup\` 并记录 SHA-256 `manifest.json`。
  - 重复汉化或导入新词库时**始终从原始备份读取基准文件**，保证 `.js.map` 偏移 100% 对齐、绝不二次叠加损坏。
  - 写入采用 `.zhcn.tmp` 原子替换，异常时自动回滚；点击 **“还原英文原版”** 可逐字节无损恢复。
- **离线优先 + 可选词库更新**：
  - 词库以 GZip 压缩内嵌于 `.exe` 内，**启动零联网、无后台遥测**。
  - 提供手动 **“检查更新”** 按钮（从 GitHub Releases 检查新版工具或增量词库 `zh-cn.pack.json`）及 **“导入词库…”** 按钮（加载本地 JSON）。
  - **不干预官方 Squirrel 自动更新**，确保安全更新正常推送；官方升级后重新双击即可继续汉化。

---

## 快速使用（三步完成）

1. 前往 [Releases 页面](https://github.com/baihao2006/github-desktop-zh-cn/releases/latest) 下载 **`GitHubDesktop-zh-CN.exe`**。
2. **直接双击运行**，工具会自动扫描 `%LOCALAPPDATA%\GitHubDesktop`（如安装了 Beta 版也会提供快捷切换；亦支持手动“浏览…”选择自定义目录），忽略已过期的 `.dead` 目录并自动勾选最新版本。
3. 点击绿色的 **“一键汉化”** 按钮，等待约 1–2 秒即可完成（勾选自动重启后将优雅关闭并重新打开 GitHub Desktop）。

### 校验下载文件完整性（可选）

```powershell
Get-FileHash .\GitHubDesktop-zh-CN.exe -Algorithm SHA256
```

将输出的哈希值与 Release 中附带的 `SHA256SUMS.txt` 核对一致即可。

---

## 命令行模式（CLI）

同一个 `GitHubDesktop-zh-CN.exe` 同时支持无界面命令行调用，适合脚本与批量部署：

```powershell
# 查看检测到的版本与汉化状态
.\GitHubDesktop-zh-CN.exe --status

# 汉化最新版本（自动关闭并重启 GitHub Desktop）
.\GitHubDesktop-zh-CN.exe --patch --restart

# 仅预演不写入文件
.\GitHubDesktop-zh-CN.exe --patch --dry-run

# 指定目录、指定版本、外部词库、关闭字体优化
.\GitHubDesktop-zh-CN.exe --patch --path "C:\Users\You\AppData\Local\GitHubDesktop" --version 3.7.1 --dict .\zh-cn.pack.json --no-font

# 校验备份与已汉化文件 SHA-256 完整性
.\GitHubDesktop-zh-CN.exe --verify

# 一键无损还原为官方英文原版
.\GitHubDesktop-zh-CN.exe --restore --restart
```

---

## 适配版本

- **当前精确适配**：GitHub Desktop **`v3.7.1`**（Windows 正式版）
- **跨版本兼容**：由于词库基于语义文件锚点与通用 UI 词典（不依赖压缩变量名或字节偏移），遇到 `3.7.x` / `3.8.x` 等小版本更新时，直接重新双击仍可安全汉化绝大多数界面。

---

## 常见问题（FAQ）

**Q：双击时 Windows 弹出“Windows 已保护你的电脑（SmartScreen）”怎么办？**
A：这是因为本项目为个人开源免费软件，未购买昂贵的商业 EV 代码签名证书。你可以：
1. 在弹窗中点击 **“更多信息” → “仍要运行”**；
2. 核对 GitHub Actions 公开构建生成的 `SHA256SUMS.txt`；
3. 或按下方说明直接拉取源码在本地自行编译。

**Q：GitHub Desktop 自动更新后变回英文了怎么办？**
A：Squirrel 更新会新建 `app-3.x.y` 目录，本工具不会破坏官方更新机制。只需重新双击 `GitHubDesktop-zh-CN.exe` 再次点击 **“一键汉化”**；若有新增文案，可点击 **“检查更新”** 获取最新词库。

**Q：为什么某些 Git 命令报错里的英文或开源许可证正文没有翻译？**
A：GitHub Desktop 内部依赖英文正则解析 `git.exe` 的 stdout/stderr，修改 `git.exe` 语言会导致软件逻辑异常；开源许可证（MIT/Apache/GPL 等）正文保留英文以保证法律准确性。软件自身的 UI 映射提示与报错说明均已汉化。

**Q：之前装过其他第三方汉化，提示“疑似第三方改动”怎么办？**
A：如果目标目录在首次使用本工具前就已被修改过，工具会主动提示避免把不纯净的文件当作原始备份。建议在官方更新到新版本目录后（或重装官方原版后）再使用本工具。

---

## 从源码自行构建

环境要求（Windows 10/11）：
- [Node.js](https://nodejs.org/) 20+
- [.NET SDK](https://dotnet.microsoft.com/) 8.0+（含 `.NET Framework 4.8` Targeting Pack，Windows + Visual Studio / Build Tools 或 GitHub Actions `windows-latest` 已自带）

```powershell
# 克隆仓库
git clone https://github.com/baihao2006/github-desktop-zh-cn.git
cd github-desktop-zh-cn

# 安装词库工具依赖（仅 acorn）
cd tools && npm install && cd ..

# 一键执行：词库审计 -> 打包词库 -> C# 单元测试 -> 编译单文件 .exe -> 生成 SHA256SUMS.txt
.\build.ps1

# （可选）附带对本机 GitHub Desktop 3.7.1 的实时覆盖率审计与沙箱 AST/V8 端到端测试
.\build.ps1 -AppDir "$env:LOCALAPPDATA\GitHubDesktop\app-3.7.1\resources\app"
node --test tools/test/parity.test.mjs
```

构建产物位于 `dist\GitHubDesktop-zh-CN.exe`。

---

## 参与贡献与开源协议

- 术语与排版规范：[`docs/GLOSSARY.md`](docs/GLOSSARY.md)
- 新版本提取与 PR 指南：[`docs/CONTRIBUTING.md`](docs/CONTRIBUTING.md)
- 开源协议：[MIT License](LICENSE)（与 [desktop/desktop](https://github.com/desktop/desktop) 一致）
- 声明：本项目为社区独立开源本地化工具，与 GitHub, Inc. 无官方隶属关系。
