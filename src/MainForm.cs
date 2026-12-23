using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Threading.Tasks;
using System.Windows.Forms;
using System.Xml.Linq;

namespace Lumen
{
    public sealed class MainForm : Form
    {
        private readonly OsInfo _os;
        private readonly bool _isAdmin;
        private readonly BackupManager _backupManager;

        private string _preset = "balanced";
        private readonly HashSet<string> _selectedTweaks = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        private readonly HashSet<string> _selectedApps = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        private readonly HashSet<string> _cleanupSelection = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        private readonly HashSet<string> _installedApps = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        private bool _appsScanned;
        private bool _appsScanning;
        private string _appsScanError;

        private bool _cleanupScanned;
        private bool _cleanupScanning;
        private bool _cleanupBusy;
        private Dictionary<string, CleanupItemResult> _cleanupResults = new Dictionary<string, CleanupItemResult>(StringComparer.OrdinalIgnoreCase);
        private string _cleanupBanner = "";

        private readonly List<BackupSession> _backups = new List<BackupSession>();

        private TitleBarControl _titleBar;
        private SidebarControl _sidebar;
        private Panel _root;
        private Panel _host;
        private ToastControl _toast;
        private readonly Dictionary<string, PageView> _pages = new Dictionary<string, PageView>();
        private string _currentPage = "overview";

        public MainForm(string startPage)
        {
            _os = OsInfo.Detect();
            _isAdmin = Elevation.IsAdministrator();
            try { AppPaths.Ensure(); } catch { }
            try { Directory.CreateDirectory(AppPaths.BackupsDir); } catch { }
            _backupManager = new BackupManager(AppPaths.BackupsDir);

            LoadSettings();
            ReloadBackups();
            InitializeWindow();
            BuildUi();
            string initial = IsPageKey(startPage) ? startPage : "overview";
            Navigate(initial);
        }

        // ---------- state exposed to pages ----------

        public OsInfo Os { get { return _os; } }
        public bool IsAdmin { get { return _isAdmin; } }
        public string Preset { get { return _preset; } }
        public List<BackupSession> Backups { get { return _backups; } }
        public int SelectionCount { get { return _selectedTweaks.Count + _selectedApps.Count; } }
        public int SelectedTweaksCount { get { return _selectedTweaks.Count; } }
        public int SelectedAppsCount { get { return _selectedApps.Count; } }
        public bool AppsScanned { get { return _appsScanned; } }
        public bool IsAppsScanning { get { return _appsScanning; } }
        public string AppsScanError { get { return _appsScanError; } }
        public bool CleanupScanned { get { return _cleanupScanned; } }
        public bool IsCleanupScanning { get { return _cleanupScanning; } }
        public bool IsCleanupBusy { get { return _cleanupBusy; } }
        public bool IsCleanupWorking { get { return _cleanupScanning || _cleanupBusy; } }
        public Dictionary<string, CleanupItemResult> CleanupResults { get { return _cleanupResults; } }
        public string CleanupBanner { get { return _cleanupBanner; } }

        public int ApplicableTweaksCount
        {
            get
            {
                int c = 0;
                foreach (TweakDef t in Catalog.Tweaks) if (t.IsApplicable(_os.Build)) c++;
                return c;
            }
        }

        public int TweaksSelectedInGroup(string group)
        {
            int c = 0;
            foreach (TweakDef t in Catalog.Tweaks)
            {
                if (t.Group == group && t.IsApplicable(_os.Build) && _selectedTweaks.Contains(t.Id)) c++;
            }
            return c;
        }

        public int TweaksApplicableInGroup(string group)
        {
            int c = 0;
            foreach (TweakDef t in Catalog.Tweaks)
            {
                if (t.Group == group && t.IsApplicable(_os.Build)) c++;
            }
            return c;
        }

        public int InstalledCatalogCount
        {
            get
            {
                int c = 0;
                foreach (AppDef a in Catalog.Apps) if (IsAppDetected(a)) c++;
                return c;
            }
        }

        public bool IsTweakSelected(string id)
        {
            return _selectedTweaks.Contains(id);
        }

        public bool ToggleTweak(string id)
        {
            TweakDef t = Catalog.FindTweak(id);
            if (t == null || !t.IsApplicable(_os.Build)) return false;
            bool now;
            if (_selectedTweaks.Contains(t.Id)) { _selectedTweaks.Remove(t.Id); now = false; }
            else { _selectedTweaks.Add(t.Id); now = true; }
            DetectPreset();
            SaveSettings();
            RefreshAll();
            return now;
        }

        public void ApplyPreset(string key)
        {
            if (key != "clean" && key != "balanced" && key != "deep") return;
            _preset = key;
            _selectedTweaks.Clear();
            foreach (string id in Catalog.PresetTweakIds(key, _os.Build)) _selectedTweaks.Add(id);
            SaveSettings();
            RefreshAll();
            ShowToast(Catalog.PresetLabel(key) + " preset applied  ·  " + _selectedTweaks.Count + " tweaks", "check", Ui.Accent);
        }

        private void DetectPreset()
        {
            string[] keys = new string[] { "clean", "balanced", "deep" };
            foreach (string key in keys)
            {
                HashSet<string> ids = new HashSet<string>(Catalog.PresetTweakIds(key, _os.Build), StringComparer.OrdinalIgnoreCase);
                if (ids.SetEquals(_selectedTweaks)) { _preset = key; return; }
            }
            _preset = "custom";
        }

        private bool IsAppDetected(AppDef app)
        {
            if (app == null) return false;
            foreach (string pkg in app.Packages)
            {
                if (_installedApps.Contains(pkg)) return true;
            }
            return false;
        }

        public AppPresence GetAppPresence(string id)
        {
            if (_appsScanning) return AppPresence.Scanning;
            if (!_appsScanned || _appsScanError != null) return AppPresence.Unknown;
            AppDef app = Catalog.FindApp(id);
            if (app == null) return AppPresence.Unknown;
            return IsAppDetected(app) ? AppPresence.Installed : AppPresence.Missing;
        }

        public bool IsAppSelected(string id)
        {
            return _selectedApps.Contains(id);
        }

        public bool ToggleApp(string id)
        {
            AppDef app = Catalog.FindApp(id);
            if (app == null) return false;
            bool now;
            if (_selectedApps.Contains(app.Id)) { _selectedApps.Remove(app.Id); now = false; }
            else { _selectedApps.Add(app.Id); now = true; }
            SaveSettings();
            RefreshAll();
            return now;
        }

        public void ClearApps()
        {
            if (_selectedApps.Count == 0) return;
            _selectedApps.Clear();
            SaveSettings();
            RefreshAll();
            ShowToast("App queue cleared", "trash", Ui.Violet);
        }

        public void SelectDetectedApps()
        {
            if (_appsScanning || !_appsScanned || _appsScanError != null) return;
            int added = 0;
            foreach (AppDef a in Catalog.Apps)
            {
                if (IsAppDetected(a) && _selectedApps.Add(a.Id)) added++;
            }
            if (added == 0) return;
            SaveSettings();
            RefreshAll();
            ShowToast(PageDraw.Plural(added, "detected app", "detected apps") + " queued for removal", "check", Ui.Violet);
        }

        public bool IsCleanupSelected(string id)
        {
            return _cleanupSelection.Contains(id);
        }

        public int CleanupSelectionCount
        {
            get
            {
                int c = 0;
                foreach (CleanupTarget t in CleanupService.Targets) if (_cleanupSelection.Contains(t.Id)) c++;
                return c;
            }
        }

        public long CleanupSelectedBytes
        {
            get
            {
                long total = 0;
                foreach (CleanupTarget t in CleanupService.Targets)
                {
                    if (!_cleanupSelection.Contains(t.Id)) continue;
                    CleanupItemResult r;
                    if (_cleanupResults.TryGetValue(t.Id, out r) && r.Ok) total += Math.Max(0, r.Bytes);
                }
                return total;
            }
        }

        public bool ToggleCleanup(string id)
        {
            if (IsCleanupWorking) return IsCleanupSelected(id);
            CleanupTarget t = CleanupService.FindTarget(id);
            if (t == null) return false;
            bool now;
            if (_cleanupSelection.Contains(t.Id)) { _cleanupSelection.Remove(t.Id); now = false; }
            else { _cleanupSelection.Add(t.Id); now = true; }
            _cleanupBanner = "";
            SaveSettings();
            RefreshAll();
            return now;
        }

        public void SetTweaksInGroup(string group, bool on)
        {
            bool changed = false;
            foreach (TweakDef t in Catalog.Tweaks)
            {
                if (t.Group != group || !t.IsApplicable(_os.Build)) continue;
                if (on)
                {
                    if (_selectedTweaks.Add(t.Id)) changed = true;
                }
                else
                {
                    if (_selectedTweaks.Remove(t.Id)) changed = true;
                }
            }
            if (!changed) return;
            DetectPreset();
            SaveSettings();
            RefreshAll();
        }

        public void ShowToast(string text, string icon, Color tone)
        {
            if (_toast == null || IsDisposed || string.IsNullOrEmpty(text)) return;
            _toast.ShowToast(text, icon, tone);
        }

        // ---------- settings ----------

        private void LoadSettings()
        {
            _cleanupSelection.Clear();
            foreach (CleanupTarget t in CleanupService.Targets) if (t.DefaultSelected) _cleanupSelection.Add(t.Id);
            _preset = "balanced";
            _selectedTweaks.Clear();
            _selectedApps.Clear();

            bool loaded = false;
            try
            {
                if (File.Exists(AppPaths.SettingsFile))
                {
                    XDocument doc = XDocument.Load(AppPaths.SettingsFile);
                    XElement root = doc.Root;
                    if (root != null && root.Name.LocalName == "Settings")
                    {
                        loaded = true;
                        string pr = (string)root.Attribute("preset");
                        if (!string.IsNullOrEmpty(pr)) _preset = pr.Trim().ToLowerInvariant();
                        XElement tw = root.Element("Tweaks");
                        if (tw != null)
                        {
                            foreach (XElement e in tw.Elements("Id"))
                            {
                                string id = (string)e.Attribute("id");
                                if (string.IsNullOrEmpty(id)) continue;
                                TweakDef t = Catalog.FindTweak(id);
                                if (t != null && t.IsApplicable(_os.Build)) _selectedTweaks.Add(t.Id);
                            }
                        }
                        XElement ap = root.Element("Apps");
                        if (ap != null)
                        {
                            foreach (XElement e in ap.Elements("Id"))
                            {
                                string id = (string)e.Attribute("id");
                                if (string.IsNullOrEmpty(id)) continue;
                                AppDef a = Catalog.FindApp(id);
                                if (a != null) _selectedApps.Add(a.Id);
                            }
                        }
                        XElement cl = root.Element("Cleanup");
                        if (cl != null)
                        {
                            _cleanupSelection.Clear();
                            foreach (XElement e in cl.Elements("Id"))
                            {
                                string id = (string)e.Attribute("id");
                                if (id != null && CleanupService.FindTarget(id) != null) _cleanupSelection.Add(id);
                            }
                        }
                    }
                }
            }
            catch
            {
                loaded = false;
                _preset = "balanced";
                _selectedTweaks.Clear();
                _selectedApps.Clear();
                _cleanupSelection.Clear();
                foreach (CleanupTarget t in CleanupService.Targets) if (t.DefaultSelected) _cleanupSelection.Add(t.Id);
            }

            if (!loaded)
            {
                _preset = "balanced";
                foreach (string id in Catalog.PresetTweakIds("balanced", _os.Build)) _selectedTweaks.Add(id);
            }
            else if (_preset == "clean" || _preset == "balanced" || _preset == "deep")
            {
                _selectedTweaks.Clear();
                foreach (string id in Catalog.PresetTweakIds(_preset, _os.Build)) _selectedTweaks.Add(id);
            }
            else
            {
                _preset = "custom";
                // keep only tweaks that exist and apply to this build
                List<string> invalid = new List<string>();
                foreach (string id in _selectedTweaks)
                {
                    TweakDef t = Catalog.FindTweak(id);
                    if (t == null || !t.IsApplicable(_os.Build)) invalid.Add(id);
                }
                foreach (string id in invalid) _selectedTweaks.Remove(id);
            }
        }

        private void SaveSettings()
        {
            try
            {
                AppPaths.Ensure();
                XElement root = new XElement("Settings",
                    new XAttribute("preset", _preset),
                    new XAttribute("version", AppPaths.Version));
                XElement tw = new XElement("Tweaks");
                foreach (TweakDef t in Catalog.Tweaks) if (_selectedTweaks.Contains(t.Id)) tw.Add(new XElement("Id", new XAttribute("id", t.Id)));
                XElement ap = new XElement("Apps");
                foreach (AppDef a in Catalog.Apps) if (_selectedApps.Contains(a.Id)) ap.Add(new XElement("Id", new XAttribute("id", a.Id)));
                XElement cl = new XElement("Cleanup");
                foreach (CleanupTarget t in CleanupService.Targets) if (_cleanupSelection.Contains(t.Id)) cl.Add(new XElement("Id", new XAttribute("id", t.Id)));
                root.Add(tw);
                root.Add(ap);
                root.Add(cl);
                XDocument doc = new XDocument(new XDeclaration("1.0", "utf-8", null), root);
                doc.Save(AppPaths.SettingsFile);
            }
            catch { }
        }

        private void ReloadBackups()
        {
            _backups.Clear();
            try
            {
                List<BackupSession> list = _backupManager.LoadRecent(50);
                if (list != null) _backups.AddRange(list);
            }
            catch { }
        }

        private bool HasPendingBackup()
        {
            foreach (BackupSession s in _backups)
            {
                if (!s.Reverted && s.RestorableCount > 0) return true;
            }
            return false;
        }

        // ---------- window and shell ----------

        private void InitializeWindow()
        {
            AutoScaleMode = AutoScaleMode.None;
            FormBorderStyle = FormBorderStyle.None;
            Text = "Lumen Debloat";
            BackColor = Ui.Bg;
            DoubleBuffered = true;
            KeyPreview = true;
            StartPosition = FormStartPosition.CenterScreen;
            MinimumSize = new Size(Ui.I(1010), Ui.I(660));
            Size = new Size(Ui.I(1280), Ui.I(836));
            Padding = new Padding(Ui.I(6));
            try { Icon = Icon.ExtractAssociatedIcon(Application.ExecutablePath); } catch { }
            Rectangle wa = Screen.PrimaryScreen.WorkingArea;
            int w = Math.Min(Width, Math.Max(Ui.I(1010), wa.Width - 24));
            int h = Math.Min(Height, Math.Max(Ui.I(660), wa.Height - 20));
            Size = new Size(w, h);
            try { MaximizedBounds = wa; } catch { }
        }

        protected override CreateParams CreateParams
        {
            get
            {
                CreateParams cp = base.CreateParams;
                cp.ClassStyle |= 0x20000;
                return cp;
            }
        }

        private void BuildUi()
        {
            _root = new Panel();
            _root.Dock = DockStyle.Fill;
            _root.BackColor = Ui.Bg;
            _root.Resize += delegate { LayoutChildren(); };
            Controls.Add(_root);

            _titleBar = new TitleBarControl(this);
            _titleBar.Dock = DockStyle.None;
            _root.Controls.Add(_titleBar);

            _sidebar = new SidebarControl(this);
            _sidebar.Dock = DockStyle.None;
            _root.Controls.Add(_sidebar);

            _host = new Panel();
            _host.BackColor = Ui.Bg;
            _host.Resize += delegate { LayoutPages(); };
            _root.Controls.Add(_host);

            OverviewPage overview = new OverviewPage(this);
            SystemPage system = new SystemPage(this);
            TweakPage privacy = new TweakPage(this, "privacy");
            TweakPage performance = new TweakPage(this, "performance");
            AppsPage apps = new AppsPage(this);
            CleanupPage cleanup = new CleanupPage(this);
            ToolsPage tools = new ToolsPage(this);
            RestorePage restore = new RestorePage(this);

            _pages["overview"] = overview;
            _pages["system"] = system;
            _pages["privacy"] = privacy;
            _pages["performance"] = performance;
            _pages["apps"] = apps;
            _pages["cleanup"] = cleanup;
            _pages["tools"] = tools;
            _pages["restore"] = restore;

            foreach (PageView p in _pages.Values)
            {
                p.Dock = DockStyle.None;
                p.Visible = false;
                _host.Controls.Add(p);
            }

            _toast = new ToastControl();
            _root.Controls.Add(_toast);
            LayoutChildren();
        }

        private void LayoutChildren()
        {
            if (_root == null || _titleBar == null || _sidebar == null || _host == null) return;
            int w = _root.ClientSize.Width;
            int h = _root.ClientSize.Height;
            if (w <= 0 || h <= 0) return;
            int tbH = Ui.I(46);
            int sbW = Ui.I(232);
            _titleBar.Bounds = new Rectangle(0, 0, w, tbH);
            _sidebar.Bounds = new Rectangle(0, tbH, sbW, Math.Max(0, h - tbH));
            _host.Bounds = new Rectangle(sbW, tbH, Math.Max(0, w - sbW), Math.Max(0, h - tbH));
            if (_toast != null) _toast.Place(w, h);
            LayoutPages();
        }

        private void LayoutPages()
        {
            if (_host == null) return;
            Rectangle r = new Rectangle(0, 0, _host.ClientSize.Width, _host.ClientSize.Height);
            foreach (PageView p in _pages.Values)
            {
                if (p.Bounds != r) p.Bounds = r;
            }
        }

        protected override void OnResize(EventArgs e)
        {
            base.OnResize(e);
            if (WindowState == FormWindowState.Maximized)
            {
                Region = null;
                Padding = new Padding(0);
            }
            else
            {
                Padding = new Padding(Ui.I(6));
                Ui.SetRoundRegion(this, 16f);
            }
            LayoutChildren();
        }

        public void ToggleMaximize()
        {
            if (WindowState == FormWindowState.Maximized)
            {
                WindowState = FormWindowState.Normal;
            }
            else
            {
                try { MaximizedBounds = Screen.FromControl(this).WorkingArea; } catch { }
                WindowState = FormWindowState.Maximized;
            }
        }

        protected override void WndProc(ref Message m)
        {
            if (m.Msg == 0x0084 && WindowState != FormWindowState.Maximized)
            {
                base.WndProc(ref m);
                long lp = m.LParam.ToInt64();
                int sx = (short)(lp & 0xFFFF);
                int sy = (short)((lp >> 16) & 0xFFFF);
                int b = Math.Max(4, Ui.I(6));
                bool left = sx < Left + b;
                bool right = sx >= Right - b;
                bool top = sy < Top + b;
                bool bottom = sy >= Bottom - b;
                if (top && left) { m.Result = (IntPtr)13; return; }
                if (top && right) { m.Result = (IntPtr)14; return; }
                if (bottom && left) { m.Result = (IntPtr)16; return; }
                if (bottom && right) { m.Result = (IntPtr)17; return; }
                if (left) { m.Result = (IntPtr)10; return; }
                if (right) { m.Result = (IntPtr)11; return; }
                if (top) { m.Result = (IntPtr)12; return; }
                if (bottom) { m.Result = (IntPtr)15; return; }
                return;
            }
            base.WndProc(ref m);
        }

        protected override void OnShown(EventArgs e)
        {
            base.OnShown(e);
            LayoutChildren();
            RefreshApps();
        }

        // ---------- navigation ----------

        private static readonly string[] PageOrder = new string[] { "overview", "system", "privacy", "performance", "apps", "cleanup", "tools", "restore" };

        private static bool IsPageKey(string key)
        {
            return key == "overview" || key == "system" || key == "privacy" || key == "performance" || key == "apps" || key == "cleanup" || key == "tools" || key == "restore";
        }

        private static string NavLabel(string key)
        {
            if (key == "system") return "Status";
            if (key == "privacy") return "Privacy";
            if (key == "performance") return "Performance";
            if (key == "apps") return "Apps";
            if (key == "cleanup") return "Cleanup";
            if (key == "tools") return "Tools";
            if (key == "restore") return "Backup & restore";
            return "Overview";
        }

        private void CyclePage(int delta)
        {
            int idx = 0;
            for (int i = 0; i < PageOrder.Length; i++) if (PageOrder[i] == _currentPage) idx = i;
            idx = (idx + delta + PageOrder.Length) % PageOrder.Length;
            Navigate(PageOrder[idx]);
        }

        protected override bool ProcessCmdKey(ref Message msg, Keys keyData)
        {
            if (keyData == (Keys.Control | Keys.Tab)) { CyclePage(1); return true; }
            if (keyData == (Keys.Control | Keys.Shift | Keys.Tab)) { CyclePage(-1); return true; }
            if ((keyData & Keys.Control) == Keys.Control && (keyData & (Keys.Alt | Keys.Shift)) == 0)
            {
                Keys k = keyData & Keys.KeyCode;
                int idx = -1;
                if (k >= Keys.D1 && k <= Keys.D8) idx = k - Keys.D1;
                else if (k >= Keys.NumPad1 && k <= Keys.NumPad8) idx = k - Keys.NumPad1;
                if (idx >= 0)
                {
                    Navigate(PageOrder[idx]);
                    return true;
                }
            }
            return base.ProcessCmdKey(ref msg, keyData);
        }

        public void Navigate(string key)
        {
            if (!IsPageKey(key) || !_pages.ContainsKey(key)) return;
            int oldIdx = 0;
            for (int i = 0; i < PageOrder.Length; i++) if (PageOrder[i] == _currentPage) oldIdx = i;
            int newIdx = 0;
            for (int i = 0; i < PageOrder.Length; i++) if (PageOrder[i] == key) newIdx = i;
            int dir = newIdx > oldIdx ? 1 : (newIdx < oldIdx ? -1 : 0);
            bool changed = key != _currentPage;
            _currentPage = key;
            if (changed) _pages[key].PrepareEnter(dir);
            foreach (KeyValuePair<string, PageView> kv in _pages)
            {
                kv.Value.Visible = kv.Key == key;
            }
            PageView page = _pages[key];
            page.Bounds = new Rectangle(0, 0, _host.ClientSize.Width, _host.ClientSize.Height);
            page.BringToFront();
            _sidebar.SetSelected(key);
            _titleBar.SetSubtitle(NavLabel(key));
            page.RefreshData();
            if (key == "apps" && !_appsScanned && !_appsScanning) RefreshApps();
            if (key == "cleanup" && !_cleanupScanned && !IsCleanupWorking) RequestCleanupScan();
        }

        private SidebarState BuildSidebarState()
        {
            SidebarState st = new SidebarState();
            st.IsAdmin = _isAdmin;
            st.OsCaption = _os.Caption;
            st.PrivacySelected = TweaksSelectedInGroup("privacy");
            st.PrivacyTotal = TweaksApplicableInGroup("privacy");
            st.PerformanceSelected = TweaksSelectedInGroup("performance");
            st.PerformanceTotal = TweaksApplicableInGroup("performance");
            st.SelectedTweaks = _selectedTweaks.Count;
            st.SelectedApps = _selectedApps.Count;
            st.HasPendingBackup = HasPendingBackup();
            return st;
        }

        public void RefreshAll()
        {
            if (IsDisposed) return;
            _sidebar.SetState(BuildSidebarState());
            foreach (PageView p in _pages.Values)
            {
                if (p.Visible) p.RefreshData();
                else { p.Invalidate(); p.RefreshData(); }
            }
        }

        // ---------- apply / undo / restore point ----------

        private List<string> SelectedTweakIdsInOrder()
        {
            List<string> ids = new List<string>();
            foreach (TweakDef t in Catalog.Tweaks)
            {
                if (t.IsApplicable(_os.Build) && _selectedTweaks.Contains(t.Id)) ids.Add(t.Id);
            }
            return ids;
        }

        private List<string> SelectedAppIdsInOrder()
        {
            List<string> ids = new List<string>();
            foreach (AppDef a in Catalog.Apps) if (_selectedApps.Contains(a.Id)) ids.Add(a.Id);
            return ids;
        }

        private bool EnsureAdminForAction(string message)
        {
            if (_isAdmin) return true;
            bool go = MessageDialog.Confirm(this, "Administrator access required",
                message + "\n\nRestart Lumen as administrator to continue? Your current selection is saved.",
                DialogTone.Warn, "Restart as administrator", "Not now");
            if (go)
            {
                if (Program.TryRelaunchElevated("--page=" + _currentPage))
                {
                    Close();
                }
                else
                {
                    MessageDialog.Tell(this, "Could not restart as administrator",
                        "The elevated instance could not be started. Right-click the app and choose “Run as administrator”.",
                        DialogTone.Danger);
                }
            }
            return false;
        }

        public void RequestApply()
        {
            List<string> tweakIds = SelectedTweakIdsInOrder();
            List<string> appIds = SelectedAppIdsInOrder();
            if (tweakIds.Count + appIds.Count == 0)
            {
                MessageDialog.Tell(this, "Nothing selected yet",
                    "Turn on some tweaks or apps first. You can start from a preset on the Overview page, or pick individual items.",
                    DialogTone.Info);
                return;
            }
            if (!EnsureAdminForAction("Applying changes needs administrator rights so Lumen can write system settings, manage services and remove apps.")) return;

            PlanRequest req = new PlanRequest();
            req.TweakIds = tweakIds;
            req.AppIds = appIds;
            req.PresetLabel = _preset == "custom" ? "Custom" : Catalog.PresetLabel(_preset);

            PlanResult result = null;
            using (ApplyDialog dlg = new ApplyDialog(this, req))
            {
                dlg.ShowDialog(this);
                result = dlg.Result;
            }
            if (IsDisposed || result == null) return;

            bool changed = false;
            foreach (string id in result.AppsToClear)
            {
                if (_selectedApps.Remove(id)) changed = true;
            }
            if (changed) SaveSettings();
            ReloadBackups();
            RefreshAll();
            if (result.Apps.Count > 0) RefreshApps();
        }

        public void RequestUndo()
        {
            BackupSession pending = null;
            foreach (BackupSession s in _backups)
            {
                if (!s.Reverted && s.RestorableCount > 0) { pending = s; break; }
            }
            if (pending == null)
            {
                MessageDialog.Tell(this, "Nothing to undo", "There is no backup with restorable system changes.", DialogTone.Info);
                return;
            }
            if (!EnsureAdminForAction("Undoing changes needs administrator rights so Lumen can restore services, tasks and protected settings.")) return;

            List<string> parts = new List<string>();
            if (pending.Registry.Count > 0) parts.Add(PageDraw.Plural(pending.Registry.Count, "registry value", "registry values"));
            if (pending.Services.Count > 0) parts.Add(PageDraw.Plural(pending.Services.Count, "service", "services"));
            if (pending.Tasks.Count > 0) parts.Add(PageDraw.Plural(pending.Tasks.Count, "scheduled task", "scheduled tasks"));
            if (pending.Power.Count > 0) parts.Add(PageDraw.Plural(pending.Power.Count, "power plan", "power plans"));
            string what = parts.Count > 0 ? string.Join(", ", parts.ToArray()) : "recorded changes";
            string message = "Restore " + what + " from the backup created on " + pending.Created.ToString("MMM d, yyyy") + " at " + pending.Created.ToString("HH:mm") + "?\n\nThe current values of those settings will be replaced by the saved ones.";
            if (pending.RemovedApps.Count > 0)
            {
                message += "\n\n" + PageDraw.Plural(pending.RemovedApps.Count, "app", "apps") + " removed by this plan will not be reinstalled automatically. You can reinstall them from the Microsoft Store.";
            }
            if (!MessageDialog.Confirm(this, "Undo last apply?", message, DialogTone.Warn, "Undo changes", "Cancel")) return;

            RestoreResult rr = null;
            Exception failure = null;
            Exception busyError = null;
            using (BusyDialog busy = new BusyDialog("Restoring your backup", "Putting registry values, services, tasks and settings back the way they were…"))
            {
                busy.Work = delegate
                {
                    try { rr = TweakEngine.RevertBackup(pending, _backupManager); }
                    catch (Exception ex) { failure = ex; }
                };
                busy.ShowDialog(this);
                busyError = busy.Error;
            }
            if (IsDisposed) return;
            ReloadBackups();
            RefreshAll();
            if (failure != null || busyError != null)
            {
                Exception ex = failure ?? busyError;
                MessageDialog.Tell(this, "Restore interrupted", "The backup could not be completed: " + ex.Message + "\n\nSome changes may remain. The backup is still listed, so you can try Undo again.", DialogTone.Danger);
                return;
            }
            if (rr == null) return;

            string summary = "Restored " + PageDraw.Plural(rr.RestoredCount, "change", "changes") + ".";
            if (pending.RemovedApps.Count > 0)
            {
                summary += "\n\n" + PageDraw.Plural(pending.RemovedApps.Count, "app is", "apps are") + " still uninstalled. Reinstall them from the Microsoft Store if you want them back.";
            }
            if (rr.Warnings.Count > 0)
            {
                summary += "\n\nNotes:\n- " + string.Join("\n- ", rr.Warnings.Take(5).ToArray());
            }
            if (rr.Errors.Count > 0)
            {
                summary += "\n\nCould not restore " + PageDraw.Plural(rr.Errors.Count, "item", "items") + ":\n- " + string.Join("\n- ", rr.Errors.Take(5).ToArray());
                MessageDialog.Tell(this, "Restore finished with issues", summary, DialogTone.Warn);
            }
            else
            {
                MessageDialog.Tell(this, "Backup restored", summary, DialogTone.Success);
            }
        }

        public void RequestRestorePoint()
        {
            if (!EnsureAdminForAction("Creating a System Restore point needs administrator rights.")) return;
            bool ok = false;
            string message = "";
            Exception busyError = null;
            using (BusyDialog busy = new BusyDialog("Creating a restore point", "Asking Windows System Protection to snapshot your system settings. This can take a minute…"))
            {
                busy.Work = delegate
                {
                    string msg = "";
                    bool r = SystemRestore.TryCreatePoint(out msg);
                    ok = r;
                    message = msg;
                };
                busy.ShowDialog(this);
                busyError = busy.Error;
            }
            if (IsDisposed) return;
            if (busyError != null)
            {
                MessageDialog.Tell(this, "Restore point failed", busyError.Message, DialogTone.Danger);
                return;
            }
            if (ok)
            {
                ActivityLog.Write("OK", "System Restore point created.");
                RefreshAll();
                MessageDialog.Tell(this, "Restore point created", "Windows saved a System Restore point named “Lumen Debloat”. You can find it in Windows System Restore.", DialogTone.Success);
            }
            else
            {
                RefreshAll();
                MessageDialog.Tell(this, "Restore point skipped", string.IsNullOrEmpty(message) ? "System Protection did not create a restore point." : message, DialogTone.Warn);
            }
        }

        public void OpenBackupsFolder()
        {
            try
            {
                Directory.CreateDirectory(AppPaths.BackupsDir);
                ProcessStartInfo psi = new ProcessStartInfo("explorer.exe", "\"" + AppPaths.BackupsDir + "\"");
                psi.UseShellExecute = true;
                Process.Start(psi);
            }
            catch (Exception ex)
            {
                MessageDialog.Tell(this, "Could not open folder", ex.Message, DialogTone.Danger);
            }
        }

        // ---------- apps scanning ----------

        public async void RefreshApps()
        {
            if (_appsScanning || IsDisposed) return;
            _appsScanning = true;
            _appsScanError = null;
            RefreshAll();
            string err = null;
            HashSet<string> found = null;
            try
            {
                found = await Task.Run(delegate
                {
                    string e = null;
                    HashSet<string> set = AppRemovalService.DetectInstalledPackages(out e);
                    err = e;
                    return set;
                });
            }
            catch (Exception ex)
            {
                err = ex.Message;
                found = null;
            }
            if (IsDisposed) return;
            _appsScanning = false;
            _appsScanError = err;
            _appsScanned = true;
            if (found != null && err == null)
            {
                _installedApps.Clear();
                foreach (string s in found) _installedApps.Add(s);
                List<string> stale = new List<string>();
                foreach (string id in _selectedApps)
                {
                    AppDef a = Catalog.FindApp(id);
                    if (a == null || !IsAppDetected(a)) stale.Add(id);
                }
                if (stale.Count > 0)
                {
                    foreach (string id in stale) _selectedApps.Remove(id);
                    SaveSettings();
                }
            }
            RefreshAll();
        }

        // ---------- cleanup ----------

        private List<string> SelectedCleanupIdsInOrder()
        {
            List<string> ids = new List<string>();
            foreach (CleanupTarget t in CleanupService.Targets) if (_cleanupSelection.Contains(t.Id)) ids.Add(t.Id);
            return ids;
        }

        public async void RequestCleanupScan()
        {
            if (IsCleanupWorking || IsDisposed) return;
            _cleanupScanning = true;
            _cleanupBanner = "";
            RefreshAll();
            List<string> ids = new List<string>();
            foreach (CleanupTarget t in CleanupService.Targets) ids.Add(t.Id);
            try
            {
                List<CleanupItemResult> list = await Task.Run(delegate { return CleanupService.Scan(ids); });
                if (IsDisposed) return;
                Dictionary<string, CleanupItemResult> map = new Dictionary<string, CleanupItemResult>(StringComparer.OrdinalIgnoreCase);
                if (list != null) foreach (CleanupItemResult r in list) map[r.Id] = r;
                _cleanupResults = map;
                _cleanupScanned = true;
            }
            catch (Exception ex)
            {
                if (IsDisposed) return;
                _cleanupBanner = "Scan failed: " + ex.Message;
            }
            _cleanupScanning = false;
            RefreshAll();
        }

        public async void RequestCleanup()
        {
            if (IsCleanupWorking || IsDisposed) return;
            List<string> ids = SelectedCleanupIdsInOrder();
            if (ids.Count == 0)
            {
                MessageDialog.Tell(this, "No locations selected", "Turn on at least one cleanup location first.", DialogTone.Info);
                return;
            }
            string sizeNote = _cleanupScanned ? " (about " + ByteFormat.Format(CleanupSelectedBytes) + ")" : "";
            string message = "Permanently delete files in " + PageDraw.Plural(ids.Count, "selected location", "selected locations") + sizeNote + "?\n\nFiles that are in use are skipped. Downloads, documents, browser data and app data are never touched. This cannot be undone.";
            if (!MessageDialog.Confirm(this, "Clean selected locations?", message, DialogTone.Danger, "Clean now", "Cancel")) return;

            _cleanupBusy = true;
            _cleanupBanner = "";
            RefreshAll();
            long freed = 0;
            int files = 0;
            int failed = 0;
            string errorMessage = null;
            try
            {
                List<CleanupItemResult> list = await Task.Run(delegate { return CleanupService.Clean(ids); });
                if (IsDisposed) return;
                if (list != null)
                {
                    foreach (CleanupItemResult r in list)
                    {
                        if (r.Ok) { freed += Math.Max(0, r.Bytes); files += Math.Max(0, r.Files); }
                        else failed++;
                    }
                }
            }
            catch (Exception ex)
            {
                errorMessage = ex.Message;
            }
            if (IsDisposed) return;
            _cleanupBusy = false;
            if (errorMessage != null)
            {
                _cleanupBanner = "Cleanup failed: " + errorMessage;
                ActivityLog.Write("ERROR", "Cleanup failed: " + errorMessage);
                RefreshAll();
                MessageDialog.Tell(this, "Cleanup could not finish", errorMessage, DialogTone.Danger);
                return;
            }

            _cleanupBanner = "Freed " + ByteFormat.Format(freed) + " across " + PageDraw.Plural(files, "file", "files") + (failed > 0 ? "  ·  " + PageDraw.Plural(failed, "location", "locations") + " could not be fully cleaned." : ".");
            ActivityLog.Write(failed > 0 ? "WARN" : "OK", "Cleanup: freed " + ByteFormat.Format(freed) + " across " + PageDraw.Plural(files, "file", "files") + (failed > 0 ? " (" + failed + " failed)" : "") + ".");
            RefreshAll();

            string note = "Freed " + ByteFormat.Format(freed) + " across " + PageDraw.Plural(files, "file", "files") + ".";
            if (failed > 0) note += "\n" + PageDraw.Plural(failed, "location", "locations") + " could not be fully cleaned — check the status on screen.";
            else note += "\nLocked files were skipped automatically.";
            MessageDialog.Tell(this, "Cleanup complete", note, failed > 0 ? DialogTone.Warn : DialogTone.Success);

            if (!IsDisposed) RequestCleanupScan();
        }

        // ---------- tools ----------

        public void RunTool(string id)
        {
            if (IsDisposed) return;
            if (id == "restart-explorer")
            {
                if (!MessageDialog.Confirm(this, "Restart Explorer?",
                        "The taskbar, desktop and open File Explorer windows will close briefly and then come back. Other open apps stay running.",
                        DialogTone.Warn, "Restart Explorer", "Cancel")) return;
                Exception err = null;
                using (BusyDialog busy = new BusyDialog("Restarting Explorer", "Closing and relaunching the Windows shell…"))
                {
                    busy.Work = delegate
                    {
                        try
                        {
                            Process[] procs = Process.GetProcessesByName("explorer");
                            foreach (Process p in procs)
                            {
                                try { p.Kill(); }
                                finally { p.Dispose(); }
                            }
                            System.Threading.Thread.Sleep(600);
                            if (Process.GetProcessesByName("explorer").Length == 0)
                            {
                                Process.Start(new ProcessStartInfo("explorer.exe") { UseShellExecute = true });
                            }
                        }
                        catch (Exception ex)
                        {
                            err = ex;
                        }
                    };
                    busy.ShowDialog(this);
                    err = busy.Error ?? err;
                }
                if (err != null)
                {
                    ActivityLog.Write("ERROR", "Restart Explorer failed: " + err.Message);
                    MessageDialog.Tell(this, "Explorer could not be restarted",
                        err.Message + "\n\nYou can start it manually from Task Manager: File → Run new task → explorer.exe.", DialogTone.Danger);
                }
                else
                {
                    ActivityLog.Write("TOOLS", "Restarted Windows Explorer.");
                    ShowToast("Windows Explorer restarted", "check", Ui.Accent);
                    MessageDialog.Tell(this, "Explorer restarted", "The Windows shell was relaunched successfully.", DialogTone.Success);
                }
                return;
            }

            if (id == "flush-dns")
            {
                Exception err = null;
                using (BusyDialog busy = new BusyDialog("Flushing DNS cache", "Clearing stored DNS lookups…"))
                {
                    busy.Work = delegate
                    {
                        string output;
                        int code = NativeTools.Run("ipconfig.exe", "/flushdns", 12000, out output);
                        if (code != 0) throw new InvalidOperationException("ipconfig /flushdns exited with code " + code + ".");
                    };
                    busy.ShowDialog(this);
                    err = busy.Error;
                }
                if (err != null)
                {
                    ActivityLog.Write("ERROR", "Flush DNS failed: " + err.Message);
                    MessageDialog.Tell(this, "DNS cache could not be flushed", err.Message, DialogTone.Danger);
                }
                else
                {
                    ActivityLog.Write("TOOLS", "Flushed the DNS resolver cache.");
                    ShowToast("DNS cache flushed", "check", Ui.Accent);
                    MessageDialog.Tell(this, "DNS cache flushed", "Stored DNS lookups were cleared. Websites should resolve freshly now.", DialogTone.Success);
                }
                return;
            }

            if (id == "free-ram")
            {
                MemoryOptimizeResult memResult = null;
                using (BusyDialog busy = new BusyDialog("Freeing up memory", "Trimming working sets and clearing cached standby memory…"))
                {
                    busy.Work = delegate { memResult = MemoryOptimizer.Optimize(); };
                    busy.ShowDialog(this);
                    if (busy.Error != null && memResult == null)
                    {
                        memResult = new MemoryOptimizeResult();
                        memResult.Error = busy.Error.Message;
                    }
                }
                if (memResult == null) return;
                if (memResult.Error != null)
                {
                    ActivityLog.Write("ERROR", "Memory boost failed: " + memResult.Error);
                    MessageDialog.Tell(this, "Memory could not be optimized", memResult.Error, DialogTone.Danger);
                    return;
                }
                string memSummary = MemoryOptimizer.FormatSummary(memResult);
                ActivityLog.Write("TOOLS", "Memory boost: " + memSummary + ".");
                ShowToast(memResult.FreedBytes > 0 ? "Freed " + ByteFormat.Format(memResult.FreedBytes) + " of memory" : "Memory was already lean", "zap", Ui.Accent);
                MessageDialog.Tell(this, "Memory optimized", MemoryOptimizer.DetailText(memResult), DialogTone.Success);
                return;
            }

            if (id == "system-report")
            {
                try
                {
                    string text = SystemReport.Build(_os, _preset, _selectedTweaks, _selectedApps, _backups, _installedApps, _appsScanned);
                    string path = SystemReport.Save(AppPaths.ReportsDir, text);
                    ActivityLog.Write("TOOLS", "Saved system report: " + path);
                    ShowToast("System report saved", "report", Ui.Accent);
                    string shownDir = AppPaths.ReportsDir;
                    string local = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
                    if (shownDir.StartsWith(local, StringComparison.OrdinalIgnoreCase)) shownDir = "%LOCALAPPDATA%" + shownDir.Substring(local.Length);
                    bool open = MessageDialog.Confirm(this, "System report saved",
                        "Saved to:\n" + shownDir + "\n" + Path.GetFileName(path) + "\n\nIt stays on this PC. Open it now?", DialogTone.Success, "Open report", "Close");
                    if (open)
                    {
                        ProcessStartInfo psi = new ProcessStartInfo(path);
                        psi.UseShellExecute = true;
                        Process.Start(psi);
                    }
                }
                catch (Exception ex)
                {
                    ActivityLog.Write("ERROR", "Could not save system report: " + ex.Message);
                    MessageDialog.Tell(this, "Could not save the report", ex.Message, DialogTone.Danger);
                }
                return;
            }

            string file = null, args = "", label = null;
            if (id == "startup-apps") { file = "explorer.exe"; args = "ms-settings:startupapps"; label = "Startup apps"; }
            else if (id == "temp-folder") { file = "explorer.exe"; args = "\"" + (Environment.GetEnvironmentVariable("TEMP") ?? Path.GetTempPath()) + "\""; label = "Temp folder"; }
            else if (id == "services") { file = "services.msc"; label = "Services"; }
            else if (id == "task-scheduler") { file = "taskschd.msc"; label = "Task Scheduler"; }
            else if (id == "system-restore") { file = "rstrui.exe"; label = "System Restore"; }
            else if (id == "windows-update") { file = "explorer.exe"; args = "ms-settings:windowsupdate"; label = "Windows Update"; }
            else if (id == "task-manager") { file = "taskmgr.exe"; label = "Task Manager"; }
            else if (id == "device-manager") { file = "devmgmt.msc"; label = "Device Manager"; }
            else if (id == "power-options") { file = "powercfg.cpl"; label = "Power options"; }
            else if (id == "disk-management") { file = "diskmgmt.msc"; label = "Disk Management"; }
            if (file == null) return;

            try
            {
                ProcessStartInfo psi = new ProcessStartInfo(file, args);
                psi.UseShellExecute = true;
                Process.Start(psi);
                ActivityLog.Write("TOOLS", "Opened " + label + ".");
                ShowToast("Opened " + label, "arrow", Ui.Blue);
            }
            catch (Exception ex)
            {
                ActivityLog.Write("ERROR", "Could not open " + label + ": " + ex.Message);
                MessageDialog.Tell(this, "Could not open " + label, ex.Message, DialogTone.Danger);
            }
        }
    }
}
