using System.Diagnostics;
using System.Reflection;
using System.Text.Json;
using Avalonia;
using Avalonia.Headless;
using Avalonia.Threading;
using OpenSmash;
using OpenSmash.Core;
using OpenSmash.Core.Arena;
using OpenSmash.Launcher;
using OpenSmash.Visuals;

// throwaway: films the launcher part by part. --demo part outdir [dry]
static partial class Demo
{
    const BindingFlags Any = BindingFlags.Instance | BindingFlags.Static | BindingFlags.NonPublic | BindingFlags.Public;
    const int Fps = 60;
    static readonly PadDevice Pad = new(5, "Xbox Wireless Controller", "xbox360", "0300fa67380700002647000000017801");
    static MainWindow window = null!; static ClassicSurface s = null!; static PadMenuChecks.FakePads pads = new();
    static Process? film; static bool dry; static int frame; static string outDir = "", part = "";
    static readonly List<(int At, MenuSound S, double Loud)> heard = []; static readonly List<string> marks = [];
    static byte[] buf = new byte[1920 * 1080 * 4];
    static object? Get(string f) => typeof(ClassicSurface).GetField(f, Any)!.GetValue(s);
    static void Set(string f, object? v) => typeof(ClassicSurface).GetField(f, Any)!.SetValue(s, v);
    static object? Of(string p) => typeof(ClassicSurface).GetProperty(p, Any)!.GetValue(s);

    static unsafe void Tick()
    {
        s.FrozenTime += 1.0 / Fps; s.PollMenuPads(); Dispatcher.UIThread.RunJobs();
        // pictures and files are read beside the window: wait so that the film has them when a real one would
        foreach (var w in new[] { s.ReplayWork, s.ReplayModelWork }) { var end = DateTime.UtcNow.AddSeconds(8); while (!w.IsCompleted && DateTime.UtcNow < end) { Thread.Sleep(2); Dispatcher.UIThread.RunJobs(); } }
        s.InvalidateVisual(); Dispatcher.UIThread.RunJobs();
        if (dry && frame % 6 != 0) { frame++; return; }
        using var f = window.CaptureRenderedFrame(); frame++;
        if (dry || f == null) return;
        fixed (byte* p = buf) f.CopyPixels(new PixelRect(0, 0, 1920, 1080), (IntPtr)p, buf.Length, 1920 * 4);
        film!.StandardInput.BaseStream.Write(buf);
    }
    static void Wait(double sec) { for (int i = 0; i < (int)Math.Round(sec * Fps); i++) Tick(); }
    static void Mark(string name) { marks.Add($"{frame / (double)Fps:0.00}\t{name}"); }
    static string At()
    {
        if (Get("_board") != null || s.HasPrompt || Get("_folders") != null) return "hover " + Get("_hover");
        if (s.IsInstaller) return "setup " + Get("_setupSel");
        switch (s.CurrentView)
        {
            case "play": var c = (string[])Of("PlayChoices")!; return c.Length == 0 ? "" : c[Math.Clamp((int)Get("_sel")!, 0, c.Length - 1)];
            case "presets": return (string)Get("_presetFocus")! is { Length: > 0 } f ? f : (string)Get("_presetFramed")!;
            case "profile": return "profile " + Get("_profSel");
            case "news": return $"news {Get("_newsOpen")} {Get("_newsSel")}";
            case "settings": return s.InColumn ? "tab " + Get("_settingsTab") : s.OnPadPage ? "remap " + s.RemapFocus : $"set {Get("_settingsTab")} sel {Get("_sel")} {Get("_hover")} edit {Get("_editRow") != null} drop {Get("_openDropdownKey")}";
            default: return s.CurrentView + " " + Get("_sel") + " " + Get("_hover") + " " + Get("_modBar");
        }
    }
    // U D L R, A B X Y, S start, l r shoulders, < > triggers; . waits .4, - waits 1; ' halves the next wait
    static void P(string keys)
    {
        foreach (char c in keys)
        {
            if (c == '.') { Wait(.4); continue; } if (c == '-') { Wait(1); continue; } if (c == ' ') continue;
            string b = c switch { 'U' => "dpup", 'D' => "dpdown", 'L' => "dpleft", 'R' => "dpright", 'A' => "south", 'B' => "east", 'X' => "west", 'Y' => "north", 'S' => "start", 'l' => "leftshoulder", 'r' => "rightshoulder", '<' => "lefttrigger", '>' => "righttrigger", _ => throw new Exception("key " + c) };
            pads.Held.Add(b); Wait(5.0 / Fps); pads.Held.Remove(b); Wait("UDLR".Contains(c) ? .3 : c is '<' or '>' ? .7 : .95);
            if (dry) Console.WriteLine($"{frame / (double)Fps,7:0.0} {c} {s.CurrentView}/{Get("_playOpen")} -> {At()}");
        }
        if (dry) Snap();
    }
    static int snap; static void Snap() { if (dry) { s.InvalidateVisual(); Dispatcher.UIThread.RunJobs(); using var f = window.CaptureRenderedFrame(); f!.Save(Path.Combine(outDir, $"{part}-{snap++:00}.png")); } }
    static void Type(string text) { foreach (char c in text) { s.Activate("key:" + char.ToLowerInvariant(c)); Wait(.13); } Wait(.4); }

    static void Open(string root, string[] args, Action<string>? prepare = null)
    {
        foreach (string d in new[] { "tools", "runtime", "build/work", "mods", "config", "dump/hdr", "skyline/plugins" }) Directory.CreateDirectory(Path.Combine(root, d));
        File.WriteAllText(Path.Combine(root, "tools", "os_mods.py"), ""); File.WriteAllText(Path.Combine(root, "tools", "hdr_pin.json"), "{\"version\": \"v0.50.12\", \"package\": {\"size\": 1000, \"sha256\": \"AA\"}, \"deltas\": []}");
        if (!part.StartsWith("setup")) { string game = new Project(root, Project.CurrentPlatform).GameExecutable; Directory.CreateDirectory(Path.GetDirectoryName(game)!); File.WriteAllText(game, ""); }
        prepare?.Invoke(root);
        window = new MainWindow(args, root, enableBackgroundActions: false); s = window.Surface; s.FrozenTime = 50; s.HdrSupported = s.ArenaSupported = true; s.SaveDiskSupported = true; s.PadSourceFactory = () => pads; pads.List.Add(Pad);
        window.Show(); (window.Width, window.Height) = (1920, 1080); s.WipeWhenFrozen = true;
        Set("_used", Enum.ToObject(typeof(ClassicSurface).GetNestedType("UsedLast", Any)!, 2)); Set("_usedPad", Pad); Set("_keys", true);
        MenuSounds.Heard = m => heard.Add((frame, m, MenuSounds.HeardAt));
    }
    static void Quiet(double t = 2) { bool d = dry; dry = true; int f = frame; for (int i = 0; i < t * 10; i++) { s.FrozenTime += .1; s.InvalidateVisual(); Dispatcher.UIThread.RunJobs(); using (window.CaptureRenderedFrame()) { } s.PollMenuPads(); Thread.Sleep(5); } dry = d; frame = f; heard.RemoveAll(h => h.At >= f); }
    static void Roll()
    {
        frame = 0; heard.Clear(); if (dry) return;
        film = Process.Start(new ProcessStartInfo("ffmpeg", $"-y -loglevel error -f rawvideo -pix_fmt rgba -s 1920x1080 -r {Fps} -i - -c:v libx264 -preset veryfast -crf 14 -threads 2 -pix_fmt yuv420p {outDir}/{part}.mp4") { RedirectStandardInput = true });
    }

    static string Mods()
    {
        (string, string, string, string)[] m = [("Neon City Battlefield", "Stages", "Ann", ""), ("Shadow Knight Marth", "Skins", "Mika", ""), ("Crystal Cave", "Stages", "Bo", ""), ("Retro HUD", "UI", "Tess", "Red"), ("Retro HUD", "UI", "Tess", "Blue"), ("Retro HUD", "UI", "Tess", "Green"), ("Ocean Blue Samus", "Skins", "Ann", ""), ("Lo-fi Menu Music", "Audio", "Bo", ""), ("Golden Hour Final Destination", "Stages", "Mika", ""), ("Knit Yoshi", "Skins", "Tess", ""), ("Cleaner Damage Numbers", "UI", "Ann", ""), ("Winter Village", "Stages", "Bo", ""), ("Arcade Announcer", "Audio", "Mika", ""), ("Night Drive Captain Falcon", "Skins", "Tess", "")];
        return JsonSerializer.Serialize(new { mods = m.Select((x, i) => new { name = "mod" + i, title = x.Item1, enabled = i is not (2 or 4 or 5 or 9), category = x.Item2, author = x.Item3, group = x.Item4 == "" ? "" : "hud", group_title = x.Item4 == "" ? "" : "Retro HUD", part = x.Item4, gamebanana = (100 + i).ToString() }) });
    }
    static void People()
    {
        var c = s.Community; c.Enabled = c.AccountMode = c.AccountPage = true; c.RankedAsked = c.TopMasteryAsked = c.MasteryAsked = true; c.HasApp = true; c.IconBytes = ProfileChecks.StandIn;
        c.Me = new Profile { Username = "Player", Tag = 7 };
        (string N, int T, double R, int W, int L, string Tier, string C, string[] F)[] ps = [("Vex", 7, 2586, 91, 22, "Grandmaster", "#FF5A6A", ["Joker", "Pyra / Mythra"]), ("Harbor", 412, 2511, 140, 61, "Grandmaster", "#FF5A6A", ["Fox", "Wolf", "Falco"]), ("Nine Lives", 9, 2478, 88, 40, "Master", "#B98CFF", ["Steve"]), ("okaeri", 2210, 2440, 64, 31, "Master", "#B98CFF", ["Snake", "Samus"]), ("Player", 7, 2402, 53, 28, "Master", "#B98CFF", ["Mr. Game & Watch", "Sora"]), ("Juniper", 18, 2377, 71, 49, "Master", "#B98CFF", ["Peach", "Daisy"]), ("Marlow", 1234, 2350, 31, 12, "Diamond", "#6FD3FF", ["Kirby"]), ("Tycho", 88, 2318, 45, 30, "Diamond", "#6FD3FF", ["Roy", "Chrom"]), ("mossy", 5021, 2296, 39, 33, "Diamond", "#6FD3FF", ["Yoshi"]), ("Quill", 640, 2274, 27, 19, "Diamond", "#6FD3FF", ["Link", "Zelda"])];
        c.RankedRows = RankedBoard.Parse("[" + string.Join(",", ps.Select((p, i) => $"{{\"rank\":{i + 1},\"username\":\"{p.N}\",\"tag\":{p.T},\"rating\":{p.R},\"wins\":{p.W},\"losses\":{p.L},\"placed\":true,\"tier\":\"{p.Tier}\",\"tier_color\":\"{p.C}\",\"fighters\":[{string.Join(",", p.F.Select(f => $"{{\"fighter\":\"{f}\",\"games\":9}}"))}]}}")) + "]");
        string[] keys = ["jack", "fox", "pickel", "snake", "gamewatch", "peach", "kirby", "roy", "yoshi", "link"]; int[] pts = [48200, 40730, 32410, 26050, 21860, 18300, 14220, 10980, 7740, 5150];
        c.TopMastery = ps.Select((p, i) => new MasteryRow { Id = "p" + i, Name = p.N, Points = pts[i], Veteran = 1000, Pos = i + 1, MainFighter = keys[i] }).ToList();
        c.Mastery = Mastery.ParseServiceMe("[{\"fighter\":\"gamewatch\",\"points\":8300,\"veteran\":1000,\"total\":12400,\"games\":131,\"wins\":80},{\"fighter\":\"kirby\",\"points\":2100,\"veteran\":0,\"total\":2100,\"games\":37,\"wins\":15}]");
    }
    static void Hdr(string root)
    {
        foreach (string m in new[] { "hdr/ui", "hdr-assets", "hdr-stages" }) Directory.CreateDirectory(Path.Combine(root, "mods", m));
        File.WriteAllText(Path.Combine(root, "mods", "hdr", "ui", "hdr_version.txt"), "v0.50.12-beta\n"); File.WriteAllText(Path.Combine(root, "dump", "hdr", "installed.json"), "{\"version\": \"v0.50.12\", \"pin\": \"aa\"}");
    }
    static void News() => s.SetNews([
        new Notice { Id = "n0", Title = "Sample news post", Subtitle = "Made up for this demo", Text = "This is where the text of a news post goes.\n\nIts button can open a page of the launcher or a link.", Button = "Open Play", Page = "ranked", Url = "https://github.com/" },
        new Notice { Id = "n1", Title = "The new launcher is here", Text = "One launcher for Windows, Mac and Linux.\n\nEverything can be reached with a controller, from Play to Settings." , Button = "Read more", Url = "https://github.com/"},
        new Notice { Id = "n2", Title = "Host a private room", Text = "Send your friend the ten letters of the code." }, new Notice { Id = "n3", Title = "Browse mods from the launcher", Text = "Stages, skins and music." },
        new Notice { Id = "n4", Title = "Replays on your profile", Text = "Watch your ranked matches again." }, new Notice { Id = "n5", Title = "Launch presets", Text = "Keep a set of mods for each way you play." },
        new Notice { Id = "n6", Title = "Faster first start", Text = "Shaders are prepared before the game opens." }, new Notice { Id = "n7", Title = "Controls, drawn", Text = "See each button light up." }]);
    static void Tab(string name) { var tabs = ((Array)Get("_settingsTabs")!).Cast<object>().Select(t => (string)t.GetType().GetField("Name")!.GetValue(t)!).ToArray(); s.Activate("tab:" + Array.IndexOf(tabs, name)); }

    public static void Run(string[] a)
    {
        part = a[1]; outDir = Path.GetFullPath(a[2]); dry = a.Contains("dry"); Directory.CreateDirectory(outDir);
        string temp = part == "setup" ? Directory.CreateDirectory("/home/player").FullName : Directory.CreateTempSubdirectory("opensmash-demo-").FullName, root = Path.Combine(temp, "OpenSmash");
        AppBuilder.Configure<App>().With(OpenSmash.Program.OwnFont).UseSkia().UseHeadless(new AvaloniaHeadlessPlatformOptions { UseHeadlessDrawing = false }).SetupWithoutStarting();
        try
        {
            if (part == "setup") Setup(temp, root);
            else
            {
                Open(root, [], r => { if (part == "play") Hdr(r); });
                s.SetMods(Mods()); News(); People();
                var ready = ArenaChecks.States()["ready"]; if (part == "profile") { typeof(ArenaState).GetProperty("InstallDir", Any)!.SetValue(ready, ReplayPageChecks.Install(Path.Combine(temp, "arena"), 12)); ClassicSurface.Today = () => new(2026, 3, 14); }
                s.Arena.State = ready;
                typeof(Demo).GetMethod("Part_" + part, Any)!.Invoke(null, []);
            }
        }
        finally
        {
            if (film != null) { film.StandardInput.Close(); film.WaitForExit(); }
            File.WriteAllLines(Path.Combine(outDir, part + ".marks"), marks.Append($"{frame / (double)Fps:0.00}\tEND"));
            var mix = new double[(int)((frame / (double)Fps + 2) * 48000)];
            foreach (var (at, m, loud) in heard) { var g = MenuSounds.Leveled(m, loud); int n = g.Samples.Length / g.Channels; for (int i = 0; i < n * 48000L / g.Rate; i++) { int k = (int)(i * (long)g.Rate / 48000); long to = at * 48000L / Fps + i; if (k < n && to < mix.Length) mix[to] += g.Samples[k * g.Channels]; } }
            using var w = new BinaryWriter(File.Create(Path.Combine(outDir, part + ".s16"))); int total = (int)(frame * 48000L / Fps); for (int i = 0; i < total; i++) w.Write((short)Math.Clamp(mix[i], -32768, 32767));
            Console.WriteLine($"{part}: {frame / (double)Fps:0.0} s, {heard.Count} sounds"); window.Close(); if (part != "setup") Directory.Delete(temp, true);
        }
    }

    static string Focus()
    {
        string hover = (string)Get("_hover")!; int sel = (int)Get("_sel")!;
        if (s.HasPrompt || Get("_board") != null || Get("_folders") != null) return hover;
        if (Get("_openDropdownKey") != null) return "drop:" + Get("_dropdownHoverIndex");
        if (s.IsInstaller) return (string)Get("_setupSel")!;
        switch (s.CurrentView)
        {
            case "play": case "mods_home": return ((string[])Of("MenuChoices")!) is { Length: > 0 } mc ? mc[Math.Clamp(sel, 0, mc.Length - 1)] : "";
            case "news": return (bool)Get("_newsOpen")! ? (bool)Get("_newsOk")! ? "news:ok" : "news:open" : "news:" + Get("_newsSel");
            case "profile": return (bool)Get("_fighterPickOpen")! ? "comp:pick:" + (((System.Collections.IList)Call("FighterEntries")!)[(int)Get("_fighterSel")!] ?? "") : (string)Get("_profSel")!;
            case "presets": return At();
            case "setup_modding": var ids = (string[])Of("PluginActionIds")!; return ids[Math.Clamp(sel, 0, ids.Length - 1)];
            case "mods":
                if ((string)Get("_modBar")! is { Length: > 0 } bar) return bar;
                var acts = (string[])Get("ModActionIds")!; if (sel < acts.Length) return acts[sel];
                return (string)Get("_modPart")! switch { "remove" => "modremove:", "folder" => "modfolder:", "pick" => "modpick:dd:", "open" => "modopen:", _ => "modtoggle:" } + (sel - acts.Length);
            case "settings":
                if (s.InColumn) return "tab:" + Get("_settingsTab"); if (s.OnPadPage) return s.RemapFocus;
                if (((System.Collections.ICollection)Call("FocusItems")!).Count > 0) return hover;
                var rows = (Array)Call("GetVisibleSettings")!; return sel < rows.Length ? "set:" + Key(rows.GetValue(sel)!) : "";
            default: return hover;
        }
    }
    static string Key(object row) => (string)row.GetType().GetField("Key")!.GetValue(row)!;
    static object? Call(string m, params object?[] a) => typeof(ClassicSurface).GetMethod(m, Any)!.Invoke(s, a);
    static System.Drawing.RectangleF Rect(string id)
    {
        if (id.StartsWith("set:")) id = "set:" + Array.FindIndex(((Array)Get("_settings")!).Cast<object>().ToArray(), r => Key(r) == id[4..]);
        return ((List<(string Id, System.Drawing.RectangleF R)>)Get("_hits")!).LastOrDefault(h => h.Id == id || h.Id.StartsWith(id + ":")).R;
    }
    // to that button by the arrows, the way it lies
    static void To(string id)
    {
        string view = s.CurrentView, path = ""; var been = new HashSet<(string, char)>();
        for (int i = 0; i < 22 && Focus() != id; i++)
        {
            string on = Focus(); var a = Rect(on); var b = Rect(id); float dx = b.X + b.Width / 2 - a.X - a.Width / 2, dy = b.Y + b.Height / 2 - a.Y - a.Height / 2;
            var ways = on.StartsWith("set:") && id.StartsWith("set:") ? (order(on) < order(id) ? "D" : "U").ToList() : b.Width == 0 ? "DRUL".ToList() : "DRUL".OrderByDescending(c => c switch { 'D' => a.Bottom <= b.Y + 4 ? dy + 9999 : dy, 'U' => b.Bottom <= a.Y + 4 ? 9999 - dy : -dy, 'R' => dx, _ => -dx }).ToList();
            char way = ways.FirstOrDefault(c => !been.Contains((on, c)), 'D'); bool d = dry; P1(way); been.Add((on, way)); path += way; if (dry) path += "(" + Focus() + ")"; if (view != s.CurrentView) break;
        }
        if (Focus() != id) { Console.WriteLine($"!! {id} NOT REACHED {path}, on {Focus()}; there: {string.Join(" ", ((List<(string Id, System.Drawing.RectangleF R)>)Get("_hits")!).Select(h => h.Id).Distinct())}"); }
        else if (dry) Console.WriteLine($"{frame / (double)Fps,7:0.0} to {id} by {path}");
    }
    static int order(string id) => Array.FindIndex(((Array)Call("GetVisibleSettings")!).Cast<object>().ToArray(), x => "set:" + Key(x) == id);
    static void P1(char c) { string b = c switch { 'U' => "dpup", 'D' => "dpdown", 'L' => "dpleft", _ => "dpright" }; pads.Held.Add(b); Wait(5.0 / Fps); pads.Held.Remove(b); Wait(.22); }
    static void Do(string id, double after = 0) { To(id); Wait(.12); P("A"); Wait(after); }

    static void Part_play()
    {
        s.Navigate("play"); Quiet(3); s.StartEntrance(); Roll(); Mark("Opening and Play"); Wait(3);
        P("RDLU."); Mark("Ranked"); P("A.RDL."); P("B"); Mark("HDR"); P("DA.RDU"); P("B"); Mark("Vanilla"); P("RA.DRL");
        Mark("Private room"); P("A.D"); P("A"); Type("3Z00003F43"); P("A."); P("BB"); Mark("Starting the game"); P("U"); s.Sound(MenuSound.Start); s.StartingGame = true; Wait(2.6); if (dry) Snap(); s.StartingGame = false; s.Sound(MenuSound.Back); Wait(1); P("B"); Mark("Modded"); P("UA.DRDLU"); P("B"); Mark("Quit question"); P("S.B"); P("r"); Wait(.1);
    }
    static void Part_mods()
    {
        s.ActionRequested += id => { if (id is "act:remove" or "act:add" or "act:share") typeof(MainWindow).GetMethod("Action", Any)!.Invoke(window, [id]); else if (id == "act:setup") s.Navigate("setup_modding"); };
        s.Navigate("mods"); Quiet(3); Roll(); Mark("Mods"); Wait(1); P("DDDD.A.A."); 
        Mark("Search mods"); P("X"); Type("retro"); P("S.B."); Mark("Remove a mod"); P("DY.B");
        Mark("Add mods"); Do("act:add", .3); P("LR"); P("A."); P("DU."); To("folder:cancel"); P("A");
        Mark("Share mods"); Do("act:share", .4); P("DB");
        Mark("Plugins"); Do("act:setup", .4); P("DD."); P("B");
        Mark("Presets"); Do("act:presets", .3); P("A."); To("ps:ask:name"); P("A"); Type("tournament"); P("S"); Do("ps:ask:current", .3); P("A"); P("DD.A."); P("BB"); To("act:browse"); Wait(.3);
    }
    static void Part_browse()
    {
        foreach (var m in new[] { MenuSound.Move, MenuSound.Choose, MenuSound.Back, MenuSound.Page, MenuSound.Question, MenuSound.Type, MenuSound.Done }) File.WriteAllBytes(Path.Combine(outDir, m + ".wav"), MenuSounds.Wave(m, 1));
        void Shot(string n) { Quiet(1.2); using var f = window.CaptureRenderedFrame(); f!.Save(Path.Combine(outDir, "browse-" + n + ".png")); }
        s.Navigate("mods_browser"); Set("_marketplaceReady", true); Set("_marketplaceSigns", ""); Quiet(1);
        foreach (var f in typeof(ClassicSurface).GetFields(Any).Where(f => f.Name.Contains("marketplace", StringComparison.OrdinalIgnoreCase))) Console.WriteLine(f.Name + " = " + (f.IsStatic ? "" : f.GetValue(s)));
        s.MarketplacePad("Install", ""); Shot("install"); s.MarketplacePad("Install", "Clear"); Shot("clear"); s.MarketplacePad("Remove", "Clear"); Shot("remove");
        typeof(MainWindow).GetMethod("AskMarketplaceInstall", Any)!.Invoke(window, ["742455", "Shadow Knight Marth", "22 MB"]); Shot("ask"); s.Activate("modal:no");
        s.MarketplacePad("Install", ""); pads.Held.Add("west"); Quiet(.3); pads.Held.Clear(); Shot("key0"); if (Get("_board") == null) Call("OpenBoard", "Search", "", 40, false, (Action<string>)(_ => { }), false); Shot("key0");
        foreach (var c in "marth") { s.Activate("key:" + c); Shot("key-" + c); }
    }
    static void Part_news() { s.Navigate("news"); Quiet(3); Roll(); Mark("News"); Wait(.8); P("RDLU"); Mark("A news post"); P("A-"); P(">."); P("B."); P("r"); Wait(.1); }
    static void Part_profile()
    {
        s.Navigate("profile"); Quiet(3); Roll(); Mark("Profile, ranked"); Wait(1.6); Mark("Mastery"); P(">."); Mark("Fighter list"); P("DR"); To("comp:fighter"); P("A"); if (dry) Snap(); P("DDRR."); if (dry) Snap(); P("B"); Mark("Replays"); To("comp:tab:replays"); P("DDDDD."); if (dry) Snap(); To("comp:replay:0"); 
        Mark("Replay viewer"); P("A"); Wait(4.5); if (dry) Snap(); P(">"); Wait(1.5); P("Y."); P("Y"); P("S-"); P("B"); P("BB"); Wait(.3);
    }
    static void Cat(string name) { Mark("Settings, " + name); for (int i = 0; i < 4 && s.CurrentView == "settings" && !s.InColumn; i++) P("B"); var tabs = Names(); int want = Array.IndexOf(tabs, name); for (int i = 0; i < 12 && (int)Get("_settingsTab")! != want; i++) P1((int)Get("_settingsTab")! < want || want == 0 && false ? 'D' : 'U'); Wait(.5); if (!s.InColumn || (int)Get("_settingsTab")! != want) Console.WriteLine("!! tab " + name); }
    static string[] Names() => ((Array)Get("_settingsTabs")!).Cast<object>().Select(t => (string)t.GetType().GetField("Name")!.GetValue(t)!).ToArray();
    static void Rows(int n) { for (int i = 0; i < n; i++) P1('D'); Wait(.3); }
    static void Part_settings()
    {
        string file = File.ReadLines(Path.Combine((string)typeof(ArenaChecks).GetMethod("Recordings", Any)!.Invoke(null, [])!, "settings.jsonl")).First(l => l.Contains("\"groups\""));
        s.ArenaRowsRead(ArenaSettings.Parse(file)!); s.SetUpdateResult("available", "", "", "", 2);
        s.SetStorageResult("dump: /home/player/OpenSmash/dump\nbuild: /home/player/OpenSmash/build");
        s.Navigate("settings"); Quiet(3); if (dry) for (int q = 0; q < Names().Length; q++) { s.Activate("tab:" + q); Quiet(.3); Console.WriteLine(Names()[q] + ": " + string.Join(" ", ((Array)Call("GetVisibleSettings")!).Cast<object>().Select(Key))); } s.Navigate("play"); Quiet(.5); s.Navigate("settings"); Quiet(2); s.Activate("tab:0"); Quiet(1); for (int q = 0; q < 3 && !s.InColumn; q++) { pads.Held.Add("east"); Quiet(.3); pads.Held.Clear(); Quiet(1); } Roll(); Mark("Settings, Game"); Wait(1); P("R"); To("set:ui_language"); P("A.DDD"); P("B"); To("set:volume"); P("ALLLLA"); To("set:volume"); P("B");
        Cat("Display & Graphics"); P("R"); Rows(3); Rows(11); P("B"); 
        Cat("Controls"); P("R"); P("DDRRU."); if (dry) Snap(); To("sticks:open"); P("A."); P("RDDU"); Wait(.6); P("B"); To("remap:pads"); P("A."); if (dry) Console.WriteLine(Focus()+" "+string.Join(" ", ((List<(string Id, System.Drawing.RectangleF R)>)Get("_hits")!).Select(h => h.Id).Distinct())); Mark("Settings, Controls: keyboard"); s.Activate("remap:pad:keyboard"); Wait(1.2); P("DDRR."); s.Activate("remap:pads"); Wait(.3); s.Activate("remap:pad:0"); Wait(.3);
        Cat("Online"); P("R"); P("A."); P("DD."); P("B"); Rows(3); P("B");
        Cat("Privacy"); P("R."); P("B"); if (Names().Contains("SSBU Arena")) { Cat("SSBU Arena"); P("R"); Rows(8); P("B"); }
        Cat("Update"); P("R."); P("B"); Cat("DLC"); P("R."); P("B"); Cat("Storage"); P("R."); P("B"); Wait(.3);
    }
    static void Setup(string temp, string root)
    {
        string games = Path.Combine(temp, "Games", "Switch"), keys = Path.Combine(temp, "Games", "Keys"); Directory.CreateDirectory(games); Directory.CreateDirectory(keys); Directory.CreateDirectory(Path.Combine(temp, "Games", "Firmware")); Directory.CreateDirectory(Path.Combine(temp, "Games", "Music")); File.WriteAllText(Path.Combine(keys, "prod.keys"), "x"); File.WriteAllText(Path.Combine(games, "made up.nsp"), "");
        Open(root, ["--first-run"]); s.SetBootstrapParent("/home/player/Games"); s.SpaceForTest = _ => 500; Quiet(2); s.StartEntrance(); Roll(); Mark("Setup, first start"); Wait(2.6); P("DU."); To("bootstrap:download");
        s.Sound(MenuSound.Choose); s.StartBootstrap(); for (int i = 0; i <= 100; i += 2) { s.BootstrapProgress(new BootstrapProgress("download", i, 100)); Wait(.05); } Wait(.4); window.Close();
        pads = new(); bool d = dry; Open(root, ["--project", root]); s.ActionRequested += id => { if (s.FoldersHere && id.StartsWith("pick:")) typeof(MainWindow).GetMethod("Action", Any)!.Invoke(window, [id]); };
        s.SetFolder("game", Path.Combine(temp, "Games")); Quiet(2); s.SetFolder("game", ""); Mark("Setup, game files"); Wait(1); s.SetFolder("game", Path.Combine(temp, "Games")); To("pick:game"); P("A."); P("DU"); To("folder:cancel"); P("A"); s.SetFolder("game", games); s.SetFolder("keys", keys); Wait(1);
        Mark("Setup, options"); P("r"); P("DDD."); P("l"); Mark("Setup, building"); s.Sound(MenuSound.Choose); s.BeginInstall(); Wait(.4);
        for (int i = 1; i <= 8; i++) { s.ReceiveInstallLine($"[{i}/8] " + new[] { "Check your files", "Unpack the game", "Read the code", "Translate the code", "Prepare the graphics", "Compile the game", "Compile the menus", "Link" }[i - 1]); for (int k = 0; k < 6; k++) { s.ReceiveInstallLine($"  part {k + 1} of 6"); Wait(.08); } }
        P("r"); Wait(.8); P("B"); P("B"); Wait(1);
    }
}
