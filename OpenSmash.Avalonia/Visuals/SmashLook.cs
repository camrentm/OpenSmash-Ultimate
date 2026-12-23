// The look taken from the game's menus: slanted colour panels, a black help bar along the bottom, a colour band with the
// page's name at the top, slate rows, and a yellow and orange frame round what is selected. All of it is drawn here; none of
// the game's own pictures are used.
using System.Drawing;
namespace OpenSmash.Visuals;
public sealed partial class ClassicSurface
{
    static readonly Color Slate = Color.FromArgb(255, 46, 58, 66), SlateEdge = Color.FromArgb(255, 24, 31, 36), Pale = Color.FromArgb(255, 220, 227, 234);
    static readonly Color FrameYellow = Color.FromArgb(255, 255, 226, 60), FrameOrange = Color.FromArgb(255, 240, 128, 34);
    static readonly Color VanillaRed = Color.FromArgb(255, 205, 44, 32), ModdedBlue = Color.FromArgb(255, 40, 112, 216), HdrGreen = Color.FromArgb(255, 48, 150, 62), RankedOrange = Color.FromArgb(255, 226, 142, 32);

    /// <summary>each page's own colour, as the game's menus have</summary>
    Color PageColor() => _view switch
    {
        "mods" or "mods_browser" or "setup_modding" or "presets" => Color.FromArgb(255, 38, 138, 52),
        "news" => Color.FromArgb(255, 36, 106, 212),
        "profile" => Color.FromArgb(255, 214, 52, 110),
        "settings" or "remap" or "sticks" or "rooms" => Color.FromArgb(255, 124, 36, 226),
        "play" => Color.FromArgb(255, 226, 142, 32),
        _ => Color.FromArgb(255, 36, 106, 212),
    };

    // Colours for one part of a page (white on a panel's colour, white on the black bars), and the page's again after it.
    readonly struct Scheme : IDisposable
    {
        readonly ArtworkTheme _t; readonly Color _bg, _bg2, _bg3, _text, _muted, _dim, _button, _ready, _bad, _warn;
        public Scheme(ArtworkTheme t, Color bg, Color text, Color button)
        {
            _t = t; (_bg, _bg2, _bg3, _text, _muted, _dim, _button) = (t.Bg, t.Bg2, t.Bg3, t.Text, t.Muted, t.Dim, t.Second);
            t.Bg = bg; t.Bg2 = t.Mix(bg, text, .06f); t.Bg3 = t.Mix(bg, text, .12f); t.Text = text; t.Muted = t.Mix(bg, text, .86f); t.Dim = t.Mix(bg, text, .6f); t.Second = button;
            (_ready, _bad, _warn) = (t.Ready, t.Bad, t.Warn);
            if (ArtworkTheme.Luminance(text) > .5f) (t.Ready, t.Bad, t.Warn) = (Color.FromArgb(255, 70, 236, 130), Color.FromArgb(255, 255, 138, 128), Color.FromArgb(255, 255, 204, 64));
        }
        public void Dispose() { (_t.Bg, _t.Bg2, _t.Bg3, _t.Text, _t.Muted, _t.Dim, _t.Second) = (_bg, _bg2, _bg3, _text, _muted, _dim, _button); (_t.Ready, _t.Bad, _t.Warn) = (_ready, _bad, _warn); }
    }
    Scheme OnBlack() => new(ArtworkTheme, Color.Black, Color.White, Slate);

    void Poly(Graphics g, Color c, params (float X, float Y)[] at)
    {
        using var b = new SolidBrush(A(c));
        g.FillPolygon(b, at.Select(p => new PointF(p.X, p.Y)).ToArray());
    }
    static GraphicsPath PolyPath(params (float X, float Y)[] at)
    {
        var p = new GraphicsPath(); p.AddPolygon(at.Select(q => new PointF(q.X, q.Y)).ToArray()); return p;
    }

    // Thin slanted lines over a dark surface, as on the game's rows and bars.
    void Hatch(Graphics g, float x, float y, float w, float h, float alpha)
    {
        float s = _s, step = 6 * s;
        using var pen = new Pen(A(ArtworkTheme.Fade(Color.White, alpha)), Math.Max(1, 1.5f * s));
        for (float at = x - h; at < x + w; at += step) g.DrawLine(pen, at, y + h, at + h, y);
    }

    // The light page behind everything but Play: two wide soft curves at the sides.
    void PaintBackdrop(Graphics g, int W, int H)
    {
        float s = _s, r = H * 1.5f;
        using (var b = new SolidBrush(ArtworkTheme.Bg)) g.FillRectangle(b, 0, 0, W, H);
        if (ArtworkTheme.Luminance(ArtworkTheme.Bg) < .5f) return;
        using var side = new SolidBrush(Color.FromArgb(255, 226, 228, 232));
        g.FillRectangle(side, 0, 0, W, H);
        using var mid = new SolidBrush(ArtworkTheme.Bg);
        float inset = 34 * s;
        var st = g.Save();
        g.SetClip(new RectangleF(0, 0, W / 2f + 1, H)); g.FillEllipse(mid, inset, H * .55f - r, 2 * r, 2 * r); g.Restore(st);
        st = g.Save();
        g.SetClip(new RectangleF(W / 2f, 0, W / 2f + 1, H)); g.FillEllipse(mid, W - inset - 2 * r, H * .55f - r, 2 * r, 2 * r); g.Restore(st);
    }

    // Heavy white words with a black outline, as the game's menu names.
    float BigName(Graphics g, string text, float x, float y, float px, float maxW = 0, bool shade = true)
    {
        float s = _s;
        text = OpenSmash.Launcher.UiLocale.Text(text);
        var f = FB(px, true);
        float w = ArtworkTheme.TextWidth(g, text, f, 0, false);
        if (maxW > 0 && w > maxW) { px *= maxW / w; f = FB(px, true); w = maxW; }
        var (cap, top) = ArtworkTheme.Caps(f);
        using var path = new GraphicsPath();
        path.AddString(text, f.FontFamily, (int)f.Style, px, PointF.Empty, ArtworkTheme.Typo);
        var st = g.Save();
        g.TranslateTransform(x, y - top);
        if (shade)
        {
            var sh = g.Save(); g.TranslateTransform(px * .05f, px * .07f);
            using (var pen = new Pen(A(ArtworkTheme.Fade(Color.Black, .45f)), px * .17f) { LineJoin = LineJoin.Round }) g.DrawPath(pen, path);
            g.Restore(sh);
        }
        using (var pen = new Pen(A(Color.Black), px * .17f) { LineJoin = LineJoin.Round }) g.DrawPath(pen, path);
        using (var pen = new Pen(A(Color.White), px * .035f) { LineJoin = LineJoin.Round }) g.DrawPath(pen, path);
        using (var b = new SolidBrush(A(Color.White))) g.FillPath(b, path);
        g.Restore(st);
        return w;
    }

    // The yellow and orange frame of the selected row or button, round (x, y, w, h).
    void SelectFrame(Graphics g, float x, float y, float w, float h, float e = 1)
    {
        if (e <= 0) return;
        float s = _s, o = 7 * s, k = 3 * s;
        using (var b = new LinearGradientBrush(new RectangleF(x - o, y - o, w + 2 * o, h + 2 * o), A(ArtworkTheme.Fade(FrameYellow, e)), A(ArtworkTheme.Fade(FrameOrange, e)), LinearGradientMode.Horizontal))
            g.FillRectangle(b, x - o, y - o, w + 2 * o, h + 2 * o);
        using (var b = new SolidBrush(A(ArtworkTheme.Fade(Color.Black, e)))) g.FillRectangle(b, x - k, y - k, w + 2 * k, h + 2 * k);
    }

    // The way back, in the page's corner.
    float BackWidth => Math.Max(Gutter - 18, 46) * _s;
    void PaintBack(Graphics g)
    {
        float s = _s, y = HeaderH * s + 1, w = BackWidth, h = 46 * s, hv = ArtworkTheme.Ease(Hov("nav:back", _hover == "nav:back"));
        Poly(g, ArtworkTheme.Mix(PageColor(), Color.White, .1f + .25f * hv), (0, y), (w, y), (w - 14 * s, y + h), (0, y + h - 8 * s));
        PaintBackArrow(g, (w - 14 * s) / 2, y + h / 2 - 1 * s);
        AddHit("nav:back", 0, y, w, h);
    }

    void PaintBackArrow(Graphics g, float cx, float cy)
    {
        float s = _s;
        using (var pen = new Pen(Color.White, 4 * s))
        using (var p = new GraphicsPath()) { p.AddArc(cx - 4 * s, cy - 6 * s, 14 * s, 14 * s, -90, 180); g.DrawPath(pen, p); g.DrawLine(pen, cx - 5 * s, cy - 6 * s, cx + 3 * s, cy - 6 * s); }
        Poly(g, Color.White, (cx - 14 * s, cy - 6 * s), (cx - 4 * s, cy - 14 * s), (cx - 4 * s, cy + 2 * s));
    }

    // The black corner with the page's name and the page's colour running out to the right.
    void PaintBand(Graphics g, int W, string title, string? parent, float t)
    {
        float s = _s, y = HeaderH * s - 1, x = _view is "play" or "mods" or "news" or "profile" or "settings" ? Gutter * s : Math.Max(Gutter * s, BackWidth + 12 * s), px = 26 * s;
        Color c = PageColor(), light = ArtworkTheme.Mix(c, Color.White, .45f);
        var f = FB(px, true);
        float pw = parent == null ? 0 : ArtworkTheme.TextWidth(g, parent, f) + 34 * s, w = pw + ArtworkTheme.TextWidth(g, title, f);
        float end = Math.Max(x + w + 40 * s, 300 * s), grow = ArtworkTheme.Ease(Clamp01(t / .35f));
        Poly(g, c, (0, y), (W, y), (W, y + 12 * s), (0, y + 60 * s));
        Poly(g, ArtworkTheme.Mix(c, Color.White, .16f), (end + 60 * s, y), (W * grow, y), (W * grow, y + 5 * s), (end + 20 * s, y + 24 * s));
        Poly(g, Color.Black, (0, y), (end + 74 * s, y), (end, y + 52 * s), (0, y + 82 * s));
        float ty = y + 8 * s, th = 38 * s;
        if (parent != null)
        {
            ArtworkTheme.Label(g, parent, f, A(light), x, ty, th);
            Poly(g, ArtworkTheme.Fade(Color.White, .7f), (x + pw - 23 * s, ty + th / 2 - 6 * s), (x + pw - 13 * s, ty + th / 2), (x + pw - 23 * s, ty + th / 2 + 6 * s));
        }
        ArtworkTheme.Label(g, title, f, A(Color.White), x + pw, ty, th);
    }

    // The black top of a question's box, with the page's colour cut in at its right.
    void PromptHead(Graphics g, string title, float x, float y, float w)
    {
        float s = _s, h = 60 * s;
        using (var b = new SolidBrush(A(Color.Black))) g.FillRectangle(b, x, y, w, h);
        Poly(g, ArtworkTheme.Accent, (x + w * .74f, y), (x + w, y), (x + w, y + h), (x + w * .74f - 26 * s, y + h));
        Hatch(g, x, y, w * .7f, h, .06f);
        var (f, text) = FitNav(g, title, 24 * s, w * .7f - 40 * s);
        ArtworkTheme.Label(g, text, f, A(Color.White), x + 32 * s, y, h);
    }

    // The black top of the setup pages.
    void PaintSetupBand(Graphics g, int W)
    {
        float s = _s;
        Poly(g, ArtworkTheme.Accent, (0, 0), (W, 0), (W, 124 * s), (0, 149 * s));
        Poly(g, ArtworkTheme.Mix(ArtworkTheme.Accent, Color.White, .2f), (W * .55f, 0), (W, 0), (W, 116 * s), (W * .55f, 126 * s));
        Poly(g, Color.Black, (0, 0), (W, 0), (W, 106 * s), (0, 143 * s));
    }

    string _help = "";
    // The line about what is selected, along the bottom of every page; who is online at its right end on Play.
    void PaintHelpBar(Graphics g, int W, int H)
    {
        float s = _s, h = StatusH * s, y = H - h;
        using var _ = OnBlack();
        using (var b = new SolidBrush(Color.Black)) g.FillRectangle(b, 0, y, W, h);
        Hatch(g, 0, y, W, h, .07f);
        if (_help != "")
        {
            bool online = _view == "play" && W > 1050 * s;
            float room = W - 56 * s - (online ? 620 * s : 0);
            var (f, text) = FitNav(g, _help, 17 * s, room, false);
            ArtworkTheme.Label(g, text, f, Color.White, 0, y, h, 0, StringAlignment.Center, W);
        }
        if (_view == "play" && W > 1050 * s) PaintOnlineLine(g, W - 28 * s, y, h);
    }

    // One of the main menu's panels: its colour with large facets, and a white and orange edge when it is selected.
    void PaintPanel(Graphics g, (float X, float Y)[] at, Color c, int seed, float e)
    {
        float s = _s;
        using var path = PolyPath(at);
        var box = path.GetBounds();
        using (var b = new LinearGradientBrush(box, A(ArtworkTheme.Mix(c, Color.Black, .16f)), A(ArtworkTheme.Mix(c, Color.White, .08f)), LinearGradientMode.Vertical)) g.FillPath(b, path);
        var st = g.Save();
        g.SetClip(path, CombineMode.Intersect);
        var rnd = new Random(seed);
        for (int i = 0; i < 7; i++)
        {
            float cx = box.X + box.Width * (float)rnd.NextDouble(), cy = box.Y + box.Height * (float)rnd.NextDouble(), r = box.Height * (.5f + .7f * (float)rnd.NextDouble());
            (float, float) P(double a) => (cx + r * (float)Math.Cos(a), cy + r * (float)Math.Sin(a));
            double a0 = rnd.NextDouble() * 6.28;
            Poly(g, ArtworkTheme.Fade(i % 2 == 0 ? Color.White : Color.Black, .055f + .03f * e), P(a0), P(a0 + 2.0), P(a0 + 3.4));
        }
        if (e > 0)
        {
            using (var pen = new Pen(A(ArtworkTheme.Fade(Color.White, e)), 30 * s)) g.DrawPath(pen, path);
            using (var pen = new Pen(A(ArtworkTheme.Fade(FrameOrange, e)), 9 * s)) g.DrawPath(pen, path);
        }
        g.Restore(st);
    }

    // The panels' marks, white, in a 48 x 48 box: a fist-sized star, a toolbox, a bolt and a cup.
    void PanelIcon(Graphics g, string kind, float x, float y, float size, Color? ink = null)
    {
        float u = size / 48;
        Color c = ink ?? ArtworkTheme.Fade(Color.White, .93f);
        void P(params (float X, float Y)[] at) => Poly(g, c, at.Select(p => (x + p.X * u, y + p.Y * u)).ToArray());
        void Ring(float cx, float cy, float r, float w, float from, float sweep)
        {
            using var p = new GraphicsPath(); p.AddArc(x + (cx - r) * u, y + (cy - r) * u, 2 * r * u, 2 * r * u, from, sweep);
            using var pen = new Pen(A(c), w * u); g.DrawPath(pen, p);
        }
        switch (kind)
        {
            case "vanilla":
                P(Enumerable.Range(0, 16).Select(i => { float r = i % 2 == 0 ? 23 : 12, a = MathF.PI / 8 * i - MathF.PI / 2; return (24 + r * MathF.Cos(a), 24 + r * MathF.Sin(a)); }).ToArray());
                break;
            case "mods":
                Ring(24, 15, 8, 4, 180, 180);
                P((3, 15), (45, 15), (45, 27), (29, 27), (29, 23), (19, 23), (19, 27), (3, 27));
                P((3, 30), (19, 30), (19, 34), (29, 34), (29, 30), (45, 30), (45, 43), (3, 43));
                break;
            case "hdr":
                P((29, 1), (8, 27), (21, 27), (17, 47), (40, 19), (27, 19));
                break;
            default:
                P((13, 4), (35, 4), (34, 20), (28, 28), (27, 36), (36, 39), (36, 44), (12, 44), (12, 39), (21, 36), (20, 28), (14, 20));
                Ring(13, 13, 7, 3.6f, 90, 180); Ring(35, 13, 7, 3.6f, 270, 180);
                break;
        }
    }

    // One row of a list as the game draws it: dark, with a slanted pale end that is `end` wide; framed when it is selected.
    void RowBar(Graphics g, float x, float y, float w, float h, bool on, float end = 0, float hover = 0, Color? dark = null)
    {
        float s = _s, cut = Math.Min(h * .4f, 18 * s), split = x + w - end;
        if (on) SelectFrame(g, x, y, w, h);
        else using (var b = new SolidBrush(A(SlateEdge))) g.FillRectangle(b, x - 1.5f * s, y - 1.5f * s, w + 3 * s, h + 3 * s);
        if (end > 0) using (var b = new SolidBrush(A(on ? Color.White : Pale))) g.FillRectangle(b, x, y, w, h);
        using var p = end > 0 ? PolyPath((x, y), (split + cut / 2, y), (split - cut / 2, y + h), (x, y + h)) : PolyPath((x, y), (x + w, y), (x + w, y + h), (x, y + h));
        using (var b = new SolidBrush(A(dark ?? (on ? ArtworkTheme.Accent : ArtworkTheme.Mix(Slate, Color.White, .12f * hover))))) g.FillPath(b, p);
        var st = g.Save(); g.SetClip(p, CombineMode.Intersect); Hatch(g, x, y, w - end + cut, h, .06f); g.Restore(st);
    }

    // An open list over the page: a black edge, the current line yellow and the one under the pointer pale.
    static readonly Color PillYellow = Color.FromArgb(255, 255, 204, 64), PillInk = Color.FromArgb(255, 34, 30, 20);
    void ListBox(Graphics g, float x, float y, float w, float h)
    {
        float k = 2.5f * _s;
        using (var b = new SolidBrush(A(Color.Black))) g.FillRectangle(b, x - k, y - k, w + 2 * k, h + 2 * k);
        using (var b = new SolidBrush(A(ArtworkTheme.Bg2))) g.FillRectangle(b, x, y, w, h);
    }
    void ListLine(Graphics g, float x, float y, float w, float h, bool current, bool hot)
    {
        if (!current && !hot) return;
        using var b = new SolidBrush(A(current ? PillYellow : Pale));
        g.FillRectangle(b, x + 4 * _s, y, w - 8 * _s, h);
    }

    // A choice of two or three as the game draws it: every choice there, the current one yellow.
    void PaintPills(Graphics g, string[] names, int at, float x, float y, float w, float h, bool enabled)
    {
        float s = _s, gap = 8 * s, pw = (w - gap * (names.Length - 1)) / names.Length;
        for (int i = 0; i < names.Length; i++, x += pw + gap) PaintPill(g, names[i], x, y, pw, h, i == at, enabled);
    }
    void PaintPill(Graphics g, string name, float x, float y, float w, float h, bool on, bool enabled, bool arrow = false)
    {
        float s = _s, k = enabled ? 1 : .45f, end = arrow ? 26 * s : 0;
        if (on) using (var b = new SolidBrush(A(ArtworkTheme.Fade(Color.Black, k)))) g.FillRectangle(b, x - 2.5f * s, y - 2.5f * s, w + 5 * s, h + 5 * s);
        using (var b = new SolidBrush(A(on ? ArtworkTheme.Fade(Color.FromArgb(255, 255, 204, 64), enabled ? 1 : .6f) : Color.FromArgb(255, 176, 184, 190)))) g.FillRectangle(b, x, y, w, h);
        float px = 15.5f * s, room = w - 12 * s - end, tw = ArtworkTheme.TextWidth(g, name, FB(px, true));
        if (tw > room) px *= Math.Max(.62f, room / tw);   // (smaller before it is cut: "Désactivé" in a switch)
        var (f, text) = FitNav(g, name, px, room);
        ArtworkTheme.Label(g, text, f, A(on ? Color.FromArgb(255, 34, 30, 20) : Color.FromArgb(255, 96, 105, 112)), x + (arrow ? 4 * s : 0), y, h, 0, StringAlignment.Center, w - end);
        if (arrow) Poly(g, Color.FromArgb(255, 34, 30, 20), (x + w - 24 * s, y + h / 2 - 3.5f * s), (x + w - 12 * s, y + h / 2 - 3.5f * s), (x + w - 18 * s, y + h / 2 + 4 * s));
    }
}
