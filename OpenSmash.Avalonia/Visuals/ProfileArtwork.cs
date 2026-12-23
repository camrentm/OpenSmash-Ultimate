// The Profile page (the player at the header's right), as the Windows launcher's LauncherForm.Competitive.cs: the account on
// the left (sign in; or name, rank, mastery per fighter, the leaderboard choice, sign out) and one leaderboard on the right,
// SSBU Arena's ranked top 10 (by region) or the top mastery (every fighter's, or one's). MainWindow.Discord.cs asks for both.
// Also here: the fighters' stock icons (Max_Hamm's, as ssbuarena.com serves them: OpenSmash.Core.Fighters).
using System.Drawing;
using System.Globalization;
using Avalonia.Input;
using OpenSmash.Core;
using OpenSmash.Launcher;
using SkiaSharp;
namespace OpenSmash.Visuals;

public sealed partial class ClassicSurface
{
    readonly Dictionary<string, Bitmap?> _fighterIcons = new();

    /// <summary>SSBU Arena's ranked is offered (OPENSMASH_MASTERY_UI=0 or OPENSMASH_ARENA_CARD=0: not)</summary>
    internal static bool CompetitiveOn => Mastery.UiOn && Mastery.ArenaCardOn;

    Bitmap? FighterIcon(string? fighter)
    {
        string? folder = Fighters.IconFolder(fighter);
        if (folder == null || fighter == null) return null;
        if (_fighterIcons.TryGetValue(folder, out var img) && img != null) return img;
        if (Community.IconBytes?.Invoke(fighter) is not { } bytes) return null;
        img = SKBitmap.Decode(bytes) is { } decoded ? new Bitmap(decoded) : null;
        _fighterIcons[folder] = img;
        return img;
    }

    /// <summary>a fighter's stock icon in a size x size square; without one, its initial on a disc</summary>
    void DrawFighter(Graphics g, string? fighter, float x, float y, float size)
    {
        if (string.IsNullOrEmpty(fighter)) return;
        if (FighterIcon(fighter) is { } img) { g.DrawImage(img, new RectangleF(x, y, size, size), _alpha); return; }
        using (var b = new SolidBrush(A(ArtworkTheme.Bg3))) g.FillEllipse(b, x, y, size, size);
        string name = Fighters.Name(fighter);
        ArtworkTheme.Label(g, name.Length > 0 ? name[..1].ToUpperInvariant() : "?", FB(size * 0.42f, true), A(ArtworkTheme.Muted), x, y, size, 0, StringAlignment.Center, size);
    }

    static Color TierColor(RankedRow r)
    {
        string c = r.TierColor ?? "#8C9AAD";
        try { return Color.FromArgb(255, Convert.ToInt32(c.Substring(1, 2), 16), Convert.ToInt32(c.Substring(3, 2), 16), Convert.ToInt32(c.Substring(5, 2), 16)); }
        catch (FormatException) { return Color.FromArgb(255, 0x8C, 0x9A, 0xAD); }
    }

    /// <summary>the signed-in player's own row of the ranked board shown, once they have played their placements</summary>
    RankedRow? MyRankedRow() => Community.Me is { Username.Length: > 0 } me
        ? Community.RankedRows?.FirstOrDefault(r => string.Equals(r.Username, me.Username, StringComparison.OrdinalIgnoreCase) && r.Tag == me.Tag && r.Placed) : null;

    // A tier: its diamond and its name, in its colour. x is its left end, or its right end with fromRight.
    void PaintTier(Graphics g, RankedRow r, float x, float y, float h, float px, bool fromRight = false, float room = 0)
    {
        float s = _s, d = px * 0.55f, cy = y + h / 2;
        var f = FB(px, true);
        string name = r.Tier != "" ? r.Tier : UiLocale.Text("Unranked");
        if (room > 0) name = Fit(g, name, f, room - 2 * d - 8 * s);
        if (fromRight) x -= ArtworkTheme.TextWidth(g, name, f, 0, false) + 2 * d + 8 * s;
        var c = TierColor(r);
        using (var b = new SolidBrush(A(c))) g.FillPolygon(b, new[] { new PointF(x + d, cy - d * 1.15f), new PointF(x + 2 * d, cy), new PointF(x + d, cy + d * 1.15f), new PointF(x, cy) });
        ArtworkTheme.Label(g, name, f, A(c), x + 2 * d + 8 * s, y, h);
    }

    static string N(long v) => v.ToString("N0", CultureInfo.InvariantCulture);

    // ---- the page
    string _boardTab = "";   // (one of BoardTabs, or "me": the account, a tab of its own in a narrow window)
    static List<string> BoardTabs()
    {
        var tabs = new List<string>();
        if (CompetitiveOn) tabs.Add("ranked");
        if (!Mastery.UiOn) tabs.Add("gsp");
        else if (Mastery.TopOn) tabs.Add("mastery");
        return tabs;
    }

    void PaintProfile(Graphics g, int W, int H)
    {
        float s = _s, x = Gutter * s, total = W - 2 * x, top = ContentTop * s, bottom = H - 60 * s;
        PaintSectionHead(g, "Profile");
        var tabs = BoardTabs();
        bool me = Community.AccountMode || Community.HasApp || Community.SignedIn;
        if (me && tabs.Count > 0 && total < 720 * s)
        {
            tabs.Insert(0, "me");
            PaintBoard(g, x, total, top, bottom, tabs);
            return;
        }
        float meW = !me ? 0 : tabs.Count == 0 ? Math.Min(total, 520 * s) : Math.Clamp(total * 0.3f, 250 * s, 330 * s), gap = 32 * s;
        if (me)
        {
            var st = PushReveal(g, 0);
            PaintAccount(g, x, top, meW, bottom);
            if (tabs.Count > 0) using (var pen = new Pen(A(ArtworkTheme.Fade(ArtworkTheme.Text, 0.22f)), Math.Max(1, s))) g.DrawLine(pen, x + meW + gap, top, x + meW + gap, bottom);
            PopFade(g, st);
        }
        if (tabs.Count > 0) PaintBoard(g, me ? x + meW + 2 * gap : x, me ? total - meW - 2 * gap : total, top, bottom, tabs);
    }

    void PaintAccount(Graphics g, float x, float y, float w, float bottom)
    {
        float s = _s, bh = 40 * s;
        var c = Community;
        void Button(string id, string label, float bx, float by, float bw, bool primary)
        {
            ArtworkTheme.ButtonAnimated(g, label, bx, by, bw, bh, s, primary, Hov(id, _hover == id), true, 14.5f * s, _alpha, press: Press(id));
            AddHit(id, bx, by, bw, bh);
        }
        bool mastery = Mastery.UiOn;
        if (!c.SignedIn)
        {
            ArtworkTheme.Label(g, "Your account", FB(22 * s, true), A(ArtworkTheme.Text), x, y, 30 * s);
            string line = mastery ? "Sign in to see your mastery and rank." : "Sign in to see your GSP and rank.";
            float lh = BodyHeight(g, line, FB(15 * s), w + 64 * s);
            ArtworkTheme.DrawWrapped(g, line, FB(15 * s), A(ArtworkTheme.Muted), x - 2 * s, y + 38 * s, w, lh + 4 * s);
            string id = c.Busy ? "community:cancel" : "community:signin";
            Button(id, c.Busy ? "Cancel" : c.AccountMode ? "Sign in" : "Sign in with Discord", x, y + 38 * s + lh + 16 * s, Math.Min(w, 220 * s), !c.Busy);
            string note = c.Busy ? "Finish in the browser." : c.Error;
            if (note != "") ArtworkTheme.DrawWrapped(g, note, FB(13.5f * s), A(c.Busy ? ArtworkTheme.Muted : ArtworkTheme.Bad), x - 2 * s, y + 62 * s + lh + bh, w, 60 * s);
            return;
        }

        // who
        float a = 56 * s, tx = x + a + 16 * s, tw = w - a - 16 * s;
        PaintAvatar(g, x, y, a);
        var nf = FB(20 * s, true);
        ArtworkTheme.Label(g, Fit(g, c.ShownName ?? "You", nf, tw), nf, A(ArtworkTheme.Text), tx, y + 4 * s, 26 * s);
        string sub = c.AccountMode && c.Me?.DiscordId == null ? "Signed in" : "Signed in with Discord";
        ArtworkTheme.Label(g, ArtworkTheme.FitText(g, sub, FB(14 * s), 0, tw), FB(14 * s), A(ArtworkTheme.Muted), tx, y + 31 * s, 20 * s);
        float cy = y + a + 18 * s;

        // what they can do, from the bottom up
        float by = bottom - bh;
        bool manage = c.AccountMode && c.AccountPage;
        float half = (w - 10 * s) / 2;
        if (manage) Button("community:manage", "Manage account", x, by, half + 10 * s, false);
        Button("community:signout", "Sign out", manage ? x + half + 20 * s : x, by, manage ? half - 10 * s : half, false);
        float sy = by - 56 * s;
        SettingsLine(g, x, x + w, sy);
        float hv = Hov("community:shown", _hover == "community:shown");
        var (sf, st) = FitNav(g, "Show me on leaderboards", 15 * s, w - (SwitchW + 14) * s);
        ArtworkTheme.Label(g, st, sf, A(ArtworkTheme.Text), x, sy, 48 * s);
        SettingsSwitch(g, x + w, sy, 48 * s, c.Shown, hv);
        AddHit("community:shown", x, sy, w, 48 * s);
        if (c.Error != "") { sy -= 22 * s; ArtworkTheme.Label(g, Fit(g, UiLocale.Text(c.Error), FB(13 * s), w), FB(13 * s), A(ArtworkTheme.Bad), x, sy, 20 * s); }

        // the rank, when the board shown has it
        SettingsLine(g, x, x + w, cy);
        if (CompetitiveOn && MyRankedRow() is { } mine)
        {
            float rh = 46 * s;
            PaintTier(g, mine, x, cy, rh, 15 * s);
            ArtworkTheme.Label(g, RankedBoard.RatingShown(mine), FB(18 * s, true), A(ArtworkTheme.Text), x, cy, rh, 0, StringAlignment.Far, w);
            cy += rh;
            SettingsLine(g, x, x + w, cy);
        }
        cy += 14 * s;
        if (mastery && c.AccountMode) PaintMyMastery(g, x, cy, w, sy - 8 * s);
        else PaintMyGsp(g, x, cy, w, sy - 8 * s);
    }

    void PaintMyMastery(Graphics g, float x, float y, float w, float bottom)
    {
        float s = _s, rowH = 28 * s;
        var m = Community.Mastery;
        ArtworkTheme.Label(g, "Mastery", FB(16 * s, true), A(ArtworkTheme.Text), x, y, 22 * s);
        if (m != null && m.Fighters.Count > 0)
        {
            string total = N(m.Total);
            if (m.Rank != null) total = Mastery.Place(m.Rank) + "  \u00B7  " + total;
            ArtworkTheme.Label(g, total, FB(15 * s, true), A(ArtworkTheme.Text), x, y, 22 * s, 0, StringAlignment.Far, w);
        }
        y += 32 * s;
        if (m == null || m.Fighters.Count == 0)
        {
            ArtworkTheme.DrawWrapped(g, !Community.MasteryAsked ? "Loading..." : m == null ? "Not available now." : "No mastery points yet. You get them by playing online.", FB(14 * s), A(ArtworkTheme.Muted), x - 2 * s, y, w, 44 * s);
            return;
        }
        // points, games, wins: the last two only where there is room for the names too
        bool wide = w >= 280 * s;
        float cWins = x + w, cGames = cWins - 48 * s, cPoints = wide ? cGames - 54 * s : cWins;
        var hf = FB(12 * s);
        ArtworkTheme.Label(g, "Points", hf, A(ArtworkTheme.Dim), 0, y, 16 * s, 0, StringAlignment.Far, cPoints);
        if (wide) { ArtworkTheme.Label(g, "Games", hf, A(ArtworkTheme.Dim), 0, y, 16 * s, 0, StringAlignment.Far, cGames); ArtworkTheme.Label(g, "Wins", hf, A(ArtworkTheme.Dim), 0, y, 16 * s, 0, StringAlignment.Far, cWins); }
        y += 18 * s;
        foreach (var r in m.Fighters.Take(Math.Max(1, (int)((bottom - y) / rowH))))
        {
            DrawFighter(g, r.Fighter, x, y + (rowH - 20 * s) / 2, 20 * s);
            float pw = ArtworkTheme.Label(g, N(r.Total), FB(14 * s, true), A(ArtworkTheme.Text), 0, y, rowH, 0, StringAlignment.Far, cPoints);
            ArtworkTheme.Label(g, Fit(g, Mastery.FighterName(r.Fighter), FB(14 * s), cPoints - pw - 10 * s - x - 28 * s), FB(14 * s), A(ArtworkTheme.Text), x + 28 * s, y, rowH);
            if (wide) { ArtworkTheme.Label(g, N(r.Games), FB(13 * s), A(ArtworkTheme.Muted), 0, y, rowH, 0, StringAlignment.Far, cGames); ArtworkTheme.Label(g, N(r.Wins), FB(13 * s), A(ArtworkTheme.Muted), 0, y, rowH, 0, StringAlignment.Far, cWins); }
            y += rowH;
        }
    }

    void PaintMyGsp(Graphics g, float x, float y, float w, float bottom)
    {
        float s = _s, rowH = 28 * s;
        var c = Community;
        ArtworkTheme.Label(g, "GSP per fighter", FB(16 * s, true), A(ArtworkTheme.Text), x, y, 22 * s);
        int place = c.Mine?.Rank > 0 ? c.Mine.Rank : c.Rank;
        if (place > 0) ArtworkTheme.Label(g, "#" + place.ToString(CultureInfo.InvariantCulture), FB(15 * s, true), A(ArtworkTheme.Text), x, y, 22 * s, 0, StringAlignment.Far, w);
        y += 32 * s;
        if (c.Records.Count == 0) { ArtworkTheme.Label(g, "No online matches yet.", FB(14 * s), A(ArtworkTheme.Muted), x, y, 20 * s); return; }
        foreach (var r in c.Records.Take(Math.Max(1, (int)((bottom - y) / rowH))))
        {
            string gsp = N(r.Gsp);
            if (c.FighterRanks.TryGetValue(r.Fighter, out int fr) && fr > 0) gsp = $"#{fr}   " + gsp;
            float gw = ArtworkTheme.Label(g, gsp, FB(14 * s, true), A(ArtworkTheme.Text), x, y, rowH, 0, StringAlignment.Far, w);
            ArtworkTheme.Label(g, Fit(g, DiscordAccount.FighterName(r.Fighter), FB(14 * s), w - gw - 10 * s), FB(14 * s), A(ArtworkTheme.Text), x, y, rowH);
            y += rowH;
        }
    }

    // One leaderboard: its tabs and its filter over a line, ten rows, and the link to the whole list.
    void PaintBoard(Graphics g, float x, float cw, float top, float bottom, List<string> tabs)
    {
        float s = _s, headH = 38 * s;
        var c = Community;
        string tab = tabs.Contains(_boardTab) ? _boardTab : tabs[0];
        var st = PushReveal(g, 1);
        float tx = x;
        for (int i = 0; i < tabs.Count; i++)
        {
            string id = "comp:tab:" + tabs[i], name = tabs[i] == "me" ? "Account" : tabs[i] == "ranked" ? "Ranked" : tabs[i] == "mastery" ? "Mastery" : "GSP";
            bool on = tabs[i] == tab;
            float w = ArtworkTheme.Label(g, name, FB(20 * s, true), A(on ? ArtworkTheme.Text : ArtworkTheme.Mix(ArtworkTheme.Dim, ArtworkTheme.Text, Hov(id, _hover == id))), tx, top, headH - 8 * s);
            if (on && tabs.Count > 1) using (var b = new SolidBrush(A(ArtworkTheme.Accent))) g.FillRectangle(b, tx, top + headH - 2.5f * s, w, 2.5f * s);
            AddHit(id, tx - 6 * s, top, w + 12 * s, headH);
            tx += w + 28 * s;
        }
        if (tab == "ranked")
        {
            float rx = x + cw, pad = cw < 560 * s ? 12 * s : 22 * s;
            for (int i = RankedBoard.Regions.Length - 1; i >= 0; i--)
            {
                string id = "community:region:" + i.ToString(CultureInfo.InvariantCulture);
                bool on = i == c.RankedRegion;
                var f = FB((cw < 560 * s ? 12 : 13.5f) * s, true);
                float w = ArtworkTheme.TextWidth(g, RegionName(i), f, 0, false) + pad, h = 28 * s, hv = Hov(id, _hover == id);
                rx -= w;
                if (rx < tx) break;
                using (var p = ArtworkTheme.RoundRect(rx, top, w, h, 5 * s))
                using (var b = new SolidBrush(A(ArtworkTheme.Fade(ArtworkTheme.Text, on ? 0.16f : 0.08f * hv)))) g.FillPath(b, p);
                DrawName(g, RegionName(i), f, on ? ArtworkTheme.Text : ArtworkTheme.Mix(ArtworkTheme.Muted, ArtworkTheme.Text, hv), rx + pad / 2, top, h);
                AddHit(id, rx, top, w, h);
                rx -= pad / 6;
            }
        }
        float boxW = Math.Min(210 * s, cw * 0.45f), boxX = x + cw - boxW, boxH = 32 * s;
        if (tab == "mastery" && c.AccountMode)
        {
            float hv = Hov("comp:fighter", _hover == "comp:fighter");
            SettingsBox(g, boxX, top - 2 * s, boxW, boxH, hv, _fighterPickOpen);
            string label = c.BoardFighter != null ? Mastery.FighterName(c.BoardFighter) : UiLocale.Text("All fighters");
            ArtworkTheme.Label(g, Fit(g, label, FB(14 * s, true), boxW - 44 * s), FB(14 * s, true), A(ArtworkTheme.Text), boxX + 14 * s, top - 2 * s, boxH);
            PaintChevron(g, boxX + boxW - 18 * s, top - 2 * s + boxH / 2, _fighterPickOpen);
            AddHit("comp:fighter", boxX, top - 2 * s, boxW, boxH);
        }
        SettingsLine(g, x, x + cw, top + headH);
        PopFade(g, st);
        if (tab == "me") { PaintAccount(g, x, top + headH + 22 * s, cw, bottom); return; }

        // the whole list on its site
        {
            string id = tab == "ranked" ? "community:arena-board" : "community:board";
            float hv = Hov(id, _hover == id), lh = 24 * s;
            float lw = PaintLink(g, "Full leaderboard", x, bottom - lh, lh, hv);
            AddHit(id, x, bottom - lh, lw, lh);
            if (tab != "gsp") ArtworkTheme.Label(g, "Stock icons by Max_Hamm", FB(12 * s), A(ArtworkTheme.Dim), x, bottom - lh, lh, 0, StringAlignment.Far, cw);
        }
        float rowsTop = top + headH + 30 * s, rowsBottom = bottom - 34 * s;
        if (tab == "ranked") PaintRankedRows(g, x, cw, rowsTop, rowsBottom);
        else PaintPointsRows(g, x, cw, rowsTop, rowsBottom, tab == "mastery");
        if (_fighterPickOpen && tab == "mastery" && c.AccountMode) PaintFighterPick(g, boxX, top + 34 * s, boxW, bottom);
    }

    float PaintLink(Graphics g, string text, float x, float y, float h, float hover)
    {
        float s = _s;
        var f = FB(14 * s, true);
        Color ink = A(ArtworkTheme.Mix(ArtworkTheme.Accent, ArtworkTheme.Text, 0.6f * hover));
        float w = ArtworkTheme.Label(g, text, f, ink, x, y, h);
        using (var pen = new Pen(ink, Math.Max(1, s))) g.DrawLine(pen, x, y + h / 2 + 9 * s, x + w, y + h / 2 + 9 * s);
        return w;
    }

    void PaintChevron(Graphics g, float cx, float cy, bool open)
    {
        float s = _s, a = 4.5f * s, d = open ? -1 : 1;
        using var pen = new Pen(A(ArtworkTheme.Text), Math.Max(1.2f, 1.6f * s));
        g.DrawLines(pen, new[] { new PointF(cx - a, cy - a * 0.5f * d), new PointF(cx, cy + a * 0.5f * d), new PointF(cx + a, cy - a * 0.5f * d) });
    }

    void BoardHead(Graphics g, float top, params (string Name, float X, bool Right)[] columns)
    {
        foreach (var (name, x, right) in columns)
            ArtworkTheme.Label(g, name, FB(12.5f * _s), A(ArtworkTheme.Dim), right ? 0 : x, top - 24 * _s, 18 * _s, 0, right ? StringAlignment.Far : StringAlignment.Near, right ? x : 0);
    }

    void BoardNote(Graphics g, float x, float top, float cw, string text)
    {
        var st = PushReveal(g, 2);
        ArtworkTheme.DrawText(g, text, FB(15 * _s), A(ArtworkTheme.Muted), x - 2 * _s, top + 6 * _s, cw, 24 * _s);
        PopFade(g, st);
    }

    // ten rows, or as many as are there: what draws one gets its top and height
    void BoardRows(Graphics g, int count, float x, float cw, float top, float bottom, Action<int, float, float> row)
    {
        float s = _s, rowH = Math.Clamp((bottom - top) / Math.Max(10, count), 26 * s, 40 * s);
        for (int i = 0; i < count && top + (i + 1) * rowH <= bottom + 1; i++)
        {
            var st = PushReveal(g, 2 + i, false);
            SettingsLine(g, x, x + cw, top + i * rowH);
            row(i, top + i * rowH, rowH);
            PopFade(g, st);
        }
    }

    void PaintPlace(Graphics g, long place, float x, float y, float h) =>
        ArtworkTheme.Label(g, place.ToString(CultureInfo.InvariantCulture), FB(15 * _s, true), A(place <= 3 ? ArtworkTheme.Text : ArtworkTheme.Dim), 0, y, h, 0, StringAlignment.Far, x);

    void PaintRankedRows(Graphics g, float x, float cw, float top, float bottom)
    {
        float s = _s;
        var c = Community;
        var rows = c.RankedRows ?? new List<RankedRow>();
        if (rows.Count == 0) { BoardNote(g, x, top - 20 * s, cw, !c.RankedAsked ? "Loading..." : c.RankedFailed ? "Not available now." : "No ranked results yet."); return; }
        bool narrow = cw < 560 * s;
        float icon = 24 * s, cPlace = x + 24 * s, cIcons = x + 38 * s, cName = cIcons + (narrow ? 1 : 3) * (icon + 4 * s) + 8 * s;
        float cRating = x + cw - 4 * s, cWl = cRating - 74 * s, cTier = (narrow ? cRating - 70 * s : cWl - 70 * s) - 138 * s;
        BoardHead(g, top, narrow ? [("Player", cName, false), ("Tier", cTier, false), ("Rating", cRating, true)]
            : [("Fighters", cIcons, false), ("Player", cName, false), ("Tier", cTier, false), ("W / L", cWl, true), ("Rating", cRating, true)]);
        var mine = MyRankedRow();
        BoardRows(g, rows.Count, x, cw, top, bottom, (i, y, h) =>
        {
            var r = rows[i];
            PaintPlace(g, r.Rank > 0 ? r.Rank : i + 1, cPlace, y, h);
            float ix = cIcons;
            foreach (var f in r.Fighters.Take(narrow ? 1 : 3)) { DrawFighter(g, f.Fighter, ix, y + (h - icon) / 2, icon); ix += icon + 4 * s; }
            var nf = FB(15.5f * s, true);
            float room = cTier - cName - 12 * s;
            string name = Fit(g, r.Username, nf, room), tag = "#" + r.Tag.ToString("0000", CultureInfo.InvariantCulture);
            float nw = ArtworkTheme.TextWidth(g, name, nf, 0, false);
            DrawName(g, name, nf, r == mine ? ArtworkTheme.Accent : ArtworkTheme.Text, cName, y, h);
            if (nw + 5 * s + ArtworkTheme.TextWidth(g, tag, FB(13 * s), 0, false) <= room) ArtworkTheme.Label(g, tag, FB(13 * s), A(ArtworkTheme.Dim), cName + nw + 5 * s, y, h);
            PaintTier(g, r, cTier, y, h, 13.5f * s, room: 132 * s);
            if (!narrow) ArtworkTheme.Label(g, $"{r.Wins} / {r.Losses}", FB(14 * s), A(ArtworkTheme.Muted), 0, y, h, 0, StringAlignment.Far, cWl);
            ArtworkTheme.Label(g, RankedBoard.RatingShown(r), FB(16 * s, true), A(ArtworkTheme.Text), 0, y, h, 0, StringAlignment.Far, cRating);
        });
    }

    // (names come from the board as they are: never looked up for a translation)
    // The regions keep their short names in every language: a translated "NA East" is too long for the row.
    static string RegionName(int i) => i == 0 ? UiLocale.Text("All") : RankedBoard.RegionLabels[i].Replace("EAST", "East");

    void DrawName(Graphics g, string name, Font f, Color color, float x, float y, float h)
    {
        var (cap, top) = ArtworkTheme.Caps(f);
        using var b = new SolidBrush(A(color));
        g.DrawString(name, f, b, x, y + (h - cap) / 2 - top, ArtworkTheme.Typo);
    }

    // The top mastery (each row with its main fighter) or, with OPENSMASH_MASTERY_UI=0, the GSP top 10.
    void PaintPointsRows(Graphics g, float x, float cw, float top, float bottom, bool mastery)
    {
        float s = _s, icon = 24 * s, cPlace = x + 24 * s, cIcon = x + 38 * s, cPoints = x + cw - 4 * s;
        var c = Community;
        string? only = mastery && c.AccountMode ? c.BoardFighter : null;
        var rows = only != null ? c.FighterRows : c.TopMastery;
        int count = mastery ? rows?.Count ?? 0 : c.Top.Count;
        if (count == 0)
        {
            bool asked = !mastery ? c.Asked : only != null ? c.FighterAsked : c.TopMasteryAsked;
            BoardNote(g, x, top - 20 * s, cw, !asked ? "Loading..." : only != null && rows != null ? "No one yet." : "Not available now.");
            return;
        }
        float cName = mastery ? cIcon + icon + 12 * s : cIcon;
        BoardHead(g, top, ("Player", cName, false), (mastery ? "Points" : "GSP", cPoints, true));
        BoardRows(g, count, x, cw, top, bottom, (i, y, h) =>
        {
            string who, points; long place; bool mine = false;
            if (mastery)
            {
                var r = rows![i];
                (who, points, place) = (Mastery.Who(r), N(r.Total), r.Pos > 0 ? r.Pos : i + 1);
                if ((only ?? r.MainFighter) is { Length: > 0 } fighter) DrawFighter(g, fighter, cIcon, y + (h - icon) / 2, icon);
            }
            else
            {
                var r = c.Top[i];
                (who, points, place) = (CommunityFeed.Who(r), N(r.Gsp), r.Rank);
                mine = c.Mine != null && c.Mine.Id == r.Id;
            }
            PaintPlace(g, place, cPlace, y, h);
            float pw = ArtworkTheme.Label(g, points, FB(16 * s, true), A(ArtworkTheme.Text), 0, y, h, 0, StringAlignment.Far, cPoints);
            var nf = FB(15.5f * s, true);
            DrawName(g, Fit(g, who, nf, cPoints - pw - 16 * s - cName), nf, mine ? ArtworkTheme.Accent : ArtworkTheme.Text, cName, y, h);
        });
    }

    // ---- the mastery board's list of fighters: typing narrows it, the wheel and Up / Down move through it
    bool _fighterPickOpen;
    string _fighterQuery = "";
    int _fighterSel, _fighterFirst, _fighterShown = 1;

    /// <summary>the open list's rows: every fighter (null) first when nothing is searched, then those whose name has what was typed</summary>
    List<string?> FighterEntries()
    {
        var rows = new List<string?>();
        if (_fighterQuery == "") rows.Add(null);
        rows.AddRange(Mastery.FighterKeys.Where(k => Mastery.FighterName(k).Contains(_fighterQuery, StringComparison.OrdinalIgnoreCase)));
        return rows;
    }

    void PaintFighterPick(Graphics g, float x, float y, float w, float bottom)
    {
        float s = _s, rowH = 32 * s, searchH = 36 * s;
        var rows = FighterEntries();
        int shown = _fighterShown = Math.Clamp((int)((bottom - y - searchH - 8 * s) / rowH), 1, Math.Max(1, rows.Count));
        _fighterFirst = Math.Clamp(_fighterFirst, 0, Math.Max(0, rows.Count - shown));
        _fighterSel = Math.Clamp(_fighterSel, 0, Math.Max(0, rows.Count - 1));
        float h = searchH + shown * rowH + 6 * s;
        ArtworkTheme.Card(g, x, y, w, h, s, 1, 0.4f);
        AddHit("comp:fighter:panel", x, y, w, h);
        if (_fighterQuery == "") ArtworkTheme.Label(g, "Type to search", FB(14 * s), A(ArtworkTheme.Dim), x + 14 * s, y, searchH);
        else
        {
            DrawName(g, _fighterQuery, FB(14 * s), ArtworkTheme.Text, x + 14 * s, y, searchH);
            float qw = ArtworkTheme.TextWidth(g, _fighterQuery, FB(14 * s), 0, false);
            using var b = new SolidBrush(A(ArtworkTheme.Accent)); g.FillRectangle(b, x + 16 * s + qw, y + 10 * s, Math.Max(1, 1.5f * s), searchH - 20 * s);
        }
        SettingsLine(g, x, x + w, y + searchH);
        float ly = y + searchH + 3 * s;
        if (rows.Count == 0) { ArtworkTheme.Label(g, "No fighter by that name.", FB(14 * s), A(ArtworkTheme.Muted), x + 14 * s, ly, rowH); return; }
        bool bar = rows.Count > shown;
        for (int i = 0; i < shown; i++)
        {
            int at = _fighterFirst + i;
            string? key = rows[at];
            string id = "comp:pick:" + key;
            float ry = ly + i * rowH, icon = 22 * s;
            bool on = key == Community.BoardFighter;
            RowWash(g, x + 1, ry, w - 2, rowH, Math.Max(_hover == id ? 1 : 0, _keys && at == _fighterSel ? 1 : 0), 0.1f);
            if (key != null) DrawFighter(g, key, x + 12 * s, ry + (rowH - icon) / 2, icon);
            var f = FB(14 * s, on);
            string name = key != null ? Mastery.FighterName(key) : UiLocale.Text("All fighters");
            DrawName(g, Fit(g, name, f, w - 62 * s), f, on ? ArtworkTheme.Accent : ArtworkTheme.Text, key != null ? x + 44 * s : x + 14 * s, ry, rowH);
            AddHit(id, x, ry, w, rowH);
        }
        if (bar)
        {
            float bh = shown * rowH, th = Math.Max(24 * s, bh * shown / rows.Count);
            using var b = new SolidBrush(A(ArtworkTheme.Fade(ArtworkTheme.Text, 0.4f)));
            g.FillRectangle(b, x + w - 6 * s, ly + (bh - th) * _fighterFirst / (rows.Count - shown), 3 * s, th);
        }
    }

    bool FighterWheel(double delta)
    {
        if (!_fighterPickOpen) return false;
        _fighterFirst = Math.Max(0, _fighterFirst - Math.Sign(delta) * 3);   // (PaintFighterPick keeps it inside the list)
        InvalidateVisual();
        return true;
    }

    // (while the list is open every key is its own)
    bool FighterPickKey(Key key)
    {
        if (!_fighterPickOpen) return false;
        var rows = FighterEntries();
        char typed = key is >= Key.A and <= Key.Z ? (char)('a' + (key - Key.A)) : key is >= Key.D0 and <= Key.D9 ? (char)('0' + (key - Key.D0)) : key == Key.Space ? ' ' : '\0';
        if (key is Key.Up or Key.Down)
        {
            _keys = true;
            _fighterSel = Math.Clamp(_fighterSel + (key == Key.Down ? 1 : -1), 0, Math.Max(0, rows.Count - 1));
            if (_fighterSel < _fighterFirst) _fighterFirst = _fighterSel;
            if (_fighterSel >= _fighterFirst + _fighterShown) _fighterFirst = _fighterSel - _fighterShown + 1;
        }
        else if (key == Key.Enter) { if (_fighterSel < rows.Count) Activate("comp:pick:" + rows[_fighterSel]); }
        else if (key == Key.Escape) _fighterPickOpen = false;
        else if (key == Key.Back) { if (_fighterQuery.Length > 0) { _fighterQuery = _fighterQuery[..^1]; _fighterSel = _fighterFirst = 0; } }
        else if (typed != '\0' && _fighterQuery.Length < 24) { _fighterQuery += typed; _fighterSel = _fighterFirst = 0; }
        return true;
    }

    bool ActivateProfile(string id)
    {
        if (!id.StartsWith("comp:")) { if (id.StartsWith("community:")) _fighterPickOpen = false; return false; }
        if (id == "comp:fighter:panel") return true;
        bool open = _fighterPickOpen;
        _fighterPickOpen = false;
        if (id == "comp:fighter")
        {   // (opened at its top each time, nothing searched)
            _fighterPickOpen = !open; _fighterQuery = ""; _fighterSel = _fighterFirst = 0;
        }
        else if (id.StartsWith("comp:tab:")) _boardTab = id[9..];
        else if (id.StartsWith("comp:pick:"))
        {
            string? key = id.Length > 10 ? id[10..] : null;
            if (key != Community.BoardFighter)
            {
                Community.BoardFighter = key; Community.FighterRows = null; Community.FighterAsked = false;
                if (key != null) ActionRequested?.Invoke("community:fighter");   // (MainWindow.Discord.cs)
            }
        }
        return true;
    }
}
