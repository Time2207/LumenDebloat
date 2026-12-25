using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Globalization;
using System.IO;
using System.Runtime.InteropServices;
using System.Threading.Tasks;
using System.Windows.Forms;
using Microsoft.Win32;

namespace Lumen
{
    public enum AppPresence
    {
        Unknown,
        Scanning,
        Installed,
        Missing
    }

    internal static class PageDraw
    {
        public static string Plural(int count, string one, string many)
        {
            return count == 1 ? "1 " + one : count + " " + many;
        }

        public static void RiskPalette(TweakRisk risk, out Color bg, out Color fg)
        {
            if (risk == TweakRisk.Recommended) { fg = Ui.Accent; bg = Ui.A(Ui.Accent, 22); }
            else if (risk == TweakRisk.Optional) { fg = Ui.Blue; bg = Ui.A(Ui.Blue, 22); }
            else { fg = Ui.Amber; bg = Ui.A(Ui.Amber, 22); }
        }

        public static string RiskLabel(TweakRisk risk)
        {
            if (risk == TweakRisk.Recommended) return "Recommended";
            if (risk == TweakRisk.Optional) return "Optional";
            return "Advanced";
        }

        public static Color ToneA(int tone)
        {
            switch (tone)
            {
                case 0: return Color.FromArgb(54, 96, 224);
                case 1: return Color.FromArgb(26, 128, 160);
                case 2: return Color.FromArgb(108, 72, 210);
                case 3: return Color.FromArgb(22, 132, 110);
                case 4: return Color.FromArgb(186, 114, 32);
                default: return Color.FromArgb(186, 72, 104);
            }
        }

        public static Color ToneB(int tone)
        {
            switch (tone)
            {
                case 0: return Color.FromArgb(104, 148, 255);
                case 1: return Color.FromArgb(72, 198, 226);
                case 2: return Color.FromArgb(164, 128, 255);
                case 3: return Color.FromArgb(72, 200, 168);
                case 4: return Color.FromArgb(248, 180, 96);
                default: return Color.FromArgb(248, 136, 166);
            }
        }

        public static Color ToneMain(int tone)
        {
            switch (tone)
            {
                case 0: return Ui.Blue;
                case 1: return Ui.Accent;
                case 2: return Ui.Violet;
                case 3: return Ui.Green;
                case 4: return Ui.Amber;
                default: return Ui.Rose;
            }
        }

        public static void AppTile(Graphics g, RectangleF tile, AppDef app)
        {
            using (GraphicsPath clip = Ui.RoundPath(tile.X, tile.Y, tile.Width, tile.Height, 12f))
            {
                GraphicsState st = g.Save();
                g.SetClip(clip, CombineMode.Intersect);
                using (LinearGradientBrush bg = new LinearGradientBrush(tile, ToneA(app.Tone), ToneB(app.Tone), 55f))
                {
                    g.FillRectangle(bg, tile);
                }
                using (SolidBrush glow = new SolidBrush(Color.FromArgb(34, 255, 255, 255)))
                {
                    g.FillEllipse(glow, tile.X - tile.Width * 0.2f, tile.Y - tile.Height * 0.35f, tile.Width * 0.9f, tile.Height * 0.9f);
                }
                g.Restore(st);
            }
            Ui.TextCenter(g, app.Monogram, Ui.F(FontKind.Semi, 16f), Color.FromArgb(248, 251, 255), tile.X + tile.Width / 2f, tile.Y + tile.Height / 2f + 0.5f);
        }

        public static void StatsLine(Graphics g, string text, Font font, Color color, float right, float y, float maxWidth)
        {
            Ui.TextCenterXRight(g, Ui.Ellipsize(g, text, font, maxWidth), font, color, right, y);
        }

        public static void Shimmer(Graphics g, RectangleF area, float radius, float time, Color color)
        {
            float barW = Math.Max(90f, area.Width * 0.22f);
            float travel = area.Width + barW;
            float phase = (time * 0.5f) % 1f;
            float sx = area.X - barW + phase * travel;
            float y = area.Bottom - 4f;
            float h = 2.6f;
            GraphicsState st = g.Save();
            using (GraphicsPath clip = Ui.RoundPath(area.X, area.Y, area.Width, area.Height, radius)) g.SetClip(clip, CombineMode.Intersect);
            RectangleF left = new RectangleF(sx, y, barW / 2f, h);
            RectangleF right = new RectangleF(sx + barW / 2f, y, barW / 2f, h);
            using (LinearGradientBrush lg = new LinearGradientBrush(left, Ui.A(color, 0), Ui.A(color, 190), 0f)) g.FillRectangle(lg, left);
            using (LinearGradientBrush lg = new LinearGradientBrush(right, Ui.A(color, 190), Ui.A(color, 0), 0f)) g.FillRectangle(lg, right);
            g.Restore(st);
        }
    }

    public sealed class OverviewPage : PageView
    {
        private sealed class PresetInfo
        {
            public string Key;
            public string Title;
            public string Description;
            public bool Recommended;
        }

        private static readonly PresetInfo[] Presets = new PresetInfo[]
        {
            new PresetInfo { Key = "clean", Title = "Clean Start", Description = "Privacy essentials and a lighter Explorer. A safe baseline with almost no trade-offs.", Recommended = false },
            new PresetInfo { Key = "balanced", Title = "Balanced", Description = "Adds scheduler tuning, background-app limits, taskbar decluttering and High Performance power.", Recommended = true },
            new PresetInfo { Key = "deep", Title = "Deep Trim", Description = "Everything, including legacy services, location off, error reporting off and mouse acceleration tuning.", Recommended = false },
            new PresetInfo { Key = "gaming", Title = "Gaming", Description = "Game Mode on, background capture off, GPU scheduling and the High Performance power plan.", Recommended = false }
        };

        private const float HeroH = 214f;
        private const float PresetH = 124f;
        private const float CardH = 268f;
        private RectangleF _heroRect;
        private RectangleF _heroApplyRect;
        private RectangleF _heroCustomizeRect;
        private readonly RectangleF[] _presetRects = new RectangleF[4];
        private float _presetLabelY;
        private float _planLabelY;
        private RectangleF _planRect;
        private RectangleF _pcRect;
        private float _gaugeShown = -1f;
        private float _countShown;
        private readonly float[] _planShown = new float[] { -1f, -1f, -1f, -1f };
        private readonly float[] _presetShown = new float[] { 0f, 0f, 0f, 0f };
        private bool _presetReady;
        private float _healthLabelY;
        private RectangleF _healthRect;
        private readonly List<HealthFinding> _healthFindings = new List<HealthFinding>();
        private readonly List<RectangleF> _healthActions = new List<RectangleF>();

        public OverviewPage(MainForm host) : base(host) { }

        protected override string PageTitle { get { return "Overview"; } }
        protected override string PageSubtitle { get { return "A local, reversible tune-up for Windows 10 and 11."; } }
        protected override bool ShowApply { get { return false; } }
        protected override bool WantsAmbient { get { return true; } }

        private float[] PlanRatios()
        {
            float[] r = new float[4];
            int pt = Host.TweaksApplicableInGroup("privacy");
            int pf = Host.TweaksApplicableInGroup("performance");
            int pg = Host.TweaksApplicableInGroup("gaming");
            r[0] = pt > 0 ? (float)Host.TweaksSelectedInGroup("privacy") / pt : 0f;
            r[1] = pf > 0 ? (float)Host.TweaksSelectedInGroup("performance") / pf : 0f;
            r[2] = pg > 0 ? (float)Host.TweaksSelectedInGroup("gaming") / pg : 0f;
            r[3] = Catalog.Apps.Count > 0 ? (float)Host.SelectedAppsCount / Catalog.Apps.Count : 0f;
            for (int i = 0; i < 4; i++)
            {
                if (r[i] < 0f) r[i] = 0f;
                if (r[i] > 1f) r[i] = 1f;
            }
            return r;
        }

        public override void RefreshData()
        {
            base.RefreshData();
            int sel = Host.SelectedTweaksCount;
            int total = Host.ApplicableTweaksCount;
            float ratio = total > 0 ? (float)sel / total : 0f;
            if (_gaugeShown < 0f)
            {
                _gaugeShown = ratio;
                _countShown = sel;
            }
            float[] ratios = PlanRatios();
            for (int i = 0; i < 4; i++) if (_planShown[i] < 0f) _planShown[i] = ratios[i];
            if (!_presetReady)
            {
                for (int i = 0; i < 4; i++) _presetShown[i] = Host.Preset == Presets[i].Key ? 1f : 0f;
                _presetReady = true;
            }
            if (Visible) StartAnimation();
        }

        protected override bool OnAnimationTick()
        {
            int sel = Host.SelectedTweaksCount;
            int total = Host.ApplicableTweaksCount;
            float targetRatio = total > 0 ? (float)sel / total : 0f;
            if (Math.Abs(targetRatio - _gaugeShown) > 0.0005f)
            {
                _gaugeShown += (targetRatio - _gaugeShown) * 0.17f;
                if (Math.Abs(targetRatio - _gaugeShown) < 0.0008f) _gaugeShown = targetRatio;
            }
            if (Math.Abs(sel - _countShown) > 0.01f)
            {
                _countShown += (sel - _countShown) * 0.22f;
                if (Math.Abs(sel - _countShown) < 0.02f) _countShown = sel;
            }
            float[] ratios = PlanRatios();
            for (int i = 0; i < 4; i++)
            {
                if (_planShown[i] < 0f) _planShown[i] = ratios[i];
                if (Math.Abs(ratios[i] - _planShown[i]) > 0.0005f)
                {
                    _planShown[i] += (ratios[i] - _planShown[i]) * 0.15f;
                    if (Math.Abs(ratios[i] - _planShown[i]) < 0.0008f) _planShown[i] = ratios[i];
                }
            }
            for (int i = 0; i < 4; i++)
            {
                bool selected = Host.Preset == Presets[i].Key;
                if (selected)
                {
                    if (_presetShown[i] < 1f) _presetShown[i] = Math.Min(1f, _presetShown[i] + 0.085f);
                }
                else if (_presetShown[i] > 0f)
                {
                    _presetShown[i] = 0f;
                }
            }
            return false;
        }

        protected override void BuildLayout(Graphics g, float w)
        {
            float cw = ContentW;
            float y = 4f;
            _heroRect = new RectangleF(MarginX, y, cw, HeroH);
            _heroApplyRect = new RectangleF(_heroRect.X + 28f, _heroRect.Y + 164f, 168f, 38f);
            _heroCustomizeRect = new RectangleF(_heroApplyRect.Right + 10f, _heroApplyRect.Y, 146f, 38f);
            Register("hero:apply", _heroApplyRect, delegate { Host.RequestApply(); });
            Register("hero:customize", _heroCustomizeRect, delegate { Host.Navigate("privacy"); });

            y = _heroRect.Bottom + 16f;
            _presetLabelY = y;
            y += 20f;
            float gap = 14f;
            float rowGap = 12f;
            float cardW = (cw - gap) / 2f;
            for (int i = 0; i < 4; i++)
            {
                int col = i % 2;
                int row = i / 2;
                _presetRects[i] = new RectangleF(MarginX + col * (cardW + gap), y + row * (PresetH + rowGap), cardW, PresetH);
                PresetInfo info = Presets[i];
                Register("preset:" + info.Key, _presetRects[i], delegate { Host.ApplyPreset(info.Key); });
            }
            y += PresetH * 2f + rowGap + 18f;
            _planLabelY = y;
            y += 20f;
            float planW = (float)Math.Round((cw - 14f) * 0.61f);
            float pcW = cw - 14f - planW;
            _planRect = new RectangleF(MarginX, y, planW, CardH);
            _pcRect = new RectangleF(MarginX + planW + 14f, y, pcW, CardH);
            y += CardH + 24f;

            _healthLabelY = y;
            y += 20f;
            HealthReport health = Host.Health;
            _healthFindings.Clear();
            _healthActions.Clear();
            float cardH = health.Findings.Count == 0 ? 90f : 20f + health.Findings.Count * 42f + 6f;
            _healthRect = new RectangleF(MarginX, y, cw, cardH);
            for (int i = 0; i < health.Findings.Count; i++)
            {
                HealthFinding f = health.Findings[i];
                _healthFindings.Add(f);
                if (!string.IsNullOrEmpty(f.ActionKind))
                {
                    RectangleF ar = new RectangleF(_healthRect.Right - 16f - 150f, y + 12f + i * 42f + 6f, 150f, 30f);
                    _healthActions.Add(ar);
                    string kind = f.ActionKind;
                    Register("health:" + f.Id, ar, delegate { Host.RunHealthAction(kind); });
                }
                else
                {
                    _healthActions.Add(RectangleF.Empty);
                }
            }
            y += cardH;
            ContentHeight = y + 26f;
        }

        protected override void PaintHeader(Graphics g, float w)
        {
            PaintHeaderBase(g, w, false);
        }

        private void PaintHero(Graphics g)
        {
            RectangleF r = _heroRect;
            Ui.FillRoundGradient(g, r, 18f, Ui.Mix(Ui.Card, Ui.Accent, 0.16f), Color.FromArgb(15, 24, 40));
            float t = AmbientTime;
            float driftX = (float)Math.Sin(t * 0.55f) * 16f;
            float driftY = (float)Math.Cos(t * 0.42f) * 9f;
            using (GraphicsPath clip = Ui.RoundPath(r.X, r.Y, r.Width, r.Height, 18f))
            {
                GraphicsState st = g.Save();
                g.SetClip(clip, CombineMode.Intersect);
                using (SolidBrush glow1 = new SolidBrush(Ui.A(Ui.Accent, 20))) g.FillEllipse(glow1, r.Right - 270f + driftX, r.Y - 110f + driftY, 380f, 380f);
                using (SolidBrush glow2 = new SolidBrush(Color.FromArgb(18, 122, 162, 255))) g.FillEllipse(glow2, r.Right - 150f - driftX * 0.7f, r.Bottom - 160f + (float)Math.Sin(t * 0.5f) * 10f, 320f, 320f);
                using (SolidBrush glow3 = new SolidBrush(Color.FromArgb(12, 255, 255, 255))) g.FillEllipse(glow3, r.X + r.Width * 0.32f + (float)Math.Cos(t * 0.33f) * 22f, r.Y - 150f, 320f, 220f);
                for (int i = 0; i < 16; i++)
                {
                    float seed = i * 12.9898f;
                    float bx = r.X + r.Width * 0.52f + (float)(Math.Sin(seed) * 0.5 + 0.5) * (r.Width * 0.46f);
                    float baseY = r.Y + (float)(Math.Sin(seed * 1.7f) * 0.5 + 0.5) * r.Height;
                    float speed = 14f + (float)(Math.Abs(Math.Sin(seed * 0.7f)) * 26f);
                    float span = r.Height + 24f;
                    float raw = baseY + 12f - t * speed;
                    float py = r.Y - 12f + ((raw % span) + span) % span;
                    float px = bx + (float)Math.Sin(t * 0.55f + seed) * 11f;
                    float twinkle = 0.3f + 0.7f * (float)(Math.Sin(t * 1.5f + seed * 2.3f) * 0.5 + 0.5);
                    float rad = 1f + (float)(Math.Sin(seed * 3.1f) * 0.5 + 0.5) * 1.4f;
                    Color sc = i % 3 == 0 ? Ui.Blue : Ui.Accent;
                    Ui.FillCircle(g, px, py, rad, Ui.A(sc, (int)(74f * twinkle)));
                }
                g.Restore(st);
            }
            Ui.StrokeRound(g, r, 18f, Ui.A(Ui.Accent, 42), 1f);

            float x = r.X + 28f;
            float y = r.Y;
            Font eyebrowFont = Ui.F(FontKind.Semi, 9.2f);
            string eyebrow = "WINDOWS 10 & 11  ·  LOCAL & REVERSIBLE";
             Ui.Pill(g, eyebrow, eyebrowFont, x, y + 18f, Ui.A(Ui.Accent, 20), Ui.Accent, 24f, 11f);

            Font head = Ui.F(FontKind.Semi, 28f);
            Ui.Label(g, "A leaner Windows.", head, Ui.Text, x, y + 48f);
            Ui.Label(g, "On your terms.", head, Ui.Text, x, y + 82f);

            float subMax = Math.Max(220f, r.Right - 224f - x);
            Ui.DrawWrapped(g, "Privacy, performance and cleanup tools for Windows 10 and 11 — with a local backup before every change.",
                Ui.F(FontKind.Regular, 12.2f), Ui.TextSoft, x, y + 122f, subMax, 16.5f, 2);

            RectangleF ar = _heroApplyRect;
            bool ah = IsHoverId("hero:apply");
            bool ap = IsPressedId("hero:apply");
            Color afill = ap ? Ui.Mix(Ui.Accent, Color.Black, 0.12f) : (ah ? Ui.Mix(Ui.Accent, Color.White, 0.14f) : Ui.Accent);
            Ui.FillRound(g, ar, 11f, afill);
            Ui.TextLeftMiddle(g, "Review & apply", Ui.F(FontKind.Semi, 12.3f), Ui.AccentInk, ar.X + 16f, ar.Y + ar.Height / 2f);
            string num = Host.SelectionCount.ToString();
            Font nf = Ui.F(FontKind.Semi, 11f);
            float pw = Math.Max(24f, Ui.TW(g, num, nf) + 14f);
            Ui.FillRound(g, ar.Right - 12f - pw, ar.Y + 8f, pw, 22f, 11f, Color.FromArgb(36, 0, 0, 0));
            Ui.TextCenter(g, num, nf, Ui.AccentInk, ar.Right - 12f - pw / 2f, ar.Y + 19f);

            Ui.DrawButton(g, _heroCustomizeRect, "Choose tweaks", Ui.F(FontKind.Semi, 11.8f), ButtonStyle.Secondary,
                IsHoverId("hero:customize"), IsPressedId("hero:customize"), true);

            // gauge
            int sel = Host.SelectedTweaksCount;
            int total = Host.ApplicableTweaksCount;
            float ratio = _gaugeShown < 0f ? (total > 0 ? (float)sel / total : 0f) : _gaugeShown;
            if (ratio < 0f) ratio = 0f;
            if (ratio > 1f) ratio = 1f;
            int shownSel = (int)Math.Round(_gaugeShown < 0f ? (float)sel : _countShown);
            float cx = r.Right - 104f;
            float cy = r.Y + 104f;
            float radius = 55f;
            using (Pen track = new Pen(Color.FromArgb(30, 255, 255, 255), 9f))
            {
                track.StartCap = LineCap.Round; track.EndCap = LineCap.Round;
                g.DrawArc(track, cx - radius, cy - radius, radius * 2f, radius * 2f, 0f, 360f);
            }
            Ui.FillCircle(g, cx, cy, radius - 15f, Ui.A(Ui.Accent, 12));
            if (ratio > 0.001f)
            {
                using (Pen prog = new Pen(Ui.Accent, 9f))
                {
                    prog.StartCap = LineCap.Round; prog.EndCap = LineCap.Round;
                    float sweep = Math.Max(4f, 360f * Math.Min(1f, ratio));
                    if (ratio >= 0.999f) sweep = 359.9f;
                    g.DrawArc(prog, cx - radius, cy - radius, radius * 2f, radius * 2f, -90f, sweep);
                }
            }
            Ui.TextCenter(g, shownSel.ToString(), Ui.F(FontKind.Semi, 31f), Ui.Text, cx, cy - 5f);
            Ui.TextCenter(g, "of " + total + " tweaks", Ui.F(FontKind.Regular, 10.2f), Ui.TextMuted, cx, cy + 21f);
            Ui.TextCenterX(g, "selected", Ui.F(FontKind.Regular, 9.8f), Color.FromArgb(42, 255, 255, 255), cx, r.Bottom - 34f);
        }

        private void PaintPresets(Graphics g)
        {
            float right = MarginX + ContentW;
            Ui.Label(g, "CHOOSE A STARTING POINT", Ui.F(FontKind.Semi, 9.8f), Ui.TextMuted, MarginX + 2f, _presetLabelY + 2f);
            Font meta = Ui.F(FontKind.Regular, 10.6f);
            if (Host.Preset == "custom")
            {
                Font pf = Ui.F(FontKind.Semi, 9.5f);
                string pt = "Custom selection";
                float pw = Ui.PillWidth(g, pt, pf, 9f);
                Ui.Pill(g, pt, pf, right - pw, _presetLabelY - 2f, Ui.A(Ui.Amber, 20), Ui.Amber, 22f, 9f);
            }
            else
            {
                string cur = "Current plan: " + Catalog.PresetLabel(Host.Preset);
                Ui.TextCenterXRight(g, cur, meta, Ui.TextMuted, right, _presetLabelY + 2f);
            }

            Font tf = Ui.F(FontKind.Semi, 14.5f);
            Font mf = Ui.F(FontKind.Regular, 10.8f);
            Font df = Ui.F(FontKind.Regular, 11.1f);
            Font recF = Ui.F(FontKind.Semi, 9.3f);

            for (int i = 0; i < 4; i++)
            {
                PresetInfo info = Presets[i];
                RectangleF r = _presetRects[i];
                bool selected = Host.Preset == info.Key;
                bool hover = IsHoverId("preset:" + info.Key);
                bool pressed = IsPressedId("preset:" + info.Key);
                Color fill = selected ? Ui.Mix(Ui.Card, Ui.Accent, 0.075f) : (pressed ? Color.FromArgb(14, 21, 31) : (hover ? Ui.CardHover : Ui.Card));
                Ui.FillRound(g, r, 14f, fill);
                Ui.StrokeRound(g, r, 14f, selected ? Ui.A(Ui.Accent, 150) : (hover ? Ui.BorderStrong : Ui.Border), selected ? 1.4f : 1f);

                Ui.Label(g, info.Title, tf, Ui.Text, r.X + 18f, r.Y + 12f);

                float ccx = r.Right - 18f - 11f;
                float ccy = r.Y + 24f;
                if (selected)
                {
                    float pop = _presetShown[i];
                    float s = Ui.EaseOutBack(pop);
                    if (s < 0.02f) s = 0.02f;
                    Ui.FillCircle(g, ccx, ccy, 11f * s, Ui.Accent);
                    if (pop > 0.35f)
                    {
                        using (Pen p = new Pen(Ui.AccentInk, Math.Max(0.4f, 2.1f * s)))
                        {
                            p.StartCap = LineCap.Round; p.EndCap = LineCap.Round; p.LineJoin = LineJoin.Round;
                            g.DrawLines(p, new PointF[]
                            {
                                new PointF(ccx - 4.6f * s, ccy + 0.2f * s),
                                new PointF(ccx - 1.2f * s, ccy + 3.5f * s),
                                new PointF(ccx + 4.8f * s, ccy - 3.4f * s)
                            });
                        }
                    }
                }
                else
                {
                    Ui.StrokeCircle(g, ccx, ccy, 10f, hover ? Ui.Accent : Ui.BorderStrong, 1.4f);
                }

                int count = Catalog.PresetTweakIds(info.Key, Host.Os.Build).Count;
                string ct = count + " tweaks";
                Ui.Label(g, ct, mf, selected ? Ui.TextSoft : Ui.TextMuted, r.X + 18f, r.Y + 37f);
                if (info.Recommended)
                {
                    float rx = r.X + 18f + Ui.TW(g, ct, mf) + 9f;
                    string rt = "Recommended";
                    float rw = Ui.PillWidth(g, rt, recF, 8f);
                    if (rx + rw < r.Right - 44f)
                    {
                        Ui.Pill(g, rt, recF, rx, r.Y + 34f, Ui.A(Ui.Accent, 18), Ui.Accent, 20f, 8f);
                    }
                }

                Ui.DrawWrapped(g, info.Description, df, selected ? Ui.TextSoft : Color.FromArgb(140, 155, 173),
                    r.X + 18f, r.Y + 59f, r.Width - 36f, 15.2f, 3);
            }
        }

        private void PaintPlan(Graphics g)
        {
            float right = MarginX + ContentW;
            Ui.Label(g, "YOUR PLAN", Ui.F(FontKind.Semi, 9.8f), Ui.TextMuted, MarginX + 2f, _planLabelY + 2f);
            Ui.TextCenterXRight(g, "Updates as you toggle  ·  saved on this PC", Ui.F(FontKind.Regular, 10.4f), Ui.TextMuted, right, _planLabelY + 2f);

            // Plan card
            RectangleF r = _planRect;
            Ui.FillRound(g, r, 15f, Ui.Card);
            Ui.StrokeRound(g, r, 15f, Ui.Border, 1f);
            Ui.Label(g, "Plan summary", Ui.F(FontKind.Semi, 14.5f), Ui.Text, r.X + 20f, r.Y + 15f);

            Color presetColor = Host.Preset == "custom" ? Ui.Amber : Ui.Accent;
            string presetText = Host.Preset == "custom" ? "Custom" : Catalog.PresetLabel(Host.Preset);
            Font ppf = Ui.F(FontKind.Semi, 9.6f);
            float ppw = Ui.PillWidth(g, presetText, ppf, 9f);
            Ui.Pill(g, presetText, ppf, r.Right - 20f - ppw, r.Y + 14f, Ui.A(presetColor, 20), presetColor, 22f, 9f);

            float rowY = r.Y + 46f;
            float rowH = 40f;
            float trackW = 96f;
            float trackX = r.Right - 20f - trackW;

            float[] live = PlanRatios();
            float pr0 = _planShown[0] < 0f ? live[0] : _planShown[0];
            float pr1 = _planShown[1] < 0f ? live[1] : _planShown[1];
            float pr2 = _planShown[2] < 0f ? live[2] : _planShown[2];
            float pr3 = _planShown[3] < 0f ? live[3] : _planShown[3];
            PaintPlanRow(g, r, rowY, rowH, "privacy", Ui.Blue, "Privacy & telemetry",
                Host.TweaksSelectedInGroup("privacy") + " of " + Host.TweaksApplicableInGroup("privacy") + " tweaks selected",
                pr0, trackX, trackW);
            PaintPlanRow(g, r, rowY + rowH, rowH, "performance", Ui.Amber, "Performance & responsiveness",
                Host.TweaksSelectedInGroup("performance") + " of " + Host.TweaksApplicableInGroup("performance") + " tweaks selected",
                pr1, trackX, trackW);
            PaintPlanRow(g, r, rowY + rowH * 2f, rowH, "gamepad", Ui.Rose, "Gaming & latency",
                Host.TweaksSelectedInGroup("gaming") + " of " + Host.TweaksApplicableInGroup("gaming") + " tweaks selected",
                pr2, trackX, trackW);
            int appSel = Host.SelectedAppsCount;
            string appSub = appSel == 0 ? "No apps queued" : (appSel == 1 ? "1 app queued for removal" : appSel + " apps queued for removal");
            PaintPlanRow(g, r, rowY + rowH * 3f, rowH, "apps", Ui.Violet, "App removal", appSub, pr3, trackX, trackW);

            using (Pen line = new Pen(Color.FromArgb(24, 36, 52), 1f)) g.DrawLine(line, r.X + 20f, r.Y + 212f, r.Right - 20f, r.Y + 212f);

            string[] items = new string[] { "Local backup first", "One-click undo", "No account needed" };
            Font af = Ui.F(FontKind.Regular, 10.2f);
            float avail = r.Width - 40f;
            float totalW = 0f;
            float[] widths = new float[items.Length];
            for (int i = 0; i < items.Length; i++) { widths[i] = 13f + 6f + Ui.TW(g, items[i], af); totalW += widths[i]; }
            float gap = (avail - totalW) / 2f;
            if (gap < 6f) gap = 6f;
            if (gap > 26f) gap = 26f;
            float ax = r.X + 20f;
            float acy = r.Y + 236f;
            for (int i = 0; i < items.Length; i++)
            {
                Icons.Draw(g, "check", new RectangleF(ax, acy - 6.5f, 13f, 13f), Ui.Accent);
                Ui.TextLeftMiddle(g, items[i], af, Ui.TextMuted, ax + 19f, acy);
                ax += widths[i] + gap;
            }

            // This PC card
            RectangleF pc = _pcRect;
            Ui.FillRound(g, pc, 15f, Ui.Card);
            Ui.StrokeRound(g, pc, 15f, Ui.Border, 1f);
            Ui.Label(g, "This PC", Ui.F(FontKind.Semi, 14.5f), Ui.Text, pc.X + 20f, pc.Y + 15f);
            Color accessColor = Host.IsAdmin ? Ui.Green : Ui.Amber;
            string accessText = Host.IsAdmin ? "Administrator" : "Standard user";
            Font apf = Ui.F(FontKind.Semi, 9.5f);
            float apw = Ui.PillWidth(g, accessText, apf, 9f);
            Ui.Pill(g, accessText, apf, pc.Right - 20f - apw, pc.Y + 14f, Ui.A(accessColor, 20), accessColor, 22f, 9f);

            float py = pc.Y + 48f;
            float prh = 32f;
            PaintPcRow(g, pc, py, prh, "Operating system", Host.Os.Caption, Ui.TextSoft, false);
            PaintPcRow(g, pc, py + prh, prh, "Version", Host.Os.Version, Ui.TextSoft, true);
            PaintPcRow(g, pc, py + prh * 2f, prh, "Architecture", Host.Os.Architecture, Ui.TextSoft, false);
            PaintPcRow(g, pc, py + prh * 3f, prh, "Access", Host.IsAdmin ? "Administrator" : "Standard user", accessColor, false);
            string backupText = "None yet";
            Color backupColor = Ui.TextMuted;
            if (Host.Backups.Count > 0)
            {
                BackupSession b = Host.Backups[0];
                DateTime today = DateTime.Today;
                if (b.Created.Date == today) backupText = "Today, " + b.Created.ToString("HH:mm");
                else if (b.Created.Date == today.AddDays(-1)) backupText = "Yesterday, " + b.Created.ToString("HH:mm");
                else backupText = b.Created.ToString("MMM d, HH:mm");
                bool pending = !b.Reverted && b.RestorableCount > 0;
                backupColor = pending ? Ui.Amber : Ui.TextMuted;
                if (pending) backupText = backupText + "  ·  undo ready";
            }
            PaintPcRow(g, pc, py + prh * 4f, prh, "Last backup", backupText, backupColor, true);
        }

        private void PaintPlanRow(Graphics g, RectangleF card, float y, float rowH, string icon, Color color, string title, string sub, float ratio, float trackX, float trackW)
        {
            float cy = y + rowH / 2f;
            Ui.FillRound(g, card.X + 20f, cy - 13f, 26f, 26f, 8f, Ui.A(color, 22));
            Icons.Draw(g, icon, new RectangleF(card.X + 25f, cy - 8f, 16f, 16f), color);
            float textMax = trackX - 14f - (card.X + 56f);
            Ui.Label(g, Ui.Ellipsize(g, title, Ui.F(FontKind.Semi, 12.2f), textMax), Ui.F(FontKind.Semi, 12.2f), Ui.Text, card.X + 56f, y + 4f);
            Ui.Label(g, Ui.Ellipsize(g, sub, Ui.F(FontKind.Regular, 10.4f), textMax), Ui.F(FontKind.Regular, 10.4f), Ui.TextMuted, card.X + 56f, y + 21f);

            if (ratio < 0f) ratio = 0f;
            if (ratio > 1f) ratio = 1f;
            Ui.FillRound(g, trackX, cy - 2.5f, trackW, 5f, 2.5f, Color.FromArgb(14, 255, 255, 255));
            if (ratio > 0.004f)
            {
                float fw = Math.Max(5f, trackW * ratio);
                Ui.FillRound(g, trackX, cy - 2.5f, fw, 5f, 2.5f, color);
                Ui.FillCircle(g, trackX + fw, cy, 4.4f, Ui.Card);
                Ui.FillCircle(g, trackX + fw, cy, 2.8f, color);
            }
        }

        private void PaintPcRow(Graphics g, RectangleF card, float y, float rowH, string label, string value, Color valueColor, bool ellipsize)
        {
            float cy = y + rowH / 2f;
            Ui.TextLeftMiddle(g, label, Ui.F(FontKind.Regular, 10.8f), Ui.TextMuted, card.X + 20f, cy);
            Font vf = Ui.F(FontKind.Semi, 11.2f);
            float leftEdge = card.X + 20f + Math.Max(Ui.TW(g, "Operating system", Ui.F(FontKind.Regular, 10.8f)), Ui.TW(g, "Architecture", Ui.F(FontKind.Regular, 10.8f))) + 14f;
            float maxW = card.Right - 20f - leftEdge;
            string text = ellipsize ? Ui.Ellipsize(g, value, vf, maxW) : value;
            Ui.TextCenterXRightMiddle(g, text, vf, valueColor, card.Right - 20f, cy);
            using (Pen line = new Pen(Color.FromArgb(21, 32, 46), 1f)) g.DrawLine(line, card.X + 20f, y + rowH, card.Right - 20f, y + rowH);
        }

        private void PaintHealth(Graphics g)
        {
            HealthReport health = Host.Health;
            RectangleF r = _healthRect;
            Ui.Label(g, "PC HEALTH CHECK", Ui.F(FontKind.Semi, 9.8f), Ui.TextMuted, MarginX + 2f, _healthLabelY + 2f);
            string meta = health.GoodCount + " passing";
            if (health.NoticeCount > 0) meta += "  ·  " + PageDraw.Plural(health.NoticeCount, "notice", "notices");
            if (health.WarningCount > 0) meta += "  ·  " + PageDraw.Plural(health.WarningCount, "warning", "warnings");
            Ui.TextCenterXRight(g, meta + "  ·  checked live", Ui.F(FontKind.Regular, 10.4f), Ui.TextMuted, MarginX + ContentW, _healthLabelY + 2f);

            Ui.FillRound(g, r, 15f, Ui.Card);
            Ui.StrokeRound(g, r, 15f, Ui.Border, 1f);

            Color scoreColor = health.Score >= 90 ? Ui.Green : (health.Score >= 70 ? Ui.Amber : Ui.Red);
            float leftW = 196f;
            float midY = r.Y + r.Height / 2f;
            float scx = r.X + leftW / 2f;
            Ui.FillCircle(g, scx, midY - 20f, 40f, Ui.A(scoreColor, 16));
            Ui.TextCenter(g, health.Score.ToString(), Ui.F(FontKind.Semi, 30f), scoreColor, scx, midY - 26f);
            Ui.TextCenter(g, "of 100", Ui.F(FontKind.Regular, 9.4f), Ui.TextMuted, scx, midY + 4f);
            Ui.TextCenter(g, health.Summary, Ui.F(FontKind.Semi, 10.6f), scoreColor, scx, midY + 28f);
            using (Pen line = new Pen(Color.FromArgb(24, 36, 52), 1f)) g.DrawLine(line, r.X + leftW, r.Y + 18f, r.X + leftW, r.Bottom - 18f);

            float listX = r.X + leftW + 22f;
            Font tf = Ui.F(FontKind.Semi, 11.5f);
            Font df = Ui.F(FontKind.Regular, 10.3f);
            Font af = Ui.F(FontKind.Semi, 10.2f);
            for (int i = 0; i < _healthFindings.Count; i++)
            {
                HealthFinding f = _healthFindings[i];
                float rowY = r.Y + 12f + i * 42f;
                float cy = rowY + 19f;
                Color tone = f.Severity == HealthInspector.SeverityWarning ? Ui.Red : (f.Severity == HealthInspector.SeverityNotice ? Ui.Amber : Ui.Green);
                string icon = f.Severity == HealthInspector.SeverityWarning ? "warn" : (f.Severity == HealthInspector.SeverityNotice ? "info" : "check");
                Ui.FillCircle(g, listX + 10f, cy, 11f, Ui.A(tone, 24));
                Icons.Draw(g, icon, new RectangleF(listX + 3.5f, cy - 6.5f, 13f, 13f), tone);
                RectangleF ar = i < _healthActions.Count ? _healthActions[i] : RectangleF.Empty;
                float textMax = (ar.IsEmpty ? r.Right - 20f : ar.X - 12f) - (listX + 30f);
                Ui.Label(g, Ui.Ellipsize(g, f.Title, tf, textMax), tf, Ui.Text, listX + 30f, rowY + 1f);
                Ui.Label(g, Ui.Ellipsize(g, f.Detail, df, textMax), df, Ui.TextMuted, listX + 30f, rowY + 19f);
                if (!ar.IsEmpty)
                {
                    string id = "health:" + f.Id;
                    bool hover = IsHoverId(id);
                    bool press = IsPressedId(id);
                    if (hover || press) Ui.FillRound(g, ar, 9f, press ? Ui.A(Ui.Accent, 34) : Ui.A(Ui.Accent, 22));
                    string label = string.IsNullOrEmpty(f.ActionLabel) ? "Open" : f.ActionLabel;
                    Ui.TextCenterXRightMiddle(g, Ui.Ellipsize(g, label, af, ar.Width - 20f), af, Ui.Accent, ar.Right - 10f, ar.Y + ar.Height / 2f);
                }
                if (i < _healthFindings.Count - 1)
                {
                    using (Pen line = new Pen(Color.FromArgb(21, 32, 46), 1f)) g.DrawLine(line, listX + 30f, rowY + 40f, r.Right - 20f, rowY + 40f);
                }
            }
        }

        protected override void PaintBody(Graphics g, float w)
        {
            PaintHero(g);
            PaintPresets(g);
            PaintPlan(g);
            PaintHealth(g);
        }
    }

    public sealed class TweakPage : PageView
    {
        private sealed class RowLayout
        {
            public TweakDef Tweak;
            public RectangleF Rect;
            public bool Applicable;
        }

        private sealed class SectionLayout
        {
            public string Title;
            public float HeaderY;
            public List<RowLayout> Rows = new List<RowLayout>();
        }

        private readonly string _group;
        private readonly Color _accent;
        private readonly List<SectionLayout> _sections = new List<SectionLayout>();
        private readonly Dictionary<string, float> _anim = new Dictionary<string, float>();
        private readonly Dictionary<string, float> _animTarget = new Dictionary<string, float>();
        private readonly Dictionary<string, int> _animDelay = new Dictionary<string, int>();
        private RectangleF _introRect;
        private RectangleF _groupAllRect;
        private RectangleF _searchRect;
        private RectangleF _searchClearRect;
        private float _footerY;
        private string _query = "";
        private bool _searchFocused;
        private int _shownCount;
        private int _matchCount;

        public TweakPage(MainForm host, string group) : base(host)
        {
            _group = group;
            _accent = group == "privacy" ? Ui.Blue : (group == "gaming" ? Ui.Rose : Ui.Amber);
        }

        protected override string PageTitle
        {
            get
            {
                if (_group == "privacy") return "Privacy & telemetry";
                if (_group == "gaming") return "Gaming & latency";
                return "Performance & responsiveness";
            }
        }

        protected override string PageSubtitle
        {
            get
            {
                if (_group == "privacy") return "Cut off telemetry, personalization and background data collection.";
                if (_group == "gaming") return "Tune scheduling, graphics and capture settings for smoother gameplay.";
                return "Reduce background work and shell delays without breaking Windows.";
            }
        }

        private string IntroText
        {
            get
            {
                if (_group == "privacy")
                    return "Recommended tweaks are safe for most people. Optional and Advanced ones are clearly marked, and everything is backed up first.";
                if (_group == "gaming")
                    return "Game Mode and GPU scheduling help most PCs; Game DVR, Xbox services and capture tips are optional and fully reversible.";
                return "Tweaks that need a newer Windows build stay greyed out and are skipped automatically. Everything can be undone from Backup & restore.";
            }
        }

        protected override bool WantsAmbient
        {
            get { return _searchFocused; }
        }

        private bool MatchesQuery(TweakDef t)
        {
            if (string.IsNullOrEmpty(_query)) return true;
            if (t.Title.IndexOf(_query, StringComparison.OrdinalIgnoreCase) >= 0) return true;
            if (t.Description.IndexOf(_query, StringComparison.OrdinalIgnoreCase) >= 0) return true;
            if (t.Id.IndexOf(_query, StringComparison.OrdinalIgnoreCase) >= 0) return true;
            if (t.Section.IndexOf(_query, StringComparison.OrdinalIgnoreCase) >= 0) return true;
            return false;
        }

        private void FocusSearch()
        {
            if (!_searchFocused)
            {
                _searchFocused = true;
                LayoutDirty = true;
                Invalidate();
                StartAnimation();
            }
        }

        private void UnfocusSearch()
        {
            if (_searchFocused)
            {
                _searchFocused = false;
                LayoutDirty = true;
                Invalidate();
            }
        }

        private void OnQueryChanged()
        {
            Scroll = 0f;
            LayoutDirty = true;
            Invalidate();
            if (_searchFocused) StartAnimation();
        }

        public void SetSearchQuery(string query)
        {
            _query = (query ?? "").Trim();
            if (_query.Length > 64) _query = _query.Substring(0, 64);
            OnQueryChanged();
        }

        protected override bool OnPageKeyDown(KeyEventArgs e)
        {
            if (e.KeyCode == Keys.F && e.Control)
            {
                FocusSearch();
                return true;
            }
            if (!_searchFocused) return false;
            if (e.KeyCode == Keys.Escape)
            {
                if (_query.Length > 0)
                {
                    _query = "";
                    OnQueryChanged();
                }
                else
                {
                    UnfocusSearch();
                }
                return true;
            }
            if (e.KeyCode == Keys.Enter)
            {
                UnfocusSearch();
                return true;
            }
            if (e.KeyCode == Keys.Back)
            {
                if (_query.Length > 0)
                {
                    _query = _query.Substring(0, _query.Length - 1);
                    OnQueryChanged();
                }
                return true;
            }
            if (e.KeyCode == Keys.Left || e.KeyCode == Keys.Right || e.KeyCode == Keys.Home || e.KeyCode == Keys.End || e.KeyCode == Keys.Delete)
            {
                return true;
            }
            return false;
        }

        protected override bool OnPageKeyPress(KeyPressEventArgs e)
        {
            if (!_searchFocused) return false;
            char c = e.KeyChar;
            if (c >= ' ' && c != (char)127)
            {
                if (_query.Length < 64)
                {
                    _query += c;
                    OnQueryChanged();
                }
                return true;
            }
            return false;
        }

        private float AnimProgress(string id)
        {
            float v;
            if (_anim.TryGetValue(id, out v)) return v;
            return Host.IsTweakSelected(id) ? 1f : 0f;
        }

        private void ResetAnimation()
        {
            _anim.Clear();
            _animTarget.Clear();
            _animDelay.Clear();
        }

        public override void RefreshData()
        {
            ResetAnimation();
            base.RefreshData();
        }

        private void ToggleGroupAll()
        {
            int applicable = Host.TweaksApplicableInGroup(_group);
            bool allOn = applicable > 0 && Host.TweaksSelectedInGroup(_group) >= applicable;
            bool target = !allOn;
            List<string> ids = new List<string>();
            Dictionary<string, float> from = new Dictionary<string, float>();
            foreach (TweakDef t in Catalog.Tweaks)
            {
                if (t.Group != _group || !t.IsApplicable(Host.Os.Build)) continue;
                if (Host.IsTweakSelected(t.Id) != target)
                {
                    ids.Add(t.Id);
                    from[t.Id] = AnimProgress(t.Id);
                }
            }
            Host.SetTweaksInGroup(_group, target);
            if (!Visible) return;
            for (int i = 0; i < ids.Count; i++)
            {
                _anim[ids[i]] = from[ids[i]];
                _animTarget[ids[i]] = target ? 1f : 0f;
                _animDelay[ids[i]] = Math.Min(i * 2, 22);
            }
            if (_anim.Count > 0) StartAnimation();
        }

        private void OnRowClick(TweakDef t)
        {
            if (!t.IsApplicable(Host.Os.Build)) return;
            float cur = AnimProgress(t.Id);
            bool now = Host.ToggleTweak(t.Id);
            if (!Visible) return;
            _animDelay.Remove(t.Id);
            _anim[t.Id] = cur;
            _animTarget[t.Id] = now ? 1f : 0f;
            StartAnimation();
        }

        protected override void OnResetAnimation()
        {
            ResetAnimation();
        }

        protected override bool OnAnimationTick()
        {
            if (_anim.Count == 0) return false;
            List<string> keys = new List<string>(_anim.Keys);
            for (int i = 0; i < keys.Count; i++)
            {
                string id = keys[i];
                int delay;
                if (_animDelay.TryGetValue(id, out delay) && delay > 0)
                {
                    _animDelay[id] = delay - 1;
                    continue;
                }
                float target = _animTarget[id];
                float v = _anim[id];
                float d = target - v;
                if (Math.Abs(d) < 0.02f)
                {
                    _anim.Remove(id);
                    _animTarget.Remove(id);
                    _animDelay.Remove(id);
                    continue;
                }
                float next = v + Math.Sign(d) * 0.2f;
                if ((d > 0f && next >= target) || (d < 0f && next <= target)) next = target;
                if (next == target)
                {
                    _anim.Remove(id);
                    _animTarget.Remove(id);
                    _animDelay.Remove(id);
                }
                else
                {
                    _anim[id] = next;
                }
            }
            return _anim.Count > 0 || _animDelay.Count > 0;
        }

        protected override void BuildLayout(Graphics g, float w)
        {
            _sections.Clear();
            _groupAllRect = new RectangleF(w - MarginX - 174f - 10f - 104f, 25f, 104f, 40f);
            RegisterHeader("header:groupall", _groupAllRect, delegate { ToggleGroupAll(); });
            float y = 6f;
            _searchRect = new RectangleF(MarginX, y, 320f, 38f);
            _searchClearRect = new RectangleF(_searchRect.Right - 32f, _searchRect.Y + 5f, 28f, 28f);
            Register("search:box", _searchRect, delegate { FocusSearch(); });
            if (_query.Length > 0) Register("search:clear", _searchClearRect, delegate { _query = ""; OnQueryChanged(); FocusSearch(); });
            y = _searchRect.Bottom + 12f;

            _introRect = new RectangleF(MarginX, y, ContentW, 44f);
            y = _introRect.Bottom + 22f;

            _shownCount = 0;
            _matchCount = 0;
            foreach (string section in Catalog.SectionsForGroup(_group))
            {
                SectionLayout sl = new SectionLayout();
                sl.Title = section;
                sl.HeaderY = y;
                bool any = false;
                float rowY = y + 26f;
                foreach (TweakDef t in Catalog.Tweaks)
                {
                    if (t.Group != _group || t.Section != section) continue;
                    _shownCount++;
                    if (!MatchesQuery(t)) continue;
                    _matchCount++;
                    bool applicable = t.IsApplicable(Host.Os.Build);
                    RowLayout rl = new RowLayout();
                    rl.Tweak = t;
                    rl.Applicable = applicable;
                    rl.Rect = new RectangleF(MarginX, rowY, ContentW, 80f);
                    sl.Rows.Add(rl);
                    if (applicable)
                    {
                        TweakDef captured = t;
                        Register("row:" + t.Id, rl.Rect, delegate { OnRowClick(captured); });
                    }
                    rowY += 80f + 10f;
                    any = true;
                }
                if (!any) continue;
                y = rowY - 10f + 22f;
                _sections.Add(sl);
            }
            _footerY = y;
            ContentHeight = _footerY + 62f;
        }

        private void PaintSearch(Graphics g)
        {
            RectangleF r = _searchRect;
            Ui.FillRound(g, r, 11f, _searchFocused ? Ui.Mix(Ui.CardDeep, _accent, 0.05f) : Ui.CardDeep);
            Ui.StrokeRound(g, r, 11f, _searchFocused ? Ui.A(_accent, 170) : Ui.Border, _searchFocused ? 1.3f : 1f);
            Icons.Draw(g, "search", new RectangleF(r.X + 13f, r.Y + 11f, 16f, 16f), _searchFocused ? _accent : Ui.TextMuted);
            Font qf = Ui.F(FontKind.Regular, 11.8f);
            float tx = r.X + 38f;
            float maxW = (_query.Length > 0 ? _searchClearRect.X : r.Right) - 10f - tx;
            if (_query.Length == 0)
            {
                Ui.TextLeftMiddle(g, "Search tweaks", qf, Ui.TextMuted, tx, r.Y + r.Height / 2f);
            }
            else
            {
                string shown = Ui.Ellipsize(g, _query, qf, maxW);
                Ui.TextLeftMiddle(g, shown, qf, Ui.Text, tx, r.Y + r.Height / 2f);
            }
            if (_searchFocused)
            {
                bool caretOn = ((int)(AmbientTime * 1.9f) & 1) == 0;
                if (caretOn)
                {
                    float cw = _query.Length > 0 ? Ui.TW(g, Ui.Ellipsize(g, _query, qf, maxW), qf) : 0f;
                    float cx = tx + cw + 1.5f;
                    if (cx > r.Right - 36f) cx = r.Right - 36f;
                    using (Pen p = new Pen(Ui.Text, 1.3f)) g.DrawLine(p, cx, r.Y + 11f, cx, r.Bottom - 11f);
                }
            }
            if (_query.Length > 0)
            {
                bool ch = IsHoverId("search:clear");
                if (ch) Ui.FillCircle(g, _searchClearRect.X + 14f, _searchClearRect.Y + 14f, 11f, Color.FromArgb(26, 255, 255, 255));
                Color cc = ch ? Ui.Text : Ui.TextMuted;
                using (Pen p = new Pen(cc, 1.6f))
                {
                    p.StartCap = LineCap.Round; p.EndCap = LineCap.Round;
                    float ccx = _searchClearRect.X + 14f, ccy = _searchClearRect.Y + 14f;
                    g.DrawLine(p, ccx - 4f, ccy - 4f, ccx + 4f, ccy + 4f);
                    g.DrawLine(p, ccx + 4f, ccy - 4f, ccx - 4f, ccy + 4f);
                }
            }
            if (string.IsNullOrEmpty(_query))
            {
                string hint = "Ctrl+F";
                Font hf = Ui.F(FontKind.Semi, 9.2f);
                float hw = Ui.PillWidth(g, hint, hf, 8f);
                Ui.Pill(g, hint, hf, r.Right - 12f - hw, r.Y + 10f, Color.FromArgb(14, 255, 255, 255), Ui.TextMuted, 19f, 8f);
            }
            if (_query.Length > 0)
            {
                string ct = _matchCount + (_matchCount == 1 ? " match" : " matches");
                Ui.TextLeftMiddle(g, ct, Ui.F(FontKind.Regular, 10.6f), Ui.TextMuted, r.Right + 14f, r.Y + r.Height / 2f);
            }
        }

        protected override void PaintHeader(Graphics g, float w)
        {
            int applicable = Host.TweaksApplicableInGroup(_group);
            bool allOn = applicable > 0 && Host.TweaksSelectedInGroup(_group) >= applicable;
            Ui.DrawButton(g, _groupAllRect, allOn ? "All off" : "All on", Ui.F(FontKind.Semi, 11.4f), ButtonStyle.Secondary,
                IsHeaderHover("header:groupall"), IsPressedId("header:groupall"), true);
            PaintHeaderBase(g, w, true);
        }

        protected override void PaintBody(Graphics g, float w)
        {
            PaintSearch(g);

            // intro strip
            Ui.FillRound(g, _introRect, 11f, Color.FromArgb(14, 21, 31));
            Ui.StrokeRound(g, _introRect, 11f, Color.FromArgb(24, 36, 51), 1f);
            Icons.Draw(g, "info", new RectangleF(_introRect.X + 14f, _introRect.Y + 13f, 18f, 18f), Ui.A(_accent, 220));
            float introMax = _introRect.Width - 42f - 16f;
            Ui.TextLeftMiddle(g, Ui.Ellipsize(g, IntroText, Ui.F(FontKind.Regular, 11.5f), introMax), Ui.F(FontKind.Regular, 11.5f), Ui.TextSoft,
                _introRect.X + 42f, _introRect.Y + _introRect.Height / 2f);

            if (_sections.Count == 0)
            {
                RectangleF empty = new RectangleF(MarginX, _introRect.Bottom + 22f, ContentW, 132f);
                Ui.FillRound(g, empty, 13f, Ui.Card);
                Ui.StrokeRound(g, empty, 13f, Ui.Border, 1f);
                Icons.Draw(g, "search", new RectangleF(empty.X + empty.Width / 2f - 13f, empty.Y + 26f, 26f, 26f), Ui.TextMuted);
                Ui.TextCenter(g, "No tweaks match “" + Ui.Ellipsize(g, _query, Ui.F(FontKind.Semi, 12.4f), 300f) + "”", Ui.F(FontKind.Semi, 12.4f), Ui.Text, empty.X + empty.Width / 2f, empty.Y + 74f);
                Ui.TextCenter(g, "Try a different word, or clear the search to see every tweak.", Ui.F(FontKind.Regular, 10.8f), Ui.TextMuted, empty.X + empty.Width / 2f, empty.Y + 98f);
                return;
            }

            Font sectionFont = Ui.F(FontKind.Semi, 9.8f);
            Font titleFont = Ui.F(FontKind.Semi, 13.4f);
            Font badgeFont = Ui.F(FontKind.Semi, 9.2f);
            Font descFont = Ui.F(FontKind.Regular, 11.4f);

            foreach (SectionLayout sl in _sections)
            {
                int on = 0, total = 0;
                foreach (RowLayout rl in sl.Rows)
                {
                    if (!rl.Applicable) continue;
                    total++;
                    if (Host.IsTweakSelected(rl.Tweak.Id)) on++;
                }
                Ui.Label(g, sl.Title.ToUpperInvariant(), sectionFont, Ui.TextMuted, MarginX + 2f, sl.HeaderY + 2f);
                string countText = on + " of " + total + " on";
                Ui.TextCenterXRight(g, countText, Ui.F(FontKind.Regular, 10.2f), on > 0 ? Ui.A(_accent, 235) : Ui.TextMuted, MarginX + ContentW, sl.HeaderY + 1f);

                foreach (RowLayout rl in sl.Rows)
                {
                    TweakDef t = rl.Tweak;
                    RectangleF r = rl.Rect;
                    bool applicable = rl.Applicable;
                    bool selected = applicable && Host.IsTweakSelected(t.Id);
                    bool hover = applicable && IsHoverId("row:" + t.Id);
                    bool pressed = applicable && IsPressedId("row:" + t.Id);
                    float progress = applicable ? AnimProgress(t.Id) : 0f;

                    Color cardBg;
                    if (!applicable) cardBg = Color.FromArgb(13, 19, 28);
                    else if (selected) cardBg = Ui.Mix(Ui.Card, _accent, 0.07f);
                    else if (pressed) cardBg = Color.FromArgb(14, 21, 31);
                    else if (hover) cardBg = Ui.CardHover;
                    else cardBg = Ui.Card;
                    Ui.FillRound(g, r, 13f, cardBg);
                    Color border;
                    if (!applicable) border = Color.FromArgb(22, 32, 46);
                    else if (selected) border = Ui.A(_accent, 122);
                    else if (hover) border = Ui.BorderStrong;
                    else border = Ui.Border;
                    Ui.StrokeRound(g, r, 13f, border, selected ? 1.2f : 1f);

                    float toggleX = r.Right - 20f - 44f;
                    float toggleY = r.Y + (r.Height - 24f) / 2f;
                    float textX = r.X + 20f;
                    float textMax = toggleX - 12f - textX;

                    string title = Ui.Ellipsize(g, t.Title, titleFont, textMax);
                    Ui.Label(g, title, titleFont, applicable ? Ui.Text : Ui.TextMuted, textX, r.Y + 12f);
                    float badgeX = textX + Ui.TW(g, title, titleFont) + 10f;

                    if (applicable)
                    {
                        Color rb, rf;
                        PageDraw.RiskPalette(t.Risk, out rb, out rf);
                        string rlbl = PageDraw.RiskLabel(t.Risk);
                        float rw = Ui.PillWidth(g, rlbl, badgeFont, 8f);
                        if (badgeX + rw <= toggleX - 10f)
                        {
                            Ui.Pill(g, rlbl, badgeFont, badgeX, r.Y + 12f, rb, rf, 20f, 8f);
                        }
                    }
                    else
                    {
                        string rlbl = t.MinBuild >= 26100 ? "Windows 11 24H2+ only" : "Windows 11 only";
                        float rw = Ui.PillWidth(g, rlbl, badgeFont, 8f);
                        if (badgeX + rw <= toggleX - 10f)
                        {
                            Ui.Pill(g, rlbl, badgeFont, badgeX, r.Y + 12f, Color.FromArgb(10, 255, 255, 255), Ui.TextMuted, 20f, 8f);
                        }
                    }

                    Ui.DrawWrapped(g, t.Description, descFont, applicable ? Color.FromArgb(138, 153, 171) : Color.FromArgb(78, 91, 108),
                        textX, r.Y + 38f, textMax, 16.2f, 2);

                    if (applicable)
                    {
                        Ui.Toggle(g, toggleX, toggleY, progress, hover, _accent);
                    }
                    else
                    {
                        Ui.FillRound(g, toggleX, toggleY, 44f, 24f, 12f, Color.FromArgb(24, 33, 47));
                        Ui.FillCircle(g, toggleX + 12f, toggleY + 12f, 9f, Color.FromArgb(72, 86, 103));
                    }
                }
            }

            Ui.DrawWrapped(g, "Changes use official Windows settings, services and scheduled tasks. Sign out or restart to make sure every change is active.",
                Ui.F(FontKind.Regular, 10.8f), Ui.TextMuted, MarginX + 2f, _footerY + 2f, ContentW - 4f, 16.5f, 2);
        }
    }

    public sealed class AppsPage : PageView
    {
        private sealed class AppCard
        {
            public AppDef App;
            public RectangleF Rect;
        }

        private readonly List<AppCard> _cards = new List<AppCard>();
        private readonly Dictionary<string, float> _anim = new Dictionary<string, float>();
        private readonly Dictionary<string, float> _animTarget = new Dictionary<string, float>();
        private RectangleF _toolbarRect;
        private RectangleF _refreshRect;
        private RectangleF _selectRect;
        private RectangleF _clearRect;
        private RectangleF _searchRect;
        private RectangleF _searchClearRect;
        private float _footerY;
        private float _spinAngle;
        private string _query = "";
        private bool _searchFocused;

        public AppsPage(MainForm host) : base(host) { }

        protected override string PageTitle { get { return "Apps"; } }
        protected override string PageSubtitle { get { return "Remove bundled apps that you never use. Reinstall them anytime from the Microsoft Store."; } }
        protected override bool WantsAmbient { get { return Host.IsAppsScanning || _searchFocused; } }

        private bool MatchesQuery(AppDef a)
        {
            if (string.IsNullOrEmpty(_query)) return true;
            if (a.Title.IndexOf(_query, StringComparison.OrdinalIgnoreCase) >= 0) return true;
            if (a.Description.IndexOf(_query, StringComparison.OrdinalIgnoreCase) >= 0) return true;
            if (a.Id.IndexOf(_query, StringComparison.OrdinalIgnoreCase) >= 0) return true;
            return false;
        }

        private void FocusSearch()
        {
            if (!_searchFocused)
            {
                _searchFocused = true;
                LayoutDirty = true;
                Invalidate();
                StartAnimation();
            }
        }

        private void UnfocusSearch()
        {
            if (_searchFocused)
            {
                _searchFocused = false;
                LayoutDirty = true;
                Invalidate();
            }
        }

        private void OnQueryChanged()
        {
            Scroll = 0f;
            LayoutDirty = true;
            Invalidate();
            if (_searchFocused) StartAnimation();
        }

        public void SetSearchQuery(string query)
        {
            _query = (query ?? "").Trim();
            if (_query.Length > 64) _query = _query.Substring(0, 64);
            OnQueryChanged();
        }

        protected override bool OnPageKeyDown(KeyEventArgs e)
        {
            if (e.KeyCode == Keys.F && e.Control)
            {
                FocusSearch();
                return true;
            }
            if (!_searchFocused) return false;
            if (e.KeyCode == Keys.Escape)
            {
                if (_query.Length > 0)
                {
                    _query = "";
                    OnQueryChanged();
                }
                else
                {
                    UnfocusSearch();
                }
                return true;
            }
            if (e.KeyCode == Keys.Enter)
            {
                UnfocusSearch();
                return true;
            }
            if (e.KeyCode == Keys.Back)
            {
                if (_query.Length > 0)
                {
                    _query = _query.Substring(0, _query.Length - 1);
                    OnQueryChanged();
                }
                return true;
            }
            if (e.KeyCode == Keys.Left || e.KeyCode == Keys.Right || e.KeyCode == Keys.Home || e.KeyCode == Keys.End || e.KeyCode == Keys.Delete)
            {
                return true;
            }
            return false;
        }

        protected override bool OnPageKeyPress(KeyPressEventArgs e)
        {
            if (!_searchFocused) return false;
            char c = e.KeyChar;
            if (c >= ' ' && c != (char)127)
            {
                if (_query.Length < 64)
                {
                    _query += c;
                    OnQueryChanged();
                }
                return true;
            }
            return false;
        }

        private float AnimProgress(string id)
        {
            float v;
            if (_anim.TryGetValue(id, out v)) return v;
            return Host.IsAppSelected(id) ? 1f : 0f;
        }

        private void ResetAnimation()
        {
            _anim.Clear();
            _animTarget.Clear();
        }

        public override void RefreshData()
        {
            ResetAnimation();
            base.RefreshData();
            if (Host.IsAppsScanning)
            {
                RunAnimationSpinner();
            }
        }

        private void RunAnimationSpinner()
        {
            StartAnimation();
        }

        private void OnCardClick(AppDef app)
        {
            float cur = AnimProgress(app.Id);
            bool now = Host.ToggleApp(app.Id);
            if (!Visible) return;
            _anim[app.Id] = cur;
            _animTarget[app.Id] = now ? 1f : 0f;
            StartAnimation();
        }

        protected override void OnResetAnimation()
        {
            ResetAnimation();
        }

        protected override bool OnAnimationTick()
        {
            if (_anim.Count > 0)
            {
                List<string> keys = new List<string>(_anim.Keys);
                for (int i = 0; i < keys.Count; i++)
                {
                    string id = keys[i];
                    float target = _animTarget[id];
                    float v = _anim[id];
                    float d = target - v;
                    if (Math.Abs(d) < 0.02f) { _anim.Remove(id); _animTarget.Remove(id); continue; }
                    float next = v + Math.Sign(d) * 0.2f;
                    if ((d > 0f && next >= target) || (d < 0f && next <= target)) next = target;
                    if (next == target) { _anim.Remove(id); _animTarget.Remove(id); }
                    else _anim[id] = next;
                }
            }
            if (Host.IsAppsScanning)
            {
                _spinAngle = (_spinAngle + 24f) % 360f;
                return true;
            }
            return _anim.Count > 0;
        }

        protected override void BuildLayout(Graphics g, float w)
        {
            float y = 6f;
            _searchRect = new RectangleF(MarginX, y, 320f, 38f);
            _searchClearRect = new RectangleF(_searchRect.Right - 32f, _searchRect.Y + 5f, 28f, 28f);
            Register("appsearch:box", _searchRect, delegate { FocusSearch(); });
            if (_query.Length > 0) Register("appsearch:clear", _searchClearRect, delegate { _query = ""; OnQueryChanged(); FocusSearch(); });
            y = _searchRect.Bottom + 10f;
            _toolbarRect = new RectangleF(MarginX, y, ContentW, 62f);
            float btnY = y + 15f;
            _refreshRect = new RectangleF(_toolbarRect.Right - 14f - 106f, btnY, 106f, 32f);
            _selectRect = new RectangleF(_refreshRect.X - 8f - 116f, btnY, 116f, 32f);
            _clearRect = new RectangleF(_selectRect.X - 8f - 68f, btnY, 68f, 32f);
            if (!Host.IsAppsScanning) Register("apps:refresh", _refreshRect, delegate { Host.RefreshApps(); });
            if (Host.SelectedAppsCount > 0) Register("apps:clear", _clearRect, delegate { Host.ClearApps(); });
            if (!Host.IsAppsScanning && Host.AppsScanned && Host.AppsScanError == null && Host.InstalledCatalogCount > 0)
            {
                Register("apps:select-detected", _selectRect, delegate { Host.SelectDetectedApps(); });
            }

            float gridY = _toolbarRect.Bottom + 16f;
            float gapX = 14f, gapY = 12f;
            float cardW = (ContentW - gapX) / 2f;
            float cardH = 88f;
            _cards.Clear();
            for (int i = 0; i < Catalog.Apps.Count; i++)
            {
                AppDef app = Catalog.Apps[i];
                if (!MatchesQuery(app)) continue;
                int col = _cards.Count % 2, row = _cards.Count / 2;
                AppCard c = new AppCard();
                c.App = app;
                c.Rect = new RectangleF(MarginX + col * (cardW + gapX), gridY + row * (cardH + gapY), cardW, cardH);
                _cards.Add(c);
                AppDef captured = c.App;
                Register("app:" + c.App.Id, c.Rect, delegate { OnCardClick(captured); });
            }
            int rows = (_cards.Count + 1) / 2;
            float gridBottom = rows == 0 ? gridY : gridY + rows * cardH + (rows - 1) * gapY;
            _footerY = gridBottom + 22f;
            ContentHeight = _footerY + 56f;
        }

        protected override void PaintHeader(Graphics g, float w)
        {
            PaintHeaderBase(g, w, true);
        }

        protected override void PaintBody(Graphics g, float w)
        {
            bool scanning = Host.IsAppsScanning;
            PaintAppSearch(g);
            Ui.FillRound(g, _toolbarRect, 13f, Ui.Card);
            Ui.StrokeRound(g, _toolbarRect, 13f, Ui.Border, 1f);

            float leftX = _toolbarRect.X + 18f;
            float cy = _toolbarRect.Y + _toolbarRect.Height / 2f;
            if (scanning)
            {
                Ui.Spinner(g, leftX + 10f, cy, 8f, _spinAngle, Ui.Accent, 2.2f);
            }
            else
            {
                Color dot = Host.AppsScanError != null ? Ui.Amber : (Host.AppsScanned ? Ui.Accent : Ui.TextMuted);
                Ui.FillCircle(g, leftX + 10f, cy, 8f, Ui.A(dot, 26));
                Ui.FillCircle(g, leftX + 10f, cy, 4f, dot);
            }

            float textX = leftX + 30f;
            float textRight = _clearRect.X - 14f;
            float textMax = Math.Max(80f, textRight - textX);
            string line1, line2;
            if (scanning)
            {
                line1 = "Scanning installed apps…";
                line2 = "Checking packages for the current user and all users.";
            }
            else if (Host.AppsScanError != null)
            {
                line1 = "Could not finish scanning";
                line2 = "Select Refresh list to try again.";
            }
            else if (!Host.AppsScanned)
            {
                line1 = "Apps not scanned yet";
                line2 = "Select Refresh list to detect which apps are installed.";
            }
            else
            {
                if (_query.Length > 0)
                {
                    line1 = _cards.Count + (_cards.Count == 1 ? " match" : " matches") + " for “" + Ui.Ellipsize(g, _query, Ui.F(FontKind.Regular, 12.3f), 120f) + "”  ·  " + Catalog.Apps.Count + " apps in the list";
                    line2 = Host.SelectedAppsCount + " queued for removal  ·  Search filters the list, not your selection.";
                }
                else
                {
                    line1 = Host.InstalledCatalogCount + " of " + Catalog.Apps.Count + " removable apps found on this PC";
                    line2 = Host.SelectedAppsCount + " queued for removal  ·  Store, Security and essentials are never listed.";
                }
            }
            Ui.TextLeftMiddle(g, Ui.Ellipsize(g, line1, Ui.F(FontKind.Semi, 12.3f), textMax), Ui.F(FontKind.Semi, 12.3f), Ui.Text, textX, cy - 9f);
            Ui.TextLeftMiddle(g, Ui.Ellipsize(g, line2, Ui.F(FontKind.Regular, 10.5f), textMax), Ui.F(FontKind.Regular, 10.5f), Ui.TextMuted, textX, cy + 9f);

            Font bf = Ui.F(FontKind.Semi, 11f);
            Ui.DrawButton(g, _refreshRect, scanning ? "Scanning…" : "Refresh list", bf, ButtonStyle.Secondary,
                IsHoverId("apps:refresh"), IsPressedId("apps:refresh"), HasBodyRegion("apps:refresh"));
            Ui.DrawButton(g, _selectRect, "Select detected", bf, ButtonStyle.Secondary,
                IsHoverId("apps:select-detected"), IsPressedId("apps:select-detected"), HasBodyRegion("apps:select-detected"));
            Ui.DrawButton(g, _clearRect, "Clear", bf, ButtonStyle.Ghost,
                IsHoverId("apps:clear"), IsPressedId("apps:clear"), HasBodyRegion("apps:clear"));

            Font titleFont = Ui.F(FontKind.Semi, 13f);
            Font descFont = Ui.F(FontKind.Regular, 10.9f);
            Font statFont = Ui.F(FontKind.Regular, 10.4f);

            foreach (AppCard c in _cards)
            {
                AppDef app = c.App;
                RectangleF r = c.Rect;
                bool selected = Host.IsAppSelected(app.Id);
                bool hover = IsHoverId("app:" + app.Id);
                bool pressed = IsPressedId("app:" + app.Id);
                float progress = AnimProgress(app.Id);

                Color fill = selected ? Ui.Mix(Ui.Card, Ui.Violet, 0.065f) : (pressed ? Color.FromArgb(14, 21, 31) : (hover ? Ui.CardHover : Ui.Card));
                Ui.FillRound(g, r, 13f, fill);
                Ui.StrokeRound(g, r, 13f, selected ? Ui.A(Ui.Violet, 120) : (hover ? Ui.BorderStrong : Ui.Border), selected ? 1.2f : 1f);

                RectangleF tile = new RectangleF(r.X + 14f, r.Y + 16f, 40f, 40f);
                PageDraw.AppTile(g, tile, app);

                float toggleX = r.Right - 20f - 44f;
                float toggleY = r.Y + 32f;
                float cardTextX = tile.Right + 13f;
                float cardTextMax = toggleX - 12f - cardTextX;

                Ui.Label(g, Ui.Ellipsize(g, app.Title, titleFont, cardTextMax), titleFont, Ui.Text, cardTextX, r.Y + 11f);

                AppPresence presence = Host.GetAppPresence(app.Id);
                string status; Color statusColor;
                if (presence == AppPresence.Scanning) { status = "Checking…"; statusColor = Ui.TextMuted; }
                else if (presence == AppPresence.Installed) { status = "Installed"; statusColor = Ui.Green; }
                else if (presence == AppPresence.Missing) { status = "Not detected"; statusColor = Ui.TextMuted; }
                else { status = "Not scanned"; statusColor = Ui.TextMuted; }
                float scy = r.Y + 40f;
                if (presence == AppPresence.Scanning)
                {
                    float pulse = (float)(Math.Sin(AmbientTime * 5f) * 0.5 + 0.5);
                    Ui.FillCircle(g, cardTextX + 3.5f, scy, 5.5f + pulse * 2.8f, Ui.A(Ui.Accent, 26));
                    Ui.FillCircle(g, cardTextX + 3.5f, scy, 2.6f + pulse * 1.2f, Ui.A(Ui.Accent, 190));
                }
                else
                {
                    Ui.FillCircle(g, cardTextX + 3.5f, scy, 3f, statusColor);
                }
                Ui.TextLeftMiddle(g, status, statFont, presence == AppPresence.Installed ? statusColor : Ui.TextMuted, cardTextX + 12f, scy);

                Ui.DrawWrapped(g, app.Description, descFont, Ui.TextMuted, cardTextX, r.Y + 51f, cardTextMax, 15.5f, 2);

                Ui.Toggle(g, toggleX, toggleY, progress, hover, Ui.Violet);
            }

            if (scanning) PageDraw.Shimmer(g, _toolbarRect, 13f, AmbientTime, Ui.Accent);

            if (_cards.Count == 0 && !scanning)
            {
                RectangleF empty = new RectangleF(MarginX, _toolbarRect.Bottom + 16f, ContentW, 132f);
                Ui.FillRound(g, empty, 13f, Ui.Card);
                Ui.StrokeRound(g, empty, 13f, Ui.Border, 1f);
                Icons.Draw(g, "search", new RectangleF(empty.X + empty.Width / 2f - 13f, empty.Y + 26f, 26f, 26f), Ui.TextMuted);
                Ui.TextCenter(g, "No apps match “" + Ui.Ellipsize(g, _query, Ui.F(FontKind.Semi, 12.4f), 300f) + "”", Ui.F(FontKind.Semi, 12.4f), Ui.Text, empty.X + empty.Width / 2f, empty.Y + 74f);
                Ui.TextCenter(g, "Try a different word, or clear the search to see every app.", Ui.F(FontKind.Regular, 10.8f), Ui.TextMuted, empty.X + empty.Width / 2f, empty.Y + 98f);
            }

            Ui.DrawWrapped(g, "Uninstalled apps can be reinstalled from the Microsoft Store at any time. System components, drivers, Store, Security and Edge are never touched.",
                Ui.F(FontKind.Regular, 10.8f), Ui.TextMuted, MarginX + 2f, _footerY + 2f, ContentW - 4f, 16.5f, 2);
        }

        private void PaintAppSearch(Graphics g)
        {
            RectangleF r = _searchRect;
            Ui.FillRound(g, r, 11f, _searchFocused ? Ui.Mix(Ui.CardDeep, Ui.Violet, 0.05f) : Ui.CardDeep);
            Ui.StrokeRound(g, r, 11f, _searchFocused ? Ui.A(Ui.Violet, 170) : Ui.Border, _searchFocused ? 1.3f : 1f);
            Icons.Draw(g, "search", new RectangleF(r.X + 13f, r.Y + 11f, 16f, 16f), _searchFocused ? Ui.Violet : Ui.TextMuted);
            Font qf = Ui.F(FontKind.Regular, 11.8f);
            float tx = r.X + 38f;
            float maxW = (_query.Length > 0 ? _searchClearRect.X : r.Right) - 10f - tx;
            if (_query.Length == 0)
            {
                Ui.TextLeftMiddle(g, "Search apps", qf, Ui.TextMuted, tx, r.Y + r.Height / 2f);
            }
            else
            {
                string shown = Ui.Ellipsize(g, _query, qf, maxW);
                Ui.TextLeftMiddle(g, shown, qf, Ui.Text, tx, r.Y + r.Height / 2f);
            }
            if (_searchFocused)
            {
                bool caretOn = ((int)(AmbientTime * 1.9f) & 1) == 0;
                if (caretOn)
                {
                    float cw = _query.Length > 0 ? Ui.TW(g, Ui.Ellipsize(g, _query, qf, maxW), qf) : 0f;
                    float cx = tx + cw + 1.5f;
                    if (cx > r.Right - 36f) cx = r.Right - 36f;
                    using (Pen p = new Pen(Ui.Text, 1.3f)) g.DrawLine(p, cx, r.Y + 11f, cx, r.Bottom - 11f);
                }
            }
            if (_query.Length > 0)
            {
                bool ch = IsHoverId("appsearch:clear");
                if (ch) Ui.FillCircle(g, _searchClearRect.X + 14f, _searchClearRect.Y + 14f, 11f, Color.FromArgb(26, 255, 255, 255));
                Color cc = ch ? Ui.Text : Ui.TextMuted;
                using (Pen p = new Pen(cc, 1.6f))
                {
                    p.StartCap = LineCap.Round; p.EndCap = LineCap.Round;
                    float ccx = _searchClearRect.X + 14f, ccy = _searchClearRect.Y + 14f;
                    g.DrawLine(p, ccx - 4f, ccy - 4f, ccx + 4f, ccy + 4f);
                    g.DrawLine(p, ccx + 4f, ccy - 4f, ccx - 4f, ccy + 4f);
                }
            }
            else
            {
                string hint = "Ctrl+F";
                Font hf = Ui.F(FontKind.Semi, 9.2f);
                float hw = Ui.PillWidth(g, hint, hf, 8f);
                Ui.Pill(g, hint, hf, r.Right - 12f - hw, r.Y + 10f, Color.FromArgb(14, 255, 255, 255), Ui.TextMuted, 19f, 8f);
            }
        }
    }

    public sealed class CleanupPage : PageView
    {
        private sealed class CleanupRow
        {
            public CleanupTarget Target;
            public RectangleF Rect;
        }

        private readonly List<CleanupRow> _rows = new List<CleanupRow>();
        private readonly Dictionary<string, float> _anim = new Dictionary<string, float>();
        private readonly Dictionary<string, float> _animTarget = new Dictionary<string, float>();
        private RectangleF _summaryRect;
        private RectangleF _cleanRect;
        private RectangleF _scanRect;
        private float _footerY;
        private float _spinAngle;
        private double _shownBytes = -1;

        public CleanupPage(MainForm host) : base(host) { }

        protected override string PageTitle { get { return "Cleanup"; } }
        protected override string PageSubtitle { get { return "Reclaim disk space from temporary files and rebuildable caches. Nothing personal is touched."; } }
        protected override bool ShowApply { get { return false; } }
        protected override bool WantsAmbient { get { return Host.IsCleanupWorking || (_shownBytes >= 0 && Math.Abs(Host.CleanupSelectedBytes - _shownBytes) > 0.5); } }

        private float AnimProgress(string id)
        {
            float v;
            if (_anim.TryGetValue(id, out v)) return v;
            return Host.IsCleanupSelected(id) ? 1f : 0f;
        }

        private void ResetAnimation()
        {
            _anim.Clear();
            _animTarget.Clear();
        }

        public override void RefreshData()
        {
            ResetAnimation();
            base.RefreshData();
            if (Host.CleanupScanned)
            {
                if (_shownBytes < 0) _shownBytes = 0;
            }
            else
            {
                _shownBytes = -1;
            }
            if (Host.IsCleanupWorking || (_shownBytes >= 0 && Math.Abs(Host.CleanupSelectedBytes - _shownBytes) > 0.5)) StartAnimation();
        }

        private void OnRowClick(CleanupTarget target)
        {
            float cur = AnimProgress(target.Id);
            bool now = Host.ToggleCleanup(target.Id);
            if (!Visible) return;
            _anim[target.Id] = cur;
            _animTarget[target.Id] = now ? 1f : 0f;
            StartAnimation();
        }

        protected override void OnResetAnimation()
        {
            ResetAnimation();
        }

        protected override bool OnAnimationTick()
        {
            if (_anim.Count > 0)
            {
                List<string> keys = new List<string>(_anim.Keys);
                for (int i = 0; i < keys.Count; i++)
                {
                    string id = keys[i];
                    float target = _animTarget[id];
                    float v = _anim[id];
                    float d = target - v;
                    if (Math.Abs(d) < 0.02f) { _anim.Remove(id); _animTarget.Remove(id); continue; }
                    float next = v + Math.Sign(d) * 0.2f;
                    if ((d > 0f && next >= target) || (d < 0f && next <= target)) next = target;
                    if (next == target) { _anim.Remove(id); _animTarget.Remove(id); }
                    else _anim[id] = next;
                }
            }
            if (Host.IsCleanupWorking)
            {
                _spinAngle = (_spinAngle + 22f) % 360f;
                return true;
            }
            if (_shownBytes >= 0)
            {
                double target = Host.CleanupSelectedBytes;
                double d = target - _shownBytes;
                if (Math.Abs(d) > 0.5)
                {
                    _shownBytes += d * 0.16;
                    if (Math.Abs(target - _shownBytes) < 1.0) _shownBytes = target;
                }
            }
            return _anim.Count > 0 || (_shownBytes >= 0 && Math.Abs(Host.CleanupSelectedBytes - _shownBytes) > 0.5);
        }

        private static string TargetIcon(string id)
        {
            if (id == "user-temp") return "temp";
            if (id == "windows-temp") return "window";
            if (id == "crash-dumps") return "dump";
            if (id == "thumb-cache") return "image";
            if (id == "d3d-cache") return "chip";
            if (id == "gpu-caches") return "zap";
            if (id == "inet-cache") return "globe";
            if (id == "wer-reports") return "report";
            if (id == "do-cache") return "globe";
            if (id == "update-cache") return "refresh";
            return "trash";
        }

        private static Color TargetTone(string id)
        {
            if (id == "user-temp") return Ui.Blue;
            if (id == "windows-temp") return Ui.Accent;
            if (id == "crash-dumps") return Ui.Amber;
            if (id == "thumb-cache") return Ui.Violet;
            if (id == "d3d-cache") return Ui.Blue;
            if (id == "gpu-caches") return Ui.Violet;
            if (id == "inet-cache") return Ui.Blue;
            if (id == "wer-reports") return Ui.Amber;
            if (id == "do-cache") return Ui.Accent;
            if (id == "update-cache") return Ui.Blue;
            return Ui.Rose;
        }

        protected override void BuildLayout(Graphics g, float w)
        {
            float y = 6f;
            _summaryRect = new RectangleF(MarginX, y, ContentW, 134f);
            _cleanRect = new RectangleF(_summaryRect.Right - 22f - 152f, y + 22f, 152f, 38f);
            _scanRect = new RectangleF(_cleanRect.X - 10f - 106f, y + 22f, 106f, 38f);
            bool working = Host.IsCleanupWorking;
            if (!working)
            {
                Register("cleanup:scan", _scanRect, delegate { Host.RequestCleanupScan(); });
                if (Host.CleanupSelectionCount > 0) Register("cleanup:clean", _cleanRect, delegate { Host.RequestCleanup(); });
            }

            y = _summaryRect.Bottom + 18f;
            _rows.Clear();
            foreach (CleanupTarget t in CleanupService.Targets)
            {
                CleanupRow row = new CleanupRow();
                row.Target = t;
                row.Rect = new RectangleF(MarginX, y, ContentW, 78f);
                _rows.Add(row);
                if (!working)
                {
                    CleanupTarget captured = t;
                    Register("cleanup:" + t.Id, row.Rect, delegate { OnRowClick(captured); });
                }
                y += 78f + 10f;
            }
            _footerY = y - 10f + 22f;
            ContentHeight = _footerY + 56f;
        }

        protected override void PaintHeader(Graphics g, float w)
        {
            PaintHeaderBase(g, w, false);
        }

        protected override void PaintBody(Graphics g, float w)
        {
            bool scanning = Host.IsCleanupScanning;
            bool cleaning = Host.IsCleanupBusy;
            bool working = scanning || cleaning;

            RectangleF s = _summaryRect;
            Ui.FillRoundGradient(g, s, 15f, Ui.Mix(Ui.Card, Ui.Accent, 0.13f), Color.FromArgb(15, 23, 35));
            Ui.StrokeRound(g, s, 15f, Ui.A(Ui.Accent, 42), 1f);

            float x = s.X + 22f;
            Ui.Label(g, "RECLAIMABLE SPACE", Ui.F(FontKind.Semi, 9.8f), Ui.TextMuted, x, s.Y + 17f);
            if (working)
            {
                float lw = Ui.TW(g, "RECLAIMABLE SPACE", Ui.F(FontKind.Semi, 9.8f));
                Ui.Spinner(g, x + lw + 16f, s.Y + 24f, 6f, _spinAngle, Ui.Accent, 2f);
            }

            string big;
            if (Host.CleanupScanned) big = ByteFormat.Format((long)Math.Round(_shownBytes < 0 ? 0 : _shownBytes));
            else big = "—";
            Font bigFont = Ui.F(FontKind.Semi, 29f);
            Ui.Label(g, big, bigFont, Host.CleanupScanned ? Ui.Text : Ui.TextMuted, x, s.Y + 33f);

            string sub;
            if (cleaning) sub = "Cleaning selected locations…";
            else if (scanning) sub = Host.CleanupScanned ? "Refreshing sizes…" : "Measuring temporary files and caches…";
            else if (!Host.CleanupScanned) sub = "Run a scan to see how much space can be freed.";
            else if (Host.CleanupSelectionCount == 0) sub = "No locations selected. Turn on what you want to clean.";
            else sub = "Selected across " + Host.CleanupSelectionCount + " of " + CleanupService.Targets.Length + " locations.";
            Ui.Label(g, Ui.Ellipsize(g, sub, Ui.F(FontKind.Regular, 11.4f), s.Width - 44f), Ui.F(FontKind.Regular, 11.4f), Ui.TextSoft, x, s.Y + 80f);

            if (!working && !string.IsNullOrEmpty(Host.CleanupBanner))
            {
                Icons.Draw(g, "check", new RectangleF(x, s.Y + 104f, 13f, 13f), Ui.Accent);
                Ui.TextLeftMiddle(g, Ui.Ellipsize(g, Host.CleanupBanner, Ui.F(FontKind.Regular, 10.8f), s.Width - 44f - 20f), Ui.F(FontKind.Regular, 10.8f), Ui.Accent, x + 20f, s.Y + 111f);
            }
            else
            {
                Ui.TextLeftMiddle(g, Ui.Ellipsize(g, "Only checked locations are touched. A confirmation is shown before anything is deleted.", Ui.F(FontKind.Regular, 10.6f), s.Width - 44f), Ui.F(FontKind.Regular, 10.6f), Ui.TextMuted, x, s.Y + 111f);
            }

            Font bf = Ui.F(FontKind.Semi, 11.6f);
            Ui.DrawButton(g, _cleanRect, cleaning ? "Cleaning…" : "Clean selected", bf, ButtonStyle.Primary,
                IsHoverId("cleanup:clean"), IsPressedId("cleanup:clean"), HasBodyRegion("cleanup:clean"));
            Ui.DrawButton(g, _scanRect, scanning ? "Scanning…" : (Host.CleanupScanned ? "Scan again" : "Scan"), bf, ButtonStyle.Secondary,
                IsHoverId("cleanup:scan"), IsPressedId("cleanup:scan"), HasBodyRegion("cleanup:scan"));

            Font titleFont = Ui.F(FontKind.Semi, 13f);
            Font descFont = Ui.F(FontKind.Regular, 11.1f);
            Font sizeFont = Ui.F(FontKind.Semi, 10.6f);

            foreach (CleanupRow row in _rows)
            {
                CleanupTarget t = row.Target;
                RectangleF r = row.Rect;
                bool selected = Host.IsCleanupSelected(t.Id);
                bool hover = !working && IsHoverId("cleanup:" + t.Id);
                bool pressed = !working && IsPressedId("cleanup:" + t.Id);
                float progress = AnimProgress(t.Id);
                Color tone = TargetTone(t.Id);

                Color fill = selected ? Ui.Mix(Ui.Card, tone, 0.055f) : (pressed ? Color.FromArgb(14, 21, 31) : (hover ? Ui.CardHover : Ui.Card));
                Ui.FillRound(g, r, 13f, fill);
                Ui.StrokeRound(g, r, 13f, selected ? Ui.A(tone, 110) : (hover ? Ui.BorderStrong : Ui.Border), selected ? 1.2f : 1f);

                Ui.FillRound(g, r.X + 16f, r.Y + 22f, 34f, 34f, 10f, Ui.A(tone, selected ? 30 : 20));
                Icons.Draw(g, TargetIcon(t.Id), new RectangleF(r.X + 23.5f, r.Y + 29.5f, 19f, 19f), tone);

                float toggleX = r.Right - 20f - 44f;
                float toggleY = r.Y + 27f;
                float pillX = toggleX - 14f - 84f;
                float textX = r.X + 62f;
                float textMax = pillX - 12f - textX;

                Ui.Label(g, Ui.Ellipsize(g, t.Title, titleFont, textMax), titleFont, Ui.Text, textX, r.Y + 12f);
                Ui.DrawWrapped(g, t.Description, descFont, Ui.TextMuted, textX, r.Y + 37f, textMax, 16f, 2);

                // size pill
                CleanupItemResult res = null;
                if (Host.CleanupResults != null) Host.CleanupResults.TryGetValue(t.Id, out res);
                string sizeText;
                Color sizeColor;
                if (scanning)
                {
                    sizeText = res != null ? ByteFormat.Format(res.Bytes) : "…";
                    sizeColor = Ui.TextMuted;
                }
                else if (res != null && res.Ok)
                {
                    sizeText = ByteFormat.Format(res.Bytes);
                    sizeColor = res.Bytes > 0 ? Ui.Text : Ui.TextMuted;
                }
                else if (res != null && !res.Ok)
                {
                    sizeText = "Unavailable";
                    sizeColor = Ui.Amber;
                }
                else
                {
                    sizeText = "—";
                    sizeColor = Ui.TextMuted;
                }
                Ui.FillRound(g, pillX, r.Y + 25f, 84f, 28f, 9f, selected ? Ui.A(tone, 22) : Color.FromArgb(8, 255, 255, 255));
                Ui.TextCenter(g, Ui.Ellipsize(g, sizeText, sizeFont, 84f - 12f), sizeFont, sizeColor, pillX + 42f, r.Y + 39.5f);

                Ui.Toggle(g, toggleX, toggleY, progress, hover, tone);
            }

            if (working) PageDraw.Shimmer(g, s, 15f, AmbientTime, Ui.Accent);

            Ui.DrawWrapped(g, "Files in use are skipped. Downloads, documents, browser data and installed apps are never touched.",
                Ui.F(FontKind.Regular, 10.8f), Ui.TextMuted, MarginX + 2f, _footerY + 2f, ContentW - 4f, 16.5f, 2);
        }
    }

    public sealed class ToolsPage : PageView
    {
        private sealed class ToolCard
        {
            public string Id;
            public string Title;
            public string Desc;
            public string Icon;
            public string ActionLabel;
            public int Tone;
            public RectangleF Rect;
        }

        private sealed class ToolGroup
        {
            public string Title;
            public float HeaderY;
            public List<ToolCard> Cards = new List<ToolCard>();
        }

        private readonly List<ToolGroup> _groups = new List<ToolGroup>();
        private RectangleF _accentCardRect;
        private RectangleF _introRect;
        private readonly Dictionary<string, RectangleF> _accentRects = new Dictionary<string, RectangleF>();
        private float _footerY;

        public ToolsPage(MainForm host) : base(host) { }

        protected override string PageTitle { get { return "Tools"; } }
        protected override string PageSubtitle { get { return "Quick maintenance actions and shortcuts to built-in Windows tools."; } }
        protected override bool ShowApply { get { return false; } }

        private static ToolCard Tool(string id, string title, string desc, string icon, string action, int tone)
        {
            ToolCard c = new ToolCard();
            c.Id = id;
            c.Title = title;
            c.Desc = desc;
            c.Icon = icon;
            c.ActionLabel = action;
            c.Tone = tone;
            return c;
        }

        private static List<ToolGroup> BuildToolGroups()
        {
            List<ToolGroup> groups = new List<ToolGroup>();

            ToolGroup maint = new ToolGroup();
            maint.Title = "Maintenance";
            maint.Cards.Add(Tool("restart-explorer", "Restart Explorer", "Restart the Windows shell if the taskbar, Start menu or desktop stops responding.", "window", "Restart", 0));
            maint.Cards.Add(Tool("flush-dns", "Flush DNS cache", "Clear stored DNS lookups to fix stale or unreachable websites.", "globe", "Flush", 1));
            maint.Cards.Add(Tool("temp-folder", "Temp folder", "Open your personal temporary files folder in File Explorer.", "folder", "Open", 4));
            maint.Cards.Add(Tool("startup-apps", "Startup apps", "Open Settings to choose which apps launch when you sign in.", "arrow", "Open", 3));
            maint.Cards.Add(Tool("startup-folder", "Startup folder", "Open the shell:startup folder that launches apps at sign-in.", "folder", "Open", 3));
            groups.Add(maint);

            ToolGroup optimize = new ToolGroup();
            optimize.Title = "Optimize";
            optimize.Cards.Add(Tool("free-ram", "Free up RAM", "Trim process working sets and clear cached standby memory. No apps are closed.", "zap", "Boost", 1));
            optimize.Cards.Add(Tool("battery-report", "Battery report", "Generate an HTML battery health and usage report from powercfg.", "battery", "Create", 3));
            optimize.Cards.Add(Tool("system-report", "System report", "Save OS, hardware, tweaks and backups to a local text file.", "report", "Save", 2));
            optimize.Cards.Add(Tool("export-profile", "Export profile", "Save your tweaks, apps and cleanup choices to a portable file.", "arrow", "Export", 0));
            optimize.Cards.Add(Tool("import-profile", "Import profile", "Load a saved profile from another PC or an earlier setup.", "arrow", "Import", 4));
            groups.Add(optimize);

            ToolGroup tools = new ToolGroup();
            tools.Title = "Windows tools";
            tools.Cards.Add(Tool("services", "Services", "Inspect Windows services and their startup types.", "gear", "Open", 2));
            tools.Cards.Add(Tool("task-scheduler", "Task Scheduler", "Browse scheduled tasks and automation triggers.", "clock", "Open", 4));
            tools.Cards.Add(Tool("system-restore", "System Restore", "Create or roll back to a restore point on this PC.", "restore", "Open", 0));
            tools.Cards.Add(Tool("windows-update", "Windows Update", "Open Windows Update settings to check for updates.", "refresh", "Open", 1));
            tools.Cards.Add(Tool("programs-features", "Programs & features", "Uninstall classic desktop programs from Control Panel.", "apps", "Open", 3));
            tools.Cards.Add(Tool("event-viewer", "Event Viewer", "Read Windows logs for errors and warnings.", "report", "Open", 5));
            tools.Cards.Add(Tool("resmon", "Resource Monitor", "Watch CPU, memory, disk and network in real time.", "activity", "Open", 1));
            tools.Cards.Add(Tool("msinfo", "System Information", "Open the full msinfo32 hardware and software summary.", "info", "Open", 2));
            groups.Add(tools);

            ToolGroup sys = new ToolGroup();
            sys.Title = "System";
            sys.Cards.Add(Tool("task-manager", "Task Manager", "See running apps, processes and performance at a glance.", "activity", "Open", 0));
            sys.Cards.Add(Tool("device-manager", "Device Manager", "Check hardware devices, drivers and their status.", "chip", "Open", 2));
            sys.Cards.Add(Tool("power-options", "Power options", "Open Windows power plan settings.", "battery", "Open", 3));
            sys.Cards.Add(Tool("disk-management", "Disk Management", "Inspect drives, partitions and volumes.", "disk", "Open", 4));
            sys.Cards.Add(Tool("store", "Microsoft Store", "Open the Store to reinstall apps you removed.", "apps", "Open", 1));
            sys.Cards.Add(Tool("data-folder", "Lumen data folder", "Open Lumen's local backups, reports and settings folder.", "folder", "Open", 5));
            groups.Add(sys);

            ToolGroup lumen = new ToolGroup();
            lumen.Title = "Lumen";
            lumen.Cards.Add(Tool("check-update", "Check for updates", "Ask GitHub for the newest Lumen release. Only contacts the network when you click.", "refresh", "Check", 1));
            lumen.Cards.Add(Tool("whats-new", "What's new", "See everything added in Lumen 1.2.", "sparkle", "View", 2));
            lumen.Cards.Add(Tool("reset-selection", "Reset selection", "Go back to the Balanced preset and default cleanup.", "refresh", "Reset", 4));
            groups.Add(lumen);

            return groups;
        }

        public sealed class PaletteEntry
        {
            public string Id;
            public string Title;
            public string Desc;
            public string Icon;
            public int Tone;
        }

        public static List<PaletteEntry> PaletteEntries()
        {
            List<PaletteEntry> list = new List<PaletteEntry>();
            foreach (ToolGroup g in BuildToolGroups())
            {
                foreach (ToolCard c in g.Cards)
                {
                    PaletteEntry e = new PaletteEntry();
                    e.Id = c.Id;
                    e.Title = c.Title;
                    e.Desc = c.Desc;
                    e.Icon = c.Icon;
                    e.Tone = c.Tone;
                    list.Add(e);
                }
            }
            return list;
        }

        private static void DrawToolTile(Graphics g, RectangleF tile, string icon, int tone)
        {
            using (GraphicsPath clip = Ui.RoundPath(tile.X, tile.Y, tile.Width, tile.Height, 12f))
            {
                GraphicsState st = g.Save();
                g.SetClip(clip, CombineMode.Intersect);
                using (LinearGradientBrush bg = new LinearGradientBrush(tile, PageDraw.ToneA(tone), PageDraw.ToneB(tone), 55f))
                {
                    g.FillRectangle(bg, tile);
                }
                using (SolidBrush glow = new SolidBrush(Color.FromArgb(34, 255, 255, 255)))
                {
                    g.FillEllipse(glow, tile.X - tile.Width * 0.2f, tile.Y - tile.Height * 0.35f, tile.Width * 0.9f, tile.Height * 0.9f);
                }
                g.Restore(st);
            }
            Icons.Draw(g, icon, new RectangleF(tile.X + 10f, tile.Y + 10f, 20f, 20f), Color.FromArgb(250, 253, 255));
        }

        protected override void BuildLayout(Graphics g, float w)
        {
            _groups.Clear();
            float y = 6f;
            _accentCardRect = new RectangleF(MarginX, y, ContentW, 76f);
            _accentRects.Clear();
            float sw = 42f, swGap = 12f;
            float totalW = Ui.AccentKeys.Length * sw + (Ui.AccentKeys.Length - 1) * swGap;
            float sx = _accentCardRect.Right - 22f - totalW;
            float sy = _accentCardRect.Y + (_accentCardRect.Height - sw) / 2f;
            for (int i = 0; i < Ui.AccentKeys.Length; i++)
            {
                string key = Ui.AccentKeys[i];
                RectangleF sr = new RectangleF(sx + i * (sw + swGap), sy, sw, sw);
                _accentRects[key] = sr;
                Register("accent:" + key, sr, delegate { Host.SetAccent(key); });
            }
            y = _accentCardRect.Bottom + 14f;
            _introRect = new RectangleF(MarginX, y, ContentW, 44f);
            y = _introRect.Bottom + 24f;
            float gapX = 14f, gapY = 12f;
            float cardW = (ContentW - gapX) / 2f;
            float cardH = 92f;

            foreach (ToolGroup group in BuildToolGroups())
            {
                group.HeaderY = y;
                y += 26f;
                for (int i = 0; i < group.Cards.Count; i++)
                {
                    int col = i % 2, row = i / 2;
                    ToolCard c = group.Cards[i];
                    c.Rect = new RectangleF(MarginX + col * (cardW + gapX), y + row * (cardH + gapY), cardW, cardH);
                    string id = c.Id;
                    Register("tool:" + c.Id, c.Rect, delegate { Host.RunTool(id); });
                }
                int rows = (group.Cards.Count + 1) / 2;
                y += rows * cardH + (rows - 1) * gapY;
                y += 26f;
                _groups.Add(group);
            }
            _footerY = y - 4f;
            ContentHeight = _footerY + 58f;
        }

        protected override void PaintHeader(Graphics g, float w)
        {
            PaintHeaderBase(g, w, false);
        }

        protected override void PaintBody(Graphics g, float w)
        {
            PaintAccentCard(g);
            Ui.FillRound(g, _introRect, 11f, Color.FromArgb(14, 21, 31));
            Ui.StrokeRound(g, _introRect, 11f, Color.FromArgb(24, 36, 51), 1f);
            Icons.Draw(g, "info", new RectangleF(_introRect.X + 14f, _introRect.Y + 13f, 18f, 18f), Ui.A(Ui.Blue, 220));
            float introMax = _introRect.Width - 42f - 16f;
            Ui.TextLeftMiddle(g, Ui.Ellipsize(g, "Shortcuts act on this PC right away. Restart Explorer asks first; tweaks and cleanup live on their own pages.",
                Ui.F(FontKind.Regular, 11.5f), introMax), Ui.F(FontKind.Regular, 11.5f), Ui.TextSoft, _introRect.X + 42f, _introRect.Y + _introRect.Height / 2f);

            Font sectionFont = Ui.F(FontKind.Semi, 9.8f);
            Font titleFont = Ui.F(FontKind.Semi, 13.2f);
            Font descFont = Ui.F(FontKind.Regular, 10.8f);
            Font actionFont = Ui.F(FontKind.Semi, 10.6f);

            foreach (ToolGroup group in _groups)
            {
                Ui.Label(g, group.Title.ToUpperInvariant(), sectionFont, Ui.TextMuted, MarginX + 2f, group.HeaderY + 2f);
                foreach (ToolCard c in group.Cards)
                {
                    RectangleF r = c.Rect;
                    bool hover = IsHoverId("tool:" + c.Id);
                    bool pressed = IsPressedId("tool:" + c.Id);
                    Color tone = PageDraw.ToneMain(c.Tone);
                    Color fill = pressed ? Color.FromArgb(14, 21, 31) : (hover ? Ui.CardHover : Ui.Card);
                    Ui.FillRound(g, r, 13f, fill);
                    Ui.StrokeRound(g, r, 13f, hover ? Ui.A(tone, 130) : Ui.Border, hover ? 1.2f : 1f);

                    RectangleF tile = new RectangleF(r.X + 14f, r.Y + 26f, 40f, 40f);
                    DrawToolTile(g, tile, c.Icon, c.Tone);

                    RectangleF btn = new RectangleF(r.Right - 16f - 84f, r.Y + (r.Height - 30f) / 2f, 84f, 30f);
                    float textX = tile.Right + 13f;
                    float textMax = btn.X - 12f - textX;

                    Ui.Label(g, Ui.Ellipsize(g, c.Title, titleFont, textMax), titleFont, Ui.Text, textX, r.Y + 15f);
                    Ui.DrawWrapped(g, c.Desc, descFont, Ui.TextMuted, textX, r.Y + 38f, textMax, 15.2f, 2);

                    Ui.FillRound(g, btn, 9f, Ui.A(tone, hover ? 34 : 20));
                    Ui.StrokeRound(g, btn, 9f, Ui.A(tone, hover ? 140 : 70), 1f);
                    Color fg = hover ? Ui.Text : tone;
                    float lw = Ui.TW(g, c.ActionLabel, actionFont);
                    float total = lw + 6f + 11f;
                    float ax = btn.X + (btn.Width - total) / 2f;
                    float acy = btn.Y + btn.Height / 2f;
                    Ui.TextLeftMiddle(g, c.ActionLabel, actionFont, fg, ax, acy);
                    Icons.Draw(g, "arrow", new RectangleF(ax + lw + 6f, acy - 5.5f, 11f, 11f), fg);
                }
            }

            Ui.DrawWrapped(g, "Tools run locally and open official Windows utilities. Nothing is changed without a confirmation.",
                Ui.F(FontKind.Regular, 10.8f), Ui.TextMuted, MarginX + 2f, _footerY + 2f, ContentW - 4f, 16.5f, 2);
        }

        private void PaintAccentCard(Graphics g)
        {
            RectangleF c = _accentCardRect;
            Ui.FillRound(g, c, 13f, Ui.Card);
            Ui.StrokeRound(g, c, 13f, Ui.Border, 1f);
            Font tf = Ui.F(FontKind.Semi, 13.2f);
            Ui.Label(g, "Accent color", tf, Ui.Text, c.X + 20f, c.Y + 15f);
            string curName = Ui.AccentNames[Math.Max(0, Array.IndexOf(Ui.AccentKeys, Ui.AccentKey))];
            Ui.Label(g, "Tint buttons, highlights and the gauge with " + curName + ". Saved on this PC.", Ui.F(FontKind.Regular, 10.8f), Ui.TextMuted, c.X + 20f, c.Y + 40f);

            for (int i = 0; i < Ui.AccentKeys.Length; i++)
            {
                string key = Ui.AccentKeys[i];
                RectangleF r;
                if (!_accentRects.TryGetValue(key, out r)) continue;
                Color col = Ui.AccentColorFor(key);
                bool selected = Ui.AccentKey == key;
                bool hover = IsHoverId("accent:" + key);
                bool pressed = IsPressedId("accent:" + key);
                RectangleF circle = new RectangleF(r.X + 3f, r.Y + 3f, r.Width - 6f, r.Height - 6f);
                if (hover || selected) Ui.FillCircle(g, r.X + r.Width / 2f, r.Y + r.Height / 2f, r.Width / 2f, Ui.A(col, selected ? 46 : 30));
                float cs = pressed ? 0.86f : 1f;
                float cr = (r.Width / 2f - 7f) * cs;
                float ccx = r.X + r.Width / 2f, ccy = r.Y + r.Height / 2f;
                Ui.FillCircle(g, ccx, ccy, cr, col);
                if (selected)
                {
                    using (Pen p = new Pen(Ui.AccentInk, 2.1f))
                    {
                        p.StartCap = LineCap.Round; p.EndCap = LineCap.Round; p.LineJoin = LineJoin.Round;
                        g.DrawLines(p, new PointF[]
                        {
                            new PointF(ccx - 4.6f, ccy + 0.2f),
                            new PointF(ccx - 1.2f, ccy + 3.5f),
                            new PointF(ccx + 4.8f, ccy - 3.4f)
                        });
                    }
                }
                else if (hover)
                {
                    Ui.StrokeCircle(g, ccx, ccy, cr + 3.5f, col, 1.4f);
                }
            }
        }
    }

    public sealed class RestorePage : PageView
    {
        private BackupSession _pending;
        private BackupSession _displayed;
        private RectangleF _cardRect;
        private RectangleF _undoRect;
        private RectangleF _rpRect;
        private RectangleF _openRect;
        private float _historyLabelY;
        private float _historyY;
        private float _historyH;
        private float _activityLabelY;
        private float _activityY;
        private float _activityH;
        private List<ActivityLog.Entry> _activity = new List<ActivityLog.Entry>();
        private List<RestorePointInfo> _points = new List<RestorePointInfo>();
        private bool _pointsLoaded;
        private bool _pointsLoading;
        private string _pointsError;
        private int _pointsVersion = -1;
        private float _pointsLabelY;
        private float _pointsY;
        private float _pointsH;
        private RectangleF _pointsRefreshRect;

        public RestorePage(MainForm host) : base(host) { }

        protected override string PageTitle { get { return "Backup & restore"; } }
        protected override string PageSubtitle { get { return "Every plan saves a local backup first. Undo system changes whenever you want."; } }
        protected override bool ShowApply { get { return false; } }
        protected override bool WantsAmbient { get { return _pending != null || _pointsLoading; } }

        public override void RefreshData()
        {
            base.RefreshData();
            int v = Host.RestorePointVersion;
            if (!_pointsLoading && (!_pointsLoaded || _pointsVersion != v))
            {
                _pointsVersion = v;
                LoadPoints();
            }
        }

        private async void LoadPoints()
        {
            _pointsLoading = true;
            _pointsError = null;
            LayoutDirty = true;
            Invalidate();
            List<RestorePointInfo> found = null;
            string err = null;
            try
            {
                found = await Task.Run(delegate
                {
                    string e = null;
                    List<RestorePointInfo> r = SystemRestore.ListPoints(out e);
                    err = e;
                    return r;
                });
            }
            catch (Exception ex)
            {
                err = ex.Message;
            }
            if (IsDisposed) return;
            _pointsLoading = false;
            _pointsLoaded = true;
            _points = found ?? new List<RestorePointInfo>();
            _pointsError = err;
            LayoutDirty = true;
            Invalidate();
        }

        protected override void BuildLayout(Graphics g, float w)
        {
            _pending = null;
            foreach (BackupSession s in Host.Backups)
            {
                if (!s.Reverted && s.RestorableCount > 0) { _pending = s; break; }
            }
            _displayed = _pending;
            if (_displayed == null && Host.Backups.Count > 0) _displayed = Host.Backups[0];

            float y = 6f;
            _cardRect = new RectangleF(MarginX, y, ContentW, 156f);
            float bx = _cardRect.Right - 22f - 156f;
            _undoRect = new RectangleF(bx, y + 20f, 156f, 38f);
            _rpRect = new RectangleF(bx, y + 68f, 156f, 34f);
            _openRect = new RectangleF(bx, y + 110f, 156f, 32f);
            if (_pending != null) Register("restore:undo", _undoRect, delegate { Host.RequestUndo(); });
            Register("restore:point", _rpRect, delegate { Host.RequestRestorePoint(); });
            Register("restore:open", _openRect, delegate { Host.OpenBackupsFolder(); });

            y = _cardRect.Bottom + 26f;
            _pointsLabelY = y;
            y += 20f;
            _pointsRefreshRect = new RectangleF(MarginX + ContentW - 76f, _pointsLabelY - 2f, 76f, 22f);
            Register("points:refresh", _pointsRefreshRect, delegate { Host.RefreshRestorePoints(); });
            _pointsY = y;
            int ptsShown = _pointsLoading ? 0 : Math.Min(_points.Count, 4);
            if (_pointsLoading) _pointsH = 54f;
            else if (_pointsError != null) _pointsH = 64f;
            else if (_points.Count == 0) _pointsH = 54f;
            else _pointsH = 10f + ptsShown * 40f + 4f;
            y += _pointsH + 24f;

            _historyLabelY = y;
            y += 20f;
            int shown = Math.Min(Host.Backups.Count, 6);
            _historyY = y;
            _historyH = shown == 0 ? 54f : 12f + shown * 44f + 2f;
            for (int i = 0; i < shown; i++)
            {
                BackupSession captured = Host.Backups[i];
                Register("backup:" + i, new RectangleF(MarginX, _historyY + 8f + i * 44f, ContentW, 44f), delegate { Host.ShowBackupDetails(captured); });
            }
            y += _historyH + 24f;

            _activityLabelY = y;
            y += 20f;
            _activity = ActivityLog.ReadRecent(7);
            _activityY = y;
            _activityH = _activity.Count == 0 ? 54f : 10f + _activity.Count * 38f + 6f;
            y += _activityH;
            ContentHeight = y + 30f;
        }

        protected override void PaintHeader(Graphics g, float w)
        {
            PaintHeaderBase(g, w, false);
        }

        private static string BackupStats(BackupSession s)
        {
            List<string> parts = new List<string>();
            if (s.Registry.Count > 0) parts.Add(s.Registry.Count == 1 ? "1 registry value" : s.Registry.Count + " registry values");
            if (s.Services.Count > 0) parts.Add(PageDraw.Plural(s.Services.Count, "service", "services"));
            if (s.Tasks.Count > 0) parts.Add(PageDraw.Plural(s.Tasks.Count, "task", "tasks"));
            if (s.Power.Count > 0) parts.Add(PageDraw.Plural(s.Power.Count, "power plan", "power plans"));
            if (s.RemovedApps.Count > 0) parts.Add(PageDraw.Plural(s.RemovedApps.Count, "app removed", "apps removed"));
            if (parts.Count == 0) return "No changes recorded";
            return string.Join("  ·  ", parts.ToArray());
        }

        private static string CompactStats(BackupSession s)
        {
            int apps = 0;
            foreach (RemovedAppRecord r in s.RemovedApps) apps += r.Packages;
            List<string> parts = new List<string>();
            if (s.Registry.Count > 0) parts.Add(s.Registry.Count + " registry");
            if (s.Services.Count > 0) parts.Add(s.Services.Count + " services");
            if (s.Tasks.Count > 0) parts.Add(s.Tasks.Count + " tasks");
            if (s.Power.Count > 0) parts.Add(s.Power.Count + " power");
            if (s.RemovedApps.Count > 0) parts.Add(PageDraw.Plural(apps, "app package", "app packages"));
            if (parts.Count == 0) return "No changes recorded";
            return string.Join("  ·  ", parts.ToArray());
        }

        protected override void PaintBody(Graphics g, float w)
        {
            RectangleF c = _cardRect;
            float bx = _cardRect.Right - 22f - 156f;
            bool pending = _pending != null;

            Ui.FillRoundGradient(g, c, 15f, pending ? Color.FromArgb(28, 26, 23) : Color.FromArgb(19, 28, 41), Color.FromArgb(15, 22, 33));
            int pulse = pending ? (int)(Math.Sin(AmbientTime * 3.2f) * 18f) : 0;
            Ui.StrokeRound(g, c, 15f, pending ? Ui.A(Ui.Amber, 62 + pulse) : Ui.Border, 1f);

            float x = c.X + 22f;
            float leftMax = bx - 20f - x;
            Font eyebrowFont = Ui.F(FontKind.Semi, 9.8f);
            string eyebrow;
            Color eyebrowColor;
            if (pending) { eyebrow = "UNDO AVAILABLE"; eyebrowColor = Ui.Amber; }
            else if (_displayed != null) { eyebrow = _displayed.Reverted ? "LAST BACKUP  ·  RESTORED" : "LAST BACKUP"; eyebrowColor = Ui.TextMuted; }
            else { eyebrow = "BACKUP STATUS"; eyebrowColor = Ui.TextMuted; }
            Ui.Label(g, eyebrow, eyebrowFont, eyebrowColor, x, c.Y + 17f);

            if (_displayed == null)
            {
                Ui.Label(g, "No backups yet", Ui.F(FontKind.Semi, 17f), Ui.Text, x, c.Y + 36f);
                Ui.DrawWrapped(g, "Apply a plan and Lumen saves every system change here first, so it can be undone later. Nothing leaves this PC.",
                    Ui.F(FontKind.Regular, 11.5f), Ui.TextSoft, x, c.Y + 68f, leftMax, 17f, 3);
            }
            else
            {
                string title = _displayed.Label + "  ·  " + _displayed.Created.ToString("MMM d, yyyy · HH:mm");
                Ui.Label(g, Ui.Ellipsize(g, title, Ui.F(FontKind.Semi, 17f), leftMax), Ui.F(FontKind.Semi, 17f), Ui.Text, x, c.Y + 34f);
                Ui.Label(g, Ui.Ellipsize(g, BackupStats(_displayed), Ui.F(FontKind.Regular, 11.4f), leftMax), Ui.F(FontKind.Regular, 11.4f), Ui.TextSoft, x, c.Y + 66f);

                string note;
                Color noteColor;
                int appCount = _displayed.RemovedApps.Count;
                if (pending && appCount > 0)
                {
                    note = PageDraw.Plural(appCount, "app was", "apps were") + " removed. Undo restores Windows settings; reinstall apps from the Store.";
                    noteColor = Ui.Amber;
                }
                else if (pending)
                {
                    note = "Undo is ready — restores settings, services, tasks and power settings.";
                    noteColor = Ui.Accent;
                }
                else if (_displayed.Reverted)
                {
                    note = "This backup has already been restored.";
                    noteColor = Ui.TextMuted;
                }
                else if (appCount > 0)
                {
                    note = "This backup only records removed apps. Reinstall them from the Microsoft Store.";
                    noteColor = Ui.Amber;
                }
                else
                {
                    note = "No restorable system changes remain in this backup.";
                    noteColor = Ui.TextMuted;
                }
                Ui.Label(g, Ui.Ellipsize(g, note, Ui.F(FontKind.Regular, 11.2f), leftMax), Ui.F(FontKind.Regular, 11.2f), noteColor, x, c.Y + 88f);
                Ui.Label(g, Ui.Ellipsize(g, "Stored locally  ·  " + Path.GetFileName(_displayed.FilePath), Ui.F(FontKind.Regular, 10.2f), leftMax),
                    Ui.F(FontKind.Regular, 10.2f), Ui.TextMuted, x, c.Y + 110f);
            }

            Ui.DrawButton(g, _undoRect, pending ? "Undo last apply" : "Nothing to undo", Ui.F(FontKind.Semi, 12.3f), ButtonStyle.Primary,
                IsHoverId("restore:undo"), IsPressedId("restore:undo"), pending && HasBodyRegion("restore:undo"));
            Ui.DrawButton(g, _rpRect, "Create restore point", Ui.F(FontKind.Semi, 11.2f), ButtonStyle.Secondary,
                IsHoverId("restore:point"), IsPressedId("restore:point"), HasBodyRegion("restore:point"));
            Ui.DrawButton(g, _openRect, "Open backups folder", Ui.F(FontKind.Semi, 11.2f), ButtonStyle.Ghost,
                IsHoverId("restore:open"), IsPressedId("restore:open"), HasBodyRegion("restore:open"));

            // System Restore points
            Ui.Label(g, "SYSTEM RESTORE POINTS", Ui.F(FontKind.Semi, 9.8f), Ui.TextMuted, MarginX + 2f, _pointsLabelY + 2f);
            bool refHover = IsHoverId("points:refresh");
            bool refPress = IsPressedId("points:refresh");
            if (refHover) Ui.FillRound(g, _pointsRefreshRect.X, _pointsRefreshRect.Y, _pointsRefreshRect.Width, _pointsRefreshRect.Height, 7f, Ui.CardHover);
            Icons.Draw(g, "refresh", new RectangleF(_pointsRefreshRect.X + 8f, _pointsRefreshRect.Y + 5.5f, 11f, 11f), refHover ? Ui.Text : Ui.Accent);
            Ui.TextLeftMiddle(g, "Refresh", Ui.F(FontKind.Semi, 10f), refHover ? Ui.Text : Ui.Accent, _pointsRefreshRect.X + 24f, _pointsRefreshRect.Y + 11f);
            string ptsMeta;
            if (_pointsLoading) ptsMeta = "Checking System Protection…";
            else if (_pointsError != null) ptsMeta = "Not available";
            else if (_points.Count == 0) ptsMeta = "None found";
            else ptsMeta = PageDraw.Plural(_points.Count, "point", "points") + "  ·  newest first";
            Ui.TextCenterXRightMiddle(g, ptsMeta, Ui.F(FontKind.Regular, 10.2f), Ui.TextMuted, _pointsRefreshRect.X - 10f, _pointsLabelY + 9f);
            RectangleF pcard = new RectangleF(MarginX, _pointsY, ContentW, _pointsH);
            Ui.FillRound(g, pcard, 13f, Ui.Card);
            Ui.StrokeRound(g, pcard, 13f, Ui.Border, 1f);
            if (_pointsLoading)
            {
                Ui.Spinner(g, pcard.X + 30f, pcard.Y + pcard.Height / 2f, 7f, AmbientTime * 200f, Ui.Accent, 2f);
                Ui.TextLeftMiddle(g, "Reading restore points from Windows System Protection…", Ui.F(FontKind.Regular, 11.4f), Ui.TextMuted, pcard.X + 48f, pcard.Y + pcard.Height / 2f);
            }
            else if (_pointsError != null)
            {
                Ui.TextLeftMiddle(g, Ui.Ellipsize(g, "Could not list restore points: " + _pointsError, Ui.F(FontKind.Regular, 11.4f), pcard.Width - 40f),
                    Ui.F(FontKind.Regular, 11.4f), Ui.Amber, pcard.X + 20f, pcard.Y + 22f);
                Ui.TextLeftMiddle(g, "System Protection may be off, or Lumen needs to run as administrator to read them.",
                    Ui.F(FontKind.Regular, 10.4f), Ui.TextMuted, pcard.X + 20f, pcard.Y + 42f);
            }
            else if (_points.Count == 0)
            {
                Ui.TextLeftMiddle(g, "No restore points found. Turn on System Protection in Windows if you want them.", Ui.F(FontKind.Regular, 11.4f), Ui.TextMuted, pcard.X + 20f, pcard.Y + pcard.Height / 2f);
            }
            else
            {
                int ptsShown = Math.Min(_points.Count, 4);
                Font pt = Ui.F(FontKind.Semi, 11.4f);
                Font ps = Ui.F(FontKind.Regular, 10.2f);
                Font pp = Ui.F(FontKind.Semi, 9.3f);
                for (int i = 0; i < ptsShown; i++)
                {
                    RestorePointInfo p = _points[i];
                    float rowY = pcard.Y + 6f + i * 40f;
                    float cy = rowY + 20f;
                    bool lumenPoint = p.Description.IndexOf("Lumen", StringComparison.OrdinalIgnoreCase) >= 0;
                    Color tone = lumenPoint ? Ui.Accent : Ui.Blue;
                    Ui.FillCircle(g, pcard.X + 28f, cy, 12f, Ui.A(tone, 22));
                    Icons.Draw(g, "restore", new RectangleF(pcard.X + 21f, cy - 7f, 14f, 14f), tone);
                    string pillText = lumenPoint ? "Lumen" : "Windows";
                    float pw = Ui.PillWidth(g, pillText, pp, 9f);
                    float pillX = pcard.Right - 16f - pw;
                    float textMax = pillX - 14f - (pcard.X + 50f);
                    string sub = p.HasTime ? p.Created.ToString("MMM d, yyyy · HH:mm") : "Time unknown";
                    sub += "  ·  Point #" + p.SequenceNumber;
                    Ui.Label(g, Ui.Ellipsize(g, p.Description, pt, textMax), pt, Ui.Text, pcard.X + 50f, rowY + 4f);
                    Ui.Label(g, Ui.Ellipsize(g, sub, ps, textMax), ps, Ui.TextMuted, pcard.X + 50f, rowY + 21f);
                    Ui.Pill(g, pillText, pp, pillX, rowY + 10f, Ui.A(tone, 18), tone, 22f, 9f);
                    if (i < ptsShown - 1)
                    {
                        using (Pen line = new Pen(Color.FromArgb(22, 33, 47), 1f)) g.DrawLine(line, pcard.X + 50f, rowY + 40f, pcard.Right - 16f, rowY + 40f);
                    }
                }
            }

            // History
            Ui.Label(g, "BACKUP HISTORY", Ui.F(FontKind.Semi, 9.8f), Ui.TextMuted, MarginX + 2f, _historyLabelY + 2f);
            Ui.TextCenterXRight(g, "Select a backup for details  ·  newest first", Ui.F(FontKind.Regular, 10.2f), Ui.TextMuted, MarginX + ContentW, _historyLabelY + 2f);
            RectangleF hcard = new RectangleF(MarginX, _historyY, ContentW, _historyH);
            Ui.FillRound(g, hcard, 13f, Ui.Card);
            Ui.StrokeRound(g, hcard, 13f, Ui.Border, 1f);
            if (Host.Backups.Count == 0)
            {
                Ui.TextLeftMiddle(g, "No backups have been saved yet.", Ui.F(FontKind.Regular, 11.5f), Ui.TextMuted, hcard.X + 20f, hcard.Y + hcard.Height / 2f);
            }
            else
            {
                int shown = Math.Min(Host.Backups.Count, 6);
                Font ht = Ui.F(FontKind.Semi, 11.6f);
                Font hs = Ui.F(FontKind.Regular, 10.2f);
                Font hp = Ui.F(FontKind.Semi, 9.4f);
                for (int i = 0; i < shown; i++)
                {
                    BackupSession b = Host.Backups[i];
                    float rowY = hcard.Y + 8f + i * 44f;
                    bool isPending = !b.Reverted && b.RestorableCount > 0;
                    bool rowHover = IsHoverId("backup:" + i);
                    bool rowPressed = IsPressedId("backup:" + i);
                    if (rowHover || rowPressed)
                    {
                        Ui.FillRound(g, hcard.X + 6f, rowY, hcard.Width - 12f, 42f, 9f, rowPressed ? Color.FromArgb(14, 21, 31) : Ui.CardHover);
                    }
                    Color dotColor = b.Reverted ? Ui.TextMuted : (isPending ? Ui.Amber : Ui.Violet);
                    Ui.FillCircle(g, hcard.X + 28f, rowY + 21f, 12f, Ui.A(dotColor, 24));
                    Ui.FillCircle(g, hcard.X + 28f, rowY + 21f, 3.6f, dotColor);

                    string pillText;
                    Color pillFg, pillBg;
                    if (b.Reverted) { pillText = "Restored"; pillFg = Ui.TextMuted; pillBg = Color.FromArgb(9, 255, 255, 255); }
                    else if (isPending) { pillText = "Undo ready"; pillFg = Ui.Amber; pillBg = Ui.A(Ui.Amber, 20); }
                    else { pillText = "Apps only"; pillFg = Ui.Violet; pillBg = Ui.A(Ui.Violet, 18); }
                    float pw = Ui.PillWidth(g, pillText, hp, 9f);
                    float pillX = hcard.Right - 16f - pw;

                    string htText = Ui.Ellipsize(g, b.Label + "  ·  " + b.Created.ToString("MMM d, HH:mm"), ht, pillX - 14f - (hcard.X + 50f));
                    Ui.Label(g, htText, ht, Ui.Text, hcard.X + 50f, rowY + 5f);
                    Ui.Label(g, Ui.Ellipsize(g, CompactStats(b), hs, pillX - 14f - (hcard.X + 50f)), hs, Ui.TextMuted, hcard.X + 50f, rowY + 22f);
                    Ui.Pill(g, pillText, hp, pillX, rowY + 11f, pillBg, pillFg, 22f, 9f);
                    if (i < shown - 1)
                    {
                        using (Pen line = new Pen(Color.FromArgb(22, 33, 47), 1f)) g.DrawLine(line, hcard.X + 50f, rowY + 42f, hcard.Right - 16f, rowY + 42f);
                    }
                }
            }

            // Activity
            Ui.Label(g, "RECENT ACTIVITY", Ui.F(FontKind.Semi, 9.8f), Ui.TextMuted, MarginX + 2f, _activityLabelY + 2f);
            Ui.TextCenterXRight(g, "Last " + _activity.Count + " event" + (_activity.Count == 1 ? "" : "s"), Ui.F(FontKind.Regular, 10.2f), Ui.TextMuted, MarginX + ContentW, _activityLabelY + 2f);
            RectangleF acard = new RectangleF(MarginX, _activityY, ContentW, _activityH);
            Ui.FillRound(g, acard, 13f, Ui.Card);
            Ui.StrokeRound(g, acard, 13f, Ui.Border, 1f);
            if (_activity.Count == 0)
            {
                Ui.TextLeftMiddle(g, "Nothing has been done yet. Activity is recorded locally when you apply, undo or clean.", Ui.F(FontKind.Regular, 11.5f), Ui.TextMuted, acard.X + 20f, acard.Y + acard.Height / 2f);
            }
            else
            {
                Font at = Ui.F(FontKind.Regular, 10.4f);
                Font am = Ui.F(FontKind.Regular, 11.4f);
                for (int i = 0; i < _activity.Count; i++)
                {
                    ActivityLog.Entry e = _activity[i];
                    float rowY = acard.Y + 6f + i * 38f;
                    float cy = rowY + 19f;
                    string when;
                    if (e.When == DateTime.MinValue) when = "";
                    else if (e.When.Date == DateTime.Today) when = "Today " + e.When.ToString("HH:mm");
                    else when = e.When.ToString("MMM d HH:mm");
                    Ui.TextLeftMiddle(g, when, at, Ui.TextMuted, acard.X + 18f, cy);
                    Color lc = Ui.TextMuted;
                    if (e.Level == "OK" || e.Level == "INFO") lc = Ui.Accent;
                    if (e.Level == "TOOLS") lc = Ui.Blue;
                    if (e.Level == "WARN") lc = Ui.Amber;
                    if (e.Level == "ERROR") lc = Ui.Red;
                    Ui.FillCircle(g, acard.X + 104f, cy, 3f, lc);
                    float msgX = acard.X + 118f;
                    Ui.TextLeftMiddle(g, Ui.Ellipsize(g, e.Message, am, acard.Right - 18f - msgX), am, Ui.TextSoft, msgX, cy);
                    if (i < _activity.Count - 1)
                    {
                        using (Pen line = new Pen(Color.FromArgb(21, 32, 46), 1f)) g.DrawLine(line, acard.X + 18f, rowY + 38f, acard.Right - 18f, rowY + 38f);
                    }
                }
            }
        }
    }

    public sealed class SystemPage : PageView
    {
        private sealed class Probe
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
            private struct FileTime
            {
                public uint Low;
                public uint High;
            }

            [DllImport("kernel32.dll", SetLastError = true)]
            private static extern bool GlobalMemoryStatusEx(ref MemoryStatusEx buffer);

            [DllImport("kernel32.dll", SetLastError = true)]
            private static extern bool GetSystemTimes(out FileTime idle, out FileTime kernel, out FileTime user);

            [DllImport("kernel32.dll")]
            private static extern ulong GetTickCount64();

            private ulong _prevIdle, _prevKernel, _prevUser;
            private bool _hasPrev;

            public static ulong UptimeMs()
            {
                try { return GetTickCount64(); }
                catch { return 0UL; }
            }

            public float SampleCpu()
            {
                try
                {
                    FileTime iFt, kFt, uFt;
                    if (!GetSystemTimes(out iFt, out kFt, out uFt)) return 0f;
                    ulong idle = ((ulong)iFt.High << 32) | iFt.Low;
                    ulong kernel = ((ulong)kFt.High << 32) | kFt.Low;
                    ulong user = ((ulong)uFt.High << 32) | uFt.Low;
                    if (!_hasPrev)
                    {
                        _prevIdle = idle; _prevKernel = kernel; _prevUser = user; _hasPrev = true;
                        return 0f;
                    }
                    ulong dIdle = idle >= _prevIdle ? idle - _prevIdle : 0UL;
                    ulong dKernel = kernel >= _prevKernel ? kernel - _prevKernel : 0UL;
                    ulong dUser = user >= _prevUser ? user - _prevUser : 0UL;
                    _prevIdle = idle; _prevKernel = kernel; _prevUser = user;
                    ulong total = dKernel + dUser;
                    if (total == 0UL) return 0f;
                    double busy = total > dIdle ? (double)(total - dIdle) : 0.0;
                    float pct = (float)(busy / total);
                    if (pct < 0f) pct = 0f;
                    if (pct > 1f) pct = 1f;
                    return pct;
                }
                catch { return 0f; }
            }

            public void SampleMemory(out ulong total, out ulong avail)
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
        }

        private sealed class DriveLite
        {
            public string Name;
            public string Label;
            public long Total;
            public long Free;
        }

        private sealed class ProcLite
        {
            public string Name;
            public long Bytes;
        }

        private const int MaxHistory = 64;
        private readonly Probe _probe = new Probe();
        private readonly List<DriveLite> _drives = new List<DriveLite>();
        private readonly List<ProcLite> _procs = new List<ProcLite>();
        private readonly List<AdapterInfo> _adapters = new List<AdapterInfo>();
        private readonly List<StartupEntry> _startup = new List<StartupEntry>();
        private readonly float[] _procShown = new float[] { 0f, 0f, 0f, 0f, 0f };
        private readonly List<float> _cpuHistory = new List<float>();
        private readonly float[] _diskShown = new float[] { 0f, 0f, 0f };
        private readonly string _cpuName;
        private string _gpuName;
        private bool _pendingReboot;
        private float _slowClock = 4f;
        private float _sampleClock = 0.5f;
        private float _procClock = 1.4f;
        private float _cpuTarget;
        private float _ramTarget;
        private float _cpuShown;
        private float _ramShown;
        private float _ramTotalGb;
        private float _ramUsedGb;
        private RectangleF _heroRect;
        private RectangleF _boostRect;
        private RectangleF _boostBtnRect;
        private bool _boostBusy;
        private string _boostText;
        private Color _boostTone = Ui.TextSoft;
        private float _boostTextT;
        private float _boostFlash;
        private float _storageLabelY;
        private RectangleF _storageRect;
        private float _networkLabelY;
        private RectangleF _networkRect;
        private float _pcLabelY;
        private RectangleF _pcRect;
        private float _startupLabelY;
        private RectangleF _startupRect;
        private RectangleF _startupManageRect;
        private float _procLabelY;
        private RectangleF _procRect;
        private float _footerY;

        public SystemPage(MainForm host) : base(host)
        {
            _cpuName = ReadCpuName();
            _probe.SampleCpu();
            for (int i = 0; i < 48; i++) _cpuHistory.Add(0f);
            RefreshDrives();
            RefreshProcesses();
            RefreshSlowInfo();
            ulong total, avail;
            _probe.SampleMemory(out total, out avail);
            if (total > 0UL)
            {
                _ramTotalGb = (float)(total / 1073741824.0);
                _ramUsedGb = (float)((total > avail ? total - avail : 0UL) / 1073741824.0);
                _ramTarget = (float)((double)(total - avail) / total);
                _ramShown = _ramTarget;
            }
        }

        private void RefreshSlowInfo()
        {
            int oldAdapters = _adapters.Count;
            int oldStartup = _startup.Count;
            try
            {
                _gpuName = SystemState.ReadGpuName();
            }
            catch { _gpuName = ""; }
            try
            {
                _pendingReboot = SystemState.PendingReboot();
            }
            catch { _pendingReboot = false; }
            try
            {
                List<AdapterInfo> list = NetworkInspector.Snapshot();
                _adapters.Clear();
                if (list != null) { for (int i = 0; i < list.Count && i < 4; i++) _adapters.Add(list[i]); }
            }
            catch { _adapters.Clear(); }
            try
            {
                List<StartupEntry> list = StartupInspector.Read();
                _startup.Clear();
                if (list != null) foreach (StartupEntry e in list) _startup.Add(e);
            }
            catch { _startup.Clear(); }
            if (_adapters.Count != oldAdapters || Math.Min(_startup.Count, 4) != Math.Min(oldStartup, 4)) LayoutDirty = true;
        }

        protected override string PageTitle { get { return "System status"; } }
        protected override string PageSubtitle { get { return "Live health and resource overview for this PC."; } }
        protected override bool ShowApply { get { return false; } }
        protected override bool WantsAmbient { get { return true; } }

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

        private void RefreshDrives()
        {
            _drives.Clear();
            try
            {
                DriveInfo[] all = DriveInfo.GetDrives();
                foreach (DriveInfo d in all)
                {
                    try
                    {
                        if (d.DriveType != DriveType.Fixed || !d.IsReady) continue;
                        DriveLite lite = new DriveLite();
                        lite.Name = d.Name.TrimEnd('\\');
                        lite.Label = d.VolumeLabel ?? "";
                        lite.Total = d.TotalSize;
                        lite.Free = d.AvailableFreeSpace;
                        if (lite.Total > 0) _drives.Add(lite);
                    }
                    catch { }
                    if (_drives.Count >= 3) break;
                }
            }
            catch { }
        }

        private static string UptimeText()
        {
            ulong ms = Probe.UptimeMs();
            if (ms == 0UL) return "Just started";
            long mins = (long)(ms / 60000UL);
            long days = mins / 1440; mins %= 1440;
            long hours = mins / 60; mins %= 60;
            if (days > 0) return days + " d  " + hours + " h  " + mins + " min";
            if (hours > 0) return hours + " h  " + mins + " min";
            if (mins > 0) return mins + " min";
            return "Less than a minute";
        }

        private static string PowerText()
        {
            try
            {
                PowerStatus ps = SystemInformation.PowerStatus;
                bool hasBattery = ps.BatteryChargeStatus != BatteryChargeStatus.NoSystemBattery && ps.BatteryChargeStatus != BatteryChargeStatus.Unknown;
                int pct = (int)Math.Round(ps.BatteryLifePercent * 100f);
                bool validPct = pct >= 0 && pct <= 100;
                if (ps.PowerLineStatus == PowerLineStatus.Online)
                    return hasBattery && validPct ? "Plugged in  ·  " + pct + "% charged" : "Plugged in  ·  AC power";
                if (ps.PowerLineStatus == PowerLineStatus.Offline)
                    return validPct ? "On battery  ·  " + pct + "% left" : "On battery";
                return "Unknown";
            }
            catch { return "Unknown"; }
        }

        public override void RefreshData()
        {
            base.RefreshData();
            RefreshSlowInfo();
            if (Visible) StartAnimation();
        }

        private void RefreshProcesses()
        {
            List<ProcLite> top = new List<ProcLite>();
            try
            {
                Dictionary<string, long> sums = new Dictionary<string, long>(StringComparer.OrdinalIgnoreCase);
                Process[] all = Process.GetProcesses();
                foreach (Process p in all)
                {
                    try
                    {
                        if (p.Id == 0) continue;
                        long ws = p.WorkingSet64;
                        if (ws <= 0) continue;
                        string name = p.ProcessName;
                        if (string.IsNullOrEmpty(name)) continue;
                        long cur;
                        sums.TryGetValue(name, out cur);
                        sums[name] = cur + ws;
                    }
                    catch { }
                    finally
                    {
                        try { p.Dispose(); } catch { }
                    }
                }
                foreach (KeyValuePair<string, long> kv in sums)
                {
                    ProcLite pl = new ProcLite();
                    pl.Name = kv.Key;
                    pl.Bytes = kv.Value;
                    top.Add(pl);
                }
                top.Sort(delegate(ProcLite a, ProcLite b) { return b.Bytes.CompareTo(a.Bytes); });
            }
            catch { }
            _procs.Clear();
            for (int i = 0; i < top.Count && i < 5; i++) _procs.Add(top[i]);
        }

        private void SampleNow()
        {
            float pct = _probe.SampleCpu();
            _cpuTarget = pct;
            _cpuHistory.Add(pct);
            while (_cpuHistory.Count > MaxHistory) _cpuHistory.RemoveAt(0);
            ulong total, avail;
            _probe.SampleMemory(out total, out avail);
            if (total > 0UL)
            {
                _ramTotalGb = (float)(total / 1073741824.0);
                _ramUsedGb = (float)((total > avail ? total - avail : 0UL) / 1073741824.0);
                _ramTarget = (float)((double)(total - avail) / total);
            }
            for (int i = 0; i < _drives.Count && i < 3; i++)
            {
                try
                {
                    DriveInfo d = new DriveInfo(_drives[i].Name + "\\");
                    if (d.IsReady)
                    {
                        _drives[i].Total = d.TotalSize;
                        _drives[i].Free = d.AvailableFreeSpace;
                    }
                }
                catch { }
            }
        }

        private async void BeginBoost()
        {
            if (_boostBusy) return;
            _boostBusy = true;
            _boostText = null;
            _boostTextT = 0f;
            StartAnimation();
            MemoryOptimizeResult res = null;
            try
            {
                res = await Task.Run(delegate { return MemoryOptimizer.Optimize(); });
            }
            catch (Exception ex)
            {
                res = new MemoryOptimizeResult();
                res.Error = ex.Message;
            }
            if (IsDisposed) return;
            _boostBusy = false;
            if (res.Error != null)
            {
                _boostText = "Could not free memory";
                _boostTone = Ui.Rose;
                _boostTextT = 0f;
                ActivityLog.Write("ERROR", "Memory boost failed: " + res.Error);
                MessageDialog.Tell(Host, "Memory could not be optimized", res.Error, DialogTone.Danger);
                StartAnimation();
                return;
            }
            _boostText = MemoryOptimizer.FormatSummary(res);
            _boostTone = res.FreedBytes > 0 ? Ui.Accent : Ui.TextSoft;
            _boostTextT = 0f;
            _boostFlash = 1f;
            ActivityLog.Write("TOOLS", "Memory boost: " + _boostText + ".");
            Host.ShowToast(res.FreedBytes > 0 ? "Freed " + ByteFormat.Format(res.FreedBytes) + " of memory" : "Memory was already lean", "zap", Ui.Accent);
            SampleNow();
            StartAnimation();
        }

        protected override bool OnAnimationTick()
        {
            _sampleClock += 0.015f;
            if (_sampleClock >= 0.7f)
            {
                _sampleClock = 0f;
                SampleNow();
            }
            _slowClock += 0.015f;
            if (_slowClock >= 4f)
            {
                _slowClock = 0f;
                RefreshSlowInfo();
            }
            _procClock += 0.015f;
            if (_procClock >= 1.6f)
            {
                _procClock = 0f;
                RefreshProcesses();
            }
            if (_boostFlash > 0f)
            {
                _boostFlash -= 0.022f;
                if (_boostFlash < 0f) _boostFlash = 0f;
            }
            if (_boostText != null && _boostTextT < 1f)
            {
                _boostTextT += 0.08f;
                if (_boostTextT > 1f) _boostTextT = 1f;
            }
            _cpuShown += (_cpuTarget - _cpuShown) * 0.22f;
            if (Math.Abs(_cpuTarget - _cpuShown) < 0.001f) _cpuShown = _cpuTarget;
            _ramShown += (_ramTarget - _ramShown) * 0.2f;
            if (Math.Abs(_ramTarget - _ramShown) < 0.001f) _ramShown = _ramTarget;
            for (int i = 0; i < _drives.Count && i < 3; i++)
            {
                float used = _drives[i].Total > 0 ? 1f - (float)_drives[i].Free / _drives[i].Total : 0f;
                if (used < 0f) used = 0f;
                if (used > 1f) used = 1f;
                _diskShown[i] += (used - _diskShown[i]) * 0.16f;
            }
            float maxBytes = 0f;
            for (int i = 0; i < _procs.Count && i < 5; i++) if (_procs[i].Bytes > maxBytes) maxBytes = (float)_procs[i].Bytes;
            for (int i = 0; i < 5; i++)
            {
                float target = (i < _procs.Count && maxBytes > 0f) ? (float)_procs[i].Bytes / maxBytes : 0f;
                _procShown[i] += (target - _procShown[i]) * 0.18f;
                if (Math.Abs(target - _procShown[i]) < 0.002f) _procShown[i] = target;
            }
            return true;
        }

        protected override void BuildLayout(Graphics g, float w)
        {
            float y = 4f;
            _heroRect = new RectangleF(MarginX, y, ContentW, 208f);
            y = _heroRect.Bottom + 22f;
            _boostRect = new RectangleF(MarginX, y, ContentW, 84f);
            _boostBtnRect = new RectangleF(_boostRect.Right - 16f - 132f, _boostRect.Y + (_boostRect.Height - 34f) / 2f, 132f, 34f);
            Register("sys:boost", _boostBtnRect, delegate { BeginBoost(); });
            y = _boostRect.Bottom + 22f;
            _storageLabelY = y;
            y += 20f;
            float storageH = _drives.Count == 0 ? 64f : 8f + _drives.Count * 62f + 6f;
            _storageRect = new RectangleF(MarginX, y, ContentW, storageH);
            y = _storageRect.Bottom + 22f;
            _networkLabelY = y;
            y += 20f;
            float netH = _adapters.Count == 0 ? 64f : 8f + _adapters.Count * 62f + 6f;
            _networkRect = new RectangleF(MarginX, y, ContentW, netH);
            y = _networkRect.Bottom + 22f;
            _pcLabelY = y;
            y += 20f;
            _pcRect = new RectangleF(MarginX, y, ContentW, 8f + 9 * 32f + 6f);
            y = _pcRect.Bottom + 22f;
            _startupLabelY = y;
            y += 20f;
            _startupManageRect = new RectangleF(MarginX + ContentW - 82f, _startupLabelY - 5f, 82f, 26f);
            Register("sys:startup-manage", _startupManageRect, delegate { Host.RunTool("startup-apps"); });
            int startupShown = Math.Min(_startup.Count, 4);
            float startupH = _startup.Count == 0 ? 64f : 8f + startupShown * 42f + 6f;
            _startupRect = new RectangleF(MarginX, y, ContentW, startupH);
            y = _startupRect.Bottom + 22f;
            _procLabelY = y;
            y += 20f;
            float procH = _procs.Count == 0 ? 64f : 8f + 5 * 36f + 6f;
            _procRect = new RectangleF(MarginX, y, ContentW, procH);
            y = _procRect.Bottom + 20f;
            _footerY = y;
            ContentHeight = _footerY + 52f;
        }

        protected override void PaintHeader(Graphics g, float w)
        {
            PaintHeaderBase(g, w, false);
        }

        private static void PaintRing(Graphics g, float cx, float cy, float radius, float pct, Color color, string centerText, string title, string sub)
        {
            if (pct < 0f) pct = 0f;
            if (pct > 1f) pct = 1f;
            using (Pen track = new Pen(Color.FromArgb(26, 255, 255, 255), 8f))
            {
                track.StartCap = LineCap.Round; track.EndCap = LineCap.Round;
                g.DrawArc(track, cx - radius, cy - radius, radius * 2f, radius * 2f, 0f, 360f);
            }
            Ui.FillCircle(g, cx, cy, radius - 13f, Ui.A(color, 12));
            if (pct > 0.002f)
            {
                using (Pen prog = new Pen(color, 8f))
                {
                    prog.StartCap = LineCap.Round; prog.EndCap = LineCap.Round;
                    float sweep = Math.Max(4f, 360f * pct);
                    if (pct >= 0.999f) sweep = 359.9f;
                    g.DrawArc(prog, cx - radius, cy - radius, radius * 2f, radius * 2f, -90f, sweep);
                }
            }
            Ui.TextCenter(g, centerText, Ui.F(FontKind.Semi, 21f), Ui.Text, cx, cy);
            Ui.TextCenterX(g, title, Ui.F(FontKind.Semi, 12.2f), Ui.Text, cx, cy + radius + 13f);
            Ui.TextCenterX(g, sub, Ui.F(FontKind.Regular, 10.2f), Ui.TextMuted, cx, cy + radius + 31f);
        }

        private void PaintSparkline(Graphics g, RectangleF box, Color color)
        {
            Ui.FillRound(g, box, 12f, Color.FromArgb(11, 17, 26));
            Ui.StrokeRound(g, box, 12f, Ui.Border, 1f);
            using (Pen grid = new Pen(Color.FromArgb(15, 255, 255, 255), 1f))
            {
                for (int i = 1; i <= 2; i++)
                {
                    float gy = box.Y + box.Height * i / 3f;
                    g.DrawLine(grid, box.X + 10f, gy, box.Right - 10f, gy);
                }
            }
            int n = _cpuHistory.Count;
            if (n < 2) return;
            float padX = 10f, padTop = 10f, padBottom = 10f;
            float plotW = box.Width - padX * 2f;
            float plotH = box.Height - padTop - padBottom;
            float step = plotW / (MaxHistory - 1);
            float baseY = box.Bottom - padBottom;
            PointF[] pts = new PointF[n];
            for (int i = 0; i < n; i++)
            {
                float v = _cpuHistory[i];
                if (v < 0f) v = 0f;
                if (v > 1f) v = 1f;
                float x = box.Right - padX - (n - 1 - i) * step;
                float y = baseY - (v * 0.9f + 0.05f) * plotH;
                pts[i] = new PointF(x, y);
            }
            PointF[] area = new PointF[n + 2];
            for (int i = 0; i < n; i++) area[i] = pts[i];
            area[n] = new PointF(pts[n - 1].X, baseY);
            area[n + 1] = new PointF(pts[0].X, baseY);
            GraphicsState st = g.Save();
            using (GraphicsPath clip = Ui.RoundPath(box.X, box.Y, box.Width, box.Height, 12f)) g.SetClip(clip, CombineMode.Intersect);
            using (LinearGradientBrush lb = new LinearGradientBrush(new RectangleF(box.X, box.Y, box.Width, box.Height), Ui.A(color, 74), Ui.A(color, 0), 90f))
            {
                g.FillPolygon(lb, area);
            }
            using (Pen p = new Pen(color, 1.8f))
            {
                p.LineJoin = LineJoin.Round;
                g.DrawLines(p, pts);
            }
            g.Restore(st);
            PointF last = pts[n - 1];
            float pulse = (float)(Math.Sin(AmbientTime * 4f) * 0.5 + 0.5);
            Ui.FillCircle(g, last.X, last.Y, 6f + pulse * 2.6f, Ui.A(color, 40));
            Ui.FillCircle(g, last.X, last.Y, 3f, Color.FromArgb(245, 255, 255));
        }

        private void PaintHero(Graphics g)
        {
            RectangleF r = _heroRect;
            Ui.FillRoundGradient(g, r, 18f, Ui.Mix(Ui.Card, Ui.Accent, 0.14f), Color.FromArgb(15, 23, 38));
            GraphicsState st = g.Save();
            using (GraphicsPath clip = Ui.RoundPath(r.X, r.Y, r.Width, r.Height, 18f))
            {
                g.SetClip(clip, CombineMode.Intersect);
                float t = AmbientTime;
                using (SolidBrush glow1 = new SolidBrush(Ui.A(Ui.Accent, 18)))
                    g.FillEllipse(glow1, r.X - 120f + (float)Math.Sin(t * 0.5f) * 14f, r.Bottom - 190f, 320f, 320f);
                using (SolidBrush glow2 = new SolidBrush(Color.FromArgb(16, 122, 162, 255)))
                    g.FillEllipse(glow2, r.X + 140f + (float)Math.Cos(t * 0.4f) * 12f, r.Y - 150f, 300f, 300f);
                g.Restore(st);
            }
            Ui.StrokeRound(g, r, 18f, Ui.A(Ui.Accent, 38), 1f);

            float cy = r.Y + 94f;
            float radius = 44f;
            float cx1 = r.X + 84f;
            float cx2 = r.X + 238f;
            string cpuPct = Math.Round(_cpuShown * 100f).ToString("0", CultureInfo.InvariantCulture) + "%";
            string ramPct = Math.Round(_ramShown * 100f).ToString("0", CultureInfo.InvariantCulture) + "%";
            PaintRing(g, cx1, cy, radius, _cpuShown, Ui.Accent, cpuPct, "Processor", Environment.ProcessorCount + " logical processors");
            PaintRing(g, cx2, cy, radius, _ramShown, Ui.Blue, ramPct, "Memory",
                _ramUsedGb.ToString("0.0", CultureInfo.InvariantCulture) + " of " + _ramTotalGb.ToString("0.0", CultureInfo.InvariantCulture) + " GB used");
            if (_boostFlash > 0f)
            {
                float grow = (1f - _boostFlash) * 9f;
                using (Pen glow = new Pen(Ui.A(Ui.Blue, (int)(120f * _boostFlash)), 3f + grow * 0.6f))
                {
                    g.DrawEllipse(glow, cx2 - radius - 6f - grow, cy - radius - 6f - grow, (radius + 6f + grow) * 2f, (radius + 6f + grow) * 2f);
                }
            }

            float sx = r.X + 324f;
            float sw = Math.Max(120f, r.Right - 24f - sx);
            Ui.Label(g, "CPU ACTIVITY", Ui.F(FontKind.Semi, 9.4f), Ui.TextMuted, sx, r.Y + 16f);
            Ui.TextCenterXRight(g, cpuPct + " now  ·  " + Math.Min(_cpuHistory.Count, MaxHistory) + " samples", Ui.F(FontKind.Regular, 10.2f), Ui.TextMuted, r.Right - 24f, r.Y + 15f);
            RectangleF box = new RectangleF(sx, r.Y + 38f, sw, r.Height - 38f - 22f);
            PaintSparkline(g, box, Ui.Accent);
        }

        private void PaintBoost(Graphics g)
        {
            RectangleF card = _boostRect;
            bool hover = IsHoverId("sys:boost") && !_boostBusy;
            bool pressed = IsPressedId("sys:boost") && !_boostBusy;
            Ui.FillRound(g, card, 15f, Ui.Card);
            Ui.StrokeRound(g, card, 15f, hover ? Ui.A(Ui.Accent, 120) : Ui.Border, 1f);
            if (_boostFlash > 0f && _boostFlash < 1f)
            {
                float fade = _boostFlash;
                Ui.StrokeRound(g, card, 15f, Ui.A(Ui.Accent, (int)(110f * fade)), 2f + 6f * (1f - fade));
            }
            RectangleF tile = new RectangleF(card.X + 16f, card.Y + 22f, 40f, 40f);
            Ui.FillRound(g, tile, 12f, Ui.A(Ui.Accent, 22));
            Icons.Draw(g, "zap", new RectangleF(tile.X + 10f, tile.Y + 10f, 20f, 20f), Ui.Accent);

            RectangleF btn = _boostBtnRect;
            float tx = tile.Right + 13f;
            float textMax = btn.X - 14f - tx;
            Ui.Label(g, Ui.Ellipsize(g, "Free up memory", Ui.F(FontKind.Semi, 13.2f), textMax), Ui.F(FontKind.Semi, 13.2f), Ui.Text, tx, card.Y + 17f);
            Ui.DrawWrapped(g, "Trim working sets and clear cached standby memory. No apps are closed.", Ui.F(FontKind.Regular, 10.8f), Ui.TextMuted, tx, card.Y + 40f, textMax, 15.2f, 2);

            float statRight = btn.X - 14f;
            float statMax = statRight - tx - 12f;
            if (!_boostBusy && _boostText != null)
            {
                float t = Ui.EaseOut(_boostTextT);
                Font rf = Ui.F(FontKind.Semi, 11.4f);
                Color rc = Ui.A(_boostTone, (int)(255f * t));
                string shown = Ui.Ellipsize(g, _boostText, rf, statMax);
                Ui.TextCenterXRightMiddle(g, shown, rf, rc, statRight + (1f - t) * 8f, card.Y + card.Height / 2f + (1f - t) * 5f);
            }
            else if (!_boostBusy)
            {
                float availGb = Math.Max(0f, _ramTotalGb - _ramUsedGb);
                string stat = availGb.ToString("0.0", CultureInfo.InvariantCulture) + " GB available";
                Ui.TextCenterXRightMiddle(g, Ui.Ellipsize(g, stat, Ui.F(FontKind.Regular, 10.8f), statMax), Ui.F(FontKind.Regular, 10.8f), Ui.TextMuted, statRight, card.Y + card.Height / 2f);
            }

            if (_boostBusy)
            {
                Ui.FillRound(g, btn, 10f, Ui.A(Ui.Accent, 16));
                Ui.StrokeRound(g, btn, 10f, Ui.A(Ui.Accent, 70), 1f);
                Font bf = Ui.F(FontKind.Semi, 11.8f);
                string label = "Optimizing…";
                float lw = Ui.TW(g, label, bf);
                float total = 16f + 8f + lw;
                float sx = btn.X + (btn.Width - total) / 2f;
                float bcy = btn.Y + btn.Height / 2f;
                Ui.Spinner(g, sx + 8f, bcy, 7.5f, AmbientTime * 320f, Ui.Accent, 2.2f);
                Ui.TextLeftMiddle(g, label, bf, Ui.Accent, sx + 24f, bcy);
            }
            else
            {
                Ui.DrawButton(g, btn, "Free memory", Ui.F(FontKind.Semi, 11.8f), ButtonStyle.Primary, hover, pressed, true);
            }
        }

        private void PaintStorage(Graphics g)
        {
            Ui.Label(g, "STORAGE", Ui.F(FontKind.Semi, 9.8f), Ui.TextMuted, MarginX + 2f, _storageLabelY + 2f);
            Ui.TextCenterXRight(g, "Fixed drives  ·  live free space", Ui.F(FontKind.Regular, 10.2f), Ui.TextMuted, MarginX + ContentW, _storageLabelY + 2f);
            RectangleF card = _storageRect;
            Ui.FillRound(g, card, 15f, Ui.Card);
            Ui.StrokeRound(g, card, 15f, Ui.Border, 1f);
            if (_drives.Count == 0)
            {
                Ui.TextLeftMiddle(g, "No fixed drives were reported on this PC.", Ui.F(FontKind.Regular, 11.5f), Ui.TextMuted, card.X + 20f, card.Y + card.Height / 2f);
                return;
            }
            Font nameFont = Ui.F(FontKind.Semi, 13.4f);
            Font labelFont = Ui.F(FontKind.Regular, 10.8f);
            Font statFont = Ui.F(FontKind.Regular, 10.8f);
            for (int i = 0; i < _drives.Count; i++)
            {
                DriveLite d = _drives[i];
                float ry = card.Y + 8f + i * 62f;
                float shown = _diskShown[i];
                if (shown < 0f) shown = 0f;
                if (shown > 1f) shown = 1f;
                Color tone = shown >= 0.9f ? Ui.Red : (shown >= 0.75f ? Ui.Amber : Ui.Accent);
                Ui.FillRound(g, card.X + 16f, ry + 13f, 36f, 36f, 10f, Ui.A(tone, 22));
                Icons.Draw(g, "disk", new RectangleF(card.X + 24.5f, ry + 21.5f, 19f, 19f), tone);

                float tx = card.X + 64f;
                string name = d.Name;
                Ui.Label(g, name, nameFont, Ui.Text, tx, ry + 9f);
                string stat = Math.Round(shown * 100f).ToString("0", CultureInfo.InvariantCulture) + "% used  ·  " + ByteFormat.Format(d.Free) + " free of " + ByteFormat.Format(d.Total);
                float statW = Ui.TW(g, stat, statFont);
                float labelX = tx + Ui.TW(g, name, nameFont) + 9f;
                float labelMax = card.Right - 20f - statW - 16f - labelX;
                if (labelMax > 24f)
                {
                    string label = string.IsNullOrEmpty(d.Label) ? "Local disk" : d.Label;
                    Ui.Label(g, Ui.Ellipsize(g, label, labelFont, labelMax), labelFont, Ui.TextMuted, labelX, ry + 12.5f);
                }
                Ui.TextCenterXRight(g, stat, statFont, Ui.TextSoft, card.Right - 20f, ry + 11f);

                float barX = tx, barW = card.Right - 20f - tx, barY = ry + 41f;
                Ui.FillRound(g, barX, barY, barW, 6f, 3f, Color.FromArgb(14, 255, 255, 255));
                if (shown > 0.002f)
                {
                    float fw = Math.Max(6f, barW * shown);
                    Ui.FillRound(g, barX, barY, fw, 6f, 3f, tone);
                    Ui.FillCircle(g, barX + fw, barY + 3f, 4.2f, Ui.Card);
                    Ui.FillCircle(g, barX + fw, barY + 3f, 2.6f, tone);
                }
                if (i < _drives.Count - 1)
                {
                    using (Pen line = new Pen(Color.FromArgb(21, 32, 46), 1f)) g.DrawLine(line, card.X + 16f, ry + 62f, card.Right - 16f, ry + 62f);
                }
            }
        }

        private static void PaintPcRow(Graphics g, RectangleF card, float y, float rowH, string label, string value, Color valueColor, bool last)
        {
            float cy = y + rowH / 2f;
            Ui.TextLeftMiddle(g, label, Ui.F(FontKind.Regular, 10.8f), Ui.TextMuted, card.X + 20f, cy);
            Font vf = Ui.F(FontKind.Semi, 11.2f);
            float maxW = card.Right - 20f - (card.X + 124f);
            Ui.TextCenterXRightMiddle(g, Ui.Ellipsize(g, value, vf, maxW), vf, valueColor, card.Right - 20f, cy);
            if (!last)
            {
                using (Pen line = new Pen(Color.FromArgb(21, 32, 46), 1f)) g.DrawLine(line, card.X + 20f, y + rowH, card.Right - 20f, y + rowH);
            }
        }

        private void PaintPc(Graphics g)
        {
            Ui.Label(g, "THIS PC", Ui.F(FontKind.Semi, 9.8f), Ui.TextMuted, MarginX + 2f, _pcLabelY + 2f);
            Ui.TextCenterXRight(g, "Refresh live while this page is open", Ui.F(FontKind.Regular, 10.2f), Ui.TextMuted, MarginX + ContentW, _pcLabelY + 2f);
            RectangleF card = _pcRect;
            Ui.FillRound(g, card, 15f, Ui.Card);
            Ui.StrokeRound(g, card, 15f, Ui.Border, 1f);
            float y = card.Y + 8f;
            float rh = 32f;
            PaintPcRow(g, card, y, rh, "Device name", Environment.MachineName, Ui.TextSoft, false);
            PaintPcRow(g, card, y + rh, rh, "User", Environment.UserName, Ui.TextSoft, false);
            PaintPcRow(g, card, y + rh * 2f, rh, "Processor", _cpuName, Ui.TextSoft, true);
            PaintPcRow(g, card, y + rh * 3f, rh, "Graphics", string.IsNullOrEmpty(_gpuName) ? "Not reported" : _gpuName, Ui.TextSoft, true);
            PaintPcRow(g, card, y + rh * 4f, rh, "Windows", Host.Os.Caption + "  ·  " + Host.Os.Version, Ui.TextSoft, false);
            PaintPcRow(g, card, y + rh * 5f, rh, "Architecture", Host.Os.Architecture, Ui.TextSoft, false);
            PaintPcRow(g, card, y + rh * 6f, rh, "Uptime", UptimeText(), Ui.Accent, false);
            PaintPcRow(g, card, y + rh * 7f, rh, "Power", PowerText(), Ui.TextSoft, false);
            PaintPcRow(g, card, y + rh * 8f, rh, "Restart", _pendingReboot ? "Restart pending" : "Not required", _pendingReboot ? Ui.Amber : Ui.TextSoft, true);
        }

        private static string SourceLabel(string source)
        {
            if (source == "Registry · current user") return "HKCU Run";
            if (source == "Registry · all users") return "HKLM Run";
            if (source == "Registry · all users (32-bit)") return "HKLM Run (32)";
            if (source == "Common startup folder") return "All users startup";
            if (source == "Startup folder") return "Startup folder";
            return source ?? "";
        }

        private void PaintNetwork(Graphics g)
        {
            Ui.Label(g, "NETWORK", Ui.F(FontKind.Semi, 9.8f), Ui.TextMuted, MarginX + 2f, _networkLabelY + 2f);
            Ui.TextCenterXRight(g, "Active IPv4 adapters  ·  refreshed live", Ui.F(FontKind.Regular, 10.2f), Ui.TextMuted, MarginX + ContentW, _networkLabelY + 2f);
            RectangleF card = _networkRect;
            Ui.FillRound(g, card, 15f, Ui.Card);
            Ui.StrokeRound(g, card, 15f, Ui.Border, 1f);
            if (_adapters.Count == 0)
            {
                Ui.TextLeftMiddle(g, "No active network adapters were reported.", Ui.F(FontKind.Regular, 11.5f), Ui.TextMuted, card.X + 20f, card.Y + card.Height / 2f);
                return;
            }
            Font nameFont = Ui.F(FontKind.Semi, 12.6f);
            Font subFont = Ui.F(FontKind.Regular, 10.4f);
            Font valFont = Ui.F(FontKind.Semi, 11.4f);
            for (int i = 0; i < _adapters.Count; i++)
            {
                AdapterInfo a = _adapters[i];
                float ry = card.Y + 8f + i * 62f;
                Color tone = a.Wifi ? Ui.Accent : Ui.Blue;
                Ui.FillRound(g, card.X + 16f, ry + 13f, 36f, 36f, 10f, Ui.A(tone, 22));
                Icons.Draw(g, a.Wifi ? "wifi" : "globe", new RectangleF(card.X + 25f, ry + 22f, 18f, 18f), tone);

                float tx = card.X + 64f;
                float rightEdge = card.Right - 20f;
                float addrW = Ui.TW(g, a.Address ?? "", valFont);
                float nameMax = rightEdge - addrW - 20f - tx;
                Ui.Label(g, Ui.Ellipsize(g, a.Name ?? "Adapter", nameFont, nameMax), nameFont, Ui.Text, tx, ry + 9f);
                string sub = (a.Type ?? "Network") + (a.SpeedMbps > 0 ? "  ·  " + a.SpeedMbps + " Mbps" : "");
                Ui.Label(g, Ui.Ellipsize(g, sub, subFont, rightEdge - tx), subFont, Ui.TextMuted, tx, ry + 31f);
                Ui.TextCenterXRight(g, string.IsNullOrEmpty(a.Address) ? "No address" : a.Address, valFont, Ui.Text, rightEdge, ry + 10f);
                string gw = string.IsNullOrEmpty(a.Gateway) ? "No gateway" : "Gateway " + a.Gateway;
                Ui.TextCenterXRight(g, gw, subFont, Ui.TextMuted, rightEdge, ry + 31f);
                if (i < _adapters.Count - 1)
                {
                    using (Pen line = new Pen(Color.FromArgb(21, 32, 46), 1f)) g.DrawLine(line, card.X + 16f, ry + 62f, card.Right - 16f, ry + 62f);
                }
            }
        }

        private void PaintStartup(Graphics g)
        {
            Ui.Label(g, "STARTUP APPS", Ui.F(FontKind.Semi, 9.8f), Ui.TextMuted, MarginX + 2f, _startupLabelY + 2f);
            Ui.DrawButton(g, _startupManageRect, "Manage", Ui.F(FontKind.Semi, 10.2f), ButtonStyle.Ghost,
                IsHoverId("sys:startup-manage"), IsPressedId("sys:startup-manage"), true);
            RectangleF card = _startupRect;
            Ui.FillRound(g, card, 15f, Ui.Card);
            Ui.StrokeRound(g, card, 15f, Ui.Border, 1f);
            if (_startup.Count == 0)
            {
                Ui.TextLeftMiddle(g, "No startup entries found in Run keys or Startup folders.", Ui.F(FontKind.Regular, 11.5f), Ui.TextMuted, card.X + 20f, card.Y + card.Height / 2f);
                return;
            }
            Font nameFont = Ui.F(FontKind.Semi, 11.6f);
            Font cmdFont = Ui.F(FontKind.Regular, 10.2f);
            Font pillFont = Ui.F(FontKind.Semi, 8.8f);
            for (int i = 0; i < _startup.Count && i < 4; i++)
            {
                StartupEntry e = _startup[i];
                float ry = card.Y + 8f + i * 42f;
                float cy = ry + 21f;
                Ui.FillRound(g, card.X + 16f, cy - 13f, 26f, 26f, 8f, Ui.A(Ui.Violet, 22));
                Icons.Draw(g, "arrow", new RectangleF(card.X + 22f, cy - 7f, 14f, 14f), Ui.Violet);

                string src = SourceLabel(e.Source);
                float pw = Ui.PillWidth(g, src, pillFont, 8f);
                float pillX = card.Right - 16f - pw;
                Ui.Pill(g, src, pillFont, pillX, ry + 10f, Ui.A(Ui.Violet, 16), Ui.Violet, 22f, 8f);

                float tx = card.X + 52f;
                float textMax = pillX - 12f - tx;
                Ui.Label(g, Ui.Ellipsize(g, e.Name, nameFont, textMax), nameFont, Ui.Text, tx, ry + 5f);
                Ui.Label(g, Ui.Ellipsize(g, e.Command, cmdFont, textMax), cmdFont, Ui.TextMuted, tx, ry + 23f);
                if (i < _startup.Count - 1 && i < 3)
                {
                    using (Pen line = new Pen(Color.FromArgb(21, 32, 46), 1f)) g.DrawLine(line, card.X + 16f, ry + 42f, card.Right - 16f, ry + 42f);
                }
            }
        }

        private void PaintProcesses(Graphics g)
        {
            Ui.Label(g, "TOP PROCESSES", Ui.F(FontKind.Semi, 9.8f), Ui.TextMuted, MarginX + 2f, _procLabelY + 2f);
            Ui.TextCenterXRight(g, "Largest memory users right now", Ui.F(FontKind.Regular, 10.2f), Ui.TextMuted, MarginX + ContentW, _procLabelY + 2f);
            RectangleF card = _procRect;
            Ui.FillRound(g, card, 15f, Ui.Card);
            Ui.StrokeRound(g, card, 15f, Ui.Border, 1f);
            if (_procs.Count == 0)
            {
                Ui.TextLeftMiddle(g, "Process memory data is not available right now.", Ui.F(FontKind.Regular, 11.5f), Ui.TextMuted, card.X + 20f, card.Y + card.Height / 2f);
                return;
            }
            float maxBytes = 0f;
            for (int i = 0; i < _procs.Count && i < 5; i++) if (_procs[i].Bytes > maxBytes) maxBytes = (float)_procs[i].Bytes;
            float barX = card.X + 256f;
            float barW = card.Right - 108f - barX;
            Font nameFont = Ui.F(FontKind.Semi, 11.4f);
            Font valFont = Ui.F(FontKind.Regular, 10.8f);
            for (int i = 0; i < _procs.Count && i < 5; i++)
            {
                ProcLite p = _procs[i];
                float ry = card.Y + 8f + i * 36f;
                float cy = ry + 18f;
                Color tone = i == 0 ? Ui.Accent : Ui.Blue;
                Ui.TextLeftMiddle(g, (i + 1).ToString(CultureInfo.InvariantCulture), valFont, Ui.TextMuted, card.X + 20f, cy);
                Ui.TextLeftMiddle(g, Ui.Ellipsize(g, p.Name, nameFont, 190f), nameFont, Ui.Text, card.X + 42f, cy);
                float ratio = _procShown[i];
                if (ratio < 0f) ratio = 0f;
                if (ratio > 1f) ratio = 1f;
                Ui.FillRound(g, barX, cy - 3f, barW, 6f, 3f, Color.FromArgb(14, 255, 255, 255));
                if (ratio > 0.004f)
                {
                    float fw = Math.Max(6f, barW * ratio);
                    Ui.FillRound(g, barX, cy - 3f, fw, 6f, 3f, Ui.A(tone, 215));
                    Ui.FillCircle(g, barX + fw, cy, 4.2f, Ui.Card);
                    Ui.FillCircle(g, barX + fw, cy, 2.6f, tone);
                }
                long shownBytes = (long)Math.Round((double)_procShown[i] * maxBytes);
                Ui.TextCenterXRightMiddle(g, ByteFormat.Format(shownBytes), valFont, Ui.TextSoft, card.Right - 20f, cy);
                if (i < _procs.Count - 1)
                {
                    using (Pen line = new Pen(Color.FromArgb(21, 32, 46), 1f)) g.DrawLine(line, card.X + 20f, ry + 36f, card.Right - 20f, ry + 36f);
                }
            }
        }

        protected override void PaintBody(Graphics g, float w)
        {
            PaintHero(g);
            PaintBoost(g);
            PaintStorage(g);
            PaintNetwork(g);
            PaintPc(g);
            PaintStartup(g);
            PaintProcesses(g);
            Ui.DrawWrapped(g, "Live readings come from Windows performance counters and refresh while this page is open. Nothing leaves this PC.",
                Ui.F(FontKind.Regular, 10.6f), Ui.TextMuted, MarginX + 2f, _footerY + 2f, ContentW - 4f, 16.5f, 2);
        }
    }
}
