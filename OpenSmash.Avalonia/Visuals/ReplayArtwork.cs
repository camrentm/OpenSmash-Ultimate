// One recorded match, played back: not a video but the fighters' own hurt boxes as figures, what attacks and what grabs, the
// stage's lines and the blast zones, as SSBU Arena's game wrote them down in every frame (OpenSmash.Core/Arena/ReplayFile.cs).
// Under it the whole match as a line: both players' damage and where stocks were lost. The list is ReplaysArtwork.cs.
using System.Drawing;
using Avalonia.Input;
using OpenSmash.Core.Arena;
using OpenSmash.Launcher;
namespace OpenSmash.Visuals;

public sealed partial class ClassicSurface
{
    ReplayFile? _replay; ReplayStats? _replayStats; string _replayTrouble = "";
    double _replayPos, _replayTickAt; bool _replayPlays, _replayBoxes = true, _replayNumbers;
    int _replaySpeed = 2, _replayAsked;
    static readonly double[] ReplaySpeeds = [.25, .5, 1, 2, 4];
    (float L, float R, float B, float T)[] _replayView = [];       // (what the camera has to show in every frame)
    (float Damage, int Stocks)[][] _replayTold = [];               // (each player's percent and stocks in every frame, also while they are away)
    RectangleF _replayLine; float _replayLineX;
    static readonly Color[] Sides = [Color.FromArgb(255, 232, 58, 48), Color.FromArgb(255, 48, 116, 240), Color.FromArgb(255, 240, 178, 24), Color.FromArgb(255, 44, 168, 84)];
    static readonly Color HitRed = Color.FromArgb(255, 255, 92, 40), GrabViolet = Color.FromArgb(255, 150, 70, 230);

    int ReplayFrameNow => _replay == null ? 0 : Math.Clamp((int)_replayPos, 0, _replay.Frames.Count - 1);
    bool ReplayReady => _view == "replay" && _replay is { Frames.Count: > 0 };

    void ReplayOpen(ReplayFile of)
    {
        _replay = null; _replayStats = null; _replayTrouble = ""; _replayNumbers = false; int asked = ++_replayAsked; _replayStop?.Cancel(); ReplayNoScene();
        Navigate("replay");
        ReplayWork = Read();
        async Task Read()
        {
            try
            {
                var (r, stats, view, told) = await Task.Run(() => { var file = ReplayFile.Read(of.Path); return (file, ReplayStats.Of(file), ReplayCamera(file), ReplayTelling(file)); });
                if (asked != _replayAsked) return;
                if (r.Frames.Count == 0) throw new InvalidDataException("no frames");
                (_replay, _replayStats, _replayView, _replayTold) = (r, stats, view, told);
                (_replayPos, _replayTickAt, _replayPlays) = (0, Now, true); _replayFile = of.Path; ReplayModelWork = ReplayModel(of.Path, r, asked);
            }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException or InvalidDataException or NotSupportedException)
            { if (asked != _replayAsked) return; _replayTrouble = e is NotSupportedException ? "This replay needs a newer version of OpenSmash." : "The file can't be read."; }
            InvalidateVisual();
        }
    }
    string _replayFile = "";

    // The game's own fighters and stage take the place of the plain figures as soon as they are read; the first time with a
    // fighter SSBU Arena's tool makes their files, some seconds. The match plays meanwhile.
    ReplayScene? _replayScene; System.Threading.CancellationTokenSource? _replayStop; bool _replayMaking; double _replaySceneAt; uint[] _replayInk = []; SkiaSharp.SKImage? _replayPicture; (ReplayFrame, int, int, float, float, float) _replayPainted; (int X, int Y, int W, int H) _replayPart;
    internal Task ReplayModelWork { get; private set; } = Task.CompletedTask;
    async Task ReplayModel(string path, ReplayFile r, int asked)
    {
        if (Arena.State?.InstallDir is not { Length: > 0 } install) return;
        var stop = _replayStop = new();
        try
        {
            void Making() => Avalonia.Threading.Dispatcher.UIThread.Post(() => { if (asked == _replayAsked) { _replayMaking = _replayScene == null; InvalidateVisual(); } });
            var (scene, why) = await Task.Run(async () => { var (models, said) = await ReplayModels.Load(install, path, Making, stop.Token); return (models == null ? null : new ReplayScene(models, r), said); });
            if (asked != _replayAsked) { scene?.Dispose(); return; }
            if (why != null) ReplayLog?.Invoke("Replay models: " + why);
            (_replayScene, _replaySceneAt) = (scene, Now);
        }
        catch (OperationCanceledException) { }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or InvalidDataException or System.Text.Json.JsonException or ArgumentException or NotSupportedException or AggregateException) { ReplayLog?.Invoke("Replay models: " + e.Message); }
        finally { if (asked == _replayAsked) { _replayMaking = false; InvalidateVisual(); } }
    }
    internal Action<string>? ReplayLog;
    void ReplayNoScene() { _replayScene?.Dispose(); _replayPicture?.Dispose(); (_replayScene, _replayMaking, _replayInk, _replayPicture, _replayPainted) = (null, false, [], null, default); }
    // Left: nothing of it is kept, a long match is some 100 MB.
    void ReplayLeave(string to)
    {
        _replayBack = ""; if (_view != "replay" || to == "replay") return;
        _replayAsked++; _replay = null; _replayStats = null; _replayView = []; _replayTold = []; _replayPlays = false;
        _replayStop?.Cancel(); _replayStop = null; ReplayNoScene(); _ground = default;
        if (to == "profile" && _replayAt < _replayList.Count) { _boardTab = "replays"; _replayBack = "comp:replay:" + _replayAt; }
    }

    // What there is to see in every frame, eased back and forth over the match: the camera is ahead of a launch, and stands
    // where it stood when the match is wound back.
    static (float L, float R, float B, float T)[] ReplayCamera(ReplayFile r)
    {
        var zone = r.Blast; int n = r.Frames.Count; var at = new float[4][]; for (int i = 0; i < 4; i++) at[i] = new float[n];
        float[] now = [-60, 60, -10, 50];
        for (int f = 0; f < n; f++)
        {
            float left = float.MaxValue, right = float.MinValue, low = float.MaxValue, high = float.MinValue;
            for (int p = 0; p < r.Players.Count; p++)
                if (r.Frames[f].Of(p) is { Out: false } b)
                {
                    float x = Math.Clamp(b.X, zone.Left, zone.Right), y = Math.Clamp(b.Y, zone.Bottom, zone.Top);
                    (left, right, low, high) = (Math.Min(left, x), Math.Max(right, x), Math.Min(low, y), Math.Max(high, y));
                }
            if (left <= right) now = [left - 34, right + 34, low - 16, high + 34];
            for (int i = 0; i < 4; i++) at[i][f] = now[i];
        }
        foreach (var line in at)
            for (int way = 0; way < 4; way++)
            {
                float was = way % 2 == 0 ? line[0] : line[n - 1];
                for (int i = 0; i < n; i++) { int f = way % 2 == 0 ? i : n - 1 - i; line[f] = was += (line[f] - was) * .06f; }
            }
        return [.. Enumerable.Range(0, n).Select(f => (at[0][f], at[1][f], at[2][f], at[3][f]))];
    }

    static (float, int)[][] ReplayTelling(ReplayFile r) => [.. r.Players.Select((p, k) =>
    {
        var told = new (float Damage, int Stocks)[r.Frames.Count]; (float, int) was = (0, r.Frames.Select(f => f.Of(k)).FirstOrDefault(b => b != null)?.Stocks ?? 0);
        for (int f = 0; f < told.Length; f++) told[f] = was = r.Frames[f].Of(k) is { } b ? (b.Damage, r.Timed ? b.Out ? 0 : -1 : b.Stocks) : was;   // (on time nobody has stocks: -1)
        if (r.Ended && told.Length > 0 && p.EndStocks < was.Item2) told[^1] = (was.Item1, p.EndStocks);   // (the last knockout is not in a frame)
        return told;
    })];

    // ---- the page
    void PaintReplay(Graphics g, int W, int H)
    {
        float s = _s, top = HeaderH * s, bottom = H - StatusH * s, panel = 104 * s; Color c = PageColor();
        g.DrawImage(PageImage("replay", W, top, bottom, q =>
        {
            using (var b = new SolidBrush(ArtworkTheme.Mix(c, Color.White, .87f))) q.FillRectangle(b, 0, top, W, bottom - top);
            float disc = Math.Min(W, bottom - top) * .46f;
            using (var b = new SolidBrush(ArtworkTheme.Mix(c, Color.White, .78f))) q.FillEllipse(b, W / 2f - disc, top + (bottom - panel - top) / 2 - disc, 2 * disc, 2 * disc);
        }), new RectangleF(0, top, W, bottom - top));
        ReplayRuns();
        if (_replay == null || _replayStats == null)
        {
            if (_replayTrouble != "")
            {
                float cy = top + (bottom - top) * .4f; LivingMark(g, "cancel", W / 2f, cy, 74 * s, c, (float)(Now - _viewAt));
                string title = UiLocale.Text("Can't open this replay"); PaintName(g, title, W / 2f, cy + 82 * s, 30 * s * Math.Min(1, (W - 60 * s) / NameWidth(title, 30 * s)), TileDark(c), 0, Color.Transparent);
                DrawCentered(g, UiLocale.Text(_replayTrouble), FB(16.5f * s), TileDark(c), 0, cy + 106 * s, W, 26 * s);
            }
            else if (Now - _viewAt > .3) { LivingMark(g, "replays", W / 2f, top + (bottom - top) * .45f, 90 * s, ArtworkTheme.Mix(c, Color.White, .35f), (float)(Now - _viewAt) - .3f); KeepsMoving(); }
            ReplayCorner(g, top); return;
        }
        var r = _replay; int at = ReplayFrameNow; float ground = bottom - panel;
        var clip = g.Save(); g.SetClip(new RectangleF(0, top, W, ground - top));
        PaintReplayField(g, r, at, W, top, ground);
        g.Restore(clip);
        PaintReplayCards(g, r, at, W, ground);
        if (_replayNumbers) PaintReplayStats(g, r, W, top, ground);
        PaintReplayPanel(g, r, at, W, ground, bottom);
        ReplayCorner(g, top);
        // (the whole help bar is for the keys here: where and when stands at the top)
        var f = FB(16 * s, true); string where = NewsFit(g, Joined(ReplayNames.Stage(r.Stage), ReplayDay(r.When.Date), ReplayTime(r.When)), f, W - CornerWidth("Replay", true) - 60 * s);
        ArtworkTheme.Label(g, where, f, A(TileDark(PageColor())), 0, top, 46 * s, 0, StringAlignment.Far, W - 24 * s);
        if (_replayMaking && !_replayNumbers) ArtworkTheme.Label(g, NewsFit(g, UiLocale.Text("Getting the fighters ready"), FB(15 * s), W - 48 * s), FB(15 * s), A(ArtworkTheme.Fade(TileDark(PageColor()), .8f)), 0, top + 40 * s, 28 * s, 0, StringAlignment.Far, W - 24 * s);
    }
    void ReplayCorner(Graphics g, float top)
    {
        PaintCorner(g, "Replay", "replays", top, PageColor(), Hov("nav:back", _hover == "nav:back")); AddHit("nav:back", 0, top, 66 * _s, 46 * _s);
    }

    // The match goes on by the time since the last frame that was painted.
    void ReplayRuns()
    {
        double since = Math.Clamp(Now - _replayTickAt, 0, .25); _replayTickAt = Now;
        if (_replay == null || !_replayPlays || HasPrompt || _pressed == "replay:line") return;
        _replayPos += since * 60 * ReplaySpeeds[_replaySpeed]; KeepsMoving();
        if (_replayPos >= _replay.Frames.Count - 1) (_replayPos, _replayPlays) = (_replay.Frames.Count - 1, false);
    }

    void PaintReplayField(Graphics g, ReplayFile r, int at, int W, float top, float bottom)
    {
        float s = _s; Color c = PageColor(), dark = TileDark(c); var fr = r.Frames[at]; var view = _replayView[at];
        // the players' cards lie over the lowest part, the page's name over the highest
        float roomH = bottom - top - 130 * s, roomW = W - 40 * s, wide = Math.Max(view.R - view.L, 120), tall = Math.Max(view.T - view.B, 68), k = Math.Min(roomW / wide, roomH / tall);
        float cx = (view.L + view.R) / 2, cy = (view.B + view.T) / 2, mx = W / 2f, my = top + 40 * s + roomH / 2;
        PointF On(float x, float y) => new(mx + (x - cx) * k, my - (y - cy) * k);

        // the blast zones: past them a stock is lost
        var zone = r.Blast; var tl = On(zone.Left, zone.Top); var br = On(zone.Right, zone.Bottom);
        using (var b = new SolidBrush(A(ArtworkTheme.Fade(c, .3f))))
        {
            if (tl.X > 0) g.FillRectangle(b, 0, top, tl.X, bottom - top);
            if (br.X < W) g.FillRectangle(b, br.X, top, W - br.X, bottom - top);
            float x0 = Math.Max(0, tl.X), x1 = Math.Min(W, br.X);
            if (tl.Y > top) g.FillRectangle(b, x0, top, x1 - x0, tl.Y - top);
            if (br.Y < bottom) g.FillRectangle(b, x0, br.Y, x1 - x0, bottom - br.Y);
        }

        // the stage: closed outlines are solid ground, a platform is a bar
        var scene = _replayScene; if (scene?.StageShown != true) foreach (var (points, closed, thin) in ReplayGround(r, fr))
        {
            var on = points.Select(p => On(p.X, p.Y)).ToArray();
            if (closed) { using var path = new GraphicsPath(); path.AddPolygon(on); using var b = new SolidBrush(A(dark)); g.FillPath(b, path); }
            else for (int i = 1; i < on.Length; i++) Capsule(g, on[i - 1], on[i], (thin ? 1.1f : 1.5f) * k, thin ? ArtworkTheme.Mix(c, Color.Black, .5f) : dark);
        }

        // where a stock was just lost: a burst from the edge
        foreach (var ko in _replayStats!.Knockouts)
        {
            float t = (at - ko.At) / 42f; if (ko.At == r.Frames.Count - 1 && at == ko.At) t = .3f;
            if (t is < 0 or >= 1) continue;
            ReplayBody? was = null; for (int f = Math.Min(ko.At, r.Frames.Count - 1); f >= 0 && was == null; f--) was = r.Frames[f].Of(ko.Player) is { } b && b.Damage + .1f >= ko.Damage ? b : null;
            if (was == null) continue;
            var p = On(was.X, was.Y); p = new(Math.Clamp(p.X, 0, W), Math.Clamp(p.Y, top, bottom));
            float to = MathF.Atan2(my - p.Y, mx - p.X), far = (120 + 520 * ArtworkTheme.Ease(Math.Min(1, t * 2.4f))) * s, fade = 1 - t * t;
            for (int i = -2; i <= 2; i++)
            {
                float a = to + i * .2f, half = (i % 2 == 0 ? .075f : .05f) * (1 - t * .6f), len = far * (i == 0 ? 1 : i % 2 == 0 ? .7f : .85f);
                Poly(g, ArtworkTheme.Fade(i % 2 == 0 ? Sides[ko.Player % 4] : Color.White, .85f * fade), (p.X, p.Y), (p.X + len * MathF.Cos(a - half), p.Y + len * MathF.Sin(a - half)), (p.X + len * MathF.Cos(a + half), p.Y + len * MathF.Sin(a + half)));
            }
        }

        // the way of one who was hit hard
        for (int p = 0; p < r.Players.Count; p++)
        {
            Color side = Sides[p % 4];
            for (int back = 14; back >= 2; back -= 2)
                if (at - back >= 0 && r.Frames[at - back].Of(p) is { } a && r.Frames[at - back + 1].Of(p) is { } b && Math.Abs(b.X - a.X) + Math.Abs(b.Y - a.Y) is > 2.4f and < 40)
                { var d = On(a.X, a.Y + 7); float z = (4.6f - back * .2f) * k; using var brush = new SolidBrush(A(ArtworkTheme.Fade(side, .34f - back * .02f))); g.FillEllipse(brush, d.X - z, d.Y - z, 2 * z, 2 * z); }
        }
        if (scene != null) PaintReplayScene(g, scene, r, fr, W, top, bottom, k, mx - cx * k, my + cy * k);

        // the fighters: their model, or a figure of their player's colour with a dark edge
        for (int p = 0; p < r.Players.Count; p++)
        {
            Color side = Sides[p % 4];
            if (fr.Others != null) foreach (var (of, body) in fr.Others) if (of == p && !body.Out) Figure(body, side, false);
            if (fr.Main[p] is { Out: false } main) Figure(main, side, true);
        }
        void Figure(ReplayBody b, Color side, bool named)
        {
            float edge = Math.Max(1.6f * s, .5f * k), high = b.Y + 12; bool safe = b.Hurts.Length > 0 && b.Hurts.All(h => h.Safe); int who = named ? Array.IndexOf(fr.Main, b) : -1;
            bool model = scene != null && (named ? scene.Shown(who) : scene.OtherShown(b.Slot));
            if (model) { foreach (var h in b.Hurts) { high = Math.Max(high, Math.Max(h.Y, h.Y2) + h.R); if (_replayBoxes) Capsule(g, On(h.X, h.Y), On(h.X2, h.Y2), h.R * k, ArtworkTheme.Fade(safe || h.Safe ? Color.White : side, .2f)); } }
            else if (b.Hurts.Length == 0) { var m = On(b.X, b.Y + 6); Capsule(g, m, m, 5 * k + edge, Color.Black); Capsule(g, m, m, 5 * k, side); }
            if (!model) foreach (var h in b.Hurts) { high = Math.Max(high, Math.Max(h.Y, h.Y2) + h.R); Capsule(g, On(h.X, h.Y), On(h.X2, h.Y2), h.R * k + edge, Color.FromArgb(255, 20, 16, 22)); }
            if (!model) foreach (var h in b.Hurts) Capsule(g, On(h.X, h.Y), On(h.X2, h.Y2), h.R * k, safe || h.Safe ? ArtworkTheme.Mix(side, Color.White, .62f) : side);
            if (ReplayNames.Shielding(b))
            {
                float z = (3 + 7 * Math.Clamp(b.Shield / 50, 0, 1)) * k; var m = On(b.X, b.Y + 7);
                using (var brush = new SolidBrush(A(ArtworkTheme.Fade(side, .38f)))) g.FillEllipse(brush, m.X - z, m.Y - z, 2 * z, 2 * z);
                using (var pen = new Pen(A(ArtworkTheme.Mix(side, Color.White, .5f)), 2.5f * s)) g.DrawEllipse(pen, m.X - z, m.Y - z, 2 * z, 2 * z);
            }
            if (_replayBoxes) foreach (var h in b.Hits) Box(h);
            if (!named || r.Players.Count == 0) return;
            // the fighter's icon over their head, or at the window's edge when they are out of it
            float icon = 34 * s; var head = On(b.X, high);
            float ix = Math.Clamp(head.X, icon * .7f, W - icon * .7f), iy = Math.Clamp(head.Y - 12 * s - icon / 2, top + 50 * s, bottom - icon);
            Poly(g, side, (ix - 7 * s, iy + icon / 2 + 2 * s), (ix + 7 * s, iy + icon / 2 + 2 * s), (ix, iy + icon / 2 + 10 * s));
            using (var brush = new SolidBrush(A(side))) g.FillEllipse(brush, ix - icon * .6f, iy - icon * .6f, icon * 1.2f, icon * 1.2f);
            using (var brush = new SolidBrush(A(Color.White))) g.FillEllipse(brush, ix - icon * .52f, iy - icon * .52f, icon * 1.04f, icon * 1.04f);
            DrawFighter(g, FighterOf(r.Players[who]), ix - icon * .42f, iy - icon * .42f, icon * .84f);
        }
        void Box(ReplayHit h)
        {
            Color ink = h.Grab ? GrabViolet : HitRed; PointF a = On(h.X, h.Y), b = On(h.X2, h.Y2);
            Capsule(g, a, b, h.R * k, ArtworkTheme.Fade(ink, .55f)); Capsule(g, b, b, h.R * k * .45f, ArtworkTheme.Fade(ArtworkTheme.Mix(ink, Color.White, .5f), .8f));
        }

        // projectiles and items
        foreach (var it in fr.Objects)
        {
            int of = r.Players.FindIndex(p => p.Slot == it.Owner); Color ink = of >= 0 ? Sides[of % 4] : ArtworkTheme.Mix(c, Color.Black, .5f); var m = On(it.X, it.Y); float z = 2.2f * k;
            if (scene?.ObjectShown(it.Id) == true) { }
            else if (Glow(scene?.Called(it) ?? "") is { } light)
            {   // (fire, ice and lightning have no model in the game either: a ball of light)
                float far = (it.Hits.Length > 0 ? Math.Clamp(it.Hits.Max(h => h.R), 1.5f, 8) : 2.2f) * k;
                foreach (var (size, tone) in new[] { (1.25f, ArtworkTheme.Fade(light, .3f)), (.95f, ArtworkTheme.Fade(light, .85f)), (.55f, ArtworkTheme.Mix(light, Color.White, .75f)) })
                { using var brush = new SolidBrush(A(tone)); g.FillEllipse(brush, m.X - far * size, m.Y - far * size, 2 * far * size, 2 * far * size); }
            }
            else
            {
                Poly(g, Color.FromArgb(255, 20, 16, 22), (m.X, m.Y - z * 1.35f), (m.X + z * 1.35f, m.Y), (m.X, m.Y + z * 1.35f), (m.X - z * 1.35f, m.Y));
                Poly(g, ink, (m.X, m.Y - z), (m.X + z, m.Y), (m.X, m.Y + z), (m.X - z, m.Y));
            }
            if (_replayBoxes) foreach (var h in it.Hits) Box(h);
        }
    }

    // The models: the stage's pictures, shadows on its ground, then the fighters as one picture under everything that is drawn
    // over them; a very large window gets them a little coarser.
    void PaintReplayScene(Graphics g, ReplayScene scene, ReplayFile r, ReplayFrame fr, int W, float top, float bottom, float k, float left, float ground)
    {
        float seen = _alpha * ArtworkTheme.Ease((float)Math.Clamp((Now - _replaySceneAt) / .25, 0, 1)); if (seen < _alpha || scene.Changing) KeepsMoving();
        using var paint = new SkiaSharp.SKPaint { Color = SkiaSharp.SKColors.White.WithAlpha((byte)(255 * seen)) };
        foreach (var (sheet, moved) in scene.Stage(r, fr)) sheet.Draw(g.Canvas, moved, k, left, ground, paint);
        int y0 = (int)top; float high = bottom - y0, fine = Math.Min(1, MathF.Sqrt(1_600_000 / Math.Max(1, W * high))); int w = Math.Max(1, (int)(W * fine)), h = Math.Max(1, (int)(high * fine));
        float at = (float)w / W; var now = (fr, w, h, k * at, left * at, (ground - y0) * at);
        if (_replayPainted != now)
        {   // (a match that stands is painted once. Copied: the window may still be drawing the picture before)
            _replayPart = scene.Paint(r, fr, ref _replayInk, w, h, k * at, left * at, (ground - y0) * at); _replayPicture?.Dispose(); _replayPicture = null; _replayPainted = now;
            if (_replayPart.W > 0) _replayPicture = SkiaSharp.SKImage.FromPixelCopy(new SkiaSharp.SKImageInfo(_replayPart.W, _replayPart.H, SkiaSharp.SKColorType.Bgra8888, SkiaSharp.SKAlphaType.Premul), System.Runtime.InteropServices.MemoryMarshal.AsBytes(_replayInk.AsSpan(0, _replayPart.W * _replayPart.H)));
        }
        if (scene.StageShown) for (int p = 0; p < r.Players.Count; p++) if (scene.Shown(p) && fr.Of(p) is { } b) Shadow(b);
        if (_replayPicture == null) return;
        g.Canvas.DrawImage(_replayPicture, new SkiaSharp.SKRect(_replayPart.X / at, y0 + _replayPart.Y / at, (_replayPart.X + _replayPart.W) / at, y0 + (_replayPart.Y + _replayPart.H) / at), new SkiaSharp.SKSamplingOptions(fine < 1 ? SkiaSharp.SKFilterMode.Linear : SkiaSharp.SKFilterMode.Nearest), paint);

        // (on the nearest ground below, smaller and fainter the higher they are)
        void Shadow(ReplayBody b)
        {
            float floor = float.MinValue;
            for (int i = 0; i < r.Lines.Count && i < fr.Lines.Length; i++)
            {
                var l = fr.Lines[i]; if (!fr.Shows(r.Lines[i], i) || l[0] == l[2] || b.X < Math.Min(l[0], l[2]) || b.X > Math.Max(l[0], l[2])) continue;
                float y = l[1] + (l[3] - l[1]) * (b.X - l[0]) / (l[2] - l[0]); if (y <= b.Y + 1.5f && y > floor) floor = y;
            }
            float off = 1 - Math.Max(0, b.Y - floor) / 45; if (!(off > 0)) return;
            float half = (3 + 3 * off) * k; using var brush = new SolidBrush(ArtworkTheme.Fade(Color.Black, .34f * off * seen)); g.FillEllipse(brush, left + b.X * k - half, ground - floor * k - half * .2f, 2 * half, half * .4f);
        }
    }

    static Color? Glow(string called) =>
        new[] { "fire", "flame", "flare", "burn" }.Any(called.Contains) ? called.StartsWith("luigi", StringComparison.Ordinal) ? Color.FromArgb(255, 72, 196, 92) : Color.FromArgb(255, 255, 122, 24)
        : new[] { "blizzard", "ice", "freez" }.Any(called.Contains) ? Color.FromArgb(255, 120, 208, 255)
        : new[] { "star", "thunder", "spark", "dengeki", "kaminari", "lightning", "elec" }.Any(called.Contains) ? Color.FromArgb(255, 255, 208, 40) : null;

    // A thick line with round ends.
    void Capsule(Graphics g, PointF a, PointF b, float r, Color c)
    {
        float dx = b.X - a.X, dy = b.Y - a.Y, far = MathF.Sqrt(dx * dx + dy * dy); using var brush = new SolidBrush(A(c));
        if (far < .5f) { g.FillEllipse(brush, a.X - r, a.Y - r, 2 * r, 2 * r); return; }
        // (one path: two halves that lie over each other would show in a colour that is seen through)
        float turn = MathF.Atan2(dy, dx); var at = new PointF[26];
        for (int i = 0; i < 13; i++)
        {
            float q = turn + MathF.PI / 2 + MathF.PI * i / 12; at[i] = new(a.X + r * MathF.Cos(q), a.Y + r * MathF.Sin(q));
            q += MathF.PI; at[13 + i] = new(b.X + r * MathF.Cos(q), b.Y + r * MathF.Sin(q));
        }
        g.FillPolygon(brush, at);
    }

    // The stage's lines joined end to end, kept for as long as none of them moves.
    (float[][]? Of, ulong On, int First, List<(PointF[] Points, bool Closed, bool Thin)>? Is) _ground;
    List<(PointF[] Points, bool Closed, bool Thin)> ReplayGround(ReplayFile r, ReplayFrame fr)
    {
        int there = Enumerable.Range(0, r.Lines.Count).Count(i => fr.Shows(r.Lines[i], i));
        if (_ground.Of == fr.Lines && _ground.On == fr.LinesOn && _ground.First == there && _ground.Is != null) return _ground.Is;
        var made = new List<(PointF[], bool, bool)>(); var left = new List<(PointF A, PointF B)>();
        for (int i = 0; i < r.Lines.Count; i++)
        {
            if (!fr.Shows(r.Lines[i], i)) continue; var l = fr.Lines[i]; PointF a = new(l[0], l[1]), b = new(l[2], l[3]);
            if (r.Lines[i].Passable) made.Add(([a, b], false, true)); else left.Add((a, b));
        }
        static bool Meet(PointF a, PointF b) => Math.Abs(a.X - b.X) + Math.Abs(a.Y - b.Y) < 1;
        while (left.Count > 0)
        {
            var chain = new List<PointF> { left[0].A, left[0].B }; left.RemoveAt(0);
            for (bool grew = true; grew && !(chain.Count > 3 && Meet(chain[0], chain[^1]));)
            {
                grew = false;
                for (int i = 0; i < left.Count && !grew; i++)
                {
                    var (a, b) = left[i]; grew = true;
                    if (Meet(chain[^1], a)) chain.Add(b); else if (Meet(chain[^1], b)) chain.Add(a); else if (Meet(chain[0], a)) chain.Insert(0, b); else if (Meet(chain[0], b)) chain.Insert(0, a); else { grew = false; continue; }
                    left.RemoveAt(i);
                }
            }
            made.Add(([.. chain], chain.Count > 3 && Meet(chain[0], chain[^1]), false));
        }
        _ground = (fr.Lines, fr.LinesOn, there, made); return made;
    }

    static Color PercentInk(float damage) => damage < 40 ? Mixed(Color.White, Color.FromArgb(255, 255, 214, 80), damage / 40) : damage < 100 ? Mixed(Color.FromArgb(255, 255, 214, 80), Color.FromArgb(255, 255, 92, 48), (damage - 40) / 60) : Mixed(Color.FromArgb(255, 255, 92, 48), Color.FromArgb(255, 214, 26, 40), Math.Min(1, (damage - 100) / 80));
    static Color Mixed(Color a, Color b, float t) => Color.FromArgb(255, (int)(a.R + (b.R - a.R) * t), (int)(a.G + (b.G - a.G) * t), (int)(a.B + (b.B - a.B) * t));

    // Each player's plate along the bottom, as in a match: fighter, name, percent, stocks.
    void PaintReplayCards(Graphics g, ReplayFile r, int at, int W, float bottom)
    {
        float s = _s, h = 74 * s, gap = 26 * s; int n = r.Players.Count; float w = Math.Min(290 * s, (W - 40 * s - gap * (n - 1)) / n), x = (W - n * w - (n - 1) * gap) / 2, y = bottom - h - 12 * s;
        for (int p = 0; p < n; p++, x += w + gap)
        {
            var (damage, stocks) = _replayTold[p][at]; Color side = Sides[p % 4]; float lean = 14 * s;
            Poly(g, TilePale(PageColor()), (x + lean - 3 * s, y - 2.5f * s), (x + w + 3.5f * s, y - 2.5f * s), (x + w - lean + 3 * s, y + h + 2.5f * s), (x - 3.5f * s, y + h + 2.5f * s));   // (a pale edge: the ground behind it is as dark)
            Poly(g, Color.FromArgb(255, 20, 14, 20), (x + lean, y), (x + w, y), (x + w - lean, y + h), (x, y + h));
            Poly(g, side, (x + lean, y), (x + lean + 9 * s, y), (x + 9 * s, y + h), (x, y + h));
            float icon = 50 * s, ix = x + 26 * s; DrawFighter(g, FighterOf(r.Players[p]), ix, y + 5 * s, icon);
            var nf = FB(14 * s, true); float room = w - 48 * s; DrawName(g, NewsFit(g, ReplayName(r, p), nf, room - 60 * s), nf, Color.White, x + 22 * s, y + h - 21 * s, 18 * s);
            if (r.Timed) { if (n == 2) ArtworkTheme.Label(g, _replayStats!.Knockouts.Count(o => o.Player != p && o.At <= at) + " KO", nf, A(Color.White), 0, y + h - 21 * s, 18 * s, 0, StringAlignment.Far, x + w - lean - 8 * s); }
            else if (stocks <= 5) for (int i = 0; i < stocks; i++) using (var b = new SolidBrush(A(side))) g.FillEllipse(b, x + w - lean - (20 + i * 15) * s, y + h - 18 * s, 11 * s, 11 * s);
            else ArtworkTheme.Label(g, "x" + stocks, nf, A(Color.White), 0, y + h - 21 * s, 18 * s, 0, StringAlignment.Far, x + w - lean - 8 * s);
            string whole = ((int)damage).ToString(); float px = 44 * s, cx = x + w - 34 * s - NameWidth(whole + "%", px) / 2;
            if (stocks != 0) PaintName(g, whole + "%", cx, y + 28 * s, px, PercentInk(damage), 1, Color.Transparent);
            else PaintName(g, "KO", x + w - 60 * s, y + 28 * s, px * .8f, LostGrey, 0, Color.Transparent);
        }
    }

    // The bar under the match: its line, and what the mouse presses.
    void PaintReplayPanel(Graphics g, ReplayFile r, int at, int W, float top, float bottom)
    {
        float s = _s; Color c = PageColor(), dark = TileDark(c); int n = r.Frames.Count;
        using (var b = new SolidBrush(A(dark))) g.FillRectangle(b, 0, top, W, bottom - top);
        float x = 24 * s, w = W - 48 * s, y = top + 10 * s, h = 40 * s; _replayLine = new(x, y, w, h);
        // (the curves are the same all through the match: one picture)
        var line = Drawn($"replay:line:{_replayFile}:{_replayAsked}", w, h, (q, lw, lh) =>
        {
            using (var b = new SolidBrush(ArtworkTheme.Mix(c, Color.Black, .62f))) q.FillRectangle(b, 0, 0, lw, lh);
            float most = Math.Max(100, _replayTold.Max(t => t.Max(v => v.Damage))); int wide = Math.Max(2, (int)(lw / 2));
            for (int p = 0; p < r.Players.Count; p++)
            {
                var curve = Enumerable.Range(0, wide + 1).Select(i => new PointF(lw * i / wide, lh - 1 - (lh - 5 * s) * _replayTold[p][Math.Min(n - 1, (int)((long)n * i / wide))].Damage / most)).ToArray();
                using (var path = new GraphicsPath()) { path.AddPolygon([new(0, lh), .. curve, new(lw, lh)]); using var b = new SolidBrush(ArtworkTheme.Fade(Sides[p % 4], .28f)); q.FillPath(b, path); }
                using var pen = new Pen(Sides[p % 4], 2 * s) { LineJoin = LineJoin.Round }; q.DrawLines(pen, curve);
            }
            foreach (var ko in _replayStats!.Knockouts)
            {   // (a flag of the one who lost the stock)
                float kx = Math.Min(lw - 2 * s, lw * ko.At / Math.Max(1, n - 1)); using (var b = new SolidBrush(Color.White)) q.FillRectangle(b, kx - s, 0, 2 * s, lh);
                float d = 8 * s, mx = Math.Clamp(kx, d, lw - d); using (var b = new SolidBrush(Color.White)) q.FillEllipse(b, mx - d, 0, 2 * d, 2 * d); using (var b = new SolidBrush(Sides[ko.Player % 4])) q.FillEllipse(b, mx - d * .74f, d * .26f, d * 1.48f, d * 1.48f);
            }
        });
        g.DrawImage(line, new RectangleF(x, y, line.Width, line.Height), _alpha); AddHit("replay:line", x, y - 6 * s, w, h + 12 * s);
        float now = x + w * at / Math.Max(1, n - 1);
        using (var b = new SolidBrush(A(ArtworkTheme.Fade(Color.Black, .34f)))) g.FillRectangle(b, now, y, x + w - now, h);
        using (var b = new SolidBrush(A(Color.Black))) g.FillRectangle(b, now - 3.5f * s, y - 5 * s, 7 * s, h + 10 * s);
        using (var b = new SolidBrush(A(PillYellow))) g.FillRectangle(b, now - 2 * s, y - 3.5f * s, 4 * s, h + 7 * s);

        // the buttons
        float by = y + h + 11 * s, bh = 32 * s, bx = x, narrow = W < 860 * s ? 8 * s : 14 * s;
        bool over = !_replayPlays && at >= n - 1;
        void Button(string id, string mark, float bw, string says)
        {
            Says(id, says); AddHit(id, bx, by, bw, bh); float on = ArtworkTheme.Ease(Hov(id, _hover == id)); float z = 18 * s, q = Down(id) ? .92f : 1;
            PillPlate(g, ArtworkTheme.Mix(id == "replay:play" ? PillYellow : Color.FromArgb(255, 226, 230, 234), Color.White, .5f * on), bx, by, bw, bh);
            DrawMark(g, mark, new Turn(z * q / 48, 0, bx + (bw - z * q) / 2, by + (bh - z * q) / 2).At, PillInk); bx += bw + 8 * s;
        }
        Button("replay:before", "ko:before", 40 * s, "Previous knockout");
        Button("replay:play", over ? "retry" : _replayPlays ? "pause" : "play", 58 * s, over ? "Watch again" : _replayPlays ? "Pause" : "Play");
        Button("replay:after", "ko:after", 40 * s, "Next knockout");
        string time = ReplayLength(at) + " / " + ReplayLength(n); var tf = FB(16 * s, true);
        ArtworkTheme.Label(g, time, tf, A(Color.White), bx + narrow - 8 * s, by, bh); float after = bx + narrow - 8 * s + ArtworkTheme.TextWidth(g, time, tf, 0) + 12 * s;
        // (from the right: numbers, hitboxes, speed)
        float right = x + w;
        void Pill(string id, string text, float pw, bool on, string value = "")
        {
            right -= pw; Says(id, text, value, on); AddHit(id, right, by, pw, bh); float o = ArtworkTheme.Ease(Hov(id, _hover == id));
            if (o > 0) PillPlate(g, ArtworkTheme.Fade(Color.White, o), right, by, pw, bh, 2.5f * s);
            PaintPill(g, text, right, by, pw, bh, on, true); right -= 10 * s;
        }
        float each = Math.Min(130 * s, (right - after - 20 * s) / 3);
        Pill("replay:stats", "Stats", each, _replayNumbers); Pill("replay:boxes", "Hitboxes", each, _replayBoxes);
        Pill("replay:speed", ReplaySpeeds[_replaySpeed].ToString(System.Globalization.CultureInfo.InvariantCulture) + "x", Math.Min(each, 84 * s), _replaySpeed != 2, UiLocale.Text("Speed"));
    }

    // The match in numbers, over its right part (all of it in a narrow window).
    void PaintReplayStats(Graphics g, ReplayFile r, int W, float top, float bottom)
    {
        float s = _s, w = Math.Min(W - 32 * s, 460 * s), x = W - w - 16 * s, y = top + 58 * s; int n = Math.Min(2, r.Players.Count); if (n == 0) return;
        float room = bottom - 98 * s - y, head = 64 * s, row = Math.Min(32 * s, (room - head - 18 * s) / 8), h = head + 8 * row + 14 * s, mid = x + w / 2; Color c = PageColor();
        using (var b = new SolidBrush(A(Color.Black))) g.FillRectangle(b, x - 3 * s, y - 3 * s, w + 6 * s, h + 6 * s);
        using (var b = new SolidBrush(A(Color.FromArgb(255, 246, 248, 250)))) g.FillRectangle(b, x, y, w, h);
        AddHit("replay:stats:block", x, y, w, h);
        float half = w / 2, icon = 36 * s;
        for (int p = 0; p < n; p++)
        {
            float px = x + p * half; using (var b = new SolidBrush(A(Sides[p]))) g.FillRectangle(b, px, y, half, 48 * s);
            float ix = p == 0 ? px + 8 * s : px + half - icon - 8 * s; DrawFighter(g, FighterOf(r.Players[p]), ix, y + 6 * s, icon);
            var f = FB(16 * s, true); string name = NewsFit(g, ReplayName(r, p), f, half - icon - 28 * s); float nw = ArtworkTheme.TextWidth(g, name, f, 0, false);
            DrawName(g, name, f, Color.White, p == 0 ? ix + icon + 8 * s : ix - 8 * s - nw, y, 48 * s);
        }
        var st = _replayStats!; float ry = y + head - 6 * s; Color ink = Color.FromArgb(255, 32, 38, 46), soft = ArtworkTheme.Mix(ink, Color.White, .3f);
        string Per(int p) => n > 1 && st.Players[1 - p].Lost is > 0 and var lost ? (int)MathF.Round(st.Players[p].Dealt / lost) + "%" : "-";
        void Row(string what, Func<int, string> of, float px = 17, float part = .32f)
        {
            var f = FB(px * s, true); float side = w * part;
            DrawCentered(g, NewsFit(g, UiLocale.Text(what), FB(14 * s), w * (1 - 2 * part)), FB(14 * s), soft, x + side, ry, w - 2 * side, row);
            for (int p = 0; p < n; p++) { string t = NewsFit(g, of(p), f, side - 16 * s); DrawName(g, t, f, ink, p == 0 ? x + 14 * s : x + w - 14 * s - ArtworkTheme.TextWidth(g, t, f, 0, false), ry, row); }
            ry += row; using var pen = new Pen(A(ArtworkTheme.Mix(ink, Color.White, .82f)), Math.Max(1, s)); g.DrawLine(pen, x + 12 * s, ry, x + w - 12 * s, ry);
        }
        Row("Damage dealt", p => (int)MathF.Round(st.Players[p].Dealt) + "%"); Row("Hits", p => st.Players[p].Hits.ToString());
        Row("Knockouts", p => n > 1 ? st.Players[1 - p].Lost.ToString() : "-"); Row("Damage per knockout", Per);
        for (int i = 0; i < 4; i++) { int m = i; Row(i == 0 ? "Most used moves" : "", p => st.Players[p].Moves.Count > m ? st.Players[p].Moves[m] is var (move, times) ? UiLocale.Text(move) + " " + times : "" : "", 14, .37f); }
    }

    // ---- what is pressed
    void ReplaySeek(double frame) { if (_replay == null) return; _replayPos = Math.Clamp(frame, 0, _replay.Frames.Count - 1); _replayTickAt = Now; InvalidateVisual(); }
    void ReplayDrag() { if (_pressed == "replay:line" && ReplayReady && _pointerAt is { } p) { _replayLineX = p.X; ReplaySeek((p.X - _replayLine.X) / Math.Max(1, _replayLine.Width) * (_replay!.Frames.Count - 1)); } }
    // To a knockout: a second and a half before it, to see how it came.
    bool ReplayKnockout(int way)
    {
        const int Ahead = 90; var at = _replayStats!.Knockouts.Select(k => Math.Max(0, k.At - Ahead)).Order().ToList(); double now = _replayPos;
        int to = way > 0 ? at.FindIndex(k => k > now + 1) : at.FindLastIndex(k => k < now - (_replayPlays ? 45 : 1));   // (while it plays, twice goes to the one before)
        if (to < 0) { if (way > 0) return false; ReplaySeek(0); return now > 1; }
        ReplaySeek(at[to]); return true;
    }
    void ReplayPlay()
    {
        if (!_replayPlays && ReplayFrameNow >= _replay!.Frames.Count - 1) _replayPos = 0;
        _replayPlays = !_replayPlays; _replayTickAt = Now;
    }
    bool ActivateReplay(string id)
    {
        if (!id.StartsWith("replay:")) return false;
        if (!ReplayReady) return true;
        switch (id)
        {
            case "replay:play": ReplayPlay(); break;
            case "replay:before": ReplayKnockout(-1); break;
            case "replay:after": ReplayKnockout(1); break;
            case "replay:boxes": _replayBoxes = !_replayBoxes; break;
            case "replay:stats": _replayNumbers = !_replayNumbers; break;
            case "replay:speed": _replaySpeed = (_replaySpeed + 1) % ReplaySpeeds.Length; break;
        }
        return true;
    }

    void ReplayStepKnockout(int way) { if (ReplayKnockout(way)) Sound(MenuSound.Move); else Bump(way < 0 ? Key.Left : Key.Right); }

    /// <summary>Left and Right go through the match: a frame at a time while it stands, two seconds while it plays</summary>
    bool ReplayKey(Key key)
    {
        if (_view != "replay" || IsInstaller || HasPrompt) return false;
        if (key == Key.Escape && _replayNumbers) { _replayNumbers = false; return true; }
        if (!ReplayReady) return false;
        switch (key)
        {
            case Key.Enter or Key.Space: Activate("replay:play"); return true;
            case Key.Left or Key.Right:
                int way = key == Key.Left ? -1 : 1; double was = _replayPos; ReplaySeek(_replayPlays ? was + way * 120 : Math.Floor(was) + way);
                if (_replayPos == was) Bump(key); return true;
            case Key.Up or Key.Down:
                int to = _replaySpeed + (key == Key.Up ? 1 : -1); if (to < 0 || to >= ReplaySpeeds.Length) Bump(key); else { _replaySpeed = to; Sound(MenuSound.Move); }
                return true;
            case Key.PageUp or Key.PageDown when !_padKey: ReplayStepKnockout(key == Key.PageUp ? -1 : 1); return true;   // (on a controller these two lead to the next page: its triggers do this, PadMenu.cs)
            case Key.H: Activate("replay:boxes"); return true;
            case Key.S or Key.F10: Activate("replay:stats"); return true;
        }
        return false;
    }
}
