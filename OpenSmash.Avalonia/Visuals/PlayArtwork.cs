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
    readonly record struct PlayItem(string Id, string Label, string Help, bool Main = false, bool On = true, string? Icon = null);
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
            new("vanilla", "Vanilla", "Play without mods.", "", "",
                [new("play:vanilla", "Play", "Start the game without mods.", true, !Busy), new("play:vanilla:room", "Private room", together, On: !Busy)]),
            new("mods", "Modded", "Play with your mods on.", ModdedLine(), ModdedLine(),
                [new("play:mods", "Play", "Start the game with your mods on.", true, !Busy), new("play:mods:room", "Private room", together, On: !Busy), new("play:mods:list", "Your mods", "Turn mods on and off, or get new ones.")]),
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
            [new("play:arena", there ? "Open SSBU Arena" : "Get SSBU Arena", there ? "Open SSBU Arena's own window." : "Open SSBU Arena's website.", true, Icon: there ? "play" : "install"),
                .. Community.HasApp ? new PlayItem[] { new("play:arena:board", "Leaderboard", "See who is on top.") } : []], standing);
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
            case "play:mods:list": Navigate("mods"); return true;
            case "play:arena:board": Navigate("profile"); Activate("comp:tab:ranked"); return true;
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
        switch (key)
        {
            case Key.Escape or Key.Back when _playOpen != "": OpenPlayMenu(""); break;
            case Key.Left or Key.Right or Key.Up or Key.Down: 
                _sel = _playSpots.Any(p => p.Id == choices[at]) ? Math.Max(0, Array.IndexOf(choices, PlayNeighbour(choices[at], key)))
                    : Math.Clamp(at + (key is Key.Left or Key.Up ? -1 : 1), 0, n - 1);   // (not drawn yet: in their order)
                break;
            case Key.Enter: Activate(choices.Contains(_hover) ? _hover : choices[at]); break;
            default: return false;
        }
        _keys = true; _hover = "";
        return true;
    }

    // Where the panels or the open menu's choices were last drawn: an arrow goes to the nearest one on that side.
    readonly List<(string Id, float X, float Y)> _playSpots = [];
    void PlaySpot(string id, (float X, float Y)[] at) => _playSpots.Add((id, (at.Min(p => p.X) + at.Max(p => p.X)) / 2, (at.Min(p => p.Y) + at.Max(p => p.Y)) / 2));
    string PlayNeighbour(string id, Key key)
    {
        var from = _playSpots.FirstOrDefault(p => p.Id == id);
        if (from.Id == null) return id;
        string best = id; float least = float.MaxValue;
        foreach (var to in _playSpots)
        {
            float dx = to.X - from.X, dy = to.Y - from.Y;
            var (ahead, aside) = key switch { Key.Left => (-dx, dy), Key.Right => (dx, dy), Key.Up => (-dy, dx), _ => (dy, dx) };
            float far = ahead + 2 * Math.Abs(aside);
            if (to.Id == id || ahead < 8 * _s || Math.Abs(aside) > 4 * ahead || far >= least) continue;
            (best, least) = (to.Id, far);
        }
        return best;
    }

    static Color PanelColor(string id) => id switch { "vanilla" => VanillaRed, "mods" => ModdedBlue, "hdr" => HdrGreen, _ => RankedOrange };
    static string UiLocaleText(string t) => OpenSmash.Launcher.UiLocale.Text(t);

    void PaintPlayPage(Graphics g, int W, int H)
    {
        float s = _s, top = HeaderH * s, bottom = H - StatusH * s;
        using (var b = new SolidBrush(Color.Black)) g.FillRectangle(b, 0, top, W, H - top);
        _playRows = W < 1050 * s;
        _playSpots.Clear();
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
            AddPolyHit(id, shapes[i]); PlaySpot(id, shapes[i]);
        }
        if (_playRows) return;
        void Disc(float rr, Color c) { using var b = new SolidBrush(c); g.FillEllipse(b, cx - rr, cy - rr, 2 * rr, 2 * rr); }
        Disc(r + gap, Color.Black); Disc(r, FrameOrange); Disc(r - 4 * s, Color.White); Disc(r - 15 * s, Color.FromArgb(255, 22, 27, 33));
        if (_logo != null) { float m = 98 * s; g.DrawImage(_logo, new RectangleF((int)(cx - m / 2), (int)(cy - m / 2), (int)m, (int)m), 1); }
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

    // ---- a panel's own menu ----
    // As the game's: the panel's colour over the whole page with a large mark at one side, the panel's name in the corner,
    // and the choices as tiles in it. The selected tile is bright in a yellow frame, the others are dark. Each way to play
    // has its own arrangement of tiles, so that the menus are told apart at a glance.

    // Points on a rounded corner in place of a polygon's corner: `round` is how far from it the curve starts.
    static (float X, float Y)[] Rounded((float X, float Y)[] at, params float[] round)
    {
        var path = new List<(float, float)>();
        for (int i = 0; i < at.Length; i++)
        {
            float d = i < round.Length ? round[i] : 0;
            var (p, q, n) = (at[i], at[(i + at.Length - 1) % at.Length], at[(i + 1) % at.Length]);
            if (d <= 0) { path.Add(p); continue; }
            (float X, float Y) Toward((float X, float Y) o) { float l = MathF.Max(1, MathF.Sqrt((o.X - p.X) * (o.X - p.X) + (o.Y - p.Y) * (o.Y - p.Y))), k = MathF.Min(.5f, d / l); return (p.X + (o.X - p.X) * k, p.Y + (o.Y - p.Y) * k); }
            var (a, b) = (Toward(q), Toward(n));
            for (int k = 0; k <= 10; k++) { float t = k / 10f, u = 1 - t; path.Add((u * u * a.X + 2 * u * t * p.X + t * t * b.X, u * u * a.Y + 2 * u * t * p.Y + t * t * b.Y)); }
        }
        return path.ToArray();
    }

    // Tiles side by side between two lines (y at the left and at the right end), cut at a slant; `lean` is how far a cut moves
    // to the left from top to bottom.
    static IEnumerable<(float X, float Y)[]> TileRow(int n, float x0, float x1, (float L, float R) top, (float L, float R) bottom, float lean, float gap)
    {
        float w = (x1 - x0 - gap * (n - 1)) / n;
        float Y((float L, float R) line, float x) => line.L + (line.R - line.L) * (x - x0) / (x1 - x0);
        for (int i = 0; i < n; i++)
        {
            float l = x0 + i * (w + gap), r = l + w;
            yield return [(l, Y(top, l)), (r, Y(top, r)), (r - lean, Y(bottom, r)), (l - lean, Y(bottom, l))];
        }
    }

    // The tiles of a menu with n choices, the main one first, and the strip for what there is to know, in units of a page
    // that is `w` wide and 616 high.
    static List<(float X, float Y)[]> MenuTiles(string id, int n, float w)
    {
        const float gap = 14;
        float f = w / 1280;
        float X(float x) => x * f;
        var tiles = new List<(float X, float Y)[]>();
        if (n == 0) return tiles;
        int rest = n - 1;
        switch (id)
        {
            case "vanilla":   // (a tilted tile over a row of dark ones)
                tiles.Add([(X(120), 84), (X(790), 150), (X(780), 366), (X(92), 322)]);
                tiles.AddRange(TileRow(Math.Max(1, rest), X(88), X(778), (340, 384), (510, 510), 26, gap).Take(rest));
                break;
            case "mods":   // (a long tile round the mark at the left, rounded at its end)
                tiles.Add(Rounded([(X(200), 74), (X(1190), 74), (X(1222), 300), (X(392), 300)], 0, 150, 0, 0));
                if (rest > 0)
                {
                    var row = TileRow(rest, X(410), X(1222), (320, 320), (462, 462), 0, gap).ToArray();
                    row[0][3].X -= 34;
                    row[^1] = Rounded(row[^1], 0, 0, 110, 0);
                    tiles.AddRange(row);
                }
                break;
            case "hdr":   // (one tall tile, the others stacked beside it)
                tiles.Add([(X(400), 92), (X(810), 72), (X(730), 512), (X(262), 512)]);
                for (int i = 0; i < rest; i++)
                {
                    float h = (450 - gap * (rest - 1)) / rest, y = 62 + i * (h + gap), right = X(1216);
                    float L(float at) => X(832) - 80 * f * (at - 72) / 440;
                    tiles.Add([(L(y), y), (right - 40 * (y - 62) / 450, y), (right - 40 * (y + h - 62) / 450, y + h), (L(y + h), y + h)]);
                }
                break;
            default:   // (two large tiles, rounded where they meet the page's corner, and a row under them)
            {
                bool two = rest > 0; float low = rest > 1 ? 316 : 480;
                tiles.Add(Rounded([(X(330), 74), (X(two ? 800 : 1200), 74), (X(two ? 800 : 1200), low), (X(330), low)], 90, two ? 0 : 90));
                if (two) tiles.Add(Rounded([(X(800) + gap, 74), (X(1200), 74), (X(1200), low), (X(800) + gap, low)], 0, 90));
                if (rest > 1) tiles.AddRange(TileRow(rest - 1, X(330), X(1200), (low + gap, low + gap), (480, 480), 0, gap));
                break;
            }
        }
        return tiles;
    }

    void PaintPlayMenu(Graphics g, PlayMenu m, int W, float top, float bottom)
    {
        float s = _s, t = (float)(Now - _playOpenAt), grow = ArtworkTheme.Ease(Clamp01(t / .3f)), full = bottom - top, v = full / 616;
        Color c = PanelColor(m.Id);
        int n = m.Items.Length;
        (float, float)[] Page(params (float X, float Y)[] at) => at.Select(p => (p.X * s, top + p.Y * v)).ToArray();
        float w = W / s;
        PaintMenuField(g, m.Id, c, w, Page, grow);
        PaintMenuName(g, m, top);

        string info = m.Line == "" ? "" : UiLocaleText(m.Line), detail = m.Detail == "" ? "" : UiLocaleText(m.Detail);
        var tiles = new List<(float X, float Y)[]>();
        var strip = new RectangleF();
        if (_playRows)
        {   // (a narrow window: the strip, then the tiles one under the other)
            float x = 30, y = 72, end = 616 - 24, gap = 12;
            if (info != "") { strip = new(x * s, top + y * v, (w - 2 * x) * s, 76 * s); y += 76 * s / v + 26; }
            float all = n == 0 ? 0 : Math.Min(end - y, 210 + (n - 1) * 130) - gap * (n - 1), weights = m.Items.Sum(i => i.Main ? 1.6f : 1f);
            foreach (var item in m.Items) { float h = all * (item.Main ? 1.6f : 1f) / weights; tiles.Add([(x + 16, y), (w - x, y), (w - x - 16, y + h), (x, y + h)]); y += h + gap; }
        }
        else
        {
            tiles = MenuTiles(m.Id, n, w);
            float l = m.Id switch { "vanilla" => 66, "mods" => 392, "hdr" => 262, _ => 330 } * w / 1280, r = m.Id == "vanilla" ? 778 * w / 1280 : 1200 * w / 1280;
            if (info != "") strip = new(l * s, top + (m.Id == "mods" ? 486 : m.Id == "arena" ? 500 : 532) * v, (r - l) * s, 60 * s);
        }

        var choices = m.Items.Where(i => i.Id != "").Select(i => i.Id).ToArray();
        string chosen = choices.Length == 0 ? "" : choices.Contains(_hover) ? _hover : choices[Math.Clamp(_sel, 0, choices.Length - 1)];
        // (the selected one last: its frame lies over the tiles beside it)
        foreach (int i in Enumerable.Range(0, n).OrderBy(i => m.Items[i].Id != "" && m.Items[i].Id == chosen))
        {
            var item = m.Items[i];
            var at = Page(tiles[i]);
            bool on = item.Id != "" && item.Id == chosen;
            if (on) _help = UiLocaleText(item.Help);
            float up = ArtworkTheme.Ease(Clamp01((t - .04f - i * .05f) / .28f));
            var st = g.Save(); g.TranslateTransform(70 * s * (1 - up), 0);
            var shown = PushFade(g, up, 0);
            PaintMenuTile(g, item, at, c, on, m.Percent);
            PopFade(g, shown); g.Restore(st);
        }
        for (int i = 0; i < n; i++)
        {
            if (m.Items[i].Id == "") continue;
            PlaySpot(m.Items[i].Id, Page(tiles[i]));
            if (m.Items[i].On) AddPolyHit(m.Items[i].Id, Page(tiles[i]));
        }

        if (info == "") return;
        string text = detail == "" || detail == info ? info : info + "\n" + detail;
        strip.Width = Math.Min(strip.Width, text.Split('\n').Max(l => ArtworkTheme.TextWidth(g, l, FB(16.5f * s), 0, false)) + 48 * s);
        var fade = PushFade(g, grow, 0);
        using (new Scheme(ArtworkTheme, c, Color.White, Slate))
        {
            using (var b = new SolidBrush(A(Color.FromArgb(120, 0, 0, 0)))) g.FillRectangle(b, strip);
            using (var b = new SolidBrush(A(ArtworkTheme.Mix(c, Color.White, .55f)))) g.FillRectangle(b, strip.X, strip.Y, 5 * s, strip.Height);
            float px = 16.5f * s, tw = strip.Width - 40 * s;
            float High() => g.MeasureString(text, FB(px), (int)tw).Height;
            while (px > 11 * s && High() > strip.Height - 4 * s) px -= .5f * s;
            ArtworkTheme.DrawWrapped(g, text, FB(px), A(Color.White), strip.X + 22 * s, strip.Y + Math.Max(2 * s, (strip.Height - High()) / 2), tw, strip.Height);
        }
        PopFade(g, fade);
    }

    // The page behind a menu: the colour, cut at a slant over white, and the way to play's own mark, very large, at one side.
    void PaintMenuField(Graphics g, string id, Color c, float w, Func<(float X, float Y)[], (float, float)[]> page, float grow)
    {
        float s = _s, f = w / 1280;
        float X(float x) => x * f;
        var paper = Color.FromArgb(255, 244, 245, 248);
        void Mark((float X, float Y)[] at, Color fill, Color ink, float cx, float cy, float size)
        {
            var shape = page(at);
            Poly(g, fill, shape);
            using var path = PolyPath(shape);
            var st = g.Save(); g.SetClip(path, CombineMode.Intersect);
            var (x, y) = page([(cx, cy)])[0];
            for (int i = 0; i < 9; i++) { double a = i * Math.PI * 2 / 9; Poly(g, ArtworkTheme.Fade(Color.White, .13f), (x, y), (x + 1400 * s * (float)Math.Cos(a), y + 1400 * s * (float)Math.Sin(a)), (x + 1400 * s * (float)Math.Cos(a + .35), y + 1400 * s * (float)Math.Sin(a + .35))); }
            float z = size * s * (.9f + .1f * grow);
            PanelIcon(g, id, x - z / 2 + 7 * s, y - z / 2 + 9 * s, z, ArtworkTheme.Mix(fill, Color.Black, .35f));
            PanelIcon(g, id, x - z / 2, y - z / 2, z, Color.White);
            g.Restore(st);
        }
        Poly(g, paper, page([(0, 0), (w, 0), (w, 616), (0, 616)]));
        void Field(params (float X, float Y)[] at) => PaintPanel(g, page(at), c, 11, 0);
        if (_playRows) { Field((0, 0), (w, 0), (w, 616), (0, 616)); return; }
        Color light = ArtworkTheme.Mix(c, Color.White, .3f);
        switch (id)
        {
            case "vanilla":
                Field((X(84), 0), (w, 0), (w, 582), (X(700), 594), (X(696), 616), (0, 616), (0, 330), (X(40), 326));
                Mark([(X(846), 0), (w, 0), (w, 400), (X(862), 352)], light, c, X(1070), 185, 300);
                break;
            case "mods":
            {
                Field((0, 0), (w, 0), (w, 616), (0, 616));
                var round = Enumerable.Range(0, 48).Select(i => { double a = i * Math.PI / 24; return (X(110) + 262 * (float)Math.Cos(a), 340 + 262 * (float)Math.Sin(a)); }).ToArray();
                Poly(g, ArtworkTheme.Fade(Color.White, .16f), page(round.Select(p => (X(110) + (p.Item1 - X(110)) * 1.07f, 340 + (p.Item2 - 340) * 1.07f)).ToArray()));
                Mark(round, light, c, X(160), 335, 250);
                break;
            }
            case "hdr":
                Field((X(236), 0), (w, 0), (w, 616), (X(40), 616), (X(170), 380));
                Mark([(0, 0), (X(350), 0), (X(300), 250), (X(196), 480), (X(100), 616), (0, 616)], light, c, X(140), 300, 330);
                break;
            default:
                Field((X(262), 0), (w, 0), (w, 616), (X(262), 616));
                Mark([(0, 0), (X(280), 0), (X(280), 616), (0, 616)], light, c, X(140), 310, 220);
                break;
        }
    }

    // The way back and the open menu's name, in the corner.
    void PaintMenuName(Graphics g, PlayMenu m, float top)
    {
        float s = _s, h = 44 * s, icon = 24 * s, hv = ArtworkTheme.Ease(Hov("play:back", _hover == "play:back" || _keys && m.Items.All(i => i.Id == "")));
        var f = FB(20 * s, true);
        float w = 64 * s + icon + 10 * s + ArtworkTheme.TextWidth(g, m.Title, f) + 34 * s;
        Poly(g, Color.FromArgb(255, 14, 16, 20), (0, top), (w, top), (w - 16 * s, top + h), (0, top + h));
        if (hv > 0) Poly(g, ArtworkTheme.Fade(PanelColor(m.Id), hv), (0, top), (54 * s, top), (44 * s, top + h), (0, top + h));
        PaintBackArrow(g, 25 * s, top + h / 2);
        PanelIcon(g, m.Id, 64 * s, top + (h - icon) / 2, icon);
        ArtworkTheme.Label(g, m.Title, f, A(Color.White), 64 * s + icon + 10 * s, top, h);
        AddHit("play:back", 0, top, w - 16 * s, h);
    }

    // One tile: bright with a yellow frame while it is selected, dark otherwise. One that is only shown fills up with the job.
    void PaintMenuTile(Graphics g, PlayItem item, (float X, float Y)[] at, Color c, bool on, int percent)
    {
        float s = _s;
        using var path = PolyPath(at);
        var box = path.GetBounds();
        bool lit = on && item.On, job = item.Id == "";
        Color dark = ArtworkTheme.Mix(c, Color.Black, .7f), bright = ArtworkTheme.Mix(c, Color.White, .1f);
        if (lit) using (var pen = new Pen(A(FrameYellow), 22 * s) { LineJoin = LineJoin.Round }) g.DrawPath(pen, path);
        using (var b = new SolidBrush(A(lit ? bright : ArtworkTheme.Fade(dark, .93f)))) g.FillPath(b, path);
        var st = g.Save(); g.SetClip(path, CombineMode.Intersect);
        if (job && percent >= 0) using (var b = new SolidBrush(A(bright))) g.FillRectangle(b, box.X, box.Y, box.Width * Math.Clamp(percent, 0, 100) / 100f, box.Height);
        if (lit)
        {   // (light from the middle, as the game's)
            using var glow = new SolidBrush(A(ArtworkTheme.Fade(Color.White, .014f)));
            for (int i = 1; i <= 14; i++) { float gw = box.Width * i * .07f, gh = box.Height * i * .085f; g.FillEllipse(glow, box.X + (box.Width - gw) / 2, box.Y + (box.Height - gh) / 2, gw, gh); }
        }
        Hatch(g, box.X, box.Y, box.Width, box.Height, lit ? .05f : .035f);
        if (lit) using (var pen = new Pen(A(Color.Black), 13 * s)) g.DrawPath(pen, path);
        g.Restore(st);

        // the mark and the name in the middle: beside each other, or one over the other in a tall tile
        float cx = at.Average(p => p.X), cy = box.Y + box.Height / 2;
        if (at.Length == 4) cy = at.Average(p => p.Y); else cx = box.X + box.Width / 2;
        float room = box.Width - (at.Length == 4 ? Math.Abs(at[0].X - at[3].X) : 20 * s) - 48 * s;
        bool tall = !_playRows && box.Height > 190 * s && box.Width < 520 * s;
        float px = Math.Min((item.Main ? 62 : 34) * s, box.Height * (tall ? .2f : .34f)), tw = ArtworkTheme.TextWidth(g, item.Label, FB(px, true));
        float mark = job ? 0 : tall ? Math.Min(box.Height * .4f, 150 * s) : px * (item.Main ? 1.7f : 1.35f), space = job ? 0 : tall ? px * .5f : px * .5f;
        float fit = Math.Min(1, room / (tall ? tw : tw + mark + space));
        px *= fit; tw *= fit; if (!tall) { mark *= fit; space *= fit; }
        float cap = ArtworkTheme.Caps(FB(px, true)).Cap;
        var ink = lit || job ? Color.White : ArtworkTheme.Mix(c, Color.White, .78f);
        var dim = PushFade(g, item.On ? 1 : .4f, 0);
        float mx = tall ? cx - mark / 2 : cx - (mark + space + tw) / 2, my = tall ? cy - (mark + space + cap) / 2 : cy - mark / 2;
        if (!job) ItemIcon(g, item.Icon ?? item.Id, mx, my, mark, ink);
        float tx = tall ? cx - tw / 2 : mx + mark + space, ty = tall ? my + mark + space : cy - cap / 2;
        if (lit || job) BigName(g, item.Label, tx, ty, px);
        else ArtworkTheme.Label(g, item.Label, FB(px, true), A(ink), tx, ty - px * .5f, cap + px);
        PopFade(g, dim);
    }

    // The choices' marks, in a 48 x 48 box.
    void ItemIcon(Graphics g, string id, float x, float y, float size, Color ink)
    {
        float u = size / 48;
        Color c = A(ink);
        void P(params (float X, float Y)[] at) { using var b = new SolidBrush(c); g.FillPolygon(b, at.Select(p => new PointF(x + p.X * u, y + p.Y * u)).ToArray()); }
        void Dot(float cx, float cy, float r) { using var b = new SolidBrush(c); g.FillEllipse(b, x + (cx - r) * u, y + (cy - r) * u, 2 * r * u, 2 * r * u); }
        void Arc(float cx, float cy, float r, float w, float from, float sweep) { using var p = new GraphicsPath(); p.AddArc(x + (cx - r) * u, y + (cy - r) * u, 2 * r * u, 2 * r * u, from, sweep); using var pen = new Pen(c, w * u); g.DrawPath(pen, p); }
        void Box(float l, float t, float w, float h) => P((l, t), (l + w, t), (l + w, t + h), (l, t + h));
        void Person(float cx, float cy, float k) { Dot(cx, cy, 6.5f * k); P(Enumerable.Range(0, 13).Select(i => { double a = Math.PI + i * Math.PI / 12; return (cx + 12 * k * (float)Math.Cos(a), cy + 21 * k + 12 * k * (float)Math.Sin(a)); }).ToArray()); }
        switch (id[(id.IndexOf(':') + 1)..])
        {
            case "vanilla" or "mods" or "play" or "arena": P((11, 4), (44, 24), (11, 44)); break;
            case "vanilla:room" or "mods:room" or "room": Person(14, 15, .95f); Person(34, 15, .95f); break;
            case "mods:list": Arc(24, 14, 8, 4, 180, 180); P((3, 14), (45, 14), (45, 27), (29, 27), (29, 23), (19, 23), (19, 27), (3, 27)); P((3, 30), (19, 30), (19, 34), (29, 34), (29, 30), (45, 30), (45, 43), (3, 43)); break;
            case "arena:board": Box(3, 26, 12, 18); Box(18, 8, 12, 36); Box(33, 18, 12, 26); break;
            case "install" or "update": Box(20, 3, 8, 18); P((9, 19), (39, 19), (24, 34)); P((4, 30), (10, 30), (10, 38), (38, 38), (38, 30), (44, 30), (44, 44), (4, 44)); break;
            case "uninstall": Box(18, 3, 12, 4); Box(7, 8, 34, 5); P((10, 16), (38, 16), (35, 45), (13, 45)); break;
            case "cancel": P((9, 4), (24, 19), (39, 4), (44, 9), (29, 24), (44, 39), (39, 44), (24, 29), (9, 44), (4, 39), (19, 24), (4, 9)); break;
            case "skip": P((4, 8), (22, 24), (4, 40)); P((22, 8), (40, 24), (22, 40)); Box(40, 8, 5, 32); break;
            case "retry" or "fix": Arc(24, 25, 15, 6, -40, 290); P((30, 3), (45, 16), (27, 21)); break;
            case "offline": P((3, 6), (45, 6), (45, 34), (3, 34)); Box(19, 34, 10, 6); Box(12, 39, 24, 5); break;
            case "signin": Person(24, 14, 1.4f); break;
            case "about": Arc(24, 24, 20, 5, 0, 180); Arc(24, 24, 20, 5, 180, 180); Dot(24, 14, 3.4f); Box(21, 21, 6, 15); break;
            default: Box(9, 3, 30, 5); Box(9, 14, 30, 5); Box(9, 25, 30, 5); Box(9, 36, 20, 5); break;
        }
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
