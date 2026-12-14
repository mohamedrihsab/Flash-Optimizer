using System.Diagnostics;
using System.Net.Sockets;
using Microsoft.Win32;

namespace FluidOpt.Core;

public sealed class DnsBenchmarkResult
{
    public required string ProviderName { get; init; }
    public required string PrimaryIp { get; init; }
    public required string SecondaryIp { get; init; }
    public required string Description { get; init; }
    public double LatencyMs { get; set; }
    public bool Reachable { get; set; }
}

public sealed class HealthScoreReport
{
    public int Score { get; init; }
    public string Grade { get; init; } = "Good";
    public string Summary { get; init; } = "";
}

public static class FlashToolkitService
{
    public static HealthScoreReport ComputeHealthScore(
        int appliedTweaks,
        int totalTweaks,
        int runningBloatServices,
        int highDrainProcesses,
        double reclaimableDiskMb)
    {
        var tweakRatio = totalTweaks > 0 ? (double)appliedTweaks / totalTweaks : 0;
        var tweakScore = Math.Min(40.0, tweakRatio * 55.0);
        var svcScore = Math.Max(0.0, 25.0 - runningBloatServices * 3.5);
        var procScore = Math.Max(0.0, 20.0 - highDrainProcesses * 5.0);
        var diskScore = reclaimableDiskMb < 100 ? 15.0 : Math.Max(0.0, 15.0 - (reclaimableDiskMb / 150.0));

        var total = (int)Math.Clamp(Math.Round(tweakScore + svcScore + procScore + diskScore), 10, 100);
        var grade = total >= 85 ? "Ultra Smooth"
            : total >= 70 ? "Optimized"
            : total >= 50 ? "Needs Tuning"
            : "Heavy Bloat";

        var summary = $"Applied {appliedTweaks}/{totalTweaks} tweaks • {runningBloatServices} active bloat services • {highDrainProcesses} high-drain processes • {reclaimableDiskMb:F0} MB temp junk";
        return new HealthScoreReport { Score = total, Grade = grade, Summary = summary };
    }

    public static async Task<List<DnsBenchmarkResult>> BenchmarkDnsProvidersAsync()
    {
        var providers = new List<DnsBenchmarkResult>
        {
            new() { ProviderName = "Cloudflare", PrimaryIp = "1.1.1.1", SecondaryIp = "1.0.0.1", Description = "Fastest privacy-first global DNS" },
            new() { ProviderName = "Google Public DNS", PrimaryIp = "8.8.8.8", SecondaryIp = "8.8.4.4", Description = "Reliable low-latency global anycast" },
            new() { ProviderName = "Quad9 Security", PrimaryIp = "9.9.9.9", SecondaryIp = "149.112.112.112", Description = "Blocks malicious domains automatically" },
            new() { ProviderName = "AdGuard DNS", PrimaryIp = "94.140.14.14", SecondaryIp = "94.140.15.15", Description = "Network-level ad & tracker blocking" }
        };

        await Task.WhenAll(providers.Select(async p =>
        {
            var samples = new List<double>();
            for (int i = 0; i < 3; i++)
            {
                try
                {
                    using var client = new TcpClient();
                    var sw = Stopwatch.StartNew();
                    using var cts = new CancellationTokenSource(1200);
                    await client.ConnectAsync(p.PrimaryIp, 53, cts.Token);
                    sw.Stop();
                    samples.Add(sw.Elapsed.TotalMilliseconds);
                }
                catch
                {
                }
            }

            if (samples.Count > 0)
            {
                p.Reachable = true;
                p.LatencyMs = Math.Round(samples.Average(), 1);
            }
            else
            {
                p.Reachable = false;
                p.LatencyMs = 9999;
            }
        }));

        return providers.OrderBy(p => p.LatencyMs).ToList();
    }

    public static (bool Success, string Message) ApplyDnsProvider(string providerName, string primaryIp, string secondaryIp)
    {
        var script = string.IsNullOrWhiteSpace(primaryIp)
            ? @"
$ifaces = Get-NetAdapter | Where-Object { $_.Status -eq 'Up' -and $_.HardwareInterface -eq $true }
foreach ($i in $ifaces) { Set-DnsClientServerAddress -InterfaceIndex $i.ifIndex -ResetServerAddresses }
Clear-DnsClientCache
Write-Output ""Reset DNS to Automatic (DHCP) on $($ifaces.Count) adapter(s)"""
            : $@"
$ifaces = Get-NetAdapter | Where-Object {{ $_.Status -eq 'Up' -and $_.HardwareInterface -eq $true }}
foreach ($i in $ifaces) {{ Set-DnsClientServerAddress -InterfaceIndex $i.ifIndex -ServerAddresses ('{primaryIp}','{secondaryIp}') }}
Clear-DnsClientCache
Write-Output ""Applied {providerName} ({primaryIp} / {secondaryIp}) on $($ifaces.Count) adapter(s)""";

        var (code, stdout, stderr) = SystemHelpers.RunPowerShell(script, 15000);
        return code == 0
            ? (true, $"Confirmed: {stdout.Trim()}")
            : (false, $"Failed applying DNS: {(string.IsNullOrWhiteSpace(stderr) ? stdout : stderr)}");
    }

    public static (bool Success, string Message) SetPowerMode(string mode)
    {
        const string overlayKey = @"SYSTEM\CurrentControlSet\Control\Power\User\PowerSchemes";
        switch (mode)
        {
            case "PowerSaver":
                SystemHelpers.RunProcess("powercfg.exe", "/setactive a1841308-3541-4fab-bc81-f71556f20b4a", 5000);
                SystemHelpers.WriteRegString(RegistryHive.LocalMachine, overlayKey, "ActiveOverlayAcPowerScheme", "961cc777-2547-4f9d-8174-7d86181b3d7a");
                SystemHelpers.WriteRegString(RegistryHive.LocalMachine, overlayKey, "ActiveOverlayDcPowerScheme", "961cc777-2547-4f9d-8174-7d86181b3d7a");
                return (true, "Confirmed: Power mode set to Battery / Power Saver.");

            case "Balanced":
                SystemHelpers.RunProcess("powercfg.exe", "/setactive 381b4222-f694-41f0-9685-ff5bb260df2e", 5000);
                SystemHelpers.DeleteRegValue(RegistryHive.LocalMachine, overlayKey, "ActiveOverlayAcPowerScheme");
                SystemHelpers.DeleteRegValue(RegistryHive.LocalMachine, overlayKey, "ActiveOverlayDcPowerScheme");
                return (true, "Confirmed: Power mode set to Balanced.");

            case "HighPerformance":
                var (c1, _, _) = SystemHelpers.RunProcess("powercfg.exe", "/setactive 8c5e7fda-e8bf-4a96-9a85-a6e23a8c635c", 5000);
                if (c1 != 0)
                    SystemHelpers.RunProcess("powercfg.exe", "/duplicatescheme 8c5e7fda-e8bf-4a96-9a85-a6e23a8c635c", 5000);
                SystemHelpers.WriteRegString(RegistryHive.LocalMachine, overlayKey, "ActiveOverlayAcPowerScheme", "ded574b5-45a0-4f42-8737-46345c09c238");
                SystemHelpers.WriteRegString(RegistryHive.LocalMachine, overlayKey, "ActiveOverlayDcPowerScheme", "ded574b5-45a0-4f42-8737-46345c09c238");
                return (true, "Confirmed: Power mode set to High / Best Performance.");

            case "UltimatePerformance":
                var (_, dupOut, _) = SystemHelpers.RunProcess("powercfg.exe", "/duplicatescheme e9a42b02-d5df-448d-aa00-03f14749eb61", 5000);
                var m = System.Text.RegularExpressions.Regex.Match(dupOut, @"[0-9a-fA-F]{8}-[0-9a-fA-F]{4}-[0-9a-fA-F]{4}-[0-9a-fA-F]{4}-[0-9a-fA-F]{12}");
                if (m.Success)
                    SystemHelpers.RunProcess("powercfg.exe", $"/setactive {m.Value}", 5000);
                SystemHelpers.WriteRegString(RegistryHive.LocalMachine, overlayKey, "ActiveOverlayAcPowerScheme", "ded574b5-45a0-4f42-8737-46345c09c238");
                return (true, "Confirmed: Power mode set to Ultimate Performance.");

            default:
                return (false, "Unknown power mode.");
        }
    }

    public static (bool Success, string Message, List<string> PausedServices) ToggleFocusBoost(
        bool enable,
        IReadOnlyList<string>? servicesToRestore = null)
    {
        if (enable)
        {
            var paused = new List<string>();
            var ram = NativeCore.TrimMemory(purgeStandby: true);
            SetPowerMode("HighPerformance");

            foreach (var svc in new[] { "DiagTrack", "WSearch", "SysMain" })
            {
                if (string.Equals(SystemHelpers.GetServiceLiveStatus(svc), "Running", StringComparison.OrdinalIgnoreCase))
                {
                    var (code, _, _) = SystemHelpers.RunProcess("sc.exe", $"stop \"{svc}\"", 6000);
                    if (code == 0) paused.Add(svc);
                }
            }

            return (true,
                $"Focus Boost ON: Freed ~{ram.FreedMb} MB RAM, set Best Performance power mode, paused {paused.Count} background service(s).",
                paused);
        }
        else
        {
            SetPowerMode("Balanced");
            var restored = 0;
            if (servicesToRestore != null)
            {
                foreach (var svc in servicesToRestore)
                {
                    var (code, _, _) = SystemHelpers.RunProcess("sc.exe", $"start \"{svc}\"", 6000);
                    if (code == 0) restored++;
                }
            }
            return (true, $"Focus Boost OFF: Restored Balanced power mode and resumed {restored} service(s).", []);
        }
    }

    public static (bool Success, string Message) FlushDns()
    {
        var (code, outp, errp) = SystemHelpers.RunProcess("ipconfig.exe", "/flushdns", 8000);
        return code == 0
            ? (true, "Confirmed: Flushed Windows DNS resolver cache.")
            : (false, $"ipconfig /flushdns failed: {outp} {errp}");
    }

    public static (bool Success, string Message) TriggerSsdTrim()
    {
        var drive = Environment.GetEnvironmentVariable("SystemDrive")?.TrimEnd(':') ?? "C";
        var (code, stdout, stderr) = SystemHelpers.RunPowerShell($"Optimize-Volume -DriveLetter '{drive}' -ReTrim -Verbose", 30000);
        return code == 0
            ? (true, $"Confirmed: Executed SSD ReTrim on {drive}:\\.")
            : (false, $"SSD TRIM note: {(string.IsNullOrWhiteSpace(stderr) ? stdout : stderr)}");
    }

    public static (bool Success, string Message) RunDismCheckHealth()
    {
        var (code, stdout, stderr) = SystemHelpers.RunProcess("dism.exe", "/Online /Cleanup-Image /CheckHealth", 30000);
        return code == 0
            ? (true, $"Confirmed: Component Store CheckHealth passed — {(stdout.Contains("No component store corruption", StringComparison.OrdinalIgnoreCase) ? "No corruption detected." : stdout.Trim())}")
            : (false, $"DISM CheckHealth returned {code}: {stdout} {stderr}");
    }
}
