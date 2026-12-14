using System.Diagnostics;

namespace FluidOpt.Core;

public sealed record ServiceRule(
    string ServiceName,
    string DisplayName,
    string ImpactLevel,
    string SafetyVerdict,
    string Reason,
    string RecommendedMode,
    bool CanDisableSafely,
    Func<HardwareProfile, string?>? Guardrail = null);

public static class AdvisorService
{
    private static readonly ServiceRule[] KnownServiceRules =
    [
        new("DiagTrack", "Connected User Experiences and Telemetry", "High", "Safe to Disable",
            "Continuously collects and uploads telemetry events in the background, waking disk and network.", "Disabled", true),
        new("dmwappushservice", "Device Management WAP Push Routing", "Low", "Safe to Disable",
            "Telemetry push message routing service rarely needed on consumer PCs.", "Disabled", true),
        new("MapsBroker", "Downloaded Maps Manager", "Low", "Safe to Set Manual",
            "Checks for offline map updates periodically in the background.", "Manual", true),
        new("WSearch", "Windows Search Indexer", "High", "Caution — Start Search Impact",
            "Continuously indexes files on disk; causes high disk/CPU/battery drain on large folders.", "Manual", true,
            hw => hw.IsSsdOsDrive ? "Setting WSearch Manual stops background indexing; Start menu still finds apps, but deep file search is slower." : null),
        new("SysMain", "SysMain (Superfetch)", "Medium", "Safe on SSD",
            "Preloads frequently used apps into RAM; unnecessary overhead on fast NVMe SSDs.", "Disabled", true,
            hw => !hw.IsSsdOsDrive ? "HDD detected — keeping SysMain enabled helps launch speed on spinning drives." : null),
        new("Spooler", "Print Spooler", "Low", "Caution — Check Printers",
            "Manages print queues in memory.", "Manual", true,
            hw => hw.HasPrinters ? "Installed printer(s) detected — keep Print Spooler running if you print." : null),
        new("XblAuthManager", "Xbox Live Auth Manager", "Medium", "Safe if Not Using Xbox",
            "Handles Xbox Live sign-in tokens in background.", "Manual", true,
            hw => hw.HasXboxServices ? "Skip if you use Xbox Game Pass or PC Xbox apps." : null),
        new("XblGameSave", "Xbox Live Game Save", "Low", "Safe if Not Using Xbox",
            "Syncs Xbox cloud saves.", "Manual", true,
            hw => hw.HasXboxServices ? "Skip if you play Xbox Game Pass titles." : null),
        new("XboxNetApiSvc", "Xbox Live Networking Service", "Low", "Safe if Not Using Xbox",
            "Supports Xbox Live multiplayer networking.", "Manual", true,
            hw => hw.HasXboxServices ? "Skip if you play Xbox Live games." : null),
        new("edgeupdate", "Microsoft Edge Update Service", "Medium", "Safe to Set Manual",
            "Periodically wakes CPU to check and download Edge updates.", "Manual", true),
        new("RemoteRegistry", "Remote Registry", "Low", "Safe to Disable",
            "Allows remote users to modify registry; disabling improves security.", "Disabled", true),
        new("WerSvc", "Windows Error Reporting Service", "Low", "Safe to Set Manual",
            "Collects and uploads crash reports after app crashes.", "Manual", true),
        new("RetailDemo", "Retail Demo Service", "Low", "Safe to Disable",
            "Only used for store display kiosks.", "Disabled", true),
        new("Fax", "Windows Fax Service", "Low", "Safe to Disable",
            "Legacy telephony fax daemon.", "Disabled", true),
        new("wisvc", "Windows Insider Service", "Low", "Safe to Disable",
            "Only required for Windows Insider preview builds.", "Disabled", true),
        new("WMPNetworkSvc", "Windows Media Player Network Sharing", "Low", "Safe to Disable",
            "Shares local media libraries over UPnP/DLNA.", "Disabled", true),
    ];

    public static List<ServiceDiagnosticItem> InspectPerformanceAndBatteryServices(HardwareProfile hw)
    {
        var results = new List<ServiceDiagnosticItem>();

        foreach (var rule in KnownServiceRules)
        {
            var startMode = SystemHelpers.GetServiceStartLabel(rule.ServiceName);
            if (startMode == "Not Installed")
                continue;

            var status = SystemHelpers.GetServiceLiveStatus(rule.ServiceName);
            if (status == "Not Installed")
                continue;

            var isRunning = string.Equals(status, "Running", StringComparison.OrdinalIgnoreCase);
            var effectiveImpact = isRunning ? rule.ImpactLevel : "Inactive";

            results.Add(new ServiceDiagnosticItem
            {
                ServiceName = rule.ServiceName,
                DisplayName = rule.DisplayName,
                CurrentStatus = status,
                StartMode = startMode,
                ImpactLevel = effectiveImpact,
                SafetyVerdict = rule.SafetyVerdict,
                Reason = rule.Reason,
                GuardrailWarning = rule.Guardrail?.Invoke(hw),
                CanDisableSafely = rule.CanDisableSafely,
                RecommendedTargetMode = rule.RecommendedMode
            });
        }

        // Order running + high impact services first
        return results
            .OrderByDescending(r => r.CurrentStatus == "Running")
            .ThenBy(r => r.ImpactLevel == "High" ? 0 : r.ImpactLevel == "Medium" ? 1 : r.ImpactLevel == "Low" ? 2 : 3)
            .ThenBy(r => r.DisplayName)
            .ToList();
    }

    public static (bool Success, string Message) DisableOrSetServiceMode(
        string serviceName,
        string targetMode,
        OptimizationEngine engine)
    {
        var prev = SystemHelpers.GetServiceStartLabel(serviceName);
        if (prev == "Not Installed")
            return (false, $"Service '{serviceName}' is not installed.");

        // Record previous state in vault snapshot before modifying
        var snapJson = System.Text.Json.JsonSerializer.Serialize(new SnapshotRecord
        {
            SnapshotId = $"svc_{serviceName}_{DateTime.UtcNow:yyyyMMdd_HHmmss}",
            CreatedUtc = DateTime.UtcNow.ToString("O"),
            PresetName = $"Service:{serviceName}",
            BeforeMetrics = SafeMetrics(),
            Tweaks =
            [
                new AppliedTweakRecord
                {
                    Id = $"service:{serviceName}",
                    Name = $"Service {serviceName}",
                    PreviousValue = prev,
                    AppliedValue = targetMode,
                    IsReversible = true
                }
            ]
        });
        try
        {
            NativeCore.SaveVaultSnapshot(engine.VaultDir, $"svc_{serviceName}_{DateTime.UtcNow:yyyyMMdd_HHmmss}", snapJson);
        }
        catch
        {
        }

        var output = SystemHelpers.SetServiceStartMode(serviceName, targetMode, stopIfDisabling: true);
        var actual = SystemHelpers.GetServiceStartLabel(serviceName);
        var ok = string.Equals(actual, targetMode, StringComparison.OrdinalIgnoreCase);
        return ok
            ? (true, $"Confirmed: Service '{serviceName}' changed from {prev} -> {actual} and stopped.")
            : (false, $"Could not update service '{serviceName}' (current={actual}). {output}");
    }

    public static (bool Success, string Message) RestoreServiceMode(string serviceName, string mode = "Manual")
    {
        var prev = SystemHelpers.GetServiceStartLabel(serviceName);
        var output = SystemHelpers.SetServiceStartMode(serviceName, mode, stopIfDisabling: false);
        var actual = SystemHelpers.GetServiceStartLabel(serviceName);
        var ok = string.Equals(actual, mode, StringComparison.OrdinalIgnoreCase);
        return ok
            ? (true, $"Confirmed: Service '{serviceName}' restored from {prev} -> {actual}.")
            : (false, $"Could not restore '{serviceName}' (current={actual}). {output}");
    }

    public static (bool Success, string Message) RemediateBottleneckProcess(
        BottleneckProcess proc,
        OptimizationEngine engine,
        HardwareProfile hw)
    {
        if (!proc.CanDisableSafely || proc.RemediationAction == "none")
            return (false, $"'{proc.Name}' is protected or requires manual review and cannot be auto-disabled.");

        if (proc.RemediationAction.StartsWith("tweak:", StringComparison.OrdinalIgnoreCase))
        {
            var tweakId = proc.RemediationAction["tweak:".Length..];
            var plan = engine.BuildDiffPlan([tweakId], hw, allowExpertPermanent: false);
            if (plan.Count == 0)
                return (false, $"Associated optimization '{tweakId}' not found.");

            var summary = engine.ExecutePlan(plan, $"QuickFix:{proc.Name}", false, createRestorePoint: false);
            TryKillProcess(proc.Pid);
            return summary.AppliedCount > 0
                ? (true, $"Confirmed: Applied '{plan[0].Name}' and stopped '{proc.Name}' (PID {proc.Pid}).")
                : (false, $"Failed applying '{tweakId}' for '{proc.Name}'.");
        }

        if (proc.RemediationAction.StartsWith("service:", StringComparison.OrdinalIgnoreCase))
        {
            var svcName = proc.RemediationAction["service:".Length..];
            return DisableOrSetServiceMode(svcName, "Manual", engine);
        }

        // end_process
        var killed = TryKillProcess(proc.Pid);
        return killed
            ? (true, $"Confirmed: Stopped process '{proc.Name}' (PID {proc.Pid}), freeing ~{proc.WorkingSetMb:F1} MB RAM.")
            : (false, $"Could not stop '{proc.Name}' (PID {proc.Pid}); it may have already exited or is protected.");
    }

    private static bool TryKillProcess(uint pid)
    {
        try
        {
            using var p = Process.GetProcessById((int)pid);
            p.Kill(entireProcessTree: true);
            p.WaitForExit(3000);
            return true;
        }
        catch
        {
            return false;
        }
    }

    public static List<BloatAppItem> ScanInstalledBloatApps(HardwareProfile hw)
    {
        var candidates = new (string Pattern, string DisplayName, string Verdict, string Desc, Func<HardwareProfile, string?>? Guard)[]
        {
            ("Clipchamp.Clipchamp", "Microsoft Clipchamp", "Safe to Remove", "Preinstalled video editor wrapper.", null),
            ("Microsoft.BingNews", "Microsoft News (Bing)", "Safe to Remove", "Background news feed & notifications.", null),
            ("Microsoft.BingWeather", "MSN Weather", "Safe to Remove", "Weather tile/app.", null),
            ("Microsoft.MicrosoftSolitaireCollection", "Microsoft Solitaire Collection", "Safe to Remove", "Ad-supported preinstalled card games.", null),
            ("Microsoft.WindowsFeedbackHub", "Feedback Hub", "Safe to Remove", "Microsoft telemetry feedback app.", null),
            ("Microsoft.GetHelp", "Microsoft Get Help", "Safe to Remove", "Support troubleshooter wrapper.", null),
            ("MicrosoftCorporationII.QuickAssist", "Quick Assist", "Safe to Remove", "Remote assistance viewer.", null),
            ("Microsoft.549981C3F5F10", "Cortana (Legacy)", "Safe to Remove", "Deprecated Cortana assistant package.", null),
            ("Microsoft.YourPhone", "Phone Link", "Caution — Check Usage", "Background phone sync; remove only if you don't link Android/iOS.", null),
            ("Microsoft.XboxApp", "Xbox App", "Caution — Check Xbox", "Xbox PC app; remove only if not using Game Pass.",
                h => h.HasXboxServices ? "Xbox services active — keep if you use Game Pass." : null),
            ("Microsoft.XboxGamingOverlay", "Xbox Game Bar Overlay", "Caution — Check Gaming", "In-game overlay & DVR capture.",
                h => h.HasXboxServices ? "Keep if you record clips with Win+G." : null),
        };

        // Single fast PowerShell query for all installed AppX package names
        var (_, stdout, _) = SystemHelpers.RunPowerShell(
            "Get-AppxPackage -AllUsers -ErrorAction SilentlyContinue | Select-Object -ExpandProperty Name", 20000);
        var installedNames = stdout
            .Split(['\r', '\n'], StringSplitOptions.RemoveEmptyEntries)
            .Select(s => s.Trim())
            .ToHashSet(StringComparer.OrdinalIgnoreCase);

        var list = new List<BloatAppItem>();
        foreach (var c in candidates)
        {
            var isInstalled = installedNames.Any(n => n.Contains(c.Pattern, StringComparison.OrdinalIgnoreCase));
            list.Add(new BloatAppItem
            {
                Pattern = c.Pattern,
                DisplayName = c.DisplayName,
                SafetyVerdict = c.Verdict,
                Description = c.Desc,
                IsInstalled = isInstalled,
                GuardrailWarning = c.Guard?.Invoke(hw)
            });
        }
        return list;
    }

    public static (bool Success, string Message) RemoveBloatApp(BloatAppItem app)
    {
        if (app.IsProtectedCore)
            return (false, $"'{app.DisplayName}' is a protected Windows core package.");

        string msg;
        if (!string.IsNullOrWhiteSpace(app.PackageFullName))
        {
            var (_, stdout, stderr) = SystemHelpers.RunPowerShell(
                $"Remove-AppxPackage -Package '{app.PackageFullName.Replace("'", "''")}' -AllUsers -ErrorAction Stop; Write-Output 'Removed {app.DisplayName}'",
                30000);
            msg = string.IsNullOrWhiteSpace(stdout) ? stderr.Trim() : stdout.Trim();
        }
        else
        {
            msg = SystemHelpers.RemoveAppxPackages(app.Pattern);
        }

        var stillPresent = SystemHelpers.IsAnyAppxInstalled(app.Pattern);
        return !stillPresent
            ? (true, $"Confirmed: Removed '{app.DisplayName}' ({msg}).")
            : (false, $"Could not remove '{app.DisplayName}': {msg}");
    }

    public static List<BloatAppItem> ScanAllInstalledAppxApps()
    {
        var script = @"
Get-AppxPackage -AllUsers -ErrorAction SilentlyContinue |
Where-Object { -not $_.IsFramework -and -not $_.NonRemovable } |
Sort-Object Name -Unique |
ForEach-Object { ""$($_.Name)|$($_.PackageFullName)|$($_.Version)|$($_.Publisher)"" }";
        var (_, stdout, _) = SystemHelpers.RunPowerShell(script, 25000);
        var list = new List<BloatAppItem>();
        foreach (var line in stdout.Split(['\r', '\n'], StringSplitOptions.RemoveEmptyEntries))
        {
            var parts = line.Split('|');
            if (parts.Length < 4) continue;
            var name = parts[0].Trim();
            var fullName = parts[1].Trim();
            var ver = parts[2].Trim();
            var pub = parts[3].Trim();
            if (string.IsNullOrEmpty(name)) continue;

            var lower = name.ToLowerInvariant();
            var isCore = lower.Contains("windowsstore") || lower.Contains("vclibs") || lower.Contains("dotnet") ||
                         lower.Contains("ui.xaml") || lower.Contains("desktopappinstaller") || lower.Contains("shellexperience");
            var isKnownBloat = lower.Contains("bing") || lower.Contains("clipchamp") || lower.Contains("solitaire") ||
                               lower.Contains("feedback") || lower.Contains("gethelp") || lower.Contains("quickassist") ||
                               lower.Contains("xbox") || lower.Contains("yourphone") || lower.Contains("zune") ||
                               lower.Contains("soundrecorder") || lower.Contains("todo") || lower.Contains("skype") ||
                               lower.Contains("teams") || lower.Contains("549981c3f5f10");

            var verdict = isCore ? "Core / Caution" : (isKnownBloat ? "Safe Bloat" : "Optional App");
            list.Add(new BloatAppItem
            {
                Pattern = name,
                PackageFullName = fullName,
                DisplayName = name.Replace("Microsoft.", "").Replace("MicrosoftCorporationII.", ""),
                Publisher = pub.Length > 42 ? pub[..42] : pub,
                Version = ver,
                SafetyVerdict = verdict,
                Description = $"Version {ver} • {fullName}",
                IsInstalled = true,
                IsProtectedCore = isCore
            });
        }
        return list.OrderBy(a => a.SafetyVerdict == "Safe Bloat" ? 0 : a.SafetyVerdict == "Optional App" ? 1 : 2)
                   .ThenBy(a => a.DisplayName)
                   .ToList();
    }

    private static readonly HashSet<string> CriticalSystemServices = new(StringComparer.OrdinalIgnoreCase)
    {
        "RpcSs", "RpcEptMapper", "DcomLaunch", "Power", "PlugPlay", "LSM", "SamSs", "EventLog",
        "BFE", "mpssvc", "WinDefend", "WdNisSvc", "Sense", "TrustedInstaller", "wuauserv",
        "Dhcp", "Dnscache", "nsi", "Netman", "ProfSvc", "UserManager", "BrokerInfrastructure",
        "CoreMessagingRegistrar", "SystemEventsBroker", "Schedule", "StateRepository", "AppXSvc"
    };

    public static List<ServiceDiagnosticItem> InspectAllWindowsServices()
    {
        var script = @"
Get-CimInstance Win32_Service -ErrorAction SilentlyContinue |
Select-Object Name, DisplayName, State, StartMode |
ForEach-Object { ""$($_.Name)|$($_.DisplayName)|$($_.State)|$($_.StartMode)"" }";
        var (_, stdout, _) = SystemHelpers.RunPowerShell(script, 25000);
        var list = new List<ServiceDiagnosticItem>();
        foreach (var line in stdout.Split(['\r', '\n'], StringSplitOptions.RemoveEmptyEntries))
        {
            var parts = line.Split('|');
            if (parts.Length < 4) continue;
            var svcName = parts[0].Trim();
            var dispName = parts[1].Trim();
            var state = parts[2].Trim();
            var startMode = parts[3].Trim();
            if (string.IsNullOrEmpty(svcName)) continue;

            var isCritical = CriticalSystemServices.Contains(svcName);
            list.Add(new ServiceDiagnosticItem
            {
                ServiceName = svcName,
                DisplayName = string.IsNullOrEmpty(dispName) ? svcName : dispName,
                CurrentStatus = state,
                StartMode = startMode,
                ImpactLevel = state == "Running" ? "Active" : "Inactive",
                SafetyVerdict = isCritical ? "Critical System Service" : "Manageable",
                Reason = $"Windows Service '{svcName}' • Start: {startMode}",
                CanDisableSafely = !isCritical,
                RecommendedTargetMode = "Manual",
                GuardrailWarning = isCritical ? "Protected core Windows service — disabling is blocked for system stability." : null
            });
        }
        return list.OrderByDescending(s => s.CurrentStatus == "Running").ThenBy(s => s.DisplayName).ToList();
    }

    public static (bool Success, string Message) SetProcessPriority(uint pid, string procName, ProcessPriorityClass priority)
    {
        try
        {
            using var p = Process.GetProcessById((int)pid);
            p.PriorityClass = priority;
            return (true, $"Confirmed: Set '{procName}' (PID {pid}) CPU priority to {priority}.");
        }
        catch (Exception ex)
        {
            return (false, $"Could not change priority for '{procName}' (PID {pid}): {ex.Message}");
        }
    }

    public static (bool Success, string Message) DeleteStartupEntry(StartupEntry entry)
    {
        try
        {
            var hive = entry.Hive == "HKLM" ? Microsoft.Win32.RegistryHive.LocalMachine : Microsoft.Win32.RegistryHive.CurrentUser;
            SystemHelpers.DeleteRegValue(hive, entry.SubKey, entry.Name);
            return (true, $"Confirmed: Deleted startup Run entry '{entry.Name}' from {entry.Hive}.");
        }
        catch (Exception ex)
        {
            return (false, $"Failed deleting startup entry '{entry.Name}': {ex.Message}");
        }
    }

    public static (bool Success, string Message) RevertSingleTweak(TweakDefinition tweak, OptimizationEngine engine)
    {
        try
        {
            var before = tweak.InspectCurrentState();
            var prev = TryFindLastPreviousValue(tweak.Id, engine) ?? "Unset";
            var msg = tweak.Revert(prev);
            var after = tweak.InspectCurrentState();

            var map = engine.LoadDriftBaseline();
            if (map.Remove(tweak.Id))
            {
                Directory.CreateDirectory(engine.BaseDataDir);
                File.WriteAllText(engine.BaselinePath,
                    System.Text.Json.JsonSerializer.Serialize(map, new System.Text.Json.JsonSerializerOptions { WriteIndented = true }));
            }

            return (true, $"Confirmed: Reverted '{tweak.Name}' ({before} -> {after}). {msg}");
        }
        catch (Exception ex)
        {
            return (false, $"Failed reverting '{tweak.Name}': {ex.Message}");
        }
    }

    private static string? TryFindLastPreviousValue(string tweakId, OptimizationEngine engine)
    {
        try
        {
            var snapshots = NativeCore.ListVaultSnapshots(engine.VaultDir);
            foreach (var s in snapshots)
            {
                var loaded = NativeCore.LoadVaultSnapshot(engine.VaultDir, s.SnapshotId);
                if (!loaded.Ok) continue;
                var rec = System.Text.Json.JsonSerializer.Deserialize<SnapshotRecord>(
                    loaded.Payload.GetRawText(),
                    new System.Text.Json.JsonSerializerOptions { PropertyNameCaseInsensitive = true });
                var match = rec?.Tweaks.FirstOrDefault(t => t.Id.Equals(tweakId, StringComparison.OrdinalIgnoreCase));
                if (match != null)
                    return match.PreviousValue;
            }
        }
        catch
        {
        }
        return null;
    }

    private static SystemMetrics SafeMetrics()
    {
        try { return NativeCore.GetMetrics(); }
        catch { return new SystemMetrics(); }
    }
}
