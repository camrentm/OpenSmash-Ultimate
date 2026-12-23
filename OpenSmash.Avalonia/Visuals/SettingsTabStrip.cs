using System.Drawing;
using System.Linq;

namespace OpenSmash.Visuals;

// Settings' list of tabs, down the left side of the page, and what its pages are drawn with. The everyday tabs come first
// (Game, Display & Graphics, Controls, Online, Privacy); Manage install sits apart under them. Tabs that share a Group are
// one entry, with their own names listed under it while the group is open (Manage install: Update, DLC, Storage).
// _settingsTabs stays one flat list, so Left / Right, "tab:N" and the panels found by a tab's Name work as before.
// (Same in OpenSmash.Launcher's LauncherForm.SettingsTabs.cs.)
public sealed partial class ClassicSurface
{
    const string ManageInstallGroup = "Manage install";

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

    /// <summary>where a settings page starts, right of the list, for a page x to x + cw wide. A window too narrow for the
    /// names (Windows Snap's halves) keeps only the list's icons.</summary>
    float SettingsNavWidth(float cw) => (cw < 640 * _s ? 56 : 216) * _s;
    float SettingsPageX(float x, float cw) => x + SettingsNavWidth(cw) + (cw < 640 * _s ? 32 : 48) * _s;

    // The list of tabs, from top to bottom at x; a line at its right side sets it apart from the page.
    void PaintSettingsNav(Graphics g, float x, float cw, int active, float top, float bottom)
    {
        float s = _s, w = SettingsNavWidth(cw), itemH = 44 * s, gap = 12 * s, icon = 20 * s;
        bool narrow = cw < 640 * s;
        string activeGroup = active < _settingsTabs.Length ? TabGroup(active) : "";
        float y = top;
        bool side = false;
        foreach (int t in SettingsGroupStarts())
        {
            if (_settingsTabs[t].Side && !side)
            {   // (Manage install: tools, not settings, so a gap and a short line before it)
                side = true;
                y += 12 * s;
            }
            int[] members = SettingsGroupMembers(t);
            string id = members.Length > 1 ? $"tabg:{t}" : $"tab:{t}", name = TabGroup(t);
            bool on = name == activeGroup;
            float hv = ArtworkTheme.Ease(Hov(id, _hover == id));
            // a pale tile with its mark at the left; the open one black and in the page's colour, framed
            float block = narrow ? w : 46 * s;
            if (on) SelectFrame(g, x, y, w, itemH);
            else using (var b = new SolidBrush(A(SlateEdge))) g.FillRectangle(b, x - 1.5f * s, y - 1.5f * s, w + 3 * s, itemH + 3 * s);
            using (var b = new SolidBrush(A(on ? ArtworkTheme.Accent : ArtworkTheme.Mix(Pale, Color.White, hv)))) g.FillRectangle(b, x, y, w, itemH);
            Poly(g, on ? Color.Black : ArtworkTheme.Mix(Pale, Color.FromArgb(255, 176, 186, 198), .7f), (x, y), (x + block, y), (x + block - (narrow ? 0 : 10 * s), y + itemH), (x, y + itemH));
            Color ink = A(on ? Color.White : Color.FromArgb(255, 40, 48, 56));
            SettingsIcon(g, name, narrow ? x + (w - icon) / 2 : x + 11 * s, y + (itemH - icon) / 2, icon, on ? ink : A(ArtworkTheme.Accent));
            if (!narrow)
            {
                var (font, text) = FitNav(g, name, 15.5f * s, w - block - 18 * s);
                ArtworkTheme.Label(g, text, font, ink, x + block + 8 * s, y, itemH);
            }
            AddHit(id, x, y, w, itemH);
            y += itemH + gap;
            if (!on || members.Length < 2) continue;

            // the open group's own pages, under it
            foreach (int m in members)
            {
                float subH = 30 * s;
                string sub = $"tab:{m}";
                bool open = m == active;
                float sh = ArtworkTheme.Ease(Hov(sub, _hover == sub));
                float tx = narrow ? x : x + 50 * s;
                var (font, text) = FitNav(g, TabLabel(m), (narrow ? 11 : 14) * s, x + w - tx, open);
                Color c = A(open ? ArtworkTheme.Text : ArtworkTheme.Mix(ArtworkTheme.Muted, ArtworkTheme.Text, sh));
                ArtworkTheme.Label(g, text, font, c, tx, y, subH, 0, narrow ? StringAlignment.Center : StringAlignment.Near, w);
                if (open) using (var b = new SolidBrush(A(ArtworkTheme.Accent))) g.FillRectangle(b, narrow ? x : x + 25 * s, y + 6 * s, Math.Max(2, 2 * s), subH - 12 * s);
                AddHit(sub, x, y, w, subH);
                y += subH;
            }
            y += gap;
        }
    }

    // A name in the list, or a row's value: smaller, down to 80%, when it is too long for its place, then cut with "…".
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

    // The page's name over its rows, with a line under it: the list starts at the returned height.
    float PaintSettingsTitle(Graphics g, string name, float x, float cw, float top)
    {
        return top + 4 * _s;   // (its name is in the band over the page)
#pragma warning disable CS0162
        float s = _s, h = 36 * s;
        Font font = FB(28 * s, true);
        float w = ArtworkTheme.TextWidth(g, name, font);
        if (w > cw) font = FB(28 * s * Math.Max(0.6f, cw / w), true);
        ArtworkTheme.Label(g, name, font, A(ArtworkTheme.Text), x, top, h);
        SettingsLine(g, x, x + cw, top + h + 14 * s);
        return top + h + 15 * s;
    }

    // The outline of a list, a text box or a button (active: open or being typed in).
    void SettingsBox(Graphics g, float x, float y, float w, float h, float hover, bool active = false, bool enabled = true)
    {
        float s = _s;
        float k = (active ? 3.5f : 2) * s;
        using (var b = new SolidBrush(A(active ? FrameOrange : ArtworkTheme.Fade(SlateEdge, enabled ? 1 : .4f)))) g.FillRectangle(b, x - k, y - k, w + 2 * k, h + 2 * k);
        using (var b = new SolidBrush(A(ArtworkTheme.Mix(ArtworkTheme.Bg3, ArtworkTheme.Bg2, enabled ? 1 - .5f * hover : 0)))) g.FillRectangle(b, x, y, w, h);
    }

    // A button of a settings page: outlined, or filled with the accent for the page's main action.
    void SettingsButton(Graphics g, string label, float x, float y, float w, float h, bool primary, float hover, bool enabled, float px, float press = 0)
        => ArtworkTheme.ButtonAnimated(g, label, x, y, w, h, _s, primary, hover, enabled, px, _alpha, press);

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

    // The list's icons, drawn as lines in a 20 x 20 box.
    void SettingsIcon(Graphics g, string tab, float x, float y, float size, Color color)
    {
        float u = size / 20;
        using var pen = new Pen(color, Math.Max(1.2f, 1.6f * u));
        using var fill = new SolidBrush(color);
        void Line(float x1, float y1, float x2, float y2) => g.DrawLine(pen, x + x1 * u, y + y1 * u, x + x2 * u, y + y2 * u);
        void Round(float bx, float by, float w, float h, float r) { using var p = ArtworkTheme.RoundRect(x + bx * u, y + by * u, w * u, h * u, r * u); g.DrawPath(pen, p); }
        void Arc(float cx, float cy, float r, float from, float sweep) { using var p = new GraphicsPath(); p.AddArc(x + (cx - r) * u, y + (cy - r) * u, 2 * r * u, 2 * r * u, from, sweep); g.DrawPath(pen, p); }
        void Dot(float cx, float cy, float r) => g.FillEllipse(fill, x + (cx - r) * u, y + (cy - r) * u, 2 * r * u, 2 * r * u);
        switch (tab)
        {
            case "Game":   // a gear
                var teeth = new List<PointF>();
                for (int i = 0; i < 8; i++)
                    foreach (var (turn, r) in new[] { (-0.30f, 6.8f), (-0.19f, 9.2f), (0.19f, 9.2f), (0.30f, 6.8f) })
                    {
                        float a = MathF.PI / 4 * i + turn;
                        teeth.Add(new PointF(x + (10 + r * MathF.Sin(a)) * u, y + (10 - r * MathF.Cos(a)) * u));
                    }
                using (var p = new GraphicsPath()) { p.AddPolygon(teeth.ToArray()); g.DrawPath(pen, p); }
                Arc(10, 10, 2.9f, 0, 360);
                break;
            case "Display & Graphics":   // a monitor
                Round(1, 2.5f, 18, 12, 1.5f); Line(10, 14.5f, 10, 18); Line(5.5f, 18, 14.5f, 18);
                break;
            case "Controls":   // a gamepad
                Round(0.8f, 4.5f, 18.4f, 11, 5); Line(4, 10, 8, 10); Line(6, 8, 6, 12); Dot(12.6f, 11.4f, 1.2f); Dot(15.2f, 8.7f, 1.2f);
                break;
            case "Online":   // radio waves
                Arc(10, 16, 13, 226, 88); Arc(10, 16, 8.8f, 226, 88); Arc(10, 16, 4.6f, 226, 88); Dot(10, 16, 1.5f);
                break;
            case "Privacy":   // a lock
                Round(3, 8.8f, 14, 9.7f, 1.5f); Arc(10, 5.8f, 4, 180, 180); Line(6, 5.8f, 6, 8.8f); Line(14, 5.8f, 14, 8.8f); Dot(10, 13.6f, 1.4f);
                break;
            case ManageInstallGroup:   // an arrow into a tray
                Line(10, 1.5f, 10, 12.5f); Line(5.8f, 8.3f, 10, 12.5f); Line(14.2f, 8.3f, 10, 12.5f);
                Line(2, 12.5f, 2, 18); Line(2, 18, 18, 18); Line(18, 18, 18, 12.5f);
                break;
            default:   // (SSBU Arena, on Windows) crossed swords
                Line(2.5f, 2.5f, 14.5f, 14.5f); Line(17.5f, 2.5f, 5.5f, 14.5f); Line(11.8f, 17.2f, 17.2f, 11.8f); Line(8.2f, 17.2f, 2.8f, 11.8f);
                break;
        }
    }
}
