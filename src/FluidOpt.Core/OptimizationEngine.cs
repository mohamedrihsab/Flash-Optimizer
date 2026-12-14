using System.Text.Json;

namespace FluidOpt.Core;

public sealed class ApplyExecutionSummary
{
    public required string SnapshotId { get; init; }
    public bool RestorePointCreated { get; init; }
    public bool VaultSaved { get; init; }
    public string VaultSha256 { get; init; } = "";
    public required SystemMetrics BeforeMetrics { get; init; }
    public required SystemMetrics AfterMetrics { get; init; }
    public List<string> LogLines { get; init; } = [];
    public int AppliedCount { get; init; }
    public int FailedCount { get; init; }
    public bool RequiresReboot { get; init; }
}

public sealed class OptimizationEngine
{
    private static readonly JsonSerializerOptions JsonPretty = new() { WriteIndented = true };
    private static readonly JsonSerializerOptions JsonRead = new() { PropertyNameCaseInsensitive = true };

    public string BaseDataDir { get; }
    public string VaultDir { get; }
    public string BaselinePath { get; }
    public string LogDir { get; }

    public OptimizationEngine(string? customBaseDir = null)
    {
        BaseDataDir = customBaseDir ?? Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.CommonApplicationData),
            "FlashOptimizer");
        VaultDir = Path.Combine(BaseDataDir, "vault");
        BaselinePath = Path.Combine(BaseDataDir, "drift_baseline.json");
        LogDir = Path.Combine(BaseDataDir, "logs");
    }

    public List<TweakDiffItem> BuildDiffPlan(
        IEnumerable<string> tweakIds,
        HardwareProfile hardware,
        bool allowExpertPermanent)
    {
        var idSet = tweakIds.ToHashSet(StringComparer.OrdinalIgnoreCase);
        var plan = new List<TweakDiffItem>();

        foreach (var tweak in TweakCatalog.All)
        {
            if (!idSet.Contains(tweak.Id))
                continue;
            if (tweak.Risk == RiskLevel.ExpertPermanent && !allowExpertPermanent)
                continue;

            string current;
            try
            {
                current = tweak.InspectCurrentState();
            }
            catch (Exception ex)
            {
                current = $"Inspect error: {ex.Message}";
            }

            var already = string.Equals(current, tweak.TargetOptimizedState, StringComparison.OrdinalIgnoreCase);
            var warning = tweak.GuardrailCheck?.Invoke(hardware);

            plan.Add(new TweakDiffItem
            {
                Id = tweak.Id,
                Name = tweak.Name,
                Category = tweak.Category,
                Risk = tweak.Risk,
                CurrentValue = current,
                ProposedValue = tweak.TargetOptimizedState,
                IsAlreadyInTargetState = already,
                RequiresReboot = tweak.RequiresReboot,
                IsReversible = tweak.IsReversible,
                GuardrailWarning = warning
            });
        }

        return plan;
    }

    public ApplyExecutionSummary ExecutePlan(
        IReadOnlyList<TweakDiffItem> approvedItems,
        string presetName,
        bool allowExpertPermanent,
        bool createRestorePoint,
        Action<string>? onProgress = null)
    {
        Directory.CreateDirectory(BaseDataDir);
        Directory.CreateDirectory(VaultDir);
        Directory.CreateDirectory(LogDir);

        var logs = new List<string>();
        void Log(string msg)
        {
            var line = $"[{DateTime.Now:HH:mm:ss}] {msg}";
            logs.Add(line);
            onProgress?.Invoke(line);
        }

        var before = SafeGetMetrics();
        var restoreOk = false;
        if (createRestorePoint)
        {
            Log("Creating Windows System Restore Point...");
            restoreOk = SystemHelpers.CreateSystemRestorePoint($"Flash Optimizer ({presetName})");
            Log(restoreOk
                ? "System Restore Point created."
                : "System Restore Point skipped/unavailable (frequency limit or System Protection off).");
        }

        var snapshotId = $"snap_{DateTime.UtcNow:yyyyMMdd_HHmmss}";
        var record = new SnapshotRecord
        {
            SnapshotId = snapshotId,
            CreatedUtc = DateTime.UtcNow.ToString("O"),
            PresetName = presetName,
            BeforeMetrics = before
        };

        var byId = TweakCatalog.All.ToDictionary(t => t.Id, StringComparer.OrdinalIgnoreCase);
        var applied = 0;
        var failed = 0;
        var rebootNeeded = false;

        foreach (var item in approvedItems)
        {
            if (!byId.TryGetValue(item.Id, out var tweak))
                continue;
            if (tweak.Risk == RiskLevel.ExpertPermanent && !allowExpertPermanent)
            {
                Log($"SKIP {tweak.Id}: Expert Permanent mode locked.");
                continue;
            }

            try
            {
                Log($"Applying: {tweak.Name}...");
                var resultMsg = tweak.Apply(allowExpertPermanent);
                var postState = tweak.InspectCurrentState();

                var verified = string.Equals(postState, tweak.TargetOptimizedState, StringComparison.OrdinalIgnoreCase)
                    || postState is "Not Installed" or "Absent"
                    || (!tweak.IsReversible && tweak.TargetOptimizedState != "Removed");

                if (!verified)
                {
                    failed++;
                    Log($"FAIL [{tweak.Id}]: Verification failed — expected '{tweak.TargetOptimizedState}', got '{postState}'. ({resultMsg})");
                    continue;
                }

                record.Tweaks.Add(new AppliedTweakRecord
                {
                    Id = tweak.Id,
                    Name = tweak.Name,
                    PreviousValue = item.CurrentValue,
                    AppliedValue = tweak.TargetOptimizedState,
                    IsReversible = tweak.IsReversible
                });
                applied++;
                if (tweak.RequiresReboot)
                    rebootNeeded = true;
                Log($"OK [{tweak.Id}]: {resultMsg} (verified={postState})");
            }
            catch (Exception ex)
            {
                failed++;
                Log($"FAIL [{tweak.Id}]: {ex.Message}");
            }
        }

        var after = SafeGetMetrics();
        record.AfterMetrics = after;

        var vaultSaved = false;
        var vaultSha = "";
        try
        {
            var payloadJson = JsonSerializer.Serialize(record, JsonPretty);
            var saveRes = NativeCore.SaveVaultSnapshot(VaultDir, snapshotId, payloadJson);
            vaultSaved = saveRes.Ok;
            vaultSha = saveRes.Sha256;
            Log(saveRes.Ok
                ? $"Saved SHA-256 verified vault snapshot '{snapshotId}' ({saveRes.CompressedBytes} bytes)."
                : $"Vault save warning: {saveRes.Error}");
        }
        catch (Exception ex)
        {
            Log($"Vault save skipped: {ex.Message}");
        }

        MergeDriftBaseline(record.Tweaks);
        WriteLogFile(snapshotId, logs);

        return new ApplyExecutionSummary
        {
            SnapshotId = snapshotId,
            RestorePointCreated = restoreOk,
            VaultSaved = vaultSaved,
            VaultSha256 = vaultSha,
            BeforeMetrics = before,
            AfterMetrics = after,
            LogLines = logs,
            AppliedCount = applied,
            FailedCount = failed,
            RequiresReboot = rebootNeeded
        };
    }

    public List<string> RevertSnapshot(string snapshotId)
    {
        var logs = new List<string>();
        var loadRes = NativeCore.LoadVaultSnapshot(VaultDir, snapshotId);
        if (!loadRes.Ok)
        {
            logs.Add($"Failed to load/verify vault snapshot '{snapshotId}': {loadRes.Error}");
            return logs;
        }

        var snapshot = JsonSerializer.Deserialize<SnapshotRecord>(loadRes.Payload.GetRawText(), JsonRead);
        if (snapshot == null)
        {
            logs.Add("Snapshot payload could not be deserialized.");
            return logs;
        }

        var byId = TweakCatalog.All.ToDictionary(t => t.Id, StringComparer.OrdinalIgnoreCase);
        foreach (var item in snapshot.Tweaks.AsEnumerable().Reverse())
        {
            if (!byId.TryGetValue(item.Id, out var tweak))
                continue;
            if (!tweak.IsReversible)
            {
                logs.Add($"INFO [{item.Id}]: {tweak.Revert(item.PreviousValue)}");
                continue;
            }
            try
            {
                var msg = tweak.Revert(item.PreviousValue);
                logs.Add($"REVERTED [{item.Id}]: {msg}");
            }
            catch (Exception ex)
            {
                logs.Add($"FAIL REVERT [{item.Id}]: {ex.Message}");
            }
        }

        RemoveFromDriftBaseline(snapshot.Tweaks.Select(t => t.Id));
        return logs;
    }

    public List<DriftReportItem> CheckDrift()
    {
        var baseline = LoadDriftBaseline();
        if (baseline.Count == 0)
            return [];

        var byId = TweakCatalog.All.ToDictionary(t => t.Id, StringComparer.OrdinalIgnoreCase);
        var drifted = new List<DriftReportItem>();

        foreach (var kv in baseline)
        {
            if (!byId.TryGetValue(kv.Key, out var tweak))
                continue;
            if (!tweak.IsReversible)
                continue;

            var current = tweak.InspectCurrentState();
            if (!string.Equals(current, kv.Value, StringComparison.OrdinalIgnoreCase))
            {
                drifted.Add(new DriftReportItem
                {
                    Id = tweak.Id,
                    Name = tweak.Name,
                    ExpectedValue = kv.Value,
                    CurrentValue = current
                });
            }
        }
        return drifted;
    }

    public List<string> ReapplyDriftedTweaks(IEnumerable<DriftReportItem> driftedItems)
    {
        var logs = new List<string>();
        var byId = TweakCatalog.All.ToDictionary(t => t.Id, StringComparer.OrdinalIgnoreCase);
        foreach (var d in driftedItems)
        {
            if (!byId.TryGetValue(d.Id, out var tweak))
                continue;
            if (tweak.Risk == RiskLevel.ExpertPermanent)
                continue;
            try
            {
                var msg = tweak.Apply(false);
                logs.Add($"RE-APPLIED [{tweak.Id}]: {msg}");
            }
            catch (Exception ex)
            {
                logs.Add($"FAIL [{tweak.Id}]: {ex.Message}");
            }
        }
        return logs;
    }

    public string ExportProfileJson(string profileName, PresetTier? preset, bool includeExpert, IEnumerable<string> tweakIds)
    {
        var profile = new FluidOptProfile
        {
            ProfileName = profileName,
            CreatedUtc = DateTime.UtcNow.ToString("O"),
            Preset = preset?.ToString(),
            IncludeExpertPermanent = includeExpert,
            TweakIds = tweakIds.Distinct(StringComparer.OrdinalIgnoreCase).ToList()
        };
        return JsonSerializer.Serialize(profile, JsonPretty);
    }

    public FluidOptProfile? ImportProfileJson(string json)
    {
        return JsonSerializer.Deserialize<FluidOptProfile>(json, JsonRead);
    }

    public static bool ConfigureDriftGuardTask(bool enable, string exePath)
    {
        const string taskName = @"FlashOptimizer\DriftGuardCheck";
        if (!enable)
        {
            var (code, _, _) = SystemHelpers.RunProcess("schtasks.exe", $"/Delete /TN \"{taskName}\" /F", 10000);
            return code == 0;
        }

        var args = $"/Create /TN \"{taskName}\" /TR \"\\\"{exePath}\\\" --drift-notify\" /SC WEEKLY /D SUN /ST 10:00 /RL HIGHEST /F";
        var (exit, _, _) = SystemHelpers.RunProcess("schtasks.exe", args, 10000);
        return exit == 0;
    }

    public static bool IsDriftGuardTaskEnabled()
    {
        var (code, _, _) = SystemHelpers.RunProcess("schtasks.exe", @"/Query /TN ""FlashOptimizer\DriftGuardCheck""", 5000);
        return code == 0;
    }

    public Dictionary<string, string> LoadDriftBaseline()
    {
        try
        {
            if (!File.Exists(BaselinePath))
                return new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            var json = File.ReadAllText(BaselinePath);
            return JsonSerializer.Deserialize<Dictionary<string, string>>(json, JsonRead)
                ?? new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        }
        catch
        {
            return new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        }
    }

    public void MergeDriftBaseline(IEnumerable<AppliedTweakRecord> applied)
    {
        Directory.CreateDirectory(BaseDataDir);
        var map = LoadDriftBaseline();
        foreach (var item in applied)
        {
            map[item.Id] = item.AppliedValue;
        }
        File.WriteAllText(BaselinePath, JsonSerializer.Serialize(map, JsonPretty));
    }

    private void RemoveFromDriftBaseline(IEnumerable<string> ids)
    {
        var map = LoadDriftBaseline();
        foreach (var id in ids)
        {
            map.Remove(id);
        }
        Directory.CreateDirectory(BaseDataDir);
        File.WriteAllText(BaselinePath, JsonSerializer.Serialize(map, JsonPretty));
    }

    private void WriteLogFile(string snapshotId, List<string> lines)
    {
        try
        {
            Directory.CreateDirectory(LogDir);
            File.WriteAllLines(Path.Combine(LogDir, $"{snapshotId}.log"), lines);
        }
        catch
        {
        }
    }

    private static SystemMetrics SafeGetMetrics()
    {
        try
        {
            return NativeCore.GetMetrics();
        }
        catch
        {
            return new SystemMetrics();
        }
    }
}
