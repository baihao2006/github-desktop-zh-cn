using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Text;
using System.Text.RegularExpressions;

namespace GitHubDesktopZhCn.Core
{
    public enum LocalizationState
    {
        OriginalEnglish,
        Localized,
        ExternallyModified,
        BackupCorrupted,
    }

    public sealed class DesktopVersionInfo
    {
        public string Version { get; set; }
        public string RootDir { get; set; }      // e.g. ...\GitHubDesktop
        public string VersionDir { get; set; }   // e.g. ...\GitHubDesktop\app-3.7.1
        public string AppDir { get; set; }       // e.g. ...\GitHubDesktop\app-3.7.1\resources\app
        public string ExePath { get; set; }      // e.g. ...\GitHubDesktop\app-3.7.1\GitHubDesktop.exe
        public string BackupDir { get; set; }    // e.g. ...\GitHubDesktop\app-3.7.1\.zh-cn-backup
        public bool IsLatest { get; set; }
        public bool IsRunning { get; set; }
        public bool HasSourceMaps { get; set; }
        public bool HasBackup { get; set; }
        public LocalizationState State { get; set; }
        public string AppliedPackVersion { get; set; }
        public string AppliedAt { get; set; }
        public int AppliedReplacements { get; set; }
        public bool FontOptimized { get; set; }
        public string StateNote { get; set; }

        public string DisplayLabel => $"v{Version}";
    }

    public sealed class DesktopRootCandidate
    {
        public string Label { get; set; }
        public string Path { get; set; }
        public bool Exists { get; set; }
    }

    public static class DesktopDiscovery
    {
        private static readonly Regex AppDirRegex = new Regex(@"^app-(\d+\.\d+\.\d+(?:-[A-Za-z0-9.-]+)?)$", RegexOptions.IgnoreCase | RegexOptions.Compiled);

        public static List<DesktopRootCandidate> GetKnownRoots()
        {
            string local = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
            var list = new List<DesktopRootCandidate>
            {
                new DesktopRootCandidate
                {
                    Label = "正式版",
                    Path = Path.Combine(local, "GitHubDesktop"),
                },
                new DesktopRootCandidate
                {
                    Label = "Beta 版",
                    Path = Path.Combine(local, "GitHubDesktopBeta"),
                },
            };
            foreach (var c in list) c.Exists = Directory.Exists(c.Path);
            return list;
        }

        public static string GetDefaultRootPath()
        {
            var roots = GetKnownRoots();
            foreach (var r in roots)
                if (r.Exists && DiscoverVersions(r.Path).Count > 0) return r.Path;
            return roots[0].Path;
        }

        /// <summary>
        /// Accepts either the Squirrel root (`...\GitHubDesktop`), a version folder (`...\app-3.7.1`),
        /// or directly `...\resources\app`. Skips any `.dead` Squirrel folders.
        /// </summary>
        public static List<DesktopVersionInfo> DiscoverVersions(string inputPath)
        {
            var results = new List<DesktopVersionInfo>();
            if (string.IsNullOrWhiteSpace(inputPath) || !Directory.Exists(inputPath))
                return results;

            string full = Path.GetFullPath(inputPath.TrimEnd('\\', '/'));
            var runningDirs = GetRunningExeDirectories();

            // Case 1: user pointed straight to `resources\app`
            if (File.Exists(Path.Combine(full, "renderer.js")) && File.Exists(Path.Combine(full, "package.json")))
            {
                string verDir = Directory.GetParent(Directory.GetParent(full)?.FullName ?? full)?.FullName ?? full;
                string rootDir = Directory.GetParent(verDir)?.FullName ?? verDir;
                var info = InspectVersionDir(rootDir, verDir, full, runningDirs);
                if (info != null) { info.IsLatest = true; results.Add(info); }
                return results;
            }

            // Case 2: user pointed to a single `app-x.y.z` folder
            string directApp = Path.Combine(full, "resources", "app");
            if (File.Exists(Path.Combine(directApp, "renderer.js")) && !File.Exists(Path.Combine(full, ".dead")))
            {
                string rootDir = Directory.GetParent(full)?.FullName ?? full;
                var info = InspectVersionDir(rootDir, full, directApp, runningDirs);
                if (info != null) { info.IsLatest = true; results.Add(info); }
                return results;
            }

            // Case 3: standard Squirrel root containing `app-*` subdirectories
            string[] subDirs;
            try { subDirs = Directory.GetDirectories(full, "app-*"); }
            catch { return results; }

            foreach (var dir in subDirs)
            {
                string folderName = Path.GetFileName(dir);
                if (!AppDirRegex.IsMatch(folderName)) continue;
                if (File.Exists(Path.Combine(dir, ".dead"))) continue;
                string appDir = Path.Combine(dir, "resources", "app");
                if (!File.Exists(Path.Combine(appDir, "renderer.js"))) continue;
                var info = InspectVersionDir(full, dir, appDir, runningDirs);
                if (info != null) results.Add(info);
            }

            results.Sort((a, b) => CompareSemVer(b.Version, a.Version));
            if (results.Count > 0) results[0].IsLatest = true;
            return results;
        }

        private static DesktopVersionInfo InspectVersionDir(string rootDir, string verDir, string appDir, HashSet<string> runningDirs)
        {
            string version = ReadPackageVersion(Path.Combine(appDir, "package.json"));
            if (string.IsNullOrEmpty(version))
            {
                var m = AppDirRegex.Match(Path.GetFileName(verDir));
                version = m.Success ? m.Groups[1].Value : "0.0.0";
            }

            string backupDir = Path.Combine(verDir, BackupManager.BackupFolderName);
            string exePath = Path.Combine(verDir, "GitHubDesktop.exe");
            bool isRunning = runningDirs.Contains(NormalizePath(verDir));
            bool hasMaps = File.Exists(Path.Combine(appDir, "renderer.js.map")) && File.Exists(Path.Combine(appDir, "main.js.map"));

            var info = new DesktopVersionInfo
            {
                Version = version,
                RootDir = rootDir,
                VersionDir = verDir,
                AppDir = appDir,
                ExePath = exePath,
                BackupDir = backupDir,
                IsRunning = isRunning,
                HasSourceMaps = hasMaps,
            };

            var manifest = BackupManager.TryReadManifest(backupDir);
            if (manifest != null)
            {
                info.HasBackup = true;
                info.AppliedPackVersion = manifest.PackVersion;
                info.AppliedAt = manifest.PatchedAt;
                info.AppliedReplacements = manifest.TotalReplacements;
                info.FontOptimized = manifest.FontOptimized;

                if (!BackupManager.VerifyBackupFilesExist(backupDir, manifest))
                {
                    info.State = LocalizationState.BackupCorrupted;
                    info.StateNote = "备份文件缺失，建议勿覆盖备份";
                }
                else if (manifest.IsPatched)
                {
                    info.State = LocalizationState.Localized;
                    info.StateNote = $"已汉化（词库 v{manifest.PackVersion}，共替换 {manifest.TotalReplacements:N0} 处）";
                }
                else
                {
                    info.State = LocalizationState.OriginalEnglish;
                    info.StateNote = "已还原为英文原版（保留原始备份）";
                }
            }
            else
            {
                // Detect if renderer.js already contains significant CJK (e.g., third-party localization)
                int cjkSample = CountSampleCjk(Path.Combine(appDir, "renderer.js"));
                if (cjkSample >= 50)
                {
                    info.State = LocalizationState.ExternallyModified;
                    info.StateNote = "检测到疑似第三方汉化改动（无本工具备份）";
                }
                else
                {
                    info.State = LocalizationState.OriginalEnglish;
                    info.StateNote = hasMaps ? "官方英文原版（含 SourceMap，支持精确汉化）" : "官方英文原版（无 SourceMap，将启用安全降级模式）";
                }
            }

            return info;
        }

        private static string ReadPackageVersion(string pkgPath)
        {
            try
            {
                if (!File.Exists(pkgPath)) return null;
                var obj = SimpleJson.ParseObject(File.ReadAllText(pkgPath, Encoding.UTF8));
                return SimpleJson.GetString(obj, "version");
            }
            catch { return null; }
        }

        private static int CountSampleCjk(string jsPath)
        {
            try
            {
                // Read first 512 KB + last 512 KB for fast detection without holding full file
                using (var fs = File.OpenRead(jsPath))
                {
                    int cjk = 0;
                    var buf = new byte[Math.Min(524288, (int)fs.Length)];
                    int read = fs.Read(buf, 0, buf.Length);
                    string s = Encoding.UTF8.GetString(buf, 0, read);
                    for (int i = 0; i < s.Length; i++)
                        if (s[i] >= '\u4E00' && s[i] <= '\u9FFF') cjk++;

                    if (cjk < 50 && fs.Length > buf.Length)
                    {
                        fs.Seek(-buf.Length, SeekOrigin.End);
                        read = fs.Read(buf, 0, buf.Length);
                        s = Encoding.UTF8.GetString(buf, 0, read);
                        for (int i = 0; i < s.Length; i++)
                            if (s[i] >= '\u4E00' && s[i] <= '\u9FFF') cjk++;
                    }
                    return cjk;
                }
            }
            catch { return 0; }
        }

        private static HashSet<string> GetRunningExeDirectories()
        {
            var set = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            try
            {
                foreach (var p in Process.GetProcessesByName("GitHubDesktop"))
                {
                    try
                    {
                        string path = p.MainModule?.FileName;
                        if (!string.IsNullOrEmpty(path))
                            set.Add(NormalizePath(Path.GetDirectoryName(path)));
                    }
                    catch { /* ignore access denied on unrelated sessions */ }
                    finally { p.Dispose(); }
                }
            }
            catch { }
            return set;
        }

        private static string NormalizePath(string p)
        {
            if (string.IsNullOrEmpty(p)) return string.Empty;
            return Path.GetFullPath(p).TrimEnd('\\', '/');
        }

        public static int CompareSemVer(string a, string b)
        {
            ParseSemVer(a, out int aMaj, out int aMin, out int aPat, out string aPre);
            ParseSemVer(b, out int bMaj, out int bMin, out int bPat, out string bPre);
            int c = aMaj.CompareTo(bMaj);
            if (c != 0) return c;
            c = aMin.CompareTo(bMin);
            if (c != 0) return c;
            c = aPat.CompareTo(bPat);
            if (c != 0) return c;
            if (string.IsNullOrEmpty(aPre) && !string.IsNullOrEmpty(bPre)) return 1;
            if (!string.IsNullOrEmpty(aPre) && string.IsNullOrEmpty(bPre)) return -1;
            return string.Compare(aPre, bPre, StringComparison.OrdinalIgnoreCase);
        }

        private static void ParseSemVer(string s, out int maj, out int min, out int pat, out string pre)
        {
            maj = min = pat = 0;
            pre = string.Empty;
            if (string.IsNullOrWhiteSpace(s)) return;
            s = s.Trim();
            if (s.StartsWith("v", StringComparison.OrdinalIgnoreCase)) s = s.Substring(1);
            int dash = s.IndexOf('-');
            if (dash >= 0) { pre = s.Substring(dash + 1); s = s.Substring(0, dash); }
            var parts = s.Split('.');
            if (parts.Length > 0) int.TryParse(parts[0], out maj);
            if (parts.Length > 1) int.TryParse(parts[1], out min);
            if (parts.Length > 2) int.TryParse(parts[2], out pat);
        }
    }
}
