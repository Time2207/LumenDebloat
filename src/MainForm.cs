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
        private string _accent = "mint";
        private string _loadedVersion = "";
        private bool _whatsNewChecked;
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
        private HealthReport _health;
        private int _restorePointVersion;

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
            Ui.SetAccent(_accent);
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
        public int RestorePointVersion { get { return _restorePointVersion; } }

        public HealthReport Health
        {
            get
            {
                if (_health == null) _health = HealthInspector.Inspect(_os, _backups.Count, HasPendingBackup());
                return _health;
            }
        }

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
            if (key != "clean" && key != "balanced" && key != "deep" && key != "gaming") return;
            _preset = key;
            _selectedTweaks.Clear();
            foreach (string id in Catalog.PresetTweakIds(key, _os.Build)) _selectedTweaks.Add(id);
            SaveSettings();
            RefreshAll();
            ShowToast(Catalog.PresetLabel(key) + " preset applied  ·  " + _selectedTweaks.Count + " tweaks", "check", Ui.Accent);
        }

        private void DetectPreset()
        {
            string[] keys = new string[] { "clean", "balanced", "deep", "gaming" };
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
            _accent = "mint";
            _loadedVersion = "";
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
                        string accentAttr = (string)root.Attribute("accent");
                        if (!string.IsNullOrEmpty(accentAttr)) _accent = Ui.NormalizeAccent(accentAttr);
                        string verAttr = (string)root.Attribute("version");
                        if (!string.IsNullOrEmpty(verAttr)) _loadedVersion = verAttr.Trim();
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
                _accent = "mint";
                _loadedVersion = "";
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
            else if (_preset == "clean" || _preset == "balanced" || _preset == "deep" || _preset == "gaming")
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
                    new XAttribute("accent", _accent),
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
            TweakPage gaming = new TweakPage(this, "gaming");
            AppsPage apps = new AppsPage(this);
            CleanupPage cleanup = new CleanupPage(this);
            ToolsPage tools = new ToolsPage(this);
            RestorePage restore = new RestorePage(this);

            _pages["overview"] = overview;
            _pages["system"] = system;
            _pages["privacy"] = privacy;
            _pages["performance"] = performance;
            _pages["gaming"] = gaming;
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
            if (!_whatsNewChecked)
            {
                _whatsNewChecked = true;
                if (_loadedVersion != AppPaths.Version)
                {
                    BeginInvoke((MethodInvoker)delegate
                    {
                        if (IsDisposed) return;
                        ShowWhatsNew();
                        SaveSettings();
                    });
                }
            }
        }

        // ---------- navigation ----------

        private static readonly string[] PageOrder = new string[] { "overview", "system", "privacy", "performance", "gaming", "apps", "cleanup", "tools", "restore" };

        private static bool IsPageKey(string key)
        {
            return key == "overview" || key == "system" || key == "privacy" || key == "performance" || key == "gaming" || key == "apps" || key == "cleanup" || key == "tools" || key == "restore";
        }

        private static string NavLabel(string key)
        {
            if (key == "system") return "Status";
            if (key == "privacy") return "Privacy";
            if (key == "performance") return "Performance";
            if (key == "gaming") return "Gaming";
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
            if (keyData == (Keys.Control | Keys.K)) { ShowCommandPalette(); return true; }
            if (keyData == (Keys.Control | Keys.Tab)) { CyclePage(1); return true; }
            if (keyData == (Keys.Control | Keys.Shift | Keys.Tab)) { CyclePage(-1); return true; }
            if ((keyData & Keys.Control) == Keys.Control && (keyData & (Keys.Alt | Keys.Shift)) == 0)
            {
                Keys k = keyData & Keys.KeyCode;
                int idx = -1;
                if (k >= Keys.D1 && k <= Keys.D9) idx = k - Keys.D1;
                else if (k >= Keys.NumPad1 && k <= Keys.NumPad9) idx = k - Keys.NumPad1;
                if (idx >= 0 && idx < PageOrder.Length)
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
            st.GamingSelected = TweaksSelectedInGroup("gaming");
            st.GamingTotal = TweaksApplicableInGroup("gaming");
            st.SelectedTweaks = _selectedTweaks.Count;
            st.SelectedApps = _selectedApps.Count;
            st.HasPendingBackup = HasPendingBackup();
            return st;
        }

        public void RefreshAll()
        {
            if (IsDisposed) return;
            _health = null;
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
            RequestUndo(null);
        }

        public void RequestUndo(BackupSession target)
        {
            BackupSession pending = null;
            if (target != null && !target.Reverted && target.RestorableCount > 0) pending = target;
            else
            {
                foreach (BackupSession s in _backups)
                {
                    if (!s.Reverted && s.RestorableCount > 0) { pending = s; break; }
                }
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
            string confirmTitle = target == null ? "Undo last apply?" : "Restore this backup?";
            if (!MessageDialog.Confirm(this, confirmTitle, message, DialogTone.Warn, "Undo changes", "Cancel")) return;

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
                _restorePointVersion++;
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

        // ---------- v1.1: accent, profiles, backup details, what's new ----------

        private static string AccentNameFor(string key)
        {
            for (int i = 0; i < Ui.AccentKeys.Length; i++)
            {
                if (Ui.AccentKeys[i] == key) return Ui.AccentNames[i];
            }
            return "Mint";
        }

        public string AccentKey { get { return _accent; } }

        public void SetAccent(string key)
        {
            string norm = Ui.NormalizeAccent(key);
            if (norm == _accent) return;
            _accent = norm;
            Ui.SetAccent(norm);
            SaveSettings();
            RefreshAll();
            if (_titleBar != null) _titleBar.Invalidate();
            if (_sidebar != null) _sidebar.Invalidate();
            string name = AccentNameFor(norm);
            ShowToast("Accent set to " + name, "sparkle", Ui.Accent);
            ActivityLog.Write("INFO", "Accent color set to " + name + ".");
        }

        public void ShowWhatsNew()
        {
            if (IsDisposed) return;
            using (WhatsNewDialog dlg = new WhatsNewDialog())
            {
                dlg.ShowDialog(this);
            }
        }

        public void RefreshRestorePoints()
        {
            _restorePointVersion++;
            RefreshAll();
        }

        public void RunHealthAction(string kind)
        {
            if (string.IsNullOrEmpty(kind)) return;
            if (kind.StartsWith("page:", StringComparison.OrdinalIgnoreCase)) { Navigate(kind.Substring(5)); return; }
            if (kind.StartsWith("tool:", StringComparison.OrdinalIgnoreCase)) { RunTool(kind.Substring(5)); }
        }

        public void ShowCommandPalette()
        {
            if (IsDisposed) return;
            List<PaletteItem> items = BuildPaletteItems();
            using (CommandPaletteDialog dlg = new CommandPaletteDialog(items))
            {
                dlg.ShowDialog(this);
                PaletteItem sel = dlg.Selected;
                string query = dlg.Query ?? "";
                if (sel == null) return;
                if (sel.Id != null && sel.Id.StartsWith("find:", StringComparison.Ordinal))
                {
                    ApplyPaletteFind(sel.Id, query);
                    return;
                }
                if (sel.Run != null) sel.Run();
            }
        }

        private void ApplyPaletteFind(string id, string query)
        {
            string q = (query ?? "").Trim();
            string group = id.Substring("find:".Length);
            PageView page;
            if (!_pages.TryGetValue(group, out page)) return;
            Navigate(group);
            if (group == "apps")
            {
                AppsPage ap = page as AppsPage;
                if (ap != null) ap.SetSearchQuery(q);
                return;
            }
            TweakPage tp = page as TweakPage;
            if (tp != null) tp.SetSearchQuery(q);
        }

        private static PaletteItem PaletteAction(string id, string title, string subtitle, string icon, Color tone, string keywords, Action run)
        {
            PaletteItem p = new PaletteItem();
            p.Id = id;
            p.Title = title;
            p.Subtitle = subtitle;
            p.Group = "Actions";
            p.Icon = icon;
            p.Tone = tone;
            p.Keywords = keywords;
            p.Run = run;
            return p;
        }

        private static string TweakPaletteIcon(string group)
        {
            if (group == "gaming") return "gamepad";
            if (group == "performance") return "performance";
            return "privacy";
        }

        private static Color TweakPaletteTone(string group)
        {
            if (group == "gaming") return Ui.Rose;
            if (group == "performance") return Ui.Amber;
            return Ui.Blue;
        }

        private List<PaletteItem> BuildPaletteItems()
        {
            List<PaletteItem> items = new List<PaletteItem>();

            string[] pageIcons = new string[] { "overview", "activity", "privacy", "performance", "gamepad", "apps", "cleanup", "tools", "restore" };
            for (int i = 0; i < PageOrder.Length; i++)
            {
                string key = PageOrder[i];
                PaletteItem p = new PaletteItem();
                p.Id = "page:" + key;
                p.Title = NavLabel(key);
                p.Subtitle = "Page  ·  Ctrl+" + (i + 1);
                p.Group = "Pages";
                p.Icon = pageIcons[i];
                p.Tone = Ui.Blue;
                p.Keywords = "go open jump navigate page";
                string target = key;
                p.Run = delegate { Navigate(target); };
                items.Add(p);
            }

            items.Add(PaletteAction("action:apply", "Review and apply changes", "Opens the plan preview for the current selection", "check", Ui.Accent, "plan confirm run apply execute", delegate { RequestApply(); }));
            if (HasPendingBackup())
            {
                items.Add(PaletteAction("action:undo", "Undo last apply", "Restores the changes from your most recent backup", "restore", Ui.Amber, "revert rollback backup undo", delegate { RequestUndo(); }));
            }
            items.Add(PaletteAction("action:restore-point", "Create System Restore point", "Snapshots system settings with Windows System Protection", "clock", Ui.Blue, "checkpoint snapshot protection", delegate { RequestRestorePoint(); }));
            items.Add(PaletteAction("action:cleanup-scan", "Scan for cleanup", "Opens Cleanup and measures what can be safely removed", "cleanup", Ui.Accent, "junk temp disk scan free space", delegate { Navigate("cleanup"); RequestCleanupScan(); }));
            items.Add(PaletteAction("action:update", "Check for updates", "Asks GitHub whether a newer Lumen build exists", "refresh", Ui.Blue, "version upgrade github update", delegate { RunTool("check-update"); }));
            items.Add(PaletteAction("action:whats-new", "What's new in 1.2", "Highlights from the latest updates", "sparkle", Ui.Violet, "changelog release notes whats new", delegate { ShowWhatsNew(); }));
            items.Add(PaletteAction("action:export", "Export profile", "Saves your selection to an XML file", "arrow", Ui.Blue, "save share selection file xml export", delegate { ExportProfile(); }));
            items.Add(PaletteAction("action:import", "Import profile", "Loads a selection from an exported XML file", "arrow", Ui.Blue, "load selection file xml import", delegate { ImportProfile(); }));
            items.Add(PaletteAction("action:reset", "Reset selection", "Puts everything back to the Balanced preset", "refresh", Ui.Amber, "defaults clear balanced reset", delegate { ResetSelection(); }));
            items.Add(PaletteAction("action:free-ram", "Free up memory", "Trims working sets of background apps without closing them", "performance", Ui.Amber, "ram memory trim free", delegate { RunTool("free-ram"); }));
            items.Add(PaletteAction("action:report", "System report", "Saves a detailed text report of this PC", "report", Ui.Blue, "diagnostics info export report", delegate { RunTool("system-report"); }));
            items.Add(PaletteAction("action:data-folder", "Open Lumen data folder", "Backups, profiles and logs live here", "folder", Ui.Blue, "backup files explorer folder data", delegate { RunTool("data-folder"); }));

            foreach (ToolsPage.PaletteEntry e in ToolsPage.PaletteEntries())
            {
                PaletteItem t = new PaletteItem();
                t.Id = "tool:" + e.Id;
                t.Title = e.Title;
                t.Subtitle = "Tool  ·  " + e.Desc;
                t.Group = "Tools";
                t.Icon = string.IsNullOrEmpty(e.Icon) ? "tools" : e.Icon;
                t.Tone = PageDraw.ToneMain(e.Tone);
                t.Keywords = e.Id + " tool";
                string toolId = e.Id;
                t.Run = delegate { RunTool(toolId); };
                items.Add(t);
            }

            foreach (TweakDef tw in Catalog.Tweaks)
            {
                if (!tw.IsApplicable(_os.Build)) continue;
                TweakDef t = tw;
                bool on = _selectedTweaks.Contains(t.Id);
                PaletteItem p = new PaletteItem();
                p.Id = "tweak:" + t.Id;
                p.Title = t.Title;
                p.Subtitle = (on ? "On" : "Off") + "  ·  " + Catalog.GroupLabel(t.Group) + "  ·  " + t.Section;
                p.Group = "Tweaks";
                p.Icon = TweakPaletteIcon(t.Group);
                p.Tone = TweakPaletteTone(t.Group);
                p.Keywords = t.Id + " " + t.Section + " toggle enable disable tweak";
                string tid = t.Id;
                string title = t.Title;
                p.Run = delegate
                {
                    bool now = ToggleTweak(tid);
                    ShowToast((now ? "Enabled: " : "Disabled: ") + title, now ? "check" : "refresh", Ui.Accent);
                };
                items.Add(p);
            }

            foreach (AppDef app in Catalog.Apps)
            {
                AppDef a = app;
                bool queued = _selectedApps.Contains(a.Id);
                string sub = queued ? "Queued for removal" : "Not queued";
                if (GetAppPresence(a.Id) == AppPresence.Missing) sub += "  ·  not installed";
                PaletteItem p = new PaletteItem();
                p.Id = "app:" + a.Id;
                p.Title = a.Title;
                p.Subtitle = sub;
                p.Group = "Apps";
                p.Icon = "apps";
                p.Tone = Ui.Violet;
                p.Keywords = a.Id + " " + string.Join(" ", a.Packages) + " app remove uninstall queue";
                string aid = a.Id;
                string title = a.Title;
                p.Run = delegate
                {
                    bool now = ToggleApp(aid);
                    ShowToast(title + (now ? " queued for removal" : " removed from queue"), now ? "trash" : "refresh", Ui.Violet);
                };
                items.Add(p);
            }

            return items;
        }

        public void ExportProfile()
        {
            if (IsDisposed) return;
            try
            {
                using (SaveFileDialog sfd = new SaveFileDialog())
                {
                    sfd.Title = "Export Lumen profile";
                    sfd.Filter = "Lumen profile (*.xml)|*.xml";
                    sfd.DefaultExt = "xml";
                    sfd.AddExtension = true;
                    sfd.FileName = "lumen-profile-" + _preset + ".xml";
                    if (sfd.ShowDialog(this) != DialogResult.OK) return;
                    string xml = ProfileService.Export(_preset, SelectedTweakIdsInOrder(), SelectedAppIdsInOrder(), SelectedCleanupIdsInOrder());
                    File.WriteAllText(sfd.FileName, xml, new System.Text.UTF8Encoding(false));
                    ActivityLog.Write("TOOLS", "Exported profile: " + sfd.FileName);
                    ShowToast("Profile exported", "arrow", Ui.Green);
                    MessageDialog.Tell(this, "Profile exported",
                        "Saved " + Path.GetFileName(sfd.FileName) + ".\n\nIt holds your preset, " + PageDraw.Plural(_selectedTweaks.Count, "tweak", "tweaks") + ", " + PageDraw.Plural(_selectedApps.Count, "app", "apps") + " and cleanup choices — no personal data or machine-specific secrets.",
                        DialogTone.Success);
                }
            }
            catch (Exception ex)
            {
                ActivityLog.Write("ERROR", "Profile export failed: " + ex.Message);
                MessageDialog.Tell(this, "Could not export profile", ex.Message, DialogTone.Danger);
            }
        }

        public void ImportProfile()
        {
            if (IsDisposed) return;
            string xml = null;
            string fileName = "";
            using (OpenFileDialog ofd = new OpenFileDialog())
            {
                ofd.Title = "Import Lumen profile";
                ofd.Filter = "Lumen profile (*.xml)|*.xml|All files (*.*)|*.*";
                ofd.CheckFileExists = true;
                if (ofd.ShowDialog(this) != DialogResult.OK) return;
                fileName = ofd.FileName;
                try { xml = File.ReadAllText(fileName); }
                catch (Exception ex)
                {
                    MessageDialog.Tell(this, "Could not read profile", ex.Message, DialogTone.Danger);
                    return;
                }
            }
            ProfileData data;
            try
            {
                data = ProfileService.Import(xml);
            }
            catch (Exception ex)
            {
                MessageDialog.Tell(this, "Could not import profile", "This file is not a valid Lumen profile.\n\n" + ex.Message, DialogTone.Danger);
                return;
            }
            ApplyProfileData(data);
            ActivityLog.Write("TOOLS", "Imported profile: " + fileName);
            ShowToast("Profile imported  ·  " + PageDraw.Plural(_selectedTweaks.Count, "tweak", "tweaks"), "check", Ui.Green);
            MessageDialog.Tell(this, "Profile imported",
                "Loaded " + PageDraw.Plural(_selectedTweaks.Count, "tweak", "tweaks") + ", " + PageDraw.Plural(_selectedApps.Count, "app", "apps") + " and " + PageDraw.Plural(_cleanupSelection.Count, "cleanup location", "cleanup locations") + ".\n\nNothing has been applied to Windows yet — review the selection, then apply when ready.",
                DialogTone.Success);
        }

        private void ApplyProfileData(ProfileData data)
        {
            if (data == null) return;
            _selectedTweaks.Clear();
            if (data.Preset == "clean" || data.Preset == "balanced" || data.Preset == "deep" || data.Preset == "gaming")
            {
                _preset = data.Preset;
                foreach (string id in Catalog.PresetTweakIds(data.Preset, _os.Build)) _selectedTweaks.Add(id);
            }
            else
            {
                foreach (string id in data.Tweaks)
                {
                    TweakDef t = Catalog.FindTweak(id);
                    if (t != null && t.IsApplicable(_os.Build)) _selectedTweaks.Add(t.Id);
                }
                _preset = "custom";
                DetectPreset();
            }
            _selectedApps.Clear();
            foreach (string id in data.Apps)
            {
                AppDef a = Catalog.FindApp(id);
                if (a != null) _selectedApps.Add(a.Id);
            }
            _cleanupSelection.Clear();
            foreach (string id in data.Cleanup)
            {
                if (CleanupService.FindTarget(id) != null) _cleanupSelection.Add(id);
            }
            SaveSettings();
            RefreshAll();
            RefreshApps();
        }

        public void RequestDeleteBackup(BackupSession session)
        {
            if (session == null || IsDisposed) return;
            string when = session.Created.ToString("MMM d, yyyy") + " at " + session.Created.ToString("HH:mm");
            if (!MessageDialog.Confirm(this, "Delete this backup?",
                "Delete the backup from " + when + "?\n\nThis only removes the local backup file. Settings already changed on this PC stay as they are, and this backup can no longer be used to undo them.",
                DialogTone.Danger, "Delete backup", "Cancel")) return;
            bool ok = false;
            try { ok = _backupManager.Delete(session); }
            catch { ok = false; }
            if (ok)
            {
                ActivityLog.Write("INFO", "Deleted backup from " + when + ".");
                ReloadBackups();
                RefreshAll();
                ShowToast("Backup deleted", "trash", Ui.Rose);
            }
            else
            {
                MessageDialog.Tell(this, "Could not delete the backup", "The backup file could not be removed. It may be open or read-only.", DialogTone.Danger);
            }
        }

        public void ShowBackupDetails(BackupSession session)
        {
            if (session == null || IsDisposed) return;
            BackupAction action = BackupAction.None;
            using (BackupDetailsDialog dlg = new BackupDetailsDialog(session))
            {
                dlg.ShowDialog(this);
                action = dlg.Action;
            }
            if (IsDisposed) return;
            if (action == BackupAction.Restore) RequestUndo(session);
            else if (action == BackupAction.Delete) RequestDeleteBackup(session);
        }

        public void ResetSelection()
        {
            if (IsDisposed) return;
            bool ok = MessageDialog.Confirm(this, "Reset selection?",
                "This puts the selection back to the Balanced preset, clears the app removal queue and restores the default cleanup locations.\n\nWindows settings that were already applied are not changed.",
                DialogTone.Warn, "Reset selection", "Cancel");
            if (!ok) return;
            _preset = "balanced";
            _selectedTweaks.Clear();
            foreach (string id in Catalog.PresetTweakIds("balanced", _os.Build)) _selectedTweaks.Add(id);
            _selectedApps.Clear();
            _cleanupSelection.Clear();
            foreach (CleanupTarget t in CleanupService.Targets) if (t.DefaultSelected) _cleanupSelection.Add(t.Id);
            SaveSettings();
            RefreshAll();
            ShowToast("Selection reset to Balanced", "refresh", Ui.Accent);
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

            if (id == "battery-report")
            {
                string path = Path.Combine(AppPaths.ReportsDir, "battery-report-" + DateTime.Now.ToString("yyyyMMdd-HHmmss") + ".html");
                Exception err = null;
                string failure = null;
                using (BusyDialog busy = new BusyDialog("Creating battery report", "Asking Windows for a 14-day battery and power report…"))
                {
                    busy.Work = delegate
                    {
                        try
                        {
                            Directory.CreateDirectory(AppPaths.ReportsDir);
                            string output;
                            int code = NativeTools.Run("powercfg.exe", "/batteryreport /output \"" + path + "\" /duration 14", 30000, out output);
                            if (code != 0 || !File.Exists(path)) failure = "powercfg did not produce a report (exit code " + code + ").";
                        }
                        catch (Exception ex)
                        {
                            err = ex;
                        }
                    };
                    busy.ShowDialog(this);
                    err = busy.Error ?? err;
                }
                if (IsDisposed) return;
                if (err != null || failure != null)
                {
                    string msg = err != null ? err.Message : failure;
                    ActivityLog.Write("ERROR", "Battery report failed: " + msg);
                    MessageDialog.Tell(this, "Battery report not available",
                        "Windows could not create a battery report on this PC. This usually means it is a desktop without a battery, or the battery is not reported to Windows.\n\n" + msg, DialogTone.Warn);
                    return;
                }
                ActivityLog.Write("TOOLS", "Saved battery report: " + path);
                ShowToast("Battery report saved", "battery", Ui.Green);
                try
                {
                    ProcessStartInfo psi = new ProcessStartInfo(path);
                    psi.UseShellExecute = true;
                    Process.Start(psi);
                }
                catch
                {
                    MessageDialog.Tell(this, "Battery report saved", "Saved to:\n" + path, DialogTone.Success);
                }
                return;
            }

            if (id == "check-update")
            {
                UpdateInfo info = null;
                using (BusyDialog busy = new BusyDialog("Checking for updates", "Asking GitHub for the latest Lumen Debloat release…"))
                {
                    busy.Work = delegate { info = UpdateChecker.Check(10000); };
                    busy.ShowDialog(this);
                    if (busy.Error != null && info == null)
                    {
                        info = new UpdateInfo();
                        info.CurrentVersion = AppPaths.Version;
                        info.Error = busy.Error.Message;
                    }
                }
                if (IsDisposed || info == null) return;
                if (!string.IsNullOrEmpty(info.Error))
                {
                    ActivityLog.Write("WARN", "Update check failed: " + info.Error);
                    MessageDialog.Tell(this, "Could not check for updates",
                        info.Error + "\n\nYou can always check manually at:\n" + UpdateChecker.ReleasesUrl,
                        DialogTone.Warn);
                    return;
                }
                if (info.Available)
                {
                    ActivityLog.Write("TOOLS", "Update available: v" + info.LatestVersion + " (running " + info.CurrentVersion + ").");
                    ShowToast("Update v" + info.LatestVersion + " available", "sparkle", Ui.Accent);
                    string msg = "Lumen Debloat " + info.LatestVersion + " is available. You are running " + info.CurrentVersion + ".";
                    if (!string.IsNullOrEmpty(info.Notes)) msg += "\n\n" + info.Notes;
                    msg += "\n\nOpen the release page on GitHub to download it?";
                    if (MessageDialog.Confirm(this, "Update available", msg, DialogTone.Info, "Open release page", "Later"))
                    {
                        try
                        {
                            ProcessStartInfo psi = new ProcessStartInfo(string.IsNullOrEmpty(info.ReleaseUrl) ? UpdateChecker.ReleasesUrl : info.ReleaseUrl);
                            psi.UseShellExecute = true;
                            Process.Start(psi);
                        }
                        catch (Exception ex)
                        {
                            MessageDialog.Tell(this, "Could not open the release page", ex.Message + "\n\n" + info.ReleaseUrl, DialogTone.Warn);
                        }
                    }
                    return;
                }
                ActivityLog.Write("TOOLS", "Checked for updates: up to date (v" + info.CurrentVersion + ").");
                ShowToast("Lumen is up to date", "check", Ui.Green);
                MessageDialog.Tell(this, "You're up to date",
                    "Lumen Debloat " + info.CurrentVersion + " is the latest release on GitHub.",
                    DialogTone.Success);
                return;
            }

            if (id == "export-profile") { ExportProfile(); return; }
            if (id == "import-profile") { ImportProfile(); return; }
            if (id == "whats-new") { ShowWhatsNew(); return; }
            if (id == "reset-selection") { ResetSelection(); return; }

            string file = null, args = "", label = null;
            if (id == "startup-apps") { file = "explorer.exe"; args = "ms-settings:startupapps"; label = "Startup apps"; }
            else if (id == "startup-folder") { file = "explorer.exe"; args = "shell:startup"; label = "Startup folder"; }
            else if (id == "temp-folder") { file = "explorer.exe"; args = "\"" + (Environment.GetEnvironmentVariable("TEMP") ?? Path.GetTempPath()) + "\""; label = "Temp folder"; }
            else if (id == "services") { file = "services.msc"; label = "Services"; }
            else if (id == "task-scheduler") { file = "taskschd.msc"; label = "Task Scheduler"; }
            else if (id == "system-restore") { file = "rstrui.exe"; label = "System Restore"; }
            else if (id == "windows-update") { file = "explorer.exe"; args = "ms-settings:windowsupdate"; label = "Windows Update"; }
            else if (id == "programs-features") { file = "appwiz.cpl"; label = "Programs & features"; }
            else if (id == "store") { file = "explorer.exe"; args = "ms-windows-store:"; label = "Microsoft Store"; }
            else if (id == "task-manager") { file = "taskmgr.exe"; label = "Task Manager"; }
            else if (id == "device-manager") { file = "devmgmt.msc"; label = "Device Manager"; }
            else if (id == "power-options") { file = "powercfg.cpl"; label = "Power options"; }
            else if (id == "disk-management") { file = "diskmgmt.msc"; label = "Disk Management"; }
            else if (id == "resmon") { file = "resmon.exe"; label = "Resource Monitor"; }
            else if (id == "msinfo") { file = "msinfo32.exe"; label = "System Information"; }
            else if (id == "event-viewer") { file = "eventvwr.msc"; label = "Event Viewer"; }
            else if (id == "data-folder") { file = "explorer.exe"; args = "\"" + AppPaths.DataDir + "\""; label = "Lumen data folder"; }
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
