using System;
using System.IO;
using System.Net;
using System.Net.Http;
using System.Text;
using System.Threading;
using System.Threading.Tasks;

namespace GitHubDesktopZhCn.Core
{
    public sealed class UpdateCheckResult
    {
        public string LatestTag { get; set; }
        public string ReleaseUrl { get; set; }
        public string ReleaseNotes { get; set; }
        public string PublishedAt { get; set; }
        public string PackDownloadUrl { get; set; }
        public string ExeDownloadUrl { get; set; }
        public bool HasNewerRelease { get; set; }
    }

    /// <summary>
    /// Manual-only update checker pointing at `baihao2006/github-desktop-zh-cn` GitHub Releases.
    /// Zero background telemetry or automatic network calls on startup.
    /// </summary>
    public static class UpdateChecker
    {
        public const string RepoOwner = "baihao2006";
        public const string RepoName = "github-desktop-zh-cn";
        public const string RepoUrl = "https://github.com/" + RepoOwner + "/" + RepoName;
        public const string LatestReleaseApiUrl = "https://api.github.com/repos/" + RepoOwner + "/" + RepoName + "/releases/latest";

        private static readonly HttpClient Client = CreateClient();

        private static HttpClient CreateClient()
        {
            ConfigureTls();
            var c = new HttpClient { Timeout = TimeSpan.FromSeconds(12) };
            c.DefaultRequestHeaders.UserAgent.ParseAdd("GitHubDesktop-zh-CN-Patcher/1.0");
            c.DefaultRequestHeaders.Accept.ParseAdd("application/vnd.github+json");
            return c;
        }

        private static void ConfigureTls()
        {
            try
            {
                // TLS 1.2 (3072) | TLS 1.3 (12288 on Win10 2004+ / Win11)
                ServicePointManager.SecurityProtocol |= SecurityProtocolType.Tls12;
                try { ServicePointManager.SecurityProtocol |= (SecurityProtocolType)12288; } catch { }
            }
            catch { }
        }

        public static async Task<UpdateCheckResult> CheckLatestAsync(string currentVersion, CancellationToken ct = default(CancellationToken))
        {
            using (var resp = await Client.GetAsync(LatestReleaseApiUrl, ct).ConfigureAwait(false))
            {
                if (resp.StatusCode == HttpStatusCode.NotFound)
                    throw new InvalidOperationException("仓库尚未发布任何 GitHub Release（404）。");
                resp.EnsureSuccessStatusCode();
                string json = await resp.Content.ReadAsStringAsync().ConfigureAwait(false);
                var root = SimpleJson.ParseObject(json);

                string tag = SimpleJson.GetString(root, "tag_name", "");
                var res = new UpdateCheckResult
                {
                    LatestTag = tag,
                    ReleaseUrl = SimpleJson.GetString(root, "html_url", RepoUrl + "/releases"),
                    ReleaseNotes = SimpleJson.GetString(root, "body", ""),
                    PublishedAt = SimpleJson.GetString(root, "published_at", ""),
                    HasNewerRelease = DesktopDiscovery.CompareSemVer(tag, currentVersion) > 0,
                };

                var assets = SimpleJson.GetArray(root, "assets");
                if (assets != null)
                {
                    foreach (var item in assets)
                    {
                        var a = item as System.Collections.Generic.Dictionary<string, object>;
                        if (a == null) continue;
                        string name = SimpleJson.GetString(a, "name", "");
                        string url = SimpleJson.GetString(a, "browser_download_url", "");
                        if (name.Equals("zh-cn.pack.json", StringComparison.OrdinalIgnoreCase)
                            || name.Equals("zh-cn.pack.json.gz", StringComparison.OrdinalIgnoreCase))
                        {
                            if (res.PackDownloadUrl == null || name.EndsWith(".json", StringComparison.OrdinalIgnoreCase))
                                res.PackDownloadUrl = url;
                        }
                        else if (name.EndsWith(".exe", StringComparison.OrdinalIgnoreCase))
                        {
                            res.ExeDownloadUrl = url;
                        }
                    }
                }
                return res;
            }
        }

        public static async Task<string> DownloadPackAsync(string downloadUrl, string versionTag, CancellationToken ct = default(CancellationToken))
        {
            if (string.IsNullOrWhiteSpace(downloadUrl))
                throw new ArgumentException("无效的词库下载地址。");

            string cacheDir = Path.Combine(
                Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
                "GitHubDesktop-zh-CN",
                "packs");
            Directory.CreateDirectory(cacheDir);

            string safeTag = string.IsNullOrEmpty(versionTag) ? "latest" : versionTag.Replace('/', '_').Replace('\\', '_');
            string ext = downloadUrl.EndsWith(".gz", StringComparison.OrdinalIgnoreCase) ? ".json.gz" : ".json";
            string target = Path.Combine(cacheDir, $"zh-cn.pack-{safeTag}{ext}");
            string tmp = target + ".tmp";

            using (var resp = await Client.GetAsync(downloadUrl, ct).ConfigureAwait(false))
            {
                resp.EnsureSuccessStatusCode();
                byte[] bytes = await resp.Content.ReadAsByteArrayAsync().ConfigureAwait(false);
                File.WriteAllBytes(tmp, bytes);
            }

            // Validate before accepting!
            DictionaryPack.LoadFromFile(tmp);
            if (File.Exists(target)) File.Delete(target);
            File.Move(tmp, target);
            return target;
        }
    }
}
