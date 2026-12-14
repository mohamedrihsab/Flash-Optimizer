using Microsoft.Win32;

namespace FluidOpt.Core;

public static class TweakCatalog
{
    public static IReadOnlyList<TweakDefinition> All { get; } = BuildCatalog();

    public static IReadOnlyList<TweakDefinition> GetPresetTweaks(PresetTier tier, bool includeExpert)
    {
        return All.Where(t =>
        {
            if (t.Risk == RiskLevel.ExpertPermanent && !includeExpert)
                return false;
            return t.MinimumPreset <= tier;
        }).ToList();
    }

    private static TweakDefinition RegDwordTweak(
        string id,
        string name,
        string description,
        TweakCategory category,
        RiskLevel risk,
        PresetTier minPreset,
        RegistryHive hive,
        string subKey,
        string valueName,
        int targetValue,
        bool requiresReboot = false,
        Func<HardwareProfile, string?>? guardrail = null)
    {
        var targetLabel = targetValue.ToString();
        return new TweakDefinition
        {
            Id = id,
            Name = name,
            Description = description,
            Category = category,
            Risk = risk,
            MinimumPreset = minPreset,
            RequiresReboot = requiresReboot,
            IsReversible = true,
            TargetOptimizedState = targetLabel,
            GuardrailCheck = guardrail,
            InspectCurrentState = () => SystemHelpers.ReadRegString(hive, subKey, valueName),
            Apply = _ =>
            {
                SystemHelpers.WriteRegDword(hive, subKey, valueName, targetValue);
                return $"Set {hive}\\{subKey}\\{valueName} = {targetValue}";
            },
            Revert = prev =>
            {
                SystemHelpers.RestoreRegDwordOrDelete(hive, subKey, valueName, prev);
                return $"Restored {valueName} -> {prev ?? "Unset"}";
            }
        };
    }

    private static TweakDefinition ServiceTweak(
        string id,
        string name,
        string description,
        TweakCategory category,
        RiskLevel risk,
        PresetTier minPreset,
        string serviceName,
        string targetMode,
        Func<HardwareProfile, string?>? guardrail = null)
    {
        return new TweakDefinition
        {
            Id = id,
            Name = name,
            Description = description,
            Category = category,
            Risk = risk,
            MinimumPreset = minPreset,
            RequiresReboot = false,
            IsReversible = true,
            TargetOptimizedState = targetMode,
            GuardrailCheck = guardrail,
            InspectCurrentState = () => SystemHelpers.GetServiceStartLabel(serviceName),
            Apply = _ => SystemHelpers.SetServiceStartMode(serviceName, targetMode),
            Revert = prev =>
            {
                var restore = string.IsNullOrWhiteSpace(prev) || prev == "Not Installed" ? "Manual" : prev;
                return SystemHelpers.SetServiceStartMode(serviceName, restore, stopIfDisabling: false);
            }
        };
    }

    private static List<TweakDefinition> BuildCatalog()
    {
        var list = new List<TweakDefinition>
        {
            // ================= 1. BLOATWARE & APPS =================
            new TweakDefinition
            {
                Id = "bloat_widgets",
                Name = "Disable Windows 11 Widgets & News Feed",
                Description = "Stops WebView2-based Widgets panel from running in the background and hides its taskbar button.",
                Category = TweakCategory.BloatwareAndApps,
                Risk = RiskLevel.Safe,
                MinimumPreset = PresetTier.Safe,
                TargetOptimizedState = "0",
                InspectCurrentState = () => SystemHelpers.ReadRegString(RegistryHive.CurrentUser, @"Software\Microsoft\Windows\CurrentVersion\Explorer\Advanced", "TaskbarDa"),
                Apply = _ =>
                {
                    SystemHelpers.WriteRegDword(RegistryHive.CurrentUser, @"Software\Microsoft\Windows\CurrentVersion\Explorer\Advanced", "TaskbarDa", 0);
                    SystemHelpers.WriteRegDword(RegistryHive.LocalMachine, @"SOFTWARE\Policies\Microsoft\Dsh", "AllowNewsAndInterests", 0);
                    return "Disabled TaskbarDa and News/Widgets policy";
                },
                Revert = prev =>
                {
                    SystemHelpers.RestoreRegDwordOrDelete(RegistryHive.CurrentUser, @"Software\Microsoft\Windows\CurrentVersion\Explorer\Advanced", "TaskbarDa", prev);
                    SystemHelpers.DeleteRegValue(RegistryHive.LocalMachine, @"SOFTWARE\Policies\Microsoft\Dsh", "AllowNewsAndInterests");
                    return "Restored Widgets setting";
                }
            },
            new TweakDefinition
            {
                Id = "bloat_copilot",
                Name = "Disable Windows Copilot & AI Shell Hooks",
                Description = "Disables Copilot button and background AI shell integration via Windows policy.",
                Category = TweakCategory.BloatwareAndApps,
                Risk = RiskLevel.Safe,
                MinimumPreset = PresetTier.Safe,
                TargetOptimizedState = "1",
                InspectCurrentState = () => SystemHelpers.ReadRegString(RegistryHive.CurrentUser, @"Software\Policies\Microsoft\Windows\WindowsCopilot", "TurnOffWindowsCopilot"),
                Apply = _ =>
                {
                    SystemHelpers.WriteRegDword(RegistryHive.CurrentUser, @"Software\Policies\Microsoft\Windows\WindowsCopilot", "TurnOffWindowsCopilot", 1);
                    SystemHelpers.WriteRegDword(RegistryHive.LocalMachine, @"SOFTWARE\Policies\Microsoft\Windows\WindowsCopilot", "TurnOffWindowsCopilot", 1);
                    SystemHelpers.WriteRegDword(RegistryHive.CurrentUser, @"Software\Microsoft\Windows\CurrentVersion\Explorer\Advanced", "ShowCopilotButton", 0);
                    return "Disabled Windows Copilot policy & taskbar button";
                },
                Revert = prev =>
                {
                    SystemHelpers.RestoreRegDwordOrDelete(RegistryHive.CurrentUser, @"Software\Policies\Microsoft\Windows\WindowsCopilot", "TurnOffWindowsCopilot", prev);
                    SystemHelpers.DeleteRegValue(RegistryHive.LocalMachine, @"SOFTWARE\Policies\Microsoft\Windows\WindowsCopilot", "TurnOffWindowsCopilot");
                    SystemHelpers.WriteRegDword(RegistryHive.CurrentUser, @"Software\Microsoft\Windows\CurrentVersion\Explorer\Advanced", "ShowCopilotButton", 1);
                    return "Restored Windows Copilot";
                }
            },
            new TweakDefinition
            {
                Id = "bloat_inbox_apps",
                Name = "Remove Consumer Preinstalled Bloatware Apps",
                Description = "Removes Clipchamp, Bing News/Weather, Solitaire, Feedback Hub, Get Help, Quick Assist, and Mixed Reality Portal.",
                Category = TweakCategory.BloatwareAndApps,
                Risk = RiskLevel.Moderate,
                MinimumPreset = PresetTier.Balanced,
                IsReversible = false,
                TargetOptimizedState = "Removed",
                InspectCurrentState = () => SystemHelpers.IsAnyAppxInstalled("Clipchamp.Clipchamp", "Microsoft.BingNews", "Microsoft.BingWeather", "Microsoft.MicrosoftSolitaireCollection", "Microsoft.GetHelp")
                    ? "Installed" : "Removed",
                Apply = _ => SystemHelpers.RemoveAppxPackages(
                    "Clipchamp.Clipchamp",
                    "Microsoft.BingNews",
                    "Microsoft.BingWeather",
                    "Microsoft.MicrosoftSolitaireCollection",
                    "Microsoft.WindowsFeedbackHub",
                    "Microsoft.GetHelp",
                    "MicrosoftCorporationII.QuickAssist",
                    "Microsoft.MixedReality.Portal",
                    "Microsoft.549981C3F5F10"),
                Revert = _ => "AppX packages can be reinstalled from Microsoft Store"
            },
            new TweakDefinition
            {
                Id = "bloat_xbox_apps",
                Name = "Remove Xbox & Gaming Overlay Bloat",
                Description = "Removes Xbox App, Gaming Overlay, and Xbox TCUI packages for non-Xbox users.",
                Category = TweakCategory.BloatwareAndApps,
                Risk = RiskLevel.Aggressive,
                MinimumPreset = PresetTier.Aggressive,
                IsReversible = false,
                TargetOptimizedState = "Removed",
                GuardrailCheck = hw => hw.HasXboxServices ? "Xbox services detected — skip if you use Xbox Game Pass or PC Game Bar." : null,
                InspectCurrentState = () => SystemHelpers.IsAnyAppxInstalled("Microsoft.XboxApp", "Microsoft.XboxGamingOverlay", "Microsoft.Xbox.TCUI")
                    ? "Installed" : "Removed",
                Apply = _ => SystemHelpers.RemoveAppxPackages("Microsoft.XboxApp", "Microsoft.XboxGamingOverlay", "Microsoft.Xbox.TCUI", "Microsoft.XboxSpeechToTextOverlay"),
                Revert = _ => "Reinstall Xbox App from Microsoft Store if needed"
            },
            new TweakDefinition
            {
                Id = "bloat_onedrive_disable",
                Name = "Disable OneDrive Background Sync Policy",
                Description = "Stops OneDrive from auto-starting and syncing via Group Policy (keeps existing local files safe).",
                Category = TweakCategory.BloatwareAndApps,
                Risk = RiskLevel.Moderate,
                MinimumPreset = PresetTier.Balanced,
                TargetOptimizedState = "1",
                GuardrailCheck = hw => hw.HasOneDrive ? "OneDrive profile detected — verify Desktop/Documents aren't exclusively cloud-synced." : null,
                InspectCurrentState = () => SystemHelpers.ReadRegString(RegistryHive.LocalMachine, @"SOFTWARE\Policies\Microsoft\Windows\OneDrive", "DisableFileSyncNGSC"),
                Apply = _ =>
                {
                    SystemHelpers.WriteRegDword(RegistryHive.LocalMachine, @"SOFTWARE\Policies\Microsoft\Windows\OneDrive", "DisableFileSyncNGSC", 1);
                    SystemHelpers.RunProcess("taskkill.exe", "/F /IM OneDrive.exe", 5000);
                    return "Disabled OneDrive sync policy and terminated background process";
                },
                Revert = prev =>
                {
                    SystemHelpers.RestoreRegDwordOrDelete(RegistryHive.LocalMachine, @"SOFTWARE\Policies\Microsoft\Windows\OneDrive", "DisableFileSyncNGSC", prev);
                    return "Restored OneDrive policy";
                }
            },
            new TweakDefinition
            {
                Id = "expert_remove_store",
                Name = "[EXPERT] Remove Microsoft Store",
                Description = "Permanently removes Microsoft Store AppX and provisioned package. Restore later with 'wsreset -i'.",
                Category = TweakCategory.BloatwareAndApps,
                Risk = RiskLevel.ExpertPermanent,
                MinimumPreset = PresetTier.ExpertPermanent,
                IsReversible = false,
                TargetOptimizedState = "Removed",
                GuardrailCheck = _ => "EXPERT PERMANENT: Removing Microsoft Store prevents installing Store/AppX apps via GUI.",
                InspectCurrentState = () => SystemHelpers.IsAnyAppxInstalled("Microsoft.WindowsStore") ? "Installed" : "Removed",
                Apply = _ =>
                {
                    var msg = SystemHelpers.RemoveAppxPackages("Microsoft.WindowsStore");
                    if (SystemHelpers.IsAnyAppxInstalled("Microsoft.WindowsStore"))
                        throw new InvalidOperationException($"Microsoft Store still present after removal attempt ({msg}). Run Flash Optimizer as Administrator.");
                    return msg;
                },
                Revert = _ => "Run 'wsreset -i' in elevated PowerShell to restore Store"
            },
            new TweakDefinition
            {
                Id = "expert_remove_edge",
                Name = "[EXPERT] Uninstall Microsoft Edge (TrustedInstaller)",
                Description = "Stops Edge services/tasks, runs official Edge setup --uninstall via TrustedInstaller with direct cleanup fallback, and blocks reinstall while keeping WebView2.",
                Category = TweakCategory.BloatwareAndApps,
                Risk = RiskLevel.ExpertPermanent,
                MinimumPreset = PresetTier.ExpertPermanent,
                IsReversible = false,
                TargetOptimizedState = "Removed",
                GuardrailCheck = _ => "EXPERT PERMANENT: Ensure another browser (Firefox/Chrome/Brave) is already installed before removing Edge.",
                InspectCurrentState = () => SystemHelpers.IsEdgeInstalled() ? "Installed" : "Removed",
                Apply = _ => SystemHelpers.UninstallEdgeComprehensively(),
                Revert = _ => "Download Edge installer from microsoft.com if needed"
            },

            // ================= 2. TELEMETRY, PRIVACY & ADS =================
            new TweakDefinition
            {
                Id = "tele_diagtrack_policy",
                Name = "Set Windows Telemetry to Security/Minimal",
                Description = "Reduces diagnostic telemetry upload level to minimum (0) and disables Tailored Experiences & Advertising ID.",
                Category = TweakCategory.TelemetryAndPrivacy,
                Risk = RiskLevel.Safe,
                MinimumPreset = PresetTier.Safe,
                TargetOptimizedState = "0",
                InspectCurrentState = () => SystemHelpers.ReadRegString(RegistryHive.LocalMachine, @"SOFTWARE\Policies\Microsoft\Windows\DataCollection", "AllowTelemetry"),
                Apply = _ =>
                {
                    SystemHelpers.WriteRegDword(RegistryHive.LocalMachine, @"SOFTWARE\Policies\Microsoft\Windows\DataCollection", "AllowTelemetry", 0);
                    SystemHelpers.WriteRegDword(RegistryHive.CurrentUser, @"Software\Microsoft\Windows\CurrentVersion\Privacy", "TailoredExperiencesWithDiagnosticDataEnabled", 0);
                    SystemHelpers.WriteRegDword(RegistryHive.CurrentUser, @"Software\Microsoft\Windows\CurrentVersion\AdvertisingInfo", "Enabled", 0);
                    return "Set AllowTelemetry=0, disabled Tailored Experiences and Advertising ID";
                },
                Revert = prev =>
                {
                    SystemHelpers.RestoreRegDwordOrDelete(RegistryHive.LocalMachine, @"SOFTWARE\Policies\Microsoft\Windows\DataCollection", "AllowTelemetry", prev);
                    SystemHelpers.DeleteRegValue(RegistryHive.CurrentUser, @"Software\Microsoft\Windows\CurrentVersion\Privacy", "TailoredExperiencesWithDiagnosticDataEnabled");
                    SystemHelpers.WriteRegDword(RegistryHive.CurrentUser, @"Software\Microsoft\Windows\CurrentVersion\AdvertisingInfo", "Enabled", 1);
                    return "Restored telemetry settings";
                }
            },
            new TweakDefinition
            {
                Id = "tele_start_settings_ads",
                Name = "Disable Start Menu, Settings & Lockscreen Ads",
                Description = "Stops Windows from showing promoted apps, tips, Spotlight suggestions, and Bing web results in Start.",
                Category = TweakCategory.TelemetryAndPrivacy,
                Risk = RiskLevel.Safe,
                MinimumPreset = PresetTier.Safe,
                TargetOptimizedState = "0",
                InspectCurrentState = () => SystemHelpers.ReadRegString(RegistryHive.CurrentUser, @"Software\Microsoft\Windows\CurrentVersion\Explorer\Advanced", "Start_IrisRecommendations"),
                Apply = _ =>
                {
                    const string cdm = @"Software\Microsoft\Windows\CurrentVersion\ContentDeliveryManager";
                    SystemHelpers.WriteRegDword(RegistryHive.CurrentUser, @"Software\Microsoft\Windows\CurrentVersion\Explorer\Advanced", "Start_IrisRecommendations", 0);
                    SystemHelpers.WriteRegDword(RegistryHive.CurrentUser, cdm, "SubscribedContent-338388Enabled", 0);
                    SystemHelpers.WriteRegDword(RegistryHive.CurrentUser, cdm, "SubscribedContent-338389Enabled", 0);
                    SystemHelpers.WriteRegDword(RegistryHive.CurrentUser, cdm, "SubscribedContent-353694Enabled", 0);
                    SystemHelpers.WriteRegDword(RegistryHive.CurrentUser, cdm, "SubscribedContent-353696Enabled", 0);
                    SystemHelpers.WriteRegDword(RegistryHive.CurrentUser, cdm, "SystemPaneSuggestionsEnabled", 0);
                    SystemHelpers.WriteRegDword(RegistryHive.CurrentUser, cdm, "SoftLandingEnabled", 0);
                    SystemHelpers.WriteRegDword(RegistryHive.CurrentUser, @"Software\Policies\Microsoft\Windows\Explorer", "DisableSearchBoxSuggestions", 1);
                    return "Disabled Start recommendations, ContentDelivery ads, and Search web suggestions";
                },
                Revert = prev =>
                {
                    SystemHelpers.RestoreRegDwordOrDelete(RegistryHive.CurrentUser, @"Software\Microsoft\Windows\CurrentVersion\Explorer\Advanced", "Start_IrisRecommendations", prev);
                    SystemHelpers.DeleteRegValue(RegistryHive.CurrentUser, @"Software\Policies\Microsoft\Windows\Explorer", "DisableSearchBoxSuggestions");
                    return "Restored Start & Search suggestions";
                }
            },
            RegDwordTweak(
                "tele_disable_recall",
                "Disable Windows Recall & AI Data Analysis",
                "Prevents Windows Recall snapshot capture and AI content analysis via policy.",
                TweakCategory.TelemetryAndPrivacy,
                RiskLevel.Safe,
                PresetTier.Safe,
                RegistryHive.LocalMachine,
                @"SOFTWARE\Policies\Microsoft\Windows\WindowsAI",
                "DisableAIDataAnalysis",
                1),
            new TweakDefinition
            {
                Id = "tele_scheduled_tasks",
                Name = "Disable Windows Telemetry Scheduled Tasks",
                Description = "Disables Compatibility Appraiser, ProgramDataUpdater, Consolidator, and UsbCeip background tasks.",
                Category = TweakCategory.TelemetryAndPrivacy,
                Risk = RiskLevel.Safe,
                MinimumPreset = PresetTier.Balanced,
                TargetOptimizedState = "Disabled",
                InspectCurrentState = () => SystemHelpers.GetScheduledTaskState(@"\Microsoft\Windows\Application Experience\", "Microsoft Compatibility Appraiser"),
                Apply = _ =>
                {
                    SystemHelpers.SetScheduledTaskEnabled(@"\Microsoft\Windows\Application Experience\", "Microsoft Compatibility Appraiser", false);
                    SystemHelpers.SetScheduledTaskEnabled(@"\Microsoft\Windows\Application Experience\", "ProgramDataUpdater", false);
                    SystemHelpers.SetScheduledTaskEnabled(@"\Microsoft\Windows\Customer Experience Improvement Program\", "Consolidator", false);
                    SystemHelpers.SetScheduledTaskEnabled(@"\Microsoft\Windows\Customer Experience Improvement Program\", "UsbCeip", false);
                    return "Disabled 4 telemetry scheduled tasks";
                },
                Revert = _ =>
                {
                    SystemHelpers.SetScheduledTaskEnabled(@"\Microsoft\Windows\Application Experience\", "Microsoft Compatibility Appraiser", true);
                    SystemHelpers.SetScheduledTaskEnabled(@"\Microsoft\Windows\Application Experience\", "ProgramDataUpdater", true);
                    SystemHelpers.SetScheduledTaskEnabled(@"\Microsoft\Windows\Customer Experience Improvement Program\", "Consolidator", true);
                    SystemHelpers.SetScheduledTaskEnabled(@"\Microsoft\Windows\Customer Experience Improvement Program\", "UsbCeip", true);
                    return "Re-enabled telemetry scheduled tasks";
                }
            },

            // ================= 3. SERVICES & STARTUP =================
            ServiceTweak(
                "svc_diagtrack",
                "Disable DiagTrack Telemetry Service",
                "Stops Connected User Experiences and Telemetry service from running continuously.",
                TweakCategory.ServicesAndStartup,
                RiskLevel.Safe,
                PresetTier.Safe,
                "DiagTrack",
                "Disabled"),
            ServiceTweak(
                "svc_dmwappush",
                "Disable WAP Push Telemetry Routing Service",
                "Disables dmwappushservice diagnostic routing daemon.",
                TweakCategory.ServicesAndStartup,
                RiskLevel.Safe,
                PresetTier.Balanced,
                "dmwappushservice",
                "Disabled"),
            ServiceTweak(
                "svc_maps_broker",
                "Disable Downloaded Maps Manager (MapsBroker)",
                "Sets MapsBroker to Manual so it doesn't stay resident when offline maps aren't used.",
                TweakCategory.ServicesAndStartup,
                RiskLevel.Safe,
                PresetTier.Balanced,
                "MapsBroker",
                "Manual"),
            ServiceTweak(
                "svc_remote_registry",
                "Disable Remote Registry Service",
                "Hardens security and saves overhead by disabling remote registry access.",
                TweakCategory.ServicesAndStartup,
                RiskLevel.Safe,
                PresetTier.Safe,
                "RemoteRegistry",
                "Disabled"),
            ServiceTweak(
                "svc_spooler",
                "Set Print Spooler to Manual",
                "Prevents Print Spooler from running idle if you never print from this PC.",
                TweakCategory.ServicesAndStartup,
                RiskLevel.Aggressive,
                PresetTier.Aggressive,
                "Spooler",
                "Manual",
                guardrail: hw => hw.HasPrinters ? "Installed printer(s) detected — keep Print Spooler enabled if you print!" : null),

            // ================= 4. UI SNAPPINESS & EXPLORER =================
            new TweakDefinition
            {
                Id = "ui_classic_context_menu",
                Name = "Restore Classic Full Right-Click Context Menu",
                Description = "Eliminates the extra 'Show more options' click in Windows 11 File Explorer.",
                Category = TweakCategory.UiAndExplorer,
                Risk = RiskLevel.Safe,
                MinimumPreset = PresetTier.Safe,
                TargetOptimizedState = "Enabled",
                InspectCurrentState = () => SystemHelpers.RegKeyExists(RegistryHive.CurrentUser, @"Software\Classes\CLSID\{86ca1aa0-34aa-4e8b-a509-50c905bae2a2}\InprocServer32")
                    ? "Enabled" : "Win11 Default",
                Apply = _ =>
                {
                    SystemHelpers.CreateEmptyRegKey(RegistryHive.CurrentUser, @"Software\Classes\CLSID\{86ca1aa0-34aa-4e8b-a509-50c905bae2a2}\InprocServer32");
                    return "Enabled classic context menu (restart Explorer to view)";
                },
                Revert = _ =>
                {
                    SystemHelpers.DeleteRegKeyTree(RegistryHive.CurrentUser, @"Software\Classes\CLSID\{86ca1aa0-34aa-4e8b-a509-50c905bae2a2}");
                    return "Restored Windows 11 default context menu";
                }
            },
            new TweakDefinition
            {
                Id = "ui_snappy_menus",
                Name = "Snappier Menus & Disable Taskbar Animations",
                Description = "Lowers MenuShowDelay from 400ms to 50ms and disables sluggish taskbar slide animations.",
                Category = TweakCategory.UiAndExplorer,
                Risk = RiskLevel.Safe,
                MinimumPreset = PresetTier.Safe,
                TargetOptimizedState = "50",
                InspectCurrentState = () => SystemHelpers.ReadRegString(RegistryHive.CurrentUser, @"Control Panel\Desktop", "MenuShowDelay"),
                Apply = _ =>
                {
                    SystemHelpers.WriteRegString(RegistryHive.CurrentUser, @"Control Panel\Desktop", "MenuShowDelay", "50");
                    SystemHelpers.WriteRegDword(RegistryHive.CurrentUser, @"Software\Microsoft\Windows\CurrentVersion\Explorer\Advanced", "TaskbarAnimations", 0);
                    return "Set MenuShowDelay=50ms and disabled TaskbarAnimations";
                },
                Revert = prev =>
                {
                    SystemHelpers.RestoreRegStringOrDelete(RegistryHive.CurrentUser, @"Control Panel\Desktop", "MenuShowDelay", prev == "Unset" ? "400" : prev);
                    SystemHelpers.WriteRegDword(RegistryHive.CurrentUser, @"Software\Microsoft\Windows\CurrentVersion\Explorer\Advanced", "TaskbarAnimations", 1);
                    return "Restored menu delay & animations";
                }
            },
            RegDwordTweak(
                "ui_disable_transparency",
                "Disable Acrylic/Transparency Blur Effects",
                "Reduces DWM GPU composition overhead for noticeably smoother window dragging and lower latency.",
                TweakCategory.UiAndExplorer,
                RiskLevel.Safe,
                PresetTier.Balanced,
                RegistryHive.CurrentUser,
                @"Software\Microsoft\Windows\CurrentVersion\Themes\Personalize",
                "EnableTransparency",
                0),
            new TweakDefinition
            {
                Id = "ui_explorer_clean",
                Name = "Clean File Explorer (This PC, Extensions, No Ads)",
                Description = "Opens Explorer directly to 'This PC', shows file extensions, and hides OneDrive sync provider ads.",
                Category = TweakCategory.UiAndExplorer,
                Risk = RiskLevel.Safe,
                MinimumPreset = PresetTier.Safe,
                TargetOptimizedState = "1",
                InspectCurrentState = () => SystemHelpers.ReadRegString(RegistryHive.CurrentUser, @"Software\Microsoft\Windows\CurrentVersion\Explorer\Advanced", "LaunchTo"),
                Apply = _ =>
                {
                    const string adv = @"Software\Microsoft\Windows\CurrentVersion\Explorer\Advanced";
                    SystemHelpers.WriteRegDword(RegistryHive.CurrentUser, adv, "LaunchTo", 1);
                    SystemHelpers.WriteRegDword(RegistryHive.CurrentUser, adv, "HideFileExt", 0);
                    SystemHelpers.WriteRegDword(RegistryHive.CurrentUser, adv, "ShowSyncProviderNotifications", 0);
                    return "Configured Explorer LaunchTo=This PC, Show Extensions, No Sync Ads";
                },
                Revert = prev =>
                {
                    const string adv = @"Software\Microsoft\Windows\CurrentVersion\Explorer\Advanced";
                    SystemHelpers.RestoreRegDwordOrDelete(RegistryHive.CurrentUser, adv, "LaunchTo", prev);
                    SystemHelpers.WriteRegDword(RegistryHive.CurrentUser, adv, "ShowSyncProviderNotifications", 1);
                    return "Restored Explorer defaults";
                }
            },

            RegDwordTweak(
                "ui_taskbar_left_align",
                "Align Taskbar Icons to Left",
                "Moves Windows 11 Start & taskbar icons to the classic left edge instead of centered.",
                TweakCategory.UiAndExplorer,
                RiskLevel.Safe,
                PresetTier.Aggressive,
                RegistryHive.CurrentUser,
                @"Software\Microsoft\Windows\CurrentVersion\Explorer\Advanced",
                "TaskbarAl",
                0),
            RegDwordTweak(
                "ui_show_hidden_files",
                "Show Hidden Files & Folders in Explorer",
                "Displays hidden system/config files cleanly in File Explorer.",
                TweakCategory.UiAndExplorer,
                RiskLevel.Safe,
                PresetTier.Balanced,
                RegistryHive.CurrentUser,
                @"Software\Microsoft\Windows\CurrentVersion\Explorer\Advanced",
                "Hidden",
                1),
            new TweakDefinition
            {
                Id = "ui_dark_mode_os",
                Name = "Enable Windows 11 System & App Dark Mode",
                Description = "Sets both Windows shell and apps to Dark theme for lower OLED/backlight power and eye comfort.",
                Category = TweakCategory.UiAndExplorer,
                Risk = RiskLevel.Safe,
                MinimumPreset = PresetTier.Safe,
                TargetOptimizedState = "0",
                InspectCurrentState = () => SystemHelpers.ReadRegString(RegistryHive.CurrentUser, @"Software\Microsoft\Windows\CurrentVersion\Themes\Personalize", "AppsUseLightTheme"),
                Apply = _ =>
                {
                    const string p = @"Software\Microsoft\Windows\CurrentVersion\Themes\Personalize";
                    SystemHelpers.WriteRegDword(RegistryHive.CurrentUser, p, "AppsUseLightTheme", 0);
                    SystemHelpers.WriteRegDword(RegistryHive.CurrentUser, p, "SystemUsesLightTheme", 0);
                    return "Enabled Windows 11 Dark Mode";
                },
                Revert = prev =>
                {
                    const string p = @"Software\Microsoft\Windows\CurrentVersion\Themes\Personalize";
                    SystemHelpers.RestoreRegDwordOrDelete(RegistryHive.CurrentUser, p, "AppsUseLightTheme", prev);
                    SystemHelpers.RestoreRegDwordOrDelete(RegistryHive.CurrentUser, p, "SystemUsesLightTheme", prev);
                    return "Restored theme mode";
                }
            },

            // ================= 5. PERFORMANCE, POWER & MEMORY =================
            new TweakDefinition
            {
                Id = "perf_high_power_plan",
                Name = "Activate High / Ultimate Performance Power Plan",
                Description = "Switches Windows power plan to High Performance (or Ultimate Performance) to eliminate CPU ramp-up lag.",
                Category = TweakCategory.PerformanceAndPower,
                Risk = RiskLevel.Moderate,
                MinimumPreset = PresetTier.Balanced,
                TargetOptimizedState = "High Performance",
                GuardrailCheck = hw => hw.HasBattery ? "Laptop battery detected — High/Ultimate Performance reduces battery life when unplugged." : null,
                InspectCurrentState = () =>
                {
                    var (_, stdout, _) = SystemHelpers.RunProcess("powercfg.exe", "/getactivescheme", 5000);
                    if (stdout.Contains("8c5e7fda-e8bf-4a96-9a85-a6e23a8c635c", StringComparison.OrdinalIgnoreCase) ||
                        stdout.Contains("e9a42b02-d5df-448d-aa00-03f14749eb61", StringComparison.OrdinalIgnoreCase) ||
                        stdout.Contains("High performance", StringComparison.OrdinalIgnoreCase) ||
                        stdout.Contains("Ultimate Performance", StringComparison.OrdinalIgnoreCase))
                        return "High Performance";
                    var overlay = SystemHelpers.ReadRegString(RegistryHive.LocalMachine, @"SYSTEM\CurrentControlSet\Control\Power\User\PowerSchemes", "ActiveOverlayAcPowerScheme");
                    if (overlay.Equals("ded574b5-45a0-4f42-8737-46345c09c238", StringComparison.OrdinalIgnoreCase))
                        return "High Performance";
                    return "Balanced/Other";
                },
                Apply = _ =>
                {
                    var (c1, _, _) = SystemHelpers.RunProcess("powercfg.exe", "/setactive 8c5e7fda-e8bf-4a96-9a85-a6e23a8c635c", 5000);
                    if (c1 == 0)
                        return "Activated High Performance power scheme";

                    var (c2, dupOut, _) = SystemHelpers.RunProcess("powercfg.exe", "/duplicatescheme 8c5e7fda-e8bf-4a96-9a85-a6e23a8c635c", 5000);
                    if (c2 == 0)
                    {
                        var match = System.Text.RegularExpressions.Regex.Match(dupOut, @"[0-9a-fA-F]{8}-[0-9a-fA-F]{4}-[0-9a-fA-F]{4}-[0-9a-fA-F]{4}-[0-9a-fA-F]{12}");
                        if (match.Success)
                        {
                            var (c3, _, _) = SystemHelpers.RunProcess("powercfg.exe", $"/setactive {match.Value}", 5000);
                            if (c3 == 0)
                                return $"Duplicated & activated High Performance ({match.Value})";
                        }
                    }

                    // Modern Standby (S0ix) fallback: Windows 11 Best Performance power overlay
                    SystemHelpers.WriteRegString(RegistryHive.LocalMachine, @"SYSTEM\CurrentControlSet\Control\Power\User\PowerSchemes", "ActiveOverlayAcPowerScheme", "ded574b5-45a0-4f42-8737-46345c09c238");
                    SystemHelpers.WriteRegString(RegistryHive.LocalMachine, @"SYSTEM\CurrentControlSet\Control\Power\User\PowerSchemes", "ActiveOverlayDcPowerScheme", "ded574b5-45a0-4f42-8737-46345c09c238");
                    return "Set Windows 11 Modern Standby Best Performance overlay";
                },
                Revert = _ =>
                {
                    SystemHelpers.RunProcess("powercfg.exe", "/setactive 381b4222-f694-41f0-9685-ff5bb260df2e", 5000);
                    SystemHelpers.DeleteRegValue(RegistryHive.LocalMachine, @"SYSTEM\CurrentControlSet\Control\Power\User\PowerSchemes", "ActiveOverlayAcPowerScheme");
                    SystemHelpers.DeleteRegValue(RegistryHive.LocalMachine, @"SYSTEM\CurrentControlSet\Control\Power\User\PowerSchemes", "ActiveOverlayDcPowerScheme");
                    return "Restored Balanced power scheme";
                }
            },
            RegDwordTweak(
                "perf_disable_power_throttling",
                "Disable Windows Power Throttling",
                "Prevents Windows from artificially downclocking background/foreground threads via PowerThrottlingOff.",
                TweakCategory.PerformanceAndPower,
                RiskLevel.Moderate,
                PresetTier.Balanced,
                RegistryHive.LocalMachine,
                @"SYSTEM\CurrentControlSet\Control\Power\PowerThrottling",
                "PowerThrottlingOff",
                1,
                requiresReboot: true,
                guardrail: hw => hw.HasBattery ? "Laptop battery detected — disabling power throttling can increase fan noise & battery drain." : null),
            RegDwordTweak(
                "perf_disable_fast_startup",
                "Disable Fast Startup (Clean Kernel Boot)",
                "Disables hybrid hibernation shutdown (HiberbootEnabled=0) so reboots/shutdowns clear stale drivers & uptime cleanly.",
                TweakCategory.PerformanceAndPower,
                risk: RiskLevel.Safe,
                minPreset: PresetTier.Balanced,
                hive: RegistryHive.LocalMachine,
                subKey: @"SYSTEM\CurrentControlSet\Control\Session Manager\Power",
                valueName: "HiberbootEnabled",
                targetValue: 0),
            new TweakDefinition
            {
                Id = "perf_disable_hibernation",
                Name = "Disable Hibernation (Reclaim hiberfil.sys GB)",
                Description = "Disables Windows hibernation and deletes hiberfil.sys to immediately reclaim 4–16 GB of SSD space.",
                Category = TweakCategory.PerformanceAndPower,
                Risk = RiskLevel.Aggressive,
                MinimumPreset = PresetTier.Aggressive,
                TargetOptimizedState = "Disabled",
                GuardrailCheck = hw => hw.HasBattery ? "Laptop battery detected — disabling hibernation prevents deep-sleep hibernate when battery runs low." : null,
                InspectCurrentState = () => File.Exists(@"C:\hiberfil.sys") ? "Enabled" : "Disabled",
                Apply = _ =>
                {
                    var (c, outp, errp) = SystemHelpers.RunProcess("powercfg.exe", "/hibernate off", 10000);
                    if (c != 0) throw new InvalidOperationException($"powercfg /hibernate off failed: {outp} {errp}");
                    return "Disabled hibernation & removed hiberfil.sys";
                },
                Revert = _ =>
                {
                    SystemHelpers.RunProcess("powercfg.exe", "/hibernate on", 10000);
                    return "Re-enabled hibernation";
                }
            },

            // ================= 6. NETWORK & DNS =================
            new TweakDefinition
            {
                Id = "net_cloudflare_dns",
                Name = "Set Cloudflare 1.1.1.1 Low-Latency DNS on Active Adapter",
                Description = "Configures IPv4 DNS to 1.1.1.1 / 1.0.0.1 on the primary active network interface for faster lookups.",
                Category = TweakCategory.NetworkAndDns,
                Risk = RiskLevel.Moderate,
                MinimumPreset = PresetTier.Balanced,
                TargetOptimizedState = "1.1.1.1",
                InspectCurrentState = () =>
                {
                    var (_, stdout, _) = SystemHelpers.RunPowerShell("(Get-DnsClientServerAddress -AddressFamily IPv4 | Where-Object { $_.ServerAddresses -contains '1.1.1.1' }).Count", 8000);
                    return int.TryParse(stdout.Trim(), out var c) && c > 0 ? "1.1.1.1" : "ISP/DHCP";
                },
                Apply = _ =>
                {
                    var script = @"
$ifaces = Get-NetAdapter | Where-Object { $_.Status -eq 'Up' -and $_.HardwareInterface -eq $true }
foreach ($i in $ifaces) {
    Set-DnsClientServerAddress -InterfaceIndex $i.ifIndex -ServerAddresses ('1.1.1.1','1.0.0.1')
}
Clear-DnsClientCache
Write-Output ""Set 1.1.1.1 DNS on $($ifaces.Count) adapter(s)""";
                    var (_, stdout, _) = SystemHelpers.RunPowerShell(script, 15000);
                    return stdout.Trim();
                },
                Revert = _ =>
                {
                    var script = @"
$ifaces = Get-NetAdapter | Where-Object { $_.Status -eq 'Up' -and $_.HardwareInterface -eq $true }
foreach ($i in $ifaces) {
    Set-DnsClientServerAddress -InterfaceIndex $i.ifIndex -ResetServerAddresses
}
Clear-DnsClientCache";
                    SystemHelpers.RunPowerShell(script, 15000);
                    return "Reset DNS to DHCP automatic";
                }
            },
            RegDwordTweak(
                "net_disable_p2p_delivery",
                "Disable Windows Update P2P Bandwidth Sharing",
                "Stops Delivery Optimization from uploading Windows Update chunks to other PCs on the internet.",
                TweakCategory.NetworkAndDns,
                RiskLevel.Safe,
                PresetTier.Safe,
                RegistryHive.LocalMachine,
                @"SOFTWARE\Policies\Microsoft\Windows\DeliveryOptimization",
                "DODownloadMode",
                0),
            RegDwordTweak(
                "net_disable_throttling_index",
                "Remove Network Throttling Index Limit",
                "Sets NetworkThrottlingIndex to 0xFFFFFFFF (-1) to stop Windows from throttling non-multimedia network packets.",
                TweakCategory.NetworkAndDns,
                RiskLevel.Moderate,
                PresetTier.Aggressive,
                RegistryHive.LocalMachine,
                @"SOFTWARE\Microsoft\Windows NT\CurrentVersion\Multimedia\SystemProfile",
                "NetworkThrottlingIndex",
                unchecked((int)0xFFFFFFFF)),

            // ================= 7. INPUT, GPU & GAMING LATENCY =================
            new TweakDefinition
            {
                Id = "gpu_raw_mouse",
                Name = "Disable Mouse Acceleration (1:1 Raw Input)",
                Description = "Turns off 'Enhance pointer precision' so mouse movement maps 1:1 without acceleration curve.",
                Category = TweakCategory.InputAndGaming,
                Risk = RiskLevel.Safe,
                MinimumPreset = PresetTier.Balanced,
                TargetOptimizedState = "0",
                InspectCurrentState = () => SystemHelpers.ReadRegString(RegistryHive.CurrentUser, @"Control Panel\Mouse", "MouseSpeed"),
                Apply = _ =>
                {
                    SystemHelpers.WriteRegString(RegistryHive.CurrentUser, @"Control Panel\Mouse", "MouseSpeed", "0");
                    SystemHelpers.WriteRegString(RegistryHive.CurrentUser, @"Control Panel\Mouse", "MouseThreshold1", "0");
                    SystemHelpers.WriteRegString(RegistryHive.CurrentUser, @"Control Panel\Mouse", "MouseThreshold2", "0");
                    return "Disabled mouse acceleration";
                },
                Revert = prev =>
                {
                    SystemHelpers.RestoreRegStringOrDelete(RegistryHive.CurrentUser, @"Control Panel\Mouse", "MouseSpeed", prev == "Unset" ? "1" : prev);
                    SystemHelpers.WriteRegString(RegistryHive.CurrentUser, @"Control Panel\Mouse", "MouseThreshold1", "6");
                    SystemHelpers.WriteRegString(RegistryHive.CurrentUser, @"Control Panel\Mouse", "MouseThreshold2", "10");
                    return "Restored default mouse curve";
                }
            },
            new TweakDefinition
            {
                Id = "gpu_disable_gamedvr",
                Name = "Disable Background Game DVR Recording",
                Description = "Stops Windows from silently buffering background gameplay video, saving GPU encode & RAM.",
                Category = TweakCategory.InputAndGaming,
                Risk = RiskLevel.Safe,
                MinimumPreset = PresetTier.Safe,
                TargetOptimizedState = "0",
                InspectCurrentState = () => SystemHelpers.ReadRegString(RegistryHive.CurrentUser, @"System\GameConfigStore", "GameDVR_Enabled"),
                Apply = _ =>
                {
                    SystemHelpers.WriteRegDword(RegistryHive.CurrentUser, @"System\GameConfigStore", "GameDVR_Enabled", 0);
                    SystemHelpers.WriteRegDword(RegistryHive.CurrentUser, @"Software\Microsoft\Windows\CurrentVersion\GameDVR", "AppCaptureEnabled", 0);
                    SystemHelpers.WriteRegDword(RegistryHive.LocalMachine, @"SOFTWARE\Policies\Microsoft\Windows\GameDVR", "AllowGameDVR", 0);
                    return "Disabled Game DVR background capture";
                },
                Revert = prev =>
                {
                    SystemHelpers.RestoreRegDwordOrDelete(RegistryHive.CurrentUser, @"System\GameConfigStore", "GameDVR_Enabled", prev);
                    SystemHelpers.DeleteRegValue(RegistryHive.LocalMachine, @"SOFTWARE\Policies\Microsoft\Windows\GameDVR", "AllowGameDVR");
                    return "Restored Game DVR setting";
                }
            },
            RegDwordTweak(
                "gpu_enable_hags",
                "Enable Hardware-Accelerated GPU Scheduling (HAGS)",
                "Allows modern WDDM 2.7+ GPUs to manage their own VRAM scheduling queue for lower render latency.",
                TweakCategory.InputAndGaming,
                RiskLevel.Moderate,
                PresetTier.Balanced,
                RegistryHive.LocalMachine,
                @"SYSTEM\CurrentControlSet\Control\GraphicsDrivers",
                "HwSchMode",
                2,
                requiresReboot: true),
            RegDwordTweak(
                "gpu_mmcss_responsiveness",
                "Optimize MMCSS Multimedia System Responsiveness",
                "Sets SystemResponsiveness=10 so foreground interactive/gaming threads receive higher CPU priority.",
                TweakCategory.InputAndGaming,
                RiskLevel.Moderate,
                PresetTier.Aggressive,
                RegistryHive.LocalMachine,
                @"SOFTWARE\Microsoft\Windows NT\CurrentVersion\Multimedia\SystemProfile",
                "SystemResponsiveness",
                10),

            // ================= 8. STORAGE & NTFS SPEED =================
            new TweakDefinition
            {
                Id = "ntfs_disable_last_access",
                Name = "Disable NTFS Last-Access Timestamp Writes",
                Description = "Stops NTFS from writing metadata updates every time files are read, reducing SSD wear & IOPS.",
                Category = TweakCategory.StorageAndNtfs,
                Risk = RiskLevel.Safe,
                MinimumPreset = PresetTier.Safe,
                RequiresReboot = true,
                TargetOptimizedState = "1",
                InspectCurrentState = () =>
                {
                    var (_, stdout, _) = SystemHelpers.RunProcess("fsutil.exe", "behavior query disablelastaccess", 5000);
                    return stdout.Contains("= 1") || stdout.Contains("= 3") ? "1" : "0";
                },
                Apply = _ =>
                {
                    var (c, outp, errp) = SystemHelpers.RunProcess("fsutil.exe", "behavior set disablelastaccess 1", 5000);
                    if (c != 0) throw new InvalidOperationException($"fsutil failed (exit={c}): {outp} {errp}");
                    return "Set NTFS DisableLastAccess = 1";
                },
                Revert = _ =>
                {
                    SystemHelpers.RunProcess("fsutil.exe", "behavior set disablelastaccess 0", 5000);
                    return "Restored NTFS DisableLastAccess = 0";
                }
            },
            new TweakDefinition
            {
                Id = "ntfs_disable_8dot3",
                Name = "Disable Legacy 8.3 Short Filename Generation",
                Description = "Speeds up directory creation & enumeration on large folders by skipping MS-DOS 8.3 names.",
                Category = TweakCategory.StorageAndNtfs,
                Risk = RiskLevel.Safe,
                MinimumPreset = PresetTier.Balanced,
                RequiresReboot = true,
                TargetOptimizedState = "1",
                InspectCurrentState = () =>
                {
                    var reg = SystemHelpers.ReadRegString(
                        RegistryHive.LocalMachine,
                        @"SYSTEM\CurrentControlSet\Control\FileSystem",
                        "NtfsDisable8dot3NameCreation");
                    if (reg == "1") return "1";
                    var (_, stdout, _) = SystemHelpers.RunProcess("fsutil.exe", "behavior query disable8dot3", 5000);
                    return (stdout.Contains("is: 1", StringComparison.OrdinalIgnoreCase) ||
                            stdout.Contains("= 1", StringComparison.OrdinalIgnoreCase)) ? "1" : (reg == "Unset" ? "0" : reg);
                },
                Apply = _ =>
                {
                    var (c, outp, errp) = SystemHelpers.RunProcess("fsutil.exe", "behavior set disable8dot3 1", 5000);
                    if (c != 0) throw new InvalidOperationException($"fsutil failed (exit={c}): {outp} {errp}");
                    SystemHelpers.WriteRegDword(
                        RegistryHive.LocalMachine,
                        @"SYSTEM\CurrentControlSet\Control\FileSystem",
                        "NtfsDisable8dot3NameCreation",
                        1);
                    return "Disabled NTFS 8.3 short name generation";
                },
                Revert = _ =>
                {
                    SystemHelpers.RunProcess("fsutil.exe", "behavior set disable8dot3 0", 5000);
                    return "Restored NTFS 8.3 behavior";
                }
            },
            ServiceTweak(
                "ntfs_wsearch_manual",
                "Set Windows Search Indexer (WSearch) to Manual",
                "Stops background disk indexing when not needed (Start Menu still searches apps, though deep file-content search slows down).",
                TweakCategory.StorageAndNtfs,
                RiskLevel.Aggressive,
                PresetTier.Aggressive,
                "WSearch",
                "Manual",
                guardrail: hw => hw.IsSsdOsDrive ? "SSD detected — disabling WSearch saves background writes, though Outlook/file-content search will be unindexed." : null),

            // ================= 9. WINDOWS UPDATE & SECURITY =================
            new TweakDefinition
            {
                Id = "wu_prevent_auto_reboot",
                Name = "Prevent Forced Windows Update Auto-Reboot",
                Description = "Blocks Windows Update from automatically restarting your PC while a user is logged on.",
                Category = TweakCategory.WindowsUpdateAndSecurity,
                Risk = RiskLevel.Safe,
                MinimumPreset = PresetTier.Safe,
                TargetOptimizedState = "1",
                InspectCurrentState = () => SystemHelpers.ReadRegString(RegistryHive.LocalMachine, @"SOFTWARE\Policies\Microsoft\Windows\WindowsUpdate\AU", "NoAutoRebootWithLoggedOnUsers"),
                Apply = _ =>
                {
                    SystemHelpers.WriteRegDword(RegistryHive.LocalMachine, @"SOFTWARE\Policies\Microsoft\Windows\WindowsUpdate\AU", "NoAutoRebootWithLoggedOnUsers", 1);
                    return "Enabled NoAutoRebootWithLoggedOnUsers=1";
                },
                Revert = prev =>
                {
                    SystemHelpers.RestoreRegDwordOrDelete(RegistryHive.LocalMachine, @"SOFTWARE\Policies\Microsoft\Windows\WindowsUpdate\AU", "NoAutoRebootWithLoggedOnUsers", prev);
                    return "Restored auto-reboot policy";
                }
            },
            RegDwordTweak(
                "wu_exclude_drivers",
                "Exclude Automatic Driver Updates via Windows Update",
                "Prevents Windows Update from overwriting carefully installed GPU/chipset drivers.",
                TweakCategory.WindowsUpdateAndSecurity,
                RiskLevel.Moderate,
                PresetTier.Balanced,
                RegistryHive.LocalMachine,
                @"SOFTWARE\Policies\Microsoft\Windows\WindowsUpdate",
                "ExcludeWUDriversInQualityUpdate",
                1),
            new TweakDefinition
            {
                Id = "expert_disable_smartscreen",
                Name = "[EXPERT] Disable SmartScreen App & File Filter",
                Description = "Disables SmartScreen policy, Explorer SmartScreen filter, and Web Content Evaluation checks on downloaded executables.",
                Category = TweakCategory.WindowsUpdateAndSecurity,
                Risk = RiskLevel.ExpertPermanent,
                MinimumPreset = PresetTier.ExpertPermanent,
                IsReversible = true,
                TargetOptimizedState = "0",
                GuardrailCheck = _ => "EXPERT: Disabling SmartScreen removes cloud warnings for unknown/malicious downloads.",
                InspectCurrentState = () => SystemHelpers.ReadRegString(RegistryHive.LocalMachine, @"SOFTWARE\Policies\Microsoft\Windows\System", "EnableSmartScreen"),
                Apply = _ =>
                {
                    SystemHelpers.WriteRegDword(RegistryHive.LocalMachine, @"SOFTWARE\Policies\Microsoft\Windows\System", "EnableSmartScreen", 0);
                    SystemHelpers.WriteRegString(RegistryHive.LocalMachine, @"SOFTWARE\Microsoft\Windows\CurrentVersion\Explorer", "SmartScreenEnabled", "Off");
                    SystemHelpers.WriteRegDword(RegistryHive.CurrentUser, @"Software\Microsoft\Windows\CurrentVersion\AppHost", "EnableWebContentEvaluation", 0);
                    return "Disabled SmartScreen policy, Explorer filter, and AppHost Web Evaluation";
                },
                Revert = prev =>
                {
                    SystemHelpers.RestoreRegDwordOrDelete(RegistryHive.LocalMachine, @"SOFTWARE\Policies\Microsoft\Windows\System", "EnableSmartScreen", prev);
                    SystemHelpers.WriteRegString(RegistryHive.LocalMachine, @"SOFTWARE\Microsoft\Windows\CurrentVersion\Explorer", "SmartScreenEnabled", "Warn");
                    SystemHelpers.WriteRegDword(RegistryHive.CurrentUser, @"Software\Microsoft\Windows\CurrentVersion\AppHost", "EnableWebContentEvaluation", 1);
                    return "Re-enabled SmartScreen filters";
                }
            },
            new TweakDefinition
            {
                Id = "expert_disable_defender_policy",
                Name = "[EXPERT] Disable Windows Defender AntiSpyware Policy",
                Description = "Disables Defender AntiSpyware & Real-Time Monitoring policy (requires turning OFF Tamper Protection in Windows Security first).",
                Category = TweakCategory.WindowsUpdateAndSecurity,
                Risk = RiskLevel.ExpertPermanent,
                MinimumPreset = PresetTier.ExpertPermanent,
                RequiresReboot = true,
                TargetOptimizedState = "1",
                GuardrailCheck = _ => SystemHelpers.IsDefenderTamperProtected(allowPowerShell: false)
                    ? "TAMPER PROTECTION IS ON: Open Windows Security -> Virus & threat protection -> Manage settings -> turn OFF 'Tamper Protection' first."
                    : "EXPERT: Ensure Tamper Protection is OFF in Windows Security before applying. Leaves PC without real-time AV.",
                InspectCurrentState = () => SystemHelpers.ReadRegString(RegistryHive.LocalMachine, @"SOFTWARE\Policies\Microsoft\Windows Defender", "DisableAntiSpyware"),
                Apply = _ =>
                {
                    if (SystemHelpers.IsDefenderTamperProtected())
                        throw new InvalidOperationException("Tamper Protection is ON. Open Windows Security -> Virus & threat protection -> Manage settings -> turn OFF 'Tamper Protection' first, then retry.");

                    SystemHelpers.WriteRegDword(RegistryHive.LocalMachine, @"SOFTWARE\Policies\Microsoft\Windows Defender", "DisableAntiSpyware", 1);
                    SystemHelpers.WriteRegDword(RegistryHive.LocalMachine, @"SOFTWARE\Policies\Microsoft\Windows Defender\Real-Time Protection", "DisableRealtimeMonitoring", 1);
                    SystemHelpers.RunPowerShell("Set-MpPreference -DisableRealtimeMonitoring $true -ErrorAction SilentlyContinue", 10000);
                    return "Set DisableAntiSpyware=1 & DisableRealtimeMonitoring=1";
                },
                Revert = prev =>
                {
                    SystemHelpers.RestoreRegDwordOrDelete(RegistryHive.LocalMachine, @"SOFTWARE\Policies\Microsoft\Windows Defender", "DisableAntiSpyware", prev);
                    SystemHelpers.DeleteRegValue(RegistryHive.LocalMachine, @"SOFTWARE\Policies\Microsoft\Windows Defender\Real-Time Protection", "DisableRealtimeMonitoring");
                    SystemHelpers.RunPowerShell("Set-MpPreference -DisableRealtimeMonitoring $false -ErrorAction SilentlyContinue", 10000);
                    return "Restored Windows Defender policy";
                }
            },

            // ================= 10. GITHUB PRO & EXPERT EXPANSION (24 REAL TWEAKS) =================
            new TweakDefinition
            {
                Id = "expert_disable_vbs_hvci",
                Name = "[EXPERT] Disable VBS & Memory Integrity (HVCI)",
                Description = "Disables Virtualization-Based Security & Core Isolation Memory Integrity for 5-15% lower CPU/gaming syscall overhead (AtlasOS / ReviOS benchmark).",
                Category = TweakCategory.PerformanceAndPower,
                Risk = RiskLevel.ExpertPermanent,
                MinimumPreset = PresetTier.ExpertPermanent,
                RequiresReboot = true,
                IsReversible = true,
                TargetOptimizedState = "0",
                GuardrailCheck = _ => "EXPERT: Reduces kernel virtualization isolation; conflicts with Windows Sandbox or strict anti-cheat HVCI rules.",
                InspectCurrentState = () => SystemHelpers.ReadRegString(RegistryHive.LocalMachine, @"SYSTEM\CurrentControlSet\Control\DeviceGuard", "EnableVirtualizationBasedSecurity"),
                Apply = _ =>
                {
                    SystemHelpers.WriteRegDword(RegistryHive.LocalMachine, @"SYSTEM\CurrentControlSet\Control\DeviceGuard", "EnableVirtualizationBasedSecurity", 0);
                    SystemHelpers.WriteRegDword(RegistryHive.LocalMachine, @"SYSTEM\CurrentControlSet\Control\DeviceGuard\Scenarios\HypervisorEnforcedCodeIntegrity", "Enabled", 0);
                    return "Disabled VBS & Memory Integrity (reboot required)";
                },
                Revert = prev =>
                {
                    SystemHelpers.RestoreRegDwordOrDelete(RegistryHive.LocalMachine, @"SYSTEM\CurrentControlSet\Control\DeviceGuard", "EnableVirtualizationBasedSecurity", prev);
                    SystemHelpers.WriteRegDword(RegistryHive.LocalMachine, @"SYSTEM\CurrentControlSet\Control\DeviceGuard\Scenarios\HypervisorEnforcedCodeIntegrity", "Enabled", 1);
                    return "Restored VBS & Memory Integrity";
                }
            },
            new TweakDefinition
            {
                Id = "expert_disable_cpu_mitigations",
                Name = "[EXPERT] Disable Spectre / Meltdown CPU Mitigations",
                Description = "Sets FeatureSettingsOverride=3 to bypass OS speculative-execution patches and recover raw syscall & I/O speed on older CPUs.",
                Category = TweakCategory.PerformanceAndPower,
                Risk = RiskLevel.ExpertPermanent,
                MinimumPreset = PresetTier.ExpertPermanent,
                RequiresReboot = true,
                IsReversible = true,
                TargetOptimizedState = "3",
                GuardrailCheck = _ => "EXPERT: Weakens hardware side-channel vulnerability mitigations. Best kept for dedicated gaming/benchmark rigs.",
                InspectCurrentState = () => SystemHelpers.ReadRegString(RegistryHive.LocalMachine, @"SYSTEM\CurrentControlSet\Control\Session Manager\Memory Management", "FeatureSettingsOverride"),
                Apply = _ =>
                {
                    const string subKey = @"SYSTEM\CurrentControlSet\Control\Session Manager\Memory Management";
                    SystemHelpers.WriteRegDword(RegistryHive.LocalMachine, subKey, "FeatureSettingsOverride", 3);
                    SystemHelpers.WriteRegDword(RegistryHive.LocalMachine, subKey, "FeatureSettingsOverrideMask", 3);
                    return "Disabled CPU Spectre/Meltdown OS mitigations (reboot required)";
                },
                Revert = _ =>
                {
                    const string subKey = @"SYSTEM\CurrentControlSet\Control\Session Manager\Memory Management";
                    SystemHelpers.DeleteRegValue(RegistryHive.LocalMachine, subKey, "FeatureSettingsOverride");
                    SystemHelpers.DeleteRegValue(RegistryHive.LocalMachine, subKey, "FeatureSettingsOverrideMask");
                    return "Restored default CPU vulnerability mitigations";
                }
            },
            new TweakDefinition
            {
                Id = "expert_uninstall_onedrive",
                Name = "[EXPERT] Permanently Uninstall Microsoft OneDrive",
                Description = "Stops OneDrive, executes official OneDriveSetup.exe /uninstall, cleans AppData leftovers, and removes Explorer sidebar integration.",
                Category = TweakCategory.BloatwareAndApps,
                Risk = RiskLevel.ExpertPermanent,
                MinimumPreset = PresetTier.ExpertPermanent,
                IsReversible = false,
                TargetOptimizedState = "Removed",
                GuardrailCheck = hw => hw.HasOneDrive
                    ? "EXPERT PERMANENT: Ensure any OneDrive cloud-only files are backed up locally first."
                    : null,
                InspectCurrentState = () =>
                {
                    var userExe = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), @"Microsoft\OneDrive\OneDrive.exe");
                    var pfExe = @"C:\Program Files\Microsoft OneDrive\OneDrive.exe";
                    var pf86Exe = @"C:\Program Files (x86)\Microsoft OneDrive\OneDrive.exe";
                    return (File.Exists(userExe) || File.Exists(pfExe) || File.Exists(pf86Exe)) ? "Installed" : "Removed";
                },
                Apply = _ =>
                {
                    SystemHelpers.RunProcess("taskkill.exe", "/F /IM OneDrive.exe /T", 5000);
                    foreach (var setup in new[] { @"C:\Windows\System32\OneDriveSetup.exe", @"C:\Windows\SysWOW64\OneDriveSetup.exe" })
                    {
                        if (File.Exists(setup))
                            SystemHelpers.RunProcess(setup, "/uninstall", 45000);
                    }
                    SystemHelpers.WriteRegDword(RegistryHive.LocalMachine, @"SOFTWARE\Policies\Microsoft\Windows\OneDrive", "DisableFileSyncNGSC", 1);
                    SystemHelpers.WriteRegDword(RegistryHive.ClassesRoot, @"CLSID\{018D5C66-4533-4307-9B53-224DE2ED1FE6}", "System.IsPinnedToNameSpaceTree", 0);
                    foreach (var dir in new[]
                    {
                        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), @"Microsoft\OneDrive"),
                        @"C:\Program Files\Microsoft OneDrive",
                        @"C:\Program Files (x86)\Microsoft OneDrive"
                    })
                    {
                        if (Directory.Exists(dir))
                        {
                            try { Directory.Delete(dir, recursive: true); } catch { }
                        }
                    }
                    return "Uninstalled Microsoft OneDrive and removed Explorer sidebar pin";
                },
                Revert = _ => "Download OneDriveSetup.exe from Microsoft to reinstall"
            },
            new TweakDefinition
            {
                Id = "expert_remove_recall_payload",
                Name = "[EXPERT] Hard-Remove Windows Recall AI Feature (DISM)",
                Description = "Permanently disables Windows Recall optional feature via DISM and locks DisableAIDataAnalysis=1 (Win11 24H2+ / Win11Debloat).",
                Category = TweakCategory.TelemetryAndPrivacy,
                Risk = RiskLevel.ExpertPermanent,
                MinimumPreset = PresetTier.ExpertPermanent,
                RequiresReboot = true,
                IsReversible = false,
                TargetOptimizedState = "Removed",
                GuardrailCheck = _ => "EXPERT PERMANENT: Strips Windows Recall payload via DISM.",
                InspectCurrentState = () =>
                {
                    var regBlocked = SystemHelpers.ReadRegString(RegistryHive.LocalMachine, @"SOFTWARE\Policies\Microsoft\Windows\WindowsAI", "DisableAIDataAnalysis");
                    if (regBlocked == "1") return "Removed";
                    var cbsRecall = SystemHelpers.RegKeyExists(RegistryHive.LocalMachine, @"SOFTWARE\Microsoft\Windows\CurrentVersion\Component Based Servicing\PackageIndex");
                    return cbsRecall ? "Enabled" : "Enabled";
                },
                Apply = _ =>
                {
                    SystemHelpers.WriteRegDword(RegistryHive.LocalMachine, @"SOFTWARE\Policies\Microsoft\Windows\WindowsAI", "DisableAIDataAnalysis", 1);
                    SystemHelpers.WriteRegDword(RegistryHive.CurrentUser, @"Software\Policies\Microsoft\Windows\WindowsAI", "DisableAIDataAnalysis", 1);
                    SystemHelpers.RunProcess("dism.exe", "/Online /Disable-Feature /FeatureName:Recall /Remove /NoRestart", 45000);
                    return "Disabled Windows Recall DISM feature & WindowsAI policy";
                },
                Revert = _ => "Enable-WindowsOptionalFeature -Online -FeatureName Recall"
            },
            new TweakDefinition
            {
                Id = "expert_reclaim_reserved_storage",
                Name = "[EXPERT] Reclaim Windows Update Reserved Storage (~7 GB)",
                Description = "Disables Windows Reserved Storage via DISM to immediately free ~7 GB SSD capacity locked for update staging.",
                Category = TweakCategory.StorageAndNtfs,
                Risk = RiskLevel.ExpertPermanent,
                MinimumPreset = PresetTier.ExpertPermanent,
                IsReversible = true,
                TargetOptimizedState = "0",
                GuardrailCheck = _ => "EXPERT: Ensure at least 8 GB free disk space before major Windows feature updates.",
                InspectCurrentState = () => SystemHelpers.ReadRegString(RegistryHive.LocalMachine, @"SOFTWARE\Microsoft\Windows\CurrentVersion\ReserveManager", "ShippedWithReserves"),
                Apply = _ =>
                {
                    var (c, outp, errp) = SystemHelpers.RunProcess("dism.exe", "/Online /Set-ReservedStorageState /State:Disabled", 45000);
                    if (c != 0)
                        throw new InvalidOperationException($"DISM ReservedStorage disabled failed (exit={c}): {outp} {errp}");
                    return "Disabled Reserved Storage (~7 GB SSD space reclaimed)";
                },
                Revert = _ =>
                {
                    SystemHelpers.RunProcess("dism.exe", "/Online /Set-ReservedStorageState /State:Enabled", 45000);
                    return "Re-enabled Windows Reserved Storage";
                }
            },
            new TweakDefinition
            {
                Id = "expert_lock_feature_updates",
                Name = "[EXPERT] Lock Windows 11 Build (Security Updates Only)",
                Description = "Pins TargetReleaseVersion to your current Windows 11 release (e.g. 24H2/26H2) so Windows Update delivers only security patches.",
                Category = TweakCategory.WindowsUpdateAndSecurity,
                Risk = RiskLevel.ExpertPermanent,
                MinimumPreset = PresetTier.ExpertPermanent,
                IsReversible = true,
                TargetOptimizedState = "1",
                GuardrailCheck = _ => "EXPERT: Stops automatic major Windows feature upgrades until you revert this policy.",
                InspectCurrentState = () => SystemHelpers.ReadRegString(RegistryHive.LocalMachine, @"SOFTWARE\Policies\Microsoft\Windows\WindowsUpdate", "TargetReleaseVersion"),
                Apply = _ =>
                {
                    var rel = SystemHelpers.ReadRegString(RegistryHive.LocalMachine, @"SOFTWARE\Microsoft\Windows NT\CurrentVersion", "DisplayVersion", "24H2");
                    const string wuPolicy = @"SOFTWARE\Policies\Microsoft\Windows\WindowsUpdate";
                    SystemHelpers.WriteRegString(RegistryHive.LocalMachine, wuPolicy, "ProductVersion", "Windows 11");
                    SystemHelpers.WriteRegDword(RegistryHive.LocalMachine, wuPolicy, "TargetReleaseVersion", 1);
                    SystemHelpers.WriteRegString(RegistryHive.LocalMachine, wuPolicy, "TargetReleaseVersionInfo", rel);
                    return $"Pinned Windows Update target release to Windows 11 {rel}";
                },
                Revert = prev =>
                {
                    const string wuPolicy = @"SOFTWARE\Policies\Microsoft\Windows\WindowsUpdate";
                    SystemHelpers.RestoreRegDwordOrDelete(RegistryHive.LocalMachine, wuPolicy, "TargetReleaseVersion", prev);
                    SystemHelpers.DeleteRegValue(RegistryHive.LocalMachine, wuPolicy, "TargetReleaseVersionInfo");
                    SystemHelpers.DeleteRegValue(RegistryHive.LocalMachine, wuPolicy, "ProductVersion");
                    return "Unpinned Windows Update feature release lock";
                }
            },
            new TweakDefinition
            {
                Id = "expert_disable_uac_dimming",
                Name = "[EXPERT] Silent Admin UAC (Disable Secure Desktop Dimming)",
                Description = "Stops UAC confirmation prompts & screen dimming for administrators while keeping AppX/UWP sandboxing intact.",
                Category = TweakCategory.WindowsUpdateAndSecurity,
                Risk = RiskLevel.ExpertPermanent,
                MinimumPreset = PresetTier.ExpertPermanent,
                IsReversible = true,
                TargetOptimizedState = "0",
                GuardrailCheck = _ => "EXPERT: Programs launched under your admin account can elevate without prompting.",
                InspectCurrentState = () => SystemHelpers.ReadRegString(RegistryHive.LocalMachine, @"SOFTWARE\Microsoft\Windows\CurrentVersion\Policies\System", "ConsentPromptBehaviorAdmin"),
                Apply = _ =>
                {
                    const string sysPol = @"SOFTWARE\Microsoft\Windows\CurrentVersion\Policies\System";
                    SystemHelpers.WriteRegDword(RegistryHive.LocalMachine, sysPol, "ConsentPromptBehaviorAdmin", 0);
                    SystemHelpers.WriteRegDword(RegistryHive.LocalMachine, sysPol, "PromptOnSecureDesktop", 0);
                    return "Enabled silent admin elevation without dimming";
                },
                Revert = prev =>
                {
                    const string sysPol = @"SOFTWARE\Microsoft\Windows\CurrentVersion\Policies\System";
                    var restore = int.TryParse(prev, out var p) ? p : 5;
                    SystemHelpers.WriteRegDword(RegistryHive.LocalMachine, sysPol, "ConsentPromptBehaviorAdmin", restore);
                    SystemHelpers.WriteRegDword(RegistryHive.LocalMachine, sysPol, "PromptOnSecureDesktop", 1);
                    return "Restored default UAC consent prompt & secure desktop";
                }
            },
            new TweakDefinition
            {
                Id = "expert_defender_privacy_mode",
                Name = "[EXPERT] Defender Cloud Privacy Mode (Disable Sample Uploads)",
                Description = "Keeps Defender Real-Time protection active while stopping MAPS cloud lookups & automatic file sample uploads (Sophia Script).",
                Category = TweakCategory.WindowsUpdateAndSecurity,
                Risk = RiskLevel.ExpertPermanent,
                MinimumPreset = PresetTier.ExpertPermanent,
                IsReversible = true,
                TargetOptimizedState = "2",
                GuardrailCheck = _ => "EXPERT: Disables cloud-delivered zero-day telemetry lookups while keeping local signatures on.",
                InspectCurrentState = () => SystemHelpers.ReadRegString(RegistryHive.LocalMachine, @"SOFTWARE\Policies\Microsoft\Windows Defender\Spynet", "SubmitSamplesConsent"),
                Apply = _ =>
                {
                    const string spynet = @"SOFTWARE\Policies\Microsoft\Windows Defender\Spynet";
                    SystemHelpers.WriteRegDword(RegistryHive.LocalMachine, spynet, "SpynetReporting", 0);
                    SystemHelpers.WriteRegDword(RegistryHive.LocalMachine, spynet, "SubmitSamplesConsent", 2);
                    SystemHelpers.RunPowerShell("Set-MpPreference -MAPSReporting Disabled -SubmitSamplesConsent NeverSend -ErrorAction SilentlyContinue", 10000);
                    return "Set Defender MAPSReporting=Disabled & SubmitSamplesConsent=NeverSend";
                },
                Revert = prev =>
                {
                    const string spynet = @"SOFTWARE\Policies\Microsoft\Windows Defender\Spynet";
                    SystemHelpers.DeleteRegValue(RegistryHive.LocalMachine, spynet, "SpynetReporting");
                    SystemHelpers.RestoreRegDwordOrDelete(RegistryHive.LocalMachine, spynet, "SubmitSamplesConsent", prev);
                    SystemHelpers.RunPowerShell("Set-MpPreference -MAPSReporting Advanced -SubmitSamplesConsent SendSafeSamples -ErrorAction SilentlyContinue", 10000);
                    return "Restored Defender cloud protection settings";
                }
            },
            ServiceTweak(
                "expert_disable_sysmain_nvme",
                "[EXPERT] Disable SysMain (Superfetch) for NVMe SSDs",
                "Stops background memory pre-fetching & unnecessary SSD reads/writes (not recommended if booting from a mechanical HDD).",
                TweakCategory.ServicesAndStartup,
                RiskLevel.ExpertPermanent,
                PresetTier.ExpertPermanent,
                "SysMain",
                "Disabled",
                guardrail: hw => !hw.IsSsdOsDrive ? "WARNING: OS drive is HDD—SysMain helps HDD boot times." : null),
            ServiceTweak(
                "expert_disable_wsearch_indexing",
                "[EXPERT] Disable Windows Search Indexer (WSearch)",
                "Stops background disk & CPU file indexing (File Explorer searches still work via live unindexed scan).",
                TweakCategory.ServicesAndStartup,
                RiskLevel.ExpertPermanent,
                PresetTier.ExpertPermanent,
                "WSearch",
                "Disabled",
                guardrail: _ => "EXPERT: Start Menu & Explorer filename searches will be slower on huge folders."),

            new TweakDefinition
            {
                Id = "gpu_windowed_optimizations",
                Name = "Enable Optimizations for Windowed Games",
                Description = "Forces DXGI flip-model low-latency presentation on DX10/DX11 borderless windowed games.",
                Category = TweakCategory.InputAndGaming,
                Risk = RiskLevel.Safe,
                MinimumPreset = PresetTier.Balanced,
                IsReversible = true,
                TargetOptimizedState = "Enabled",
                InspectCurrentState = () =>
                {
                    var cur = SystemHelpers.ReadRegString(RegistryHive.CurrentUser, @"Software\Microsoft\DirectX\UserGpuPreferences", "DirectXUserGlobalSettings", "");
                    return cur.Contains("SwapEffectUpgradeEnable=1", StringComparison.OrdinalIgnoreCase) ? "Enabled" : "Disabled";
                },
                Apply = _ =>
                {
                    const string key = @"Software\Microsoft\DirectX\UserGpuPreferences";
                    var cur = SystemHelpers.ReadRegString(RegistryHive.CurrentUser, key, "DirectXUserGlobalSettings", "");
                    if (!cur.Contains("SwapEffectUpgradeEnable=1", StringComparison.OrdinalIgnoreCase))
                    {
                        var next = string.IsNullOrWhiteSpace(cur)
                            ? "SwapEffectUpgradeEnable=1;"
                            : cur.Replace("SwapEffectUpgradeEnable=0;", "", StringComparison.OrdinalIgnoreCase).TrimEnd(';') + ";SwapEffectUpgradeEnable=1;";
                        SystemHelpers.WriteRegString(RegistryHive.CurrentUser, key, "DirectXUserGlobalSettings", next);
                    }
                    return "Enabled SwapEffectUpgradeEnable=1 for windowed DX10/11 games";
                },
                Revert = _ =>
                {
                    const string key = @"Software\Microsoft\DirectX\UserGpuPreferences";
                    var cur = SystemHelpers.ReadRegString(RegistryHive.CurrentUser, key, "DirectXUserGlobalSettings", "");
                    var next = cur.Replace("SwapEffectUpgradeEnable=1;", "", StringComparison.OrdinalIgnoreCase)
                                  .Replace("SwapEffectUpgradeEnable=1", "", StringComparison.OrdinalIgnoreCase);
                    SystemHelpers.WriteRegString(RegistryHive.CurrentUser, key, "DirectXUserGlobalSettings", next);
                    return "Disabled Windowed Game Optimizations override";
                }
            },
            new TweakDefinition
            {
                Id = "gpu_win32_priority_separation",
                Name = "Foreground Quantum Boost (Win32PrioritySeparation=26)",
                Description = "Biases Windows scheduler toward short, variable, high-priority foreground quantums for snappier games & UI.",
                Category = TweakCategory.InputAndGaming,
                Risk = RiskLevel.Aggressive,
                MinimumPreset = PresetTier.Aggressive,
                IsReversible = true,
                TargetOptimizedState = "38",
                InspectCurrentState = () => SystemHelpers.ReadRegString(RegistryHive.LocalMachine, @"SYSTEM\CurrentControlSet\Control\PriorityControl", "Win32PrioritySeparation"),
                Apply = _ =>
                {
                    SystemHelpers.WriteRegDword(RegistryHive.LocalMachine, @"SYSTEM\CurrentControlSet\Control\PriorityControl", "Win32PrioritySeparation", 38); // 0x26
                    return "Set Win32PrioritySeparation = 0x26 (38)";
                },
                Revert = prev =>
                {
                    var val = int.TryParse(prev, out var p) ? p : 2;
                    SystemHelpers.WriteRegDword(RegistryHive.LocalMachine, @"SYSTEM\CurrentControlSet\Control\PriorityControl", "Win32PrioritySeparation", val);
                    return $"Restored Win32PrioritySeparation = {val}";
                }
            },
            new TweakDefinition
            {
                Id = "perf_disable_memory_compression",
                Name = "Disable Windows Memory Compression (16 GB+ RAM)",
                Description = "Stops Windows from compressing inactive RAM pages on CPU cores—lowers CPU spikes on systems with plenty of RAM.",
                Category = TweakCategory.PerformanceAndPower,
                Risk = RiskLevel.Aggressive,
                MinimumPreset = PresetTier.Aggressive,
                RequiresReboot = true,
                IsReversible = true,
                TargetOptimizedState = "Disabled",
                GuardrailCheck = _ =>
                {
                    var m = NativeCore.GetMetrics();
                    return m.TotalRamMb > 0 && m.TotalRamMb < 14000
                        ? $"LOW RAM ({m.TotalRamMb / 1024.0:F1} GB): Keep Memory Compression ON if you have under 16 GB RAM."
                        : null;
                },
                InspectCurrentState = () =>
                {
                    var (_, stdout, _) = SystemHelpers.RunPowerShell(
                        "try { if ((Get-MMAgent -ErrorAction Stop).MemoryCompression) { 'Enabled' } else { 'Disabled' } } catch { 'Enabled' }",
                        10000);
                    return stdout.Trim() == "Disabled" ? "Disabled" : "Enabled";
                },
                Apply = _ =>
                {
                    var (c, outp, errp) = SystemHelpers.RunPowerShell("Disable-MMAgent -MemoryCompression -ErrorAction Stop", 15000);
                    if (c != 0)
                        throw new InvalidOperationException($"Disable-MMAgent failed: {outp} {errp}");
                    return "Disabled Windows Memory Compression (effective immediately / full after reboot)";
                },
                Revert = _ =>
                {
                    SystemHelpers.RunPowerShell("Enable-MMAgent -MemoryCompression -ErrorAction SilentlyContinue", 15000);
                    return "Re-enabled Windows Memory Compression";
                }
            },
            RegDwordTweak(
                "perf_disable_paging_executive",
                "Keep Kernel & Drivers in Physical RAM (DisablePagingExecutive)",
                "Prevents Windows from paging active kernel code & drivers to pagefile.sys under load (best for 16 GB+ RAM).",
                TweakCategory.PerformanceAndPower,
                RiskLevel.Aggressive,
                PresetTier.Aggressive,
                RegistryHive.LocalMachine,
                @"SYSTEM\CurrentControlSet\Control\Session Manager\Memory Management",
                "DisablePagingExecutive",
                1,
                requiresReboot: true),
            new TweakDefinition
            {
                Id = "perf_svchost_consolidation",
                Name = "Consolidate Service Hosts (SvcHostSplitThresholdInKB)",
                Description = "Raises svchost split threshold to 64 GB so Windows groups background services cleanly instead of spawning 60+ separate svchost processes.",
                Category = TweakCategory.ServicesAndStartup,
                Risk = RiskLevel.Moderate,
                MinimumPreset = PresetTier.Aggressive,
                RequiresReboot = true,
                IsReversible = true,
                TargetOptimizedState = "Consolidated",
                InspectCurrentState = () =>
                {
                    var raw = SystemHelpers.ReadRegString(RegistryHive.LocalMachine, @"SYSTEM\CurrentControlSet\Control", "SvcHostSplitThresholdInKB");
                    return long.TryParse(raw, out var kb) && kb >= 16_777_216 ? "Consolidated" : raw;
                },
                Apply = _ =>
                {
                    SystemHelpers.WriteRegDword(RegistryHive.LocalMachine, @"SYSTEM\CurrentControlSet\Control", "SvcHostSplitThresholdInKB", 67108864);
                    return "Set SvcHostSplitThresholdInKB = 64 GB (67108864 KB)";
                },
                Revert = prev =>
                {
                    var restore = int.TryParse(prev, out var p) ? p : 380000;
                    SystemHelpers.WriteRegDword(RegistryHive.LocalMachine, @"SYSTEM\CurrentControlSet\Control", "SvcHostSplitThresholdInKB", restore);
                    return $"Restored SvcHostSplitThresholdInKB = {restore}";
                }
            },
            RegDwordTweak(
                "perf_disable_crash_dumps",
                "Disable Large Kernel Memory Crash Dumps",
                "Prevents multi-GB MEMORY.DMP files and multi-second freeze during crash captures.",
                TweakCategory.StorageAndNtfs,
                RiskLevel.Moderate,
                PresetTier.Balanced,
                RegistryHive.LocalMachine,
                @"SYSTEM\CurrentControlSet\Control\CrashControl",
                "CrashDumpEnabled",
                0),
            new TweakDefinition
            {
                Id = "net_disable_nagle",
                Name = "Disable Nagle TCP Packet Batching (TCPNoDelay=1)",
                Description = "Applies TcpAckFrequency=1 & TCPNoDelay=1 on active network adapters to reduce multiplayer/SSH packet latency.",
                Category = TweakCategory.NetworkAndDns,
                Risk = RiskLevel.Aggressive,
                MinimumPreset = PresetTier.Aggressive,
                RequiresReboot = true,
                IsReversible = true,
                TargetOptimizedState = "Enabled",
                InspectCurrentState = () => SystemHelpers.AreActiveNagleOverridesApplied() ? "Enabled" : "Disabled",
                Apply = _ => SystemHelpers.SetNagleOverrideOnActiveInterfaces(enableLowLatency: true),
                Revert = _ => SystemHelpers.SetNagleOverrideOnActiveInterfaces(enableLowLatency: false)
            },
            new TweakDefinition
            {
                Id = "bloat_consumer_features",
                Name = "Block Silent Sponsored App Installs & Start Suggestions",
                Description = "Blocks Windows CloudContent ConsumerFeatures, SilentInstalledApps, and Store app promo suggestions (Win11Debloat).",
                Category = TweakCategory.BloatwareAndApps,
                Risk = RiskLevel.Safe,
                MinimumPreset = PresetTier.Safe,
                IsReversible = true,
                TargetOptimizedState = "1",
                InspectCurrentState = () => SystemHelpers.ReadRegString(RegistryHive.LocalMachine, @"SOFTWARE\Policies\Microsoft\Windows\CloudContent", "DisableWindowsConsumerFeatures"),
                Apply = _ =>
                {
                    SystemHelpers.WriteRegDword(RegistryHive.LocalMachine, @"SOFTWARE\Policies\Microsoft\Windows\CloudContent", "DisableWindowsConsumerFeatures", 1);
                    const string cdm = @"Software\Microsoft\Windows\CurrentVersion\ContentDeliveryManager";
                    SystemHelpers.WriteRegDword(RegistryHive.CurrentUser, cdm, "SilentInstalledAppsEnabled", 0);
                    SystemHelpers.WriteRegDword(RegistryHive.CurrentUser, cdm, "SystemPaneSuggestionsEnabled", 0);
                    SystemHelpers.WriteRegDword(RegistryHive.CurrentUser, cdm, "SubscribedContent-338388Enabled", 0);
                    SystemHelpers.WriteRegDword(RegistryHive.CurrentUser, cdm, "SubscribedContent-338389Enabled", 0);
                    return "Blocked ConsumerFeatures & SilentInstalledApps";
                },
                Revert = prev =>
                {
                    SystemHelpers.RestoreRegDwordOrDelete(RegistryHive.LocalMachine, @"SOFTWARE\Policies\Microsoft\Windows\CloudContent", "DisableWindowsConsumerFeatures", prev);
                    const string cdm = @"Software\Microsoft\Windows\CurrentVersion\ContentDeliveryManager";
                    SystemHelpers.WriteRegDword(RegistryHive.CurrentUser, cdm, "SilentInstalledAppsEnabled", 1);
                    SystemHelpers.WriteRegDword(RegistryHive.CurrentUser, cdm, "SystemPaneSuggestionsEnabled", 1);
                    return "Restored consumer content settings";
                }
            },
            new TweakDefinition
            {
                Id = "tele_disable_activity_history",
                Name = "Disable Activity History & Cross-Device Publishing",
                Description = "Stops Windows from recording app launch timelines and uploading Activity History to Microsoft cloud.",
                Category = TweakCategory.TelemetryAndPrivacy,
                Risk = RiskLevel.Safe,
                MinimumPreset = PresetTier.Safe,
                IsReversible = true,
                TargetOptimizedState = "0",
                InspectCurrentState = () => SystemHelpers.ReadRegString(RegistryHive.LocalMachine, @"SOFTWARE\Policies\Microsoft\Windows\System", "EnableActivityFeed"),
                Apply = _ =>
                {
                    const string key = @"SOFTWARE\Policies\Microsoft\Windows\System";
                    SystemHelpers.WriteRegDword(RegistryHive.LocalMachine, key, "EnableActivityFeed", 0);
                    SystemHelpers.WriteRegDword(RegistryHive.LocalMachine, key, "PublishUserActivities", 0);
                    SystemHelpers.WriteRegDword(RegistryHive.LocalMachine, key, "UploadUserActivities", 0);
                    return "Disabled Activity Feed & Timeline cloud sync";
                },
                Revert = prev =>
                {
                    const string key = @"SOFTWARE\Policies\Microsoft\Windows\System";
                    SystemHelpers.RestoreRegDwordOrDelete(RegistryHive.LocalMachine, key, "EnableActivityFeed", prev);
                    SystemHelpers.DeleteRegValue(RegistryHive.LocalMachine, key, "PublishUserActivities");
                    SystemHelpers.DeleteRegValue(RegistryHive.LocalMachine, key, "UploadUserActivities");
                    return "Restored Activity History policy";
                }
            },
            new TweakDefinition
            {
                Id = "tele_disable_error_reporting",
                Name = "Disable Windows Error Reporting & WerSvc",
                Description = "Stops crash dump uploads and disables the Windows Error Reporting service.",
                Category = TweakCategory.TelemetryAndPrivacy,
                Risk = RiskLevel.Moderate,
                MinimumPreset = PresetTier.Balanced,
                IsReversible = true,
                TargetOptimizedState = "1",
                InspectCurrentState = () => SystemHelpers.ReadRegString(RegistryHive.LocalMachine, @"SOFTWARE\Microsoft\Windows\Windows Error Reporting", "Disabled"),
                Apply = _ =>
                {
                    SystemHelpers.WriteRegDword(RegistryHive.LocalMachine, @"SOFTWARE\Microsoft\Windows\Windows Error Reporting", "Disabled", 1);
                    SystemHelpers.SetServiceStartMode("WerSvc", "Disabled");
                    return "Disabled Windows Error Reporting & WerSvc";
                },
                Revert = prev =>
                {
                    SystemHelpers.RestoreRegDwordOrDelete(RegistryHive.LocalMachine, @"SOFTWARE\Microsoft\Windows\Windows Error Reporting", "Disabled", prev);
                    SystemHelpers.SetServiceStartMode("WerSvc", "Manual", stopIfDisabling: false);
                    return "Restored Windows Error Reporting";
                }
            },
            new TweakDefinition
            {
                Id = "tele_disable_compat_appraiser",
                Name = "Disable Compatibility Appraiser & CEIP Scheduled Tasks",
                Description = "Disables CompatTelRunner / Microsoft Compatibility Appraiser, Consolidator, and UsbCeip tasks that cause periodic CPU & SSD spikes.",
                Category = TweakCategory.TelemetryAndPrivacy,
                Risk = RiskLevel.Safe,
                MinimumPreset = PresetTier.Safe,
                IsReversible = true,
                TargetOptimizedState = "Disabled",
                InspectCurrentState = () => SystemHelpers.GetScheduledTaskState(@"\Microsoft\Windows\Application Experience\", "Microsoft Compatibility Appraiser"),
                Apply = _ =>
                {
                    var ok1 = SystemHelpers.SetScheduledTaskEnabled(@"\Microsoft\Windows\Application Experience\", "Microsoft Compatibility Appraiser", false);
                    SystemHelpers.SetScheduledTaskEnabled(@"\Microsoft\Windows\Application Experience\", "ProgramDataUpdater", false);
                    SystemHelpers.SetScheduledTaskEnabled(@"\Microsoft\Windows\Customer Experience Improvement Program\", "Consolidator", false);
                    SystemHelpers.SetScheduledTaskEnabled(@"\Microsoft\Windows\Customer Experience Improvement Program\", "UsbCeip", false);
                    return ok1 ? "Disabled Compatibility Appraiser & CEIP tasks" : "Disabled available CEIP tasks";
                },
                Revert = _ =>
                {
                    SystemHelpers.SetScheduledTaskEnabled(@"\Microsoft\Windows\Application Experience\", "Microsoft Compatibility Appraiser", true);
                    SystemHelpers.SetScheduledTaskEnabled(@"\Microsoft\Windows\Customer Experience Improvement Program\", "Consolidator", true);
                    return "Re-enabled Appraiser & CEIP tasks";
                }
            },
            new TweakDefinition
            {
                Id = "ui_disable_lockscreen",
                Name = "Skip Lock Screen & Disable Logon Acrylic Blur",
                Description = "Bypasses the swipe-up Lock Screen image and turns off logon background acrylic blur for faster desktop sign-in.",
                Category = TweakCategory.UiAndExplorer,
                Risk = RiskLevel.Moderate,
                MinimumPreset = PresetTier.Balanced,
                IsReversible = true,
                TargetOptimizedState = "1",
                InspectCurrentState = () => SystemHelpers.ReadRegString(RegistryHive.LocalMachine, @"SOFTWARE\Policies\Microsoft\Windows\Personalization", "NoLockScreen"),
                Apply = _ =>
                {
                    SystemHelpers.WriteRegDword(RegistryHive.LocalMachine, @"SOFTWARE\Policies\Microsoft\Windows\Personalization", "NoLockScreen", 1);
                    SystemHelpers.WriteRegDword(RegistryHive.LocalMachine, @"SOFTWARE\Policies\Microsoft\Windows\System", "DisableAcrylicBackgroundOnLogon", 1);
                    return "Disabled Lock Screen & Logon Acrylic blur";
                },
                Revert = prev =>
                {
                    SystemHelpers.RestoreRegDwordOrDelete(RegistryHive.LocalMachine, @"SOFTWARE\Policies\Microsoft\Windows\Personalization", "NoLockScreen", prev);
                    SystemHelpers.DeleteRegValue(RegistryHive.LocalMachine, @"SOFTWARE\Policies\Microsoft\Windows\System", "DisableAcrylicBackgroundOnLogon");
                    return "Restored Lock Screen & Logon blur";
                }
            },
            new TweakDefinition
            {
                Id = "ui_remove_gallery_home_explorer",
                Name = "Remove Explorer Sync Ads & Cloud Graph Hangs",
                Description = "Turns off Explorer OneDrive sync banners, cloud files in Quick Access, and Graph recent lookups that lag File Explorer.",
                Category = TweakCategory.UiAndExplorer,
                Risk = RiskLevel.Safe,
                MinimumPreset = PresetTier.Safe,
                IsReversible = true,
                TargetOptimizedState = "0",
                InspectCurrentState = () => SystemHelpers.ReadRegString(RegistryHive.CurrentUser, @"Software\Microsoft\Windows\CurrentVersion\Explorer\Advanced", "ShowSyncProviderNotifications"),
                Apply = _ =>
                {
                    const string adv = @"Software\Microsoft\Windows\CurrentVersion\Explorer\Advanced";
                    const string exp = @"Software\Microsoft\Windows\CurrentVersion\Explorer";
                    SystemHelpers.WriteRegDword(RegistryHive.CurrentUser, adv, "ShowSyncProviderNotifications", 0);
                    SystemHelpers.WriteRegDword(RegistryHive.CurrentUser, exp, "ShowCloudFilesInQuickAccess", 0);
                    SystemHelpers.WriteRegDword(RegistryHive.LocalMachine, @"SOFTWARE\Policies\Microsoft\Windows\Explorer", "DisableGraphRecentItems", 1);
                    return "Disabled Explorer sync banners & Cloud Graph queries";
                },
                Revert = prev =>
                {
                    const string adv = @"Software\Microsoft\Windows\CurrentVersion\Explorer\Advanced";
                    const string exp = @"Software\Microsoft\Windows\CurrentVersion\Explorer";
                    SystemHelpers.RestoreRegDwordOrDelete(RegistryHive.CurrentUser, adv, "ShowSyncProviderNotifications", prev);
                    SystemHelpers.WriteRegDword(RegistryHive.CurrentUser, exp, "ShowCloudFilesInQuickAccess", 1);
                    SystemHelpers.DeleteRegValue(RegistryHive.LocalMachine, @"SOFTWARE\Policies\Microsoft\Windows\Explorer", "DisableGraphRecentItems");
                    return "Restored Explorer cloud & sync notifications";
                }
            },
            new TweakDefinition
            {
                Id = "gpu_disable_usb_selective_suspend",
                Name = "Disable USB Selective Suspend (Anti-Stutter)",
                Description = "Prevents Windows from sleeping USB ports so mice, keyboards, and USB audio DACs never micro-stutter.",
                Category = TweakCategory.InputAndGaming,
                Risk = RiskLevel.Moderate,
                MinimumPreset = PresetTier.Balanced,
                RequiresReboot = true,
                IsReversible = true,
                TargetOptimizedState = "1",
                GuardrailCheck = hw => hw.HasBattery ? "BATTERY NOTE: Disabling USB Selective Suspend can slightly reduce laptop battery life." : null,
                InspectCurrentState = () => SystemHelpers.ReadRegString(RegistryHive.LocalMachine, @"SYSTEM\CurrentControlSet\Services\USB", "DisableSelectiveSuspend"),
                Apply = _ =>
                {
                    SystemHelpers.WriteRegDword(RegistryHive.LocalMachine, @"SYSTEM\CurrentControlSet\Services\USB", "DisableSelectiveSuspend", 1);
                    SystemHelpers.RunProcess("powercfg.exe", "/setacvalueindex SCHEME_CURRENT 2a737441-1930-4402-8d77-b2bebba308a3 48e6b7a6-50f5-4782-a5d4-53bb8f07e226 0", 5000);
                    return "Disabled USB Selective Suspend";
                },
                Revert = prev =>
                {
                    SystemHelpers.RestoreRegDwordOrDelete(RegistryHive.LocalMachine, @"SYSTEM\CurrentControlSet\Services\USB", "DisableSelectiveSuspend", prev);
                    SystemHelpers.RunProcess("powercfg.exe", "/setacvalueindex SCHEME_CURRENT 2a737441-1930-4402-8d77-b2bebba308a3 48e6b7a6-50f5-4782-a5d4-53bb8f07e226 1", 5000);
                    return "Re-enabled USB Selective Suspend";
                }
            }
        };

        return list;
    }
}
