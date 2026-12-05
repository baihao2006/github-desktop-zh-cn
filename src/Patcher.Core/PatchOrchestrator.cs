using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Text;

namespace GitHubDesktopZhCn.Core
{
    public sealed class PatchOptions
    {
        public bool OptimizeFonts { get; set; } = true;
        public bool DryRun { get; set; } = false;
        public bool ForceOnExternalModification { get; set; } = false;
    }

    public sealed class PatchSummary
    {
        public string DesktopVersion { get; set; }
        public string PackVersion { get; set; }
        public bool DryRun { get; set; }
        public bool UsedFallbackNoSourceMap { get; set; }
        public int TotalStringsReplaced { get; set; }
        public int TotalTemplatesReplaced { get; set; }
        public int TotalReplacements => TotalStringsReplaced + TotalTemplatesReplaced;
        public int FilesModified { get; set; }
        public long ElapsedMs { get; set; }
        public List<BundlePatchResult> BundleResults { get; } = new List<BundlePatchResult>();
    }

    /// <summary>
    /// Shared orchestration layer invoked by both WPF GUI and CLI.
    /// </summary>
    public static class PatchOrchestrator
    {
        private static readonly string[] HtmlFiles = { "index.html", "crash.html" };
        private static readonly string[] CssFiles = { "renderer.css", "crash.css" };

        public static PatchSummary ApplyPatch(
            DesktopVersionInfo target,
            DictionaryPack pack,
            PatchOptions options,
            Action<string> log = null,
            Action<int, string> progress = null)
        {
            if (target == null) throw new ArgumentNullException(nameof(target));
            if (pack == null) throw new ArgumentNullException(nameof(pack));
            options = options ?? new PatchOptions();

            var sw = Stopwatch.StartNew();
            var summary = new PatchSummary
            {
                DesktopVersion = target.Version,
                PackVersion = pack.PackVersion,
                DryRun = options.DryRun,
            };

            if (target.State == LocalizationState.BackupCorrupted)
                throw new InvalidOperationException($"版本 v{target.Version} 的原始备份不完整或已损坏，请检查 {target.BackupDir}。");

            if (target.State == LocalizationState.ExternallyModified && !options.ForceOnExternalModification)
                throw new InvalidOperationException($"版本 v{target.Version} 似乎已包含第三方汉化改动且无本工具备份。为避免覆盖不纯净的原文件，请先重装/使用官方原版，或开启强制继续。");

            var trackedFiles = new List<string>();
            foreach (var b in pack.Bundles)
                if (File.Exists(Path.Combine(target.AppDir, b))) trackedFiles.Add(b);
            foreach (var h in HtmlFiles)
                if (File.Exists(Path.Combine(target.AppDir, h))) trackedFiles.Add(h);
            foreach (var c in CssFiles)
                if (File.Exists(Path.Combine(target.AppDir, c))) trackedFiles.Add(c);

            log?.Invoke($"开始{(options.DryRun ? "预演" : "汉化")} GitHub Desktop v{target.Version}（词库 v{pack.PackVersion} · {pack.SourceLabel}）");
            if (!string.Equals(target.Version, pack.TargetDesktopVersion, StringComparison.OrdinalIgnoreCase))
            {
                log?.Invoke($"  [提示] 当前词库针对 v{pack.TargetDesktopVersion} 制作，正以跨版本精准匹配模式处理 v{target.Version}。");
            }

            progress?.Invoke(5, "校验与创建原始备份…");
            BackupManifest manifest = null;
            if (!options.DryRun)
            {
                manifest = BackupManager.EnsureBackup(target.AppDir, target.BackupDir, target.Version, trackedFiles, log);
            }
            else
            {
                manifest = BackupManager.TryReadManifest(target.BackupDir);
            }

            // Always read from immutable `.zh-cn-backup\` when present so `.js.map` byte offsets match 100%!
            bool readFromBackup = manifest != null && BackupManager.VerifyBackupFilesExist(target.BackupDir, manifest);
            if (readFromBackup)
                log?.Invoke("  [基准] 已从 SHA-256 校验通过的原始备份读取源文件（确保 SourceMap 精确对齐与幂等重打）。");

            var outputContents = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);

            int totalSteps = pack.Bundles.Count + 2;
            int step = 0;

            foreach (var bundle in pack.Bundles)
            {
                step++;
                string liveJs = Path.Combine(target.AppDir, bundle);
                if (!File.Exists(liveJs)) continue;

                string srcJs = (readFromBackup && manifest.OriginalHashes.ContainsKey(bundle))
                    ? Path.Combine(target.BackupDir, bundle)
                    : liveJs;

                int pct = 10 + (int)(step * 70.0 / Math.Max(1, totalSteps));
                progress?.Invoke(pct, $"正在解析并汉化 {bundle}…");

                SourceMapDecoder sm = null;
                string mapPath = liveJs + ".map";
                if (File.Exists(mapPath))
                {
                    try
                    {
                        sm = SourceMapDecoder.LoadFromFile(mapPath);
                    }
                    catch (Exception ex)
                    {
                        log?.Invoke($"  [警告] 解析 {bundle}.map 失败，将降级为安全 UI 上下文模式：{ex.Message}");
                    }
                }
                else
                {
                    summary.UsedFallbackNoSourceMap = true;
                    log?.Invoke($"  [提示] 未找到 {bundle}.map，已启用无 SourceMap 安全降级模式。");
                }

                string code = File.ReadAllText(srcJs, Encoding.UTF8);
                var bRes = JsPatchEngine.PatchBundle(bundle, code, sm, pack);
                summary.BundleResults.Add(bRes);
                summary.TotalStringsReplaced += bRes.StringsReplaced;
                summary.TotalTemplatesReplaced += bRes.TemplatesReplaced;

                if (bRes.TotalReplacements > 0 || (readFromBackup && manifest.IsPatched))
                {
                    outputContents[bundle] = bRes.OutputCode;
                    if (bRes.TotalReplacements > 0) summary.FilesModified++;
                }

                log?.Invoke($"  [{bundle}] 字符串 {bRes.StringsReplaced} 处 + 模板 {bRes.TemplatesReplaced} 处（耗时 {bRes.ElapsedMs} ms，{(bRes.UsedSourceMap ? "SourceMap 精确模式" : "安全降级模式")}）");
            }

            // HTML lang="zh-CN"
            progress?.Invoke(84, "正在更新 HTML 语言标记与字体样式…");
            foreach (var h in HtmlFiles)
            {
                string liveH = Path.Combine(target.AppDir, h);
                if (!File.Exists(liveH)) continue;
                string srcH = (readFromBackup && manifest.OriginalHashes.ContainsKey(h))
                    ? Path.Combine(target.BackupDir, h)
                    : liveH;
                string origHtml = File.ReadAllText(srcH, Encoding.UTF8);
                string patchedHtml = AssetPatcher.PatchHtmlLang(origHtml, out bool changed);
                if (changed)
                {
                    outputContents[h] = patchedHtml;
                    summary.FilesModified++;
                    log?.Invoke($"  [{h}] 已添加 lang=\"zh-CN\"");
                }
            }

            // CSS sans-serif CJK font optimization (toggleable; restores original CSS when disabled on re-patch!)
            foreach (var c in CssFiles)
            {
                string liveC = Path.Combine(target.AppDir, c);
                if (!File.Exists(liveC)) continue;
                string srcC = (readFromBackup && manifest.OriginalHashes.ContainsKey(c))
                    ? Path.Combine(target.BackupDir, c)
                    : liveC;
                string origCss = File.ReadAllText(srcC, Encoding.UTF8);
                if (options.OptimizeFonts)
                {
                    string patchedCss = AssetPatcher.PatchCssSansFont(origCss, out bool changed);
                    if (changed)
                    {
                        outputContents[c] = patchedCss;
                        summary.FilesModified++;
                        log?.Invoke($"  [{c}] 已优化 UI 中文字体（Microsoft YaHei UI，保留代码等宽字体）");
                    }
                }
                else if (readFromBackup && manifest.FontOptimized)
                {
                    // Restore original unpatched CSS cleanly when user turns font optimization off
                    outputContents[c] = origCss;
                    log?.Invoke($"  [{c}] 已恢复官方默认字体样式");
                }
            }

            if (!options.DryRun)
            {
                progress?.Invoke(92, "正在原子写入并校验 SHA-256…");
                var hashes = BackupManager.CommitFilesAtomically(target.AppDir, target.BackupDir, outputContents, log);

                // Merge hashes for untouched tracked files
                manifest.PatchedHashes.Clear();
                foreach (var kv in manifest.OriginalHashes)
                {
                    manifest.PatchedHashes[kv.Key] = hashes.TryGetValue(kv.Key, out string nh) ? nh : kv.Value;
                }
                manifest.IsPatched = true;
                manifest.PackVersion = pack.PackVersion;
                manifest.PackSource = pack.SourceLabel;
                manifest.PatchedAt = DateTime.UtcNow.ToString("o");
                manifest.FontOptimized = options.OptimizeFonts;
                manifest.TotalReplacements = summary.TotalReplacements;
                BackupManager.WriteManifest(target.BackupDir, manifest);
            }

            sw.Stop();
            summary.ElapsedMs = sw.ElapsedMilliseconds;
            progress?.Invoke(100, options.DryRun ? "预演完成" : "汉化完成");
            log?.Invoke($"完成！共替换 {summary.TotalReplacements:N0} 处文本（字符串 {summary.TotalStringsReplaced:N0} + 模板 {summary.TotalTemplatesReplaced:N0}），涉及 {summary.FilesModified} 个文件，总耗时 {summary.ElapsedMs} ms。");
            return summary;
        }
    }
}
