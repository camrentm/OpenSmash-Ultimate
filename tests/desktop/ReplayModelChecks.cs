using System.Diagnostics;
using System.Runtime.InteropServices;
using OpenSmash.Core.Arena;
using OpenSmash.Visuals;
using SkiaSharp;

// By hand, with the models SSBU Arena's tool made from one's own game (they are never part of the tests):
//   --replay-match <file.ssbv> <fighter> <fighter> <stage>     a made-up match between any two fighters, for that tool
//   --replay-models <install> <file.ssbv> <folder for pictures>  what the viewer paints of it, and how long that takes
static class ReplayModelChecks
{
    public static void Match(string[] a) => Console.WriteLine(ReplaySample.Write(a[0], new() { Name = "One", Fighter = a[1] }, new() { Name = "Two", Fighter = a[2] }, new DateTime(2026, 3, 14, 20, 0, 0), most: 1500, stage: a[3]) + " frames");

    public static void Paint(string[] a)
    {
        var (models, why) = Task.Run(() => ReplayModels.Load(a[0], a[1], () => Console.WriteLine("made by the tool"), default)).Result; Console.WriteLine(why ?? "read"); if (models == null) return;
        var t = Stopwatch.StartNew(); var scene = new ReplayScene(models); var r = ReplayFile.Read(a[1]); Console.WriteLine($"pictures {t.ElapsedMilliseconds} ms");
        foreach (var (name, m) in models.Fighters.Select((f, i) => ("fighter " + i, f?.Model)).Append(("stage", models.Stage?.Model))) if (m != null) Console.WriteLine($"{name}: {m.Meshes.Count} meshes, {m.Meshes.Sum(q => q.Points.Length)} points, {m.Meshes.Sum(q => q.Index.Length) / 3} triangles, {m.Textures} pictures, {m.Parent.Length} bones");
        Directory.CreateDirectory(a[2]); int w = 1440, h = 640; var ink = new uint[w * h]; int n = r.Frames.Count;
        for (int i = 0; i < 8; i++) Save(Path.Combine(a[2], $"whole{i}.png"), r.Frames[n * i / 8], 6, 0, 24);
        // (close to each fighter in turn)
        for (int i = 0; i < 12; i++) { var fr = r.Frames[n * i / 12]; if (fr.Of(i % 2) is { } b) Save(Path.Combine(a[2], $"near{i}-{(scene.Shown(i % 2) ? "" : "figure")}.png"), fr, 24, b.X, b.Y + 8); }
        foreach (var (ww, hh) in new[] { (1440, 640), (1920, 853) })
        {
            ink = new uint[ww * hh]; t.Restart(); var each = new List<double>(); double was = 0; for (int i = 0; i < Math.Min(600, n); i++) { scene.Paint(r, r.Frames[i], ink, ww, hh, ww / 240f, ww / 2f, hh * .7f); each.Add(t.Elapsed.TotalMilliseconds - was); was = t.Elapsed.TotalMilliseconds; }
            each.Sort(); Console.WriteLine($"{ww}x{hh}: {each.Average():0.0} ms a frame, one in twenty over {each[each.Count * 19 / 20]:0.0} ms, {Environment.ProcessorCount} cores");
        }
        void Save(string file, ReplayFrame fr, float k, float x, float y)
        {
            scene.Paint(r, fr, ink, w, h, k, w / 2f - x * k, h / 2f + y * k); using var picture = new SKBitmap(new SKImageInfo(w, h, SKColorType.Bgra8888, SKAlphaType.Premul));
            using (var canvas = new SKCanvas(picture)) { canvas.Clear(new SKColor(0xfff6dde4)); using var on = SKImage.FromPixelCopy(picture.Info, MemoryMarshal.AsBytes(ink.AsSpan())); canvas.DrawImage(on, 0, 0); }
            using var to = File.Create(file); picture.Encode(to, SKEncodedImageFormat.Png, 90);
        }
    }
}
