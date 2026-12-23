// The Mods page: its actions as a row of tiles like the game's Options, the mods as compact rows like its rules, and the picked
// mod's picture down the right side. Drawn here; none of the game's pictures are used.
#nullable disable
using System.Drawing;
namespace OpenSmash.Visuals;
public sealed partial class ClassicSurface
{
        // (units of 1/720 of the height) A wide window has the picked mod's picture beside the list, as the game's rules have
        // beside their rows; a narrow one gives the list the room.
        bool ModsWide => ClientSize.Width / _s > 1120;
        float ModsListWidth => ModsWide ? ClientSize.Width / _s * .6f - 20 - Gutter : ClientSize.Width / _s - 2 * Gutter;
        const float ModTilesTop = 156, ModTilesH = 50;

        // The picked mod, or -1. The pointer picks the row it moves onto, as the game's cursor does, and the row stays picked when
        // the pointer leaves the list; the arrow keys go on from there.
        string _modHover = "";
        int PickedMod()
        {
            string hover = _hover ?? "";
            if (hover != _modHover)
            {
                _modHover = hover;
                int colon = hover.LastIndexOf(':');
                if (colon > 0 && int.TryParse(hover[(colon + 1)..], out int n))
                {
                    if (hover.StartsWith("modrow:")) n -= ModActionCount;
                    else if (!(hover.StartsWith("modopen:") || hover.StartsWith("modremove:") || hover.StartsWith("modtoggle:") || hover.StartsWith("modpick:dd:"))) n = -1;
                    if (n >= 0 && n < _modLines.Count) { _sel = ModActionCount + n; _keys = false; }
                }
            }
            return _modLines.Count == 0 ? -1 : Math.Clamp(_sel - ModActionCount, 0, _modLines.Count - 1);
        }

        // What is picked, and since when: a change is at once, with a white flash (as on Play's tiles).
        string _modLit = ""; double _modLitAt = -9;
        float ModsLitFor(string what) { if (what != _modLit) { _modLit = what; _modLitAt = Now; } return (float)(Now - _modLitAt); }
        void ModsFlash(Graphics g, float x, float y, float w, float h, float since)
        {
            if (since >= .16f) return;
            using var b = new SolidBrush(A(ArtworkTheme.Fade(Color.White, .6f * (1 - since / .16f)))); g.FillRectangle(b, x, y, w, h);
        }
        // The page's parts come in from the left, one just after the other, all within .3 s.
        GraphicsState PushModsIn(Graphics g, int i)
        {
            float e = ArtworkTheme.Ease(Clamp01(((float)(Now - _viewAt) - Math.Min(i, 14) * .01f) / .16f));
            var st = PushFade(g, e, 0); g.TranslateTransform(-90 * _s * (1 - e), 0); return st;
        }

        // A name's outline at 100 pixels, its letters a little apart as in the game's rows.
        readonly Dictionary<string, (GraphicsPath Path, float W)> _rowNames = [];
        (GraphicsPath Path, float W) RowName(string name, bool apart)
        {
            string key = (apart ? "+" : "") + name;
            if (_rowNames.TryGetValue(key, out var known)) return known;
            if (_rowNames.Count > 800) { foreach (var old in _rowNames.Values) old.Path.Dispose(); _rowNames.Clear(); }
            var f = FH(100); var p = new GraphicsPath(); float x = 0;
            using (var measure = new Bitmap(1, 1)) using (var g = Graphics.FromImage(measure))
                foreach (char k in name)
                {
                    p.AddString(k.ToString(), f.FontFamily, (int)f.Style, 100, new PointF(x, 0), ArtworkTheme.Typo);
                    x += g.MeasureString(k.ToString(), f, 100000, ArtworkTheme.Typo).Width + (apart ? 6 : 0);
                }
            return _rowNames[key] = (p, x - (apart ? 6 : 0));
        }

        // A mod's own name in the heavy face, its left end at x; one with letters that face lacks in the body face. Never translated.
        float ModName(Graphics g, string name, float x, float cy, float px, Color c, float line, float room, bool apart = true)
        {
            bool heavy = name.All(k => k < 0x180 || k == '\u2026');
            float Wide(string q) => heavy ? RowName(q, apart).W * px / 100 : ArtworkTheme.TextWidth(g, q, FB(px, true), 0, false);
            if (Wide(name) > room)
            {
                int keep = name.Length;
                while (keep > 1 && Wide(name[..keep].TrimEnd() + "\u2026") > room) keep--;
                name = name[..keep].TrimEnd() + "\u2026";
            }
            float w = Wide(name);
            if (heavy)
            {
                var (cap, top) = ArtworkTheme.Caps(FH(100)); float k = px / 100;
                var st = g.Save(); g.TranslateTransform(x, cy - (top + cap / 2) * k); g.ScaleTransform(k, k);
                InkName(g, RowName(name, apart).Path, 100, c, line, Color.Transparent);
                g.Restore(st);
            }
            else { using var b = new SolidBrush(A(c)); var f = FB(px, true); var (cap, top) = ArtworkTheme.Caps(f); g.DrawString(name, f, b, x, cy - cap / 2 - top, ArtworkTheme.Typo); }
            return w;
        }
        static readonly Color RowInk = Color.FromArgb(255, 226, 233, 238);   // (a row's name and mark: a little off white, only the picked one is white)

        static readonly string[] ModActionNames = ["Browse", "Add", "Check", "Plugins", "Share", "Presets"];
        static readonly string[] ModActionMarks = ["find", "add", "check", "plug", "share", "presets"];
        static readonly string[] ModActionHelp = ["Find new mods on GameBanana.", "Add a mod from a folder or a zip file.", "Look for updates and mods that change the same files.", "See and update the community plugins.", "Send your mod list to a friend, or use theirs.", "Keep sets of mods and choose which one to play."];

        // The action under the pointer or the keys, or none.
        string LitModAction() => !_keys && _hover != null && ModActionIds.Contains(_hover) ? _hover : _keys && _sel < ModActionCount && _sel < ModActionIds.Length ? ModActionIds[_sel] : "";

        // One tile: what it does when clicked, its name, mark and line for the help bar.
        readonly record struct ModTile(string Id, string Name, string Mark, string Help, bool On = true);
        // (the page says "Mods" already. In Japanese, Korean and Chinese "Browse" alone means a file picker, and "Browse mods" is as short)
        ModTile[] ModTiles() => Enumerable.Range(0, Math.Min(ModActionIds.Length, ModActionCount)).Select(i =>
            new ModTile(ModActionIds[i], i == 0 && !ArtworkTheme.OwnFaces ? "Browse mods" : ModActionNames[i], ModActionMarks[i], ModActionHelp[i], ModActionIds[i] != "act:add" || !Busy)).ToArray();

        // What can be done on a page: a row of tiles like the ones on the game's Options page, the mark on a darker end.
        void PaintModTiles(Graphics g, ModTile[] tiles, string lit, float since)
        {
            float s = _s, x = Gutter * s, y = ModTilesTop * s, h = ModTilesH * s, gap = 14 * s, room = ModsListWidth * s;
            int n = tiles.Length;
            float px = 20 * s, side = 50 * s, pad = 34 * s;
            // (a narrower page: less room round the names, then only the marks' ends get smaller too, then the names)
            float Names() => Enumerable.Range(0, n).Sum(i => NameWidth(tiles[i].Name, px));
            float left = room - gap * (n - 1) - side * n;
            if (Names() + pad * n > left) { gap = 10 * s; side = 38 * s; pad = 18 * s; left = room - gap * (n - 1) - side * n; }
            // (long names in a narrow window: the mark over the name)
            bool over = Names() * .68f + pad * n > left;
            if (over) { side = 0; pad = 14 * s; left = room - gap * (n - 1); px = 14.5f * s; }
            if (Names() + pad * n > left) px *= (left - pad * n) / Names();
            float extra = Math.Max(0, left - pad * n - Names()) / n;
            var at = new RectangleF[n];
            for (int i = 0; i < n; i++) { float w = side + pad + extra + NameWidth(tiles[i].Name, px); at[i] = new(x, y, w, h); x += w + gap; }
            foreach (int i in Enumerable.Range(0, n).OrderBy(i => tiles[i].Id == lit))
            {
                string id = tiles[i].Id, name = tiles[i].Name;
                var r = at[i];
                bool enabled = tiles[i].On, on = id == lit && enabled;
                var st = PushModsIn(g, i);
                float whole = _alpha; if (!enabled) _alpha *= .45f;
                if (on) SelectFrame(g, r.X, r.Y, r.Width, r.Height);
                else using (var b = new SolidBrush(A(SlateEdge))) g.FillRectangle(b, r.X - 1.5f * s, r.Y - 1.5f * s, r.Width + 3 * s, r.Height + 3 * s);
                using (var b = new SolidBrush(A(on ? PageColor() : Pale))) g.FillRectangle(b, r);
                if (!over) Poly(g, on ? Color.Black : ArtworkTheme.Mix(Pale, Slate, .16f), (r.X, r.Y), (r.X + side + 6 * s, r.Y), (r.X + side - 6 * s, r.Bottom), (r.X, r.Bottom));
                if (on) { var clip = g.Save(); g.SetClip(r); Hatch(g, r.X + side, r.Y, r.Width - side, h, .08f); g.Restore(clip); ModsFlash(g, r.X, r.Y, r.Width, r.Height, since); }
                float z = over ? 22 * s : side * .6f, mx = r.X + ((over ? r.Width : side) - z) / 2, my = over ? r.Y + 6 * s : r.Y + (h - z) / 2;
                DrawMark(g, tiles[i].Mark, (a, b) => new(mx + a * z / 48, my + b * z / 48), on ? Color.White : ArtworkTheme.Mix(PageColor(), Color.Black, .25f));
                PaintName(g, name, (r.X + side + r.Right) / 2, over ? r.Bottom - 12 * s : r.Y + h / 2, px, on ? Color.White : Slate, on ? 1 : 0, Color.Transparent);
                _alpha = whole; PopFade(g, st);
                if (enabled) AddHit(id, r.X, r.Y, r.Width, r.Height);
                if (on) _help = UiLocaleText(tiles[i].Help);
            }
        }

        // The picked mod: its picture cut at a slant down the page's side, its name, maker and description on a black plate.
        void PaintModPicture(Graphics g, int W, int H, int index, float since)
        {
            // (nothing to pick: the plate says so)
            var m = index >= 0 ? _modLines[index] : _mods.Count > 0
                ? new ModLine { Title = UiLocaleText("No mods match") }
                : new ModLine { Title = UiLocaleText("No mods yet"), About = UiLocaleText("Find some with Browse mods above. New ones turn on by themselves.") };
            if (index < 0 && !_modsChecked) m = new ModLine { Title = "" };
            _modThumbs.TryGetValue(m.Child || string.IsNullOrEmpty(m.Thumb) ? "" : m.Thumb, out var image);
            PaintSidePicture(g, W, H, image, "mods", m.Title, !string.IsNullOrEmpty(m.Meta) ? m.Meta : m.Sub, m.About, since);
        }

        // A page's side: a picture (or a scene drawn from a mark) over a black plate with a name and what there is to say.
        // Returns where the plate's text starts and the room it has.
        (float X, float Y, float Room) PaintSidePicture(Graphics g, int W, int H, Bitmap image, string mark, string title, string meta, string about, float since)
        {
            (float, float, float) text;
            float s = _s, top = 128 * s, bottom = H - StatusH * s, lean = 58 * s, x = (Gutter + ModsListWidth) * s + 44 * s, h = bottom - top;
            (float X, float Y)[] shape = [(x + lean, top), (W, top - 12 * s), (W, bottom), (x, bottom)];
            float t = Clamp01((float)(Now - _viewAt - .05) / .25f), into = (1 - ArtworkTheme.Ease(t)) * 120 * s;
            var move = g.Save(); g.TranslateTransform(into, 0);
            Poly(g, Color.FromArgb(255, 14, 16, 20), (x + lean - 9 * s, top), (W, top - 12 * s), (W, bottom), (x - 9 * s, bottom));
            using (var path = PolyPath(shape))
            {
                var clip = g.Save(); g.SetClip(path, CombineMode.Intersect);
                float w = W - x;
                if (image != null && image.Width > 0 && image.Height > 0)
                {
                    float k = Math.Max(w / image.Width, h / image.Height), iw = image.Width * k, ih = image.Height * k;
                    g.DrawImage(image, x + (w - iw) / 2, top + (h - ih) / 2, iw, ih);
                }
                else g.DrawImage(SceneImage(mark, PageColor(), w, h - 120 * s), new RectangleF(x, top - 12 * s, w, h - 120 * s), _alpha);

                ModsFlash(g, x, top - 12 * s, w, h, since * 1.3f);

                // the plate
                float plate = 150 * s, py = bottom - plate, in0 = x + 38 * s, room = W - 28 * s - in0;
                Poly(g, Color.FromArgb(255, 14, 16, 20), (x, py + 14 * s), (W, py), (W, bottom), (x, bottom));
                Poly(g, PageColor(), (x, py + 14 * s), (W, py), (W, py + 7 * s), (x, py + 21 * s));
                float px = 30 * s; bool latin = title.All(k => k < 0x180);
                float full = latin ? NameWidth(title, px) : ArtworkTheme.TextWidth(g, title, FB(px, true), 0, false);
                if (full > room) px = Math.Max(20 * s, px * room / full);
                ModName(g, title, in0, py + 46 * s, px, Color.White, 0, room, false);
                float ty = py + 65 * s;
                text = (in0, ty, room);
                if (!string.IsNullOrEmpty(meta)) { ArtworkTheme.Label(g, ArtworkTheme.FitText(g, meta, FB(16 * s), 0, room), FB(16 * s), A(ArtworkTheme.Mix(PageColor(), Color.White, .8f)), in0, ty, 22 * s); ty += 27 * s; }
                if (!string.IsNullOrEmpty(about))
                    ArtworkTheme.DrawWrapped(g, about, FB(15 * s), A(Color.FromArgb(255, 200, 208, 204)), in0 - 2 * s, ty, room, bottom - 6 * s - ty);
                g.Restore(clip);
            }
            g.Restore(move);
            return text;
        }

        // The Plugins page: what can be done as tiles, a row for each community plugin, and the download's progress on the side's plate.
        void PaintSetupModding(Graphics g, int W, int H)
        {
            float s = _s, x = Gutter * s, cw = ModsListWidth * s, end = 128 * s;
            bool busy = _setupModding, log = !string.IsNullOrWhiteSpace(_setupLog);
            string about = "Plugins that some movesets and new fighters need.", step = string.IsNullOrEmpty(_setupStep) ? "" : UiLocaleText(_setupStep);
            var items = _stdPlugins.Where(p => p.Status == "runs").ToArray();
            void Progress(float px, float py, float pw, Color ink)
            {
                ArtworkTheme.Label(g, step, FB(15 * s), A(ink), px, py, 20 * s);
                ArtworkTheme.Label(g, _setupProgress + "%", FB(15 * s, true), A(ink), 0, py, 20 * s, 0, StringAlignment.Far, px + pw);
                PaintPanelBar(g, _setupProgress, px, py + 28 * s, pw);
            }
            if (ModsWide)
            {
                var (tx, ty, room) = PaintSidePicture(g, W, H, null, "plug", UiLocaleText(step != "" ? step : "Community plugins"), "", step != "" ? "" : UiLocaleText(about), 9);
                if (step != "")
                {
                    ArtworkTheme.Label(g, _setupProgress + "%", FB(16 * s, true), A(Color.White), tx, ty, 22 * s);
                    PaintPanelBar(g, _setupProgress, tx, ty + 32 * s, room);
                }
            }
            PaintSectionHead(g, "Plugins", sub: true);

            string lit = _hover is "setup_start" or "setup_again" or "setup_add" or "act:rebuild" ? _hover : "";
            float since = ModsLitFor(lit);
            PaintModTiles(g, [
                new("setup_start", "Download", "get", "Download the community plugins that are missing.", !busy),
                new("setup_again", "Download again", "retry", "Download every community plugin again.", !busy),
                new("setup_add", "Add", "add", "Add plugin files of your own.", !busy),
                new("act:rebuild", "Rebuild", "build", "Build the plugins that your mods bring.", !busy && !Busy)], lit, since);

            float y = 222 * s, bottom = H - (StatusH + 14) * s, rowH = 38 * s;
            if (!ModsWide)
            {
                if (step != "") { Progress(x, y, cw, ArtworkTheme.Text); y += 52 * s; }
                else { ArtworkTheme.Label(g, about, FB(16 * s), A(ArtworkTheme.Muted), x, y, 24 * s); y += 32 * s; }
            }
            // (the log has its place while there is one: the rows keep clear of it)
            float logH = log ? Math.Clamp(bottom - y - items.Length * rowH - 12 * s, 84 * s, 260 * s) : 0;
            float rows = Math.Min(rowH, items.Length == 0 ? rowH : (bottom - y - (log ? logH + 12 * s : 0)) / items.Length);
            for (int i = 0; i < items.Length; i++)
            {
                var st = PushModsIn(g, 4 + i);
                bool custom = items[i].Source == "custom", ready = custom || items[i].Fetched;
                RowBar(g, x, y + 4 * s, cw, rows - 7 * s, false, end + 16 * s, 0, ready ? null : ArtworkTheme.Mix(Slate, Pale, .3f));
                float cy = y + 4 * s + (rows - 7 * s) / 2, z = Math.Min(20 * s, rows * .6f);
                using (new Scheme(ArtworkTheme, Slate, Color.White, Slate))
                {
                    DrawMark(g, "plug", (a, b) => new(x + 16 * s + a * z / 48, cy - z / 2 + b * z / 48), ready ? RowInk : ArtworkTheme.Muted);
                    float room = cw - end - 80 * s;
                    float w = ModName(g, items[i].Name.Replace(".nro", ""), x + 48 * s, cy, Math.Min(17.5f * s, rows * .5f), ready ? RowInk : ArtworkTheme.Muted, 0, room);
                    if (w + 60 * s < room) ArtworkTheme.Label(g, ArtworkTheme.FitText(g, items[i].Version, FB(14 * s), 0, room - w - 14 * s), FB(14 * s), A(ArtworkTheme.Muted), x + 62 * s + w, cy - 12 * s, 24 * s);
                }
                PaintPill(g, custom ? "Yours" : ready ? "Ready" : "Missing", x + cw - end, y + 8 * s, end - 12 * s, rows - 15 * s, ready, true);
                PopFade(g, st);
                y += rows;
            }
            if (items.Length == 0 && !log)
                ArtworkTheme.Label(g, "Nothing here yet. Download gets them all.", FB(16.5f * s), A(ArtworkTheme.Muted), x, y, 26 * s);
            if (!log) return;
            {
                y = bottom - logH;
                using (var b = new SolidBrush(A(Color.FromArgb(255, 14, 16, 20)))) g.FillRectangle(b, x, y, cw, logH);
                float lh = 17 * s;
                var lines = _setupLog.Split('\n').Where(l => !string.IsNullOrWhiteSpace(l)).ToArray();
                int n = Math.Max(1, (int)((logH - 20 * s) / lh)), from = Math.Max(0, lines.Length - n);
                for (int i = from; i < lines.Length; i++)
                    ArtworkTheme.DrawText(g, lines[i], FM(12.5f * s), A(Color.FromArgb(255, 200, 208, 212)), x + 14 * s, y + 10 * s + (i - from) * lh, cw - 28 * s, lh);
            }
        }

        void PaintMods(Graphics g, int W, int H)
        {
            float s = _s, x = Gutter * s, cw = ModsListWidth * s;
            int picked = PickedMod();
            string litAction = LitModAction();
            float since = ModsLitFor(litAction != "" ? litAction : "mod:" + (picked < 0 ? "" : string.Join("/", _modLines[picked].Names)));
            if (ModsWide) PaintModPicture(g, W, H, picked, litAction == "" ? since : 9);
            PaintSectionHead(g, "Mods");
            PaintModTiles(g, ModTiles(), litAction, since);

            // List. _modScroll is a pixel offset in unscaled units; rows grow when they carry a description.
            float top = ModListTop;
            float view = ModListView;
            string note = PresetNote();
            if (note != "")
            {
                var st = PushModsIn(g, 1);
                if (ArtworkTheme.TextWidth(g, note, FB(14.5f * s), 0, false) > cw - 8 * s) note = OpenSmash.Launcher.UiLocale.Format("Preset \"{0}\" is on.", _presets.Find(_presets.Applied)!.Name);
                ArtworkTheme.DrawText(g, note, FB(14.5f * s), A(ArtworkTheme.Warn), x - 2 * s, top - 74 * s, cw, 22 * s, localize: false);
                PopFade(g, st);
            }
            float content = 0;
            foreach (var line in _modLines) content += line.RowH;
            int maxScroll = (int)Math.Max(0, content - view);
            if (_modScroll > maxScroll) _modScroll = maxScroll;
            float typeX = x + cw - (SwitchW + 12) * s;
            {
                var st = PushModsIn(g, 2);
                var hf = FB(14 * s);
                float sp = 0, hy = top - 44 * s, hh = 32 * s, hx = x;
                if (_mods.Count == 0)
                    ArtworkTheme.Label(g, "Installed", FB(16 * s, true), A(ArtworkTheme.Text), x, hy, hh, sp);
                else
                {
                    // (2026-12-20) Finding a mod in a long list: a search box (typing anywhere on the page goes to it) and
                    // ALL / ON / OFF / WARNINGS with their counts, where INSTALLED (n) was. BuildModLines keeps the rows that fit.
                    float others = ArtworkTheme.TextWidth(g, "Open folder", hf) + 40 * s;   // (the box gets what the tabs and the link leave)
                    for (int i = 0; i < ModShowKeys.Length; i++)
                        if (i < 3 || _modCounts[3] > 0 || _modShow == "warn") others += ArtworkTheme.TextWidth(g, ModShowNames[i], FB(14 * s, true)) + ArtworkTheme.TextWidth(g, _modCounts[i].ToString(), hf) + 32 * s;
                    float gap = cw - others < 100 * s ? 18 * s : 26 * s;   // (between the tabs: closer where long words leave little room)
                    float fw = Math.Clamp(cw - others, 100 * s, 250 * s);
                    bool typing = _modFind.Length > 0 || _modFindOn;
                    float fe = ArtworkTheme.Ease(Hov("modfind", _hover == "modfind" || typing));
                    SettingsBox(g, hx, hy, fw, hh, fe, typing);
                    float gx = hx + 17 * s, gy = hy + hh / 2 - s, gr = 4 * s;
                    using (var pen = new Pen(A(ArtworkTheme.Muted), Math.Max(1.2f, 1.4f * s)))
                    {
                        g.DrawEllipse(pen, gx - gr, gy - gr, gr * 2, gr * 2);
                        g.DrawLine(pen, gx + gr * 0.75f, gy + gr * 0.75f, gx + gr * 1.8f, gy + gr * 1.8f);
                    }
                    float fx = hx + 32 * s, fmax = fw - 32 * s - 28 * s;
                    if (!typing) ArtworkTheme.Label(g, "Search", hf, A(ArtworkTheme.Dim), fx, hy, hh, sp);
                    else
                    {
                        var ff = FB(13 * s);
                        float fwid = _modFind.Length == 0 ? 0 : g.MeasureString(_modFind, ff).Width;
                        float shown = Math.Min(fwid, fmax);
                        var fc = g.Save();
                        g.SetClip(new RectangleF(fx, hy, fmax, hh), CombineMode.Intersect);
                        ArtworkTheme.DrawText(g, _modFind, ff, A(ArtworkTheme.Text), fx - (fwid - shown), hy, fwid + 4 * s, hh);   // (a long one shows its end)
                        g.Restore(fc);
                        using var caret = new SolidBrush(A(ArtworkTheme.Accent));
                        g.FillRectangle(caret, fx + shown + s, hy + 5 * s, Math.Max(1, 1.5f * s), hh - 10 * s);
                    }
                    AddHit("modfind", hx, hy, fw - 28 * s, hh);
                    if (_modFind.Length > 0)
                    {
                        float cxx = hx + fw - 17 * s, cyy = hy + hh / 2, ca = 3.5f * s;
                        float ce = ArtworkTheme.Ease(Hov("modfind:clear", _hover == "modfind:clear"));
                        using var pen = new Pen(A(ArtworkTheme.Mix(ArtworkTheme.Muted, ArtworkTheme.Text, ce)), Math.Max(1.2f, 1.4f * s));
                        g.DrawLine(pen, cxx - ca, cyy - ca, cxx + ca, cyy + ca);
                        g.DrawLine(pen, cxx - ca, cyy + ca, cxx + ca, cyy - ca);
                        AddHit("modfind:clear", hx + fw - 28 * s, hy, 28 * s, hh);
                    }
                    hx += fw + 22 * s;
                    for (int i = 0; i < ModShowKeys.Length; i++)
                    {
                        if (i == 3 && _modCounts[3] == 0 && _modShow != "warn") continue;   // (no warnings: no tab for them)
                        string id = "modshow:" + ModShowKeys[i];
                        bool on = _modShow == ModShowKeys[i];
                        float te = ArtworkTheme.Ease(Hov(id, _hover == id));
                        float w1 = ArtworkTheme.Label(g, ModShowNames[i], FB(14 * s, true), A(on ? ArtworkTheme.Text : ArtworkTheme.Mix(ArtworkTheme.Dim, ArtworkTheme.Text, te)), hx, hy, hh, sp);
                        float w2 = ArtworkTheme.Label(g, _modCounts[i].ToString(), hf, A(on ? ArtworkTheme.Muted : ArtworkTheme.Dim), hx + w1 + 6 * s, hy, hh, sp);
                        if (on) using (var b = new SolidBrush(A(ArtworkTheme.Accent))) g.FillRectangle(b, hx, hy + hh - 2 * s, w1 - sp, Math.Max(1, 3 * s));
                        AddHit(id, hx - 8 * s, hy, w1 + w2 + 22 * s, hh);
                        hx += w1 + w2 + gap;
                    }
                }
                // (the mods folder: a link here, where the ON column's name was - the switches say ON / OFF themselves)
                {
                    float lw = ArtworkTheme.TextWidth(g, "Open folder", hf, sp), lx = x + cw - lw;
                    float lh = ArtworkTheme.Ease(Hov("act:open", _hover == "act:open"));
                    ArtworkTheme.Label(g, "Open folder", hf, A(ArtworkTheme.Mix(ArtworkTheme.Muted, ArtworkTheme.Text, lh)), lx, hy, hh, sp);
                    AddHit("act:open", lx - 8 * s, hy, lw + 16 * s, hh);
                }
                PopFade(g, st);
            }

            if (!ModsWide && _mods.Count == 0 && _modLines.Count == 0 && _modsChecked)
            {
                var st = PushModsIn(g, 3);
                PaintName(g, UiLocaleText("No mods yet"), x + NameWidth(UiLocaleText("No mods yet"), 32 * s) / 2, top + 40 * s, 32 * s, Slate, 0, Color.Transparent);
                ArtworkTheme.Label(g, "Find some with Browse mods above. New ones turn on by themselves.", FB(16.5f * s), A(ArtworkTheme.Muted), x, top + 72 * s, 24 * s);
                PopFade(g, st);
            }
            else if (!ModsWide && _modLines.Count == 0 && _mods.Count > 0 && _modsChecked)
            {
                var st = PushModsIn(g, 3);
                ArtworkTheme.Label(g, "No mods match", FB(16.5f * s), A(ArtworkTheme.Muted), x, top + 18 * s, 22 * s);
                PopFade(g, st);
            }

            float yAcc = 0;
            int drawn = 0;
            float listBottom = top + view * s;
            int openPick = -1;
            float openPickX = 0, openPickY = 0, openPickW = 0, openPickH = 0;
            var listClip = g.Save();
            g.SetClip(new RectangleF(0, top, W, Math.Max(1, listBottom - top)), CombineMode.Intersect);
            for (int i = 0; i < _modLines.Count; i++)
            {
                var m = _modLines[i];
                float rowUnscaled = m.RowH;
                float topUnscaled = yAcc - _modScroll;
                yAcc += rowUnscaled;
                if (topUnscaled + rowUnscaled < 0) continue;
                if (topUnscaled > view) break;
                int rowIndex = ModActionCount + i;
                string id = $"modrow:{rowIndex}";
                float ry = top + topUnscaled * s;
                float rowH = rowUnscaled * s;
                bool sel = rowIndex == _sel;
                var st = PushModsIn(g, 4 + drawn);
                drawn++;
                string removeId = "modremove:" + i;
                bool over = _hover == id || _hover == removeId || _hover == "modtoggle:" + i || _hover == "modpick:dd:" + i;
                float e = ArtworkTheme.Ease(Math.Max(Hov(id, over), sel ? 1 : 0));
                float line0 = m.Child ? 40 * s : 0;
                bool lit = i == picked && litAction == "";
                RowBar(g, x + line0, ry + 5 * s, cw - line0, rowH - 7 * s, lit, (SwitchW + 40) * s, e, m.Enabled || m.Mixed || lit ? null : ArtworkTheme.Mix(Slate, Pale, .3f));
                if (lit) ModsFlash(g, x + line0, ry + 5 * s, cw - line0, rowH - 7 * s, since);
                if (lit) _help = UiLocaleText(m.Header ? "Open or close this pack, or switch all of it." : "Switch this mod on or off.");
                using var onRow = new Scheme(ArtworkTheme, lit ? ArtworkTheme.Accent : Slate, Color.White, Slate);
                ry += s;
                float indent = m.Child ? 60 * s : 0;   // (under its mod's name)
                float thumb = m.Child ? 0 : 24 * s;
                float tx = x + 14 * s + indent;   // (2026-12-19) a hovered row no longer slides right
                if (m.Header)
                {
                    float cy = ry + rowH / 2, ca = 5 * s;
                    using var pen = new Pen(A(ArtworkTheme.Muted), Math.Max(1.4f, 1.6f * s));
                    if (m.Open)
                        g.DrawLines(pen, new[] { new PointF(tx, cy - ca * 0.4f), new PointF(tx + ca, cy + ca * 0.45f), new PointF(tx + ca * 2, cy - ca * 0.4f) });
                    else
                        g.DrawLines(pen, new[] { new PointF(tx, cy - ca), new PointF(tx + ca * 0.8f, cy), new PointF(tx, cy + ca) });
                    tx += 22 * s;
                }
                if (!m.Child)
                {
                    float dw = thumb, dh = thumb;
                    if (!string.IsNullOrEmpty(m.Thumb) && _modThumbs.TryGetValue(m.Thumb, out var pic) && pic.Width > 0 && pic.Height > 0)
                    {
                        float maxW = 56 * s;
                        dh = thumb;
                        dw = dh * pic.Width / (float)pic.Height;
                        if (dw > maxW) { dw = maxW; dh = dw * pic.Height / (float)pic.Width; }
                        g.DrawImage(pic, tx, ry + (rowH - dh) / 2, dw, dh);
                    }
                    else
                    {
                        float py = ry + (rowH - 22 * s) / 2;
                        DrawMark(g, "mods", (a, b) => new(tx + s + a * 22 * s / 48, py + b * 22 * s / 48), lit ? Color.White : m.Enabled || m.Mixed ? RowInk : ArtworkTheme.Muted);
                    }
                    tx += dw + 14 * s;
                }
                // Pick rows: … FILES | COLOR ▾ | ON — dropdown sits just left of the toggle.
                float pickW = m.Pick ? 150 * s : 0;
                // (2026-12-20) the row's own remove, an x left of its switch (and of a colors list): shown on the row the pointer
                // is on and on the picked one, so it is next to the mod it deletes. It asks first, as DEL does.
                float removeW = 28 * s, removeX = (m.Pick ? typeX - pickW - 34 * s : typeX - 26 * s) - removeW - 8 * s;
                float filesRight = removeX - 4 * s;
                // (2026-12-20) one line per mod so a long list fits: name, then category/author and warning chips beside it
                float textW = Math.Max(40 * s, filesRight - tx - 24 * s);
                float limit = tx + textW;
                float titleW = ModName(g, m.Title, tx, ry + rowH / 2, 17.5f * s, lit ? Color.White : m.Enabled || m.Mixed ? RowInk : ArtworkTheme.Muted, lit ? 1 : 0, textW);
                float bx = tx + titleW + 14 * s;
                string meta = !string.IsNullOrEmpty(m.Sub) ? m.Sub : m.Meta;
                if (!string.IsNullOrEmpty(meta) && bx < limit - 40 * s)
                {
                    var mf = FB(13 * s);
                    // (no room for all of it: its first part, the category, or nothing)
                    if (ArtworkTheme.TextWidth(g, meta, mf) > limit - bx) meta = meta.Split('\u00B7')[0].Trim();
                    if (ArtworkTheme.TextWidth(g, meta, mf) > limit - bx) meta = "";
                    float mw = ArtworkTheme.Label(g, meta, mf, A(ArtworkTheme.Muted), bx, ry, rowH);
                    bx += mw + 10 * s;
                }
                if (m.HasChips)
                {
                    float cy = ry + (rowH - 20 * s) / 2;
                    void Chip(string text, Color bg, Color fg, bool outline = false)
                    {
                        if (bx >= limit - 40 * s) return;
                        bx += Badge(g, text, bx, cy, bg, fg, outline) + 6 * s;
                    }
                    if (m.Online == "unsafe") Chip("Not online safe", Color.FromArgb(255, 200, 40, 32), Color.White);
                    else if (m.Online == "same") Chip("Everyone needs it", Color.FromArgb(255, 255, 204, 64), Color.FromArgb(255, 34, 30, 20));
                    else if (m.Online == "caution") Chip("Check before online", Color.FromArgb(255, 255, 204, 64), Color.FromArgb(255, 34, 30, 20));
                    if (m.Code == "waiting") Chip("Plugin not built", Color.FromArgb(255, 200, 40, 32), Color.White);
                    if (m.Skipped > 0) Chip(m.Skipped + " not loaded", Color.FromArgb(255, 200, 40, 32), Color.White);
                }
                if ((over || sel) && !Busy)
                {
                    float rh = ArtworkTheme.Ease(Hov(removeId, _hover == removeId));
                    float rcx = removeX + removeW / 2, rcy = ry + rowH / 2, ra = 4.5f * s;
                    using var pen = new Pen(A(ArtworkTheme.Mix(ArtworkTheme.Dim, ArtworkTheme.Bad, rh)), Math.Max(1.4f, 1.6f * s));
                    g.DrawLine(pen, rcx - ra, rcy - ra, rcx + ra, rcy + ra);
                    g.DrawLine(pen, rcx - ra, rcy + ra, rcx + ra, rcy - ra);
                }
                float tw = SwitchW * s, txx = typeX, tyy = ry + (rowH - 24 * s) / 2;
                if (m.Pick && m.Variants.Length > 0)
                {
                    float ddH = 26 * s, ddX = typeX - pickW - 34 * s, ddY = ry + (rowH - ddH) / 2;
                    string pickKey = "modpick:" + m.GroupKey;
                    bool isOpen = _openDropdownKey == pickKey;
                    string ddId = "modpick:dd:" + i;
                    float fh = ArtworkTheme.Ease(Hov(ddId, _hover == ddId || isOpen));
                    SettingsBox(g, ddX, ddY, pickW, ddH, fh, isOpen);
                    int ai = Math.Clamp(m.Active, 0, m.Variants.Length - 1);
                    string label = m.Variants[ai] ?? "";
                    var ddClip = g.Save();
                    g.SetClip(new RectangleF(ddX + 10 * s, ddY, Math.Max(1, pickW - 36 * s), ddH), CombineMode.Intersect);
                    ArtworkTheme.Label(g, label, FB(13 * s), A(m.Enabled ? ArtworkTheme.Text : ArtworkTheme.Muted), ddX + 12 * s, ddY, ddH, 0);
                    g.Restore(ddClip);
                    PaintChevron(g, ddX + pickW - 18 * s, ddY + ddH / 2, isOpen);
                    float ddHitTop = Math.Max(ddY, top), ddHitH = Math.Min(ddY + ddH, listBottom) - ddHitTop;
                    if (ddHitH > 0) AddHit(ddId, ddX, ddHitTop, pickW, ddHitH);
                    if (isOpen) { openPick = i; openPickX = ddX; openPickY = ddY; openPickW = pickW; openPickH = ddH; }
                }
                SettingsSwitch(g, txx + tw, ry, rowH, m.Enabled, Hov("modtoggle:" + i, _hover == "modtoggle:" + i), mixed: m.Mixed);
                float hitTop = Math.Max(ry, top), hitH = Math.Min(ry + rowH, listBottom) - hitTop;
                if (hitH > 0)
                {
                    AddHit(id, x, hitTop, Math.Max(8 * s, removeX - x), hitH);
                    if (m.Header) AddHit("modopen:" + i, x, hitTop, removeX - x, hitH);
                    if (!Busy) AddHit(removeId, removeX, hitTop, removeW + 4 * s, hitH);
                    float toggleTop = Math.Max(tyy, top), toggleH = Math.Min(tyy + 24 * s, listBottom) - toggleTop;
                    if (toggleH > 0) AddHit("modtoggle:" + i, txx - 6 * s, toggleTop, tw + 18 * s, toggleH);
                }
                PopFade(g, st);
            }
            g.Restore(listClip);

            if (openPick >= 0 && openPick < _modLines.Count)
                PaintModPickDropdown(g, H, _modLines[openPick], openPickX, openPickY, openPickW, openPickH);

            if (maxScroll > 0)
            {
                float trackX = x + cw + 14 * s;
                float trackH = view * s;
                float thumbH = Math.Max(28 * s, trackH * trackH / Math.Max(trackH, content * s));
                float thumbY = top + (trackH - thumbH) * _modScroll / maxScroll;
                _modTrackTop = top;
                _modTrackH = trackH;
                _modThumbH = thumbH;
                _modMaxScroll = maxScroll;
                using (var b = new SolidBrush(ArtworkTheme.Bg3)) g.FillRectangle(b, trackX, top, 5 * s, trackH);
                using (var b = new SolidBrush(ArtworkTheme.Accent)) g.FillRectangle(b, trackX, thumbY, 5 * s, thumbH);
                AddHit("modscroll", trackX - 10 * s, top, 24 * s, trackH);
            }
            else
                _modMaxScroll = 0;

        }
}
