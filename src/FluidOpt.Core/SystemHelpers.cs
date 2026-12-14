using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Security;
using System.Security.Principal;
using Microsoft.Win32;

namespace FluidOpt.Core;

public static partial class SystemHelpers
{
    [LibraryImport("advapi32.dll", SetLastError = true, StringMarshalling = StringMarshalling.Utf16)]
    private static partial nint OpenSCManagerW(string? lpMachineName, string? lpDatabaseName, uint dwDesiredAccess);

    [LibraryImport("advapi32.dll", SetLastError = true, StringMarshalling = StringMarshalling.Utf16)]
    private static partial nint OpenServiceW(nint hSCManager, string lpServiceName, uint dwDesiredAccess);

    [LibraryImport("advapi32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool QueryServiceStatusEx(nint hService, int infoLevel, nint lpBuffer, uint cbBufSize, out uint pcbBytesNeeded);

    [LibraryImport("advapi32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool CloseServiceHandle(nint hSCObject);

    [StructLayout(LayoutKind.Sequential)]
    private struct ServiceStatusProcess
    {
        public uint dwServiceType;
        public uint dwCurrentState;
        public uint dwControlsAccepted;
        public uint dwWin32ExitCode;
        public uint dwServiceSpecificExitCode;
        public uint dwCheckPoint;
        public uint dwWaitHint;
        public uint dwProcessId;
        public uint dwServiceFlags;
    }

    public static bool IsProcessElevated()
    {
        try
        {
            using var identity = WindowsIdentity.GetCurrent();
            var principal = new WindowsPrincipal(identity);
            return principal.IsInRole(WindowsBuiltInRole.Administrator);
        }
        catch
        {
            return false;
        }
    }

    public static bool RelaunchAsAdministrator(string[] args)
    {
        try
        {
            var exe = Process.GetCurrentProcess().MainModule?.FileName ?? Environment.ProcessPath;
            if (string.IsNullOrWhiteSpace(exe))
                return false;

            var quotedArgs = string.Join(" ", args.Select(a => a.Contains(' ') ? $"\"{a}\"" : a));
            Process.Start(new ProcessStartInfo
            {
                FileName = exe,
                Arguments = quotedArgs,
                UseShellExecute = true,
                Verb = "runas"
            });
            return true;
        }
        catch
        {
            return false;
        }
    }

    private static string HiveToRegExePrefix(RegistryHive hive) => hive switch
    {
        RegistryHive.LocalMachine => "HKLM",
        RegistryHive.CurrentUser => "HKCU",
        RegistryHive.ClassesRoot => "HKCR",
        RegistryHive.Users => "HKU",
        _ => "HKLM"
    };

    public static (bool Exists, object? Value, RegistryValueKind Kind) ReadReg(
        RegistryHive hive,
        string subKey,
        string valueName)
    {
        try
        {
            using var baseKey = RegistryKey.OpenBaseKey(hive, RegistryView.Registry64);
            using var key = baseKey.OpenSubKey(subKey, writable: false);
            if (key == null)
                return (false, null, RegistryValueKind.None);
            var val = key.GetValue(valueName, null, RegistryValueOptions.DoNotExpandEnvironmentNames);
            if (val == null)
                return (false, null, RegistryValueKind.None);
            var kind = key.GetValueKind(valueName);
            return (true, val, kind);
        }
        catch
        {
            return (false, null, RegistryValueKind.None);
        }
    }

    public static string ReadRegString(RegistryHive hive, string subKey, string valueName, string absentLabel = "Unset")
    {
        var (exists, val, _) = ReadReg(hive, subKey, valueName);
        if (!exists || val == null)
            return absentLabel;
        return val.ToString() ?? absentLabel;
    }

    public static void WriteRegDword(RegistryHive hive, string subKey, string valueName, int value)
    {
        try
        {
            using var baseKey = RegistryKey.OpenBaseKey(hive, RegistryView.Registry64);
            using var key = baseKey.CreateSubKey(subKey, writable: true);
            key.SetValue(valueName, value, RegistryValueKind.DWord);
        }
        catch (Exception ex) when (ex is UnauthorizedAccessException or SecurityException)
        {
            var fullKey = $@"{HiveToRegExePrefix(hive)}\{subKey}";
            var res = NativeCore.RunAsTrustedInstaller(
                $"reg.exe add \"{fullKey}\" /v \"{valueName}\" /t REG_DWORD /d {unchecked((uint)value)} /f", 15000);
            if (!res.Ok || res.ExitCode != 0)
                throw new UnauthorizedAccessException($"Access denied writing {fullKey}\\{valueName} (TrustedInstaller exit={res.ExitCode}: {res.Error})", ex);
        }
    }

    public static void WriteRegString(RegistryHive hive, string subKey, string valueName, string value)
    {
        try
        {
            using var baseKey = RegistryKey.OpenBaseKey(hive, RegistryView.Registry64);
            using var key = baseKey.CreateSubKey(subKey, writable: true);
            key.SetValue(valueName, value, RegistryValueKind.String);
        }
        catch (Exception ex) when (ex is UnauthorizedAccessException or SecurityException)
        {
            var fullKey = $@"{HiveToRegExePrefix(hive)}\{subKey}";
            var safeVal = value.Replace("\"", "\\\"");
            var res = NativeCore.RunAsTrustedInstaller(
                $"reg.exe add \"{fullKey}\" /v \"{valueName}\" /t REG_SZ /d \"{safeVal}\" /f", 15000);
            if (!res.Ok || res.ExitCode != 0)
                throw new UnauthorizedAccessException($"Access denied writing {fullKey}\\{valueName} (TrustedInstaller exit={res.ExitCode}: {res.Error})", ex);
        }
    }

    public static void DeleteRegValue(RegistryHive hive, string subKey, string valueName)
    {
        try
        {
            using var baseKey = RegistryKey.OpenBaseKey(hive, RegistryView.Registry64);
            using var key = baseKey.OpenSubKey(subKey, writable: true);
            key?.DeleteValue(valueName, throwOnMissingValue: false);
        }
        catch (Exception ex) when (ex is UnauthorizedAccessException or SecurityException)
        {
            var fullKey = $@"{HiveToRegExePrefix(hive)}\{subKey}";
            NativeCore.RunAsTrustedInstaller($"reg.exe delete \"{fullKey}\" /v \"{valueName}\" /f", 15000);
        }
        catch
        {
        }
    }

    public static void RestoreRegDwordOrDelete(RegistryHive hive, string subKey, string valueName, string? previous)
    {
        if (string.IsNullOrWhiteSpace(previous) || previous == "Unset")
        {
            DeleteRegValue(hive, subKey, valueName);
            return;
        }
        if (int.TryParse(previous, out var n))
        {
            WriteRegDword(hive, subKey, valueName, n);
        }
    }

    public static void RestoreRegStringOrDelete(RegistryHive hive, string subKey, string valueName, string? previous)
    {
        if (string.IsNullOrWhiteSpace(previous) || previous == "Unset")
        {
            DeleteRegValue(hive, subKey, valueName);
            return;
        }
        WriteRegString(hive, subKey, valueName, previous);
    }

    public static bool RegKeyExists(RegistryHive hive, string subKey)
    {
        try
        {
            using var baseKey = RegistryKey.OpenBaseKey(hive, RegistryView.Registry64);
            using var key = baseKey.OpenSubKey(subKey, writable: false);
            return key != null;
        }
        catch
        {
            return false;
        }
    }

    public static void CreateEmptyRegKey(RegistryHive hive, string subKey)
    {
        try
        {
            using var baseKey = RegistryKey.OpenBaseKey(hive, RegistryView.Registry64);
            using var _ = baseKey.CreateSubKey(subKey, writable: true);
        }
        catch (Exception ex) when (ex is UnauthorizedAccessException or SecurityException)
        {
            var fullKey = $@"{HiveToRegExePrefix(hive)}\{subKey}";
            var res = NativeCore.RunAsTrustedInstaller($"reg.exe add \"{fullKey}\" /f", 15000);
            if (!res.Ok || res.ExitCode != 0)
                throw;
        }
    }

    public static void DeleteRegKeyTree(RegistryHive hive, string subKey)
    {
        try
        {
            using var baseKey = RegistryKey.OpenBaseKey(hive, RegistryView.Registry64);
            baseKey.DeleteSubKeyTree(subKey, throwOnMissingSubKey: false);
        }
        catch (Exception ex) when (ex is UnauthorizedAccessException or SecurityException)
        {
            var fullKey = $@"{HiveToRegExePrefix(hive)}\{subKey}";
            NativeCore.RunAsTrustedInstaller($"reg.exe delete \"{fullKey}\" /f", 15000);
        }
        catch
        {
        }
    }

    public static string GetServiceLiveStatus(string serviceName)
    {
        var scm = OpenSCManagerW(null, null, 0x0001);
        if (scm == nint.Zero) return "Unknown";
        try
        {
            var svc = OpenServiceW(scm, serviceName, 0x0004);
            if (svc == nint.Zero) return "Not Installed";
            try
            {
                var size = Marshal.SizeOf<ServiceStatusProcess>();
                var ptr = Marshal.AllocHGlobal(size);
                try
                {
                    if (!QueryServiceStatusEx(svc, 0, ptr, (uint)size, out _))
                        return "Unknown";
                    var st = Marshal.PtrToStructure<ServiceStatusProcess>(ptr);
                    return st.dwCurrentState switch
                    {
                        1 => "Stopped",
                        2 => "StartPending",
                        3 => "StopPending",
                        4 => "Running",
                        5 => "ContinuePending",
                        6 => "PausePending",
                        7 => "Paused",
                        _ => "Unknown"
                    };
                }
                finally
                {
                    Marshal.FreeHGlobal(ptr);
                }
            }
            finally
            {
                CloseServiceHandle(svc);
            }
        }
        finally
        {
            CloseServiceHandle(scm);
        }
    }

    public static string GetServiceStartLabel(string serviceName)
    {
        var (exists, val, _) = ReadReg(RegistryHive.LocalMachine, $@"SYSTEM\CurrentControlSet\Services\{serviceName}", "Start");
        if (!exists || val == null)
            return "Not Installed";
        return Convert.ToInt32(val) switch
        {
            0 => "Boot",
            1 => "System",
            2 => "Automatic",
            3 => "Manual",
            4 => "Disabled",
            _ => val.ToString() ?? "Unknown"
        };
    }

    public static string SetServiceStartMode(string serviceName, string targetMode, bool stopIfDisabling = true)
    {
        var currentStart = GetServiceStartLabel(serviceName);
        if (currentStart == "Not Installed")
            return $"Service '{serviceName}' is not installed on this Windows build.";

        var (scMode, regStartNum) = targetMode.ToLowerInvariant() switch
        {
            "disabled" => ("disabled", 4),
            "manual" or "demand" => ("demand", 3),
            "automatic" or "auto" => ("auto", 2),
            _ => ("demand", 3)
        };

        var (code, out1, err1) = RunProcess("sc.exe", $"config \"{serviceName}\" start= {scMode}");
        if (code != 0)
        {
            // Fallback to TrustedInstaller if service ACL blocks Administrator
            var tiRes = NativeCore.RunAsTrustedInstaller($"sc.exe config \"{serviceName}\" start= {scMode}", 15000);
            if (!tiRes.Ok || tiRes.ExitCode != 0)
            {
                // Direct registry Start fallback via TrustedInstaller
                var tiReg = NativeCore.RunAsTrustedInstaller(
                    $"reg.exe add \"HKLM\\SYSTEM\\CurrentControlSet\\Services\\{serviceName}\" /v Start /t REG_DWORD /d {regStartNum} /f",
                    15000);
                if (!tiReg.Ok || tiReg.ExitCode != 0)
                {
                    var detail = string.IsNullOrWhiteSpace(err1) ? out1.Trim() : err1.Trim();
                    throw new InvalidOperationException($"Failed setting service '{serviceName}' to {targetMode} (sc exit={code}: {detail})");
                }
            }
        }

        if (stopIfDisabling && scMode is "disabled" or "demand")
        {
            var (stopCode, _, _) = RunProcess("sc.exe", $"stop \"{serviceName}\"", timeoutMs: 8000);
            if (stopCode != 0)
                NativeCore.RunAsTrustedInstaller($"sc.exe stop \"{serviceName}\"", 8000);
        }

        return $"Service '{serviceName}' set to {targetMode}";
    }

    public static (int ExitCode, string StdOut, string StdErr) RunProcess(string fileName, string arguments, int timeoutMs = 20000)
    {
        try
        {
            using var proc = new Process();
            proc.StartInfo = new ProcessStartInfo
            {
                FileName = fileName,
                Arguments = arguments,
                UseShellExecute = false,
                RedirectStandardOutput = true,
                RedirectStandardError = true,
                CreateNoWindow = true
            };
            proc.Start();
            var stdout = proc.StandardOutput.ReadToEnd();
            var stderr = proc.StandardError.ReadToEnd();
            if (!proc.WaitForExit(timeoutMs))
            {
                try { proc.Kill(entireProcessTree: true); } catch { }
                return (-1, stdout, "Process timed out");
            }
            return (proc.ExitCode, stdout, stderr);
        }
        catch (Exception ex)
        {
            return (-1, string.Empty, ex.Message);
        }
    }

    public static (int ExitCode, string StdOut, string StdErr) RunPowerShell(string script, int timeoutMs = 45000)
    {
        var encoded = Convert.ToBase64String(System.Text.Encoding.Unicode.GetBytes(script));
        return RunProcess("powershell.exe", $"-NoProfile -NonInteractive -ExecutionPolicy Bypass -EncodedCommand {encoded}", timeoutMs);
    }

    public static bool IsAnyAppxInstalled(params string[] packageNamePatterns)
    {
        try
        {
            const string repoKey = @"Software\Classes\Local Settings\Software\Microsoft\Windows\CurrentVersion\AppModel\Repository\Packages";
            using var hkcu = RegistryKey.OpenBaseKey(RegistryHive.CurrentUser, RegistryView.Registry64);
            using var key = hkcu.OpenSubKey(repoKey, false);
            if (key != null)
            {
                var names = key.GetSubKeyNames();
                return names.Any(n => packageNamePatterns.Any(p => n.Contains(p, StringComparison.OrdinalIgnoreCase)));
            }
        }
        catch { }

        var filter = string.Join(" -or ", packageNamePatterns.Select(p => $"$_.Name -like '*{p}*'"));
        var (_, stdout, _) = RunPowerShell($"@(Get-AppxPackage -ErrorAction SilentlyContinue | Where-Object {{ {filter} }}).Count", 15000);
        return int.TryParse(stdout.Trim(), out var count) && count > 0;
    }

    public static string RemoveAppxPackages(params string[] packageNamePatterns)
    {
        var filter = string.Join(" -or ", packageNamePatterns.Select(p => $"$_.Name -like '*{p}*'"));
        var script = $@"
$ErrorActionPreference = 'SilentlyContinue'
Stop-Process -Name WinStore.App, StoreExperienceHost -Force -ErrorAction SilentlyContinue
$removed = 0
$failed = 0
$prov = Get-AppxProvisionedPackage -Online | Where-Object {{ {filter.Replace("$_.Name", "$_.DisplayName")} }}
foreach ($pr in $prov) {{
    try {{
        Remove-AppxProvisionedPackage -Online -PackageName $pr.PackageName -AllUsers -ErrorAction Stop | Out-Null
    }} catch {{
        Remove-AppxProvisionedPackage -Online -PackageName $pr.PackageName -ErrorAction SilentlyContinue | Out-Null
    }}
}}
$pkgs = @(Get-AppxPackage -AllUsers | Where-Object {{ {filter} }})
if ($pkgs.Count -eq 0) {{
    $pkgs = @(Get-AppxPackage | Where-Object {{ {filter} }})
}}
foreach ($p in $pkgs) {{
    try {{
        Remove-AppxPackage -Package $p.PackageFullName -AllUsers -ErrorAction Stop
        $removed++
    }} catch {{
        try {{
            Remove-AppxPackage -Package $p.PackageFullName -ErrorAction Stop
            $removed++
        }} catch {{
            $failed++
        }}
    }}
}}
foreach ($p in @(Get-AppxPackage | Where-Object {{ {filter} }})) {{
    Remove-AppxPackage -Package $p.PackageFullName -ErrorAction SilentlyContinue
}}
Write-Output ""Removed $removed package instance(s) (failed: $failed)""
";
        var (_, stdout, stderr) = RunPowerShell(script, 60000);
        return string.IsNullOrWhiteSpace(stdout) ? stderr.Trim() : stdout.Trim();
    }

    public static bool IsDefenderTamperProtected(bool allowPowerShell = true)
    {
        var tp = ReadRegString(RegistryHive.LocalMachine, @"SOFTWARE\Microsoft\Windows Defender\Features", "TamperProtection");
        if (tp == "5" || tp == "1")
            return true;
        if (!allowPowerShell)
            return false;

        var (_, stdout, _) = RunPowerShell(
            "try { (Get-MpComputerStatus -ErrorAction Stop).IsTamperProtected } catch { 'False' }",
            10000);
        return bool.TryParse(stdout.Trim(), out var isTp) && isTp;
    }

    public static bool IsEdgeInstalled() =>
        File.Exists(@"C:\Program Files (x86)\Microsoft\Edge\Application\msedge.exe") ||
        File.Exists(@"C:\Program Files\Microsoft\Edge\Application\msedge.exe");

    public static string UninstallEdgeComprehensively()
    {
        foreach (var proc in new[] { "msedge.exe", "MicrosoftEdgeUpdate.exe", "identity_helper.exe", "msedge_proxy.exe" })
            RunProcess("taskkill.exe", $"/F /IM {proc} /T", 5000);

        foreach (var svc in new[] { "edgeupdate", "edgeupdatem", "MicrosoftEdgeElevationService" })
        {
            RunProcess("sc.exe", $"stop {svc}", 4000);
            RunProcess("sc.exe", $"config {svc} start= disabled", 4000);
        }

        // Disable Edge Update scheduled tasks and prevent silent reinstallation
        RunPowerShell(@"
$ErrorActionPreference = 'SilentlyContinue'
Get-ScheduledTask -TaskName 'MicrosoftEdgeUpdate*' | ForEach-Object {
    Disable-ScheduledTask -TaskName $_.TaskName -TaskPath $_.TaskPath | Out-Null
}
", 15000);

        WriteRegDword(RegistryHive.LocalMachine, @"SOFTWARE\Microsoft\EdgeUpdate", "DoNotUpdateToEdgeWithChromium", 1);
        WriteRegDword(RegistryHive.LocalMachine, @"SOFTWARE\WOW6432Node\Microsoft\EdgeUpdate", "DoNotUpdateToEdgeWithChromium", 1);
        WriteRegDword(RegistryHive.LocalMachine, @"SOFTWARE\Microsoft\EdgeUpdateDev", "AllowUninstall", 1);
        WriteRegDword(RegistryHive.LocalMachine, @"SOFTWARE\WOW6432Node\Microsoft\EdgeUpdateDev", "AllowUninstall", 1);
        WriteRegDword(RegistryHive.LocalMachine, @"SOFTWARE\Policies\Microsoft\EdgeUpdate", "DoNotUpdateToEdgeWithChromium", 1);
        WriteRegDword(RegistryHive.LocalMachine, @"SOFTWARE\Policies\Microsoft\EdgeUpdate", "InstallDefault", 0);
        WriteRegDword(RegistryHive.LocalMachine, @"SOFTWARE\Policies\Microsoft\EdgeUpdate", "Install{56EB18F8-B008-4CBD-B6D2-8C97FE7E9062}", 0);
        WriteRegDword(RegistryHive.LocalMachine, @"SOFTWARE\Policies\Microsoft\EdgeUpdate", "Update{56EB18F8-B008-4CBD-B6D2-8C97FE7E9062}", 0);
        WriteRegDword(RegistryHive.LocalMachine, @"SOFTWARE\Policies\Microsoft\EdgeUpdate", "CreateDesktopShortcutDefault", 0);
        WriteRegDword(RegistryHive.LocalMachine, @"SOFTWARE\Policies\Microsoft\Edge", "StartupBoostEnabled", 0);
        WriteRegDword(RegistryHive.LocalMachine, @"SOFTWARE\Policies\Microsoft\Edge", "BackgroundModeEnabled", 0);

        DeleteRegValue(RegistryHive.LocalMachine, @"SOFTWARE\WOW6432Node\Microsoft\Windows\CurrentVersion\Uninstall\Microsoft Edge", "NoRemove");
        DeleteRegValue(RegistryHive.LocalMachine, @"SOFTWARE\Microsoft\Windows\CurrentVersion\Uninstall\Microsoft Edge", "NoRemove");

        if (!IsEdgeInstalled())
            return "Edge already absent (reinstall policies applied)";

        var uninstallStr = ReadRegString(
            RegistryHive.LocalMachine,
            @"SOFTWARE\WOW6432Node\Microsoft\Windows\CurrentVersion\Uninstall\Microsoft Edge",
            "UninstallString",
            "");

        string? cmdLine = null;
        if (!string.IsNullOrWhiteSpace(uninstallStr) && uninstallStr.Contains("setup.exe", StringComparison.OrdinalIgnoreCase))
        {
            cmdLine = uninstallStr.Contains("--force-uninstall", StringComparison.OrdinalIgnoreCase)
                ? uninstallStr
                : $"{uninstallStr} --force-uninstall";
        }
        else
        {
            const string edgeAppDir = @"C:\Program Files (x86)\Microsoft\Edge\Application";
            var setups = Directory.Exists(edgeAppDir)
                ? Directory.GetFiles(edgeAppDir, "setup.exe", SearchOption.AllDirectories)
                    .OrderByDescending(p => p, StringComparer.OrdinalIgnoreCase)
                    .ToArray()
                : [];
            if (setups.Length > 0)
                cmdLine = $"\"{setups[0]}\" --uninstall --msedge --system-level --verbose-logging --force-uninstall";
        }

        uint setupExit = 0;
        if (!string.IsNullOrWhiteSpace(cmdLine))
        {
            var res = NativeCore.RunAsTrustedInstaller(cmdLine, 60000);
            setupExit = res.Ok ? res.ExitCode : 1;
            if ((!res.Ok || res.ExitCode != 0) && IsEdgeInstalled())
            {
                var (c, _, _) = RunProcess("cmd.exe", $"/c {cmdLine}", 60000);
                setupExit = (uint)c;
            }
        }

        RemoveAppxPackages("Microsoft.MicrosoftEdge.Stable", "Microsoft.MicrosoftEdge");

        // On non-EEA Windows 11 23H2/24H2, setup.exe --uninstall can return exit 93.
        // Fall back to direct file/registry removal while preserving EdgeWebView2 runtime.
        if (IsEdgeInstalled())
        {
            foreach (var proc in new[] { "msedge.exe", "MicrosoftEdgeUpdate.exe", "identity_helper.exe", "msedge_proxy.exe" })
                RunProcess("taskkill.exe", $"/F /IM {proc} /T", 5000);

            const string rdArgs = "/c rd /s /q \"C:\\Program Files (x86)\\Microsoft\\Edge\" & rd /s /q \"C:\\Program Files\\Microsoft\\Edge\"";
            NativeCore.RunAsTrustedInstaller($"cmd.exe {rdArgs}", 30000);

            if (IsEdgeInstalled())
                RunProcess("cmd.exe", rdArgs, 30000);

            foreach (var exePath in new[]
            {
                @"C:\Program Files (x86)\Microsoft\Edge\Application\msedge.exe",
                @"C:\Program Files\Microsoft\Edge\Application\msedge.exe"
            })
            {
                if (File.Exists(exePath))
                {
                    try { File.Delete(exePath); } catch { }
                }
            }
        }

        DeleteRegKeyTree(RegistryHive.LocalMachine, @"SOFTWARE\WOW6432Node\Microsoft\Windows\CurrentVersion\Uninstall\Microsoft Edge");
        DeleteRegKeyTree(RegistryHive.LocalMachine, @"SOFTWARE\Microsoft\Windows\CurrentVersion\Uninstall\Microsoft Edge");
        DeleteRegKeyTree(RegistryHive.LocalMachine, @"SOFTWARE\WOW6432Node\Microsoft\Windows\CurrentVersion\Uninstall\Microsoft Edge Update");

        foreach (var lnk in new[]
        {
            @"C:\ProgramData\Microsoft\Windows\Start Menu\Programs\Microsoft Edge.lnk",
            @"C:\Users\Public\Desktop\Microsoft Edge.lnk",
            Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory), "Microsoft Edge.lnk"),
            Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), @"Microsoft\Internet Explorer\Quick Launch\User Pinned\TaskBar\Microsoft Edge.lnk")
        })
        {
            if (File.Exists(lnk))
            {
                try { File.Delete(lnk); } catch { }
            }
        }

        if (IsEdgeInstalled())
            throw new InvalidOperationException($"Edge binary still exists (setup exit={setupExit}). Close any running Edge window and retry.");

        return setupExit == 93
            ? "Removed Microsoft Edge directly (setup.exe returned policy code 93; EdgeWebView2 preserved)"
            : $"Uninstalled Microsoft Edge cleanly (exit={setupExit})";
    }

    private static List<string> GetActiveTcpipInterfaceSubKeys()
    {
        const string rootPath = @"SYSTEM\CurrentControlSet\Services\Tcpip\Parameters\Interfaces";
        var result = new List<string>();
        try
        {
            using var baseKey = RegistryKey.OpenBaseKey(RegistryHive.LocalMachine, RegistryView.Registry64);
            using var root = baseKey.OpenSubKey(rootPath, false);
            if (root == null) return result;
            foreach (var name in root.GetSubKeyNames())
            {
                using var nic = root.OpenSubKey(name, false);
                if (nic == null) continue;
                var dhcpIp = nic.GetValue("DhcpIPAddress")?.ToString() ?? "";
                var staticIp = nic.GetValue("IPAddress") is string[] arr ? string.Join(",", arr) : (nic.GetValue("IPAddress")?.ToString() ?? "");
                var hasIp = (!string.IsNullOrWhiteSpace(dhcpIp) && dhcpIp != "0.0.0.0")
                    || (!string.IsNullOrWhiteSpace(staticIp) && staticIp != "0.0.0.0");
                if (hasIp)
                    result.Add($@"{rootPath}\{name}");
            }
        }
        catch { }
        return result;
    }

    public static bool AreActiveNagleOverridesApplied()
    {
        var keys = GetActiveTcpipInterfaceSubKeys();
        if (keys.Count == 0) return false;
        foreach (var k in keys)
        {
            if (ReadRegString(RegistryHive.LocalMachine, k, "TCPNoDelay") != "1" ||
                ReadRegString(RegistryHive.LocalMachine, k, "TcpAckFrequency") != "1")
                return false;
        }
        return true;
    }

    public static string SetNagleOverrideOnActiveInterfaces(bool enableLowLatency)
    {
        var keys = GetActiveTcpipInterfaceSubKeys();
        if (keys.Count == 0)
            throw new InvalidOperationException("No active IPv4 network adapter interfaces found in registry.");

        foreach (var k in keys)
        {
            if (enableLowLatency)
            {
                WriteRegDword(RegistryHive.LocalMachine, k, "TcpAckFrequency", 1);
                WriteRegDword(RegistryHive.LocalMachine, k, "TCPNoDelay", 1);
            }
            else
            {
                DeleteRegValue(RegistryHive.LocalMachine, k, "TcpAckFrequency");
                DeleteRegValue(RegistryHive.LocalMachine, k, "TCPNoDelay");
            }
        }
        return enableLowLatency
            ? $"Disabled Nagle packet batching on {keys.Count} active adapter(s)"
            : $"Restored default TCP Nagle batching on {keys.Count} adapter(s)";
    }

    public static string GetScheduledTaskState(string taskPath, string taskName)
    {
        var (code, stdout, _) = RunProcess("schtasks.exe", $"/Query /TN \"{taskPath}{taskName}\" /FO LIST", 8000);
        if (code != 0)
            return "Absent";
        if (stdout.Contains("Disabled", StringComparison.OrdinalIgnoreCase))
            return "Disabled";
        return "Enabled";
    }

    public static bool SetScheduledTaskEnabled(string taskPath, string taskName, bool enabled)
    {
        var flag = enabled ? "/Enable" : "/Disable";
        var fullName = $"{taskPath}{taskName}";
        var (code, _, _) = RunProcess("schtasks.exe", $"/Change /TN \"{fullName}\" {flag}", 10000);
        if (code == 0)
            return true;

        // Task may require TrustedInstaller / SYSTEM
        var ti = NativeCore.RunAsTrustedInstaller($"schtasks.exe /Change /TN \"{fullName}\" {flag}", 12000);
        return ti.Ok && ti.ExitCode == 0;
    }

    public static bool CreateSystemRestorePoint(string description)
    {
        var safeDesc = description.Replace("'", "''");
        var script = $@"
try {{
    Enable-ComputerRestore -Drive ""$env:SystemDrive\"" -ErrorAction SilentlyContinue
    Checkpoint-Computer -Description '{safeDesc}' -RestorePointType 'MODIFY_SETTINGS' -ErrorAction Stop
    Write-Output 'OK'
}} catch {{
    Write-Output $_.Exception.Message
}}";
        var (code, stdout, _) = RunPowerShell(script, 45000);
        return code == 0 && stdout.Contains("OK", StringComparison.OrdinalIgnoreCase);
    }

    public static List<StartupEntry> GetStartupEntries()
    {
        var list = new List<StartupEntry>();
        ScanRunKey(list, RegistryHive.CurrentUser, "HKCU", @"Software\Microsoft\Windows\CurrentVersion\Run", @"Software\Microsoft\Windows\CurrentVersion\Explorer\StartupApproved\Run");
        ScanRunKey(list, RegistryHive.LocalMachine, "HKLM", @"Software\Microsoft\Windows\CurrentVersion\Run", @"Software\Microsoft\Windows\CurrentVersion\Explorer\StartupApproved\Run");
        return list;
    }

    private static void ScanRunKey(List<StartupEntry> list, RegistryHive hive, string hiveName, string runSubKey, string approvedSubKey)
    {
        try
        {
            using var baseKey = RegistryKey.OpenBaseKey(hive, RegistryView.Registry64);
            using var runKey = baseKey.OpenSubKey(runSubKey, false);
            if (runKey == null) return;
            using var approvedKey = baseKey.OpenSubKey(approvedSubKey, false);

            foreach (var name in runKey.GetValueNames())
            {
                if (string.IsNullOrWhiteSpace(name)) continue;
                var cmd = runKey.GetValue(name)?.ToString() ?? "";
                bool enabled = true;
                if (approvedKey?.GetValue(name) is byte[] bytes && bytes.Length >= 1)
                {
                    enabled = bytes[0] is 0x02 or 0x06 or 0x00;
                }
                list.Add(new StartupEntry
                {
                    Name = name,
                    Command = cmd,
                    Hive = hiveName,
                    SubKey = runSubKey,
                    IsEnabled = enabled
                });
            }
        }
        catch
        {
        }
    }

    public static void SetStartupEntryEnabled(StartupEntry entry, bool enabled)
    {
        var hive = entry.Hive == "HKLM" ? RegistryHive.LocalMachine : RegistryHive.CurrentUser;
        const string approvedSubKey = @"Software\Microsoft\Windows\CurrentVersion\Explorer\StartupApproved\Run";
        using var baseKey = RegistryKey.OpenBaseKey(hive, RegistryView.Registry64);
        using var key = baseKey.CreateSubKey(approvedSubKey, writable: true);
        var data = new byte[12];
        data[0] = enabled ? (byte)0x02 : (byte)0x03;
        key.SetValue(entry.Name, data, RegistryValueKind.Binary);
        entry.IsEnabled = enabled;
    }
}
