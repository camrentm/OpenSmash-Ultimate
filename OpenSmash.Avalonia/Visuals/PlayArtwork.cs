// The Play page, the launcher's first, as the game's main menu: one large panel for each way to play (without mods, with
// them, HDR and SSBU Arena; the last two on Windows only: HdrArtwork.cs). A panel opens that way's own
// menu, where its choices are: play, a private room, install and so on.
using System.Drawing;
using System.Globalization;
using Avalonia.Input;
using OpenSmash.Core;

namespace OpenSmash.Visuals;

public sealed partial class ClassicSurface
{
    /// <summary>one choice in a panel's menu (with no Id only shown, as how far a job is); Help is the line about it in the help bar</summary>
    readonly record struct PlayItem(string Id, string Label, string Help, bool Main = false, bool On = true);
    /// <summary>a panel and its menu: Short is the panel's line, Line what the menu says; Percent below 0 is no bar</summary>
    sealed record PlayMenu(string Id, string Title, string Help, string Short, string Line, PlayItem[] Items, string Detail = "", int Percent = -1);

    string _playOpen = "";   // (the panel whose menu is open; "": all of them)
    double _playOpenAt;
    bool _playRows;   // (a narrow window: the panels one under the other)
    bool _lastHdr;   // (the game was last started with HDR)
    internal bool ArenaSupported = OperatingSystem.IsWindows();   // (SSBU Arena has no Linux or macOS build)
    bool RankedShown => CompetitiveOn && ArenaSupported;

    PlayMenu[] PlayMenus()
    {
        const string together = "Play with friends by sharing a room code.";
        var menus = new List<PlayMenu>
        {
            new("vanilla", "Vanilla", "Play without mods.", "", "OpenSmash without mods",
                [new("play:vanilla", "Play", "Start the game without mods.", true, !Busy), new("play:vanilla:room", "Private room", together, On: !Busy)]),
            new("mods", "Modded", "Play with your mods on.", ModdedLine(), ModdedLine(),
                [new("play:mods", "Play", "Start the game with your mods on.", true, !Busy), new("play:mods:room", "Private room", together, On: !Busy)]),
        };
        if (HdrSupported) menus.Add(HdrMenu());
        if (RankedShown) menus.Add(RankedMenu());
        return menus.ToArray();
    }

    // Every control the arrows reach, in reading order: the panels, or the open menu's choices.
    string[] PlayChoices => PlayMenus() is var menus && menus.FirstOrDefault(m => m.Id == _playOpen) is { } open
        ? open.Items.Any(i => i.Id != "") ? open.Items.Where(i => i.Id != "").Select(i => i.Id).ToArray() : ["play:back"] : menus.Select(m => "play:open:" + m.Id).ToArray();
    static bool OnPlayCard(string id) => id.StartsWith("play:") || id.StartsWith("hdr:");

    string ModdedLine()
    {
        int on = _mods.Count(m => m.Enabled);
        return _mods.Count == 0 ? "No mods yet" : on == 1 ? "1 mod on" : OpenSmash.Launcher.UiLocale.Format("{0} mods on", on);
    }

    // SSBU Arena's ranked 1v1, with the player's own tier and rating once they are on the board.
    PlayMenu RankedMenu()
    {
        bool there = Community.ArenaExe != null;
        string standing = MyRankedRow() is { } mine ? (mine.Tier != "" ? mine.Tier : UiLocaleText("Unranked")) + "  \u00B7  " + RankedBoard.RatingShown(mine) : "";
        return new("arena", "Ranked", "Play ranked 1v1 in SSBU Arena.", standing != "" ? standing : there ? "SSBU Arena" : "Not installed", "Ranked 1v1 in SSBU Arena",
            [new("play:arena", there ? "Open SSBU Arena" : "Get SSBU Arena", there ? "Open SSBU Arena's own window." : "Open SSBU Arena's website.", true)], standing);
    }

    internal void OpenPlayMenu(string id)
    {
        string from = _playOpen;
        _playOpen = id; _playOpenAt = Now; _hover = ""; _sel = 0;
        if (id == "") _sel = Math.Max(0, Array.IndexOf(PlayChoices, "play:open:" + from));   // (back on the panel it came from)
    }

    void OpenPlayPage()
    {
        if (!_built) { Navigate("setup"); return; }   // (the game is gone since the launcher opened)
        if (ArenaSupported) Community.ArenaExe = ArenaEdition.Find();
        Navigate("play");
        _sel = Math.Max(0, Array.IndexOf(PlayChoices, "play:open:" + (_lastHdr && HdrSupported ? "hdr" : _launchMode)));   // (the last one started)
    }

    bool ActivatePlayHit(string id)
    {
        if (id.StartsWith("play:open:")) { OpenPlayMenu(id[10..]); return true; }
        if (ActivateHdr(id)) return true;   // (HdrArtwork.cs)
        switch (id)
        {
            case "play:back": OpenPlayMenu(""); return true;
            case "play:vanilla":
            case "play:mods":
                if (!Busy) { SetLaunchMode(id == "play:vanilla" ? "vanilla" : "mods"); ActionRequested?.Invoke("play"); }
                return true;
            case "play:vanilla:room":
            case "play:mods:room":   // (MainWindow.HostJoin.cs: a private room by code, without mods or with them)
                if (!Busy) ActionRequested?.Invoke(id == "play:vanilla:room" ? "hostjoin:vanilla" : "hostjoin:mods");
                return true;
            case "play:arena": if (ArenaSupported) ActionRequested?.Invoke("community:arena"); return true;
            default: return false;
        }
    }

    // Remembered in build/launch_mode.txt.
    internal void SetLaunchMode(string mode)
    {
        if (PrivatePlay != null) return;   // (a private room's start leaves the choice as it was)
        _lastHdr = mode == "hdr";   // (only remembered: Play's own mode stays as it was, as on Windows)
        if (!_lastHdr) _launchMode = mode;
        if (Project == null) return;
        try
        {
            Directory.CreateDirectory(Project.PathIn("build"));
            File.WriteAllText(Project.PathIn("build", "launch_mode.txt"), mode + "\n");
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { }   // (not remembered; still plays)
    }

    bool HandlePlayKey(Key key)
    {
        var choices = PlayChoices;
        int n = choices.Length, at = Math.Clamp(_sel, 0, n - 1);
        bool stacked = _playOpen != "" || _playRows || n < 3;   // (else two over two)
        switch (key)
        {
            case Key.Escape or Key.Back or Key.Left when _playOpen != "": OpenPlayMenu(""); break;
            case Key.Left: _sel = Math.Max(0, at - 1); break;
            case Key.Right: _sel = _playOpen != "" ? at : Math.Min(n - 1, at + 1); break;
            case Key.Up: _sel = stacked ? Math.Max(0, at - 1) : at >= 2 ? at - 2 : at; break;
            case Key.Down: _sel = stacked ? Math.Min(n - 1, at + 1) : at < 2 ? Math.Min(n - 1, at + 2) : at; break;
            case Key.Enter: Activate(OnPlayCard(_hover) ? _hover : choices[at]); break;
            default: return false;
        }
        _keys = true; _hover = "";
        return true;
    }

    static Color PanelColor(string id) => id switch { "vanilla" => VanillaRed, "mods" => ModdedBlue, "hdr" => HdrGreen, _ => RankedOrange };
    static string UiLocaleText(string t) => OpenSmash.Launcher.UiLocale.Text(t);

    void PaintPlayPage(Graphics g, int W, int H)
    {
        float s = _s, top = HeaderH * s, bottom = H - StatusH * s;
        using (var b = new SolidBrush(Color.Black)) g.FillRectangle(b, 0, top, W, H - top);
        _playRows = W < 1050 * s;
        var menus = PlayMenus();
        if (menus.FirstOrDefault(m => m.Id == _playOpen) is { } open) PaintPlayMenu(g, open, W, top, bottom);
        else PaintPlayPanels(g, menus, W, top, bottom);
    }

    // A slanted panel takes clicks where it is drawn: in slices, since a hit is a rectangle.
    void AddPolyHit(string id, (float X, float Y)[] at)
    {
        const int slices = 12;
        float y0 = at.Min(p => p.Y), h = (at.Max(p => p.Y) - y0) / slices;
        (float L, float R) At(float y)
        {
            float l = float.MaxValue, r = float.MinValue;
            for (int k = 0; k < at.Length; k++)
            {
                var (p, q) = (at[k], at[(k + 1) % at.Length]);
                if (p.Y > y == q.Y > y) continue;
                float x = p.X + (y - p.Y) / (q.Y - p.Y) * (q.X - p.X);
                l = Math.Min(l, x); r = Math.Max(r, x);
            }
            return (l, r);
        }
        for (int i = 0; i < slices; i++)
        {   // (no wider than the panel at the slice's top and bottom, so that it never reaches the next panel)
            var (a, b) = (At(y0 + (i + .01f) * h), At(y0 + (i + .99f) * h));
            float l = Math.Max(a.L, b.L), r = Math.Min(a.R, b.R);
            if (r > l) AddHit(id, l, y0 + i * h, r - l, h);
        }
    }

    // The panels: two over two round the emblem, or one under the other in a narrow window.
    void PaintPlayPanels(Graphics g, PlayMenu[] menus, int W, float top, float bottom)
    {
        float s = _s, gap = 9 * s, t = (float)(Now - Math.Max(_viewAt, _playOpenAt)), full = bottom - top;
        int n = menus.Length;
        string at = _hover.StartsWith("play:open:") ? _hover : "play:open:" + menus[Math.Clamp(_sel, 0, n - 1)].Id;
        float mid = top + full * (n < 3 ? 1 : .5f), cx = W * .5f, cy = n < 3 ? top + full / 2 : mid, r = 92 * s;
        var shapes = new List<(float X, float Y)[]>();
        var rooms = new List<RectangleF>();   // (where a panel's words go)
        if (_playRows)
        {
            float h = (full - gap * (n - 1)) / n, k = 14 * s;
            for (int i = 0; i < n; i++)
            {
                float y = top + i * (h + gap), u = i == 0 ? 0 : k, d = i == n - 1 ? 0 : k;
                shapes.Add([(0, y + u), (W, y - u), (W, y + h - d), (0, y + h + d)]);
                rooms.Add(new(40 * s, y, W - 80 * s, h));
            }
        }
        else
        {
            float a = cx + 34 * s, b = n < 3 ? cx - 34 * s : cx + 4 * s, d = cx - 26 * s, y1 = mid - (n < 3 ? 0 : gap / 2), y2 = mid + gap / 2;
            shapes.Add([(0, top), (a - gap, top), (b - gap, y1), (0, y1)]);
            shapes.Add([(a, top), (W, top), (W, y1), (b, y1)]);
            if (n == 3) shapes.Add([(0, y2), (W, y2), (W, bottom), (0, bottom)]);
            if (n >= 4) { shapes.Add([(0, y2), (b - gap, y2), (d - gap, bottom), (0, bottom)]); shapes.Add([(b, y2), (W, y2), (W, bottom), (d, bottom)]); }
            float side = cx - r - 20 * s;
            rooms.AddRange([new(24 * s, top, side - 24 * s, y1 - top), new(W - side, top, side - 24 * s, y1 - top),
                n == 3 ? new(24 * s, y2 + r * .7f, W - 48 * s, bottom - y2 - r * .7f) : new(24 * s, y2, side - 24 * s, bottom - y2), new(W - side, y2, side - 24 * s, bottom - y2)]);
        }
        for (int i = 0; i < n; i++)
        {
            var m = menus[i];
            string id = "play:open:" + m.Id;
            bool on = id == at;
            if (on) _help = UiLocaleText(m.Help);
            float e = ArtworkTheme.Ease(Hov(id, on)), up = ArtworkTheme.Ease(Clamp01((t - i * .05f) / .35f));
            var st = g.Save(); g.TranslateTransform((i % 2 == 0 ? -1 : 1) * 60 * s * (1 - up), 0);
            PaintPanel(g, shapes[i], PanelColor(m.Id), 11 + i * 7, e);
            using (new Scheme(ArtworkTheme, PanelColor(m.Id), Color.White, Slate)) PaintPanelName(g, m, rooms[i], _playRows, e);
            g.Restore(st);
            AddPolyHit(id, shapes[i]);
        }
        if (_playRows) return;
        void Disc(float rr, Color c) { using var b = new SolidBrush(c); g.FillEllipse(b, cx - rr, cy - rr, 2 * rr, 2 * rr); }
        Disc(r + gap, Color.Black); Disc(r, FrameOrange); Disc(r - 4 * s, Color.White); Disc(r - 15 * s, Color.FromArgb(255, 22, 27, 33));
        if (_logo != null) { float m = 98 * s; g.DrawImage(_logo, new RectangleF((int)(cx - m / 2), (int)(cy - m / 2), (int)m, (int)m), 1); }
    }

    // The panel's mark, very large and faint behind its name, cut off by the panel's edges.
    void PaintPanelMark(Graphics g, string id, (float X, float Y)[] at, Color c)
    {
        using var path = PolyPath(at);
        var box = path.GetBounds();
        float size = Math.Max(box.Height, Math.Min(box.Width, box.Height * 1.2f)) * 1.05f, inset = 24 * _s;
        var st = g.Save();
        g.SetClip(new RectangleF(box.X + inset / 2, box.Y + inset / 2, box.Width - inset, box.Height - inset)); g.SetClip(path, CombineMode.Intersect);
        PanelIcon(g, id, box.Right - size * .86f, box.Y + (box.Height - size) / 2 + size * .08f, size, ArtworkTheme.Mix(c, Color.White, .13f));
        g.Restore(st);
    }

    // A panel's mark and name in the middle of it, larger while it is selected, and its line under them.
    void PaintPanelName(Graphics g, PlayMenu m, RectangleF room, bool row, float e)
    {
        float s = _s, px = (row ? 44 : 60) * s * (1 + .05f * e), mark = px * 1.05f, space = px * .3f, lineH = 26 * s;
        float w = ArtworkTheme.TextWidth(g, m.Title, FB(px, true));
        float fit = Math.Min(1, room.Width / (mark + space + w)); px *= fit; mark *= fit; space *= fit; w *= fit;
        float cap = ArtworkTheme.Caps(FB(px, true)).Cap, x = row ? room.X : room.X + (room.Width - mark - space - w) / 2, y = room.Y + (room.Height - cap) / 2 - 12 * s;
        PanelIcon(g, m.Id, x, y + (cap - mark) / 2, mark);
        BigName(g, m.Title, x + mark + space, y, px);
        if (m.Short == "") return;
        var (f, text) = FitNav(g, m.Short, 17 * s, room.Width);
        ArtworkTheme.Label(g, text, f, A(Color.White), row ? x + mark + space : room.X, y + cap + 18 * s, lineH, 0, row ? StringAlignment.Near : StringAlignment.Center, row ? 0 : room.Width);
        if (m.Percent < 0) return;
        float bw = Math.Min(300 * s, room.Width), bx = row ? x + mark + space : room.X + (room.Width - bw) / 2;
        PaintPanelBar(g, m.Percent, bx, y + cap + 48 * s, Math.Min(bw, room.Right - bx));
    }

    void PaintPanelBar(Graphics g, int percent, float x, float y, float w)
    {
        float h = 10 * _s, k = 2.5f * _s;
        using (var b = new SolidBrush(A(Color.Black))) g.FillRectangle(b, x - k, y - k, w + 2 * k, h + 2 * k);
        using (var b = new SolidBrush(A(FrameYellow))) g.FillRectangle(b, x, y, w * Math.Clamp(percent, 0, 100) / 100f, h);
    }

    // A panel's own menu: the panel at the left with what there is to know, and its choices as slanted bars beside it (under
    // it in a narrow window), the main one the largest.
    void PaintPlayMenu(Graphics g, PlayMenu m, int W, float top, float bottom)
    {
        float s = _s, gap = 9 * s, t = (float)(Now - _playOpenAt), full = bottom - top, grow = ArtworkTheme.Ease(Clamp01(t / .3f));
        Color c = PanelColor(m.Id);
        int n = m.Items.Length;
        // the panel's edge towards the choices, at a height y
        float split = n == 0 ? W * 1.2f : W * .46f, lean = 120 * s;
        float Edge(float y) => split + lean / 2 - lean * (y - top) / full;
        float headH = _playRows ? full * (n > 2 ? .36f : .42f) : full, k = 14 * s;
        (float X, float Y)[] shape = _playRows ? [(0, top), (W, top), (W, top + headH - k), (0, top + headH + k)] : [(0, top), (Edge(top), top), (Edge(bottom), bottom), (0, bottom)];
        var st = PushFade(g, grow, 0);
        PaintPanel(g, shape, c, 11, 0);
        if (!_playRows) PaintPanelMark(g, m.Id, shape, c);
        var room = _playRows ? new RectangleF(40 * s, top + 40 * s, W - 80 * s, headH - 50 * s) : new RectangleF(Math.Min(Gutter, 72) * s, top, (n == 0 ? W * .6f : split) - lean / 2 - Math.Min(Gutter, 72) * s - 10 * s, full);
        using (new Scheme(ArtworkTheme, c, Color.White, Slate)) PaintPlayAbout(g, m, room);
        PopFade(g, st);

        // the way back, in the corner as on the other pages
        float hv = ArtworkTheme.Ease(Hov("play:back", _hover == "play:back" || n == 0 && _keys)), bw = 64 * s, bh = 46 * s;
        Poly(g, ArtworkTheme.Mix(Color.Black, c, .9f * hv), (0, top), (bw, top), (bw - 14 * s, top + bh), (0, top + bh));
        PaintBackArrow(g, (bw - 14 * s) / 2, top + bh / 2);
        AddHit("play:back", 0, top, bw, bh);
        if (n == 0) return;

        var choices = m.Items.Where(i => i.Id != "").Select(i => i.Id).ToArray();
        string at = choices.Length == 0 ? "" : choices.Contains(_hover) ? _hover : choices[Math.Clamp(_sel, 0, choices.Length - 1)];
        float from = _playRows ? top + headH + gap : top, all = bottom - from - gap * (n - 1), weights = m.Items.Sum(i => i.Main ? 1.7f : 1f), y = from;
        for (int i = 0; i < n; i++)
        {
            var item = m.Items[i];
            float h = all * (item.Main ? 1.7f : 1f) / weights, tilt = _playRows ? k : 0, up = ArtworkTheme.Ease(Clamp01((t - .06f - i * .06f) / .3f));
            bool on = item.Id != "" && item.Id == at;
            if (on) _help = UiLocaleText(item.Help);
            float e = item.On && item.Id != "" ? ArtworkTheme.Ease(Hov(item.Id, on)) : 0, last = i == n - 1 ? 0 : tilt;
            (float X, float Y)[] bar = _playRows ? [(0, y + tilt), (W, y - tilt), (W, y + h - last), (0, y + h + last)] : [(Edge(y) + gap, y), (W, y), (W, y + h), (Edge(y + h) + gap, y + h)];
            var move = g.Save(); g.TranslateTransform(120 * s * (1 - up), 0);
            Color fill = !item.On ? Color.FromArgb(255, 70, 76, 82) : item.Main ? c : ArtworkTheme.Mix(c, Color.Black, .34f);
            PaintPanel(g, bar, fill, 23 + i * 5, e);
            float left = _playRows ? 40 * s : Edge(y + h / 2) + 58 * s, px = Math.Min((item.Main ? 58 : 36) * s, h * .5f) * (1 + .05f * e);
            float cap = ArtworkTheme.Caps(FB(px, true)).Cap;
            var dim = PushFade(g, item.On ? 1 : .5f, 0);
            BigName(g, item.Label, left, y + (h - cap) / 2, px, W - left - 40 * s);
            PopFade(g, dim);
            g.Restore(move);
            if (item.On && item.Id != "") AddPolyHit(item.Id, bar);
            y += h + gap;
        }
    }

    // The open panel's name and what there is to know about it: a line or two, how far a job is.
    void PaintPlayAbout(Graphics g, PlayMenu m, RectangleF room)
    {
        float s = _s, px = (_playRows ? 64 : 84) * s, mark = 60 * s;
        float cap = ArtworkTheme.Caps(FB(px, true)).Cap, lineW = room.Width, lineH = g.MeasureString(m.Line, FB(18 * s), (int)lineW).Height, detailH = m.Detail == "" ? 0 : g.MeasureString(m.Detail, FB(15 * s), (int)lineW).Height + 8 * s;
        float all = cap + 24 * s + lineH + detailH + (m.Percent >= 0 ? 26 * s : 0), y = room.Y + Math.Max(0, (room.Height - all) / 2), x = room.X;
        if (_playRows) { PanelIcon(g, m.Id, x, y + (cap - mark) / 2, mark); BigName(g, m.Title, x + mark + 18 * s, y, px, room.Width - mark - 18 * s); }
        else BigName(g, m.Title, x, y, px, room.Width);
        y += cap + 24 * s;
        ArtworkTheme.DrawWrapped(g, m.Line, FB(18 * s), A(Color.White), x - 2 * s, y, lineW + 4 * s, lineH + 4 * s);
        y += lineH + 8 * s;
        if (m.Detail != "") { ArtworkTheme.DrawWrapped(g, m.Detail, FB(15 * s), A(ArtworkTheme.Muted), x - 2 * s, y, lineW + 4 * s, detailH); y += detailH; }
        if (m.Percent >= 0) PaintPanelBar(g, m.Percent, x, y + 6 * s, Math.Min(360 * s, lineW));
    }

    // "1,204 players online  ·  38 open rooms", its right end at right.
    void PaintOnlineLine(Graphics g, float right, float y, float h)
    {
        var c = Community;
        if (!c.Enabled || !c.Asked) return;
        float s = _s;
        var st = PushFade(g, 1, 0);
        string text = "Lobby offline";
        if (c.Up)
        {
            string players = OpenSmash.Launcher.UiLocale.Format(c.Lobby!.Online == 1 ? "{0} player online" : "{0} players online", c.Lobby.Online.ToString("N0", CultureInfo.InvariantCulture));
            string rooms = OpenSmash.Launcher.UiLocale.Format(c.Lobby.OpenRooms == 1 ? "{0} open room" : "{0} open rooms", c.Lobby.OpenRooms.ToString("N0", CultureInfo.InvariantCulture));
            text = players + "  \u00B7  " + rooms;
        }
        var f = FB(15 * s);
        float w = ArtworkTheme.Label(g, text, f, A(c.Up ? ArtworkTheme.Text : ArtworkTheme.Muted), 0, y, h, 0, StringAlignment.Far, right), d = 9 * s;
        using (var b = new SolidBrush(A(c.Up ? ArtworkTheme.Ready : ArtworkTheme.Dim))) g.FillEllipse(b, right - w - 20 * s, y + (h - d) / 2, d, d);
        PopFade(g, st);
    }
}
