// The Play page, the launcher's first: its cards start the game without or with mods, host or join a private room, or hand
// over to SSBU Arena (Windows only).
using System.Drawing;
using System.Globalization;
using Avalonia.Input;
using OpenSmash.Core;

namespace OpenSmash.Visuals;

public sealed partial class ClassicSurface
{
    internal bool ArenaSupported = OperatingSystem.IsWindows();   // (SSBU Arena has no Linux or macOS build)

    // (2026-12-20, as the Windows Play page) Every control the arrows reach, in reading order: the VANILLA and MODDED
    // cards' PRIVATE ROOM and PLAY buttons, then the COMPETITIVE card.
    string[] PlayChoices => CompetitiveOn
        ? ["play:vanilla:room", "play:vanilla", "play:mods:room", "play:mods", "play:arena"]
        : ["play:vanilla:room", "play:vanilla", "play:mods:room", "play:mods"];

    void OpenPlayPage()
    {
        if (!_built) { Navigate("setup"); return; }   // (the game is gone since the launcher opened)
        if (ArenaSupported) Community.ArenaExe = ArenaEdition.Find();
        Navigate("play");
        _sel = Math.Max(0, Array.IndexOf(PlayChoices, "play:" + _launchMode));   // (the last of the two started)
    }

    bool ActivatePlayHit(string id)
    {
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
        _launchMode = mode;
        if (Project == null) return;
        try
        {
            Directory.CreateDirectory(Project.PathIn("build"));
            File.WriteAllText(Project.PathIn("build", "launch_mode.txt"), _launchMode + "\n");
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
            case Key.Up: if (_sel >= 4) _sel = 1; break;   // (from COMPETITIVE to VANILLA's PLAY)
            case Key.Down: if (_sel < 4) _sel = Math.Min(n - 1, 4); break;
            case Key.Enter: Activate(_hover.StartsWith("play:") ? _hover : choices[Math.Min(_sel, n - 1)]); return true;
            default: return false;
        }
        _keys = true; _hover = "";
        return true;
    }

    // VANILLA and MODDED side by side, each with its name, one line and its buttons (PLAY, and a smaller PRIVATE ROOM left of
    // it, as on the Windows Play page); SSBU Arena's ranked 1v1 below. How many players are online is at the page's top right.
    void PaintPlayPage(Graphics g, int W, int H)
    {
        float s = _s, x = Gutter * s, y = ContentTop * s;
        float gap = 20 * s, cw = (W - 2 * x - gap) / 2, ch = Math.Min(248 * s, H - y - 24 * s - (CompetitiveOn ? 136 * s : 0));
        PaintSectionHead(g, "Play");
        PaintOnlineLine(g, W - x, SectionTitleTop * s + 26 * s, 28 * s);
        var choices = PlayChoices;
        string keyHot = _keys && !_hover.StartsWith("play:") && _sel < choices.Length ? choices[_sel] : "";
        bool stacked = W < 1000 * s;   // (a narrow window: the cards one under the other)
        if (stacked) { gap = 14 * s; cw = W - 2 * x; ch = Math.Min(156 * s, (H - y - 24 * s - (CompetitiveOn ? 130 * s : 0) - gap) / 2); }
        PaintModeCard(g, "vanilla", "Vanilla", "OpenSmash without mods", x, y, cw, ch, 0, keyHot);
        int on = _mods.Count(m => m.Enabled);
        string mods = _mods.Count == 0 ? "OpenSmash with your mods on" : on == 1 ? "OpenSmash with 1 mod on" : OpenSmash.Launcher.UiLocale.Format("OpenSmash with {0} mods on", on);
        if (stacked) y += ch + gap;
        PaintModeCard(g, "mods", "Modded", mods, stacked ? x : x + cw + gap, y, cw, ch, 1, keyHot);
        if (CompetitiveOn) PaintRankedCard(g, x, y + ch + gap, W - 2 * x, 116 * s, keyHot);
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

    void PaintModeCard(Graphics g, string mode, string title, string line, float x, float y, float w, float h, int reveal, string keyHot)
    {
        bool low = h < 200 * _s;
        float s = _s, pad = 28 * s, vpad = (low ? 18 : 28) * s;
        var st = PushReveal(g, reveal);
        bool live = !Busy;
        string play = "play:" + mode, room = play + ":room";
        ArtworkTheme.Card(g, x, y, w, h, s, _alpha);
        PaintCardTitle(g, title, x + pad, y + (low ? 18 : 30) * s, w - 2 * pad);
        ArtworkTheme.DrawText(g, line, FB(15.5f * s), A(ArtworkTheme.Muted), x + pad - 2 * s, y + (low ? 60 : 78) * s, w - pad * 2, 24 * s);
        float bh = (low ? 42 : 48) * s, bw = 150 * s, by = y + h - vpad - bh, bx = x + w - pad - bw;
        void Button(string id, string label, float px, float width, bool primary)
        {
            ArtworkTheme.ButtonAnimated(g, label, px, by, width, bh, s, primary, Hov(id, live && _hover == id), live, (primary ? 17 : 14.5f) * s, _alpha, press: Press(id));
            if (!live) return;
            if (keyHot == id) FocusRing(g, px, by, width, bh);
            AddHit(id, px, by, width, bh);
        }
        Button(play, "Play", bx, bw, true);
        float rw = Math.Min(150 * s, bx - 12 * s - (x + pad));   // (left out when the card is too narrow for both)
        if (rw >= 90 * s) Button(room, "Private room", bx - 12 * s - rw, rw, false);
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
        var st = PushReveal(g, 2);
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
