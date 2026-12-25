// What stands over and under a recorded match. Over it, as in a battle of the game: each player's damage, tag and stocks and
// the time, on Training's grid. Under it the controls, as rows of Settings (SettingsMenu.cs). The match is ReplayArtwork.cs.
using System.Drawing;
using System.Globalization;
using OpenSmash.Core.Arena;
using OpenSmash.Launcher;
namespace OpenSmash.Visuals;

public sealed partial class ClassicSurface
{
    // ---- as in a battle
    // Training's grid: a line every two units, a darker one every ten, the middle red and every fifty blue. It moves with the camera.
    void PaintReplayGrid(Graphics g, int W, float top, float bottom, float k, float left, float ground)
    {
        float s = _s, step = 2 * k < 9 * s ? 10 : 2;
        void Lines(float from, float to, float zero, bool across)
        {
            for (int i = (int)MathF.Ceiling((from - zero) / k / step); zero + i * step * k <= to; i++)
            {
                int unit = (int)(i * step); bool main = unit % 50 == 0, ten = unit % 10 == 0; float at = MathF.Round(zero + unit * k), wide = Math.Max(1, (main ? 2 : ten ? 1.4f : 1) * s);
                Color ink = unit == 0 ? Color.FromArgb(150, 232, 74, 84) : main ? Color.FromArgb(130, 96, 122, 214) : ten ? Color.FromArgb(70, 70, 74, 84) : Color.FromArgb(26, 70, 74, 84);
                using var b = new SolidBrush(A(ink)); if (across) g.FillRectangle(b, 0, at, W, wide); else g.FillRectangle(b, at, top, wide, bottom - top);
            }
        }
        Lines(0, W, left, false); Lines(top, bottom, ground, true);
    }

    // Who it is, over their head as the game has it: P1 with a small arrow. Out of the window, a bubble at its edge with the fighter's icon.
    void PaintReplayTag(Graphics g, ReplayFile r, int player, Color side, PointF head, float seen, float top, float bottom)
    {
        float s = _s, low = head.Y - 6 * s; Color ink = ArtworkTheme.Mix(side, Color.White, .12f);
        if (head.X > 0 && head.X < seen && low > top + 40 * s && head.Y < bottom)
        {
            Poly(g, Color.Black, (head.X - 10 * s, low - 11.5f * s), (head.X + 10 * s, low - 11.5f * s), (head.X, low + 2 * s)); Poly(g, ink, (head.X - 6 * s, low - 9 * s), (head.X + 6 * s, low - 9 * s), (head.X, low - 1.5f * s));
            PaintName(g, r.Players[player].Computer ? "CPU" : "P" + (player + 1), head.X, low - 22 * s, 21 * s, ink, 1, Color.Transparent); return;
        }
        float icon = 40 * s, x = Math.Clamp(head.X, icon, seen - icon), y = Math.Clamp(low, top + 50 * s + icon, bottom - icon), dx = head.X - x, dy = low - y, far = MathF.Max(1, MathF.Sqrt(dx * dx + dy * dy)); (dx, dy) = (dx / far, dy / far);
        void Bubble(float z, Color c)
        {
            float tip = z + 9 * s; Poly(g, c, (x + dx * tip, y + dy * tip), (x + dx * z * .7f - dy * z * .5f, y + dy * z * .7f + dx * z * .5f), (x + dx * z * .7f + dy * z * .5f, y + dy * z * .7f - dx * z * .5f));
            using var b = new SolidBrush(A(c)); g.FillEllipse(b, x - z, y - z, 2 * z, 2 * z);
        }
        Bubble(icon * .74f, Color.Black); Bubble(icon * .68f, ink); using (var b = new SolidBrush(A(Color.White))) g.FillEllipse(b, x - icon * .57f, y - icon * .57f, icon * 1.14f, icon * 1.14f);
        DrawFighter(g, FighterOf(r.Players[player]), x - icon * .42f, y - icon * .42f, icon * .84f);
    }

    // White, then yellow, orange, red and a dark red, as the game's.
    static readonly (float At, Color Ink)[] PercentInks = [(0, Color.White), (15, Color.FromArgb(255, 255, 246, 214)), (35, Color.FromArgb(255, 255, 206, 66)), (57, Color.FromArgb(255, 255, 134, 8)), (80, Color.FromArgb(255, 244, 72, 24)), (105, Color.FromArgb(255, 222, 28, 36)), (150, Color.FromArgb(255, 156, 14, 34))];
    static Color PercentInk(float damage)
    {
        int i = Array.FindIndex(PercentInks, p => p.At > damage); if (i < 0) return PercentInks[^1].Ink;
        var (a, b) = (PercentInks[Math.Max(0, i - 1)], PercentInks[i]); return Mixed(a.Ink, b.Ink, (damage - a.At) / Math.Max(1, b.At - a.At));
    }

    static Color Mixed(Color a, Color b, float t) => Color.FromArgb(255, (int)(a.R + (b.R - a.R) * t), (int)(a.G + (b.G - a.G) * t), (int)(a.B + (b.B - a.B) * t));

    // Each player's damage along the bottom: the fighter on a tilted square of the player's colour, the percent, a line with the
    // name under it, the stocks that are left.
    void PaintReplayMeters(Graphics g, ReplayFile r, int at, float W, float bottom)
    {
        int n = r.Players.Count; if (n == 0) return;
        float s = _s, wide = 236 * s, gap = Math.Min(130 * s, (W - 40 * s - n * wide) / Math.Max(1, n)), z = 78 * s; if (gap < 10 * s) { s *= (W - 40 * s) / n / (wide + 10 * s); wide = 236 * s; gap = 10 * s; z = 78 * s; }
        float x = (W - n * wide - (n - 1) * gap) / 2, y = bottom - 122 * s;
        for (int p = 0; p < n; p++, x += wide + gap)
        {
            var (damage, stocks) = _replayTold[p][at]; Color side = Sides[p % 4]; bool gone = stocks == 0; float cx = x + 50 * s, cy = y + 50 * s, line = y + 74 * s, from = x + 62 * s, end = x + wide;
            // the strip with the name, and the line over it
            using (var b = new SolidBrush(A(Color.FromArgb(178, 14, 12, 16)))) g.FillRectangle(b, from, line, end - from, 22 * s);
            using (var b = new SolidBrush(A(gone ? LostGrey : side))) g.FillRectangle(b, from, line - 3 * s, end - from, 3 * s);
            // the fighter
            var st = g.Save(); g.TranslateTransform(cx, cy); g.RotateTransform(-21); float half = z / 2;
            using (var b = new SolidBrush(A(Color.FromArgb(70, 0, 0, 0)))) g.FillRectangle(b, -half + 2 * s, -half + 3 * s, z, z);
            using (var b = new SolidBrush(A(gone ? LostGrey : side))) g.FillRectangle(b, -half, -half, z, z);
            Poly(g, ArtworkTheme.Fade(Color.White, .16f), (-half, -half), (half, -half), (-half, half));
            g.Restore(st); DrawFighter(g, FighterOf(r.Players[p]), cx - 33 * s, cy - 34 * s, 66 * s);
            var named = r.Players[p]; string name = named.Name == "" || named.Computer ? FighterOf(named).ToUpperInvariant() : named.Name; var nf = FB(14.5f * s, true); float left = x + 100 * s, room = end - left - 6 * s;
            name = NewsFit(g, name, nf, room); DrawName(g, name, nf, Color.White, left + (room - ArtworkTheme.TextWidth(g, name, nf, 0, false)) / 2, line, 22 * s);
            // the percent; a hit throws it about for a moment
            if (!gone)
            {
                string whole = ((int)damage).ToString(CultureInfo.InvariantCulture), rest = "." + (int)(damage * 10 % 10) + "%"; float big = 54 * s, small = 23 * s, ww = NameWidth(whole, big), rw = NameWidth(rest, small); int hit = 0;
                for (int back = 1; back <= 14 && at - back >= 0; back++) if (_replayTold[p][at - back].Damage < damage - .05f) { hit = 15 - back; break; }
                float jolt = _calm ? 0 : hit / 14f * 5 * s, a = at * 2.4f; var kept = g.Save(); g.TranslateTransform(end - 4 * s - rw + jolt * MathF.Cos(a), y + 68 * s + jolt * MathF.Sin(a * 1.7f)); g.MultiplyTransform(new Matrix(1, 0, -.12f, 1, 0, 0));
                Color ink = PercentInk(damage); PaintName(g, rest, rw / 2 - 1 * s, -small * .4f, small, ink, 1.0f, Color.Transparent); PaintName(g, whole, -ww / 2 - 5 * s, -big * .39f, big, ink, 1, Color.Transparent); g.Restore(kept);
            }
            // the stocks; on time what they have scored
            float sy = line + 25 * s, sz = 20 * s;
            if (!r.Timed) { if (stocks > 5) { DrawFighter(g, FighterOf(named), left, sy, sz); PaintName(g, "x" + stocks, left + sz + 20 * s, sy + sz / 2, 15 * s, Color.White, 1, Color.Transparent); } else for (int i = 0; i < stocks; i++) DrawFighter(g, FighterOf(named), left + i * 23 * s, sy, sz); }
            else if (n == 2) { string ko = _replayStats!.Knockouts.Count(o => o.Player != p && o.At <= at) + "  KO"; PaintName(g, ko, left + NameWidth(ko, 15 * s) / 2, sy + sz / 2, 15 * s, Color.White, 1, Color.Transparent); }
            // (with the hitboxes: what they are doing, and how many frames into it)
            if (!_replayBoxes || r.Frames[at].Of(p) is not { Out: false } body || ReplayNames.Move(body.Motion) is not { } move) continue;
            var mf = FB(13.5f * s, true); string says = NewsFit(g, UiLocale.Text(move) + "  " + ((int)body.MotionFrame + 1), mf, wide - 24 * s); float tw = ArtworkTheme.TextWidth(g, says, mf, 0) + 20 * s, ty = y - 26 * s;
            using (var b = new SolidBrush(A(Color.FromArgb(178, 14, 12, 16)))) g.FillRectangle(b, x + 24 * s, ty, tw, 22 * s); using (var b = new SolidBrush(A(side))) g.FillRectangle(b, x + 24 * s, ty, 4 * s, 22 * s);
            DrawName(g, says, mf, Color.White, x + 36 * s, ty, 22 * s);
        }
    }

    // The time at the top right in the game's figures, each in a place of its own so that they stand still; where and when beside the page's name.
    void PaintReplayTimer(Graphics g, ReplayFile r, int at, float W, float top)
    {
        float s = _s, x = W - 26 * s, y = top + 32 * s, wide = NameWidth("0", 100) / 100;
        void Figures(string text, float px)
        {
            for (int i = text.Length - 1; i >= 0; i--) { float w = (char.IsDigit(text[i]) ? wide : .34f) * px; PaintName(g, text[i].ToString(), x - w / 2, y + (px < 30 * s ? 7 * s : 0), px, Color.White, 1, Color.Transparent); x -= w; }
        }
        Figures($".{at % 60 * 100 / 60:00}", 22 * s); Figures(ReplayLength(at), 40 * s);
        string under = _replayMaking ? UiLocale.Text("Getting the fighters ready") : !_replayPlays ? UiLocale.Text("Frame") + " " + (at + 1) : ""; var f = FB(14.5f * s, true);
        if (under != "") { float w = ArtworkTheme.TextWidth(g, under, f, 0) + 20 * s; using (var b = new SolidBrush(A(Color.FromArgb(178, 14, 12, 16)))) g.FillRectangle(b, W - 20 * s - w, top + 58 * s, w, 22 * s); ArtworkTheme.Label(g, under, f, A(Color.White), 0, top + 58 * s, 22 * s, 0, StringAlignment.Far, W - 30 * s); }
        float from = CornerWidth("Replay", true) + 12 * s; var wf = FB(15.5f * s, true); string where = Joined(ReplayNames.Stage(r.Stage), ReplayDay(r.When.Date), ReplayTime(r.When));
        if (x - from - 24 * s > 90 * s) ArtworkTheme.Label(g, NewsFit(g, where, wf, x - from - 24 * s), wf, A(OptInk), from, top, 46 * s);
    }

    // ---- the controls
    bool ReplayNarrow(float W) => W < 1120 * _s;
    bool ReplaySlim(float W) => W < 800 * _s;   // (the speeds need a row of their own)
    float ReplayPanel(float W) => (ReplaySlim(W) ? 226 : ReplayNarrow(W) ? 172 : 118) * _s;
    void PaintReplayPanel(Graphics g, ReplayFile r, int at, int W, float top, float bottom)
    {
        float s = _s; int n = r.Frames.Count; bool narrow = ReplayNarrow(W), slim = ReplaySlim(W);
        using (var b = new SolidBrush(A(ArtworkTheme.Bg))) g.FillRectangle(b, 0, top, W, bottom - top);
        using (var b = new SolidBrush(A(Color.Black))) g.FillRectangle(b, 0, top, W, 3 * s);
        float x = 24 * s, w = W - 48 * s, h = 38 * s, y = top + 17 * s, px = 17 * s, gap = 16 * s;

        // the match as a level: how far it is, and where stocks were lost
        float name = Math.Max(118 * s, OptNameLeft(h, true) + WordWidth("Time", px) + 26 * s), told = 128 * s, tx = x + name + 26 * s, tw = w - name - told - 52 * s;
        OptRow(g, x, y, w, h, x + name, "opt:watch", ["Time"], px, false, 1);
        _replayLine = new(tx, y, tw, h); AddHit("replay:line", x + name + 12 * s, y, w - name - told - 24 * s, h); Says("replay:line", "Time", ReplayLength(at));
        OptSlider(g, tx, y, tw, h, at / (float)Math.Max(1, n - 1), _hover == "replay:line" || _pressed == "replay:line");
        foreach (var ko in _replayStats!.Knockouts)
        {   // (the icon of who lost it)
            float kx = tx + tw * ko.At / Math.Max(1, n - 1), z = 13 * s; using (var b = new SolidBrush(A(OptInk))) g.FillEllipse(b, kx - z, y + h / 2 - z, 2 * z, 2 * z);
            using (var b = new SolidBrush(A(Sides[ko.Player % 4]))) g.FillEllipse(b, kx - z + 2 * s, y + h / 2 - z + 2 * s, 2 * z - 4 * s, 2 * z - 4 * s); DrawFighter(g, FighterOf(r.Players[ko.Player]), kx - 8 * s, y + h / 2 - 8 * s, 16 * s);
        }
        Poly(g, OptBlock, (x + w - told + h * .21f, y), (x + w, y), (x + w, y + h), (x + w - told - h * .21f, y + h));
        ArtworkTheme.Label(g, ReplayLength(at) + " / " + ReplayLength(n), FB(16 * s, true), A(OptInk), x + w - told, y, h, 0, StringAlignment.Center, told);

        // to a knockout, play
        y += h + 15 * s; float bx = x; bool over = !_replayPlays && at >= n - 1; string says = over ? "Watch again" : _replayPlays ? "Pause" : "Play"; float play = slim ? w - 116 * s : narrow ? Math.Min(190 * s, w * .3f) : 142 * s;
        void Jump(string id, string mark, string what)
        {
            Says(id, what); AddHit(id, bx, y, 46 * s, h); float hv = ArtworkTheme.Ease(Hov(id, _hover == id)), k = 2.4f * s, z = 18 * s; var st = g.Save(); Sink(g, id, bx, y, 46 * s, h, .94f);
            if (hv > 0) using (var p = ArtworkTheme.RoundRect(bx - 6 * s, y - 6 * s, 58 * s, h + 12 * s, 12 * s)) using (var b = new SolidBrush(A(ArtworkTheme.Fade(PillYellow, hv)))) g.FillPath(b, p);
            using (var p = ArtworkTheme.RoundRect(bx - k, y - k, 46 * s + 2 * k, h + 2 * k, 10 * s)) using (var b = new SolidBrush(A(OptInk))) g.FillPath(b, p);
            DrawMarkIn(g, mark, bx + 23 * s - z / 2, y + (h - z) / 2, z, Color.White); g.Restore(st); bx += 46 * s + 12 * s;
        }
        Jump("replay:before", "ko:before", "Previous knockout");
        OptButton(g, "replay:play", says, over ? "retry" : _replayPlays ? "pause" : "play", bx, y, play, h, true, beside: _replayPlays ? "Play" : "Pause"); bx += play + 12 * s;
        Jump("replay:after", "ko:after", "Next knockout"); bx += 6 * s; if (slim) { y += h + 16 * s; bx = x; }

        // the rest as rows of Settings: they are changed by the mouse here, a key and a button have each its own
        float left = x + w - bx, ch = h - 12 * s, opt = 15 * s, boxes = narrow ? (w - gap) / 2 : Math.Min(left * .3f, Needs("Hitboxes")), stats = narrow ? boxes : Math.Min(left * .27f, Needs("Stats")), speed = narrow ? left : left - 2 * gap - boxes - stats;
        float Needs(string word) => OptNameLeft(h, true) + WordWidth(word, px) + SwitchWide(opt) + 56 * s;
        float Name(string word, float all) { float need = OptNameLeft(h, true) + WordWidth(word, px) + 20 * s; return Math.Min(need, all * .66f); }
        void Row(string id, string mark, string word, float rx, float all, float split)
        {
            float size = Math.Min(px, px * (split - OptNameLeft(h, true) - 12 * s) / WordWidth(word, px)); OptRow(g, rx, y, all, h, rx + split, mark, [word], size, false, 1);
        }
        float at0 = Name("Speed", speed), sx = bx + at0 + 16 * s, sg = 7 * s, pw = (speed - at0 - 26 * s - 4 * sg) / 5; Row("replay:speed", "opt:meter", "Speed", bx, speed, at0);
        string[] speeds = ["¼x", "½x", "1x", "2x", "4x"];   // (ReplaySpeeds)
        OptChoices(g, "replay:speed", "replay:speed", speeds, [0, 1, 2, 3, 4], _replaySpeed, sx, y + 6 * s, pw, ch, sg, true, opt);
        for (int i = 0; i < 5; i++) { string id = "replay:speed:opt:" + i; AddHit(id, sx + i * (pw + sg), y, pw, h); Says(id, "Speed", speeds[i], i == _replaySpeed); }
        if (narrow) { y += h + 16 * s; bx = x; } else bx += speed + gap;
        foreach (var (id, mark, word, all, on) in new[] { ("replay:boxes", "opt:resize", "Hitboxes", boxes, _replayBoxes), ("replay:stats", "board", "Stats", stats, _replayNumbers) })
        {
            float split = Math.Min(Name(word, all), all - SwitchWide(opt) - 34 * s); Row(id, mark, word, bx, all, split); Says(id, word, "", on); AddHit(id, bx, y, all, h);
            OptSwitch(g, id, on, bx + split + 14 * s, y + 6 * s, all - split - 24 * s, ch, true, Hov(id, _hover == id), opt); bx += all + gap;
        }
    }

    // ---- the match in numbers: a row's dark name in the middle, each player's number at their side; both players' damage below
    float ReplayBoard(float W) => Math.Min(W, 476 * _s);
    void PaintReplayStats(Graphics g, ReplayFile r, int W, float top, float bottom)
    {
        float s = _s, w = ReplayBoard(W) - 32 * s, x = W - w - 16 * s, y = top + 16 * s; int n = Math.Min(2, r.Players.Count); if (n == 0) return;
        if (W - ReplayBoard(W) < 560 * s) y += 72 * s;   // (over the match: under the time)
        float room = bottom - 14 * s - y, head = 50 * s, line = room < 330 * s ? -9 * s : Math.Min(70 * s, room * .2f), row = Math.Min(33 * s, (room - head - line - 14 * s) / 8), h = head + 8 * row + line + 14 * s; var st = _replayStats!;
        OptEdge(g, x, y, w, h); using (var b = new SolidBrush(A(OptPale))) g.FillRectangle(b, x, y, w, h); AddHit("replay:stats:block", x, y, w, h);
        float half = w / 2, icon = 38 * s;
        for (int p = 0; p < n; p++)
        {
            float px = x + p * half; using (var b = new SolidBrush(A(Sides[p]))) g.FillRectangle(b, px, y, half, head); Hatch(g, px, y, half, head, .1f, 7);
            float ix = p == 0 ? px + 8 * s : px + half - icon - 8 * s; DrawFighter(g, FighterOf(r.Players[p]), ix, y + 6 * s, icon);
            var f = FB(17 * s, true); string name = NewsFit(g, ReplayName(r, p), f, half - icon - 28 * s); float nw = ArtworkTheme.TextWidth(g, name, f, 0, false);
            DrawName(g, name, f, Color.White, p == 0 ? ix + icon + 8 * s : ix - 8 * s - nw, y, head);
        }
        float ry = y + head + 5 * s; string Per(int p) => n > 1 && st.Players[1 - p].Lost is > 0 and var lost ? (int)MathF.Round(st.Players[p].Dealt / lost) + "%" : "-";
        string[] names = ["Damage dealt", "Hits", "Knockouts", "Damage per knockout"];
        void Row(string what, Func<int, string> of)
        {
            float bar = w * .4f, bh = row - 5 * s, bx = x + (w - bar) / 2, cut = bh * .21f, size = 15 * s; size = Math.Min(size, bh * .6f) * Math.Min(1, (bar - 26 * s) / names.Max(q => WordWidth(q, size)));
            Poly(g, OptSlate, (bx + cut, ry), (bx + bar + cut, ry), (bx + bar - cut, ry + bh), (bx - cut, ry + bh)); PaintWord(g, what, bx + bar / 2, ry + bh / 2, size, Color.FromArgb(255, 228, 234, 242));
            for (int p = 0; p < n; p++) PaintWord(g, of(p), p == 0 ? x + (w - bar) / 4 : x + w - (w - bar) / 4, ry + bh / 2, Math.Min(21 * s, bh * .72f), OptInk);
            ry += row;
        }
        Row(names[0], p => (int)MathF.Round(st.Players[p].Dealt) + "%"); Row(names[1], p => st.Players[p].Hits.ToString(CultureInfo.InvariantCulture)); Row(names[2], p => n > 1 ? st.Players[1 - p].Lost.ToString(CultureInfo.InvariantCulture) : "-"); Row(names[3], Per);
        using (var b = new SolidBrush(A(OptBlock))) g.FillRectangle(b, x + 12 * s, ry + row - 6 * s, w - 24 * s, 2 * s);
        PaintWord(g, "Most used moves", x + half, ry + row / 2 - 4 * s, 15 * s, OptMark); ry += row;
        for (int i = 0; i < 3; i++, ry += row)
            for (int p = 0; p < n; p++)
            {
                if (st.Players[p].Moves.Count <= i) continue; var (move, times) = st.Players[p].Moves[i]; var f = FB(15 * s); var bold = FB(15.5f * s, true); float px = x + p * half + 16 * s, side = half - 32 * s;
                ArtworkTheme.Label(g, NewsFit(g, UiLocale.Text(move), f, side - 40 * s), f, A(OptInk), px, ry, row); ArtworkTheme.Label(g, times.ToString(CultureInfo.InvariantCulture), bold, A(OptInk), px, ry, row, 0, StringAlignment.Far, side);
            }
        if (line < 0) return;
        // the damage of both, all through the match
        int frames = r.Frames.Count; float cw = w - 24 * s; var curves = Drawn($"replay:line:{_replayFile}:{_replayAsked}", cw, line, (q, lw, lh) =>
        {
            using (var b = new SolidBrush(OptSlate)) q.FillRectangle(b, 0, 0, lw, lh); Hatch(q, 0, 0, lw, lh, .055f, 7);
            float most = Math.Max(100, _replayTold.Max(t => t.Max(v => v.Damage))); int wide = Math.Max(2, (int)(lw / 2));
            for (int p = 0; p < r.Players.Count; p++)
            {
                var curve = Enumerable.Range(0, wide + 1).Select(i => new PointF(lw * i / wide, lh - 2 - (lh - 8 * s) * _replayTold[p][Math.Min(frames - 1, (int)((long)frames * i / wide))].Damage / most)).ToArray();
                using (var path = new GraphicsPath()) { path.AddPolygon([new(0, lh), .. curve, new(lw, lh)]); using var b = new SolidBrush(ArtworkTheme.Fade(Sides[p % 4], .3f)); q.FillPath(b, path); }
                using var pen = new Pen(ArtworkTheme.Mix(Sides[p % 4], Color.White, .2f), 2.4f * s) { LineJoin = LineJoin.Round }; q.DrawLines(pen, curve);
            }
        });
        g.DrawImage(curves, new RectangleF(x + 12 * s, ry, curves.Width, curves.Height), _alpha); using (var b = new SolidBrush(A(PillYellow))) g.FillRectangle(b, x + 12 * s + (cw - 3 * s) * ReplayFrameNow / Math.Max(1, frames - 1), ry - 2 * s, 3 * s, line + 4 * s);
    }
}
