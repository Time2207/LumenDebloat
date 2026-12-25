using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.NetworkInformation;
using System.Net.Sockets;
using System.Runtime.InteropServices;
using System.Security;
using System.Security.Principal;
using System.Text;
using System.Threading;
using System.Xml;
using System.Xml.Linq;
using Microsoft.Win32;

namespace Lumen
{
    public static class AppPaths
    {
        public const string ProductName = "Lumen Debloat";
        public const string Version = "1.2.0";

        public static string DataDir
        {
            get
            {
                return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "LumenDebloat");
            }
        }

        public static string BackupsDir { get { return Path.Combine(DataDir, "Backups"); } }
        public static string ReportsDir { get { return Path.Combine(DataDir, "Reports"); } }
        public static string SettingsFile { get { return Path.Combine(DataDir, "settings.xml"); } }
        public static string ActivityFile { get { return Path.Combine(DataDir, "activity.log"); } }

        public static void Ensure()
        {
            Directory.CreateDirectory(DataDir);
            Directory.CreateDirectory(BackupsDir);
        }
    }

    public static class ByteFormat
    {
        public static string Format(long bytes)
        {
            if (bytes < 0) return "—";
            if (bytes < 1024) return bytes.ToString(CultureInfo.InvariantCulture) + " B";
            double value = bytes;
            string[] units = new string[] { "KB", "MB", "GB", "TB" };
            int unit = -1;
            do
            {
                value /= 1024.0;
                unit++;
            }
            while (value >= 1024.0 && unit < units.Length - 1);

            string fmt;
            if (value >= 100.0) fmt = "0";
            else if (value >= 10.0) fmt = "0.#";
            else fmt = "0.##";
            return value.ToString(fmt, CultureInfo.InvariantCulture) + " " + units[unit];
        }
    }

    public enum TweakRisk
    {
        Recommended,
        Optional,
        Advanced
    }

    public enum ChangeKind
    {
        Registry,
        Service,
        ScheduledTask,
        PowerPlan
    }

    public sealed class ChangeDef
    {
        public ChangeKind Kind;
        public RegistryHive Hive;
        public string KeyPath;
        public string ValueName;
        public RegistryValueKind RegistryKind;
        public object RegistryValue;
        public string ServiceName;
        public string TaskPath;
        public string PowerPlanGuid;

        public static ChangeDef Reg(RegistryHive hive, string keyPath, string valueName, RegistryValueKind kind, object value)
        {
            ChangeDef c = new ChangeDef();
            c.Kind = ChangeKind.Registry;
            c.Hive = hive;
            c.KeyPath = keyPath;
            c.ValueName = valueName;
            c.RegistryKind = kind;
            c.RegistryValue = value;
            return c;
        }

        public static ChangeDef RegDword(RegistryHive hive, string keyPath, string valueName, uint value)
        {
            return Reg(hive, keyPath, valueName, RegistryValueKind.DWord, value);
        }

        public static ChangeDef RegString(RegistryHive hive, string keyPath, string valueName, string value)
        {
            return Reg(hive, keyPath, valueName, RegistryValueKind.String, value);
        }

        public static ChangeDef Service(string name)
        {
            ChangeDef c = new ChangeDef();
            c.Kind = ChangeKind.Service;
            c.ServiceName = name;
            return c;
        }

        public static ChangeDef ScheduledTask(string path)
        {
            ChangeDef c = new ChangeDef();
            c.Kind = ChangeKind.ScheduledTask;
            c.TaskPath = path;
            return c;
        }

        public static ChangeDef PowerPlan(string guid)
        {
            ChangeDef c = new ChangeDef();
            c.Kind = ChangeKind.PowerPlan;
            c.PowerPlanGuid = guid;
            return c;
        }
    }

    public sealed class TweakDef
    {
        public string Id;
        public string Group;
        public string Section;
        public string Title;
        public string Description;
        public TweakRisk Risk;
        public bool InClean;
        public bool InBalanced;
        public bool InDeep;
        public bool InGaming;
        public int MinBuild;
        public List<ChangeDef> Changes = new List<ChangeDef>();

        public bool IsApplicable(int build)
        {
            return build >= MinBuild;
        }

        public bool InPreset(string preset)
        {
            if (preset == "clean") return InClean;
            if (preset == "balanced") return InBalanced;
            if (preset == "deep") return InDeep;
            if (preset == "gaming") return InGaming;
            return false;
        }
    }

    public sealed class AppDef
    {
        public string Id;
        public string[] Packages;
        public string Title;
        public string Description;
        public string Monogram;
        public int Tone;
    }

    public sealed class OsInfo
    {
        public string Caption;
        public string Version;
        public int Build;
        public string Architecture;
        public bool IsWindows11;
        public string ShortVersion;

        public static OsInfo Detect()
        {
            OsInfo info = new OsInfo();
            int build = 0;
            int ubr = 0;
            string product = null;
            string display = null;
            int.TryParse(ReadHklmString(@"SOFTWARE\Microsoft\Windows NT\CurrentVersion", "CurrentBuildNumber"), out build);
            if (build == 0) build = Environment.OSVersion.Version.Build;
            string ubrText = ReadHklmString(@"SOFTWARE\Microsoft\Windows NT\CurrentVersion", "UBR");
            if (!int.TryParse(ubrText, out ubr)) ubr = 0;
            product = ReadHklmString(@"SOFTWARE\Microsoft\Windows NT\CurrentVersion", "ProductName");
            display = ReadHklmString(@"SOFTWARE\Microsoft\Windows NT\CurrentVersion", "DisplayVersion");
            if (string.IsNullOrEmpty(display)) display = ReadHklmString(@"SOFTWARE\Microsoft\Windows NT\CurrentVersion", "ReleaseId");

            info.Build = build;
            info.IsWindows11 = build >= 22000;
            if (!string.IsNullOrEmpty(product) && info.IsWindows11)
            {
                product = product.Replace("Windows 10", "Windows 11");
            }
            if (string.IsNullOrEmpty(product)) product = info.IsWindows11 ? "Windows 11" : "Windows 10";
            info.Caption = product;
            info.Architecture = Environment.Is64BitOperatingSystem ? "64-bit" : "32-bit";
            info.ShortVersion = string.IsNullOrEmpty(display) ? ("Build " + build.ToString(CultureInfo.InvariantCulture)) : display;
            info.Version = (string.IsNullOrEmpty(display) ? "" : display + "  ·  ") + "Build " + build.ToString(CultureInfo.InvariantCulture) + (ubr > 0 ? "." + ubr.ToString(CultureInfo.InvariantCulture) : "");
            return info;
        }

        private static string ReadHklmString(string path, string name)
        {
            try
            {
                using (RegistryKey key = RegistryKey.OpenBaseKey(RegistryHive.LocalMachine, RegistryView.Registry64).OpenSubKey(path, false))
                {
                    if (key == null) return null;
                    object v = key.GetValue(name, null);
                    return v == null ? null : Convert.ToString(v, CultureInfo.InvariantCulture);
                }
            }
            catch
            {
                return null;
            }
        }
    }

    public static class Elevation
    {
        public static bool IsAdministrator()
        {
            try
            {
                using (WindowsIdentity identity = WindowsIdentity.GetCurrent())
                {
                    WindowsPrincipal principal = new WindowsPrincipal(identity);
                    return principal.IsInRole(WindowsBuiltInRole.Administrator);
                }
            }
            catch
            {
                return false;
            }
        }
    }

    public static class RegistryValueCodec
    {
        public static object ToNative(RegistryValueKind kind, object value)
        {
            if (value == null) return null;
            if (kind == RegistryValueKind.DWord)
            {
                if (value is int) return value;
                uint u = Convert.ToUInt32(value, CultureInfo.InvariantCulture);
                return unchecked((int)u);
            }
            if (kind == RegistryValueKind.QWord)
            {
                if (value is long) return value;
                ulong u = Convert.ToUInt64(value, CultureInfo.InvariantCulture);
                return unchecked((long)u);
            }
            return value;
        }

        public static string Encode(RegistryValueKind kind, object value)
        {
            if (value == null) return "";
            switch (kind)
            {
                case RegistryValueKind.DWord:
                    if (value is int) return unchecked((uint)(int)value).ToString(CultureInfo.InvariantCulture);
                    return Convert.ToUInt32(value, CultureInfo.InvariantCulture).ToString(CultureInfo.InvariantCulture);
                case RegistryValueKind.QWord:
                    if (value is long) return unchecked((ulong)(long)value).ToString(CultureInfo.InvariantCulture);
                    return Convert.ToUInt64(value, CultureInfo.InvariantCulture).ToString(CultureInfo.InvariantCulture);
                case RegistryValueKind.Binary:
                    return Convert.ToBase64String((byte[])value);
                case RegistryValueKind.MultiString:
                    return string.Join("\n", (string[])value);
                default:
                    return Convert.ToString(value, CultureInfo.InvariantCulture);
            }
        }

        public static object Decode(RegistryValueKind kind, string text, List<string> multiItems)
        {
            if (kind == RegistryValueKind.DWord)
            {
                return unchecked((int)uint.Parse(text, CultureInfo.InvariantCulture));
            }
            if (kind == RegistryValueKind.QWord)
            {
                return unchecked((long)ulong.Parse(text, CultureInfo.InvariantCulture));
            }
            if (kind == RegistryValueKind.Binary)
            {
                return string.IsNullOrEmpty(text) ? new byte[0] : Convert.FromBase64String(text);
            }
            if (kind == RegistryValueKind.MultiString)
            {
                return multiItems == null ? new string[0] : multiItems.ToArray();
            }
            if (kind == RegistryValueKind.None)
            {
                return new byte[0];
            }
            return text ?? "";
        }
    }

    public static class ServiceTools
    {
        private const uint SC_MANAGER_CONNECT = 0x0001;
        private const uint SERVICE_QUERY_STATUS = 0x0004;
        private const uint SERVICE_STOP = 0x0004;
        private const uint SERVICE_CHANGE_CONFIG = 0x0002;
        private const uint SERVICE_START = 0x0010;
        private const uint SERVICE_NO_CHANGE = 0xFFFFFFFF;
        private const uint SERVICE_CONTROL_STOP = 0x00000001;
        private const uint SERVICE_STOPPED = 1;
        private const uint SERVICE_RUNNING = 4;
        private const int ERROR_SERVICE_NOT_ACTIVE = 1062;
        private const int ERROR_SERVICE_ALREADY_RUNNING = 1056;

        [StructLayout(LayoutKind.Sequential)]
        private struct SERVICE_STATUS
        {
            public uint dwServiceType;
            public uint dwCurrentState;
            public uint dwControlsAccepted;
            public uint dwWin32ExitCode;
            public uint dwServiceSpecificExitCode;
            public uint dwCheckPoint;
            public uint dwWaitHint;
        }

        [DllImport("advapi32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
        private static extern IntPtr OpenSCManager(string machineName, string databaseName, uint access);

        [DllImport("advapi32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
        private static extern IntPtr OpenService(IntPtr scManager, string serviceName, uint access);

        [DllImport("advapi32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
        private static extern bool ChangeServiceConfig(IntPtr service, uint serviceType, uint startType, uint errorControl,
            string binaryPathName, string loadOrderGroup, IntPtr tagId, string dependencies, string serviceStartName,
            string password, string displayName);

        [DllImport("advapi32.dll", SetLastError = true)]
        private static extern bool ControlService(IntPtr service, uint control, ref SERVICE_STATUS status);

        [DllImport("advapi32.dll", SetLastError = true)]
        private static extern bool QueryServiceStatus(IntPtr service, ref SERVICE_STATUS status);

        [DllImport("advapi32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
        private static extern bool StartService(IntPtr service, uint numArgs, string[] args);

        [DllImport("advapi32.dll", SetLastError = true)]
        private static extern bool CloseServiceHandle(IntPtr handle);

        public static uint ReadStartType(string name)
        {
            try
            {
                using (RegistryKey key = RegistryKey.OpenBaseKey(RegistryHive.LocalMachine, RegistryView.Registry64).OpenSubKey(@"SYSTEM\CurrentControlSet\Services\" + name, false))
                {
                    if (key == null) return 0;
                    object v = key.GetValue("Start", null);
                    if (v == null) return 0;
                    return unchecked((uint)Convert.ToInt32(v, CultureInfo.InvariantCulture));
                }
            }
            catch
            {
                return 0;
            }
        }

        public static bool IsRunning(string name)
        {
            IntPtr scm = IntPtr.Zero;
            IntPtr svc = IntPtr.Zero;
            try
            {
                scm = OpenSCManager(null, null, SC_MANAGER_CONNECT);
                if (scm == IntPtr.Zero) return false;
                svc = OpenService(scm, name, SERVICE_QUERY_STATUS);
                if (svc == IntPtr.Zero) return false;
                SERVICE_STATUS status = new SERVICE_STATUS();
                if (!QueryServiceStatus(svc, ref status)) return false;
                return status.dwCurrentState == SERVICE_RUNNING;
            }
            catch
            {
                return false;
            }
            finally
            {
                if (svc != IntPtr.Zero) CloseServiceHandle(svc);
                if (scm != IntPtr.Zero) CloseServiceHandle(scm);
            }
        }

        public static bool SetStartType(string name, uint startType, out string error)
        {
            error = null;
            IntPtr scm = IntPtr.Zero;
            IntPtr svc = IntPtr.Zero;
            try
            {
                scm = OpenSCManager(null, null, SC_MANAGER_CONNECT);
                if (scm == IntPtr.Zero)
                {
                    error = new System.ComponentModel.Win32Exception(Marshal.GetLastWin32Error()).Message;
                    return false;
                }
                svc = OpenService(scm, name, SERVICE_CHANGE_CONFIG);
                if (svc == IntPtr.Zero)
                {
                    error = new System.ComponentModel.Win32Exception(Marshal.GetLastWin32Error()).Message;
                    return false;
                }
                if (!ChangeServiceConfig(svc, SERVICE_NO_CHANGE, startType, SERVICE_NO_CHANGE, null, null, IntPtr.Zero, null, null, null, null))
                {
                    error = new System.ComponentModel.Win32Exception(Marshal.GetLastWin32Error()).Message;
                    return false;
                }
                return true;
            }
            catch (Exception ex)
            {
                error = ex.Message;
                return false;
            }
            finally
            {
                if (svc != IntPtr.Zero) CloseServiceHandle(svc);
                if (scm != IntPtr.Zero) CloseServiceHandle(scm);
            }
        }

        public static bool StopService(string name, out string error)
        {
            error = null;
            IntPtr scm = IntPtr.Zero;
            IntPtr svc = IntPtr.Zero;
            try
            {
                scm = OpenSCManager(null, null, SC_MANAGER_CONNECT);
                if (scm == IntPtr.Zero)
                {
                    error = new System.ComponentModel.Win32Exception(Marshal.GetLastWin32Error()).Message;
                    return false;
                }
                svc = OpenService(scm, name, SERVICE_STOP | SERVICE_QUERY_STATUS);
                if (svc == IntPtr.Zero)
                {
                    int code = Marshal.GetLastWin32Error();
                    if (code == ERROR_SERVICE_NOT_ACTIVE) return true;
                    error = new System.ComponentModel.Win32Exception(code).Message;
                    return false;
                }
                SERVICE_STATUS status = new SERVICE_STATUS();
                if (!ControlService(svc, SERVICE_CONTROL_STOP, ref status))
                {
                    int code = Marshal.GetLastWin32Error();
                    if (code == ERROR_SERVICE_NOT_ACTIVE) return true;
                    error = new System.ComponentModel.Win32Exception(code).Message;
                    return false;
                }
                for (int i = 0; i < 30; i++)
                {
                    SERVICE_STATUS poll = new SERVICE_STATUS();
                    if (!QueryServiceStatus(svc, ref poll)) break;
                    if (poll.dwCurrentState == SERVICE_STOPPED) break;
                    Thread.Sleep(100);
                }
                return true;
            }
            catch (Exception ex)
            {
                error = ex.Message;
                return false;
            }
            finally
            {
                if (svc != IntPtr.Zero) CloseServiceHandle(svc);
                if (scm != IntPtr.Zero) CloseServiceHandle(scm);
            }
        }

        public static bool StartServiceByName(string name, out string error)
        {
            error = null;
            IntPtr scm = IntPtr.Zero;
            IntPtr svc = IntPtr.Zero;
            try
            {
                scm = OpenSCManager(null, null, SC_MANAGER_CONNECT);
                if (scm == IntPtr.Zero)
                {
                    error = new System.ComponentModel.Win32Exception(Marshal.GetLastWin32Error()).Message;
                    return false;
                }
                svc = OpenService(scm, name, SERVICE_START | SERVICE_QUERY_STATUS);
                if (svc == IntPtr.Zero)
                {
                    error = new System.ComponentModel.Win32Exception(Marshal.GetLastWin32Error()).Message;
                    return false;
                }
                if (!StartService(svc, 0, null))
                {
                    int code = Marshal.GetLastWin32Error();
                    if (code == ERROR_SERVICE_ALREADY_RUNNING) return true;
                    error = new System.ComponentModel.Win32Exception(code).Message;
                    return false;
                }
                for (int i = 0; i < 20; i++)
                {
                    SERVICE_STATUS poll = new SERVICE_STATUS();
                    if (!QueryServiceStatus(svc, ref poll)) break;
                    if (poll.dwCurrentState == SERVICE_RUNNING) break;
                    Thread.Sleep(100);
                }
                return true;
            }
            catch (Exception ex)
            {
                error = ex.Message;
                return false;
            }
            finally
            {
                if (svc != IntPtr.Zero) CloseServiceHandle(svc);
                if (scm != IntPtr.Zero) CloseServiceHandle(scm);
            }
        }
    }

    public static class NativeTools
    {
        [DllImport("shell32.dll")]
        private static extern void SHChangeNotify(int eventId, uint flags, IntPtr item1, IntPtr item2);

        [DllImport("user32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
        private static extern IntPtr SendMessageTimeout(IntPtr hWnd, uint msg, UIntPtr wParam, string lParam, uint flags, uint timeout, out UIntPtr result);

        public static void NotifyFileAssociations()
        {
            try { SHChangeNotify(0x08000000, 0, IntPtr.Zero, IntPtr.Zero); }
            catch { }
        }

        public static void NotifyThemeChanged()
        {
            try
            {
                UIntPtr result;
                SendMessageTimeout(new IntPtr(0xffff), 0x001A, UIntPtr.Zero, "ImmersiveColorSet", 2, 1000, out result);
            }
            catch { }
        }

        public static int Run(string fileName, string arguments, int timeoutMs, out string output)
        {
            output = "";
            try
            {
                ProcessStartInfo psi = new ProcessStartInfo(fileName, arguments);
                psi.UseShellExecute = false;
                psi.CreateNoWindow = true;
                psi.RedirectStandardOutput = true;
                psi.RedirectStandardError = true;
                using (Process process = new Process())
                {
                    process.StartInfo = psi;
                    StringBuilder buffer = new StringBuilder();
                    object gate = new object();
                    process.OutputDataReceived += delegate(object sender, DataReceivedEventArgs e)
                    {
                        if (e.Data != null) lock (gate) { buffer.AppendLine(e.Data); }
                    };
                    process.ErrorDataReceived += delegate(object sender, DataReceivedEventArgs e)
                    {
                        if (e.Data != null) lock (gate) { buffer.AppendLine(e.Data); }
                    };
                    process.Start();
                    process.BeginOutputReadLine();
                    process.BeginErrorReadLine();
                    if (!process.WaitForExit(timeoutMs))
                    {
                        try { process.Kill(); } catch { }
                        output = "Timed out.";
                        return -1;
                    }
                    process.WaitForExit();
                    lock (gate) { output = buffer.ToString().Trim(); }
                    return process.ExitCode;
                }
            }
            catch (Exception ex)
            {
                output = ex.Message;
                return -1;
            }
        }

        public static int RunPowerShell(string script, int timeoutMs, out string output)
        {
            string encoded = Convert.ToBase64String(Encoding.Unicode.GetBytes(script));
            return Run("powershell.exe", "-NoProfile -NonInteractive -ExecutionPolicy Bypass -EncodedCommand " + encoded, timeoutMs, out output);
        }

        public static bool DisableScheduledTask(string taskPath, out string error)
        {
            string output;
            string args = "/Change /TN \"" + taskPath + "\" /Disable";
            int code = Run("schtasks.exe", args, 15000, out output);
            error = code == 0 ? null : output;
            return code == 0;
        }

        public static bool EnableScheduledTask(string taskPath, out string error)
        {
            string output;
            string args = "/Change /TN \"" + taskPath + "\" /Enable";
            int code = Run("schtasks.exe", args, 15000, out output);
            error = code == 0 ? null : output;
            return code == 0;
        }

        private static readonly System.Text.RegularExpressions.Regex GuidRegex =
            new System.Text.RegularExpressions.Regex(@"[0-9a-fA-F]{8}-[0-9a-fA-F]{4}-[0-9a-fA-F]{4}-[0-9a-fA-F]{4}-[0-9a-fA-F]{12}", System.Text.RegularExpressions.RegexOptions.Compiled);

        public static string GetActivePowerPlan()
        {
            string output;
            if (Run("powercfg.exe", "/getactivescheme", 10000, out output) != 0) return null;
            System.Text.RegularExpressions.Match m = GuidRegex.Match(output);
            return m.Success ? m.Value.ToLowerInvariant() : null;
        }

        public static bool PowerPlanExists(string guid)
        {
            string output;
            if (Run("powercfg.exe", "/list", 10000, out output) != 0) return false;
            return output.IndexOf(guid, StringComparison.OrdinalIgnoreCase) >= 0;
        }

        public static bool SetActivePowerPlan(string guid, out string error)
        {
            string output;
            int code = Run("powercfg.exe", "/setactive " + guid, 10000, out output);
            error = code == 0 ? null : output;
            return code == 0;
        }
    }

    public sealed class RegistryBackup
    {
        public RegistryHive Hive;
        public string KeyPath;
        public string ValueName;
        public bool Existed;
        public RegistryValueKind Kind = RegistryValueKind.String;
        public object Value;
    }

    public sealed class ServiceBackup
    {
        public string Name;
        public uint PreviousStart;
        public bool WasRunning;
    }

    public sealed class TaskBackup
    {
        public string Path;
    }

    public sealed class PowerBackup
    {
        public string PreviousGuid;
        public string AppliedGuid;
    }

    public sealed class AppliedTweakRef
    {
        public string Id;
        public string Title;
    }

    public sealed class RemovedAppRecord
    {
        public string AppId;
        public string Title;
        public int Packages;
    }

    public sealed class BackupInfo
    {
        public string FilePath;
        public DateTime Created;
        public string Label;
        public int RegistryCount;
        public int ServiceCount;
        public int TaskCount;
        public int PowerCount;
        public int RemovedAppCount;
        public bool Reverted;
        public int RestorableCount { get { return RegistryCount + ServiceCount + TaskCount + PowerCount; } }
    }

    public sealed class BackupSession
    {
        public string FilePath;
        public DateTime Created = DateTime.Now;
        public string Label = "Custom";
        public string AppVersion = AppPaths.Version;
        public List<RegistryBackup> Registry = new List<RegistryBackup>();
        public List<ServiceBackup> Services = new List<ServiceBackup>();
        public List<TaskBackup> Tasks = new List<TaskBackup>();
        public List<PowerBackup> Power = new List<PowerBackup>();
        public List<AppliedTweakRef> Tweaks = new List<AppliedTweakRef>();
        public List<RemovedAppRecord> RemovedApps = new List<RemovedAppRecord>();
        public bool Reverted;
        public DateTime? RevertedAt;

        public int RestorableCount { get { return Registry.Count + Services.Count + Tasks.Count + Power.Count; } }

        public BackupInfo ToInfo()
        {
            BackupInfo info = new BackupInfo();
            info.FilePath = FilePath;
            info.Created = Created;
            info.Label = Label;
            info.RegistryCount = Registry.Count;
            info.ServiceCount = Services.Count;
            info.TaskCount = Tasks.Count;
            info.PowerCount = Power.Count;
            info.RemovedAppCount = RemovedApps.Count;
            info.Reverted = Reverted;
            return info;
        }
    }

    public sealed class BackupManager
    {
        public string RootDir;

        public BackupManager(string rootDir)
        {
            RootDir = rootDir;
        }

        public BackupSession Save(BackupSession session)
        {
            if (session == null) throw new ArgumentNullException("session");
            Directory.CreateDirectory(RootDir);
            if (string.IsNullOrEmpty(session.FilePath))
            {
                string stamp = session.Created.ToString("yyyyMMdd-HHmmss", CultureInfo.InvariantCulture);
                string path = Path.Combine(RootDir, "backup-" + stamp + ".xml");
                int n = 2;
                while (File.Exists(path))
                {
                    path = Path.Combine(RootDir, "backup-" + stamp + "-" + n.ToString(CultureInfo.InvariantCulture) + ".xml");
                    n++;
                }
                session.FilePath = path;
            }

            string tmp = session.FilePath + ".tmp";
            XmlWriterSettings settings = new XmlWriterSettings();
            settings.Indent = true;
            settings.Encoding = new UTF8Encoding(false);
            settings.CloseOutput = true;
            using (XmlWriter w = XmlWriter.Create(tmp, settings))
            {
                w.WriteStartDocument();
                w.WriteStartElement("LumenBackup");
                w.WriteAttributeString("version", "1");
                w.WriteAttributeString("created", session.Created.ToString("o", CultureInfo.InvariantCulture));
                w.WriteAttributeString("label", session.Label ?? "Custom");
                w.WriteAttributeString("app", session.AppVersion ?? AppPaths.Version);
                w.WriteAttributeString("reverted", session.Reverted ? "true" : "false");
                if (session.RevertedAt.HasValue) w.WriteAttributeString("revertedAt", session.RevertedAt.Value.ToString("o", CultureInfo.InvariantCulture));

                w.WriteStartElement("Registry");
                foreach (RegistryBackup r in session.Registry)
                {
                    w.WriteStartElement("Entry");
                    w.WriteAttributeString("hive", r.Hive.ToString());
                    w.WriteAttributeString("key", r.KeyPath ?? "");
                    w.WriteAttributeString("name", r.ValueName ?? "");
                    w.WriteAttributeString("existed", r.Existed ? "true" : "false");
                    w.WriteAttributeString("kind", r.Kind.ToString());
                    if (r.Existed)
                    {
                        if (r.Kind == RegistryValueKind.MultiString)
                        {
                            w.WriteStartElement("Value");
                            string[] items = r.Value as string[];
                            if (items != null)
                            {
                                foreach (string item in items)
                                {
                                    w.WriteStartElement("Item");
                                    w.WriteString(item ?? "");
                                    w.WriteEndElement();
                                }
                            }
                            w.WriteEndElement();
                        }
                        else
                        {
                            w.WriteElementString("Value", RegistryValueCodec.Encode(r.Kind, r.Value));
                        }
                    }
                    w.WriteEndElement();
                }
                w.WriteEndElement();

                w.WriteStartElement("Services");
                foreach (ServiceBackup s in session.Services)
                {
                    w.WriteStartElement("Entry");
                    w.WriteAttributeString("name", s.Name ?? "");
                    w.WriteAttributeString("previousStart", s.PreviousStart.ToString(CultureInfo.InvariantCulture));
                    w.WriteAttributeString("wasRunning", s.WasRunning ? "true" : "false");
                    w.WriteEndElement();
                }
                w.WriteEndElement();

                w.WriteStartElement("Tasks");
                foreach (TaskBackup t in session.Tasks)
                {
                    w.WriteStartElement("Entry");
                    w.WriteAttributeString("path", t.Path ?? "");
                    w.WriteEndElement();
                }
                w.WriteEndElement();

                w.WriteStartElement("Power");
                foreach (PowerBackup p in session.Power)
                {
                    w.WriteStartElement("Entry");
                    w.WriteAttributeString("previous", p.PreviousGuid ?? "");
                    w.WriteAttributeString("applied", p.AppliedGuid ?? "");
                    w.WriteEndElement();
                }
                w.WriteEndElement();

                w.WriteStartElement("Tweaks");
                foreach (AppliedTweakRef t in session.Tweaks)
                {
                    w.WriteStartElement("Entry");
                    w.WriteAttributeString("id", t.Id ?? "");
                    w.WriteAttributeString("title", t.Title ?? "");
                    w.WriteEndElement();
                }
                w.WriteEndElement();

                w.WriteStartElement("RemovedApps");
                foreach (RemovedAppRecord a in session.RemovedApps)
                {
                    w.WriteStartElement("Entry");
                    w.WriteAttributeString("id", a.AppId ?? "");
                    w.WriteAttributeString("title", a.Title ?? "");
                    w.WriteAttributeString("packages", a.Packages.ToString(CultureInfo.InvariantCulture));
                    w.WriteEndElement();
                }
                w.WriteEndElement();

                w.WriteEndElement();
                w.WriteEndDocument();
            }

            if (File.Exists(session.FilePath)) File.Delete(session.FilePath);
            File.Move(tmp, session.FilePath);
            return session;
        }

        public BackupSession Load(string path)
        {
            if (string.IsNullOrEmpty(path)) throw new ArgumentException("A backup path is required.");
            if (!File.Exists(path)) throw new FileNotFoundException("The backup file could not be found.", path);
            XmlReaderSettings readerSettings = new XmlReaderSettings();
            readerSettings.DtdProcessing = DtdProcessing.Prohibit;
            readerSettings.XmlResolver = null;
            XDocument doc;
            using (XmlReader reader = XmlReader.Create(path, readerSettings))
            {
                doc = XDocument.Load(reader);
            }
            XElement root = doc.Root;
            if (root == null || root.Name.LocalName != "LumenBackup") throw new InvalidDataException("Not a Lumen backup file.");

            BackupSession s = new BackupSession();
            s.FilePath = path;
            DateTime created;
            if (DateTime.TryParse(Attr(root, "created"), CultureInfo.InvariantCulture, DateTimeStyles.RoundtripKind, out created)) s.Created = created;
            s.Label = Attr(root, "label") ?? "Custom";
            s.AppVersion = Attr(root, "app") ?? AppPaths.Version;
            s.Reverted = string.Equals(Attr(root, "reverted"), "true", StringComparison.OrdinalIgnoreCase);
            DateTime revertedAt;
            if (DateTime.TryParse(Attr(root, "revertedAt"), CultureInfo.InvariantCulture, DateTimeStyles.RoundtripKind, out revertedAt)) s.RevertedAt = revertedAt;

            XElement reg = root.Element("Registry");
            if (reg != null)
            {
                foreach (XElement e in reg.Elements("Entry"))
                {
                    RegistryBackup b = new RegistryBackup();
                    RegistryHive hive;
                    if (!Enum.TryParse<RegistryHive>(Attr(e, "hive"), out hive)) continue;
                    b.Hive = hive;
                    b.KeyPath = Attr(e, "key") ?? "";
                    b.ValueName = Attr(e, "name") ?? "";
                    b.Existed = string.Equals(Attr(e, "existed"), "true", StringComparison.OrdinalIgnoreCase);
                    RegistryValueKind kind;
                    if (!Enum.TryParse<RegistryValueKind>(Attr(e, "kind"), out kind)) kind = RegistryValueKind.String;
                    b.Kind = kind;
                    if (b.Existed)
                    {
                        XElement val = e.Element("Value");
                        if (kind == RegistryValueKind.MultiString)
                        {
                            List<string> items = new List<string>();
                            if (val != null)
                            {
                                foreach (XElement item in val.Elements("Item")) items.Add(item.Value);
                            }
                            b.Value = items.ToArray();
                        }
                        else
                        {
                            b.Value = RegistryValueCodec.Decode(kind, val == null ? "" : val.Value, null);
                        }
                    }
                    s.Registry.Add(b);
                }
            }

            XElement svcs = root.Element("Services");
            if (svcs != null)
            {
                foreach (XElement e in svcs.Elements("Entry"))
                {
                    ServiceBackup b = new ServiceBackup();
                    b.Name = Attr(e, "name") ?? "";
                    uint prev;
                    uint.TryParse(Attr(e, "previousStart"), NumberStyles.Integer, CultureInfo.InvariantCulture, out prev);
                    b.PreviousStart = prev;
                    b.WasRunning = string.Equals(Attr(e, "wasRunning"), "true", StringComparison.OrdinalIgnoreCase);
                    s.Services.Add(b);
                }
            }

            XElement tasks = root.Element("Tasks");
            if (tasks != null)
            {
                foreach (XElement e in tasks.Elements("Entry"))
                {
                    s.Tasks.Add(new TaskBackup { Path = Attr(e, "path") ?? "" });
                }
            }

            XElement power = root.Element("Power");
            if (power != null)
            {
                foreach (XElement e in power.Elements("Entry"))
                {
                    s.Power.Add(new PowerBackup { PreviousGuid = Attr(e, "previous") ?? "", AppliedGuid = Attr(e, "applied") ?? "" });
                }
            }

            XElement tweaks = root.Element("Tweaks");
            if (tweaks != null)
            {
                foreach (XElement e in tweaks.Elements("Entry"))
                {
                    s.Tweaks.Add(new AppliedTweakRef { Id = Attr(e, "id") ?? "", Title = Attr(e, "title") ?? "" });
                }
            }

            XElement apps = root.Element("RemovedApps");
            if (apps != null)
            {
                foreach (XElement e in apps.Elements("Entry"))
                {
                    int pkgs;
                    int.TryParse(Attr(e, "packages"), NumberStyles.Integer, CultureInfo.InvariantCulture, out pkgs);
                    s.RemovedApps.Add(new RemovedAppRecord { AppId = Attr(e, "id") ?? "", Title = Attr(e, "title") ?? "", Packages = pkgs });
                }
            }
            return s;
        }

        private static string Attr(XElement e, string name)
        {
            XAttribute a = e.Attribute(name);
            return a == null ? null : a.Value;
        }

        public List<BackupSession> LoadRecent(int max)
        {
            List<BackupSession> list = new List<BackupSession>();
            if (!Directory.Exists(RootDir)) return list;
            string[] files = Directory.GetFiles(RootDir, "backup-*.xml");
            Array.Sort(files, StringComparer.OrdinalIgnoreCase);
            Array.Reverse(files);
            foreach (string file in files)
            {
                if (list.Count >= max) break;
                try
                {
                    list.Add(Load(file));
                }
                catch
                {
                }
            }
            return list;
        }

        public bool Delete(BackupSession session)
        {
            if (session == null || string.IsNullOrEmpty(session.FilePath)) return false;
            try
            {
                if (File.Exists(session.FilePath)) File.Delete(session.FilePath);
                return !File.Exists(session.FilePath);
            }
            catch
            {
                return false;
            }
        }
    }

    public static class ActivityLog
    {
        public sealed class Entry
        {
            public DateTime When;
            public string Level;
            public string Message;
        }

        public static void Write(string level, string message)
        {
            try
            {
                Directory.CreateDirectory(AppPaths.DataDir);
                string line = DateTime.Now.ToString("yyyy-MM-dd HH:mm", CultureInfo.InvariantCulture) + " | " + level + " | " + Clean(message);
                File.AppendAllText(AppPaths.ActivityFile, line + Environment.NewLine, new UTF8Encoding(false));
            }
            catch
            {
            }
        }

        private static string Clean(string text)
        {
            if (text == null) return "";
            return text.Replace("\r", " ").Replace("\n", " ").Replace("|", "/");
        }

        public static List<Entry> ReadRecent(int max)
        {
            List<Entry> list = new List<Entry>();
            try
            {
                if (!File.Exists(AppPaths.ActivityFile)) return list;
                string[] lines = File.ReadAllLines(AppPaths.ActivityFile, Encoding.UTF8);
                for (int i = lines.Length - 1; i >= 0 && list.Count < max; i--)
                {
                    string line = lines[i];
                    if (string.IsNullOrWhiteSpace(line)) continue;
                    string[] parts = line.Split(new char[] { '|' }, 3);
                    Entry e = new Entry();
                    if (parts.Length == 3)
                    {
                        DateTime when;
                        DateTime.TryParseExact(parts[0].Trim(), "yyyy-MM-dd HH:mm", CultureInfo.InvariantCulture, DateTimeStyles.None, out when);
                        e.When = when;
                        e.Level = parts[1].Trim().ToUpperInvariant();
                        e.Message = parts[2].Trim();
                    }
                    else
                    {
                        e.Level = "INFO";
                        e.Message = line.Trim();
                    }
                    list.Add(e);
                }
            }
            catch
            {
            }
            return list;
        }
    }

    public sealed class TweakApplyResult
    {
        public string Id;
        public string Title;
        public string Status; // ok, skip, fail
        public int Changed;
        public int Failed;
        public List<string> Notes = new List<string>();
    }

    public sealed class AppRemovalResult
    {
        public string Id;
        public string Title;
        public int Removed;
        public bool Ok;
        public List<string> Errors = new List<string>();
    }

    public sealed class PlanRequest
    {
        public List<string> TweakIds = new List<string>();
        public List<string> AppIds = new List<string>();
        public string PresetLabel = "Custom";
        public bool CreateRestorePoint;
    }

    public sealed class ApplyProgress
    {
        public int Percent;
        public string Phase;
        public int LogKind; // 0 info, 1 ok, 2 warn, 3 error
        public string LogLine;
    }

    public sealed class PlanResult
    {
        public List<TweakApplyResult> Tweaks = new List<TweakApplyResult>();
        public List<AppRemovalResult> Apps = new List<AppRemovalResult>();
        public List<string> AppsToClear = new List<string>();
        public BackupSession Backup;
        public bool BackupSaved;
        public string BackupMessage;
        public bool RestorePointCreated;
        public bool RestorePointAttempted;
        public string RestorePointMessage;
        public List<string> Errors = new List<string>();
        public int Warnings;
        public int Failures;
        public long DurationMs;

        public int AppliedTweaks { get { return Tweaks.Count(delegate(TweakApplyResult t) { return t.Status == "ok"; }); } }
        public int SkippedTweaks { get { return Tweaks.Count(delegate(TweakApplyResult t) { return t.Status == "skip"; }); } }
        public int FailedTweaks { get { return Tweaks.Count(delegate(TweakApplyResult t) { return t.Status == "fail"; }); } }
        public int RemovedApps { get { return Apps.Count(delegate(AppRemovalResult a) { return a.Removed > 0 && a.Ok; }); } }
        public int RemovedAppPackages { get { return Apps.Sum(delegate(AppRemovalResult a) { return a.Removed; }); } }
    }

    public sealed class RestoreResult
    {
        public int RestoredCount;
        public List<string> Warnings = new List<string>();
        public List<string> Errors = new List<string>();
        public bool FullyReverted;
    }

    public static class TweakEngine
    {
        public static TweakApplyResult ApplyTweak(TweakDef tweak, BackupSession session)
        {
            TweakApplyResult r = new TweakApplyResult();
            r.Id = tweak.Id;
            r.Title = tweak.Title;
            int before = session.RestorableCount;

            foreach (ChangeDef c in tweak.Changes)
            {
                if (c.Kind == ChangeKind.Registry) ApplyRegistry(c, session, r);
                else if (c.Kind == ChangeKind.Service) ApplyService(c, session, r);
                else if (c.Kind == ChangeKind.ScheduledTask) ApplyScheduledTask(c, session, r);
                else if (c.Kind == ChangeKind.PowerPlan) ApplyPowerPlan(c, session, r);
            }

            r.Changed = session.RestorableCount - before;
            if (r.Failed > 0) r.Status = "fail";
            else if (r.Changed == 0) r.Status = "skip";
            else r.Status = "ok";

            if (r.Changed > 0 && tweak.Id == "explorer-ext") NativeTools.NotifyFileAssociations();
            if (r.Changed > 0 && (tweak.Id == "transparency" || tweak.Id == "widgets")) NativeTools.NotifyThemeChanged();
            return r;
        }

        private static void ApplyRegistry(ChangeDef c, BackupSession session, TweakApplyResult r)
        {
            try
            {
                using (RegistryKey baseKey = RegistryKey.OpenBaseKey(c.Hive, RegistryView.Registry64))
                {
                    RegistryBackup backup = new RegistryBackup();
                    backup.Hive = c.Hive;
                    backup.KeyPath = c.KeyPath;
                    backup.ValueName = c.ValueName;
                    backup.Existed = false;
                    backup.Kind = RegistryValueKind.String;
                    using (RegistryKey existing = baseKey.OpenSubKey(c.KeyPath, false))
                    {
                        if (existing != null)
                        {
                            object old = existing.GetValue(c.ValueName, null, RegistryValueOptions.DoNotExpandEnvironmentNames);
                            if (old != null)
                            {
                                backup.Existed = true;
                                backup.Kind = existing.GetValueKind(c.ValueName);
                                backup.Value = old;
                            }
                        }
                    }
                    using (RegistryKey key = baseKey.CreateSubKey(c.KeyPath))
                    {
                        if (key == null) throw new UnauthorizedAccessException("Could not open " + c.KeyPath);
                        key.SetValue(c.ValueName, RegistryValueCodec.ToNative(c.RegistryKind, c.RegistryValue), c.RegistryKind);
                    }
                    session.Registry.Add(backup);
                }
            }
            catch (Exception ex)
            {
                r.Failed++;
                AddNote(r, "Registry write failed (" + c.ValueName + "): " + ex.Message);
            }
        }

        private static void ApplyService(ChangeDef c, BackupSession session, TweakApplyResult r)
        {
            uint prev = ServiceTools.ReadStartType(c.ServiceName);
            if (prev == 0)
            {
                AddNote(r, c.ServiceName + " is not present on this build");
                return;
            }
            bool wasRunning = ServiceTools.IsRunning(c.ServiceName);
            string err;
            if (!ServiceTools.SetStartType(c.ServiceName, 4, out err))
            {
                r.Failed++;
                AddNote(r, "Service " + c.ServiceName + ": " + err);
                return;
            }
            session.Services.Add(new ServiceBackup { Name = c.ServiceName, PreviousStart = prev, WasRunning = wasRunning });
            if (wasRunning)
            {
                string stopErr;
                if (!ServiceTools.StopService(c.ServiceName, out stopErr))
                {
                    AddNote(r, c.ServiceName + " is disabled and will stop at restart (" + stopErr + ")");
                }
            }
        }

        private static void ApplyScheduledTask(ChangeDef c, BackupSession session, TweakApplyResult r)
        {
            string err;
            if (NativeTools.DisableScheduledTask(c.TaskPath, out err))
            {
                session.Tasks.Add(new TaskBackup { Path = c.TaskPath });
            }
        }

        private static void ApplyPowerPlan(ChangeDef c, BackupSession session, TweakApplyResult r)
        {
            string current = NativeTools.GetActivePowerPlan();
            if (string.IsNullOrEmpty(current))
            {
                AddNote(r, "Active power plan could not be read");
                return;
            }
            if (string.Equals(current, c.PowerPlanGuid, StringComparison.OrdinalIgnoreCase))
            {
                AddNote(r, "High Performance is already active");
                return;
            }
            if (!NativeTools.PowerPlanExists(c.PowerPlanGuid))
            {
                AddNote(r, "High Performance plan is not available on this PC");
                return;
            }
            string err;
            if (!NativeTools.SetActivePowerPlan(c.PowerPlanGuid, out err))
            {
                r.Failed++;
                AddNote(r, "Power plan: " + err);
                return;
            }
            session.Power.Add(new PowerBackup { PreviousGuid = current, AppliedGuid = c.PowerPlanGuid.ToLowerInvariant() });
        }

        private static void AddNote(TweakApplyResult r, string note)
        {
            if (r.Notes.Count < 4) r.Notes.Add(note);
        }

        public static RestoreResult RevertBackup(BackupSession session, BackupManager manager)
        {
            RestoreResult res = new RestoreResult();
            if (session == null) return res;

            for (int i = session.Registry.Count - 1; i >= 0; i--)
            {
                RegistryBackup b = session.Registry[i];
                try
                {
                    using (RegistryKey baseKey = RegistryKey.OpenBaseKey(b.Hive, RegistryView.Registry64))
                    {
                        if (b.Existed)
                        {
                            using (RegistryKey key = baseKey.OpenSubKey(b.KeyPath, true))
                            {
                                if (key == null)
                                {
                                    res.Errors.Add("Key missing: " + b.KeyPath);
                                    continue;
                                }
                                key.SetValue(b.ValueName, RegistryValueCodec.ToNative(b.Kind, b.Value), b.Kind);
                            }
                        }
                        else
                        {
                            using (RegistryKey key = baseKey.OpenSubKey(b.KeyPath, true))
                            {
                                if (key != null) key.DeleteValue(b.ValueName, false);
                            }
                        }
                        res.RestoredCount++;
                    }
                }
                catch (Exception ex)
                {
                    res.Errors.Add("Registry (" + b.ValueName + "): " + ex.Message);
                }
            }

            for (int i = session.Services.Count - 1; i >= 0; i--)
            {
                ServiceBackup b = session.Services[i];
                if (ServiceTools.ReadStartType(b.Name) == 0)
                {
                    res.Warnings.Add(b.Name + " no longer exists");
                    continue;
                }
                string err;
                if (!ServiceTools.SetStartType(b.Name, b.PreviousStart, out err))
                {
                    res.Errors.Add("Service " + b.Name + ": " + err);
                    continue;
                }
                res.RestoredCount++;
                if (b.WasRunning && b.PreviousStart != 4)
                {
                    string startErr;
                    if (!ServiceTools.StartServiceByName(b.Name, out startErr))
                    {
                        res.Warnings.Add(b.Name + " restored to " + StartTypeName(b.PreviousStart) + " but did not start (" + startErr + ")");
                    }
                }
            }

            for (int i = session.Tasks.Count - 1; i >= 0; i--)
            {
                TaskBackup b = session.Tasks[i];
                string err;
                if (NativeTools.EnableScheduledTask(b.Path, out err)) res.RestoredCount++;
                else res.Warnings.Add("Task could not be enabled: " + FriendlyTaskName(b.Path));
            }

            for (int i = session.Power.Count - 1; i >= 0; i--)
            {
                PowerBackup b = session.Power[i];
                if (string.IsNullOrEmpty(b.PreviousGuid)) continue;
                if (!NativeTools.PowerPlanExists(b.PreviousGuid))
                {
                    res.Warnings.Add("Previous power plan is no longer available");
                    continue;
                }
                string err;
                if (NativeTools.SetActivePowerPlan(b.PreviousGuid, out err)) res.RestoredCount++;
                else res.Warnings.Add("Power plan could not be restored: " + err);
            }

            NativeTools.NotifyFileAssociations();
            NativeTools.NotifyThemeChanged();

            res.FullyReverted = res.Errors.Count == 0;
            if (res.FullyReverted)
            {
                session.Reverted = true;
                session.RevertedAt = DateTime.Now;
                try
                {
                    if (!string.IsNullOrEmpty(session.FilePath)) manager.Save(session);
                }
                catch (Exception ex)
                {
                    res.Warnings.Add("Backup file could not be marked as restored: " + ex.Message);
                }
            }

            string level = !res.FullyReverted ? "ERROR" : (res.Warnings.Count > 0 ? "WARN" : "OK");
            ActivityLog.Write(level, "Undo backup: " + res.RestoredCount + " items restored" +
                (res.Warnings.Count > 0 ? ", " + res.Warnings.Count + " notes" : "") +
                (res.Errors.Count > 0 ? ", " + res.Errors.Count + " errors" : ""));
            return res;
        }

        private static string StartTypeName(uint start)
        {
            if (start == 2) return "Automatic";
            if (start == 3) return "Manual";
            if (start == 4) return "Disabled";
            return "type " + start.ToString(CultureInfo.InvariantCulture);
        }

        private static string FriendlyTaskName(string path)
        {
            if (string.IsNullOrEmpty(path)) return "";
            int idx = path.LastIndexOf('\\');
            return idx >= 0 ? path.Substring(idx + 1) : path;
        }

        public static PlanResult ApplyPlan(PlanRequest req, IProgress<ApplyProgress> progress)
        {
            Stopwatch watch = Stopwatch.StartNew();
            PlanResult result = new PlanResult();
            AppPaths.Ensure();
            OsInfo os = OsInfo.Detect();

            List<TweakDef> tweaks = new List<TweakDef>();
            foreach (string id in req.TweakIds)
            {
                TweakDef def = Catalog.FindTweak(id);
                if (def != null && def.IsApplicable(os.Build)) tweaks.Add(def);
            }
            List<AppDef> apps = new List<AppDef>();
            foreach (string id in req.AppIds)
            {
                AppDef def = Catalog.FindApp(id);
                if (def != null) apps.Add(def);
            }

            BackupSession session = new BackupSession();
            session.Created = DateTime.Now;
            session.Label = req.PresetLabel ?? "Custom";
            BackupManager manager = new BackupManager(AppPaths.BackupsDir);

            int totalSteps = tweaks.Count + apps.Count + 1 + (req.CreateRestorePoint ? 1 : 0);
            int step = 0;

            Report(progress, 0, "Preparing your plan", 0, "Local session started. Nothing leaves this PC.");

            if (req.CreateRestorePoint)
            {
                Report(progress, Percent(step, totalSteps), "Creating a System Restore point", 0, "Asking Windows System Protection for a restore point...");
                result.RestorePointAttempted = true;
                string rpMsg;
                bool rpOk = SystemRestore.TryCreatePoint(out rpMsg);
                result.RestorePointCreated = rpOk;
                result.RestorePointMessage = rpMsg;
                if (rpOk)
                {
                    Report(progress, Percent(step, totalSteps), "Creating a System Restore point", 1, "System Restore point created.");
                }
                else
                {
                    result.Warnings++;
                    Report(progress, Percent(step, totalSteps), "Creating a System Restore point", 2, "System Restore point skipped: " + rpMsg);
                }
                step++;
            }

            foreach (TweakDef tweak in tweaks)
            {
                Report(progress, Percent(step, totalSteps), "Applying: " + tweak.Title, 0, null);
                TweakApplyResult tr = ApplyTweak(tweak, session);
                result.Tweaks.Add(tr);
                if (tr.Status == "ok")
                {
                    session.Tweaks.Add(new AppliedTweakRef { Id = tweak.Id, Title = tweak.Title });
                    Report(progress, Percent(step, totalSteps), "Applying: " + tweak.Title, 1, tweak.Title + " applied" + (tr.Notes.Count > 0 ? " — " + tr.Notes[0] : "."));
                    if (tr.Notes.Count > 0) result.Warnings++;
                }
                else if (tr.Status == "skip")
                {
                    string reason = tr.Notes.Count > 0 ? tr.Notes[0] : "nothing to change on this build";
                    Report(progress, Percent(step, totalSteps), "Applying: " + tweak.Title, 0, tweak.Title + " skipped — " + reason + ".");
                    result.Warnings++;
                }
                else
                {
                    string reason = tr.Notes.Count > 0 ? tr.Notes[0] : "one or more changes failed";
                    Report(progress, Percent(step, totalSteps), "Applying: " + tweak.Title, 3, tweak.Title + " failed — " + reason);
                    result.Failures++;
                }
                step++;
            }

            foreach (AppDef app in apps)
            {
                Report(progress, Percent(step, totalSteps), "Removing: " + app.Title, 0, null);
                AppRemovalResult ar = AppRemovalService.RemoveApp(app);
                result.Apps.Add(ar);
                if (ar.Ok)
                {
                    result.AppsToClear.Add(app.Id);
                    if (ar.Removed > 0)
                    {
                        session.RemovedApps.Add(new RemovedAppRecord { AppId = app.Id, Title = app.Title, Packages = ar.Removed });
                        Report(progress, Percent(step, totalSteps), "Removing: " + app.Title, 1, "Removed " + app.Title + " (" + ar.Removed + " package" + (ar.Removed == 1 ? "" : "s") + ").");
                    }
                    else
                    {
                        Report(progress, Percent(step, totalSteps), "Removing: " + app.Title, 0, app.Title + " was not installed — skipped.");
                        result.Warnings++;
                    }
                }
                else
                {
                    string reason = ar.Errors.Count > 0 ? ar.Errors[0] : "uninstall failed";
                    Report(progress, Percent(step, totalSteps), "Removing: " + app.Title, 3, "Could not remove " + app.Title + " — " + reason);
                    result.Failures++;
                }
                step++;
            }

            Report(progress, Percent(step, totalSteps), "Saving your backup", 0, null);
            if (session.RestorableCount > 0 || session.RemovedApps.Count > 0)
            {
                try
                {
                    manager.Save(session);
                    result.Backup = session;
                    result.BackupSaved = true;
                    result.BackupMessage = "Backup saved as " + Path.GetFileName(session.FilePath);
                    Report(progress, Percent(step, totalSteps), "Saving your backup", 1, "Backup saved to " + Path.GetFileName(session.FilePath) + ".");
                }
                catch (Exception ex)
                {
                    result.Failures++;
                    result.BackupMessage = ex.Message;
                    result.Errors.Add("Backup could not be saved: " + ex.Message);
                    Report(progress, Percent(step, totalSteps), "Saving your backup", 3, "Backup could not be saved — " + ex.Message);
                }
            }
            else
            {
                result.Backup = session;
                result.BackupMessage = "No changes needed a backup.";
                Report(progress, Percent(step, totalSteps), "Saving your backup", 0, "No system changes were made, so no backup file was needed.");
            }
            step++;

            result.DurationMs = watch.ElapsedMilliseconds;
            string level = result.Failures > 0 ? "ERROR" : (result.Warnings > 0 ? "WARN" : "OK");
            string summary = "Applied plan (" + session.Label + "): " + result.AppliedTweaks + " tweak" + (result.AppliedTweaks == 1 ? "" : "s") +
                ", " + result.RemovedApps + " app" + (result.RemovedApps == 1 ? "" : "s") + " removed" +
                (result.SkippedTweaks > 0 ? ", " + result.SkippedTweaks + " skipped" : "") +
                (result.Failures > 0 ? ", " + result.Failures + " failed" : "");
            ActivityLog.Write(level, summary);
            Report(progress, 100, "Complete", result.Failures > 0 ? 2 : 1, summary + ".");
            return result;
        }

        private static void Report(IProgress<ApplyProgress> progress, int percent, string phase, int logKind, string logLine)
        {
            if (progress == null) return;
            ApplyProgress p = new ApplyProgress();
            p.Percent = percent;
            p.Phase = phase;
            p.LogKind = logKind;
            p.LogLine = logLine;
            progress.Report(p);
        }

        private static int Percent(int step, int total)
        {
            if (total <= 0) return 0;
            int p = (int)Math.Round(step * 100.0 / total);
            if (p < 0) return 0;
            if (p > 99) return 99;
            return p;
        }
    }

    public sealed class RestorePointInfo
    {
        public int SequenceNumber;
        public DateTime Created;
        public bool HasTime;
        public string Description = "";
    }

    public static class SystemRestore
    {
        public static List<RestorePointInfo> ListPoints(out string error)
        {
            error = null;
            string script = "[Console]::OutputEncoding = [System.Text.Encoding]::UTF8\n" +
                "try {\n" +
                "  $pts = @(Get-ComputerRestorePoint -ErrorAction Stop)\n" +
                "  foreach ($p in $pts) {\n" +
                "    $t = ''\n" +
                "    try { $t = $p.ConvertToDateTime($p.CreationTime).ToString('yyyy-MM-dd HH:mm:ss') } catch { $t = '' }\n" +
                "    $d = [string]$p.Description\n" +
                "    $d = $d -replace '[\\r\\n|]', ' '\n" +
                "    Write-Output ('LUMENRPL|' + $p.SequenceNumber + '|' + $t + '|' + $d)\n" +
                "  }\n" +
                "  Write-Output 'LUMENRPL|END'\n" +
                "} catch {\n" +
                "  $m = [string]$_.Exception.Message\n" +
                "  $m = $m -replace '[\\r\\n|]', ' '\n" +
                "  Write-Output ('LUMENRPL|ERR|' + $m)\n" +
                "}\n";
            string output;
            NativeTools.RunPowerShell(script, 30000, out output);
            return ParsePoints(output, out error);
        }

        public static List<RestorePointInfo> ParsePoints(string output, out string error)
        {
            error = null;
            List<RestorePointInfo> list = new List<RestorePointInfo>();
            bool sawEnd = false;
            string failure = null;
            foreach (string raw in (output ?? "").Split(new char[] { '\r', '\n' }, StringSplitOptions.RemoveEmptyEntries))
            {
                string line = raw.Trim();
                if (!line.StartsWith("LUMENRPL|", StringComparison.Ordinal)) continue;
                string[] parts = line.Split(new char[] { '|' }, 4);
                if (parts.Length < 2) continue;
                string kind = parts[1].Trim();
                if (kind == "END") { sawEnd = true; continue; }
                if (kind == "ERR")
                {
                    failure = parts.Length >= 3 ? parts[2].Trim() : "System Restore did not respond.";
                    continue;
                }
                int seq;
                if (!int.TryParse(kind, NumberStyles.Integer, CultureInfo.InvariantCulture, out seq)) continue;
                RestorePointInfo p = new RestorePointInfo();
                p.SequenceNumber = seq;
                DateTime when;
                if (parts.Length >= 3 && DateTime.TryParseExact(parts[2].Trim(), "yyyy-MM-dd HH:mm:ss", CultureInfo.InvariantCulture, DateTimeStyles.None, out when))
                {
                    p.Created = when;
                    p.HasTime = true;
                }
                p.Description = parts.Length >= 4 ? parts[3].Trim() : "";
                if (p.Description.Length == 0) p.Description = "Restore point";
                list.Add(p);
            }
            if (failure != null)
            {
                error = failure.Length > 180 ? failure.Substring(0, 177) + "..." : failure;
                list.Clear();
                return list;
            }
            if (!sawEnd && list.Count == 0)
            {
                string trimmed = (output ?? "").Trim();
                error = trimmed.Length == 0 ? "System Restore did not respond." : FirstLine(trimmed);
                if (error.Length > 180) error = error.Substring(0, 177) + "...";
                return list;
            }
            list.Sort(delegate(RestorePointInfo a, RestorePointInfo b) { return b.SequenceNumber.CompareTo(a.SequenceNumber); });
            return list;
        }

        public static bool TryCreatePoint(out string message)
        {
            message = "";
            string script = "[Console]::OutputEncoding = [System.Text.Encoding]::UTF8\n" +
                "try {\n" +
                "  Checkpoint-Computer -Description 'Lumen Debloat' -RestorePointType 'MODIFY_SETTINGS' -ErrorAction Stop\n" +
                "  Write-Output 'LUMENRP|OK'\n" +
                "} catch {\n" +
                "  $m = [string]$_.Exception.Message\n" +
                "  $m = $m -replace '[\\r\\n|]', ' '\n" +
                "  Write-Output ('LUMENRP|ERR|' + $m)\n" +
                "}\n";
            string output;
            NativeTools.RunPowerShell(script, 180000, out output);
            foreach (string raw in (output ?? "").Split(new char[] { '\r', '\n' }, StringSplitOptions.RemoveEmptyEntries))
            {
                string line = raw.Trim();
                if (line.StartsWith("LUMENRP|", StringComparison.Ordinal))
                {
                    string[] parts = line.Split(new char[] { '|' }, 3);
                    if (parts.Length >= 2 && parts[1] == "OK")
                    {
                        message = "Restore point created.";
                        return true;
                    }
                    if (parts.Length >= 3)
                    {
                        message = parts[2].Trim();
                        if (message.Length > 180) message = message.Substring(0, 177) + "...";
                        return false;
                    }
                }
            }
            message = string.IsNullOrEmpty(output) ? "System Restore did not respond." : FirstLine(output);
            if (message.Length > 180) message = message.Substring(0, 177) + "...";
            return false;
        }

        private static string FirstLine(string text)
        {
            int idx = text.IndexOfAny(new char[] { '\r', '\n' });
            return idx >= 0 ? text.Substring(0, idx) : text;
        }
    }

    public static class AppRemovalService
    {
        private static readonly System.Text.RegularExpressions.Regex PackageIdRegex =
            new System.Text.RegularExpressions.Regex(@"^[A-Za-z0-9._-]+$", System.Text.RegularExpressions.RegexOptions.Compiled);

        public static List<string> ValidatePackages(IEnumerable<string> ids)
        {
            List<string> list = new List<string>();
            HashSet<string> seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (string raw in ids)
            {
                string id = (raw ?? "").Trim();
                if (!PackageIdRegex.IsMatch(id)) throw new ArgumentException("Invalid package identifier: " + id);
                if (seen.Add(id)) list.Add(id);
            }
            return list;
        }

        public static string BuildRemovalScript(IEnumerable<string> packageIds)
        {
            List<string> ids = ValidatePackages(packageIds);
            StringBuilder sb = new StringBuilder();
            sb.AppendLine("[Console]::OutputEncoding = [System.Text.Encoding]::UTF8");
            sb.AppendLine("$ErrorActionPreference = 'SilentlyContinue'");
            sb.AppendLine("$ids = @('" + string.Join("','", ids.ToArray()) + "')");
            sb.AppendLine("foreach ($id in $ids) {");
            sb.AppendLine("  $removed = 0");
            sb.AppendLine("  $err = ''");
            sb.AppendLine("  $pkgs = @(Get-AppxPackage -AllUsers -ErrorAction SilentlyContinue | Where-Object { $_.Name -eq $id })");
            sb.AppendLine("  if ($pkgs.Count -eq 0) { $pkgs = @(Get-AppxPackage -ErrorAction SilentlyContinue | Where-Object { $_.Name -eq $id }) }");
            sb.AppendLine("  $seen = @{}");
            sb.AppendLine("  foreach ($p in $pkgs) {");
            sb.AppendLine("    if ($seen.ContainsKey($p.PackageFullName)) { continue }");
            sb.AppendLine("    $seen[$p.PackageFullName] = $true");
            sb.AppendLine("    try {");
            sb.AppendLine("      Remove-AppxPackage -Package $p.PackageFullName -AllUsers -ErrorAction Stop");
            sb.AppendLine("      $removed = $removed + 1");
            sb.AppendLine("    } catch {");
            sb.AppendLine("      try {");
            sb.AppendLine("        Remove-AppxPackage -Package $p.PackageFullName -ErrorAction Stop");
            sb.AppendLine("        $removed = $removed + 1");
            sb.AppendLine("      } catch {");
            sb.AppendLine("        $err = [string]$_.Exception.Message");
            sb.AppendLine("      }");
            sb.AppendLine("    }");
            sb.AppendLine("  }");
            sb.AppendLine("  $remaining = @(Get-AppxPackage -AllUsers -ErrorAction SilentlyContinue | Where-Object { $_.Name -eq $id })");
            sb.AppendLine("  if ($remaining.Count -eq 0) { $remaining = @(Get-AppxPackage -ErrorAction SilentlyContinue | Where-Object { $_.Name -eq $id }) }");
            sb.AppendLine("  if ($remaining.Count -eq 0) { $err = '' }");
            sb.AppendLine("  elseif ([string]::IsNullOrEmpty($err)) { $err = 'Package is still installed' }");
            sb.AppendLine("  $prov = @(Get-AppxProvisionedPackage -Online -ErrorAction SilentlyContinue | Where-Object { $_.DisplayName -eq $id })");
            sb.AppendLine("  foreach ($p in $prov) {");
            sb.AppendLine("    try {");
            sb.AppendLine("      Remove-AppxProvisionedPackage -Online -PackageName $p.PackageName -ErrorAction Stop | Out-Null");
            sb.AppendLine("      $removed = $removed + 1");
            sb.AppendLine("    } catch {");
            sb.AppendLine("      $err = [string]$_.Exception.Message");
            sb.AppendLine("    }");
            sb.AppendLine("  }");
            sb.AppendLine("  $clean = ([string]$err) -replace '[\\r\\n|]', ' '");
            sb.AppendLine("  Write-Output ('LUMENAPP|' + $id + '|' + $removed + '|' + $clean)");
            sb.AppendLine("}");
            return sb.ToString();
        }

        private sealed class PackageOutcome
        {
            public bool Reported;
            public int Removed;
            public string Error;
        }

        public static AppRemovalResult RemoveApp(AppDef app)
        {
            AppRemovalResult result = new AppRemovalResult();
            result.Id = app.Id;
            result.Title = app.Title;
            result.Ok = true;
            List<string> packages;
            try
            {
                packages = ValidatePackages(app.Packages);
            }
            catch (Exception ex)
            {
                result.Ok = false;
                result.Errors.Add(ex.Message);
                return result;
            }

            string script = BuildRemovalScript(packages);
            string output;
            int code = NativeTools.RunPowerShell(script, 300000, out output);
            Dictionary<string, PackageOutcome> outcomes = new Dictionary<string, PackageOutcome>(StringComparer.OrdinalIgnoreCase);
            foreach (string raw in (output ?? "").Split(new char[] { '\r', '\n' }, StringSplitOptions.RemoveEmptyEntries))
            {
                string line = raw.Trim();
                if (!line.StartsWith("LUMENAPP|", StringComparison.Ordinal)) continue;
                string[] parts = line.Split(new char[] { '|' }, 4);
                if (parts.Length < 3) continue;
                string pkg = parts[1];
                PackageOutcome outcome = new PackageOutcome();
                outcome.Reported = true;
                int removed;
                int.TryParse(parts[2], out removed);
                outcome.Removed = removed;
                outcome.Error = parts.Length >= 4 ? parts[3].Trim() : "";
                outcomes[pkg] = outcome;
            }

            foreach (string pkg in packages)
            {
                PackageOutcome outcome;
                if (!outcomes.TryGetValue(pkg, out outcome))
                {
                    result.Ok = false;
                    result.Errors.Add(code == -1 ? "Uninstall process failed or timed out." : "Uninstall did not report a result for " + pkg + ".");
                    continue;
                }
                result.Removed += outcome.Removed;
                if (!string.IsNullOrEmpty(outcome.Error))
                {
                    result.Ok = false;
                    if (result.Errors.Count < 3) result.Errors.Add(outcome.Error);
                }
            }
            if (result.Removed == 0 && !result.Ok && result.Errors.Count == 0) result.Errors.Add("Uninstall failed.");
            return result;
        }

        public static HashSet<string> DetectInstalledPackages(out string error)
        {
            error = null;
            HashSet<string> names = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            string script = "[Console]::OutputEncoding = [System.Text.Encoding]::UTF8\n" +
                "$names = @{}\n" +
                "try { Get-AppxPackage -AllUsers -ErrorAction Stop | ForEach-Object { $names[$_.Name] = $true } } catch { }\n" +
                "try { Get-AppxPackage -ErrorAction SilentlyContinue | ForEach-Object { $names[$_.Name] = $true } } catch { }\n" +
                "try { Get-AppxProvisionedPackage -Online -ErrorAction Stop | ForEach-Object { if ($_.DisplayName) { $names[$_.DisplayName] = $true } } } catch { }\n" +
                "$names.Keys | Sort-Object | ForEach-Object { Write-Output ('LUMENPKG|' + $_) }\n";
            string output;
            int code = NativeTools.RunPowerShell(script, 120000, out output);
            if (code != 0 && string.IsNullOrEmpty(output))
            {
                error = "App list could not be read.";
                return names;
            }
            foreach (string raw in (output ?? "").Split(new char[] { '\r', '\n' }, StringSplitOptions.RemoveEmptyEntries))
            {
                string line = raw.Trim();
                if (line.StartsWith("LUMENPKG|", StringComparison.Ordinal))
                {
                    string pkg = line.Substring("LUMENPKG|".Length).Trim();
                    if (pkg.Length > 0) names.Add(pkg);
                }
            }
            return names;
        }
    }

    public sealed class CleanupTarget
    {
        public string Id;
        public string Title;
        public string Description;
        public bool DefaultSelected;
    }

    public sealed class CleanupItemResult
    {
        public string Id;
        public long Bytes;
        public int Files;
        public bool Ok;
        public string Error;
    }

    public static class DirectoryCleaner
    {
        public static void Measure(string root, out long bytes, out int files)
        {
            bytes = 0;
            files = 0;
            if (string.IsNullOrEmpty(root) || !Directory.Exists(root)) return;
            Stack<string> stack = new Stack<string>();
            stack.Push(root);
            while (stack.Count > 0)
            {
                string dir = stack.Pop();
                try
                {
                    foreach (string file in Directory.EnumerateFiles(dir))
                    {
                        try
                        {
                            FileInfo fi = new FileInfo(file);
                            bytes += fi.Length;
                            files++;
                        }
                        catch { }
                    }
                }
                catch { }
                try
                {
                    foreach (string sub in Directory.EnumerateDirectories(dir))
                    {
                        try
                        {
                            if ((File.GetAttributes(sub) & FileAttributes.ReparsePoint) == 0) stack.Push(sub);
                        }
                        catch { }
                    }
                }
                catch { }
            }
        }

        public static void Clean(string root, out long freedBytes, out int deletedFiles)
        {
            freedBytes = 0;
            deletedFiles = 0;
            if (string.IsNullOrEmpty(root) || !Directory.Exists(root)) return;
            Stack<KeyValuePair<string, bool>> stack = new Stack<KeyValuePair<string, bool>>();
            stack.Push(new KeyValuePair<string, bool>(root, false));
            HashSet<string> visited = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            while (stack.Count > 0)
            {
                KeyValuePair<string, bool> item = stack.Pop();
                string dir = item.Key;
                if (!item.Value)
                {
                    if (!visited.Add(dir)) continue;
                    stack.Push(new KeyValuePair<string, bool>(dir, true));
                    try
                    {
                        foreach (string sub in Directory.EnumerateDirectories(dir))
                        {
                            try
                            {
                                if ((File.GetAttributes(sub) & FileAttributes.ReparsePoint) == 0) stack.Push(new KeyValuePair<string, bool>(sub, false));
                            }
                            catch { }
                        }
                    }
                    catch { }
                }
                else
                {
                    try
                    {
                        foreach (string file in Directory.EnumerateFiles(dir))
                        {
                            TryDeleteFile(file, ref freedBytes, ref deletedFiles);
                        }
                    }
                    catch { }
                    if (!string.Equals(dir, root, StringComparison.OrdinalIgnoreCase))
                    {
                        try { Directory.Delete(dir, false); } catch { }
                    }
                }
            }
        }

        public static bool TryDeleteFile(string file, ref long freedBytes, ref int deletedFiles)
        {
            try
            {
                long len = 0;
                try { len = new FileInfo(file).Length; } catch { }
                File.Delete(file);
                freedBytes += len;
                deletedFiles++;
                return true;
            }
            catch
            {
                return false;
            }
        }
    }

    public static class CleanupService
    {
        [StructLayout(LayoutKind.Sequential, Pack = 8)]
        private struct SHQUERYRBINFO
        {
            public uint cbSize;
            public long i64Size;
            public long i64NumItems;
        }

        [DllImport("shell32.dll", CharSet = CharSet.Unicode)]
        private static extern int SHQueryRecycleBin(string rootPath, ref SHQUERYRBINFO info);

        [DllImport("shell32.dll", CharSet = CharSet.Unicode)]
        private static extern int SHEmptyRecycleBin(IntPtr hwnd, string rootPath, uint flags);

        public static readonly CleanupTarget[] Targets = new CleanupTarget[]
        {
            new CleanupTarget { Id = "user-temp", Title = "Temporary files", Description = "Your personal Temp folder — leftovers from installers, updaters and apps.", DefaultSelected = true },
            new CleanupTarget { Id = "windows-temp", Title = "Windows Temp folder", Description = "System-wide temporary files in C:\\Windows\\Temp. Locked files are skipped.", DefaultSelected = true },
            new CleanupTarget { Id = "crash-dumps", Title = "Crash dumps and memory dumps", Description = "Diagnostic crash files from your account and C:\\Windows\\Minidump.", DefaultSelected = true },
            new CleanupTarget { Id = "thumb-cache", Title = "Thumbnail and icon cache", Description = "Rebuildable Explorer image caches. Locked cache files are skipped.", DefaultSelected = true },
            new CleanupTarget { Id = "d3d-cache", Title = "DirectX shader cache", Description = "Compiled shader cache that graphics drivers and games rebuild automatically.", DefaultSelected = true },
            new CleanupTarget { Id = "gpu-caches", Title = "NVIDIA and AMD shader caches", Description = "Vendor shader caches. Games rebuild them on next launch, so the first run may stutter briefly.", DefaultSelected = false },
            new CleanupTarget { Id = "inet-cache", Title = "Internet cache", Description = "Temporary web content cached by Windows, the old Edge engine and WebView-based apps.", DefaultSelected = true },
            new CleanupTarget { Id = "wer-reports", Title = "Windows Error Reporting archive", Description = "Archived application crash reports and queued error reports.", DefaultSelected = true },
            new CleanupTarget { Id = "do-cache", Title = "Delivery Optimization cache", Description = "Downloaded Windows Update pieces cached for peer-to-peer delivery. Windows refills it as needed.", DefaultSelected = true },
            new CleanupTarget { Id = "update-cache", Title = "Windows Update download cache", Description = "Downloaded Windows Update packages. Skip this while updates are installing or pending a restart.", DefaultSelected = false },
            new CleanupTarget { Id = "recycle-bin", Title = "Recycle Bin", Description = "Permanently empties the Recycle Bin for all drives.", DefaultSelected = false }
        };

        public static CleanupTarget FindTarget(string id)
        {
            foreach (CleanupTarget t in Targets) if (t.Id == id) return t;
            return null;
        }

        public static List<CleanupItemResult> Scan(IEnumerable<string> ids)
        {
            List<CleanupItemResult> list = new List<CleanupItemResult>();
            foreach (string id in ids)
            {
                CleanupItemResult item = new CleanupItemResult();
                item.Id = id;
                item.Ok = true;
                try
                {
                    long bytes = 0;
                    int files = 0;
                    if (id == "user-temp") DirectoryCleaner.Measure(Path.GetTempPath(), out bytes, out files);
                    else if (id == "windows-temp") DirectoryCleaner.Measure(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Windows), "Temp"), out bytes, out files);
                    else if (id == "crash-dumps")
                    {
                        long b; int f;
                        DirectoryCleaner.Measure(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "CrashDumps"), out b, out f);
                        bytes += b; files += f;
                        string win = Environment.GetFolderPath(Environment.SpecialFolder.Windows);
                        DirectoryCleaner.Measure(Path.Combine(win, "Minidump"), out b, out f);
                        bytes += b; files += f;
                        try
                        {
                            FileInfo mem = new FileInfo(Path.Combine(win, "MEMORY.DMP"));
                            if (mem.Exists) { bytes += mem.Length; files++; }
                        }
                        catch { }
                    }
                    else if (id == "thumb-cache")
                    {
                        ScanCacheFiles(out bytes, out files);
                    }
                    else if (id == "d3d-cache" || id == "gpu-caches" || id == "inet-cache" || id == "wer-reports" || id == "do-cache" || id == "update-cache")
                    {
                        foreach (string dir in GetExtraDirs(id))
                        {
                            long b; int f;
                            DirectoryCleaner.Measure(dir, out b, out f);
                            bytes += b; files += f;
                        }
                    }
                    else if (id == "recycle-bin")
                    {
                        SHQUERYRBINFO info = new SHQUERYRBINFO();
                        info.cbSize = (uint)Marshal.SizeOf(typeof(SHQUERYRBINFO));
                        int hr = SHQueryRecycleBin(null, ref info);
                        if (hr == 0)
                        {
                            bytes = info.i64Size;
                            files = (int)Math.Min(int.MaxValue, Math.Max(0, info.i64NumItems));
                        }
                    }
                    item.Bytes = bytes;
                    item.Files = files;
                }
                catch (Exception ex)
                {
                    item.Ok = false;
                    item.Error = ex.Message;
                }
                list.Add(item);
            }
            return list;
        }

        public static List<CleanupItemResult> Clean(IEnumerable<string> ids)
        {
            List<CleanupItemResult> list = new List<CleanupItemResult>();
            foreach (string id in ids)
            {
                CleanupItemResult item = new CleanupItemResult();
                item.Id = id;
                item.Ok = true;
                try
                {
                    long bytes = 0;
                    int files = 0;
                    if (id == "user-temp") DirectoryCleaner.Clean(Path.GetTempPath(), out bytes, out files);
                    else if (id == "windows-temp") DirectoryCleaner.Clean(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Windows), "Temp"), out bytes, out files);
                    else if (id == "crash-dumps")
                    {
                        long b; int f;
                        DirectoryCleaner.Clean(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "CrashDumps"), out b, out f);
                        bytes += b; files += f;
                        string win = Environment.GetFolderPath(Environment.SpecialFolder.Windows);
                        DirectoryCleaner.Clean(Path.Combine(win, "Minidump"), out b, out f);
                        bytes += b; files += f;
                        long memBytes = 0;
                        int memFiles = 0;
                        DirectoryCleaner.TryDeleteFile(Path.Combine(win, "MEMORY.DMP"), ref memBytes, ref memFiles);
                        bytes += memBytes; files += memFiles;
                    }
                    else if (id == "thumb-cache")
                    {
                        foreach (string file in GetCacheFiles())
                        {
                            DirectoryCleaner.TryDeleteFile(file, ref bytes, ref files);
                        }
                    }
                    else if (id == "d3d-cache" || id == "gpu-caches" || id == "inet-cache" || id == "wer-reports" || id == "do-cache" || id == "update-cache")
                    {
                        foreach (string dir in GetExtraDirs(id))
                        {
                            long b; int f;
                            DirectoryCleaner.Clean(dir, out b, out f);
                            bytes += b; files += f;
                        }
                    }
                    else if (id == "recycle-bin")
                    {
                        SHQUERYRBINFO info = new SHQUERYRBINFO();
                        info.cbSize = (uint)Marshal.SizeOf(typeof(SHQUERYRBINFO));
                        if (SHQueryRecycleBin(null, ref info) == 0)
                        {
                            bytes = info.i64Size;
                            files = (int)Math.Min(int.MaxValue, Math.Max(0, info.i64NumItems));
                        }
                        int hr = SHEmptyRecycleBin(IntPtr.Zero, null, 7);
                        if (hr != 0 && hr != 1)
                        {
                            item.Ok = false;
                            item.Error = "Recycle Bin could not be emptied (0x" + hr.ToString("X8", CultureInfo.InvariantCulture) + ")";
                            bytes = 0;
                            files = 0;
                        }
                    }
                    item.Bytes = bytes;
                    item.Files = files;
                }
                catch (Exception ex)
                {
                    item.Ok = false;
                    item.Error = ex.Message;
                }
                list.Add(item);
            }
            return list;
        }

        private static string[] GetExtraDirs(string id)
        {
            string local = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
            string win = Environment.GetFolderPath(Environment.SpecialFolder.Windows);
            string programData = Environment.GetFolderPath(Environment.SpecialFolder.CommonApplicationData);
            if (id == "d3d-cache")
            {
                return new string[] { Path.Combine(local, "D3DSCache") };
            }
            if (id == "gpu-caches")
            {
                return new string[]
                {
                    Path.Combine(local, @"NVIDIA\DXCache"),
                    Path.Combine(local, @"NVIDIA\GLCache"),
                    Path.Combine(local, @"AMD\DxCache"),
                    Path.Combine(local, @"AMD\GLCache")
                };
            }
            if (id == "inet-cache")
            {
                return new string[] { Path.Combine(local, @"Microsoft\Windows\INetCache") };
            }
            if (id == "wer-reports")
            {
                string[] names = new string[] { "ReportArchive", "ReportQueue", "Temp" };
                List<string> dirs = new List<string>();
                foreach (string n in names) dirs.Add(Path.Combine(local, @"Microsoft\Windows\WER", n));
                foreach (string n in names) dirs.Add(Path.Combine(programData, @"Microsoft\Windows\WER", n));
                return dirs.ToArray();
            }
            if (id == "do-cache")
            {
                return new string[]
                {
                    Path.Combine(win, @"SoftwareDistribution\DeliveryOptimization"),
                    Path.Combine(win, @"ServiceProfiles\NetworkService\AppData\Local\Microsoft\Windows\DeliveryOptimization")
                };
            }
            if (id == "update-cache")
            {
                return new string[] { Path.Combine(win, @"SoftwareDistribution\Download") };
            }
            return new string[0];
        }

        private static IEnumerable<string> GetCacheFiles()
        {
            string explorer = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), @"Microsoft\Windows\Explorer");
            List<string> files = new List<string>();
            if (!Directory.Exists(explorer)) return files;
            try
            {
                foreach (string pattern in new string[] { "thumbcache_*.db", "iconcache_*.db" })
                {
                    try { files.AddRange(Directory.GetFiles(explorer, pattern)); }
                    catch { }
                }
            }
            catch { }
            return files;
        }

        private static void ScanCacheFiles(out long bytes, out int files)
        {
            bytes = 0;
            files = 0;
            foreach (string file in GetCacheFiles())
            {
                try
                {
                    FileInfo fi = new FileInfo(file);
                    if (fi.Exists) { bytes += fi.Length; files++; }
                }
                catch { }
            }
        }
    }

    public sealed class MemoryOptimizeResult
    {
        public ulong BeforeAvail;
        public ulong AfterAvail;
        public long FreedBytes;
        public int TrimmedProcesses;
        public int ConsideredProcesses;
        public bool StandbyPurged;
        public string Error;
        public bool Ok { get { return Error == null; } }
    }

    // Non-persistent housekeeping: trims process working sets and asks the kernel to drop cached standby pages.
    // No process is closed and nothing is written to disk or the registry.
    public static class MemoryOptimizer
    {
        [StructLayout(LayoutKind.Sequential)]
        private struct MemoryStatusEx
        {
            public uint Length;
            public uint MemoryLoad;
            public ulong TotalPhys;
            public ulong AvailPhys;
            public ulong TotalPageFile;
            public ulong AvailPageFile;
            public ulong TotalVirtual;
            public ulong AvailVirtual;
            public ulong AvailExtendedVirtual;
        }

        [StructLayout(LayoutKind.Sequential)]
        private struct Luid
        {
            public uint LowPart;
            public int HighPart;
        }

        [StructLayout(LayoutKind.Sequential)]
        private struct TokenPrivileges
        {
            public uint PrivilegeCount;
            public Luid PrivilegeLuid;
            public uint Attributes;
        }

        [DllImport("kernel32.dll", SetLastError = true)]
        private static extern bool GlobalMemoryStatusEx(ref MemoryStatusEx buffer);

        [DllImport("kernel32.dll")]
        private static extern IntPtr GetCurrentProcess();

        [DllImport("kernel32.dll", SetLastError = true)]
        private static extern bool CloseHandle(IntPtr handle);

        [DllImport("kernel32.dll", SetLastError = true)]
        private static extern IntPtr OpenProcess(uint access, bool inheritHandle, int processId);

        [DllImport("advapi32.dll", SetLastError = true)]
        private static extern bool OpenProcessToken(IntPtr process, uint access, out IntPtr token);

        [DllImport("advapi32.dll", SetLastError = true, CharSet = CharSet.Unicode)]
        private static extern bool LookupPrivilegeValue(string system, string name, out Luid luid);

        [DllImport("advapi32.dll", SetLastError = true)]
        private static extern bool AdjustTokenPrivileges(IntPtr token, bool disableAll, ref TokenPrivileges newState, uint bufferLength, IntPtr previousState, IntPtr returnLength);

        [DllImport("psapi.dll", SetLastError = true)]
        private static extern bool EmptyWorkingSet(IntPtr process);

        [DllImport("ntdll.dll")]
        private static extern int NtSetSystemInformation(int infoClass, ref int info, int length);

        private const uint ProcessQueryInformation = 0x0400;
        private const uint ProcessSetQuota = 0x0100;
        private const int SystemMemoryListInformation = 0x50;
        private const int MemoryPurgeStandbyList = 4;

        public static void ReadMemory(out ulong total, out ulong avail)
        {
            total = 0UL;
            avail = 0UL;
            try
            {
                MemoryStatusEx m = new MemoryStatusEx();
                m.Length = (uint)Marshal.SizeOf(typeof(MemoryStatusEx));
                if (GlobalMemoryStatusEx(ref m))
                {
                    total = m.TotalPhys;
                    avail = m.AvailPhys;
                }
            }
            catch { }
        }

        public static MemoryOptimizeResult Optimize()
        {
            MemoryOptimizeResult result = new MemoryOptimizeResult();
            try
            {
                ulong total, before;
                ReadMemory(out total, out before);
                result.BeforeAvail = before;
                EnablePrivilege("SeDebugPrivilege");
                EnablePrivilege("SeProfileSingleProcessPrivilege");
                result.StandbyPurged = PurgeStandbyList();
                TrimWorkingSets(result);
                Thread.Sleep(350);
                ulong totalAfter, after;
                ReadMemory(out totalAfter, out after);
                result.AfterAvail = after;
                result.FreedBytes = after > before ? (long)Math.Min(after - before, (ulong)long.MaxValue) : 0L;
            }
            catch (Exception ex)
            {
                result.Error = ex.Message;
            }
            return result;
        }

        public static string FormatSummary(MemoryOptimizeResult result)
        {
            if (result == null) return "";
            if (result.Error != null) return "Could not free memory";
            string tail = PagePlural(result.TrimmedProcesses, "process trimmed", "processes trimmed");
            if (result.FreedBytes <= 0) return "Already lean  ·  " + tail;
            return "Freed " + ByteFormat.Format(result.FreedBytes) + "  ·  " + tail;
        }

        public static string DetailText(MemoryOptimizeResult result)
        {
            if (result == null) return "";
            if (result.Error != null) return result.Error;
            StringBuilder sb = new StringBuilder();
            if (result.FreedBytes > 0)
                sb.Append("Freed ").Append(ByteFormat.Format(result.FreedBytes)).Append(" of memory across ").Append(PagePlural(result.TrimmedProcesses, "process", "processes")).Append(".");
            else
                sb.Append("Memory was already lean. ").Append(PagePlural(result.TrimmedProcesses, "process was", "processes were")).Append(" trimmed.");
            sb.Append("\n\n");
            sb.Append(result.StandbyPurged ? "Cached standby memory was cleared. " : "The standby cache was skipped — run as administrator to clear it too. ");
            sb.Append("No apps were closed; Windows reloads pages from disk if an app needs them again.");
            return sb.ToString();
        }

        private static string PagePlural(int count, string one, string many)
        {
            return (count == 1 ? "1 " : count.ToString(CultureInfo.InvariantCulture) + " ") + (count == 1 ? one : many);
        }

        private static void EnablePrivilege(string name)
        {
            IntPtr token = IntPtr.Zero;
            try
            {
                if (!OpenProcessToken(GetCurrentProcess(), 0x0020 | 0x0008, out token)) return;
                Luid luid;
                if (!LookupPrivilegeValue(null, name, out luid)) return;
                TokenPrivileges tp = new TokenPrivileges();
                tp.PrivilegeCount = 1;
                tp.PrivilegeLuid = luid;
                tp.Attributes = 0x0002;
                AdjustTokenPrivileges(token, false, ref tp, 0, IntPtr.Zero, IntPtr.Zero);
            }
            catch { }
            finally
            {
                if (token != IntPtr.Zero) { try { CloseHandle(token); } catch { } }
            }
        }

        private static bool PurgeStandbyList()
        {
            try
            {
                int command = MemoryPurgeStandbyList;
                return NtSetSystemInformation(SystemMemoryListInformation, ref command, 4) == 0;
            }
            catch { return false; }
        }

        private static void TrimWorkingSets(MemoryOptimizeResult result)
        {
            int ownPid;
            try { ownPid = Process.GetCurrentProcess().Id; }
            catch { return; }
            Process[] processes;
            try { processes = Process.GetProcesses(); }
            catch { return; }
            foreach (Process proc in processes)
            {
                try
                {
                    int pid = proc.Id;
                    if (pid == 0 || pid == ownPid) continue;
                    result.ConsideredProcesses++;
                    IntPtr handle = OpenProcess(ProcessQueryInformation | ProcessSetQuota, false, pid);
                    if (handle == IntPtr.Zero) continue;
                    try
                    {
                        if (EmptyWorkingSet(handle)) result.TrimmedProcesses++;
                    }
                    finally
                    {
                        CloseHandle(handle);
                    }
                }
                catch { }
                finally
                {
                    try { proc.Dispose(); } catch { }
                }
            }
        }
    }

    public sealed class ProfileData
    {
        public string Preset = "custom";
        public List<string> Tweaks = new List<string>();
        public List<string> Apps = new List<string>();
        public List<string> Cleanup = new List<string>();
        public string AppVersion = "";
    }

    public static class ProfileService
    {
        public static string Export(string preset, IEnumerable<string> tweakIds, IEnumerable<string> appIds, IEnumerable<string> cleanupIds)
        {
            XElement root = new XElement("LumenProfile",
                new XAttribute("version", "1"),
                new XAttribute("app", AppPaths.Version),
                new XAttribute("preset", string.IsNullOrEmpty(preset) ? "custom" : preset));
            XElement tweaks = new XElement("Tweaks");
            if (tweakIds != null)
            {
                foreach (string id in tweakIds) if (!string.IsNullOrEmpty(id)) tweaks.Add(new XElement("Id", new XAttribute("id", id)));
            }
            root.Add(tweaks);
            XElement apps = new XElement("Apps");
            if (appIds != null)
            {
                foreach (string id in appIds) if (!string.IsNullOrEmpty(id)) apps.Add(new XElement("Id", new XAttribute("id", id)));
            }
            root.Add(apps);
            XElement cleanup = new XElement("Cleanup");
            if (cleanupIds != null)
            {
                foreach (string id in cleanupIds) if (!string.IsNullOrEmpty(id)) cleanup.Add(new XElement("Id", new XAttribute("id", id)));
            }
            root.Add(cleanup);
            XDocument doc = new XDocument(new XDeclaration("1.0", "utf-8", null), root);
            return doc.ToString();
        }

        public static ProfileData Import(string xml)
        {
            if (string.IsNullOrEmpty(xml)) throw new InvalidDataException("The profile file is empty.");
            XDocument doc;
            try
            {
                XmlReaderSettings readerSettings = new XmlReaderSettings();
                readerSettings.DtdProcessing = DtdProcessing.Prohibit;
                readerSettings.XmlResolver = null;
                using (StringReader sr = new StringReader(xml))
                using (XmlReader reader = XmlReader.Create(sr, readerSettings))
                {
                    doc = XDocument.Load(reader);
                }
            }
            catch (XmlException)
            {
                throw new InvalidDataException("The file is not a valid Lumen profile.");
            }
            XElement root = doc.Root;
            if (root == null || root.Name.LocalName != "LumenProfile") throw new InvalidDataException("The file is not a valid Lumen profile.");

            ProfileData data = new ProfileData();
            string preset = Attr(root, "preset") ?? "custom";
            if (preset != "clean" && preset != "balanced" && preset != "deep" && preset != "gaming") preset = "custom";
            data.Preset = preset;
            data.AppVersion = Attr(root, "app") ?? "";

            XElement tweaks = root.Element("Tweaks");
            if (tweaks != null)
            {
                foreach (XElement e in tweaks.Elements("Id"))
                {
                    TweakDef t = Catalog.FindTweak(Attr(e, "id"));
                    if (t != null && !data.Tweaks.Contains(t.Id)) data.Tweaks.Add(t.Id);
                }
            }
            XElement apps = root.Element("Apps");
            if (apps != null)
            {
                foreach (XElement e in apps.Elements("Id"))
                {
                    AppDef a = Catalog.FindApp(Attr(e, "id"));
                    if (a != null && !data.Apps.Contains(a.Id)) data.Apps.Add(a.Id);
                }
            }
            XElement cleanup = root.Element("Cleanup");
            if (cleanup != null)
            {
                foreach (XElement e in cleanup.Elements("Id"))
                {
                    string id = Attr(e, "id");
                    if (CleanupService.FindTarget(id) != null && !data.Cleanup.Contains(id)) data.Cleanup.Add(id);
                }
            }
            return data;
        }

        private static string Attr(XElement e, string name)
        {
            XAttribute a = e.Attribute(name);
            return a == null ? null : a.Value;
        }
    }

    public sealed class StartupEntry
    {
        public string Name;
        public string Command;
        public string Source;
    }

    public static class StartupInspector
    {
        public static List<StartupEntry> Read()
        {
            List<StartupEntry> list = new List<StartupEntry>();
            HashSet<string> seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            ReadRunKey(RegistryHive.CurrentUser, RegistryView.Registry64, @"Software\Microsoft\Windows\CurrentVersion\Run", "Registry · current user", list, seen);
            ReadRunKey(RegistryHive.LocalMachine, RegistryView.Registry64, @"SOFTWARE\Microsoft\Windows\CurrentVersion\Run", "Registry · all users", list, seen);
            ReadRunKey(RegistryHive.LocalMachine, RegistryView.Registry32, @"SOFTWARE\Microsoft\Windows\CurrentVersion\Run", "Registry · all users (32-bit)", list, seen);
            ReadFolder(Environment.GetFolderPath(Environment.SpecialFolder.Startup), "Startup folder", list, seen);
            ReadFolder(Environment.GetFolderPath(Environment.SpecialFolder.CommonStartup), "Common startup folder", list, seen);
            list.Sort(delegate(StartupEntry a, StartupEntry b) { return string.Compare(a.Name, b.Name, StringComparison.OrdinalIgnoreCase); });
            return list;
        }

        private static void ReadRunKey(RegistryHive hive, RegistryView view, string path, string source, List<StartupEntry> list, HashSet<string> seen)
        {
            try
            {
                using (RegistryKey baseKey = RegistryKey.OpenBaseKey(hive, view))
                using (RegistryKey key = baseKey.OpenSubKey(path, false))
                {
                    if (key == null) return;
                    foreach (string name in key.GetValueNames())
                    {
                        if (string.IsNullOrEmpty(name)) continue;
                        string cmd = "";
                        try { cmd = Convert.ToString(key.GetValue(name), CultureInfo.InvariantCulture) ?? ""; }
                        catch { }
                        Add(list, seen, name, cmd, source);
                    }
                }
            }
            catch { }
        }

        private static void ReadFolder(string dir, string source, List<StartupEntry> list, HashSet<string> seen)
        {
            try
            {
                if (string.IsNullOrEmpty(dir) || !Directory.Exists(dir)) return;
                foreach (string file in Directory.GetFiles(dir))
                {
                    string name = Path.GetFileName(file);
                    if (string.IsNullOrEmpty(name) || string.Equals(name, "desktop.ini", StringComparison.OrdinalIgnoreCase)) continue;
                    try
                    {
                        if ((File.GetAttributes(file) & FileAttributes.Hidden) != 0) continue;
                    }
                    catch { }
                    Add(list, seen, Path.GetFileNameWithoutExtension(file), file, source);
                }
            }
            catch { }
        }

        private static void Add(List<StartupEntry> list, HashSet<string> seen, string name, string command, string source)
        {
            if (!seen.Add(name + "|" + source)) return;
            StartupEntry e = new StartupEntry();
            e.Name = name;
            e.Command = command;
            e.Source = source;
            list.Add(e);
        }
    }

    public sealed class AdapterInfo
    {
        public string Name;
        public string Type;
        public string Address;
        public string Gateway;
        public string Dns;
        public long SpeedMbps;
        public bool Wifi;
    }

    public static class NetworkInspector
    {
        public static List<AdapterInfo> Snapshot()
        {
            List<AdapterInfo> list = new List<AdapterInfo>();
            try
            {
                foreach (NetworkInterface ni in NetworkInterface.GetAllNetworkInterfaces())
                {
                    try
                    {
                        if (ni.OperationalStatus != OperationalStatus.Up) continue;
                        if (ni.NetworkInterfaceType == NetworkInterfaceType.Loopback || ni.NetworkInterfaceType == NetworkInterfaceType.Tunnel) continue;
                        IPInterfaceProperties props = ni.GetIPProperties();
                        string address = "";
                        foreach (UnicastIPAddressInformation ua in props.UnicastAddresses)
                        {
                            if (ua.Address.AddressFamily == AddressFamily.InterNetwork) { address = ua.Address.ToString(); break; }
                        }
                        if (address.Length == 0) continue;
                        string gateway = "";
                        foreach (GatewayIPAddressInformation gw in props.GatewayAddresses)
                        {
                            if (gw.Address.AddressFamily == AddressFamily.InterNetwork) { gateway = gw.Address.ToString(); break; }
                        }
                        List<string> dnsList = new List<string>();
                        foreach (IPAddress d in props.DnsAddresses)
                        {
                            if (d.AddressFamily == AddressFamily.InterNetwork) dnsList.Add(d.ToString());
                        }
                        AdapterInfo a = new AdapterInfo();
                        a.Name = string.IsNullOrEmpty(ni.Name) ? ni.Description : ni.Name;
                        a.Wifi = ni.NetworkInterfaceType == NetworkInterfaceType.Wireless80211;
                        a.Type = a.Wifi ? "Wi-Fi" : ((ni.NetworkInterfaceType == NetworkInterfaceType.Ethernet || ni.NetworkInterfaceType == NetworkInterfaceType.GigabitEthernet || ni.NetworkInterfaceType == NetworkInterfaceType.FastEthernetT) ? "Ethernet" : "Network");
                        a.Address = address;
                        a.Gateway = gateway;
                        a.Dns = string.Join(", ", dnsList.ToArray());
                        try { a.SpeedMbps = ni.Speed > 0 ? ni.Speed / 1000000L : 0L; }
                        catch { }
                        list.Add(a);
                    }
                    catch { }
                }
            }
            catch { }
            return list;
        }
    }

    public static class SystemState
    {
        public static bool PendingReboot()
        {
            if (KeyExists(RegistryHive.LocalMachine, @"SOFTWARE\Microsoft\Windows\CurrentVersion\Component Based Servicing\RebootPending")) return true;
            if (KeyExists(RegistryHive.LocalMachine, @"SOFTWARE\Microsoft\Windows\CurrentVersion\Component Based Servicing\RebootInProgress")) return true;
            if (KeyExists(RegistryHive.LocalMachine, @"SOFTWARE\Microsoft\Windows\CurrentVersion\WindowsUpdate\Auto Update\RebootRequired")) return true;
            if (ValueExists(RegistryHive.LocalMachine, @"SYSTEM\CurrentControlSet\Control\Session Manager", "PendingFileRenameOperations")) return true;
            return false;
        }

        public static string ReadGpuName()
        {
            try
            {
                using (RegistryKey baseKey = RegistryKey.OpenBaseKey(RegistryHive.LocalMachine, RegistryView.Registry64))
                using (RegistryKey cls = baseKey.OpenSubKey(@"SYSTEM\CurrentControlSet\Control\Class\{4d36e968-e325-11ce-bfc1-08002be10318}", false))
                {
                    if (cls != null)
                    {
                        string best = null;
                        foreach (string sub in cls.GetSubKeyNames())
                        {
                            if (string.IsNullOrEmpty(sub) || !char.IsDigit(sub[0])) continue;
                            try
                            {
                                using (RegistryKey k = cls.OpenSubKey(sub, false))
                                {
                                    if (k == null) continue;
                                    string desc = k.GetValue("DriverDesc") as string;
                                    if (string.IsNullOrEmpty(desc)) continue;
                                    desc = desc.Trim();
                                    bool virtualAdapter = desc.IndexOf("Basic Display", StringComparison.OrdinalIgnoreCase) >= 0
                                        || desc.IndexOf("Remote Display", StringComparison.OrdinalIgnoreCase) >= 0
                                        || desc.IndexOf("Indirect Display", StringComparison.OrdinalIgnoreCase) >= 0;
                                    if (!virtualAdapter) return desc;
                                    if (best == null) best = desc;
                                }
                            }
                            catch { }
                        }
                        if (!string.IsNullOrEmpty(best)) return best;
                    }
                }
            }
            catch { }
            return "Graphics adapter";
        }

        private static bool KeyExists(RegistryHive hive, string path)
        {
            try
            {
                using (RegistryKey baseKey = RegistryKey.OpenBaseKey(hive, RegistryView.Registry64))
                using (RegistryKey key = baseKey.OpenSubKey(path, false))
                {
                    return key != null;
                }
            }
            catch
            {
                return false;
            }
        }

        private static bool ValueExists(RegistryHive hive, string path, string name)
        {
            try
            {
                using (RegistryKey baseKey = RegistryKey.OpenBaseKey(hive, RegistryView.Registry64))
                using (RegistryKey key = baseKey.OpenSubKey(path, false))
                {
                    return key != null && key.GetValue(name, null) != null;
                }
            }
            catch
            {
                return false;
            }
        }
    }

    public sealed class HealthFinding
    {
        public string Id = "";
        public string Title = "";
        public string Detail = "";
        public int Severity;
        public string ActionLabel = "";
        public string ActionKind = "";
    }

    public sealed class HealthReport
    {
        public List<HealthFinding> Findings = new List<HealthFinding>();
        public int Score = 100;
        public int GoodCount;
        public int NoticeCount;
        public int WarningCount;
        public string Summary = "Looking good";
    }

    public static class HealthInspector
    {
        public const int SeverityGood = 0;
        public const int SeverityNotice = 1;
        public const int SeverityWarning = 2;

        public static int ScoreFor(int notices, int warnings)
        {
            int score = 100 - notices * 7 - warnings * 14;
            if (score < 0) score = 0;
            if (score > 100) score = 100;
            return score;
        }

        public static string GradeFor(int score)
        {
            if (score >= 90) return "Looking good";
            if (score >= 70) return "A few things to tighten";
            return "Needs attention";
        }

        public static HealthReport Inspect(OsInfo os, int backupCount, bool hasPendingBackup)
        {
            HealthReport report = new HealthReport();
            int build = os != null ? os.Build : 0;

            bool reboot = false;
            try { reboot = SystemState.PendingReboot(); } catch { }
            if (reboot) Add(report, "reboot", SeverityWarning, "Restart pending", "Windows is waiting for a restart to finish updates or changes.", "", "");
            else Add(report, "reboot", SeverityGood, "No restart pending", "Windows is not waiting on a restart.", "", "");

            uint? telemetry = ReadInt(RegistryHive.LocalMachine, @"SOFTWARE\Policies\Microsoft\Windows\DataCollection", "AllowTelemetry");
            if (!telemetry.HasValue) telemetry = ReadInt(RegistryHive.LocalMachine, @"SOFTWARE\Microsoft\Windows\CurrentVersion\Policies\DataCollection", "AllowTelemetry");
            bool diagMin = telemetry.HasValue && telemetry.Value == 0;
            bool diagTrack = false;
            try { diagTrack = ServiceTools.IsRunning("DiagTrack"); } catch { }
            if (!diagMin)
                Add(report, "telemetry", SeverityNotice, "Diagnostic data is not minimized", "Windows is still allowed to send optional diagnostic data.", "Open Privacy", "page:privacy");
            else if (diagTrack)
                Add(report, "telemetry", SeverityNotice, "Telemetry service still running", "Diagnostic data is minimized, but the DiagTrack service is still active.", "Open Privacy", "page:privacy");
            else
                Add(report, "telemetry", SeverityGood, "Diagnostic data minimized", "Telemetry is trimmed and the DiagTrack service is stopped.", "", "");

            bool dvrOn = true;
            uint? dvr = ReadInt(RegistryHive.CurrentUser, @"System\GameConfigStore", "GameDVR_Enabled");
            if (dvr.HasValue && dvr.Value == 0) dvrOn = false;
            uint? dvrPolicy = ReadInt(RegistryHive.LocalMachine, @"SOFTWARE\Policies\Microsoft\Windows\GameDVR", "AllowGameDVR");
            if (dvrPolicy.HasValue && dvrPolicy.Value == 0) dvrOn = false;
            if (dvrOn) Add(report, "gamedvr", SeverityNotice, "Background game recording is on", "Game DVR records gameplay in the background by default.", "Open Performance", "page:performance");
            else Add(report, "gamedvr", SeverityGood, "Game DVR is off", "Games are not recorded in the background.", "", "");

            if (build >= 19041)
            {
                uint? hw = ReadInt(RegistryHive.LocalMachine, @"SYSTEM\CurrentControlSet\Control\GraphicsDrivers", "HwSchMode");
                if (hw.HasValue && hw.Value == 2)
                    Add(report, "hags", SeverityGood, "Hardware GPU scheduling is on", "Supported GPUs schedule work directly for lower latency.", "", "");
                else
                    Add(report, "hags", SeverityNotice, "Hardware GPU scheduling is off", "Turn it on in Gaming for lower latency on supported GPUs.", "Open Gaming", "page:gaming");
            }

            if (build >= 26100)
            {
                uint? recall = ReadInt(RegistryHive.LocalMachine, @"SOFTWARE\Policies\Microsoft\Windows\WindowsAI", "DisableAIDataAnalysis");
                if (recall.HasValue && recall.Value == 1)
                    Add(report, "recall", SeverityGood, "Recall analysis is blocked", "AI screen history analysis is turned off by policy.", "", "");
                else
                    Add(report, "recall", SeverityNotice, "Recall analysis is not blocked", "Windows Recall can analyze your screen history on this build.", "Open Privacy", "page:privacy");
            }

            int startup = 0;
            try
            {
                List<StartupEntry> entries = StartupInspector.Read();
                if (entries != null) startup = entries.Count;
            }
            catch { }
            if (startup >= 8)
                Add(report, "startup", SeverityWarning, startup + " apps start with Windows", "A long startup list slows sign-in and keeps background load high.", "Manage startup apps", "tool:startup-apps");
            else if (startup >= 4)
                Add(report, "startup", SeverityNotice, startup + " apps start with Windows", "Review what launches at sign-in and turn off what you do not need.", "Manage startup apps", "tool:startup-apps");
            else
                Add(report, "startup", SeverityGood, "Startup is light", startup == 0 ? "Nothing extra launches at sign-in." : startup + (startup == 1 ? " app starts" : " apps start") + " with Windows.", "", "");

            try
            {
                string root = Path.GetPathRoot(Environment.GetFolderPath(Environment.SpecialFolder.Windows));
                if (string.IsNullOrEmpty(root)) root = "C:\\";
                DriveInfo drive = new DriveInfo(root);
                if (drive.IsReady && drive.TotalSize > 0)
                {
                    long free = drive.AvailableFreeSpace;
                    long total = drive.TotalSize;
                    double pct = (double)free / total;
                    string size = ByteFormat.Format(free) + " free of " + ByteFormat.Format(total);
                    string driveName = root.TrimEnd('\\');
                    if (pct < 0.07 || free < 6L * 1024L * 1024L * 1024L)
                        Add(report, "disk", SeverityWarning, "Low disk space on " + driveName, size + ". Free some space before updates fail.", "Open Cleanup", "page:cleanup");
                    else if (pct < 0.12)
                        Add(report, "disk", SeverityNotice, "Disk space on " + driveName + " is getting tight", size + ". A quick cleanup can reclaim temporary files.", "Open Cleanup", "page:cleanup");
                    else
                        Add(report, "disk", SeverityGood, "Plenty of disk space", size + " on " + driveName + ".", "", "");
                }
            }
            catch { }

            if (hasPendingBackup)
                Add(report, "backup", SeverityGood, "Undo is ready", "Your latest backup can be restored from Backup & restore.", "", "");
            else if (backupCount > 0)
                Add(report, "backup", SeverityGood, backupCount == 1 ? "1 backup saved" : backupCount + " backups saved", "Every apply is written to the local backup folder first.", "", "");
            else
                Add(report, "backup", SeverityGood, "No backup saved yet", "Lumen writes one automatically before the first apply.", "", "");

            foreach (HealthFinding f in report.Findings)
            {
                if (f.Severity == SeverityWarning) report.WarningCount++;
                else if (f.Severity == SeverityNotice) report.NoticeCount++;
                else report.GoodCount++;
            }
            report.Score = ScoreFor(report.NoticeCount, report.WarningCount);
            report.Summary = GradeFor(report.Score);
            return report;
        }

        private static void Add(HealthReport report, string id, int severity, string title, string detail, string actionLabel, string actionKind)
        {
            HealthFinding f = new HealthFinding();
            f.Id = id;
            f.Severity = severity;
            f.Title = title;
            f.Detail = detail;
            f.ActionLabel = actionLabel ?? "";
            f.ActionKind = actionKind ?? "";
            report.Findings.Add(f);
        }

        private static uint? ReadInt(RegistryHive hive, string path, string name)
        {
            try
            {
                using (RegistryKey baseKey = RegistryKey.OpenBaseKey(hive, RegistryView.Registry64))
                using (RegistryKey key = baseKey.OpenSubKey(path, false))
                {
                    if (key == null) return null;
                    object raw = key.GetValue(name, null);
                    if (raw == null) return null;
                    if (raw is int) return unchecked((uint)(int)raw);
                    if (raw is long) return unchecked((uint)(long)raw);
                    if (raw is uint) return (uint)raw;
                    string s = raw as string;
                    uint parsed;
                    if (s != null && uint.TryParse(s.Trim(), NumberStyles.Integer, CultureInfo.InvariantCulture, out parsed)) return parsed;
                    return null;
                }
            }
            catch
            {
                return null;
            }
        }
    }

    public static class SystemReport
    {
        [DllImport("kernel32.dll")]
        private static extern ulong GetTickCount64();

        public static string Build(OsInfo os, string presetKey, IEnumerable<string> selectedTweakIds, IEnumerable<string> selectedAppIds,
            IList<BackupSession> backups, ICollection<string> installedPackages, bool appsScanned)
        {
            StringBuilder sb = new StringBuilder();
            sb.AppendLine(AppPaths.ProductName + "  ·  System report");
            sb.AppendLine("App version: " + AppPaths.Version);
            sb.AppendLine("Generated: " + DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss", CultureInfo.InvariantCulture));
            sb.AppendLine();
            sb.AppendLine("SYSTEM");
            sb.AppendLine("  Operating system : " + (os != null ? os.Caption + "  (" + os.Version + ")" : "Unknown"));
            sb.AppendLine("  Architecture     : " + (os != null ? os.Architecture : (Environment.Is64BitOperatingSystem ? "64-bit" : "32-bit")));
            sb.AppendLine("  Device name      : " + Environment.MachineName);
            sb.AppendLine("  User             : " + Environment.UserName + (Elevation.IsAdministrator() ? "  (administrator)" : "  (standard user)"));
            sb.AppendLine("  Processor        : " + ReadCpuName() + "  ·  " + Environment.ProcessorCount + " logical processors");
            sb.AppendLine("  Graphics         : " + SystemState.ReadGpuName());
            ulong total, avail;
            MemoryOptimizer.ReadMemory(out total, out avail);
            sb.AppendLine("  Memory           : " + ByteFormat.Format((long)Math.Min(total, (ulong)long.MaxValue)) + " total  ·  " + ByteFormat.Format((long)Math.Min(avail, (ulong)long.MaxValue)) + " available");
            sb.AppendLine("  Uptime           : " + UptimeText());
            sb.AppendLine("  Restart pending  : " + (SystemState.PendingReboot() ? "Yes — restart to finish pending changes" : "No"));
            sb.AppendLine();
            sb.AppendLine("STORAGE");
            bool anyDrive = false;
            try
            {
                foreach (DriveInfo d in DriveInfo.GetDrives())
                {
                    try
                    {
                        if (d.DriveType != DriveType.Fixed || !d.IsReady) continue;
                        long used = d.TotalSize > 0 ? (long)Math.Round(100.0 * (d.TotalSize - d.AvailableFreeSpace) / d.TotalSize) : 0L;
                        string label = string.IsNullOrEmpty(d.VolumeLabel) ? "Local disk" : d.VolumeLabel;
                        sb.AppendLine("  " + d.Name.TrimEnd('\\') + "  " + label + "  ·  " + ByteFormat.Format(d.AvailableFreeSpace) + " free of " + ByteFormat.Format(d.TotalSize) + " (" + used + "% used)");
                        anyDrive = true;
                    }
                    catch { }
                }
            }
            catch { }
            if (!anyDrive) sb.AppendLine("  No fixed drives reported.");
            sb.AppendLine();

            sb.AppendLine("NETWORK");
            List<AdapterInfo> adapters = NetworkInspector.Snapshot();
            if (adapters.Count == 0)
            {
                sb.AppendLine("  No active network adapters reported.");
            }
            else
            {
                foreach (AdapterInfo a in adapters)
                {
                    string extra = "";
                    if (a.Gateway.Length > 0) extra += "  ·  gateway " + a.Gateway;
                    if (a.SpeedMbps > 0) extra += "  ·  " + a.SpeedMbps + " Mbps";
                    if (a.Dns.Length > 0) extra += "  ·  DNS " + a.Dns;
                    sb.AppendLine("  " + a.Name + "  (" + a.Type + ")  ·  " + a.Address + extra);
                }
            }
            sb.AppendLine();
            sb.AppendLine("STARTUP APPS");
            List<StartupEntry> startup = StartupInspector.Read();
            sb.AppendLine("  Enabled startup entries : " + startup.Count);
            int shownStartup = 0;
            foreach (StartupEntry se in startup)
            {
                if (shownStartup >= 10) break;
                sb.AppendLine("    - " + se.Name + "  (" + se.Source + ")");
                shownStartup++;
            }
            sb.AppendLine();

            HashSet<string> selected = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            if (selectedTweakIds != null) foreach (string id in selectedTweakIds) selected.Add(id);
            int applicable = 0;
            foreach (TweakDef t in Catalog.Tweaks) if (os == null || t.IsApplicable(os.Build)) applicable++;
            sb.AppendLine("PLAN");
            sb.AppendLine("  Preset                : " + Catalog.PresetLabel(presetKey ?? "custom"));
            sb.AppendLine("  Tweaks selected       : " + selected.Count + " of " + applicable + " applicable");
            string[] groups = new string[] { "privacy", "performance", "gaming" };
            foreach (string group in groups)
            {
                List<TweakDef> chosen = new List<TweakDef>();
                foreach (TweakDef t in Catalog.Tweaks) if (t.Group == group && selected.Contains(t.Id)) chosen.Add(t);
                if (chosen.Count == 0) continue;
                sb.AppendLine("  " + Catalog.GroupLabel(group) + ":");
                foreach (TweakDef t in chosen) sb.AppendLine("    - " + t.Title + "  [" + t.Id + "]");
            }
            List<AppDef> queuedApps = new List<AppDef>();
            if (selectedAppIds != null)
            {
                HashSet<string> appIds = new HashSet<string>(selectedAppIds, StringComparer.OrdinalIgnoreCase);
                foreach (AppDef a in Catalog.Apps) if (appIds.Contains(a.Id)) queuedApps.Add(a);
            }
            sb.AppendLine("  Apps queued for removal : " + queuedApps.Count);
            foreach (AppDef a in queuedApps) sb.AppendLine("    - " + a.Title + "  [" + a.Id + "]");
            sb.AppendLine();

            sb.AppendLine("APPS");
            if (appsScanned && installedPackages != null)
            {
                List<string> found = new List<string>();
                foreach (AppDef a in Catalog.Apps)
                {
                    foreach (string pkg in a.Packages)
                    {
                        if (installedPackages.Contains(pkg)) { found.Add(a.Title); break; }
                    }
                }
                sb.AppendLine("  Catalog apps detected : " + found.Count + " of " + Catalog.Apps.Count);
                if (found.Count > 0) sb.AppendLine("    " + string.Join(", ", found.ToArray()));
            }
            else
            {
                sb.AppendLine("  Catalog apps detected : not scanned yet");
            }
            sb.AppendLine();

            sb.AppendLine("BACKUPS");
            if (backups == null || backups.Count == 0)
            {
                sb.AppendLine("  No backups saved yet.");
            }
            else
            {
                sb.AppendLine("  Saved backups : " + backups.Count);
                int shown = 0;
                foreach (BackupSession b in backups)
                {
                    if (shown >= 5) break;
                    sb.AppendLine("    - " + b.Created.ToString("yyyy-MM-dd HH:mm", CultureInfo.InvariantCulture) + "  ·  " + (b.Label ?? "Custom") + "  ·  " + b.RestorableCount + " restorable changes" + (b.Reverted ? "  ·  reverted" : ""));
                    shown++;
                }
            }
            sb.AppendLine();
            sb.AppendLine("This report was generated locally by " + AppPaths.ProductName + ". Nothing was uploaded.");
            return sb.ToString();
        }

        public static string Save(string directory, string text)
        {
            if (string.IsNullOrEmpty(directory)) throw new ArgumentException("A report folder is required.");
            Directory.CreateDirectory(directory);
            string stamp = DateTime.Now.ToString("yyyyMMdd-HHmmss", CultureInfo.InvariantCulture);
            string path = Path.Combine(directory, "lumen-report-" + stamp + ".txt");
            int n = 2;
            while (File.Exists(path))
            {
                path = Path.Combine(directory, "lumen-report-" + stamp + "-" + n.ToString(CultureInfo.InvariantCulture) + ".txt");
                n++;
            }
            File.WriteAllText(path, text ?? "", new UTF8Encoding(false));
            return path;
        }

        private static string ReadCpuName()
        {
            try
            {
                using (RegistryKey k = Registry.LocalMachine.OpenSubKey(@"HARDWARE\DESCRIPTION\System\CentralProcessor\0"))
                {
                    if (k != null)
                    {
                        string s = k.GetValue("ProcessorNameString") as string;
                        if (!string.IsNullOrEmpty(s)) return s.Trim();
                    }
                }
            }
            catch { }
            return "Processor";
        }

        private static string UptimeText()
        {
            ulong ms = 0UL;
            try { ms = GetTickCount64(); }
            catch { }
            if (ms == 0UL) return "Just started";
            long mins = (long)(ms / 60000UL);
            long days = mins / 1440; mins %= 1440;
            long hours = mins / 60; mins %= 60;
            if (days > 0) return days + " d  " + hours + " h  " + mins + " min";
            if (hours > 0) return hours + " h  " + mins + " min";
            if (mins > 0) return mins + " min";
            return "Less than a minute";
        }
    }

    public sealed class UpdateInfo
    {
        public bool Available;
        public string CurrentVersion = AppPaths.Version;
        public string LatestVersion = "";
        public string ReleaseUrl = UpdateChecker.ReleasesUrl;
        public string Notes = "";
        public string PublishedAt = "";
        public string Error = "";
    }

    public static class UpdateChecker
    {
        public const string RepoOwner = "Time2207";
        public const string RepoName = "LumenDebloat";
        public const string RepoUrl = "https://github.com/Time2207/LumenDebloat";
        public const string ReleasesUrl = "https://github.com/Time2207/LumenDebloat/releases";
        public const string LatestApiUrl = "https://api.github.com/repos/Time2207/LumenDebloat/releases/latest";

        private static void EnsureTls()
        {
            // .NET Framework still defaults to TLS 1.0-era protocols unless told otherwise; GitHub requires TLS 1.2+.
            try
            {
                ServicePointManager.SecurityProtocol = (SecurityProtocolType)3072 | (SecurityProtocolType)12288;
            }
            catch
            {
                try { ServicePointManager.SecurityProtocol = (SecurityProtocolType)3072; }
                catch { }
            }
        }

        public static UpdateInfo Check(int timeoutMs)
        {
            if (timeoutMs <= 0) timeoutMs = 10000;
            EnsureTls();
            string apiError = null;
            try
            {
                string json = Download(LatestApiUrl, timeoutMs, true);
                return Parse(json, AppPaths.Version);
            }
            catch (Exception ex)
            {
                apiError = FriendlyError(ex);
            }

            try
            {
                string tag = ResolveLatestTag(timeoutMs);
                if (!string.IsNullOrEmpty(tag))
                {
                    UpdateInfo info = new UpdateInfo();
                    info.CurrentVersion = AppPaths.Version;
                    info.LatestVersion = NormalizeVersion(tag);
                    info.ReleaseUrl = ReleasesUrl + "/tag/" + Uri.EscapeDataString(tag);
                    info.Available = CompareVersions(info.LatestVersion, info.CurrentVersion) > 0;
                    return info;
                }
            }
            catch { }

            UpdateInfo failed = new UpdateInfo();
            failed.CurrentVersion = AppPaths.Version;
            failed.Error = apiError ?? "Could not reach GitHub. Check your internet connection and try again.";
            return failed;
        }

        public static UpdateInfo Parse(string json, string currentVersion)
        {
            UpdateInfo info = new UpdateInfo();
            info.CurrentVersion = string.IsNullOrEmpty(currentVersion) ? AppPaths.Version : currentVersion;
            if (string.IsNullOrEmpty(json)) throw new InvalidDataException("GitHub returned an empty response.");
            string tag = ReadJsonString(json, "tag_name");
            if (string.IsNullOrEmpty(tag) || string.IsNullOrEmpty(NormalizeVersion(tag)))
                throw new InvalidDataException("The GitHub response did not include a release tag.");
            info.LatestVersion = NormalizeVersion(tag);
            string url = ReadJsonString(json, "html_url");
            info.ReleaseUrl = !string.IsNullOrEmpty(url) ? url : ReleasesUrl + "/tag/" + tag;
            string body = ReadJsonString(json, "body") ?? "";
            if (body.Length > 2000) body = body.Substring(0, 2000);
            info.Notes = body.Replace("\r\n", "\n").Trim();
            info.PublishedAt = ReadJsonString(json, "published_at") ?? "";
            info.Available = CompareVersions(info.LatestVersion, info.CurrentVersion) > 0;
            return info;
        }

        public static string NormalizeVersion(string version)
        {
            if (version == null) return "";
            string v = version.Trim();
            while (v.Length > 0 && (v[0] == 'v' || v[0] == 'V' || v[0] == ' ')) v = v.Substring(1).Trim();
            int cut = v.IndexOfAny(new char[] { '-', '+', ' ' });
            if (cut >= 0) v = v.Substring(0, cut);
            return v.Trim();
        }

        public static int CompareVersions(string left, string right)
        {
            int[] a = ParseVersionParts(NormalizeVersion(left));
            int[] b = ParseVersionParts(NormalizeVersion(right));
            for (int i = 0; i < 4; i++)
            {
                if (a[i] != b[i]) return a[i] < b[i] ? -1 : 1;
            }
            return 0;
        }

        private static int[] ParseVersionParts(string v)
        {
            int[] parts = new int[4];
            if (string.IsNullOrEmpty(v)) return parts;
            string[] segs = v.Split('.');
            for (int i = 0; i < 4 && i < segs.Length; i++)
            {
                string s = segs[i].Trim();
                int n = 0;
                int j = 0;
                while (j < s.Length && s[j] >= '0' && s[j] <= '9')
                {
                    if (n < 100000000) n = n * 10 + (s[j] - '0');
                    j++;
                }
                parts[i] = n;
            }
            return parts;
        }

        private static string Download(string url, int timeoutMs, bool wantJson)
        {
            HttpWebRequest req = (HttpWebRequest)WebRequest.Create(url);
            req.Method = "GET";
            req.UserAgent = "LumenDebloat/" + AppPaths.Version;
            if (wantJson) req.Accept = "application/vnd.github+json";
            req.Timeout = timeoutMs;
            req.ReadWriteTimeout = timeoutMs;
            req.AllowAutoRedirect = true;
            req.AutomaticDecompression = DecompressionMethods.GZip | DecompressionMethods.Deflate;
            using (HttpWebResponse resp = (HttpWebResponse)req.GetResponse())
            using (Stream stream = resp.GetResponseStream())
            using (StreamReader reader = new StreamReader(stream, Encoding.UTF8))
            {
                return reader.ReadToEnd();
            }
        }

        private static string ResolveLatestTag(int timeoutMs)
        {
            HttpWebRequest req = (HttpWebRequest)WebRequest.Create(ReleasesUrl + "/latest");
            req.Method = "HEAD";
            req.UserAgent = "LumenDebloat/" + AppPaths.Version;
            req.Timeout = timeoutMs;
            req.AllowAutoRedirect = false;
            try
            {
                using (HttpWebResponse resp = (HttpWebResponse)req.GetResponse()) { return TagFromUrl(resp.Headers["Location"]); }
            }
            catch (WebException ex)
            {
                HttpWebResponse resp = ex.Response as HttpWebResponse;
                if (resp == null) throw;
                using (resp)
                {
                    string location = resp.Headers["Location"];
                    if (!string.IsNullOrEmpty(location)) return TagFromUrl(location);
                }
                return null;
            }
        }

        private static string TagFromUrl(string location)
        {
            if (string.IsNullOrEmpty(location)) return null;
            int idx = location.IndexOf("/tag/", StringComparison.OrdinalIgnoreCase);
            if (idx < 0) return null;
            string tag = location.Substring(idx + 5).Trim().Trim('/');
            return tag.Length > 0 ? Uri.UnescapeDataString(tag) : null;
        }

        private static string FriendlyError(Exception ex)
        {
            WebException we = ex as WebException;
            if (we != null)
            {
                HttpWebResponse resp = we.Response as HttpWebResponse;
                if (resp != null)
                {
                    int code = (int)resp.StatusCode;
                    resp.Close();
                    if (code == 404) return "No published release was found on GitHub yet.";
                    if (code == 403) return "GitHub refused the request right now (rate limit). Try again in a little while.";
                    return "GitHub replied with HTTP " + code + ". Try again later.";
                }
                if (we.Status == WebExceptionStatus.Timeout) return "GitHub did not respond in time. Check your connection and try again.";
                if (we.Status == WebExceptionStatus.NameResolutionFailure || we.Status == WebExceptionStatus.ConnectFailure)
                    return "Could not reach GitHub. Check your internet connection and try again.";
                if (we.Status == WebExceptionStatus.SecureChannelFailure || we.Status == WebExceptionStatus.TrustFailure)
                    return "Could not establish a secure (TLS) connection to GitHub. Make sure TLS 1.2 is enabled in Windows Internet options and try again.";
            }
            return string.IsNullOrEmpty(ex.Message) ? "Could not reach GitHub. Check your internet connection and try again." : ex.Message;
        }

        private static string ReadJsonString(string json, string key)
        {
            if (json == null) return null;
            string needle = "\"" + key + "\"";
            int i = json.IndexOf(needle, StringComparison.Ordinal);
            if (i < 0) return null;
            i += needle.Length;
            while (i < json.Length && char.IsWhiteSpace(json[i])) i++;
            if (i >= json.Length || json[i] != ':') return null;
            i++;
            while (i < json.Length && char.IsWhiteSpace(json[i])) i++;
            if (i >= json.Length || json[i] != '"') return null;
            i++;
            StringBuilder sb = new StringBuilder();
            while (i < json.Length)
            {
                char c = json[i++];
                if (c == '"') return sb.ToString();
                if (c != '\\')
                {
                    sb.Append(c);
                    continue;
                }
                if (i >= json.Length) break;
                char e = json[i++];
                if (e == 'n') sb.Append('\n');
                else if (e == 'r') sb.Append('\r');
                else if (e == 't') sb.Append('\t');
                else if (e == 'b') sb.Append('\b');
                else if (e == 'f') sb.Append('\f');
                else if (e == 'u')
                {
                    if (i + 4 <= json.Length)
                    {
                        int code;
                        if (int.TryParse(json.Substring(i, 4), NumberStyles.HexNumber, CultureInfo.InvariantCulture, out code)) sb.Append((char)code);
                        i += 4;
                    }
                }
                else sb.Append(e);
            }
            return sb.ToString();
        }
    }
}
