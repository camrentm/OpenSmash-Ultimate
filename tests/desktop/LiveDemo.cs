using System.Diagnostics;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Runtime.Versioning;
using Avalonia.Controls;
using Avalonia.Threading;
using OpenSmash;
using OpenSmash.Core.Arena;
using OpenSmash.Launcher;
using OpenSmash.Visuals;

// throwaway: the launcher in a real window on Windows, with a real project, driven by simulated controller presses and recorded
// from the screen. Nothing is heard: every sound is noted with its time and put into <out>/live.s16.
//   --live <out> <project> <stand-in SSBU Arena install with the recordings> [try]     try: no recording, a picture at each step
// It never presses Play, Install, Remove, On/Off or a value, and stops as soon as somebody uses the mouse or the keyboard.
static partial class Demo
{
    [StructLayout(LayoutKind.Sequential)] struct LastInput { public uint Size, At; }
    [StructLayout(LayoutKind.Sequential)] struct Box { public int L, T, R, B; }
    [DllImport("user32.dll")] static extern bool GetLastInputInfo(ref LastInput info);
    [DllImport("user32.dll")] static extern IntPtr GetForegroundWindow();
    [DllImport("user32.dll")] static extern bool SetForegroundWindow(IntPtr window);
    [DllImport("user32.dll")] static extern bool GetWindowRect(IntPtr window, out Box r);
    [DllImport("user32.dll")] static extern void keybd_event(byte key, byte scan, uint flags, UIntPtr extra);
    [DllImport("kernel32.dll")] static extern uint SetThreadExecutionState(uint flags);
    static uint InputAt() { var i = new LastInput { Size = 8 }; GetLastInputInfo(ref i); return i.At; }

    static readonly Stopwatch clock = new(); static uint lastInput; static IntPtr hwnd; static bool trying, rolling, guard; static double began; static int shots; static bool mayChange;
    static readonly List<(double At, MenuSound S, double Loud)> noted = []; static readonly List<string> chapters = [];
    static string watch = "";   // (own: the project is a test copy, a preset may be made in it; watch <name>: the recording that is played in the game)
    sealed class Used(string why) : Exception(why);

    [SupportedOSPlatform("windows6.1")]
    public static void Live(string[] a)
    {
        int at = Array.IndexOf(a, "--live"); string outTo = Path.GetFullPath(a[at + 1]), root = a[at + 2], arena = a[at + 3]; trying = a.Contains("try"); mayChange = a.Contains("own"); watch = a.SkipWhile(x => x != "watch").Skip(1).FirstOrDefault() ?? ""; outDir = outTo; Directory.CreateDirectory(outTo);
        if (Directory.GetFiles(arena, "SSBU-Arena*", SearchOption.AllDirectories).Length > 0) { Console.WriteLine("STOP: the stand-in install holds SSBU Arena's program"); Environment.ExitCode = 2; return; }
        if ((uint)Environment.TickCount - InputAt() < 5 * 60000 && !a.Contains("now")) { Console.WriteLine("STOP: the PC was used in the last 5 minutes"); Environment.ExitCode = 3; return; }
        var thread = new Thread(() => LiveRun(root, arena)); thread.SetApartmentState(ApartmentState.STA); thread.Start(); thread.Join();
    }

    [SupportedOSPlatform("windows6.1")]
    static void LiveRun(string root, string arena)
    {
        OpenSmash.Program.Builder().SetupWithoutStarting(); clock.Start(); SetThreadExecutionState(0x80000003);   // (the screen stays on)
        MenuSounds.Heard = m => noted.Add((clock.Elapsed.TotalSeconds, m, MenuSounds.HeardAt));
        window = new MainWindow(["--project", root]); s = window.Surface; using var stop = new CancellationTokenSource();
        s.ArenaSupported = false;   // (until all is started: SSBU Arena's own program is not asked anything)
        s.PadSourceFactory = () => pads; pads.List.Add(Pad); window.Topmost = true; window.Show();
        async void Go()
        {
            try { await LiveShow(arena); } catch (Exception e) { Console.WriteLine(e is Used ? "STOPPED: " + e.Message : "FAILED: " + e); Environment.ExitCode = 4; }
            finally
            {
                rolling = false; try { await StopFilm(); } catch (Exception e) { Console.WriteLine("film: " + e.Message); }
                typeof(MainWindow).GetField("_sizeToKeep", Any)!.SetValue(window, 0d);   // (the size it had here is not remembered)
                window.Close(); await Task.Delay(500); stop.Cancel();
            }
        }
        Go(); Dispatcher.UIThread.MainLoop(stop.Token); SetThreadExecutionState(0x80000000);
        double end = clock.Elapsed.TotalSeconds; var mix = new double[(int)((end - began + 4) * 48000) * 2];
        foreach (var (when, m, loud) in noted.Where(n => n.At >= began))
        {
            var g = MenuSounds.Leveled(m, loud); long to = (long)((when - began) * 48000); int n = g.Samples.Length / g.Channels; if (MenuSounds.FromGame(m) == null) Console.WriteLine("not the game's own: " + m);
            for (long i = 0; i < n * 48000L / g.Rate; i++) { int k = (int)(i * g.Rate / 48000); for (int c = 0; c < 2; c++) { long p = (to + i) * 2 + c; if (p < mix.Length) mix[p] += g.Samples[k * g.Channels + (g.Channels == 2 ? c : 0)]; } }
        }
        using (var w = new BinaryWriter(File.Create(Path.Combine(outDir, "live.s16")))) foreach (double v in mix) w.Write((short)Math.Clamp(v, -32768, 32767));
        File.WriteAllLines(Path.Combine(outDir, "live.marks"), chapters);
        File.WriteAllLines(Path.Combine(outDir, "live.sounds"), noted.Where(n => n.At >= began).Select(n => $"{n.At - began:0.000}\t{n.S}\t{n.Loud:0.00}"));
        Console.WriteLine($"DONE {end - began:0.0} s, {noted.Count} sounds");
    }

    static void Look()
    {
        if (guard && InputAt() != lastInput) throw new Used("somebody used the mouse or the keyboard");
        if (guard && GetForegroundWindow() != hwnd) throw new Used("another window came to the front");
    }
    static async Task Rest(double sec) { var c = Stopwatch.StartNew(); while (c.Elapsed.TotalSeconds < sec) { Look(); await Task.Delay(Math.Clamp((int)((sec - c.Elapsed.TotalSeconds) * 1000), 1, 40)); } }
    static async Task<bool> Till(Func<bool> done, double sec) { var c = Stopwatch.StartNew(); while (!done()) { if (c.Elapsed.TotalSeconds > sec) return false; await Rest(.05); } return true; }
    static async Task Front()
    {
        for (int i = 0; i < 10 && GetForegroundWindow() != hwnd; i++) { keybd_event(0x88, 0, 0, UIntPtr.Zero); keybd_event(0x88, 0, 2, UIntPtr.Zero); SetForegroundWindow(hwnd); window.Activate(); await Task.Delay(400); }   // (F24: a key that does nothing; Windows gives the front to who had the last input)
        if (GetForegroundWindow() != hwnd) throw new Used("the launcher did not get to the front"); lastInput = InputAt(); guard = true;
    }
    static string Where() => $"{s.CurrentView}/{Get("_playOpen")} on {Focus()}{(s.HasPrompt ? " ASKS" : "")}";
    static async Task Hold(string b, double after) { pads.Held.Add(b); await Rest(.09); pads.Held.Remove(b); await Rest(after); }
    // U D L R, A B X Y, S start, l r shoulders, < > triggers; . waits .4, - waits 1
    static async Task Keys(string keys)
    {
        foreach (char c in keys)
        {
            if (c is '.' or '-') { await Rest(c == '.' ? .4 : 1); continue; }
            // (nothing that changes something is ever confirmed)
            if (c == 'A' && Focus() is var on && (s.CurrentView == "play" && !(on.StartsWith("play:open:") || on.EndsWith(":room") || on.EndsWith(":list") || on.EndsWith(":pad")) || on is "ps:ask:save" or "ps:use" && !mayChange || on.StartsWith("modtoggle") || on.StartsWith("modremove") || on is "modal:yes" or "play:start" or "community:shown" || on.Contains("signout"))) throw new Exception("A on " + on + " is not allowed");
            string b = c switch { 'U' => "dpup", 'D' => "dpdown", 'L' => "dpleft", 'R' => "dpright", 'A' => "south", 'B' => "east", 'X' => "west", 'Y' => "north", 'S' => "start", 'l' => "leftshoulder", 'r' => "rightshoulder", '<' => "lefttrigger", '>' => "righttrigger", _ => throw new Exception("key " + c) };
            await Hold(b, "UDLR".Contains(c) ? .3 : c is '<' or '>' ? .7 : .9); if (trying) Console.WriteLine($"  {c} -> {Where()}");
        }
    }
    static void Chapter(string name) { if (rolling) chapters.Add($"{clock.Elapsed.TotalSeconds - began:0.000}\t{name}"); Console.WriteLine($"-- {name} ({Where()})"); }
    [SupportedOSPlatform("windows6.1")]
    static void Still(string name)
    {
        if (!trying) return; GetWindowRect(hwnd, out var r); using var b = new System.Drawing.Bitmap(r.R - r.L, r.B - r.T); using (var g = System.Drawing.Graphics.FromImage(b)) g.CopyFromScreen(r.L, r.T, 0, 0, b.Size); b.Save(Path.Combine(outDir, $"{shots++:00}-{name}.png"));
    }
    static async Task<bool> Reach(string id)
    {
        string view = s.CurrentView, path = ""; var been = new HashSet<(string, char)>();
        for (int i = 0; i < 24 && Focus() != id; i++)
        {
            string on = Focus(); var a = Rect(on); var b = Rect(id); float dx = b.X + b.Width / 2 - a.X - a.Width / 2, dy = b.Y + b.Height / 2 - a.Y - a.Height / 2;
            var ways = on.StartsWith("set:") && id.StartsWith("set:") ? (order(on) < order(id) ? "D" : "U").ToList() : b.Width == 0 ? "DRUL".ToList() : "DRUL".OrderByDescending(c => c switch { 'D' => a.Bottom <= b.Y + 4 ? dy + 9999 : dy, 'U' => b.Bottom <= a.Y + 4 ? 9999 - dy : -dy, 'R' => dx, _ => -dx }).ToList();
            char way = ways.FirstOrDefault(c => !been.Contains((on, c)), 'D'); been.Add((on, way)); path += way; await Hold(way switch { 'U' => "dpup", 'D' => "dpdown", 'L' => "dpleft", _ => "dpright" }, .24); if (view != s.CurrentView) break;
        }
        if (Focus() == id) return true; Console.WriteLine($"!! {id} NOT REACHED by {path}: {Where()}"); return false;
    }
    static async Task Page(string view)
    {
        string[] all = ["play", "mods_home", "news", "settings", "profile"];
        for (int i = 0; i < 8 && s.CurrentView != view; i++) { if (Array.IndexOf(all, s.CurrentView) < 0 || s.OnPadPage && !s.InColumn) { await Keys("B"); continue; } await Keys(Array.IndexOf(all, s.CurrentView) < Array.IndexOf(all, view) ? "r" : "l"); }
        if (s.CurrentView != view) throw new Exception(view + " not reached: " + Where());
    }
    static async Task Home() { for (int i = 0; i < 6 && (s.CurrentView != "mods_home" || s.HasPrompt || Get("_board") != null); i++) await Keys("B"); await Rest(.5); if (s.CurrentView != "mods_home") throw new Exception("not back on Mods: " + Where()); }
    static async Task Asked() { for (int i = 0; i < 4 && s.HasPrompt; i++) { Console.WriteLine("  asks something, B: " + Where()); await Keys("B."); } }

    static async Task StopFilm()
    {
        if (film == null) return; film.StandardInput.Write("q"); film.StandardInput.Flush(); var done = film.WaitForExitAsync(); if (await Task.WhenAny(done, Task.Delay(15000)) != done) film.Kill(); film = null;
    }

    [SupportedOSPlatform("windows6.1")]
    static async Task LiveShow(string arena)
    {
        await Task.Delay(2500); hwnd = window.TryGetPlatformHandle()!.Handle;
        // (over the whole first screen: one recording of that screen has the launcher and the game)
        var screen = window.Screens.Primary!; double scale = screen.Scaling; window.WindowState = WindowState.Normal; window.Position = screen.Bounds.Position; window.Width = screen.Bounds.Width / scale; window.Height = screen.Bounds.Height / scale; await Task.Delay(800);
        s.ArenaSupported = true; s.Arena.State = ReplayPageChecks.State(arena); s.ReplayLog = t => Console.WriteLine("  " + t);
        GetWindowRect(hwnd, out var r); Console.WriteLine($"window {r.L},{r.T} {r.R - r.L}x{r.B - r.T}, scale {scale}"); await Front();
        // every page once before: what has to be loaded is there, and what is asked at the first visit is answered with B
        await Till(() => !s.HasPrompt, 1); await Asked(); foreach (string v in new[] { "mods_home", "news", "settings", "profile" }) { await Page(v); await Rest(3); await Asked(); }
        await Reach("comp:tab:replays"); await Rest(2); var list = (System.Collections.IList)Get("_replayList")!; Console.WriteLine(list.Count + " replays"); await Till(() => MenuSounds.FromGame(MenuSound.Move) != null, 20); Console.WriteLine("the game's sounds: " + (MenuSounds.FromGame(MenuSound.Move) != null));
        for (int i = 0; i < Math.Min(4, list.Count); i++) { if (!await Reach("comp:replay:" + i)) break; await Keys("A"); await Till(() => s.ReplayWork.IsCompleted, 30); bool ok = await Till(() => s.ReplayModelWork.IsCompleted, 200); var f = (ReplayFile)list[i]!; Console.WriteLine($"replay {i}: {f.Path}, {f.Frames.Count} frames, models {ok}, scene {Get("_replayScene") != null}"); Still("replay-" + i); await Keys("B."); }
        await Page("play"); while (Get("_playOpen") as string is { Length: > 0 }) await Keys("B"); await Rest(1);

        if (!trying)
        {
            // (OPENSMASH_FILM: a program that records the first screen into the file it is given, 60 pictures a second, until "q" comes in)
            film = Process.Start(new ProcessStartInfo(Environment.GetEnvironmentVariable("OPENSMASH_FILM")!, "\"" + Path.Combine(outDir, "live-raw.mkv") + "\"") { RedirectStandardInput = true, UseShellExecute = false })!;
            await Rest(3); if (film.HasExited) throw new Exception("ffmpeg ended");
        }
        // a page of plain magenta for a moment: that picture is where the sounds' clock starts
        var content = window.Content; window.Content = new Border { Background = Avalonia.Media.Brushes.Magenta }; var shown = new TaskCompletionSource(); window.RequestAnimationFrame(_ => window.RequestAnimationFrame(_ => shown.TrySetResult())); await shown.Task; began = clock.Elapsed.TotalSeconds; await Task.Delay(300); window.Content = content; s.Focus(); await Task.Delay(700); rolling = true;

        s.StartEntrance(); Chapter("Opening and Play"); await Rest(3); await Keys("RDLU"); Still("play");
        foreach (var (name, id) in new[] { ("Ranked", "ranked"), ("HDR", "hdr"), ("Vanilla", "vanilla"), ("Modded", "mods") })
        {
            string to = "play:open:" + id; if (!((string[])Of("PlayChoices")!).Contains(to) || !await Reach(to)) { Console.WriteLine("!! no " + id); continue; }
            Chapter(name); await Keys("A."); int n = ((string[])Of("PlayChoices")!).Length; await Keys(new string('D', Math.Min(3, n - 1)) + "U."); Still(id);
            if (id == "vanilla" && await Reach("play:vanilla:room")) { Chapter("Private room"); await Keys("A.D.U"); Still("room"); await Keys("B."); }
            for (int i = 0; i < 4 && Get("_playOpen") as string is { Length: > 0 }; i++) await Keys("B");
        }
        await Page("mods_home"); Chapter("Mods"); await Rest(1); await Keys("RRDL."); Still("mods-menu");
        if (await Reach("hub:mods")) { Chapter("Your mods"); await Keys("A"); await Rest(1); await Keys("DDDD.UU."); Still("your-mods"); await Home(); }
        if (await Reach("act:browse")) { Chapter("Browse mods"); await Keys("A"); await Till(() => s.MarketplaceIsReady, 20); await Rest(3); await Keys("RRD.L"); Still("browse"); await Rest(1); await Keys("A"); await Rest(2.5); Still("browse-mod"); await Keys("DD-B-"); await Keys(">--"); Still("browse-kind"); await Home(); }
        if (await Reach("act:presets"))
        {
            Chapter("Presets"); await Keys("A-");
            if (mayChange && await Reach("ps:new"))
            {   // (a new one with two mods in it; it stays in the test copy)
                await Keys("A."); if (await Reach("ps:ask:name")) { await Keys("A."); foreach (char c in "tournament") { s.Activate("key:" + c); await Rest(.12); } await Rest(.4); await Keys("S."); } if (await Reach("ps:ask:save")) await Keys("A-"); Still("preset-new");
                if (await Reach("ps:add")) { await Keys("A.A.D.A."); Still("preset-pick"); await Keys("S-"); }
            }
            Still("presets"); await Rest(1); await Home();
        }
        if (await Reach("act:setup")) { Chapter("Plugins"); await Keys("A-DD."); Still("plugins"); await Home(); }
        if (await Reach("act:share")) { Chapter("Share"); await Keys("A.D."); Still("share"); await Keys("B."); await Home(); }
        await Page("news"); Chapter("News"); await Rest(1.2); await Keys("RDLU.A--"); Still("news"); await Keys("B.");
        await Page("settings"); await Rest(.6); s.Activate("tab:0"); for (int i = 0; i < 3 && !s.InColumn; i++) await Keys("B");
        foreach (string tab in Names())
        {
            if (tab == "SSBU Arena") continue;   // (its rows are asked of its own program, which is not started)
            var tabs = Names(); int want = Array.IndexOf(tabs, tab); for (int i = 0; i < 3 && !s.InColumn; i++) await Keys("B"); for (int i = 0; i < 14 && (int)Get("_settingsTab")! != want; i++) await Hold((int)Get("_settingsTab")! < want ? "dpdown" : "dpup", .22);
            Chapter("Settings, " + tab); await Rest(.8);
            if (tab == "Game") { await Keys("R"); if (await Reach("set:ui_language")) await Keys("A.DD.B"); if (await Reach("set:volume")) await Keys("ALLRR.B"); }
            else if (tab == "Controls") { await Keys("RDDRRUL."); Still("controls"); if (await Reach("sticks:open")) await Keys("A.-B"); }
            else if (tab.StartsWith("Display")) await Keys("RDDDDDDDDD."); else if (tab == "Online") await Keys("RDDD."); else await Keys("R-");
            Still(tab.Replace(" ", ""));
        }
        for (int i = 0; i < 3 && !s.InColumn; i++) await Keys("B");
        await Page("profile"); Chapter("Profile"); await Rest(2); Still("profile"); if (await Reach("comp:tab:mastery")) await Rest(1.8); Still("mastery"); await Reach("comp:tab:replays"); Chapter("Replays"); await Rest(1.5); await Keys("DDUU."); Still("replays");
        int pick = Math.Max(0, list.Cast<ReplayFile>().ToList().FindIndex(f => watch != "" && f.Path.Contains(watch))); string row = "comp:replay:" + pick;
        if (await Reach(row))
        {
            Chapter("Replay viewer"); await Keys("A"); await Rest(11); Still("viewer"); await Keys("Y"); await Rest(4); Still("hitboxes"); await Keys("Y"); await Keys("A"); for (int k = 0; k < 6; k++) await Hold("dpright", .12); await Rest(.5); await Keys("S"); await Rest(2); Still("stats"); await Keys("S."); await Keys("B."); if (s.CurrentView == "replay") await Keys("B.");
            // the same match in the game itself: Start on its row. The game has the front until it closes by itself after the last frame.
            if (await Reach(row))
            {
                Chapter("Watch in the game"); guard = false; await Keys("S"); await Rest(1); Still("starting"); if (s.HasPrompt) { Console.WriteLine("!! the launcher says something instead: " + Where()); await Keys("B"); }
                else
                {
                    bool there = await Till(() => !s.StartingGame, 330); Chapter(there ? "The match" : "NO MATCH"); if (trying) for (int k = 0; k < 6 && s.GameRunning; k++) { await Rest(4); Still("game"); }
                    await Till(() => !s.GameRunning, 600); Chapter("Back in the launcher"); await Rest(2.5); Still("back");
                }
                await Front(); for (int i = 0; i < 3 && s.CurrentView == "replay"; i++) await Keys("B.");
            }
        }
        await Page("play"); Chapter("Back to Play"); await Rest(2.5); chapters.Add($"{clock.Elapsed.TotalSeconds - began:0.000}\tEND");
    }
}
