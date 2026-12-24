// What every page shares: the header, the strip of the work going on, page names, tags and lines.
using System.Drawing;
namespace OpenSmash.Visuals;
public sealed partial class ClassicSurface
{
        // Minimize, maximize and close, at the header's right end. Returns where they start.
        float PaintWindowButtons(Graphics g, int W)
        {
            float s = _s, cy = HeaderH * s / 2;
            bool maximized = Avalonia.Controls.TopLevel.GetTopLevel(this) is Avalonia.Controls.Window { WindowState: Avalonia.Controls.WindowState.Maximized };
            float bx = W - 40 * s, a = 6.5f * s;
            foreach (string id in new[] { "close", "max", "min" })
            {
                Color ink = A(ArtworkTheme.Mix(ArtworkTheme.Muted, ArtworkTheme.Text, Hov(id, _hover == id)));
                using var pen = new Pen(ink, Math.Max(1.3f, 1.6f * s));
                if (id == "close") { g.DrawLine(pen, bx - a, cy - a, bx + a, cy + a); g.DrawLine(pen, bx + a, cy - a, bx - a, cy + a); }
                else if (id == "min") g.DrawLine(pen, bx - a, cy, bx + a, cy);
                else if (!maximized) g.DrawRectangle(pen, bx - a, cy - a, 2 * a, 2 * a);
                else
                {
                    float d = 3 * s;
                    g.DrawRectangle(pen, bx - a, cy - a + d, 2 * a - d, 2 * a - d);
                    g.DrawLines(pen, new[] { new PointF(bx - a + d, cy - a), new PointF(bx + a, cy - a), new PointF(bx + a, cy + a - d) });
                }
                AddHit(id, bx - 20 * s, cy - 20 * s, 40 * s, 40 * s);
                bx -= 42 * s;
            }
            return bx + 10 * s;
        }

        // The header on every page: the brand, the pages in the middle (the open one in white on its own colour), the player and the window's
        // buttons at the right. A narrow window drops the player's name, then the brand's second word.
        void PaintHeader(Graphics g, int W, int H)
        {
            float s = _s, h = HeaderH * s, cy = h / 2;
            var st = PushFade(g, _shownAt < 0 ? 0 : _lead > 0 ? 1 : Up((float)(Now - _shownAt), 0, 0.6f), 0); g.TranslateTransform(0, -h * BarAway);   // (Feel.cs)
            using (var bar = new SolidBrush(Color.Black)) g.FillRectangle(bar, 0, 0, W, h * 2 * (BarAway > 0 ? 1 : .5f));

            float right = PaintWindowButtons(g, W);
            using (var pen = new Pen(A(ArtworkTheme.Fade(ArtworkTheme.Text, 0.22f)), Math.Max(1, s))) g.DrawLine(pen, right, cy - 15 * s, right, cy + 15 * s);

            var nf = FH(17.5f * s);
            string[] ids = ["nav:play", "nav:mods", "nav:news", "nav:settings"], names = ["Play", "Mods", "News", "Settings"], marks = ["play", "mods", "news", "gear"];
            float z = 20 * s, lead = z + 9 * s, gap = 44 * s;   // (each name has its mark before it, where there is room)
            float NavWidth() => names.Sum(n => ArtworkTheme.TextWidth(g, n, nf) + lead) + gap * (names.Length - 1);
            float navW = NavWidth(), brandX = 28 * s, mark = 40 * s, wx = brandX + mark + 10 * s;
            // (two lines, one width: the name, and Ultimate spaced out under it)
            Font brandFont = Fnt(7, 21 * s), smallFont = Fnt(7, 9.5f * s);
            float w1 = ArtworkTheme.TextWidth(g, "OPENSMASH", brandFont, 0, false), spread = (w1 - ArtworkTheme.TextWidth(g, "ULTIMATE", smallFont, 0, false) - 2 * s) / 7;

            // the player: their picture (or first letter) and name; signed out, the way to sign in
            bool profile = _view == "profile", signedIn = Community.SignedIn;
            string who = signedIn ? Community.ShownName ?? "You" : Community.AccountMode || Community.HasApp ? "Sign in" : "Profile";
            float av = 30 * s, room = right - 20 * s - (wx + w1) - navW - 2 * 30 * s;
            var pf = FH(16 * s);
            float nameW = Math.Min(ArtworkTheme.TextWidth(g, who, pf, 0, !signedIn), 170 * s);
            bool named = av + 12 * s + nameW <= room;
            float chipW = av + (named ? 12 * s + nameW : 0), px = right - 20 * s - chipW;
            float ph = ArtworkTheme.Ease(Hov("nav:profile", _hover == "nav:profile"));
            PaintAvatar(g, px, cy - av / 2, av);
            if (named)
            {
                string shown = signedIn ? Fit(g, who, pf, nameW + 1) : ArtworkTheme.FitText(g, who, pf, 0, nameW + 1);
                var (cap, top) = ArtworkTheme.Caps(pf);
                using var b = new SolidBrush(A(profile ? ArtworkTheme.Text : ArtworkTheme.Mix(ArtworkTheme.Muted, ArtworkTheme.Text, 0.6f + 0.4f * ph)));
                g.DrawString(shown, pf, b, px + av + 12 * s, cy - cap / 2 - top, ArtworkTheme.Typo);
            }
            if (profile) NavPointer(g, NavPlace(px + chipW / 2), h);
            AddHit("nav:profile", px - 8 * s, cy - 22 * s, chipW + 16 * s, 44 * s);

            // the brand
            float navRoom = px - 24 * s - (wx + w1);
            if (navW + 24 * s > navRoom) { lead = 0; navW = NavWidth(); }
            if (_logo != null) g.DrawImage(_logo, new RectangleF((int)brandX, (int)(cy - mark / 2), (int)mark, (int)mark), _alpha);
            bool brand = navW + 24 * s <= navRoom;   // (a window narrower still: only the emblem)
            if (brand) 
            {
                ArtworkTheme.Label(g, "OPENSMASH", brandFont, A(ArtworkTheme.Text), wx, cy - 19 * s, 24 * s);
                ArtworkTheme.Label(g, "ULTIMATE", smallFont, A(ArtworkTheme.Mix(ArtworkTheme.Bg, ArtworkTheme.Text, .72f)), wx + s, cy + 6 * s, 12 * s, spread);
            }
            float brandR = brand ? wx + w1 : brandX + mark;
            AddHit("brand", brandX, cy - mark / 2, brandR - brandX, mark);

            // the pages, in the middle of the window where they fit there, else of the room between brand and player
            float lo = brandR + 24 * s, hi = px - 24 * s;
            if (navW > hi - lo) { gap = Math.Max(16 * s, gap - (navW - (hi - lo)) / (names.Length - 1)); navW = NavWidth(); }
            if (navW > hi - lo)   // (long names in a narrow window: smaller ones, not names over the emblem and the picture)
            {
                nf = FH(MathF.Floor(17.5f * (hi - lo - gap * (names.Length - 1)) / (navW - gap * (names.Length - 1)) * 4) / 4 * s);
                navW = NavWidth();
            }
            float x = (W - navW) / 2;
            if (x < lo || x + navW > hi) x = lo + (hi - lo - navW) / 2;
            string active = _view switch { "play" => "nav:play", "news" => "nav:news", "settings" or "remap" or "sticks" or "rooms" => "nav:settings", "profile" => "", _ => "nav:mods" };
            for (int i = 0; i < ids.Length; i++)
            {
                float w = ArtworkTheme.TextWidth(g, names[i], nf) + lead;
                bool on = ids[i] == active;
                float hv = ArtworkTheme.Ease(Hov(ids[i], _hover == ids[i]));
                Color ink = on ? ArtworkTheme.Text : ArtworkTheme.Mix(ArtworkTheme.Bg, ArtworkTheme.Text, .7f + .3f * hv);
                if (lead > 0) { var at = new Turn(z / 48, 0, x, cy - z / 2); DrawMark(g, marks[i], at.At, ink); }
                ArtworkTheme.Label(g, names[i], nf, A(ink), x + lead, 0, h);
                if (on) NavPointer(g, NavPlace(x + w / 2), h);
                if (ids[i] == "nav:news" && NewsUnseen) using (var b = new SolidBrush(A(ArtworkTheme.Accent))) g.FillEllipse(b, x + w + 4 * s, cy - 11 * s, 7 * s, 7 * s);
                AddHit(ids[i], x - gap / 2, 0, w + gap, h - s);
                x += w + gap;
            }
            PopFade(g, st);
        }

        // The open page in the header: a small arrow up at its name, in the page's colour.
        void NavPointer(Graphics g, float cx, float h)
        {
            float s = _s;
            Poly(g, ArtworkTheme.Mix(PageColor(), Color.White, .12f), (cx, h - 11 * s), (cx + 11 * s, h), (cx - 11 * s, h));
        }

        // Work going on (the game starting, shaders, plugins, mods): a strip along the window's bottom. Nothing is there otherwise.
        void PaintStatus(Graphics g, int W, int H)
        {
            float s = _s, h = StatusH * s, y = H - h;
            if (_shaderUi || _pluginBuildUi)
                PaintJobStrip(g, W, y, h, s, _shaderUi ? _shaderDetail : _pluginDetail, _shaderUi ? _shaderFrac : _pluginFrac, _shaderUi ? _shaderEta : _pluginEta);
            else if (_loadOn && !_startOn && !StartingGame && !(HdrJob != "" && _view == "play"))   // (there the HDR panel and its menu show it: HdrArtwork.cs)
                PaintJobStrip(g, W, y, h, s, _loadLabel, _loadProgress, "");
        }

        void PaintJobStrip(Graphics g, int W, float y, float h, float s, string detail, float frac, string eta)
        {
            float barH = Math.Max(3, 5 * s);
            using var dark = OnBlack();
            using (var back = new SolidBrush(Color.Black)) g.FillRectangle(back, 0, y, W, h);
            Hatch(g, 0, y, W, h, .07f);
            using (var track = new SolidBrush(ArtworkTheme.Fade(ArtworkTheme.Text, 0.14f))) g.FillRectangle(track, 0, y, W, barH);
            if (frac < 0)
            {
                float span = 0.28f * W;
                float t = (float)(Now % 1.3 / 1.3);
                float x0 = t * (W + span) - span;
                float c0 = Math.Max(0, x0), c1 = Math.Min(W, x0 + span);
                if (c1 > c0)
                {
                    using var fill = new SolidBrush(A(FrameYellow));
                    g.FillRectangle(fill, c0, y, c1 - c0, barH);
                }
            }
            else
            {
                using var fill = new SolidBrush(A(FrameYellow));
                g.FillRectangle(fill, 0, y, Math.Max(barH, W * Math.Clamp(frac, 0f, 1f)), barH);
            }

            string step = string.IsNullOrEmpty(detail) ? "Working" : detail;
            if (step.Length > 0) step = char.ToUpper(step[0]) + step.Substring(1);
            string right = frac < 0 ? "" : $"{(int)Math.Round(frac * 100)}%   {eta}".Trim();
            var font = FB(14 * s, true);
            float pad = 40 * s;
            float rw = string.IsNullOrEmpty(right) ? 0 : g.MeasureString(right, font).Width;
            float maxW = Math.Max(40 * s, W - pad * 2 - rw - 18 * s);
            string full = step;
            while (step.Length > 12 && g.MeasureString(step, font).Width > maxW)
                step = step.Substring(0, step.Length - 2);
            if (step.Length < full.Length)
                step = step.TrimEnd() + "\u2026";

            float textTop = y + barH;
            float textH = Math.Max(1, h - barH);
            float sp = 0;
            ArtworkTheme.Label(g, step, font, A(ArtworkTheme.Text), pad, textTop, textH, sp);
            if (right.Length > 0)
                ArtworkTheme.Label(g, right, font, A(ArtworkTheme.Muted), 0, textTop, textH, sp, StringAlignment.Far, W - pad);
        }

        Font Fnt(int kind, float px)
        {
            var key = (kind, (int)MathF.Round(px * 4));
            if (!_fontCache.TryGetValue(key, out var f))
            {
                f = kind switch
                {
                    0 => ArtworkTheme.Display(px),
                    1 => ArtworkTheme.Body(px),
                    2 => ArtworkTheme.Body(px, true),
                    3 => ArtworkTheme.Mono(px),
                    6 => ArtworkTheme.Heavy(px),
                    7 => ArtworkTheme.Heavy(px, false),
                    _ => ArtworkTheme.Mono(px, true),
                };
                _fontCache[key] = f;
            }
            return f;
        }

        // A setup page title's path.
        GraphicsPath TitlePath(string title, float px) => TextPath(OpenSmash.Launcher.UiLocale.Text(title), px * .8f);
        // Where its letters start: a capital's top, so that an accent (PARAMÈTRES) does not push the title down.
        float TitleTop(float px) => TextPath("H", px * .8f).GetBounds().Top;

        GraphicsPath TextPath(string text, float px)
        {
            var key = (text, (int)MathF.Round(px * 4));
            if (!_pathCache.TryGetValue(key, out var p))
            {
                p = new GraphicsPath();
                p.AddString(text, FD(px).FontFamily, (int)FD(px).Style, px, PointF.Empty, ArtworkTheme.Typo);
                _pathCache[key] = p;
            }
            return p;
        }

        // A page's name. A page under another one (Plugins under Mods, Calibrate sticks under Settings) has a small Back button
        // over it; the others are left by the header's names and Esc.
        static string Capital(string view) => view switch { "mods" => "Mods", "settings" => "Settings", _ => "Play" };
        string _bandPage = "";
        void PaintSectionHead(Graphics g, string title, bool sub = false)
        {
            float s = _s, t = (float)(Now - _viewAt), x = Gutter * s; int W = _frame!.PixelSize.Width;
            var st = PushFade(g, 1, 0);
            PaintBand(g, W, title, sub ? Capital(ParentView) : _bandPage == "" ? null : _bandPage, t);
            if (sub) PaintBack(g);
            PopFade(g, st);
        }

        // A small tag: tinted, or outlined.
        float Badge(Graphics g, string text, float x, float y, Color bg, Color fg, bool outline = false)
        {
            float s = _s, h = 20 * s;
            var f = FB(11.5f * s, true);
            float w = ArtworkTheme.TextWidth(g, text, f) + 16 * s;
            using (var p = ArtworkTheme.RoundRect(x, y, w, h, 4 * s))
            {
                if (outline) using (var pen = new Pen(A(ArtworkTheme.Fade(ArtworkTheme.Text, 0.3f)), Math.Max(1, s))) g.DrawPath(pen, p);
                else using (var b = new SolidBrush(A(bg))) g.FillPath(b, p);
            }
            ArtworkTheme.Label(g, text, f, A(fg), x, y, h, 0, StringAlignment.Center, w);
            return w;
        }

        void HLine(Graphics g, float x1, float x2, float y)
        {
            using var pen = new Pen(A(ArtworkTheme.Line), Math.Max(1, _s));
            g.DrawLine(pen, x1, y, x2, y);
        }

        GraphicsState PushFade(Graphics g, float e, float dy)
        {
            var st = g.Save();
            g.TranslateTransform(0, dy * (1 - e));
            _alpha = e;
            return st;
        }

        void PopFade(Graphics g, GraphicsState st)
        {
            g.Restore(st);
            _alpha = 1;
        }

        /// <summary>the keyboard's place on a page: a ring round the button</summary>
        void FocusRing(Graphics g, float x, float y, float w, float h)
        {
            float s = _s, o = 3 * s;
            using var p = ArtworkTheme.RoundRect(x - o, y - o, w + 2 * o, h + 2 * o, 7 * s);
            using var pen = new Pen(A(ArtworkTheme.Text), Math.Max(1.5f, 2 * s));
            g.DrawPath(pen, p);
        }

        void RowWash(Graphics g, float x, float y, float w, float h, float e, float strength = 0.06f)
        {
            if (e <= 0) return;
            using var b = new SolidBrush(A(ArtworkTheme.Fade(ArtworkTheme.Text, strength * e)));
            g.FillRectangle(b, x, y, w, h);
        }

        // The box of a question over the page, and its heading.
        void PaintPrompt(Graphics g, string title, float x, float y, float w, float h)
        {
            float s = _s;
            ArtworkTheme.Card(g, x, y, w, h, s, _alpha);
            PromptHead(g, title, x, y, w);
        }
}
