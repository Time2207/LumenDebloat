using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading.Tasks;
using System.Windows.Forms;
using Microsoft.Win32;

namespace Lumen
{
    public enum DialogTone
    {
        Info,
        Success,
        Warn,
        Danger
    }

    internal static class DialogChrome
    {
        [DllImport("user32.dll")]
        public static extern bool ReleaseCapture();

        [DllImport("user32.dll", CharSet = CharSet.Unicode)]
        public static extern IntPtr SendMessage(IntPtr hWnd, int msg, IntPtr wParam, IntPtr lParam);

        public static void DragWindow(Form form)
        {
            ReleaseCapture();
            SendMessage(form.Handle, 0xA1, new IntPtr(2), IntPtr.Zero);
        }

        public static GraphicsPath RoundRegionPath(float w, float h, float r)
        {
            return Ui.RoundPath(0f, 0f, w, h, r);
        }

        public static void FadeIn(Form form, int offset)
        {
            try
            {
                Point start = form.Location;
                float p = 0f;
                form.Opacity = 0.04;
                Timer t = new Timer();
                t.Interval = 15;
                t.Tick += delegate
                {
                    if (form.IsDisposed || form.Disposing)
                    {
                        t.Stop();
                        return;
                    }
                    try
                    {
                        p += 0.08f;
                        if (p >= 1f)
                        {
                            form.Opacity = 1.0;
                            form.Top = start.Y;
                            t.Stop();
                            return;
                        }
                        float e = Ui.EaseOut(p);
                        form.Opacity = 0.04 + 0.96 * e;
                        form.Top = start.Y + (int)((1f - e) * offset);
                    }
                    catch
                    {
                        t.Stop();
                    }
                };
                form.FormClosed += delegate { t.Stop(); };
                t.Start();
            }
            catch
            {
            }
        }
    }

    public sealed class MessageDialog : Form
    {
        private readonly string _titleText;
        private readonly string _messageText;
        private readonly string _primaryText;
        private readonly string _secondaryText;
        private readonly DialogTone _tone;
        private readonly float _w;
        private readonly float _h;
        private readonly float _msgY;
        private readonly float _titleY;
        private readonly float _textX;
        private readonly float _lineH;
        private readonly int _titleLines;
        private RectangleF _iconRect;
        private RectangleF _primaryRect;
        private RectangleF _secondaryRect;
        private bool _hasSecondary;
        private string _hoverId = "";
        private string _pressId = "";
        private Timer _popTimer;
        private float _popT;

        public MessageDialog(string title, string message, DialogTone tone, string primaryText, string secondaryText)
        {
            _titleText = title ?? "";
            _messageText = message ?? "";
            _tone = tone;
            _primaryText = string.IsNullOrEmpty(primaryText) ? "OK" : primaryText;
            _secondaryText = secondaryText;

            FormBorderStyle = FormBorderStyle.None;
            ShowInTaskbar = false;
            StartPosition = FormStartPosition.CenterParent;
            KeyPreview = true;
            DoubleBuffered = true;
            BackColor = Ui.Bg;
            AutoScaleMode = AutoScaleMode.None;
            MinimizeBox = false;
            MaximizeBox = false;
            Text = _titleText;

            _w = 500f;
            float pad = 26f;
            float iconSize = 42f;
            _iconRect = new RectangleF(pad, 26f, iconSize, iconSize);
            _textX = pad + iconSize + 16f;
            float textW = _w - _textX - pad;
            _lineH = 18.2f;

            Font titleFont = Ui.F(FontKind.Semi, 17f);
            Font msgFont = Ui.F(FontKind.Regular, 12f);
            string wrappedTitle, wrappedMsg;
            int msgLines;
            float titleH;
            using (Graphics g = Graphics.FromHwnd(IntPtr.Zero))
            {
                wrappedTitle = Ui.Wrap(g, _titleText, titleFont, textW, 3);
                _titleLines = wrappedTitle.Length == 0 ? 0 : wrappedTitle.Split('\n').Length;
                titleH = Math.Max(1, _titleLines) * 22.5f;
                wrappedMsg = Ui.Wrap(g, _messageText, msgFont, textW, 14);
                msgLines = wrappedMsg.Length == 0 ? 0 : wrappedMsg.Split('\n').Length;
                _titleY = 26f;
                _msgY = 26f + titleH + 8f;
                float msgH = msgLines * _lineH;
                float contentBottom = Math.Max(26f + iconSize, _msgY + msgH);
                float buttonsY = contentBottom + 22f;
                float by = buttonsY;

                Font bf = Ui.F(FontKind.Semi, 12.2f);
                float pw = Math.Max(96f, Ui.TW(g, _primaryText, bf) + 38f);
                _hasSecondary = !string.IsNullOrEmpty(_secondaryText);
                float sw = 0f;
                if (_hasSecondary) sw = Math.Max(88f, Ui.TW(g, _secondaryText, bf) + 34f);
                _primaryRect = new RectangleF(_w - pad - pw, by, pw, 40f);
                if (_hasSecondary) _secondaryRect = new RectangleF(_primaryRect.X - 10f - sw, by, sw, 40f);
                _h = by + 40f + 26f;
                if (_h < 156f) _h = 156f;
            }
            _titleText = wrappedTitle;
            _messageText = wrappedMsg;

            ClientSize = new Size(Ui.I(_w), Ui.I(_h));
            AcceptButton = null;
            CancelButton = null;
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

        protected override void OnResize(EventArgs e)
        {
            base.OnResize(e);
            Ui.SetRoundRegion(this, 16f);
        }

        protected override void OnShown(EventArgs e)
        {
            base.OnShown(e);
            DialogChrome.FadeIn(this, 10);
            _popT = 0f;
            _popTimer = new Timer();
            _popTimer.Interval = 15;
            _popTimer.Tick += delegate
            {
                _popT += 0.015f / 0.38f;
                if (_popT >= 1f)
                {
                    _popT = 1f;
                    _popTimer.Stop();
                }
                Invalidate();
            };
            FormClosed += delegate { if (_popTimer != null) _popTimer.Stop(); };
            _popTimer.Start();
        }

        private Color ToneColor()
        {
            if (_tone == DialogTone.Success) return Ui.Accent;
            if (_tone == DialogTone.Warn) return Ui.Amber;
            if (_tone == DialogTone.Danger) return Ui.Red;
            return Ui.Blue;
        }

        private string ToneIcon()
        {
            if (_tone == DialogTone.Success) return "check";
            if (_tone == DialogTone.Info) return "info";
            return "warn";
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.PixelOffsetMode = PixelOffsetMode.HighQuality;
            g.TextRenderingHint = System.Drawing.Text.TextRenderingHint.ClearTypeGridFit;
            g.Clear(Ui.Bg);
            g.ScaleTransform(Ui.Scale, Ui.Scale);
            float w = _w, h = _h;
            Color tone = ToneColor();

            Ui.FillRound(g, 0f, 0f, w, h, 16f, Color.FromArgb(15, 21, 31));
            Ui.StrokeRound(g, 0.5f, 0.5f, w - 1f, h - 1f, 16f, Ui.BorderStrong, 1f);

            float pop = Ui.EaseOutBack(_popT);
            if (pop > 0.02f)
            {
                float icx = _iconRect.X + _iconRect.Width / 2f;
                float icy = _iconRect.Y + _iconRect.Height / 2f;
                Ui.FillCircle(g, icx, icy, (_iconRect.Width / 2f) * pop, Ui.A(tone, 28));
                float isz = 20f * pop;
                Icons.Draw(g, ToneIcon(), new RectangleF(icx - isz / 2f, icy - isz / 2f, isz, isz), tone);
            }

            Ui.Label(g, _titleText, Ui.F(FontKind.Semi, 17f), Ui.Text, _textX, _titleY);
            Ui.Label(g, _messageText, Ui.F(FontKind.Regular, 12f), Ui.TextSoft, _textX, _msgY);

            Font bf = Ui.F(FontKind.Semi, 12.2f);
            Ui.DrawButton(g, _primaryRect, _primaryText, bf, _tone == DialogTone.Danger ? ButtonStyle.Danger : ButtonStyle.Primary,
                _hoverId == "primary", _pressId == "primary", true);
            if (_hasSecondary)
            {
                Ui.DrawButton(g, _secondaryRect, _secondaryText, bf, ButtonStyle.Secondary,
                    _hoverId == "secondary", _pressId == "secondary", true);
            }
        }

        private string HitControl(PointF p)
        {
            if (_primaryRect.Contains(p)) return "primary";
            if (_hasSecondary && _secondaryRect.Contains(p)) return "secondary";
            return "";
        }

        protected override void OnMouseMove(MouseEventArgs e)
        {
            base.OnMouseMove(e);
            PointF p = new PointF(e.X / Ui.Scale, e.Y / Ui.Scale);
            string hit = HitControl(p);
            if (hit != _hoverId)
            {
                _hoverId = hit;
                Cursor = hit != "" ? Cursors.Hand : Cursors.Default;
                Invalidate();
            }
        }

        protected override void OnMouseLeave(EventArgs e)
        {
            base.OnMouseLeave(e);
            if (_hoverId != "") { _hoverId = ""; Invalidate(); }
        }

        protected override void OnMouseDown(MouseEventArgs e)
        {
            base.OnMouseDown(e);
            if (e.Button != MouseButtons.Left) return;
            PointF p = new PointF(e.X / Ui.Scale, e.Y / Ui.Scale);
            string hit = HitControl(p);
            if (hit != "")
            {
                _pressId = hit;
                Invalidate();
                return;
            }
            DialogChrome.DragWindow(this);
        }

        protected override void OnMouseUp(MouseEventArgs e)
        {
            base.OnMouseUp(e);
            if (e.Button != MouseButtons.Left) return;
            PointF p = new PointF(e.X / Ui.Scale, e.Y / Ui.Scale);
            string hit = HitControl(p);
            string press = _pressId;
            _pressId = "";
            Invalidate();
            if (press != "" && hit == press)
            {
                if (press == "primary") { DialogResult = DialogResult.OK; Close(); }
                else if (press == "secondary") { DialogResult = DialogResult.Cancel; Close(); }
            }
        }

        protected override void OnKeyDown(KeyEventArgs e)
        {
            base.OnKeyDown(e);
            if (e.KeyCode == Keys.Escape)
            {
                DialogResult = DialogResult.Cancel;
                Close();
            }
            else if (e.KeyCode == Keys.Enter)
            {
                DialogResult = DialogResult.OK;
                Close();
            }
        }

        public static bool Confirm(IWin32Window owner, string title, string message, DialogTone tone, string primaryText, string secondaryText)
        {
            using (MessageDialog dlg = new MessageDialog(title, message, tone, primaryText, secondaryText))
            {
                return dlg.ShowDialog(owner) == DialogResult.OK;
            }
        }

        public static void Tell(IWin32Window owner, string title, string message, DialogTone tone)
        {
            using (MessageDialog dlg = new MessageDialog(title, message, tone, "Done", null))
            {
                dlg.ShowDialog(owner);
            }
        }
    }

    public sealed class ApplyDialog : Form
    {
        private enum Phase
        {
            Review,
            Progress,
            Complete
        }

        private sealed class ReviewRow
        {
            public string Title;
            public string Badge;
            public Color Dot;
            public Color BadgeFg;
            public Color BadgeBg;
        }

        private sealed class LogLine
        {
            public string Text;
            public int Kind;
        }

        private const float W = 724f;
        private const float H = 672f;
        private const float RowH = 27f;

        private readonly MainForm _host;
        private readonly PlanRequest _request;
        private readonly List<ReviewRow> _rows = new List<ReviewRow>();
        private readonly List<LogLine> _log = new List<LogLine>();
        private Phase _phase = Phase.Review;
        private bool _createRestorePoint;
        private bool _running;
        private PlanResult _result;
        private int _percent;
        private float _shownPercent;
        private float _sheen;
        private string _phaseText = "Preparing your plan…";
        private float _spinAngle;
        private Timer _spinTimer;

        private RectangleF _closeRect;
        private RectangleF _statsRect;
        private RectangleF _listRect;
        private RectangleF _optionRect;
        private RectangleF _reviewPrimary;
        private RectangleF _reviewCancel;
        private RectangleF _progressCard;
        private RectangleF _progressLog;
        private RectangleF _completeStats;
        private RectangleF _completeLog;
        private RectangleF _doneRect;
        private RectangleF _openFolderRect;
        private RectangleF _saveLogRect;

        private float _listScroll;
        private float _maxListScroll;
        private float _logScroll;
        private float _maxLogScroll;
        private bool _logFollow = true;
        private RectangleF _listThumb;
        private RectangleF _listTrack;
        private RectangleF _logThumb;
        private RectangleF _logTrack;
        private bool _thumbHoverList;
        private bool _thumbHoverLog;
        private bool _dragList;
        private bool _dragLog;
        private float _dragGrab;
        private string _hoverId = "";
        private string _pressId = "";

        public PlanResult Result { get { return _result; } }

        public ApplyDialog(MainForm host, PlanRequest request)
        {
            _host = host;
            _request = request;

            FormBorderStyle = FormBorderStyle.None;
            ShowInTaskbar = false;
            StartPosition = FormStartPosition.CenterParent;
            KeyPreview = true;
            DoubleBuffered = true;
            BackColor = Ui.Bg;
            AutoScaleMode = AutoScaleMode.None;
            MinimizeBox = false;
            MaximizeBox = false;
            Text = "Review and apply";

            BuildRows();
            ClientSize = new Size(Ui.I(W), Ui.I(H));
            using (Graphics g = Graphics.FromHwnd(IntPtr.Zero)) ComputeLayout(g);
            _spinTimer = new Timer();
            _spinTimer.Interval = 30;
            _spinTimer.Tick += delegate
            {
                _spinAngle = (_spinAngle + 22f) % 360f;
                _shownPercent += (_percent - _shownPercent) * 0.18f;
                if (Math.Abs(_percent - _shownPercent) < 0.15f) _shownPercent = _percent;
                _sheen += 0.032f;
                if (_sheen > 1f) _sheen = 0f;
                Invalidate();
            };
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

        protected override void OnResize(EventArgs e)
        {
            base.OnResize(e);
            Ui.SetRoundRegion(this, 16f);
        }

        private void BuildRows()
        {
            HashSet<string> tweakSet = new HashSet<string>(_request.TweakIds, StringComparer.OrdinalIgnoreCase);
            HashSet<string> appSet = new HashSet<string>(_request.AppIds, StringComparer.OrdinalIgnoreCase);
            foreach (TweakDef t in Catalog.Tweaks)
            {
                if (!tweakSet.Contains(t.Id)) continue;
                ReviewRow row = new ReviewRow();
                row.Title = t.Title;
                row.Dot = t.Group == "privacy" ? Ui.Blue : (t.Group == "gaming" ? Ui.Rose : Ui.Amber);
                if (t.Risk == TweakRisk.Advanced) { row.Badge = "Advanced"; row.BadgeFg = Ui.Amber; row.BadgeBg = Ui.A(Ui.Amber, 20); }
                else if (t.Risk == TweakRisk.Optional) { row.Badge = "Optional"; row.BadgeFg = Ui.Blue; row.BadgeBg = Ui.A(Ui.Blue, 20); }
                else { row.Badge = ""; }
                _rows.Add(row);
            }
            foreach (AppDef a in Catalog.Apps)
            {
                if (!appSet.Contains(a.Id)) continue;
                ReviewRow row = new ReviewRow();
                row.Title = "Uninstall  ·  " + a.Title;
                row.Badge = "App removal";
                row.Dot = Ui.Violet;
                row.BadgeFg = Ui.Violet;
                row.BadgeBg = Ui.A(Ui.Violet, 20);
                _rows.Add(row);
            }
        }

        private void ComputeLayout(Graphics g)
        {
            _closeRect = new RectangleF(W - 28f - 34f, 16f, 34f, 34f);
            _statsRect = new RectangleF(28f, 92f, W - 56f, 56f);
            _listRect = new RectangleF(28f, 160f, W - 56f, 360f);
            _optionRect = new RectangleF(28f, 530f, W - 56f, 46f);

            int total = _rows.Count;
            string primaryLabel = "Apply " + total + (total == 1 ? " change" : " changes");
            Font bf = Ui.F(FontKind.Semi, 12.4f);
            float pw = Math.Max(150f, Ui.TW(g, primaryLabel, bf) + 38f);
            _reviewPrimary = new RectangleF(W - 28f - pw, 602f, pw, 40f);
            _reviewCancel = new RectangleF(_reviewPrimary.X - 10f - 92f, 602f, 92f, 40f);

            _progressCard = new RectangleF(28f, 96f, W - 56f, 82f);
            _progressLog = new RectangleF(28f, 192f, W - 56f, H - 192f - 30f);
            _completeStats = new RectangleF(28f, 94f, W - 56f, 64f);
            _completeLog = new RectangleF(28f, 174f, W - 56f, 406f);
            _doneRect = new RectangleF(W - 28f - 96f, 606f, 96f, 40f);
            string ot = "Open backups folder";
            float ow = Math.Max(162f, Ui.TW(g, ot, Ui.F(FontKind.Semi, 12.2f)) + 34f);
            _openFolderRect = new RectangleF(_doneRect.X - 10f - ow, 606f, ow, 40f);
            _saveLogRect = new RectangleF(28f, 606f, 112f, 40f);
        }

        protected override void OnShown(EventArgs e)
        {
            base.OnShown(e);
            DialogChrome.FadeIn(this, 10);
        }

        protected override void OnFormClosing(FormClosingEventArgs e)
        {
            if (_running)
            {
                e.Cancel = true;
                return;
            }
            if (_spinTimer != null) _spinTimer.Stop();
            base.OnFormClosing(e);
        }

        private void StartApply()
        {
            if (_running) return;
            _running = true;
            _phase = Phase.Progress;
            _percent = 0;
            _shownPercent = 0f;
            _sheen = 0f;
            _phaseText = "Preparing your plan…";
            _log.Clear();
            _logScroll = 0f;
            _logFollow = true;
            _request.CreateRestorePoint = _createRestorePoint;
            _hoverId = "";
            _pressId = "";
            _spinTimer.Start();
            Invalidate();
            RunApplyAsync();
        }

        private async void RunApplyAsync()
        {
            Progress<ApplyProgress> progress = new Progress<ApplyProgress>(OnApplyProgress);
            PlanResult result = null;
            Exception error = null;
            try
            {
                PlanRequest req = _request;
                result = await Task.Run(delegate { return TweakEngine.ApplyPlan(req, progress); });
            }
            catch (Exception ex)
            {
                error = ex;
            }
            if (IsDisposed) return;
            if (_spinTimer != null) _spinTimer.Stop();
            if (result == null)
            {
                result = new PlanResult();
                result.Failures = 1;
                result.Errors.Add(error != null ? error.Message : "The plan could not be completed.");
            }
            _result = result;
            if (error != null) AddLog(3, "Unexpected error: " + error.Message);
            _running = false;
            _percent = 100;
            _shownPercent = 100f;
            _phase = Phase.Complete;
            _logFollow = true;
            _logScroll = float.MaxValue;
            _hoverId = "";
            _pressId = "";
            Invalidate();
        }

        private void OnApplyProgress(ApplyProgress p)
        {
            if (IsDisposed || p == null) return;
            if (_phase != Phase.Progress) return;
            _percent = Math.Max(0, Math.Min(100, p.Percent));
            if (!string.IsNullOrEmpty(p.Phase)) _phaseText = p.Phase;
            if (!string.IsNullOrEmpty(p.LogLine)) AddLog(p.LogKind, p.LogLine);
            Invalidate();
        }

        private void AddLog(int kind, string text)
        {
            LogLine line = new LogLine();
            line.Kind = kind;
            line.Text = text;
            _log.Add(line);
            if (_log.Count > 600) _log.RemoveAt(0);
            if (_logFollow) _logScroll = float.MaxValue;
        }

        private Color KindColor(int kind)
        {
            if (kind == 1) return Ui.Accent;
            if (kind == 2) return Ui.Amber;
            if (kind == 3) return Ui.Red;
            return Ui.TextSoft;
        }

        private string CompleteSubtitle(PlanResult r)
        {
            if (r == null) return "";
            List<string> parts = new List<string>();
            int tweaks = r.Tweaks.Count;
            if (tweaks > 0)
            {
                parts.Add(r.AppliedTweaks + " of " + tweaks + (tweaks == 1 ? " tweak applied" : " tweaks applied"));
                if (r.SkippedTweaks > 0) parts.Add(r.SkippedTweaks + " skipped");
                if (r.FailedTweaks > 0) parts.Add(r.FailedTweaks + " failed");
            }
            if (r.Apps.Count > 0) parts.Add(PageDraw.Plural(r.RemovedApps, "app removed", "apps removed"));
            if (r.BackupSaved) parts.Add("backup saved");
            if (parts.Count == 0) return "Nothing needed to be changed.";
            return string.Join("  ·  ", parts.ToArray());
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.PixelOffsetMode = PixelOffsetMode.HighQuality;
            g.TextRenderingHint = System.Drawing.Text.TextRenderingHint.ClearTypeGridFit;
            g.Clear(Ui.Bg);
            g.ScaleTransform(Ui.Scale, Ui.Scale);

            Ui.FillRound(g, 0f, 0f, W, H, 16f, Color.FromArgb(12, 17, 25));
            Ui.StrokeRound(g, 0.5f, 0.5f, W - 1f, H - 1f, 16f, Ui.BorderStrong, 1f);

            string eyebrow, title, subtitle;
            Color eyebrowColor = Ui.Accent;
            if (_phase == Phase.Review)
            {
                eyebrow = "FINAL REVIEW";
                title = "Ready to apply?";
                subtitle = "Check the list, then apply. Every system change is recorded in a local backup first.";
            }
            else if (_phase == Phase.Progress)
            {
                eyebrow = "WORKING";
                title = "Applying your plan";
                subtitle = "Keep this window open. Applying changes usually takes under a minute.";
            }
            else
            {
                PlanResult r = _result;
                bool issues = r != null && r.Failures > 0;
                bool notes = r != null && r.Warnings > 0;
                eyebrow = issues ? "FINISHED WITH ISSUES" : "COMPLETE";
                eyebrowColor = issues ? Ui.Amber : Ui.Accent;
                title = issues ? "Plan finished with issues" : (notes ? "Plan finished with notes" : "Your PC is trimmed");
                subtitle = CompleteSubtitle(r);
            }
            Ui.Label(g, eyebrow, Ui.F(FontKind.Semi, 9.8f), eyebrowColor, 28f, 20f);
            Font titleFont = Ui.F(FontKind.Semi, 21f);
            Ui.Label(g, Ui.Ellipsize(g, title, titleFont, W - 28f - 70f - 28f), titleFont, Ui.Text, 28f, 35f);
            Ui.Label(g, Ui.Ellipsize(g, subtitle, Ui.F(FontKind.Regular, 11.8f), W - 28f - 70f - 28f), Ui.F(FontKind.Regular, 11.8f), Ui.TextSoft, 28f, 66f);

            if (_phase == Phase.Complete)
            {
                PlanResult r = _result;
                bool issues = r != null && r.Failures > 0;
                Color cc = issues ? Ui.Amber : Ui.Accent;
                float cx = W - 28f - 20f;
                float cy = 46f;
                Ui.FillCircle(g, cx, cy, 18f, Ui.A(cc, 26));
                Icons.Draw(g, issues ? "warn" : "check", new RectangleF(cx - 10f, cy - 10f, 20f, 20f), cc);
            }

            if (_phase == Phase.Review) PaintReview(g);
            else if (_phase == Phase.Progress) PaintProgress(g);
            else PaintComplete(g);

            PaintClose(g);
        }

        private void PaintClose(Graphics g)
        {
            bool active = _phase != Phase.Progress;
            bool hover = active && _hoverId == "close";
            bool press = active && _pressId == "close";
            if (hover)
            {
                Ui.FillRound(g, _closeRect.X, _closeRect.Y, _closeRect.Width, _closeRect.Height, 9f, press ? Color.FromArgb(193, 56, 62) : Color.FromArgb(229, 72, 77));
            }
            Color fg = !active ? Color.FromArgb(64, 79, 98) : (hover ? Color.White : Ui.TextMuted);
            float cx = _closeRect.X + _closeRect.Width / 2f;
            float cy = _closeRect.Y + _closeRect.Height / 2f;
            using (Pen p = new Pen(fg, 1.4f))
            {
                p.StartCap = LineCap.Round; p.EndCap = LineCap.Round;
                g.DrawLine(p, cx - 4.5f, cy - 4.5f, cx + 4.5f, cy + 4.5f);
                g.DrawLine(p, cx + 4.5f, cy - 4.5f, cx - 4.5f, cy + 4.5f);
            }
        }

        private void PaintStatsStrip(Graphics g, RectangleF r, string[] labels, string[] values, Color[] valueColors, Font valueFont)
        {
            Ui.FillRound(g, r, 12f, Ui.Card);
            Ui.StrokeRound(g, r, 12f, Ui.Border, 1f);
            float colW = r.Width / 3f;
            for (int i = 0; i < 3; i++)
            {
                float x = r.X + i * colW + 18f;
                Ui.Label(g, labels[i], Ui.F(FontKind.Regular, 10.2f), Ui.TextMuted, x, r.Y + 11f);
                Ui.Label(g, Ui.Ellipsize(g, values[i], valueFont, colW - 36f), valueFont, valueColors[i], x, r.Y + 29f);
                if (i > 0)
                {
                    using (Pen p = new Pen(Color.FromArgb(25, 37, 52), 1f)) g.DrawLine(p, r.X + i * colW, r.Y + 12f, r.X + i * colW, r.Bottom - 12f);
                }
            }
        }

        private void PaintReview(Graphics g)
        {
            string[] labels = new string[] { "System tweaks", "Apps to remove", "Local backup" };
            string[] values = new string[] { _request.TweakIds.Count.ToString(), _request.AppIds.Count.ToString(), "Automatic" };
            Color[] colors = new Color[] { Ui.Text, Ui.Violet, Ui.Green };
            PaintStatsStrip(g, _statsRect, labels, values, colors, Ui.F(FontKind.Semi, 15.5f));

            // list card
            RectangleF lr = _listRect;
            Ui.FillRound(g, lr, 13f, Ui.CardDeep);
            Ui.StrokeRound(g, lr, 13f, Ui.Border, 1f);
            Ui.Label(g, "WHAT WILL CHANGE", Ui.F(FontKind.Semi, 9.6f), Ui.TextMuted, lr.X + 18f, lr.Y + 13f);
            Ui.TextCenterXRight(g, PageDraw.Plural(_rows.Count, "item", "items"), Ui.F(FontKind.Regular, 10.2f), Ui.TextMuted, lr.Right - 16f, lr.Y + 12f);
            using (Pen line = new Pen(Color.FromArgb(23, 34, 48), 1f)) g.DrawLine(line, lr.X + 1f, lr.Y + 34f, lr.Right - 1f, lr.Y + 34f);

            RectangleF view = new RectangleF(lr.X + 1f, lr.Y + 36f, lr.Width - 2f, lr.Height - 38f);
            UpdateListMetrics(view);
            GraphicsState st = g.Save();
            g.SetClip(view, CombineMode.Intersect);
            if (_rows.Count == 0)
            {
                Ui.TextLeftMiddle(g, "Nothing is queued.", Ui.F(FontKind.Regular, 11.5f), Ui.TextMuted, lr.X + 20f, view.Y + 30f);
            }
            else
            {
                Font tf = Ui.F(FontKind.Regular, 11.7f);
                Font bf = Ui.F(FontKind.Semi, 9.1f);
                float baseY = view.Y + 2f - _listScroll * RowH;
                for (int i = 0; i < _rows.Count; i++)
                {
                    float rowY = baseY + i * RowH;
                    if (rowY + RowH < view.Y - 2f) continue;
                    if (rowY > view.Bottom + 2f) break;
                    ReviewRow row = _rows[i];
                    Ui.FillCircle(g, lr.X + 24f, rowY + RowH / 2f, 3.6f, row.Dot);
                    float badgeW = 0f;
                    if (!string.IsNullOrEmpty(row.Badge)) badgeW = Ui.PillWidth(g, row.Badge, bf, 8f);
                    float titleX = lr.X + 38f;
                    float titleMax = lr.Right - 24f - badgeW - (badgeW > 0f ? 10f : 0f) - titleX;
                    Ui.TextLeftMiddle(g, Ui.Ellipsize(g, row.Title, tf, titleMax), tf, Ui.Text, titleX, rowY + RowH / 2f);
                    if (badgeW > 0f)
                    {
                        Ui.Pill(g, row.Badge, bf, lr.Right - 24f - badgeW, rowY + (RowH - 19f) / 2f, row.BadgeBg, row.BadgeFg, 19f, 8f);
                    }
                    if (i < _rows.Count - 1)
                    {
                        using (Pen line = new Pen(Color.FromArgb(20, 30, 43), 1f)) g.DrawLine(line, titleX, rowY + RowH, lr.Right - 24f, rowY + RowH);
                    }
                }
            }
            g.Restore(st);
            if (_maxListScroll > 0f)
            {
                Ui.FillRound(g, _listThumb.X, _listThumb.Y, _listThumb.Width, _listThumb.Height, 2.5f,
                    Color.FromArgb((_dragList || _thumbHoverList) ? 130 : 64, 178, 196, 220));
            }

            // restore point option
            RectangleF or = _optionRect;
            if (_hoverId == "option") Ui.FillRound(g, or.X, or.Y, or.Width, or.Height, 10f, Color.FromArgb(5, 255, 255, 255));
            Ui.Checkbox(g, or.X + 8f, or.Y + 13f, 20f, _createRestorePoint, _hoverId == "option");
            Ui.Label(g, "Create a System Restore point first", Ui.F(FontKind.Semi, 12f), Ui.Text, or.X + 40f, or.Y + 8f);
            Ui.Label(g, "Optional. May take a minute. Skipped automatically when System Protection is off.", Ui.F(FontKind.Regular, 10.5f), Ui.TextMuted, or.X + 40f, or.Y + 26f);

            using (Pen line = new Pen(Color.FromArgb(23, 34, 48), 1f)) g.DrawLine(line, 28f, 588f, W - 28f, 588f);
            Font note = Ui.F(FontKind.Regular, 10.2f);
            float noteMax = _reviewCancel.X - 18f - 28f;
            Ui.TextLeftMiddle(g, Ui.Ellipsize(g, "A backup of every system change is saved locally before anything is applied.", note, noteMax), note, Ui.TextMuted, 28f, 622f);

            Font bf2 = Ui.F(FontKind.Semi, 12.3f);
            int total = _rows.Count;
            string primaryLabel = "Apply " + total + (total == 1 ? " change" : " changes");
            Ui.DrawButton(g, _reviewPrimary, primaryLabel, bf2, ButtonStyle.Primary, _hoverId == "primary", _pressId == "primary", true);
            Ui.DrawButton(g, _reviewCancel, "Cancel", bf2, ButtonStyle.Secondary, _hoverId == "secondary", _pressId == "secondary", true);
        }

        private void UpdateListMetrics(RectangleF view)
        {
            float contentH = _rows.Count * RowH + 4f;
            _maxListScroll = Math.Max(0f, (contentH - view.Height) / RowH);
            if (_listScroll < 0f) _listScroll = 0f;
            if (_listScroll > _maxListScroll) _listScroll = _maxListScroll;
            _listTrack = new RectangleF(_listRect.Right - 13f, view.Y + 2f, 5f, view.Height - 6f);
            if (_maxListScroll <= 0f) { _listThumb = RectangleF.Empty; return; }
            float visibleRows = view.Height / RowH;
            float ratio = Math.Min(1f, visibleRows / (float)_rows.Count);
            float thumbH = Math.Max(30f, _listTrack.Height * ratio);
            float y = _listTrack.Y + (_listTrack.Height - thumbH) * (_listScroll / _maxListScroll);
            _listThumb = new RectangleF(_listTrack.X, y, _listTrack.Width, thumbH);
        }

        private void PaintProgress(Graphics g)
        {
            RectangleF c = _progressCard;
            Ui.FillRound(g, c, 13f, Ui.Card);
            Ui.StrokeRound(g, c, 13f, Ui.Border, 1f);
            int shown = (int)Math.Round(_shownPercent);
            Ui.Label(g, shown + "%", Ui.F(FontKind.Semi, 25f), Ui.Text, c.X + 20f, c.Y + 13f);
            float tx = c.X + 118f;
            float textMax = c.Right - 54f - tx;
            Ui.TextLeftMiddle(g, Ui.Ellipsize(g, _phaseText, Ui.F(FontKind.Semi, 12.3f), textMax), Ui.F(FontKind.Semi, 12.3f), Ui.Text, tx, c.Y + 32f);
            Ui.TextLeftMiddle(g, "Progress is saved only after the backup step finishes.", Ui.F(FontKind.Regular, 10.4f), Ui.TextMuted, tx, c.Y + 50f);
            Ui.Spinner(g, c.Right - 34f, c.Y + 36f, 10f, _spinAngle, Ui.Accent, 2.4f);
            float trackX = c.X + 20f, trackW = c.Width - 40f, trackY = c.Y + 63f;
            Ui.FillRound(g, trackX, trackY, trackW, 6f, 3f, Color.FromArgb(14, 255, 255, 255));
            float pct = Math.Max(0f, Math.Min(1f, _shownPercent / 100f));
            if (pct > 0f)
            {
                float fw = Math.Max(6f, trackW * pct);
                Ui.FillRound(g, trackX, trackY, fw, 6f, 3f, Ui.Accent);
                GraphicsState sh = g.Save();
                using (GraphicsPath clip = Ui.RoundPath(trackX, trackY, fw, 6f, 3f))
                {
                    g.SetClip(clip, CombineMode.Intersect);
                    float bandW = 52f;
                    float bx = trackX + _sheen * (fw + bandW) - bandW;
                    RectangleF bandRect = new RectangleF(bx, trackY - 2f, bandW, 10f);
                    using (LinearGradientBrush lb = new LinearGradientBrush(bandRect, Color.FromArgb(0, 255, 255, 255), Color.FromArgb(0, 255, 255, 255), 0f))
                    {
                        ColorBlend blend = new ColorBlend(3);
                        blend.Colors = new Color[] { Color.FromArgb(0, 255, 255, 255), Color.FromArgb(120, 255, 255, 255), Color.FromArgb(0, 255, 255, 255) };
                        blend.Positions = new float[] { 0f, 0.5f, 1f };
                        lb.InterpolationColors = blend;
                        g.FillRectangle(lb, bandRect);
                    }
                }
                g.Restore(sh);
                float hx = trackX + fw;
                Ui.FillCircle(g, hx, trackY + 3f, 6f, Ui.A(Ui.Accent, 44));
                Ui.FillCircle(g, hx, trackY + 3f, 3f, Color.FromArgb(240, 255, 255));
            }
            PaintLog(g, _progressLog);
        }

        private void PaintComplete(Graphics g)
        {
            PlanResult r = _result ?? new PlanResult();
            string tweaksValue = r.AppliedTweaks + " of " + r.Tweaks.Count;
            int attention = r.Warnings + r.Failures;
            string[] labels = new string[] { "Tweaks applied", "Apps removed", "Needs attention" };
            string[] values = new string[] { tweaksValue, r.RemovedApps.ToString(), attention == 0 ? "None" : attention.ToString() };
            Color[] colors = new Color[] { Ui.Accent, Ui.Violet, attention > 0 ? Ui.Amber : Ui.Green };
            PaintStatsStrip(g, _completeStats, labels, values, colors, Ui.F(FontKind.Semi, 15.5f));

            PaintLog(g, _completeLog);

            using (Pen line = new Pen(Color.FromArgb(23, 34, 48), 1f)) g.DrawLine(line, 28f, 594f, W - 28f, 594f);
            Font bf = Ui.F(FontKind.Semi, 12.3f);
            if (_log.Count > 0)
            {
                Ui.DrawButton(g, _saveLogRect, "Save log", bf, ButtonStyle.Ghost, _hoverId == "savelog", _pressId == "savelog", true);
            }
            if (r.BackupSaved)
            {
                Ui.DrawButton(g, _openFolderRect, "Open backups folder", bf, ButtonStyle.Secondary, _hoverId == "secondary", _pressId == "secondary", true);
            }
            Ui.DrawButton(g, _doneRect, "Done", bf, ButtonStyle.Primary, _hoverId == "primary", _pressId == "primary", true);
        }

        private string BuildLogText()
        {
            StringBuilder sb = new StringBuilder();
            sb.AppendLine("Lumen Debloat apply log");
            sb.AppendLine("Saved: " + DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss"));
            sb.AppendLine("Plan: " + (_request.PresetLabel ?? "Custom"));
            sb.AppendLine("Tweaks selected: " + _request.TweakIds.Count + "  ·  Apps selected: " + _request.AppIds.Count);
            sb.AppendLine();
            for (int i = 0; i < _log.Count; i++)
            {
                LogLine l = _log[i];
                string tag = l.Kind == 1 ? "OK" : (l.Kind == 2 ? "WARN" : (l.Kind == 3 ? "ERROR" : "INFO"));
                sb.AppendLine("[" + tag + "] " + l.Text);
            }
            return sb.ToString();
        }

        private void SaveLog()
        {
            try
            {
                Directory.CreateDirectory(AppPaths.ReportsDir);
                string path = Path.Combine(AppPaths.ReportsDir, "apply-log-" + DateTime.Now.ToString("yyyyMMdd-HHmmss") + ".txt");
                File.WriteAllText(path, BuildLogText(), new UTF8Encoding(false));
                ActivityLog.Write("TOOLS", "Saved apply log: " + path);
                MessageDialog.Tell(this, "Apply log saved", "Saved to:\n" + path + "\n\nIt stays on this PC.", DialogTone.Success);
            }
            catch (Exception ex)
            {
                MessageDialog.Tell(this, "Could not save the log", ex.Message, DialogTone.Danger);
            }
        }

        private void PaintLog(Graphics g, RectangleF lr)
        {
            Ui.FillRound(g, lr, 13f, Ui.CardDeep);
            Ui.StrokeRound(g, lr, 13f, Ui.Border, 1f);
            Ui.Label(g, "ACTIVITY", Ui.F(FontKind.Semi, 9.6f), Ui.TextMuted, lr.X + 18f, lr.Y + 13f);
            Ui.TextCenterXRight(g, PageDraw.Plural(_log.Count, "line", "lines"), Ui.F(FontKind.Regular, 10.2f), Ui.TextMuted, lr.Right - 16f, lr.Y + 12f);
            using (Pen line = new Pen(Color.FromArgb(23, 34, 48), 1f)) g.DrawLine(line, lr.X + 1f, lr.Y + 34f, lr.Right - 1f, lr.Y + 34f);

            RectangleF view = new RectangleF(lr.X + 1f, lr.Y + 36f, lr.Width - 2f, lr.Height - 44f);
            const float lineH = 22f;
            float contentH = _log.Count * lineH + 4f;
            _maxLogScroll = Math.Max(0f, (contentH - view.Height) / lineH);
            if (_logFollow) _logScroll = _maxLogScroll;
            if (_logScroll < 0f) _logScroll = 0f;
            if (_logScroll > _maxLogScroll) _logScroll = _maxLogScroll;
            _logTrack = new RectangleF(lr.Right - 13f, view.Y + 2f, 5f, view.Height - 6f);
            if (_maxLogScroll <= 0f) _logThumb = RectangleF.Empty;
            else
            {
                float ratio = Math.Min(1f, (view.Height / lineH) / (float)Math.Max(1, _log.Count));
                float thumbH = Math.Max(30f, _logTrack.Height * ratio);
                float y = _logTrack.Y + (_logTrack.Height - thumbH) * (_logScroll / _maxLogScroll);
                _logThumb = new RectangleF(_logTrack.X, y, _logTrack.Width, thumbH);
            }

            GraphicsState st = g.Save();
            g.SetClip(view, CombineMode.Intersect);
            if (_log.Count == 0)
            {
                Ui.TextLeftMiddle(g, "Waiting for the first step…", Ui.F(FontKind.Regular, 11.2f), Ui.TextMuted, lr.X + 20f, view.Y + 20f);
            }
            else
            {
                Font lf = Ui.F(FontKind.Mono, 11.2f);
                float baseY = view.Y + 2f - _logScroll * lineH;
                for (int i = 0; i < _log.Count; i++)
                {
                    float rowY = baseY + i * lineH;
                    if (rowY + lineH < view.Y - 2f) continue;
                    if (rowY > view.Bottom + 2f) break;
                    LogLine entry = _log[i];
                    Color kc = KindColor(entry.Kind);
                    Ui.FillCircle(g, lr.X + 20f, rowY + lineH / 2f, 3.2f, kc);
                    Color tc = entry.Kind == 0 ? Ui.TextSoft : kc;
                    Ui.TextLeftMiddle(g, Ui.Ellipsize(g, entry.Text, lf, lr.Right - 34f - (lr.X + 32f)), lf, tc, lr.X + 32f, rowY + lineH / 2f);
                }
            }
            g.Restore(st);
            if (_logThumb.Height > 0f)
            {
                Ui.FillRound(g, _logThumb.X, _logThumb.Y, _logThumb.Width, _logThumb.Height, 2.5f,
                    Color.FromArgb((_dragLog || _thumbHoverLog) ? 130 : 64, 178, 196, 220));
            }
        }

        private RectangleF ActiveListRect { get { return _listRect; } }
        private RectangleF ActiveLogRect { get { return _phase == Phase.Progress ? _progressLog : _completeLog; } }

        private RectangleF ActiveLogThumb { get { return _logThumb; } }

        private void UpdateHover(PointF p, bool dragging)
        {
            string old = _hoverId;
            _hoverId = "";
            if (!dragging)
            {
                if (_phase == Phase.Review)
                {
                    if (_closeRect.Contains(p)) _hoverId = "close";
                    else if (_reviewPrimary.Contains(p)) _hoverId = "primary";
                    else if (_reviewCancel.Contains(p)) _hoverId = "secondary";
                    else if (_optionRect.Contains(p)) _hoverId = "option";
                }
                else if (_phase == Phase.Complete)
                {
                    if (_closeRect.Contains(p)) _hoverId = "close";
                    else if (_doneRect.Contains(p)) _hoverId = "primary";
                    else if (_log.Count > 0 && _saveLogRect.Contains(p)) _hoverId = "savelog";
                    else if (_result != null && _result.BackupSaved && _openFolderRect.Contains(p)) _hoverId = "secondary";
                }
            }
            bool overThumb = false;
            bool overTrack = false;
            if (_phase == Phase.Review)
            {
                if (_listThumb.Width > 0f && _listThumb.Contains(p)) overThumb = true;
                else if (_listThumb.Width > 0f && TrackHit(_listTrack, p)) overTrack = true;
            }
            else
            {
                RectangleF log = ActiveLogRect;
                if (log.Contains(p))
                {
                    if (_logThumb.Width > 0f && _logThumb.Contains(p)) overThumb = true;
                    else if (_logThumb.Width > 0f && TrackHit(_logTrack, p)) overTrack = true;
                }
            }
            _thumbHoverList = _phase == Phase.Review && overThumb;
            _thumbHoverLog = _phase != Phase.Review && overThumb;
            bool hand = _hoverId != "" || overThumb || overTrack;
            Cursor = hand ? Cursors.Hand : Cursors.Default;
            if (old != _hoverId) Invalidate();
            else if (overThumb || overTrack) Invalidate();
        }

        private static bool TrackHit(RectangleF track, PointF p)
        {
            return p.X >= track.X - 6f && p.X <= track.X + track.Width + 8f && p.Y >= track.Y && p.Y <= track.Bottom;
        }

        protected override void OnMouseMove(MouseEventArgs e)
        {
            base.OnMouseMove(e);
            PointF p = new PointF(e.X / Ui.Scale, e.Y / Ui.Scale);
            if (_dragList)
            {
                float trackTop = _listTrack.Y;
                float avail = Math.Max(1f, _listTrack.Height - _listThumb.Height);
                float y = p.Y - _dragGrab - trackTop;
                float ratio = Math.Max(0f, Math.Min(1f, y / avail));
                _listScroll = ratio * _maxListScroll;
                Invalidate();
                return;
            }
            if (_dragLog)
            {
                float trackTop = _logTrack.Y;
                float avail = Math.Max(1f, _logTrack.Height - _logThumb.Height);
                float y = p.Y - _dragGrab - trackTop;
                float ratio = Math.Max(0f, Math.Min(1f, y / avail));
                _logScroll = ratio * _maxLogScroll;
                _logFollow = _logScroll >= _maxLogScroll - 0.01f;
                Invalidate();
                return;
            }
            UpdateHover(p, false);
        }

        protected override void OnMouseLeave(EventArgs e)
        {
            base.OnMouseLeave(e);
            if (_hoverId != "" || _thumbHoverList || _thumbHoverLog)
            {
                _hoverId = "";
                _thumbHoverList = false;
                _thumbHoverLog = false;
                Invalidate();
            }
        }

        protected override void OnMouseDown(MouseEventArgs e)
        {
            base.OnMouseDown(e);
            if (e.Button != MouseButtons.Left) return;
            PointF p = new PointF(e.X / Ui.Scale, e.Y / Ui.Scale);
            UpdateHover(p, false);

            if (_phase == Phase.Review)
            {
                if (_listThumb.Width > 0f && _listThumb.Contains(p))
                {
                    _dragList = true;
                    _dragGrab = p.Y - _listThumb.Y;
                    Capture = true;
                    Invalidate();
                    return;
                }
                if (_listThumb.Width > 0f && TrackHit(_listTrack, p))
                {
                    float ratio = (p.Y - _listTrack.Y - _listThumb.Height / 2f) / Math.Max(1f, _listTrack.Height - _listThumb.Height);
                    _listScroll = Math.Max(0f, Math.Min(1f, ratio)) * _maxListScroll;
                    Invalidate();
                    return;
                }
            }
            else
            {
                RectangleF log = ActiveLogRect;
                if (log.Contains(p) && _logThumb.Width > 0f && _logThumb.Contains(p))
                {
                    _dragLog = true;
                    _dragGrab = p.Y - _logThumb.Y;
                    _logFollow = false;
                    Capture = true;
                    Invalidate();
                    return;
                }
                if (log.Contains(p) && _logThumb.Width > 0f && TrackHit(_logTrack, p))
                {
                    float ratio = (p.Y - _logTrack.Y - _logThumb.Height / 2f) / Math.Max(1f, _logTrack.Height - _logThumb.Height);
                    _logScroll = Math.Max(0f, Math.Min(1f, ratio)) * _maxLogScroll;
                    _logFollow = _logScroll >= _maxLogScroll - 0.01f;
                    Invalidate();
                    return;
                }
            }

            if (_hoverId != "")
            {
                _pressId = _hoverId;
                Invalidate();
                return;
            }
            DialogChrome.DragWindow(this);
        }

        protected override void OnMouseUp(MouseEventArgs e)
        {
            base.OnMouseUp(e);
            if (e.Button != MouseButtons.Left) return;
            if (_dragList || _dragLog)
            {
                _dragList = false;
                _dragLog = false;
                Capture = false;
                Invalidate();
                return;
            }
            if (_pressId == "") return;
            PointF p = new PointF(e.X / Ui.Scale, e.Y / Ui.Scale);
            UpdateHover(p, false);
            string press = _pressId;
            _pressId = "";
            Invalidate();
            if (press != "" && press == _hoverId) ExecuteControl(press);
        }

        private void ExecuteControl(string id)
        {
            if (id == "close")
            {
                if (_phase == Phase.Review) DialogResult = DialogResult.Cancel;
                Close();
            }
            else if (id == "primary")
            {
                if (_phase == Phase.Review) StartApply();
                else if (_phase == Phase.Complete) { DialogResult = DialogResult.OK; Close(); }
            }
            else if (id == "secondary")
            {
                if (_phase == Phase.Review) { DialogResult = DialogResult.Cancel; Close(); }
                else if (_phase == Phase.Complete) { _host.OpenBackupsFolder(); }
            }
            else if (id == "option" && _phase == Phase.Review)
            {
                _createRestorePoint = !_createRestorePoint;
                Invalidate();
            }
            else if (id == "savelog" && _phase == Phase.Complete)
            {
                SaveLog();
            }
        }

        protected override void OnMouseWheel(MouseEventArgs e)
        {
            base.OnMouseWheel(e);
            PointF p = new PointF(e.X / Ui.Scale, e.Y / Ui.Scale);
            float step = -(e.Delta / 120f) * 3f;
            if (_phase == Phase.Review && _maxListScroll > 0f && _listRect.Contains(p))
            {
                _listScroll = Math.Max(0f, Math.Min(_maxListScroll, _listScroll + step));
                Invalidate();
            }
            else if (_phase != Phase.Review && _maxLogScroll > 0f && ActiveLogRect.Contains(p))
            {
                _logScroll = Math.Max(0f, Math.Min(_maxLogScroll, _logScroll + step));
                _logFollow = _logScroll >= _maxLogScroll - 0.001f;
                Invalidate();
            }
        }

        protected override void OnKeyDown(KeyEventArgs e)
        {
            base.OnKeyDown(e);
            if (_phase == Phase.Progress) return;
            if (e.KeyCode == Keys.Escape)
            {
                if (_phase == Phase.Review) DialogResult = DialogResult.Cancel;
                Close();
            }
            else if (e.KeyCode == Keys.Enter)
            {
                if (_phase == Phase.Review) StartApply();
                else { DialogResult = DialogResult.OK; Close(); }
            }
        }
    }

    public sealed class BusyDialog : Form
    {
        private const float W = 480f;
        private const float H = 176f;
        private readonly string _title;
        private readonly string _message;
        private bool _allowClose;
        private Exception _error;
        private Timer _timer;
        private float _angle;
        private float _barOffset;

        public Action Work;

        public Exception Error { get { return _error; } }

        public BusyDialog(string title, string message)
        {
            _title = title ?? "";
            _message = message ?? "";
            FormBorderStyle = FormBorderStyle.None;
            ShowInTaskbar = false;
            StartPosition = FormStartPosition.CenterParent;
            KeyPreview = true;
            DoubleBuffered = true;
            BackColor = Ui.Bg;
            AutoScaleMode = AutoScaleMode.None;
            MinimizeBox = false;
            MaximizeBox = false;
            Text = _title;
            ClientSize = new Size(Ui.I(W), Ui.I(H));
            _timer = new Timer();
            _timer.Interval = 30;
            _timer.Tick += delegate
            {
                _angle = (_angle + 18f) % 360f;
                _barOffset += 0.014f;
                if (_barOffset > 1f) _barOffset = 0f;
                Invalidate();
            };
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

        protected override void OnResize(EventArgs e)
        {
            base.OnResize(e);
            Ui.SetRoundRegion(this, 16f);
        }

        protected override void OnShown(EventArgs e)
        {
            base.OnShown(e);
            DialogChrome.FadeIn(this, 8);
            _timer.Start();
            Task.Run(delegate
            {
                try
                {
                    if (Work != null) Work();
                }
                catch (Exception ex)
                {
                    _error = ex;
                }
                try
                {
                    if (IsHandleCreated && !IsDisposed)
                    {
                        BeginInvoke(new Action(delegate
                        {
                            _allowClose = true;
                            Close();
                        }));
                    }
                }
                catch { }
            });
        }

        protected override void OnFormClosing(FormClosingEventArgs e)
        {
            if (!_allowClose)
            {
                e.Cancel = true;
                return;
            }
            if (_timer != null) _timer.Stop();
            base.OnFormClosing(e);
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.PixelOffsetMode = PixelOffsetMode.HighQuality;
            g.TextRenderingHint = System.Drawing.Text.TextRenderingHint.ClearTypeGridFit;
            g.Clear(Ui.Bg);
            g.ScaleTransform(Ui.Scale, Ui.Scale);

            Ui.FillRound(g, 0f, 0f, W, H, 16f, Color.FromArgb(15, 21, 31));
            Ui.StrokeRound(g, 0.5f, 0.5f, W - 1f, H - 1f, 16f, Ui.BorderStrong, 1f);

            float textW = W - 56f - 52f;
            string msg = Ui.Wrap(g, _message, Ui.F(FontKind.Regular, 11.6f), textW, 2);
            Ui.Label(g, Ui.Ellipsize(g, _title, Ui.F(FontKind.Semi, 16.5f), textW), Ui.F(FontKind.Semi, 16.5f), Ui.Text, 28f, 26f);
            Ui.Label(g, msg, Ui.F(FontKind.Regular, 11.6f), Ui.TextSoft, 28f, 54f);
            Ui.Spinner(g, W - 56f, 44f, 12f, _angle, Ui.Accent, 2.6f);

            float trackX = 28f, trackW = W - 56f, trackY = H - 36f;
            Ui.FillRound(g, trackX, trackY, trackW, 5f, 2.5f, Color.FromArgb(13, 255, 255, 255));
            float segW = 132f;
            float sx = trackX + (trackW + segW) * _barOffset - segW;
            using (GraphicsPath clip = Ui.RoundPath(trackX, trackY, trackW, 5f, 2.5f))
            {
                GraphicsState st = g.Save();
                g.SetClip(clip, CombineMode.Intersect);
                Ui.FillRound(g, sx, trackY, segW, 5f, 2.5f, Ui.Accent);
                g.Restore(st);
            }
        }

        protected override void OnKeyDown(KeyEventArgs e)
        {
            e.SuppressKeyPress = true;
        }

        protected override void OnMouseDown(MouseEventArgs e)
        {
            base.OnMouseDown(e);
            if (e.Button == MouseButtons.Left) DialogChrome.DragWindow(this);
        }
    }

    public sealed class WhatsNewDialog : Form
    {
        private sealed class Item
        {
            public string Icon;
            public Color Tone;
            public string Title;
            public string Desc;
        }

        private readonly float _w = 640f;
        private readonly float _h;
        private readonly List<Item> _items = new List<Item>();
        private readonly List<float> _itemY = new List<float>();
        private readonly List<float> _itemH = new List<float>();
        private readonly List<string> _wrapped = new List<string>();
        private RectangleF _okRect;
        private RectangleF _closeRect;
        private string _hoverId = "";
        private string _pressId = "";

        public WhatsNewDialog()
        {
            FormBorderStyle = FormBorderStyle.None;
            ShowInTaskbar = false;
            StartPosition = FormStartPosition.CenterParent;
            KeyPreview = true;
            DoubleBuffered = true;
            BackColor = Ui.Bg;
            AutoScaleMode = AutoScaleMode.None;
            MinimizeBox = false;
            MaximizeBox = false;
            Text = "What's new in 1.2";

            _items.Add(NewItem("activity", Ui.Accent, "PC health check on Overview",
                "A live score out of 100 covering restart state, telemetry, Game DVR, GPU scheduling, startup load, disk space and backups, each with a one-click fix."));
            _items.Add(NewItem("search", Ui.Blue, "Command palette with Ctrl+K",
                "Jump to a page, run a tool, toggle a tweak or queue an app from the keyboard. The new Search pill in the title bar opens it too."));
            _items.Add(NewItem("restore", Ui.Amber, "System Restore points list",
                "Backup & restore now lists real Windows restore points, newest first, with a Refresh button that picks up new ones."));
            _items.Add(NewItem("apps", Ui.Violet, "8 new tweaks  ·  61 in total",
                "AutoPlay off, Explorer sync ads off, last-user name hidden, lock screen camera and slides off, Snap Assist off, taskbar search box hidden, USB suspend off and game capture history off."));
            _items.Add(NewItem("trash", Ui.Violet, "3 new removable apps  ·  46 in total",
                "Photos, Camera and Health & Fitness join the removal queue with the same backup-first removal and safe restore."));
            _items.Add(NewItem("cleanup", Ui.Accent, "11 cleanup locations",
                "NVIDIA and AMD shader caches plus the Windows Internet cache are now measured and cleaned; the shader caches stay off by default."));
            _items.Add(NewItem("sparkle", Ui.Green, "Crash guard",
                "If something unexpected happens, Lumen writes the details to the activity log and shows a message instead of closing, and your selection stays intact."));

            _closeRect = new RectangleF(_w - 28f - 34f, 16f, 34f, 34f);
            Font titleFont = Ui.F(FontKind.Semi, 20f);
            Font descFont = Ui.F(FontKind.Regular, 10.9f);
            float textX = 28f + 40f + 12f;
            float descW = _w - 28f - textX;
            using (Graphics g = Graphics.FromHwnd(IntPtr.Zero))
            {
                float y = 100f;
                for (int i = 0; i < _items.Count; i++)
                {
                    Item it = _items[i];
                    string wrapped = Ui.Wrap(g, it.Desc, descFont, descW, 2);
                    _wrapped.Add(wrapped);
                    int lines = string.IsNullOrEmpty(wrapped) ? 0 : wrapped.Split('\n').Length;
                    float ih = 19f + lines * 15.8f + 11f;
                    _itemY.Add(y);
                    _itemH.Add(ih);
                    y += ih;
                }
                _okRect = new RectangleF(_w - 28f - 108f, y + 8f, 108f, 40f);
                _h = _okRect.Bottom + 24f;
            }
            ClientSize = new Size(Ui.I(_w), Ui.I(_h));
        }

        private static Item NewItem(string icon, Color tone, string title, string desc)
        {
            Item it = new Item();
            it.Icon = icon;
            it.Tone = tone;
            it.Title = title;
            it.Desc = desc;
            return it;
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

        protected override void OnResize(EventArgs e)
        {
            base.OnResize(e);
            Ui.SetRoundRegion(this, 16f);
        }

        protected override void OnShown(EventArgs e)
        {
            base.OnShown(e);
            DialogChrome.FadeIn(this, 10);
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.PixelOffsetMode = PixelOffsetMode.HighQuality;
            g.TextRenderingHint = System.Drawing.Text.TextRenderingHint.ClearTypeGridFit;
            g.Clear(Ui.Bg);
            g.ScaleTransform(Ui.Scale, Ui.Scale);

            Ui.FillRound(g, 0f, 0f, _w, _h, 16f, Color.FromArgb(14, 20, 29));
            Ui.StrokeRound(g, 0.5f, 0.5f, _w - 1f, _h - 1f, 16f, Ui.BorderStrong, 1f);

            Ui.Pill(g, "WHAT'S NEW", Ui.F(FontKind.Semi, 9.2f), 28f, 20f, Ui.A(Ui.Accent, 20), Ui.Accent, 22f, 10f);
            Ui.Label(g, "Lumen 1.2", Ui.F(FontKind.Semi, 20f), Ui.Text, 28f, 48f);
            Ui.Label(g, "Everything added since 1.1 — still local-only, reversible and account-free.", Ui.F(FontKind.Regular, 11.4f), Ui.TextSoft, 28f, 75f);

            bool closeHover = _hoverId == "close";
            if (closeHover) Ui.FillRound(g, _closeRect.X, _closeRect.Y, _closeRect.Width, _closeRect.Height, 9f, Color.FromArgb(229, 72, 77));
            Color cf = closeHover ? Color.White : Ui.TextMuted;
            float ccx = _closeRect.X + _closeRect.Width / 2f, ccy = _closeRect.Y + _closeRect.Height / 2f;
            using (Pen p = new Pen(cf, 1.4f))
            {
                p.StartCap = LineCap.Round; p.EndCap = LineCap.Round;
                g.DrawLine(p, ccx - 4.5f, ccy - 4.5f, ccx + 4.5f, ccy + 4.5f);
                g.DrawLine(p, ccx + 4.5f, ccy - 4.5f, ccx - 4.5f, ccy + 4.5f);
            }

            Font tf = Ui.F(FontKind.Semi, 12.2f);
            Font df = Ui.F(FontKind.Regular, 10.9f);
            float textX = 28f + 40f + 12f;
            for (int i = 0; i < _items.Count; i++)
            {
                Item it = _items[i];
                float iy = _itemY[i];
                Ui.FillRound(g, 28f, iy, 40f, 40f, 11f, Ui.A(it.Tone, 22));
                Icons.Draw(g, it.Icon, new RectangleF(28f + 10f, iy + 10f, 20f, 20f), it.Tone);
                Ui.Label(g, it.Title, tf, Ui.Text, textX, iy - 1f);
                Ui.Label(g, _wrapped[i], df, Ui.TextMuted, textX, iy + 20f);
            }

            Font bf = Ui.F(FontKind.Semi, 12.3f);
            Ui.DrawButton(g, _okRect, "Got it", bf, ButtonStyle.Primary, _hoverId == "primary", _pressId == "primary", true);
        }

        private string HitControl(PointF p)
        {
            if (_okRect.Contains(p)) return "primary";
            if (_closeRect.Contains(p)) return "close";
            return "";
        }

        protected override void OnMouseMove(MouseEventArgs e)
        {
            base.OnMouseMove(e);
            PointF p = new PointF(e.X / Ui.Scale, e.Y / Ui.Scale);
            string hit = HitControl(p);
            if (hit != _hoverId)
            {
                _hoverId = hit;
                Cursor = hit != "" ? Cursors.Hand : Cursors.Default;
                Invalidate();
            }
        }

        protected override void OnMouseLeave(EventArgs e)
        {
            base.OnMouseLeave(e);
            if (_hoverId != "") { _hoverId = ""; Invalidate(); }
        }

        protected override void OnMouseDown(MouseEventArgs e)
        {
            base.OnMouseDown(e);
            if (e.Button != MouseButtons.Left) return;
            PointF p = new PointF(e.X / Ui.Scale, e.Y / Ui.Scale);
            string hit = HitControl(p);
            if (hit != "")
            {
                _pressId = hit;
                Invalidate();
                return;
            }
            DialogChrome.DragWindow(this);
        }

        protected override void OnMouseUp(MouseEventArgs e)
        {
            base.OnMouseUp(e);
            if (e.Button != MouseButtons.Left) return;
            PointF p = new PointF(e.X / Ui.Scale, e.Y / Ui.Scale);
            string hit = HitControl(p);
            string press = _pressId;
            _pressId = "";
            Invalidate();
            if (press != "" && hit == press) Close();
        }

        protected override void OnKeyDown(KeyEventArgs e)
        {
            base.OnKeyDown(e);
            if (e.KeyCode == Keys.Escape || e.KeyCode == Keys.Enter)
            {
                DialogResult = DialogResult.OK;
                Close();
            }
        }
    }

    public sealed class PaletteItem
    {
        public string Id = "";
        public string Title = "";
        public string Subtitle = "";
        public string Group = "";
        public string Icon = "sparkle";
        public Color Tone;
        public string Keywords = "";
        public Action Run;
    }

    public sealed class CommandPaletteDialog : Form
    {
        private const float W = 660f;
        private const float H = 478f;
        private const float RowH = 50f;
        private const int MaxRows = 7;
        private const float ListTop = 78f;

        private readonly List<PaletteItem> _all;
        private List<PaletteItem> _shown = new List<PaletteItem>();
        private readonly List<PaletteItem> _findItems = new List<PaletteItem>();
        private readonly RectangleF _boxRect = new RectangleF(18f, 16f, W - 36f, 46f);
        private readonly Timer _caretTimer;
        private string _query = "";
        private int _sel;
        private int _top;
        private bool _caretOn = true;

        public PaletteItem Selected { get; private set; }
        public string Query { get { return _query; } }

        public CommandPaletteDialog(IList<PaletteItem> items)
        {
            _all = new List<PaletteItem>(items ?? new List<PaletteItem>());
            FormBorderStyle = FormBorderStyle.None;
            ShowInTaskbar = false;
            StartPosition = FormStartPosition.CenterParent;
            KeyPreview = true;
            DoubleBuffered = true;
            BackColor = Ui.Bg;
            AutoScaleMode = AutoScaleMode.None;
            MinimizeBox = false;
            MaximizeBox = false;
            Text = "Command palette";

            _caretTimer = new Timer();
            _caretTimer.Interval = 450;
            _caretTimer.Tick += delegate { _caretOn = !_caretOn; Invalidate(); };

            Rebuild();
            ClientSize = new Size(Ui.I(W), Ui.I(H));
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

        protected override void OnResize(EventArgs e)
        {
            base.OnResize(e);
            Ui.SetRoundRegion(this, 16f);
        }

        protected override void OnShown(EventArgs e)
        {
            base.OnShown(e);
            DialogChrome.FadeIn(this, 10);
            _caretTimer.Start();
        }

        protected override void OnFormClosed(FormClosedEventArgs e)
        {
            try { _caretTimer.Stop(); _caretTimer.Dispose(); } catch { }
            base.OnFormClosed(e);
        }

        // ---------- filtering ----------

        private void Rebuild()
        {
            string q = (_query ?? "").Trim();
            List<PaletteItem> starts = new List<PaletteItem>();
            List<PaletteItem> contains = new List<PaletteItem>();
            List<PaletteItem> rest = new List<PaletteItem>();
            if (q.Length == 0)
            {
                rest.AddRange(_all);
            }
            else
            {
                string[] tokens = q.ToLowerInvariant().Split(new char[] { ' ' }, StringSplitOptions.RemoveEmptyEntries);
                foreach (PaletteItem it in _all)
                {
                    string hay = ((it.Title ?? "") + " " + (it.Subtitle ?? "") + " " + (it.Group ?? "") + " " + (it.Keywords ?? "") + " " + (it.Id ?? "")).ToLowerInvariant();
                    bool ok = true;
                    for (int i = 0; i < tokens.Length; i++)
                    {
                        if (hay.IndexOf(tokens[i], StringComparison.Ordinal) < 0) { ok = false; break; }
                    }
                    if (!ok) continue;
                    string title = (it.Title ?? "").ToLowerInvariant();
                    if (title.StartsWith(tokens[0], StringComparison.Ordinal)) starts.Add(it);
                    else if (title.IndexOf(tokens[0], StringComparison.Ordinal) >= 0) contains.Add(it);
                    else rest.Add(it);
                }
                AddFindItems(q, rest);
            }
            _shown = new List<PaletteItem>();
            _shown.AddRange(starts);
            _shown.AddRange(contains);
            _shown.AddRange(rest);
            _sel = 0;
            _top = 0;
            Invalidate();
        }

        private void AddFindItems(string q, List<PaletteItem> list)
        {
            string[] groups = new string[] { "privacy", "performance", "gaming", "apps" };
            string[] labels = new string[] { "Privacy", "Performance", "Gaming", "Apps" };
            string shownQ = q.Length > 44 ? q.Substring(0, 44) + "…" : q;
            for (int i = 0; i < groups.Length; i++)
            {
                PaletteItem f = new PaletteItem();
                f.Id = "find:" + groups[i];
                f.Title = "Search " + labels[i] + " for \u201C" + shownQ + "\u201D";
                f.Subtitle = "Open the " + labels[i] + " page with this search applied";
                f.Group = "Find";
                f.Icon = "search";
                f.Tone = Ui.Blue;
                f.Keywords = "find search filter " + labels[i] + " " + q;
                list.Add(f);
            }
        }

        private void AppendQuery(string text)
        {
            string cur = _query + (text ?? "");
            cur = cur.Replace("\r", " ").Replace("\n", " ").Replace("\t", " ");
            if (cur.Length > 64) cur = cur.Substring(0, 64);
            if (cur == _query) return;
            _query = cur;
            _caretOn = true;
            Rebuild();
        }

        // ---------- selection ----------

        private void EnsureVisible()
        {
            if (_sel < _top) _top = _sel;
            if (_sel >= _top + MaxRows) _top = _sel - MaxRows + 1;
            if (_top < 0) _top = 0;
            int maxTop = Math.Max(0, _shown.Count - MaxRows);
            if (_top > maxTop) _top = maxTop;
        }

        private void SetSel(int idx)
        {
            if (_shown.Count == 0) return;
            if (idx < 0) idx = 0;
            if (idx >= _shown.Count) idx = _shown.Count - 1;
            _sel = idx;
            EnsureVisible();
            Invalidate();
        }

        private void MoveSel(int delta)
        {
            if (_shown.Count == 0) return;
            SetSel(_sel + delta);
        }

        private void ExecuteSelected()
        {
            if (_shown.Count == 0 || _sel < 0 || _sel >= _shown.Count) return;
            Selected = _shown[_sel];
            DialogResult = DialogResult.OK;
            Close();
        }

        private int RowAt(PointF p)
        {
            if (p.X < 8f || p.X > W - 8f) return -1;
            float y = p.Y - ListTop;
            if (y < 0f) return -1;
            int i = (int)(y / RowH);
            if (i < 0 || i >= MaxRows) return -1;
            int idx = _top + i;
            if (idx < 0 || idx >= _shown.Count) return -1;
            return idx;
        }

        // ---------- keyboard ----------

        protected override bool ProcessCmdKey(ref Message msg, Keys keyData)
        {
            Keys k = keyData & Keys.KeyCode;
            bool ctrl = (keyData & Keys.Control) == Keys.Control;
            bool alt = (keyData & Keys.Alt) == Keys.Alt;
            if (k == Keys.Escape && !ctrl && !alt) { Selected = null; DialogResult = DialogResult.Cancel; Close(); return true; }
            if (k == Keys.Enter && !ctrl && !alt) { ExecuteSelected(); return true; }
            if (k == Keys.Down) { MoveSel(1); return true; }
            if (k == Keys.Up) { MoveSel(-1); return true; }
            if (k == Keys.PageDown) { MoveSel(MaxRows); return true; }
            if (k == Keys.PageUp) { MoveSel(-MaxRows); return true; }
            if (k == Keys.Back)
            {
                if (_query.Length > 0)
                {
                    _query = _query.Substring(0, _query.Length - 1);
                    _caretOn = true;
                    Rebuild();
                }
                return true;
            }
            if (k == Keys.V && ctrl && !alt)
            {
                string clip = "";
                try { if (Clipboard.ContainsText()) clip = Clipboard.GetText() ?? ""; } catch { }
                AppendQuery(clip);
                return true;
            }
            if (k == Keys.K && ctrl && !alt) { Selected = null; DialogResult = DialogResult.Cancel; Close(); return true; }
            return base.ProcessCmdKey(ref msg, keyData);
        }

        protected override void OnKeyPress(KeyPressEventArgs e)
        {
            base.OnKeyPress(e);
            char c = e.KeyChar;
            if (c == (char)Keys.Escape || c == '\r' || c == '\n') { e.Handled = true; return; }
            if (char.IsControl(c)) return;
            AppendQuery(c.ToString());
            e.Handled = true;
        }

        // ---------- mouse ----------

        protected override void OnMouseMove(MouseEventArgs e)
        {
            base.OnMouseMove(e);
            PointF p = new PointF(e.X / Ui.Scale, e.Y / Ui.Scale);
            int row = RowAt(p);
            if (row >= 0 && row != _sel)
            {
                _sel = row;
                Cursor = Cursors.Hand;
                Invalidate();
            }
            else
            {
                Cursor = row >= 0 ? Cursors.Hand : Cursors.Default;
            }
        }

        protected override void OnMouseDown(MouseEventArgs e)
        {
            base.OnMouseDown(e);
            if (e.Button != MouseButtons.Left) { DialogChrome.DragWindow(this); return; }
            PointF p = new PointF(e.X / Ui.Scale, e.Y / Ui.Scale);
            int row = RowAt(p);
            if (row >= 0)
            {
                _sel = row;
                ExecuteSelected();
                return;
            }
            if (!_boxRect.Contains(p)) DialogChrome.DragWindow(this);
        }

        protected override void OnMouseWheel(MouseEventArgs e)
        {
            base.OnMouseWheel(e);
            int maxTop = Math.Max(0, _shown.Count - MaxRows);
            if (maxTop <= 0) return;
            int next = _top - Math.Sign(e.Delta);
            if (next < 0) next = 0;
            if (next > maxTop) next = maxTop;
            if (next == _top) return;
            _top = next;
            if (_sel < _top) _sel = _top;
            if (_sel >= _top + MaxRows) _sel = _top + MaxRows - 1;
            if (_sel >= _shown.Count) _sel = _shown.Count - 1;
            Invalidate();
        }

        // ---------- painting ----------

        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.PixelOffsetMode = PixelOffsetMode.HighQuality;
            g.TextRenderingHint = System.Drawing.Text.TextRenderingHint.ClearTypeGridFit;
            g.Clear(Ui.Bg);
            g.ScaleTransform(Ui.Scale, Ui.Scale);

            Ui.FillRound(g, 0f, 0f, W, H, 16f, Color.FromArgb(14, 20, 29));
            Ui.StrokeRound(g, 0.5f, 0.5f, W - 1f, H - 1f, 16f, Ui.BorderStrong, 1f);

            // search box
            Color boxBorder = _query.Length > 0 ? Ui.A(Ui.Accent, 150) : Ui.BorderStrong;
            Ui.FillRound(g, _boxRect.X, _boxRect.Y, _boxRect.Width, _boxRect.Height, 12f, Color.FromArgb(20, 27, 38));
            Ui.StrokeRound(g, _boxRect.X + 0.5f, _boxRect.Y + 0.5f, _boxRect.Width - 1f, _boxRect.Height - 1f, 12f, boxBorder, 1f);
            Icons.Draw(g, "search", new RectangleF(_boxRect.X + 14f, _boxRect.Y + 14f, 18f, 18f), Ui.TextMuted);
            Font qf = Ui.F(FontKind.Regular, 13f);
            float textX = _boxRect.X + 44f;
            float textY = _boxRect.Y + _boxRect.Height / 2f;
            float queryW = _boxRect.Width - 44f - 20f;
            if (_query.Length == 0)
            {
                Ui.TextLeftMiddle(g, Ui.Ellipsize(g, "Type a command, page, tweak, app or tool…", qf, queryW), qf, Ui.TextMuted, textX, textY);
            }
            else
            {
                string shownQuery = Ui.Ellipsize(g, _query, qf, queryW);
                Ui.TextLeftMiddle(g, shownQuery, qf, Ui.Text, textX, textY);
                if (_caretOn)
                {
                    float cw = Ui.TW(g, shownQuery, qf);
                    using (Pen cp = new Pen(Ui.Accent, 1.6f)) g.DrawLine(cp, textX + cw + 1f, textY - 9f, textX + cw + 1f, textY + 9f);
                }
            }

            // results
            int maxTop = Math.Max(0, _shown.Count - MaxRows);
            if (_top > maxTop) _top = maxTop;
            if (_top < 0) _top = 0;

            if (_shown.Count == 0)
            {
                float cy = ListTop + 40f;
                Ui.FillRound(g, W / 2f - 24f, cy, 48f, 48f, 13f, Color.FromArgb(22, 30, 42));
                Icons.Draw(g, "search", new RectangleF(W / 2f - 12f, cy + 12f, 24f, 24f), Ui.TextMuted);
                string q = Ui.Ellipsize(g, _query.Trim(), qf, W - 140f);
                Ui.TextCenter(g, "No commands match \u201C" + q + "\u201D", Ui.F(FontKind.Semi, 12.6f), Ui.TextSoft, W / 2f, cy + 82f);
                Ui.TextCenter(g, "Try a page name, a tweak, an app or an action like \u201Cupdate\u201D.", Ui.F(FontKind.Regular, 10.8f), Ui.TextMuted, W / 2f, cy + 106f);
            }
            else
            {
                Font tf = Ui.F(FontKind.Semi, 12.2f);
                Font sf = Ui.F(FontKind.Regular, 10.2f);
                Font gf = Ui.F(FontKind.Semi, 8.8f);
                int visible = Math.Min(MaxRows, _shown.Count - _top);
                for (int i = 0; i < visible; i++)
                {
                    int idx = _top + i;
                    PaletteItem it = _shown[idx];
                    float ry = ListTop + i * RowH;
                    RectangleF rr = new RectangleF(12f, ry, W - 24f, RowH - 4f);
                    bool sel = idx == _sel;
                    if (sel)
                    {
                        Ui.FillRound(g, rr.X, rr.Y, rr.Width, rr.Height, 10f, Ui.Mix(Ui.Card, Ui.Accent, 0.14f));
                        Ui.FillRound(g, rr.X + 1f, rr.Y + 9f, 3f, rr.Height - 18f, 1.5f, Ui.Accent);
                    }
                    Color tone = it.Tone.IsEmpty ? Ui.Accent : it.Tone;
                    float tileX = rr.X + 13f;
                    float tileY = rr.Y + (rr.Height - 30f) / 2f;
                    Ui.FillRound(g, tileX, tileY, 30f, 30f, 8f, Ui.A(tone, sel ? 38 : 24));
                    Icons.Draw(g, string.IsNullOrEmpty(it.Icon) ? "sparkle" : it.Icon, new RectangleF(tileX + 6f, tileY + 6f, 18f, 18f), tone);
                    float tx = tileX + 30f + 12f;
                    string group = it.Group ?? "";
                    float pillW = 0f;
                    if (group.Length > 0) pillW = Ui.PillWidth(g, group, gf, 7f);
                    float titleW = rr.Right - 12f - (group.Length > 0 ? pillW + 8f : 0f) - tx;
                    Ui.Label(g, Ui.Ellipsize(g, it.Title ?? "", tf, titleW), tf, sel ? Ui.Text : Ui.TextSoft, tx, rr.Y + 7f);
                    Ui.Label(g, Ui.Ellipsize(g, it.Subtitle ?? "", sf, titleW), sf, Ui.TextMuted, tx, rr.Y + 24f);
                    if (group.Length > 0)
                    {
                        Ui.Pill(g, group, gf, rr.Right - 12f - pillW, rr.Y + (rr.Height - 18f) / 2f, Ui.A(tone, sel ? 30 : 20), sel ? tone : Ui.TextSoft, 18f, 7f);
                    }
                }
                if (maxTop > 0)
                {
                    float trackX = W - 8f;
                    float trackY = ListTop + 2f;
                    float trackH = MaxRows * RowH - 10f;
                    Ui.FillRound(g, trackX, trackY, 3f, trackH, 1.5f, Color.FromArgb(26, 36, 50));
                    float thumbH = Math.Max(24f, trackH * MaxRows / (float)_shown.Count);
                    float thumbY = trackY + (trackH - thumbH) * (_top / (float)maxTop);
                    Ui.FillRound(g, trackX, thumbY, 3f, thumbH, 1.5f, Ui.BorderStrong);
                }
            }

            // footer
            float footY = ListTop + MaxRows * RowH + 4f;
            using (Pen p = new Pen(Color.FromArgb(26, 36, 50), 1f)) g.DrawLine(p, 16f, footY + 0.5f, W - 16f, footY + 0.5f);
            Font hf = Ui.F(FontKind.Regular, 9.8f);
            Ui.TextLeftMiddle(g, "\u2191\u2193 navigate  ·  Enter run  ·  Esc close", hf, Ui.TextMuted, 22f, footY + 20f);
            string countText = _shown.Count == 1 ? "1 result" : _shown.Count + " results";
            Ui.TextCenterXRightMiddle(g, countText, hf, Ui.TextMuted, W - 22f, footY + 20f);
        }
    }

    public enum BackupAction
    {
        None,
        Restore,
        Delete
    }

    public sealed class BackupDetailsDialog : Form
    {
        private sealed class Row
        {
            public int Kind;
            public string Text;
            public Color Tone;
        }

        private const float W = 700f;
        private const float H = 636f;
        private const float HeadH = 30f;
        private const float ItemH = 23f;
        private readonly BackupSession _session;
        private readonly List<Row> _rows = new List<Row>();
        private float _contentH;
        private float _scroll;
        private float _maxScroll;
        private RectangleF _listRect;
        private RectangleF _viewRect;
        private RectangleF _restoreRect;
        private RectangleF _deleteRect;
        private RectangleF _closeBtnRect;
        private RectangleF _xRect;
        private string _hoverId = "";
        private string _pressId = "";
        private BackupAction _action = BackupAction.None;

        public BackupAction Action { get { return _action; } }

        public BackupDetailsDialog(BackupSession session)
        {
            _session = session;
            FormBorderStyle = FormBorderStyle.None;
            ShowInTaskbar = false;
            StartPosition = FormStartPosition.CenterParent;
            KeyPreview = true;
            DoubleBuffered = true;
            BackColor = Ui.Bg;
            AutoScaleMode = AutoScaleMode.None;
            MinimizeBox = false;
            MaximizeBox = false;
            Text = "Backup details";

            BuildRows();
            _listRect = new RectangleF(28f, 166f, W - 56f, H - 166f - 78f);
            _viewRect = new RectangleF(_listRect.X + 1f, _listRect.Y + 36f, _listRect.Width - 2f, _listRect.Height - 38f);
            _xRect = new RectangleF(W - 28f - 34f, 16f, 34f, 34f);
            _closeBtnRect = new RectangleF(W - 28f - 92f, H - 56f, 92f, 38f);
            _deleteRect = new RectangleF(_closeBtnRect.X - 10f - 124f, H - 56f, 124f, 38f);
            _restoreRect = new RectangleF(_deleteRect.X - 10f - 172f, H - 56f, 172f, 38f);
            _maxScroll = Math.Max(0f, _contentH - _viewRect.Height + 10f);
            ClientSize = new Size(Ui.I(W), Ui.I(H));
        }

        private void AddHead(string text)
        {
            Row r = new Row();
            r.Kind = 0;
            r.Text = text;
            _rows.Add(r);
        }

        private void AddItem(string text, Color tone)
        {
            Row r = new Row();
            r.Kind = 1;
            r.Text = text;
            r.Tone = tone;
            _rows.Add(r);
        }

        private static string HiveName(RegistryHive hive)
        {
            if (hive == RegistryHive.ClassesRoot) return "HKCR";
            if (hive == RegistryHive.CurrentUser) return "HKCU";
            if (hive == RegistryHive.LocalMachine) return "HKLM";
            if (hive == RegistryHive.Users) return "HKU";
            if (hive == RegistryHive.CurrentConfig) return "HKCC";
            return hive.ToString();
        }

        private static string StartTypeName(uint start)
        {
            if (start == 0) return "Boot";
            if (start == 1) return "System";
            if (start == 2) return "Automatic";
            if (start == 3) return "Manual";
            if (start == 4) return "Disabled";
            return "Type " + start;
        }

        private static string ShortValue(object value)
        {
            if (value == null) return "empty";
            string s = value as string;
            if (s != null) return "\"" + (s.Length > 48 ? s.Substring(0, 48) + "…" : s) + "\"";
            byte[] bytes = value as byte[];
            if (bytes != null) return "binary (" + bytes.Length + " bytes)";
            string t = Convert.ToString(value, System.Globalization.CultureInfo.InvariantCulture) ?? "";
            return t.Length > 48 ? t.Substring(0, 48) + "…" : t;
        }

        private static string Count(int n, string one, string many)
        {
            return n + " " + (n == 1 ? one : many);
        }

        private void BuildRows()
        {
            if (_session == null) return;
            if (_session.Tweaks.Count > 0)
            {
                AddHead("APPLIED TWEAKS  ·  " + _session.Tweaks.Count);
                foreach (AppliedTweakRef t in _session.Tweaks)
                {
                    string label = !string.IsNullOrEmpty(t.Title) ? t.Title : t.Id;
                    AddItem(label, Ui.Accent);
                }
            }
            if (_session.Registry.Count > 0)
            {
                AddHead("REGISTRY VALUES  ·  " + _session.Registry.Count);
                foreach (RegistryBackup r in _session.Registry)
                {
                    string line = HiveName(r.Hive) + "\\" + r.KeyPath + "  ·  " + (string.IsNullOrEmpty(r.ValueName) ? "(default)" : r.ValueName);
                    line += "  —  " + (r.Existed ? "was " + ShortValue(r.Value) : "was not set");
                    AddItem(line, Ui.Blue);
                }
            }
            if (_session.Services.Count > 0)
            {
                AddHead("SERVICES  ·  " + _session.Services.Count);
                foreach (ServiceBackup s in _session.Services)
                {
                    AddItem(s.Name + "  —  " + (s.WasRunning ? "was running" : "was stopped") + ", startup " + StartTypeName(s.PreviousStart), Ui.Amber);
                }
            }
            if (_session.Tasks.Count > 0)
            {
                AddHead("SCHEDULED TASKS  ·  " + _session.Tasks.Count);
                foreach (TaskBackup t in _session.Tasks) AddItem(t.Path, Ui.Rose);
            }
            if (_session.Power.Count > 0)
            {
                AddHead("POWER PLANS  ·  " + _session.Power.Count);
                foreach (PowerBackup p in _session.Power) AddItem(p.PreviousGuid + "  →  " + p.AppliedGuid, Ui.Green);
            }
            if (_session.RemovedApps.Count > 0)
            {
                AddHead("REMOVED APPS  ·  " + _session.RemovedApps.Count);
                foreach (RemovedAppRecord a in _session.RemovedApps)
                {
                    AddItem(a.Title + "  —  " + Count(a.Packages, "package removed", "packages removed"), Ui.Violet);
                }
            }
            if (_rows.Count == 0) AddItem("No changes were recorded in this backup.", Ui.TextMuted);

            float h = 0f;
            for (int i = 0; i < _rows.Count; i++) h += _rows[i].Kind == 0 ? HeadH : ItemH;
            _contentH = h + 10f;
        }

        private string BackupStats(BackupSession s)
        {
            List<string> parts = new List<string>();
            if (s.Registry.Count > 0) parts.Add(Count(s.Registry.Count, "registry value", "registry values"));
            if (s.Services.Count > 0) parts.Add(Count(s.Services.Count, "service", "services"));
            if (s.Tasks.Count > 0) parts.Add(Count(s.Tasks.Count, "task", "tasks"));
            if (s.Power.Count > 0) parts.Add(Count(s.Power.Count, "power plan", "power plans"));
            return parts.Count > 0 ? string.Join("  ·  ", parts.ToArray()) : "No restorable system changes";
        }

        private bool CanRestore { get { return _session != null && !_session.Reverted && _session.RestorableCount > 0; } }

        protected override CreateParams CreateParams
        {
            get
            {
                CreateParams cp = base.CreateParams;
                cp.ClassStyle |= 0x20000;
                return cp;
            }
        }

        protected override void OnResize(EventArgs e)
        {
            base.OnResize(e);
            Ui.SetRoundRegion(this, 16f);
        }

        protected override void OnShown(EventArgs e)
        {
            base.OnShown(e);
            DialogChrome.FadeIn(this, 10);
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.PixelOffsetMode = PixelOffsetMode.HighQuality;
            g.TextRenderingHint = System.Drawing.Text.TextRenderingHint.ClearTypeGridFit;
            g.Clear(Ui.Bg);
            g.ScaleTransform(Ui.Scale, Ui.Scale);

            Ui.FillRound(g, 0f, 0f, W, H, 16f, Color.FromArgb(13, 19, 28));
            Ui.StrokeRound(g, 0.5f, 0.5f, W - 1f, H - 1f, 16f, Ui.BorderStrong, 1f);

            BackupSession s = _session;
            Color statusColor = s == null ? Ui.TextMuted : (s.Reverted ? Ui.TextMuted : (CanRestore ? Ui.Amber : Ui.Violet));
            string eyebrow = s == null ? "BACKUP DETAILS" : (s.Reverted ? "BACKUP  ·  RESTORED" : (CanRestore ? "BACKUP  ·  UNDO READY" : "BACKUP  ·  APPS ONLY"));
            Ui.Label(g, eyebrow, Ui.F(FontKind.Semi, 9.6f), statusColor, 28f, 20f);
            string title = s == null ? "Backup" : s.Label + "  ·  " + s.Created.ToString("MMM d, yyyy · HH:mm");
            Ui.Label(g, Ui.Ellipsize(g, title, Ui.F(FontKind.Semi, 19f), W - 28f - 76f - 28f), Ui.F(FontKind.Semi, 19f), Ui.Text, 28f, 38f);
            string sub = s == null ? "" : "Lumen " + (string.IsNullOrEmpty(s.AppVersion) ? AppPaths.Version : s.AppVersion) + "  ·  " + BackupStats(s) + "  ·  " + Path.GetFileName(s.FilePath ?? "");
            Ui.Label(g, Ui.Ellipsize(g, sub, Ui.F(FontKind.Regular, 11f), W - 28f - 76f - 28f), Ui.F(FontKind.Regular, 11f), Ui.TextSoft, 28f, 67f);

            bool xHover = _hoverId == "close";
            if (xHover) Ui.FillRound(g, _xRect.X, _xRect.Y, _xRect.Width, _xRect.Height, 9f, Color.FromArgb(229, 72, 77));
            Color xf = xHover ? Color.White : Ui.TextMuted;
            float xcx = _xRect.X + _xRect.Width / 2f, xcy = _xRect.Y + _xRect.Height / 2f;
            using (Pen p = new Pen(xf, 1.4f))
            {
                p.StartCap = LineCap.Round; p.EndCap = LineCap.Round;
                g.DrawLine(p, xcx - 4.5f, xcy - 4.5f, xcx + 4.5f, xcy + 4.5f);
                g.DrawLine(p, xcx + 4.5f, xcy - 4.5f, xcx - 4.5f, xcy + 4.5f);
            }

            // stats strip
            RectangleF stats = new RectangleF(28f, 96f, W - 56f, 56f);
            Ui.FillRound(g, stats, 12f, Ui.Card);
            Ui.StrokeRound(g, stats, 12f, Ui.Border, 1f);
            int apps = 0;
            if (s != null) foreach (RemovedAppRecord r in s.RemovedApps) apps += r.Packages;
            string[] labels = new string[] { "Registry", "Services & tasks", "Power plans", "Apps removed" };
            string[] values = new string[]
            {
                s == null ? "0" : s.Registry.Count.ToString(),
                s == null ? "0" : (s.Services.Count + s.Tasks.Count).ToString(),
                s == null ? "0" : s.Power.Count.ToString(),
                s == null ? "0" : apps.ToString()
            };
            Color[] colors = new Color[] { Ui.Blue, Ui.Amber, Ui.Green, Ui.Violet };
            float colW = stats.Width / 4f;
            Font vf = Ui.F(FontKind.Semi, 15.5f);
            for (int i = 0; i < 4; i++)
            {
                float cx = stats.X + i * colW + 16f;
                Ui.Label(g, labels[i], Ui.F(FontKind.Regular, 10f), Ui.TextMuted, cx, stats.Y + 10f);
                Ui.Label(g, values[i], vf, colors[i], cx, stats.Y + 27f);
                if (i > 0)
                {
                    using (Pen p = new Pen(Color.FromArgb(25, 37, 52), 1f)) g.DrawLine(p, stats.X + i * colW, stats.Y + 12f, stats.X + i * colW, stats.Bottom - 12f);
                }
            }

            // scrollable details card
            Ui.FillRound(g, _listRect, 13f, Ui.CardDeep);
            Ui.StrokeRound(g, _listRect, 13f, Ui.Border, 1f);
            Ui.Label(g, "RECORDED CHANGES", Ui.F(FontKind.Semi, 9.6f), Ui.TextMuted, _listRect.X + 18f, _listRect.Y + 13f);
            Ui.TextCenterXRight(g, _rows.Count + (_rows.Count == 1 ? " entry" : " entries") + (_maxScroll > 0f ? "  ·  scroll for more" : ""), Ui.F(FontKind.Regular, 10.2f), Ui.TextMuted, _listRect.Right - 16f, _listRect.Y + 12f);
            using (Pen line = new Pen(Color.FromArgb(23, 34, 48), 1f)) g.DrawLine(line, _listRect.X + 1f, _listRect.Y + 34f, _listRect.Right - 1f, _listRect.Y + 34f);

            GraphicsState st = g.Save();
            g.SetClip(_viewRect, CombineMode.Intersect);
            float y = _viewRect.Y + 6f - _scroll;
            Font headFont = Ui.F(FontKind.Semi, 9.4f);
            Font itemFont = Ui.F(FontKind.Regular, 10.9f);
            float textMax = _viewRect.Right - 20f - (_listRect.X + 36f);
            for (int i = 0; i < _rows.Count; i++)
            {
                Row r = _rows[i];
                if (r.Kind == 0)
                {
                    y += 6f;
                    if (y > _viewRect.Y - HeadH && y < _viewRect.Bottom)
                    {
                        Ui.Label(g, r.Text, headFont, Ui.TextMuted, _listRect.X + 18f, y + 4f);
                    }
                    y += HeadH - 6f;
                }
                else
                {
                    if (y + ItemH > _viewRect.Y && y < _viewRect.Bottom)
                    {
                        if (r.Text != "No changes were recorded in this backup.") Ui.FillCircle(g, _listRect.X + 24f, y + ItemH / 2f, 3.2f, r.Tone);
                        Ui.TextLeftMiddle(g, Ui.Ellipsize(g, r.Text, itemFont, textMax), itemFont, r.Tone == Ui.TextMuted ? Ui.TextMuted : Ui.TextSoft, _listRect.X + 36f, y + ItemH / 2f);
                    }
                    y += ItemH;
                }
            }
            g.Restore(st);

            if (_maxScroll > 0f && _viewRect.Height > 0f)
            {
                float ratio = Math.Min(1f, _viewRect.Height / (_contentH + 10f));
                float thumbH = Math.Max(28f, (_viewRect.Height - 8f) * ratio);
                float trackY = _viewRect.Y + 2f;
                float thumbY = trackY + (_viewRect.Height - 8f - thumbH) * (_scroll / _maxScroll);
                Ui.FillRound(g, _listRect.Right - 12f, thumbY, 5f, thumbH, 2.5f, Color.FromArgb(84, 178, 196, 220));
            }

            // footer
            using (Pen line2 = new Pen(Color.FromArgb(23, 34, 48), 1f)) g.DrawLine(line2, 28f, H - 66f, W - 28f, H - 66f);
            Font bf = Ui.F(FontKind.Semi, 11.8f);
            Ui.DrawButton(g, _restoreRect, "Restore this backup", bf, ButtonStyle.Primary,
                _hoverId == "restore", _pressId == "restore", CanRestore);
            Ui.DrawButton(g, _deleteRect, "Delete backup", bf, ButtonStyle.Danger,
                _hoverId == "delete", _pressId == "delete", s != null);
            Ui.DrawButton(g, _closeBtnRect, "Close", bf, ButtonStyle.Secondary,
                _hoverId == "cancel", _pressId == "cancel", true);
        }

        private string HitControl(PointF p)
        {
            if (_xRect.Contains(p)) return "close";
            if (CanRestore && _restoreRect.Contains(p)) return "restore";
            if (_session != null && _deleteRect.Contains(p)) return "delete";
            if (_closeBtnRect.Contains(p)) return "cancel";
            return "";
        }

        protected override void OnMouseMove(MouseEventArgs e)
        {
            base.OnMouseMove(e);
            PointF p = new PointF(e.X / Ui.Scale, e.Y / Ui.Scale);
            string hit = HitControl(p);
            if (hit != _hoverId)
            {
                _hoverId = hit;
                Cursor = hit != "" ? Cursors.Hand : Cursors.Default;
                Invalidate();
            }
        }

        protected override void OnMouseLeave(EventArgs e)
        {
            base.OnMouseLeave(e);
            if (_hoverId != "") { _hoverId = ""; Invalidate(); }
        }

        protected override void OnMouseDown(MouseEventArgs e)
        {
            base.OnMouseDown(e);
            if (e.Button != MouseButtons.Left) return;
            PointF p = new PointF(e.X / Ui.Scale, e.Y / Ui.Scale);
            string hit = HitControl(p);
            if (hit != "")
            {
                _pressId = hit;
                Invalidate();
                return;
            }
            DialogChrome.DragWindow(this);
        }

        protected override void OnMouseUp(MouseEventArgs e)
        {
            base.OnMouseUp(e);
            if (e.Button != MouseButtons.Left) return;
            PointF p = new PointF(e.X / Ui.Scale, e.Y / Ui.Scale);
            string hit = HitControl(p);
            string press = _pressId;
            _pressId = "";
            Invalidate();
            if (press == "" || press != hit) return;
            if (press == "restore") { _action = BackupAction.Restore; Close(); }
            else if (press == "delete") { _action = BackupAction.Delete; Close(); }
            else Close();
        }

        protected override void OnMouseWheel(MouseEventArgs e)
        {
            base.OnMouseWheel(e);
            if (_maxScroll <= 0f) return;
            _scroll = Math.Max(0f, Math.Min(_maxScroll, _scroll - (e.Delta / 120f) * 92f));
            Invalidate();
        }

        protected override void OnKeyDown(KeyEventArgs e)
        {
            base.OnKeyDown(e);
            if (e.KeyCode == Keys.Escape || e.KeyCode == Keys.Enter)
            {
                _action = BackupAction.None;
                Close();
            }
        }
    }
}
