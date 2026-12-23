// Original Windows drawing layouts, now maintained in the shared launcher.
using System.Drawing;
using OpenSmash.Launcher;
namespace OpenSmash.Visuals;
public sealed partial class ClassicSurface
{
        float _settingsScrollScale;   // (the scale _settingsScroll was measured at)
        readonly HashSet<string> _pillRows = new();   // (the rows that show all their choices: a click steps to the next one)
        void PaintSettings(Graphics g, int W, int H)
        {
            PaintSettingsLeaving(g, W, H);
            if (!_settingsOpen || _settingsTabs.Length == 0) { PaintSettingsTiles(g, W, H); PaintBack(g); return; }   // (SettingsMenu.cs)
            float s = _s, cw = Math.Min(980 * s, W - 2 * Math.Min(Gutter, 40) * s), x = (W - cw) / 2;
            int tab = _settingsTab = Math.Clamp(_settingsTab, 0, _settingsTabs.Length - 1);
            bool strip = W < TabsNarrow * s && SettingsGroupMembers(tab).Length > 1;
            if (strip) using (var b = new SolidBrush(PageColor())) g.FillRectangle(b, 0, HeaderH * s, W, 106 * s);
            (_bandPage, _bandEnd) = ("Settings", SettingsGroupMembers(tab).Length > 1 ? 54 : 12); PaintSectionHead(g, TabLabel(tab)); (_bandPage, _bandEnd) = ("", 12); PaintBack(g);
            PaintSettingsTabs(g, W, tab);
            // (the rows grow and shrink with the window: a resize keeps the list where it was, and its scroll bar with it)
            if (_settingsScrollScale > 0 && _settingsScrollScale != s) _settingsScroll *= s / _settingsScrollScale;
            _settingsScrollScale = s;
            _volTrackValid = false; _settingRowRects.Clear(); _pillRows.Clear();
            if (_settingsTabs[tab].Name is "Storage" or "Update")
            {
                _settingsMaxScroll = _settingsScroll = 0;
                if (_settingsTabs[tab].Name == "Update") { PaintUpdateSettings(g, W, x, cw); return; }
                if (_storageText.Length == 0 && !_storageBusy) Avalonia.Threading.Dispatcher.UIThread.Post(() => _ = StorageStatusAsync());
                PaintStorageSettings(g, W, x, cw); return;
            }

            var vis = GetVisibleSettings();
            int pageStart = SectionStart(tab), pageCount = _settingsTabs[tab].SettingKeys.Count(SettingVisible);
            if (pageCount > 0 && (_sel < pageStart || _sel >= pageStart + pageCount)) _sel = pageStart;
            float bh = 64 * s, rowH = 80 * s, headH = 44 * s, content = 0;
            _settingsRowH = rowH;
            // (a section's name over its first listed row - SettingCatalog.Headings: the rows a choice hides - Online mode's -
            // take their heading with them only when the whole section is hidden)
            var rowTops = new float[vis.Length]; var rowHeadH = new float[vis.Length];
            string[] heads = SettingCatalog.Headings(vis.Skip(pageStart).Take(pageCount).Select(v => v.Key).ToArray());
            for (int i = pageStart; i < pageStart + pageCount; i++)
            {
                if (heads[i - pageStart] != "") content += rowHeadH[i] = i == pageStart ? headH - 10 * s : headH;
                rowTops[i] = content; content += rowH;
            }
            _sectionTop = new[] { 0f }; _rowTop = rowTops; _rowHeadH = rowHeadH;

            float listTop = 156 * s, viewH = Math.Max(rowH, H - StatusH * s - listTop);
            if (content < viewH) listTop += Math.Min(48 * s, (viewH - content) * .3f);   // (a short page stands a little lower)
            viewH = Math.Max(rowH, H - StatusH * s - listTop);
            _settingsViewTop = listTop; _settingsViewH = viewH;
            _settingsMaxScroll = content > viewH ? content + 6 * s - viewH : 0;   // (rows that just fit need no scrollbar)
            _settingsScroll = Math.Min(_settingsScroll, _settingsMaxScroll);

            bool rowHover = _hover.StartsWith("set:") || _hover.StartsWith("vol:");
            var clip = g.Save();
            g.SetClip(new RectangleF(0, listTop - 14 * s, W, viewH + 14 * s));
            int openIdx = -1; RectangleF openAt = default;
            bool Lit(int i) { string id = $"set:{Array.IndexOf(_settings, vis[i])}"; return SettingOn(vis[i]) && (_hover == id || _hover.StartsWith(id + ":") || _hover == "vol:" + vis[i].Key || _openDropdownKey == vis[i].Key || !rowHover && _openDropdownKey == null && _sel == i); }
            foreach (int i in Enumerable.Range(pageStart, pageCount).OrderBy(Lit))   // (the selected one last: its frame lies over its neighbours)
            {
                var set = vis[i];
                int idx = Array.IndexOf(_settings, set);
                string id = $"set:{idx}", val = ShownValue(set);
                bool enabled = SettingOn(set), on = Lit(i), cards = set.Action != null && set.Key != "preload_shaders";
                float ry = listTop + rowTops[i] - _settingsScroll, since = on ? OptSince("row:" + set.Key) : 1;
                bool inView = ry + bh > listTop && ry < listTop + viewH;
                if (on)
                {
                    _help = OpenSmash.Launcher.UiLocale.Text(SettingHelp(set.Key));
                    if (_help == "" && set.Key is "pads") _help = OpenSmash.Launcher.UiLocale.Text(val);   // (the file it opens)
                }
                if (!inView && ry - rowHeadH[i] > listTop + viewH) continue;
                var st = PushIn(g, i - pageStart);
                if (rowHeadH[i] > 0) PaintName(g, heads[i - pageStart], x + 2 * s + NameWidth(heads[i - pageStart], 17 * s) / 2, ry - 27 * s, 17 * s, ArtworkTheme.Mix(OptMark, OptInk, .35f), 0, Color.Transparent);

                // the pale end: every choice beside the others where there is room, else the current one with a list to open
                const float gap = 14; float ctlH = 38 * s, inset = 24 * s, nameLeft = OptNameLeft(bh, true), nameW = WordWidth(set.Label, 25 * s), gapName = 46 * s;
                int[] order = IsSwitch(set) ? [1, 0] : Enumerable.Range(0, set.Values.Length).ToArray();
                float pw = 0, ctlW = Math.Min(330 * s, cw * .46f);
                bool pills = false;
                if (set.Action == null && !set.Text && !set.Slider && set.Values.Length is 2 or 3 && set.Labels != null)
                {
                    pw = Math.Max(158 * s, set.Labels.Max(l => WordWidth(l, 19 * s)) + 26 * s);
                    float all = pw * order.Length + gap * s * (order.Length - 1), room = cw - inset - gapName - nameLeft - Math.Min(nameW, cw * .42f);
                    if (all > room && IsSwitch(set)) { pw = Math.Max(64 * s, (room - gap * s) / 2); all = pw * 2 + gap * s; }
                    if (pills = all <= room) ctlW = all;
                }
                if (cards) (ctlW, inset) = (Math.Min(392 * s, cw * .4f), 0);
                if (set.Slider) ctlW = Math.Min(620 * s, cw * .56f);
                float ctlX = x + cw - ctlW - inset, cy = ry + (bh - ctlH) / 2, split = cards ? ctlX : ctlX - 34 * s;
                var (names, npx, shownW) = OptName(set.Label, 25 * s, split - x - nameLeft - 26 * s);
                OptRow(g, x, ry, cw, bh, split, RowMark(set.Key), names, npx, on, since, enabled);
                var control = new RectangleF(ctlX, cy, ctlW, ctlH);
                if (inView) _settingRowRects.Add((set.Key, new RectangleF(x + nameLeft, ry + bh / 2 - names.Length * npx * .55f, shownW, names.Length * npx * 1.1f), control));
                if (_openDropdownKey == set.Key) (openIdx, openAt) = (i, control);

                bool live = enabled && inView;
                float Top(float y) => Math.Max(y, listTop);
                void Hit(string hit, float hx, float hy, float hw, float hh) { float t = Top(hy), b = Math.Min(hy + hh, listTop + viewH); if (live && b > t) AddHit(hit, hx, t, hw, b - t); }
                Hit(id, x, ry, cw, bh);
                if (set.Text && inView) _editRects[set.Key] = new Rectangle((int)ctlX, (int)cy, (int)ctlW, (int)ctlH);
                if (cards) OptCards(g, set.Key, split, ry, cw - (split - x), bh, on);
                else if (set.Slider) { if (inView) PaintVolume(g, x, ry, cw, bh, split, on, enabled); Hit("vol:" + set.Key, ctlX, ry, ctlW - 90 * s, bh); }
                else if (pills)
                {
                    _pillRows.Add(set.Key);
                    string current = _iniValues.GetValueOrDefault(set.Key, set.Values[0]);
                    for (int n = 0; n < order.Length; n++)
                    {
                        int vi = order[n]; string opt = $"{id}:opt:{vi}"; float px = ctlX + n * (pw + gap * s);
                        OptPill(g, set.Labels![vi], px, cy, pw, ctlH, set.Values[vi] == current, enabled, false, Hov(opt, enabled && _hover == opt));
                        Hit(opt, px, cy, pw, ctlH);
                    }
                }
                else if (set.Text)
                {
                    using var field = new Scheme(ArtworkTheme, Color.White, OptInk, Slate);
                    bool editing = _editingKey == set.Key, hint = string.IsNullOrEmpty(_iniValues.GetValueOrDefault(set.Key, ""));
                    SettingsBox(g, ctlX, cy, ctlW, ctlH, Hov(id + ":dd", enabled && _hover == id + ":dd"), editing, enabled);
                    if (!editing)
                    {
                        var (vf, shown) = FitNav(g, val, 17 * s, ctlW - 32 * s, !hint);
                        ArtworkTheme.Label(g, shown, vf, A(!enabled ? ArtworkTheme.Dim : hint ? ArtworkTheme.Muted : ArtworkTheme.Text), ctlX + 16 * s, cy, ctlH);
                    }
                    Hit(id + ":dd", ctlX, cy, ctlW, ctlH);
                }
                else { OptPill(g, val, ctlX, cy, ctlW, ctlH, true, enabled, set.Action == null, Hov(id + ":dd", enabled && _hover == id + ":dd")); Hit(id + ":dd", ctlX, cy, ctlW, ctlH); }
                PopFade(g, st);
            }
            g.Restore(clip);

            if (_settingsMaxScroll > 0)
            {
                float trackX = Math.Min(x + cw + 26 * s, W - 12 * s), thumbH = Math.Max(36 * s, viewH * viewH / content), trackH = viewH - 14 * s, thumbY = listTop + (trackH - thumbH) * (_settingsScroll / _settingsMaxScroll);
                (_settingsTrackTop, _settingsTrackH, _settingsThumbH) = (listTop, trackH, thumbH);
                using (var p = ArtworkTheme.RoundRect(trackX, listTop, 7 * s, trackH, 3.5f * s)) using (var b = new SolidBrush(ArtworkTheme.Fade(OptInk, .14f))) g.FillPath(b, p);
                using (var p = ArtworkTheme.RoundRect(trackX, thumbY, 7 * s, thumbH, 3.5f * s)) using (var b = new SolidBrush(_pressed == "setscroll" ? Vivid(PageColor()) : OptMark)) g.FillPath(b, p);
                AddHit("setscroll", trackX - 9 * s, listTop, 25 * s, viewH);
            }

            // (the text box follows its field when the window is resized while it is open, as LauncherForm.Paint.cs; after
            // this frame: a control's size cannot change during the render pass)
            if (_editingKey != null && _settingEdit.IsVisible && _editRects.TryGetValue(_editingKey, out var editAt) && editAt != _editFitted)
            {
                string key = _editingKey;
                Avalonia.Threading.Dispatcher.UIThread.Post(() => { if (_editingKey == key) FitSettingEdit(editAt); });
            }
            if (openIdx >= 0) PaintDropdown(g, W, H, vis[openIdx], Array.IndexOf(_settings, vis[openIdx]), openAt.X, openAt.Y, openAt.Width, openAt.Height);
        }

        readonly List<(string Key, RectangleF Name, RectangleF Control)> _settingRowRects = new();   // (this frame's rows: tests/desktop/SettingsChecks.cs)

        // A value wider than its field (a long server address or name) ends in "…" instead of being cut through a letter.
        // (Same in OpenSmash.Launcher's LauncherForm.Paint.cs.)
        string FitValue(Graphics g, string text, Font font, float spacing, float w)
        {
            string shown = OpenSmash.Launcher.UiLocale.Text(text);
            if (ArtworkTheme.TextWidth(g, shown, font, spacing, localize: false) <= w) return text;   // (as before: Label translates it)
            int n = shown.Length;
            while (n > 0 && ArtworkTheme.TextWidth(g, shown[..n].TrimEnd() + "\u2026", font, spacing, localize: false) > w) n--;
            return shown[..n].TrimEnd() + "\u2026";
        }

        // The Volume row: the level between a quiet and a loud speaker, and its number at the row's slanted end.
        void PaintVolume(Graphics g, float x, float y, float w, float h, float split, bool on, bool enabled)
        {
            float s = _s, cut = h * .42f, end = 84 * s, z = 20 * s;
            int.TryParse(_iniValues.GetValueOrDefault("volume", "100"), out int vol); vol = Math.Clamp(vol, 0, 100);
            Poly(g, on ? Color.Black : OptBlock, (x + w - end + cut / 2, y), (x + w, y), (x + w, y + h), (x + w - end - cut / 2, y + h));
            string number = vol.ToString(); PaintName(g, number, x + w - 14 * s - NameWidth(number, 24 * s) / 2, y + h / 2, 24 * s, on ? Color.White : OptInk, 0, Color.Transparent);
            float l = split + cut / 2 + 16 * s, r = x + w - end - cut / 2 - 10 * s;
            DrawMarkIn(g, "opt:sound", l, y + (h - z * .8f) / 2, z * .8f, Color.FromArgb(255, 82, 140, 240)); DrawMarkIn(g, "opt:sound", r - z * 1.2f, y + (h - z * 1.2f) / 2, z * 1.2f, Color.FromArgb(255, 222, 60, 72));
            float trackX = l + z + 12 * s, trackW = Math.Max(30 * s, r - z * 1.2f - 18 * s - trackX);
            OptSlider(g, trackX, y, trackW, h, vol / 100f, on, enabled);
            (_volTrackX, _volTrackW, _volTrackY, _volTrackH, _volTrackValid) = (trackX, trackW, y, h, true);
        }

        void PaintDropdown(Graphics g, int W, int H, Setting set, int idx, float fx, float fy, float fw, float fh)
        {
            float s = _s;
            var vals = set.Values;
            const int MaxRows = SettingsDropdownRows;
            int count = Math.Min(vals.Length, MaxRows);
            string current = _iniValues.GetValueOrDefault(set.Key, vals.Length > 0 ? vals[0] : "");
            {   // (the list column is capped - PaintSettings - so an open list grows to the left until its longest choice fits)
                float want = 0;
                for (int vi = 0; vi < vals.Length; vi++)
                {
                    string opt = set.Labels != null && vi < set.Labels.Length ? set.Labels[vi] : vals[vi];
                    want = Math.Max(want, WordWidth(opt, 19 * s) + 74 * s);
                }
                float wide = Math.Min(want, fx + fw - Math.Min(Gutter, 40) * s);
                if (wide > fw) { fx += fw - wide; fw = wide; }
            }
            if (_ddFirst < 0) _ddFirst = Math.Max(0, Array.IndexOf(vals, current) - MaxRows / 2);
            if (_dropdownHoverIndex >= 0 && _dropdownHoverIndex < _ddFirst) _ddFirst = _dropdownHoverIndex;
            if (_dropdownHoverIndex >= _ddFirst + MaxRows) _ddFirst = _dropdownHoverIndex - MaxRows + 1;
            _ddFirst = Math.Clamp(_ddFirst, 0, Math.Max(0, vals.Length - MaxRows));

            float itemH = 40 * s, listH = count * itemH + 8 * s;
            float ly = fy + fh + 9 * s;
            bool up = ly + listH > H - StatusH * s - 8 * s;
            if (up) ly = fy - 9 * s - listH;
            float e = ArtworkTheme.Ease(Clamp01((float)(Now - _ddAt) / 0.16f));

            var st = g.Save();
            float shown = listH * e;
            g.SetClip(new RectangleF(fx - 4 * s, up ? ly + listH - shown : ly - 4 * s, fw + 8 * s, shown + 8 * s), CombineMode.Intersect);
            using (var b = new SolidBrush(Color.Black)) g.FillRectangle(b, fx - 3.5f * s, ly - 3.5f * s, fw + 7 * s, listH + 7 * s);
            using (var b = new SolidBrush(ArtworkTheme.Bg2)) g.FillRectangle(b, fx, ly, fw, listH);
            for (int r = 0; r < count; r++)
            {
                int vi = _ddFirst + r;
                float iy = ly + 4 * s + r * itemH;
                bool hot = _dropdownHoverIndex == vi, sel = vals[vi] == current;
                if (sel || hot)
                    using (var b = new SolidBrush(sel ? Color.FromArgb(255, 248, 202, 66) : OptPale)) g.FillRectangle(b, fx + 4 * s, iy, fw - 8 * s, itemH);
                string opt = set.Labels != null && vi < set.Labels.Length ? set.Labels[vi] : vals[vi];
                var optClip = g.Save();
                g.SetClip(new RectangleF(fx + 14 * s, iy, Math.Max(1, fw - 48 * s), itemH), CombineMode.Intersect);
                float opx = 19 * s, ow = WordWidth(opt, opx), oroom = fw - 60 * s; if (ow > oroom) { opx *= Math.Max(.6f, oroom / ow); ow = WordWidth(opt, opx); }
                PaintWord(g, opt, fx + 18 * s + ow / 2, iy + itemH / 2, opx, hot || sel ? OptInk : ArtworkTheme.Mix(OptInk, Color.White, .25f));
                g.Restore(optClip);
                if (sel)
                    using (var pen = new Pen(Color.Black, Math.Max(1.6f, 2 * s)))
                        g.DrawLines(pen, new[] { new PointF(fx + fw - 28 * s, iy + itemH / 2), new PointF(fx + fw - 23 * s, iy + itemH / 2 + 5 * s), new PointF(fx + fw - 14 * s, iy + itemH / 2 - 5 * s) });
                AddHit($"set:{idx}:opt:{vi}", fx, iy, fw, itemH);
            }
            if (vals.Length > MaxRows)
            {
                float trackH = count * itemH, thumbH = trackH * MaxRows / vals.Length;
                float thumbY = ly + 4 * s + (trackH - thumbH) * _ddFirst / (vals.Length - MaxRows);
                using var b = new SolidBrush(ArtworkTheme.Fade(ArtworkTheme.Text, 0.4f));
                g.FillRectangle(b, fx + fw - 5 * s, thumbY, 2 * s, thumbH);
            }
            g.Restore(st);
        }

        void PaintMods(Graphics g, int W, int H)
        {
            float s = _s, x = Gutter * s, cw = W - 2 * x;
            PaintSectionHead(g, "Mods");

            // (2026-12-20) One row of buttons where four cards were (their tags and lines said the titles again): BROWSE MODS
            // filled, the others outlined; the list gets the room. ADD MOD came up from the row of buttons under the list, which
            // is gone: REMOVE is the x on a mod's row, OPEN FOLDER a link over the list, REBUILD PLUGINS is on the Plugins page.
            {
                var st = PushReveal(g, 0);
                float by = ContentTop * s, bh = 38 * s, bx = x, px = 14 * s;
                var ids = ModActionIds;
                var labels = new[] { "Browse mods", "Add mod", "Check mods", "Plugins", "Share mods" };
                // (a narrow window: less room around the names, then smaller names)
                float gaps = (labels.Length * 10 + 2) * s, pad = 40 * s;
                float names = labels.Sum(l => ArtworkTheme.TextWidth(g, l, FB(px), 0));
                if (names + gaps + pad * labels.Length > cw) pad = Math.Max(18 * s, (cw - gaps - names) / labels.Length);
                if (names + gaps + pad * labels.Length > cw) { px = Math.Max(9 * s, px * (cw - gaps - pad * labels.Length) / names); }
                for (int i = 0; i < ids.Length && i < ModActionCount; i++)
                {
                    float bw = ArtworkTheme.TextWidth(g, labels[i], FB(px), 0) + pad;
                    bool keyHot = _keys && _sel == i;
                    bool enabled = ids[i] != "act:add" || !Busy;
                    ArtworkTheme.ButtonAnimated(g, labels[i], bx, by, bw, bh, s, i == 0, Hov(ids[i], enabled && (_hover == ids[i] || keyHot)), enabled, px, _alpha, press: Press(ids[i]));
                    if (enabled) AddHit(ids[i], bx, by, bw, bh);
                    bx += bw + (i == 0 ? 22 : 10) * s;
                }
                PopFade(g, st);
            }

            // List. _modScroll is a pixel offset in unscaled units; rows grow when they carry a description.
            float top = ModListTop;
            float view = ModListView;
            float content = 0;
            foreach (var line in _modLines) content += line.RowH;
            int maxScroll = (int)Math.Max(0, content - view);
            if (_modScroll > maxScroll) _modScroll = maxScroll;
            float typeX = x + cw - (SwitchW + 12) * s;
            {
                var st = PushReveal(g, 2);
                var hf = FB(13.5f * s);
                float sp = 0, hy = top - 42 * s, hh = 30 * s, hx = x;
                if (_mods.Count == 0)
                    ArtworkTheme.Label(g, "Installed", FB(16 * s, true), A(ArtworkTheme.Text), x, hy, hh, sp);
                else
                {
                    // (2026-12-20) Finding a mod in a long list: a search box (typing anywhere on the page goes to it) and
                    // ALL / ON / OFF / WARNINGS with their counts, where INSTALLED (n) was. BuildModLines keeps the rows that fit.
                    float fw = Math.Clamp(cw - 470 * s, 130 * s, 230 * s);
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
                        float w1 = ArtworkTheme.Label(g, ModShowNames[i], FB(13.5f * s, on), A(on ? ArtworkTheme.Text : ArtworkTheme.Mix(ArtworkTheme.Dim, ArtworkTheme.Text, te)), hx, hy, hh, sp);
                        float w2 = ArtworkTheme.Label(g, _modCounts[i].ToString(), hf, A(on ? ArtworkTheme.Muted : ArtworkTheme.Dim), hx + w1 + 6 * s, hy, hh, sp);
                        if (on) using (var b = new SolidBrush(A(ArtworkTheme.Accent))) g.FillRectangle(b, hx, hy + hh - 2 * s, w1 - sp, Math.Max(1, 2 * s));
                        AddHit(id, hx - 8 * s, hy, w1 + w2 + 22 * s, hh);
                        hx += w1 + w2 + 26 * s;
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

            if (_mods.Count == 0 && _modLines.Count == 0 && _modsChecked)
            {
                var st = PushReveal(g, 3);
                ArtworkTheme.Label(g, "No mods yet", FB(22 * s, true), A(ArtworkTheme.Text), x, top + 24 * s, 30 * s);
                ArtworkTheme.Label(g, "Find some with Browse mods above. New ones turn on by themselves.", FB(15 * s), A(ArtworkTheme.Muted), x, top + 58 * s, 22 * s);
                PopFade(g, st);
            }
            else if (_modLines.Count == 0 && _mods.Count > 0 && _modsChecked)
            {
                var st = PushReveal(g, 3);
                ArtworkTheme.Label(g, "No mods match", FB(15 * s), A(ArtworkTheme.Muted), x, top + 18 * s, 22 * s);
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
                var st = PushReveal(g, 3 + drawn);
                drawn++;
                string removeId = "modremove:" + i;
                bool over = _hover == id || _hover == removeId || _hover == "modtoggle:" + i || _hover == "modpick:dd:" + i;
                float e = ArtworkTheme.Ease(Math.Max(Hov(id, over), sel ? 1 : 0));
                float line0 = m.Child ? 40 * s : 0;
                RowBar(g, x + line0, ry + 5 * s, cw - line0, rowH - 7 * s, over || (sel && _keys), (SwitchW + 40) * s, e, m.Enabled || m.Mixed || over ? null : ArtworkTheme.Mix(Slate, Pale, .3f));
                using var onRow = new Scheme(ArtworkTheme, Slate, Color.White, Slate);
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
                        // no picture: a tile with a small landscape
                        float py = ry + (rowH - thumb) / 2;
                        using (var tile = ArtworkTheme.RoundRect(tx, py, thumb, thumb, 3 * s))
                        using (var b = new SolidBrush(A(ArtworkTheme.Fade(ArtworkTheme.Text, 0.1f)))) g.FillPath(b, tile);
                        using (var sun = new SolidBrush(A(ArtworkTheme.Dim))) g.FillEllipse(sun, tx + 6 * s, py + 6 * s, 4 * s, 4 * s);
                        using (var pen = new Pen(A(ArtworkTheme.Dim), Math.Max(1.2f, 1.5f * s)))
                            g.DrawLines(pen, new[] { new PointF(tx + 5 * s, py + 18 * s), new PointF(tx + 10 * s, py + 13 * s), new PointF(tx + 12.5f * s, py + 15.5f * s), new PointF(tx + 16 * s, py + 11 * s), new PointF(tx + 20 * s, py + 16 * s) });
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
                var titleFont = FB(15 * s, true);
                float titleW = Math.Min(textW, g.MeasureString(m.Title, titleFont).Width + 6 * s);
                ArtworkTheme.DrawText(g, m.Title, titleFont, A(m.Enabled || m.Mixed ? ArtworkTheme.Text : ArtworkTheme.Muted), tx, ry, titleW, rowH);
                float bx = tx + titleW + 14 * s;
                string meta = !string.IsNullOrEmpty(m.Sub) ? m.Sub : m.Meta;
                if (!string.IsNullOrEmpty(meta) && bx < limit - 40 * s)
                {
                    var mf = FB(13 * s);
                    float mw = Math.Min(limit - bx, ArtworkTheme.TextWidth(g, meta, mf) + 4 * s);
                    var mc = g.Save();
                    g.SetClip(new RectangleF(bx, ry, Math.Max(1, mw), rowH), CombineMode.Intersect);
                    ArtworkTheme.Label(g, meta, mf, A(ArtworkTheme.Muted), bx, ry, rowH);
                    g.Restore(mc);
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
                float trackX = x + cw + 16 * s;
                float trackH = view * s;
                float thumbH = Math.Max(28 * s, trackH * trackH / Math.Max(trackH, content * s));
                float thumbY = top + (trackH - thumbH) * _modScroll / maxScroll;
                _modTrackTop = top;
                _modTrackH = trackH;
                _modThumbH = thumbH;
                _modMaxScroll = maxScroll;
                using (var b = new SolidBrush(White(28))) g.FillRectangle(b, trackX, top, 3 * s, trackH);
                using (var b = new SolidBrush(ArtworkTheme.Accent)) g.FillRectangle(b, trackX, thumbY, 3 * s, thumbH);
                AddHit("modscroll", trackX - 10 * s, top, 24 * s, trackH);
            }
            else
                _modMaxScroll = 0;

        }

        void PaintModPickDropdown(Graphics g, int H, ModLine line, float fx, float fy, float fw, float fh)
        {
            float s = _s;
            var vals = line.Variants;
            if (vals == null || vals.Length == 0) return;
            const int MaxRows = 8;
            int count = Math.Min(vals.Length, MaxRows);
            int current = Math.Clamp(line.Active, 0, vals.Length - 1);
            if (_ddFirst < 0) _ddFirst = Math.Max(0, current - MaxRows / 2);
            if (_dropdownHoverIndex >= 0 && _dropdownHoverIndex < _ddFirst) _ddFirst = _dropdownHoverIndex;
            if (_dropdownHoverIndex >= _ddFirst + MaxRows) _ddFirst = _dropdownHoverIndex - MaxRows + 1;
            _ddFirst = Math.Clamp(_ddFirst, 0, Math.Max(0, vals.Length - MaxRows));

            float itemH = 34 * s, listH = count * itemH + 8 * s;
            float ly = fy + fh + 6 * s;
            bool up = ly + listH > H - StatusH * s - 8 * s;
            if (up) ly = fy - 6 * s - listH;
            float e = ArtworkTheme.Ease(Clamp01((float)(Now - _ddAt) / 0.25f));

            var st = g.Save();
            float shown = listH * e;
            g.SetClip(new RectangleF(fx - 2 * s, up ? ly + listH - shown : ly, fw + 4 * s, shown + 2 * s), CombineMode.Intersect);
            using (var p = ArtworkTheme.RoundRect(fx, ly, fw, listH, ArtworkTheme.PanelRadius * s))
            {
                using (var b = new SolidBrush(ArtworkTheme.Bg2)) g.FillPath(b, p);
                using (var pen = new Pen(White(60), Math.Max(1, s))) g.DrawPath(pen, p);
            }
            for (int r = 0; r < count; r++)
            {
                int vi = _ddFirst + r;
                float iy = ly + 4 * s + r * itemH;
                bool hot = _dropdownHoverIndex == vi, sel = vi == current;
                if (hot)
                    RowWash(g, fx + 1, iy, fw - 2, itemH, 1, 0.1f);
                string opt = vals[vi] ?? "";
                var optClip = g.Save();
                g.SetClip(new RectangleF(fx + 14 * s, iy, Math.Max(1, fw - 48 * s), itemH), CombineMode.Intersect);
                ArtworkTheme.Label(g, opt, FB(13 * s), hot || sel ? ArtworkTheme.Text : ArtworkTheme.Muted, fx + 20 * s, iy, itemH, 0);
                g.Restore(optClip);
                if (sel) PaintTick(g, fx + fw - 22 * s, iy + itemH / 2);
                AddHit($"modpick:opt:{vi}", fx, iy, fw, itemH);
            }
            if (vals.Length > MaxRows)
            {
                float trackH = count * itemH, thumbH = trackH * MaxRows / vals.Length;
                float thumbY = ly + 4 * s + (trackH - thumbH) * _ddFirst / (vals.Length - MaxRows);
                using var b = new SolidBrush(ArtworkTheme.Accent);
                g.FillRectangle(b, fx + fw - 5 * s, thumbY, 2 * s, thumbH);
            }
            g.Restore(st);
        }

        void PaintSetupModding(Graphics g, int W, int H)
        {
            float s = _s, x = Gutter * s, cw = W - 2 * x;
            PaintSectionHead(g, "Plugins", sub: true);

            {
                var st = PushReveal(g, 0);
                ArtworkTheme.DrawWrapped(g, "Plugins that some movesets and new fighters need.",
                    FB(16 * s), A(ArtworkTheme.Muted), x - 2 * s, ContentTop * s - 14 * s, cw, 52 * s);
                PopFade(g, st);
            }

            var items = _stdPlugins.Where(p => p.Status == "runs").ToArray();
            float listY = ContentTop * s + 28 * s, rowH = 40 * s;
            {
                var st = PushReveal(g, 1);
                HLine(g, x, x + cw, listY);
                for (int i = 0; i < items.Length; i++)
                {
                    float ry = listY + i * rowH;
                    string label = items[i].Name.Replace(".nro", "") + "   " + items[i].Version;
                    bool custom = items[i].Source == "custom";
                    if (custom) Badge(g, "Custom", x, ry + (rowH - 20 * s) / 2, Color.FromArgb(255, 34, 197, 94), ArtworkTheme.Bg);
                    else if (items[i].Fetched) Badge(g, "Fetched", x, ry + (rowH - 20 * s) / 2, ArtworkTheme.Text, ArtworkTheme.Bg);
                    else Badge(g, "Missing", x, ry + (rowH - 20 * s) / 2, Color.Empty, ArtworkTheme.Muted, outline: true);
                    ArtworkTheme.Label(g, label, FB(15 * s), A(items[i].Fetched || custom ? ArtworkTheme.Text : ArtworkTheme.Muted), x + 104 * s, ry, rowH);
                    HLine(g, x, x + cw, ry + rowH);
                }
                PopFade(g, st);
            }

            float barY = listY + items.Length * rowH + 34 * s;
            {
                var st = PushReveal(g, 2);
                var f = FB(14 * s);
                ArtworkTheme.Label(g, string.IsNullOrEmpty(_setupStep) ? "Progress" : _setupStep, f, A(ArtworkTheme.Muted), x, barY - 24 * s, 18 * s);
                ArtworkTheme.Label(g, $"{_setupProgress}%", FB(14 * s, true), A(ArtworkTheme.Text), 0, barY - 24 * s, 18 * s, 0, StringAlignment.Far, x + cw);
                DrawBar(g, x, barY, cw, 8 * s, _setupProgress / 100f, ArtworkTheme.Accent);
                PopFade(g, st);
            }

            float logY = barY + 26 * s, logH = H - 122 * s - logY;
            if (logH > 30 * s)
            {
                var st = PushReveal(g, 3);
                ArtworkTheme.Card(g, x, logY, cw, logH, s, _alpha);
                float lh = 16 * s;
                var lines = _setupLog.Split('\n').Where(l => !string.IsNullOrWhiteSpace(l)).ToArray();
                int n = Math.Max(0, (int)((logH - 20 * s) / lh));
                var shown = lines.Skip(Math.Max(0, lines.Length - n)).ToArray();
                if (shown.Length == 0)
                    ArtworkTheme.Label(g, "The log shows up here", FB(13.5f * s), A(ArtworkTheme.Dim), x + 14 * s, logY + 10 * s, lh);
                for (int i = 0; i < shown.Length; i++)
                    ArtworkTheme.DrawText(g, shown[i], FM(12 * s), A(ArtworkTheme.Dim), x + 14 * s, logY + 10 * s + i * lh, cw - 28 * s, lh);
                PopFade(g, st);
            }

            {
                var st = PushReveal(g, 4);
                float bx = x, by = H - 100 * s, bh = 42 * s;
                var f = FB(14 * s, true);
                string a = "Download missing", b = "Download again", cbtn = "Add plugins", d = "Rebuild plugins";
                float wa = ArtworkTheme.TextWidth(g, a, f) + 52 * s;
                float wb = ArtworkTheme.TextWidth(g, b, f) + 52 * s;
                float wc = ArtworkTheme.TextWidth(g, cbtn, f) + 52 * s;
                float wd = ArtworkTheme.TextWidth(g, d, f) + 52 * s;
                bool busy = _setupModding;
                ArtworkTheme.ButtonAnimated(g, a, bx, by, wa, bh, s, true, Hov("setup_start", _hover == "setup_start"), !busy, 14 * s, _alpha, press: Press("setup_start"));
                if (!busy) AddHit("setup_start", bx, by, wa, bh);
                ArtworkTheme.ButtonAnimated(g, b, bx + wa + 12 * s, by, wb, bh, s, false, Hov("setup_again", _hover == "setup_again"), !busy, 14 * s, _alpha, press: Press("setup_again"));
                if (!busy) AddHit("setup_again", bx + wa + 12 * s, by, wb, bh);
                float xc = bx + wa + 12 * s + wb + 12 * s;
                ArtworkTheme.ButtonAnimated(g, cbtn, xc, by, wc, bh, s, false, Hov("setup_add", _hover == "setup_add"), !busy, 14 * s, _alpha, press: Press("setup_add"));
                if (!busy) AddHit("setup_add", xc, by, wc, bh);
                // (2026-12-20: from under the Mods list; it rebuilds the plugins that mods bring. Left out when the window is too narrow for it)
                float xd = xc + wc + 12 * s;
                bool canRebuild = !busy && !Busy;
                if (xd + wd <= x + cw)
                {
                    ArtworkTheme.ButtonAnimated(g, d, xd, by, wd, bh, s, false, Hov("act:rebuild", canRebuild && _hover == "act:rebuild"), canRebuild, 14 * s, _alpha, press: Press("act:rebuild"));
                    if (canRebuild) AddHit("act:rebuild", xd, by, wd, bh);
                }
                PopFade(g, st);
            }
        }

        void PaintSharePrompt(Graphics g, int W, int H)
        {
            float s = _s, e = ArtworkTheme.Ease(Clamp01((float)(Now - _sharePromptAt) / 0.4f));
            using (var b = new SolidBrush(Color.FromArgb((int)(170 * e), 0, 0, 0))) g.FillRectangle(b, 0, 0, W, H);
            AddHit("share_prompt:block", 0, 0, W, H);
            var st = PushFade(g, e, 24 * s);
            string body = "Send your mods to a friend as a code or a file, or install a friend's. The mods download from GameBanana.";
            float mw = 700 * s, bodyH = BodyHeight(g, body, FB(15 * s), mw);
            // (2026-12-20) two rows, each a code (one line of text to paste in a chat) or a file: yours out, a friend's in
            float rowH = 54 * s;
            float mh = Math.Min(H - 40 * s, PromptHeight(bodyH, H) + 2 * rowH), mx = (W - mw) / 2, my = (H - mh) / 2;
            PaintPrompt(g, "Share mods", mx, my, mw, mh);
            float pad = 32 * s;
            ArtworkTheme.DrawWrapped(g, body, FB(15 * s), A(ArtworkTheme.Muted), mx + pad - 2 * s, my + 84 * s, mw - pad * 2, bodyH + 4 * s);
            float bh = 40 * s, gap = 12 * s, ry = my + 84 * s + bodyH + 22 * s, colX = mx + pad + 210 * s, wBtn = 160 * s;
            var rows = new[] { ("Your mods", "share_prompt:copy", "Copy code", "share_prompt:share", "Save file"), ("A friend's mods", "share_prompt:paste", "Paste code", "share_prompt:install", "Open file") };
            foreach (var (name, codeId, codeText, fileId, fileText) in rows)
            {
                ArtworkTheme.Label(g, name, FB(15 * s, true), A(ArtworkTheme.Text), mx + pad, ry, bh, 0);
                ArtworkTheme.ButtonAnimated(g, codeText, colX, ry, wBtn, bh, s, true, Hov(codeId, _hover == codeId), true, 12 * s, _alpha, press: Press(codeId));
                AddHit(codeId, colX, ry, wBtn, bh);
                ArtworkTheme.ButtonAnimated(g, fileText, colX + wBtn + gap, ry, wBtn, bh, s, false, Hov(fileId, _hover == fileId), true, 12 * s, _alpha, press: Press(fileId));
                AddHit(fileId, colX + wBtn + gap, ry, wBtn, bh);
                ry += rowH;
            }
            float wCancel = 120 * s, xCancel = mx + mw - pad - wCancel, by = my + mh - bh - 26 * s;
            ArtworkTheme.ButtonAnimated(g, "Close", xCancel, by, wCancel, bh, s, false, Hov("share_prompt:cancel", _hover == "share_prompt:cancel"), true, 12 * s, _alpha, press: Press("share_prompt:cancel"));
            AddHit("share_prompt:cancel", xCancel, by, wCancel, bh);
            PopFade(g, st);
        }

        void PaintCheckModsPrompt(Graphics g, int W, int H)
        {
            float s = _s, e = ArtworkTheme.Ease(Clamp01((float)(Now - _checkModsPromptAt) / 0.4f));
            using (var b = new SolidBrush(Color.FromArgb((int)(170 * e), 0, 0, 0))) g.FillRectangle(b, 0, 0, W, H);
            AddHit("check_prompt:block", 0, 0, W, H);
            var st = PushFade(g, e, 24 * s);
            float mw = 720 * s, bodyH = BodyHeight(g, _checkModsText, FB(13.5f * s), mw);
            float mh = PromptHeight(bodyH, H), mx = (W - mw) / 2, my = (H - mh) / 2;
            PaintPrompt(g, "Check mods", mx, my, mw, mh);
            float pad = 32 * s;
            ArtworkTheme.DrawWrapped(g, _checkModsText, FB(13.5f * s), A(ArtworkTheme.Muted), mx + pad - 2 * s, my + 84 * s, mw - pad * 2, mh - 84 * s - 32 * s - 46 * s - 28 * s);
            float bh = 46 * s, by = my + mh - bh - 28 * s, gap = 12 * s;
            bool hasUpdates = _checkModsUpdates.Count > 0;
            float wClose = 130 * s, wInstall = 190 * s;
            float xClose, xInstall = 0;
            if (hasUpdates)
            {
                xInstall = mx + mw - pad - wInstall;
                xClose = xInstall - gap - wClose;
            }
            else
            {
                xClose = mx + mw - pad - wClose;
            }
            ArtworkTheme.ButtonAnimated(g, "Close", xClose, by, wClose, bh, s, false, Hov("check_prompt:close", _hover == "check_prompt:close"), true, 13 * s, _alpha, press: Press("check_prompt:close"));
            AddHit("check_prompt:close", xClose, by, wClose, bh);
            if (hasUpdates)
            {
                ArtworkTheme.ButtonAnimated(g, "Install updates", xInstall, by, wInstall, bh, s, true, Hov("check_prompt:install", _hover == "check_prompt:install"), true, 12 * s, _alpha, press: Press("check_prompt:install"));
                AddHit("check_prompt:install", xInstall, by, wInstall, bh);
            }
            PopFade(g, st);
        }

        void DrawBar(Graphics g, float x, float y, float w, float h, float frac, Color fill)
        {
            using (var p = ArtworkTheme.RoundRect(x, y, w, h, h * 0.5f))
            using (var b = new SolidBrush(A(White(26))))
                g.FillPath(b, p);
            frac = Clamp01(frac);
            if (frac <= 0) return;
            using (var p = ArtworkTheme.RoundRect(x, y, Math.Max(h, w * frac), h, h * 0.5f))
            using (var b = new SolidBrush(A(fill)))
                g.FillPath(b, p);
        }
}
