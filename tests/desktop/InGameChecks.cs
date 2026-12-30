using System.IO.MemoryMappedFiles;
using System.IO.Pipes;
using System.Reflection;
using Avalonia.Input;
using Avalonia.Threading;
using OpenSmash;
using OpenSmash.Launcher;
using OpenSmash.Visuals;
using Place = OptionEdgeChecks.Place;

// The launcher's pages in the game's window (Visuals/InGame.cs, GamePages.cs, MainWindow.InGame.cs), with the game's end made up here: the
// memory and the pipe as runtime/gpu_pages.c uses them. --in-game runs only this; OPENSMASH_TEST_SCREENSHOT: the picture the game gets.
static class InGameChecks
{
    static readonly List<string> Failed = [];
    static void Check(bool ok, string message, string found = "") { Console.WriteLine((ok ? "PASS " : "FAIL ") + message + (ok || found == "" ? "" : "   (" + found + ")")); if (!ok) Failed.Add(message); }

    public static void Run(string temporary)
    {
        if (OperatingSystem.IsMacOS()) return;   // (not there yet)
        temporary = Path.Combine(temporary, "in-game"); Directory.CreateDirectory(temporary); Failed.Clear();
        foreach (var part in new Action<string>[] { Pages, Replays, Carried, Choices })
            try { part(temporary); } catch (Exception e) { Check(false, part.Method.Name + " ended early", (e.InnerException ?? e).ToString()); }
        if (Failed.Count > 0) throw new Exception($"FAIL {Failed.Count} of the pages in the game:\n" + string.Join("\n", Failed));
    }

    static MemoryMappedViewAccessor Memory(GamePages pages, out IDisposable held)
    {
        string name = pages.Name.Split('|')[0];
        var file = OperatingSystem.IsWindows() ? MemoryMappedFile.OpenExisting(name) : MemoryMappedFile.CreateFromFile(name, FileMode.Open);
        held = file; return file.CreateViewAccessor(0, GamePages.PicturesAt + 3L * GamePages.MostWide * GamePages.MostHigh * 4);
    }

    static void Pages(string temporary)
    {
        using var p = new Place(temporary, "pages"); var asked = new List<string>(); p.S.ActionRequested += asked.Add; p.S.WipeWhenFrozen = false;
        using var pages = GamePages.Create()!; using var memory = Memory(pages, out var held); using var _ = held;
        p.S.GameRunning = true; p.Frame(); bool shut = (bool)typeof(ClassicSurface).GetProperty("Busy", BindingFlags.Instance | BindingFlags.NonPublic)!.GetValue(p.S)!;
        p.S.GameBegins(); p.S.OpenInGame(1920, 1080, false, pages.PadSource);
        Check(shut && p.S.InGame && p.S.CurrentView == "settings", "Esc opens the settings the first time, and nothing there is shut for the game's sake", p.S.CurrentView);
        void Frame(int w = 1920, int h = 1080) { p.S.FrozenTime += 1; p.S.InvalidateVisual(); p.S.FrameInGame(w, h, pages); }
        Frame(); int middle = memory.ReadInt32(8), at = middle & 3;
        Check((middle & 4) != 0 && memory.ReadInt32(16 + at * 8) == 1920 && memory.ReadInt32(20 + at * 8) == 1080, "the game gets a picture of its own size", $"{middle}");
        // (the settings' page: its purple band is in the picture, as RGBA, and every point is solid)
        var line = new byte[1920 * 4]; memory.ReadArray(GamePages.PicturesAt + (long)at * GamePages.MostWide * GamePages.MostHigh * 4 + 120 * 1920 * 4, line, 0, line.Length);
        int o = 1300 * 4; Check(line[o + 3] == 255 && line[o + 2] > line[o] && line[o] > line[o + 1], "with the page in it, red first", $"{line[o]} {line[o + 1]} {line[o + 2]} {line[o + 3]}");
        Shot(memory, at);
        Frame(1000, 1000); Frame(1000, 1000); int next = memory.ReadInt32(8) & 3; Check(memory.ReadInt32(16 + next * 8) == 992 && memory.ReadInt32(20 + next * 8) == 558, "in a square window it is as wide as fits", $"{memory.ReadInt32(16 + next * 8)}");
        Frame();

        p.S.ChangeSetting("volume", "40"); Check(p.Text("display.ini").Contains("volume = 40") && asked.Contains("game:settings") && p.S.GameWants.Count == 0, "Volume is saved, the game is told, and nothing needs a restart");
        asked.Clear(); p.S.KeyInGame(27, true, 0); Check(asked.SequenceEqual(["game:back"]), "Esc goes back to the game", string.Join(",", asked));
        asked.Clear(); p.S.ChangeSetting("language", "ja"); p.S.KeyInGame(27, true, 0); Frame();
        Check(p.S.HasPrompt && !asked.Contains("game:back"), "after the game's language was changed it asks about a restart first");
        p.S.Activate("modal:yes"); Check(asked.Contains("game:again"), "and restarts", string.Join(",", asked));

        // the mouse and typing
        p.S.CloseInGame(); p.S.OpenInGame(1920, 1080, true, pages.PadSource); Frame(); Check(p.S.CurrentView == "play", "the main menu's button opens the front page", p.S.CurrentView);
        var hit = ((List<(string Id, System.Drawing.RectangleF R)>)p.Get("_hits")).Last(h => h.Id == "nav:news").R; double x = (hit.X + hit.Width / 2) / 1920, y = (hit.Y + hit.Height / 2) / 1080;
        p.S.MouseInGame(x, y, 0); p.S.MouseInGame(x, y, 1); p.S.MouseInGame(x, y, 2); Check(p.S.CurrentView == "news", "a click on News opens it", p.S.CurrentView);
        asked.Clear(); p.S.Activate("game:leave"); Check(asked.Contains("game:leave"), "the x at the top asks to leave");

        // the window has everything back
        p.S.CloseInGame(); Check(!p.S.InGame && p.S.GameRunning, "closed, the game still runs"); p.S.GameRunning = false; p.Frame();
        Check(p.S.Bounds.Width == p.Window.ClientSize.Width, "and the page is as large as its window again", $"{p.S.Bounds.Width}");
    }

    // A recorded match plays in the game's window as it does in the launcher's own, and "Watch in the game" asks first: that is another start.
    static void Replays(string temporary)
    {
        using var p = new Place(temporary, "replays"); var asked = new List<string>(); p.S.ActionRequested += asked.Add; bool here = ClassicSurface.ReplayGameHere; ClassicSurface.ReplayGameHere = true;
        try
        {
            p.S.ArenaSupported = true; p.S.Arena.State = ReplayPageChecks.State(ReplayPageChecks.Install(Path.Combine(p.Root, "arena"), 3));
            using var pages = GamePages.Create()!; using var memory = Memory(pages, out var held); using var _ = held;
            void Wait(Func<Task> work) { for (int i = 0; i < 1000 && !work().IsCompleted; i++) { Thread.Sleep(10); Dispatcher.UIThread.RunJobs(); } Dispatcher.UIThread.RunJobs(); }
            void Frame(double after) { p.S.FrozenTime += after; p.S.InvalidateVisual(); p.S.FrameInGame(1920, 1080, pages); }
            p.S.GameRunning = true; p.S.GameBegins(); p.S.OpenInGame(1920, 1080, false, pages.PadSource); p.S.Navigate("profile"); Frame(1); p.S.Activate("comp:tab:replays"); Wait(() => p.S.ReplayWork); Frame(1);
            p.S.Activate("comp:replay:0"); Wait(() => p.S.ReplayWork); Wait(() => p.S.ReplayModelWork); Frame(.5);
            Check(p.S.CurrentView == "replay" && (bool)p.Get("_replayPlays"), "a match opens from Profile and plays", p.S.CurrentView);
            double from = (double)p.Get("_replayPos"); int shown = memory.ReadInt32(8); Frame(.05);
            Check((double)p.Get("_replayPos") > from && memory.ReadInt32(8) != shown, "it goes on from picture to picture", $"{from} {p.Get("_replayPos")}");
            p.S.KeyInGame(13, true, 0); Frame(.1); Check(!(bool)p.Get("_replayPlays"), "Enter pauses it");
            p.S.Activate("replay:game"); Check(asked.Any(a => a.StartsWith("replay:game:")), "and it can be watched in the game");
            var again = typeof(MainWindow).GetMethod("StartsAgain", BindingFlags.Static | BindingFlags.NonPublic)!; Check((bool)again.Invoke(null, ["replay:game:m00.ssbv"])!, "which closes the game that runs and starts it on the match");
            p.S.KeyInGame(27, true, 0); Frame(.1); Check(p.S.InGame && p.S.CurrentView == "profile", "Esc goes back to the list", p.S.CurrentView);
        }
        finally { ClassicSurface.ReplayGameHere = here; }
    }

    static void Shot(MemoryMappedViewAccessor memory, int at)
    {
        if (Environment.GetEnvironmentVariable("OPENSMASH_TEST_SCREENSHOT") is not { } to) return;
        var all = new byte[1920 * 1080 * 4]; memory.ReadArray(GamePages.PicturesAt + (long)at * GamePages.MostWide * GamePages.MostHigh * 4, all, 0, all.Length);
        using var image = SkiaSharp.SKImage.FromPixelCopy(new SkiaSharp.SKImageInfo(1920, 1080, SkiaSharp.SKColorType.Rgba8888, SkiaSharp.SKAlphaType.Premul), all);
        Directory.CreateDirectory(Path.GetDirectoryName(to)!); using var file = File.Create(Path.Combine(Path.GetDirectoryName(to)!, "in-game.png")); image.Encode().SaveTo(file);
    }

    // What the game writes comes here in order, also from a second game after the first; what the launcher orders lies where the game looks.
    static void Carried(string temporary)
    {
        using var pages = GamePages.Create()!; using var memory = Memory(pages, out var held); using var _ = held;
        Check(memory.ReadUInt32(0) == GamePages.Magic && memory.ReadInt32(8) == 1, "the memory begins as the game expects it");
        var said = new List<GamePages.Note>(); var listens = Task.Run(() => pages.Listen(n => { lock (said) said.Add(n); }));
        void Until(int n) { for (int i = 0; i < 200; i++) { lock (said) if (said.Count >= n) return; Thread.Sleep(10); } }
        for (int game = 0; game < 2; game++)
        {
            using var pipe = new NamedPipeClientStream(".", pages.Name.Split('|')[1], PipeDirection.Out); pipe.Connect(3000);
            byte[] both = [.. new[] { 1, 1920, 1080, 0, 4, 13, 1, 0 }.SelectMany(BitConverter.GetBytes)];
            pipe.Write(both, 0, 20); pipe.Flush(); Thread.Sleep(20); pipe.Write(both, 20, 12); pipe.Flush(); Until(game * 3 + 2);
            pipe.Dispose(); Until(game * 3 + 3);
        }
        lock (said) Check(said.Select(n => (int)n.What).SequenceEqual([1, 4, 2, 1, 4, 2]) && said[1].A == 13, "notes come whole and in order, and a game that ends closes the pages", string.Join(",", said));
        for (int i = 0; i < 33; i++) pages.Send(GamePages.Order.Settings); pages.Send(GamePages.Order.Quit);
        Check(memory.ReadInt32(12) == 34 && memory.ReadInt32(GamePages.OrdersAt + 33 % 32 * 16) == 3, "orders go round their ring");

        int pad = GamePages.PadsAt + GamePages.PadSize; memory.WriteArray(pad, "Pad ü"u8.ToArray(), 0, 6); memory.WriteArray(pad + 96, "xbox360"u8.ToArray(), 0, 7); memory.WriteArray(pad + 120, "0300"u8.ToArray(), 0, 4);
        memory.Write(pad + 160, 1); memory.Write(pad + 164, 1u | 1u << 11 | 1u << 31); memory.Write(pad + 168, -5); memory.Write(pad + 180, 7);
        using var source = pages.PadSource(); var one = source.Pads();
        Check(one is [{ Id: 2, Name: "Pad ü", Type: "xbox360", Guid: "0300" }] && source.Pressed(2).SetEquals(["south", "dpup", "righttrigger"]) && source.Stick(2, false) == (-5, 0) && source.Stick(2, true) == (0, 7) && source.Pressed(1).Count == 0,
            "a controller is read as the game has it", string.Join(",", source.Pressed(2)));
        pages.Dispose(); Check(source.Pads().Count == 0 && listens.Wait(3000), "and is gone with the game");
        if (!OperatingSystem.IsWindows()) Check(!pages.Name.Split('|').Any(File.Exists), "with nothing left behind");
    }

    // The switch, off by default, and what may be done beside a game.
    static void Choices(string temporary)
    {
        using var p = new Place(temporary, "switch"); var one = typeof(MainWindow).GetProperty("OneProgram", BindingFlags.Instance | BindingFlags.NonPublic)!;
        Check(p["in_game"] == "off" && one.GetValue(p.Window) is false, "a launcher and a game, unless it is switched on");
        p.S.ChangeSetting("in_game", "on"); Check(p.Text("launcher.ini").Contains("in_game = 1") && one.GetValue(p.Window) is true, "switched on it is remembered", p.Text("launcher.ini"));
        p.Open(); Check(p["in_game"] == "on", "and there the next time");
        var beside = typeof(MainWindow).GetMethod("BesideGame", BindingFlags.Static | BindingFlags.NonPublic)!; bool Beside(string id) => (bool)beside.Invoke(null, [id])!;
        foreach (string id in new[] { "play", "hdr:play", "hdr:install", "room:host", "room:join", "act:add", "act:remove", "act:build", "act:refresh", "mods:update", "modvariant:x", "update:apply", "update:build", "storage:move", "storage:shaders", "dlc:files", "settings:game", "arena:play", "arena:install", "replay:game:x", "something new" })
            Check(!Beside(id), id + " is not done beside a game");
        foreach (string id in new[] { "mods:refresh", "act:setup", "community:profile", "modfolder:x", "update:check", "arena:board", "hdr:page" }) Check(Beside(id), id + " is done beside it");
    }
}
