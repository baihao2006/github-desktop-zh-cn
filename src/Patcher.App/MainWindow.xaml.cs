using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Input;
using System.Windows.Interop;
using GitHubDesktopZhCn.Core;
using GitHubDesktopZhCn.ViewModels;
using Microsoft.Win32;

namespace GitHubDesktopZhCn
{
    public partial class MainWindow : Window
    {
        private readonly MainViewModel _vm;

        public MainWindow()
        {
            InitializeComponent();
            _vm = new MainViewModel();
            DataContext = _vm;
            Loaded += OnLoaded;
            SourceInitialized += (_, __) => ThemeManager.ApplyWindowTitleBar(this, ThemeManager.IsDark);
        }

        private void OnLoaded(object sender, RoutedEventArgs e)
        {
            try
            {
                var pack = DictionaryPack.LoadEmbedded();
                _vm.SetPack(pack);
                _vm.AppendLog($"已加载内置简体中文词库 v{pack.PackVersion}（目标版本 v{pack.TargetDesktopVersion}，共 {pack.TotalRuleCount:N0} 条规则）。");
            }
            catch (Exception ex)
            {
                _vm.StatusMessage = "加载内置词库失败：" + ex.Message;
                _vm.AppendLog("[错误] " + ex.Message);
                _vm.IsLogExpanded = true;
            }

            var roots = DesktopDiscovery.GetKnownRoots();
            _vm.HasBetaRoot = roots.Count > 1 && roots[1].Exists;
            _vm.InstallPath = DesktopDiscovery.GetDefaultRootPath();
            ScanVersions();
        }

        private void ScanVersions()
        {
            _vm.Versions.Clear();
            var list = DesktopDiscovery.DiscoverVersions(_vm.InstallPath);
            for (int i = 0; i < list.Count; i++)
            {
                var v = list[i];
                // Pre-select the latest clean/localized version by default
                bool preselect = v.IsLatest && v.State != LocalizationState.BackupCorrupted;
                var item = new VersionItemViewModel(v, preselect);
                item.SelectionChanged += () => _vm.RefreshActionStates();
                _vm.Versions.Add(item);
            }
            _vm.RefreshActionStates();

            if (list.Count == 0)
            {
                _vm.StatusMessage = "未在当前路径找到可用版本，请点击“浏览…”手动选择安装目录。";
            }
            else
            {
                var latest = list[0];
                _vm.StatusMessage = $"已发现 {list.Count} 个可用版本，最新为 v{latest.Version}：{latest.StateNote}。";
                _vm.AppendLog($"扫描完成：{list.Count} 个可用版本（最新 v{latest.Version}）。");
            }
        }

        private List<DesktopVersionInfo> GetSelectedVersions()
        {
            var list = new List<DesktopVersionInfo>();
            foreach (var item in _vm.Versions)
                if (item.IsSelected) list.Add(item.Info);
            return list;
        }

        private void LogOnUi(string msg)
        {
            Dispatcher.BeginInvoke(new Action(() =>
            {
                _vm.AppendLog(msg);
                LogTextBox?.ScrollToEnd();
            }));
        }

        private void ProgressOnUi(int pct, string msg)
        {
            Dispatcher.BeginInvoke(new Action(() =>
            {
                _vm.ProgressValue = pct;
                _vm.StatusMessage = msg;
            }));
        }

        private async void OnPatchClick(object sender, RoutedEventArgs e)
        {
            var targets = GetSelectedVersions();
            if (targets.Count == 0 || _vm.ActivePack == null) return;

            bool forceExternal = false;
            foreach (var t in targets)
            {
                if (t.State == LocalizationState.BackupCorrupted)
                {
                    MessageBox.Show(this,
                        $"版本 v{t.Version} 的原始备份不完整或校验失败：\n{t.BackupDir}\n\n为保护原文件已中止操作，请检查备份或重新安装 GitHub Desktop。",
                        "备份校验异常", MessageBoxButton.OK, MessageBoxImage.Error);
                    return;
                }
                if (t.State == LocalizationState.ExternallyModified)
                {
                    var ans = MessageBox.Show(this,
                        $"版本 v{t.Version} 似乎已包含第三方汉化改动，且不存在本工具的原始备份。\n\n继续汉化将把当前文件作为备份基准，建议优先选择官方英文原版（例如最新未汉化版本）。是否仍要强制继续？",
                        "检测到第三方改动", MessageBoxButton.YesNo, MessageBoxImage.Warning);
                    if (ans != MessageBoxResult.Yes) return;
                    forceExternal = true;
                }
            }

            bool hasRunning = ProcessHelper.IsGitHubDesktopRunning();
            bool shouldClose = hasRunning && _vm.AutoRestart;
            if (hasRunning && !_vm.AutoRestart)
            {
                var ans = MessageBox.Show(this,
                    "检测到 GitHub Desktop 正在运行。为了避免文件占用并使汉化立即生效，是否先关闭 GitHub Desktop？",
                    "关闭 GitHub Desktop", MessageBoxButton.YesNoCancel, MessageBoxImage.Question);
                if (ans == MessageBoxResult.Cancel) return;
                shouldClose = (ans == MessageBoxResult.Yes);
            }

            _vm.IsBusy = true;
            _vm.IsLogExpanded = true;
            _vm.ProgressValue = 0;

            var pack = _vm.ActivePack;
            var opts = new PatchOptions
            {
                OptimizeFonts = _vm.OptimizeFonts,
                ForceOnExternalModification = forceExternal,
            };
            bool restartAfter = _vm.AutoRestart;

            try
            {
                int totalReplaced = 0;
                bool anyFallback = false;

                await Task.Run(() =>
                {
                    if (shouldClose)
                    {
                        ProgressOnUi(3, "正在优雅关闭 GitHub Desktop…");
                        ProcessHelper.CloseGitHubDesktop(5000, LogOnUi);
                    }

                    for (int i = 0; i < targets.Count; i++)
                    {
                        var t = targets[i];
                        var sum = PatchOrchestrator.ApplyPatch(
                            t, pack, opts,
                            log: LogOnUi,
                            progress: (p, text) =>
                            {
                                int overall = (int)((i * 100.0 + p) / targets.Count);
                                ProgressOnUi(overall, targets.Count > 1 ? $"[v{t.Version}] {text}" : text);
                            });
                        totalReplaced += sum.TotalReplacements;
                        if (sum.UsedFallbackNoSourceMap) anyFallback = true;
                    }

                    if (restartAfter)
                    {
                        ProcessHelper.LaunchGitHubDesktop(targets[0].RootDir, targets[0].ExePath, LogOnUi);
                    }
                });

                ScanVersions();
                _vm.ProgressValue = 100;
                _vm.StatusMessage = $"汉化成功！共精确替换 {totalReplaced:N0} 处文本（已保留 SHA-256 原始备份）。";
                string extra = anyFallback ? "\n\n注：部分文件未包含 .js.map，已自动使用安全 UI 上下文降级模式。" : "";
                string relaunch = restartAfter ? "\n已自动重新启动 GitHub Desktop。" : "\n请重启 GitHub Desktop 查看简体中文界面。";
                MessageBox.Show(this,
                    $"汉化已完成！\n共处理 {targets.Count} 个版本，精确替换 {totalReplaced:N0} 处界面文本与模板。{relaunch}{extra}",
                    "汉化成功", MessageBoxButton.OK, MessageBoxImage.Information);
            }
            catch (Exception ex)
            {
                _vm.ProgressValue = 0;
                _vm.StatusMessage = "汉化失败：" + ex.Message;
                _vm.AppendLog("[错误] " + ex.Message);
                MessageBox.Show(this, "汉化过程中发生错误（如有写入中断已尝试自动回滚）：\n\n" + ex.Message,
                    "汉化失败", MessageBoxButton.OK, MessageBoxImage.Error);
            }
            finally
            {
                _vm.IsBusy = false;
            }
        }

        private async void OnRestoreClick(object sender, RoutedEventArgs e)
        {
            var targets = new List<DesktopVersionInfo>();
            foreach (var v in GetSelectedVersions())
                if (v.HasBackup) targets.Add(v);
            if (targets.Count == 0) return;

            var confirm = MessageBox.Show(this,
                $"确定要将选中的 {targets.Count} 个版本无损还原为官方英文原版吗？\n（还原后会校验全部文件 SHA-256，原始备份仍会安全保留。）",
                "确认还原", MessageBoxButton.YesNo, MessageBoxImage.Question);
            if (confirm != MessageBoxResult.Yes) return;

            bool shouldClose = ProcessHelper.IsGitHubDesktopRunning() && _vm.AutoRestart;
            bool restartAfter = _vm.AutoRestart;

            _vm.IsBusy = true;
            _vm.IsLogExpanded = true;
            _vm.ProgressValue = 10;

            try
            {
                await Task.Run(() =>
                {
                    if (shouldClose)
                    {
                        ProgressOnUi(15, "正在优雅关闭 GitHub Desktop…");
                        ProcessHelper.CloseGitHubDesktop(5000, LogOnUi);
                    }
                    for (int i = 0; i < targets.Count; i++)
                    {
                        var t = targets[i];
                        ProgressOnUi(25 + (i * 65 / targets.Count), $"正在还原 v{t.Version}…");
                        LogOnUi($"开始还原 GitHub Desktop v{t.Version}…");
                        BackupManager.RestoreOriginal(t.AppDir, t.BackupDir, removeBackup: false, log: LogOnUi);
                        LogOnUi($"v{t.Version} 已无损还原并通过 SHA-256 校验。");
                    }
                    if (restartAfter)
                    {
                        ProcessHelper.LaunchGitHubDesktop(targets[0].RootDir, targets[0].ExePath, LogOnUi);
                    }
                });

                ScanVersions();
                _vm.ProgressValue = 100;
                _vm.StatusMessage = "已无损还原为官方英文原版（SHA-256 逐字节一致）。";
                MessageBox.Show(this, "已成功还原为官方英文原版，所有文件 SHA-256 校验一致！",
                    "还原成功", MessageBoxButton.OK, MessageBoxImage.Information);
            }
            catch (Exception ex)
            {
                _vm.ProgressValue = 0;
                _vm.StatusMessage = "还原失败：" + ex.Message;
                _vm.AppendLog("[错误] " + ex.Message);
                MessageBox.Show(this, "还原失败：\n\n" + ex.Message, "还原失败", MessageBoxButton.OK, MessageBoxImage.Error);
            }
            finally
            {
                _vm.IsBusy = false;
            }
        }

        private async void OnCheckUpdateClick(object sender, RoutedEventArgs e)
        {
            _vm.IsBusy = true;
            _vm.StatusMessage = "正在从 GitHub Releases 检查最新版本与词库…";
            _vm.AppendLog($"手动检查更新：{UpdateChecker.LatestReleaseApiUrl}");

            try
            {
                string currentVer = _vm.ActivePack?.PackVersion ?? _vm.AppVersionText;
                var info = await UpdateChecker.CheckLatestAsync(currentVer);
                _vm.AppendLog($"远程最新版本：{info.LatestTag}（当前词库 v{currentVer}）。");

                if (info.HasNewerRelease && !string.IsNullOrEmpty(info.PackDownloadUrl))
                {
                    var ans = MessageBox.Show(this,
                        $"发现新版本 {info.LatestTag}（当前 v{currentVer}）！\n\n是否立即下载最新词库并加载？（选“否”将打开浏览器查看 Release 页面）",
                        "发现更新", MessageBoxButton.YesNoCancel, MessageBoxImage.Information);
                    if (ans == MessageBoxResult.Yes)
                    {
                        _vm.StatusMessage = $"正在下载词库 {info.LatestTag}…";
                        string file = await UpdateChecker.DownloadPackAsync(info.PackDownloadUrl, info.LatestTag);
                        var newPack = DictionaryPack.LoadFromFile(file);
                        _vm.SetPack(newPack);
                        _vm.AppendLog($"已下载并加载最新词库：{file}（共 {newPack.TotalRuleCount:N0} 条规则）。");
                        _vm.StatusMessage = $"已加载最新词库 v{newPack.PackVersion}，点击“一键汉化”即可应用。";
                    }
                    else if (ans == MessageBoxResult.No)
                    {
                        OpenUrl(info.ReleaseUrl);
                    }
                }
                else if (info.HasNewerRelease)
                {
                    var ans = MessageBox.Show(this,
                        $"发现新版本 {info.LatestTag}（当前 v{currentVer}）！是否打开 GitHub Release 页面下载？",
                        "发现更新", MessageBoxButton.YesNo, MessageBoxImage.Information);
                    if (ans == MessageBoxResult.Yes) OpenUrl(info.ReleaseUrl);
                    _vm.StatusMessage = $"发现新版本 {info.LatestTag}。";
                }
                else
                {
                    _vm.StatusMessage = $"当前已是最新版本（{info.LatestTag}）。";
                    MessageBox.Show(this, $"当前已是最新版本（词库 v{currentVer}，远程 {info.LatestTag}）。",
                        "检查更新", MessageBoxButton.OK, MessageBoxImage.Information);
                }
            }
            catch (Exception ex)
            {
                _vm.StatusMessage = "检查更新失败：" + ex.Message;
                _vm.AppendLog("[提示] 检查更新失败：" + ex.Message);
                MessageBox.Show(this,
                    $"无法连接 GitHub Releases 或仓库尚未发布版本：\n{ex.Message}\n\n提示：本工具完全支持离线使用，也可点击“导入词库…”加载本地 JSON。",
                    "检查更新失败", MessageBoxButton.OK, MessageBoxImage.Warning);
            }
            finally
            {
                _vm.IsBusy = false;
            }
        }

        private void OnImportPackClick(object sender, RoutedEventArgs e)
        {
            var dlg = new OpenFileDialog
            {
                Title = "选择简体中文词库包（zh-cn.pack.json / .gz）",
                Filter = "词库文件 (*.json;*.json.gz)|*.json;*.gz|所有文件 (*.*)|*.*",
                CheckFileExists = true,
            };
            if (dlg.ShowDialog(this) != true) return;
            try
            {
                var pack = DictionaryPack.LoadFromFile(dlg.FileName);
                _vm.SetPack(pack);
                _vm.AppendLog($"已导入外部词库：{dlg.FileName}（v{pack.PackVersion}，适配 v{pack.TargetDesktopVersion}，共 {pack.TotalRuleCount:N0} 条规则）。");
                _vm.StatusMessage = $"已加载外部词库 v{pack.PackVersion}（{pack.SourceLabel}），点击“一键汉化”应用。";
            }
            catch (Exception ex)
            {
                MessageBox.Show(this, "词库文件格式无效：\n\n" + ex.Message, "导入失败", MessageBoxButton.OK, MessageBoxImage.Error);
            }
        }

        private void OnBrowseClick(object sender, RoutedEventArgs e)
        {
            var hwnd = new WindowInteropHelper(this).Handle;
            string picked = NativeFolderPicker.PickFolder(hwnd, "选择 GitHub Desktop 安装目录（含 app-x.y.z）", _vm.InstallPath);
            if (!string.IsNullOrEmpty(picked))
            {
                _vm.InstallPath = picked;
                ScanVersions();
            }
        }

        private void OnRefreshClick(object sender, RoutedEventArgs e) => ScanVersions();

        private void OnPathKeyDown(object sender, KeyEventArgs e)
        {
            if (e.Key == Key.Enter) ScanVersions();
        }

        private void OnSelectStableRootClick(object sender, RoutedEventArgs e)
        {
            var roots = DesktopDiscovery.GetKnownRoots();
            _vm.InstallPath = roots[0].Path;
            ScanVersions();
        }

        private void OnSelectBetaRootClick(object sender, RoutedEventArgs e)
        {
            var roots = DesktopDiscovery.GetKnownRoots();
            if (roots.Count > 1) { _vm.InstallPath = roots[1].Path; ScanVersions(); }
        }

        private void OnOpenBackupClick(object sender, RoutedEventArgs e)
        {
            foreach (var v in GetSelectedVersions())
            {
                if (Directory.Exists(v.BackupDir))
                {
                    Process.Start(new ProcessStartInfo { FileName = v.BackupDir, UseShellExecute = true });
                    return;
                }
            }
        }

        private void OnToggleThemeClick(object sender, RoutedEventArgs e)
        {
            bool nextDark = !ThemeManager.IsDark;
            ThemeManager.Apply(nextDark, this);
            _vm.IsDarkTheme = nextDark;
        }

        private void OnToggleLogClick(object sender, RoutedEventArgs e)
        {
            _vm.IsLogExpanded = !_vm.IsLogExpanded;
            if (_vm.IsLogExpanded)
            {
                double maxH = SystemParameters.WorkArea.Height - 40;
                if (Height < 810) Height = Math.Min(815, maxH);
                LogTextBox?.ScrollToEnd();
            }
            else if (Height > 680)
            {
                Height = 665;
            }
        }

        private void OnCopyLogClick(object sender, RoutedEventArgs e)
        {
            try
            {
                Clipboard.SetText(_vm.LogText ?? "");
                _vm.StatusMessage = "已将执行日志复制到剪贴板。";
            }
            catch { }
        }

        private void OnOpenRepoClick(object sender, RoutedEventArgs e) => OpenUrl(UpdateChecker.RepoUrl);

        private static void OpenUrl(string url)
        {
            try { Process.Start(new ProcessStartInfo { FileName = url, UseShellExecute = true }); } catch { }
        }
    }
}
