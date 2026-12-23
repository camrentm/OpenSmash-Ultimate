// Mods > Presets, the launch presets' page (as the Windows launcher's LauncherForm.Presets.cs and PresetEditor.cs): a preset
// is a name, the mods it turns on and ARCropolis' code patches switch (OpenSmash.Core.LaunchPresets, kept in
// config/launch_presets.json). Modded on the Play page plays the default one (MainWindow.Presets.cs), or the player's own
// mods when none is. Changes here are saved at once; mods.json changes only when a preset is played.
#nullable disable
using System.Drawing;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Threading;
using OpenSmash.Core;
using OpenSmash.Launcher;
namespace OpenSmash.Visuals;

public sealed partial class ClassicSurface
{
    LaunchPresets _presets = new();
    string _presetEdit = "";                        // (the preset shown at the right)
    int _presetFirst, _presetRows = 1;              // (the presets' list: its first row, and how many show)
    int _presetModFirst, _presetModRows = 1;        // (the same for the chosen preset's mods)
    string _presetFocus = "";                       // (the control chosen with the keys)
    float _presetSplit;                             // (where the right column starts: which list the wheel moves)
    readonly List<(string Id, RectangleF R)> _presetFocusables = [];
    string _presetAsk = "";                         // ("new" or "rename": the box that asks for a name)
    double _presetAskAt;
    TextBox _presetName;
    Rect _presetNameRect;

    /// <summary>the presets as the file has them now</summary>
    internal LaunchPresets PresetsReload() => _presets = Project == null ? new LaunchPresets() : LaunchPresets.Load(Project.Root);

    /// <summary>the installed mods (folder -> on), without the code patches' switch</summary>
    internal Dictionary<string, bool> InstalledMods() => RealMods.GroupBy(m => m.Name).ToDictionary(g => g.Key, g => g.First().Enabled);
    IEnumerable<ModInfo> RealMods => _mods.Where(m => m.Name != LaunchPresets.CodePatchesName);

    // Called from Navigate.
    void PresetsEnter(string view)
    {
        _presetAsk = "";
        if (view is not ("play" or "mods" or "presets")) return;
        PresetsReload();
        _presetFocus = "";
        if (view == "presets" && _presets.Find(_presetEdit) == null) PresetSelect(_presets.Default ?? _presets.Presets.FirstOrDefault()?.Id ?? "");
    }

    void PresetSelect(string id) { _presetEdit = id; _presetModFirst = 0; }

    void PresetsSave()
    {
        if (Project != null && !_presets.Save(Project.Root)) Alert("Could not save", "The presets could not be written to config/launch_presets.json.");
    }

    internal void ShowPresetMissing(string id, List<string> missing)
    {
        string names = string.Join(", ", missing.Take(8)) + (missing.Count > 8 ? UiLocale.Format(" and {0} more", missing.Count - 8) : "");
        _modal = new Prompt
        {
            Title = "Mods missing", Yes = "Open preset", No = "Cancel",
            Body = UiLocale.Format("\"{0}\" has mods that are no longer installed: {1}. Install them again, or turn them off in the preset.", _presets.Find(id)?.Name, names),
            OnYes = () => { _presetEdit = id; Navigate("presets"); PresetSelect(id); }
        };
        UpdateNativeControls(); InvalidateVisual();
    }

    // The Modded card's line: what its Play starts.
    string ModdedLine()
    {
        if (_presets.Find(_presets.Default) is { } preset) return UiLocale.Format("Preset \"{0}\"", preset.Name);
        var installed = InstalledMods();
        int on = _presets.Base?.Mods.Count(installed.ContainsKey) ?? installed.Count(m => m.Value);   // (Base: the player's own set, put back by this Play)
        return installed.Count == 0 ? "No mods yet" : on == 1 ? "1 mod on" : UiLocale.Format("{0} mods on", on);
    }

    // The Mods page's line while a preset's mods are the ones on; "" once a mod is turned on or off by hand.
    string PresetNote()
    {
        if (_presets.Base == null || _presets.Find(_presets.Applied) is not { } on || !LaunchPresets.IsOnNow(on, InstalledMods())) return "";
        return UiLocale.Format(_presets.Default == null ? "Preset \"{0}\" is on. Your own mods come back the next time you play Modded."
            : "Preset \"{0}\" is on. Your own mods come back when you play Modded without a default preset.", on.Name);
    }

    // The preset's mods that are not installed any more (they keep it from being played), then the installed ones by title.
    List<(string Name, string Title, bool Plugin, bool Missing)> PresetMods(LaunchPreset p)
    {
        var mods = RealMods.GroupBy(m => m.Name).Select(g => g.First()).Select(m => (m.Name, Title: string.IsNullOrEmpty(m.Title) ? m.Name : m.Title, m.Plugin)).ToList();
        // (parts of one mod share its title: the folder's name tells them apart)
        var shared = mods.GroupBy(m => m.Title, StringComparer.OrdinalIgnoreCase).Where(g => g.Count() > 1).Select(g => g.Key).ToHashSet(StringComparer.OrdinalIgnoreCase);
        var list = mods.Select(m => (m.Name, shared.Contains(m.Title) && !m.Title.Equals(m.Name, StringComparison.OrdinalIgnoreCase) ? $"{m.Title} ({m.Name})" : m.Title, m.Plugin, false))
            .OrderBy(m => m.Item2, StringComparer.OrdinalIgnoreCase).ToList();
        if (_modsChecked) list.InsertRange(0, p.Mods.Where(n => mods.All(m => m.Name != n)).Select(n => (n, n, false, true)));
        return list;
    }

    void PresetToggleMod(LaunchPreset p, string name)
    {
        if (p.Mods.Remove(name)) return;
        // (a mod with colors to pick from runs one of them: another part of it goes off)
        var mod = RealMods.FirstOrDefault(m => m.Name == name);
        if (mod is { Pick: true }) p.Mods.RemoveAll(n => RealMods.Any(m => m.Name == n && m.Pick && m.Group == mod.Group));
        p.Mods.Add(name);
    }

    bool ActivatePresets(string id)
    {
        if (_presetAsk != "")
        {
            if (id is "ps:ask:save" or "ps:ask:empty" or "ps:ask:current") PresetAskDone(id[7..]);
            else if (id == "ps:ask:cancel") PresetAskClose();
            else if (id is "close" or "min" or "max") return false;
            return true;
        }
        if (id == "act:presets") { Navigate("presets"); return true; }
        if (!id.StartsWith("ps:")) return false;
        var p = _presets.Find(_presetEdit);
        if (id.StartsWith("ps:sel:")) PresetSelect(id[7..]);
        else if (id == "ps:new")
        {
            if (_presets.Foreign) Alert("Could not save", "config/launch_presets.json is from another version or damaged, so presets cannot be saved.");
            else if (_presets.Presets.Count >= LaunchPresets.MaxPresets) Alert("Too many presets", UiLocale.Format("{0} presets at most: delete one first.", LaunchPresets.MaxPresets));
            else PresetAskOpen("new", _presets.FreeName(UiLocale.Text("My preset")));
        }
        else if (p == null) return true;
        else if (id == "ps:rename") PresetAskOpen("rename", p.Name);
        else if (id == "ps:default") { _presets.Default = _presets.Default == p.Id ? null : p.Id; PresetsSave(); }
        else if (id == "ps:delete")
            _modal = new Prompt { Title = "Delete preset", Body = UiLocale.Format("Delete \"{0}\"? Its mods stay installed.", p.Name), Yes = "Delete", No = "Cancel", OnYes = () => PresetDelete(p) };
        else if (id.StartsWith("ps:code:")) { p.CodePatches = id[8..] switch { "on" => true, "off" => false, _ => null }; PresetsSave(); }
        else if (id.StartsWith("ps:mod:") && int.TryParse(id[7..], out int i))
        {
            var mods = PresetMods(p);
            if (i >= 0 && i < mods.Count) { PresetToggleMod(p, mods[i].Name); PresetsSave(); }
        }
        return true;
    }

    void PresetDelete(LaunchPreset p)
    {
        int at = _presets.Presets.IndexOf(p);
        _presets.Remove(p.Id);
        PresetSelect(_presets.Presets.Count == 0 ? "" : _presets.Presets[Math.Clamp(at, 0, _presets.Presets.Count - 1)].Id);
        _presetFocus = "";
        PresetsSave();
    }

    // ---- the box that asks for a name ----

    void PresetAskOpen(string kind, string name)
    {
        if (_presetName == null)
        {
            _presetName = new TextBox { MaxLength = LaunchPresets.MaxName, IsVisible = false, FontFamily = _username.FontFamily,
                Background = Avalonia.Media.Brushes.Transparent, BorderThickness = new Thickness(0), CornerRadius = new CornerRadius(0),
                Padding = new Thickness(1, 0), MinHeight = 0, VerticalContentAlignment = Avalonia.Layout.VerticalAlignment.Center };
            // (the theme's own field, drawn inside ours while it has the focus or the pointer)
            foreach (string state in new[] { "PointerOver", "Focused" })
            {
                _presetName.Resources["TextControlBackground" + state] = Avalonia.Media.Brushes.Transparent;
                _presetName.Resources["TextControlBorderBrush" + state] = Avalonia.Media.Brushes.Transparent;
            }
            _presetName.KeyDown += (_, e) => { if (e.Key is Key.Enter or Key.Escape) { PresetAskKey(e.Key); e.Handled = true; } };
            _presetName.SelectionBrush = Avalonia.Media.Brush.Parse(Hex(PillYellow));   // (as the other boxes: LauncherTheme.cs)
            LogicalChildren.Add(_presetName); VisualChildren.Add(_presetName);
        }
        _presetAsk = kind; _presetAskAt = Now;
        _presetName.Foreground = Avalonia.Media.Brush.Parse(Hex(ArtworkTheme.Text));
        _presetName.Text = name;
        UpdateNativeControls(); InvalidateVisual();
        Dispatcher.UIThread.Post(() => { if (_presetAsk != "") { _presetName.Focus(); _presetName.SelectAll(); } });
    }
    void PresetAskClose() { _presetAsk = ""; Focus(); UpdateNativeControls(); InvalidateVisual(); }
    void PresetAskKey(Key key)
    {
        if (key == Key.Escape) PresetAskClose();
        else if (key == Key.Enter) PresetAskDone(_presetAsk == "rename" ? "save" : "current");
    }
    void PresetAskDone(string choice)
    {
        string name = LaunchPresets.CleanName(_presetName.Text);
        if (name == "") return;
        if (choice == "save") { if (_presets.Find(_presetEdit) is { } p) p.Name = name; }
        else
        {
            bool current = choice == "current";
            var mods = current ? InstalledMods().Where(m => m.Value).Select(m => m.Key).OrderBy(n => n, StringComparer.Ordinal) : Enumerable.Empty<string>();
            PresetSelect(_presets.Add(name, mods, current && Project != null ? LaunchPresets.CodePatchesSetting(Project.Root) : null).Id);
            _presetFirst = _presets.Presets.Count;   // (scrolled to it: the painting clamps this)
        }
        PresetAskClose();
        PresetsSave();
    }

    // Called from UpdateNativeControls and ArrangeOverride.
    void UpdatePresetControls() { if (_presetName != null) _presetName.IsVisible = _presetAsk != "" && _modal == null; }
    void ArrangePresets()
    {
        if (_presetName == null) return;
        _presetName.Measure(_presetNameRect.Size); _presetName.Arrange(_presetNameRect);
    }

    void PaintPresetAsk(Graphics g, int W, int H)
    {
        float s = _s, e = ArtworkTheme.Ease(Clamp01((float)(Now - _presetAskAt) / 0.4f)), pad = 32 * s;
        using (var b = new SolidBrush(Color.FromArgb((int)(170 * e), 0, 0, 0))) g.FillRectangle(b, 0, 0, W, H);
        AddHit("ps:ask:block", 0, 0, W, H);
        var st = PushFade(g, e, 0);   // (it does not slide up as the others do: the text box over it would not follow)
        bool rename = _presetAsk == "rename";
        float mw = Math.Min(560 * s, W - 40 * s), mh = PromptHeight(44 * s, H), mx = (W - mw) / 2, my = (H - mh) / 2, fy = my + 84 * s;
        PaintPrompt(g, rename ? "Rename preset" : "New preset", mx, my, mw, mh);
        SettingsBox(g, mx + pad, fy, mw - 2 * pad, 44 * s, 0, _presetName.IsFocused);
        var r = new Rect((mx + pad + 14 * s) / _pixelScale, (fy + 8 * s) / _pixelScale, Math.Max(1, (mw - 2 * pad - 28 * s) / _pixelScale), 28 * s / _pixelScale);
        double font = 16 * s / _pixelScale;
        if (r != _presetNameRect || Math.Abs(_presetName.FontSize - font) > .01)
        { _presetNameRect = r; Dispatcher.UIThread.Post(() => { _presetName.FontSize = font; InvalidateArrange(); }); }
        float bh = 46 * s, by = my + mh - bh - 28 * s, bx = mx + mw - pad;
        var buttons = rename ? new[] { ("cancel", "Cancel", 120), ("save", "Save", 120) } : new[] { ("cancel", "Cancel", 110), ("empty", "Start empty", 150), ("current", "Use current mods", 190) };
        for (int i = buttons.Length - 1; i >= 0; i--)
        {
            string id = "ps:ask:" + buttons[i].Item1;
            float bw = buttons[i].Item3 * s;
            bx -= bw;
            ArtworkTheme.ButtonAnimated(g, buttons[i].Item2, bx, by, bw, bh, s, i == buttons.Length - 1, Hov(id, _hover == id), true, 13 * s, _alpha, press: Press(id));
            AddHit(id, bx, by, bw, bh);
            bx -= 12 * s;
        }
        PopFade(g, st);
    }

    // ---- keys and wheel ----

    bool HandlePresetsKey(Key key)
    {
        if (key == Key.Enter)
        {
            string id = _hover.StartsWith("ps:") ? _hover : _presetFocus;
            if (id != "") Activate(id);
            return true;
        }
        if (key is not (Key.Up or Key.Down or Key.Left or Key.Right) || _presetFocusables.Count == 0) return false;
        _keys = true; _hover = "";
        if (!_presetFocusables.Any(f => f.Id == _presetFocus)) { _presetFocus = (_presetFocusables.FirstOrDefault(f => f.Id == "ps:sel:" + _presetEdit).Id ?? _presetFocusables[0].Id); return true; }
        if (key is Key.Up or Key.Down)
        {
            // (a list scrolls under the focus: Up and Down go through its rows, the ones out of sight too)
            int step = key == Key.Down ? 1 : -1;
            if (_presetFocus.StartsWith("ps:mod:"))
            {
                int next = int.Parse(_presetFocus[7..]) + step, n = _presets.Find(_presetEdit) is { } p ? PresetMods(p).Count : 0;
                if (next >= n) return true;
                if (next >= 0) { _presetModFirst = ScrollTo(_presetModFirst, _presetModRows, next); _presetFocus = "ps:mod:" + next; return true; }
            }
            else if (_presetFocus.StartsWith("ps:sel:"))
            {
                int next = _presets.Presets.FindIndex(x => x.Id == _presetFocus[7..]) + step;
                if (next >= 0 && next < _presets.Presets.Count) { _presetFirst = ScrollTo(_presetFirst, _presetRows, next); _presetFocus = "ps:sel:" + _presets.Presets[next].Id; return true; }
            }
        }
        _presetFocus = FocusStep(_presetFocusables, _presetFocus, key);
        return true;
        static int ScrollTo(int first, int rows, int row) => row < first ? row : row >= first + rows ? row - rows + 1 : first;
    }

    // The control drawn next in a direction: the closest that way, the gap to the side counting double.
    static string FocusStep(List<(string Id, RectangleF R)> all, string from, Key key)
    {
        var cur = all.First(f => f.Id == from).R;
        string best = from;
        float bestScore = float.MaxValue;
        foreach (var (id, r) in all)
        {
            if (id == from) continue;
            float dx = r.X + r.Width / 2 - (cur.X + cur.Width / 2), dy = r.Y + r.Height / 2 - (cur.Y + cur.Height / 2);
            bool level = key is Key.Left or Key.Right;
            bool there = key switch { Key.Left => r.Right <= cur.Left + 1, Key.Right => r.Left >= cur.Right - 1, Key.Up => r.Bottom <= cur.Top + 1, _ => r.Top >= cur.Bottom - 1 };
            if (!there) continue;
            float side = level ? Gap(r.Top, r.Bottom, cur.Top, cur.Bottom) + 0.1f * Math.Abs(dy) : Gap(r.Left, r.Right, cur.Left, cur.Right) + 0.1f * Math.Abs(dx);
            float score = Math.Abs(level ? dx : dy) + 2 * side;
            if (score < bestScore) { bestScore = score; best = id; }
        }
        return best;
        static float Gap(float a0, float a1, float b0, float b1) => Math.Max(0, Math.Max(a0 - b1, b0 - a1));
    }

    void PresetsWheel(double delta, double x)
    {
        int step = -Math.Sign(delta) * 2;
        if (x * _pixelScale < _presetSplit) _presetFirst += step; else _presetModFirst += step;   // (the painting clamps them)
    }

    // ---- the page ----

    void PaintPresets(Graphics g, int W, int H)
    {
        float s = _s, x = Gutter * s, cw = W - 2 * x, top = (ContentTop - 14) * s, bottom = H - (StatusH + 14) * s;
        _presetFocusables.Clear();
        void Focusable(string id, float fx, float fy, float fw, float fh) { AddHit(id, fx, fy, fw, fh); _presetFocusables.Add((id, new RectangleF(fx, fy, fw, fh))); }
        bool KeyHot(string id) => _keys && _presetFocus == id;
        void Button(string id, string label, float bx, float by, float bw, float bh, bool primary, float px)
        {
            ArtworkTheme.ButtonAnimated(g, label, bx, by, bw, bh, s, primary, Hov(id, _hover == id || KeyHot(id)), true, px, _alpha, press: Press(id));
            if (KeyHot(id)) FocusRing(g, bx, by, bw, bh);
            Focusable(id, bx, by, bw, bh);
        }
        PaintSectionHead(g, "Presets", sub: true);

        if (_presets.Presets.Count == 0)
        {
            var st0 = PushReveal(g, 0);
            float tw = Math.Min(cw, 620 * s);
            const string about = "A preset is a set of mods. Playing one turns its mods on and the others off. Nothing is uninstalled.";
            float ah = g.MeasureString(UiLocale.Text(about), FB(15 * s), (int)tw).Height;
            ArtworkTheme.Label(g, "No presets yet", FB(22 * s, true), A(ArtworkTheme.Text), x, top + 10 * s, 30 * s);
            ArtworkTheme.DrawWrapped(g, about, FB(15 * s), A(ArtworkTheme.Muted), x - 2 * s, top + 48 * s, tw, ah + 4 * s);
            Button("ps:new", "New preset", x, top + 48 * s + ah + 22 * s, 150 * s, 42 * s, true, 14 * s);
            PopFade(g, st0);
            return;
        }

        float lw = Math.Clamp(cw * 0.3f, 170 * s, 290 * s), gap = Math.Clamp(cw * 0.05f, 24 * s, 48 * s), rx = x + lw + gap, rw = x + cw - rx;
        _presetSplit = rx - gap / 2;

        // the presets, and the button for another one under them
        {
            var st = PushReveal(g, 0);
            float rowGap = 12 * s, itemH = 54 * s, rowH = itemH + rowGap, newH = 38 * s;   // (the rows look as News' list does)
            int n = _presets.Presets.Count;
            _presetRows = Math.Max(1, Math.Min(n, (int)((bottom - newH - 16 * s - top) / rowH)));
            _presetFirst = Math.Clamp(_presetFirst, 0, n - _presetRows);
            var installed = InstalledMods();
            for (int k = 0; k < _presetRows; k++)
            {
                var p = _presets.Presets[_presetFirst + k];
                string id = "ps:sel:" + p.Id;
                bool sel = p.Id == _presetEdit;
                float ry = top + k * rowH;
                float hv = ArtworkTheme.Ease(Hov(id, _hover == id || KeyHot(id)));
                RowBar(g, x, ry, lw, itemH, sel, 0, 0, sel ? null : ArtworkTheme.Mix(Pale, Color.White, hv));
                ArtworkTheme.DrawText(g, p.Name, FB(15.5f * s, true), A(sel ? OnAccent : ArtworkTheme.Text), x + 14 * s, ry + 6 * s, lw - 28 * s, 22 * s, localize: false);
                int missing = _modsChecked ? p.Mods.Count(m => !installed.ContainsKey(m)) : 0;
                string line = missing > 0 ? UiLocale.Format("{0} missing", missing) : p.Mods.Count == 1 ? UiLocale.Text("1 mod") : UiLocale.Format("{0} mods", p.Mods.Count);
                if (_presets.Default == p.Id) line = UiLocale.Text("Default") + "  \u00B7  " + line;
                ArtworkTheme.DrawText(g, line, FB(13 * s), A(sel ? OnAccent : missing > 0 ? ArtworkTheme.Warn : ArtworkTheme.Muted), x + 14 * s, ry + 27 * s, lw - 28 * s, 18 * s, localize: false);
                if (KeyHot(id)) FocusRing(g, x, ry, lw, itemH);
                Focusable(id, x, ry, lw, itemH);
            }
            PaintListBar(g, x + lw + 5 * s, top, _presetRows * rowH - rowGap, _presetFirst, _presetRows, n);
            float nw = Math.Min(lw, ArtworkTheme.TextWidth(g, "New preset", FB(14 * s, true)) + 40 * s);
            Button("ps:new", "New preset", x, top + _presetRows * rowH + 10 * s, nw, newH, false, 14 * s);
            PopFade(g, st);
        }

        if (_presets.Find(_presetEdit) is not { } cur) return;
        var st2 = PushReveal(g, 1);
        bool isDefault = _presets.Default == cur.Id;

        // its name and what it does, with its buttons at the right, or under them where the column is narrow
        float y = top;
        {
            var buttons = new[] { ("ps:delete", "Delete"), ("ps:rename", "Rename"), ("ps:default", isDefault ? "Remove as default" : "Set as default") };
            float px = 14 * s, bh = 38 * s, bgap = 10 * s;
            var widths = buttons.Select(b => ArtworkTheme.TextWidth(g, b.Item2, FB(px, true)) + 32 * s).ToArray();
            float all = widths.Sum() + bgap * (widths.Length - 1);
            bool beside = all + 200 * s <= rw;
            if (all > rw) { float fit = (rw - bgap * (widths.Length - 1)) / widths.Sum(); for (int i = 0; i < widths.Length; i++) widths[i] *= fit; }
            float nameW = beside ? rw - all - 20 * s : rw;
            ArtworkTheme.DrawText(g, cur.Name, FB(26 * s, true), A(ArtworkTheme.Text), rx - 4 * s, y - 2 * s, nameW, 34 * s, localize: false);
            ArtworkTheme.DrawText(g, isDefault ? "Modded plays this preset" : "Set it as default to play it with Modded", FB(14 * s), A(ArtworkTheme.Muted), rx - 2 * s, y + 34 * s, nameW, 20 * s);
            float bx = beside ? rx + rw - all : rx, by = beside ? y + 6 * s : y + 66 * s;
            for (int i = 0; i < buttons.Length; i++)
            {
                Button(buttons[i].Item1, buttons[i].Item2, bx, by, widths[i], bh, buttons[i].Item1 == "ps:default" && !isDefault, px);
                bx += widths[i] + bgap;
            }
            y += (beside ? 66 : 118) * s;
        }
        SettingsLine(g, rx, rx + rw, y);

        // ARCropolis' code patches: three choices, the chosen one underlined; under the name where they leave it no room
        {
            var choices = new[] { ("auto", "Auto", cur.CodePatches == null), ("on", "On", cur.CodePatches == true), ("off", "Off", cur.CodePatches == false) };
            const string name = "Code patches", help = "Auto: on while a mod is on";
            float ch = 50 * s, cgap = 24 * s, all = choices.Sum(c => ArtworkTheme.TextWidth(g, c.Item2, FB(14.5f * s, c.Item3))) + 2 * cgap;
            float need = Math.Max(ArtworkTheme.TextWidth(g, name, FB(15.5f * s, true)), ArtworkTheme.TextWidth(g, help, FB(13 * s))) + 16 * s;
            bool under = need + all > rw;
            ArtworkTheme.DrawText(g, name, FB(15.5f * s, true), A(ArtworkTheme.Text), rx - 2 * s, y + 5 * s, under ? rw : rw - all, 22 * s);
            ArtworkTheme.DrawText(g, help, FB(13 * s), A(ArtworkTheme.Muted), rx - 2 * s, y + 26 * s, under ? rw : rw - all, 18 * s);
            float cx = under ? rx : rx + rw - all, cy = under ? y + 44 * s : y + 6 * s, h = under ? 34 * s : ch - 12 * s;
            foreach (var (key, label, on) in choices)
            {
                string id = "ps:code:" + key;
                var f = FB(14.5f * s, on);
                float hv = ArtworkTheme.Ease(Hov(id, _hover == id || KeyHot(id)));
                float w = ArtworkTheme.Label(g, label, f, A(on ? ArtworkTheme.Text : ArtworkTheme.Mix(ArtworkTheme.Muted, ArtworkTheme.Text, hv)), cx, cy, h);
                if (on) using (var b = new SolidBrush(A(ArtworkTheme.Accent))) g.FillRectangle(b, cx, cy + h / 2 + 12 * s, w, Math.Max(2, 2 * s));
                if (KeyHot(id)) FocusRing(g, cx - 6 * s, cy + 3 * s, w + 12 * s, h - 6 * s);
                Focusable(id, cx - 10 * s, cy, w + 20 * s, h);
                cx += w + cgap;
            }
            y += under ? 82 * s : ch;
            HLine(g, rx, rx + rw, y);
        }

        // its mods, each with a switch
        var mods = PresetMods(cur);
        float hh = 38 * s, modH = 42 * s;
        ArtworkTheme.Label(g, UiLocale.Format("{0} of {1} mods", mods.Count(m => !m.Missing && cur.Mods.Contains(m.Name)), mods.Count(m => !m.Missing)), FB(13.5f * s), A(ArtworkTheme.Muted), rx, y, hh);
        y += hh;
        if (mods.Count == 0) ArtworkTheme.Label(g, _modsChecked ? "No mods yet" : "Loading\u2026", FB(15 * s), A(ArtworkTheme.Muted), rx, y + 12 * s, 24 * s);
        _presetModRows = Math.Max(1, (int)((bottom - y) / modH));
        _presetModFirst = Math.Clamp(_presetModFirst, 0, Math.Max(0, mods.Count - _presetModRows));
        for (int k = 0; k < _presetModRows && _presetModFirst + k < mods.Count; k++)
        {
            int i = _presetModFirst + k;
            var m = mods[i];
            string id = "ps:mod:" + i;
            bool on = cur.Mods.Contains(m.Name);
            float ry = y + k * modH, hv = Hov(id, _hover == id || KeyHot(id)), right = rx + rw - (SwitchW + 56) * s;
            RowBar(g, rx, ry, rw, modH - 7 * s, KeyHot(id) || _hover == id, (SwitchW + 36) * s, 0, on || KeyHot(id) || _hover == id ? null : ArtworkTheme.Mix(Slate, Pale, .3f));
            using var onRow = new Scheme(ArtworkTheme, Slate, Color.White, Slate);
            ry -= 3.5f * s;
            SettingsSwitch(g, rx + rw - 12 * s, ry, modH, on, hv);
            if (m.Missing)
            {
                float bw = ArtworkTheme.TextWidth(g, "Not installed", FB(11.5f * s, true)) + 16 * s;
                right -= bw;
                Badge(g, "Not installed", right, ry + (modH - 20 * s) / 2, Color.FromArgb(255, 255, 204, 64), Color.FromArgb(255, 34, 30, 20));
                right -= 10 * s;
            }
            else if (m.Plugin)
                right -= ArtworkTheme.Label(g, "Plugin", FB(13 * s), A(ArtworkTheme.Muted), rx, ry, modH, 0, StringAlignment.Far, right - rx) + 10 * s;
            ArtworkTheme.DrawText(g, m.Title, FB(15 * s, true), A(on ? ArtworkTheme.Text : ArtworkTheme.Muted), rx + 14 * s, ry, right - rx - 16 * s, modH, localize: false);
            Focusable(id, rx, ry, rw, modH);
        }
        PaintListBar(g, rx + rw + 6 * s, y, _presetModRows * modH, _presetModFirst, _presetModRows, mods.Count);
        PopFade(g, st2);
    }

    // How far a list is scrolled: a thin bar beside it.
    void PaintListBar(Graphics g, float x, float y, float h, int first, int rows, int count)
    {
        if (count <= rows) return;
        using var b = new SolidBrush(A(ArtworkTheme.Fade(ArtworkTheme.Text, 0.4f)));
        g.FillRectangle(b, x, y + h * first / count, Math.Max(2, 3 * _s), h * rows / count);
    }
}
