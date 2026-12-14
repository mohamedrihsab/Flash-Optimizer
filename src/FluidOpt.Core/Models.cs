using System.Text.Json;

namespace FluidOpt.Core;

public enum PresetTier
{
    Safe,
    Balanced,
    Aggressive,
    ExpertPermanent
}

public enum RiskLevel
{
    Safe,
    Moderate,
    Aggressive,
    ExpertPermanent
}

public enum TweakCategory
{
    BloatwareAndApps,
    TelemetryAndPrivacy,
    ServicesAndStartup,
    UiAndExplorer,
    PerformanceAndPower,
    NetworkAndDns,
    InputAndGaming,
    StorageAndNtfs,
    WindowsUpdateAndSecurity
}

public sealed class SystemMetrics
{
    public double CpuUsagePercent { get; set; }
    public uint MemoryLoadPercent { get; set; }
    public ulong TotalRamMb { get; set; }
    public ulong UsedRamMb { get; set; }
    public ulong AvailableRamMb { get; set; }
    public ulong CommitTotalMb { get; set; }
    public ulong CommitLimitMb { get; set; }
    public uint ProcessCount { get; set; }
    public uint ThreadCount { get; set; }
    public uint HandleCount { get; set; }
    public ulong UptimeSeconds { get; set; }
    public uint LogicalCores { get; set; }
}

public sealed class HardwareProfile
{
    public bool HasBattery { get; set; }
    public bool OnAcPower { get; set; }
    public bool IsSsdOsDrive { get; set; }
    public uint OsMajor { get; set; }
    public uint OsBuild { get; set; }
    public bool IsWindows11 { get; set; }
    public string WindowsRelease { get; set; } = "Windows 11";
    public ulong TotalRamGb { get; set; }
    public uint LogicalCores { get; set; }
    public bool HasPrinters { get; set; }
    public bool HasXboxServices { get; set; }
    public bool HasOneDrive { get; set; }
}

public sealed class CleanupTarget
{
    public string Id { get; set; } = "";
    public string Name { get; set; } = "";
    public string Description { get; set; } = "";
    public ulong Bytes { get; set; }
    public ulong FileCount { get; set; }
    public bool SafeByDefault { get; set; }
}

public sealed class CleanTargetResult
{
    public string Id { get; set; } = "";
    public ulong ReclaimedBytes { get; set; }
    public ulong DeletedFiles { get; set; }
    public ulong SkippedInUse { get; set; }
}

public sealed class CleanResult
{
    public ulong TotalReclaimedBytes { get; set; }
    public ulong TotalDeletedFiles { get; set; }
    public ulong TotalSkippedInUse { get; set; }
    public List<CleanTargetResult> Targets { get; set; } = [];
}

public sealed class BottleneckProcess
{
    public uint Pid { get; set; }
    public string Name { get; set; } = "";
    public double CpuPercent { get; set; }
    public double WorkingSetMb { get; set; }
    public uint Threads { get; set; }
    public uint DrainScore { get; set; }
    public string ImpactLevel { get; set; } = "Low";
    public string Category { get; set; } = "";
    public string Verdict { get; set; } = "";
    public string Recommendation { get; set; } = "";
    public bool CanDisableSafely { get; set; }
    public string RemediationAction { get; set; } = "none";
    public string Path { get; set; } = "";
}

public sealed class ServiceDiagnosticItem
{
    public required string ServiceName { get; init; }
    public required string DisplayName { get; init; }
    public required string CurrentStatus { get; init; }
    public required string StartMode { get; init; }
    public required string ImpactLevel { get; init; }
    public required string SafetyVerdict { get; init; }
    public required string Reason { get; init; }
    public string? GuardrailWarning { get; init; }
    public bool CanDisableSafely { get; init; }
    public string RecommendedTargetMode { get; init; } = "Disabled";
}

public sealed class BloatAppItem
{
    public required string Pattern { get; init; }
    public string PackageFullName { get; init; } = "";
    public required string DisplayName { get; init; }
    public string Publisher { get; init; } = "";
    public string Version { get; init; } = "";
    public required string SafetyVerdict { get; init; }
    public required string Description { get; init; }
    public bool IsInstalled { get; set; }
    public bool IsProtectedCore { get; init; }
    public string? GuardrailWarning { get; init; }
}

public sealed class TimerResolutionStatus
{
    public bool Ok { get; set; }
    public double MinMs { get; set; }
    public double MaxMs { get; set; }
    public double CurrentMs { get; set; }
}

public sealed class PowerTelemetryStatus
{
    public bool HasBattery { get; set; }
    public bool OnAcPower { get; set; }
    public int BatteryPercent { get; set; }
    public bool BatterySaverActive { get; set; }
    public long BatteryLifeSeconds { get; set; }
}

public sealed class ProcessBoostResult
{
    public int MatchedCount { get; set; }
    public int BoostedCount { get; set; }
    public List<string> MatchedExes { get; set; } = [];
}

public sealed class BootDegradationItem
{
    public required string Name { get; init; }
    public required string ComponentType { get; init; }
    public int TotalMs { get; init; }
    public int DegradationMs { get; init; }
    public required string Advice { get; init; }
}

public sealed class BootForensicsReport
{
    public bool Available { get; set; }
    public string BootTimeLocal { get; set; } = "Unavailable";
    public double TotalBootSeconds { get; set; }
    public double KernelBootSeconds { get; set; }
    public double DesktopStartupSeconds { get; set; }
    public string Summary { get; set; } = "";
    public List<BootDegradationItem> Culprits { get; set; } = [];
}

public sealed class AutopilotConfig
{
    public bool EnableAppAutoBoost { get; set; }
    public bool EnableAcBatteryAutopilot { get; set; }
    public bool EnablePrecisionTimer { get; set; }
    public bool HighPriorityBoost { get; set; }
    public List<string> WatchedExes { get; set; } =
    [
        "cs2.exe",
        "valorant.exe",
        "eldenring.exe",
        "cyberpunk2077.exe",
        "obs64.exe",
        "blender.exe"
    ];
}

public sealed class TrimMemoryResult
{
    public uint TrimmedProcesses { get; set; }
    public bool StandbyPurged { get; set; }
    public ulong BeforeAvailableMb { get; set; }
    public ulong AfterAvailableMb { get; set; }
    public ulong FreedMb { get; set; }
}

public sealed class TrustedInstallerResult
{
    public bool Ok { get; set; }
    public uint ExitCode { get; set; }
    public string? Error { get; set; }
}

public sealed class VaultSaveResult
{
    public bool Ok { get; set; }
    public string SnapshotId { get; set; } = "";
    public string Path { get; set; } = "";
    public ulong UncompressedBytes { get; set; }
    public ulong CompressedBytes { get; set; }
    public string Sha256 { get; set; } = "";
    public string? Error { get; set; }
}

public sealed class VaultLoadResult
{
    public bool Ok { get; set; }
    public JsonElement Payload { get; set; }
    public string? Error { get; set; }
}

public sealed class VaultSnapshotInfo
{
    public string SnapshotId { get; set; } = "";
    public ulong CompressedBytes { get; set; }
    public ulong ModifiedEpoch { get; set; }
}

public sealed class TweakDefinition
{
    public required string Id { get; init; }
    public required string Name { get; init; }
    public required string Description { get; init; }
    public required TweakCategory Category { get; init; }
    public required RiskLevel Risk { get; init; }
    public required PresetTier MinimumPreset { get; init; }
    public bool RequiresReboot { get; init; }
    public bool IsReversible { get; init; } = true;
    public required string TargetOptimizedState { get; init; }
    public Func<HardwareProfile, string?>? GuardrailCheck { get; init; }
    public required Func<string> InspectCurrentState { get; init; }
    public required Func<bool, string> Apply { get; init; }
    public required Func<string?, string> Revert { get; init; }
}

public sealed class TweakDiffItem
{
    public required string Id { get; init; }
    public required string Name { get; init; }
    public required TweakCategory Category { get; init; }
    public required RiskLevel Risk { get; init; }
    public required string CurrentValue { get; init; }
    public required string ProposedValue { get; init; }
    public bool IsAlreadyInTargetState { get; init; }
    public bool RequiresReboot { get; init; }
    public bool IsReversible { get; init; }
    public string? GuardrailWarning { get; init; }
}

public sealed class StartupEntry
{
    public required string Name { get; init; }
    public required string Command { get; init; }
    public required string Hive { get; init; }
    public required string SubKey { get; init; }
    public bool IsEnabled { get; set; }
}

public sealed class SnapshotRecord
{
    public required string SnapshotId { get; init; }
    public required string CreatedUtc { get; init; }
    public required string PresetName { get; init; }
    public required SystemMetrics BeforeMetrics { get; init; }
    public SystemMetrics? AfterMetrics { get; set; }
    public List<AppliedTweakRecord> Tweaks { get; set; } = [];
}

public sealed class AppliedTweakRecord
{
    public required string Id { get; init; }
    public required string Name { get; init; }
    public required string PreviousValue { get; init; }
    public required string AppliedValue { get; init; }
    public bool IsReversible { get; init; }
}

public sealed class DriftReportItem
{
    public required string Id { get; init; }
    public required string Name { get; init; }
    public required string ExpectedValue { get; init; }
    public required string CurrentValue { get; init; }
}

public sealed class FluidOptProfile
{
    public string ProfileName { get; set; } = "Custom FluidOpt Profile";
    public string CreatedUtc { get; set; } = DateTime.UtcNow.ToString("O");
    public string? Preset { get; set; }
    public bool IncludeExpertPermanent { get; set; }
    public List<string> TweakIds { get; set; } = [];
}
