// The controllers of the Controls page (ControllerArtwork.cs), seen from the front: GameCube, Pro, Xbox and PlayStation, drawn
// from the real ones' proportions on a sheet 600 wide. What is pressed lights up in the page's colour, the button in question
// keeps its colour and has a yellow line round it, and the sticks lean as they are pushed.
using System.Drawing;
using System.Globalization;
using static OpenSmash.Visuals.ClassicSurface.PadShapes;
namespace OpenSmash.Visuals;
internal enum PadKind { Pro, Cube, Xbox, Sony, SonyBlack }   // (SonyBlack: the PlayStation controllers before the white one)
public sealed partial class ClassicSurface
{
    // Height to width with the triggers, and how far those stand over the body.
    static float PadTall(PadKind kind) => (kind == PadKind.Cube ? 454 : 498) / 600f;
    static float PadAbove(PadKind kind) => kind == PadKind.Cube ? 4 : 48;

    // An outline in the letters of an SVG path (M, L, C and Z, all absolute) as the points of a line.
    static (float X, float Y)[] Curve(string path)
    {
        var to = new List<(float X, float Y)>(); var t = path.Split(' ', StringSplitOptions.RemoveEmptyEntries); int i = 0;
        (float X, float Y) Next() => (float.Parse(t[i++], CultureInfo.InvariantCulture), float.Parse(t[i++], CultureInfo.InvariantCulture));
        string kind = "M";
        while (i < t.Length)
        {
            if (char.IsLetter(t[i][0])) { kind = t[i++]; if (kind == "Z") continue; }
            if (kind != "C") { to.Add(Next()); continue; }
            var (a, b, c, d) = (to[^1], Next(), Next(), Next());
            for (int k = 1; k <= 20; k++)
            {
                float q = k / 20f, p = 1 - q, w0 = p * p * p, w1 = 3 * p * p * q, w2 = 3 * p * q * q, w3 = q * q * q;
                to.Add((w0 * a.X + w1 * b.X + w2 * c.X + w3 * d.X, w0 * a.Y + w1 * b.Y + w2 * c.Y + w3 * d.Y));
            }
        }
        return [.. to];
    }
    static (float X, float Y)[] Mirrored((float X, float Y)[] at) => [.. at.Select(p => (600 - p.X, p.Y))];
    static (float X, float Y)[] Both((float X, float Y)[] half) => [.. half, .. Mirrored(half).Reverse()];   // (the left half, from the middle of the top to the middle of the bottom)
    // A smooth line through points given as "x y x y ...".
    static (float X, float Y)[] Through(string points)
    {
        var n = points.Split(' ').Select(v => float.Parse(v, CultureInfo.InvariantCulture)).ToArray(); var at = Enumerable.Range(0, n.Length / 2).Select(i => (X: n[2 * i], Y: n[2 * i + 1])).ToArray();
        // (closed when it ends where it began; else its ends go straight on)
        bool round = at[0] == at[^1]; var to = new List<(float X, float Y)> { at[0] };
        for (int i = 0; i + 1 < at.Length; i++)
        {
            var (a, b, c, d) = (i > 0 ? at[i - 1] : round ? at[^2] : at[0], at[i], at[i + 1], i + 2 < at.Length ? at[i + 2] : round ? at[1] : at[^1]);
            float On(float p0, float p1, float p2, float p3, float q) => .5f * (2 * p1 + (p2 - p0) * q + (2 * p0 - 5 * p1 + 4 * p2 - p3) * q * q + (3 * p1 - p0 - 3 * p2 + p3) * q * q * q);
            for (int k = 1; k <= 8; k++) to.Add((On(a.X, b.X, c.X, d.X, k / 8f), On(a.Y, b.Y, c.Y, d.Y, k / 8f)));
        }
        return [.. to];
    }

    // (in a class of their own: worked out when the first controller is drawn, not as the launcher starts)
    internal static class PadShapes
    {
        internal static readonly (float X, float Y)[] CubeBody = Both([.. Through("300 0 282.4 0.2 250.4 3.2 202.4 10.8 154.4 20.8 106.4 36.8 82.4 48 61.2 61.2 42.4 81.2 30.4 100 20 124 12.8 148 8 180 4.8 228 2.8 276 1.6 324 2.4 360 4.8 388 12.4 420 24.8 436 42.4 441.6 58.4 437.2 72 420 84.8 388 98.8 340 108 308 117.6 278"),
            .. Through("117.6 278 130.4 294.8 142.4 313.6 154.4 328.8 172.4 342.4 202.4 348.8 232.4 342.8 256 324 272 292 273.6 274 270.4 260 264.4 244 252.8 228 244 212 237.6 193.2"), .. Through("237.6 193.2 266.4 184.8 286.4 182.2 300 182")]);
        internal static readonly (float X, float Y)[] CubePlate = Through("122.4 47.6 146.4 51.2 178.4 66 202.4 86 218.4 112 225.2 144 230.4 172 237.6 193.2 244 212 252.8 228 264.4 244 270.4 260 273.6 274 272 292 256 324 232.4 342.8 202.4 348.8 172.4 342.4 154.4 328.8 142.4 313.6 130.4 294.8 117.6 278 102.4 262 66.4 236 42.4 214 28.4 184 20.8 148 22.4 120 32.4 94 52.4 72 82.4 54.8 122.4 47.6");
        internal static readonly (float X, float Y)[] CubeTrigger = [.. Through("60 64.8 62.4 40 70.4 22 86.4 8 110.4 2 126.4 5.6 143.2 24.8"), (120, 60)];
        internal static readonly (float X, float Y)[] CubeZ = [.. Through("450.4 20 466.4 14.6 490.4 20.2 510.4 29 530.4 41 543.2 60"), (500, 80), (450, 60)];
        internal static readonly (float X, float Y)[] ProBody = Both(Curve("M 300 18 C 262 18 236 16 206 10 C 176 4 150 2 124 10 C 84 22 58 52 46 94 C 28 156 10 226 4 296 C -2 372 14 420 54 420 C 88 420 106 392 126 354 C 146 316 168 300 208 300 L 300 300"));
        internal static readonly (float X, float Y)[] ProGrip = Curve("M 46 94 C 28 156 10 226 4 296 C -2 372 14 420 54 420 C 88 420 106 392 126 354 C 132 343 138 334 145 326 C 104 300 78 262 66 214 C 56 174 50 134 46 94 Z");
        internal static readonly (float X, float Y)[] ProBumper = Curve("M 38 108 C 48 38 84 -4 138 -12 C 172 -17 206 -12 230 -2 C 238 2 241 12 238 24 L 120 60 Z");
        internal static readonly (float X, float Y)[] ProTrigger = Curve("M 82 30 C 84 -8 104 -34 140 -38 C 172 -41 192 -30 198 -6 L 180 20 Z");
        internal static readonly (float X, float Y)[] XboxBody = Both(Curve("M 300 30 C 270 30 250 26 226 18 C 186 4 140 4 112 24 C 80 46 58 82 46 124 C 28 188 8 262 4 326 C 0 386 20 420 52 420 C 88 420 114 384 142 348 C 164 320 188 306 222 306 L 300 306"));
        internal static readonly (float X, float Y)[] XboxBumper = Curve("M 44 112 C 54 46 88 2 138 -10 C 172 -18 212 -10 240 4 L 240 40 L 120 60 Z");
        internal static readonly (float X, float Y)[] XboxTop = Both(Curve("M 300 12 C 272 12 254 9 236 2 L 236 40 L 300 44"));   // (the strip between the bumpers)
        internal static readonly (float X, float Y)[] SonyBody = Both(Curve("M 300 12 L 196 12 C 168 6 122 4 98 12 C 70 22 56 44 48 78 C 28 160 4 262 4 342 C 4 398 26 424 58 424 C 92 424 108 392 122 352 C 134 316 150 296 184 296 L 300 296"));
        internal static readonly (float X, float Y)[] SonyMiddle = Both(Curve("M 300 150 L 214 150 C 184 150 160 176 149 214 C 139 250 130 300 122 351 C 134 316 150 296 184 296 L 300 296"));
        internal static readonly (float X, float Y)[] SonyPlate = Both(Curve("M 300 14 L 194 14 L 206 132 C 208 146 216 152 230 152 L 300 152"));
        internal static readonly (float X, float Y)[] SonyBumper = Curve("M 74 44 C 76 2 98 -14 136 -14 C 170 -14 188 -5 192 30 Z");
        internal static readonly (float X, float Y)[] SonyTrigger = Curve("M 86 10 C 90 -28 108 -40 136 -40 C 166 -40 182 -28 186 6 Z");
    }

    // Each part goes by the console's name for its place (ZL, X...). `printed`: what the controller itself has written there.
    void PaintController(Graphics g, float x, float y, float w, PadKind kind, Func<string, bool> asked, bool beat, Func<string, bool> down, Func<string, string> printed, (int X, int Y) left, (int X, int Y) right)
    {
        bool cube = kind == PadKind.Cube, sony = kind is PadKind.Sony or PadKind.SonyBlack, white = kind == PadKind.Sony, xbox = kind == PadKind.Xbox;
        float u = w / 600, glow = beat && !_calm ? .5f + .5f * MathF.Sin((float)(Now % 100) * 6) : 1; y += PadAbove(kind) * u;
        Color ink = Color.FromArgb(255, 17, 21, 26), shell = xbox ? Color.FromArgb(255, 46, 52, 59) : white ? Color.FromArgb(255, 226, 231, 236) : Color.FromArgb(255, 58, 67, 77), pale = Color.FromArgb(255, 192, 199, 207), grey = Color.FromArgb(255, 150, 160, 170), black = Color.FromArgb(255, 42, 48, 56);
        Color lamp = Vivid(PageColor()), amber = Color.FromArgb(255, 250, 190, 36), yellow = Color.FromArgb(255, 255, 208, 40);
        Color Lit(Color c, float k) => ArtworkTheme.Mix(c, Color.White, k);
        Color Dim(Color c, float k) => ArtworkTheme.Mix(c, Color.Black, k);
        // (a part's state in steps, so that every look of it can be kept as a picture)
        (int Down, int Asked) State(string b) => ((int)MathF.Round(Glide("pad:" + b, down(b) ? 1 : 0, 45) * 4), asked(b) ? beat ? 1 + (int)MathF.Round(glow * 4) : 5 : 0);
        Color Tone(string b, Color off) { return ArtworkTheme.Mix(off, lamp, State(b).Down / 4f); }
        Color Line(string b) => ArtworkTheme.Mix(ink, yellow, State(b).Asked / 5f);
        Color Letter(string b, Color off) => State(b).Down > 2 ? Color.White : off;

        void Fill(Graphics d, float ox, float oy, (float X, float Y)[] at, Color top, Color bottom, float edge)
        {
            using var path = PolyPath(at.Select(p => (ox + p.X * u, oy + p.Y * u)).ToArray()); var box = path.GetBounds();
            if (edge > 0) using (var pen = new Pen(ink, edge * 2 * u) { LineJoin = LineJoin.Round }) d.DrawPath(pen, path);
            using (var b = new LinearGradientBrush(new RectangleF(box.X, box.Y - 1, box.Width, box.Height + 2), top, bottom, LinearGradientMode.Vertical)) d.FillPath(b, path);
        }
        // (light along the upper edge of a shape and shade along its lower one, inside it)
        void Rim(Graphics d, float ox, float oy, (float X, float Y)[] at, float wide, float light, float shade)
        {
            using var inside = PolyPath(at.Select(p => (ox + p.X * u, oy + p.Y * u)).ToArray());
            var st = d.Save(); d.SetClip(inside, CombineMode.Intersect);
            for (int i = 3; i > 0; i--)
            {
                float k = wide * i / 3;
                using (var path = PolyPath(at.Select(p => (ox + p.X * u, oy + (p.Y - k * .5f) * u)).ToArray())) using (var pen = new Pen(ArtworkTheme.Fade(Color.Black, shade / 3), k * u)) d.DrawPath(pen, path);
                using (var path = PolyPath(at.Select(p => (ox + p.X * u, oy + (p.Y + k * .5f) * u)).ToArray())) using (var pen = new Pen(ArtworkTheme.Fade(Color.White, light / 3), k * .6f * u)) d.DrawPath(pen, path);
            }
            d.Restore(st);
        }
        void Disc(Graphics d, float ox, float oy, float cx, float cy, float r, Color top, Color bottom)
        {
            using var path = new GraphicsPath(); path.AddEllipse(new RectangleF(ox + (cx - r) * u, oy + (cy - r) * u, 2 * r * u, 2 * r * u));
            using var b = new LinearGradientBrush(new RectangleF(ox + (cx - r) * u, oy + (cy - r) * u - 1, 2 * r * u, 2 * r * u + 2), top, bottom, LinearGradientMode.Vertical); d.FillPath(b, path);
        }
        void Say(Graphics d, float ox, float oy, string t, float cx, float cy, float px, Color c) => PaintName(d, t, ox + cx * u, oy + cy * u, px * u, c, 0, Color.Transparent);

        // ---- what stands still, as one picture
        void Behind(Graphics d, float ox, float oy, string b, (float X, float Y)[] at, Color off, float lx, float ly, float px, string text)
        {
            Color c = Tone(b, off);
            if (State(b).Asked > 0) using (var path = PolyPath(at.Select(p => (ox + p.X * u, oy + p.Y * u)).ToArray())) using (var pen = new Pen(Line(b), 16 * u) { LineJoin = LineJoin.Round }) d.DrawPath(pen, path);
            Fill(d, ox, oy, at, Lit(c, .16f), Dim(c, .22f), 4); Rim(d, ox, oy, at, 9, .5f, .1f);
            if (text != "") Say(d, ox, oy, text, lx, ly, px, Letter(b, off.GetBrightness() > .5f ? OptInk : Color.White));
        }
        void Well(Graphics d, float ox, float oy, float cx, float cy, float r)
        {
            Disc(d, ox, oy, cx, cy, r + 5, Dim(shell, .5f), Lit(shell, .24f)); Disc(d, ox, oy, cx, cy, r + 1, ink, ink); Disc(d, ox, oy, cx, cy, r - 2, Color.FromArgb(255, 10, 13, 16), Color.FromArgb(255, 34, 40, 47));
        }
        (float X, float Y)[] Cross(float cx, float cy, float a, float z) => [(cx - z, cy - a), (cx + z, cy - a), (cx + z, cy - z), (cx + a, cy - z), (cx + a, cy + z), (cx + z, cy + z), (cx + z, cy + a), (cx - z, cy + a), (cx - z, cy + z), (cx - a, cy + z), (cx - a, cy - z), (cx - z, cy - z)];
        string[] behind = cube ? ["L", "R", "ZR"] : ["L", "R", "ZL", "ZR"];
        float above = 64 * u;
        Still(g, $"padbody:{kind}:{(kind >= PadKind.Xbox ? printed("ZL") : "")}:{string.Join(' ', behind.Select(State))}", x, y - above, w, above + 460 * u, 22 * u, (d, l, t) =>
        {
            t += above; var body = kind switch { PadKind.Cube => CubeBody, PadKind.Xbox => XboxBody, PadKind.Sony or PadKind.SonyBlack => SonyBody, _ => ProBody };
            // (its shadow on the page)
            for (int i = 6; i > 0; i--) using (var path = PolyPath(body.Select(p => (l + p.X * u, t + (p.Y + 9) * u)).ToArray())) using (var pen = new Pen(ArtworkTheme.Fade(Color.Black, .035f), i * 5 * u) { LineJoin = LineJoin.Round }) d.DrawPath(pen, path);
            if (cube)
            {
                Behind(d, l, t, "L", CubeTrigger, pale, 100, 20, 21, "L"); Behind(d, l, t, "R", Mirrored(CubeTrigger), pale, 497, 12.5f, 15, "R");
                Behind(d, l, t, "ZR", CubeZ, Color.FromArgb(255, 62, 74, 196), 0, 0, 0, "");
            }
            else if (sony)
            {
                foreach (var (b, px) in new[] { ("ZL", 136f), ("ZR", 464) }) Behind(d, l, t, b, b == "ZL" ? SonyTrigger : Mirrored(SonyTrigger), black, px, -35, 14, printed(b));
                foreach (var (b, px) in new[] { ("L", 136f), ("R", 464) }) Behind(d, l, t, b, b == "L" ? SonyBumper : Mirrored(SonyBumper), white ? Dim(shell, .12f) : Lit(shell, .14f), px, -7, 16, printed(b));
            }
            else if (xbox)
            {
                foreach (var (b, px) in new[] { ("ZL", 144f), ("ZR", 456) }) Behind(d, l, t, b, b == "ZL" ? ProTrigger : Mirrored(ProTrigger), black, px, -34, 16, printed(b));
                foreach (var (b, px) in new[] { ("L", 144f), ("R", 456) }) Behind(d, l, t, b, b == "L" ? ProBumper : Mirrored(ProBumper), Lit(shell, .14f), px, -8, 18, printed(b));
            }
            else
            {
                Behind(d, l, t, "ZL", ProTrigger, black, 144, -34, 17, "ZL"); Behind(d, l, t, "ZR", Mirrored(ProTrigger), black, 456, -34, 17, "ZR");
                Behind(d, l, t, "L", ProBumper, Lit(shell, .1f), 144, -6, 19, "L"); Behind(d, l, t, "R", Mirrored(ProBumper), Lit(shell, .1f), 456, -6, 19, "R");
            }
            Fill(d, l, t, body, Lit(shell, .12f), Dim(shell, white ? .14f : .38f), 4.5f);
            if (cube)
            {
                Rim(d, l, t, body, 14, .5f, .5f);
                foreach (var plate in new[] { CubePlate, Mirrored(CubePlate) })
                {   // (the raised round ends)
                    using (var path = PolyPath(plate.Select(p => (l + p.X * u, t + (p.Y + 2) * u)).ToArray())) using (var pen = new Pen(ArtworkTheme.Fade(Color.Black, .38f), 5 * u)) d.DrawPath(pen, path);
                    Fill(d, l, t, plate, Lit(shell, .2f), Dim(shell, .12f), 0); Rim(d, l, t, plate, 5, .55f, .2f);
                }
                // (the eight-sided gates of the sticks, the left one in a round dish; the C-stick's foot fills its own)
                Disc(d, l, t, 122.4f, 151.2f, 71, Dim(shell, .3f), Lit(shell, .08f));
                foreach (var (cx, cy, r) in new[] { (122.4f, 151.2f, 50f), (397.6f, 280.8f, 49) })
                {
                    Fill(d, l, t, ArcLine(cx, cy, r + 3, 0, 360, 8), Dim(shell, .4f), Lit(shell, .3f), 0);
                    Fill(d, l, t, ArcLine(cx, cy, r, 0, 360, 8), Color.FromArgb(255, 12, 15, 18), Color.FromArgb(255, 20, 24, 29), 0);
                }
                Fill(d, l, t, ArcLine(397.6f, 280.8f, 45.5f, 0, 360, 8), Dim(amber, .02f), Dim(amber, .16f), 0); Rim(d, l, t, ArcLine(397.6f, 280.8f, 45.5f, 0, 360, 8), 5, .5f, .25f);
                Disc(d, l, t, 202.4f, 280.8f, 49, Dim(shell, .34f), Dim(shell, .02f));
                Fill(d, l, t, Cross(202.4f, 282.8f, 38, 12.5f), ink, ink, 4); Fill(d, l, t, Cross(202.4f, 280.8f, 38, 12.5f), Lit(grey, .25f), Dim(grey, .15f), 0); Rim(d, l, t, Cross(202.4f, 280.8f, 38, 12.5f), 4, .7f, .3f);
                DrawMark(d, "vanilla", (px, py) => new(l + (300 + (px - 24) * .62f) * u, t + (74 + (py - 24) * .62f) * u), Lit(shell, .34f));
            }
            else if (sony)
            {
                Rim(d, l, t, body, 13, white ? .6f : .5f, white ? .22f : .5f);
                Fill(d, l, t, SonyMiddle, Color.FromArgb(255, 44, 50, 58), Color.FromArgb(255, 24, 28, 33), 0);
                // (the touch pad, with the light round it)
                Fill(d, l, t, SonyPlate, white ? Color.FromArgb(255, 116, 176, 246) : ink, white ? Color.FromArgb(255, 70, 128, 226) : ink, 0);
                Fill(d, l, t, [.. SonyPlate.Select(p => (300 + (p.X - 300) * .965f, 14 + (p.Y - 14) * .965f))], Lit(shell, white ? .5f : .2f), Dim(shell, white ? .05f : .1f), 0);
                Well(d, l, t, 208, 220, 45); Well(d, l, t, 392, 220, 45);
                foreach (float cx in new[] { 112f, 488 }) Disc(d, l, t, cx, 122, 62, Dim(shell, white ? .09f : .3f), Lit(shell, white ? .3f : .06f));
                DrawMark(d, "vanilla", (px, py) => new(l + (300 + (px - 24) * .56f) * u, t + (222 + (py - 24) * .56f) * u), Color.FromArgb(255, 96, 106, 117));
            }
            else if (xbox)
            {
                Rim(d, l, t, body, 13, .45f, .5f);
                Well(d, l, t, 137, 124, 46); Well(d, l, t, 384, 218, 46);
                Disc(d, l, t, 216, 218, 50, Dim(shell, .4f), Lit(shell, .1f)); Disc(d, l, t, 216, 218, 45, Lit(shell, .16f), Dim(shell, .3f));
                Fill(d, l, t, Cross(216, 220, 40, 14), ink, ink, 4); Fill(d, l, t, Cross(216, 218, 40, 14), Lit(black, .3f), Lit(black, .06f), 0); Rim(d, l, t, Cross(216, 218, 40, 14), 4, .5f, .3f);
                Disc(d, l, t, 300, 66, 26, ink, ink); Disc(d, l, t, 300, 66, 23, Color.White, Color.FromArgb(255, 206, 213, 220));
                DrawMark(d, "vanilla", (px, py) => new(l + (300 + (px - 24) * .62f) * u, t + (66 + (py - 24) * .62f) * u), Color.FromArgb(255, 84, 94, 105));
            }
            else
            {
                foreach (var grip in new[] { ProGrip, Mirrored(ProGrip) }) { Fill(d, l, t, grip, Dim(shell, .3f), Dim(shell, .56f), 0); using var path = PolyPath(grip.Select(p => (l + p.X * u, t + p.Y * u)).ToArray()); using var pen = new Pen(ArtworkTheme.Fade(Color.Black, .45f), 2.5f * u); d.DrawPath(pen, path); }
                Rim(d, l, t, body, 13, .5f, .5f);
                Well(d, l, t, 126, 122, 47); Well(d, l, t, 392, 212, 47);
                Disc(d, l, t, 208, 212, 53, Dim(shell, .3f), Lit(shell, .02f));
                Fill(d, l, t, Cross(208, 215, 43, 15), ink, ink, 4); Fill(d, l, t, Cross(208, 212, 43, 15), Lit(black, .2f), black, 0); Rim(d, l, t, Cross(208, 212, 43, 15), 4, .5f, .3f);
                DrawMark(d, "vanilla", (px, py) => new(l + (300 + (px - 24) * .9f) * u, t + (96 + (py - 24) * .9f) * u), Lit(shell, .3f));
            }
        });

        // ---- what moves or lights, each look of it a picture too
        void Button(string b, float cx, float cy, float r, Color off, Color letter, float px, string text)
        {
            var (dn, _) = State(b); float m = r + 14;
            Still(g, $"padbutton:{kind}:{text}:{b}:{State(b)}", x + (cx - m) * u, y + (cy - m) * u, 2 * m * u, 2 * m * u, 2 * u, (d, l, t) =>
            {
                Color c = Tone(b, off); l += m * u; t += m * u;
                for (int i = 4; i > 0 && dn > 0; i--) Disc(d, l, t, 0, 0, r + 4 + i * 2.4f, ArtworkTheme.Fade(Lit(lamp, .35f), .13f * dn / 4), ArtworkTheme.Fade(Lit(lamp, .35f), .13f * dn / 4));
                if (State(b).Asked > 0) Disc(d, l, t, 0, 0, r + 8.5f, Line(b), Line(b));
                Disc(d, l, t, 0, State(b).Asked > 0 ? 0 : 1.5f, r + 4, ink, ink); Disc(d, l, t, 0, 0, r, Lit(c, .34f), Dim(c, .26f)); Disc(d, l, t, 0, 0, r - 3, Lit(c, .1f), Dim(c, .06f));
                if (text != "") Say(d, l, t, text, 0, 0, px, Letter(b, letter));
            });
        }
        void Bean(string b, float from, Color off)
        {
            const float cx = 477.6f, cy = 151.2f, r = 66, wide = 29, sweep = 31; var (dn, _) = State(b);
            (float X, float Y) End(float a) => (cx + r * MathF.Cos(a * MathF.PI / 180), cy + r * MathF.Sin(a * MathF.PI / 180));
            (float X, float Y)[] Shape(float w) { var (p, q) = (End(from), End(from + sweep)); return [.. ArcLine(cx, cy, r + w / 2, from, sweep, 20), .. ArcLine(q.X, q.Y, w / 2, from + sweep, 180, 14), .. ArcLine(cx, cy, r - w / 2, from + sweep, -sweep, 20), .. ArcLine(p.X, p.Y, w / 2, from + 180, 180, 14)]; }
            Still(g, $"padbean:{b}:{State(b)}", x + (cx - 100) * u, y + (cy - 100) * u, 200 * u, 200 * u, 2 * u, (d, l, t) =>
            {
                l -= (cx - 100) * u; t -= (cy - 100) * u; Color c = Tone(b, off);
                for (int i = 4; i > 0 && dn > 0; i--) { var k = ArtworkTheme.Fade(Lit(lamp, .35f), .13f * dn / 4); Fill(d, l, t, Shape(wide + 8 + i * 4.8f), k, k, 0); }
                if (State(b).Asked > 0) Fill(d, l, t, Shape(wide + 17), Line(b), Line(b), 0);
                Fill(d, l, t, Shape(wide + 8), ink, ink, 0); Fill(d, l, t, Shape(wide), Lit(c, .34f), Dim(c, .26f), 0); Fill(d, l, t, Shape(wide - 6), Lit(c, .1f), Dim(c, .06f), 0);
                var middle = End(from + sweep / 2); Say(d, l, t, b, middle.X, middle.Y, 23, Letter(b, OptInk));
            });
        }
        void Stick(string b, float cx, float cy, float r, float reach, (int X, int Y) at, Color cap, string letter)
        {
            float dx = (float)Math.Clamp(at.X / 32767.0, -1, 1), dy = (float)Math.Clamp(at.Y / 32767.0, -1, 1), far = MathF.Sqrt(dx * dx + dy * dy); if (far > 1) (dx, dy) = (dx / far, dy / far);
            var state = cube ? (0, 0) : State(b); float m = r + 12;
            var neck = letter == "" ? Color.FromArgb(255, 20, 24, 29) : Dim(cap, .35f);
            // (the neck under it, then the cap, further along)
            Disc(g, x, y, cx + dx * reach * .45f, cy + dy * reach * .45f, r * .72f, A(neck), A(neck));
            Still(g, $"padstick:{kind}:{b}:{state}", x + (cx + dx * reach - m) * u, y + (cy + dy * reach - m) * u, 2 * m * u, 2 * m * u, 2 * u, (d, l, t) =>
            {
                Color c = cube ? cap : Tone(b, cap); l += m * u; t += m * u;
                for (int i = 4; i > 0; i--) Disc(d, l, t, 0, 1.5f, r + 2 + i * 1.8f, ArtworkTheme.Fade(Color.Black, .14f), ArtworkTheme.Fade(Color.Black, .14f));
                if (state.Item2 > 0) Disc(d, l, t, 0, 0, r + 7, Line(b), Line(b));
                Disc(d, l, t, 0, 0, r + 2.5f, ink, ink); Disc(d, l, t, 0, 0, r, Lit(c, .38f), Dim(c, .34f));
                // (hollow in the middle: the light is the other way round)
                Disc(d, l, t, 0, 0, r * .8f, Dim(c, .3f), Lit(c, .16f)); Disc(d, l, t, 0, 0, r * .72f, Dim(c, .06f), Lit(c, .1f));
                if (cube && letter == "") foreach (float k in new[] { .6f, .42f, .24f }) { using var pen = new Pen(Dim(c, .3f), 2.4f * u); d.DrawEllipse(pen, l - r * k * u, t - r * k * u, 2 * r * k * u, 2 * r * k * u); }
                if (letter != "") Say(d, l, t, letter, 0, 0, r * .95f, OptInk);
            });
        }
        void Arms(float cx, float cy, float a, float z, Color off)
        {
            foreach (var (b, dx, dy) in new[] { ("UP", 0f, -1f), ("DOWN", 0, 1), ("LEFT", -1, 0), ("RIGHT", 1, 0) })
            {
                float m = (a + z) / 2, half = (a - z) / 2, px = cx + dx * m, py = cy + dy * m, hx = dx != 0 ? half : z, hy = dy != 0 ? half : z;
                if (State(b).Down > 0) using (var br = new SolidBrush(A(Tone(b, off)))) using (var p = ArtworkTheme.RoundRect(x + (px - hx) * u, y + (py - hy) * u, 2 * hx * u, 2 * hy * u, 3 * u)) g.FillPath(br, p);
                if (State(b).Asked > 0) using (var pen = new Pen(Line(b), 4.5f * u) { LineJoin = LineJoin.Round }) using (var p = ArtworkTheme.RoundRect(x + (px - hx) * u, y + (py - hy) * u, 2 * hx * u, 2 * hy * u, 3 * u)) g.DrawPath(pen, p);
                float k = z * .5f;
                Poly(g, Letter(b, off.GetBrightness() > .5f ? Dim(off, .45f) : Lit(off, .4f)), new[] { (px + dx * k, py + dy * k), (px - dx * k * .5f - dy * k, py - dy * k * .5f - dx * k), (px - dx * k * .5f + dy * k, py - dy * k * .5f + dx * k) }.Select(p => (x + p.Item1 * u, y + p.Item2 * u)).ToArray());
            }
        }
        if (cube)
        {
            Stick("LSTICK", 122.4f, 151.2f, 41, 14, left, pale, ""); Stick("RSTICK", 397.6f, 280.8f, 26, 13, right, amber, "C");
            Arms(202.4f, 280.8f, 38, 12.5f, grey);
            Button("PLUS", 300, 151.2f, 12, pale, OptInk, 0, "");
            Button("A", 477.6f, 151.2f, 33, Color.FromArgb(255, 40, 180, 154), Color.White, 38, "A"); Button("B", 412, 184.8f, 20.5f, Color.FromArgb(255, 226, 48, 58), Color.White, 25, "B");
            Bean("X", -29, pale); Bean("Y", -122, pale);
        }
        else if (sony)
        {
            Stick("LSTICK", 208, 220, 35, 12, left, black, ""); Stick("RSTICK", 392, 220, 35, 12, right, black, "");
            // (four keys, each with its point toward the middle)
            foreach (var (b, dx, dy) in new[] { ("UP", 0f, -1f), ("DOWN", 0, 1), ("LEFT", -1, 0), ("RIGHT", 1, 0) })
            {
                (float X, float Y)[] Key(float o) => [.. new[] { (9f - o * .6f, 0f), (23 - o * .3f, 13 + o), (47 + o, 13 + o), (47 + o, -13 - o), (23 - o * .3f, -13 - o) }.Select(p => (112 + dx * p.Item1 - dy * p.Item2, 122 + dy * p.Item1 + dx * p.Item2))];
                var c = Tone(b, white ? Dim(shell, .06f) : Lit(black, .1f)); if (State(b).Asked > 0) Fill(g, x, y, Key(5), A(Line(b)), A(Line(b)), 0);
                Fill(g, x, y, Key(1.6f), A(ink), A(ink), 0); Fill(g, x, y, Key(-1), A(Lit(c, .3f)), A(Dim(c, .14f)), 0);
                Poly(g, A(State(b).Down > 2 ? Color.White : grey), new[] { (41f, 0f), (32, 6), (32, -6) }.Select(p => (x + (112 + dx * p.Item1 - dy * p.Item2) * u, y + (122 + dy * p.Item1 + dx * p.Item2) * u)).ToArray());
            }
            foreach (var (b, px, py, c) in new[] { ("X", 488f, 82f, Color.FromArgb(255, 44, 160, 130)), ("B", 488, 162, Color.FromArgb(255, 74, 112, 200)), ("Y", 448, 122, Color.FromArgb(255, 200, 84, 152)), ("A", 528, 122, Color.FromArgb(255, 214, 66, 70)) }) Button(b, px, py, 21, white ? Lit(shell, .3f) : black, white ? c : Lit(c, .4f), 27, printed(b));
            Button("MINUS", 177, 50, 9, white ? Dim(shell, .3f) : black, OptInk, 0, ""); Button("PLUS", 423, 50, 9, white ? Dim(shell, .3f) : black, OptInk, 0, "");
        }
        else if (xbox)
        {
            Stick("LSTICK", 137, 124, 36, 13, left, black, ""); Stick("RSTICK", 384, 218, 36, 13, right, black, "");
            Arms(216, 218, 40, 14, Lit(black, .12f));
            foreach (var (b, px, py, c) in new[] { ("X", 463f, 82f, Color.FromArgb(255, 250, 200, 52)), ("B", 463, 166, Color.FromArgb(255, 116, 200, 84)), ("Y", 421, 124, Color.FromArgb(255, 88, 168, 250)), ("A", 505, 124, Color.FromArgb(255, 246, 92, 84)) }) Button(b, px, py, 22, black, c, 27, printed(b));
            Button("MINUS", 254, 124, 12, black, Color.White, 0, ""); Button("PLUS", 346, 124, 12, black, Color.White, 0, "");
        }
        else
        {
            Stick("LSTICK", 126, 122, 36, 13, left, black, ""); Stick("RSTICK", 392, 212, 36, 13, right, black, "");
            Arms(208, 212, 43, 15, black);
            foreach (var (b, px, py) in new[] { ("X", 474f, 79f), ("B", 474, 163), ("Y", 432, 121), ("A", 516, 121) }) Button(b, px, py, 22, black, Color.White, 27, b);
            Button("MINUS", 219, 62, 12, black, Color.White, 24, "-"); Button("PLUS", 381, 62, 12, black, Color.White, 20, "+");
        }
    }
}
