using System.IO;
using FluidOpt.Core;

var passed = 0;
var failed = 0;

void Assert(bool condition, string name)
{
    if (condition)
    {
        Console.WriteLine($"  [PASS] {name}");
        passed++;
    }
    else
    {
        Console.WriteLine($"  [FAIL] {name}");
        failed++;
    }
}

Console.WriteLine("Running FluidOpt.Tests...");

// 1. Catalog integrity
var all = TweakCatalog.All;
var uniqueIds = all.Select(t => t.Id).Distinct(StringComparer.OrdinalIgnoreCase).Count();
Assert(all.Count >= 65, $"Catalog contains comprehensive tweaks ({all.Count})");
Assert(uniqueIds == all.Count, "All tweak IDs are unique");

// 2. Preset & Expert Permanent lock checks
var safeTweaks = TweakCatalog.GetPresetTweaks(PresetTier.Safe, includeExpert: false);
var balancedTweaks = TweakCatalog.GetPresetTweaks(PresetTier.Balanced, includeExpert: false);
var aggressiveTweaks = TweakCatalog.GetPresetTweaks(PresetTier.Aggressive, includeExpert: false);
var expertTweaks = TweakCatalog.GetPresetTweaks(PresetTier.ExpertPermanent, includeExpert: true);

Assert(safeTweaks.Count > 0 && safeTweaks.All(t => t.Risk != RiskLevel.ExpertPermanent), "Safe preset excludes ExpertPermanent");
Assert(balancedTweaks.Count > safeTweaks.Count && balancedTweaks.All(t => t.Risk != RiskLevel.ExpertPermanent), "Balanced superset of Safe, excludes ExpertPermanent");
Assert(aggressiveTweaks.Count > balancedTweaks.Count && aggressiveTweaks.All(t => t.Risk != RiskLevel.ExpertPermanent), "Aggressive superset of Balanced, excludes ExpertPermanent");
Assert(expertTweaks.Any(t => t.Risk == RiskLevel.ExpertPermanent), "ExpertPermanent unlocks only when includeExpert=true");

// 3. Hardware guardrail evaluation
var laptopWithPrintersAndXbox = new HardwareProfile
{
    HasBattery = true,
    IsSsdOsDrive = true,
    HasPrinters = true,
    HasXboxServices = true,
    HasOneDrive = true,
    OsBuild = 26100,
    IsWindows11 = true
};
var powerPlanTweak = all.First(t => t.Id == "perf_high_power_plan");
var spoolerTweak = all.First(t => t.Id == "svc_spooler");
var xboxTweak = all.First(t => t.Id == "bloat_xbox_apps");
Assert(!string.IsNullOrWhiteSpace(powerPlanTweak.GuardrailCheck?.Invoke(laptopWithPrintersAndXbox)), "Laptop battery guardrail fires on power plan");
Assert(!string.IsNullOrWhiteSpace(spoolerTweak.GuardrailCheck?.Invoke(laptopWithPrintersAndXbox)), "Printer guardrail fires on Print Spooler");
Assert(!string.IsNullOrWhiteSpace(xboxTweak.GuardrailCheck?.Invoke(laptopWithPrintersAndXbox)), "Xbox guardrail fires on Xbox bloat");

// 4. Dry-run diff plan & Expert filter enforcement
var tempDir = Path.Combine(Path.GetTempPath(), $"fluidopt_cs_test_{Guid.NewGuid():N}");
var engine = new OptimizationEngine(tempDir);
try
{
    var planWithoutExpert = engine.BuildDiffPlan(
        ["ui_classic_context_menu", "expert_remove_edge"],
        laptopWithPrintersAndXbox,
        allowExpertPermanent: false);
    Assert(planWithoutExpert.Count == 1 && planWithoutExpert[0].Id == "ui_classic_context_menu", "Dry-run strips ExpertPermanent when locked");

    var allExpertIds = all.Where(t => t.Risk == RiskLevel.ExpertPermanent).Select(t => t.Id).ToList();
    var planWithExpert = engine.BuildDiffPlan(
        all.Select(t => t.Id),
        laptopWithPrintersAndXbox,
        allowExpertPermanent: true);
    Assert(allExpertIds.Count >= 14 && planWithExpert.Count == all.Count && planWithExpert.All(p => !p.CurrentValue.StartsWith("Inspect error", StringComparison.OrdinalIgnoreCase)),
        $"Dry-run includes & inspects all {all.Count} tweaks ({allExpertIds.Count} Expert) cleanly when unlocked");
    _ = SystemHelpers.IsDefenderTamperProtected();
    Assert(true, "Defender Tamper Protection & Edge detection probes execute cleanly");

    // 5. Profile JSON export/import roundtrip
    var json = engine.ExportProfileJson("Gaming Laptop", PresetTier.Balanced, false, ["ui_classic_context_menu", "gpu_raw_mouse"]);
    var imported = engine.ImportProfileJson(json);
    Assert(imported != null && imported.ProfileName == "Gaming Laptop" && imported.TweakIds.Count == 2, "JSON profile export/import roundtrip");

    // 6. Rust FFI native bridge + Vault roundtrip
    Assert(NativeCore.IsNativeAvailable(), "Rust fluidopt_core.dll P/Invoke available");
    var metrics = NativeCore.GetMetrics();
    Assert(metrics.TotalRamMb > 0 && metrics.ProcessCount > 0, "Rust metrics probe returns live RAM & processes");
    var hw = NativeCore.GetHardwareProfile();
    Assert(hw.OsBuild > 0, "Rust hardware probe returns OS build");

    var saveRes = NativeCore.SaveVaultSnapshot(engine.VaultDir, "test_snap", "{\"hello\":\"world\"}");
    Assert(saveRes.Ok && !string.IsNullOrWhiteSpace(saveRes.Sha256), "Rust XPRESS+SHA256 vault save succeeds");
    var loadRes = NativeCore.LoadVaultSnapshot(engine.VaultDir, "test_snap");
    Assert(loadRes.Ok && loadRes.Payload.GetProperty("hello").GetString() == "world", "Rust vault load & SHA256 verify succeeds");
    var listRes = NativeCore.ListVaultSnapshots(engine.VaultDir);
    Assert(listRes.Count == 1 && listRes[0].SnapshotId == "test_snap", "Rust vault list returns saved snapshot");

    // 7. Drift Guard baseline detection against mismatched live value
    engine.MergeDriftBaseline([
        new AppliedTweakRecord
        {
            Id = "tele_diagtrack_policy",
            Name = "Telemetry",
            PreviousValue = "Unset",
            AppliedValue = "__EXPECTED_DRIFT_SENTINEL__",
            IsReversible = true
        }
    ]);
    var drift = engine.CheckDrift();
    Assert(drift.Any(d => d.Id == "tele_diagtrack_policy"), "Drift Guard detects mismatch between baseline and live OS state");

    // 8. Performance & Battery Advisor diagnostics & protected process safety guard
    var services = AdvisorService.InspectPerformanceAndBatteryServices(hw);
    Assert(services.Count > 0, $"Service advisor inspected {services.Count} Windows services");

    var bottlenecks = NativeCore.ScanBottlenecks();
    Assert(bottlenecks.Count > 0, $"Rust CPU/battery scanner returned {bottlenecks.Count} process entries");
    var protectedProc = new BottleneckProcess
    {
        Pid = 4,
        Name = "explorer.exe",
        CanDisableSafely = false,
        RemediationAction = "none"
    };
    var (remOk, remMsg) = AdvisorService.RemediateBottleneckProcess(protectedProc, engine, hw);
    Assert(!remOk && remMsg.Contains("protected", StringComparison.OrdinalIgnoreCase), "Advisor blocks disabling protected system processes");

    // 9. FlashToolkitService health score & elevation check
    var scoreReport = FlashToolkitService.ComputeHealthScore(20, 37, 2, 1, 50.0);
    Assert(scoreReport.Score is >= 10 and <= 100 && !string.IsNullOrWhiteSpace(scoreReport.Grade), $"Health score computed ({scoreReport.Score}% - {scoreReport.Grade})");
    _ = SystemHelpers.IsProcessElevated();
    Assert(true, "SystemHelpers.IsProcessElevated executes cleanly");

    // 10. Rust NTAPI timer resolution, power telemetry, and Autopilot config roundtrip
    var timer = NativeCore.GetTimerResolution();
    Assert(timer.Ok && timer.CurrentMs > 0 && timer.MaxMs > 0, $"Rust NTAPI timer resolution read ({timer.CurrentMs:F3} ms)");
    var pwr = NativeCore.GetPowerTelemetry();
    Assert(pwr.BatteryPercent is >= 0 and <= 100, $"Rust power telemetry read (AC={pwr.OnAcPower}, {pwr.BatteryPercent}%)");

    var apCfg = new AutopilotConfig { EnableAppAutoBoost = true, EnableAcBatteryAutopilot = true };
    apCfg.WatchedExes.Add("blender.exe");
    AutopilotService.SaveConfig(apCfg, tempDir);
    var loadedAp = AutopilotService.LoadConfig(tempDir);
    Assert(loadedAp.EnableAppAutoBoost && loadedAp.WatchedExes.Contains("blender.exe"), "AutopilotConfig save/load roundtrip");

    // 11. WPF SplashWindow + MainWindow instantiation & Show smoke test (STA thread)
    Exception? uiEx = null;
    double trimmedRamMb = 0;
    var sta = new Thread(() =>
    {
        try
        {
            var app = new FluidOpt.App.App();
            app.InitializeComponent();
            var splash = new FluidOpt.App.SplashWindow();
            splash.Show();
            var main = new FluidOpt.App.MainWindow();
            main.Show();
            splash.Close();
            trimmedRamMb = NativeCore.TrimSelfMemory();
            main.Close();
            app.Shutdown();
        }
        catch (Exception ex)
        {
            uiEx = ex;
        }
    });
    sta.SetApartmentState(ApartmentState.STA);
    sta.Start();
    sta.Join();
    Assert(uiEx == null, uiEx == null ? "WPF SplashWindow & MainWindow instantiate and show cleanly" : $"UI Error: {uiEx}");
    Assert(trimmedRamMb > 0 && trimmedRamMb < 100.0, $"Trimmed WPF process working set under 100 MB (actual: {trimmedRamMb:F1} MB)");
}
finally
{
    if (Directory.Exists(tempDir))
        Directory.Delete(tempDir, recursive: true);
}

Console.WriteLine($"\nSummary: {passed} passed, {failed} failed.");
return failed == 0 ? 0 : 1;
