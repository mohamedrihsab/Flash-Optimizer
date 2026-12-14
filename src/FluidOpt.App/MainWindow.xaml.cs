using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Threading;
using FluidOpt.Core;
using Microsoft.Win32;

namespace FluidOpt.App;

public sealed class TweakRowViewModel : INotifyPropertyChanged
{
    private static Brush Freeze(Color c) { var b = new SolidColorBrush(c); b.Freeze(); return b; }

    private static readonly Brush BrCheckingBg = Freeze(Color.FromArgb(0x33, 0x9A, 0xA8, 0xBE));
    private static readonly Brush BrCheckingFg = Freeze(Color.FromRgb(0xCB, 0xD5, 0xE1));
    private static readonly Brush BrAppliedBg = Freeze(Color.FromArgb(0x32, 0x22, 0xC5, 0x5E));
    private static readonly Brush BrAppliedFg = Freeze(Color.FromRgb(0x4A, 0xDE, 0x80));
    private static readonly Brush BrOffBg = Freeze(Color.FromArgb(0x28, 0x64, 0x74, 0x8B));
    private static readonly Brush BrOffFg = Freeze(Color.FromRgb(0x94, 0xA3, 0xB8));
    private static readonly Brush BrQueueApplyBg = Freeze(Color.FromArgb(0x3D, 0x25, 0xC6, 0xFF));
    private static readonly Brush BrQueueApplyFg = Freeze(Color.FromRgb(0x67, 0xE8, 0xF9));
    private static readonly Brush BrQueueRevertBg = Freeze(Color.FromArgb(0x3D, 0xF5, 0x9E, 0x0B));
    private static readonly Brush BrQueueRevertFg = Freeze(Color.FromRgb(0xFC, 0xD3, 0x4D));
    private static readonly Brush BrBorderDefault = Freeze(Color.FromArgb(0x28, 0xFF, 0xFF, 0xFF));
    private static readonly Brush BrBorderQueueApply = Freeze(Color.FromArgb(0xB0, 0x25, 0xC6, 0xFF));
    private static readonly Brush BrBorderQueueRevert = Freeze(Color.FromArgb(0xB0, 0xF5, 0x9E, 0x0B));
    private static readonly Brush BrRiskSafeBg = Freeze(Color.FromArgb(0x2C, 0x22, 0xC5, 0x5E));
    private static readonly Brush BrRiskSafeFg = Freeze(Color.FromRgb(0x4A, 0xDE, 0x80));
    private static readonly Brush BrRiskModBg = Freeze(Color.FromArgb(0x2E, 0xF5, 0x9E, 0x0B));
    private static readonly Brush BrRiskModFg = Freeze(Color.FromRgb(0xFC, 0xD3, 0x4D));
    private static readonly Brush BrRiskAggBg = Freeze(Color.FromArgb(0x2E, 0xF9, 0x73, 0x16));
    private static readonly Brush BrRiskAggFg = Freeze(Color.FromRgb(0xFD, 0xBA, 0x74));
    private static readonly Brush BrRiskExpBg = Freeze(Color.FromArgb(0x30, 0xEF, 0x44, 0x44));
    private static readonly Brush BrRiskExpFg = Freeze(Color.FromRgb(0xFC, 0xA5, 0xA5));

    private bool _canSelect = true;
    private string _currentState = "Checking...";
    private bool? _pendingDesiredState;

    public required TweakDefinition Tweak { get; init; }
    public string? GuardrailWarning { get; init; }

    public string Id => Tweak.Id;
    public string Name => Tweak.Name;
    public string Description => Tweak.Description;
    public string RiskText => Tweak.Risk.ToString();
    public string RiskLabel => Tweak.Risk switch
    {
        RiskLevel.Safe => "SAFE",
        RiskLevel.Moderate => "MODERATE",
        RiskLevel.Aggressive => "AGGRESSIVE",
        RiskLevel.ExpertPermanent => "EXPERT",
        _ => Tweak.Risk.ToString().ToUpperInvariant()
    };
    public string CategoryText => Tweak.Category.ToString();
    public Visibility GuardrailVisibility => string.IsNullOrWhiteSpace(GuardrailWarning) ? Visibility.Collapsed : Visibility.Visible;
    public Visibility RebootBadgeVisibility => Tweak.RequiresReboot ? Visibility.Visible : Visibility.Collapsed;
    public Visibility PermanentBadgeVisibility => !Tweak.IsReversible ? Visibility.Visible : Visibility.Collapsed;

    public string CurrentState
    {
        get => _currentState;
        set
        {
            if (_currentState == value) return;
            _currentState = value;
            if (_pendingDesiredState.HasValue && _pendingDesiredState.Value == IsApplied)
                _pendingDesiredState = null;
            NotifyDisplayChanged();
        }
    }

    public bool IsApplied => string.Equals(_currentState, Tweak.TargetOptimizedState, StringComparison.OrdinalIgnoreCase);

    public bool? PendingDesiredState
    {
        get => _pendingDesiredState;
        set
        {
            var normalized = value.HasValue && value.Value != IsApplied ? value : null;
            if (_pendingDesiredState == normalized) return;
            _pendingDesiredState = normalized;
            NotifyDisplayChanged();
        }
    }

    public bool HasPendingChange => _pendingDesiredState.HasValue && _pendingDesiredState.Value != IsApplied;
    public bool DisplayChecked => HasPendingChange ? _pendingDesiredState!.Value : IsApplied;

    public string AppliedLabel => HasPendingChange
        ? (_pendingDesiredState!.Value ? "QUEUED: APPLY" : "QUEUED: REVERT")
        : (_currentState == "Checking..." ? "CHECKING" : (IsApplied ? "APPLIED" : "OFF"));

    public Brush AppliedBg => HasPendingChange
        ? (_pendingDesiredState!.Value ? BrQueueApplyBg : BrQueueRevertBg)
        : (_currentState == "Checking..." ? BrCheckingBg : (IsApplied ? BrAppliedBg : BrOffBg));

    public Brush AppliedFg => HasPendingChange
        ? (_pendingDesiredState!.Value ? BrQueueApplyFg : BrQueueRevertFg)
        : (_currentState == "Checking..." ? BrCheckingFg : (IsApplied ? BrAppliedFg : BrOffFg));

    public Brush CardHighlightBorder => HasPendingChange
        ? (_pendingDesiredState!.Value ? BrBorderQueueApply : BrBorderQueueRevert)
        : BrBorderDefault;

    public bool CanQuickAct => !IsApplied || Tweak.IsReversible;
    public double SwitchOpacity => Tweak.Risk == RiskLevel.ExpertPermanent && !_canSelect && !IsApplied ? 0.55 : 1.0;

    public bool CanSelect
    {
        get => _canSelect;
        set
        {
            if (_canSelect == value) return;
            _canSelect = value;
            OnChanged(nameof(CanSelect));
            OnChanged(nameof(CanQuickAct));
            OnChanged(nameof(SwitchOpacity));
        }
    }

    public Brush RiskBg => Tweak.Risk switch
    {
        RiskLevel.Safe => BrRiskSafeBg,
        RiskLevel.Moderate => BrRiskModBg,
        RiskLevel.Aggressive => BrRiskAggBg,
        RiskLevel.ExpertPermanent => BrRiskExpBg,
        _ => BrOffBg
    };

    public Brush RiskFg => Tweak.Risk switch
    {
        RiskLevel.Safe => BrRiskSafeFg,
        RiskLevel.Moderate => BrRiskModFg,
        RiskLevel.Aggressive => BrRiskAggFg,
        RiskLevel.ExpertPermanent => BrRiskExpFg,
        _ => BrOffFg
    };

    public event PropertyChangedEventHandler? PropertyChanged;
    public void NotifySwitchRefresh() => NotifyDisplayChanged();

    private void NotifyDisplayChanged()
    {
        OnChanged(nameof(CurrentState));
        OnChanged(nameof(IsApplied));
        OnChanged(nameof(PendingDesiredState));
        OnChanged(nameof(HasPendingChange));
        OnChanged(nameof(DisplayChecked));
        OnChanged(nameof(AppliedLabel));
        OnChanged(nameof(AppliedBg));
        OnChanged(nameof(AppliedFg));
        OnChanged(nameof(CardHighlightBorder));
        OnChanged(nameof(CanQuickAct));
        OnChanged(nameof(SwitchOpacity));
    }

    private void OnChanged(string prop) => PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(prop));
}

public sealed class DiskTargetViewModel
{
    public required CleanupTarget Target { get; init; }
    public bool IsSelected { get; set; }
    public string Name => Target.Name;
    public string SizeText => $"{Target.Bytes / (1024.0 * 1024.0):F1} MB";
    public string FileCountText => $"{Target.FileCount:N0} files";
}

internal static class UiBrushes
{
    public static Brush Freeze(Color c) { var b = new SolidColorBrush(c); b.Freeze(); return b; }

    public static readonly Brush GreenDark = Freeze(Color.FromRgb(0x16, 0xA3, 0x4A));
    public static readonly Brush GreenText = Freeze(Color.FromRgb(0x4A, 0xDE, 0x80));
    public static readonly Brush GreenSoft = Freeze(Color.FromArgb(0x28, 0x22, 0xC5, 0x5E));
    public static readonly Brush GreenBorder = Freeze(Color.FromArgb(0x88, 0x22, 0xC5, 0x5E));
    public static readonly Brush GreenSolid = Freeze(Color.FromRgb(0x22, 0xC5, 0x5E));

    public static readonly Brush AmberDark = Freeze(Color.FromRgb(0xD9, 0x77, 0x06));
    public static readonly Brush AmberText = Freeze(Color.FromRgb(0xFB, 0xBF, 0x24));
    public static readonly Brush AmberSoft = Freeze(Color.FromArgb(0x28, 0xF5, 0x9E, 0x0B));
    public static readonly Brush AmberBorder = Freeze(Color.FromArgb(0x88, 0xF5, 0x9E, 0x0B));
    public static readonly Brush AmberSolid = Freeze(Color.FromRgb(0xF5, 0x9E, 0x0B));

    public static readonly Brush OrangeSoft = Freeze(Color.FromArgb(0x2E, 0xF9, 0x73, 0x16));
    public static readonly Brush OrangeText = Freeze(Color.FromRgb(0xFD, 0xBA, 0x74));

    public static readonly Brush RedDark = Freeze(Color.FromRgb(0xDC, 0x26, 0x26));
    public static readonly Brush RedText = Freeze(Color.FromRgb(0xFC, 0xA5, 0xA5));
    public static readonly Brush RedSoft = Freeze(Color.FromArgb(0x2A, 0xEF, 0x44, 0x44));
    public static readonly Brush RedBorder = Freeze(Color.FromArgb(0x88, 0xEF, 0x44, 0x44));
    public static readonly Brush RedSolid = Freeze(Color.FromRgb(0xEF, 0x44, 0x44));

    public static readonly Brush CyanSoft = Freeze(Color.FromArgb(0x28, 0x22, 0xD3, 0xEE));
    public static readonly Brush CyanBorder = Freeze(Color.FromArgb(0x88, 0x22, 0xD3, 0xEE));
    public static readonly Brush CyanSolid = Freeze(Color.FromRgb(0x22, 0xD3, 0xEE));
}

public sealed class BottleneckViewModel
{
    public required BottleneckProcess Process { get; init; }
    public string Header => $"{Process.Name} (PID {Process.Pid}) — {Process.Category}";
    public string MetricsLine => $"CPU: {Process.CpuPercent:F1}%   |   RAM: {Process.WorkingSetMb:F1} MB   |   Drain: {Process.DrainScore}/100";
    public string ImpactLabel => $"{Process.ImpactLevel.ToUpperInvariant()}";
    public string Verdict => Process.Verdict;
    public string Recommendation => Process.Recommendation;
    public bool CanDisableSafely => Process.CanDisableSafely;

    public string ActionButtonText => Process.RemediationAction switch
    {
        var a when a.StartsWith("tweak:", StringComparison.OrdinalIgnoreCase) => "Disable & Stop",
        var a when a.StartsWith("service:", StringComparison.OrdinalIgnoreCase) => "Manual & Stop",
        "end_process" => "End Task",
        _ => "Protected"
    };

    public Brush ImpactBg => Process.ImpactLevel switch
    {
        "High" => UiBrushes.RedSoft,
        "Medium" => UiBrushes.AmberSoft,
        _ => UiBrushes.GreenSoft
    };

    public Brush ImpactFg => Process.ImpactLevel switch
    {
        "High" => UiBrushes.RedText,
        "Medium" => UiBrushes.AmberText,
        _ => UiBrushes.GreenText
    };

    public Brush SafetyBg => Process.CanDisableSafely ? UiBrushes.GreenSoft : UiBrushes.RedSoft;
    public Brush SafetyFg => Process.CanDisableSafely ? UiBrushes.GreenText : UiBrushes.RedText;
}

public sealed class ServiceRowViewModel
{
    public required ServiceDiagnosticItem Service { get; init; }
    public string Title => $"{Service.DisplayName} ({Service.ServiceName})";
    public string StatusLabel => $"{Service.CurrentStatus.ToUpperInvariant()} ({Service.StartMode})";
    public string Reason => Service.Reason;
    public string? GuardrailWarning => Service.GuardrailWarning;
    public Visibility GuardrailVisibility => string.IsNullOrWhiteSpace(Service.GuardrailWarning) ? Visibility.Collapsed : Visibility.Visible;

    public bool IsAlreadyTarget => string.Equals(Service.StartMode, Service.RecommendedTargetMode, StringComparison.OrdinalIgnoreCase)
                                   && !string.Equals(Service.CurrentStatus, "Running", StringComparison.OrdinalIgnoreCase);

    public string PrimaryActionText => IsAlreadyTarget
        ? Service.RecommendedTargetMode
        : (Service.RecommendedTargetMode == "Disabled" ? "Stop & Disable" : "Stop & Manual");

    public Brush StatusBg => string.Equals(Service.CurrentStatus, "Running", StringComparison.OrdinalIgnoreCase)
        ? UiBrushes.AmberSoft
        : UiBrushes.GreenSoft;

    public Brush StatusFg => string.Equals(Service.CurrentStatus, "Running", StringComparison.OrdinalIgnoreCase)
        ? UiBrushes.AmberText
        : UiBrushes.GreenText;
}

public sealed class BloatAppRowViewModel
{
    public required BloatAppItem App { get; init; }
    public string DisplayName => App.DisplayName;
    public string Description => App.Description;
    public bool CanRemove => App.IsInstalled;
    public string StateBadge => App.IsInstalled ? App.SafetyVerdict : "REMOVED";
    public Brush StatusBg => App.IsInstalled ? UiBrushes.OrangeSoft : UiBrushes.GreenSoft;
    public Brush StatusFg => App.IsInstalled ? UiBrushes.OrangeText : UiBrushes.GreenText;
}

public sealed class StartupViewModel
{
    public required StartupEntry Entry { get; init; }
    public string Title => $"{Entry.Name} [{Entry.Hive}]";
    public string Command => Entry.Command;
    public string ToggleText => Entry.IsEnabled ? "Disable" : "Enable";
    public string StateText => Entry.IsEnabled ? "ON" : "OFF";
    public Brush StateBg => Entry.IsEnabled ? UiBrushes.AmberSoft : UiBrushes.GreenSoft;
    public Brush StateFg => Entry.IsEnabled ? UiBrushes.AmberText : UiBrushes.GreenText;
}

public sealed class DnsRowViewModel
{
    public required DnsBenchmarkResult Result { get; init; }
    public string Title => $"{Result.ProviderName} ({Result.PrimaryIp})";
    public string LatencyText => Result.Reachable ? $"{Result.LatencyMs:F1} ms" : "Timeout";
}

public sealed class BootCulpritViewModel
{
    public required BootDegradationItem Item { get; init; }
    public string Name => $"{Item.Name} ({Item.ComponentType})";
    public string Advice => Item.Advice;
    public string TimingText => Item.DegradationMs > 0
        ? $"+{Item.DegradationMs / 1000.0:F2}s slow"
        : $"{Item.TotalMs / 1000.0:F2}s";
}

public sealed class VaultRowViewModel
{
    public required VaultSnapshotInfo Info { get; init; }
    public string DisplayText
    {
        get
        {
            var dt = DateTimeOffset.FromUnixTimeSeconds((long)Info.ModifiedEpoch).ToLocalTime();
            return $"{Info.SnapshotId}   |   {Info.CompressedBytes / 1024.0:F1} KB   |   {dt:yyyy-MM-dd HH:mm:ss}";
        }
    }
}

public partial class MainWindow : Window
{
    private enum ToastKind { Success, Info, Warning, Error }

    private readonly OptimizationEngine _engine = new();
    private HardwareProfile _hardware = new();
    private readonly List<TweakRowViewModel> _allTweakRows = [];
    private readonly ObservableCollection<TweakRowViewModel> _filteredTweakRows = [];
    private readonly ObservableCollection<DiskTargetViewModel> _diskRows = [];
    private readonly ObservableCollection<BottleneckViewModel> _bloatRows = [];
    private readonly ObservableCollection<ServiceRowViewModel> _serviceRows = [];
    private readonly ObservableCollection<BloatAppRowViewModel> _bloatAppRows = [];
    private readonly ObservableCollection<StartupViewModel> _startupRows = [];
    private readonly ObservableCollection<DnsRowViewModel> _dnsRows = [];
    private readonly ObservableCollection<BootCulpritViewModel> _bootCulprits = [];
    private readonly ObservableCollection<VaultRowViewModel> _vaultRows = [];
    private readonly ObservableCollection<string> _watchedExes = [];
    private List<BottleneckProcess> _rawProcesses = [];
    private List<ServiceDiagnosticItem> _rawServices = [];
    private List<BloatAppItem> _rawApps = [];
    private List<DriftReportItem> _currentDrift = [];
    private DispatcherTimer? _metricsTimer;
    private TrayIconService? _trayService;
    private AutopilotConfig _autopilotConfig = new();
    private bool _suppressDriftEvent;
    private bool _suppressAutopilotEvent;
    private bool _suppressExpertPrompt;
    private bool _forceExit;
    private bool _focusBoostActive;
    private bool _precisionTimerEnabled;
    private bool _autoBoostEngagedByWatchdog;
    private bool? _lastOnAcState;
    private int _autopilotTickCounter;
    private int _idleTrimCounter;
    private string _lastTrayTip = "";
    private bool _cleanBootstrapped;
    private bool _labBootstrapped;
    private List<string> _focusPausedServices = [];
    private int _busyDepth;
    private string _activeCategoryTag = "ALL";

    public MainWindow()
    {
        InitializeComponent();
        Loaded += MainWindow_Loaded;
        Closing += MainWindow_Closing;
        StateChanged += MainWindow_StateChanged;
    }

    private async void MainWindow_Loaded(object sender, RoutedEventArgs e)
    {
        DwmHelper.ApplyFluentMica(this, ThemeManager.IsDark);
        PlayOpeningAnimation();

        _trayService = new TrayIconService(
            this,
            onShowWindow: RestoreFromTray,
            onQuickTrimRam: () => Dispatcher.Invoke(() => TrimRamBtn_Click(this, new RoutedEventArgs())),
            onToggleFocusBoost: () => Dispatcher.Invoke(() => FocusBoostToggleBtn_Click(this, new RoutedEventArgs())),
            onExitApp: ExitCompletely);
        _trayService.Initialize();

        InitializeCatalogAndFilters();
        LoadHardwareAndEngineStatus();
        LoadAutopilotState();
        StartMetricsPolling();

        _suppressDriftEvent = true;
        DriftTaskCheck.IsChecked = OptimizationEngine.IsDriftGuardTaskEnabled();
        _suppressDriftEvent = false;

        // Only inspect tweak states on launch; lazy-load heavy scans when their tab is opened
        await RefreshTweakLiveStatesAsync();
        RecalculateHealthScore();
        TrimOwnFootprint();
    }

    private void TrimOwnFootprint()
    {
        try
        {
            var mb = NativeCore.TrimSelfMemory();
            if (SelfRamText != null && mb > 0)
                SelfRamText.Text = $"App RAM: {mb:F1} MB";
        }
        catch
        {
        }
    }

    private void MainWindow_StateChanged(object? sender, EventArgs e)
    {
        if (WindowState == WindowState.Minimized && MinimizeToTrayCheck.IsChecked == true)
            HideToTray(showBalloon: false);
    }

    private void MainWindow_Closing(object? sender, CancelEventArgs e)
    {
        if (!_forceExit && MinimizeToTrayCheck.IsChecked == true)
        {
            e.Cancel = true;
            HideToTray(showBalloon: true);
            return;
        }
        if (_precisionTimerEnabled)
        {
            try { NativeCore.SetTimerResolution(5000, false); } catch { }
        }
        _metricsTimer?.Stop();
        _trayService?.Dispose();
    }

    private bool HasActiveAutopilotWatchers =>
        (_autopilotConfig.EnableAppAutoBoost && _watchedExes.Count > 0) ||
        (_autopilotConfig.EnableAcBatteryAutopilot && _hardware.HasBattery);

    private void HideToTray(bool showBalloon)
    {
        Hide();
        SyncMetricsTimerState();
        TrimOwnFootprint();
        Dispatcher.BeginInvoke(DispatcherPriority.ApplicationIdle, new Action(TrimOwnFootprint));
        if (showBalloon)
            _trayService?.ShowBalloon("Flash Optimizer", "Minimized to tray. Double-click icon to restore.");
    }

    private void RestoreFromTray()
    {
        Show();
        if (WindowState == WindowState.Minimized)
            WindowState = WindowState.Normal;
        SyncMetricsTimerState();
        Activate();
        UpdateMetricsOnce();
    }

    private void SyncMetricsTimerState()
    {
        if (_metricsTimer == null) return;
        if (!IsVisible)
        {
            if (HasActiveAutopilotWatchers)
            {
                _metricsTimer.Interval = TimeSpan.FromSeconds(12);
                if (!_metricsTimer.IsEnabled) _metricsTimer.Start();
            }
            else
            {
                _metricsTimer.Stop();
            }
            return;
        }

        if (ViewHome.Visibility == Visibility.Visible)
        {
            _metricsTimer.Interval = TimeSpan.FromSeconds(5);
            if (!_metricsTimer.IsEnabled) _metricsTimer.Start();
        }
        else if (HasActiveAutopilotWatchers)
        {
            _metricsTimer.Interval = TimeSpan.FromSeconds(10);
            if (!_metricsTimer.IsEnabled) _metricsTimer.Start();
        }
        else
        {
            _metricsTimer.Stop();
        }
    }

    private void ExitCompletely()
    {
        _forceExit = true;
        Close();
    }

    private void MinimizeWindowBtn_Click(object sender, RoutedEventArgs e) => WindowState = WindowState.Minimized;
    private void MaximizeWindowBtn_Click(object sender, RoutedEventArgs e) =>
        WindowState = WindowState == WindowState.Maximized ? WindowState.Normal : WindowState.Maximized;
    private void MinimizeToTrayBtn_Click(object sender, RoutedEventArgs e) => HideToTray(showBalloon: true);
    private void CloseWindowBtn_Click(object sender, RoutedEventArgs e) => Close();

    private void ShowToast(string badge, string message, ToastKind kind)
    {
        ToastBanner.Visibility = Visibility.Visible;
        ToastBadgeText.Text = badge;
        ToastMessageText.Text = message;

        (ToastBanner.Background, ToastBanner.BorderBrush, ToastBadge.Background) = kind switch
        {
            ToastKind.Success => (UiBrushes.GreenSoft, UiBrushes.GreenBorder, UiBrushes.GreenSolid),
            ToastKind.Warning => (UiBrushes.AmberSoft, UiBrushes.AmberBorder, UiBrushes.AmberSolid),
            ToastKind.Error => (UiBrushes.RedSoft, UiBrushes.RedBorder, UiBrushes.RedSolid),
            _ => (UiBrushes.CyanSoft, UiBrushes.CyanBorder, UiBrushes.CyanSolid),
        };

        AppendActivityLog($"[{badge}] {message}");
        if (BottomStatusText != null)
        {
            BottomStatusText.Text = $"[{badge}] {message}";
            StatusDot.Background = kind switch
            {
                ToastKind.Success => UiBrushes.GreenText,
                ToastKind.Warning => UiBrushes.AmberText,
                ToastKind.Error => UiBrushes.RedText,
                _ => UiBrushes.CyanSolid
            };
        }
    }

    private void AppendActivityLog(string text)
    {
        if (ActivityLogBox == null) return;
        ActivityLogBox.AppendText($"[{DateTime.Now:HH:mm:ss}] {text}{Environment.NewLine}");
        ActivityLogBox.ScrollToEnd();
    }

    private void DismissToastBtn_Click(object sender, RoutedEventArgs e) =>
        ToastBanner.Visibility = Visibility.Collapsed;

    private void PushBusy(string status = "Working...")
    {
        _busyDepth++;
        BusyProgressBar.IsIndeterminate = true;
        BusyProgressBar.Visibility = Visibility.Visible;
        if (BottomStatusText != null)
        {
            BottomStatusText.Text = status;
            StatusDot.Background = UiBrushes.CyanSolid;
        }
    }

    private void PopBusy()
    {
        _busyDepth = Math.Max(0, _busyDepth - 1);
        if (_busyDepth == 0)
        {
            BusyProgressBar.IsIndeterminate = false;
            BusyProgressBar.Visibility = Visibility.Collapsed;
        }
    }

    private void OpenWindowsSecurityBtn_Click(object sender, RoutedEventArgs e)
    {
        try { Process.Start(new ProcessStartInfo("windowsdefender://threatsettings") { UseShellExecute = true }); }
        catch { Process.Start(new ProcessStartInfo("explorer.exe", "windowsdefender:") { UseShellExecute = true }); }
    }

    private void InitializeCatalogAndFilters()
    {
        StateFilterCombo.Items.Add("All States");
        StateFilterCombo.Items.Add("Off Only");
        StateFilterCombo.Items.Add("Applied Only");
        StateFilterCombo.Items.Add("Queued Only");
        StateFilterCombo.SelectedIndex = 0;

        RiskFilterCombo.Items.Add("All Risks");
        RiskFilterCombo.Items.Add("Safe");
        RiskFilterCombo.Items.Add("Moderate");
        RiskFilterCombo.Items.Add("Aggressive");
        RiskFilterCombo.Items.Add("Expert");
        RiskFilterCombo.SelectedIndex = 0;

        TweakListView.ItemsSource = _filteredTweakRows;
        DiskListView.ItemsSource = _diskRows;
        BloatListView.ItemsSource = _bloatRows;
        ServicesListView.ItemsSource = _serviceRows;
        BloatAppsListView.ItemsSource = _bloatAppRows;
        StartupListView.ItemsSource = _startupRows;
        DnsListView.ItemsSource = _dnsRows;
        VaultListView.ItemsSource = _vaultRows;
        WatchedExesListView.ItemsSource = _watchedExes;
        BootCulpritsListView.ItemsSource = _bootCulprits;
    }

    private void LoadHardwareAndEngineStatus()
    {
        var elevated = SystemHelpers.IsProcessElevated();
        if (elevated)
        {
            ElevationBadgeText.Text = "ADMIN";
            ElevationBadgeText.Foreground = new SolidColorBrush(Color.FromRgb(0x4A, 0xDE, 0x80));
        }
        else
        {
            ElevationBadgeText.Text = "LIMITED";
            ElevationBadgeText.Foreground = new SolidColorBrush(Color.FromRgb(0xFC, 0xA5, 0xA5));
            ElevationBadge.Background = new SolidColorBrush(Color.FromArgb(0x28, 0xEF, 0x44, 0x44));
            ElevationBadge.BorderBrush = new SolidColorBrush(Color.FromArgb(0x88, 0xEF, 0x44, 0x44));
        }

        try { _hardware = NativeCore.GetHardwareProfile(); }
        catch { _hardware = new HardwareProfile(); }

        var formFactor = _hardware.HasBattery ? "Laptop" : "Desktop";
        var driveType = _hardware.IsSsdOsDrive ? "SSD" : "HDD";
        HardwareSummaryText.Text = $"{_hardware.WindowsRelease}  •  {_hardware.TotalRamGb} GB RAM  •  {_hardware.LogicalCores} Cores  •  {driveType}  •  {formFactor}";

        GuardrailSummaryText.Text = string.Join("  •  ",
            _hardware.HasBattery ? "Battery" : "AC Power",
            _hardware.IsSsdOsDrive ? "NVMe/SSD" : "HDD",
            _hardware.HasPrinters ? "Printers Active" : "No Printers",
            _hardware.HasXboxServices ? "Xbox Services" : "No Xbox");

        _allTweakRows.Clear();
        var allowExpert = ExpertUnlockCheck.IsChecked == true;
        foreach (var tweak in TweakCatalog.All)
        {
            _allTweakRows.Add(new TweakRowViewModel
            {
                Tweak = tweak,
                GuardrailWarning = tweak.GuardrailCheck?.Invoke(_hardware),
                CanSelect = tweak.Risk != RiskLevel.ExpertPermanent || allowExpert
            });
        }
        ApplyTweakFilter();
    }

    private void RecalculateHealthScore()
    {
        var applied = _allTweakRows.Count(r => r.IsApplied);
        var runningSvcs = _serviceRows.Count(s => s.Service.CurrentStatus == "Running");
        var highProcs = _bloatRows.Count(p => p.Process.ImpactLevel == "High");
        var junkMb = _diskRows.Sum(d => (double)d.Target.Bytes) / (1024.0 * 1024.0);

        var report = FlashToolkitService.ComputeHealthScore(applied, _allTweakRows.Count, runningSvcs, highProcs, junkMb);
        HealthScoreText.Text = $"{report.Score}%";
        HealthGradeText.Text = report.Grade;
        HealthScoreBar.Value = report.Score;
    }

    private async Task RefreshTweakLiveStatesAsync()
    {
        PushBusy("Checking live Windows states...");
        try
        {
            var snapshot = await Task.Run(() =>
                _allTweakRows.Select(r => (Row: r, State: SafeInspect(r.Tweak))).ToList());
            foreach (var (row, state) in snapshot)
                row.CurrentState = state;

            UpdateAppliedCounter();
            ApplyTweakFilter();
            RecalculateHealthScore();
        }
        finally
        {
            PopBusy();
        }
    }

    private static string SafeInspect(TweakDefinition tweak)
    {
        try { return tweak.InspectCurrentState(); }
        catch (Exception ex) { return $"Error: {ex.Message}"; }
    }

    private void UpdateAppliedCounter()
    {
        var applied = _allTweakRows.Count(r => r.IsApplied);
        MetricAppliedCountText.Text = $"{applied} / {_allTweakRows.Count}";
        UpdateCategoryTabLabels();
    }

    private void UpdateCategoryTabLabels()
    {
        if (CategoryTabStrip == null) return;
        foreach (var child in CategoryTabStrip.Children)
        {
            if (child is not RadioButton rb || rb.Tag is not string tag) continue;
            if (tag == "ALL")
            {
                rb.Content = $"All ({_allTweakRows.Count(r => r.IsApplied)}/{_allTweakRows.Count})";
                continue;
            }
            if (tag == "EXPERT")
            {
                var exp = _allTweakRows.Where(r => r.Tweak.Risk == RiskLevel.ExpertPermanent).ToList();
                rb.Content = $"Expert Mode ({exp.Count(r => r.IsApplied)}/{exp.Count})";
                continue;
            }
            var shortTitle = GetCategoryTitle(tag);
            var matching = _allTweakRows.Where(r => r.CategoryText.Equals(tag, StringComparison.OrdinalIgnoreCase)).ToList();
            rb.Content = $"{shortTitle} ({matching.Count(r => r.IsApplied)}/{matching.Count})";
        }
    }

    private static string GetCategoryTitle(string tag) => tag switch
    {
        "BloatwareAndApps" => "Bloatware",
        "TelemetryAndPrivacy" => "Privacy",
        "UiAndExplorer" => "UI & Explorer",
        "PerformanceAndPower" => "Power & RAM",
        "InputAndGaming" => "Gaming & Input",
        "ServicesAndStartup" => "Services",
        "NetworkAndDns" => "Network",
        "StorageAndNtfs" => "Storage",
        "WindowsUpdateAndSecurity" => "Updates & Sec",
        "EXPERT" => "Expert Mode",
        _ => "All"
    };

    private void StartMetricsPolling()
    {
        _metricsTimer = new DispatcherTimer(DispatcherPriority.Background) { Interval = TimeSpan.FromSeconds(5) };
        _metricsTimer.Tick += (_, _) => UpdateMetricsOnce();
        UpdateMetricsOnce();
        SyncMetricsTimerState();
    }

    private void UpdateMetricsOnce()
    {
        try
        {
            if (IsVisible)
            {
                if (ViewHome.Visibility == Visibility.Visible)
                {
                    var m = NativeCore.GetMetrics();
                    MetricCpuText.Text = $"{m.CpuUsagePercent:F1}%";
                    MetricCpuBar.Value = m.CpuUsagePercent;
                    MetricCoresText.Text = $"{m.LogicalCores} cores";
                    MetricRamText.Text = $"{m.UsedRamMb / 1024.0:F1} / {m.TotalRamMb / 1024.0:F1} GB";
                    MetricRamBar.Value = m.MemoryLoadPercent;
                    MetricRamAvailText.Text = $"{m.AvailableRamMb:N0} MB free";
                    MetricProcsText.Text = m.ProcessCount.ToString("N0");
                    MetricHandlesText.Text = $"{m.ThreadCount:N0} threads";
                    var up = TimeSpan.FromSeconds(m.UptimeSeconds);
                    MetricUptimeText.Text = $"{(int)up.TotalDays}d {up.Hours:D2}h {up.Minutes:D2}m";

                    var tip = $"Flash Optimizer — CPU: {m.CpuUsagePercent:F0}% | RAM: {m.MemoryLoadPercent}%";
                    if (tip != _lastTrayTip)
                    {
                        _lastTrayTip = tip;
                        _trayService?.UpdateTooltip(tip);
                    }
                }

                SelfRamText.Text = $"App RAM: {Environment.WorkingSet / (1024.0 * 1024.0):F1} MB";

                if (_busyDepth == 0 && (++_idleTrimCounter % 6 == 0))
                    TrimOwnFootprint();
            }

            if (HasActiveAutopilotWatchers)
            {
                _autopilotTickCounter++;
                if (!IsVisible || _autopilotTickCounter % 2 == 0)
                    RunAutopilotTick();
            }
        }
        catch
        {
        }
    }

    private async void Nav_Checked(object sender, RoutedEventArgs e)
    {
        if (ViewHome == null) return;
        ViewHome.Visibility = NavHome.IsChecked == true ? Visibility.Visible : Visibility.Collapsed;
        ViewOptimize.Visibility = NavOptimize.IsChecked == true ? Visibility.Visible : Visibility.Collapsed;
        ViewCleanBoost.Visibility = NavCleanBoost.IsChecked == true ? Visibility.Visible : Visibility.Collapsed;
        ViewLabSafety.Visibility = NavLabSafety.IsChecked == true ? Visibility.Visible : Visibility.Collapsed;
        if (ViewAbout != null)
            ViewAbout.Visibility = NavAbout.IsChecked == true ? Visibility.Visible : Visibility.Collapsed;

        UIElement? active = NavHome.IsChecked == true ? ViewHome
            : NavOptimize.IsChecked == true ? ViewOptimize
            : NavCleanBoost.IsChecked == true ? ViewCleanBoost
            : NavLabSafety.IsChecked == true ? ViewLabSafety
            : ViewAbout;
        FadeInElement(active);

        SyncMetricsTimerState();
        if (NavHome.IsChecked == true)
        {
            UpdateMetricsOnce();
        }
        else
        {
            if (NavCleanBoost.IsChecked == true && !_cleanBootstrapped)
            {
                _cleanBootstrapped = true;
                RefreshDiskTargets();
                await RefreshAdvisorAllAsync();
            }
            else if (NavLabSafety.IsChecked == true && !_labBootstrapped)
            {
                _labBootstrapped = true;
                RefreshVaultList();
                await RunDnsBenchmarkAsync();
            }
            _ = Dispatcher.BeginInvoke(DispatcherPriority.ApplicationIdle, new Action(TrimOwnFootprint));
        }
    }

    private void GoToCleanBoostBtn_Click(object sender, RoutedEventArgs e) => NavCleanBoost.IsChecked = true;

    private void CleanSubTab_Checked(object sender, RoutedEventArgs e)
    {
        if (SubViewDiskRam == null) return;
        SubViewDiskRam.Visibility = SubTabDiskRam.IsChecked == true ? Visibility.Visible : Visibility.Collapsed;
        SubViewProcesses.Visibility = SubTabProcesses.IsChecked == true ? Visibility.Visible : Visibility.Collapsed;
        SubViewServices.Visibility = SubTabServices.IsChecked == true ? Visibility.Visible : Visibility.Collapsed;
        SubViewAppsStartup.Visibility = SubTabAppsStartup.IsChecked == true ? Visibility.Visible : Visibility.Collapsed;
    }

    private void LabSubTab_Checked(object sender, RoutedEventArgs e)
    {
        if (SubViewAutopilot == null) return;
        SubViewAutopilot.Visibility = SubTabAutopilot.IsChecked == true ? Visibility.Visible : Visibility.Collapsed;
        SubViewDnsTools.Visibility = SubTabDnsTools.IsChecked == true ? Visibility.Visible : Visibility.Collapsed;
        SubViewVaultDrift.Visibility = SubTabVaultDrift.IsChecked == true ? Visibility.Visible : Visibility.Collapsed;
    }

    private void ExpertUnlockCheck_Changed(object sender, RoutedEventArgs e)
    {
        var unlocking = ExpertUnlockCheck.IsChecked == true;
        if (!_suppressExpertPrompt && unlocking)
        {
            var res = GlassDialog.Show(
                "Expert Mode unlocks permanent & advanced actions (Edge removal, Store removal, SmartScreen, Defender policy).\n\nUnlock Expert switches?",
                "Confirm Expert Mode",
                MessageBoxButton.YesNo,
                MessageBoxImage.Warning);

            if (res != MessageBoxResult.Yes)
            {
                _suppressExpertPrompt = true;
                ExpertUnlockCheck.IsChecked = false;
                _suppressExpertPrompt = false;
                return;
            }
            ShowToast("EXPERT UNLOCKED", "Expert Mode switches unlocked.", ToastKind.Warning);
        }
        else if (!_suppressExpertPrompt)
        {
            ShowToast("EXPERT LOCKED", "Expert Mode switches locked.", ToastKind.Info);
        }

        foreach (var row in _allTweakRows)
        {
            if (row.Tweak.Risk == RiskLevel.ExpertPermanent)
                row.CanSelect = unlocking;
        }
        if (ExpertModePillBtn != null)
            ExpertModePillBtn.Content = unlocking ? "Expert: UNLOCKED" : "Expert: Locked";
    }

    private void ExpertModePillBtn_Click(object sender, RoutedEventArgs e)
    {
        ExpertUnlockCheck.IsChecked = !(ExpertUnlockCheck.IsChecked == true);
    }

    private void ThemeToggleBtn_Click(object sender, RoutedEventArgs e)
    {
        var nextDark = !ThemeManager.IsDark;
        ThemeManager.ApplyTheme(nextDark, this);
        ThemeToggleBtn.Content = nextDark ? "Light Theme" : "Dark Theme";
        ShowToast("THEME", $"Switched to {(nextDark ? "Dark" : "Light")} theme.", ToastKind.Info);
    }

    private void RestartExplorerBtn_Click(object sender, RoutedEventArgs e)
    {
        var confirm = GlassDialog.Show("Restart Windows Explorer now?", "Confirm Restart Explorer", MessageBoxButton.YesNo, MessageBoxImage.Question);
        if (confirm != MessageBoxResult.Yes) return;

        SystemHelpers.RunProcess("taskkill.exe", "/F /IM explorer.exe", 5000);
        Process.Start(new ProcessStartInfo("explorer.exe") { UseShellExecute = true });
        ShowToast("CONFIRMED", "Windows Explorer restarted.", ToastKind.Success);
    }

    // ==================== POWER & FOCUS BOOST ====================
    private async void SetPowerModeWithConfirm(string mode, string label)
    {
        var confirm = GlassDialog.Show($"Switch power mode to '{label}'?", "Confirm Power Mode", MessageBoxButton.YesNo, MessageBoxImage.Question);
        if (confirm != MessageBoxResult.Yes) return;

        PushBusy($"Switching power mode to {label}...");
        var (ok, msg) = await Task.Run(() => FlashToolkitService.SetPowerMode(mode));
        PopBusy();
        ShowToast(ok ? "POWER MODE" : "FAILED", msg, ok ? ToastKind.Success : ToastKind.Error);
        await RefreshTweakLiveStatesAsync();
    }

    private void PowerSaverBtn_Click(object sender, RoutedEventArgs e) => SetPowerModeWithConfirm("PowerSaver", "Power Saver");
    private void PowerBalancedBtn_Click(object sender, RoutedEventArgs e) => SetPowerModeWithConfirm("Balanced", "Balanced");
    private void PowerHighBtn_Click(object sender, RoutedEventArgs e) => SetPowerModeWithConfirm("HighPerformance", "High Performance");
    private void PowerUltimateBtn_Click(object sender, RoutedEventArgs e) => SetPowerModeWithConfirm("UltimatePerformance", "Ultimate Performance");

    private async void FocusBoostToggleBtn_Click(object sender, RoutedEventArgs e)
    {
        var turningOn = !_focusBoostActive;
        var confirm = GlassDialog.Show(
            turningOn
                ? "Activate Focus & Gaming Boost (trim RAM, Best Performance, pause telemetry/indexing)?"
                : "Deactivate Focus Boost and restore Balanced power?",
            "Confirm Focus Boost",
            MessageBoxButton.YesNo,
            MessageBoxImage.Question);
        if (confirm != MessageBoxResult.Yes) return;

        PushBusy("Toggling Focus Boost...");
        var (ok, msg, paused) = await Task.Run(() => FlashToolkitService.ToggleFocusBoost(turningOn, _focusPausedServices));
        PopBusy();

        if (ok)
        {
            _focusBoostActive = turningOn;
            _focusPausedServices = paused;
            HeaderFocusBoostBtn.Content = _focusBoostActive ? "Focus Boost: ON" : "Focus Boost: OFF";
            CardFocusBoostBtn.Content = _focusBoostActive ? "Boost: ON" : "Focus Boost";
            ShowToast(_focusBoostActive ? "BOOST ON" : "BOOST OFF", msg, ToastKind.Success);
            TrimOwnFootprint();
            UpdateMetricsOnce();
        }
        else
        {
            ShowToast("FAILED", msg, ToastKind.Error);
        }
    }

    // ==================== PRESETS & TWEAK SWITCHES ====================
    private void PresetSafeBtn_Click(object sender, RoutedEventArgs e) => RunPresetPreview(PresetTier.Safe);
    private void PresetBalancedBtn_Click(object sender, RoutedEventArgs e) => RunPresetPreview(PresetTier.Balanced);
    private void PresetAggressiveBtn_Click(object sender, RoutedEventArgs e) => RunPresetPreview(PresetTier.Aggressive);

    private void RunPresetPreview(PresetTier tier)
    {
        var allowExpert = ExpertUnlockCheck.IsChecked == true;
        var ids = TweakCatalog.GetPresetTweaks(tier, allowExpert).Select(t => t.Id).ToList();
        OpenDryRunModal(ids, tier.ToString(), allowExpert);
    }

    private async void OpenDryRunModal(List<string> ids, string label, bool allowExpert)
    {
        PushBusy($"Inspecting {ids.Count} tweaks...");
        List<TweakDiffItem> plan;
        try { plan = await Task.Run(() => _engine.BuildDiffPlan(ids, _hardware, allowExpert)); }
        finally { PopBusy(); }

        var modal = new DryRunWindow(_engine, plan, label, allowExpert) { Owner = this };
        if (modal.ShowDialog() == true && modal.Summary != null)
        {
            var s = modal.Summary;
            var ramDelta = (long)s.AfterMetrics.AvailableRamMb - (long)s.BeforeMetrics.AvailableRamMb;
            var msg = $"Snapshot {s.SnapshotId}: Applied {s.AppliedCount}, Failed {s.FailedCount} | Free RAM: {ramDelta:+#;-#;0} MB";
            ImpactCardText.Text = msg;
            ShowToast(s.FailedCount == 0 ? "APPLIED" : "PARTIAL", msg, s.FailedCount == 0 ? ToastKind.Success : ToastKind.Warning);
            RefreshVaultList();
            await RefreshTweakLiveStatesAsync();
            TrimOwnFootprint();
        }
    }

    private void ClearTweakSearchBtn_Click(object sender, RoutedEventArgs e)
    {
        TweakSearchBox.Text = "";
        StateFilterCombo.SelectedIndex = 0;
        RiskFilterCombo.SelectedIndex = 0;
    }

    private void StageSafeBtn_Click(object sender, RoutedEventArgs e) => StagePresetSubset(PresetTier.Safe);
    private void StageBalancedBtn_Click(object sender, RoutedEventArgs e) => StagePresetSubset(PresetTier.Balanced);

    private void StagePresetSubset(PresetTier tier)
    {
        var count = 0;
        foreach (var row in _filteredTweakRows)
        {
            if (row.Tweak.Risk == RiskLevel.ExpertPermanent || row.Tweak.MinimumPreset > tier)
                continue;
            if (!row.IsApplied && !row.HasPendingChange)
            {
                row.PendingDesiredState = true;
                count++;
            }
        }
        UpdatePendingQueueBanner();
        ShowToast("STAGED", count > 0 ? $"Queued {count} {tier} tweak(s) for review." : $"All matching {tier} tweaks are already applied or queued.", ToastKind.Info);
    }

    private void StageVisibleBtn_Click(object sender, RoutedEventArgs e)
    {
        var allowExpert = ExpertUnlockCheck.IsChecked == true;
        if (_activeCategoryTag == "EXPERT" && !allowExpert)
        {
            if (!EnsureExpertUnlockedPrompt("Stage all visible Expert Mode tweaks?")) return;
            allowExpert = true;
        }

        var count = 0;
        foreach (var row in _filteredTweakRows)
        {
            if (row.Tweak.Risk == RiskLevel.ExpertPermanent && (!allowExpert || _activeCategoryTag != "EXPERT"))
                continue;
            if (!row.IsApplied && !row.HasPendingChange)
            {
                row.PendingDesiredState = true;
                count++;
            }
        }
        UpdatePendingQueueBanner();
        ShowToast("STAGED", count > 0 ? $"Queued {count} visible tweak(s)." : "No additional visible tweaks to queue.", ToastKind.Info);
    }

    private void DiscardQueueBtn_Click(object sender, RoutedEventArgs e)
    {
        foreach (var row in _allTweakRows)
            row.PendingDesiredState = null;
        UpdatePendingQueueBanner();
        ApplyTweakFilter();
        ShowToast("CLEARED", "Cleared all queued tweak changes.", ToastKind.Info);
    }

    private void ReviewQueueDiffBtn_Click(object sender, RoutedEventArgs e)
    {
        var applyRows = _allTweakRows.Where(r => r.HasPendingChange && r.PendingDesiredState == true).ToList();
        if (applyRows.Count == 0)
        {
            GlassDialog.Show("Only reverts are currently queued. Click 'Apply Changes' to execute queued reverts.", "Flash Optimizer", MessageBoxButton.OK, MessageBoxImage.Information);
            return;
        }
        var hasExpert = applyRows.Any(r => r.Tweak.Risk == RiskLevel.ExpertPermanent);
        OpenDryRunModal(applyRows.Select(r => r.Id).ToList(), "Queued Selection", hasExpert || ExpertUnlockCheck.IsChecked == true);
    }

    private async void ApplyQueueBtn_Click(object sender, RoutedEventArgs e)
    {
        var applyRows = _allTweakRows.Where(r => r.HasPendingChange && r.PendingDesiredState == true).ToList();
        var revertRows = _allTweakRows.Where(r => r.HasPendingChange && r.PendingDesiredState == false).ToList();
        var total = applyRows.Count + revertRows.Count;
        if (total == 0) return;

        var expertCount = applyRows.Count(r => r.Tweak.Risk == RiskLevel.ExpertPermanent) + revertRows.Count(r => r.Tweak.Risk == RiskLevel.ExpertPermanent);
        if (expertCount > 0 || total > 1)
        {
            var msg = $"Execute {total} queued change(s)?\n• Apply: {applyRows.Count}\n• Revert: {revertRows.Count}";
            if (expertCount > 0)
                msg += $"\n• Includes {expertCount} Expert Mode action(s)!";
            if (GlassDialog.Show(msg, "Confirm Queued Changes", MessageBoxButton.YesNo,
                expertCount > 0 ? MessageBoxImage.Warning : MessageBoxImage.Question) != MessageBoxResult.Yes)
                return;
        }

        if (expertCount > 0 && !SystemHelpers.IsProcessElevated())
        {
            PromptRelaunchAdmin();
            return;
        }

        ApplyQueueBtn.IsEnabled = false;
        PushBusy($"Applying {applyRows.Count} & reverting {revertRows.Count} queued changes...");
        var applied = 0;
        var reverted = 0;
        var failed = 0;
        var errors = new List<string>();
        var allowExpert = ExpertUnlockCheck.IsChecked == true || expertCount > 0;

        try
        {
            if (applyRows.Count > 0)
            {
                var summary = await Task.Run(() =>
                {
                    var plan = _engine.BuildDiffPlan(applyRows.Select(r => r.Id), _hardware, allowExpert);
                    return _engine.ExecutePlan(plan, $"Batch:{applyRows.Count}", allowExpert, createRestorePoint: false);
                });
                applied = summary.AppliedCount;
                failed += summary.FailedCount;
                errors.AddRange(summary.LogLines.Where(l => l.Contains("FAIL", StringComparison.OrdinalIgnoreCase)));
            }

            foreach (var rev in revertRows)
            {
                var (ok, m) = await Task.Run(() => AdvisorService.RevertSingleTweak(rev.Tweak, _engine));
                if (ok) reverted++;
                else { failed++; errors.Add(m); }
            }
        }
        finally
        {
            PopBusy();
            ApplyQueueBtn.IsEnabled = true;
        }

        foreach (var r in _allTweakRows) r.PendingDesiredState = null;
        RefreshVaultList();
        await RefreshTweakLiveStatesAsync();
        UpdatePendingQueueBanner();
        TrimOwnFootprint();

        var summaryText = $"Batch complete: Applied {applied}, Reverted {reverted}, Failed {failed}.";
        ShowToast(failed == 0 ? "CONFIRMED" : "PARTIAL", summaryText, failed == 0 ? ToastKind.Success : ToastKind.Warning);
        if (failed > 0 && errors.Count > 0)
        {
            var errMsg = string.Join("\n", errors.Take(5));
            if (errMsg.Contains("Tamper Protection", StringComparison.OrdinalIgnoreCase))
            {
                if (GlassDialog.Show($"{summaryText}\n\n{errMsg}\n\nOpen Windows Security settings to turn off Tamper Protection?",
                    "Tamper Protection Active", MessageBoxButton.YesNo, MessageBoxImage.Warning) == MessageBoxResult.Yes)
                {
                    OpenWindowsSecurityBtn_Click(this, new RoutedEventArgs());
                }
            }
            else
            {
                GlassDialog.Show($"{summaryText}\n\n{errMsg}", "Flash Optimizer — Partial Failures", MessageBoxButton.OK, MessageBoxImage.Warning);
            }
        }
    }

    private void UpdatePendingQueueBanner()
    {
        if (PendingQueueBar == null) return;
        var applyCount = _allTweakRows.Count(r => r.HasPendingChange && r.PendingDesiredState == true);
        var revertCount = _allTweakRows.Count(r => r.HasPendingChange && r.PendingDesiredState == false);
        var total = applyCount + revertCount;
        if (total == 0)
        {
            PendingQueueBar.Visibility = Visibility.Collapsed;
            return;
        }

        var rebootCount = _allTweakRows.Count(r => r.HasPendingChange && r.Tweak.RequiresReboot);
        PendingQueueSummaryText.Text = $"{total} change(s) queued  •  {applyCount} Apply, {revertCount} Revert";
        PendingQueueSubText.Text = rebootCount > 0
            ? $"{rebootCount} queued tweak(s) require a Windows restart. SHA-256 Vault backup is saved automatically."
            : "Ready to execute cleanly with automatic SHA-256 Vault snapshot backup.";
        ApplyQueueBtn.Content = $"Apply {total} Change{(total == 1 ? "" : "s")}";
        PendingQueueBar.Visibility = Visibility.Visible;
    }

    private bool EnsureExpertUnlockedPrompt(string promptPrefix)
    {
        var unlockConfirm = GlassDialog.Show(
            $"{promptPrefix}\n\nExpert Mode unlocks permanent & advanced OS tweaks. Unlock Expert Mode?",
            "Unlock Expert Mode",
            MessageBoxButton.YesNo,
            MessageBoxImage.Warning);
        if (unlockConfirm != MessageBoxResult.Yes) return false;

        _suppressExpertPrompt = true;
        ExpertUnlockCheck.IsChecked = true;
        _suppressExpertPrompt = false;
        foreach (var row in _allTweakRows)
        {
            if (row.Tweak.Risk == RiskLevel.ExpertPermanent)
                row.CanSelect = true;
        }
        if (ExpertModePillBtn != null)
            ExpertModePillBtn.Content = "Expert: UNLOCKED";
        return true;
    }

    private void PromptRelaunchAdmin()
    {
        var elevate = GlassDialog.Show(
            "Expert tweaks require Administrator + TrustedInstaller privileges, but Flash Optimizer is running limited.\n\nRelaunch as Administrator now?",
            "Administrator Required",
            MessageBoxButton.YesNo,
            MessageBoxImage.Warning);
        if (elevate == MessageBoxResult.Yes && SystemHelpers.RelaunchAsAdministrator([]))
        {
            _forceExit = true;
            Application.Current.Shutdown();
        }
    }

    private async void TweakSwitch_Click(object sender, RoutedEventArgs e)
    {
        if (sender is not ToggleButton sw || sw.Tag is not TweakRowViewModel vm) return;

        var allowExpert = ExpertUnlockCheck.IsChecked == true;
        if (vm.Tweak.Risk == RiskLevel.ExpertPermanent && !allowExpert)
        {
            if (!EnsureExpertUnlockedPrompt($"Expert Mode is locked for '{vm.Name}'."))
            {
                vm.NotifySwitchRefresh();
                return;
            }
            allowExpert = true;
        }

        var nextTarget = !vm.DisplayChecked;

        // Default UX: stage toggles cleanly in the queue with zero interrupting popups unless Instant Apply is ON
        if (InstantApplyCheck?.IsChecked != true)
        {
            vm.PendingDesiredState = nextTarget == vm.IsApplied ? null : nextTarget;
            UpdatePendingQueueBanner();
            return;
        }

        if (vm.Tweak.Risk == RiskLevel.ExpertPermanent && !SystemHelpers.IsProcessElevated())
        {
            vm.NotifySwitchRefresh();
            PromptRelaunchAdmin();
            return;
        }

        if (vm.IsApplied)
        {
            if (!vm.Tweak.IsReversible)
            {
                vm.NotifySwitchRefresh();
                return;
            }
            if (vm.Tweak.Risk is RiskLevel.Aggressive or RiskLevel.ExpertPermanent &&
                GlassDialog.Show($"Revert '{vm.Name}'?", "Confirm Revert", MessageBoxButton.YesNo, MessageBoxImage.Question) != MessageBoxResult.Yes)
            {
                vm.NotifySwitchRefresh();
                return;
            }

            sw.IsEnabled = false;
            PushBusy($"Reverting '{vm.Name}'...");
            var (ok, msg) = await Task.Run(() => AdvisorService.RevertSingleTweak(vm.Tweak, _engine));
            PopBusy();
            sw.IsEnabled = true;
            ShowToast(ok ? "REVERTED" : "FAILED", msg, ok ? ToastKind.Success : ToastKind.Error);
            await RefreshTweakLiveStatesAsync();
        }
        else
        {
            if (vm.Tweak.Risk is RiskLevel.Aggressive or RiskLevel.ExpertPermanent)
            {
                var warn = string.IsNullOrWhiteSpace(vm.GuardrailWarning) ? "" : $"\n\nGuardrail: {vm.GuardrailWarning}";
                if (GlassDialog.Show($"Apply '{vm.Name}'?{warn}", "Confirm Apply", MessageBoxButton.YesNo,
                    vm.Tweak.Risk == RiskLevel.ExpertPermanent ? MessageBoxImage.Warning : MessageBoxImage.Question) != MessageBoxResult.Yes)
                {
                    vm.NotifySwitchRefresh();
                    return;
                }
            }

            sw.IsEnabled = false;
            PushBusy($"Applying '{vm.Name}'...");
            var summary = await Task.Run(() =>
            {
                var plan = _engine.BuildDiffPlan([vm.Id], _hardware, allowExpert);
                return _engine.ExecutePlan(plan, $"Single:{vm.Id}", allowExpert, createRestorePoint: false);
            });
            PopBusy();
            sw.IsEnabled = true;

            var ok = summary.AppliedCount > 0 && summary.FailedCount == 0;
            var detail = summary.LogLines.LastOrDefault(l => l.Contains("FAIL", StringComparison.OrdinalIgnoreCase))
                         ?? summary.LogLines.LastOrDefault()
                         ?? "Error";
            ShowToast(ok ? "APPLIED" : "FAILED",
                ok ? $"Applied '{vm.Name}'." : $"Failed '{vm.Name}': {detail}",
                ok ? ToastKind.Success : ToastKind.Error);
            if (!ok)
            {
                if (vm.Id == "expert_disable_defender_policy" &&
                    detail.Contains("Tamper Protection", StringComparison.OrdinalIgnoreCase))
                {
                    var openSec = GlassDialog.Show(
                        $"Could not apply '{vm.Name}':\n\n{detail}\n\nOpen Windows Security settings now so you can turn off Tamper Protection?",
                        "Tamper Protection Active",
                        MessageBoxButton.YesNo,
                        MessageBoxImage.Warning);
                    if (openSec == MessageBoxResult.Yes)
                        OpenWindowsSecurityBtn_Click(this, new RoutedEventArgs());
                }
                else
                {
                    GlassDialog.Show($"Could not apply '{vm.Name}':\n\n{detail}", "Flash Optimizer — Action Failed", MessageBoxButton.OK, MessageBoxImage.Warning);
                }
            }

            RefreshVaultList();
            await RefreshTweakLiveStatesAsync();
        }
        UpdatePendingQueueBanner();
        TrimOwnFootprint();
    }

    private async void RefreshTweakStatesBtn_Click(object sender, RoutedEventArgs e)
    {
        await RefreshTweakLiveStatesAsync();
        ShowToast("REFRESHED", $"Verified live states across {_allTweakRows.Count} tweaks.", ToastKind.Info);
        TrimOwnFootprint();
    }

    private void CategoryTab_Checked(object sender, RoutedEventArgs e)
    {
        if (sender is not RadioButton rb || rb.Tag is not string tag) return;
        _activeCategoryTag = tag;
        if (ActiveCategoryTitleText == null) return;
        ActiveCategoryTitleText.Text = GetCategoryTitle(tag);
        if (ApplyVisibleCategoryBtn != null)
            ApplyVisibleCategoryBtn.Content = tag == "EXPERT" ? "+ Stage Expert" : "+ Stage Visible";
        ApplyTweakFilter();
    }

    private void PreviewVisibleTab_Click(object sender, RoutedEventArgs e)
    {
        var allowExpert = ExpertUnlockCheck.IsChecked == true;
        if (_activeCategoryTag == "EXPERT")
        {
            if (!allowExpert)
            {
                if (!EnsureExpertUnlockedPrompt("Preview & apply Expert Mode tweaks?")) return;
                allowExpert = true;
            }
            var expIds = _filteredTweakRows.Where(r => !r.IsApplied).Select(r => r.Id).ToList();
            if (expIds.Count == 0)
            {
                GlassDialog.Show("All Expert Mode tweaks in this view are already applied.", "Flash Optimizer", MessageBoxButton.OK, MessageBoxImage.Information);
                return;
            }
            OpenDryRunModal(expIds, ActiveCategoryTitleText.Text, allowExpert);
            return;
        }

        var ids = _filteredTweakRows
            .Where(r => r.CanSelect && r.Tweak.Risk != RiskLevel.ExpertPermanent)
            .Select(r => r.Id)
            .ToList();
        if (ids.Count == 0)
        {
            GlassDialog.Show("No safe tweaks visible in this category.", "Flash Optimizer", MessageBoxButton.OK, MessageBoxImage.Information);
            return;
        }
        OpenDryRunModal(ids, ActiveCategoryTitleText.Text, allowExpert);
    }

    private void TweakFilter_Changed(object sender, EventArgs e) => ApplyTweakFilter();

    private void ApplyTweakFilter()
    {
        if (_filteredTweakRows == null || TweakSearchBox == null || StateFilterCombo == null || RiskFilterCombo == null) return;
        var query = TweakSearchBox.Text?.Trim() ?? "";
        var stateStr = StateFilterCombo.SelectedItem?.ToString() ?? "All States";
        var riskStr = RiskFilterCombo.SelectedItem?.ToString() ?? "All Risks";

        _filteredTweakRows.Clear();
        foreach (var row in _allTweakRows)
        {
            if (_activeCategoryTag == "EXPERT")
            {
                if (row.Tweak.Risk != RiskLevel.ExpertPermanent)
                    continue;
            }
            else if (_activeCategoryTag != "ALL" && !row.CategoryText.Equals(_activeCategoryTag, StringComparison.OrdinalIgnoreCase))
                continue;
            if (stateStr == "Off Only" && row.IsApplied)
                continue;
            if (stateStr == "Applied Only" && !row.IsApplied)
                continue;
            if (stateStr == "Queued Only" && !row.HasPendingChange)
                continue;
            if (riskStr != "All Risks" && !row.RiskLabel.Equals(riskStr, StringComparison.OrdinalIgnoreCase))
                continue;
            if (!string.IsNullOrEmpty(query) &&
                !row.Name.Contains(query, StringComparison.OrdinalIgnoreCase) &&
                !row.Description.Contains(query, StringComparison.OrdinalIgnoreCase) &&
                !row.Id.Contains(query, StringComparison.OrdinalIgnoreCase))
                continue;
            _filteredTweakRows.Add(row);
        }

        if (TweakVisibleCountText != null)
            TweakVisibleCountText.Text = $"Showing {_filteredTweakRows.Count} of {_allTweakRows.Count} tweaks";
    }

    // ==================== CLEAN & BOOST ====================
    private async Task RefreshAdvisorAllAsync()
    {
        try
        {
            var showAllSvcs = ShowAllServicesCheck?.IsChecked == true;
            var showAllApps = ShowAllAppsCheck?.IsChecked == true;

            // Trim self working set and keep UI quiet while sampling native process CPU/RAM
            TrimOwnFootprint();
            var procsTask = Task.Run(NativeCore.ScanBottlenecks);
            var startupTask = Task.Run(SystemHelpers.GetStartupEntries);
            await Task.WhenAll(procsTask, startupTask);

            PushBusy("Scanning services and installed apps...");
            var svcsTask = Task.Run(() => showAllSvcs
                ? AdvisorService.InspectAllWindowsServices()
                : AdvisorService.InspectPerformanceAndBatteryServices(_hardware));
            var appsTask = Task.Run(() => showAllApps
                ? AdvisorService.ScanAllInstalledAppxApps()
                : AdvisorService.ScanInstalledBloatApps(_hardware));

            await Task.WhenAll(svcsTask, appsTask);

            _rawProcesses = procsTask.Result;
            _rawServices = svcsTask.Result;
            _rawApps = appsTask.Result;

            ApplyProcessFilter();
            ApplyServiceFilter();
            ApplyAppFilter();

            _startupRows.Clear();
            foreach (var st in startupTask.Result) _startupRows.Add(new StartupViewModel { Entry = st });

            RecalculateHealthScore();
        }
        catch (Exception ex)
        {
            ShowToast("SCAN ERROR", ex.Message, ToastKind.Error);
        }
        finally
        {
            PopBusy();
            TrimOwnFootprint();
        }
    }

    private void ApplyProcessFilter()
    {
        if (_bloatRows == null) return;
        var q = ProcessSearchBox?.Text?.Trim() ?? "";
        _bloatRows.Clear();
        foreach (var p in _rawProcesses)
        {
            if (!string.IsNullOrEmpty(q) && !p.Name.Contains(q, StringComparison.OrdinalIgnoreCase))
                continue;
            _bloatRows.Add(new BottleneckViewModel { Process = p });
        }
    }

    private void ApplyServiceFilter()
    {
        if (_serviceRows == null) return;
        var q = ServiceSearchBox?.Text?.Trim() ?? "";
        _serviceRows.Clear();
        foreach (var s in _rawServices)
        {
            if (!string.IsNullOrEmpty(q) && !s.ServiceName.Contains(q, StringComparison.OrdinalIgnoreCase) && !s.DisplayName.Contains(q, StringComparison.OrdinalIgnoreCase))
                continue;
            _serviceRows.Add(new ServiceRowViewModel { Service = s });
        }
    }

    private void ApplyAppFilter()
    {
        if (_bloatAppRows == null) return;
        var q = AppSearchBox?.Text?.Trim() ?? "";
        _bloatAppRows.Clear();
        foreach (var a in _rawApps)
        {
            if (!string.IsNullOrEmpty(q) && !a.DisplayName.Contains(q, StringComparison.OrdinalIgnoreCase))
                continue;
            _bloatAppRows.Add(new BloatAppRowViewModel { App = a });
        }
    }

    private void ProcessSearchBox_Changed(object sender, TextChangedEventArgs e) => ApplyProcessFilter();
    private void ServiceSearchBox_Changed(object sender, TextChangedEventArgs e) => ApplyServiceFilter();
    private void AppSearchBox_Changed(object sender, TextChangedEventArgs e) => ApplyAppFilter();
    private async void ShowAllServicesCheck_Changed(object sender, RoutedEventArgs e) => await RefreshAdvisorAllAsync();
    private async void ShowAllAppsCheck_Changed(object sender, RoutedEventArgs e) => await RefreshAdvisorAllAsync();

    private async void ScanAllAdvisorBtn_Click(object sender, RoutedEventArgs e)
    {
        await RefreshTweakLiveStatesAsync();
        await RefreshAdvisorAllAsync();
        RefreshDiskTargets();
        ShowToast("SCAN COMPLETE", $"Scanned {_bloatRows.Count} processes, {_serviceRows.Count} services, {_bloatAppRows.Count} apps.", ToastKind.Info);
    }

    private void AddProcessToWatchBtn_Click(object sender, RoutedEventArgs e)
    {
        if (sender is not Button btn || btn.Tag is not BottleneckViewModel vm) return;
        var exe = vm.Process.Name;
        if (_watchedExes.Any(x => x.Equals(exe, StringComparison.OrdinalIgnoreCase)))
        {
            ShowToast("ALREADY WATCHED", $"'{exe}' already in Auto-Boost.", ToastKind.Info);
            return;
        }
        _watchedExes.Add(exe);
        _autopilotConfig.WatchedExes = _watchedExes.ToList();
        AutopilotService.SaveConfig(_autopilotConfig, _engine.BaseDataDir);
        ShowToast("WATCHED", $"Added '{exe}' to Auto-Boost.", ToastKind.Success);
    }

    private void BoostProcessPrioBtn_Click(object sender, RoutedEventArgs e)
    {
        if (sender is not Button btn || btn.Tag is not BottleneckViewModel vm) return;
        var p = vm.Process;
        if (GlassDialog.Show($"Set '{p.Name}' (PID {p.Pid}) priority to High?", "Confirm Priority", MessageBoxButton.YesNo, MessageBoxImage.Question) != MessageBoxResult.Yes)
            return;
        var (ok, msg) = AdvisorService.SetProcessPriority(p.Pid, p.Name, ProcessPriorityClass.High);
        ShowToast(ok ? "PRIORITY" : "FAILED", msg, ok ? ToastKind.Success : ToastKind.Error);
    }

    private async void RemediateProcessBtn_Click(object sender, RoutedEventArgs e)
    {
        if (sender is not Button btn || btn.Tag is not BottleneckViewModel vm) return;
        var p = vm.Process;
        if (!p.CanDisableSafely) return;

        if (GlassDialog.Show($"{vm.ActionButtonText}: '{p.Name}' (PID {p.Pid})?\n{p.Recommendation}", "Confirm Action", MessageBoxButton.YesNo, MessageBoxImage.Question) != MessageBoxResult.Yes)
            return;

        PushBusy($"Stopping '{p.Name}'...");
        var (ok, msg) = await Task.Run(() => AdvisorService.RemediateBottleneckProcess(p, _engine, _hardware));
        PopBusy();
        ShowToast(ok ? "CONFIRMED" : "NOTICE", msg, ok ? ToastKind.Success : ToastKind.Warning);
        await RefreshAdvisorAllAsync();
        await RefreshTweakLiveStatesAsync();
    }

    private async void ServiceActionBtn_Click(object sender, RoutedEventArgs e)
    {
        if (sender is not Button btn || btn.Tag is not ServiceRowViewModel vm) return;
        var s = vm.Service;
        if (vm.IsAlreadyTarget)
        {
            ShowToast("NO CHANGE", $"'{s.ServiceName}' already {s.StartMode}.", ToastKind.Info);
            return;
        }
        if (GlassDialog.Show($"Stop & set '{s.DisplayName}' to {s.RecommendedTargetMode}?", "Confirm Service", MessageBoxButton.YesNo, MessageBoxImage.Question) != MessageBoxResult.Yes)
            return;

        PushBusy($"Updating service '{s.ServiceName}'...");
        var (ok, msg) = await Task.Run(() => AdvisorService.DisableOrSetServiceMode(s.ServiceName, s.RecommendedTargetMode, _engine));
        PopBusy();
        ShowToast(ok ? "CONFIRMED" : "FAILED", msg, ok ? ToastKind.Success : ToastKind.Error);
        RefreshVaultList();
        await RefreshAdvisorAllAsync();
    }

    private async void ForceDisableServiceBtn_Click(object sender, RoutedEventArgs e)
    {
        if (sender is not Button btn || btn.Tag is not ServiceRowViewModel vm) return;
        var s = vm.Service;
        if (!s.CanDisableSafely) return;
        if (GlassDialog.Show($"Stop & DISABLE '{s.DisplayName}' ({s.ServiceName})?", "Confirm Disable", MessageBoxButton.YesNo, MessageBoxImage.Warning) != MessageBoxResult.Yes)
            return;

        PushBusy($"Disabling '{s.ServiceName}'...");
        var (ok, msg) = await Task.Run(() => AdvisorService.DisableOrSetServiceMode(s.ServiceName, "Disabled", _engine));
        PopBusy();
        ShowToast(ok ? "DISABLED" : "FAILED", msg, ok ? ToastKind.Success : ToastKind.Error);
        RefreshVaultList();
        await RefreshAdvisorAllAsync();
    }

    private async void RestoreServiceBtn_Click(object sender, RoutedEventArgs e)
    {
        if (sender is not Button btn || btn.Tag is not ServiceRowViewModel vm) return;
        var s = vm.Service;
        if (GlassDialog.Show($"Set '{s.DisplayName}' to Manual?", "Confirm Restore", MessageBoxButton.YesNo, MessageBoxImage.Question) != MessageBoxResult.Yes)
            return;

        PushBusy($"Restoring '{s.ServiceName}'...");
        var (ok, msg) = await Task.Run(() => AdvisorService.RestoreServiceMode(s.ServiceName, "Manual"));
        PopBusy();
        ShowToast(ok ? "RESTORED" : "FAILED", msg, ok ? ToastKind.Success : ToastKind.Error);
        await RefreshAdvisorAllAsync();
    }

    private async void RemoveBloatAppBtn_Click(object sender, RoutedEventArgs e)
    {
        if (sender is not Button btn || btn.Tag is not BloatAppRowViewModel vm) return;
        var app = vm.App;
        if (!app.IsInstalled) return;
        if (GlassDialog.Show($"Uninstall '{app.DisplayName}' for all users?", "Confirm Uninstall", MessageBoxButton.YesNo, MessageBoxImage.Warning) != MessageBoxResult.Yes)
            return;

        PushBusy($"Uninstalling '{app.DisplayName}'...");
        var (ok, msg) = await Task.Run(() => AdvisorService.RemoveBloatApp(app));
        PopBusy();
        ShowToast(ok ? "REMOVED" : "FAILED", msg, ok ? ToastKind.Success : ToastKind.Warning);
        await RefreshAdvisorAllAsync();
    }

    private void RefreshStartupEntries()
    {
        _startupRows.Clear();
        foreach (var entry in SystemHelpers.GetStartupEntries())
            _startupRows.Add(new StartupViewModel { Entry = entry });
    }

    private void RefreshStartupBtn_Click(object sender, RoutedEventArgs e)
    {
        RefreshStartupEntries();
        ShowToast("REFRESHED", $"Found {_startupRows.Count} startup entries.", ToastKind.Info);
    }

    private void ToggleStartupBtn_Click(object sender, RoutedEventArgs e)
    {
        if (sender is not Button btn || btn.Tag is not StartupViewModel vm) return;
        var next = !vm.Entry.IsEnabled;
        var verb = next ? "Enable" : "Disable";
        if (GlassDialog.Show($"{verb} startup entry '{vm.Entry.Name}'?", $"Confirm {verb}", MessageBoxButton.YesNo, MessageBoxImage.Question) != MessageBoxResult.Yes)
            return;
        SystemHelpers.SetStartupEntryEnabled(vm.Entry, next);
        RefreshStartupEntries();
        ShowToast("CONFIRMED", $"{verb}d '{vm.Entry.Name}'.", ToastKind.Success);
    }

    private void DeleteStartupBtn_Click(object sender, RoutedEventArgs e)
    {
        if (sender is not Button btn || btn.Tag is not StartupViewModel vm) return;
        if (GlassDialog.Show($"Delete startup Run entry '{vm.Entry.Name}'?", "Confirm Delete", MessageBoxButton.YesNo, MessageBoxImage.Warning) != MessageBoxResult.Yes)
            return;
        var (ok, msg) = AdvisorService.DeleteStartupEntry(vm.Entry);
        RefreshStartupEntries();
        ShowToast(ok ? "DELETED" : "FAILED", msg, ok ? ToastKind.Success : ToastKind.Error);
    }

    // ==================== DISK & RAM ====================
    private async void RefreshDiskTargets()
    {
        PushBusy("Scanning disk caches...");
        try
        {
            var targets = await Task.Run(NativeCore.ScanCleanupTargets);
            _diskRows.Clear();
            foreach (var t in targets)
                _diskRows.Add(new DiskTargetViewModel { Target = t, IsSelected = t.SafeByDefault });
            var totalMb = targets.Sum(t => (double)t.Bytes) / (1024.0 * 1024.0);
            DiskCleanResultText.Text = $"{totalMb:F1} MB reclaimable across {targets.Count} categories";
            RecalculateHealthScore();
        }
        catch (Exception ex)
        {
            DiskCleanResultText.Text = ex.Message;
        }
        finally
        {
            PopBusy();
        }
    }

    private void ScanDiskBtn_Click(object sender, RoutedEventArgs e) => RefreshDiskTargets();

    private async void CleanDiskBtn_Click(object sender, RoutedEventArgs e)
    {
        var checkedRows = _diskRows.Where(r => r.IsSelected).ToList();
        if (checkedRows.Count == 0) return;

        var estMb = checkedRows.Sum(r => (double)r.Target.Bytes) / (1024.0 * 1024.0);
        if (GlassDialog.Show($"Clean {checkedRows.Count} selected caches (~{estMb:F1} MB)?", "Confirm Cleanup", MessageBoxButton.YesNo, MessageBoxImage.Question) != MessageBoxResult.Yes)
            return;

        PushBusy("Cleaning caches...");
        var res = await Task.Run(() => NativeCore.CleanTargets(checkedRows.Select(r => r.Target.Id)));
        PopBusy();

        var msg = $"Reclaimed {res.TotalReclaimedBytes / (1024.0 * 1024.0):F1} MB ({res.TotalDeletedFiles:N0} files).";
        DiskCleanResultText.Text = msg;
        ShowToast("CLEANED", msg, ToastKind.Success);
        RefreshDiskTargets();
    }

    private async void TrimRamBtn_Click(object sender, RoutedEventArgs e)
    {
        if (GlassDialog.Show("Trim idle process working sets and purge standby RAM?", "Confirm RAM Trim", MessageBoxButton.YesNo, MessageBoxImage.Question) != MessageBoxResult.Yes)
            return;

        PushBusy("Trimming RAM...");
        var res = await Task.Run(() => NativeCore.TrimMemory(purgeStandby: true));
        PopBusy();

        var msg = $"Trimmed {res.TrimmedProcesses} processes. Free RAM: {res.BeforeAvailableMb:N0} -> {res.AfterAvailableMb:N0} MB (+{res.FreedMb} MB).";
        RamCleanerResultText.Text = msg;
        ShowToast("RAM TRIMMED", msg, ToastKind.Success);
        TrimOwnFootprint();
        UpdateMetricsOnce();
    }

    // ==================== DNS, TOOLS, VAULT, DRIFT & AUTOPILOT ====================
    private async Task RunDnsBenchmarkAsync()
    {
        try
        {
            var results = await FlashToolkitService.BenchmarkDnsProvidersAsync();
            _dnsRows.Clear();
            foreach (var r in results) _dnsRows.Add(new DnsRowViewModel { Result = r });
        }
        catch { }
    }

    private async void BenchmarkDnsBtn_Click(object sender, RoutedEventArgs e)
    {
        PushBusy("Benchmarking DNS...");
        await RunDnsBenchmarkAsync();
        PopBusy();
        var best = _dnsRows.FirstOrDefault(r => r.Result.Reachable);
        ShowToast("DNS", best != null ? $"Fastest: {best.Title} ({best.LatencyText})" : "Done.", ToastKind.Info);
    }

    private async void ApplyDnsRowBtn_Click(object sender, RoutedEventArgs e)
    {
        if (sender is not Button btn || btn.Tag is not DnsRowViewModel vm) return;
        var r = vm.Result;
        if (GlassDialog.Show($"Apply {r.ProviderName} ({r.PrimaryIp}) DNS?", "Confirm DNS", MessageBoxButton.YesNo, MessageBoxImage.Question) != MessageBoxResult.Yes)
            return;

        PushBusy($"Applying {r.ProviderName} DNS...");
        var (ok, msg) = await Task.Run(() => FlashToolkitService.ApplyDnsProvider(r.ProviderName, r.PrimaryIp, r.SecondaryIp));
        PopBusy();
        ShowToast(ok ? "DNS APPLIED" : "FAILED", msg, ok ? ToastKind.Success : ToastKind.Error);
        await RefreshTweakLiveStatesAsync();
    }

    private async void ResetDnsBtn_Click(object sender, RoutedEventArgs e)
    {
        if (GlassDialog.Show("Reset DNS to Automatic (DHCP)?", "Confirm Reset", MessageBoxButton.YesNo, MessageBoxImage.Question) != MessageBoxResult.Yes)
            return;

        PushBusy("Resetting DNS...");
        var (ok, msg) = await Task.Run(() => FlashToolkitService.ApplyDnsProvider("DHCP", "", ""));
        PopBusy();
        ShowToast(ok ? "DNS RESET" : "FAILED", msg, ok ? ToastKind.Success : ToastKind.Error);
        await RefreshTweakLiveStatesAsync();
    }

    private async void FlushDnsBtn_Click(object sender, RoutedEventArgs e)
    {
        PushBusy("Flushing DNS...");
        var (ok, msg) = await Task.Run(FlashToolkitService.FlushDns);
        PopBusy();
        ShowToast(ok ? "CONFIRMED" : "FAILED", msg, ok ? ToastKind.Success : ToastKind.Error);
    }

    private async void SsdTrimBtn_Click(object sender, RoutedEventArgs e)
    {
        if (GlassDialog.Show("Run SSD ReTrim now?", "Confirm SSD TRIM", MessageBoxButton.YesNo, MessageBoxImage.Question) != MessageBoxResult.Yes)
            return;
        PushBusy("Running SSD TRIM...");
        var (ok, msg) = await Task.Run(FlashToolkitService.TriggerSsdTrim);
        PopBusy();
        ShowToast(ok ? "CONFIRMED" : "NOTICE", msg, ok ? ToastKind.Success : ToastKind.Warning);
    }

    private async void DismCheckBtn_Click(object sender, RoutedEventArgs e)
    {
        PushBusy("Running DISM CheckHealth...");
        var (ok, msg) = await Task.Run(FlashToolkitService.RunDismCheckHealth);
        PopBusy();
        ShowToast(ok ? "HEALTHY" : "DISM", msg, ok ? ToastKind.Success : ToastKind.Warning);
    }

    private async void ManualRestorePointBtn_Click(object sender, RoutedEventArgs e)
    {
        if (GlassDialog.Show("Create a Windows System Restore Point?", "Confirm Restore Point", MessageBoxButton.YesNo, MessageBoxImage.Question) != MessageBoxResult.Yes)
            return;
        PushBusy("Creating Restore Point...");
        var ok = await Task.Run(() => SystemHelpers.CreateSystemRestorePoint("Flash Optimizer Checkpoint"));
        PopBusy();
        ShowToast(ok ? "CREATED" : "SKIPPED",
            ok ? "Restore Point created." : "Skipped (System Protection disabled or 24h limit).",
            ok ? ToastKind.Success : ToastKind.Warning);
    }

    private async void ScanDriftBtn_Click(object sender, RoutedEventArgs e)
    {
        PushBusy("Scanning Drift Guard...");
        _currentDrift = await Task.Run(() => _engine.CheckDrift());
        PopBusy();

        if (_currentDrift.Count == 0)
        {
            DriftStatusText.Text = "No drift detected.";
            ReapplyDriftBtn.IsEnabled = false;
            ShowToast("NO DRIFT", "All applied tweaks intact.", ToastKind.Success);
        }
        else
        {
            DriftStatusText.Text = $"{_currentDrift.Count} drifted: " + string.Join(", ", _currentDrift.Select(d => d.Name));
            ReapplyDriftBtn.IsEnabled = true;
            ShowToast("DRIFT", $"{_currentDrift.Count} optimization(s) reverted by Windows Update.", ToastKind.Warning);
        }
    }

    private async void ReapplyDriftBtn_Click(object sender, RoutedEventArgs e)
    {
        if (_currentDrift.Count == 0) return;
        if (GlassDialog.Show($"Re-apply {_currentDrift.Count} drifted tweak(s)?", "Confirm", MessageBoxButton.YesNo, MessageBoxImage.Question) != MessageBoxResult.Yes)
            return;

        PushBusy("Re-applying drifted tweaks...");
        var logs = await Task.Run(() => _engine.ReapplyDriftedTweaks(_currentDrift));
        PopBusy();

        DriftStatusText.Text = string.Join("\n", logs);
        ReapplyDriftBtn.IsEnabled = false;
        _currentDrift = [];
        ShowToast("CONFIRMED", $"Re-applied {logs.Count} item(s).", ToastKind.Success);
        await RefreshTweakLiveStatesAsync();
    }

    private void DriftTaskCheck_Changed(object sender, RoutedEventArgs e)
    {
        if (_suppressDriftEvent) return;
        var enable = DriftTaskCheck.IsChecked == true;
        var exePath = Process.GetCurrentProcess().MainModule?.FileName ?? Environment.ProcessPath ?? "";
        var ok = OptimizationEngine.ConfigureDriftGuardTask(enable, exePath);
        var msg = ok ? (enable ? "Weekly Drift Guard enabled." : "Weekly Drift Guard disabled.") : "Failed updating schedule.";
        DriftStatusText.Text = msg;
        ShowToast(ok ? "SCHEDULED" : "ERROR", msg, ok ? ToastKind.Success : ToastKind.Error);
    }

    private void RefreshVaultList()
    {
        try
        {
            var list = NativeCore.ListVaultSnapshots(_engine.VaultDir);
            _vaultRows.Clear();
            foreach (var item in list) _vaultRows.Add(new VaultRowViewModel { Info = item });
        }
        catch { }
    }

    private void RefreshVaultBtn_Click(object sender, RoutedEventArgs e) => RefreshVaultList();

    private async void RevertSnapshotBtn_Click(object sender, RoutedEventArgs e)
    {
        if (VaultListView.SelectedItem is not VaultRowViewModel vm) return;
        if (GlassDialog.Show($"Verify SHA-256 & revert '{vm.Info.SnapshotId}'?", "Confirm Revert", MessageBoxButton.YesNo, MessageBoxImage.Warning) != MessageBoxResult.Yes)
            return;

        PushBusy("Reverting snapshot...");
        var logs = await Task.Run(() => _engine.RevertSnapshot(vm.Info.SnapshotId));
        PopBusy();
        VaultStatusText.Text = string.Join("\n", logs);
        ShowToast("REVERTED", $"Processed rollback for '{vm.Info.SnapshotId}'.", ToastKind.Success);
        await RefreshTweakLiveStatesAsync();
    }

    private void ExportProfileBtn_Click(object sender, RoutedEventArgs e)
    {
        var dlg = new SaveFileDialog { Filter = "JSON Profile (*.json)|*.json", FileName = "flash-optimizer-profile.json" };
        if (dlg.ShowDialog() != true) return;
        var ids = _allTweakRows.Where(r => r.IsApplied).Select(r => r.Id);
        File.WriteAllText(dlg.FileName, _engine.ExportProfileJson("Flash Optimizer Profile", null, ExpertUnlockCheck.IsChecked == true, ids));
        ShowToast("EXPORTED", $"Saved {ids.Count()} applied tweaks.", ToastKind.Success);
    }

    private void ImportProfileBtn_Click(object sender, RoutedEventArgs e)
    {
        var dlg = new OpenFileDialog { Filter = "JSON Profile (*.json)|*.json" };
        if (dlg.ShowDialog() != true) return;
        var profile = _engine.ImportProfileJson(File.ReadAllText(dlg.FileName));
        if (profile == null) return;
        OpenDryRunModal(profile.TweakIds, profile.ProfileName, ExpertUnlockCheck.IsChecked == true && profile.IncludeExpertPermanent);
    }

    private void LoadAutopilotState()
    {
        _autopilotConfig = AutopilotService.LoadConfig(_engine.BaseDataDir);
        _suppressAutopilotEvent = true;
        AppAutoBoostCheck.IsChecked = _autopilotConfig.EnableAppAutoBoost;
        HighPriorityBoostCheck.IsChecked = _autopilotConfig.HighPriorityBoost;
        AcBatteryAutopilotCheck.IsChecked = _autopilotConfig.EnableAcBatteryAutopilot;
        _suppressAutopilotEvent = false;

        _watchedExes.Clear();
        foreach (var exe in _autopilotConfig.WatchedExes) _watchedExes.Add(exe);

        if (_autopilotConfig.EnablePrecisionTimer)
            ApplyPrecisionTimerInternal(true);
        RefreshTimerResolutionUi();
        RefreshPowerTelemetryUi();
    }

    private void RefreshTimerResolutionUi()
    {
        try
        {
            var t = NativeCore.GetTimerResolution();
            TimerBadgeText.Text = $"{t.CurrentMs:F3} ms";
            PrecisionTimerBtn.Content = _precisionTimerEnabled ? "Timer: 0.5ms ON" : "0.5ms Timer";
        }
        catch { }
    }

    private void RefreshPowerTelemetryUi()
    {
        try
        {
            var p = NativeCore.GetPowerTelemetry();
            PowerTelemetryBadgeText.Text = !p.HasBattery
                ? "Desktop AC"
                : (p.OnAcPower ? $"AC ({p.BatteryPercent}%)" : $"Battery ({p.BatteryPercent}%)");
        }
        catch { }
    }

    private void ApplyPrecisionTimerInternal(bool enable)
    {
        var res = NativeCore.SetTimerResolution(5000, enable);
        _precisionTimerEnabled = enable && res.Ok;
        _autopilotConfig.EnablePrecisionTimer = _precisionTimerEnabled;
        AutopilotService.SaveConfig(_autopilotConfig, _engine.BaseDataDir);
    }

    private void PrecisionTimerBtn_Click(object sender, RoutedEventArgs e)
    {
        var next = !_precisionTimerEnabled;
        if (GlassDialog.Show(next ? "Enable 0.500 ms kernel timer?" : "Restore default timer resolution?", "Confirm Timer", MessageBoxButton.YesNo, MessageBoxImage.Question) != MessageBoxResult.Yes)
            return;
        ApplyPrecisionTimerInternal(next);
        RefreshTimerResolutionUi();
        ShowToast(next ? "TIMER 0.5ms" : "TIMER DEFAULT", $"Timer resolution: {TimerBadgeText.Text}", ToastKind.Success);
    }

    private void AutopilotOption_Changed(object sender, RoutedEventArgs e)
    {
        if (_suppressAutopilotEvent) return;
        _autopilotConfig.EnableAppAutoBoost = AppAutoBoostCheck.IsChecked == true;
        _autopilotConfig.HighPriorityBoost = HighPriorityBoostCheck.IsChecked == true;
        _autopilotConfig.EnableAcBatteryAutopilot = AcBatteryAutopilotCheck.IsChecked == true;
        AutopilotService.SaveConfig(_autopilotConfig, _engine.BaseDataDir);
        SyncMetricsTimerState();
        ShowToast("SAVED", "Autopilot settings updated.", ToastKind.Info);
    }

    private void AddWatchExeBtn_Click(object sender, RoutedEventArgs e)
    {
        var raw = AddWatchExeBox.Text?.Trim() ?? "";
        if (string.IsNullOrWhiteSpace(raw)) return;
        if (!raw.EndsWith(".exe", StringComparison.OrdinalIgnoreCase)) raw += ".exe";
        if (_watchedExes.Any(x => x.Equals(raw, StringComparison.OrdinalIgnoreCase))) return;

        _watchedExes.Add(raw);
        _autopilotConfig.WatchedExes = _watchedExes.ToList();
        AutopilotService.SaveConfig(_autopilotConfig, _engine.BaseDataDir);
        AddWatchExeBox.Text = "";
        ShowToast("ADDED", $"Added '{raw}' to Auto-Boost.", ToastKind.Success);
    }

    private void RemoveWatchExeBtn_Click(object sender, RoutedEventArgs e)
    {
        if (WatchedExesListView.SelectedItem is not string selected) return;
        _watchedExes.Remove(selected);
        _autopilotConfig.WatchedExes = _watchedExes.ToList();
        AutopilotService.SaveConfig(_autopilotConfig, _engine.BaseDataDir);
        ShowToast("REMOVED", $"Removed '{selected}'.", ToastKind.Info);
    }

    private void RunAutopilotTick()
    {
        RefreshPowerTelemetryUi();

        if (_autopilotConfig.EnableAcBatteryAutopilot && _hardware.HasBattery)
        {
            var p = NativeCore.GetPowerTelemetry();
            if (_lastOnAcState != p.OnAcPower)
            {
                _lastOnAcState = p.OnAcPower;
                var mode = p.OnAcPower ? "HighPerformance" : (p.BatteryPercent <= 25 ? "PowerSaver" : "Balanced");
                Task.Run(() => FlashToolkitService.SetPowerMode(mode));
                AppendActivityLog($"[AUTOPILOT] AC={p.OnAcPower} ({p.BatteryPercent}%) -> {mode}");
            }
        }

        if (_autopilotConfig.EnableAppAutoBoost && _watchedExes.Count > 0)
        {
            var boostRes = NativeCore.BoostWatchedProcesses(_watchedExes, _autopilotConfig.HighPriorityBoost);
            if (boostRes.MatchedCount > 0)
            {
                var names = string.Join(", ", boostRes.MatchedExes);
                AutoBoostStatusText.Text = $"ACTIVE: {names}";
                if (!_autoBoostEngagedByWatchdog)
                {
                    _autoBoostEngagedByWatchdog = true;
                    Task.Run(() =>
                    {
                        var (_, msg, paused) = FlashToolkitService.ToggleFocusBoost(true, _focusPausedServices);
                        Dispatcher.Invoke(() =>
                        {
                            _focusBoostActive = true;
                            _focusPausedServices = paused;
                            HeaderFocusBoostBtn.Content = "Focus Boost: ON";
                            CardFocusBoostBtn.Content = "Boost: ON";
                            AppendActivityLog($"[AUTO-BOOST] {names} -> {msg}");
                            _trayService?.ShowBalloon("Flash Optimizer Auto-Boost", $"Boosted {names}");
                        });
                    });
                }
            }
            else
            {
                AutoBoostStatusText.Text = $"WATCHING ({_watchedExes.Count})";
                if (_autoBoostEngagedByWatchdog)
                {
                    _autoBoostEngagedByWatchdog = false;
                    var toRestore = _focusPausedServices.ToList();
                    Task.Run(() =>
                    {
                        var (_, msg, _) = FlashToolkitService.ToggleFocusBoost(false, toRestore);
                        Dispatcher.Invoke(() =>
                        {
                            _focusBoostActive = false;
                            _focusPausedServices = [];
                            HeaderFocusBoostBtn.Content = "Focus Boost: OFF";
                            CardFocusBoostBtn.Content = "Focus Boost";
                            AppendActivityLog($"[AUTO-BOOST] Restored -> {msg}");
                        });
                    });
                }
            }
        }
        else
        {
            AutoBoostStatusText.Text = "IDLE";
        }
    }

    private async void AnalyzeBootBtn_Click(object sender, RoutedEventArgs e)
    {
        PushBusy("Analyzing Windows Boot Forensics...");
        var report = await Task.Run(AutopilotService.InspectBootForensics);
        PopBusy();

        BootForensicsSummaryText.Text = report.Available ? $"{report.Summary} ({report.BootTimeLocal})" : report.Summary;
        _bootCulprits.Clear();
        foreach (var c in report.Culprits) _bootCulprits.Add(new BootCulpritViewModel { Item = c });
        ShowToast(report.Available ? "BOOT LOG" : "NO DATA", report.Summary, report.Available ? ToastKind.Info : ToastKind.Warning);
        TrimOwnFootprint();
    }

    private void PlayOpeningAnimation()
    {
        RootShellGrid.Opacity = 1.0;
    }

    private static void FadeInElement(UIElement? el)
    {
        if (el != null) el.Opacity = 1.0;
    }

    private void NestedList_PreviewMouseWheel(object sender, System.Windows.Input.MouseWheelEventArgs e)
    {
        if (sender is not DependencyObject d) return;
        DependencyObject? parent = VisualTreeHelper.GetParent(d);
        while (parent != null && parent is not ScrollViewer)
            parent = VisualTreeHelper.GetParent(parent);
        if (parent is ScrollViewer sv)
        {
            e.Handled = true;
            sv.ScrollToVerticalOffset(sv.VerticalOffset - (e.Delta / 3.0));
        }
    }

    private void OpenRepoBtn_Click(object sender, RoutedEventArgs e)
    {
        try { Process.Start(new ProcessStartInfo("https://github.com/mohamedrihsab/Flash-Optimizer") { UseShellExecute = true }); }
        catch { CopyRepoUrlBtn_Click(sender, e); }
    }

    private void CopyRepoUrlBtn_Click(object sender, RoutedEventArgs e)
    {
        try
        {
            Clipboard.SetText("https://github.com/mohamedrihsab/Flash-Optimizer");
            ShowToast("COPIED", "Copied GitHub repository URL to clipboard.", ToastKind.Info);
        }
        catch { }
    }
}
