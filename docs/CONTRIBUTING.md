# 贡献指南（CONTRIBUTING）

欢迎提交 PR 修正译文、补充新版本 GitHub Desktop 的新增词条或改进补丁引擎！

## 1. 翻译原则

所有译文必须遵守 [`docs/GLOSSARY.md`](./GLOSSARY.md) 中的统一术语表与排版规范，重点注意：

- **禁止混译核心术语**：例如 `Stash` 统一译为 **贮藏**（严禁译为“暂存”），`Repository` → **仓库**，`Branch` → **分支**，`Commit` → **提交**，`Fetch` → **获取**，`Rebase` → **变基**，`Squash` → **压缩**，`Cherry-pick` → **拣选**，`Worktree` → **工作树**，`Clipboard` → **剪贴板**，`Account` → **账户**。
- **Windows 菜单加速键**：`&File` → `文件(&F)`，`New &repository…` → `新建仓库(&R)…`（省略号 `…` 放在 `(&X)` 之后）。
- **JSX 断句边界空格**：若词条用于 React 子节点拼接（如 `"Delete branch "` + `<strong>{name}</strong>` + `"?"`），请保留前后空格并为短词/标点保留 `role`、`prevLit`/`nextLit` 锚点。
- **绝不翻译非 UI 文本**：Git CLI 参数、stdout/stderr 解析关键字、枚举键值、内部调试日志、Copilot LLM 系统提示词、外部编辑器品牌名与开源许可证正文。

## 2. 跟进 GitHub Desktop 新版本词条

假设本机已更新到 `app-3.x.y`：

```powershell
# 1. 安装 Node.js AST 工具依赖（仅 acorn）
cd tools && npm ci && cd ..

# 2. 对比旧版与新版差异（可选）
node tools/diff-versions.mjs `
  --old "$env:LOCALAPPDATA\GitHubDesktop\app-3.7.1\resources\app" `
  --new "$env:LOCALAPPDATA\GitHubDesktop\app-3.x.y\resources\app" `
  --out .work/diff.json

# 3. 审计当前词库对新版的覆盖率，并导出缺失词条（带原始 TS/TSX 上下文）
node tools/audit.mjs `
  --app "$env:LOCALAPPDATA\GitHubDesktop\app-3.x.y\resources\app" `
  --dump-missing .work/missing.json

# 4. 将新译文补充至 locales/zh-CN/<对应模块>.json，更新 locales/zh-CN/meta.json

# 5. 重新审计、编译词库、跑单元测试并生成单文件 .exe
.\build.ps1 -AppDir "$env:LOCALAPPDATA\GitHubDesktop\app-3.x.y\resources\app"
node --test tools/test/parity.test.mjs
```

## 3. 提交 PR 前检查清单

- [ ] `node tools/audit.mjs --schema-only` 0 error
- [ ] 已运行 `node tools/build-pack.mjs` 更新 `dist/zh-cn.pack.json` 与 `dist/zh-cn.pack.json.gz`
- [ ] `dotnet run --project src/Patcher.Tests/Patcher.Tests.csproj -c Release` 全部通过
- [ ] 不要把 `.work/` 临时提取文件或本地 `.zh-cn-backup/` 提交到 Git
