using System.Diagnostics;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Threading;
using OpenSmash;
using OpenSmash.Core;
using OpenSmash.Visuals;

// --frame-rate [sounds] [large]: how many frames the menus reach in a real window on this PC (about 30 s; it has to stay in front).
// OPENSMASH_RENDERER=skia measures Skia in place of GDI+ on Windows. A measurement for a person to read, not a check: it has no
// limit to pass. "sounds": they are played as well, silently. "large": the window fills the screen.
static class FrameRateChecks
{
    public static void Run(string[] args)
    {
        var thread = new Thread(() => Measure(args.Contains("sounds"), args.Contains("large")));
        if (OperatingSystem.IsWindows()) thread.SetApartmentState(ApartmentState.STA);
        thread.Start(); thread.Join();
    }

    static void Measure(bool sounds, bool large)
    {
        string root = Path.Combine(Path.GetTempPath(), "OpenSmash frame rate " + Guid.NewGuid().ToString("N"));
        foreach (string d in new[] { "tools", "runtime", "build" }) Directory.CreateDirectory(Path.Combine(root, d));
        File.WriteAllText(Path.Combine(root, "tools", "os_mods.py"), ""); File.WriteAllText(Path.Combine(root, "display.ini"), "volume = 4\n");
        string game = new Project(root, Project.CurrentPlatform).GameExecutable; Directory.CreateDirectory(Path.GetDirectoryName(game)!); File.WriteAllText(game, "");
        int heard = 0; if (!sounds) MenuSounds.Heard = _ => heard++;
        AppBuilder.Configure<App>().UsePlatformDetect().WithInterFont().SetupWithoutStarting();
        var window = new MainWindow([], root, enableBackgroundActions: false); var s = window.Surface; using var stop = new CancellationTokenSource();
        var clock = Stopwatch.StartNew(); var frames = new List<double>(); var busy = new List<double>(); int inactive = 0; bool counting = false; double last = 0;
        void Frame(TimeSpan _)
        {
            double at = clock.Elapsed.TotalMilliseconds;
            if (counting) { if (last > 0) frames.Add(at - last); if (!window.IsActive) inactive++; }
            last = at;
            // (after the frame was drawn on this thread: the window's own work for it)
            Dispatcher.UIThread.Post(() => { if (counting) busy.Add(clock.Elapsed.TotalMilliseconds - at); }, DispatcherPriority.Loaded);
            window.RequestAnimationFrame(Frame);
        }
        async Task Scene(string name, double seconds, Action<int>? every = null, int apart = 250)
        {
            frames.Clear(); busy.Clear(); inactive = 0; last = 0; counting = true; double end = clock.Elapsed.TotalSeconds + seconds;
            for (int i = 0; clock.Elapsed.TotalSeconds < end; i++) { every?.Invoke(i); await Task.Delay(apart); }
            counting = false; var f = frames.Order().ToArray(); var b = busy.Order().ToArray();
            if (f.Length < 2 || b.Length < 2) { Console.WriteLine($"{name,-28} no frames"); return; }
            Console.WriteLine($"{name,-28} {1000 / f.Average(),6:0.0} fps   between frames: middle {f[f.Length / 2],6:0.0} ms, slowest 5% {f[f.Length * 95 / 100],6:0.0} ms, longest {f[^1],6:0.0} ms   own work: middle {b[b.Length / 2],6:0.0} ms, slowest 5% {b[b.Length * 95 / 100],6:0.0} ms" + (inactive > 0 ? $"   ({inactive} frames not in front)" : ""));
        }
        void Press(Key key) => s.RaiseEvent(new KeyEventArgs { RoutedEvent = InputElement.KeyDownEvent, Key = key, Source = s });
        async void Go()
        {
            try
            {
                if (large) window.WindowState = WindowState.Maximized;
                window.Activate(); await Task.Delay(2500);
                double k = window.RenderScaling;
                Console.WriteLine($"drawn with {(WindowsRasterizer.Enabled ? "GDI+" : "Skia")}, {window.ClientSize.Width * k:0} x {window.ClientSize.Height * k:0} pixels, scale {k}, screen {window.Screens.Primary?.Bounds}, sounds {(sounds ? "played silently" : "off")}");
                await Scene("Play, at rest", 4);
                await Scene("Play, moving about", 4, i => Press(i % 4 < 2 ? Key.Right : Key.Left));
                await Scene("into Vanilla and back", 5, i => s.OpenPlayMenu(i % 2 == 0 ? "vanilla" : ""), 700); s.OpenPlayMenu("vanilla"); await Task.Delay(900);
                await Scene("Vanilla, at rest", 3);
                await Scene("Vanilla, moving about", 4, i => Press(i % 4 < 2 ? Key.Down : Key.Up)); s.OpenPlayMenu("");
                await Scene("page to page", 5, i => Press(i % 8 < 4 ? Key.PageDown : Key.PageUp), 600);
                foreach (string page in new[] { "mods", "settings" }) { s.Navigate(page); await Task.Delay(900); await Scene(page + ", at rest", 3); }
            }
            catch (Exception error) { Console.WriteLine(error); }
            finally { stop.Cancel(); }
        }
        try { window.Show(); window.RequestAnimationFrame(Frame); Go(); Dispatcher.UIThread.MainLoop(stop.Token); }
        finally { MenuSounds.Heard = null; window.Close(); try { Directory.Delete(root, true); } catch (IOException) { } }
    }
}
