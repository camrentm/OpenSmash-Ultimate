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
    void PaintTier(Graphics g, RankedRow r, float x, float y, float h, float px, bool fromRight = false, float room = 0, Color? ink = null)
    {
        float s = _s, d = px * 0.55f, cy = y + h / 2;
        var f = FB(px, true);
        string name = r.Tier != "" ? r.Tier : UiLocale.Text("Unranked");
        if (room > 0) name = Fit(g, name, f, room - 2 * d - 8 * s);
        if (fromRight) x -= ArtworkTheme.TextWidth(g, name, f, 0, false) + 2 * d + 8 * s;
        var c = TierColor(r);
        using (var b = new SolidBrush(A(c))) g.FillPolygon(b, new[] { new PointF(x + d, cy - d * 1.15f), new PointF(x + 2 * d, cy), new PointF(x + d, cy + d * 1.15f), new PointF(x, cy) });
        ArtworkTheme.Label(g, name, f, A(ink ?? c), x + 2 * d + 8 * s, y, h);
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

    // The page as the game's Vault: the player's card over rays of the page's colour at the left, and the leaderboard as dark
    // tiles on the coloured field at the right. A narrow window has the card as a tab of its own.
    void PaintProfile(Graphics g, int W, int H)
    {
        float s = _s, top = HeaderH * s, bottom = H - StatusH * s;
        Color c = PageColor();
        var tabs = BoardTabs();
        bool me = Community.AccountMode || Community.HasApp || Community.SignedIn, narrow = W < 860 * s;
        if (me && tabs.Count > 0 && narrow) tabs.Insert(0, "me");
        float split = narrow || !me ? 0 : tabs.Count == 0 ? W : Math.Clamp(W * .342f, 400 * s, 460 * s), margin = (narrow ? 30 : 40) * s;
        g.DrawImage(PageImage("profile:" + (int)split, W, top, bottom, q => PaintProfileField(q, W, top, bottom, split, c)), new RectangleF(0, top, W, bottom - top));
        PaintPageName(g, "Profile", top);
        if (split > 0)
        {
            var st = ProfileIn(g, 0, -1);
            float w = Math.Min(split - 2 * margin, 420 * s);
            PaintAccount(g, tabs.Count == 0 ? (W - w) / 2 : margin, top + 72 * s, w, bottom - 30 * s);
            PopFade(g, st);
        }
        if (tabs.Count == 0) return;
        float x = split + margin, y = top + (split > 0 ? 34 : 72) * s;
        using (new Scheme(ArtworkTheme, TileDark(c), Color.White, Slate)) PaintBoard(g, x, W - x - margin, y, bottom - 30 * s, tabs);
    }

    Color TileDark(Color c) => ArtworkTheme.Mix(c, Color.Black, .84f);
    Color TilePale(Color c) => ArtworkTheme.Mix(c, Color.White, .84f);

    // A part of the page coming in: a short slide from the side it lies on.
    GraphicsState ProfileIn(Graphics g, int i, int side = 1)
    {
        float e = ArtworkTheme.Ease(Clamp01(((float)(Now - _viewAt) - i * .015f) / .16f));
        var st = PushFade(g, e, 0);
        g.TranslateTransform(side * 46 * _s * (1 - e), 0);
        return st;
    }

    // What lies still behind the page: rays in the page's colour made light, and the field with its round corner.
    void PaintProfileField(Graphics g, int W, float top, float bottom, float split, Color c)
    {
        float s = _s, cx = split * .5f, cy = top + (bottom - top) * .4f, far = 1500 * s;
        if (split > 0)
        {
            var light = ArtworkTheme.Mix(c, Color.White, .7f);
            using (var b = new LinearGradientBrush(new RectangleF(0, top, W, bottom - top), light, ArtworkTheme.Mix(c, Color.White, .42f), LinearGradientMode.Vertical)) g.FillRectangle(b, 0, top, W, bottom - top);
            for (int i = 0; i < 14; i++)
            {
                float a = i * MathF.PI / 7 + .1f;
                Poly(g, ArtworkTheme.Fade(Color.White, .34f), (cx, cy), (cx + far * MathF.Cos(a), cy + far * MathF.Sin(a)), (cx + far * MathF.Cos(a + .22f), cy + far * MathF.Sin(a + .22f)));
            }
            if (split >= W) return;
        }
        (float X, float Y)[] at = [(split, top - 1), (W + 1, top - 1), (W + 1, bottom + 1), (split, bottom + 1)];
        if (split > 0)
        {
            at = Rounded(at, 0, 0, 0, 150 * s);
            using var edge = PolyPath(at);
            Glow(g, edge, ArtworkTheme.Mix(c, Color.Black, .6f), 16 * s, .5f);
        }
        using var path = PolyPath(at);
        var st = g.Save(); g.SetClip(path, CombineMode.Intersect);
        g.DrawImage(FieldImage("profile", c, W - split, bottom - top, 23, .34f), new RectangleF(split, top, W - split, bottom - top));
        g.Restore(st);
    }

    // The page's name in its corner, as in the game's menus.
    void PaintPageName(Graphics g, string title, float top)
    {
        float s = _s, h = 46 * s, z = 26 * s, x = 40 * s, px = 23 * s, nw = NameWidth(UiLocale.Text(title), px), w = x + z + 11 * s + nw + 40 * s;
        Poly(g, Color.FromArgb(255, 10, 8, 10), (0, top), (w, top), (w - 14 * s, top + h), (0, top + h));
        DrawMark(g, "person", new Turn(z / 48, 0, x, top + (h - z) / 2).At, Color.White);
        PaintName(g, UiLocale.Text(title), x + z + 11 * s + nw / 2, top + h / 2, px, Color.White, 0, Color.Transparent);
    }

    // A dark tile with its mark and name in the middle; bright when it is the chosen one, and in the yellow frame with `frame`.
    void ProfileTile(Graphics g, string id, string label, string mark, float x, float y, float w, float h, bool lit, bool frame, float px, float left = 0, float right = 0, bool low = false)
    {
        float s = _s, hv = _hover == id ? 1 : 0, since = (float)(Now - Math.Max(_viewAt, _boardTabAt));
        Color c = PageColor(), bright = Vivid(c);
        (float X, float Y)[] at = [(x, y), (x + w, y), (x + w, y + h), (x, y + h)];
        at = left + right == 0 ? at : low ? Rounded(at, 0, 0, right, left) : Rounded(at, left, right);
        void Fill((float X, float Y)[] shape, Color k) { using var p = PolyPath(shape); using var b = new SolidBrush(A(k)); g.FillPath(b, p); }
        if (frame)
        {
            float k = Math.Clamp(h / (110 * s), .7f, 1) * s, o = (1 - ArtworkTheme.Ease(Clamp01(since / .18f))) * 12 * s;
            using (var p = PolyPath(Wider(at, 13 * k + o))) Glow(g, p, Color.Black, 11 * s, .6f);
            Fill(Wider(at, 14 * k + o), Color.FromArgb(255, 214, 178, 0)); Fill(Wider(at, 12 * k + o), Color.FromArgb(255, 255, 244, 58)); Fill(Wider(at, 3.5f * k), Color.FromArgb(255, 226, 196, 16)); Fill(Wider(at, 1.5f * k), Color.Black);
        }
        using (var path = PolyPath(frame ? Wider(at, -5 * Math.Clamp(h / (110 * s), .7f, 1) * s) : at))
        {
            using (var b = new SolidBrush(A(lit ? bright : ArtworkTheme.Fade(ArtworkTheme.Mix(TileDark(c), c, .3f * hv), .95f)))) g.FillPath(b, path);
            if (lit)
            {
                var st = g.Save(); g.SetClip(path, CombineMode.Intersect);
                Hatch(g, x, y, w, h, .045f, 5);
                if (frame)
                {
                    for (int i = 1; i <= 5; i++) using (var pen = new Pen(A(ArtworkTheme.Fade(Color.Black, .05f)), i * 5 * s) { LineJoin = LineJoin.Round }) g.DrawPath(pen, path);
                    if (since < .16f) using (var b = new SolidBrush(A(ArtworkTheme.Fade(Color.White, .6f * (1 - since / .16f))))) g.FillPath(b, path);
                }
                g.Restore(st);
            }
        }
        label = UiLocale.Text(label);
        float z = px * 1.4f, gap = px * .5f, nw = NameWidth(label, px), fit = Math.Min(1, (w - 32 * s) / (z + gap + nw));
        px *= fit; z *= fit; gap *= fit; nw *= fit;
        float mx = x + (w - z - gap - nw) / 2, cy = y + h / 2;
        Color ink = lit ? Color.White : ArtworkTheme.Mix(TilePale(c), Color.White, hv);
        var put = new Turn(z / 48, 0, mx, cy - z / 2);
        if (frame) foreach (var p in MarkPaths(mark, put.At)) using (p) Glow(g, p, ArtworkTheme.Mix(c, Color.White, .4f), 9 * s, .6f);
        DrawMark(g, mark, put.At, ink);
        PaintName(g, label, mx + z + gap + nw / 2, cy, px, ink, frame ? 1 : 0, Color.Transparent);
        AddHit(id, x, y, w, h);
    }
    double _boardTabAt;

    // The player's card, as the game shows a save file: a sheet of paper over another, a black corner with the name, a picture
    // and lines of numbers; under it the leaderboard choice and what the account can do.
    void PaintAccount(Graphics g, float x, float y, float w, float bottom)
    {
        float s = _s, gap = 14 * s;
        var c = Community;
        if (!c.SignedIn)
        {
            float th = 104 * s, sh = bottom - y - th - 36 * s;
            PaintSheet(g, x, y, w, sh, UiLocale.Text("Your account"));
            float mark = Math.Min(150 * s, sh * .4f), my = y + 44 * s + (sh - 44 * s - mark - 70 * s) / 2;
            DrawMark(g, "person", new Turn(mark / 48, 0, x + (w - mark) / 2, my).At, ArtworkTheme.Mix(PageColor(), Color.White, .5f));
            string line = c.Busy ? "Finish in the browser." : c.Error != "" ? c.Error : Mastery.UiOn ? "Sign in to see your mastery and rank." : "Sign in to see your GSP and rank.";
            var lines = Wrap2(g, UiLocale.Text(line), FB(16 * s), w - 48 * s);
            for (int i = 0; i < lines.Count; i++) DrawCentered(g, lines[i], FB(16 * s), c.Error != "" && !c.Busy ? ArtworkTheme.Bad : PaperInk, x, my + mark + (24 + 24 * i) * s, w, 24 * s);
            string id = c.Busy ? "community:cancel" : "community:signin";
            ProfileTile(g, id, c.Busy ? "Cancel" : "Sign in", c.Busy ? "cancel" : "person", x, bottom - th, w, th, true, true, 44 * s, 46 * s, 46 * s, true);
            _help = UiLocale.Text(c.Busy ? "Stop signing in." : c.AccountMode ? "Sign in with your OpenSmash account." : "Sign in with Discord.");
            return;
        }

        // from the bottom up: the account's tiles, the leaderboard choice, the card in the room left
        float bh = 52 * s, by = bottom - bh, rowH = 44 * s, half = (w - gap) / 2;
        bool manage = c.AccountMode && c.AccountPage;
        if (manage) ProfileTile(g, "community:manage", "Account", "person", x, by, half, bh, false, false, 23 * s, 26 * s, 0, true);
        ProfileTile(g, "community:signout", "Sign out", "leave", manage ? x + half + gap : x, by, manage ? half : w, bh, false, false, 23 * s, manage ? 0 : 26 * s, 26 * s, true);
        float ry = by - gap - rowH;
        float hv = Hov("community:shown", _hover == "community:shown"), end = 112 * s;
        Color rc = PageColor();
        RowBar(g, x, ry, w, rowH, false, end, 0, ArtworkTheme.Mix(TileDark(rc), rc, .3f * hv));
        string show = UiLocale.Text("Show me on leaderboards");
        float spx = 19 * s, sw = NameWidth(show, spx), sroom = w - end - 34 * s;
        if (sw > sroom) { spx *= sroom / sw; sw = sroom; }
        PaintName(g, show, x + 16 * s + sw / 2, ry + rowH / 2, spx, TilePale(rc), 0, Color.Transparent);
        PaintPill(g, UiLocale.Text(c.Shown ? "On" : "Off"), x + w - 90 * s, ry + 8 * s, 76 * s, rowH - 16 * s, c.Shown, true);
        AddHit("community:shown", x, ry, w, rowH);
        _help = _hover switch { "community:manage" => UiLocale.Text("Open your account page in your browser."), "community:signout" => UiLocale.Text("Sign out on this computer."), "community:shown" => UiLocale.Text("Let other players see your name on the leaderboards."), _ => _help };

        float h = ry - gap - 6 * s - y, head = 46 * s, pad = 22 * s;
        bool wide = w > 480 * s;   // (the lines in two columns)
        PaintSheet(g, x, y, w, h, c.ShownName ?? "You");
        float cy = y + head + 22 * s, a = (wide ? 78 : 96) * s;
        using (var b = new SolidBrush(A(PageColor()))) g.FillEllipse(b, x + pad - 5 * s, cy - 5 * s, a + 10 * s, a + 10 * s);
        using (var b = new SolidBrush(A(Color.White))) g.FillEllipse(b, x + pad - 2 * s, cy - 2 * s, a + 4 * s, a + 4 * s);
        string called = c.ShownName ?? "";
        if (AvatarImage() == null && called != "" && Lettered(called[..1]))
        {
            using (var b = new SolidBrush(A(PageColor()))) g.FillEllipse(b, x + pad + 2 * s, cy + 2 * s, a - 4 * s, a - 4 * s);
            PaintName(g, called[..1].ToUpperInvariant(), x + pad + a / 2, cy + a / 2, 56 * s, Color.White, 0, ArtworkTheme.Mix(PageColor(), Color.Black, .35f));
        }
        else PaintAvatar(g, x + pad + 2 * s, cy + 2 * s, a - 4 * s);

        float lx = x + pad + a + 20 * s, lr = x + w - pad, lh = 27 * s, ly = cy - 6 * s, lt = ly + (wide ? 6 * s : 0), second = (lx + lr) / 2 + 12 * s, end2 = lr;
        if (wide) { lr = second - 24 * s; lh = 34 * s; ly = lt; }
        void Line(string label, string value, RankedRow? tier = null)
        {
            var lf = FB(14 * s);
            float vw = tier != null ? 0 : ArtworkTheme.Label(g, value, FB(17.5f * s, true), A(PaperInk), 0, ly, lh, 0, StringAlignment.Far, lr);
            if (tier != null) PaintTier(g, tier, lr, ly, lh, 15.5f * s, true, lr - lx - 44 * s, PaperInk);
            else ArtworkTheme.Label(g, ArtworkTheme.FitText(g, label, lf, 0, lr - lx - vw - 8 * s), lf, A(PaperMuted), lx, ly, lh);
            if (tier != null) ArtworkTheme.Label(g, label, lf, A(PaperMuted), lx, ly, lh);
            using (var pen = new Pen(A(PaperLine), Math.Max(1, s))) g.DrawLine(pen, lx, ly + lh, lr, ly + lh);
            ly += lh;
        }
        var m = c.Mastery;
        bool points = Mastery.UiOn && c.AccountMode;
        if (CompetitiveOn)
        {
            var mine = MyRankedRow();
            Line("Rank", "\u2013", mine);
            Line("Rating", mine != null ? RankedBoard.RatingShown(mine) : "\u2013");
        }
        if (wide && CompetitiveOn) { lx = second; lr = end2; ly = lt; }
        if (points)
        {
            Line("Mastery", m != null && m.Fighters.Count > 0 ? N(m.Total) : "\u2013");
            Line("Mastery place", m?.Rank != null ? Mastery.Place(m.Rank) : "\u2013");
        }
        else
        {
            int place = c.Mine?.Rank > 0 ? c.Mine.Rank : c.Rank;
            Line("Place", place > 0 ? "#" + place.ToString(CultureInfo.InvariantCulture) : "\u2013");
        }
        float fy = Math.Max(cy + a, ly) + 22 * s, fb = y + h - 12 * s;
        if (c.Error != "") { fb -= 22 * s; ArtworkTheme.Label(g, Fit(g, UiLocale.Text(c.Error), FB(13 * s), w - 2 * pad), FB(13 * s), A(ArtworkTheme.Bad), x + pad, fb, 20 * s); }
        if (points) PaintMyMastery(g, x + pad, fy, w - 2 * pad, fb);
        else PaintMyGsp(g, x + pad, fy, w - 2 * pad, fb);
    }

    static readonly Color Paper = Color.FromArgb(255, 246, 245, 241), PaperInk = Color.FromArgb(255, 58, 54, 52), PaperMuted = Color.FromArgb(255, 122, 116, 112), PaperLine = Color.FromArgb(255, 212, 208, 200);

    // A sheet of paper lying on another, its black corner with a name and the page's colour beside it.
    void PaintSheet(Graphics g, float x, float y, float w, float h, string name)
    {
        float s = _s, head = 46 * s, k = 2 * s;
        Poly(g, ArtworkTheme.Fade(Color.Black, .22f), (x - 4 * s, y + 12 * s), (x + w + 10 * s, y - 6 * s), (x + w + 7 * s, y + h + 3 * s), (x + 5 * s, y + h + 11 * s));
        Poly(g, Color.FromArgb(255, 30, 24, 28), (x - k, y - k), (x + w + k, y - k), (x + w + k, y + h + k), (x - k, y + h + k));
        using (var b = new SolidBrush(A(Paper))) g.FillRectangle(b, x, y, w, h);
        var st = g.Save(); g.SetClip(new RectangleF(x, y, w, h), CombineMode.Intersect);
        for (int i = 0; i < 3; i++)
        {
            float r = (150 + 95 * i) * s;
            using var pen = new Pen(A(ArtworkTheme.Fade(Color.FromArgb(255, 226, 222, 212), .3f)), 34 * s);
            g.DrawEllipse(pen, x + w / 2 - r, y + head + (h - head) / 2 - r, 2 * r, 2 * r);
        }
        g.Restore(st);
        float room = w * .72f - 40 * s;
        bool heavy = Lettered(name);
        float px = 24 * s, nw = heavy ? NameWidth(name, px) : ArtworkTheme.TextWidth(g, name, FB(px, true), 0, false);
        if (nw > room) { px *= room / nw; nw = room; }
        float cut = Math.Max(w * .56f, nw + 46 * s);
        using (var b = new SolidBrush(A(PageColor()))) g.FillRectangle(b, x, y, w, head);
        st = g.Save(); g.SetClip(new RectangleF(x, y, w, head)); Hatch(g, x, y, w, head, .07f); g.Restore(st);
        Poly(g, Color.Black, (x, y), (x + cut + 22 * s, y), (x + cut, y + head), (x, y + head));
        if (heavy) PaintName(g, name, x + 20 * s + nw / 2, y + head / 2, px, Color.White, 0, Color.Transparent);
        else DrawName(g, name, FB(px, true), Color.White, x + 20 * s, y, head);
    }

    // The heavy face has only Latin letters: a player's name in others is drawn in the text's face, which finds them.
    static bool Lettered(string name) => name.All(k => k <= 0xFF);
    void PaintHeading(Graphics g, string text, float x, float y, float h, float px, Color c)
    {
        text = UiLocale.Text(text);
        PaintName(g, text, x + NameWidth(text, px) / 2, y + h / 2, px, c, 0, Color.Transparent);
    }
    void DrawCentered(Graphics g, string text, Font f, Color c, float x, float y, float w, float h) =>
        DrawName(g, text, f, c, x + (w - ArtworkTheme.TextWidth(g, text, f, 0, false)) / 2, y, h);

    // The card's fighters: points, games and wins, the best first.
    void PaintMyMastery(Graphics g, float x, float y, float w, float bottom)
    {
        float s = _s, rowH = 30 * s, icon = 24 * s;
        using var paper = new Scheme(ArtworkTheme, Paper, PaperInk, Slate);
        var m = Community.Mastery;
        if (m == null || m.Fighters.Count == 0)
        {
            string note = UiLocale.Text(!Community.MasteryAsked ? "Loading..." : m == null ? "Not available now." : "No mastery points yet. You get them by playing online.");
            var lines = Wrap2(g, note, FB(15 * s), w);
            for (int i = 0; i < lines.Count; i++) DrawCentered(g, lines[i], FB(15 * s), PaperMuted, x, y + (bottom - y - lines.Count * 22 * s) / 2 + i * 22 * s, w, 22 * s);
            return;
        }
        float cWins = x + w, cGames = cWins - 44 * s, cPoints = cGames - 52 * s;
        var hf = FB(12.5f * s);
        PaintHeading(g, "Fighters", x, y - 2 * s, 18 * s, 18 * s, PaperInk);
        foreach (var (name, right) in new[] { ("Points", cPoints), ("Games", cGames), ("Wins", cWins) }) ArtworkTheme.Label(g, name, hf, A(PaperMuted), 0, y, 16 * s, 0, StringAlignment.Far, right);
        y += 22 * s;
        foreach (var r in m.Fighters.Take(Math.Max(1, (int)((bottom - y) / rowH))))
        {
            using (var pen = new Pen(A(PaperLine), Math.Max(1, s))) g.DrawLine(pen, x, y, x + w, y);
            DrawFighter(g, r.Fighter, x, y + (rowH - icon) / 2, icon);
            float pw = ArtworkTheme.Label(g, N(r.Total), FB(15 * s, true), A(PaperInk), 0, y, rowH, 0, StringAlignment.Far, cPoints);
            string name = Mastery.FighterName(r.Fighter);
            float room = cPoints - pw - 10 * s - x - icon - 9 * s, nw = ArtworkTheme.TextWidth(g, name, FB(15 * s, true), 0, false);
            var nf = FB(15 * s * Math.Clamp(room / nw * .98f, .8f, 1), true);
            DrawName(g, Fit(g, name, nf, room), nf, PaperInk, x + icon + 9 * s, y, rowH);
            ArtworkTheme.Label(g, N(r.Games), FB(14 * s), A(PaperMuted), 0, y, rowH, 0, StringAlignment.Far, cGames);
            ArtworkTheme.Label(g, N(r.Wins), FB(14 * s), A(PaperMuted), 0, y, rowH, 0, StringAlignment.Far, cWins);
            y += rowH;
        }
    }

    void PaintMyGsp(Graphics g, float x, float y, float w, float bottom)
    {
        float s = _s, rowH = 30 * s;
        var c = Community;
        PaintHeading(g, "GSP per fighter", x, y - 2 * s, 18 * s, 18 * s, PaperInk);
        y += 22 * s;
        if (c.Records.Count == 0) { ArtworkTheme.Label(g, "No online matches yet.", FB(15 * s), A(PaperMuted), x, y + 8 * s, 20 * s); return; }
        foreach (var r in c.Records.Take(Math.Max(1, (int)((bottom - y) / rowH))))
        {
            using (var pen = new Pen(A(PaperLine), Math.Max(1, s))) g.DrawLine(pen, x, y, x + w, y);
            string gsp = N(r.Gsp);
            if (c.FighterRanks.TryGetValue(r.Fighter, out int fr) && fr > 0) gsp = $"#{fr}   " + gsp;
            float gw = ArtworkTheme.Label(g, gsp, FB(15 * s, true), A(PaperInk), x, y, rowH, 0, StringAlignment.Far, w);
            ArtworkTheme.Label(g, Fit(g, DiscordAccount.FighterName(r.Fighter), FB(14.5f * s, true), w - gw - 10 * s), FB(14.5f * s, true), A(PaperInk), x, y, rowH);
            y += rowH;
        }
    }

    // One leaderboard: its tabs as the page's large tiles, the filter, ten rows, and the way to the whole list.
    void PaintBoard(Graphics g, float x, float cw, float top, float bottom, List<string> tabs)
    {
        float s = _s, gap = 18 * s, tabH = (tabs.Count > 2 ? 64 : 80) * s;
        var c = Community;
        string tab = tabs.Contains(_boardTab) ? _boardTab : tabs[0];
        var st = ProfileIn(g, 1);
        bool asks = !c.SignedIn && (tab == "me" || !tabs.Contains("me") && (c.AccountMode || c.HasApp));   // (the frame is on Sign in then)
        float tw = (cw - gap * (tabs.Count - 1)) / tabs.Count;
        foreach (int i in Enumerable.Range(0, tabs.Count).OrderBy(i => tabs[i] == tab))   // (the chosen one last: its frame lies over the others)
        {
            var (name, icon) = tabs[i] switch { "me" => ("You", "person"), "ranked" => ("Ranked", "arena"), "mastery" => ("Mastery", "medal"), _ => ("GSP", "board") };
            string id = "comp:tab:" + tabs[i];
            ProfileTile(g, id, name, icon, x + i * (tw + gap), top, tw, tabH, tabs[i] == tab, tabs[i] == tab && !asks, (tabs.Count > 2 ? 23 : 42) * s, i == 0 ? 54 * s : 0, i == tabs.Count - 1 ? 54 * s : 0);
            if (id == _hover || _help == "" && tabs[i] == tab) _help = UiLocale.Text(tabs[i] switch { "me" => "Your rank and mastery.", "ranked" => "The best players in SSBU Arena's ranked matches.", "mastery" => "The players with the most mastery points.", _ => "The players with the highest GSP." });
        }
        PopFade(g, st);
        float y = top + tabH + 28 * s;
        if (tab == "me") { PaintAccount(g, x, y, cw, bottom); return; }

        st = ProfileIn(g, 2);
        float pillH = 30 * s, boxW = Math.Min(250 * s, cw * .6f), boxX = x + cw - boxW;
        bool pick = tab == "mastery" && c.AccountMode;
        if (tab == "ranked")
        {
            int n = RankedBoard.Regions.Length;
            float pg = 10 * s, pw = cw > 640 * s ? 104 * s : (cw - pg * (n - 1)) / n, px = x + cw - n * pw - (n - 1) * pg;
            for (int i = 0; i < n; i++, px += pw + pg)
            {
                string id = "community:region:" + i.ToString(CultureInfo.InvariantCulture);
                bool here = i == c.RankedRegion;
                PaintPill(g, "", px, y, pw, pillH, here, true);
                DrawCentered(g, RegionName(i), FB(15.5f * s, true), here ? PillInk : Color.FromArgb(255, 84, 92, 98), px, y, pw, pillH);
                AddHit(id, px, y, pw, pillH);
            }
        }
        else if (pick)
        {
            PaintPill(g, c.BoardFighter != null ? Mastery.FighterName(c.BoardFighter) : UiLocale.Text("All fighters"), boxX, y, boxW, pillH, true, true, arrow: true);
            AddHit("comp:fighter", boxX, y, boxW, pillH);
            if (_hover == "comp:fighter") _help = UiLocale.Text("Choose a fighter to see its best players.");
        }
        if (cw > 640 * s || tab != "ranked") PaintHeading(g, "Top 10", x, y, pillH, 26 * s, Color.White);
        PopFade(g, st);

        // the whole list on its site
        float fh = 44 * s, fy = bottom - fh;
        {
            string id = tab == "ranked" ? "community:arena-board" : "community:board";
            ProfileTile(g, id, "Full leaderboard", "board", x, fy, Math.Min(270 * s, cw), fh, false, false, 21 * s, 26 * s, 0, true);
            if (_hover == id) _help = UiLocale.Text("Open the whole list in your browser.");
            if (tab != "gsp" && cw > 520 * s) ArtworkTheme.Label(g, "Stock icons by Max_Hamm", FB(12.5f * s), A(ArtworkTheme.Fade(Color.White, .75f)), x, fy, fh, 0, StringAlignment.Far, cw);
        }
        float rowsTop = y + pillH + 34 * s, rowsBottom = fy - 16 * s;
        if (tab == "ranked") PaintRankedRows(g, x, cw, rowsTop, rowsBottom);
        else PaintPointsRows(g, x, cw, rowsTop, rowsBottom, tab == "mastery");
        if (_fighterPickOpen && pick) PaintFighterPick(g, boxX, y + pillH + 5 * s, boxW, bottom);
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
            ArtworkTheme.Label(g, name, FB(13 * _s, true), A(ArtworkTheme.Fade(Color.White, .82f)), right ? 0 : x, top - 23 * _s, 18 * _s, 0, right ? StringAlignment.Far : StringAlignment.Near, right ? x : 0);
    }

    void BoardNote(Graphics g, float x, float top, float bottom, float cw, string text)
    {
        var st = ProfileIn(g, 3);
        using (var b = new SolidBrush(A(TileDark(PageColor())))) g.FillRectangle(b, x, top, cw, bottom - top);
        Hatch(g, x, top, cw, bottom - top, .035f);
        ArtworkTheme.Label(g, text, FB(19 * _s, true), A(ArtworkTheme.Muted), x, top, bottom - top, 0, StringAlignment.Center, cw);
        PopFade(g, st);
    }

    // ten rows, or as many as are there: what draws one gets its top and height. The player's own is bright and framed.
    void BoardRows(Graphics g, int count, int own, float x, float cw, float top, float bottom, Action<int, float, float> row)
    {
        float s = _s, gap = 5 * s, rowH = Math.Clamp((bottom - top + gap) / 10 - gap, 22 * s, 46 * s);
        foreach (int i in Enumerable.Range(0, count).Where(i => top + (i + 1) * rowH + i * gap <= bottom + 2 * s).OrderBy(i => i == own))
        {
            var st = ProfileIn(g, 3 + i);
            float ry = top + i * (rowH + gap);
            Color c = PageColor();
            if (i == own) using (var b = new SolidBrush(A(Color.White))) g.FillRectangle(b, x - 2.5f * s, ry - 2.5f * s, cw + 5 * s, rowH + 5 * s);
            using (var b = new SolidBrush(A(i == own ? Vivid(c) : ArtworkTheme.Fade(TileDark(c), .95f)))) g.FillRectangle(b, x, ry, cw, rowH);
            if (i == own)
            {
                var clip = g.Save(); g.SetClip(new RectangleF(x, ry, cw, rowH)); Hatch(g, x, ry, cw, rowH, .045f, 5); g.Restore(clip);
                using (new Scheme(ArtworkTheme, Vivid(c), Color.White, Slate)) row(i, ry, rowH);
            }
            else row(i, ry, rowH);
            PopFade(g, st);
        }
    }

    void PaintPlace(Graphics g, long place, float x, float y, float h)
    {
        string text = place.ToString(CultureInfo.InvariantCulture);
        PaintName(g, text, x, y + h / 2, 21 * _s, place == 1 ? FrameYellow : place <= 3 || ArtworkTheme.Bg == Vivid(PageColor()) ? Color.White : TilePale(PageColor()), 0, Color.Transparent);
    }

    void PaintRankedRows(Graphics g, float x, float cw, float top, float bottom)
    {
        float s = _s;
        var c = Community;
        var rows = c.RankedRows ?? new List<RankedRow>();
        if (rows.Count == 0) { BoardNote(g, x, top - 24 * s, bottom, cw, !c.RankedAsked ? "Loading..." : c.RankedFailed ? "Not available now." : "No ranked results yet."); return; }
        bool narrow = cw < 560 * s;
        float icon = 24 * s, cPlace = x + 30 * s, cIcons = x + 58 * s, cName = cIcons + (narrow ? 1 : 3) * (icon + 4 * s) + 8 * s;
        float cRating = x + cw - 18 * s, cWl = cRating - 74 * s, cTier = (narrow ? cRating - 70 * s : cWl - 70 * s) - 138 * s;
        BoardHead(g, top, narrow ? [("Player", cName, false), ("Tier", cTier, false), ("Rating", cRating, true)]
            : [("Fighters", cIcons, false), ("Player", cName, false), ("Tier", cTier, false), ("W / L", cWl, true), ("Rating", cRating, true)]);
        var mine = MyRankedRow();
        BoardRows(g, rows.Count, mine == null ? -1 : rows.IndexOf(mine), x, cw, top, bottom, (i, y, h) =>
        {
            var r = rows[i];
            PaintPlace(g, r.Rank > 0 ? r.Rank : i + 1, cPlace, y, h);
            float ix = cIcons;
            foreach (var f in r.Fighters.Take(narrow ? 1 : 3)) { DrawFighter(g, f.Fighter, ix, y + (h - icon) / 2, icon); ix += icon + 4 * s; }
            var nf = FB(16.5f * s, true);
            float room = cTier - cName - 12 * s;
            string name = Fit(g, r.Username, nf, room), tag = "#" + r.Tag.ToString("0000", CultureInfo.InvariantCulture);
            float nw = ArtworkTheme.TextWidth(g, name, nf, 0, false);
            DrawName(g, name, nf, ArtworkTheme.Text, cName, y, h);
            if (nw + 5 * s + ArtworkTheme.TextWidth(g, tag, FB(13 * s), 0, false) <= room) ArtworkTheme.Label(g, tag, FB(13 * s), A(r == mine ? ArtworkTheme.Muted : ArtworkTheme.Dim), cName + nw + 5 * s, y, h);
            PaintTier(g, r, cTier, y, h, 13.5f * s, room: 132 * s, ink: r == mine ? Color.White : null);
            if (!narrow) ArtworkTheme.Label(g, $"{r.Wins} / {r.Losses}", FB(14 * s), A(ArtworkTheme.Muted), 0, y, h, 0, StringAlignment.Far, cWl);
            ArtworkTheme.Label(g, RankedBoard.RatingShown(r), FB(17.5f * s, true), A(ArtworkTheme.Text), 0, y, h, 0, StringAlignment.Far, cRating);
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
        float s = _s, icon = 24 * s, cPlace = x + 30 * s, cIcon = x + 58 * s, cPoints = x + cw - 18 * s;
        var c = Community;
        string? only = mastery && c.AccountMode ? c.BoardFighter : null;
        var rows = only != null ? c.FighterRows : c.TopMastery;
        int count = mastery ? rows?.Count ?? 0 : c.Top.Count;
        if (count == 0)
        {
            bool asked = !mastery ? c.Asked : only != null ? c.FighterAsked : c.TopMasteryAsked;
            BoardNote(g, x, top - 24 * s, bottom, cw, !asked ? "Loading..." : only != null && rows != null ? "No one yet." : "Not available now.");
            return;
        }
        float cName = mastery ? cIcon + icon + 12 * s : cIcon;
        BoardHead(g, top, ("Player", cName, false), (mastery ? "Points" : "GSP", cPoints, true));
        BoardRows(g, count, mastery || c.Mine == null ? -1 : c.Top.FindIndex(r => r.Id == c.Mine.Id), x, cw, top, bottom, (i, y, h) =>
        {
            string who, points; long place;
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
            }
            PaintPlace(g, place, cPlace, y, h);
            float pw = ArtworkTheme.Label(g, points, FB(17.5f * s, true), A(ArtworkTheme.Text), 0, y, h, 0, StringAlignment.Far, cPoints);
            var nf = FB(16.5f * s, true);
            DrawName(g, Fit(g, who, nf, cPoints - pw - 16 * s - cName), nf, ArtworkTheme.Text, cName, y, h);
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
        ListBox(g, x, y, w, h);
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
            ListLine(g, x, ry, w, rowH, on, _hover == id || _keys && at == _fighterSel);
            if (key != null) DrawFighter(g, key, x + 12 * s, ry + (rowH - icon) / 2, icon);
            var f = FB(14 * s, on);
            string name = key != null ? Mastery.FighterName(key) : UiLocale.Text("All fighters");
            DrawName(g, Fit(g, name, f, w - 62 * s), f, on ? PillInk : ArtworkTheme.Text, key != null ? x + 44 * s : x + 14 * s, ry, rowH);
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
        if (!_fighterPickOpen)
        {   // (Left and Right: the tabs, as the game's menus; Enter signs in)
            var tabs = BoardTabs();
            if (_hits.Any(h => h.Id == "comp:tab:me")) tabs.Insert(0, "me");
            int to = Math.Max(0, tabs.IndexOf(_boardTab)) + (key == Key.Right ? 1 : key == Key.Left ? -1 : 0);
            if (key is Key.Left or Key.Right) { if (to >= 0 && to < tabs.Count) Activate("comp:tab:" + tabs[to]); return true; }
            if (key == Key.Enter && _hits.Any(h => h.Id == "community:signin")) { Activate("community:signin"); return true; }
            return false;
        }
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
        else if (id.StartsWith("comp:tab:")) { if (_boardTab != id[9..]) _boardTabAt = Now; _boardTab = id[9..]; }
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
