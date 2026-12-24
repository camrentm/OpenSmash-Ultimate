using System.Reflection;
using Avalonia.Headless;
using Avalonia.Threading;
using OpenSmash;
using OpenSmash.Core;
using OpenSmash.Visuals;
using SkiaSharp;

// A frame that is written down for the graphics card (Visuals/WindowFrame.cs) shows what the processor paints.
static class WindowFrameChecks
{
    static void Check(bool ok, string what) { if (!ok) throw new Exception("FAIL " + what); Console.WriteLine("PASS " + what); }

    public static void Run(string root)
    {
        string home = Path.Combine(root, "windowframe");
        foreach (string folder in new[] { "runtime", "tools", "mods" }) Directory.CreateDirectory(Path.Combine(home, folder));
        File.WriteAllText(Path.Combine(home, "tools", "os_mods.py"), "");
        var project = new Project(home, Project.CurrentPlatform);
        Directory.CreateDirectory(Path.GetDirectoryName(project.GameExecutable)!); File.WriteAllText(project.GameExecutable, "synthetic fixture");
        SKBitmap[] Pictures(bool card)
        {
            WindowFrame.UseCard(card);
            var window = new MainWindow([], home, enableBackgroundActions: false); window.Show(); window.Width = 1280; window.Height = 720;
            var s = window.Surface; double start = 100; s.FrozenTime = start; s.WipeWhenFrozen = true; var all = new List<SKBitmap>();
            void At(double t)
            {
                s.FrozenTime = start + t; s.InvalidateVisual(); Dispatcher.UIThread.RunJobs(); window.CaptureRenderedFrame()?.Dispose();
                using var frame = window.CaptureRenderedFrame(); using var png = new MemoryStream(); frame!.Save(png); all.Add(SKBitmap.Decode(png.ToArray()));
            }
            s.Navigate("play"); At(2); s.Activate("play:open:vanilla"); At(2.1); At(2.3); At(4);
            foreach (string page in new[] { "mods", "news", "settings", "profile" })
            {
                double t = s.FrozenTime!.Value - start; s.Navigate(page); At(t + .08); s.Navigate("play"); At(t + .16);   // (left again while it comes in: a frame within a frame)
                s.Navigate(page); At(t + 2);
            }
            // (a size whose top bar ends between two points: the parts of a page have to meet all the same)
            window.Width = 1433; window.Height = 871; s.HdrSupported = s.ArenaSupported = true; double end = s.FrozenTime!.Value - start; s.Navigate("play");
            foreach (string panel in new[] { "vanilla", "mods", "hdr" }) { typeof(ClassicSurface).GetField("_hover", BindingFlags.Instance | BindingFlags.NonPublic)!.SetValue(s, "play:open:" + panel); At(end += 2); At(end += 2); }
            window.Close(); return all.ToArray();
        }
        try
        {
            var mine = Pictures(false); var card = Pictures(true);
            for (int i = 0; i < mine.Length; i++)
            {
                var a = mine[i].Pixels; var b = card[i].Pixels;
                static bool Far(SKColor p, SKColor q) => Math.Max(Math.Abs(p.Red - q.Red), Math.Max(Math.Abs(p.Green - q.Green), Math.Abs(p.Blue - q.Blue))) > 48;
                // (the edge of a mark may lie a point beside: there a neighbour is alike. A line that belongs to neither has none)
                int wide = mine[i].Width; bool under = i is 1 or 2;   // (on the way into the menu the large mark's edge is smoothed another way)
                var differ = Enumerable.Range(0, a.Length).Where(k => Far(a[k], b[k])).ToArray();
                int alone = differ.Count(k => !new[] { k - wide - 1, k - wide, k - wide + 1, k - 1, k + 1, k + wide - 1, k + wide, k + wide + 1 }.Any(j => j >= 0 && j < b.Length && (!Far(a[k], b[j]) || !Far(a[j], b[k])))), far = under ? alone : differ.Length;
                if (i >= 16) Check(alone < 10, $"nothing shows between the parts of Play's page ({i + 1}: {alone} points)");
                Check(a.Length == b.Length && far < a.Length / 500, $"a frame for the graphics card shows what the processor paints ({i + 1}: {far} points differ)");
            }
            // (the kept pictures of a page are only written down for the card, and hold no points of their own)
            WindowFrame.UseCard(true); int asked = 0;
            using var kept = Bitmap.ForCard(40, 30, g => { asked++; using var b = new SolidBrush(System.Drawing.Color.Red); g.FillRectangle(b, 10, 10, 20, 10); });
            Check(asked == 1 && kept.Width == 40 && kept.Height == 30 && kept.Image().Width == 40 && ReferenceEquals(kept.Image(), kept.Image()), "a kept picture for the card is written down once");
            Check(kept.Native.GetPixel(20, 15) == SKColors.Red && kept.Native.GetPixel(2, 2).Alpha == 0, "and painted by the processor when its points are asked for");
            // (one made ahead goes along with a frame of the window, and nothing of it shows: the frames above had theirs. On News, where nothing more is made ahead)
            WindowFrame.DropAhead(); WindowFrame.Ahead(kept); int waited = WindowFrame.Waiting;
            var later = new MainWindow([], home, enableBackgroundActions: false); later.Show(); later.Surface.FrozenTime = 100; later.Surface.Navigate("news"); Dispatcher.UIThread.RunJobs(); later.CaptureRenderedFrame()?.Dispose(); int left = WindowFrame.Waiting; later.Close();
            Check(waited == 1 && left == 0, "a picture made ahead goes to the card with the next frame");
            WindowFrame.UseCard(false); WindowFrame.Ahead(kept); Check(WindowFrame.Waiting == 0, "without a card there is nothing to send ahead");
        }
        finally { WindowFrame.UseCard(false); WindowFrame.DropAhead(); }
    }
}
