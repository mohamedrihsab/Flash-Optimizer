using System.Collections.ObjectModel;
using System.Windows;
using System.Windows.Media;
using FluidOpt.Core;

namespace FluidOpt.App;

public sealed class DiffRowViewModel
{
    private static Brush Freeze(Color c) { var b = new SolidColorBrush(c); b.Freeze(); return b; }
    private static readonly Brush BrSet = Freeze(Color.FromRgb(0x22, 0xC5, 0x5E));
    private static readonly Brush BrChange = Freeze(Color.FromRgb(0x00, 0xC8, 0xFF));
    private static readonly Brush BrRiskSafeBg = Freeze(Color.FromArgb(0x2C, 0x22, 0xC5, 0x5E));
    private static readonly Brush BrRiskSafeFg = Freeze(Color.FromRgb(0x4A, 0xDE, 0x80));
    private static readonly Brush BrRiskModBg = Freeze(Color.FromArgb(0x2E, 0xF5, 0x9E, 0x0B));
    private static readonly Brush BrRiskModFg = Freeze(Color.FromRgb(0xFC, 0xD3, 0x4D));
    private static readonly Brush BrRiskAggBg = Freeze(Color.FromArgb(0x2E, 0xF9, 0x73, 0x16));
    private static readonly Brush BrRiskAggFg = Freeze(Color.FromRgb(0xFD, 0xBA, 0x74));
    private static readonly Brush BrRiskExpBg = Freeze(Color.FromArgb(0x30, 0xEF, 0x44, 0x44));
    private static readonly Brush BrRiskExpFg = Freeze(Color.FromRgb(0xFC, 0xA5, 0xA5));

    public required TweakDiffItem Item { get; init; }
    public bool IsApproved { get; set; }
    public string Name => Item.Name;
    public string RiskLabel => Item.Risk.ToString();
    public string DiffText => $"Current: {Item.CurrentValue}   ->   Target: {Item.ProposedValue}";
    public string? GuardrailWarning => Item.GuardrailWarning;
    public Visibility WarningVisibility => string.IsNullOrWhiteSpace(Item.GuardrailWarning) ? Visibility.Collapsed : Visibility.Visible;
    public Visibility RebootVisibility => Item.RequiresReboot ? Visibility.Visible : Visibility.Collapsed;
    public string StatusLabel => Item.IsAlreadyInTargetState ? "ALREADY SET" : "WILL CHANGE";

    public Brush StatusBrush => Item.IsAlreadyInTargetState ? BrSet : BrChange;

    public Brush RiskBg => Item.Risk switch
    {
        RiskLevel.Safe => BrRiskSafeBg,
        RiskLevel.Moderate => BrRiskModBg,
        RiskLevel.Aggressive => BrRiskAggBg,
        RiskLevel.ExpertPermanent => BrRiskExpBg,
        _ => Brushes.Transparent
    };

    public Brush RiskFg => Item.Risk switch
    {
        RiskLevel.Safe => BrRiskSafeFg,
        RiskLevel.Moderate => BrRiskModFg,
        RiskLevel.Aggressive => BrRiskAggFg,
        RiskLevel.ExpertPermanent => BrRiskExpFg,
        _ => Brushes.White
    };
}

public partial class DryRunWindow : Window
{
    private readonly OptimizationEngine _engine;
    private readonly string _presetName;
    private readonly bool _allowExpert;
    private readonly ObservableCollection<DiffRowViewModel> _rows = [];

    public ApplyExecutionSummary? Summary { get; private set; }

    public DryRunWindow(
        OptimizationEngine engine,
        List<TweakDiffItem> plan,
        string presetName,
        bool allowExpert)
    {
        InitializeComponent();
        _engine = engine;
        _presetName = presetName;
        _allowExpert = allowExpert;

        Loaded += (_, _) => DwmHelper.ApplyFluentMica(this, ThemeManager.IsDark);

        foreach (var item in plan)
        {
            _rows.Add(new DiffRowViewModel
            {
                Item = item,
                IsApproved = !item.IsAlreadyInTargetState
            });
        }

        DiffListView.ItemsSource = _rows;
        var changeCount = plan.Count(p => !p.IsAlreadyInTargetState);
        HeaderTitle.Text = $"Dry-Run Diff Preview — {presetName}";
        HeaderSubtitle.Text = $"{changeCount} tweak(s) will be modified, {plan.Count - changeCount} already optimized. Uncheck any item to skip.";
        if (changeCount == 0)
        {
            ApplyBtn.IsEnabled = false;
            ExecutionLogBox.Text = "All inspected tweaks are already in their target optimized state.";
        }
    }

    private async void ApplyBtn_Click(object sender, RoutedEventArgs e)
    {
        var approved = _rows.Where(r => r.IsApproved).Select(r => r.Item).ToList();
        if (approved.Count == 0)
        {
            GlassDialog.Show("No changes checked to apply.", "Flash Optimizer", MessageBoxButton.OK, MessageBoxImage.Information);
            return;
        }

        var confirm = GlassDialog.Show(
            $"Apply {approved.Count} approved optimization(s) to Windows 11 now?\n\n" +
            (CreateRestorePointCheck.IsChecked == true ? "• A System Restore Point & SHA-256 Vault snapshot will be saved first." : "• A SHA-256 Vault snapshot will be saved first."),
            "Confirm Apply Optimizations",
            MessageBoxButton.YesNo,
            MessageBoxImage.Question);
        if (confirm != MessageBoxResult.Yes)
            return;

        ApplyBtn.IsEnabled = false;
        CloseBtn.IsEnabled = false;
        ExecutionLogBox.Text = "";
        var createRestore = CreateRestorePointCheck.IsChecked == true;

        var summary = await Task.Run(() => _engine.ExecutePlan(
            approved,
            _presetName,
            _allowExpert,
            createRestore,
            line => Dispatcher.Invoke(() =>
            {
                ExecutionLogBox.AppendText(line + Environment.NewLine);
                ExecutionLogBox.ScrollToEnd();
            })));

        Summary = summary;
        var ramDelta = (long)summary.AfterMetrics.AvailableRamMb - (long)summary.BeforeMetrics.AvailableRamMb;
        var procDelta = (int)summary.BeforeMetrics.ProcessCount - (int)summary.AfterMetrics.ProcessCount;
        ImpactSummaryText.Text = $"Applied {summary.AppliedCount} (Failed {summary.FailedCount}) | RAM delta: {ramDelta:+#;-#;0} MB | Procs delta: {procDelta:+#;-#;0}" +
                                  (summary.RequiresReboot ? " | Reboot recommended" : "");
        CloseBtn.IsEnabled = true;
    }

    private void CloseBtn_Click(object sender, RoutedEventArgs e)
    {
        DialogResult = Summary != null;
        Close();
    }
}
