// The controllers of the Button layout page (ControllerArtwork.cs), seen from the front: a GameCube one and a Pro one, drawn
// from the real ones' proportions on a sheet 600 wide. What is pressed lights up in the page's colour, the button in question
// is yellow, and the sticks lean as they are pushed.
using System.Drawing;
using System.Globalization;
namespace OpenSmash.Visuals;
public sealed partial class ClassicSurface
{
    const float PadTall = 498 / 600f, PadAbove = 48;   // (height to width with the triggers, which stand this far over the body)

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
    // The shape a cord round all the points would take.
    static (float X, float Y)[] Around(IEnumerable<(float X, float Y)> points)
    {
        var at = points.OrderBy(p => p.X).ThenBy(p => p.Y).ToArray();
        List<(float X, float Y)> Side(IEnumerable<(float X, float Y)> from)
        {
            var l = new List<(float X, float Y)>();
            foreach (var p in from) { while (l.Count > 1 && (l[^1].X - l[^2].X) * (p.Y - l[^2].Y) - (l[^1].Y - l[^2].Y) * (p.X - l[^2].X) <= 0) l.RemoveAt(l.Count - 1); l.Add(p); }
            l.RemoveAt(l.Count - 1); return l;
        }
        return [.. Side(at), .. Side(at.Reverse())];
    }

    static readonly (float X, float Y)[] CubeBody = Both(Curve("M 300 2 C 214 2 128 16 72 40 C 34 58 14 96 8 150 C 0 222 -4 300 6 372 C 12 418 26 442 45 442 C 67 442 78 420 86 392 C 96 356 102 322 116 292 C 126 330 158 353 200 353 C 244 353 273 324 273 284 C 273 260 262 243 257 226 C 250 200 270 184 300 184"));
    static readonly (float X, float Y)[] CubePlate = Around([.. ArcLine(121, 148, 92, 0, 360), .. ArcLine(201, 284, 60, 0, 360)]);
    static readonly (float X, float Y)[] CubeTrigger = Curve("M 54 66 C 52 10 80 -39 124 -41 C 156 -41 176 -16 180 24 L 150 60 Z");
    static readonly (float X, float Y)[] CubeZ = Mirrored(Curve("M 34 76 C 36 32 62 2 104 -11 C 132 -19 160 -20 186 -17 C 198 -14 200 4 196 20 L 120 50 Z"));
    static readonly (float X, float Y)[] ProBody = Both(Curve("M 300 14 C 236 14 190 6 146 12 C 92 20 56 44 40 92 C 22 156 6 236 2 312 C -2 380 16 424 52 424 C 88 424 106 392 128 350 C 146 316 170 302 208 302 L 300 302"));
    static readonly (float X, float Y)[] ProGrip = Curve("M 41 90 C 22 156 6 236 2 312 C -2 380 16 424 52 424 C 88 424 106 392 128 350 C 134 338 140 330 148 323 C 104 300 76 262 62 214 C 50 172 44 130 41 90 Z");
    static readonly (float X, float Y)[] ProBumper = Curve("M 36 92 C 44 32 86 -8 148 -20 C 178 -24 208 -22 228 -16 C 241 -10 240 12 230 28 L 120 60 Z");
    static readonly (float X, float Y)[] ProTrigger = Curve("M 68 30 C 72 -14 102 -46 148 -46 C 182 -46 202 -32 206 0 L 160 30 Z");

    void PaintController(Graphics g, float x, float y, float w, bool cube, string focus, bool beat, Func<string, bool> down, (int X, int Y) left, (int X, int Y) right)
    {
        float u = w / 600, glow = beat ? .5f + .5f * MathF.Sin((float)(Now % 100) * 6) : 1; y += PadAbove * u;
        Color ink = Color.FromArgb(255, 17, 21, 26), shell = Color.FromArgb(255, 58, 67, 77), pale = Color.FromArgb(255, 214, 220, 227), grey = Color.FromArgb(255, 150, 160, 170), black = Color.FromArgb(255, 42, 48, 56);
        Color lamp = Vivid(PageColor()), yellow = Color.FromArgb(255, 255, 208, 40);
        Color Lit(Color c, float k) => ArtworkTheme.Mix(c, Color.White, k);
        Color Dim(Color c, float k) => ArtworkTheme.Mix(c, Color.Black, k);
        // (a part's state in steps, so that every look of it can be kept as a picture)
        (int Down, int Asked) State(string b) => ((int)MathF.Round(Glide("pad:" + b, down(b) ? 1 : 0, 45) * 4), b == focus ? beat ? 1 + (int)MathF.Round(glow * 4) : 5 : 0);
        Color Tone(string b, Color off) { var (d, a) = State(b); return ArtworkTheme.Mix(a > 0 ? ArtworkTheme.Mix(Lit(yellow, .65f), yellow, a / 5f) : off, lamp, d / 4f); }
        Color Letter(string b, Color off) => State(b).Down > 2 ? Color.White : State(b).Asked > 0 ? OptInk : off;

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
            Color c = Tone(b, off); Fill(d, ox, oy, at, Lit(c, .16f), Dim(c, .22f), 4); Rim(d, ox, oy, at, 9, .5f, .1f);
            Say(d, ox, oy, text, lx, ly, px, Letter(b, off.GetBrightness() > .5f && b != "ZR" ? OptInk : Color.White));
        }
        void Well(Graphics d, float ox, float oy, float cx, float cy, float r)
        {
            Disc(d, ox, oy, cx, cy, r + 5, Dim(shell, .5f), Lit(shell, .24f)); Disc(d, ox, oy, cx, cy, r + 1, ink, ink); Disc(d, ox, oy, cx, cy, r - 2, Color.FromArgb(255, 10, 13, 16), Color.FromArgb(255, 34, 40, 47));
        }
        (float X, float Y)[] Cross(float cx, float cy, float a, float z) => [(cx - z, cy - a), (cx + z, cy - a), (cx + z, cy - z), (cx + a, cy - z), (cx + a, cy + z), (cx + z, cy + z), (cx + z, cy + a), (cx - z, cy + a), (cx - z, cy + z), (cx - a, cy + z), (cx - a, cy - z), (cx - z, cy - z)];
        string[] behind = cube ? ["L", "R", "ZR"] : ["L", "R", "ZL", "ZR"];
        float above = 64 * u;
        Still(g, $"padbody:{cube}:{string.Join(' ', behind.Select(State))}", x, y - above, w, above + 460 * u, 22 * u, (d, l, t) =>
        {
            t += above; var body = cube ? CubeBody : ProBody;
            // (its shadow on the page)
            for (int i = 6; i > 0; i--) using (var path = PolyPath(body.Select(p => (l + p.X * u, t + (p.Y + 9) * u)).ToArray())) using (var pen = new Pen(ArtworkTheme.Fade(Color.Black, .035f), i * 5 * u) { LineJoin = LineJoin.Round }) d.DrawPath(pen, path);
            if (cube)
            {
                Behind(d, l, t, "L", CubeTrigger, grey, 112, -10, 28, "L"); Behind(d, l, t, "R", Mirrored(CubeTrigger), grey, 482, -28, 19, "R");
                Behind(d, l, t, "ZR", CubeZ, Color.FromArgb(255, 92, 84, 190), 474, 1, 20, "Z");
            }
            else
            {
                Behind(d, l, t, "ZL", ProTrigger, black, 144, -34, 17, "ZL"); Behind(d, l, t, "ZR", Mirrored(ProTrigger), black, 456, -34, 17, "ZR");
                Behind(d, l, t, "L", ProBumper, Lit(shell, .1f), 144, -6, 19, "L"); Behind(d, l, t, "R", Mirrored(ProBumper), Lit(shell, .1f), 456, -6, 19, "R");
            }
            Fill(d, l, t, body, Lit(shell, .12f), Dim(shell, .38f), 4.5f);
            if (cube)
            {
                Rim(d, l, t, body, 14, .5f, .5f);
                foreach (var plate in new[] { CubePlate, Mirrored(CubePlate) })
                {   // (the raised round ends)
                    using (var path = PolyPath(plate.Select(p => (l + p.X * u, t + (p.Y + 2) * u)).ToArray())) using (var pen = new Pen(ArtworkTheme.Fade(Color.Black, .38f), 5 * u)) d.DrawPath(pen, path);
                    Fill(d, l, t, plate, Lit(shell, .2f), Dim(shell, .12f), 0); Rim(d, l, t, plate, 5, .55f, .2f);
                }
                // (the eight-sided gates of the sticks)
                foreach (var (cx, cy, r) in new[] { (121f, 148f, 53f), (399, 284, 45) })
                {
                    var gate = ArcLine(cx, cy, r + 5, 22.5f, 360, 8); Fill(d, l, t, gate, Dim(shell, .5f), Lit(shell, .32f), 0);
                    Fill(d, l, t, ArcLine(cx, cy, r, 22.5f, 360, 8), Color.FromArgb(255, 10, 13, 16), Color.FromArgb(255, 36, 42, 50), 0);
                }
                Disc(d, l, t, 201, 284, 48, Dim(shell, .34f), Dim(shell, .02f));
                Fill(d, l, t, Cross(201, 286, 37, 13), ink, ink, 4); Fill(d, l, t, Cross(201, 284, 37, 13), Lit(grey, .25f), Dim(grey, .15f), 0); Rim(d, l, t, Cross(201, 284, 37, 13), 4, .7f, .3f);
                DrawMark(d, "vanilla", (px, py) => new(l + (300 + (px - 24) * .62f) * u, t + (74 + (py - 24) * .62f) * u), Lit(shell, .34f));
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
            Still(g, $"padbutton:{cube}:{b}:{State(b)}", x + (cx - m) * u, y + (cy - m) * u, 2 * m * u, 2 * m * u, 2 * u, (d, l, t) =>
            {
                Color c = Tone(b, off); l += m * u; t += m * u;
                for (int i = 4; i > 0 && dn > 0; i--) Disc(d, l, t, 0, 0, r + 4 + i * 2.4f, ArtworkTheme.Fade(Lit(lamp, .35f), .13f * dn / 4), ArtworkTheme.Fade(Lit(lamp, .35f), .13f * dn / 4));
                Disc(d, l, t, 0, 1.5f, r + 4.5f, ink, ink); Disc(d, l, t, 0, 0, r, Lit(c, .34f), Dim(c, .26f)); Disc(d, l, t, 0, 0, r - 3, Lit(c, .1f), Dim(c, .06f));
                if (text != "") Say(d, l, t, text, 0, 0, px, Letter(b, letter));
            });
        }
        void Bean(string b, float from, Color off, float lx, float ly)
        {
            const float cx = 479, cy = 148, r = 60, wide = 28, sweep = 62; var (dn, _) = State(b);
            (float X, float Y) End(float a) => (cx + r * MathF.Cos(a * MathF.PI / 180), cy + r * MathF.Sin(a * MathF.PI / 180));
            (float X, float Y)[] Shape(float w) { var (p, q) = (End(from), End(from + sweep)); return [.. ArcLine(cx, cy, r + w / 2, from, sweep, 20), .. ArcLine(q.X, q.Y, w / 2, from + sweep, 180, 14), .. ArcLine(cx, cy, r - w / 2, from + sweep, -sweep, 20), .. ArcLine(p.X, p.Y, w / 2, from + 180, 180, 14)]; }
            Still(g, $"padbean:{b}:{State(b)}", x + (cx - 100) * u, y + (cy - 100) * u, 200 * u, 200 * u, 2 * u, (d, l, t) =>
            {
                l -= (cx - 100) * u; t -= (cy - 100) * u; Color c = Tone(b, off);
                for (int i = 4; i > 0 && dn > 0; i--) { var k = ArtworkTheme.Fade(Lit(lamp, .35f), .13f * dn / 4); Fill(d, l, t, Shape(wide + 8 + i * 4.8f), k, k, 0); }
                Fill(d, l, t, Shape(wide + 9), ink, ink, 0); Fill(d, l, t, Shape(wide), Lit(c, .34f), Dim(c, .26f), 0); Fill(d, l, t, Shape(wide - 6), Lit(c, .1f), Dim(c, .06f), 0);
                Say(d, l, t, b, lx, ly, 22, Letter(b, OptInk));
            });
        }
        void Stick(string b, float cx, float cy, float r, float reach, (int X, int Y) at, Color cap, string letter)
        {
            float dx = (float)Math.Clamp(at.X / 32767.0, -1, 1), dy = (float)Math.Clamp(at.Y / 32767.0, -1, 1), far = MathF.Sqrt(dx * dx + dy * dy); if (far > 1) (dx, dy) = (dx / far, dy / far);
            var state = cube ? (0, 0) : State(b); float m = r + 12;
            // (the neck under it, then the cap, further along)
            Disc(g, x, y, cx + dx * reach * .45f, cy + dy * reach * .45f, r * .72f, A(Color.FromArgb(255, 20, 24, 29)), A(Color.FromArgb(255, 20, 24, 29)));
            Still(g, $"padstick:{cube}:{b}:{state}", x + (cx + dx * reach - m) * u, y + (cy + dy * reach - m) * u, 2 * m * u, 2 * m * u, 2 * u, (d, l, t) =>
            {
                Color c = cube ? cap : Tone(b, cap); l += m * u; t += m * u;
                for (int i = 4; i > 0; i--) Disc(d, l, t, 0, 4, r + 2 + i * 1.8f, ArtworkTheme.Fade(Color.Black, .14f), ArtworkTheme.Fade(Color.Black, .14f));
                Disc(d, l, t, 0, 0, r + 2.5f, ink, ink); Disc(d, l, t, 0, 0, r, Lit(c, .38f), Dim(c, .34f));
                // (hollow in the middle: the light is the other way round)
                Disc(d, l, t, 0, 0, r * .8f, Dim(c, .3f), Lit(c, .16f)); Disc(d, l, t, 0, 0, r * .72f, Dim(c, .06f), Lit(c, .1f));
                if (cube && letter == "") foreach (float k in new[] { .54f, .32f }) { using var pen = new Pen(Dim(c, .3f), 2.4f * u); d.DrawEllipse(pen, l - r * k * u, t - r * k * u, 2 * r * k * u, 2 * r * k * u); }
                if (letter != "") Say(d, l, t, letter, 0, 0, r * .95f, OptInk);
            });
        }
        void Arms(float cx, float cy, float a, float z, Color off)
        {
            foreach (var (b, dx, dy) in new[] { ("UP", 0f, -1f), ("DOWN", 0, 1), ("LEFT", -1, 0), ("RIGHT", 1, 0) })
            {
                float m = (a + z) / 2, half = (a - z) / 2, px = cx + dx * m, py = cy + dy * m, hx = dx != 0 ? half : z, hy = dy != 0 ? half : z;
                if (State(b) is not (0, 0)) using (var br = new SolidBrush(A(Tone(b, off)))) using (var p = ArtworkTheme.RoundRect(x + (px - hx) * u, y + (py - hy) * u, 2 * hx * u, 2 * hy * u, 3 * u)) g.FillPath(br, p);
                float k = z * .5f;
                Poly(g, Letter(b, off.GetBrightness() > .5f ? Dim(off, .45f) : Lit(off, .4f)), new[] { (px + dx * k, py + dy * k), (px - dx * k * .5f - dy * k, py - dy * k * .5f - dx * k), (px - dx * k * .5f + dy * k, py - dy * k * .5f + dx * k) }.Select(p => (x + p.Item1 * u, y + p.Item2 * u)).ToArray());
            }
        }
        if (cube)
        {
            Stick("LSTICK", 121, 148, 36, 15, left, grey, ""); Stick("RSTICK", 399, 284, 27, 15, right, Color.FromArgb(255, 250, 198, 40), "C");
            Arms(201, 284, 37, 13, grey);
            Button("PLUS", 300, 148, 13, grey, OptInk, 0, "");
            Button("A", 479, 148, 37, Color.FromArgb(255, 24, 176, 140), Color.White, 42, "A"); Button("B", 411, 187, 22, Color.FromArgb(255, 226, 48, 58), Color.White, 25, "B");
            Bean("X", -30, pale, 540, 148); Bean("Y", -126, pale, 474.7f, 87.2f);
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
