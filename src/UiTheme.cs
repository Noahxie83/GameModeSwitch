using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Text;
using System.Windows.Forms;

namespace GameModeSwitchApp
{
    internal enum Tone { Neutral, Accent, Good, Warn, Bad }

    internal enum Glyph { None, Refresh, Plus, Minus, ChevronDown, ChevronUp, Check, Alert, Info, Search, Power }

    // Every colour, font and measurement the interface uses. Controls never carry literals.
    internal static class Theme
    {
        public static readonly Color Canvas = Rgb(0xF5F7FA);
        public static readonly Color Surface = Rgb(0xFFFFFF);
        public static readonly Color Hairline = Rgb(0xE4E8EE);
        public static readonly Color Divider = Rgb(0xEEF1F5);
        public static readonly Color Hover = Rgb(0xF8FAFC);
        public static readonly Color Track = Rgb(0xEDF0F5);

        public static readonly Color Ink = Rgb(0x141923);
        public static readonly Color InkSoft = Rgb(0x5B6576);
        // About 3:1 on white. Use it for glyphs, outlines and dots, never for text people must read.
        public static readonly Color Muted = Rgb(0x8A94A6);
        public static readonly Color Faint = Rgb(0xC9D1DC);

        public static readonly Color Accent = Rgb(0x2563EB);
        public static readonly Color AccentHover = Rgb(0x1D4ED8);
        public static readonly Color AccentPressed = Rgb(0x1E40AF);
        public static readonly Color AccentTint = Rgb(0xEFF6FF);
        public static readonly Color AccentQuiet = Rgb(0xA9BCE6);

        // One step deeper than the #059669 dot, so that text and white labels pass 4.5:1.
        public static readonly Color Emerald = Rgb(0x047857);
        public static readonly Color EmeraldHover = Rgb(0x065F46);
        public static readonly Color EmeraldPressed = Rgb(0x064E3B);

        public static readonly Color DisabledFill = Rgb(0xEEF1F5);
        public static readonly Color DisabledText = Rgb(0x6E788A);

        public static readonly Font Caption;
        public static readonly Font Body;
        public static readonly Font Strong;
        public static readonly Font Heading;
        public static readonly Font Action;
        public static readonly Font Title;

        private static readonly float factor;

        // The explicit constructor delays this until the first form, after Program sets DPI awareness.
        static Theme()
        {
            using (Graphics screen = Graphics.FromHwnd(IntPtr.Zero)) factor = screen.DpiX / 96f;
            string family = PickFamily();
            Caption = new Font(family, 9f);
            Body = new Font(family, 9.75f);
            Strong = new Font(family, 9.75f, FontStyle.Bold);
            Heading = new Font(family, 11.25f, FontStyle.Bold);
            Action = new Font(family, 11.25f, FontStyle.Bold);
            Title = new Font(family, 13.5f, FontStyle.Bold);
        }

        private static Color Rgb(int value)
        {
            return Color.FromArgb(255, (value >> 16) & 255, (value >> 8) & 255, value & 255);
        }

        private static string PickFamily()
        {
            foreach (string name in new string[] { "Microsoft YaHei UI", "Microsoft YaHei", "Segoe UI" })
            {
                try
                {
                    using (FontFamily family = new FontFamily(name)) return family.Name;
                }
                catch (ArgumentException) { }
            }
            using (Font fallback = SystemFonts.MessageBoxFont) return fallback.FontFamily.Name;
        }

        // Called once, after the main window has released its controls.
        public static void DisposeFonts()
        {
            foreach (Font font in new Font[] { Caption, Body, Strong, Heading, Action, Title }) font.Dispose();
        }

        // Converts a 96 DPI measurement to device pixels.
        public static int S(int value)
        {
            return (int)Math.Round(value * factor);
        }

        public static float Stroke(float value)
        {
            return value * factor;
        }

        public static Color ToneText(Tone tone)
        {
            switch (tone)
            {
                case Tone.Accent: return AccentHover;
                case Tone.Good: return Emerald;
                case Tone.Warn: return Rgb(0xB45309);
                case Tone.Bad: return Rgb(0xB91C1C);
                default: return InkSoft;
            }
        }

        public static Color ToneFill(Tone tone)
        {
            switch (tone)
            {
                case Tone.Accent: return AccentTint;
                case Tone.Good: return Rgb(0xECFDF5);
                case Tone.Warn: return Rgb(0xFFFBEB);
                case Tone.Bad: return Rgb(0xFEF2F2);
                default: return Rgb(0xF1F4F8);
            }
        }

        public static Color ToneBorder(Tone tone)
        {
            switch (tone)
            {
                case Tone.Accent: return Rgb(0xBFDBFE);
                case Tone.Good: return Rgb(0xA7F3D0);
                case Tone.Warn: return Rgb(0xFDE68A);
                case Tone.Bad: return Rgb(0xFECACA);
                default: return Hairline;
            }
        }

        public static Color ToneDot(Tone tone)
        {
            switch (tone)
            {
                case Tone.Accent: return Accent;
                case Tone.Good: return Rgb(0x059669);
                case Tone.Neutral: return Muted;
                default: return ToneText(tone);
            }
        }
    }

    internal static class Draw
    {
        private const TextFormatFlags LineFlags = TextFormatFlags.NoPrefix | TextFormatFlags.NoPadding |
            TextFormatFlags.SingleLine | TextFormatFlags.VerticalCenter;
        private const TextFormatFlags WrapFlags = TextFormatFlags.NoPrefix | TextFormatFlags.NoPadding |
            TextFormatFlags.WordBreak | TextFormatFlags.TextBoxControl;

        public static void Prepare(Graphics g)
        {
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.PixelOffsetMode = PixelOffsetMode.HighQuality;
            g.TextRenderingHint = TextRenderingHint.ClearTypeGridFit;
        }

        public static GraphicsPath Rounded(RectangleF bounds, float radius)
        {
            GraphicsPath path = new GraphicsPath();
            float d = Math.Min(radius * 2f, Math.Min(bounds.Width, bounds.Height));
            if (d <= 0f)
            {
                path.AddRectangle(bounds);
                return path;
            }
            path.AddArc(bounds.X, bounds.Y, d, d, 180f, 90f);
            path.AddArc(bounds.Right - d, bounds.Y, d, d, 270f, 90f);
            path.AddArc(bounds.Right - d, bounds.Bottom - d, d, d, 0f, 90f);
            path.AddArc(bounds.X, bounds.Bottom - d, d, d, 90f, 90f);
            path.CloseFigure();
            return path;
        }

        public static void Fill(Graphics g, RectangleF bounds, float radius, Color color)
        {
            if (bounds.Width <= 0f || bounds.Height <= 0f) return;
            using (GraphicsPath path = Rounded(bounds, radius))
            using (SolidBrush brush = new SolidBrush(color))
                g.FillPath(brush, path);
        }

        // Keeps the whole stroke inside the bounds, so one pixel lines stay one pixel wide.
        public static void Outline(Graphics g, RectangleF bounds, float radius, Color color, float width)
        {
            bounds.Inflate(-width / 2f, -width / 2f);
            if (bounds.Width <= 0f || bounds.Height <= 0f) return;
            using (GraphicsPath path = Rounded(bounds, Math.Max(0f, radius - width / 2f)))
            using (Pen pen = new Pen(color, width))
                g.DrawPath(pen, path);
        }

        public static void Box(Graphics g, RectangleF bounds, float radius, Color fill, Color border)
        {
            Fill(g, bounds, radius, fill);
            Outline(g, bounds, radius, border, 1f);
        }

        public static void HorizontalLine(Graphics g, int x, int y, int width, Color color)
        {
            using (SolidBrush brush = new SolidBrush(color)) g.FillRectangle(brush, x, y, width, 1);
        }

        public static void VerticalLine(Graphics g, int x, int y, int height, Color color)
        {
            using (SolidBrush brush = new SolidBrush(color)) g.FillRectangle(brush, x, y, 1, height);
        }

        public static void Dot(Graphics g, float x, float centerY, float size, Color color, bool hollow)
        {
            RectangleF circle = new RectangleF(x, centerY - size / 2f, size, size);
            if (hollow) Outline(g, circle, size / 2f, color, Theme.Stroke(1.25f));
            else Fill(g, circle, size / 2f, color);
        }

        public static int LineWidth(string text, Font font)
        {
            return TextRenderer.MeasureText(text, font, new Size(int.MaxValue, int.MaxValue), LineFlags).Width;
        }

        public static int WrapHeight(string text, Font font, int width)
        {
            if (string.IsNullOrEmpty(text)) return 0;
            return TextRenderer.MeasureText(text, font, new Size(Math.Max(1, width), int.MaxValue), WrapFlags).Height;
        }

        public static void Line(Graphics g, string text, Font font, Rectangle bounds, Color color)
        {
            Line(g, text, font, bounds, color, TextFormatFlags.EndEllipsis);
        }

        public static void Line(Graphics g, string text, Font font, Rectangle bounds, Color color, TextFormatFlags extra)
        {
            if (bounds.Width > 0 && bounds.Height > 0)
                TextRenderer.DrawText(g, text, font, bounds, color, LineFlags | extra);
        }

        public static void Wrap(Graphics g, string text, Font font, Rectangle bounds, Color color)
        {
            if (bounds.Width > 0 && bounds.Height > 0)
                TextRenderer.DrawText(g, text, font, bounds, color, WrapFlags | TextFormatFlags.EndEllipsis);
        }

        // Glyphs share one 16 unit grid and one stroke weight.
        public static void Icon(Graphics g, Glyph glyph, RectangleF box, Color color)
        {
            Icon(g, glyph, box, color, 1.5f);
        }

        public static void Icon(Graphics g, Glyph glyph, RectangleF box, Color color, float weight)
        {
            if (glyph == Glyph.None) return;
            float u = box.Width / 16f;
            using (Pen pen = new Pen(color, weight * u))
            {
                pen.StartCap = LineCap.Round;
                pen.EndCap = LineCap.Round;
                pen.LineJoin = LineJoin.Round;
                switch (glyph)
                {
                    case Glyph.Plus:
                        Stroke(g, pen, box, 8f, 3.5f, 8f, 12.5f);
                        Stroke(g, pen, box, 3.5f, 8f, 12.5f, 8f);
                        break;
                    case Glyph.Minus:
                        Stroke(g, pen, box, 3.5f, 8f, 12.5f, 8f);
                        break;
                    case Glyph.ChevronDown:
                        Stroke(g, pen, box, 4.5f, 6.5f, 8f, 10f, 11.5f, 6.5f);
                        break;
                    case Glyph.ChevronUp:
                        Stroke(g, pen, box, 4.5f, 9.5f, 8f, 6f, 11.5f, 9.5f);
                        break;
                    case Glyph.Check:
                        Stroke(g, pen, box, 3.6f, 8.4f, 6.7f, 11.4f, 12.4f, 5f);
                        break;
                    case Glyph.Refresh:
                        Arc(g, pen, box, 8f, 8.3f, 4.9f, 30f, 290f);
                        Stroke(g, pen, box, 11.75f, 1.9f, 11.75f, 5.15f, 8.5f, 5.15f);
                        break;
                    case Glyph.Search:
                        Arc(g, pen, box, 7f, 7f, 4.2f, 0f, 360f);
                        Stroke(g, pen, box, 10.1f, 10.1f, 13f, 13f);
                        break;
                    case Glyph.Power:
                        Arc(g, pen, box, 8f, 8.4f, 4.2f, -52f, 284f);
                        Stroke(g, pen, box, 8f, 3.4f, 8f, 8f);
                        break;
                    case Glyph.Alert:
                        Stroke(g, pen, box, 8f, 3.4f, 8f, 8.8f);
                        Stroke(g, pen, box, 8f, 12.1f, 8f, 12.2f);
                        break;
                    case Glyph.Info:
                        Stroke(g, pen, box, 8f, 3.8f, 8f, 3.9f);
                        Stroke(g, pen, box, 8f, 7.2f, 8f, 12.4f);
                        break;
                }
            }
        }

        private static void Stroke(Graphics g, Pen pen, RectangleF box, params float[] xy)
        {
            float u = box.Width / 16f;
            PointF[] points = new PointF[xy.Length / 2];
            for (int i = 0; i < points.Length; i++)
                points[i] = new PointF(box.X + xy[i * 2] * u, box.Y + xy[i * 2 + 1] * u);
            g.DrawLines(pen, points);
        }

        private static void Arc(Graphics g, Pen pen, RectangleF box, float cx, float cy, float r, float start, float sweep)
        {
            float u = box.Width / 16f;
            g.DrawArc(pen, box.X + (cx - r) * u, box.Y + (cy - r) * u, r * 2f * u, r * 2f * u, start, sweep);
        }

        public static void Badge(Graphics g, Glyph glyph, RectangleF circle, Tone tone)
        {
            Box(g, circle, circle.Width / 2f, Theme.ToneFill(tone), Theme.ToneBorder(tone));
            float inset = circle.Width * 0.24f;
            circle.Inflate(-inset, -inset);
            Icon(g, glyph, circle, Theme.ToneText(tone), 1.7f);
        }

        // The app mark: a cobalt tile with a white power switch, as in the executable icon.
        public static void Emblem(Graphics g, RectangleF tile)
        {
            Fill(g, tile, tile.Width * 0.24f, Theme.Accent);
            Icon(g, Glyph.Power, tile, Color.White, 1.2f);
        }

        public static void Toggle(Graphics g, RectangleF bounds, bool on, bool enabled, bool hot)
        {
            float inset = bounds.Height * 0.2f;
            float knob = bounds.Height - inset * 2f;
            if (on)
            {
                Fill(g, bounds, bounds.Height / 2f,
                    !enabled ? Theme.AccentQuiet : hot ? Theme.AccentHover : Theme.Accent);
                Fill(g, new RectangleF(bounds.Right - inset - knob, bounds.Y + inset, knob, knob), knob / 2f, Color.White);
                return;
            }
            Color line = !enabled ? Theme.Faint : hot ? Theme.InkSoft : Theme.Muted;
            Fill(g, bounds, bounds.Height / 2f, enabled ? Theme.Surface : Theme.DisabledFill);
            Outline(g, bounds, bounds.Height / 2f, line, Theme.Stroke(1.25f));
            Fill(g, new RectangleF(bounds.X + inset, bounds.Y + inset, knob, knob), knob / 2f, line);
        }
    }
}
