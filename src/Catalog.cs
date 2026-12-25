using System;
using System.Collections.Generic;
using Microsoft.Win32;

namespace Lumen
{
    public static class Catalog
    {
        public const string HighPerformanceGuid = "8c5e7fda-e8bf-4a96-9a85-a6e23a8c635c";

        public static readonly List<TweakDef> Tweaks;
        public static readonly List<AppDef> Apps;

        static Catalog()
        {
            Tweaks = BuildTweaks();
            Apps = BuildApps();
        }

        public static TweakDef FindTweak(string id)
        {
            foreach (TweakDef t in Tweaks) if (string.Equals(t.Id, id, StringComparison.OrdinalIgnoreCase)) return t;
            return null;
        }

        public static AppDef FindApp(string id)
        {
            foreach (AppDef a in Apps) if (string.Equals(a.Id, id, StringComparison.OrdinalIgnoreCase)) return a;
            return null;
        }

        public static List<string> PresetTweakIds(string preset, int build)
        {
            List<string> ids = new List<string>();
            foreach (TweakDef t in Tweaks)
            {
                if (t.IsApplicable(build) && t.InPreset(preset)) ids.Add(t.Id);
            }
            return ids;
        }

        public static string PresetLabel(string preset)
        {
            if (preset == "clean") return "Clean Start";
            if (preset == "balanced") return "Balanced";
            if (preset == "deep") return "Deep Trim";
            if (preset == "gaming") return "Gaming";
            return "Custom";
        }

        public static string GroupLabel(string group)
        {
            if (group == "privacy") return "Privacy";
            if (group == "gaming") return "Gaming";
            return "Performance";
        }

        public static List<string> SectionsForGroup(string group)
        {
            List<string> list = new List<string>();
            foreach (TweakDef t in Tweaks)
            {
                if (t.Group == group && !list.Contains(t.Section)) list.Add(t.Section);
            }
            return list;
        }

        private static TweakDef Tweak(string id, string group, string section, string title, string desc, TweakRisk risk,
            bool clean, bool balanced, bool deep, params ChangeDef[] changes)
        {
            TweakDef t = new TweakDef();
            t.Id = id;
            t.Group = group;
            t.Section = section;
            t.Title = title;
            t.Description = desc;
            t.Risk = risk;
            t.InClean = clean;
            t.InBalanced = balanced;
            t.InDeep = deep;
            t.Changes.AddRange(changes);
            return t;
        }

        private static TweakDef Win11(TweakDef t)
        {
            t.MinBuild = 22000;
            return t;
        }

        private static TweakDef Gaming(TweakDef t)
        {
            t.InGaming = true;
            return t;
        }

        private static ChangeDef Lm(string key, string name, uint value)
        {
            return ChangeDef.RegDword(RegistryHive.LocalMachine, key, name, value);
        }

        private static ChangeDef Cu(string key, string name, uint value)
        {
            return ChangeDef.RegDword(RegistryHive.CurrentUser, key, name, value);
        }

        private static ChangeDef LmStr(string key, string name, string value)
        {
            return ChangeDef.RegString(RegistryHive.LocalMachine, key, name, value);
        }

        private static ChangeDef CuStr(string key, string name, string value)
        {
            return ChangeDef.RegString(RegistryHive.CurrentUser, key, name, value);
        }

        private static List<TweakDef> BuildTweaks()
        {
            List<TweakDef> list = new List<TweakDef>();

            const string DC = @"SOFTWARE\Policies\Microsoft\Windows\DataCollection";
            const string DC_LEGACY = @"SOFTWARE\Microsoft\Windows\CurrentVersion\Policies\DataCollection";

            list.Add(Tweak("telemetry-policy", "privacy", "Telemetry & diagnostics",
                "Minimize diagnostic data",
                "Set Windows diagnostic data to the lowest level your edition allows — Security on Enterprise, Required on Home and Pro.",
                TweakRisk.Recommended, true, true, true,
                Lm(DC, "AllowTelemetry", 0),
                Lm(DC_LEGACY, "AllowTelemetry", 0)));

            list.Add(Tweak("diagtrack-service", "privacy", "Telemetry & diagnostics",
                "Turn off telemetry upload services",
                "Stop and disable Connected User Experiences and Telemetry (DiagTrack) and the device WAP push routing service.",
                TweakRisk.Recommended, true, true, true,
                ChangeDef.Service("DiagTrack"),
                ChangeDef.Service("dmwappushservice")));

            list.Add(Tweak("telemetry-tasks", "privacy", "Telemetry & diagnostics",
                "Mute telemetry scheduled tasks",
                "Disable background compatibility, customer-experience and feedback tasks that gather and upload usage data.",
                TweakRisk.Recommended, true, true, true,
                ChangeDef.ScheduledTask(@"\Microsoft\Windows\Application Experience\Microsoft Compatibility Appraiser"),
                ChangeDef.ScheduledTask(@"\Microsoft\Windows\Application Experience\ProgramDataUpdater"),
                ChangeDef.ScheduledTask(@"\Microsoft\Windows\Customer Experience Improvement Program\Consolidator"),
                ChangeDef.ScheduledTask(@"\Microsoft\Windows\Customer Experience Improvement Program\UsbCeip"),
                ChangeDef.ScheduledTask(@"\Microsoft\Windows\Feedback\Siuf\DmClient"),
                ChangeDef.ScheduledTask(@"\Microsoft\Windows\Feedback\Siuf\DmClientOnScenarioDownload"),
                ChangeDef.ScheduledTask(@"\Microsoft\Windows\Autochk\Proxy")));

            list.Add(Tweak("error-reporting", "privacy", "Telemetry & diagnostics",
                "Disable Windows Error Reporting",
                "Stop crash reports from being queued and sent to Microsoft. Local diagnostic tools keep working.",
                TweakRisk.Advanced, false, false, true,
                ChangeDef.Service("WerSvc"),
                Lm(@"SOFTWARE\Microsoft\Windows\Windows Error Reporting", "Disabled", 1),
                Lm(@"SOFTWARE\Policies\Microsoft\Windows\Windows Error Reporting", "Disabled", 1),
                ChangeDef.ScheduledTask(@"\Microsoft\Windows\Windows Error Reporting\QueueReporting")));

            list.Add(Tweak("advertising-id", "privacy", "Data & personalization",
                "Turn off advertising ID",
                "Stop apps from using your advertising ID to personalize ads based on your activity in other apps.",
                TweakRisk.Recommended, true, true, true,
                Cu(@"Software\Microsoft\Windows\CurrentVersion\AdvertisingInfo", "Enabled", 0),
                Lm(@"SOFTWARE\Policies\Microsoft\Windows\AdvertisingInfo", "DisabledByGroupPolicy", 1)));

            list.Add(Tweak("app-launch-tracking", "privacy", "Data & personalization",
                "Stop tracking app launches",
                "Keep Windows from tracking which programs you open to personalize Start and search suggestions.",
                TweakRisk.Recommended, true, true, true,
                Cu(@"Software\Microsoft\Windows\CurrentVersion\Explorer\Advanced", "Start_TrackProgs", 0)));

            list.Add(Tweak("tailored-experiences", "privacy", "Data & personalization",
                "Disable tailored experiences",
                "Keep Windows from using diagnostic data to personalize tips, ads and recommendations for you.",
                TweakRisk.Recommended, true, true, true,
                Cu(@"Software\Microsoft\Windows\CurrentVersion\Privacy", "TailoredExperiencesWithDiagnosticDataEnabled", 0),
                Cu(@"Software\Policies\Microsoft\Windows\CloudContent", "DisableTailoredExperiencesWithDiagnosticData", 1),
                Lm(@"SOFTWARE\Policies\Microsoft\Windows\CloudContent", "DisableTailoredExperiencesWithDiagnosticData", 1)));

            list.Add(Tweak("feedback-frequency", "privacy", "Data & personalization",
                "Stop feedback prompts",
                "Prevent Windows from periodically asking for feedback about how you use your PC.",
                TweakRisk.Recommended, true, true, true,
                Cu(@"Software\Microsoft\Siuf\Rules", "NumberOfSIUFInPeriod", 0),
                Lm(DC, "DoNotShowFeedbackNotifications", 1)));

            list.Add(Tweak("activity-history", "privacy", "Data & personalization",
                "Disable activity history",
                "Stop Windows from collecting and uploading app and web activity for Timeline and cross-device resume.",
                TweakRisk.Recommended, true, true, true,
                Lm(@"SOFTWARE\Policies\Microsoft\Windows\System", "EnableActivityFeed", 0),
                Lm(@"SOFTWARE\Policies\Microsoft\Windows\System", "PublishUserActivities", 0),
                Lm(@"SOFTWARE\Policies\Microsoft\Windows\System", "UploadUserActivities", 0)));

            list.Add(Tweak("clipboard-sync", "privacy", "Data & personalization",
                "Turn off clipboard history and sync",
                "Disable clipboard history and cross-device clipboard sync. Copy and paste itself keeps working normally.",
                TweakRisk.Optional, false, false, true,
                Cu(@"Software\Microsoft\Clipboard", "EnableClipboardHistory", 0),
                Cu(@"Software\Microsoft\Clipboard", "EnableCloudClipboard", 0)));

            list.Add(Tweak("typing-personalization", "privacy", "Data & personalization",
                "Turn off typing and inking personalization",
                "Stop Windows from building a personal dictionary and gathering typing and handwriting samples.",
                TweakRisk.Optional, false, false, true,
                Cu(@"Software\Microsoft\InputPersonalization", "RestrictImplicitTextCollection", 1),
                Cu(@"Software\Microsoft\InputPersonalization", "RestrictImplicitInkCollection", 1),
                Cu(@"Software\Microsoft\InputPersonalization\TrainedDataStore", "HarvestContacts", 0),
                Cu(@"Software\Microsoft\Personalization\Settings", "AcceptedPrivacyPolicy", 0)));

            list.Add(Tweak("explorer-recent", "privacy", "Data & personalization",
                "Hide recent files in File Explorer",
                "Stop File Explorer from listing recently opened files and frequent folders on Home and Quick Access.",
                TweakRisk.Optional, false, false, true,
                Cu(@"Software\Microsoft\Windows\CurrentVersion\Explorer\Advanced", "ShowRecent", 0),
                Cu(@"Software\Microsoft\Windows\CurrentVersion\Explorer\Advanced", "ShowFrequent", 0)));

            list.Add(Tweak("location-tracking", "privacy", "Data & personalization",
                "Disable location tracking",
                "Turn off system location access. Maps, weather and Find My Device may stop working until you undo this.",
                TweakRisk.Advanced, false, false, true,
                Lm(@"SOFTWARE\Policies\Microsoft\Windows\LocationAndSensors", "DisableLocation", 1),
                LmStr(@"SOFTWARE\Microsoft\Windows\CurrentVersion\CapabilityAccessManager\ConsentStore\location", "Value", "Deny")));

            TweakDef recall = Tweak("recall-policy", "privacy", "Data & personalization",
                "Disable Recall (AI screen history)",
                "Block Windows Recall snapshots and AI data analysis on supported Windows 11 builds. Available on 24H2 and newer.",
                TweakRisk.Optional, false, false, true,
                Lm(@"SOFTWARE\Policies\Microsoft\Windows\WindowsAI", "DisableAIDataAnalysis", 1),
                Cu(@"Software\Policies\Microsoft\Windows\WindowsAI", "DisableAIDataAnalysis", 1));
            recall.MinBuild = 26100;
            list.Add(recall);

            list.Add(Tweak("consumer-features", "privacy", "Data & personalization",
                "Block suggested content and ads",
                "Disable Windows consumer features, app suggestions and promoted tips in Start and throughout the shell.",
                TweakRisk.Recommended, true, true, true,
                Lm(@"SOFTWARE\Policies\Microsoft\Windows\CloudContent", "DisableWindowsConsumerFeatures", 1),
                Lm(@"SOFTWARE\Policies\Microsoft\Windows\CloudContent", "DisableConsumerAccountStateContent", 1),
                Cu(@"Software\Microsoft\Windows\CurrentVersion\ContentDeliveryManager", "SubscribedContent-338388Enabled", 0),
                Cu(@"Software\Microsoft\Windows\CurrentVersion\ContentDeliveryManager", "SubscribedContent-338389Enabled", 0),
                Cu(@"Software\Microsoft\Windows\CurrentVersion\ContentDeliveryManager", "SystemPaneSuggestionsEnabled", 0),
                Cu(@"Software\Microsoft\Windows\CurrentVersion\ContentDeliveryManager", "SilentInstalledAppsEnabled", 0)));

            list.Add(Tweak("windows-tips", "privacy", "Data & personalization",
                "Turn off Windows tips and suggestions",
                "Stop setup tips, suggested content in Settings and prompts to finish setting up this PC.",
                TweakRisk.Optional, false, false, true,
                Cu(@"Software\Microsoft\Windows\CurrentVersion\ContentDeliveryManager", "SubscribedContent-338393Enabled", 0),
                Cu(@"Software\Microsoft\Windows\CurrentVersion\ContentDeliveryManager", "SubscribedContent-353694Enabled", 0),
                Cu(@"Software\Microsoft\Windows\CurrentVersion\ContentDeliveryManager", "SubscribedContent-353696Enabled", 0),
                Cu(@"Software\Microsoft\Windows\CurrentVersion\ContentDeliveryManager", "SoftLandingEnabled", 0),
                Cu(@"Software\Microsoft\Windows\CurrentVersion\UserProfileEngagement", "ScoobeSystemSettingEnabled", 0)));

            list.Add(Tweak("delivery-opt", "privacy", "Network & delivery",
                "Stop update delivery P2P",
                "Keep Windows Update from uploading and downloading update pieces to and from other PCs.",
                TweakRisk.Recommended, true, true, true,
                Lm(@"SOFTWARE\Policies\Microsoft\Windows\DeliveryOptimization", "DODownloadMode", 0)));

            list.Add(Tweak("search-highlights", "privacy", "Data & personalization",
                "Turn off search highlights",
                "Remove the search highlights illustration and rotating tips from the Windows search box on Windows 10 and Windows 11.",
                TweakRisk.Recommended, true, true, true,
                Cu(@"Software\Microsoft\Windows\CurrentVersion\SearchSettings", "IsDynamicSearchBoxEnabled", 0),
                Lm(@"SOFTWARE\Policies\Microsoft\Windows\Windows Search", "EnableDynamicContentInWSB", 0)));

            list.Add(Tweak("ceip", "privacy", "Telemetry & diagnostics",
                "Disable CEIP data collection",
                "Turn off the Customer Experience Improvement Program so Windows stops collecting usage and reliability statistics for Microsoft.",
                TweakRisk.Recommended, true, true, true,
                Lm(@"SOFTWARE\Policies\Microsoft\SQMClient\Windows", "CEIPEnable", 0),
                Lm(@"SOFTWARE\Microsoft\SQMClient\Windows", "CEIPEnable", 0)));

            list.Add(Tweak("compat-telemetry", "privacy", "Telemetry & diagnostics",
                "Turn off compatibility telemetry",
                "Stop the Application Compatibility Inventory and Program Compatibility Assistant from collecting app usage data.",
                TweakRisk.Optional, false, false, true,
                Lm(@"SOFTWARE\Policies\Microsoft\Windows\AppCompat", "DisableInventory", 1),
                Lm(@"SOFTWARE\Policies\Microsoft\Windows\AppCompat", "DisablePCA", 1)));

            list.Add(Tweak("ink-workspace", "privacy", "Data & personalization",
                "Disable Windows Ink Workspace",
                "Hide the Windows Ink Workspace and its suggested apps. Pen input, drawing in apps and the touch keyboard keep working.",
                TweakRisk.Optional, false, false, true,
                Lm(@"SOFTWARE\Policies\Microsoft\WindowsInkWorkspace", "AllowWindowsInkWorkspace", 0),
                Lm(@"SOFTWARE\Policies\Microsoft\WindowsInkWorkspace", "AllowSuggestedAppsInWindowsInkWorkspace", 0)));

            list.Add(Tweak("start-suggestions", "privacy", "Data & personalization",
                "Trim Start and lock screen suggestions",
                "Turn off the welcome experience, lock screen tips and overlays, preinstalled app suggestions and Windows 11 Start recommendations.",
                TweakRisk.Optional, false, true, true,
                Cu(@"Software\Microsoft\Windows\CurrentVersion\ContentDeliveryManager", "SubscribedContent-310093Enabled", 0),
                Cu(@"Software\Microsoft\Windows\CurrentVersion\ContentDeliveryManager", "SubscribedContent-338387Enabled", 0),
                Cu(@"Software\Microsoft\Windows\CurrentVersion\ContentDeliveryManager", "RotatingLockScreenOverlayEnabled", 0),
                Cu(@"Software\Microsoft\Windows\CurrentVersion\ContentDeliveryManager", "OemPreInstalledAppsEnabled", 0),
                Cu(@"Software\Microsoft\Windows\CurrentVersion\ContentDeliveryManager", "PreInstalledAppsEnabled", 0),
                Cu(@"Software\Microsoft\Windows\CurrentVersion\Explorer\Advanced", "Start_IrisRecommendations", 0)));

            list.Add(Tweak("cortana-policy", "privacy", "Data & personalization",
                "Disable Cortana",
                "Disable the Cortana assistant with policy and user settings. The search box itself keeps working for local files and apps.",
                TweakRisk.Optional, false, false, true,
                Lm(@"SOFTWARE\Policies\Microsoft\Windows\Windows Search", "AllowCortana", 0),
                Cu(@"Software\Microsoft\Windows\CurrentVersion\Search", "AllowCortana", 0)));

            list.Add(Tweak("wifi-sense", "privacy", "Network & delivery",
                "Turn off Wi-Fi Sense sharing",
                "Stop Wi-Fi Sense hotspot reporting and automatic sharing of Wi-Fi credentials through Microsoft's connect service.",
                TweakRisk.Optional, false, false, true,
                Lm(@"SOFTWARE\Microsoft\PolicyManager\default\WiFi\AllowWiFiHotSpotReporting", "value", 0),
                Lm(@"SOFTWARE\Microsoft\PolicyManager\default\WiFi\AllowAutoConnectToWiFiSenseHotspots", "value", 0),
                Lm(@"SOFTWARE\Microsoft\WcmSvc\wifinetworkmanager\config", "AutoConnectAllowedOem", 0)));

            list.Add(Tweak("remote-assist", "privacy", "Network & delivery",
                "Disable Remote Assistance",
                "Block incoming Remote Assistance invitations so nobody can connect to this PC through Windows Remote Assistance.",
                TweakRisk.Advanced, false, false, true,
                Lm(@"SYSTEM\CurrentControlSet\Control\Remote Assistance", "fAllowToGetHelp", 0),
                Lm(@"SOFTWARE\Policies\Microsoft\Windows NT\Terminal Services", "fAllowToGetHelp", 0)));

            list.Add(Tweak("explorer-ads", "privacy", "Data & personalization",
                "Hide sync provider ads in Explorer",
                "Stop OneDrive and other sync providers from showing promotional banners inside File Explorer.",
                TweakRisk.Recommended, true, true, true,
                Cu(@"Software\Microsoft\Windows\CurrentVersion\Explorer\Advanced", "ShowSyncProviderNotifications", 0)));

            list.Add(Tweak("autoplay", "privacy", "Data & personalization",
                "Disable AutoPlay and AutoRun",
                "Stop Windows from automatically launching installers, media or prompts when you plug in a drive or insert a disc.",
                TweakRisk.Recommended, false, true, true,
                Cu(@"Software\Microsoft\Windows\CurrentVersion\Explorer\AutoplayHandlers", "DisableAutoplay", 1),
                Cu(@"Software\Microsoft\Windows\CurrentVersion\Policies\Explorer", "NoDriveTypeAutoRun", 255),
                Lm(@"SOFTWARE\Microsoft\Windows\CurrentVersion\Policies\Explorer", "NoDriveTypeAutoRun", 255),
                Lm(@"SOFTWARE\Policies\Microsoft\Windows\Explorer", "NoAutoplayfornonVolume", 1)));

            list.Add(Tweak("last-user", "privacy", "Data & personalization",
                "Hide the last user name at sign-in",
                "Stop the sign-in screen from showing the last account that used this PC. You type your user name each time.",
                TweakRisk.Advanced, false, false, true,
                Lm(@"SOFTWARE\Microsoft\Windows\CurrentVersion\Policies\System", "DontDisplayLastUserName", 1)));

            list.Add(Tweak("lockscreen-extras", "privacy", "Data & personalization",
                "Disable lock screen camera and slideshow",
                "Block the lock screen camera and slideshow features. Spotlight pictures and the lock screen itself keep working.",
                TweakRisk.Optional, false, false, true,
                Lm(@"SOFTWARE\Policies\Microsoft\Windows\Personalization", "NoLockScreenCamera", 1),
                Lm(@"SOFTWARE\Policies\Microsoft\Windows\Personalization", "NoLockScreenSlideShow", 1)));

            const string MM = @"SOFTWARE\Microsoft\Windows NT\CurrentVersion\Multimedia\SystemProfile";
            const string GAMES = @"SOFTWARE\Microsoft\Windows NT\CurrentVersion\Multimedia\SystemProfile\Tasks\Games";

            list.Add(Tweak("game-dvr", "performance", "Gaming & scheduling",
                "Disable background game recording",
                "Turn off Game DVR and app capture so gameplay is not recorded in the background. Game Bar itself remains available.",
                TweakRisk.Recommended, true, true, true,
                Cu(@"System\GameConfigStore", "GameDVR_Enabled", 0),
                Cu(@"Software\Microsoft\Windows\CurrentVersion\GameDVR", "AppCaptureEnabled", 0),
                Lm(@"SOFTWARE\Policies\Microsoft\Windows\GameDVR", "AllowGameDVR", 0)));

            list.Add(Tweak("foreground-priority", "performance", "Gaming & scheduling",
                "Prioritize foreground apps and games",
                "Tune CPU, GPU and network scheduling for lower latency: stronger foreground boost, smaller multimedia reserve, no throttling.",
                TweakRisk.Optional, false, true, true,
                Lm(@"SYSTEM\CurrentControlSet\Control\PriorityControl", "Win32PrioritySeparation", 38),
                Lm(MM, "SystemResponsiveness", 10),
                Lm(MM, "NetworkThrottlingIndex", 4294967295),
                Lm(GAMES, "GPU Priority", 8),
                Lm(GAMES, "Priority", 6),
                LmStr(GAMES, "Scheduling Category", "High"),
                LmStr(GAMES, "SFIO Priority", "High")));

            list.Add(Tweak("mouse-accel", "performance", "Gaming & scheduling",
                "Disable mouse acceleration",
                "Turn off Enhance Pointer Precision for raw 1:1 aiming. Sign out and back in for the change to take effect.",
                TweakRisk.Optional, false, false, true,
                CuStr(@"Control Panel\Mouse", "MouseSpeed", "0"),
                CuStr(@"Control Panel\Mouse", "MouseThreshold1", "0"),
                CuStr(@"Control Panel\Mouse", "MouseThreshold2", "0")));

            list.Add(Tweak("menu-delay", "performance", "Responsiveness & interface",
                "Remove menu and hover delays",
                "Make menus and tooltips appear almost instantly instead of waiting for the default 400 ms delay.",
                TweakRisk.Recommended, true, true, true,
                CuStr(@"Control Panel\Desktop", "MenuShowDelay", "0"),
                CuStr(@"Control Panel\Desktop", "MouseHoverTime", "50")));

            list.Add(Tweak("startup-delay", "performance", "Responsiveness & interface",
                "Remove startup app delay",
                "Launch startup apps immediately at sign-in rather than waiting for Windows' built-in delay timer.",
                TweakRisk.Optional, false, true, true,
                Cu(@"Software\Microsoft\Windows\CurrentVersion\Explorer\Serialize", "StartupDelayInMSec", 0)));

            list.Add(Tweak("background-apps", "performance", "Responsiveness & interface",
                "Stop background Store apps",
                "Block packaged apps from running in the background. Notifications from Mail, Teams and similar apps may stop.",
                TweakRisk.Optional, false, true, true,
                Cu(@"Software\Microsoft\Windows\CurrentVersion\BackgroundAccessApplications", "GlobalUserDisabled", 1),
                Lm(@"SOFTWARE\Policies\Microsoft\Windows\AppPrivacy", "LetAppsRunInBackground", 2)));

            list.Add(Tweak("search-web", "performance", "Responsiveness & interface",
                "Keep web results out of Start search",
                "Disable Bing and cloud content in Windows search so local results appear faster and stay on your PC.",
                TweakRisk.Recommended, true, true, true,
                Cu(@"Software\Policies\Microsoft\Windows\Explorer", "DisableSearchBoxSuggestions", 1),
                Lm(@"SOFTWARE\Policies\Microsoft\Windows\Windows Search", "DisableWebSearch", 1),
                Lm(@"SOFTWARE\Policies\Microsoft\Windows\Windows Search", "ConnectedSearchUseWeb", 0),
                Lm(@"SOFTWARE\Policies\Microsoft\Windows\Windows Search", "AllowCloudSearch", 0)));

            list.Add(Tweak("explorer-ext", "performance", "Responsiveness & interface",
                "Show file extensions",
                "Always show file extensions in File Explorer so archive, script and document types are clear at a glance.",
                TweakRisk.Recommended, true, true, true,
                Cu(@"Software\Microsoft\Windows\CurrentVersion\Explorer\Advanced", "HideFileExt", 0)));

            list.Add(Win11(Tweak("widgets", "performance", "Responsiveness & interface",
                "Remove Widgets and Chat from the taskbar",
                "Hide the Widgets board, news feed and Chat icon on Windows 11. This tweak is only available on Windows 11.",
                TweakRisk.Optional, false, true, true,
                Cu(@"Software\Microsoft\Windows\CurrentVersion\Explorer\Advanced", "TaskbarDa", 0),
                Cu(@"Software\Microsoft\Windows\CurrentVersion\Explorer\Advanced", "TaskbarMn", 0),
                Lm(@"SOFTWARE\Policies\Microsoft\Dsh", "AllowNewsAndInterests", 0))));

            list.Add(Tweak("transparency", "performance", "Responsiveness & interface",
                "Turn off transparency effects",
                "Disable acrylic and transparency effects in Windows for a slightly lighter visual load.",
                TweakRisk.Optional, false, false, true,
                Cu(@"Software\Microsoft\Windows\CurrentVersion\Themes\Personalize", "EnableTransparency", 0)));

            list.Add(Tweak("ui-animations", "performance", "Responsiveness & interface",
                "Turn off window and taskbar animations",
                "Disable minimize and maximize window animations plus taskbar animations for a snappier shell on slower hardware.",
                TweakRisk.Optional, false, false, true,
                CuStr(@"Control Panel\Desktop\WindowMetrics", "MinAnimate", "0"),
                Cu(@"Software\Microsoft\Windows\CurrentVersion\Explorer\Advanced", "TaskbarAnimations", 0)));

            list.Add(Tweak("fast-timeouts", "performance", "Responsiveness & interface",
                "Close hung apps and shut down faster",
                "End unresponsive apps automatically at shutdown and shorten app and service timeout waits.",
                TweakRisk.Advanced, false, false, true,
                CuStr(@"Control Panel\Desktop", "AutoEndTasks", "1"),
                CuStr(@"Control Panel\Desktop", "HungAppTimeout", "1000"),
                CuStr(@"Control Panel\Desktop", "WaitToKillAppTimeout", "2000"),
                LmStr(@"SYSTEM\CurrentControlSet\Control", "WaitToKillServiceTimeout", "5000")));

            list.Add(Win11(Tweak("copilot-policy", "performance", "Responsiveness & interface",
                "Disable Windows Copilot",
                "Turn off the Copilot integration on Windows 11 using policy, where your build supports it. Windows 11 only.",
                TweakRisk.Optional, false, true, true,
                Cu(@"Software\Policies\Microsoft\Windows\WindowsCopilot", "TurnOffWindowsCopilot", 1),
                Lm(@"SOFTWARE\Policies\Microsoft\Windows\WindowsCopilot", "TurnOffWindowsCopilot", 1))));

            list.Add(Tweak("snap-assist", "performance", "Responsiveness & interface",
                "Turn off Snap Assist suggestions",
                "Stop Windows from suggesting other windows to fill the screen after you snap or drag a window to an edge.",
                TweakRisk.Optional, false, false, true,
                Cu(@"Software\Microsoft\Windows\CurrentVersion\Explorer\Advanced", "SnapAssist", 0)));

            list.Add(Tweak("taskbar-search", "performance", "Responsiveness & interface",
                "Hide the taskbar search box",
                "Remove the search box from the taskbar to declutter it. Open Start and type to search instead.",
                TweakRisk.Optional, false, false, true,
                Cu(@"Software\Microsoft\Windows\CurrentVersion\Search", "SearchboxTaskbarMode", 0)));

            list.Add(Tweak("power-plan", "performance", "Power & legacy services",
                "Switch to High Performance power plan",
                "Use the High Performance plan when available. Laptops may use more battery; unavailable plans are skipped safely.",
                TweakRisk.Optional, false, true, true,
                ChangeDef.PowerPlan(HighPerformanceGuid)));

            list.Add(Tweak("legacy-services", "performance", "Power & legacy services",
                "Disable legacy and rarely used services",
                "Stop Downloaded Maps Manager, Fax, Remote Registry, Retail Demo and Media Player network sharing services.",
                TweakRisk.Advanced, false, false, true,
                ChangeDef.Service("MapsBroker"),
                ChangeDef.Service("Fax"),
                ChangeDef.Service("RemoteRegistry"),
                ChangeDef.Service("RetailDemo"),
                ChangeDef.Service("WMPNetworkSvc")));

            list.Add(Tweak("sysmain", "performance", "Power & legacy services",
                "Disable SysMain (Superfetch)",
                "Stop SysMain to reduce background disk activity. App launches may become slower on older mechanical drives.",
                TweakRisk.Advanced, false, false, true,
                ChangeDef.Service("SysMain")));

            list.Add(Tweak("power-throttling", "performance", "Power & legacy services",
                "Disable EcoQoS power throttling",
                "Stop Windows from throttling background apps to save power. Best for desktops and plugged-in laptops.",
                TweakRisk.Advanced, false, false, true,
                Lm(@"SYSTEM\CurrentControlSet\Control\Power\PowerThrottling", "PowerThrottlingOff", 1)));

            list.Add(Tweak("ntfs-tuning", "performance", "Storage & maintenance",
                "Tune NTFS for faster file access",
                "Disable NTFS last-access timestamps and 8.3 short file names for less disk write overhead on modern drives.",
                TweakRisk.Optional, false, true, true,
                Lm(@"SYSTEM\CurrentControlSet\Control\FileSystem", "NtfsDisableLastAccessUpdate", 1),
                Lm(@"SYSTEM\CurrentControlSet\Control\FileSystem", "NtfsDisable8dot3NameCreation", 1)));

            list.Add(Tweak("prefetch-off", "performance", "Storage & maintenance",
                "Disable prefetching",
                "Stop Windows prefetching and Superfetch file data into memory. Best used together with disabling SysMain on SSDs.",
                TweakRisk.Advanced, false, false, true,
                Lm(@"SYSTEM\CurrentControlSet\Control\Session Manager\Memory Management\PrefetchParameters", "EnablePrefetcher", 0),
                Lm(@"SYSTEM\CurrentControlSet\Control\Session Manager\Memory Management\PrefetchParameters", "EnableSuperfetch", 0)));

            list.Add(Tweak("maintenance-off", "performance", "Storage & maintenance",
                "Disable automatic maintenance",
                "Disable the scheduled Automatic Maintenance window so Windows does not run background tasks on its own schedule.",
                TweakRisk.Advanced, false, false, true,
                Lm(@"SOFTWARE\Microsoft\Windows NT\CurrentVersion\Schedule\Maintenance", "MaintenanceDisabled", 1)));

            list.Add(Tweak("aero-shake", "performance", "Responsiveness & interface",
                "Turn off Aero Shake",
                "Stop shaking a window with the mouse from minimizing every other window. The rest of window snapping keeps working.",
                TweakRisk.Optional, false, false, true,
                Cu(@"Software\Policies\Microsoft\Windows\Explorer", "NoWindowMinimizingShortcuts", 1)));

            list.Add(Tweak("hibernation-off", "performance", "Power & legacy services",
                "Disable hibernation",
                "Turn off hibernation to reclaim disk space. Fast Startup also stops working until hibernation is enabled again.",
                TweakRisk.Advanced, false, false, true,
                Lm(@"SYSTEM\CurrentControlSet\Control\Power", "HibernateEnabled", 0),
                Lm(@"SYSTEM\CurrentControlSet\Control\Power", "HibernateEnabledDefault", 0)));

            list.Add(Tweak("fast-startup", "performance", "Power & legacy services",
                "Disable Fast Startup",
                "Disable Fast Startup so shutdown fully closes apps and sessions. Boot may take slightly longer on mechanical drives.",
                TweakRisk.Optional, false, false, true,
                Lm(@"SYSTEM\CurrentControlSet\Control\Session Manager\Power", "HiberbootEnabled", 0)));

            list.Add(Tweak("usb-suspend", "performance", "Power & legacy services",
                "Stop USB selective suspend",
                "Keep USB devices powered instead of letting Windows suspend them to save energy. Helps with dropouts and input lag.",
                TweakRisk.Optional, false, false, true,
                Lm(@"SYSTEM\CurrentControlSet\Services\USB", "DisableSelectiveSuspend", 1)));

            list.Add(Gaming(Tweak("game-mode", "gaming", "Game Mode & capture",
                "Enable Game Mode",
                "Keep Windows Game Mode on so the scheduler gives games priority and reduces background interruptions while playing.",
                TweakRisk.Recommended, false, false, true,
                Cu(@"Software\Microsoft\GameBar", "AutoGameModeEnabled", 1),
                Cu(@"Software\Microsoft\GameBar", "AllowAutoGameMode", 1))));

            list.Add(Gaming(Tweak("gamedvr-tips", "gaming", "Game Mode & capture",
                "Hide Game Bar tips on launch",
                "Stop Game Bar tips and the welcome panel from appearing when a game starts or when you open Game Bar with Win+G.",
                TweakRisk.Optional, false, false, true,
                Cu(@"Software\Microsoft\Windows\CurrentVersion\GameDVR", "ShowStartupPanel", 0),
                Cu(@"Software\Microsoft\GameBar", "ShowStartupPanel", 0))));

            list.Add(Gaming(Tweak("gamedvr-history", "gaming", "Game Mode & capture",
                "Turn off background game history",
                "Disable the rolling game capture buffer that records recent gameplay so you can save a clip after the fact.",
                TweakRisk.Optional, false, false, true,
                Cu(@"Software\Microsoft\Windows\CurrentVersion\GameDVR", "HistoricalCaptureEnabled", 0))));

            TweakDef hags = Gaming(Tweak("hags", "gaming", "Graphics & latency",
                "Enable GPU hardware scheduling",
                "Enable Hardware-Accelerated GPU Scheduling for lower latency on supported graphics cards. Unsupported GPUs ignore it.",
                TweakRisk.Optional, false, false, true,
                Lm(@"SYSTEM\CurrentControlSet\Control\GraphicsDrivers", "HwSchMode", 2)));
            hags.MinBuild = 19041;
            list.Add(hags);

            list.Add(Gaming(Tweak("fullscreen-opt", "gaming", "Graphics & latency",
                "Disable fullscreen optimizations",
                "Skip the Windows fullscreen optimization layer for games using exclusive fullscreen behavior. Some games may prefer it on.",
                TweakRisk.Optional, false, false, true,
                Cu(@"System\GameConfigStore", "GameDVR_FSEBehaviorMode", 2),
                Cu(@"System\GameConfigStore", "GameDVR_HonorUserFSEBehaviorMode", 1),
                Cu(@"System\GameConfigStore", "GameDVR_DXGIHonorFSEWindowsCompatible", 1),
                Cu(@"System\GameConfigStore", "GameDVR_EFSEFeatureFlags", 0))));

            list.Add(Tweak("xbox-services", "gaming", "Background load",
                "Disable Xbox background services",
                "Disable Xbox sign-in, save, input and networking services plus their task. Game Pass and Xbox sign-in will not work.",
                TweakRisk.Advanced, false, false, true,
                ChangeDef.Service("XblAuthManager"),
                ChangeDef.Service("XblGameSave"),
                ChangeDef.Service("XboxGipSvc"),
                ChangeDef.Service("XboxNetApiSvc"),
                ChangeDef.ScheduledTask(@"\Microsoft\Windows\XblGameSave\XblGameSaveTask")));

            foreach (string gamingId in new string[] { "game-dvr", "foreground-priority", "mouse-accel", "menu-delay", "startup-delay", "power-plan", "power-throttling" })
            {
                foreach (TweakDef t in list)
                {
                    if (t.Id == gamingId) { t.InGaming = true; break; }
                }
            }

            return list;
        }

        private static AppDef App(string id, string title, string monogram, int tone, string desc, params string[] packages)
        {
            AppDef a = new AppDef();
            a.Id = id;
            a.Title = title;
            a.Monogram = monogram;
            a.Tone = tone;
            a.Description = desc;
            if (packages == null || packages.Length == 0) a.Packages = new string[] { id };
            else a.Packages = packages;
            return a;
        }

        private static List<AppDef> BuildApps()
        {
            List<AppDef> list = new List<AppDef>();
            list.Add(App("Microsoft.BingNews", "Microsoft News", "N", 0, "News feed and MSN content app."));
            list.Add(App("Microsoft.BingWeather", "Weather", "W", 1, "Forecast app. The taskbar weather widget may prompt to reinstall it."));
            list.Add(App("Microsoft.MicrosoftSolitaireCollection", "Solitaire Collection", "S", 4, "Built-in card games bundle with ads."));
            list.Add(App("Clipchamp.Clipchamp", "Clipchamp", "C", 2, "Preinstalled video editor on Windows 11."));
            list.Add(App("Microsoft.GetHelp", "Get Help", "?", 3, "Support app that links to Microsoft help articles."));
            list.Add(App("Microsoft.Getstarted", "Tips", "T", 4, "Getting-started tips and onboarding app."));
            list.Add(App("Microsoft.WindowsFeedbackHub", "Feedback Hub", "F", 0, "Send feedback and bug reports to Microsoft."));
            list.Add(App("Microsoft.549981C3F5F10", "Cortana", "C", 5, "Legacy voice assistant app."));
            list.Add(App("Microsoft.SkypeApp", "Skype", "S", 1, "Preinstalled Skype consumer app."));
            list.Add(App("teams", "Teams (preinstalled)", "T", 3, "Preinstalled Microsoft Teams app. Reinstall it if you use Teams.", "MicrosoftTeams", "MSTeams"));
            list.Add(App("Microsoft.YourPhone", "Phone Link", "P", 2, "Link your phone to Windows (package name YourPhone)."));
            list.Add(App("Microsoft.People", "People", "P", 4, "Legacy contacts app."));
            list.Add(App("microsoft.windowscommunicationsapps", "Mail and Calendar", "M", 0, "Legacy Mail and Calendar app. New Outlook is a separate entry."));
            list.Add(App("Microsoft.WindowsMaps", "Maps", "M", 3, "Offline maps and navigation app."));
            list.Add(App("Microsoft.MixedReality.Portal", "Mixed Reality Portal", "V", 2, "Portal for Windows Mixed Reality headsets."));
            list.Add(App("Microsoft.Microsoft3DViewer", "3D Viewer", "3", 1, "View 3D models and mixed-reality content."));
            list.Add(App("Microsoft.MSPaint", "Paint 3D", "P", 4, "Legacy 3D painting app. Classic Paint is not affected."));
            list.Add(App("Microsoft.Office.OneNote", "OneNote for Windows 10", "O", 5, "Legacy Store version of OneNote. Desktop Office is not affected."));
            list.Add(App("Microsoft.MicrosoftOfficeHub", "Microsoft 365 (Office Hub)", "O", 1, "Promotional Office hub. Installed Office apps are not affected."));
            list.Add(App("Microsoft.ZuneMusic", "Groove Music / Media Player", "M", 2, "Groove Music on Windows 10; Media Player on some Windows 11 installs."));
            list.Add(App("Microsoft.ZuneVideo", "Movies & TV", "M", 0, "Movies & TV player app."));
            list.Add(App("Microsoft.XboxApp", "Xbox", "X", 3, "Xbox console companion. Game Pass and Xbox Identity are not removed."));
            list.Add(App("Microsoft.XboxGamingOverlay", "Xbox Game Bar", "G", 3, "Overlay and widgets for gaming, opened with Win+G."));
            list.Add(App("Microsoft.Windows.DevHome", "Dev Home", "D", 2, "Dashboard for developers on Windows 11."));
            list.Add(App("Microsoft.OutlookForWindows", "Outlook (new)", "O", 0, "Preinstalled new Outlook app. Classic Outlook is not affected."));
            list.Add(App("Microsoft.OneConnect", "OneConnect", "1", 4, "Legacy mobile data top-up app on Windows 10."));
            list.Add(App("Microsoft.WindowsSoundRecorder", "Voice Recorder", "V", 5, "Simple audio recording app."));
            list.Add(App("Microsoft.MicrosoftStickyNotes", "Sticky Notes", "S", 4, "Quick notes that can sync with OneNote."));
            list.Add(App("Microsoft.Whiteboard", "Whiteboard", "W", 1, "Collaborative canvas app for sketching ideas."));
            list.Add(App("Microsoft.PowerAutomateDesktop", "Power Automate", "A", 2, "Desktop workflow automation tool."));
            list.Add(App("Microsoft.BingFinance", "MSN Money", "M", 3, "Legacy finance and market app on Windows 10."));
            list.Add(App("Microsoft.BingSports", "MSN Sports", "S", 1, "Legacy sports scores and news app on Windows 10."));
            list.Add(App("Microsoft.WindowsAlarms", "Alarms & Clock", "A", 0, "Alarms, timers, stopwatch and world clock."));
            list.Add(App("Microsoft.Todos", "Microsoft To Do", "T", 2, "Task list app that can sync with a Microsoft account."));
            list.Add(App("Microsoft.Copilot", "Copilot", "C", 5, "Preinstalled Copilot assistant app on newer Windows 11 builds."));
            list.Add(App("MicrosoftCorporationII.QuickAssist", "Quick Assist", "Q", 0, "Remote assistance app. You can still download it from the Store."));
            list.Add(App("MicrosoftCorporationII.MicrosoftFamily", "Microsoft Family", "F", 1, "Family safety app on Windows 11."));
            list.Add(App("Microsoft.Print3D", "Print 3D", "3", 2, "Legacy 3D printing app."));
            list.Add(App("Microsoft.NetworkSpeedTest", "Network Speed Test", "N", 3, "Legacy internet speed test app."));
            list.Add(App("Microsoft.BingTranslator", "Microsoft Translator", "T", 4, "Preinstalled translation app on some Windows builds."));
            list.Add(App("Microsoft.MicrosoftPowerBIForWindows", "Power BI", "P", 1, "Legacy Power BI dashboard app."));
            list.Add(App("Microsoft.MicrosoftJournal", "Windows Journal", "J", 5, "Legacy note-taking app for pen input."));
            list.Add(App("Microsoft.Wallet", "Microsoft Pay", "W", 0, "Legacy wallet and payments app."));
            list.Add(App("Microsoft.Windows.Photos", "Photos", "P", 0, "Built-in image viewer and gallery. PNG and JPEG files open here by default."));
            list.Add(App("Microsoft.WindowsCamera", "Camera", "C", 3, "Webcam and video capture app for photos, videos and document scans."));
            list.Add(App("Microsoft.MSNHealthandFitness", "Health & Fitness", "H", 4, "MSN step, workout and health tracking app on Windows 10."));
            return list;
        }
    }
}
