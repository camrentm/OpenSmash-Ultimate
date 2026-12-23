// The Play page, the launcher's first: its cards start the game without mods, with them or with HDR (Windows only:
// HdrArtwork.cs), host or join a private room, or hand over to SSBU Arena (Windows only).
using System.Drawing;
using System.Globalization;
using Avalonia.Input;
using OpenSmash.Core;

namespace OpenSmash.Visuals;

public sealed partial class ClassicSurface
{
    internal bool ArenaSupported = OperatingSystem.IsWindows();   // (SSBU Arena has no Linux or macOS build)

    // (2026-12-20, as the Windows Play page) Every control the arrows reach, in reading order: the VANILLA and MODDED
    // cards' PRIVATE ROOM and PLAY buttons, the HDR card's, and last the COMPETITIVE card's.
    string[] PlayChoices =>
    [
        "play:vanilla:room", "play:vanilla", "play:mods:room", "play:mods",
        .. HdrChoices(),
        .. CompetitiveOn ? new[] { "play:arena" } : [],
    ];
    // The cards in reading order, each by the button Up and Down go to.
    static string PlayCardOf(string id) => id.StartsWith("play:vanilla") ? "vanilla" : id.StartsWith("play:mods") ? "mods" : id.StartsWith("hdr:") ? "hdr" : "arena";
    static string MainOf(string[] choices, string card) => choices.FirstOrDefault(c => c == "play:" + card) ?? choices.Last(c => PlayCardOf(c) == card);
    static bool OnPlayCard(string id) => id.StartsWith("play:") || id.StartsWith("hdr:");
    bool _playRows;   // (a narrow window: the cards one under the other)
    bool _lastHdr;   // (the game was last started with HDR)

    void OpenPlayPage()
    {
        if (!_built) { Navigate("setup"); return; }   // (the game is gone since the launcher opened)
        if (ArenaSupported) Community.ArenaExe = ArenaEdition.Find();
        Navigate("play");
        _sel = Math.Max(0, Array.IndexOf(PlayChoices, _lastHdr && HdrSupported ? MainOf(PlayChoices, "hdr") : "play:" + _launchMode));   // (the last one started)
    }

    bool ActivatePlayHit(string id)
    {
        if (ActivateHdr(id)) return true;   // (HdrArtwork.cs)
        switch (id)
        {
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
        int n = choices.Length;
        switch (key)
        {
            case Key.Left: _sel = (_sel + n - 1) % n; break;
            case Key.Right: _sel = (_sel + 1) % n; break;
            case Key.Up:
            case Key.Down:
            {
                string at = PlayCardOf(choices[Math.Min(_sel, n - 1)]);
                var cards = choices.Select(PlayCardOf).Distinct().ToArray();
                bool up = key == Key.Up;
                string to = at;
                if (_playRows) to = cards[Math.Clamp(Array.IndexOf(cards, at) + (up ? -1 : 1), 0, cards.Length - 1)];
                else if (up && at == "arena") to = "vanilla";
                else if (!up && cards.Contains("arena")) to = "arena";
                if (to != at) _sel = Array.IndexOf(choices, MainOf(choices, to));
                break;
            }
            case Key.Enter: Activate(OnPlayCard(_hover) ? _hover : choices[Math.Min(_sel, n - 1)]); return true;
            default: return false;
        }
        _keys = true; _hover = "";
        return true;
    }

    // VANILLA, MODDED and, on Windows, HDR side by side, each with its name, one line and its buttons (PLAY, and a smaller
    // PRIVATE ROOM left of it, as on the Windows Play page); SSBU Arena's ranked 1v1 below. In a narrow window they are one
    // under the other. How many players are online is at the page's top right.
    void PaintPlayPage(Graphics g, int W, int H)
    {
        float s = _s, x = Gutter * s, y = ContentTop * s, room = H - y - 24 * s;
        PaintSectionHead(g, "Play");
        PaintOnlineLine(g, W - x, SectionTitleTop * s + 26 * s, 28 * s);
        var choices = PlayChoices;
        string keyHot = _keys && !OnPlayCard(_hover) && _sel < choices.Length ? choices[_sel] : "";
        int n = HdrSupported ? 3 : 2;
        _playRows = W < (n == 3 ? 1200 : 1000) * s;
        bool rows = _playRows && n == 3;   // (four cards one under the other: their buttons beside the text)
        float gap = (n == 3 ? 16 : 20) * s, cw = (W - 2 * x - (n - 1) * gap) / n, ch = Math.Min(248 * s, room - (CompetitiveOn ? 136 * s : 0)), rankedH = 116 * s;
        if (_playRows)
        {
            gap = (rows ? 12 : 14) * s; cw = W - 2 * x;
            if (rows) rankedH = ch = Math.Min(116 * s, CompetitiveOn ? (room - 3 * gap) / 4 : (room - 2 * gap) / 3);
            else ch = Math.Min(156 * s, (room - (CompetitiveOn ? 130 * s : 0) - gap) / 2);
        }
        float dx = _playRows ? 0 : cw + gap, dy = _playRows ? ch + gap : 0;
        PaintModeCard(g, "vanilla", "Vanilla", "OpenSmash without mods", x, y, cw, ch, 0, keyHot, rows);
        int on = _mods.Count(m => m.Enabled);
        string mods = _mods.Count == 0 ? "OpenSmash with your mods on" : on == 1 ? "OpenSmash with 1 mod on" : OpenSmash.Launcher.UiLocale.Format("OpenSmash with {0} mods on", on);
        PaintModeCard(g, "mods", "Modded", mods, x + dx, y + dy, cw, ch, 1, keyHot, rows);
        if (n == 3) PaintHdrCard(g, x + 2 * dx, y + 2 * dy, cw, ch, 2, keyHot, rows);
        if (CompetitiveOn) PaintRankedCard(g, x, y + (n - 1) * dy + ch + gap, W - 2 * x, rankedH, keyHot);
    }

    // "1,204 players online  ·  38 open rooms", its right end at right.
    void PaintOnlineLine(Graphics g, float right, float y, float h)
    {
        var c = Community;
        if (!c.Enabled || !c.Asked) return;
        float s = _s;
        var st = PushReveal(g, 0);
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

    // Where a card's parts go: the name and its line at the top and the buttons at the bottom right, or in a row (four cards
    // one under the other) the buttons beside them.
    readonly struct PlayCard
    {
        public readonly float Ix, Iw, Right, Bottom, TitleY, LineY, ButtonY, ButtonH, ButtonW, RoomW, Gap, LinePx;
        public PlayCard(float x, float y, float w, float h, float s, bool row)
        {
            bool low = h < 200 * s, slim = w < 400 * s;
            float pad = 28 * s;
            Ix = x + pad; Iw = w - 2 * pad; Right = x + w - pad; Bottom = y + h;
            Gap = (slim || row ? 10 : 12) * s;
            TitleY = row ? y + (h - 66 * s) / 2 : y + (low ? 18 : 30) * s;
            LineY = TitleY + (low ? 42 : 48) * s;
            ButtonH = (low ? 42 : 48) * s;
            ButtonY = row ? y + (h - ButtonH) / 2 : y + h - (low ? 18 : 28) * s - ButtonH;
            ButtonW = (row ? 96 : slim ? 120 : 150) * s;
            RoomW = (row ? 116 : 150) * s;
            LinePx = (row ? 14 : 15.5f) * s;
        }
    }

    void PlayButton(Graphics g, string id, string label, float x, float y, float w, float h, bool primary, bool live, string keyHot)
    {
        float s = _s;
        ArtworkTheme.ButtonAnimated(g, label, x, y, w, h, s, primary, Hov(id, live && _hover == id), live, (primary ? 17 : 14.5f) * s, _alpha, press: Press(id));
        if (!live) return;
        if (keyHot == id) FocusRing(g, x, y, w, h);
        AddHit(id, x, y, w, h);
    }

    // Private room, left of a card's Play; returns where the buttons start. (Left out when the card is too narrow for both.)
    float RoomButton(Graphics g, string id, in PlayCard c, float playX, bool live, string keyHot)
    {
        float w = Math.Min(c.RoomW, playX - c.Gap - c.Ix);
        if (w < 90 * _s) return playX;
        PlayButton(g, id, "Private room", playX - c.Gap - w, c.ButtonY, w, c.ButtonH, false, live, keyHot);
        return playX - c.Gap - w;
    }

    void PaintModeCard(Graphics g, string mode, string title, string line, float x, float y, float w, float h, int reveal, string keyHot, bool row)
    {
        float s = _s;
        var st = PushReveal(g, reveal);
        bool live = !Busy;
        var c = new PlayCard(x, y, w, h, s, row);
        ArtworkTheme.Card(g, x, y, w, h, s, _alpha);
        PlayButton(g, "play:" + mode, "Play", c.Right - c.ButtonW, c.ButtonY, c.ButtonW, c.ButtonH, true, live, keyHot);
        float left = RoomButton(g, "play:" + mode + ":room", c, c.Right - c.ButtonW, live, keyHot), textW = row ? left - 14 * s - c.Ix : c.Iw;
        PaintCardTitle(g, title, c.Ix, c.TitleY, textW);
        ArtworkTheme.DrawText(g, line, FB(c.LinePx), A(ArtworkTheme.Muted), c.Ix - 2 * s, c.LineY, textW, 24 * s);
        PopFade(g, st);
    }

    void PaintCardTitle(Graphics g, string title, float x, float y, float w)
    {
        float s = _s;
        string text = OpenSmash.Launcher.UiLocale.Text(title).ToUpperInvariant();
        float px = 38 * s, tw = ArtworkTheme.TextWidth(g, text, FD(px), 0, false);
        if (tw > w) px *= Math.Max(0.5f, w / tw);
        ArtworkTheme.Label(g, text, FD(px), A(ArtworkTheme.Text), x, y, 34 * s);
    }

    // SSBU Arena's ranked 1v1: the player's own tier and rating once they are on the board, and the button that opens it.
    void PaintRankedCard(Graphics g, float x, float y, float w, float h, string keyHot)
    {
        float s = _s, pad = 28 * s;
        var st = PushReveal(g, HdrSupported ? 3 : 2);
        ArtworkTheme.Card(g, x, y, w, h, s, _alpha);
        string label = Community.ArenaExe != null ? "Open SSBU Arena" : "Get SSBU Arena";
        float bh = 48 * s, bw = 190 * s, bx = x + w - pad - bw, by = y + (h - bh) / 2;
        float textW = (ArenaSupported ? bx : x + w) - x - 2 * pad;
        PaintCardTitle(g, "Ranked", x + pad, y + 24 * s, textW);
        ArtworkTheme.DrawText(g, ArenaSupported ? "Ranked 1v1 in SSBU Arena" : "Ranked 1v1 in SSBU Arena. Windows only for now.", FB(15.5f * s), A(ArtworkTheme.Muted), x + pad - 2 * s, y + 66 * s, textW, 24 * s);
        if (ArenaSupported)
        {
            ArtworkTheme.ButtonAnimated(g, label, bx, by, bw, bh, s, false, Hov("play:arena", _hover == "play:arena"), true, 14.5f * s, _alpha, press: Press("play:arena"));
            if (keyHot == "play:arena") FocusRing(g, bx, by, bw, bh);
            AddHit("play:arena", bx, by, bw, bh);
            if (MyRankedRow() is { } mine)
            {
                float right = bx - 28 * s;
                float rw = ArtworkTheme.Label(g, RankedBoard.RatingShown(mine), FB(24 * s, true), A(ArtworkTheme.Text), 0, y, h, 0, StringAlignment.Far, right);
                PaintTier(g, mine, right - rw - 16 * s, y, h, 14 * s, true);
            }
        }
        PopFade(g, st);
    }
}
