using System;
using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Runtime.CompilerServices;
using System.Text;
using GitHubDesktopZhCn.Core;

namespace GitHubDesktopZhCn.ViewModels
{
    public sealed class VersionItemViewModel : INotifyPropertyChanged
    {
        private bool _isSelected;
        public DesktopVersionInfo Info { get; }

        public VersionItemViewModel(DesktopVersionInfo info, bool selected)
        {
            Info = info;
            _isSelected = selected;
        }

        public bool IsSelected
        {
            get => _isSelected;
            set { if (_isSelected != value) { _isSelected = value; OnPropertyChanged(); SelectionChanged?.Invoke(); } }
        }

        public event Action SelectionChanged;

        public string VersionTitle => $"GitHub Desktop v{Info.Version}";
        public string Note => Info.StateNote;
        public bool IsLatest => Info.IsLatest;
        public bool IsRunning => Info.IsRunning;
        public bool HasBackup => Info.HasBackup;
        public bool IsLocalized => Info.State == LocalizationState.Localized;
        public bool IsOriginal => Info.State == LocalizationState.OriginalEnglish;
        public bool IsExternal => Info.State == LocalizationState.ExternallyModified;
        public bool IsCorrupted => Info.State == LocalizationState.BackupCorrupted;

        public string StatusBadgeText
        {
            get
            {
                switch (Info.State)
                {
                    case LocalizationState.Localized: return "已汉化";
                    case LocalizationState.ExternallyModified: return "疑似第三方改动";
                    case LocalizationState.BackupCorrupted: return "备份异常";
                    default: return "英文原版";
                }
            }
        }

        public event PropertyChangedEventHandler PropertyChanged;
        private void OnPropertyChanged([CallerMemberName] string name = null) =>
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(name));
    }

    public sealed class MainViewModel : INotifyPropertyChanged
    {
        private string _installPath = "";
        private string _packBadge = "";
        private string _packDetail = "";
        private string _statusMessage = "就绪 — 选择版本后点击“一键汉化”即可开始。";
        private int _progressValue;
        private bool _isBusy;
        private bool _optimizeFonts = true;
        private bool _autoRestart = true;
        private bool _isLogExpanded;
        private bool _hasBetaRoot;
        private bool _isDarkTheme;
        private string _logText = "";
        private readonly StringBuilder _logBuf = new StringBuilder(2048);

        public ObservableCollection<VersionItemViewModel> Versions { get; } = new ObservableCollection<VersionItemViewModel>();
        public DictionaryPack ActivePack { get; private set; }
        public string AppVersionText { get; }

        public MainViewModel()
        {
            var v = typeof(MainViewModel).Assembly.GetName().Version;
            AppVersionText = $"v{v.Major}.{v.Minor}.{v.Build}";
            _isDarkTheme = ThemeManager.IsDark;
        }

        public void SetPack(DictionaryPack pack)
        {
            ActivePack = pack;
            PackBadge = $"词库 v{pack.PackVersion} · 适配 {pack.TargetDesktopVersion}";
            PackDetail = $"来源：{pack.SourceLabel}（精确规则 {pack.ScopedRuleCount:N0} + 模板 {pack.TemplateRuleCount:N0} + 通用 {pack.CommonRuleCount:N0}）";
        }

        public string InstallPath
        {
            get => _installPath;
            set { if (_installPath != value) { _installPath = value; OnPropertyChanged(); } }
        }

        public string PackBadge
        {
            get => _packBadge;
            set { if (_packBadge != value) { _packBadge = value; OnPropertyChanged(); } }
        }

        public string PackDetail
        {
            get => _packDetail;
            set { if (_packDetail != value) { _packDetail = value; OnPropertyChanged(); } }
        }

        public string StatusMessage
        {
            get => _statusMessage;
            set { if (_statusMessage != value) { _statusMessage = value; OnPropertyChanged(); } }
        }

        public int ProgressValue
        {
            get => _progressValue;
            set { if (_progressValue != value) { _progressValue = value; OnPropertyChanged(); } }
        }

        public bool IsBusy
        {
            get => _isBusy;
            set
            {
                if (_isBusy != value)
                {
                    _isBusy = value;
                    OnPropertyChanged();
                    OnPropertyChanged(nameof(IsIdle));
                    RefreshActionStates();
                }
            }
        }

        public bool IsIdle => !_isBusy;

        public bool OptimizeFonts
        {
            get => _optimizeFonts;
            set { if (_optimizeFonts != value) { _optimizeFonts = value; OnPropertyChanged(); } }
        }

        public bool AutoRestart
        {
            get => _autoRestart;
            set { if (_autoRestart != value) { _autoRestart = value; OnPropertyChanged(); } }
        }

        public bool IsLogExpanded
        {
            get => _isLogExpanded;
            set { if (_isLogExpanded != value) { _isLogExpanded = value; OnPropertyChanged(); OnPropertyChanged(nameof(LogToggleLabel)); } }
        }

        public string LogToggleLabel => _isLogExpanded ? "收起执行日志 ▴" : "展开执行日志 ▾";

        public bool HasBetaRoot
        {
            get => _hasBetaRoot;
            set { if (_hasBetaRoot != value) { _hasBetaRoot = value; OnPropertyChanged(); } }
        }

        public bool IsDarkTheme
        {
            get => _isDarkTheme;
            set { if (_isDarkTheme != value) { _isDarkTheme = value; OnPropertyChanged(); OnPropertyChanged(nameof(ThemeButtonText)); } }
        }

        public string ThemeButtonText => _isDarkTheme ? "☀ 浅色" : "☾ 深色";

        public bool HasNoVersions => Versions.Count == 0;

        public bool CanPatch
        {
            get
            {
                if (_isBusy || ActivePack == null) return false;
                foreach (var v in Versions) if (v.IsSelected) return true;
                return false;
            }
        }

        public bool CanRestore
        {
            get
            {
                if (_isBusy) return false;
                foreach (var v in Versions) if (v.IsSelected && v.HasBackup) return true;
                return false;
            }
        }

        public bool CanOpenBackup
        {
            get
            {
                foreach (var v in Versions) if (v.IsSelected && v.HasBackup) return true;
                return false;
            }
        }

        public string LogText
        {
            get => _logText;
            private set { _logText = value; OnPropertyChanged(); }
        }

        public void AppendLog(string line)
        {
            string stamp = DateTime.Now.ToString("HH:mm:ss");
            _logBuf.Append('[').Append(stamp).Append("] ").AppendLine(line);
            LogText = _logBuf.ToString();
        }

        public void ClearLog()
        {
            _logBuf.Clear();
            LogText = "";
        }

        public void RefreshActionStates()
        {
            OnPropertyChanged(nameof(HasNoVersions));
            OnPropertyChanged(nameof(CanPatch));
            OnPropertyChanged(nameof(CanRestore));
            OnPropertyChanged(nameof(CanOpenBackup));
        }

        public event PropertyChangedEventHandler PropertyChanged;
        private void OnPropertyChanged([CallerMemberName] string name = null) =>
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(name));
    }
}
