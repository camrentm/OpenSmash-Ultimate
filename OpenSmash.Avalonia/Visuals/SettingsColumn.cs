// A second version of Settings to compare with the tiles (SettingsMenu.cs), which stay as they are: every category in a column
// at the left, and the options of the one that is pointed at beside it, in lower rows, so that more of them are on the screen.
// Shown with OPENSMASH_SETTINGS=column; without it nothing here is used.
using System.Drawing;
using Avalonia.Input;
namespace OpenSmash.Visuals;
public sealed partial class ClassicSurface
{
    internal static bool SettingsSide = Environment.GetEnvironmentVariable("OPENSMASH_SETTINGS") == "column";
    bool _sideColumn = true;                         // (the column is what the arrows move in; else the options)
    string _sideOver = ""; double _sideOverAt;       // (the category the pointer is on, and since when)
    bool InColumn => SettingsSide && _sideColumn;
    int[] SideTabs() => SettingsTiles().SelectMany(SettingsGroupMembers).ToArray();

    // The column's place and what it leaves for the options. A narrow window has only the marks.
    (float X, float W, float OptX, float OptW) SideLayout(int W)
    {
        float s = _s, edge = Math.Min(Gutter, 44) * s, all = Math.Min(W - 2 * edge, 1300 * s), x = (W - all) / 2, w = (W < 900 * s ? 60 : W < 1100 * s ? 220 : 270) * s, gap = (W < 900 * s ? 26 : 44) * s;
        return (x, w, x + w + gap, all - w - gap);
    }

    float SideTop(int W) => (W < 900 * _s ? 174 : 160) * _s;   // (the band at the top reaches further down where the window is narrow)

    // The pointer on a category shows its options at once, but not on the way past it to another place.
    void SideFollowPointer()
    {
        if (_keys || HasPrompt || _openDropdownKey != null || _pressed != "") { _sideOver = ""; return; }
        if (_hover.StartsWith("set:") || _hover.StartsWith("vol:") || _hover.StartsWith("update:") || _hover.StartsWith("storage:")) { _sideColumn = false; _sideOver = ""; return; }
        if (!_hover.StartsWith("tab:") || !int.TryParse(_hover[4..], out int tab)) { _sideOver = ""; return; }
        if (_hover != _sideOver) (_sideOver, _sideOverAt) = (_hover, Now);
        if (tab == _settingsTab) { _sideColumn = true; return; }
        if (Now - _sideOverAt < .06 && FrozenTime == null) return;
        SideShow(tab); _sideColumn = true;
    }
    void SideShow(int tab) { string hover = _hover; OpenSettingsPage(tab); _hover = hover; }

    void PaintSettingsColumn(Graphics g, int W, int H)
    {
        float s = _s; var (x, w, _, _) = SideLayout(W); int[] tabs = SideTabs();
        float top = SideTop(W), room = H - StatusH * s - 18 * s - top, pitch = Math.Min(70 * s, room / tabs.Length), h = pitch - 12 * s;
        bool marks = w < 100 * s; int at = Array.IndexOf(tabs, _settingsTab);
        float since = OptSinceIn("column:" + _settingsTab);
        foreach (int i in Enumerable.Range(0, tabs.Length).OrderBy(i => i == at))   // (the chosen one last: its frame lies over its neighbours)
        {
            string name = _settingsTabs[tabs[i]].Name; bool on = i == at, here = on && _sideColumn;
            float y = MathF.Round(top + i * pitch), hover = on ? 0 : MathF.Round(Hov("tab:" + tabs[i], _hover == "tab:" + tabs[i]) * 5) / 5;
            var st = g.Save(); if (here) { Lean(g); OptFrame(g, x, y, w, h, since); }
            Still(g, $"category:{name}:{on}:{here}:{hover}:{marks}", x, y, w, h, 20 * s, (d, l, t) => PaintCategory(d, name, l, t, w, h, on, here, hover, marks));
            if (here) OptFlash(g, x, y, w, h, since);
            g.Restore(st);
            AddHit("tab:" + tabs[i], x - 6 * s, y - (pitch - h) / 2, w + 12 * s, pitch);
        }
        if (_sideColumn && at >= 0) _help = OpenSmash.Launcher.UiLocale.Text(PageHelp(TabGroup(tabs[at])));
    }
    // (its own clock: the options' frame has the other one)
    string _sideId = ""; double _sideAt = -10;
    float OptSinceIn(string id) { if (id != _sideId && !_warming) (_sideId, _sideAt) = (id, _sideId == "" ? -10 : Now); return (float)(Now - _sideAt); }

    void PaintCategory(Graphics g, string name, float x, float y, float w, float h, bool on, bool here, float hover, bool marks)
    {
        float s = _s, block = marks ? w : h * 1.12f, tip = 15 * s;
        Color body = on ? Vivid(PageColor()) : ArtworkTheme.Mix(OptPale, Color.White, .7f * hover);
        if (!here)
        {
            OptEdge(g, x, y, w, h);
            if (on) { Poly(g, OptInk, (x + w, y + h / 2 - tip - 3 * s), (x + w + tip + 3 * s, y + h / 2), (x + w, y + h / 2 + tip + 3 * s)); Poly(g, body, (x + w - 1, y + h / 2 - tip), (x + w + tip, y + h / 2), (x + w - 1, y + h / 2 + tip)); }
        }
        using (var b = new SolidBrush(A(body))) g.FillRectangle(b, x, y, w, h);
        var clip = g.Save(); g.SetClip(new RectangleF(x, y, w, h), CombineMode.Intersect);
        if (on) Hatch(g, x, y, w, h, .1f, 7);
        if (!marks) Poly(g, on ? Color.Black : OptBlock, (x, y), (x + block + h * .2f, y), (x + block - h * .2f, y + h), (x, y + h));
        g.Restore(clip);
        float z = h * .58f; DrawMarkIn(g, PageMark(name), x + (marks ? w / 2 : block * .47f) - z / 2, y + (h - z) / 2, z, on ? Color.White : OptMark);
        if (marks) return;
        float left = x + block + 16 * s, room = x + w - left - 14 * s;
        var (lines, px, _) = OptName(name, 23 * s, room);
        for (int i = 0; i < lines.Length; i++)
            PaintWord(g, lines[i], left + WordWidth(lines[i], px) / 2, y + h / 2 + (i - (lines.Length - 1) / 2f) * px * 1.1f, px, on ? Color.White : OptInk, on ? 1 : 0);
    }

    // The arrows: up and down through the categories, right or Enter into the options, left or Back out of them again.
    // null: as on every page of options.
    bool? HandleColumnKey(Key key)
    {
        if (_openDropdownKey != null || key is Key.PageUp or Key.PageDown) return null;
        int[] tabs = SideTabs(); int at = Array.IndexOf(tabs, _settingsTab);
        if (_sideColumn)
        {
            if (key is not (Key.Up or Key.Down or Key.Left or Key.Right or Key.Enter)) return false;
            _keys = true; _hover = "";
            if (key is Key.Right or Key.Enter) { _sideColumn = false; _sel = Math.Max(SectionStart(_settingsTab), FirstOn()); _settingsScroll = 0; return true; }
            int to = key == Key.Up ? at - 1 : key == Key.Down ? at + 1 : -1;
            if (to < 0 || to >= tabs.Length) Bump(key); else SideShow(tabs[to]);
            return true;
        }
        if (key == Key.Escape) { CloseSettingsPage(); return true; }
        if (key != Key.Left) return null;
        if (HandleFocusKey(key)) return true;   // (Update and Storage: their buttons)
        var visible = GetVisibleSettings(); int start = SectionStart(_settingsTab), count = _settingsTabs[_settingsTab].SettingKeys.Count(SettingVisible);
        if (_sel >= start && _sel < start + count && (visible[_sel].Slider || _pillRows.Contains(visible[_sel].Key))) return null;   // (its choices)
        _keys = true; CloseSettingsPage(); return true;
    }
    int FirstOn()
    {
        var visible = GetVisibleSettings(); int start = SectionStart(_settingsTab), count = _settingsTabs[_settingsTab].SettingKeys.Count(SettingVisible);
        for (int i = start; i < start + count; i++) if (SettingOn(visible[i])) return i;
        return start;
    }
}
