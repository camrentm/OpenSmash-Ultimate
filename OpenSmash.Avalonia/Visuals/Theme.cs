// Original Windows launcher definitions, now maintained in the shared implementation.
using System;
using System.Collections.Generic;
using System.Drawing;
using SkiaSharp;
using OpenSmash.Launcher;


using System.Linq;
using System.Runtime.InteropServices;


namespace OpenSmash.Visuals
{
    // ============================================================================
    // ArtworkTheme: the palette, fonts, background and drawing primitives shared by the
    // launcher and the installer so both windows look like one app. The design is
    // the OpenSmash site's (denkishi.github.io/opensmash-site): black, white
    // diagonal cuts, one red accent, Anton for display type.
    // ============================================================================
    sealed class ArtworkTheme
    {
        public Color Bg      = Color.FromArgb(255, 240, 241, 244);
        public Color Bg2     = Color.FromArgb(255, 252, 252, 253);
        public Color Bg3     = Color.FromArgb(255, 220, 227, 234);
        public Color Text    = Color.FromArgb(255, 22, 27, 32);
        public Color Muted   = Color.FromArgb(255, 70, 80, 88);
        public Color Dim     = Color.FromArgb(255, 110, 120, 128);
        public Color Accent  = Color.FromArgb(255, 36, 106, 212);
        public Color Accent2 = Color.FromArgb(255, 24, 78, 160);
        public Color Ready   = Color.FromArgb(255, 14, 122, 62);
        public Color Bad     = Color.FromArgb(255, 196, 36, 28);
        public Color Warn    = Color.FromArgb(255, 148, 92, 0);
        public Color Info    = Color.FromArgb(255, 59, 224, 255);    // --cyan
        static readonly Color SlateLine = Color.FromArgb(255, 24, 31, 36);
        public Color Second  = Color.FromArgb(255, 46, 58, 66);      // the other buttons
        public Color Line    = Color.FromArgb(36, 255, 255, 255);    // --line

        // ---------------------------------------------------------------------------
        // Fonts. Anton ships inside the exe (SIL OFL, Assets\Anton-OFL.txt); body and
        // mono fall back the way the site's CSS does.
        readonly FontFamily Anton = LoadAnton();
        static FontFamily LoadAnton()
        {
            using var stream = Avalonia.Platform.AssetLoader.Open(new Uri("avares://OpenSmash.Avalonia/Assets/Anton-Regular.ttf"));
            return new FontFamily(SKTypeface.FromStream(stream));
        }
        static FontFamily LoadFont(string file)
        {
            using var stream = Avalonia.Platform.AssetLoader.Open(new Uri("avares://OpenSmash.Avalonia/Assets/" + file));
            return new FontFamily(SKTypeface.FromStream(stream));
        }
        readonly FontFamily InterRegular = LoadFont("Inter-Regular.ttf"), InterBold = LoadFont("Inter-Bold.ttf"), CascadiaMono = LoadFont("CascadiaMono.ttf"), MPlusBlack = LoadFont("MPLUS1p-Black.ttf");
        // Anton, Inter and Cascadia have no CJK glyphs: those languages draw with a system face that has them.
        static readonly Dictionary<(string, bool), FontFamily?> LocalFaces = new();
        static FontFamily? UiFontFamily(bool bold)
        {
            string sample = UiLocale.Language switch { "zh-CN" => "中", "ja" => "あ", "ko" => "한", _ => "" };
            if (sample == "") return null;
            lock (LocalFaces)
            {
                if (!LocalFaces.TryGetValue((UiLocale.Language, bold), out var family))
                {
                    var face = SKFontManager.Default.MatchCharacter(null, bold ? SKFontStyle.Bold : SKFontStyle.Normal, [UiLocale.Language], char.ConvertToUtf32(sample, 0));
                    LocalFaces[(UiLocale.Language, bold)] = family = face == null ? null : new FontFamily(face);
                }
                return family;
            }
        }
        // Anton and Inter have the language's letters
        public bool OwnFaces => UiFontFamily(true) == null;
        // (a system face stands in for Anton in its bold: the regular one is far lighter than Anton)
        public Font Display(float px, bool localize = true) => localize && UiFontFamily(true) is { } family ? new Font(family, px, FontStyle.Bold) : new Font(Anton, px);
        // (the large names on Play)
        public Font Heavy(float px) => UiFontFamily(true) is { } family ? new Font(family, px, FontStyle.Bold) : new Font(MPlusBlack, px);
        public Font Body(float px, bool bold = false) => new Font(UiFontFamily(bold) ?? (bold ? InterBold : InterRegular), px, bold ? FontStyle.Bold : FontStyle.Regular);
        public Font Mono(float px, bool bold = false) => new Font(UiFontFamily(bold) ?? CascadiaMono, px, bold ? FontStyle.Bold : FontStyle.Regular);

        // cubic-bezier(.2, .8, .2, 1): the site's --ease
        public float Ease(float t)
        {
            if (t <= 0) return 0;
            if (t >= 1) return 1;
            float u = t;
            for (int i = 0; i < 6; i++)
            {
                float x = Bez(u, 0.2f, 0.2f) - t;
                float d = BezD(u, 0.2f, 0.2f);
                if (MathF.Abs(d) < 1e-5f) break;
                u = Math.Clamp(u - x / d, 0f, 1f);
            }
            return Bez(u, 0.8f, 1f);
        }
        float Bez(float u, float p1, float p2) { float v = 1 - u; return 3 * v * v * u * p1 + 3 * v * u * u * p2 + u * u * u; }
        float BezD(float u, float p1, float p2) { float v = 1 - u; return 3 * v * v * p1 + 6 * v * u * (p2 - p1) + 3 * u * u * (1 - p2); }

        public Color Fade(Color c, float alpha) =>
            Color.FromArgb(Math.Clamp((int)(c.A * alpha), 0, 255), c.R, c.G, c.B);

        public Color Mix(Color a, Color b, float t) => Color.FromArgb(
            (int)(a.A + (b.A - a.A) * t), (int)(a.R + (b.R - a.R) * t), (int)(a.G + (b.G - a.G) * t), (int)(a.B + (b.B - a.B) * t));

        // ---------------------------------------------------------------------------
        // Text
        public void DrawText(Graphics g, string text, Font font, Color color, float x, float y, float w, float h,
            StringAlignment align = StringAlignment.Near, StringAlignment valign = StringAlignment.Center, bool localize = true)
        {
            if (localize) text = UiLocale.Text(text);
            if (string.IsNullOrEmpty(text)) return;
            using var sf = new StringFormat { Alignment = align, LineAlignment = valign, Trimming = StringTrimming.EllipsisCharacter, FormatFlags = StringFormatFlags.NoWrap };
            using var b = new SolidBrush(color);
            g.DrawString(text, font, b, new RectangleF(x, y, Math.Max(1, w), Math.Max(1, h)), sf);
        }

        // Wrapped paragraph, clipped to the box (last visible line gets an ellipsis).
        public void DrawWrapped(Graphics g, string text, Font font, Color color, float x, float y, float w, float h)
        {
            text = UiLocale.Text(text);
            if (string.IsNullOrEmpty(text)) return;
            using var sf = new StringFormat { Alignment = StringAlignment.Near, LineAlignment = StringAlignment.Near, Trimming = StringTrimming.EllipsisWord, FormatFlags = StringFormatFlags.LineLimit };
            using var b = new SolidBrush(color);
            g.DrawString(text, font, b, new RectangleF(x, y, Math.Max(1, w), Math.Max(1, h)), sf);
        }

        // Paths are long; trim the middle so the drive and the file name both stay visible.
        public void DrawPath(Graphics g, string text, Font font, Color color, float x, float y, float w, float h)
        {
            if (string.IsNullOrEmpty(text)) return;
            using var sf = new StringFormat { Alignment = StringAlignment.Near, LineAlignment = StringAlignment.Center, Trimming = StringTrimming.EllipsisPath, FormatFlags = StringFormatFlags.NoWrap };
            using var b = new SolidBrush(color);
            g.DrawString(text, font, b, new RectangleF(x, y, Math.Max(1, w), Math.Max(1, h)), sf);
        }

        public void DrawTextSpaced(Graphics g, string text, Font font, Color color, float x, float y, float extra)
        {
            using var b = new SolidBrush(color);
            DrawSpaced(g, text, font, b, x, y, extra);
        }

        // Typographic layout (no GDI+ padding) that still measures spaces.
        public readonly StringFormat Typo = MakeTypo();
        static StringFormat MakeTypo()
        {
            var f = (StringFormat)StringFormat.GenericTypographic.Clone();
            f.FormatFlags |= StringFormatFlags.MeasureTrailingSpaces | StringFormatFlags.NoWrap;
            return f;
        }

        readonly Dictionary<(string, float, FontStyle, char), float> CharWidths = new();
        float CharWidth(Graphics g, Font f, char c)
        {
            var key = (f.Name, f.Size, f.Style, c);
            if (!CharWidths.TryGetValue(key, out float w))
            {
                w = g.MeasureString(c.ToString(), f, 10000, Typo).Width;
                CharWidths[key] = w;
            }
            return w;
        }

        public float TextWidth(Graphics g, string text, Font f, float spacing = 0, bool localize = true)
        {
            if (localize) text = UiLocale.Text(text);
            if (string.IsNullOrEmpty(text)) return 0;
            if (spacing == 0) return g.MeasureString(text, f, 100000, Typo).Width;
            float w = 0;
            foreach (char c in text) w += CharWidth(g, f, c);
            return w + spacing * (text.Length - 1);
        }

        // One line cut with "…" to fit maxW (translated first; draw the result as it is).
        public string FitText(Graphics g, string text, Font f, float spacing, float maxW)
        {
            text = UiLocale.Text(text);
            if (TextWidth(g, text, f, spacing, false) <= maxW) return text;
            for (int n = text.Length - 1; n > 0; n--)
            {
                string cut = text[..n].TrimEnd() + "\u2026";
                if (TextWidth(g, cut, f, spacing, false) <= maxW) return cut;
            }
            return "\u2026";
        }

        public void DrawSpaced(Graphics g, string text, Font f, Brush b, float x, float y, float spacing)
        {
            text = UiLocale.Text(text);
            if (string.IsNullOrEmpty(text)) return;
            if (spacing == 0) { g.DrawString(text, f, b, x, y, Typo); return; }
            float cx = x;
            foreach (char c in text)
            {
                if (c != ' ') g.DrawString(c.ToString(), f, b, cx, y, Typo);
                cx += CharWidth(g, f, c) + spacing;
            }
        }

        // Cap height and the em-box top of a font family, measured once from an "H".
        readonly Dictionary<(string, FontStyle), (float Cap, float Top)> CapMetrics = new();
        public (float Cap, float Top) Caps(Font f)
        {
            var key = (f.Name, f.Style);
            if (!CapMetrics.TryGetValue(key, out var m))
            {
                using var p = new GraphicsPath();
                p.AddString("H", f.FontFamily, (int)f.Style, 100, PointF.Empty, Typo);
                var b = p.GetBounds();
                m = (b.Height / 100f, b.Top / 100f);
                CapMetrics[key] = m;
            }
            return (m.Cap * f.Size, m.Top * f.Size);
        }

        // One line of uppercase-style text whose capitals are centred in (y, h).
        public float Label(Graphics g, string text, Font f, Color color, float x, float y, float h,
            float spacing = 0, StringAlignment align = StringAlignment.Near, float w = 0)
        {
            if (string.IsNullOrEmpty(text) || color.A == 0) return 0;
            var (cap, top) = Caps(f);
            float ty = y + (h - cap) / 2 - top;
            float tw = TextWidth(g, text, f, spacing);
            float tx = align == StringAlignment.Center ? x + (w - tw) / 2 : align == StringAlignment.Far ? x + w - tw : x;
            using var b = new SolidBrush(color);
            DrawSpaced(g, text, f, b, tx, ty, spacing);
            return tw;
        }

        // ---------------------------------------------------------------------------
        // Shapes
        public GraphicsPath RoundRect(float x, float y, float w, float h, float r)
        {
            var p = new GraphicsPath();
            float d = r * 2;
            if (d > w) d = w;
            if (d > h) d = h;
            if (d <= 0) { p.AddRectangle(new RectangleF(x, y, Math.Max(0.1f, w), Math.Max(0.1f, h))); return p; }
            p.AddArc(x, y, d, d, 180, 90);
            p.AddArc(x + w - d, y, d, d, 270, 90);
            p.AddArc(x + w - d, y + h - d, d, d, 0, 90);
            p.AddArc(x, y + h - d, d, d, 90, 90);
            p.CloseFigure();
            return p;
        }

        /// <summary>corner radii at 720 lines: controls (as Settings' lists and buttons) and panels</summary>
        public const float ControlRadius = 5, PanelRadius = 8;

        // A panel: a slightly lighter surface with a thin outline and round corners.
        public void Card(Graphics g, float x, float y, float w, float h, float s, float alpha = 1, float hover = 0, Color? edge = null)
        {
            using (var b = new SolidBrush(Fade(edge ?? SlateLine, alpha))) g.FillRectangle(b, x - 2 * s, y - 2 * s, w + 4 * s, h + 4 * s);
            using (var b = new SolidBrush(Fade(Mix(Bg2, Bg3, hover), alpha))) g.FillRectangle(b, x, y, w, h);
        }

        /// <summary>text and marks on the accent: white, or near-black where the theme's accent is a light one</summary>
        public Color OnAccent => Luminance(Accent) > 0.3f ? Color.FromArgb(255, 16, 16, 18) : Color.White;

        public static float Luminance(Color c)
        {
            static float L(byte v) { float f = v / 255f; return f <= 0.04045f ? f / 12.92f : MathF.Pow((f + 0.055f) / 1.055f, 2.4f); }
            return 0.2126f * L(c.R) + 0.7152f * L(c.G) + 0.0722f * L(c.B);
        }

        // Primary: filled with the accent, for a page's main action. Otherwise outlined.
        public void Button(Graphics g, string label, float x, float y, float w, float h, float s, bool primary, bool hot, bool enabled = true, float textPx = 0)
            => ButtonAnimated(g, label, x, y, w, h, s, primary, hot ? 1 : 0, enabled, textPx);

        public void ButtonAnimated(Graphics g, string label, float x, float y, float w, float h, float s, bool primary, float hover,
            bool enabled = true, float textPx = 0, float alpha = 1, float press = 0)
        {
            float e = enabled ? Ease(hover) : 0, d = enabled ? press : 0;
            // (slanted ends and a black edge, as the game's OK: yellow for the main button, dark for the others)
            float k = Math.Min(h * 0.24f, 12 * s), o = 2.5f * s;
            GraphicsPath Slant(float by)
            {
                var p = new GraphicsPath();
                p.AddPolygon(new[] { new PointF(x + k - by, y - by), new PointF(x + w + by * 1.2f, y - by), new PointF(x + w - k + by, y + h + by), new PointF(x - by * 1.2f, y + h + by) });
                return p;
            }
            if (e > 0) using (var p = Slant(o + 3.5f * s * e)) using (var b = new SolidBrush(Fade(primary ? Color.White : Color.FromArgb(255, 255, 204, 40), alpha * e))) g.FillPath(b, p);
            using (var p = Slant(o)) using (var b = new SolidBrush(Fade(Color.Black, alpha * (enabled ? 1 : 0.35f)))) g.FillPath(b, p);
            using (var p = Slant(0))
            {
                Color fill = primary ? Color.FromArgb(255, 253, 228, 62) : Second;
                fill = Mix(fill, primary ? Color.White : Color.Black, primary ? 0.25f * e - 0f : 0.25f * e);
                if (d > 0) fill = Mix(fill, Color.Black, 0.18f * d);
                using (var b = new SolidBrush(Fade(enabled ? fill : Mix(fill, Color.Gray, 0.6f), alpha))) g.FillPath(b, p);
            }
            // (a label too long for its button: smaller, down to three quarters, then cut)
            float px = textPx > 0 ? textPx : 14 * s, room = w - 24 * s;
            Font f = Body(px, true);
            float tw = TextWidth(g, label, f);
            if (tw > room) { f.Dispose(); f = Body(px * Math.Max(0.75f, MathF.Floor(room / tw * 20) / 20), true); }
            Color ink = Fade(primary ? Color.FromArgb(255, 60, 40, 8) : Color.White, enabled ? 1 : 0.6f);
            DrawFitted(g, label, f, Fade(ink, alpha), x, y, w, h, room);
            f.Dispose();
        }

        void DrawFitted(Graphics g, string label, Font f, Color ink, float x, float y, float w, float h, float room)
        {
            string text = FitText(g, label, f, 0, room);
            var (cap, top) = Caps(f);
            using var b = new SolidBrush(ink);
            g.DrawString(text, f, b, x + (w - TextWidth(g, text, f, 0, false)) / 2, y + (h - cap) / 2 - top, Typo);
        }

    }
}
