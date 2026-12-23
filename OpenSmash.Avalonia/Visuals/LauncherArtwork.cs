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

        // The header on every page: the brand, the pages in the middle (the open one underlined), the player and the window's
        // buttons at the right. A narrow window drops the player's name, then the brand's second word.
        void PaintHeader(Graphics g, int W, int H)
        {
            float s = _s, h = HeaderH * s, cy = h / 2;
            var st = PushFade(g, _shownAt < 0 ? 0 : Up((float)(Now - _shownAt), 0, 0.6f), 0);
            SettingsLine(g, 0, W, h);

            float right = PaintWindowButtons(g, W);
            using (var pen = new Pen(A(ArtworkTheme.Fade(ArtworkTheme.Text, 0.22f)), Math.Max(1, s))) g.DrawLine(pen, right, cy - 15 * s, right, cy + 15 * s);

            var nf = FB(17 * s, true);
            string[] ids = ["nav:play", "nav:mods", "nav:news", "nav:settings"], names = ["Play", "Mods", "News", "Settings"];
            float gap = 46 * s, navW = names.Sum(n => ArtworkTheme.TextWidth(g, n, nf)) + gap * (names.Length - 1);
            float brandX = 40 * s, mark = 32 * s, wx = brandX + mark + 10 * s;
            var brandFont = Fnt(5, 22 * s);   // (the name is drawn in Anton in every language)
            float w1 = ArtworkTheme.TextWidth(g, "OPENSMASH", brandFont), w2 = ArtworkTheme.TextWidth(g, "-ULTIMATE", brandFont);

            // the player: their picture (or first letter) and name; signed out, the way to sign in
            bool profile = _view == "profile", signedIn = Community.SignedIn;
            string who = signedIn ? Community.ShownName ?? "You" : Community.AccountMode || Community.HasApp ? "Sign in" : "Profile";
            float av = 30 * s, room = right - 20 * s - (wx + w1 + w2) - navW - 2 * 30 * s;
            var pf = FB(16 * s, true);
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
            if (profile) using (var b = new SolidBrush(A(ArtworkTheme.Accent))) g.FillRectangle(b, px, 49 * s, chipW, Math.Max(2, 2.5f * s));
            AddHit("nav:profile", px - 8 * s, cy - 22 * s, chipW + 16 * s, 44 * s);

            // the brand
            float navRoom = px - 24 * s - (wx + w1);
            bool whole = navW + 24 * s + w2 <= navRoom;
            float bh = ArtworkTheme.Ease(Hov("brand", _hover == "brand"));
            if (_logo != null) g.DrawImage(_logo, new RectangleF((int)brandX, (int)(cy - mark / 2), (int)mark, (int)mark), _alpha);
            bool brand = navW + 24 * s <= navRoom;   // (a window narrower still: only the emblem)
            if (brand) ArtworkTheme.Label(g, "OPENSMASH", brandFont, A(ArtworkTheme.Text), wx, 0, h);
            if (whole) ArtworkTheme.Label(g, "-ULTIMATE", brandFont, A(ArtworkTheme.Mix(ArtworkTheme.Dim, ArtworkTheme.Text, 0.4f * bh)), wx + w1, 0, h);
            float brandR = whole ? wx + w1 + w2 : brand ? wx + w1 : brandX + mark;
            AddHit("brand", brandX, cy - mark / 2, brandR - brandX, mark);

            // the pages, in the middle of the window where they fit there, else of the room between brand and player
            float lo = brandR + 24 * s, hi = px - 24 * s;
            if (navW > hi - lo) { gap = Math.Max(16 * s, gap - (navW - (hi - lo)) / (names.Length - 1)); navW = names.Sum(n => ArtworkTheme.TextWidth(g, n, nf)) + gap * (names.Length - 1); }
            if (navW > hi - lo)   // (long names in a narrow window: smaller ones, not names over the emblem and the picture)
            {
                nf = FB(MathF.Floor(17 * (hi - lo - gap * (names.Length - 1)) / (navW - gap * (names.Length - 1)) * 4) / 4 * s, true);
                navW = names.Sum(n => ArtworkTheme.TextWidth(g, n, nf)) + gap * (names.Length - 1);
            }
            float x = (W - navW) / 2;
            if (x < lo || x + navW > hi) x = lo + (hi - lo - navW) / 2;
            string active = _view switch { "play" => "nav:play", "news" => "nav:news", "settings" or "remap" or "sticks" or "rooms" => "nav:settings", "profile" => "", _ => "nav:mods" };
            for (int i = 0; i < ids.Length; i++)
            {
                float w = ArtworkTheme.TextWidth(g, names[i], nf);
                bool on = ids[i] == active;
                float hv = ArtworkTheme.Ease(Hov(ids[i], _hover == ids[i]));
                ArtworkTheme.Label(g, names[i], nf, A(on ? ArtworkTheme.Text : ArtworkTheme.Mix(ArtworkTheme.Muted, ArtworkTheme.Text, 0.5f + 0.5f * hv)), x, 0, h);
                if (on) using (var b = new SolidBrush(A(ArtworkTheme.Accent))) g.FillRectangle(b, x - 2 * s, 49 * s, w + 4 * s, Math.Max(2, 2.5f * s));
                if (ids[i] == "nav:news" && NewsUnseen) using (var b = new SolidBrush(A(ArtworkTheme.Accent))) g.FillEllipse(b, x + w + 4 * s, cy - 11 * s, 7 * s, 7 * s);
                AddHit(ids[i], x - gap / 2, 0, w + gap, h - s);
                x += w + gap;
            }
            PopFade(g, st);
        }

        // Work going on (the game starting, shaders, plugins, mods): a strip along the window's bottom. Nothing is there otherwise.
        void PaintStatus(Graphics g, int W, int H)
        {
            float s = _s, h = StatusH * s, y = H - h;
            if (_shaderUi || _pluginBuildUi)
                PaintJobStrip(g, W, y, h, s, _shaderUi ? _shaderDetail : _pluginDetail, _shaderUi ? _shaderFrac : _pluginFrac, _shaderUi ? _shaderEta : _pluginEta);
            else if (_loadOn && !(HdrJob != "" && _view == "play"))   // (there the HDR card shows it: HdrArtwork.cs)
                PaintJobStrip(g, W, y, h, s, _loadLabel, _loadProgress, "");
        }

        void PaintJobStrip(Graphics g, int W, float y, float h, float s, string detail, float frac, string eta)
        {
            float barH = Math.Max(3, 4 * s);
            using (var back = new SolidBrush(ArtworkTheme.Bg2)) g.FillRectangle(back, 0, y, W, h);
            using (var track = new SolidBrush(ArtworkTheme.Fade(ArtworkTheme.Text, 0.14f))) g.FillRectangle(track, 0, y, W, barH);
            if (frac < 0)
            {
                float span = 0.28f * W;
                float t = (float)(Now % 1.3 / 1.3);
                float x0 = t * (W + span) - span;
                float c0 = Math.Max(0, x0), c1 = Math.Min(W, x0 + span);
                if (c1 > c0)
                {
                    using var fill = new SolidBrush(A(ArtworkTheme.Accent));
                    g.FillRectangle(fill, c0, y, c1 - c0, barH);
                }
            }
            else
            {
                using var fill = new SolidBrush(A(ArtworkTheme.Accent));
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
                    5 => ArtworkTheme.Display(px, false),
                    _ => ArtworkTheme.Mono(px, true),
                };
                _fontCache[key] = f;
            }
            return f;
        }

        // A page title's path, a little smaller in a CJK face, whose characters are as tall as the whole line.
        GraphicsPath TitlePath(string title, float px) => TextPath(OpenSmash.Launcher.UiLocale.Text(title).ToUpperInvariant(), ArtworkTheme.OwnFaces ? px : px * 0.84f);
        // Where its letters start: a capital's top, so that an accent (PARAMÈTRES) does not push the title down.
        float TitleTop(float px) => TextPath("H", ArtworkTheme.OwnFaces ? px : px * 0.84f).GetBounds().Top;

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
        void PaintSectionHead(Graphics g, string title, bool sub = false)
        {
            float s = _s, t = (float)(Now - _viewAt), x = Gutter * s;
            var st = PushFade(g, Up(t, 0, 0.45f), 0);
            if (sub)
            {
                string label = OpenSmash.Launcher.UiLocale.Text("Back");
                var f = FB(13 * s, true);
                float by = 76 * s, bh = 26 * s, bw = ArtworkTheme.TextWidth(g, label, f, 0, false) + 38 * s, hv = ArtworkTheme.Ease(Hov("nav:back", _hover == "nav:back"));
                SettingsBox(g, x, by, bw, bh, hv);
                float chx = x + 14 * s, chy = by + bh / 2, ca = 4 * s;
                using (var pen = new Pen(A(ArtworkTheme.Text), Math.Max(1.2f, 1.6f * s)))
                    g.DrawLines(pen, new[] { new PointF(chx + ca * 0.5f, chy - ca), new PointF(chx - ca * 0.5f, chy), new PointF(chx + ca * 0.5f, chy + ca) });
                ArtworkTheme.Label(g, label, f, A(ArtworkTheme.Text), x + 26 * s, by, bh);
                AddHit("nav:back", x, by, bw, bh);
            }
            // (smaller on a page with a Back button, which leaves room between the button, the title and the content)
            var path = TitlePath(title, (sub ? 46 : 66) * s);
            var ts = g.Save();
            g.TranslateTransform(x, (SectionTitleTop + (sub ? 6 : 0)) * s - TitleTop((sub ? 46 : 66) * s));
            using (var b = new SolidBrush(A(ArtworkTheme.Text))) g.FillPath(b, path);
            g.Restore(ts);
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
            ArtworkTheme.Label(g, title, FB(24 * s, true), A(ArtworkTheme.Text), x + 32 * s, y + 32 * s, 30 * s);
        }
}
