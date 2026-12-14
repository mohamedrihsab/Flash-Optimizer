using System.Runtime.InteropServices;
using System.Text.Json;

namespace FluidOpt.Core;

public static partial class NativeCore
{
    private const string DllName = "fluidopt_core.dll";

    private static readonly JsonSerializerOptions JsonOpts = new()
    {
        PropertyNameCaseInsensitive = true
    };

    [LibraryImport(DllName, EntryPoint = "fluidopt_core_version")]
    private static partial nint NativeVersion();

    [LibraryImport(DllName, EntryPoint = "fluidopt_free_string")]
    private static partial void NativeFreeString(nint ptr);

    [StructLayout(LayoutKind.Sequential)]
    private struct NativeMetricsSnapshot
    {
        public double CpuUsagePercent;
        public uint MemoryLoadPercent;
        public ulong TotalRamMb;
        public ulong UsedRamMb;
        public ulong AvailableRamMb;
        public ulong CommitTotalMb;
        public ulong CommitLimitMb;
        public uint ProcessCount;
        public uint ThreadCount;
        public uint HandleCount;
        public ulong UptimeSeconds;
        public uint LogicalCores;
    }

    [LibraryImport(DllName, EntryPoint = "fluidopt_get_metrics_fast")]
    private static partial int NativeGetMetricsFast(out NativeMetricsSnapshot snapshot);

    [LibraryImport(DllName, EntryPoint = "fluidopt_get_metrics_json")]
    private static partial nint NativeGetMetricsJson();

    [LibraryImport(DllName, EntryPoint = "fluidopt_get_hardware_json")]
    private static partial nint NativeGetHardwareJson();

    [LibraryImport(DllName, EntryPoint = "fluidopt_scan_cleanup_json")]
    private static partial nint NativeScanCleanupJson();

    [LibraryImport(DllName, EntryPoint = "fluidopt_clean_targets_json", StringMarshalling = StringMarshalling.Utf8)]
    private static partial nint NativeCleanTargetsJson(string targetIdsCsv);

    [LibraryImport(DllName, EntryPoint = "fluidopt_scan_bottlenecks_json")]
    private static partial nint NativeScanBottlenecksJson();

    [LibraryImport(DllName, EntryPoint = "fluidopt_trim_memory_json")]
    private static partial nint NativeTrimMemoryJson(int purgeStandby);

    [LibraryImport(DllName, EntryPoint = "fluidopt_enable_privileges_json")]
    private static partial nint NativeEnablePrivilegesJson();

    [LibraryImport(DllName, EntryPoint = "fluidopt_run_trusted_installer_json", StringMarshalling = StringMarshalling.Utf8)]
    private static partial nint NativeRunTrustedInstallerJson(string commandLine, uint timeoutMs);

    [LibraryImport(DllName, EntryPoint = "fluidopt_vault_save_json", StringMarshalling = StringMarshalling.Utf8)]
    private static partial nint NativeVaultSaveJson(string vaultDir, string snapshotId, string payloadUtf8);

    [LibraryImport(DllName, EntryPoint = "fluidopt_vault_load_json", StringMarshalling = StringMarshalling.Utf8)]
    private static partial nint NativeVaultLoadJson(string vaultDir, string snapshotId);

    [LibraryImport(DllName, EntryPoint = "fluidopt_vault_list_json", StringMarshalling = StringMarshalling.Utf8)]
    private static partial nint NativeVaultListJson(string vaultDir);

    [LibraryImport(DllName, EntryPoint = "fluidopt_get_timer_resolution_json")]
    private static partial nint NativeGetTimerResolutionJson();

    [LibraryImport(DllName, EntryPoint = "fluidopt_set_timer_resolution_json")]
    private static partial nint NativeSetTimerResolutionJson(uint desired100ns, int enable);

    [LibraryImport(DllName, EntryPoint = "fluidopt_get_power_telemetry_json")]
    private static partial nint NativeGetPowerTelemetryJson();

    [LibraryImport(DllName, EntryPoint = "fluidopt_boost_watched_processes_json", StringMarshalling = StringMarshalling.Utf8)]
    private static partial nint NativeBoostWatchedProcessesJson(string exeNamesCsv, int highPriority);

    [LibraryImport(DllName, EntryPoint = "fluidopt_trim_self_mb")]
    private static partial double NativeTrimSelfMb();

    private static string ConsumeNativeString(nint ptr)
    {
        if (ptr == nint.Zero)
            return string.Empty;
        try
        {
            return Marshal.PtrToStringUTF8(ptr) ?? string.Empty;
        }
        finally
        {
            NativeFreeString(ptr);
        }
    }

    public static bool IsNativeAvailable()
    {
        try
        {
            return !string.IsNullOrEmpty(GetCoreVersion());
        }
        catch
        {
            return false;
        }
    }

    public static string GetCoreVersion() => ConsumeNativeString(NativeVersion());

    public static SystemMetrics GetMetrics()
    {
        if (NativeGetMetricsFast(out var raw) != 0)
        {
            return new SystemMetrics
            {
                CpuUsagePercent = raw.CpuUsagePercent,
                MemoryLoadPercent = raw.MemoryLoadPercent,
                TotalRamMb = raw.TotalRamMb,
                UsedRamMb = raw.UsedRamMb,
                AvailableRamMb = raw.AvailableRamMb,
                CommitTotalMb = raw.CommitTotalMb,
                CommitLimitMb = raw.CommitLimitMb,
                ProcessCount = raw.ProcessCount,
                ThreadCount = raw.ThreadCount,
                HandleCount = raw.HandleCount,
                UptimeSeconds = raw.UptimeSeconds,
                LogicalCores = raw.LogicalCores
            };
        }
        var json = ConsumeNativeString(NativeGetMetricsJson());
        return JsonSerializer.Deserialize<SystemMetrics>(json, JsonOpts) ?? new SystemMetrics();
    }

    public static HardwareProfile GetHardwareProfile()
    {
        var json = ConsumeNativeString(NativeGetHardwareJson());
        return JsonSerializer.Deserialize<HardwareProfile>(json, JsonOpts) ?? new HardwareProfile();
    }

    public static List<CleanupTarget> ScanCleanupTargets()
    {
        var json = ConsumeNativeString(NativeScanCleanupJson());
        return JsonSerializer.Deserialize<List<CleanupTarget>>(json, JsonOpts) ?? [];
    }

    public static CleanResult CleanTargets(IEnumerable<string> targetIds)
    {
        var csv = string.Join(",", targetIds);
        var json = ConsumeNativeString(NativeCleanTargetsJson(csv));
        return JsonSerializer.Deserialize<CleanResult>(json, JsonOpts) ?? new CleanResult();
    }

    public static List<BottleneckProcess> ScanBottlenecks()
    {
        var json = ConsumeNativeString(NativeScanBottlenecksJson());
        return JsonSerializer.Deserialize<List<BottleneckProcess>>(json, JsonOpts) ?? [];
    }

    public static TrimMemoryResult TrimMemory(bool purgeStandby = true)
    {
        var json = ConsumeNativeString(NativeTrimMemoryJson(purgeStandby ? 1 : 0));
        return JsonSerializer.Deserialize<TrimMemoryResult>(json, JsonOpts) ?? new TrimMemoryResult();
    }

    public static string EnablePrivilegesRaw() => ConsumeNativeString(NativeEnablePrivilegesJson());

    public static TrustedInstallerResult RunAsTrustedInstaller(string commandLine, uint timeoutMs = 30000)
    {
        var json = ConsumeNativeString(NativeRunTrustedInstallerJson(commandLine, timeoutMs));
        return JsonSerializer.Deserialize<TrustedInstallerResult>(json, JsonOpts) ?? new TrustedInstallerResult();
    }

    public static VaultSaveResult SaveVaultSnapshot(string vaultDir, string snapshotId, string payloadJson)
    {
        var json = ConsumeNativeString(NativeVaultSaveJson(vaultDir, snapshotId, payloadJson));
        return JsonSerializer.Deserialize<VaultSaveResult>(json, JsonOpts) ?? new VaultSaveResult();
    }

    public static VaultLoadResult LoadVaultSnapshot(string vaultDir, string snapshotId)
    {
        var json = ConsumeNativeString(NativeVaultLoadJson(vaultDir, snapshotId));
        return JsonSerializer.Deserialize<VaultLoadResult>(json, JsonOpts) ?? new VaultLoadResult();
    }

    public static List<VaultSnapshotInfo> ListVaultSnapshots(string vaultDir)
    {
        var json = ConsumeNativeString(NativeVaultListJson(vaultDir));
        return JsonSerializer.Deserialize<List<VaultSnapshotInfo>>(json, JsonOpts) ?? [];
    }

    public static TimerResolutionStatus GetTimerResolution()
    {
        var json = ConsumeNativeString(NativeGetTimerResolutionJson());
        return JsonSerializer.Deserialize<TimerResolutionStatus>(json, JsonOpts) ?? new TimerResolutionStatus();
    }

    public static TimerResolutionStatus SetTimerResolution(uint desired100ns, bool enable)
    {
        var json = ConsumeNativeString(NativeSetTimerResolutionJson(desired100ns, enable ? 1 : 0));
        return JsonSerializer.Deserialize<TimerResolutionStatus>(json, JsonOpts) ?? new TimerResolutionStatus();
    }

    public static PowerTelemetryStatus GetPowerTelemetry()
    {
        var json = ConsumeNativeString(NativeGetPowerTelemetryJson());
        return JsonSerializer.Deserialize<PowerTelemetryStatus>(json, JsonOpts) ?? new PowerTelemetryStatus();
    }

    public static ProcessBoostResult BoostWatchedProcesses(IEnumerable<string> exeNames, bool highPriority)
    {
        var csv = string.Join(",", exeNames);
        var json = ConsumeNativeString(NativeBoostWatchedProcessesJson(csv, highPriority ? 1 : 0));
        return JsonSerializer.Deserialize<ProcessBoostResult>(json, JsonOpts) ?? new ProcessBoostResult();
    }

    public static double TrimSelfMemory()
    {
        System.Runtime.GCSettings.LargeObjectHeapCompactionMode =
            System.Runtime.GCLargeObjectHeapCompactionMode.CompactOnce;
        GC.Collect(2, GCCollectionMode.Aggressive, blocking: true, compacting: true);
        GC.WaitForPendingFinalizers();
        GC.Collect(2, GCCollectionMode.Aggressive, blocking: true, compacting: true);
        return NativeTrimSelfMb();
    }
}
