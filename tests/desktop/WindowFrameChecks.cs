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
            window.Close(); return all.ToArray();
        }
        try
        {
            var mine = Pictures(false); var card = Pictures(true);
            for (int i = 0; i < mine.Length; i++)
            {
                var a = mine[i].Pixels; var b = card[i].Pixels;
                int far = a.Zip(b).Count(p => Math.Max(Math.Abs(p.First.Red - p.Second.Red), Math.Max(Math.Abs(p.First.Green - p.Second.Green), Math.Abs(p.First.Blue - p.Second.Blue))) > 48);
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
