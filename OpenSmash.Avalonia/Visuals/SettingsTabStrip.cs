using System.Drawing;
using System.Linq;

namespace OpenSmash.Visuals;

// Settings' pages and their groups, and what boxes and switches are drawn with. Each page has a tile on Settings' first
// screen (SettingsMenu.cs); pages that share a Group have one tile, and tabs on the page itself (Manage Install: Update,
// DLC, Storage). _settingsTabs stays one flat list, so "tab:N" and the panels found by a page's Name work as before.
public sealed partial class ClassicSurface
{
    const string ManageInstallGroup = "Manage Install";

    string TabGroup(int t) => _settingsTabs[t].Group ?? _settingsTabs[t].Name;
    string TabLabel(int t) => _settingsTabs[t].Label ?? _settingsTabs[t].Name;

    /// <summary>the list's entries: each group's first tab, in order (a group's tabs are next to each other)</summary>
    int[] SettingsGroupStarts() =>
        Enumerable.Range(0, _settingsTabs.Length).Where(t => t == 0 || TabGroup(t) != TabGroup(t - 1)).ToArray();

    /// <summary>the tabs of tab's group, tab itself among them</summary>
    int[] SettingsGroupMembers(int tab)
    {
        if (tab < 0 || tab >= _settingsTabs.Length) return System.Array.Empty<int>();
        string g = TabGroup(tab);
        return Enumerable.Range(0, _settingsTabs.Length).Where(t => TabGroup(t) == g).ToArray();
    }

    // A name, or a value: smaller, down to 80%, when it is too long for its place, then cut with "…".
    (Font Font, string Text) FitNav(Graphics g, string name, float px, float room, bool bold = true)
    {
        Font font = FB(px, bold);
        float w = ArtworkTheme.TextWidth(g, name, font);
        if (w > room) font = FB(px * Math.Max(0.8f, MathF.Floor(room / w * 20) / 20), bold);
        return (font, FitValue(g, name, font, 0, room));
    }

    // ---------------------------------------------------------------------------
    // What a settings page is drawn with: thin lines, rounded outlines and the body font in sentence case

    Color OnAccent => ArtworkTheme.OnAccent;
    static float Luminance(Color c) => Visuals.ArtworkTheme.Luminance(c);

    void SettingsLine(Graphics g, float x1, float x2, float y)
    {
        using var pen = new Pen(A(ArtworkTheme.Fade(ArtworkTheme.Text, 0.2f)), Math.Max(1, _s));
        g.DrawLine(pen, x1, y, x2, y);
    }

    // The outline of a list, a text box or a button (active: open or being typed in).
    // A text box in such a field: only its letters. (While it has the focus or the pointer, the theme would draw a dark box of its own over it.)
    static void Bare(Avalonia.Controls.TextBox box)
    {
        box.Background = Avalonia.Media.Brushes.Transparent;
        foreach (string state in new[] { "PointerOver", "Focused" })
        {
            box.Resources["TextControlForeground" + state] = box.Foreground;
            foreach (string part in new[] { "TextControlBackground", "TextControlBorderBrush" }) box.Resources[part + state] = Avalonia.Media.Brushes.Transparent;
        }
        box.Resources["TextControlBorderThemeThicknessFocused"] = new Avalonia.Thickness(0);
    }
    void SettingsBox(Graphics g, float x, float y, float w, float h, float hover, bool active = false, bool enabled = true)
    {
        float s = _s;
        float k = (active ? 3.5f : 2) * s;
        using (var b = new SolidBrush(A(active ? FrameOrange : ArtworkTheme.Fade(SlateEdge, enabled ? 1 : .4f)))) g.FillRectangle(b, x - k, y - k, w + 2 * k, h + 2 * k);
        using (var b = new SolidBrush(A(ArtworkTheme.Mix(ArtworkTheme.Bg3, ArtworkTheme.Bg2, enabled ? 1 - .5f * hover : 0)))) g.FillRectangle(b, x, y, w, h);
    }

    // An On / Off switch, its right end at right. (The knob sits on the saved value even when the row is dimmed, and only
    // the colour fades.)
    const float SwitchW = 58, SwitchH = 24;
    // (mixed: a mod whose parts are not all on or all off; its knob is in the middle)
    void SettingsSwitch(Graphics g, float right, float y, float h, bool on, float hover, bool enabled = true, bool mixed = false)
    {
        float s = _s, w = SwitchW * s, sh = SwitchH * s;
        PaintPill(g, mixed ? "Some" : on ? "On" : "Off", right - w, y + (h - sh) / 2, w, sh, on || mixed, enabled);
    }

    // The mark of the chosen line of a list.
    void PaintTick(Graphics g, float cx, float cy)
    {
        float s = _s;
        using var pen = new Pen(A(ArtworkTheme.Accent), Math.Max(1.4f, 2 * s));
        g.DrawLines(pen, new[] { new PointF(cx - 5 * s, cy), new PointF(cx - 1.5f * s, cy + 3.5f * s), new PointF(cx + 5 * s, cy - 4 * s) });
    }
}
