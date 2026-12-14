using System.Text.Json;
using System.Xml.Linq;

namespace FluidOpt.Core;

public static class AutopilotService
{
    private static readonly JsonSerializerOptions JsonPretty = new() { WriteIndented = true };
    private static readonly JsonSerializerOptions JsonRead = new() { PropertyNameCaseInsensitive = true };

    public static string GetConfigPath(string? customBaseDir = null)
    {
        var dir = customBaseDir ?? Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.CommonApplicationData),
            "FlashOptimizer");
        return Path.Combine(dir, "autopilot.json");
    }

    public static AutopilotConfig LoadConfig(string? customBaseDir = null)
    {
        try
        {
            var path = GetConfigPath(customBaseDir);
            if (!File.Exists(path))
                return new AutopilotConfig();
            return JsonSerializer.Deserialize<AutopilotConfig>(File.ReadAllText(path), JsonRead) ?? new AutopilotConfig();
        }
        catch
        {
            return new AutopilotConfig();
        }
    }

    public static void SaveConfig(AutopilotConfig cfg, string? customBaseDir = null)
    {
        var path = GetConfigPath(customBaseDir);
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        File.WriteAllText(path, JsonSerializer.Serialize(cfg, JsonPretty));
    }

    public static BootForensicsReport InspectBootForensics()
    {
        var report = new BootForensicsReport();
        var (code, stdout, stderr) = SystemHelpers.RunProcess(
            "wevtutil.exe",
            "qe Microsoft-Windows-Diagnostics-Performance/Operational /q:\"*[System[(EventID>=100 and EventID<=110)]]\" /c:15 /rd:true /f:xml",
            15000);

        if (code != 0 || string.IsNullOrWhiteSpace(stdout))
        {
            report.Available = false;
            report.Summary = $"Boot diagnostics log unavailable or requires Administrator ({stderr.Trim()}).";
            return report;
        }

        try
        {
            var wrapped = $"<Events>{stdout}</Events>";
            var doc = XDocument.Parse(wrapped);
            XNamespace ns = "http://schemas.microsoft.com/win/2004/08/events/event";

            var events = doc.Root?.Elements(ns + "Event").ToList() ?? [];
            foreach (var ev in events)
            {
                var idStr = ev.Element(ns + "System")?.Element(ns + "EventID")?.Value;
                if (!int.TryParse(idStr, out var eventId))
                    continue;

                var dataMap = ev.Element(ns + "EventData")?
                    .Elements(ns + "Data")
                    .Where(d => d.Attribute("Name") != null)
                    .ToDictionary(
                        d => d.Attribute("Name")!.Value,
                        d => d.Value,
                        StringComparer.OrdinalIgnoreCase)
                    ?? new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);

                if (eventId == 100 && !report.Available)
                {
                    report.Available = true;
                    var totalMs = ParseInt(dataMap, "BootTime");
                    var mainMs = ParseInt(dataMap, "MainPathBootTime");
                    var postMs = ParseInt(dataMap, "BootPostBootTime");

                    report.TotalBootSeconds = Math.Round(totalMs / 1000.0, 2);
                    report.KernelBootSeconds = Math.Round(mainMs / 1000.0, 2);
                    report.DesktopStartupSeconds = Math.Round(postMs / 1000.0, 2);

                    var timeCreated = ev.Element(ns + "System")?.Element(ns + "TimeCreated")?.Attribute("SystemTime")?.Value;
                    if (DateTimeOffset.TryParse(timeCreated, out var dto))
                        report.BootTimeLocal = dto.ToLocalTime().ToString("yyyy-MM-dd HH:mm:ss");

                    report.Summary = $"Last Windows Boot: {report.TotalBootSeconds:F1}s total ({report.KernelBootSeconds:F1}s core OS + {report.DesktopStartupSeconds:F1}s desktop/startup).";
                }
                else if (eventId is >= 101 and <= 110)
                {
                    var name = GetFirst(dataMap, "Name", "FileName", "FriendlyName", "ProcessName") ?? $"Component Event {eventId}";
                    var totalMs = ParseInt(dataMap, "TotalTime");
                    var degradeMs = ParseInt(dataMap, "DegradationTime");
                    if (totalMs <= 0 && degradeMs <= 0) continue;

                    var kind = eventId switch
                    {
                        101 => "Startup App",
                        102 => "Driver / Device",
                        103 => "Background Service",
                        106 => "User Profile / Shell",
                        109 => "Group Policy / Logon",
                        _ => "Boot Component"
                    };

                    var advice = kind == "Startup App"
                        ? "Disable from Startup Run entries if not needed immediately at sign-in."
                        : (kind == "Background Service"
                            ? "Consider setting service to Manual (Delayed Start) in Battery & Drain."
                            : "Added measurable time during Windows initialization.");

                    if (!report.Culprits.Any(c => c.Name.Equals(name, StringComparison.OrdinalIgnoreCase)))
                    {
                        report.Culprits.Add(new BootDegradationItem
                        {
                            Name = name,
                            ComponentType = kind,
                            TotalMs = totalMs,
                            DegradationMs = degradeMs,
                            Advice = advice
                        });
                    }
                }
            }

            report.Culprits = report.Culprits
                .OrderByDescending(c => c.DegradationMs)
                .ThenByDescending(c => c.TotalMs)
                .Take(12)
                .ToList();

            if (!report.Available)
                report.Summary = "No recent Windows Boot Performance (Event ID 100) records found yet.";
        }
        catch (Exception ex)
        {
            report.Available = false;
            report.Summary = $"Could not parse Boot Forensics log: {ex.Message}";
        }

        return report;
    }

    private static int ParseInt(Dictionary<string, string> map, string key) =>
        map.TryGetValue(key, out var val) && int.TryParse(val, out var n) ? n : 0;

    private static string? GetFirst(Dictionary<string, string> map, params string[] keys)
    {
        foreach (var k in keys)
        {
            if (map.TryGetValue(k, out var val) && !string.IsNullOrWhiteSpace(val))
                return val;
        }
        return null;
    }
}
