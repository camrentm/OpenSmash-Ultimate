// SPDX-License-Identifier: GPL-3.0-or-later
// The game's fighters, stage and items in one frame of a recorded match, painted by the processor: straight from the side, in
// the same scale as the hitboxes that lie over them, with four samples to a point for smooth edges. Without the graphics card,
// so that it is the same on every PC and beside a running game. What is painted comes from ReplayModels.cs (OpenSmash.Core).
using System.Numerics;
using System.Runtime.CompilerServices;
using System.Runtime.Intrinsics;
using OpenSmash.Core.Arena;
using SkiaSharp;
namespace OpenSmash.Visuals;

/// <summary>a picture in all its sizes, each half of the one before, so that a small fighter does not flicker</summary>
sealed class ModelTexture
{
    public readonly List<(int W, int H, uint[] Points)> Sizes = []; public readonly bool SeenThrough;

    public static ModelTexture? Read(string file)
    {
        if (!File.Exists(file)) return null;
        using var read = SKBitmap.Decode(file); return read == null ? null : new(read);
    }
    public ModelTexture(SKBitmap from)
    {
        // (not premultiplied: a cut-out's edge keeps its colour)
        int w = from.Width, h = from.Height; var points = new uint[w * h];
        for (int y = 0; y < h; y++) for (int x = 0; x < w; x++) { uint c = (uint)from.GetPixel(x, y); points[y * w + x] = c; SeenThrough |= c >> 24 < 250; }
        Sizes.Add((w, h, points));
        while (w > 1 || h > 1)
        {
            int nw = Math.Max(1, w / 2), nh = Math.Max(1, h / 2); var next = new uint[nw * nh];
            for (int y = 0; y < nh; y++)
                for (int x = 0; x < nw; x++)
                {
                    int x1 = Math.Min(w - 1, x * 2 + 1), y1 = Math.Min(h - 1, y * 2 + 1); uint a = points[y * 2 * w + x * 2], b = points[y * 2 * w + x1], c = points[y1 * w + x * 2], d = points[y1 * w + x1], all = 0;
                    for (int s = 0; s < 32; s += 8) all |= (((a >> s) & 255) + ((b >> s) & 255) + ((c >> s) & 255) + ((d >> s) & 255) + 2) / 4 << s;
                    next[y * nw + x] = all;
                }
            (w, h, points) = (nw, nh, next); Sizes.Add((w, h, points));
        }
    }

    /// <summary>the colour at u, v between its four nearest points; once: nothing outside of the picture, else it goes on and on</summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static uint At(uint[] points, int w, int h, float u, float v, bool once)
    {
        if (once) { if (u < 0 || v < 0 || u > 1 || v > 1) return 0; } else { u -= MathF.Floor(u); v -= MathF.Floor(v); }
        int fx = (int)(u * w * 256) - 128, fy = (int)(v * h * 256) - 128, x = fx >> 8, y = fy >> 8; uint tx = (uint)(fx & 255), ty = (uint)(fy & 255); int x1 = x + 1, y1 = y + 1;
        if (once) { x = Math.Clamp(x, 0, w - 1); y = Math.Clamp(y, 0, h - 1); x1 = Math.Clamp(x1, 0, w - 1); y1 = Math.Clamp(y1, 0, h - 1); }
        else { if (x < 0) x += w; else if (x >= w) x -= w; if (y < 0) y += h; else if (y >= h) y -= h; if (x1 >= w) x1 -= w; if (y1 >= h) y1 -= h; }
        return Mix(Mix(points[y * w + x], points[y * w + x1], tx), Mix(points[y1 * w + x], points[y1 * w + x1], tx), ty);
    }
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static uint Mix(uint a, uint b, uint t)
    {
        uint n = 256 - t;
        return (((a & 0xff00ff) * n + (b & 0xff00ff) * t) >> 8 & 0xff00ff) | (((a >> 8 & 0xff00ff) * n + (b >> 8 & 0xff00ff) * t) & 0xff00ff00);
    }
}

sealed class ReplayScene
{
    struct Corner { public float X, Y, Z, U, V, Light, Back; }
    // (one mesh as it stands in this frame)
    sealed class Piece { public ModelMesh Of = null!; public ModelTexture? Texture; public Corner[] Corners = []; public Matrix4x4[]? Skin; public Matrix4x4 Place; public Vector4 Eye; }

    readonly ReplayModels _models; readonly Dictionary<(string, int), ModelTexture?> _textures = [];
    readonly List<Piece> _pieces = [], _spare = []; readonly HashSet<uint> _objects = []; readonly bool[] _fighters; readonly HashSet<int> _others = [];
    static readonly Vector3 Sun = Vector3.Normalize(new(.35f, .6f, .75f)), Sky = Vector3.Normalize(new(-.5f, -.2f, .6f));
    static readonly ParallelOptions Hands = new() { MaxDegreeOfParallelism = Math.Clamp(Environment.ProcessorCount - 1, 1, 6) };

    /// <summary>reads the pictures too: not on the window's thread</summary>
    public ReplayScene(ReplayModels models)
    {
        _models = models; _fighters = new bool[models.Fighters.Length];
        foreach (var m in models.Fighters.Concat(models.Others.Values).Concat(models.Objects.Values).Select(a => a?.Model).Append(models.Stage?.Model).OfType<ReplayModel>().Distinct())
            for (int i = 0; i < m.Textures; i++) _textures.TryAdd((m.Folder, i), null);
        var read = new System.Collections.Concurrent.ConcurrentDictionary<(string, int), ModelTexture?>();
        Parallel.ForEach(_textures.Keys, Hands, k => read[k] = ModelTexture.Read(Path.Combine(k.Item1, "tex" + k.Item2 + ".png")));
        foreach (var (k, t) in read) _textures[k] = t;
    }

    public bool StageShown => _models.Stage != null;
    /// <summary>whether a model stood there in the frame that was painted last; without one (a motion the game has no animation for) the plain figure is drawn</summary>
    public bool Shown(int player) => player < _fighters.Length && _fighters[player];
    public bool OtherShown(int slot) => _others.Contains(slot);
    public bool ObjectShown(uint id) => _objects.Contains(id);

    Piece Next(ModelMesh mesh, string folder)
    {
        Piece p; if (_spare.Count > 0) { p = _spare[^1]; _spare.RemoveAt(_spare.Count - 1); } else p = new();
        p.Of = mesh; p.Texture = _textures.GetValueOrDefault((folder, mesh.Texture)); p.Skin = null; p.Eye = new(1, 1, 0, 0);
        if (p.Corners.Length < mesh.Points.Length) p.Corners = new Corner[mesh.Points.Length]; _pieces.Add(p); return p;
    }

    bool Stand(ReplayActor actor, ReplayMotion? motion, float frame, float x, float y, int facing, float scale)
    {
        var skin = new Matrix4x4[actor.Model.Parent.Length]; actor.Pose(motion, frame, skin); float k = actor.Scale * scale, lr = facing < 0 ? -1 : 1; bool any = false;
        // (seen from the side: a model's front, +z, is where it faces)
        var place = new Matrix4x4(0, 0, -k * lr, 0, 0, k, 0, 0, k * lr, 0, 0, 0, x, y, 0, 1);
        foreach (var mesh in actor.Model.Meshes)
        {
            if (!ReplayActor.Shows(actor.Model, mesh, motion, frame)) continue; any = true;
            var p = Next(mesh, actor.Model.Folder); p.Skin = skin; p.Place = place;
            if (mesh.Eye && motion != null && motion.Eyes.TryGetValue(mesh.Material, out var eye) && eye.Length > 0) { var e = ReplayMotion.At(eye, frame); p.Eye = new(Math.Abs(e.X) < 1e-3f ? 1 : e.X, Math.Abs(e.Y) < 1e-3f ? 1 : e.Y, e.Z, e.W); }
        }
        return any;
    }

    /// <summary>one frame into to, w * h points (premultiplied BGRA, seen through where nothing is): (x, y) of the game lies at
    /// (left + x * k, top - y * k)</summary>
    public void Paint(ReplayFile r, ReplayFrame fr, uint[] to, int w, int h, float k, float left, float top)
    {
        _spare.AddRange(_pieces); _pieces.Clear(); _objects.Clear(); _others.Clear(); Array.Clear(_fighters);
        if (_models.Stage is { } stage)
        {
            var at = stage.Places(r, fr);
            for (int i = 0; i < at.Length; i++) if (at[i] is { } a) Next(stage.Model.Meshes[i], stage.Model.Folder).Place = Matrix4x4.CreateTranslation(a.X, a.Y, 0);
        }
        for (int i = 0; i < _fighters.Length && i < fr.Main.Length; i++)
            if (_models.Fighters[i] is { } a && fr.Main[i] is { } b && a.Motion(b.Motion) is { } m) _fighters[i] = Stand(a, m, b.MotionFrame, b.X, b.Y, b.Facing, 1);
        if (fr.Others != null)
            foreach (var (_, b) in fr.Others) if (_models.Others.GetValueOrDefault(b.Slot) is { } a && a.Motion(b.Motion) is { } m && Stand(a, m, b.MotionFrame, b.X, b.Y, b.Facing, 1)) _others.Add(b.Slot);
        foreach (var o in fr.Objects)
            if (_models.Objects.GetValueOrDefault((o.Category, o.Kind)) is { } a && Stand(a, a.Motion(o.Motion), o.MotionFrame, o.X, o.Y, o.Facing, o.Scale > 0 ? o.Scale : 1)) _objects.Add(o.Id);
        Parallel.ForEach(_pieces, Hands, p => Turn(p, k, left, top));
        Fill(to, w, h);
    }

    // Every corner to its place in the picture, and the light on it. What lies behind the fighters is a little higher, what lies
    // before them lower, as from a camera above the stage; at the fighters' own depth nothing moves, so the hitboxes still fit.
    const float Lean = .16f;
    static void Turn(Piece p, float k, float left, float top)
    {
        var mesh = p.Of; var to = p.Corners; bool bones = p.Skin != null;
        for (int i = 0; i < mesh.Points.Length; i++)
        {
            Vector4 at = new(mesh.Points[i], 1), way = new(mesh.Normals[i], 0);
            if (bones)
            {
                Vector4 a = default, n = default;
                for (int j = i * 4; j < i * 4 + 4; j++)
                {
                    float weight = mesh.Weights[j]; if (weight <= 0) continue; ref var m = ref p.Skin![mesh.Bones[j]];
                    a += weight * Vector4.Transform(at, m); n += weight * Vector4.Transform(way, m);
                }
                (at, way) = (a, n); at.W = 1; way.W = 0;
            }
            at = Vector4.Transform(at, p.Place); way = Vector4.Transform(way, p.Place);
            var normal = new Vector3(way.X, way.Y, way.Z); float far = normal.Length(); if (far > 0) normal /= far;
            float sun = Vector3.Dot(normal, Sun), sky = Vector3.Dot(normal, Sky);
            to[i] = new() { X = left + at.X * k, Y = top - (at.Y - Lean * at.Z) * k, Z = at.Z, U = mesh.Uv[i].X * p.Eye.X + p.Eye.Z, V = mesh.Uv[i].Y * p.Eye.Y + p.Eye.W,
                Light = Math.Min(1, .59f + .54f * Math.Max(0, sun) + .19f * Math.Max(0, sky)), Back = Math.Min(1, .59f + .54f * Math.Max(0, -sun) + .19f * Math.Max(0, -sky)) };
        }
    }

    // ---- the triangles, in strips of 32 rows that fit a core's own memory
    const int Rows = 32;
    (int Piece, int At)[] _order = []; int[] _starts = [];
    sealed class Strip { public Vector128<float>[] Deep = []; public Vector128<uint>[] Ink = []; }
    readonly System.Collections.Concurrent.ConcurrentBag<Strip> _strips = [];

    void Fill(uint[] to, int w, int h)
    {
        int strips = (h + Rows - 1) / Rows; if (_starts.Length < strips + 1) _starts = new int[strips + 1]; Array.Clear(_starts);
        // (counted, then written down: every strip's triangles in their order)
        for (int pass = 0; pass < 2; pass++)
        {
            for (int p = 0; p < _pieces.Count; p++)
            {
                var c = _pieces[p].Corners; var index = _pieces[p].Of.Index;
                for (int i = 0; i + 2 < index.Length; i += 3)
                {
                    ref Corner a = ref c[index[i]], b = ref c[index[i + 1]], d = ref c[index[i + 2]];
                    float low = Math.Min(a.Y, Math.Min(b.Y, d.Y)), high = Math.Max(a.Y, Math.Max(b.Y, d.Y));
                    if (!(high > 0 && low < h) || Math.Max(a.X, Math.Max(b.X, d.X)) <= 0 || Math.Min(a.X, Math.Min(b.X, d.X)) >= w) continue;
                    for (int s = Math.Max(0, (int)low / Rows), last = Math.Min(strips - 1, (int)high / Rows); s <= last; s++) if (pass == 0) _starts[s + 1]++; else _order[_starts[s]++] = (p, i);
                }
            }
            if (pass == 0) { for (int s = 0; s < strips; s++) _starts[s + 1] += _starts[s]; if (_order.Length < _starts[strips]) _order = new (int, int)[_starts[strips] * 5 / 4]; }
        }
        // (writing moved each start to the next one's)
        Parallel.For(0, strips, Hands, s =>
        {
            if (!_strips.TryTake(out var strip)) strip = new();
            int size = w * Rows, y0 = s * Rows, y1 = Math.Min(h, y0 + Rows), from = s == 0 ? 0 : _starts[s - 1], end = _starts[s];
            if (from == end) { Array.Clear(to, y0 * w, (y1 - y0) * w); _strips.Add(strip); return; }
            if (strip.Deep.Length < size) (strip.Deep, strip.Ink) = (new Vector128<float>[size], new Vector128<uint>[size]);
            // (only as wide as there is something in it)
            float least = w, most = 0;
            for (int i = from; i < end; i++) { var (p, at) = _order[i]; var index = _pieces[p].Of.Index; for (int j = 0; j < 3; j++) { float x = _pieces[p].Corners[index[at + j]].X; if (x < least) least = x; if (x > most) most = x; } }
            int x0 = Math.Clamp((int)least, 0, w - 1), x1 = Math.Clamp((int)most, x0, w - 1), wide = x1 - x0 + 1;
            for (int y = 0; y < y1 - y0; y++) { Array.Fill(strip.Deep, Vector128.Create(float.MinValue), y * w + x0, wide); Array.Clear(strip.Ink, y * w + x0, wide); }
            for (int i = from; i < end; i++) { var (p, at) = _order[i]; Triangle(_pieces[p], at, strip, w, y0, y1); }
            for (int y = y0; y < y1; y++)
            {
                Array.Clear(to, y * w, x0); Array.Clear(to, y * w + x1 + 1, w - x1 - 1);
                for (int x = x0; x <= x1; x++)
                {
                    var ink = strip.Ink[(y - y0) * w + x]; uint one = ink.ToScalar();
                    if (Vector128.EqualsAll(ink, Vector128.Create(one))) { to[y * w + x] = one; continue; }
                    // (the samples are premultiplied, and so is what lies between them)
                    var even = ink & Vector128.Create(0xff00ffu); var odd = Vector128.ShiftRightLogical(ink, 8) & Vector128.Create(0xff00ffu);
                    uint a = Vector128.Sum(even) + 0x20002, b = Vector128.Sum(odd) + 0x20002; to[y * w + x] = (a >> 2 & 0xff00ff) | (b << 6 & 0xff00ff00);
                }
            }
            _strips.Add(strip);
        });
    }

    // (where in a point its four samples lie)
    static readonly Vector128<float> SampleX = Vector128.Create(-.125f, .375f, -.375f, .125f), SampleY = Vector128.Create(-.375f, -.125f, .125f, .375f);

    static void Triangle(Piece p, int at, Strip strip, int w, int y0, int y1)
    {
        var index = p.Of.Index; Corner a = p.Corners[index[at]], b = p.Corners[index[at + 1]], c = p.Corners[index[at + 2]];
        float area = (b.X - a.X) * (c.Y - a.Y) - (b.Y - a.Y) * (c.X - a.X); if (!(Math.Abs(area) > 1e-6f)) return;   // (also what is no number)
        bool back = area > 0; bool layer = p.Of.Layer; if (back && layer) return;
        int top = Math.Max(y0, (int)MathF.Floor(Math.Min(a.Y, Math.Min(b.Y, c.Y)))), bottom = Math.Min(y1 - 1, (int)MathF.Floor(Math.Max(a.Y, Math.Max(b.Y, c.Y))));
        int left = Math.Max(0, (int)MathF.Floor(Math.Min(a.X, Math.Min(b.X, c.X)))), right = Math.Min(w - 1, (int)MathF.Floor(Math.Max(a.X, Math.Max(b.X, c.X)))); if (top > bottom || left > right) return;
        // how much of b and of c there is in a point, and how that changes from one to the next
        float over = 1 / area, bx = (c.Y - a.Y) * over, by = -(c.X - a.X) * over, cx = -(b.Y - a.Y) * over, cy = (b.X - a.X) * over;
        float zb = b.Z - a.Z, zc = c.Z - a.Z, ub = b.U - a.U, uc = c.U - a.U, vb = b.V - a.V, vc = c.V - a.V, la = back ? a.Back : a.Light, lb = (back ? b.Back : b.Light) - la, lc = (back ? c.Back : c.Light) - la;
        uint[]? points = null; int tw = 0, th = 0; bool through = false;
        if (p.Texture is { } picture)
        {
            var full = picture.Sizes[0]; float ux = (ub * bx + uc * cx) * full.W, uy = (ub * by + uc * cy) * full.W, vx = (vb * bx + vc * cx) * full.H, vy = (vb * by + vc * cy) * full.H, most = Math.Max(ux * ux + vx * vx, uy * uy + vy * vy);
            int size = most > 1 && float.IsFinite(most) ? Math.Min(picture.Sizes.Count - 1, (int)(.5f * MathF.Log2(most) + .35f)) : 0; (tw, th, points) = picture.Sizes[size]; through = picture.SeenThrough;
        }
        var bs = SampleX * bx + SampleY * by; var cs = SampleX * cx + SampleY * cy; var zs = bs * zb + cs * zc; var one = Vector128<float>.One; var none = Vector128<float>.Zero; float dz = bx * zb + cx * zc;
        // (each edge's own reach, for where a row begins and ends)
        float bPad = .375f * (Math.Abs(bx) + Math.Abs(by)), cPad = .375f * (Math.Abs(cx) + Math.Abs(cy)), sx = bx + cx, sPad = bPad + cPad;
        for (int y = top; y <= bottom; y++)
        {
            float py = y + .5f - a.Y, b0 = by * py - bx * (a.X - .5f), c0 = cy * py - cx * (a.X - .5f), from = left, to = right;
            void Edge(float start, float step) { if (step > 1e-12f) from = Math.Max(from, -start / step); else if (step < -1e-12f) to = Math.Min(to, -start / step); else if (start < 0) to = -1; }
            Edge(b0 + bPad, bx); Edge(c0 + cPad, cx); Edge(1 - b0 - c0 + sPad, -sx);
            int x = (int)from, end = Math.Min(right, (int)to); if (x < left) x = left;
            int row = (y - y0) * w; ref var deep = ref strip.Deep[row]; ref var inks = ref strip.Ink[row];
            for (; x <= end; x++)
            {
                float pb = b0 + bx * x, pc = c0 + cx * x; var vb4 = Vector128.Create(pb) + bs; var vc4 = Vector128.Create(pc) + cs;
                var inside = Vector128.GreaterThanOrEqual(vb4, none) & Vector128.GreaterThanOrEqual(vc4, none) & Vector128.LessThanOrEqual(vb4 + vc4, one); if (inside == none) continue;
                float z = a.Z + pb * zb + pc * zc; var z4 = Vector128.Create(z) + zs; ref var was = ref Unsafe.Add(ref deep, x);
                inside &= Vector128.GreaterThan(z4, was); if (inside.AsUInt32() == Vector128<uint>.Zero) continue;
                uint colour = points == null ? 0xffb0b0b0 : ModelTexture.At(points, tw, th, a.U + pb * ub + pc * uc, a.V + pb * vb + pc * vc, layer);
                uint alpha = colour >> 24; if (through || layer) { if (alpha < 8) continue; } else alpha = 255;
                uint light = (uint)Math.Clamp((la + pb * lb + pc * lc) * 256, 0, 256);
                if (alpha < 250)
                {
                    uint seen = light * (alpha + (alpha >> 7)) >> 8, left4 = 256 - (alpha + (alpha >> 7)); uint add = Dim(colour, seen) & 0xffffff | alpha << 24; ref var under = ref Unsafe.Add(ref inks, x);
                    var even = (under & Vector128.Create(0xff00ffu)) * Vector128.Create(left4); var odd = (Vector128.ShiftRightLogical(under, 8) & Vector128.Create(0xff00ffu)) * Vector128.Create(left4);
                    var mixed = (Vector128.ShiftRightLogical(even, 8) & Vector128.Create(0xff00ffu) | odd & Vector128.Create(0xff00ff00u)) + Vector128.Create(add);
                    under = Vector128.ConditionalSelect(inside.AsUInt32(), mixed, under); if (alpha >= 128) was = Vector128.ConditionalSelect(inside, z4, was); continue;
                }
                was = Vector128.ConditionalSelect(inside, z4, was); ref var ink = ref Unsafe.Add(ref inks, x); ink = Vector128.ConditionalSelect(inside.AsUInt32(), Vector128.Create(Dim(colour, light) | 0xff000000), ink);
            }
        }
    }
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    static uint Dim(uint c, uint light) => ((c & 0xff00ff) * light >> 8 & 0xff00ff) | ((c & 0xff00) * light >> 8 & 0xff00);
}
