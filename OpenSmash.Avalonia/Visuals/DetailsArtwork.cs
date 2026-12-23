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
