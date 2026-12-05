using System;
using System.Collections.Generic;
using System.IO;
using System.Security.Cryptography;
using System.Text;

namespace GitHubDesktopZhCn.Core
{
    public sealed class BackupManifest
    {
        public int FormatVersion { get; set; } = 1;
        public string DesktopVersion { get; set; }
        public string CreatedAt { get; set; }
        public string PatchedAt { get; set; }
        public string PackVersion { get; set; }
        public string PackSource { get; set; }
        public bool IsPatched { get; set; }
        public bool FontOptimized { get; set; }
        public int TotalReplacements { get; set; }
        public Dictionary<string, string> OriginalHashes { get; set; } = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        public Dictionary<string, string> PatchedHashes { get; set; } = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
    }

    public sealed class VerifyResult
    {
        public bool Ok { get; set; }
        public bool HasBackup { get; set; }
        public bool BackupIntegrityOk { get; set; }
        public bool LiveMatchesPatched { get; set; }
        public bool LiveMatchesOriginal { get; set; }
        public List<string> Issues { get; } = new List<string>();
    }

    /// <summary>
    /// Manages checksum-verified `.zh-cn-backup\` snapshots, idempotent reads from original files,
    /// atomic `.zhcn.tmp` replacement with automatic rollback, and lossless SHA-256 restore.
    /// </summary>
    public static class BackupManager
    {
        public const string BackupFolderName = ".zh-cn-backup";
        public const string ManifestFileName = "manifest.json";
        private static readonly UTF8Encoding Utf8NoBom = new UTF8Encoding(false);

        public static string ComputeSha256(string filePath)
        {
            using (var sha = SHA256.Create())
            using (var fs = File.OpenRead(filePath))
            {
                byte[] hash = sha.ComputeHash(fs);
                var sb = new StringBuilder(hash.Length * 2);
                for (int i = 0; i < hash.Length; i++)
                    sb.Append(hash[i].ToString("x2"));
                return sb.ToString();
            }
        }

        public static BackupManifest TryReadManifest(string backupDir)
        {
            string path = Path.Combine(backupDir, ManifestFileName);
            if (!File.Exists(path)) return null;
            try
            {
                var root = SimpleJson.ParseObject(File.ReadAllText(path, Encoding.UTF8));
                var m = new BackupManifest
                {
                    FormatVersion = SimpleJson.GetInt(root, "formatVersion", 1),
                    DesktopVersion = SimpleJson.GetString(root, "desktopVersion", ""),
                    CreatedAt = SimpleJson.GetString(root, "createdAt", ""),
                    PatchedAt = SimpleJson.GetString(root, "patchedAt", ""),
                    PackVersion = SimpleJson.GetString(root, "packVersion", ""),
                    PackSource = SimpleJson.GetString(root, "packSource", ""),
                    IsPatched = SimpleJson.GetBool(root, "isPatched", false),
                    FontOptimized = SimpleJson.GetBool(root, "fontOptimized", false),
                    TotalReplacements = SimpleJson.GetInt(root, "totalReplacements", 0),
                };
                var orig = SimpleJson.GetObject(root, "originalHashes");
                if (orig != null)
                    foreach (var kv in orig)
                        if (kv.Value is string s) m.OriginalHashes[kv.Key] = s;
                var patched = SimpleJson.GetObject(root, "patchedHashes");
                if (patched != null)
                    foreach (var kv in patched)
                        if (kv.Value is string s) m.PatchedHashes[kv.Key] = s;
                return m;
            }
            catch
            {
                return null;
            }
        }

        public static void WriteManifest(string backupDir, BackupManifest m)
        {
            Directory.CreateDirectory(backupDir);
            var root = new Dictionary<string, object>
            {
                ["formatVersion"] = m.FormatVersion,
                ["desktopVersion"] = m.DesktopVersion ?? "",
                ["createdAt"] = m.CreatedAt ?? "",
                ["patchedAt"] = m.PatchedAt ?? "",
                ["packVersion"] = m.PackVersion ?? "",
                ["packSource"] = m.PackSource ?? "",
                ["isPatched"] = m.IsPatched,
                ["fontOptimized"] = m.FontOptimized,
                ["totalReplacements"] = m.TotalReplacements,
                ["originalHashes"] = m.OriginalHashes,
                ["patchedHashes"] = m.PatchedHashes,
            };
            string path = Path.Combine(backupDir, ManifestFileName);
            string tmp = path + ".zhcn.tmp";
            File.WriteAllText(tmp, SimpleJson.Stringify(root, pretty: true), Utf8NoBom);
            ReplaceFileSafe(tmp, path);
        }

        public static bool VerifyBackupFilesExist(string backupDir, BackupManifest m)
        {
            if (m == null || m.OriginalHashes.Count == 0) return false;
            foreach (var rel in m.OriginalHashes.Keys)
            {
                if (!File.Exists(Path.Combine(backupDir, rel))) return false;
            }
            return true;
        }

        /// <summary>
        /// Ensures an immutable original backup exists for every target file in `relFiles`.
        /// Never overwrites an already-backed-up original file!
        /// </summary>
        public static BackupManifest EnsureBackup(string appDir, string backupDir, string desktopVersion, IEnumerable<string> relFiles, Action<string> log = null)
        {
            Directory.CreateDirectory(backupDir);
            var manifest = TryReadManifest(backupDir);
            if (manifest == null)
            {
                manifest = new BackupManifest
                {
                    FormatVersion = 1,
                    DesktopVersion = desktopVersion,
                    CreatedAt = DateTime.UtcNow.ToString("o"),
                };
            }
            else
            {
                // Verify existing backup integrity before trusting it as base source
                foreach (var kv in manifest.OriginalHashes)
                {
                    string bp = Path.Combine(backupDir, kv.Key);
                    if (!File.Exists(bp))
                        throw new InvalidOperationException($"原始备份文件缺失：{kv.Key}。为防数据损坏已中止操作。");
                    string actual = ComputeSha256(bp);
                    if (!string.Equals(actual, kv.Value, StringComparison.OrdinalIgnoreCase))
                        throw new InvalidOperationException($"原始备份校验失败（SHA-256 不匹配）：{kv.Key}。为防数据损坏已中止操作。");
                }
            }

            bool addedAny = false;
            foreach (var rel in relFiles)
            {
                string livePath = Path.Combine(appDir, rel);
                if (!File.Exists(livePath)) continue;
                string bakPath = Path.Combine(backupDir, rel);
                if (!manifest.OriginalHashes.ContainsKey(rel))
                {
                    Directory.CreateDirectory(Path.GetDirectoryName(bakPath));
                    File.Copy(livePath, bakPath, overwrite: false);
                    string hash = ComputeSha256(bakPath);
                    manifest.OriginalHashes[rel] = hash;
                    addedAny = true;
                    log?.Invoke($"  [备份] {rel} (SHA-256: {hash.Substring(0, 12)}…)");
                }
            }

            if (addedAny || !File.Exists(Path.Combine(backupDir, ManifestFileName)))
            {
                WriteManifest(backupDir, manifest);
            }
            return manifest;
        }

        /// <summary>
        /// Atomically commits prepared UTF-8 contents to `appDir`, rolling back ALL touched files
        /// from `backupDir` if any write/replace fails.
        /// </summary>
        public static Dictionary<string, string> CommitFilesAtomically(
            string appDir,
            string backupDir,
            Dictionary<string, string> relToContent,
            Action<string> log = null)
        {
            var staged = new List<Tuple<string, string, string>>(); // (rel, tmpPath, livePath)
            var swapped = new List<string>();
            var newHashes = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);

            try
            {
                foreach (var kv in relToContent)
                {
                    string livePath = Path.Combine(appDir, kv.Key);
                    string tmpPath = livePath + ".zhcn.tmp";
                    File.WriteAllText(tmpPath, kv.Value, Utf8NoBom);
                    newHashes[kv.Key] = ComputeSha256(tmpPath);
                    staged.Add(Tuple.Create(kv.Key, tmpPath, livePath));
                }

                foreach (var item in staged)
                {
                    ReplaceFileSafe(item.Item2, item.Item3);
                    swapped.Add(item.Item1);
                }

                return newHashes;
            }
            catch (Exception ex)
            {
                log?.Invoke($"[错误] 写入失败，正在从备份自动回滚：{ex.Message}");
                foreach (var item in staged)
                {
                    try { if (File.Exists(item.Item2)) File.Delete(item.Item2); } catch { }
                }
                foreach (var rel in swapped)
                {
                    try
                    {
                        string bak = Path.Combine(backupDir, rel);
                        string live = Path.Combine(appDir, rel);
                        if (File.Exists(bak)) File.Copy(bak, live, overwrite: true);
                    }
                    catch { }
                }
                throw;
            }
        }

        public static void RestoreOriginal(string appDir, string backupDir, bool removeBackup = false, Action<string> log = null)
        {
            var manifest = TryReadManifest(backupDir);
            if (manifest == null || manifest.OriginalHashes.Count == 0)
                throw new InvalidOperationException("未找到有效的原始备份清单（.zh-cn-backup\\manifest.json）。");

            // Step 1: verify EVERY backup file BEFORE modifying live files
            foreach (var kv in manifest.OriginalHashes)
            {
                string bakPath = Path.Combine(backupDir, kv.Key);
                if (!File.Exists(bakPath))
                    throw new FileNotFoundException($"缺少原始备份文件：{kv.Key}", bakPath);
                string actual = ComputeSha256(bakPath);
                if (!string.Equals(actual, kv.Value, StringComparison.OrdinalIgnoreCase))
                    throw new InvalidOperationException($"原始备份文件 SHA-256 校验失败：{kv.Key}");
            }

            // Step 2: restore via temp swap and verify live SHA-256 matches original byte-for-byte
            foreach (var kv in manifest.OriginalHashes)
            {
                string bakPath = Path.Combine(backupDir, kv.Key);
                string livePath = Path.Combine(appDir, kv.Key);
                string tmpPath = livePath + ".zhcn.tmp";
                File.Copy(bakPath, tmpPath, overwrite: true);
                ReplaceFileSafe(tmpPath, livePath);
                string liveHash = ComputeSha256(livePath);
                if (!string.Equals(liveHash, kv.Value, StringComparison.OrdinalIgnoreCase))
                    throw new IOException($"还原后校验失败：{kv.Key}");
                log?.Invoke($"  [还原] {kv.Key} ✓ (SHA-256 一致)");
            }

            if (removeBackup)
            {
                Directory.Delete(backupDir, recursive: true);
            }
            else
            {
                manifest.IsPatched = false;
                manifest.PatchedHashes.Clear();
                manifest.TotalReplacements = 0;
                manifest.FontOptimized = false;
                WriteManifest(backupDir, manifest);
            }
        }

        public static VerifyResult Verify(string appDir, string backupDir)
        {
            var res = new VerifyResult();
            var manifest = TryReadManifest(backupDir);
            if (manifest == null)
            {
                res.HasBackup = false;
                res.Issues.Add("未找到 .zh-cn-backup\\manifest.json 备份清单。");
                return res;
            }
            res.HasBackup = true;
            res.BackupIntegrityOk = true;
            res.LiveMatchesOriginal = true;
            res.LiveMatchesPatched = manifest.IsPatched && manifest.PatchedHashes.Count > 0;

            foreach (var kv in manifest.OriginalHashes)
            {
                string bakPath = Path.Combine(backupDir, kv.Key);
                if (!File.Exists(bakPath))
                {
                    res.BackupIntegrityOk = false;
                    res.Issues.Add($"备份文件缺失：{kv.Key}");
                    continue;
                }
                string bakHash = ComputeSha256(bakPath);
                if (!string.Equals(bakHash, kv.Value, StringComparison.OrdinalIgnoreCase))
                {
                    res.BackupIntegrityOk = false;
                    res.Issues.Add($"备份 SHA-256 校验不匹配：{kv.Key}");
                }

                string livePath = Path.Combine(appDir, kv.Key);
                if (!File.Exists(livePath))
                {
                    res.LiveMatchesOriginal = false;
                    res.LiveMatchesPatched = false;
                    res.Issues.Add($"目标文件缺失：{kv.Key}");
                    continue;
                }
                string liveHash = ComputeSha256(livePath);
                if (!string.Equals(liveHash, kv.Value, StringComparison.OrdinalIgnoreCase))
                    res.LiveMatchesOriginal = false;

                if (manifest.IsPatched && manifest.PatchedHashes.TryGetValue(kv.Key, out string expectedPatched))
                {
                    if (!string.Equals(liveHash, expectedPatched, StringComparison.OrdinalIgnoreCase))
                    {
                        res.LiveMatchesPatched = false;
                        res.Issues.Add($"当前文件与已汉化记录不一致：{kv.Key}");
                    }
                }
            }

            res.Ok = res.BackupIntegrityOk && (manifest.IsPatched ? res.LiveMatchesPatched : res.LiveMatchesOriginal);
            return res;
        }

        private static void ReplaceFileSafe(string tmpPath, string targetPath)
        {
            if (File.Exists(targetPath))
            {
                try
                {
                    File.Replace(tmpPath, targetPath, null, ignoreMetadataErrors: true);
                    return;
                }
                catch (PlatformNotSupportedException) { }
                catch (IOException)
                {
                    // Fallback if file ACL/handle quirks happen across volumes
                    File.Copy(tmpPath, targetPath, overwrite: true);
                    File.Delete(tmpPath);
                    return;
                }
            }
            File.Move(tmpPath, targetPath);
        }
    }
}
