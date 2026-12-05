using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Threading;

namespace GitHubDesktopZhCn.Core
{
    public static class ProcessHelper
    {
        public static bool IsGitHubDesktopRunning()
        {
            var procs = Process.GetProcessesByName("GitHubDesktop");
            bool any = procs.Length > 0;
            foreach (var p in procs) p.Dispose();
            return any;
        }

        /// <summary>
        /// Gracefully asks GitHub Desktop windows to close, waits up to `graceMs`,
        /// then terminates remaining child Electron processes so files are unlocked cleanly.
        /// </summary>
        public static int CloseGitHubDesktop(int graceMs = 5000, Action<string> log = null)
        {
            var procs = Process.GetProcessesByName("GitHubDesktop");
            if (procs.Length == 0) return 0;

            log?.Invoke($"检测到 {procs.Length} 个 GitHub Desktop 进程，正在请求优雅关闭…");
            var alive = new List<Process>();
            foreach (var p in procs)
            {
                try
                {
                    if (!p.HasExited)
                    {
                        if (p.MainWindowHandle != IntPtr.Zero)
                            p.CloseMainWindow();
                        alive.Add(p);
                    }
                    else p.Dispose();
                }
                catch { p.Dispose(); }
            }

            var sw = Stopwatch.StartNew();
            while (sw.ElapsedMilliseconds < graceMs)
            {
                bool anyRunning = false;
                foreach (var p in alive)
                {
                    try { if (!p.HasExited) anyRunning = true; } catch { }
                }
                if (!anyRunning) break;
                Thread.Sleep(150);
            }

            int closedCount = alive.Count;
            foreach (var p in alive)
            {
                try
                {
                    if (!p.HasExited)
                    {
                        p.Kill();
                        p.WaitForExit(3000);
                    }
                }
                catch { }
                finally { p.Dispose(); }
            }

            // Small pause for Windows file handle release
            Thread.Sleep(400);
            log?.Invoke("GitHub Desktop 进程已全部关闭。");
            return closedCount;
        }

        public static bool LaunchGitHubDesktop(string rootDir, string fallbackExePath = null, Action<string> log = null)
        {
            string launcher = !string.IsNullOrEmpty(rootDir) ? Path.Combine(rootDir, "GitHubDesktop.exe") : null;
            string exe = (!string.IsNullOrEmpty(launcher) && File.Exists(launcher))
                ? launcher
                : fallbackExePath;

            if (string.IsNullOrEmpty(exe) || !File.Exists(exe))
            {
                log?.Invoke("[警告] 未找到可启动的 GitHubDesktop.exe。");
                return false;
            }

            try
            {
                var psi = new ProcessStartInfo
                {
                    FileName = exe,
                    WorkingDirectory = Path.GetDirectoryName(exe),
                    UseShellExecute = true,
                };
                Process.Start(psi);
                log?.Invoke($"已启动：{exe}");
                return true;
            }
            catch (Exception ex)
            {
                log?.Invoke($"[警告] 自动启动失败：{ex.Message}");
                return false;
            }
        }
    }
}
