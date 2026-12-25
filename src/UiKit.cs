using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Text;
using System.Runtime.InteropServices;
using System.Windows.Forms;

namespace Lumen
{
    public enum FontKind
    {
        Regular,
        Semi,
        Bold,
        Light,
        Mono
    }

    public enum ButtonStyle
    {
        Primary,
        Secondary,
        Ghost,
        Danger
    }

    public static class Ui
    {
        public static float Scale = 1f;

        public static readonly Color Bg = Color.FromArgb(9, 13, 19);
        public static readonly Color TitleBg = Color.FromArgb(9, 13, 19);
        public static readonly Color SidebarBg = Color.FromArgb(11, 16, 24);
        public static readonly Color Card = Color.FromArgb(17, 24, 35);
        public static readonly Color CardHover = Color.FromArgb(21, 30, 43);
        public static readonly Color CardDeep = Color.FromArgb(12, 18, 27);
        public static readonly Color Border = Color.FromArgb(27, 39, 54);
        public static readonly Color BorderStrong = Color.FromArgb(42, 58, 78);
        public static readonly Color Text = Color.FromArgb(240, 244, 249);
        public static readonly Color TextSoft = Color.FromArgb(164, 179, 196);
        public static readonly Color TextMuted = Color.FromArgb(105, 122, 143);
        public static Color Accent = Color.FromArgb(95, 230, 192);
        public static Color AccentBright = Color.FromArgb(128, 240, 210);
        public static Color AccentInk = Color.FromArgb(4, 37, 30);
        public static string AccentKey = "mint";
        public static readonly string[] AccentKeys = new string[] { "mint", "sky", "violet", "amber", "rose", "lime" };
        public static readonly string[] AccentNames = new string[] { "Mint", "Sky", "Violet", "Amber", "Rose", "Lime" };
        public static readonly Color Blue = Color.FromArgb(122, 162, 255);
        public static readonly Color Amber = Color.FromArgb(255, 190, 106);
        public static readonly Color Violet = Color.FromArgb(184, 158, 255);
        public static readonly Color Rose = Color.FromArgb(255, 132, 158);
        public static readonly Color Red = Color.FromArgb(240, 96, 106);
        public static readonly Color Green = Color.FromArgb(95, 230, 170);

        public static Color AccentColorFor(string key)
        {
            if (key == "sky") return Color.FromArgb(122, 162, 255);
            if (key == "violet") return Color.FromArgb(184, 158, 255);
            if (key == "amber") return Color.FromArgb(255, 190, 106);
            if (key == "rose") return Color.FromArgb(255, 132, 158);
            if (key == "lime") return Color.FromArgb(170, 235, 110);
            return Color.FromArgb(95, 230, 192);
        }

        public static string NormalizeAccent(string key)
        {
            if (string.IsNullOrEmpty(key)) return "mint";
            for (int i = 0; i < AccentKeys.Length; i++) if (AccentKeys[i] == key) return key;
            return "mint";
        }

        public static void SetAccent(string key)
        {
            key = NormalizeAccent(key);
            AccentKey = key;
            if (key == "sky") { Accent = Color.FromArgb(122, 162, 255); AccentBright = Color.FromArgb(150, 185, 255); AccentInk = Color.FromArgb(8, 20, 48); }
            else if (key == "violet") { Accent = Color.FromArgb(184, 158, 255); AccentBright = Color.FromArgb(204, 184, 255); AccentInk = Color.FromArgb(24, 12, 52); }
            else if (key == "amber") { Accent = Color.FromArgb(255, 190, 106); AccentBright = Color.FromArgb(255, 208, 146); AccentInk = Color.FromArgb(44, 26, 4); }
            else if (key == "rose") { Accent = Color.FromArgb(255, 132, 158); AccentBright = Color.FromArgb(255, 164, 184); AccentInk = Color.FromArgb(48, 10, 24); }
            else if (key == "lime") { Accent = Color.FromArgb(170, 235, 110); AccentBright = Color.FromArgb(192, 245, 140); AccentInk = Color.FromArgb(22, 40, 6); }
            else { Accent = Color.FromArgb(95, 230, 192); AccentBright = Color.FromArgb(128, 240, 210); AccentInk = Color.FromArgb(4, 37, 30); }
        }

        private static readonly StringFormat Typographic;
        private static readonly Dictionary<string, Font> Fonts = new Dictionary<string, Font>();
        private static bool _hasSemibold = true;
        private static bool _hasLight = true;

        [DllImport("user32.dll")]
        private static extern bool SetProcessDPIAware();

        static Ui()
        {
            Typographic = (StringFormat)StringFormat.GenericTypographic.Clone();
            Typographic.FormatFlags |= StringFormatFlags.NoWrap | StringFormatFlags.MeasureTrailingSpaces;
            Typographic.Trimming = StringTrimming.None;
        }

        public static void Init()
        {
            try { SetProcessDPIAware(); } catch { }
            try
            {
                using (Graphics g = Graphics.FromHwnd(IntPtr.Zero))
                {
                    Scale = g.DpiX / 96f;
                }
            }
            catch { Scale = 1f; }
            if (Scale <= 0.1f || Scale > 4f) Scale = 1f;
            _hasSemibold = HasFamily("Segoe UI Semibold");
            _hasLight = HasFamily("Segoe UI Light");
        }

        private static bool HasFamily(string name)
        {
            try
            {
                using (FontFamily family = new FontFamily(name)) { return true; }
            }
            catch { return false; }
        }

        public static float S(float logical) { return logical * Scale; }
        public static int I(float logical) { return (int)Math.Round(logical * Scale); }
        public static Rectangle R(float x, float y, float w, float h) { return new Rectangle(I(x), I(y), I(w), I(h)); }
        public static RectangleF F(float x, float y, float w, float h) { return new RectangleF(x, y, w, h); }

        public static Font F(FontKind kind, float px)
        {
            string key = ((int)kind).ToString() + ":" + px.ToString("0.##", System.Globalization.CultureInfo.InvariantCulture);
            Font font;
            if (Fonts.TryGetValue(key, out font)) return font;
            string family = "Segoe UI";
            FontStyle style = FontStyle.Regular;
            if (kind == FontKind.Semi)
            {
                if (_hasSemibold) family = "Segoe UI Semibold"; else style = FontStyle.Bold;
            }
            else if (kind == FontKind.Bold) style = FontStyle.Bold;
            else if (kind == FontKind.Light)
            {
                if (_hasLight) family = "Segoe UI Light";
            }
            else if (kind == FontKind.Mono) family = "Consolas";
            font = new Font(family, px, style, GraphicsUnit.Pixel);
            Fonts[key] = font;
            return font;
        }

        public static Color Mix(Color a, Color b, float t)
        {
            if (t < 0f) t = 0f;
            if (t > 1f) t = 1f;
            return Color.FromArgb(
                (int)Math.Round(a.A + (b.A - a.A) * t),
                (int)Math.Round(a.R + (b.R - a.R) * t),
                (int)Math.Round(a.G + (b.G - a.G) * t),
                (int)Math.Round(a.B + (b.B - a.B) * t));
        }

        public static Color A(Color c, int alpha)
        {
            return Color.FromArgb(Math.Max(0, Math.Min(255, alpha)), c.R, c.G, c.B);
        }

        public static string Hex(Color c) { return "#" + c.R.ToString("X2") + c.G.ToString("X2") + c.B.ToString("X2"); }

        public static float EaseOut(float t)
        {
            if (t <= 0f) return 0f;
            if (t >= 1f) return 1f;
            float u = 1f - t;
            return 1f - u * u * u;
        }

        public static float EaseInOut(float t)
        {
            if (t <= 0f) return 0f;
            if (t >= 1f) return 1f;
            return t < 0.5f ? 2f * t * t : 1f - 2f * (1f - t) * (1f - t);
        }

        public static float EaseOutBack(float t)
        {
            if (t <= 0f) return 0f;
            if (t >= 1f) return 1f;
            const float c1 = 1.70158f;
            const float c3 = c1 + 1f;
            float u = t - 1f;
            return 1f + c3 * u * u * u + c1 * u * u;
        }

        public static GraphicsPath RoundPath(float x, float y, float w, float h, float r)
        {
            if (w < 0) w = 0;
            if (h < 0) h = 0;
            float d = Math.Min(r * 2f, Math.Min(w, h));
            GraphicsPath path = new GraphicsPath();
            if (d <= 0.01f)
            {
                path.AddRectangle(new RectangleF(x, y, w, h));
                return path;
            }
            path.AddArc(x, y, d, d, 180, 90);
            path.AddArc(x + w - d, y, d, d, 270, 90);
            path.AddArc(x + w - d, y + h - d, d, d, 0, 90);
            path.AddArc(x, y + h - d, d, d, 90, 90);
            path.CloseFigure();
            return path;
        }

        public static void FillRound(Graphics g, float x, float y, float w, float h, float r, Color color)
        {
            if (w <= 0 || h <= 0 || color.A == 0) return;
            using (GraphicsPath path = RoundPath(x, y, w, h, r))
            using (SolidBrush brush = new SolidBrush(color))
            {
                g.FillPath(brush, path);
            }
        }

        public static void FillRound(Graphics g, RectangleF rect, float r, Color color)
        {
            FillRound(g, rect.X, rect.Y, rect.Width, rect.Height, r, color);
        }

        public static void StrokeRound(Graphics g, float x, float y, float w, float h, float r, Color color, float width)
        {
            if (w <= 0 || h <= 0 || color.A == 0) return;
            using (GraphicsPath path = RoundPath(x, y, w, h, r))
            using (Pen pen = new Pen(color, width))
            {
                pen.LineJoin = LineJoin.Round;
                g.DrawPath(pen, path);
            }
        }

        public static void StrokeRound(Graphics g, RectangleF rect, float r, Color color, float width)
        {
            StrokeRound(g, rect.X, rect.Y, rect.Width, rect.Height, r, color, width);
        }

        public static void FillRoundGradient(Graphics g, RectangleF rect, float r, Color topLeft, Color bottomRight)
        {
            if (rect.Width <= 0 || rect.Height <= 0) return;
            using (GraphicsPath path = RoundPath(rect.X, rect.Y, rect.Width, rect.Height, r))
            using (LinearGradientBrush brush = new LinearGradientBrush(rect, topLeft, bottomRight, 35f))
            {
                g.FillPath(brush, path);
            }
        }

        public static void FillCircle(Graphics g, float cx, float cy, float r, Color color)
        {
            using (SolidBrush b = new SolidBrush(color)) g.FillEllipse(b, cx - r, cy - r, r * 2f, r * 2f);
        }

        public static void StrokeCircle(Graphics g, float cx, float cy, float r, Color color, float width)
        {
            using (Pen p = new Pen(color, width)) g.DrawEllipse(p, cx - r, cy - r, r * 2f, r * 2f);
        }

        public static float TW(Graphics g, string text, Font font)
        {
            if (string.IsNullOrEmpty(text)) return 0f;
            return g.MeasureString(text, font, 100000, Typographic).Width;
        }

        public static float TH(Graphics g, Font font)
        {
            return font.GetHeight(g);
        }

        public static void Label(Graphics g, string text, Font font, Color color, float x, float y)
        {
            if (string.IsNullOrEmpty(text)) return;
            using (SolidBrush b = new SolidBrush(color))
            {
                g.DrawString(text, font, b, x, y, Typographic);
            }
        }

        public static void TextCenterX(Graphics g, string text, Font font, Color color, float cx, float y)
        {
            float w = TW(g, text, font);
            Label(g, text, font, color, cx - w / 2f, y);
        }

        public static void TextCenter(Graphics g, string text, Font font, Color color, float cx, float cy)
        {
            float w = TW(g, text, font);
            float h = TH(g, font);
            Label(g, text, font, color, cx - w / 2f, cy - h / 2f);
        }

        public static void TextCenterXRight(Graphics g, string text, Font font, Color color, float right, float y)
        {
            float w = TW(g, text, font);
            Label(g, text, font, color, right - w, y);
        }

        public static void TextCenterXRightMiddle(Graphics g, string text, Font font, Color color, float right, float cy)
        {
            float w = TW(g, text, font);
            float h = TH(g, font);
            Label(g, text, font, color, right - w, cy - h / 2f);
        }

        public static void TextLeftMiddle(Graphics g, string text, Font font, Color color, float x, float cy)
        {
            float h = TH(g, font);
            Label(g, text, font, color, x, cy - h / 2f);
        }

        public static string Ellipsize(Graphics g, string text, Font font, float maxWidth)
        {
            if (string.IsNullOrEmpty(text)) return "";
            if (maxWidth <= 0) return "";
            if (TW(g, text, font) <= maxWidth) return text;
            string dots = "…";
            float dotW = TW(g, dots, font);
            if (dotW > maxWidth) return "";
            int lo = 0, hi = text.Length;
            while (lo < hi)
            {
                int mid = (lo + hi + 1) / 2;
                string candidate = text.Substring(0, mid).TrimEnd();
                if (TW(g, candidate, font) + dotW <= maxWidth) lo = mid;
                else hi = mid - 1;
            }
            if (lo <= 0) return dots;
            return text.Substring(0, lo).TrimEnd() + dots;
        }

        public static string Wrap(Graphics g, string text, Font font, float maxWidth, int maxLines)
        {
            if (string.IsNullOrEmpty(text) || maxWidth <= 0) return "";
            if (maxLines < 1) maxLines = 1;
            string[] paragraphs = text.Replace("\r\n", "\n").Replace('\r', '\n').Split('\n');
            List<string> lines = new List<string>();
            bool truncated = false;

            for (int p = 0; p < paragraphs.Length; p++)
            {
                if (lines.Count >= maxLines) { truncated = true; break; }
                string paragraph = paragraphs[p];
                string[] words = paragraph.Split(new char[] { ' ' }, StringSplitOptions.RemoveEmptyEntries);
                if (words.Length == 0)
                {
                    lines.Add("");
                    if (p < paragraphs.Length - 1 && lines.Count >= maxLines) { truncated = true; break; }
                    continue;
                }
                string cur = "";
                for (int w = 0; w < words.Length; w++)
                {
                    string word = words[w];
                    if (cur.Length == 0)
                    {
                        cur = word;
                    }
                    else
                    {
                        string test = cur + " " + word;
                        if (TW(g, test, font) <= maxWidth)
                        {
                            cur = test;
                        }
                        else
                        {
                            lines.Add(cur);
                            if (lines.Count >= maxLines) { truncated = true; break; }
                            cur = word;
                        }
                    }
                }
                if (truncated) break;
                if (cur.Length > 0)
                {
                    lines.Add(cur);
                    if (lines.Count >= maxLines)
                    {
                        if (p < paragraphs.Length - 1) truncated = true;
                        break;
                    }
                }
            }

            if (truncated && lines.Count > 0)
            {
                int last = lines.Count - 1;
                lines[last] = Ellipsize(g, lines[last] + " more", font, maxWidth);
            }
            return string.Join("\n", lines.ToArray());
        }

        public static int WrapLines(Graphics g, string text, Font font, float maxWidth, int maxLines)
        {
            string wrapped = Wrap(g, text, font, maxWidth, maxLines);
            if (wrapped.Length == 0) return 0;
            return wrapped.Split('\n').Length;
        }

        public static float DrawWrapped(Graphics g, string text, Font font, Color color, float x, float y, float maxWidth, float lineHeight, int maxLines)
        {
            string wrapped = Wrap(g, text, font, maxWidth, maxLines);
            if (wrapped.Length == 0) return 0f;
            string[] lines = wrapped.Split('\n');
            for (int i = 0; i < lines.Length; i++)
            {
                Label(g, lines[i], font, color, x, y + i * lineHeight);
            }
            return lines.Length * lineHeight;
        }

        public static float Pill(Graphics g, string text, Font font, float x, float y, Color bg, Color fg, float h, float padX)
        {
            float w = TW(g, text, font) + padX * 2f;
            FillRound(g, x, y, w, h, h / 2f, bg);
            TextCenter(g, text, font, fg, x + w / 2f, y + h / 2f + 0.5f);
            return w;
        }

        public static float PillWidth(Graphics g, string text, Font font, float padX)
        {
            return TW(g, text, font) + padX * 2f;
        }

        public static void Toggle(Graphics g, float x, float y, float progress, bool hover, Color onColor)
        {
            float w = 44f, h = 24f;
            if (progress < 0f) progress = 0f;
            if (progress > 1f) progress = 1f;
            Color offTrack = hover ? Color.FromArgb(52, 66, 88) : Color.FromArgb(40, 52, 70);
            Color onTrack = hover ? Mix(onColor, Color.White, 0.12f) : onColor;
            Color track = Mix(offTrack, onTrack, progress);
            FillRound(g, x, y, w, h, h / 2f, track);
            float thumbR = 9f;
            float left = x + 3f + thumbR;
            float right = x + w - 3f - thumbR;
            float cx = left + (right - left) * progress;
            float cy = y + h / 2f;
            FillCircle(g, cx, cy + 1f, thumbR, Color.FromArgb(50, 0, 0, 0));
            FillCircle(g, cx, cy, thumbR, progress > 0.5f ? Color.White : Color.FromArgb(222, 231, 241));
        }

        public static void Spinner(Graphics g, float cx, float cy, float r, float angle, Color color, float width)
        {
            using (Pen p = new Pen(color, width))
            {
                p.StartCap = LineCap.Round;
                p.EndCap = LineCap.Round;
                g.DrawArc(p, cx - r, cy - r, r * 2f, r * 2f, angle, 250f);
            }
        }

        public static void Checkbox(Graphics g, float x, float y, float size, bool isChecked, bool hover)
        {
            Color border = isChecked ? Accent : (hover ? AccentBright : BorderStrong);
            if (isChecked) FillRound(g, x, y, size, size, 6f, Accent);
            else FillRound(g, x, y, size, size, 6f, hover ? CardHover : Color.FromArgb(14, 21, 31));
            StrokeRound(g, x, y, size, size, 6f, border, 1.2f);
            if (isChecked)
            {
                using (Pen p = new Pen(AccentInk, 2.1f))
                {
                    p.StartCap = LineCap.Round;
                    p.EndCap = LineCap.Round;
                    p.LineJoin = LineJoin.Round;
                    PointF[] pts = new PointF[]
                    {
                        new PointF(x + size * 0.26f, y + size * 0.52f),
                        new PointF(x + size * 0.44f, y + size * 0.70f),
                        new PointF(x + size * 0.75f, y + size * 0.32f)
                    };
                    g.DrawLines(p, pts);
                }
            }
        }

        public static void DrawButton(Graphics g, RectangleF r, string text, Font font, ButtonStyle style, bool hover, bool pressed, bool enabled)
        {
            Color fill, border, fg;
            if (style == ButtonStyle.Primary)
            {
                fill = Accent; border = Color.Transparent; fg = AccentInk;
                if (pressed) fill = Mix(Accent, Color.Black, 0.12f);
                else if (hover) fill = Mix(Accent, Color.White, 0.14f);
            }
            else if (style == ButtonStyle.Danger)
            {
                fill = Color.FromArgb(226, 76, 86); border = Color.Transparent; fg = Color.White;
                if (pressed) fill = Mix(fill, Color.Black, 0.15f);
                else if (hover) fill = Mix(fill, Color.White, 0.10f);
            }
            else if (style == ButtonStyle.Ghost)
            {
                fill = Color.Transparent; border = Color.Transparent; fg = TextSoft;
                if (pressed) fill = Color.FromArgb(14, 22, 33);
                else if (hover) fill = Color.FromArgb(22, 31, 45);
                if (hover || pressed) fg = Text;
            }
            else
            {
                fill = Color.FromArgb(20, 29, 42); border = BorderStrong; fg = Text;
                if (pressed) fill = Color.FromArgb(14, 21, 32);
                else if (hover) fill = Color.FromArgb(27, 39, 56);
            }

            if (!enabled)
            {
                fill = Color.FromArgb(18, 25, 36);
                border = Border;
                fg = TextMuted;
            }
            if (fill.A > 0) FillRound(g, r, 10f, fill);
            if (border.A > 0) StrokeRound(g, r, 10f, border, 1f);
            TextCenter(g, text, font, fg, r.X + r.Width / 2f, r.Y + r.Height / 2f + 0.5f);
        }

        public static void SetRoundRegion(Control control, float radiusLogical)
        {
            if (control.ClientSize.Width <= 0 || control.ClientSize.Height <= 0) return;
            using (GraphicsPath path = RoundPath(0, 0, control.ClientSize.Width, control.ClientSize.Height, S(radiusLogical)))
            {
                control.Region = new Region(path);
            }
        }

        public static void DrawLogo(Graphics g, float x, float y, float size)
        {
            RectangleF r = new RectangleF(x, y, size, size);
            using (GraphicsPath clip = RoundPath(x, y, size, size, size * 0.28f))
            {
                GraphicsState st = g.Save();
                g.SetClip(clip, CombineMode.Intersect);
                using (LinearGradientBrush bg = new LinearGradientBrush(r, AccentBright, Mix(Accent, Color.FromArgb(74, 134, 255), 0.6f), 55f))
                {
                    g.FillRectangle(bg, r);
                }
                using (SolidBrush glow = new SolidBrush(Color.FromArgb(46, 255, 255, 255)))
                {
                    g.FillEllipse(glow, x - size * 0.25f, y - size * 0.35f, size * 0.9f, size * 0.9f);
                }
                g.Restore(st);
            }
            float cx = x + size / 2f;
            float cy = y + size / 2f;
            float o = size * 0.29f;
            float c = size * 0.085f;
            using (GraphicsPath star = new GraphicsPath())
            {
                star.AddBezier(cx, cy - o, cx + c, cy - c, cx + c, cy - c, cx + o, cy);
                star.AddBezier(cx + o, cy, cx + c, cy + c, cx + c, cy + c, cx, cy + o);
                star.AddBezier(cx, cy + o, cx - c, cy + c, cx - c, cy + c, cx - o, cy);
                star.AddBezier(cx - o, cy, cx - c, cy - c, cx - c, cy - c, cx, cy - o);
                star.CloseFigure();
                using (SolidBrush white = new SolidBrush(Color.FromArgb(250, 255, 255)))
                {
                    g.FillPath(white, star);
                }
            }
        }
    }

    public static class Icons
    {
        public static void Draw(Graphics g, string name, RectangleF box, Color color)
        {
            float unit = box.Width / 20f;
            GraphicsState st = g.Save();
            g.TranslateTransform(box.X, box.Y);
            g.ScaleTransform(unit, unit);
            using (Pen p = new Pen(color, 1.75f))
            {
                p.StartCap = LineCap.Round;
                p.EndCap = LineCap.Round;
                p.LineJoin = LineJoin.Round;
                switch (name)
                {
                    case "overview":
                        g.DrawArc(p, 2.8f, 5.2f, 14.4f, 14.4f, 180f, 180f);
                        g.DrawLine(p, 10f, 12.4f, 14.2f, 8.4f);
                        using (SolidBrush b = new SolidBrush(color)) g.FillEllipse(b, 8.5f, 10.9f, 3f, 3f);
                        g.DrawLine(p, 4.6f, 16.4f, 15.4f, 16.4f);
                        break;
                    case "privacy":
                        using (GraphicsPath path = new GraphicsPath())
                        {
                            path.AddLine(10f, 2.3f, 16.4f, 4.7f);
                            path.AddLine(16.4f, 4.7f, 16.4f, 9.3f);
                            path.AddBezier(16.4f, 9.3f, 16.4f, 13.2f, 13.8f, 16.0f, 10f, 17.8f);
                            path.AddBezier(10f, 17.8f, 6.2f, 16.0f, 3.6f, 13.2f, 3.6f, 9.3f);
                            path.AddLine(3.6f, 9.3f, 3.6f, 4.7f);
                            path.CloseFigure();
                            g.DrawPath(p, path);
                        }
                        g.DrawLines(p, new PointF[] { new PointF(7.2f, 9.8f), new PointF(9.1f, 11.7f), new PointF(12.9f, 7.7f) });
                        break;
                    case "performance":
                        using (GraphicsPath path = new GraphicsPath())
                        using (SolidBrush b = new SolidBrush(color))
                        {
                            path.AddPolygon(new PointF[]
                            {
                                new PointF(11.6f, 1.8f), new PointF(4.6f, 11.0f), new PointF(9.1f, 11.0f),
                                new PointF(8.1f, 18.2f), new PointF(15.4f, 8.7f), new PointF(10.9f, 8.7f)
                            });
                            g.FillPath(b, path);
                        }
                        break;
                    case "apps":
                        for (int i = 0; i < 4; i++)
                        {
                            float x = (i % 2 == 0) ? 2.8f : 10.6f;
                            float y = (i < 2) ? 2.8f : 10.6f;
                            using (GraphicsPath path = Ui.RoundPath(x, y, 6.6f, 6.6f, 1.9f)) g.DrawPath(p, path);
                        }
                        break;
                    case "cleanup":
                        using (GraphicsPath path = new GraphicsPath())
                        using (SolidBrush b = new SolidBrush(color))
                        {
                            path.AddBezier(9.3f, 3.0f, 9.9f, 7.3f, 11.6f, 9.4f, 16.6f, 10.3f);
                            path.AddBezier(16.6f, 10.3f, 11.6f, 10.9f, 10.0f, 12.3f, 9.3f, 17.6f);
                            path.AddBezier(9.3f, 17.6f, 8.6f, 12.3f, 7.1f, 10.9f, 2.0f, 10.3f);
                            path.AddBezier(2.0f, 10.3f, 7.1f, 9.4f, 8.7f, 7.3f, 9.3f, 3.0f);
                            path.CloseFigure();
                            g.FillPath(b, path);
                        }
                        using (Pen thin = new Pen(color, 1.4f))
                        {
                            thin.StartCap = LineCap.Round; thin.EndCap = LineCap.Round;
                            g.DrawLine(thin, 16.1f, 2.4f, 16.1f, 5.6f);
                            g.DrawLine(thin, 14.5f, 4.0f, 17.7f, 4.0f);
                        }
                        break;
                    case "restore":
                        g.DrawArc(p, 3.2f, 3.2f, 13.6f, 13.6f, 300f, 272f);
                        g.DrawLine(p, 13.4f, 4.1f, 10.1f, 3.7f);
                        g.DrawLine(p, 13.4f, 4.1f, 14.8f, 7.2f);
                        break;
                    case "check":
                        g.DrawLines(p, new PointF[] { new PointF(4.4f, 10.4f), new PointF(8.3f, 14.2f), new PointF(15.8f, 6.2f) });
                        break;
                    case "folder":
                        using (GraphicsPath path = new GraphicsPath())
                        {
                            path.AddLine(2.6f, 5.4f, 7.7f, 5.4f);
                            path.AddLine(7.7f, 5.4f, 9.4f, 7.4f);
                            path.AddLine(9.4f, 7.4f, 17.4f, 7.4f);
                            path.AddLine(17.4f, 7.4f, 17.4f, 15.9f);
                            path.AddLine(17.4f, 15.9f, 2.6f, 15.9f);
                            path.CloseFigure();
                            g.DrawPath(p, path);
                        }
                        break;
                    case "refresh":
                        g.DrawArc(p, 3.4f, 3.4f, 13.2f, 13.2f, 300f, 250f);
                        g.DrawLine(p, 13.8f, 4.2f, 10.6f, 3.8f);
                        g.DrawLine(p, 13.8f, 4.2f, 15.2f, 7.1f);
                        break;
                    case "info":
                        g.DrawEllipse(p, 2.8f, 2.8f, 14.4f, 14.4f);
                        g.DrawLine(p, 10f, 9.2f, 10f, 13.8f);
                        using (SolidBrush b = new SolidBrush(color)) g.FillEllipse(b, 8.9f, 5.8f, 2.2f, 2.2f);
                        break;
                    case "warn":
                        g.DrawEllipse(p, 2.8f, 2.8f, 14.4f, 14.4f);
                        g.DrawLine(p, 10f, 5.8f, 10f, 10.8f);
                        using (SolidBrush b = new SolidBrush(color)) g.FillEllipse(b, 8.9f, 13.2f, 2.2f, 2.2f);
                        break;
                    case "temp":
                        using (GraphicsPath path = new GraphicsPath())
                        {
                            path.AddLine(4.4f, 2.8f, 11.6f, 2.8f);
                            path.AddLine(11.6f, 2.8f, 15.6f, 6.8f);
                            path.AddLine(15.6f, 6.8f, 15.6f, 17.2f);
                            path.AddLine(15.6f, 17.2f, 4.4f, 17.2f);
                            path.CloseFigure();
                            g.DrawPath(p, path);
                            g.DrawLine(p, 11.4f, 3.0f, 11.4f, 7.0f);
                            g.DrawLine(p, 11.4f, 7.0f, 15.4f, 7.0f);
                        }
                        g.DrawLine(p, 7.2f, 10.6f, 12.8f, 10.6f);
                        g.DrawLine(p, 7.2f, 13.6f, 11.4f, 13.6f);
                        break;
                    case "window":
                        using (GraphicsPath path = Ui.RoundPath(2.8f, 3.6f, 14.4f, 12.8f, 1.6f)) g.DrawPath(p, path);
                        g.DrawLine(p, 10f, 3.8f, 10f, 16.2f);
                        g.DrawLine(p, 3.0f, 7.6f, 17.0f, 7.6f);
                        break;
                    case "dump":
                        using (GraphicsPath path = new GraphicsPath())
                        {
                            path.AddLine(10f, 2.8f, 17.4f, 16.6f);
                            path.AddLine(17.4f, 16.6f, 2.6f, 16.6f);
                            path.CloseFigure();
                            g.DrawPath(p, path);
                        }
                        g.DrawLine(p, 10f, 7.6f, 10f, 11.6f);
                        using (SolidBrush b = new SolidBrush(color)) g.FillEllipse(b, 8.9f, 13.1f, 2.2f, 2.2f);
                        break;
                    case "image":
                        using (GraphicsPath path = Ui.RoundPath(2.8f, 3.8f, 14.4f, 12.4f, 2f)) g.DrawPath(p, path);
                        using (SolidBrush b = new SolidBrush(color)) g.FillEllipse(b, 5.8f, 6.4f, 2.5f, 2.5f);
                        g.DrawLines(p, new PointF[] { new PointF(4.4f, 14.4f), new PointF(8.4f, 10.5f), new PointF(10.9f, 12.7f), new PointF(12.9f, 11.0f), new PointF(15.8f, 14.2f) });
                        break;
                    case "trash":
                        g.DrawLine(p, 3.4f, 5.8f, 16.6f, 5.8f);
                        g.DrawLines(p, new PointF[] { new PointF(7.5f, 5.6f), new PointF(7.8f, 3.4f), new PointF(12.2f, 3.4f), new PointF(12.5f, 5.6f) });
                        g.DrawLines(p, new PointF[] { new PointF(5.2f, 6.2f), new PointF(6.0f, 17.0f), new PointF(14.0f, 17.0f), new PointF(14.8f, 6.2f) });
                        g.DrawLine(p, 8.4f, 9.0f, 8.7f, 14.2f);
                        g.DrawLine(p, 11.6f, 9.0f, 11.3f, 14.2f);
                        break;
                    case "arrow":
                        g.DrawLine(p, 3.5f, 10f, 16f, 10f);
                        g.DrawLines(p, new PointF[] { new PointF(11.6f, 5.4f), new PointF(16.2f, 10f), new PointF(11.6f, 14.6f) });
                        break;
                    case "tools":
                        g.DrawLine(p, 4.4f, 15.6f, 10.8f, 9.2f);
                        g.DrawArc(p, 8.4f, 1.8f, 9.2f, 9.2f, 32f, 252f);
                        break;
                    case "globe":
                        g.DrawEllipse(p, 2.8f, 2.8f, 14.4f, 14.4f);
                        g.DrawEllipse(p, 6.9f, 2.8f, 6.2f, 14.4f);
                        g.DrawLine(p, 2.9f, 10f, 17.1f, 10f);
                        break;
                    case "gear":
                        g.DrawEllipse(p, 4.3f, 4.3f, 11.4f, 11.4f);
                        g.DrawEllipse(p, 7.9f, 7.9f, 4.2f, 4.2f);
                        for (int i = 0; i < 8; i++)
                        {
                            double a = i * Math.PI / 4.0;
                            float c = (float)Math.Cos(a), s = (float)Math.Sin(a);
                            g.DrawLine(p, 10f + c * 5.7f, 10f + s * 5.7f, 10f + c * 7.6f, 10f + s * 7.6f);
                        }
                        break;
                    case "clock":
                        g.DrawEllipse(p, 2.8f, 2.8f, 14.4f, 14.4f);
                        g.DrawLine(p, 10f, 5.9f, 10f, 10.3f);
                        g.DrawLine(p, 10f, 10.3f, 13.3f, 12.1f);
                        break;
                    case "activity":
                        g.DrawLines(p, new PointF[]
                        {
                            new PointF(2.4f, 10.5f), new PointF(5.8f, 10.5f), new PointF(8.1f, 4.6f),
                            new PointF(11.5f, 15.8f), new PointF(13.6f, 10.5f), new PointF(17.6f, 10.5f)
                        });
                        break;
                    case "chip":
                        using (GraphicsPath path = Ui.RoundPath(5.4f, 5.4f, 9.2f, 9.2f, 1.8f)) g.DrawPath(p, path);
                        using (GraphicsPath path = Ui.RoundPath(8.3f, 8.3f, 3.4f, 3.4f, 0.8f)) g.DrawPath(p, path);
                        for (int i = 0; i < 3; i++)
                        {
                            float o = 7.5f + i * 2.5f;
                            g.DrawLine(p, o, 2.8f, o, 5.4f);
                            g.DrawLine(p, o, 14.6f, o, 17.2f);
                            g.DrawLine(p, 2.8f, o, 5.4f, o);
                            g.DrawLine(p, 14.6f, o, 17.2f, o);
                        }
                        break;
                    case "disk":
                        g.DrawEllipse(p, 3.4f, 4.2f, 13.2f, 5.2f);
                        g.DrawLine(p, 3.4f, 6.8f, 3.4f, 15.2f);
                        g.DrawLine(p, 16.6f, 6.8f, 16.6f, 15.2f);
                        g.DrawArc(p, 3.4f, 12.6f, 13.2f, 5.2f, 0f, 180f);
                        break;
                    case "battery":
                        using (GraphicsPath path = Ui.RoundPath(2.6f, 6.4f, 14.6f, 7.2f, 2.2f)) g.DrawPath(p, path);
                        g.DrawLine(p, 17.8f, 8.6f, 17.8f, 11.4f);
                        Ui.FillRound(g, 5.2f, 8.4f, 6.4f, 3.2f, 1.4f, color);
                        break;
                    case "zap":
                        using (GraphicsPath path = new GraphicsPath())
                        {
                            path.AddLine(11.4f, 2.4f, 4.6f, 10.9f);
                            path.AddLine(4.6f, 10.9f, 9.2f, 10.9f);
                            path.AddLine(9.2f, 10.9f, 8.4f, 17.6f);
                            path.AddLine(8.4f, 17.6f, 15.4f, 9.1f);
                            path.AddLine(15.4f, 9.1f, 10.8f, 9.1f);
                            path.CloseFigure();
                            g.DrawPath(p, path);
                        }
                        break;
                    case "report":
                        using (GraphicsPath path = new GraphicsPath())
                        {
                            path.AddLine(5.2f, 2.8f, 11.6f, 2.8f);
                            path.AddLine(11.6f, 2.8f, 14.8f, 6.0f);
                            path.AddLine(14.8f, 6.0f, 14.8f, 17.2f);
                            path.AddLine(14.8f, 17.2f, 5.2f, 17.2f);
                            path.CloseFigure();
                            g.DrawPath(p, path);
                        }
                        g.DrawLines(p, new PointF[] { new PointF(11.4f, 2.9f), new PointF(11.4f, 6.1f), new PointF(14.7f, 6.1f) });
                        g.DrawLine(p, 7.8f, 9.8f, 12.2f, 9.8f);
                        g.DrawLine(p, 7.8f, 12.3f, 12.2f, 12.3f);
                        g.DrawLine(p, 7.8f, 14.8f, 10.4f, 14.8f);
                        break;
                    case "gamepad":
                        using (GraphicsPath path = Ui.RoundPath(2.0f, 6.2f, 16.0f, 8.4f, 4.0f)) g.DrawPath(p, path);
                        g.DrawLine(p, 4.8f, 10.4f, 7.8f, 10.4f);
                        g.DrawLine(p, 6.3f, 8.9f, 6.3f, 11.9f);
                        using (SolidBrush b = new SolidBrush(color))
                        {
                            g.FillEllipse(b, 12.0f, 8.9f, 2.1f, 2.1f);
                            g.FillEllipse(b, 14.1f, 10.9f, 2.1f, 2.1f);
                        }
                        break;
                    case "sparkle":
                        using (GraphicsPath path = new GraphicsPath())
                        using (SolidBrush b = new SolidBrush(color))
                        {
                            path.AddBezier(9.2f, 2.4f, 9.8f, 7.6f, 11.4f, 9.4f, 16.6f, 9.9f);
                            path.AddBezier(16.6f, 9.9f, 11.4f, 10.5f, 9.9f, 12.2f, 9.2f, 17.6f);
                            path.AddBezier(9.2f, 17.6f, 8.5f, 12.2f, 7.0f, 10.5f, 1.8f, 9.9f);
                            path.AddBezier(1.8f, 9.9f, 7.0f, 9.4f, 8.6f, 7.6f, 9.2f, 2.4f);
                            path.CloseFigure();
                            g.FillPath(b, path);
                        }
                        using (Pen thin = new Pen(color, 1.4f))
                        {
                            thin.StartCap = LineCap.Round; thin.EndCap = LineCap.Round;
                            g.DrawLine(thin, 16.2f, 3.0f, 16.2f, 6.4f);
                            g.DrawLine(thin, 14.5f, 4.7f, 17.9f, 4.7f);
                        }
                        break;
                    case "search":
                        g.DrawEllipse(p, 3.2f, 3.2f, 10.4f, 10.4f);
                        g.DrawLine(p, 12.4f, 12.4f, 17.0f, 17.0f);
                        break;
                    case "wifi":
                        g.DrawArc(p, 1.8f, 2.8f, 16.4f, 16.4f, 225f, 90f);
                        g.DrawArc(p, 4.8f, 5.8f, 10.4f, 10.4f, 225f, 90f);
                        using (SolidBrush b = new SolidBrush(color)) g.FillEllipse(b, 8.3f, 13.9f, 3.4f, 3.4f);
                        break;
                }
            }
            g.Restore(st);
        }
    }

    public sealed class HotRegion
    {
        public string Id;
        public RectangleF Rect;
        public bool IsHeader;
        public bool Enabled = true;
        public Action Click;

        public bool Hit(PointF p)
        {
            return Rect.Contains(p);
        }
    }

    public abstract class PageView : Control
    {
        protected readonly MainForm Host;
        protected readonly List<HotRegion> BodyRegions = new List<HotRegion>();
        protected readonly List<HotRegion> HeaderRegions = new List<HotRegion>();
        protected readonly float HeaderH = 96f;
        protected const float MarginX = 36f;
        protected float Scroll;
        protected float MaxScroll;
        protected float ContentHeight;
        protected HotRegion Hover;
        protected HotRegion PressedRegion;
        protected bool LayoutDirty = true;

        private RectangleF _thumbRect;
        private RectangleF _trackRect;
        private bool _draggingThumb;
        private bool _thumbHover;
        private float _dragGrab;
        private bool _scrollbarHot;
        private Timer _animTimer;
        private RectangleF _applyRect;
        private PointF _lastMouse = new PointF(-1f, -1f);
        private float _enter;
        private float _enterDir;
        protected float AmbientTime;

        protected PageView(MainForm host)
        {
            Host = host;
            Dock = DockStyle.Fill;
            BackColor = Ui.Bg;
            DoubleBuffered = true;
            ResizeRedraw = true;
            TabStop = true;
            SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw | ControlStyles.Selectable, true);
        }

        protected virtual string PageTitle { get { return "Overview"; } }
        protected virtual string PageSubtitle { get { return ""; } }
        protected virtual bool ShowApply { get { return true; } }

        protected float ViewW { get { return ClientSize.Width / Ui.Scale; } }
        protected float ViewH { get { return ClientSize.Height / Ui.Scale; } }
        protected float ContentW { get { return Math.Max(220f, ViewW - MarginX * 2f - 18f); } }
        protected RectangleF ApplyRect { get { return _applyRect; } }

        public virtual void RefreshData()
        {
            LayoutDirty = true;
            Invalidate();
        }

        protected abstract void BuildLayout(Graphics g, float w);
        protected abstract void PaintHeader(Graphics g, float w);
        protected abstract void PaintBody(Graphics g, float w);

        protected virtual void OnResetAnimation() { }
        protected virtual bool OnAnimationTick() { return false; }
        protected virtual bool WantsAmbient { get { return false; } }
        protected virtual bool OnPageKeyPress(KeyPressEventArgs e) { return false; }
        protected virtual bool OnPageKeyDown(KeyEventArgs e) { return false; }

        protected void Register(string id, RectangleF rect, Action click)
        {
            HotRegion r = new HotRegion();
            r.Id = id;
            r.Rect = rect;
            r.Click = click;
            BodyRegions.Add(r);
        }

        protected void RegisterHeader(string id, RectangleF rect, Action click)
        {
            HotRegion r = new HotRegion();
            r.Id = id;
            r.Rect = rect;
            r.IsHeader = true;
            r.Click = click;
            HeaderRegions.Add(r);
        }

        public void PrepareEnter(int dir)
        {
            _enterDir = dir > 0 ? 1f : (dir < 0 ? -1f : 0f);
            _enter = 0f;
        }

        protected bool IsHoverId(string id) { return Hover != null && Hover.Id == id; }
        protected bool IsPressedId(string id) { return PressedRegion != null && PressedRegion.Id == id; }
        protected bool HasBodyRegion(string id)
        {
            foreach (HotRegion r in BodyRegions) if (r.Id == id) return true;
            return false;
        }

        protected bool IsHeaderHover(string id)
        {
            HotRegion h = HeaderHit(new PointF(_lastMouse.X, _lastMouse.Y));
            return h != null && h.Id == id;
        }

        private HotRegion HeaderHit(PointF p)
        {
            for (int i = HeaderRegions.Count - 1; i >= 0; i--)
            {
                if (HeaderRegions[i].Enabled && HeaderRegions[i].Hit(p)) return HeaderRegions[i];
            }
            return null;
        }

        private HotRegion BodyHit(PointF clientLogical)
        {
            if (clientLogical.Y < HeaderH || clientLogical.Y > ViewH) return null;
            if (clientLogical.X < 0 || clientLogical.X > ViewW) return null;
            PointF p = new PointF(clientLogical.X, clientLogical.Y - HeaderH + Scroll);
            for (int i = BodyRegions.Count - 1; i >= 0; i--)
            {
                if (BodyRegions[i].Enabled && BodyRegions[i].Hit(p)) return BodyRegions[i];
            }
            return null;
        }

        private void DoLayout(Graphics g, float w)
        {
            HeaderRegions.Clear();
            BodyRegions.Clear();
            ContentHeight = 0f;
            if (ShowApply)
            {
                _applyRect = new RectangleF(w - MarginX - 174f, 25f, 174f, 40f);
                HotRegion r = new HotRegion();
                r.Id = "header:apply";
                r.Rect = _applyRect;
                r.IsHeader = true;
                r.Click = delegate { Host.RequestApply(); };
                HeaderRegions.Add(r);
            }
            BuildLayout(g, w);
            float viewBody = Math.Max(1f, ViewH - HeaderH);
            MaxScroll = Math.Max(0f, ContentHeight - viewBody);
            if (Scroll > MaxScroll) Scroll = MaxScroll;
            if (Scroll < 0f) Scroll = 0f;
            LayoutDirty = false;
        }

        private void EnsureLayout(Graphics g)
        {
            float w = ViewW;
            if (w <= 10f || ViewH <= 10f) return;
            if (LayoutDirty) DoLayout(g, w);
            UpdateScrollMetrics();
        }

        private void UpdateScrollMetrics()
        {
            float h = ViewH;
            float w = ViewW;
            float trackY = HeaderH + 8f;
            float trackH = Math.Max(1f, h - HeaderH - 18f);
            _trackRect = new RectangleF(w - 13f, trackY, 6f, trackH);
            if (MaxScroll <= 0.01f)
            {
                _thumbRect = RectangleF.Empty;
                return;
            }
            float viewBody = Math.Max(1f, h - HeaderH);
            float content = Math.Max(viewBody + MaxScroll, 1f);
            float thumbH = Math.Max(38f, trackH * (viewBody / content));
            if (thumbH > trackH) thumbH = trackH;
            float thumbY = trackY + (trackH - thumbH) * (Scroll / MaxScroll);
            _thumbRect = new RectangleF(w - 14f, thumbY, 7f, thumbH);
        }

        private void PaintScrollbar(Graphics g, float w, float h)
        {
            if (MaxScroll <= 0.01f || _thumbRect.Height <= 0f) return;
            bool active = _draggingThumb || _thumbHover || _scrollbarHot;
            Color c = Color.FromArgb(active ? 130 : 58, 180, 198, 222);
            Ui.FillRound(g, _thumbRect.X, _thumbRect.Y, _thumbRect.Width, _thumbRect.Height, 3.5f, c);
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.PixelOffsetMode = PixelOffsetMode.HighQuality;
            g.TextRenderingHint = TextRenderingHint.ClearTypeGridFit;
            g.InterpolationMode = InterpolationMode.HighQualityBicubic;
            g.Clear(Ui.Bg);
            float w = ViewW, h = ViewH;
            if (w <= 20f || h <= 40f) return;
            g.ScaleTransform(Ui.Scale, Ui.Scale);
            EnsureLayout(g);
            GraphicsState enterState = g.Save();
            float enter = Ui.EaseOut(_enter);
            float enterOff = (1f - enter) * 12f;
            float enterX = (1f - enter) * 20f * _enterDir;
            if (enterOff > 0.01f || Math.Abs(enterX) > 0.01f) g.TranslateTransform(enterX, enterOff);
            PaintHeader(g, w);
            GraphicsState st = g.Save();
            g.SetClip(new RectangleF(0f, HeaderH, w, h - HeaderH), CombineMode.Replace);
            g.TranslateTransform(0f, HeaderH - Scroll);
            PaintBody(g, w);
            g.Restore(st);
            g.Restore(enterState);
            if (_enter < 1f)
            {
                using (SolidBrush fade = new SolidBrush(Ui.A(Ui.Bg, (int)((1f - enter) * 235f))))
                {
                    g.FillRectangle(fade, 0f, 0f, w, h);
                }
            }
            PaintScrollbar(g, w, h);
        }

        protected virtual string ApplyButtonText()
        {
            int count = Host.SelectionCount;
            return count > 0 ? "Review & apply" : "Review & apply";
        }

        protected void PaintHeaderBase(Graphics g, float w, bool drawApply)
        {
            Ui.Label(g, PageTitle, Ui.F(FontKind.Semi, 25f), Ui.Text, MarginX, 17f);
            float subMax = drawApply ? (_applyRect.X - MarginX - 24f) : (w - MarginX * 2f);
            Ui.Label(g, Ui.Ellipsize(g, PageSubtitle, Ui.F(FontKind.Regular, 12.5f), subMax), Ui.F(FontKind.Regular, 12.5f), Ui.TextSoft, MarginX, 56f);

            if (drawApply)
            {
                bool hover = IsHeaderHover("header:apply");
                HotRegion pressed = PressedRegion;
                bool pressedNow = pressed != null && pressed.Id == "header:apply";
                int count = Host.SelectionCount;
                RectangleF r = _applyRect;
                Color fill = count > 0 ? Ui.Accent : Color.FromArgb(25, 35, 49);
                if (hover) fill = count > 0 ? Ui.Mix(Ui.Accent, Color.White, 0.14f) : Color.FromArgb(31, 43, 60);
                if (pressedNow) fill = count > 0 ? Ui.Mix(Ui.Accent, Color.Black, 0.12f) : Color.FromArgb(22, 31, 45);
                Ui.FillRound(g, r, 11f, fill);
                if (count == 0) Ui.StrokeRound(g, r, 11f, Ui.BorderStrong, 1f);
                Color fg = count > 0 ? Ui.AccentInk : Ui.TextSoft;
                Ui.TextLeftMiddle(g, "Review & apply", Ui.F(FontKind.Semi, 12.3f), fg, r.X + 16f, r.Y + r.Height / 2f);
                string num = count.ToString();
                float pw = Math.Max(24f, Ui.TW(g, num, Ui.F(FontKind.Semi, 11f)) + 14f);
                Color pillBg = count > 0 ? Color.FromArgb(38, 0, 0, 0) : Color.FromArgb(20, 255, 255, 255);
                Color pillFg = count > 0 ? Ui.AccentInk : Ui.TextMuted;
                Ui.FillRound(g, r.Right - 12f - pw, r.Y + 9f, pw, 22f, 11f, pillBg);
                Ui.TextCenter(g, num, Ui.F(FontKind.Semi, 11f), pillFg, r.Right - 12f - pw / 2f, r.Y + 20.4f);
            }
        }

        public void StartAnimation()
        {
            if (_animTimer == null)
            {
                _animTimer = new Timer();
                _animTimer.Interval = 15;
                _animTimer.Tick += delegate
                {
                    if (!Visible)
                    {
                        _animTimer.Stop();
                        return;
                    }
                    if (_enter < 1f)
                    {
                        _enter += 0.015f / 0.24f;
                        if (_enter > 1f) _enter = 1f;
                    }
                    if (WantsAmbient) AmbientTime += 0.015f;
                    bool more = OnAnimationTick();
                    Invalidate();
                    if (!more && _enter >= 1f && !WantsAmbient) _animTimer.Stop();
                };
            }
            if (!_animTimer.Enabled) _animTimer.Start();
        }

        protected override void OnMouseEnter(EventArgs e)
        {
            base.OnMouseEnter(e);
            Focus();
        }

        protected override void OnMouseLeave(EventArgs e)
        {
            base.OnMouseLeave(e);
            if (Hover != null || _scrollbarHot || _thumbHover)
            {
                Hover = null;
                _scrollbarHot = false;
                _thumbHover = false;
                Invalidate();
            }
        }

        protected override void OnMouseMove(MouseEventArgs e)
        {
            base.OnMouseMove(e);
            PointF p = new PointF(e.X / Ui.Scale, e.Y / Ui.Scale);
            _lastMouse = p;
            if (_draggingThumb)
            {
                if (MaxScroll > 0f)
                {
                    float trackY = _trackRect.Y;
                    float avail = Math.Max(1f, _trackRect.Height - _thumbRect.Height);
                    float y = p.Y - _dragGrab - trackY;
                    float ratio = Math.Max(0f, Math.Min(1f, y / avail));
                    Scroll = ratio * MaxScroll;
                    Invalidate();
                }
                return;
            }

            bool overThumb = MaxScroll > 0f && p.X >= ViewW - 24f && p.Y >= HeaderH && _thumbRect.Contains(p);
            bool overTrack = MaxScroll > 0f && p.X >= ViewW - 24f && p.Y >= HeaderH && p.Y <= ViewH;
            HotRegion newHover = null;
            if (p.Y < HeaderH) newHover = HeaderHit(p);
            else if (!overTrack) newHover = BodyHit(p);

            bool changed = newHover != Hover || overThumb != _thumbHover || overTrack != _scrollbarHot || PressedRegion != null;
            Hover = newHover;
            _thumbHover = overThumb;
            _scrollbarHot = overTrack;
            Cursor = (newHover != null || overThumb || overTrack) ? Cursors.Hand : Cursors.Default;
            if (changed) Invalidate();
        }

        protected override void OnMouseDown(MouseEventArgs e)
        {
            base.OnMouseDown(e);
            if (e.Button != MouseButtons.Left) return;
            Focus();
            PointF p = new PointF(e.X / Ui.Scale, e.Y / Ui.Scale);
            _lastMouse = p;
            if (MaxScroll > 0f && p.X >= ViewW - 24f && p.Y >= HeaderH)
            {
                if (_thumbRect.Contains(p))
                {
                    _draggingThumb = true;
                    _dragGrab = p.Y - _thumbRect.Y;
                    Capture = true;
                    Invalidate();
                    return;
                }
                if (p.Y >= _trackRect.Y && p.Y <= _trackRect.Y + _trackRect.Height)
                {
                    float ratio = (p.Y - _trackRect.Y - _thumbRect.Height / 2f) / Math.Max(1f, _trackRect.Height - _thumbRect.Height);
                    Scroll = Math.Max(0f, Math.Min(1f, ratio)) * MaxScroll;
                    Hover = null;
                    Invalidate();
                    return;
                }
            }
            HotRegion hit = p.Y < HeaderH ? HeaderHit(p) : BodyHit(p);
            if (hit != null)
            {
                PressedRegion = hit;
                Invalidate();
            }
        }

        protected override void OnMouseUp(MouseEventArgs e)
        {
            base.OnMouseUp(e);
            if (e.Button != MouseButtons.Left) return;
            PointF p = new PointF(e.X / Ui.Scale, e.Y / Ui.Scale);
            if (_draggingThumb)
            {
                _draggingThumb = false;
                Capture = false;
                Invalidate();
                return;
            }
            if (PressedRegion != null)
            {
                HotRegion pressed = PressedRegion;
                HotRegion hit = p.Y < HeaderH ? HeaderHit(p) : BodyHit(p);
                PressedRegion = null;
                Invalidate();
                if (hit == pressed && pressed.Click != null)
                {
                    pressed.Click();
                }
            }
        }

        protected override void OnMouseWheel(MouseEventArgs e)
        {
            base.OnMouseWheel(e);
            if (MaxScroll <= 0f) return;
            float step = -(e.Delta / 120f) * 112f;
            Scroll = Math.Max(0f, Math.Min(MaxScroll, Scroll + step));
            Hover = null;
            PressedRegion = null;
            Invalidate();
        }

        protected override void OnKeyDown(KeyEventArgs e)
        {
            base.OnKeyDown(e);
            if (!e.Handled && OnPageKeyDown(e))
            {
                e.Handled = true;
                e.SuppressKeyPress = true;
            }
        }

        protected override void OnKeyPress(KeyPressEventArgs e)
        {
            base.OnKeyPress(e);
            if (OnPageKeyPress(e)) e.Handled = true;
        }

        protected override void OnResize(EventArgs e)
        {
            base.OnResize(e);
            LayoutDirty = true;
            Invalidate();
        }

        protected override void OnVisibleChanged(EventArgs e)
        {
            base.OnVisibleChanged(e);
            if (Visible)
            {
                LayoutDirty = true;
                _enter = 0f;
                AmbientTime = 0f;
                StartAnimation();
                Invalidate();
            }
            else if (_animTimer != null)
            {
                _animTimer.Stop();
            }
        }
    }

    public sealed class SidebarState
    {
        public bool IsAdmin;
        public string OsCaption = "Windows";
        public int SelectedTweaks;
        public int SelectedApps;
        public int PrivacySelected;
        public int PrivacyTotal;
        public int PerformanceSelected;
        public int PerformanceTotal;
        public int GamingSelected;
        public int GamingTotal;
        public bool HasPendingBackup;
    }

    public sealed class SidebarControl : Control
    {
        private sealed class NavItem
        {
            public string Key;
            public string Label;
            public string Icon;
        }

        private static readonly NavItem[] Items = new NavItem[]
        {
            new NavItem { Key = "overview", Label = "Overview", Icon = "overview" },
            new NavItem { Key = "system", Label = "Status", Icon = "activity" },
            new NavItem { Key = "privacy", Label = "Privacy", Icon = "privacy" },
            new NavItem { Key = "performance", Label = "Performance", Icon = "performance" },
            new NavItem { Key = "gaming", Label = "Gaming", Icon = "gamepad" },
            new NavItem { Key = "apps", Label = "Apps", Icon = "apps" },
            new NavItem { Key = "cleanup", Label = "Cleanup", Icon = "cleanup" },
            new NavItem { Key = "tools", Label = "Tools", Icon = "tools" },
            new NavItem { Key = "restore", Label = "Backup & restore", Icon = "restore" }
        };

        private readonly MainForm _host;
        private SidebarState _state = new SidebarState();
        private int _selected;
        private int _hover = -1;
        private float _indicator;
        private float _indicatorTarget;
        private bool _indicatorReady;
        private Timer _animTimer;
        private const float ItemX = 12f;
        private const float ItemW = 208f;
        private const float ItemH = 42f;
        private const float ItemGap = 4f;
        private const float ItemTop = 44f;

        public SidebarControl(MainForm host)
        {
            _host = host;
            Dock = DockStyle.Left;
            BackColor = Ui.SidebarBg;
            DoubleBuffered = true;
            ResizeRedraw = true;
            TabStop = false;
            SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
        }

        public void SetSelected(string key)
        {
            int idx = _selected;
            for (int i = 0; i < Items.Length; i++) if (Items[i].Key == key) idx = i;
            _selected = idx;
            _indicatorTarget = idx;
            if (!_indicatorReady)
            {
                _indicatorReady = true;
                _indicator = idx;
            }
            else if (Math.Abs(_indicator - _indicatorTarget) > 0.001f)
            {
                EnsureAnimTimer();
                if (!_animTimer.Enabled) _animTimer.Start();
            }
            Invalidate();
        }

        private void EnsureAnimTimer()
        {
            if (_animTimer != null) return;
            _animTimer = new Timer();
            _animTimer.Interval = 15;
            _animTimer.Tick += delegate
            {
                if (!Visible)
                {
                    _animTimer.Stop();
                    return;
                }
                float d = _indicatorTarget - _indicator;
                if (Math.Abs(d) < 0.012f)
                {
                    _indicator = _indicatorTarget;
                    _animTimer.Stop();
                }
                else
                {
                    _indicator += d * 0.24f;
                }
                Invalidate();
            };
        }

        public void SetState(SidebarState state)
        {
            _state = state ?? new SidebarState();
            Invalidate();
        }

        private RectangleF ItemRect(int i)
        {
            return new RectangleF(ItemX, ItemTop + i * (ItemH + ItemGap), ItemW, ItemH);
        }

        private int HitIndex(PointF p)
        {
            for (int i = 0; i < Items.Length; i++) if (ItemRect(i).Contains(p)) return i;
            return -1;
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.PixelOffsetMode = PixelOffsetMode.HighQuality;
            g.TextRenderingHint = TextRenderingHint.ClearTypeGridFit;
            g.Clear(Ui.SidebarBg);
            float w = ClientSize.Width / Ui.Scale;
            float h = ClientSize.Height / Ui.Scale;

            g.ScaleTransform(Ui.Scale, Ui.Scale);
            using (Pen divider = new Pen(Color.FromArgb(23, 33, 47), 1f)) g.DrawLine(divider, w - 0.5f, 0f, w - 0.5f, h);

            Ui.Label(g, "WORKSPACE", Ui.F(FontKind.Semi, 9.5f), Ui.TextMuted, 24f, 19f);

            float pillY = ItemTop + _indicator * (ItemH + ItemGap);
            Ui.FillRound(g, ItemX, pillY, ItemW, ItemH, 11f, Ui.A(Ui.Accent, 27));
            Ui.StrokeRound(g, ItemX, pillY, ItemW, ItemH, 11f, Ui.A(Ui.Accent, 38), 1f);
            Ui.FillRound(g, ItemX + 1.5f, pillY + 11f, 3f, ItemH - 22f, 1.5f, Ui.Accent);

            for (int i = 0; i < Items.Length; i++)
            {
                RectangleF r = ItemRect(i);
                bool selected = i == _selected;
                bool hover = i == _hover;
                if (!selected && hover)
                {
                    Ui.FillRound(g, r, 11f, Color.FromArgb(18, 27, 39));
                }
                Color iconColor = selected ? Ui.Accent : (hover ? Ui.Text : Ui.TextMuted);
                Color labelColor = selected ? Ui.Text : (hover ? Ui.Text : Ui.TextSoft);
                Icons.Draw(g, Items[i].Icon, new RectangleF(r.X + 14f, r.Y + 11f, 20f, 20f), iconColor);
                Ui.TextLeftMiddle(g, Items[i].Label, Ui.F(selected ? FontKind.Semi : FontKind.Regular, 12.8f), labelColor, r.X + 46f, r.Y + r.Height / 2f + 0.3f);

                string badge = null;
                Color badgeBg = Color.FromArgb(10, 255, 255, 255);
                Color badgeFg = Ui.TextMuted;
                if (Items[i].Key == "privacy" && _state.PrivacyTotal > 0)
                {
                    badge = _state.PrivacySelected + "/" + _state.PrivacyTotal;
                    if (selected) { badgeBg = Ui.A(Ui.Accent, 38); badgeFg = Ui.Accent; }
                }
                else if (Items[i].Key == "performance" && _state.PerformanceTotal > 0)
                {
                    badge = _state.PerformanceSelected + "/" + _state.PerformanceTotal;
                    if (selected) { badgeBg = Ui.A(Ui.Accent, 38); badgeFg = Ui.Accent; }
                }
                else if (Items[i].Key == "gaming" && _state.GamingTotal > 0)
                {
                    badge = _state.GamingSelected + "/" + _state.GamingTotal;
                    if (selected) { badgeBg = Ui.A(Ui.Accent, 38); badgeFg = Ui.Accent; }
                }
                else if (Items[i].Key == "apps" && _state.SelectedApps > 0)
                {
                    badge = _state.SelectedApps.ToString();
                    badgeBg = Color.FromArgb(44, 184, 158, 255); badgeFg = Ui.Violet;
                }
                if (badge != null)
                {
                    Font bf = Ui.F(FontKind.Semi, 9.5f);
                    float bw = Math.Max(26f, Ui.TW(g, badge, bf) + 14f);
                    Ui.FillRound(g, r.Right - 12f - bw, r.Y + (r.Height - 20f) / 2f, bw, 20f, 10f, badgeBg);
                    Ui.TextCenter(g, badge, bf, badgeFg, r.Right - 12f - bw / 2f, r.Y + r.Height / 2f + 0.2f);
                }
                else if (Items[i].Key == "restore" && _state.HasPendingBackup)
                {
                    Ui.FillCircle(g, r.Right - 20f, r.Y + r.Height / 2f, 3.5f, Ui.Amber);
                }
            }

            float cardX = 12f;
            float cardW = w - 24f;
            float cardH = 104f;
            float cardY = h - 38f - cardH;
            if (cardY > ItemTop + Items.Length * (ItemH + ItemGap) + 8f)
            {
                Ui.FillRound(g, cardX, cardY, cardW, cardH, 13f, Color.FromArgb(15, 23, 34));
                Ui.StrokeRound(g, cardX, cardY, cardW, cardH, 13f, Color.FromArgb(27, 40, 56), 1f);
                Color status = _state.IsAdmin ? Ui.Accent : Ui.Amber;
                Ui.FillCircle(g, cardX + 17f, cardY + 23f, 4f, status);
                Ui.FillCircle(g, cardX + 17f, cardY + 23f, 8f, Ui.A(status, 28));
                Ui.TextLeftMiddle(g, _state.IsAdmin ? "Administrator" : "Standard user", Ui.F(FontKind.Semi, 11.8f), Ui.Text, cardX + 31f, cardY + 23f);
                Ui.TextLeftMiddle(g, _state.IsAdmin ? "Ready to apply changes" : "Restart as admin to apply", Ui.F(FontKind.Regular, 10.2f), _state.IsAdmin ? Ui.TextMuted : Ui.Amber, cardX + 15f, cardY + 46f);
                using (Pen line = new Pen(Color.FromArgb(24, 36, 52), 1f)) g.DrawLine(line, cardX + 15f, cardY + 62f, cardX + cardW - 15f, cardY + 62f);
                string summary = _state.SelectedTweaks + (_state.SelectedTweaks == 1 ? " tweak" : " tweaks") + "  ·  " + _state.SelectedApps + (_state.SelectedApps == 1 ? " app" : " apps");
                Ui.TextLeftMiddle(g, summary, Ui.F(FontKind.Regular, 10.5f), Ui.TextSoft, cardX + 15f, cardY + 79f);
                Icons.Draw(g, "apps", new RectangleF(cardX + cardW - 30f, cardY + 10f, 16f, 16f), Ui.TextMuted);
            }

            Ui.Label(g, "Lumen " + AppPaths.Version + "  ·  Local only", Ui.F(FontKind.Regular, 9.5f), Ui.TextMuted, 24f, h - 24f);
        }

        protected override void OnMouseMove(MouseEventArgs e)
        {
            base.OnMouseMove(e);
            PointF p = new PointF(e.X / Ui.Scale, e.Y / Ui.Scale);
            int idx = HitIndex(p);
            if (idx != _hover)
            {
                _hover = idx;
                Cursor = idx >= 0 ? Cursors.Hand : Cursors.Default;
                Invalidate();
            }
        }

        protected override void OnMouseLeave(EventArgs e)
        {
            base.OnMouseLeave(e);
            if (_hover != -1)
            {
                _hover = -1;
                Invalidate();
            }
        }

        protected override void OnMouseClick(MouseEventArgs e)
        {
            base.OnMouseClick(e);
            if (e.Button != MouseButtons.Left) return;
            PointF p = new PointF(e.X / Ui.Scale, e.Y / Ui.Scale);
            int idx = HitIndex(p);
            if (idx >= 0) _host.Navigate(Items[idx].Key);
        }

        protected override void OnVisibleChanged(EventArgs e)
        {
            base.OnVisibleChanged(e);
            if (!Visible && _animTimer != null) _animTimer.Stop();
        }
    }

    public sealed class TitleBarControl : Control
    {
        private readonly MainForm _form;
        private string _subtitle = "Overview";
        private int _hover = -1;
        private int _press = -1;
        private const float BtnW = 46f;
        private RectangleF _updateRect;
        private bool _updateHover;
        private bool _updatePress;
        private RectangleF _searchRect;
        private bool _searchHover;
        private bool _searchPress;

        [DllImport("user32.dll")]
        private static extern bool ReleaseCapture();

        [DllImport("user32.dll", CharSet = CharSet.Unicode)]
        private static extern IntPtr SendMessage(IntPtr hWnd, int msg, IntPtr wParam, IntPtr lParam);

        public TitleBarControl(MainForm form)
        {
            _form = form;
            Dock = DockStyle.Top;
            BackColor = Ui.TitleBg;
            DoubleBuffered = true;
            ResizeRedraw = true;
            TabStop = false;
            SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
        }

        public void SetSubtitle(string subtitle)
        {
            _subtitle = subtitle ?? "";
            Invalidate();
        }

        private int HitButton(PointF p)
        {
            float w = ClientSize.Width / Ui.Scale;
            if (p.Y < 0f || p.Y > 46f) return -1;
            for (int i = 0; i < 3; i++)
            {
                float x = w - (i + 1) * BtnW;
                if (p.X >= x && p.X < x + BtnW) return i;
            }
            return -1;
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.PixelOffsetMode = PixelOffsetMode.HighQuality;
            g.TextRenderingHint = TextRenderingHint.ClearTypeGridFit;
            g.Clear(Ui.TitleBg);
            float w = ClientSize.Width / Ui.Scale;
            g.ScaleTransform(Ui.Scale, Ui.Scale);
            using (Pen line = new Pen(Color.FromArgb(21, 31, 44), 1f)) g.DrawLine(line, 0f, 45.5f, w, 45.5f);

            Ui.DrawLogo(g, 20f, 11f, 24f);
            float x = 53f;
            Font brand = Ui.F(FontKind.Semi, 13f);
            Ui.TextLeftMiddle(g, "Lumen", brand, Ui.Text, x, 23f);
            x += Ui.TW(g, "Lumen", brand) + 4.5f;
            Font brand2 = Ui.F(FontKind.Regular, 13f);
            Ui.TextLeftMiddle(g, "Debloat", brand2, Ui.TextSoft, x, 23f);
            x += Ui.TW(g, "Debloat", brand2) + 9f;
            Font verFont = Ui.F(FontKind.Semi, 9.5f);
            string verText = "v" + AppPaths.Version;
            float verW = Ui.TW(g, verText, verFont) + 14f;
            Ui.FillRound(g, x, 14f, verW, 18f, 9f, Ui.A(Ui.Accent, 26));
            Ui.TextCenter(g, verText, verFont, Ui.Accent, x + verW / 2f, 22.6f);
            x += verW + 8f;

            Font srFont = Ui.F(FontKind.Semi, 9.6f);
            Font keyFont = Ui.F(FontKind.Semi, 8.6f);
            string srText = "Search";
            string keyText = "Ctrl K";
            float srTextW = Ui.TW(g, srText, srFont);
            float keyW = Ui.TW(g, keyText, keyFont) + 10f;
            float srW = 8f + 11f + 5f + srTextW + 7f + keyW + 7f;
            _searchRect = new RectangleF(x, 12f, srW, 22f);
            Color srBg = _searchPress ? Ui.A(Ui.Accent, 36) : (_searchHover ? Ui.A(Ui.Accent, 24) : Color.FromArgb(18, 26, 38));
            Color srBorder = _searchHover ? Ui.A(Ui.Accent, 130) : Color.FromArgb(32, 45, 62);
            Ui.FillRound(g, _searchRect, 11f, srBg);
            Ui.StrokeRound(g, _searchRect, 11f, srBorder, 1f);
            Icons.Draw(g, "search", new RectangleF(_searchRect.X + 8f, _searchRect.Y + 5.5f, 11f, 11f), Ui.Accent);
            Ui.TextLeftMiddle(g, srText, srFont, _searchHover ? Ui.Text : Ui.TextSoft, _searchRect.X + 8f + 11f + 5f, 23.3f);
            float keyX = _searchRect.X + 8f + 11f + 5f + srTextW + 7f;
            Ui.FillRound(g, keyX, 16f, keyW, 14f, 4.5f, Color.FromArgb(28, 38, 54));
            Ui.TextCenter(g, keyText, keyFont, Ui.TextMuted, keyX + keyW / 2f, 23f);
            x += srW + 6f;

            Font upFont = Ui.F(FontKind.Semi, 9.6f);
            string upText = "Check for updates";
            float upTextW = Ui.TW(g, upText, upFont);
            float upW = 8f + 11f + 5f + upTextW + 10f;
            _updateRect = new RectangleF(x, 12f, upW, 22f);
            Color upBg = _updatePress ? Ui.A(Ui.Accent, 36) : (_updateHover ? Ui.A(Ui.Accent, 24) : Color.FromArgb(18, 26, 38));
            Color upBorder = _updateHover ? Ui.A(Ui.Accent, 130) : Color.FromArgb(32, 45, 62);
            Ui.FillRound(g, _updateRect, 11f, upBg);
            Ui.StrokeRound(g, _updateRect, 11f, upBorder, 1f);
            Icons.Draw(g, "refresh", new RectangleF(_updateRect.X + 8f, _updateRect.Y + 5.5f, 11f, 11f), Ui.Accent);
            Ui.TextLeftMiddle(g, upText, upFont, _updateHover ? Ui.Text : Ui.TextSoft, _updateRect.X + 8f + 11f + 5f, 23.3f);
            x += upW + 10f;

            if (!string.IsNullOrEmpty(_subtitle))
            {
                using (Pen line = new Pen(Color.FromArgb(44, 58, 78), 1f)) g.DrawLine(line, x, 15f, x, 31f);
                x += 14f;
                Ui.TextLeftMiddle(g, Ui.Ellipsize(g, _subtitle, Ui.F(FontKind.Regular, 11.5f), Math.Max(80f, w - x - 160f)), Ui.F(FontKind.Regular, 11.5f), Ui.TextMuted, x, 23f);
            }

            for (int i = 0; i < 3; i++)
            {
                float bx = w - (i + 1) * BtnW;
                bool hover = _hover == i;
                bool press = _press == i;
                Color bg = Color.Transparent;
                Color fg = Ui.TextSoft;
                if (hover)
                {
                    if (i == 0 && !press) { bg = Color.FromArgb(229, 72, 77); fg = Color.White; }
                    else if (i == 0 && press) { bg = Color.FromArgb(193, 56, 62); fg = Color.White; }
                    else bg = press ? Color.FromArgb(16, 24, 35) : Color.FromArgb(24, 34, 48);
                    if (i != 0) fg = Ui.Text;
                }
                if (bg.A > 0) Ui.FillRound(g, bx + 3f, 5f, BtnW - 6f, 36f, 8f, bg);
                float cx = bx + BtnW / 2f;
                float cy = 23f;
                using (Pen p = new Pen(fg, 1.3f))
                {
                    p.StartCap = LineCap.Round; p.EndCap = LineCap.Round; p.LineJoin = LineJoin.Round;
                    if (i == 0)
                    {
                        g.DrawLine(p, cx - 5f, cy - 5f, cx + 5f, cy + 5f);
                        g.DrawLine(p, cx + 5f, cy - 5f, cx - 5f, cy + 5f);
                    }
                    else if (i == 1)
                    {
                        if (_form.WindowState == FormWindowState.Maximized)
                        {
                            g.DrawRectangle(p, cx - 5.5f, cy - 4f, 8.5f, 8.5f);
                            g.DrawLines(p, new PointF[] { new PointF(cx - 2.5f, cy - 6f), new PointF(cx + 5.5f, cy - 6f), new PointF(cx + 5.5f, cy + 2f) });
                        }
                        else
                        {
                            g.DrawRectangle(p, cx - 5f, cy - 5f, 10f, 10f);
                        }
                    }
                    else
                    {
                        g.DrawLine(p, cx - 5.5f, cy, cx + 5.5f, cy);
                    }
                }
            }
        }

        private void ToggleMaximize()
        {
            _form.ToggleMaximize();
            Invalidate();
        }

        protected override void OnMouseMove(MouseEventArgs e)
        {
            base.OnMouseMove(e);
            PointF p = new PointF(e.X / Ui.Scale, e.Y / Ui.Scale);
            int idx = HitButton(p);
            bool up = _updateRect.Contains(p);
            bool sr = _searchRect.Contains(p);
            if (idx != _hover || up != _updateHover || sr != _searchHover)
            {
                _hover = idx;
                _updateHover = up;
                _searchHover = sr;
                Cursor = (idx >= 0 || up || sr) ? Cursors.Hand : Cursors.Default;
                Invalidate();
            }
        }

        protected override void OnMouseLeave(EventArgs e)
        {
            base.OnMouseLeave(e);
            if (_hover != -1 || _updateHover || _updatePress || _searchHover || _searchPress)
            {
                _hover = -1;
                _press = -1;
                _updateHover = false;
                _updatePress = false;
                _searchHover = false;
                _searchPress = false;
                Invalidate();
            }
        }

        protected override void OnMouseDown(MouseEventArgs e)
        {
            base.OnMouseDown(e);
            if (e.Button != MouseButtons.Left) return;
            PointF p = new PointF(e.X / Ui.Scale, e.Y / Ui.Scale);
            if (_searchRect.Contains(p))
            {
                _searchPress = true;
                Invalidate();
                return;
            }
            if (_updateRect.Contains(p))
            {
                _updatePress = true;
                Invalidate();
                return;
            }
            int idx = HitButton(p);
            if (idx >= 0)
            {
                _press = idx;
                Invalidate();
                return;
            }
            ReleaseCapture();
            SendMessage(_form.Handle, 0xA1, new IntPtr(2), IntPtr.Zero);
        }

        protected override void OnMouseUp(MouseEventArgs e)
        {
            base.OnMouseUp(e);
            if (e.Button != MouseButtons.Left) return;
            PointF p = new PointF(e.X / Ui.Scale, e.Y / Ui.Scale);
            bool wasSearchPress = _searchPress;
            _searchPress = false;
            bool wasUpdatePress = _updatePress;
            _updatePress = false;
            int idx = HitButton(p);
            int press = _press;
            _press = -1;
            Invalidate();
            if (wasSearchPress)
            {
                if (_searchRect.Contains(p)) _form.ShowCommandPalette();
                return;
            }
            if (wasUpdatePress)
            {
                if (_updateRect.Contains(p)) _form.RunTool("check-update");
                return;
            }
            if (idx >= 0 && idx == press)
            {
                if (idx == 0) _form.Close();
                else if (idx == 1) ToggleMaximize();
                else _form.WindowState = FormWindowState.Minimized;
            }
        }

        protected override void OnMouseDoubleClick(MouseEventArgs e)
        {
            base.OnMouseDoubleClick(e);
            if (e.Button != MouseButtons.Left) return;
            PointF p = new PointF(e.X / Ui.Scale, e.Y / Ui.Scale);
            if (!_updateRect.Contains(p) && !_searchRect.Contains(p) && HitButton(p) < 0) ToggleMaximize();
        }
    }

    public sealed class ToastControl : Control
    {
        private const float Lifetime = 3.1f;
        private const float InDur = 0.22f;
        private const float OutDur = 0.26f;

        private readonly Timer _timer;
        private string _text = "";
        private string _icon = "check";
        private Color _tone = Ui.Accent;
        private float _time;
        private float _w = 320f;

        public ToastControl()
        {
            SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.SupportsTransparentBackColor, true);
            BackColor = Color.Transparent;
            TabStop = false;
            Visible = false;
            _timer = new Timer();
            _timer.Interval = 15;
            _timer.Tick += delegate
            {
                _time += 0.015f;
                if (_time >= Lifetime)
                {
                    _time = 0f;
                    _timer.Stop();
                    Visible = false;
                    return;
                }
                Invalidate();
            };
        }

        protected override void WndProc(ref Message m)
        {
            if (m.Msg == 0x0084)
            {
                m.Result = new IntPtr(-1);
                return;
            }
            base.WndProc(ref m);
        }

        public void ShowToast(string text, string icon, Color tone)
        {
            if (string.IsNullOrEmpty(text) || _timer == null) return;
            _text = text;
            _icon = string.IsNullOrEmpty(icon) ? "check" : icon;
            _tone = tone;
            _time = 0f;
            float textW;
            using (Graphics g = Graphics.FromHwnd(Handle))
            {
                textW = Ui.TW(g, _text, Ui.F(FontKind.Semi, 12.3f));
            }
            _w = Math.Max(240f, Math.Min(460f, textW + 48f + 18f));
            if (Parent != null) Place(Parent.ClientSize.Width, Parent.ClientSize.Height);
            Visible = true;
            BringToFront();
            if (!_timer.Enabled) _timer.Start();
            Invalidate();
        }

        public void Place(int containerW, int containerH)
        {
            if (containerW <= 0 || containerH <= 0) return;
            int pw = Ui.I(_w + 20f);
            int ph = Ui.I(66f);
            int x = containerW - pw - Ui.I(20);
            int y = containerH - ph - Ui.I(18);
            if (x < 0) x = 0;
            if (y < 0) y = 0;
            Bounds = new Rectangle(x, y, pw, ph);
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.PixelOffsetMode = PixelOffsetMode.HighQuality;
            g.TextRenderingHint = TextRenderingHint.ClearTypeGridFit;
            g.ScaleTransform(Ui.Scale, Ui.Scale);
            float tin = Math.Min(1f, _time / InDur);
            float tout = Math.Min(1f, Math.Max(0f, (Lifetime - _time) / OutDur));
            float a = Math.Min(Ui.EaseOut(tin), Ui.EaseInOut(tout));
            if (a <= 0.01f) return;
            float slide = (1f - Ui.EaseOut(tin)) * 28f - (1f - Ui.EaseInOut(tout)) * 12f;
            float x = 10f;
            float y = 9f + slide;
            float w = _w;
            float h = 46f;
            Ui.FillRound(g, x, y + 4f, w, h, 14f, Ui.A(Color.Black, (int)(64f * a)));
            Ui.FillRound(g, x, y, w, h, 14f, Ui.A(Color.FromArgb(23, 33, 48), (int)(250f * a)));
            Ui.StrokeRound(g, x, y, w, h, 14f, Ui.A(_tone, (int)(96f * a)), 1f);
            float cy = y + h / 2f;
            float cx = x + 25f;
            Ui.FillCircle(g, cx, cy, 13f, Ui.A(_tone, (int)(40f * a)));
            Icons.Draw(g, _icon, new RectangleF(cx - 8.5f, cy - 8.5f, 17f, 17f), Ui.A(_tone, (int)(255f * a)));
            string label = Ui.Ellipsize(g, _text, Ui.F(FontKind.Semi, 12.3f), w - 48f - 16f);
            Ui.TextLeftMiddle(g, label, Ui.F(FontKind.Semi, 12.3f), Ui.A(Ui.Text, (int)(250f * a)), x + 48f, cy);
            float frac = Math.Max(0f, Math.Min(1f, 1f - _time / Lifetime));
            Ui.FillRound(g, x + 14f, y + h - 4f, (w - 28f) * frac, 2f, 1f, Ui.A(_tone, (int)(120f * a)));
        }
    }
}
