using System.Diagnostics;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Runtime.Versioning;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Threading;
using OpenSmash;
using OpenSmash.Core;
using OpenSmash.Core.Arena;
using OpenSmash.Launcher;
using OpenSmash.Visuals;

// throwaway: the launcher in a real window on Windows, with a real project, driven by simulated controller presses and recorded
// from the screen. Nothing is heard: every sound is noted with its time and put into <out>/live.s16.
//   --live <out> <project> <stand-in SSBU Arena install with the recordings> [try]     try: no recording, a picture at each step
//     setup <new empty folder> log <a real build's output, "seconds<tab>line">: setup first, on stand-in files; nothing is downloaded,
//       built or changed by it, the build page is given the real build's lines faster
//     get "<mod>|<mod>" (with own): these are installed from Browse mods, into the test copy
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
    static string watch = "", project = "", setupIn = "", setupLog = ""; static string[] getMods = [];   // (own: the project is a test copy, a preset may be made in it; watch <name>: the recording that is played in the game)
    sealed class Used(string why) : Exception(why);

    [SupportedOSPlatform("windows6.1")]
    public static void Live(string[] a)
    {
        int at = Array.IndexOf(a, "--live"); string outTo = Path.GetFullPath(a[at + 1]), root = a[at + 2], arena = a[at + 3]; trying = a.Contains("try"); mayChange = a.Contains("own"); string After(string word) => a.SkipWhile(x => x != word).Skip(1).FirstOrDefault() ?? ""; watch = After("watch"); setupIn = After("setup"); setupLog = After("log"); getMods = After("get").Split('|', StringSplitOptions.RemoveEmptyEntries); project = Path.GetFullPath(root); outDir = outTo; Directory.CreateDirectory(outTo);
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

    // --live-dry <out> <new folder>: the setup part and the presets without a screen, on a made-up project (to try the route on any system)
    static bool dryRun;
    public static void LiveDry(string[] a)
    {
        int at = Array.IndexOf(a, "--live-dry"); outDir = Path.GetFullPath(a[at + 1]); string temp = Path.GetFullPath(a[at + 2]); project = Path.Combine(temp, "real"); setupIn = Path.Combine(temp, "setup"); setupLog = Path.Combine(temp, "log.txt"); Directory.CreateDirectory(outDir); Hollow(project); File.WriteAllText(Path.Combine(project, "tools", "os_mods.py"), "import json\nprint(json.dumps({'mods': [{'name': n, 'title': n + ' mod', 'enabled': True} for n in ('First', 'Second', 'Third', 'Fourth', 'Fifth')], 'plugins': []}))\n"); trying = dryRun = mayChange = true;
        File.WriteAllLines(setupLog, Enumerable.Range(1, 10).SelectMany(i => new[] { $"{i * 20}\t[{i}/10] " + new[] { "Get the newest OpenSmash", "Check this PC", "Python", "The compiler", "SDL3 (controllers other than Xbox pads)", "Music and movie codecs", "Your game files", "Shortcut and firewall", "Build the game", "Shaders" }[i - 1], $"{i * 20 + 9}\t  part of it" }));
        string game = new Project(project, Project.CurrentPlatform).GameExecutable; Directory.CreateDirectory(Path.GetDirectoryName(game)!); File.WriteAllText(game, "");
        AppBuilder.Configure<App>().With(OpenSmash.Program.OwnFont).UseSkia().UseHeadless(new AvaloniaHeadlessPlatformOptions { UseHeadlessDrawing = false }).SetupWithoutStarting(); clock.Start();
        window = new MainWindow(["--project", project]) { Width = 1280, Height = 720 }; s = window.Surface; s.ArenaSupported = false; s.PadSourceFactory = () => pads; pads.List.Add(Pad); window.Show(); using var stop = new CancellationTokenSource();
        async void Go()
        {
            try
            {
                await Task.Delay(1500); await Asked(); await SetupShow(""); await Rest(1); Still("play"); await Asked();
                await Page("mods_home"); if (await Reach("act:presets")) { await Keys("A-"); await NewPreset("tournament", "A.D.D.A."); await NewPreset("just for fun", "D.A.D.A."); if (await Reach("ps:use")) { await Sure("ps:use"); await Keys("R."); await Sure("ps:use"); } Still("presets"); }
            }
            catch (Exception e) { Console.WriteLine("FAILED: " + e); Environment.ExitCode = 4; }
            stop.Cancel();
        }
        Go(); Dispatcher.UIThread.MainLoop(stop.Token);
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
            if (c == 'A' && Focus() is var on && (s.CurrentView == "play" && !(on.StartsWith("play:open:") || on.EndsWith(":room") || on.EndsWith(":list") || on.EndsWith(":pad")) || on is "ps:ask:save" or "ps:use" && !mayChange || on.StartsWith("modtoggle") || on.StartsWith("modremove") || on is "modal:yes" or "play:start" or "community:shown" || on.Contains("signout") || s.IsInstaller && Get("_board") == null && !(on is "pick:game" or "pick:keys" or "setup:name" || on.StartsWith("folder:")))) throw new Exception("A on " + on + " is not allowed");
            string b = c switch { 'U' => "dpup", 'D' => "dpdown", 'L' => "dpleft", 'R' => "dpright", 'A' => "south", 'B' => "east", 'X' => "west", 'Y' => "north", 'S' => "start", 'l' => "leftshoulder", 'r' => "rightshoulder", '<' => "lefttrigger", '>' => "righttrigger", _ => throw new Exception("key " + c) };
            await Hold(b, "UDLR".Contains(c) ? .3 : c is '<' or '>' ? .7 : .9); if (trying) Console.WriteLine($"  {c} -> {Where()}");
        }
    }
    static void Chapter(string name) { if (rolling) chapters.Add($"{clock.Elapsed.TotalSeconds - began:0.000}\t{name}"); Console.WriteLine($"-- {name} ({Where()})"); }
    static void Still(string name)
    {
        if (!trying) return; if (dryRun) { Avalonia.Headless.HeadlessWindowExtensions.CaptureRenderedFrame(window)?.Save(Path.Combine(outDir, $"{shots++:00}-{name}.png")); return; } GetWindowRect(hwnd, out var r); using var b = new System.Drawing.Bitmap(r.R - r.L, r.B - r.T); using (var g = System.Drawing.Graphics.FromImage(b)) g.CopyFromScreen(r.L, r.T, 0, 0, b.Size); b.Save(Path.Combine(outDir, $"{shots++:00}-{name}.png"));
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
    static async Task Asked() { for (int i = 0; i < 4 && s.HasPrompt; i++) { if (mayChange && Focus() == "newmods:build") { Console.WriteLine("  new mods in the test copy: added"); await Hold("south", 3); continue; } Console.WriteLine("  asks something, B: " + Where()); await Keys("B."); } }

    static async Task StopFilm()
    {
        if (film == null) return; film.StandardInput.Write("q"); film.StandardInput.Flush(); var done = film.WaitForExitAsync(); if (await Task.WhenAny(done, Task.Delay(15000)) != done) film.Kill(); film = null;
    }

    // A on something that changes the test copy (own), and only on what is named.
    static async Task Sure(string id) { if (!mayChange || Focus() != id) throw new Exception($"wanted {id}: {Where()}"); await Hold("south", .9); if (trying) Console.WriteLine("  A on " + id + " -> " + Where()); }
    static async Task Spell(string text) { foreach (char c in text) { if (char.IsUpper(c)) s.Activate("key:shift"); s.Activate(c == ' ' ? "key:space" : "key:" + char.ToLowerInvariant(c)); if (char.IsUpper(c) && Get("_board") is { } b && (bool)b.GetType().GetField("Shift", Any)!.GetValue(b)!) s.Activate("key:shift"); await Rest(.09); } await Rest(.4); await Keys("S"); }
    static async Task NewPreset(string name, string ticks)
    {
        if (!await Reach("ps:new")) return; await Keys("A."); if (await Reach("ps:ask:name")) { await Keys("A."); await Spell(name); }
        if (await Reach("ps:ask:save")) await Keys("A-"); Still("preset-new"); if (!await Reach("ps:add")) return; await Keys("A." + ticks); Still("preset-pick"); await Keys("S-"); Still("preset-made");
    }
    static async Task GetMods()
    {
        foreach (string name in getMods)
        {
            Chapter("Install " + name); await Keys("X."); if (Get("_board") == null) { Console.WriteLine("!! no board for the search"); return; } await Spell(name); await Rest(3); Still("search");
            await Keys("Y"); if (!await Till(() => s.HasPrompt, 6)) { Console.WriteLine("!! it does not ask: " + Where()); return; } await Rest(.8); Still("ask"); await Sure("modal:yes"); await Rest(1);
        }
        await Home(); if (!await Reach("act:downloads")) return; Chapter("Downloads"); await Keys("A."); Still("downloads");
        bool done = await Till(() => s.ModNow == null && s.ModQueue.Count == 0, 240); Console.WriteLine($"  all there {done}: " + string.Join(", ", s.ModsDone.Select(d => d.Job.Name))); await Rest(1.5); Still("downloads-done");
    }
    static void Mine(string method, params object[] with) => typeof(MainWindow).GetMethod(method, Any)!.Invoke(window, with);
    // (a project with nothing in it, as setup looks for one)
    static void Hollow(string at) { foreach (string d in new[] { "tools", "runtime", "config" }) Directory.CreateDirectory(Path.Combine(at, d)); File.WriteAllText(Path.Combine(at, "tools", "os_mods.py"), "print('{\"mods\": [], \"plugins\": []}')\n"); }
    // Setup in the same window. Its own answers are never used: the yellow buttons are not pressed but only heard, and the real project is
    // put back at the end.
    static async Task SetupShow(string arena)
    {
        string own = Path.GetFullPath(setupIn), root = Path.Combine(own, "OpenSmash"), files = Path.Combine(own, "My files"), games = Path.Combine(files, "Games"), keys = Path.Combine(files, "Keys");
        if (Directory.Exists(own) && Directory.EnumerateFileSystemEntries(own).Any()) throw new Exception(own + " is not empty");
        foreach (string d in new[] { games, keys }) Directory.CreateDirectory(d); File.WriteAllText(Path.Combine(games, "stand-in.nsp"), "x"); File.WriteAllText(Path.Combine(keys, "prod.keys"), "stand-in");
        typeof(ClassicSurface).GetField("EmulatorsIn", Any)!.SetValue(null, (own, own)); s.ArenaSupported = false;
        s.ShowFirstRun(own); s.StartEntrance(); Chapter("Setup, first start"); await Rest(2.6); await Keys("DU."); Still("setup-first");
        if (!await Reach("bootstrap:download")) throw new Exception("setup: " + Where()); s.Sound(MenuSound.Choose); s.StartBootstrap();
        for (int i = 0; i <= 100; i += 2) { s.BootstrapProgress(new BootstrapProgress("download", i * 13117275L / 100, 13117275)); await Rest(.04); } Still("setup-download"); await Rest(.3);
        Hollow(root); s.FinishBootstrap(); Mine("SetProject", root, true); s.SetFolder("game", ""); s.SetFolder("keys", ""); s.SetFolder("firmware", ""); Chapter("Setup, your files"); await Rest(1.4); Still("setup-files");
        foreach (var (id, at) in new[] { ("pick:game", games), ("pick:keys", keys) })
        {   // (the list opens in the stand-in's folder, so that none of this PC's own are seen)
            s.SetFolder(id[5..], files); if (!await Reach(id)) throw new Exception("setup: " + Where()); await Keys("A"); await Till(() => Get("_folders") is { } f && !(bool)f.GetType().GetField("Reading", Any)!.GetValue(f)!, 5); await Rest(.6);
            if (Get("_folders") == null) throw new Exception("no folder list: " + Where()); Still("setup-folder"); if (Focus() != "folder:use") { if (!await Reach("folder:row:0")) throw new Exception("folder: " + Where()); await Keys("A."); }   // (the keys' one is found by itself)
             await Till(() => Get("_folders") is { } f && !(bool)f.GetType().GetField("Reading", Any)!.GetValue(f)!, 5); await Keys("S."); if (Get("_folders") != null || !string.Equals(s.FolderOf(id[5..]), at)) throw new Exception("folder not taken: " + s.FolderOf(id[5..]));   // (back would go up, to this PC's own folders)
        }
        if (await Reach("setup:name")) { await Keys("A."); if (Get("_board") != null) { for (int i = 0; i < 20; i++) s.Activate("key:delete"); await Spell("Player"); } await Rest(.5); } Still("setup-named");
        Chapter("Setup, options"); await Keys("r-DDD."); Still("setup-options"); await Keys("l."); await Reach("act:install"); await Rest(.8);
        Chapter("Setup, building"); s.Sound(MenuSound.Choose); s.BeginInstall(); await SetupBuild(root); await Rest(2.6); Still("setup-ready");
        s.Sound(MenuSound.Choose); Mine("SetProject", project, false); await Rest(.2); if (s.IsInstaller) throw new Exception("still in setup"); if (s.CurrentView != "play") s.Navigate("play");
        if (arena != "") { s.ArenaSupported = true; s.Arena.State = ReplayPageChecks.State(arena); }
    }
    static async Task SetupBuild(string root)
    {
        const double Shown = 13; var lines = File.ReadAllLines(setupLog).Select(l => l.Split('\t', 2)).Where(l => l.Length == 2).Select(l => (At: double.Parse(l[0], System.Globalization.CultureInfo.InvariantCulture), Text: l[1])).ToArray(); double all = Math.Max(1, lines[^1].At);
        var steps = (System.Collections.IList)Get("_steps")!; var began = new Dictionary<object, double>(); var from = Stopwatch.StartNew(); int n = 0; bool half = false;
        while (n < lines.Length)
        {
            double now = Math.Min(all, from.Elapsed.TotalSeconds / Shown * all);
            for (; n < lines.Length && lines[n].At <= now; n++)
            {
                s.ReceiveInstallLine(lines[n].Text);
                foreach (object step in steps)
                {   // (each step's time is the real one)
                    string state = (string)step.GetType().GetField("State", Any)!.GetValue(step)!; if (state == "run") began.TryAdd(step, lines[n].At); else if (state == "done" && began.Remove(step, out double at)) step.GetType().GetField("Secs", Any)!.SetValue(step, lines[n].At - at);
                }
            }
            typeof(ClassicSurface).GetField("_jobStart", Any)!.SetValue(s, OpenSmash.Core.SteadyClock.UtcNow - TimeSpan.FromSeconds(now));
            if (!half && now > all / 2) { half = true; Still("setup-building"); }
            await Rest(.05);
        }
        string game = new Project(root, Project.CurrentPlatform).GameExecutable; Directory.CreateDirectory(Path.GetDirectoryName(game)!); File.WriteAllText(game, ""); s.EndInstall(0);
        foreach (var (step, at) in began) step.GetType().GetField("Secs", Any)!.SetValue(step, all - at);
        typeof(ClassicSurface).GetField("_jobStart", Any)!.SetValue(s, OpenSmash.Core.SteadyClock.UtcNow - TimeSpan.FromSeconds(all));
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

        if (setupIn != "") await SetupShow(arena);
        s.StartEntrance(); Chapter("Opening and Play"); await Rest(3); await Keys("RDLU"); Still("play");
        foreach (var (name, id) in new[] { ("Ranked", "arena"), ("HDR", "hdr"), ("Vanilla", "vanilla"), ("Modded", "mods") })
        {
            string to = "play:open:" + id; if (!((string[])Of("PlayChoices")!).Contains(to) || !await Reach(to)) { Console.WriteLine("!! no " + id); continue; }
            Chapter(name); await Keys("A."); int n = ((string[])Of("PlayChoices")!).Length; await Keys(new string('D', Math.Min(3, n - 1)) + "U."); Still(id);
            if (id == "vanilla" && await Reach("play:vanilla:room")) { Chapter("Private room"); await Keys("A.D.U"); Still("room"); await Keys("B."); }
            for (int i = 0; i < 4 && Get("_playOpen") as string is { Length: > 0 }; i++) await Keys("B");
        }
        await Page("mods_home"); Chapter("Mods"); await Rest(1); await Keys("RRDL."); Still("mods-menu");
        if (await Reach("hub:mods")) { Chapter("Your mods"); await Keys("A"); await Rest(1); await Keys("DDDD.UU."); Still("your-mods"); await Home(); }
        if (await Reach("act:browse")) { Chapter("Browse mods"); await Keys("A"); await Till(() => s.MarketplaceIsReady, 20); await Rest(3); await Keys("RRD.L"); Still("browse"); await Rest(1); await Keys("A"); await Rest(2.5); Still("browse-mod"); await Keys("DD-B-"); await Keys(">--"); Still("browse-kind"); if (mayChange && getMods.Length > 0) { await Keys("<."); await GetMods(); } await Home(); }
        if (await Reach("act:presets"))
        {
            Chapter("Presets"); await Keys("A-");
            if (mayChange) { await NewPreset("tournament", "A.D.D.A."); await NewPreset("just for fun", "D.A.D.A.D.A."); if (await Reach("ps:use")) { await Sure("ps:use"); await Keys("R."); await Sure("ps:use"); } }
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
        // (replay mode gets the game ready behind the launcher, while the viewer is shown)
        bool mode = mayChange && await Reach("comp:rmode"); if (mode) { Chapter("Replay mode"); await Sure("comp:rmode"); await Rest(1.5); Still("replay-mode"); if (s.HasPrompt) { Console.WriteLine("!! replay mode says: " + Where()); await Keys("B"); mode = false; } }
        if (await Reach(row))
        {
            Chapter("Replay viewer"); await Keys("A"); await Rest(6); Still("viewer"); await Keys("Y"); await Rest(4); Still("hitboxes"); await Keys("Y"); await Keys("A"); for (int k = 0; k < 6; k++) await Hold("dpright", .12); await Rest(.5); await Keys("S"); await Rest(2); Still("stats"); await Keys("S."); await Keys("B."); if (s.CurrentView == "replay") await Keys("B.");
            // the same match in the game itself: Start on its row. The game has the front until it closes by itself after the last frame.
            if (mode) { Chapter("CUT waiting for the game"); bool ready = await Till(() => s.ReplayMode == ReplayModes.Ready, 200); await Rest(.5); Chapter("The game is ready"); Console.WriteLine("  ready " + ready); await Rest(1); Still("replay-ready"); }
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
        if (mode && s.ReplayMode != ReplayModes.Off && await Reach("comp:rmode")) { await Sure("comp:rmode"); Still("replay-left"); }
        await Page("play"); if (mayChange && await Reach("play:open:mods"))
        {   // (the presets made before, on Play > Modded)
            Chapter("Modded with a preset"); await Keys("A."); if (await Reach("play:mods:presets")) { await Sure("play:mods:presets"); await Rest(.5); Still("modded-preset"); await Sure("play:mods:presets"); await Rest(.5); } for (int i = 0; i < 4 && Get("_playOpen") as string is { Length: > 0 }; i++) await Keys("B");
        }
        Chapter("Back to Play"); await Rest(2.5); chapters.Add($"{clock.Elapsed.TotalSeconds - began:0.000}\tEND");
    }
}
