using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using Microsoft.Win32;
using Lumen;

namespace LumenTests
{
    internal static class EngineTests
    {
        private static int _passed;
        private static int _failed;

        private static void Check(bool condition, string name)
        {
            if (condition)
            {
                _passed++;
                Console.WriteLine("  PASS  " + name);
            }
            else
            {
                _failed++;
                Console.WriteLine("  FAIL  " + name);
            }
        }

        private static void Equal<T>(T expected, T actual, string name)
        {
            bool ok = EqualityComparer<T>.Default.Equals(expected, actual);
            Check(ok, name + (ok ? "" : " (expected " + expected + ", got " + actual + ")"));
        }

        private static int Main()
        {
            Console.WriteLine("Lumen engine tests");
            Console.WriteLine("------------------");
            TestCatalog();
            TestPresets();
            TestCodec();
            TestBackupRoundTrip();
            TestProfiles();
            TestRealRegistryApplyAndRevert();
            TestDirectoryCleaner();
            TestCleanupScan();
            TestAppScript();
            TestBytes();
            TestServicesReadOnly();
            TestAppDetection();
            TestInspectors();
            TestMemoryOptimizer();
            TestSystemReport();
            TestUpdateChecker();
            TestRestorePoints();
            TestHealthInspector();

            Console.WriteLine();
            Console.WriteLine("Result: " + _passed + " passed, " + _failed + " failed");
            return _failed == 0 ? 0 : 1;
        }

        private static void TestCatalog()
        {
            Console.WriteLine("[catalog]");
            HashSet<string> ids = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            HashSet<string> regTargets = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            Regex idRegex = new Regex("^[a-z0-9-]+$");
            Regex packageRegex = new Regex("^[A-Za-z0-9._-]+$");
            bool allIdsValid = true, allHaveChanges = true, allFields = true, noDupTargets = true;
            foreach (TweakDef t in Catalog.Tweaks)
            {
                if (!idRegex.IsMatch(t.Id) || !ids.Add(t.Id)) allIdsValid = false;
                if (t.Changes.Count == 0) allHaveChanges = false;
                if (string.IsNullOrEmpty(t.Title) || string.IsNullOrEmpty(t.Description) || string.IsNullOrEmpty(t.Section) || string.IsNullOrEmpty(t.Group)) allFields = false;
                if (t.Group != "privacy" && t.Group != "performance" && t.Group != "gaming") allFields = false;
                if (t.Title.Length > 58) { allFields = false; Console.WriteLine("    title too long: " + t.Title); }
                if (t.Description.Length > 170) { allFields = false; Console.WriteLine("    description too long: " + t.Id + " (" + t.Description.Length + ")"); }
                foreach (ChangeDef c in t.Changes)
                {
                    if (c.Kind == ChangeKind.Registry)
                    {
                        string target = c.Hive + "\\" + c.KeyPath + "\\" + c.ValueName;
                        if (!regTargets.Add(target)) { noDupTargets = false; Console.WriteLine("    duplicate target: " + target); }
                        if (string.IsNullOrEmpty(c.KeyPath) || string.IsNullOrEmpty(c.ValueName)) allFields = false;
                    }
                    else if (c.Kind == ChangeKind.Service && string.IsNullOrEmpty(c.ServiceName)) allFields = false;
                    else if (c.Kind == ChangeKind.ScheduledTask && (string.IsNullOrEmpty(c.TaskPath) || c.TaskPath.Contains("\""))) allFields = false;
                    else if (c.Kind == ChangeKind.PowerPlan && string.IsNullOrEmpty(c.PowerPlanGuid)) allFields = false;
                }
            }
            Check(allIdsValid, "tweak ids are unique and valid");
            Check(allHaveChanges, "every tweak has at least one change");
            Check(allFields, "catalog copy and change definitions are complete");
            Check(noDupTargets, "no two tweaks write the same registry value");

            HashSet<string> appSlugs = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            HashSet<string> packages = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            bool appsOk = true;
            foreach (AppDef a in Catalog.Apps)
            {
                if (!packageRegex.IsMatch(a.Id) || !appSlugs.Add(a.Id)) appsOk = false;
                if (string.IsNullOrEmpty(a.Title) || string.IsNullOrEmpty(a.Description) || string.IsNullOrEmpty(a.Monogram)) appsOk = false;
                try { AppRemovalService.ValidatePackages(a.Packages); }
                catch { appsOk = false; }
                foreach (string p in a.Packages) if (!packages.Add(p)) appsOk = false;
            }
            Check(appsOk, "app catalog ids, copy and package identifiers are valid (" + Catalog.Apps.Count + " apps)");
            Console.WriteLine("    catalog: " + Catalog.Tweaks.Count + " tweaks, " + Catalog.Apps.Count + " apps");
        }

        private static void TestPresets()
        {
            Console.WriteLine("[presets]");
            bool nested = true, cover = true, deepIsAll = true;
            foreach (TweakDef t in Catalog.Tweaks)
            {
                if (t.InClean && !t.InBalanced) nested = false;
                if (t.InBalanced && !t.InDeep) nested = false;
                if (!t.InClean && !t.InBalanced && !t.InDeep && !t.InGaming) cover = false;
                if (!t.InDeep) deepIsAll = false;
            }
            Check(nested, "Clean is a subset of Balanced, which is a subset of Deep");
            Check(cover, "every tweak belongs to at least one preset");
            Check(deepIsAll, "Deep Trim contains every tweak");

            int build10 = 19045, build11 = 22621, build11New = 26100;
            Equal(17, Catalog.PresetTweakIds("clean", build10).Count, "Clean has 17 tweaks");
            Equal(17, Catalog.PresetTweakIds("clean", build11).Count, "Clean has 17 tweaks on Windows 11");
            Equal(24, Catalog.PresetTweakIds("balanced", build10).Count, "Balanced has 24 applicable tweaks on Windows 10");
            Equal(26, Catalog.PresetTweakIds("balanced", build11).Count, "Balanced has 26 applicable tweaks on Windows 11");
            Equal(58, Catalog.PresetTweakIds("deep", build10).Count, "Deep has 58 applicable tweaks on Windows 10");
            Equal(60, Catalog.PresetTweakIds("deep", build11).Count, "Deep has 60 applicable tweaks on Windows 11");
            Equal(61, Catalog.PresetTweakIds("deep", build11New).Count, "Deep has 61 applicable tweaks on Windows 11 24H2+");
            Equal(12, Catalog.PresetTweakIds("gaming", build10).Count, "Gaming has 12 applicable tweaks on Windows 10");
            Equal(12, Catalog.PresetTweakIds("gaming", build11).Count, "Gaming has 12 applicable tweaks on Windows 11");
            Check(Catalog.FindTweak("explorer-ads").InClean && Catalog.FindTweak("autoplay").InBalanced && !Catalog.FindTweak("autoplay").InClean, "v1.2 new tweaks sit in the expected presets");
            Check(Catalog.FindTweak("gamedvr-history").InGaming, "game history tweak is part of the Gaming preset");
            Check(Catalog.FindTweak("usb-suspend").InDeep && !Catalog.FindTweak("usb-suspend").InBalanced, "usb tweak is deep-only");
            Equal(46, Catalog.Apps.Count, "catalog has 46 apps");
            Check(!Catalog.FindTweak("widgets").IsApplicable(build10), "Widgets tweak is Windows 11 only");
            Check(Catalog.FindTweak("widgets").IsApplicable(build11), "Widgets tweak applies on Windows 11");
            Check(!Catalog.FindTweak("copilot-policy").IsApplicable(build10), "Copilot tweak is Windows 11 only");
            Check(!Catalog.FindTweak("recall-policy").IsApplicable(build11), "Recall tweak requires Windows 11 24H2 or newer");
            Check(Catalog.FindTweak("recall-policy").IsApplicable(build11New), "Recall tweak applies on Windows 11 24H2+");
            Check(!Catalog.FindTweak("hags").IsApplicable(19040), "GPU scheduling tweak requires Windows 10 2004 or newer");
            Check(Catalog.FindTweak("hags").IsApplicable(build10), "GPU scheduling tweak applies on Windows 10 22H2");
            Equal("Balanced", Catalog.PresetLabel("balanced"), "Preset labels");
            Equal("Gaming", Catalog.PresetLabel("gaming"), "Gaming preset label");
            Equal("Custom", Catalog.PresetLabel("whatever"), "Unknown preset is Custom");
            Equal("Gaming", Catalog.GroupLabel("gaming"), "Gaming group label");
            Equal(3, Catalog.SectionsForGroup("gaming").Count, "Gaming group has three sections");
        }

        private static void TestCodec()
        {
            Console.WriteLine("[registry codec]");
            Equal(unchecked((int)0xFFFFFFFF), (int)RegistryValueCodec.Decode(RegistryValueKind.DWord, RegistryValueCodec.Encode(RegistryValueKind.DWord, (uint)0xFFFFFFFF), null), "DWord max round-trip");
            Equal(38, (int)RegistryValueCodec.Decode(RegistryValueKind.DWord, RegistryValueCodec.Encode(RegistryValueKind.DWord, 38), null), "DWord 38 round-trip");
            Equal(-1L, (long)RegistryValueCodec.Decode(RegistryValueKind.QWord, RegistryValueCodec.Encode(RegistryValueKind.QWord, -1L), null), "QWord -1 round-trip");
            Equal("hello", (string)RegistryValueCodec.Decode(RegistryValueKind.String, RegistryValueCodec.Encode(RegistryValueKind.String, "hello"), null), "String round-trip");
            string[] multi = (string[])RegistryValueCodec.Decode(RegistryValueKind.MultiString, "", new List<string>(new string[] { "a", "b" }));
            Check(multi.Length == 2 && multi[0] == "a" && multi[1] == "b", "MultiString decode");
            byte[] bin = (byte[])RegistryValueCodec.Decode(RegistryValueKind.Binary, RegistryValueCodec.Encode(RegistryValueKind.Binary, new byte[] { 1, 2, 250 }), null);
            Check(bin.Length == 3 && bin[2] == 250, "Binary round-trip");
        }

        private static void TestBackupRoundTrip()
        {
            Console.WriteLine("[backup xml]");
            string root = Path.Combine(Path.GetTempPath(), "LumenDebloatTests-" + Guid.NewGuid().ToString("N"));
            try
            {
                BackupManager mgr = new BackupManager(root);
                BackupSession s = new BackupSession();
                s.Label = "Deep Trim";
                s.Created = new DateTime(2026, 12, 23, 20, 1, 2, DateTimeKind.Local);
                s.Registry.Add(new RegistryBackup { Hive = RegistryHive.LocalMachine, KeyPath = @"SOFTWARE\Test", ValueName = "Dw", Existed = true, Kind = RegistryValueKind.DWord, Value = 38 });
                s.Registry.Add(new RegistryBackup { Hive = RegistryHive.CurrentUser, KeyPath = @"Software\Test\Sub", ValueName = "Missing", Existed = false, Kind = RegistryValueKind.String, Value = null });
                s.Registry.Add(new RegistryBackup { Hive = RegistryHive.CurrentUser, KeyPath = @"Software\Test\Sub", ValueName = "Text", Existed = true, Kind = RegistryValueKind.String, Value = "a & b <c> | d" });
                s.Registry.Add(new RegistryBackup { Hive = RegistryHive.CurrentUser, KeyPath = @"Software\Test\Sub", ValueName = "Q", Existed = true, Kind = RegistryValueKind.QWord, Value = -1L });
                s.Registry.Add(new RegistryBackup { Hive = RegistryHive.CurrentUser, KeyPath = @"Software\Test\Sub", ValueName = "Bin", Existed = true, Kind = RegistryValueKind.Binary, Value = new byte[] { 0, 1, 2, 255 } });
                s.Registry.Add(new RegistryBackup { Hive = RegistryHive.CurrentUser, KeyPath = @"Software\Test\Sub", ValueName = "Multi", Existed = true, Kind = RegistryValueKind.MultiString, Value = new string[] { "x", "y" } });
                s.Services.Add(new ServiceBackup { Name = "DiagTrack", PreviousStart = 2, WasRunning = true });
                s.Tasks.Add(new TaskBackup { Path = @"\Microsoft\Windows\Application Experience\ProgramDataUpdater" });
                s.Power.Add(new PowerBackup { PreviousGuid = "381b4222-f694-41f0-9685-ff5bb260df2e", AppliedGuid = Catalog.HighPerformanceGuid });
                s.Tweaks.Add(new AppliedTweakRef { Id = "sysmain", Title = "Disable SysMain" });
                s.RemovedApps.Add(new RemovedAppRecord { AppId = "Microsoft.BingNews", Title = "Microsoft News", Packages = 2 });

                mgr.Save(s);
                Check(File.Exists(s.FilePath), "backup file written");
                Check(Path.GetFileName(s.FilePath).StartsWith("backup-"), "backup filename uses backup- prefix");

                BackupSession l = mgr.Load(s.FilePath);
                Equal("Deep Trim", l.Label, "label round-trip");
                Equal(s.Created.ToString("o"), l.Created.ToString("o"), "created timestamp round-trip");
                Equal(6, l.Registry.Count, "registry entry count round-trip");
                Check(l.Registry[0].Value is int && (int)l.Registry[0].Value == 38, "DWord value round-trip");
                Check(!l.Registry[1].Existed, "missing value flag round-trip");
                Equal("a & b <c> | d", (string)l.Registry[2].Value, "escaped string round-trip");
                Check(l.Registry[3].Value is long && (long)l.Registry[3].Value == -1L, "QWord value round-trip");
                Check(((byte[])l.Registry[4].Value).Length == 4 && ((byte[])l.Registry[4].Value)[3] == 255, "Binary value round-trip");
                Check(((string[])l.Registry[5].Value).Length == 2 && ((string[])l.Registry[5].Value)[1] == "y", "MultiString value round-trip");
                Equal(1, l.Services.Count, "service count round-trip");
                Check(l.Services[0].Name == "DiagTrack" && l.Services[0].PreviousStart == 2 && l.Services[0].WasRunning, "service fields round-trip");
                Equal(1, l.Tasks.Count, "task count round-trip");
                Equal(1, l.Power.Count, "power count round-trip");
                Equal(Catalog.HighPerformanceGuid, l.Power[0].AppliedGuid, "power fields round-trip");
                Equal(1, l.Tweaks.Count, "tweak ref round-trip");
                Equal("Microsoft News", l.RemovedApps[0].Title, "removed app round-trip");
                Equal(2, l.RemovedApps[0].Packages, "removed app package count round-trip");
                Check(!l.Reverted, "fresh backup is pending");

                l.Reverted = true;
                l.RevertedAt = DateTime.Now;
                mgr.Save(l);
                BackupSession again = mgr.Load(l.FilePath);
                Check(again.Reverted && again.RevertedAt.HasValue, "reverted flag persists");

                List<BackupSession> recent = mgr.LoadRecent(10);
                Equal(1, recent.Count, "LoadRecent reads saved backups");
                Equal(6, recent[0].ToInfo().RegistryCount, "BackupInfo registry count");

                string bad = Path.Combine(root, "corrupt.xml");
                File.WriteAllText(bad, "<not-a-backup/>");
                bool threw = false;
                try { mgr.Load(bad); } catch (InvalidDataException) { threw = true; }
                Check(threw, "non-backup XML is rejected");

                Check(!mgr.Delete(null), "delete handles a null session");
                Check(mgr.Delete(l), "backup delete removes the file");
                Check(!File.Exists(l.FilePath), "deleted backup file is gone");
                Equal(0, mgr.LoadRecent(10).Count, "deleted backup no longer appears in history");
            }
            finally
            {
                try { Directory.Delete(root, true); } catch { }
            }
        }

        private static void TestProfiles()
        {
            Console.WriteLine("[profiles]");
            string xml = ProfileService.Export("gaming",
                new string[] { "game-dvr", "telemetry-policy" },
                new string[] { "Microsoft.BingNews", "Microsoft.Copilot" },
                new string[] { "user-temp", "d3d-cache" });
            ProfileData data = ProfileService.Import(xml);
            Equal("gaming", data.Preset, "profile preset round-trip");
            Equal(2, data.Tweaks.Count, "profile tweaks round-trip");
            Equal(2, data.Apps.Count, "profile apps round-trip");
            Equal(2, data.Cleanup.Count, "profile cleanup round-trip");
            Check(data.Tweaks.Contains("game-dvr") && data.Tweaks.Contains("telemetry-policy"), "profile keeps selected tweaks");
            Check(data.Apps.Contains("Microsoft.Copilot"), "profile keeps queued apps");
            Check(data.Cleanup.Contains("d3d-cache"), "profile keeps cleanup targets");

            string unknown = "<LumenProfile version=\"1\" preset=\"weird\"><Tweaks><Id id=\"not-a-tweak\"/><Id id=\"ceip\"/></Tweaks><Apps><Id id=\"No.Such.App\"/></Apps><Cleanup><Id id=\"no-such-target\"/><Id id=\"recycle-bin\"/></Cleanup></LumenProfile>";
            ProfileData cleaned = ProfileService.Import(unknown);
            Equal("custom", cleaned.Preset, "unknown preset falls back to Custom");
            Equal(1, cleaned.Tweaks.Count, "unknown tweak ids are dropped");
            Equal(0, cleaned.Apps.Count, "unknown app ids are dropped");
            Equal("recycle-bin", cleaned.Cleanup[0], "known cleanup ids survive");

            bool threw = false;
            try { ProfileService.Import("<not-a-profile/>"); } catch (InvalidDataException) { threw = true; }
            Check(threw, "non-profile XML is rejected");
            threw = false;
            try { ProfileService.Import("<LumenProfile><unclosed>"); } catch (InvalidDataException) { threw = true; }
            Check(threw, "malformed profile XML is rejected");
            threw = false;
            try { ProfileService.Import(""); } catch (InvalidDataException) { threw = true; }
            Check(threw, "empty profile is rejected");
        }

        private static void TestRealRegistryApplyAndRevert()
        {
            Console.WriteLine("[real registry apply/revert]");
            const string sub = @"Software\LumenDebloatSelfTest";
            string root = Path.Combine(Path.GetTempPath(), "LumenDebloatTests-" + Guid.NewGuid().ToString("N"));
            try
            {
                using (RegistryKey k = Registry.CurrentUser.OpenSubKey(sub, true)) { if (k != null) k.DeleteSubKeyTree("Engine", false); }
                BackupManager mgr = new BackupManager(root);
                // clear may not remove empty parents; creating fresh key is fine

                TweakDef synthetic = new TweakDef();
                synthetic.Id = "self-test";
                synthetic.Title = "Self test";
                synthetic.Changes.Add(ChangeDef.RegDword(RegistryHive.CurrentUser, sub + @"\Engine", "DwordValue", 38));
                synthetic.Changes.Add(ChangeDef.RegString(RegistryHive.CurrentUser, sub + @"\Engine", "StringValue", "hello"));

                BackupSession session = new BackupSession();
                session.Label = "Self test";
                TweakApplyResult ar = TweakEngine.ApplyTweak(synthetic, session);
                Equal("ok", ar.Status, "synthetic tweak applies");
                Equal(2, ar.Changed, "two registry changes recorded");
                Equal(2, session.RestorableCount, "backup session has two entries");
                using (RegistryKey k = Registry.CurrentUser.OpenSubKey(sub + @"\Engine", false))
                {
                    Check(k != null, "registry key created");
                    Check(k != null && (int)k.GetValue("DwordValue", -1) == 38, "DWord written");
                    Check(k != null && (string)k.GetValue("StringValue", "") == "hello", "String written");
                }

                mgr.Save(session);
                BackupSession loaded = mgr.Load(session.FilePath);
                RestoreResult rr = TweakEngine.RevertBackup(loaded, mgr);
                Check(rr.FullyReverted, "revert completes without errors");
                Equal(2, rr.RestoredCount, "two registry entries restored");
                using (RegistryKey k = Registry.CurrentUser.OpenSubKey(sub + @"\Engine", false))
                {
                    Check(k == null || k.GetValue("DwordValue") == null, "new DWord removed on revert");
                    Check(k == null || k.GetValue("StringValue") == null, "new String removed on revert");
                }
                Check(loaded.Reverted, "session marked reverted after successful undo");
                Check(mgr.Load(session.FilePath).Reverted, "reverted state persisted");

                // Existing values must be restored, not deleted.
                using (RegistryKey k = Registry.CurrentUser.CreateSubKey(sub + @"\Engine"))
                {
                    k.SetValue("DwordValue", 7, RegistryValueKind.DWord);
                    k.SetValue("StringValue", "old", RegistryValueKind.String);
                }
                BackupSession session2 = new BackupSession();
                session2.Label = "Self test 2";
                TweakApplyResult ar2 = TweakEngine.ApplyTweak(synthetic, session2);
                Equal("ok", ar2.Status, "second apply works over existing values");
                using (RegistryKey k = Registry.CurrentUser.OpenSubKey(sub + @"\Engine", false))
                {
                    Check((int)k.GetValue("DwordValue") == 38, "existing DWord overwritten");
                }
                mgr.Save(session2);
                RestoreResult rr2 = TweakEngine.RevertBackup(session2, mgr);
                Check(rr2.FullyReverted, "second revert completes");
                using (RegistryKey k = Registry.CurrentUser.OpenSubKey(sub + @"\Engine", false))
                {
                    Check(k != null && (int)k.GetValue("DwordValue") == 7, "existing DWord restored");
                    Check(k != null && (string)k.GetValue("StringValue") == "old", "existing String restored");
                }
            }
            finally
            {
                try { Registry.CurrentUser.DeleteSubKeyTree(sub, false); } catch { }
                try { Directory.Delete(root, true); } catch { }
            }
        }

        private static void TestDirectoryCleaner()
        {
            Console.WriteLine("[cleanup engine]");
            string root = Path.Combine(Path.GetTempPath(), "LumenCleanTest-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(Path.Combine(root, "a", "b"));
            File.WriteAllBytes(Path.Combine(root, "one.bin"), new byte[1000]);
            File.WriteAllBytes(Path.Combine(root, "a", "two.bin"), new byte[2000]);
            File.WriteAllBytes(Path.Combine(root, "a", "b", "three.bin"), new byte[3000]);
            long bytes; int files;
            DirectoryCleaner.Measure(root, out bytes, out files);
            Equal(6000L, bytes, "measure sums nested file sizes");
            Equal(3, files, "measure counts files");

            string locked = Path.Combine(root, "a", "locked.bin");
            File.WriteAllBytes(locked, new byte[500]);
            using (FileStream hold = new FileStream(locked, FileMode.Open, FileAccess.ReadWrite, FileShare.None))
            {
                long freed; int deleted;
                DirectoryCleaner.Clean(root, out freed, out deleted);
                Equal(6000L, freed, "clean frees unlocked bytes only");
                Equal(3, deleted, "clean deletes unlocked files only");
                Check(File.Exists(locked), "locked file is skipped");
                Check(!File.Exists(Path.Combine(root, "a", "b", "three.bin")), "nested file deleted");
                Check(Directory.Exists(root), "root directory is preserved");
            }
            long freed2; int deleted2;
            DirectoryCleaner.Clean(root, out freed2, out deleted2);
            Equal(500L, freed2, "clean picks up previously locked file after release");
            Equal(1, deleted2, "deleted count after release");
            Check(Directory.Exists(root), "root directory still preserved");
            Check(!Directory.Exists(Path.Combine(root, "a")), "empty nested directories removed");
            try { Directory.Delete(root, true); } catch { }
        }

        private static void TestCleanupScan()
        {
            Console.WriteLine("[cleanup scan]");
            List<CleanupItemResult> scan = CleanupService.Scan(new string[] { "user-temp", "thumb-cache", "crash-dumps", "recycle-bin", "d3d-cache", "gpu-caches", "inet-cache", "wer-reports", "do-cache", "update-cache" });
            Equal(10, scan.Count, "scan returns a result per target");
            Check(scan.All(delegate(CleanupItemResult r) { return r.Ok; }), "read-only scan succeeds for all targets");
            Check(scan.All(delegate(CleanupItemResult r) { return r.Bytes >= 0; }), "scan sizes are non-negative");
            Equal(11, CleanupService.Targets.Length, "eleven cleanup targets defined");
            Equal(8, CleanupService.Targets.Count(delegate(CleanupTarget t) { return t.DefaultSelected; }), "eight cleanup targets are selected by default");
            Equal(false, CleanupService.FindTarget("recycle-bin").DefaultSelected, "Recycle Bin is not selected by default");
            Equal(false, CleanupService.FindTarget("update-cache").DefaultSelected, "Windows Update cache is not selected by default");
            Equal(false, CleanupService.FindTarget("gpu-caches").DefaultSelected, "GPU driver shader caches are not selected by default");
            Equal(true, CleanupService.FindTarget("inet-cache").DefaultSelected, "Internet cache is selected by default");
        }

        private static void TestAppScript()
        {
            Console.WriteLine("[app removal script]");
            bool threw = false;
            try { AppRemovalService.BuildRemovalScript(new string[] { "Bad;Remove-Item C:\\" }); }
            catch (ArgumentException) { threw = true; }
            Check(threw, "invalid package id is rejected");
            string script = AppRemovalService.BuildRemovalScript(new string[] { "Microsoft.BingNews", "Clipchamp.Clipchamp", "Microsoft.BingNews" });
            Check(script.Contains("$ids = @('Microsoft.BingNews','Clipchamp.Clipchamp')"), "package list is deduplicated and embedded safely");
            Check(script.Contains("Remove-AppxProvisionedPackage"), "script removes provisioned packages");
            Check(script.Contains("LUMENAPP|"), "script emits machine-readable markers");
            Equal(2, AppRemovalService.ValidatePackages(new string[] { "A.B", "a.b", "C-D_1" }).Count, "package validation dedupes case-insensitively");
        }

        private static void TestBytes()
        {
            Console.WriteLine("[formatting]");
            Equal("0 B", ByteFormat.Format(0), "zero bytes");
            Equal("512 B", ByteFormat.Format(512), "bytes");
            Equal("1 KB", ByteFormat.Format(1024), "kilobytes");
            Equal("1.5 MB", ByteFormat.Format(1536 * 1024), "megabytes with decimal");
            Equal("1.21 GB", ByteFormat.Format((long)(1.21 * 1024 * 1024 * 1024)), "gigabytes with two decimals");
            Equal("—", ByteFormat.Format(-1), "unknown size");
        }

        private static void TestServicesReadOnly()
        {
            Console.WriteLine("[services read-only]");
            uint schedule = ServiceTools.ReadStartType("Schedule");
            Check(schedule == 2 || schedule == 3 || schedule == 4, "Task Scheduler start type is readable (" + schedule + ")");
            uint diag = ServiceTools.ReadStartType("DiagTrack");
            Console.WriteLine("    DiagTrack start type on this PC: " + diag + (diag == 0 ? " (not installed)" : ""));
            uint missing = ServiceTools.ReadStartType("LumenNoSuchService");
            Equal(0u, missing, "missing service reports start type 0");
        }

        private static void TestAppDetection()
        {
            Console.WriteLine("[app detection integration]");
            string error;
            HashSet<string> installed = AppRemovalService.DetectInstalledPackages(out error);
            Check(error == null, "app detection returns without error" + (error != null ? ": " + error : ""));
            Check(installed.Count > 0, "installed package names detected (" + installed.Count + ")");
            bool foundAnyCatalogApp = Catalog.Apps.Any(delegate(AppDef a) { return a.Packages.Any(delegate(string p) { return installed.Contains(p); }); });
            Console.WriteLine("    catalog apps detected on this PC: " + (foundAnyCatalogApp ? "yes" : "no"));
        }

        private static void TestInspectors()
        {
            Console.WriteLine("[system inspectors]");
            List<StartupEntry> startup = StartupInspector.Read();
            Check(startup != null, "startup inspector returns a list (" + startup.Count + " entries)");
            List<AdapterInfo> adapters = NetworkInspector.Snapshot();
            Check(adapters != null, "network inspector returns a list (" + adapters.Count + " adapters)");
            foreach (AdapterInfo a in adapters)
            {
                Check(!string.IsNullOrEmpty(a.Address), "adapter reports an IPv4 address (" + a.Name + ": " + a.Address + ")");
            }
            bool pending = SystemState.PendingReboot();
            Console.WriteLine("    restart pending on this PC: " + (pending ? "yes" : "no"));
            string gpu = SystemState.ReadGpuName();
            Check(!string.IsNullOrEmpty(gpu), "GPU name is readable (" + gpu + ")");
        }

        private static void TestMemoryOptimizer()
        {
            Console.WriteLine("[memory optimizer]");
            ulong total, avail;
            MemoryOptimizer.ReadMemory(out total, out avail);
            Check(total > 0UL, "total physical memory is readable (" + ByteFormat.Format((long)total) + ")");
            Check(avail <= total, "available memory does not exceed total");
            Check(avail > 0UL, "available memory is reported (" + ByteFormat.Format((long)avail) + ")");

            MemoryOptimizeResult freed = new MemoryOptimizeResult();
            freed.FreedBytes = 512L * 1024L * 1024L;
            freed.TrimmedProcesses = 86;
            freed.StandbyPurged = true;
            Equal("Freed 512 MB  ·  86 processes trimmed", MemoryOptimizer.FormatSummary(freed), "summary reports freed memory and processes");
            Check(MemoryOptimizer.DetailText(freed).Contains("Cached standby memory was cleared"), "detail mentions standby cache when purged");

            MemoryOptimizeResult lean = new MemoryOptimizeResult();
            lean.FreedBytes = 0;
            lean.TrimmedProcesses = 1;
            Equal("Already lean  ·  1 process trimmed", MemoryOptimizer.FormatSummary(lean), "lean result uses singular");
            Check(MemoryOptimizer.DetailText(lean).Contains("run as administrator"), "detail explains skipped standby cache");

            MemoryOptimizeResult failed = new MemoryOptimizeResult();
            failed.Error = "boom";
            Equal("Could not free memory", MemoryOptimizer.FormatSummary(failed), "error summary is safe");
        }

        private static void TestSystemReport()
        {
            Console.WriteLine("[system report]");
            OsInfo os = new OsInfo();
            os.Caption = "Windows 10 Pro";
            os.Version = "22H2  ·  Build 19045.6456";
            os.Build = 19045;
            os.Architecture = "64-bit";
            List<BackupSession> backups = new List<BackupSession>();
            BackupSession session = new BackupSession();
            session.Label = "Balanced";
            session.Created = new DateTime(2026, 12, 23, 20, 15, 0);
            backups.Add(session);
            HashSet<string> packages = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            packages.Add(Catalog.Apps[0].Packages[0]);
            string[] tweaks = new string[] { "telemetry-policy", "game-dvr" };
            string[] apps = new string[] { Catalog.Apps[0].Id };
            string report = SystemReport.Build(os, "balanced", tweaks, apps, backups, packages, true);
            Check(report.Contains("Lumen Debloat  ·  System report"), "report has a title");
            Check(report.Contains("Windows 10 Pro  (22H2  ·  Build 19045.6456)"), "report includes the OS");
            Check(report.Contains("Preset                : Balanced"), "report includes the preset");
            Check(report.Contains("Tweaks selected       : 2 of "), "report counts selected tweaks");
            Check(report.Contains("Minimize diagnostic data  [telemetry-policy]"), "report lists selected privacy tweaks");
            Check(report.Contains("Disable background game recording  [game-dvr]"), "report lists selected performance tweaks");
            Check(report.Contains("Apps queued for removal : 1"), "report counts queued apps");
            Check(report.Contains(Catalog.Apps[0].Title + "  [" + Catalog.Apps[0].Id + "]"), "report lists queued apps");
            Check(report.Contains("Catalog apps detected : 1 of " + Catalog.Apps.Count), "report lists detected catalog apps");
            Check(report.Contains("Saved backups : 1"), "report lists backups");
            Check(report.Contains("2026-12-23 20:15  ·  Balanced"), "report shows backup time and label");
            Check(report.Contains("Nothing was uploaded"), "report states it stays local");

            string unscanned = SystemReport.Build(os, "custom", new string[0], new string[0], null, null, false);
            Check(unscanned.Contains("not scanned yet"), "unscanned report notes apps were not scanned");
            Check(unscanned.Contains("No backups saved yet"), "report handles missing backups");
            Check(unscanned.Contains("Preset                : Custom"), "unknown preset labelled Custom");

            string dir = Path.Combine(Path.GetTempPath(), "lumen-report-test-" + Guid.NewGuid().ToString("N"));
            try
            {
                string path = SystemReport.Save(dir, report);
                Check(File.Exists(path), "report file is written");
                Check(path.StartsWith(dir, StringComparison.OrdinalIgnoreCase), "report is saved inside the given folder");
                Check(Path.GetFileName(path).StartsWith("lumen-report-"), "report file name is timestamped");
                Equal(report, File.ReadAllText(path), "saved report matches the built text");
                string second = SystemReport.Save(dir, "x");
                Check(!string.Equals(path, second, StringComparison.OrdinalIgnoreCase), "saving twice never overwrites");
            }
            finally
            {
                try { Directory.Delete(dir, true); } catch { }
            }
        }

        private static void TestUpdateChecker()
        {
            Console.WriteLine("[update checker]");
            Check(UpdateChecker.RepoUrl == "https://github.com/Time2207/LumenDebloat", "update checker points at the Time2207 repository");
            Check(UpdateChecker.LatestApiUrl == "https://api.github.com/repos/Time2207/LumenDebloat/releases/latest", "update checker uses the GitHub releases API");

            Equal("1.2.0", UpdateChecker.NormalizeVersion("v1.2.0"), "normalize strips a leading v");
            Equal("2.0", UpdateChecker.NormalizeVersion("  V2.0-beta.1 "), "normalize trims suffix and spaces");
            Equal("1.1.0", UpdateChecker.NormalizeVersion("1.1.0"), "normalize keeps plain versions");
            Equal("", UpdateChecker.NormalizeVersion(null), "normalize handles null");

            Check(UpdateChecker.CompareVersions("1.2.0", "1.1.0") > 0, "newer minor version compares greater");
            Check(UpdateChecker.CompareVersions("v1.1.0", "1.1.0") == 0, "leading v does not affect comparison");
            Check(UpdateChecker.CompareVersions("1.10.0", "1.9.9") > 0, "numeric comparison, not string comparison");
            Check(UpdateChecker.CompareVersions("1.1", "1.1.0") == 0, "missing parts default to zero");
            Check(UpdateChecker.CompareVersions("1.0.9", "1.1.0") < 0, "older patch version compares lower");
            Check(UpdateChecker.CompareVersions("", "1.0.0") < 0, "empty version is older than any release");

            string json = "{\"url\":\"https://api.github.com/repos/Time2207/LumenDebloat/releases/1\"," +
                "\"tag_name\":\"v1.2.0\",\"name\":\"Lumen 1.2\",\"draft\":false," +
                "\"body\":\"Line one\\nLine \\\"two\\\" \\u2014 done\",\"published_at\":\"2026-12-24T10:00:00Z\"," +
                "\"html_url\":\"https://github.com/Time2207/LumenDebloat/releases/tag/v1.2.0\"}";
            UpdateInfo info = UpdateChecker.Parse(json, "1.1.0");
            Check(info.Available, "newer release is reported as available");
            Equal("1.2.0", info.LatestVersion, "release tag is normalized");
            Equal("1.1.0", info.CurrentVersion, "current version is kept");
            Equal("https://github.com/Time2207/LumenDebloat/releases/tag/v1.2.0", info.ReleaseUrl, "release page URL is read");
            Equal("Line one\nLine \"two\" — done", info.Notes, "release notes decode escapes");
            Equal("2026-12-24T10:00:00Z", info.PublishedAt, "published date is read");

            UpdateInfo same = UpdateChecker.Parse("{\"tag_name\":\"v1.1.0\",\"html_url\":\"x\"}", "1.1.0");
            Check(!same.Available, "same version is not an update");

            UpdateInfo older = UpdateChecker.Parse("{\"tag_name\":\"v1.0.0\",\"html_url\":\"x\"}", "1.1.0");
            Check(!older.Available, "older release is not an update");

            UpdateInfo minimal = UpdateChecker.Parse("{\"tag_name\":\"v1.3.0\"}", "1.1.0");
            Equal("https://github.com/Time2207/LumenDebloat/releases/tag/v1.3.0", minimal.ReleaseUrl, "missing html_url falls back to the tag URL");
            Check(minimal.Notes == "", "missing notes default to empty");

            bool threwNull = false;
            try { UpdateChecker.Parse(null, "1.1.0"); } catch (InvalidDataException) { threwNull = true; }
            Check(threwNull, "empty response is rejected");

            bool threwNoTag = false;
            try { UpdateChecker.Parse("{\"message\":\"Not Found\"}", "1.1.0"); } catch (InvalidDataException) { threwNoTag = true; }
            Check(threwNoTag, "response without a tag is rejected");
        }

        private static void TestRestorePoints()
        {
            Console.WriteLine("[restore points]");
            string error = null;
            string output = "LUMENRPL|12|2026-12-20 09:15:00|Lumen Debloat\r\nLUMENRPL|15|2026-12-24 18:02:11|Before update\r\nLUMENRPL|END\r\n";
            List<RestorePointInfo> pts = SystemRestore.ParsePoints(output, out error);
            Check(error == null, "valid restore point output parses without error");
            Equal(2, pts.Count, "two restore points parsed");
            Equal(15, pts[0].SequenceNumber, "newest restore point comes first");
            Equal("Before update", pts[0].Description, "description parsed");
            Check(pts[0].HasTime && pts[0].Created.Year == 2026 && pts[0].Created.Month == 12 && pts[0].Created.Day == 24 && pts[0].Created.Hour == 18, "creation time parsed");
            Equal("Lumen Debloat", pts[1].Description, "older restore point description parsed");

            string err = null;
            List<RestorePointInfo> empty = SystemRestore.ParsePoints("LUMENRPL|END\r\n", out err);
            Check(err == null && empty.Count == 0, "empty restore point list is valid");

            string err2 = null;
            List<RestorePointInfo> failed = SystemRestore.ParsePoints("LUMENRPL|ERR|Access denied\r\n", out err2);
            Check(failed.Count == 0 && err2 == "Access denied", "error marker is surfaced");

            string err3 = null;
            SystemRestore.ParsePoints("nothing useful", out err3);
            Check(!string.IsNullOrEmpty(err3), "unexpected output becomes an error");

            string err4 = null;
            List<RestorePointInfo> noTime = SystemRestore.ParsePoints("LUMENRPL|3||Something old\r\nLUMENRPL|END\r\n", out err4);
            Check(noTime.Count == 1 && !noTime[0].HasTime, "missing timestamp is tolerated");
            Equal("Something old", noTime[0].Description, "description kept when timestamp missing");
        }

        private static void TestHealthInspector()
        {
            Console.WriteLine("[health inspector]");
            Equal(100, HealthInspector.ScoreFor(0, 0), "perfect score with no findings");
            Equal(93, HealthInspector.ScoreFor(1, 0), "each notice costs 7 points");
            Equal(86, HealthInspector.ScoreFor(0, 1), "each warning costs 14 points");
            Equal(0, HealthInspector.ScoreFor(20, 20), "score never goes negative");
            Equal("Looking good", HealthInspector.GradeFor(95), "high score grade");
            Equal("A few things to tighten", HealthInspector.GradeFor(75), "mid score grade");
            Equal("Needs attention", HealthInspector.GradeFor(40), "low score grade");

            HealthReport report = HealthInspector.Inspect(OsInfo.Detect(), 0, false);
            Check(report.Findings.Count >= 6, "health check returns core findings (" + report.Findings.Count + ")");
            Check(report.Score >= 0 && report.Score <= 100, "health score is within range (" + report.Score + ")");
            Check(report.GoodCount + report.NoticeCount + report.WarningCount == report.Findings.Count, "finding counters add up");
            bool rebootFound = false, backupFound = false, startupFound = false, allFields = true;
            foreach (HealthFinding f in report.Findings)
            {
                if (string.IsNullOrEmpty(f.Id) || string.IsNullOrEmpty(f.Title) || string.IsNullOrEmpty(f.Detail)) allFields = false;
                if (f.Severity < 0 || f.Severity > 2) allFields = false;
                if (f.Id == "reboot") rebootFound = true;
                if (f.Id == "backup")
                {
                    backupFound = true;
                    if (f.Title != "No backup saved yet" || f.Severity != HealthInspector.SeverityGood) allFields = false;
                }
                if (f.Id == "startup") startupFound = true;
            }
            Check(allFields, "findings have complete copy and valid severity");
            Check(rebootFound && startupFound, "restart and startup checks ran");
            Check(backupFound, "backup check ran");

            HealthReport pending = HealthInspector.Inspect(OsInfo.Detect(), 3, true);
            bool undoReady = false;
            foreach (HealthFinding f in pending.Findings) if (f.Id == "backup" && f.Title == "Undo is ready") undoReady = true;
            Check(undoReady, "pending backup is reported as undo ready");
        }
    }
}
