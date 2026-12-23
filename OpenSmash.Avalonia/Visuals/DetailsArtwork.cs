// Original Windows drawing layouts, now maintained in the shared launcher.
using System.Drawing;
using OpenSmash.Launcher;
namespace OpenSmash.Visuals;
public sealed partial class ClassicSurface
{
        float _settingsScrollScale;   // (the scale _settingsScroll was measured at)
        void PaintSettings(Graphics g, int W, int H)
        {
            float s = _s, navX = Gutter * s, navW = W - 2 * navX;
            float x = SettingsPageX(navX, navW), cw = navX + navW - x;   // (the page, right of the list of tabs)
            _bandPage = "Settings"; PaintSectionHead(g, _settingsTabs.Length == 0 ? "" : TabLabel(Math.Clamp(_settingsTab, 0, _settingsTabs.Length - 1))); _bandPage = "";
            // (the rows grow and shrink with the window: a resize keeps the list where it was, and its scroll bar with it)
            if (_settingsScrollScale > 0 && _settingsScrollScale != s) _settingsScroll *= s / _settingsScrollScale;
            _settingsScrollScale = s;

            var vis = GetVisibleSettings();
            float headerH = 0;
            int tab = _settingsTabs.Length == 0 ? 0 : Math.Clamp(_settingsTab, 0, _settingsTabs.Length - 1);
            _settingsTab = tab;
            int pageStart = SectionStart(tab);
            int pageCount = tab < _settingsTabs.Length ? _settingsTabs[tab].SettingKeys.Count(SettingVisible) : 0;
            if (pageCount > 0 && (_sel < pageStart || _sel >= pageStart + pageCount)) _sel = pageStart;
            Font valueFont = FB(15 * s);
            // (A window narrower than 16:9 - Windows Snap's halves: the scale comes from the height, so a long name ran under
            // its control. The controls give up width, down to 42% of the page, until the longest name fits beside them; a name
            // that still does not fit shrinks, then takes two lines (FitName). Same in OpenSmash.Launcher's LauncherForm.Paint.cs.)
            Font nameFont = FB(19 * s, true);
            float nameGap = 40 * s, longestName = 0, ctlW = 250 * s;
            foreach (var set in vis.Skip(pageStart).Take(pageCount))
                if (!string.IsNullOrEmpty(set.Label)) longestName = Math.Max(longestName, ArtworkTheme.TextWidth(g, set.Label, nameFont));
            if (cw - nameGap - 28 * s - ctlW < longestName)
                ctlW = Math.Max(Math.Min(ctlW, cw * 0.42f), cw - nameGap - 28 * s - longestName);
            float inset = 14 * s, ctlX = x + cw - ctlW - inset, ctlH = 32 * s;

            // Each row's name, with its help line under it where it has one. The rows of a page are one height: 66, or what the
            // tallest needs when a narrow window wraps its help line.
            Font helpFont = FB(14.5f * s);
            float textRoom = ctlX - nameGap - x - 14 * s, nameH = 24 * s, helpGap = 3 * s, rowH = 60 * s;
            var rowText = new (string[] Lines, Font Font, float Width, float HelpH)[vis.Length];
            for (int i = pageStart; i < pageStart + pageCount && i < vis.Length; i++)
            {
                var set = vis[i];
                var (lines, font, _, width) = FitName(g, set.Label, nameFont, 0, textRoom);
                string help = "";   // (in the bar along the bottom: PaintHelpBar)
                float helpH = 0;
                if (!string.IsNullOrEmpty(help))
                {
                    using var sf = new StringFormat { Trimming = StringTrimming.EllipsisWord, FormatFlags = StringFormatFlags.LineLimit };
                    helpH = MathF.Ceiling(g.MeasureString(help, helpFont, (int)Math.Max(1, textRoom), sf).Height);
                }
                rowText[i] = (lines, font, width, helpH);
                rowH = Math.Max(rowH, lines.Length * nameH + (helpH > 0 ? helpGap + helpH : 0) + 20 * s);
            }
            _settingsRowH = rowH;
            _settingRowRects.Clear();
            bool rowHover = _hover.StartsWith("set:") || _hover.StartsWith("vol:");

            var rowTops = new float[vis.Length];
            var rowHeads = new string[vis.Length];   // (the section heading over a row, null: none)
            var rowHeadH = new float[vis.Length];
            float headH = 46 * s;
            float content = headerH;
            int cursor = pageStart;
            if (tab < _settingsTabs.Length)
            {
                // (a section's name over its first listed row - SettingCatalog.Headings: the rows a choice hides - Online
                // mode's - take their heading with them only when the whole section is hidden)
                string[] heads = SettingCatalog.Headings(vis.Skip(pageStart).Take(pageCount).Select(v => v.Key).ToArray());
                foreach (var key in _settingsTabs[tab].SettingKeys)
                {
                    if (cursor >= vis.Length || vis[cursor].Key != key) continue;
                    if (cursor - pageStart < heads.Length && heads[cursor - pageStart] != "")
                    {
                        rowHeads[cursor] = heads[cursor - pageStart];
                        rowHeadH[cursor] = content == headerH ? headH - 8 * s : headH;   // (the first sits closer to the page's name)
                        content += rowHeadH[cursor];
                    }
                    rowTops[cursor] = content;
                    content += rowH;
                    cursor++;
                }
            }
            _sectionTop = new[] { 0f };
            _rowTop = rowTops;
            _rowHeadH = rowHeadH;

            float navTop = ContentTop * s;
            float listTop = PaintSettingsTitle(g, tab < _settingsTabs.Length ? TabLabel(tab) : "", x, cw, navTop);
            float listBottom = H - StatusH * s - 8 * s;
            float viewH = Math.Max(rowH, listBottom - listTop);
            _settingsViewTop = listTop;
            _settingsViewH = viewH;
            _settingsMaxScroll = content > viewH ? content + 12 * s - viewH : 0;   // (rows that just fit need no scrollbar)
            if (_settingsScroll > _settingsMaxScroll) _settingsScroll = _settingsMaxScroll;

            PaintSettingsNav(g, navX, navW, tab, navTop, listBottom - 8 * s);   // (SettingsTabStrip.cs)

            if (tab < _settingsTabs.Length && string.Equals(_settingsTabs[tab].Name, "Storage", StringComparison.OrdinalIgnoreCase))
            {
                _settingsMaxScroll = 0;
                _settingsScroll = 0;
                if (_storageText.Length == 0 && !_storageBusy) Avalonia.Threading.Dispatcher.UIThread.Post(() => _ = StorageStatusAsync());
                PaintStorageSettings(g, W, H, x, cw, listTop + 20 * s, viewH - 20 * s);
                return;
            }
            if (tab < _settingsTabs.Length && string.Equals(_settingsTabs[tab].Name, "Update", StringComparison.OrdinalIgnoreCase))
            {
                _settingsMaxScroll = 0;
                _settingsScroll = 0;
                PaintUpdateSettings(g, W, H, x, cw, listTop + 20 * s, viewH - 20 * s);
                return;
            }

            _volTrackValid = false;
            var clip = g.Save();
            g.SetClip(new RectangleF(x - 12 * s, listTop - 10 * s, cw + 24 * s, viewH + 10 * s));
            int openIdx = -1;
            cursor = pageStart;
            if (tab < _settingsTabs.Length)
            {
                foreach (var key in _settingsTabs[tab].SettingKeys)
                {
                    if (cursor >= vis.Length || vis[cursor].Key != key) continue;
                    var set = vis[cursor];
                    int idx = Array.IndexOf(_settings, set);
                    int i = cursor;
                    cursor++;
                    string id = $"set:{idx}";
                    bool isOpen = _openDropdownKey == set.Key;
                    if (isOpen) openIdx = i;
                    bool enabled = SettingOn(set);
                    bool on = enabled && (_hover == id || _hover == id + ":dd" || _hover == "vol:" + set.Key || isOpen || (!rowHover && _openDropdownKey == null && _sel == i));
                    if (on) _help = OpenSmash.Launcher.UiLocale.Text(SettingHelp(set.Key)) is { Length: > 0 } h ? h : "";
                    float e = ArtworkTheme.Ease(Hov(id, on));
                    float ry = listTop + (rowTops[i] - _settingsScroll), rh = rowH;
                    bool inView = ry + rh > listTop && ry < listTop + viewH;
                    var st = PushReveal(g, i + 1);

                    if (rowHeads[i] != null)   // (small and muted: a label for the rows under it, not a title; no hit, no highlight)
                        ArtworkTheme.Label(g, rowHeads[i], FB(14 * s, true), A(ArtworkTheme.Muted), x + 2 * s, ry - 28 * s, 26 * s);
                    // the row: dark with its name, a slanted cut, and a pale end with its value; the selected one in the
                    // page's colour with a yellow and orange frame
                    float bh = rh - 9 * s, cut = 22 * s, split = ctlX - nameGap + 30 * s;
                    using var white = new Scheme(ArtworkTheme, Slate, Color.White, Slate);
                    if (on) SelectFrame(g, x, ry, cw, bh);
                    else using (var b = new SolidBrush(A(SlateEdge))) g.FillRectangle(b, x - 1.5f * s, ry - 1.5f * s, cw + 3 * s, bh + 3 * s);
                    using (var b = new SolidBrush(A(on ? Color.White : Pale))) g.FillRectangle(b, x, ry, cw, bh);
                    Color dark = !enabled ? ArtworkTheme.Mix(Slate, Pale, .35f) : on ? ArtworkTheme.Accent : Slate;
                    using (var lp = PolyPath((x, ry), (split, ry), (split - cut, ry + bh), (x, ry + bh)))
                    {
                        using (var b = new SolidBrush(A(dark))) g.FillPath(b, lp);
                        var hs = g.Save(); g.SetClip(lp, CombineMode.Intersect); Hatch(g, x, ry, split - x, bh, .06f); g.Restore(hs);
                    }
                    rh = bh;

                    var (names, nf, nw, helpH) = rowText[i];
                    float textH = names.Length * nameH + (helpH > 0 ? helpGap + helpH : 0), ny = ry + (rh - textH) / 2;
                    for (int li = 0; li < names.Length; li++)
                        ArtworkTheme.Label(g, names[li], nf, A(ArtworkTheme.Fade(Color.White, enabled ? 1 : .55f)), x + 20 * s, ny + li * nameH, nameH);
                    if (helpH > 0)   // (a paragraph starts a sixth of its size in: back to the name's edge)
                        ArtworkTheme.DrawWrapped(g, SettingHelp(set.Key), helpFont, A(enabled ? ArtworkTheme.Mix(ArtworkTheme.Muted, ArtworkTheme.Text, .5f) : ArtworkTheme.Dim), x - helpFont.Size / 6, ny + names.Length * nameH + helpGap, textRoom, helpH + 2 * s);
                    if (inView) _settingRowRects.Add((set.Key, new RectangleF(x + 20 * s, ny, nw, names.Length * nameH), new RectangleF(ctlX, ry + (rh - ctlH) / 2, ctlW, ctlH)));

                    float cy = ry + (rh - ctlH) / 2;
                    string val = ShownValue(set);
                    if (set.Text && inView)
                        _editRects[set.Key] = new Rectangle((int)ctlX, (int)cy, (int)ctlW, (int)ctlH);
                    if (set.Action != null)
                    {
                        SettingsButton(g, val, ctlX, cy, ctlW, ctlH, false, Hov(id + ":dd", enabled && _hover == id + ":dd"), enabled, 15 * s, Press(id + ":dd"));
                    }
                    else if (set.Slider)
                    {
                        if (inView) PaintVolume(g, ctlX, cy, ctlW, ctlH);
                    }
                    else if (IsSwitch(set))   // (an On / Off row: a switch, flipped by a click, instead of a list of two)
                        PaintPills(g, ["Off", "On"], _iniValues.GetValueOrDefault(set.Key, set.Values[0]) == set.Values[0] ? 1 : 0, ctlX, cy, ctlW, ctlH, enabled);
                    else if (!set.Text) PaintPill(g, val, ctlX, cy, ctlW, ctlH, true, enabled, arrow: true);
                    else
                    {
                        using var field = new Scheme(ArtworkTheme, Color.White, Color.FromArgb(255, 22, 27, 32), Slate);
                        float fh = Hov(id + ":dd", enabled && (_hover == id + ":dd" || isOpen));
                        bool editing = set.Text && _editingKey == set.Key;
                        SettingsBox(g, ctlX, cy, ctlW, ctlH, fh, isOpen || editing, enabled);
                        bool hint = set.Text && string.IsNullOrEmpty(_iniValues.GetValueOrDefault(set.Key, ""));
                        if (!editing)
                        {
                            var (vf, shown) = FitNav(g, val, 16 * s, ctlW - (set.Text ? 32 : 56) * s, false);
                            ArtworkTheme.Label(g, shown, vf, A(!enabled ? ArtworkTheme.Dim : hint ? ArtworkTheme.Muted : ArtworkTheme.Text), ctlX + 16 * s, cy, ctlH);
                        }
                        if (!set.Text)
                        {
                            float chx = ctlX + ctlW - 22 * s, chy = cy + ctlH / 2, ca = 5 * s, dir = isOpen ? -1 : 1;
                            using (var pen = new Pen(A(!enabled ? ArtworkTheme.Dim : isOpen ? ArtworkTheme.Accent : ArtworkTheme.Text), Math.Max(1.2f, 1.6f * s)))
                                g.DrawLines(pen, new[] { new PointF(chx - ca, chy - ca * 0.5f * dir), new PointF(chx, chy + ca * 0.5f * dir), new PointF(chx + ca, chy - ca * 0.5f * dir) });
                        }
                    }
                    if (enabled && inView)
                    {
                        AddHit(id, x, Math.Max(ry, listTop), cw, Math.Min(ry + rh, listTop + viewH) - Math.Max(ry, listTop));
                        // (a control half under the list's bottom edge: only its visible part, not the status bar under it)
                        float hitY = Math.Max(cy, listTop), hitH = Math.Min(cy + ctlH, listTop + viewH) - hitY;
                        if (hitH > 0) AddHit(set.Slider ? "vol:" + set.Key : id + ":dd", ctlX, hitY, ctlW, hitH);
                    }
                    PopFade(g, st);
                }
            }
            g.Restore(clip);

            if (_settingsMaxScroll > 0)
            {
                float trackX = x + cw + 20 * s;
                float thumbH = Math.Max(28 * s, viewH * viewH / content);
                float thumbY = listTop + (viewH - thumbH) * (_settingsScroll / _settingsMaxScroll);
                _settingsTrackTop = listTop;
                _settingsTrackH = viewH;
                _settingsThumbH = thumbH;
                using (var p = ArtworkTheme.RoundRect(trackX, thumbY, 4 * s, thumbH, 2 * s))
                using (var b = new SolidBrush(ArtworkTheme.Fade(ArtworkTheme.Text, 0.4f))) g.FillPath(b, p);
                AddHit("setscroll", trackX - 10 * s, listTop, 24 * s, viewH);
            }


            // (the text box follows its field when the window is resized while it is open, as LauncherForm.Paint.cs; after
            // this frame: a control's size cannot change during the render pass)
            if (_editingKey != null && _settingEdit.IsVisible && _editRects.TryGetValue(_editingKey, out var editAt) && editAt != _editFitted)
            {
                string key = _editingKey;
                Avalonia.Threading.Dispatcher.UIThread.Post(() => { if (_editingKey == key) FitSettingEdit(editAt); });
            }

            if (openIdx >= 0)
            {
                float ry = listTop + (rowTops[openIdx] - _settingsScroll);
                PaintDropdown(g, W, H, vis[openIdx], Array.IndexOf(_settings, vis[openIdx]), ctlX, ry + (rowH - ctlH) / 2, ctlW, ctlH);
            }
        }

        // A row's name in the room left of its control: as it is when it fits (always at 16:9), else smaller, down to 70%,
        // then on two lines at 70% (split between words where the longer line is shortest), each ending in "…" if it
        // still does not fit. (Same in OpenSmash.Launcher's LauncherForm.Paint.cs.)
        (string[] Lines, Font Font, float Spacing, float Width) FitName(Graphics g, string name, Font font, float spacing, float room)
        {
            float w = ArtworkTheme.TextWidth(g, name, font, spacing);
            if (w <= room) return (new[] { name }, font, spacing, w);
            float k = Math.Max(0.7f, MathF.Floor(room / w * 20) / 20);   // (in 5% steps: a few cached fonts, not one per pixel)
            Font small = FB(font.Size * k, true); float sp = spacing * k;
            if ((w = ArtworkTheme.TextWidth(g, name, small, sp)) <= room) return (new[] { name }, small, sp, w);
            string shown = OpenSmash.Launcher.UiLocale.Text(name);
            string[] words = shown.Split(' ', StringSplitOptions.RemoveEmptyEntries);
            string[] lines = { shown };
            float best = float.MaxValue;
            for (int i = 1; i < words.Length; i++)
            {
                string a = string.Join(' ', words[..i]), b = string.Join(' ', words[i..]);
                float m = Math.Max(ArtworkTheme.TextWidth(g, a, small, sp, localize: false), ArtworkTheme.TextWidth(g, b, small, sp, localize: false));
                if (m < best) { best = m; lines = new[] { a, b }; }
            }
            lines = lines.Select(l => FitValue(g, l, small, sp, room)).ToArray();
            return (lines, small, sp, lines.Max(l => ArtworkTheme.TextWidth(g, l, small, sp, localize: false)));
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

        void PaintVolume(Graphics g, float ctlX, float cy, float ctlW, float ctlH)
        {
            float s = _s;
            int vol = 100;
            int.TryParse(_iniValues.GetValueOrDefault("volume", "100"), out vol);
            vol = Math.Clamp(vol, 0, 100);
            float pad = 8 * s, labelW = 36 * s;
            float trackX = ctlX + pad;
            float trackW = Math.Max(20 * s, ctlW - pad - labelW - 8 * s);
            float trackH = Math.Max(3 * s, 4 * s);
            float mid = cy + ctlH / 2;
            _volTrackX = trackX;
            _volTrackW = trackW;
            _volTrackY = cy;
            _volTrackH = ctlH;
            _volTrackValid = true;
            using (var b = new SolidBrush(A(ArtworkTheme.Fade(ArtworkTheme.Text, 0.25f)))) g.FillRectangle(b, trackX, mid - trackH / 2, trackW, trackH);
            using (var b = new SolidBrush(A(ArtworkTheme.Accent))) g.FillRectangle(b, trackX, mid - trackH / 2, trackW * vol / 100f, trackH);
            float r = 7 * s, tx = trackX + trackW * vol / 100f;
            using (var b = new SolidBrush(A(ArtworkTheme.Text))) g.FillEllipse(b, tx - r, mid - r, r * 2, r * 2);
            ArtworkTheme.Label(g, vol.ToString(), FB(15 * s), A(ArtworkTheme.Text), ctlX + ctlW - labelW, cy, ctlH, 0, StringAlignment.Far, labelW);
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
                    want = Math.Max(want, ArtworkTheme.TextWidth(g, opt, FB(15 * s)) + 60 * s);
                }
                float wide = Math.Min(want, fx + fw - SettingsPageX(Gutter * s, W - 2 * Gutter * s));
                if (wide > fw) { fx += fw - wide; fw = wide; }
            }
            if (_ddFirst < 0) _ddFirst = Math.Max(0, Array.IndexOf(vals, current) - MaxRows / 2);
            if (_dropdownHoverIndex >= 0 && _dropdownHoverIndex < _ddFirst) _ddFirst = _dropdownHoverIndex;
            if (_dropdownHoverIndex >= _ddFirst + MaxRows) _ddFirst = _dropdownHoverIndex - MaxRows + 1;
            _ddFirst = Math.Clamp(_ddFirst, 0, Math.Max(0, vals.Length - MaxRows));

            float itemH = 36 * s, listH = count * itemH + 8 * s;
            float ly = fy + fh + 6 * s;
            bool up = ly + listH > H - StatusH * s - 8 * s;
            if (up) ly = fy - 6 * s - listH;
            float e = ArtworkTheme.Ease(Clamp01((float)(Now - _ddAt) / 0.25f));

            var st = g.Save();
            float shown = listH * e;
            g.SetClip(new RectangleF(fx - 2 * s, up ? ly + listH - shown : ly - 2 * s, fw + 4 * s, shown + 4 * s), CombineMode.Intersect);
            using (var b = new SolidBrush(Color.Black)) g.FillRectangle(b, fx - 2 * s, ly - 2 * s, fw + 4 * s, listH + 4 * s);
            using (var b = new SolidBrush(ArtworkTheme.Bg2)) g.FillRectangle(b, fx, ly, fw, listH);
            for (int r = 0; r < count; r++)
            {
                int vi = _ddFirst + r;
                float iy = ly + 4 * s + r * itemH;
                bool hot = _dropdownHoverIndex == vi, sel = vals[vi] == current;
                if (sel || hot)
                    using (var b = new SolidBrush(sel ? Color.FromArgb(255, 255, 204, 64) : Pale)) g.FillRectangle(b, fx + 4 * s, iy, fw - 8 * s, itemH);
                string opt = set.Labels != null && vi < set.Labels.Length ? set.Labels[vi] : vals[vi];
                var optClip = g.Save();
                g.SetClip(new RectangleF(fx + 14 * s, iy, Math.Max(1, fw - 48 * s), itemH), CombineMode.Intersect);
                ArtworkTheme.Label(g, opt, FB(15 * s), hot || sel ? ArtworkTheme.Text : ArtworkTheme.Muted, fx + 16 * s, iy, itemH);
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

        void PaintStorageSettings(Graphics g, int W, int H, float x, float cw, float listTop, float viewH)
        {
            float s = _s;
            var st = PushFade(g, Up((float)(Now - _viewAt), 0.2f), 16 * s);
            float cwIn = cw;   // (2026-12-20: as wide as the other tabs' rows, so the group's row at the right sits over its edge; the text keeps a readable width)
            // (2026-12-20, as the Windows launcher's Storage card) Save disk space, an On / Off row between the text and the
            // buttons: macOS builds don't read the data in place (tools/build_game.py data_in_place), so it has none.
            bool saveRow = SaveDiskSupported && Project != null;
            float rowH = 78 * s, saveH = saveRow ? rowH + 20 * s : 0;   // (the row, then room above the buttons)
            float pad = 0;   // (flat on the page, as the other tabs' rows)
            listTop -= 24 * s; viewH += 24 * s;
            float textW = Math.Min(cwIn - pad * 2, 660 * s);
            string text = _storageText.Length > 0 ? _storageText : "The game's files (dump) and the compiled game (build) take tens of GB. They can live on another drive: the move leaves a link in their place.";
            // (as tall as what it holds, as the Update card: no empty band between the text and the buttons)
            float textH;
            using (var sf = new StringFormat { Trimming = StringTrimming.EllipsisWord, FormatFlags = StringFormatFlags.LineLimit })
                textH = Math.Max(44 * s, g.MeasureString(OpenSmash.Launcher.UiLocale.Text(text), FB(14 * s), (int)Math.Max(1, textW), sf).Height + 4 * s);
            // (2026-12-19) A card narrower than its two buttons (a window narrower than 16:9): Refresh on a row of its own above
            // Move, each no wider than the card. At 16:9 they share one row as before.
            float bh = 44 * s, gap = 12 * s, inner = cwIn - pad * 2, wMove = 260 * s, wRef = 150 * s;
            bool stack = wRef + gap + wMove > inner;
            float extra = stack ? bh + gap : 0, kMove = stack ? Math.Min(1, inner / wMove) : 1;
            wMove *= kMove;
            float ch = Math.Min(viewH, 118 * s + saveH + textH + extra);
            ArtworkTheme.DrawWrapped(g, text, FB(14 * s), A(ArtworkTheme.Muted), x + pad - 2 * s, listTop + 28 * s, textW, Math.Max(0, ch - 118 * s - saveH - extra));
            float by = listTop + ch - bh - 28 * s, byRef = by - extra;
            float xMove = x + cwIn - pad - wMove, xRef = stack ? x + cwIn - pad - wRef : xMove - gap - wRef;
            bool can = !_storageBusy;
            if (saveRow)
            {
                // config/save_disk.txt (OpenSmash.Core DiskSpace.cs), read by the installer and every update's build. Off by default.
                bool on = SaveDiskOn;
                float sy = byRef - saveH, wSw = SwitchW * s, hSw = 40 * s, xSw = x + cwIn - pad - wSw;
                SettingsLine(g, x + pad, x + cwIn - pad, sy);
                SettingsLine(g, x + pad, x + cwIn - pad, sy + rowH);
                ArtworkTheme.DrawText(g, "Save disk space", FB(20 * s, true), A(ArtworkTheme.Text), x + pad - 2 * s, sy + 11 * s, xSw - x - pad - 16 * s, 26 * s, StringAlignment.Near, StringAlignment.Near);
                ArtworkTheme.DrawWrapped(g, "About 14 GB less. Don't move your game files. Applies at the next build.",
                    FB(14.5f * s), A(ArtworkTheme.Mix(ArtworkTheme.Muted, ArtworkTheme.Text, .5f)), x + pad - 2 * s, sy + 39 * s, xSw - x - pad - 16 * s, rowH - 41 * s);
                // (the settings rows' On / Off switch)
                float ySw = sy + (rowH - hSw) / 2;
                SettingsSwitch(g, xSw + wSw, ySw, hSw, on, Hov("storage:save_disk", _hover == "storage:save_disk"));
                AddHit("storage:save_disk", xSw, ySw, wSw, hSw);
            }
            SettingsButton(g, "Refresh", xRef, byRef, wRef, bh, false, Hov("storage:refresh", can && _hover == "storage:refresh"), can, 14 * s, Press("storage:refresh"));
            if (can) AddHit("storage:refresh", xRef, byRef, wRef, bh);
            SettingsButton(g, _storageBusy ? "Working…" : "Move to another drive", xMove, by, wMove, bh, true, Hov("storage:move", can && _hover == "storage:move"), can, 14 * s, Press("storage:move"));
            if (can) AddHit("storage:move", xMove, by, wMove, bh);
            PopFade(g, st);
        }

        // (the reports' line has its names in capitals: OpenSmash.Core.VersionInfo)
        static string VersionLine(string root) => OpenSmash.Core.VersionInfo.Line(root).Replace("LAUNCHER ", "Launcher ").Replace("RECOMP ", "Recomp ").Replace("GAME ", "Game ");

        void PaintUpdateSettings(Graphics g, int W, int H, float x, float cw, float listTop, float viewH)
        {
            float s = _s;
            var st = PushFade(g, Up((float)(Now - _viewAt), 0.2f), 16 * s);
            float cwIn = cw;   // (2026-12-20: as wide as the other tabs' rows, so the group's row at the right sits over its edge; the text keeps a readable width)
            float pad = 0, bh = 44 * s, gap = 12 * s, inner = cwIn - pad * 2;   // (flat on the page, as the other tabs' rows)
            listTop -= 20 * s; viewH += 20 * s;
            float textW = Math.Min(cwIn - pad * 2, 660 * s);
            float wApply = 150 * s, wCheck = 210 * s, wBuild = 220 * s;
            bool showApply = _updateState == "available" || _updateApplying;
            // (2026-12-19) A card narrower than its buttons' row (a window narrower than 16:9, Windows Snap): Build on a row of
            // its own above the others, and a row still too wide shrinks to the card. At 16:9 the row fits as before.
            float rowW = wCheck + (showApply ? gap + wApply : 0);
            bool stack = wBuild + gap + rowW > inner;
            float gaps = showApply ? gap : 0, k = stack ? Math.Min(1, (inner - gaps) / (rowW - gaps)) : 1, kBuild = Math.Min(1, inner / wBuild), extra = stack ? bh + gap : 0;
            // (as tall as what it holds, top to bottom: the message, the detail, the version lines, then the buttons. A fixed
            // height left an empty band under a one-line message)
            string message = string.IsNullOrEmpty(_updateMessage) ? "Check GitHub for a newer version of OpenSmash. Play is paused while an update installs." : _updateMessage;
            float Measure(string text, Font font, float cap)
            {
                using var sf = new StringFormat { Trimming = StringTrimming.EllipsisWord, FormatFlags = StringFormatFlags.LineLimit };
                return Math.Min(cap, g.MeasureString(OpenSmash.Launcher.UiLocale.Text(text), font, (int)Math.Max(1, textW), sf).Height + 2 * s);
            }
            float ty = listTop + 76 * s;
            float msgH = Measure(message, FB(15 * s), 64 * s);
            float detailY = ty + msgH + 8 * s;
            float detailH = string.IsNullOrEmpty(_updateDetail) ? 0 : Measure(_updateDetail, FB(13 * s), 54 * s);
            float verY = detailY + (detailH > 0 ? detailH + 8 * s : 0) + 14 * s;
            bool commits = _updateLocal.Length > 0 || _updateHead.Length > 0;
            float by = verY + (commits ? 38 * s : 16 * s) + 18 * s + extra;
            float ch = Math.Min(viewH, by + bh + 28 * s - listTop);
            by = Math.Min(by, listTop + ch - bh - 28 * s);
            float byBuild = by - extra;
            string status; Color color;
            switch (_updateState)
            {
                case "checking": status = "Checking GitHub\u2026"; color = ArtworkTheme.Muted; break;
                case "updating": status = "Updating OpenSmash\u2026"; color = ArtworkTheme.Accent; break;
                case "available": status = _updateBehind == 1 ? "1 new commit" : $"{_updateBehind} new commits"; color = ArtworkTheme.Text; break;
                case "uptodate": status = "Up to date"; color = ArtworkTheme.Text; break;
                case "error": status = "Could not check"; color = ArtworkTheme.Muted; break;
                default: status = "Not checked yet"; color = ArtworkTheme.Dim; break;
            }
            ArtworkTheme.Label(g, status, FB(24 * s, true), A(color), x + pad, listTop + 24 * s, 34 * s);
            ArtworkTheme.DrawWrapped(g, message, FB(15 * s), A(ArtworkTheme.Muted), x + pad - 2 * s, ty, textW, 64 * s);
            if (!string.IsNullOrEmpty(_updateDetail)) ArtworkTheme.DrawWrapped(g, _updateDetail, FB(13 * s), A(ArtworkTheme.Dim), x + pad, detailY, textW, detailH);
            // (the three versions a report asks for: OpenSmash.Core.VersionInfo; the game's Esc menu shows them too)
            if (Project != null) ArtworkTheme.Label(g, VersionLine(Project.Root), FB(12.5f * s), A(ArtworkTheme.Dim), x + pad, verY, 16 * s);
            if (commits)
            {
                Font vf = FB(12.5f * s);
                string versions = $"This copy  {(_updateLocal.Length > 0 ? ShortCommit(_updateLocal) : "?")}   \u00B7   GitHub  {(_updateHead.Length > 0 ? ShortCommit(_updateHead) : "?")}";
                ArtworkTheme.Label(g, versions, vf, A(ArtworkTheme.Dim), x + pad, verY + 22 * s, 16 * s);
            }
            if (stack) { wCheck *= k; wApply *= k; wBuild *= kBuild; } else kBuild = 1;
            float xApply = stack ? x + pad + wCheck + gap : x + cwIn - pad - wApply;
            // (the buttons end at the card's right edge, the main one last, as on Storage and DLC)
            float xCheck = stack ? x + pad : (showApply ? xApply - gap : x + cwIn - pad) - wCheck;
            float xBuild = stack ? x + pad : xCheck - gap - wBuild;
            bool canCheck = !_updateChecking && !_updateApplying;
            // Rebuild action (main's update:build, tools/rebuild-all.ps1): MainWindow.RebuildAll.
            bool canBuild = !Busy && canCheck;
            SettingsButton(g, "Build game + launcher", xBuild, byBuild, wBuild, bh, false, Hov("update:build", canBuild && _hover == "update:build"), canBuild, 14 * s, Press("update:build"));
            if (canBuild) AddHit("update:build", xBuild, byBuild, wBuild, bh);
            SettingsButton(g, _updateState == "checking" ? "Checking\u2026" : "Check for update", xCheck, by, wCheck, bh, !showApply, Hov("update:check", canCheck && _hover == "update:check"), canCheck, 14 * s, Press("update:check"));
            if (canCheck) AddHit("update:check", xCheck, by, wCheck, bh);
            bool canApply = _updateState == "available" && !_updateApplying && !_updateChecking;
            if (showApply)
            {
                SettingsButton(g, _updateApplying ? "Updating\u2026" : "Update", xApply, by, wApply, bh, true, Hov("update:apply", canApply && _hover == "update:apply"), canApply, 14 * s, Press("update:apply"));
                if (canApply) AddHit("update:apply", xApply, by, wApply, bh);
            }
            PopFade(g, st);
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
