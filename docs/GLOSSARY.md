# GitHub Desktop 简体中文术语与翻译规范表（GLOSSARY）

本术语表以 **GitHub 官方简体中文文档** 为基准，约束 `locales/zh-CN/*.json` 中所有词条的译法与排版，确保全软件用词 100% 统一、地道、专业。

## 1. 核心 Git 与 GitHub 术语

| 英文原词 | 标准中文译法 | 禁用/避免混用 | 备注 |
| :--- | :--- | :--- | :--- |
| Repository / Repo | 仓库 | 储存库、代码库、版本库 | 简称/全称统一用“仓库” |
| Local repository | 本地仓库 | 本机库 | |
| Remote repository / Remote | 远程仓库 / 远程 | 远端库 | `origin` 保留英文 `origin` |
| Upstream repository | 上游仓库 | 上流仓库 | |
| Branch | 分支 | 支线 | |
| Default branch | 默认分支 | 缺省分支 | |
| Base branch | 基础分支 | 基准分支 | 合并/PR 目标分支 |
| Current branch | 当前分支 | 目前分支 | |
| Protected branch | 受保护分支 | 保护分支 | |
| Commit (v./n.) | 提交 | 递交、确认 | “提交到 main”、“3 个提交” |
| Commit message | 提交消息 | 提交信息 | 摘要 `Summary`、说明 `Description` |
| Amend commit | 修补提交 | 修正提交、修改上一次提交 | 按钮可用“修补上一次提交” |
| Undo commit | 撤销提交 | 取消提交 | |
| Revert commit | 还原提交 | 回滚提交、回退提交 | 与 Undo 区分：Revert 会生成新提交 |
| Reset | 重置 | 复位 | |
| Push | 推送 | 上传 | `Force push` → 强制推送 |
| Pull | 拉取 | 下载 | |
| Fetch | 获取 | 抓取、拉取 | 严禁与 Pull 混淆 |
| Clone | 克隆 | 拷贝、复制 | |
| Fork | Fork / 派生 | 分叉 | 按钮/标题可用 `Fork`，说明中可写 `Fork（派生）` 或 `派生`；动词优先“Fork 此仓库”或“创建 Fork” |
| Pull request (PR) | Pull Request / PR | 合并请求 | 菜单/按钮空间紧凑时用 `Pull Request` 或 `PR`，说明保持一致 |
| Draft pull request | 草稿 Pull Request | 草案 PR | |
| Issue | 议题 / Issue | 问题单 | 明确指 GitHub Issues 时用 `议题` 或 `Issue`（全库优先 `Issue`） |
| Merge | 合并 | 归并 | |
| Merge commit | 合并提交 | 归并提交 | |
| Squash and merge | 压缩并合并 | 挤压合并 | `Squash` → 压缩 |
| Rebase | 变基 | 衍合、重设基底 | |
| Reorder commits | 重排提交顺序 | 重新排序 | |
| Cherry-pick | 拣选 | 摘樱桃、挑选 | |
| Stash (v./n.) | 贮藏 | 暂存、储藏 | **严禁**译为“暂存”（暂存仅指 Stage） |
| Stage / Staged | 暂存 / 已暂存 | 贮藏 | |
| Working directory / Working tree | 工作目录 / 工作区 | 作业区 | |
| Worktree | Worktree / 工作树 | 作业树 | Git 多工作树特性，统一用 **工作树**（必要时首次提 `Worktree`） |
| Checkout / Switch branch | 检出 / 切换分支 | 签出 | 面向用户按钮优先“切换分支” |
| Diff | 差异 | 差别、不同 | `Unified` → 统一视图，`Split` → 拆分视图 |
| Hunk | 代码块 / 差异块 | 块片 | 差异视图内统一用“差异块” |
| Whitespace | 空白字符 | 空格符 | |
| Conflict | 冲突 | 抵触 | `Merge conflict` → 合并冲突 |
| Resolved / Unresolved | 已解决 / 未解决 | 已处理 | |
| Tag | 标签 | 标记 | |
| Submodule | 子模块 | 子模组 | |
| Hook (Git hook) | 钩子 / Git 钩子 | 挂钩 | |
| Co-author | 共同作者 | 联合著者 | |
| Blame | 追溯 | 责备 | |
| Discard changes | 放弃更改 | 丢弃变动、舍弃 | |
| Ignore file | 忽略文件 | 屏蔽文件 | `.gitignore` 保留原样 |
| Track / Untracked | 跟踪 / 未跟踪 | 追踪 | |
| History | 历史记录 | 履历 | |
| Changes | 更改 | 变更、修改 | 左侧标签栏统一“更改”与“历史记录” |
| Publish repository / branch | 发布仓库 / 发布分支 | 公开仓库 | |
| Create | 创建 / 新建 | 建立 | 菜单用“新建仓库…”，按钮用“创建仓库” |
| Delete / Remove | 删除 / 移除 | 删去 | 物理删除用“删除”，从列表移出用“移除” |
| Rename | 重命名 | 改名 | |
| Ahead / Behind | 领先 / 落后 | 超前 / 滞后 | “领先 2 个提交，落后 1 个提交” |
| Fast-forward | 快进 | 快速前进 | |
| Detach / Detached HEAD | 分离头指针 (Detached HEAD) | 游离头 | |
| Force push with lease | 安全强制推送 | 租约强推 | |
| Ref / Reference | 引用 | 参考 | |
| Check run / Checks | 检查 / 检查运行 | 校验项 | GitHub Actions checks |
| Workflow | 工作流 | 作业流 | |
| Tutorial | 教程 | 教学 | |
| Onboarding / Welcome | 欢迎 / 新手引导 | 入门指南 | |
| Preferences / Options | 偏好设置 / 选项 | 设定 | Windows 用“选项…”，macOS 词条用“偏好设置…” |
| Appearance | 外观 | 样貌 | |
| Integrations | 集成 | 整合 | 外部编辑器与终端 |
| External editor | 外部编辑器 | 外置编辑器 | |
| Shell / Terminal | 终端 / Shell | 命令行壳 | 按钮“在终端中打开”或具体名 |
| Accounts | 账户 | 账号 | 统一用“账户” |
| Sign in / Sign out | 登录 / 退出登录 | 登入 / 登出 | |
| Personal access token | 个人访问令牌 | 私人令牌 | |
| Two-factor authentication (2FA) | 双重身份验证 | 二步验证 | |
| Enterprise (GitHub Enterprise) | GitHub Enterprise | 企业号 | 说明中可写“GitHub Enterprise（企业版）” |
| Notification | 通知 | 提醒 | |
| Banner | 横幅 | 提示条 | |
| Accessibility | 辅助功能 | 无障碍访问 | |
| Prompts | 确认提示 | 弹窗提示 | 设置项 `Prompts` → “确认提示” |
| Advanced | 高级 | 进阶 | |
| Copilot | GitHub Copilot / Copilot | 副驾驶 | 品牌名不译 |
| Assisted commit | 智能辅助提交 | 协助递交 | Copilot 辅助拆分组提交功能 |
| BYOK (Bring Your Own Key) | 自带密钥 (BYOK) | 携带钥匙 | |
| Recycle Bin / Trash | 回收站 / 废纸篓 | 垃圾桶 | Windows 用“回收站”，macOS 用“废纸篓” |
| Explorer / Finder | 文件资源管理器 / 访达 | 浏览器 | `Show in Explorer` → 在文件资源管理器中显示 |
| Clipboard | 剪贴板 | 剪切板 | 规范写法为“剪贴板” |
| SHA | SHA | 哈希码 | 保留 `SHA` |
| Git LFS | Git LFS | 大文件存储 | 保留 `Git LFS` |
| SSH / GPG / HTTPS / URL / CLI / API / JSON / Markdown | 保留英文 | — | 国际通用缩写 |

## 2. 排版与格式规范

1. **Windows 菜单加速键 (`&`)**：
   - 原文 `&File` → `文件(&F)`；`New &repository…` → `新建仓库(&R)…`；`Show in E&xplorer` → `在文件资源管理器中显示(&X)`。
   - **省略号 `…` 始终放在 `(&X)` 之后**，符合 Windows 中文标准菜单规范。
   - 若原文为字面量 `&&`（表示显示单个 `&`），保留 `&&`。
2. **省略号**：统一使用 Unicode 省略号 `…`（U+2026），不改为 `...`（除非原文就是代码/命令）。
3. **标点符号**：
   - 完整中文句子与说明使用全角中文标点：`，。？！：；（）“”`。
   - 独立短标签/按钮末尾不加句号。
4. **中英混排空格**：
   - 中文与英文单词、数字之间保留一个半角空格（如 `提交到 GitHub`、`已选择 3 个文件`、`创建 Pull Request`）。
   - 全角标点紧邻英文/数字时不加多余空格（如 `支持 GitHub Enterprise（企业版）。`）。
5. **JSX 断句空格**：
   - 若原文用于 React 子节点拼接（如 `"Are you sure you want to delete "` + `<strong>{name}</strong>` + `"?"`），保留必要的边界空格：`"确定要删除 "` + `<strong>{name}</strong>` + `" 吗？"`。
6. **模板字面量占位符 (`${0}`, `${1}`)**：
   - 允许根据自然中文语序重排占位符（如 `Push ${0} to ${1}` → `向 ${1} 推送 ${0}`）。
   - 禁止越界或无故丢弃占位符；若英文仅用于单复数后缀且中文无需区分，须显式标注 `"allowDrop": true` 并在审核中确认不会丢失动态语义。
7. **绝不翻译的内容**：
   - `git.exe` 原始参数与 stdout/stderr 正则匹配模式
   - 外部应用品牌名（Visual Studio Code、Sublime Text、WebStorm、Cursor、PowerShell、Git Bash 等）
   - 快捷键（`Ctrl+Shift+P`、`CmdOrCtrl+N`）
   - 开源许可证法律正文
   - 内部调试日志（`console.*` / `log.*`）与 `assert` 断言文本
