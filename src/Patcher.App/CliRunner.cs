using System;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Text;
using GitHubDesktopZhCn.Core;

namespace GitHubDesktopZhCn
{
    internal static class CliRunner
    {
        private const int ATTACH_PARENT_PROCESS = -1;
        private const int STD_OUTPUT_HANDLE = -11;
        private const uint FILE_TYPE_CHAR = 0x0002;
        private const uint FILE_TYPE_UNKNOWN = 0x0000;

        [DllImport("kernel32.dll", SetLastError = true)]
        private static extern bool AttachConsole(int dwProcessId);

        [DllImport("kernel32.dll", SetLastError = true)]
        private static extern bool FreeConsole();

        [DllImport("kernel32.dll", SetLastError = true)]
        private static extern IntPtr GetStdHandle(int nStdHandle);

        [DllImport("kernel32.dll")]
        private static extern uint GetFileType(IntPtr hFile);

        public static int Run(string[] args)
        {
            bool attached = false;
            try
            {
                // Preserve stdout/stderr redirection (pipes/files in PowerShell/CI); only attach console if not redirected.
                IntPtr hOut = GetStdHandle(STD_OUTPUT_HANDLE);
                uint ftype = (hOut != IntPtr.Zero && hOut != new IntPtr(-1)) ? GetFileType(hOut) : FILE_TYPE_UNKNOWN;
                if (ftype == FILE_TYPE_UNKNOWN)
                {
                    attached = AttachConsole(ATTACH_PARENT_PROCESS);
                    if (attached)
                    {
                        var stdOut = new StreamWriter(Console.OpenStandardOutput(), new UTF8Encoding(false)) { AutoFlush = true };
                        var stdErr = new StreamWriter(Console.OpenStandardError(), new UTF8Encoding(false)) { AutoFlush = true };
                        Console.SetOut(stdOut);
                        Console.SetError(stdErr);
                    }
                }
                else if (ftype == FILE_TYPE_CHAR)
                {
                    try { Console.OutputEncoding = new UTF8Encoding(false); } catch { }
                }
                else
                {
                    // Redirected pipe/file: SetConsoleOutputCP throws on non-console handles in .NET 4.8;
                    // wrap the standard stream directly with UTF-8 (no BOM) so callers always read clean UTF-8!
                    var stdOut = new StreamWriter(Console.OpenStandardOutput(), new UTF8Encoding(false)) { AutoFlush = true };
                    var stdErr = new StreamWriter(Console.OpenStandardError(), new UTF8Encoding(false)) { AutoFlush = true };
                    Console.SetOut(stdOut);
                    Console.SetError(stdErr);
                }
            }
            catch { }

            try
            {
                return Execute(args);
            }
            catch (Exception ex)
            {
                Console.Error.WriteLine("[错误] " + ex.Message);
                return 1;
            }
            finally
            {
                try { Console.Out.Flush(); Console.Error.Flush(); } catch { }
                if (attached) { try { FreeConsole(); } catch { } }
            }
        }

        private static int Execute(string[] args)
        {
            string mode = null;
            string path = null;
            string version = "latest";
            string dictPath = null;
            bool optimizeFonts = true;
            bool restart = false;
            bool closeRunning = false;
            bool dryRun = false;
            bool quiet = false;
            bool force = false;

            for (int i = 0; i < args.Length; i++)
            {
                string a = args[i];
                switch (a.ToLowerInvariant())
                {
                    case "-h":
                    case "--help":
                    case "/?":
                        PrintHelp();
                        return 0;
                    case "--version-info":
                        PrintVersion();
                        return 0;
                    case "--status": mode = "status"; break;
                    case "--patch":
                    case "--apply": mode = "patch"; break;
                    case "--restore": mode = "restore"; break;
                    case "--verify": mode = "verify"; break;
                    case "--path":
                    case "-p":
                        if (i + 1 >= args.Length) throw new ArgumentException("缺少 --path 参数值。");
                        path = args[++i];
                        break;
                    case "--version":
                    case "-v":
                        if (i + 1 >= args.Length) throw new ArgumentException("缺少 --version 参数值。");
                        version = args[++i];
                        break;
                    case "--dict":
                    case "-d":
                        if (i + 1 >= args.Length) throw new ArgumentException("缺少 --dict 参数值。");
                        dictPath = args[++i];
                        break;
                    case "--no-font": optimizeFonts = false; break;
                    case "--restart": restart = true; closeRunning = true; break;
                    case "--close": closeRunning = true; break;
                    case "--dry-run": dryRun = true; break;
                    case "--quiet":
                    case "-q": quiet = true; break;
                    case "--force": force = true; break;
                    default:
                        throw new ArgumentException($"未知参数：{a}（使用 --help 查看用法）");
                }
            }

            if (mode == null)
            {
                PrintHelp();
                return 1;
            }

            Action<string> log = quiet ? (Action<string>)(_ => { }) : (msg => Console.WriteLine(msg));
            string root = string.IsNullOrWhiteSpace(path) ? DesktopDiscovery.GetDefaultRootPath() : path;
            var versions = DesktopDiscovery.DiscoverVersions(root);

            if (versions.Count == 0)
            {
                Console.Error.WriteLine($"未在以下路径找到可用的 GitHub Desktop 版本：{root}");
                return 2;
            }

            if (mode == "status")
            {
                var pack = LoadPack(dictPath);
                Console.WriteLine($"安装路径：{root}");
                Console.WriteLine($"当前词库：v{pack.PackVersion}（适配 Desktop v{pack.TargetDesktopVersion}，规则数 {pack.TotalRuleCount:N0}，来源：{pack.SourceLabel}）");
                Console.WriteLine("已检测到的版本：");
                foreach (var v in versions)
                {
                    var flags = new List<string>();
                    if (v.IsLatest) flags.Add("最新");
                    if (v.IsRunning) flags.Add("运行中");
                    if (v.HasBackup) flags.Add("已备份");
                    string flagStr = flags.Count > 0 ? $" [{string.Join(", ", flags)}]" : "";
                    Console.WriteLine($"  - v{v.Version}{flagStr}：{v.StateNote}");
                }
                return 0;
            }

            var selected = SelectVersions(versions, version);
            if (selected.Count == 0)
            {
                Console.Error.WriteLine($"未找到匹配版本：{version}");
                return 2;
            }

            if (mode == "verify")
            {
                bool allOk = true;
                foreach (var v in selected)
                {
                    var vr = BackupManager.Verify(v.AppDir, v.BackupDir);
                    Console.WriteLine($"[v{v.Version}] {(vr.Ok ? "PASS" : "FAIL")} | backup={(vr.BackupIntegrityOk ? "ok" : "bad")} | state={(vr.LiveMatchesPatched ? "patched" : vr.LiveMatchesOriginal ? "original" : "modified")}");
                    foreach (var iss in vr.Issues) Console.Error.WriteLine("  - " + iss);
                    if (!vr.Ok) allOk = false;
                }
                return allOk ? 0 : 3;
            }

            bool anyRunning = false;
            foreach (var v in selected) if (v.IsRunning) anyRunning = true;
            if (!dryRun && (closeRunning || anyRunning) && ProcessHelper.IsGitHubDesktopRunning())
            {
                if (closeRunning)
                {
                    ProcessHelper.CloseGitHubDesktop(5000, log);
                }
                else
                {
                    log("[提示] 检测到 GitHub Desktop 正在运行，如遇文件占用请追加 --close 或 --restart 参数。");
                }
            }

            if (mode == "patch")
            {
                var pack = LoadPack(dictPath);
                var opts = new PatchOptions
                {
                    OptimizeFonts = optimizeFonts,
                    DryRun = dryRun,
                    ForceOnExternalModification = force,
                };
                foreach (var v in selected)
                {
                    PatchOrchestrator.ApplyPatch(v, pack, opts, log);
                }
                if (restart && !dryRun)
                {
                    ProcessHelper.LaunchGitHubDesktop(selected[0].RootDir, selected[0].ExePath, log);
                }
                return 0;
            }

            if (mode == "restore")
            {
                foreach (var v in selected)
                {
                    log($"正在还原 GitHub Desktop v{v.Version}…");
                    BackupManager.RestoreOriginal(v.AppDir, v.BackupDir, removeBackup: false, log: log);
                    log($"v{v.Version} 已无损还原为官方英文原版。");
                }
                if (restart)
                {
                    ProcessHelper.LaunchGitHubDesktop(selected[0].RootDir, selected[0].ExePath, log);
                }
                return 0;
            }

            return 1;
        }

        private static DictionaryPack LoadPack(string dictPath)
        {
            return string.IsNullOrWhiteSpace(dictPath)
                ? DictionaryPack.LoadEmbedded()
                : DictionaryPack.LoadFromFile(dictPath);
        }

        private static List<DesktopVersionInfo> SelectVersions(List<DesktopVersionInfo> all, string selector)
        {
            if (string.IsNullOrWhiteSpace(selector) || selector.Equals("latest", StringComparison.OrdinalIgnoreCase))
                return new List<DesktopVersionInfo> { all[0] };
            if (selector.Equals("all", StringComparison.OrdinalIgnoreCase))
                return new List<DesktopVersionInfo>(all);
            string normalized = selector.Trim().TrimStart('v', 'V');
            var list = new List<DesktopVersionInfo>();
            foreach (var v in all)
                if (v.Version.Equals(normalized, StringComparison.OrdinalIgnoreCase)) list.Add(v);
            return list;
        }

        private static void PrintVersion()
        {
            var ver = Assembly.GetExecutingAssembly().GetName().Version;
            var pack = DictionaryPack.LoadEmbedded();
            Console.WriteLine($"GitHubDesktop-zh-CN v{ver.Major}.{ver.Minor}.{ver.Build} (embedded pack v{pack.PackVersion}, target Desktop v{pack.TargetDesktopVersion})");
        }

        private static void PrintHelp()
        {
            Console.WriteLine(@"GitHub Desktop 简体中文精准汉化工具 (baihao2006/github-desktop-zh-cn)

直接双击运行将打开图形界面；命令行用法：
  GitHubDesktop-zh-CN.exe --status  [--path <目录>] [--dict <词库.json>]
  GitHubDesktop-zh-CN.exe --patch   [--path <目录>] [--version <latest|all|x.y.z>]
                                    [--dict <词库.json>] [--no-font] [--close] [--restart]
                                    [--dry-run] [--force] [--quiet]
  GitHubDesktop-zh-CN.exe --restore [--path <目录>] [--version <latest|all|x.y.z>]
                                    [--close] [--restart] [--quiet]
  GitHubDesktop-zh-CN.exe --verify  [--path <目录>] [--version <latest|all|x.y.z>]
  GitHubDesktop-zh-CN.exe --version-info
  GitHubDesktop-zh-CN.exe --help");
        }
    }
}
