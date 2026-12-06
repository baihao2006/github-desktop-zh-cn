<p align="center">
  <picture>
    <source media="(prefers-color-scheme: dark)" srcset="docs/assets/hero-dark.svg">
    <source media="(prefers-color-scheme: light)" srcset="docs/assets/hero-light.svg">
    <img alt="GitHub Desktop 简体中文汉化" src="docs/assets/hero-light.svg" width="100%">
  </picture>
</p>

<p align="center">
  <a href="https://github.com/baihao2006/github-desktop-zh-cn/releases/latest"><strong>下载最新版</strong></a>
  &nbsp;&middot;&nbsp;
  <a href="#使用">使用</a>
  &nbsp;&middot;&nbsp;
  <a href="#命令行">命令行</a>
  &nbsp;&middot;&nbsp;
  <a href="#常见问题">FAQ</a>
  &nbsp;&middot;&nbsp;
  <a href="#构建">构建</a>
  &nbsp;&middot;&nbsp;
  <a href="docs/GLOSSARY.md">术语表</a>
</p>

<br>

Windows 版 GitHub Desktop 简体中文补丁，适配 **v3.7.1**（已测 v3.6.7，小版本通常直接兼容）。单文件 `335 KB`，仅依赖系统自带 `.NET Framework 4.8`，默认离线运行。

基于 `.js.map` 与词法分析仅替换 `app/src/` 中的 UI 文本（跳过 `node_modules` 及非 UI 语法，无 `.js.map` 时降级为白名单替换），内嵌 4,220 条规则。默认调整无衬线中文字体、保留等宽 diff 字体；首次汉化自动备份至 `.zh-cn-backup/`（SHA-256 校验），不动 `GitHubDesktop.exe` 签名，随时可还原。

## 使用

1. 从 [Releases](https://github.com/baihao2006/github-desktop-zh-cn/releases/latest) 下载 `GitHubDesktop-zh-CN.exe`。
2. 双击运行，自动识别 `%LOCALAPPDATA%\GitHubDesktop`（支持 Beta 版及手动选目录）。
3. 点 **一键汉化**；恢复点 **还原英文原版**。界面内可手动检查更新或导入 `zh-cn.pack.json`。

<details>
<summary>校验 SHA-256</summary>

```powershell
Get-FileHash .\GitHubDesktop-zh-CN.exe -Algorithm SHA256
```

与 Release 中的 `SHA256SUMS.txt` 核对即可。

</details>

## 命令行

```powershell
.\GitHubDesktop-zh-CN.exe --status             # 查看版本与状态
.\GitHubDesktop-zh-CN.exe --patch --restart    # 汉化最新版并重启
.\GitHubDesktop-zh-CN.exe --patch --dry-run    # 预演，不写文件
.\GitHubDesktop-zh-CN.exe --verify             # 校验备份与文件哈希
.\GitHubDesktop-zh-CN.exe --restore --restart  # 还原英文原版
```

<details>
<summary>全部参数</summary>

```text
--path, -p <dir>                  指定 GitHubDesktop 目录
--version, -v <latest|all|x.y.z>  指定版本（默认 latest）
--dict, -d <file>                 加载外部 zh-cn.pack.json
--no-font                         跳过中文字体调整
--close / --restart               关闭或重启运行中的客户端
--dry-run                         仅预演不写入
--force                           忽略第三方改动警告
--quiet, -q                       静默输出
--version-info                    显示工具与内置词库版本
```

</details>

## 常见问题

<details>
<summary>SmartScreen 拦截</summary>

无商业代码签名证书。点 **更多信息 → 仍要运行**，或核对 `SHA256SUMS.txt` 后运行、本地自行编译。

</details>

<details>
<summary>更新后变回英文</summary>

Squirrel 更新会新建 `app-3.x.y` 目录，重新运行点 **一键汉化** 即可；有新增文案时点 **检查更新** 拉取词库。

</details>

<details>
<summary>部分 Git 报错和开源协议仍是英文</summary>

客户端用英文正则解析 `git.exe` 输出，不可修改；开源协议正文保留英文。

</details>

<details>
<summary>提示“疑似第三方改动”</summary>

首次备份前检测到文件已被其他补丁修改。重装原版或等官方更新后再用，也可在 CLI 传 `--force`。

</details>

## 构建

Windows 10/11 · Node.js 20+ · .NET SDK 8.0+（含 `.NET Framework 4.8` Targeting Pack）

```powershell
git clone https://github.com/baihao2006/github-desktop-zh-cn.git
cd github-desktop-zh-cn
.\build.ps1
```

产物输出在 `dist\GitHubDesktop-zh-CN.exe`。带本机覆盖率审计与端到端测试：

```powershell
.\build.ps1 -AppDir "$env:LOCALAPPDATA\GitHubDesktop\app-3.7.1\resources\app"
node --test tools/test/parity.test.mjs
```

<br>

<sub>
  <a href="docs/GLOSSARY.md">术语规范</a> &middot;
  <a href="docs/CONTRIBUTING.md">参与贡献</a> &middot;
  <a href="LICENSE">MIT License</a> &middot;
  社区独立项目，与 GitHub, Inc. 无关
</sub>
