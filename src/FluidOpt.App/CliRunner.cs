using System.IO;
using System.Windows;
using FluidOpt.Core;

namespace FluidOpt.App;

public static class CliRunner
{
    public static int Run(string[] args)
    {
        var cmdSet = args.Select(a => a.Trim()).ToList();
        if (HasFlag(cmdSet, "--help") || HasFlag(cmdSet, "-h"))
        {
            PrintHelp();
            return 0;
        }

        var engine = new OptimizationEngine();
        var hw = SafeHardware();

        if (HasFlag(cmdSet, "--drift-check") || HasFlag(cmdSet, "--drift-notify"))
        {
            var drifted = engine.CheckDrift();
            if (drifted.Count == 0)
            {
                Console.WriteLine("FluidOpt Drift Guard: All applied optimizations intact (0 reverted).");
                return 0;
            }

            Console.WriteLine($"FluidOpt Drift Guard: Detected {drifted.Count} optimization(s) reverted by Windows Update:");
            foreach (var d in drifted)
            {
                Console.WriteLine($"  - [{d.Id}] {d.Name}: expected '{d.ExpectedValue}', actual '{d.CurrentValue}'");
            }

            if (HasFlag(cmdSet, "--drift-notify"))
            {
                var answer = GlassDialog.Show(
                    $"FluidOpt Drift Guard detected {drifted.Count} optimization(s) reverted (likely by Windows Update):\n\n" +
                    string.Join("\n", drifted.Take(8).Select(d => $"• {d.Name} ({d.CurrentValue})")) +
                    (drifted.Count > 8 ? $"\n...and {drifted.Count - 8} more." : "") +
                    "\n\nRe-apply your FluidOpt baseline now?",
                    "FluidOpt Drift Guard",
                    MessageBoxButton.YesNo,
                    MessageBoxImage.Information);

                if (answer == MessageBoxResult.Yes)
                {
                    foreach (var line in engine.ReapplyDriftedTweaks(drifted))
                        Console.WriteLine(line);
                }
            }
            return 0;
        }

        if (HasFlag(cmdSet, "--clean-disk"))
        {
            var targets = NativeCore.ScanCleanupTargets().Where(t => t.SafeByDefault).Select(t => t.Id);
            var res = NativeCore.CleanTargets(targets);
            Console.WriteLine($"Cleaned {res.TotalDeletedFiles} files, reclaimed {res.TotalReclaimedBytes / (1024.0 * 1024.0):F1} MB (skipped {res.TotalSkippedInUse} in use).");
            return 0;
        }

        if (HasFlag(cmdSet, "--trim-ram"))
        {
            var res = NativeCore.TrimMemory(purgeStandby: true);
            Console.WriteLine($"Trimmed {res.TrimmedProcesses} processes (Standby purged={res.StandbyPurged}). Freed ~{res.FreedMb} MB RAM.");
            return 0;
        }

        var revertId = GetArgValue(cmdSet, "--revert");
        if (!string.IsNullOrWhiteSpace(revertId))
        {
            var logs = engine.RevertSnapshot(revertId);
            foreach (var l in logs) Console.WriteLine(l);
            return 0;
        }

        var importPath = GetArgValue(cmdSet, "--import");
        List<string> selectedIds;
        string presetLabel;
        var allowExpert = HasFlag(cmdSet, "--expert");

        if (!string.IsNullOrWhiteSpace(importPath))
        {
            if (!File.Exists(importPath))
            {
                Console.Error.WriteLine($"Profile file not found: {importPath}");
                return 2;
            }
            var profile = engine.ImportProfileJson(File.ReadAllText(importPath));
            if (profile == null)
            {
                Console.Error.WriteLine("Invalid JSON profile.");
                return 2;
            }
            selectedIds = profile.TweakIds;
            presetLabel = profile.ProfileName;
            allowExpert = allowExpert && profile.IncludeExpertPermanent;
        }
        else
        {
            var presetStr = GetArgValue(cmdSet, "--preset") ?? "Safe";
            if (!Enum.TryParse<PresetTier>(presetStr, ignoreCase: true, out var tier))
            {
                Console.Error.WriteLine($"Unknown preset '{presetStr}'. Use Safe, Balanced, or Aggressive.");
                return 2;
            }
            if (tier == PresetTier.ExpertPermanent && !allowExpert)
            {
                Console.Error.WriteLine("ExpertPermanent requires explicit --expert flag.");
                return 2;
            }
            selectedIds = TweakCatalog.GetPresetTweaks(tier, allowExpert).Select(t => t.Id).ToList();
            presetLabel = tier.ToString();
        }

        var exportPath = GetArgValue(cmdSet, "--export");
        if (!string.IsNullOrWhiteSpace(exportPath))
        {
            var json = engine.ExportProfileJson(presetLabel, null, allowExpert, selectedIds);
            File.WriteAllText(exportPath, json);
            Console.WriteLine($"Exported {selectedIds.Count} tweaks to {exportPath}");
            return 0;
        }

        var plan = engine.BuildDiffPlan(selectedIds, hw, allowExpert);
        var isDryRun = HasFlag(cmdSet, "--dry-run") || !HasFlag(cmdSet, "--apply");

        Console.WriteLine($"FluidOpt CLI — {hw.WindowsRelease} (Build {hw.OsBuild}) | Laptop={hw.HasBattery} | SSD={hw.IsSsdOsDrive}");
        Console.WriteLine($"Plan ({presetLabel}): {plan.Count} tweak(s) inspected:");
        foreach (var item in plan)
        {
            var status = item.IsAlreadyInTargetState ? "OK" : "CHANGE";
            Console.WriteLine($"  [{status}] [{item.Risk}] {item.Id}: '{item.CurrentValue}' -> '{item.ProposedValue}'");
            if (!string.IsNullOrWhiteSpace(item.GuardrailWarning))
                Console.WriteLine($"      ! Guardrail: {item.GuardrailWarning}");
        }

        if (isDryRun)
        {
            Console.WriteLine("\nDry-run complete (no changes made). Pass --apply to execute.");
            return 0;
        }

        var pending = plan.Where(p => !p.IsAlreadyInTargetState).ToList();
        if (pending.Count == 0)
        {
            Console.WriteLine("\nAll selected tweaks are already in their target optimized state.");
            return 0;
        }

        var noRestore = HasFlag(cmdSet, "--no-restore-point");
        var summary = engine.ExecutePlan(pending, presetLabel, allowExpert, !noRestore, Console.WriteLine);
        Console.WriteLine($"\nDone: {summary.AppliedCount} applied, {summary.FailedCount} failed. Snapshot={summary.SnapshotId}");
        return summary.FailedCount > 0 ? 1 : 0;
    }

    private static bool HasFlag(List<string> args, string flag) =>
        args.Any(a => a.Equals(flag, StringComparison.OrdinalIgnoreCase));

    private static string? GetArgValue(List<string> args, string key)
    {
        for (int i = 0; i < args.Count - 1; i++)
        {
            if (args[i].Equals(key, StringComparison.OrdinalIgnoreCase))
                return args[i + 1];
        }
        return null;
    }

    private static HardwareProfile SafeHardware()
    {
        try { return NativeCore.GetHardwareProfile(); }
        catch { return new HardwareProfile(); }
    }

    private static void PrintHelp()
    {
        Console.WriteLine("Flash Optimizer — Windows 11 Liquid Glass Optimizer (GUI + CLI)");
        Console.WriteLine("Launch with no arguments to open the Liquid Glass GUI.");
        Console.WriteLine();
        Console.WriteLine("CLI Flags:");
        Console.WriteLine("  --preset <Safe|Balanced|Aggressive>   Select preset tier");
        Console.WriteLine("  --dry-run                             Inspect live OS state & print Old -> New diff");
        Console.WriteLine("  --apply                               Execute selected preset or --import profile");
        Console.WriteLine("  --expert                              Unlock ExpertPermanent removals (Edge/Store/Defender)");
        Console.WriteLine("  --no-restore-point                    Skip System Restore Point creation during --apply");
        Console.WriteLine("  --revert <snapshot_id>                Verify SHA-256 vault snapshot & revert tweaks");
        Console.WriteLine("  --drift-check                         Check for optimizations reverted by Windows Updates");
        Console.WriteLine("  --drift-notify                        Check drift and prompt to re-apply if needed");
        Console.WriteLine("  --clean-disk                          Run parallel Rust temp/cache cleanup");
        Console.WriteLine("  --trim-ram                            Run Rust working-set & standby RAM cleaner");
        Console.WriteLine("  --export <file.json>                  Export preset/selection to JSON profile");
        Console.WriteLine("  --import <file.json>                  Load JSON profile for --dry-run or --apply");
    }
}
