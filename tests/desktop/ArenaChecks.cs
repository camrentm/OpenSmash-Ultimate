using System.Reflection;
using Avalonia.Headless;
using OpenSmash;
using OpenSmash.Core;
using OpenSmash.Core.Arena;
using OpenSmash.Launcher;
using OpenSmash.Visuals;

// The Play page's Ranked card (Visuals/ArenaArtwork.cs, MainWindow.Arena.cs) without SSBU-Arena.exe: its states are made with
// OpenSmash.Core.Arena's own builders from the recorded lines of tests/core/arena, as tests/launcher_settings/ArenaUiTests.cs.
static class ArenaChecks
{
    const BindingFlags Any = BindingFlags.Instance | BindingFlags.Static | BindingFlags.NonPublic | BindingFlags.Public;
    const string Exe = @"D:\Games\SSBU Arena\SSBU-Arena.exe";
    static void Check(bool ok, string what) { if (!ok) throw new Exception("FAIL " + what); Console.WriteLine("PASS " + what); }
    static ArenaLine Line(string json) => ArenaLine.Parse(json)!;
    static void Set(object o, string name, object? v) => o.GetType().GetProperty(name, Any)!.SetValue(o, v);

    static string Recordings()
    {
        for (var d = new DirectoryInfo(AppContext.BaseDirectory); d != null; d = d.Parent)
            if (Directory.Exists(Path.Combine(d.FullName, "tests", "core", "arena"))) return Path.Combine(d.FullName, "tests", "core", "arena");
        throw new DirectoryNotFoundException("tests/core/arena");
    }

    static Dictionary<string, ArenaState> States()
    {
        string status = File.ReadLines(Path.Combine(Recordings(), "status_v2.jsonl")).First(l => l.Contains("\"status\""));
        ArenaState Installed(ArenaRelease? latest, string? line = null) => ArenaCard.FromInstall(Line(line ?? status), SemVer.Parse("0.2.80"), Exe, latest);
        ArenaRelease Release(bool required) => new() { Tag = "v0.2.81", Version = SemVer.Parse("0.2.81"), Required = required };
        var none = ArenaCard.FromInstall(null, null, null, Release(false));
        Set(none, "HintDrive", @"D:\"); Set(none, "HintFreeGb", 182.4);
        var full = ArenaCard.FromInstall(null, null, null, Release(false));
        Set(full, "HintDrive", @"D:\"); Set(full, "HintFreeGb", 4.7);
        var installing = ArenaCard.Apply(ArenaCard.Begin(none, "install"), Line("{\"v\":1,\"ev\":\"progress\",\"phase\":\"build\",\"step\":\"compile\",\"title\":\"Compile the game\",\"percent\":47.3,\"eta_s\":1140,\"detail\":\"545/1153\"}"));
        var ready = Installed(null);
        var starting = ArenaCard.ApplyPlay(ArenaCard.BeginPlay(ready, "play", true), Line("{\"v\":2,\"ev\":\"progress\",\"phase\":\"shaders\",\"title\":\"Compiling the shaders\",\"percent\":63.4,\"eta_s\":60}"));
        ArenaState PlayError(string json) => ArenaCard.ApplyPlay(starting, Line(json));
        var signIn = ArenaCard.Failed(ArenaCard.BeginPlay(ready, "play", true), ArenaCodes.NoPass, "Sign in to OpenSmash to play SSBU Arena online (or play offline)");
        Set(signIn, "Offer", ArenaOffer.SignIn); Set(signIn, "Progress", null);
        return new()
        {
            ["checking"] = new ArenaState(),
            ["not-installed"] = none,
            ["not-installed-full-disk"] = full,
            ["installing"] = installing,
            ["incomplete"] = Installed(null, status.Replace("\"ready\":true", "\"ready\":false")),
            ["update-available"] = Installed(Release(false)),
            ["update-required"] = Installed(Release(true)),
            ["ready"] = ready,
            ["starting"] = starting,
            ["starting-ticket"] = ArenaCard.ApplyPlay(ArenaCard.BeginPlay(ready, "play", true), Line("{\"v\":2,\"ev\":\"progress\",\"phase\":\"ticket\",\"title\":\"Online pass\"}")),
            ["playing"] = ArenaCard.ApplyPlay(starting, Line("{\"v\":2,\"ev\":\"play\",\"state\":\"game_started\",\"online\":true,\"pid\":4242}")),
            ["error-arena-menu"] = PlayError("{\"v\":2,\"ev\":\"error\",\"ok\":false,\"code\":53,\"error\":\"arena_menu\",\"msg\":\"The Arena menu files are missing\",\"action\":\"repair-files\"}"),
            ["error-opensmash-data"] = PlayError("{\"v\":2,\"ev\":\"error\",\"ok\":false,\"code\":15,\"error\":\"opensmash_data_damaged\",\"msg\":\"OpenSmash's data.arc is not the one of its game update (13.0.5)\",\"action\":\"opensmash_files\"}"),
            ["error-disk-space"] = ArenaCard.Apply(installing, Line("{\"v\":1,\"ev\":\"error\",\"ok\":false,\"code\":13,\"error\":\"disk_space\",\"msg\":\"Not enough free space on D:\",\"need_gb\":9,\"free_gb\":3.2,\"drive\":\"D:\\\\\"}")),
            ["error-sign-in"] = signIn,
            ["blocked-by-windows"] = Blocked(),
        };
        ArenaState Blocked()
        {
            var s = Installed(null); Set(s, "Play", new ArenaPlayInfo { Hint = "smart_app_control" });
            return s;
        }
    }

    public static void Run(string root, string? screenshotDir)
    {
        string? shots = screenshotDir == null ? null : Directory.CreateDirectory(Path.Combine(screenshotDir, "arena")).FullName;
        var window = new MainWindow([], root, enableBackgroundActions: false);
        window.Show(); window.Width = 1440; window.Height = 810;
        var surface = window.Surface; surface.FrozenTime = 10;
        var hits = (List<(string Id, System.Drawing.RectangleF R)>)typeof(ClassicSurface).GetField("_hits", Any)!.GetValue(surface)!;
        void Frame(string name)
        {
            surface.FrozenTime += 5; surface.InvalidateVisual();
            using var frame = window.CaptureRenderedFrame();
            if (shots != null) frame!.Save(Path.Combine(shots, name + ".png"));
        }
        string[] Shown() => hits.Select(h => h.Id).Where(id => id == "play:arena" || id.StartsWith("arena:")).Distinct().ToArray();
        var states = States();
        void Show(string name) { surface.OpenPlayMenu("arena"); surface.Arena.State = states[name]; surface.Arena.PlayBusy = name is "playing" or "starting" or "starting-ticket"; }
        var asked = new List<string>(); surface.ActionRequested += asked.Add;

        surface.ArenaSupported = false; surface.Navigate("play"); Frame("off-windows");
        surface.Activate("play:arena");
        Check(Shown().Length == 0 && asked.Count == 0, "the Ranked card is not there and does nothing where SSBU Arena does not run");

        surface.ArenaSupported = true; surface.HdrSupported = true;   // (as on Windows, whatever this test runs on)
        surface.Activate("nav:mods"); asked.Clear(); surface.Activate("nav:play");
        Check(asked.SequenceEqual(["arena:look"]), "opening the Play page looks at SSBU Arena's install again");

        // the main button does what the state asks for, the others keep their own id
        void Buttons(string state, params string[] expected)
        {
            Show(state); Frame("wide-" + state); asked.Clear();
            foreach (var id in Shown()) surface.Activate(id);
            Check(asked.SequenceEqual(expected), $"Ranked, {state}: {string.Join(" ", asked)}");
        }
        surface.Community.AccountMode = false;
        Buttons("checking"); Buttons("playing");
        Buttons("not-installed", "arena:install"); Buttons("not-installed-full-disk", "arena:install", "arena:folder"); Buttons("incomplete", "arena:install");
        Buttons("installing", "arena:cancel"); Buttons("starting", "arena:cancel"); Buttons("starting-ticket", "arena:cancel");
        Buttons("update-available", "arena:update", "arena:play"); Buttons("update-required", "arena:update");
        Buttons("ready", "arena:play", "arena:offline");
        Buttons("error-sign-in", "arena:signin", "arena:offline", "arena:logs", "arena:details");
        Buttons("error-disk-space", "arena:retry", "arena:details");
        // the two choices that stay in the launcher
        surface.Community.HasApp = true; Show("ready"); Frame("wide-ready-leaderboard");
        Check(hits.Any(h => h.Id == "play:arena:board") && hits.Any(h => h.Id == "play:arena:settings"), "Ranked, ready: the leaderboard and the settings are there too");
        surface.Activate("play:arena:settings"); Check(surface.CurrentView == "settings", "Ranked's Settings opens Settings"); surface.Navigate("play");
        surface.Community.HasApp = false; asked.Clear();
        surface.Community.AccountMode = true;
        Buttons("ready", "arena:signin", "arena:offline"); Buttons("update-available", "arena:update", "arena:signin");
        surface.Community.AccountMode = false;
        surface.GameRunning = true; Buttons("ready"); surface.GameRunning = false;
        Show("ready"); surface.Arena.PlayBusy = true; Frame("wide-window-open"); asked.Clear(); foreach (var id in Shown()) surface.Activate(id);
        Check(asked.Count == 0, "Ranked: no second start while SSBU Arena's window is open");

        // every size of the window: the main button is there and no two buttons overlap, in English and in the longest languages
        foreach (var language in new[] { "en", "de", "fr", "ja" })
        {
            UiLocale.Select(language);
            foreach (var (w, h) in new[] { (1440, 810), (1280, 720), (960, 540), (960, 1040), (800, 1000) })
            {
                window.Width = w; window.Height = h;
                foreach (var name in states.Keys)
                {
                    Show(name); Frame($"{language}-{w}x{h}-{name}");
                    var card = hits.Where(x => x.Id == "play:arena" || x.Id.StartsWith("arena:")).ToArray();
                    bool apart = card.All(a => a.R.Left >= 0 && a.R.Right <= w && a.R.Bottom <= h && card.All(b => a.Id == b.Id || !a.R.IntersectsWith(b.R)));
                    if (!apart || (name is not ("checking" or "playing") && !card.Any(x => x.Id == "play:arena"))) Check(false, $"Ranked buttons, {language} {w}x{h} {name}");
                }
            }
        }
        Check(true, "Ranked buttons fit every window size in English, German, French and Japanese");
        UiLocale.Select("en"); window.Width = 1440; window.Height = 810;

        // the window's side, with a hand-off that finds no install (nothing of this PC's SSBU Arena is asked)
        surface.ActionRequested -= asked.Add;
        var arena = new ArenaHandoff(root, new ArenaOptions { InstallPathFile = Path.Combine(root, "no_install_path.txt"), CacheDir = Path.Combine(root, "arena_cache"), Windows = true });
        window.ArenaAttach(root, arena);
        void Now(string name) => typeof(MainWindow).GetMethod("ArenaShow", Any)!.Invoke(window, [states[name]]);
        Now("ready"); surface.GameRunning = true;
        window.ArenaAction("arena:play").GetAwaiter().GetResult();
        Check(surface.Arena.Note == "Close OpenSmash's game to play SSBU Arena." && !arena.PlayBusy, "SSBU Arena does not start while OpenSmash's game runs");
        surface.GameRunning = false;
        Now("playing");
        Check(!window.IsVisible && surface.Arena.Note == "", "the launcher is hidden while SSBU Arena's game runs");
        Now("ready");
        Check(window.IsVisible, "the launcher comes back when SSBU Arena's game closes");
        Now("starting");
        Check((bool)typeof(MainWindow).GetMethod("ArenaInTheWay", Any)!.Invoke(window, null)! && surface.HasPrompt, "OpenSmash's game does not start while SSBU Arena starts");
        surface.Activate("modal:no");
        Now("installing"); Now("ready");
        Check(surface.Arena.Note == "SSBU Arena is installed.", "the end of an install is said on the card");

        // Settings > SSBU Arena: there only while it is installed or being set up
        var tabs = () => ((Array)typeof(ClassicSurface).GetField("_settingsTabs", Any)!.GetValue(surface)!).Cast<object>()
            .Select(t => (Name: (string)t.GetType().GetField("Name", Any)!.GetValue(t)!, Keys: (string[])t.GetType().GetField("SettingKeys", Any)!.GetValue(t)!)).ToArray();
        void Tab(string state, params string[] rows)
        {
            Now(state);
            var tab = tabs().FirstOrDefault(t => t.Name == "SSBU Arena");
            Check((tab.Keys ?? []).SequenceEqual(rows), $"Settings > SSBU Arena, {state}: {string.Join(" ", rows)}");
        }
        surface.Navigate("settings");
        Tab("not-installed");
        Tab("installing", "arena_progress", "arena_cancel");
        Tab("update-available", "arena_about", "arena_open", "arena_update", "arena_remove");
        Tab("ready", "arena_about", "arena_open", "arena_remove");
        Check(tabs()[Array.FindIndex(tabs(), t => t.Name == "SSBU Arena") - 1].Name == "Controls", "Settings > SSBU Arena comes after Controls");
        foreach (var (language, w, h) in new[] { ("en", 1440, 810), ("en", 800, 1000), ("de", 960, 540) })
            foreach (var state in new[] { "update-available", "installing" })
            {
                UiLocale.Select(language); window.Width = w; window.Height = h; Now(state);
                surface.Activate("tab:" + Array.FindIndex(tabs(), t => t.Name == "SSBU Arena"));
                Frame($"settings-{language}-{w}x{h}-{state}"); Frame($"settings-{language}-{w}x{h}-{state}");   // (the second: without the flash of a new selection)
                asked.Clear(); surface.ActionRequested += asked.Add;
                foreach (var id in hits.Select(x => x.Id).Where(id => id.StartsWith("set:") && id.Split(':').Length == 2).ToArray()) surface.Activate(id);
                surface.ActionRequested -= asked.Add;
                Check(asked.SequenceEqual(state == "installing" ? ["arena:cancel"] : ["arena:settings", "arena:update", "arena:remove"]), $"Settings > SSBU Arena, {language} {w}x{h} {state}: {string.Join(" ", asked)}");
                if (surface.HasPrompt) surface.Activate("modal:no");
            }
        UiLocale.Select("en"); window.Width = 1440; window.Height = 810; surface.Navigate("play"); surface.Navigate("settings"); Frame("settings-tiles"); Frame("settings-tiles");
        Check(hits.Any(x => x.Id == "tab:" + Array.FindIndex(tabs(), t => t.Name == "SSBU Arena")), "Settings has a tile for SSBU Arena");
        Now("not-installed");
        Check(!tabs().Any(t => t.Name == "SSBU Arena"), "removed: its tab goes and Settings stays open");
        Frame("settings-removed");
        UiLocale.Select("en"); window.Width = 1440; window.Height = 810;
        bool? kept = null; string folders = ArenaText.Removal("These folders go:", [@"D:\Games\SSBU Arena"], null, [@"D:\Games\mods"], UiLocale.Text);
        surface.ArenaAskRemove(folders, keep => kept = keep); Frame("settings-remove"); surface.Activate("modal:no");
        Check(kept == null && !surface.HasPrompt, "Remove, Cancel: nothing is removed");
        surface.ArenaAskRemove(folders, keep => kept = keep); surface.Activate("modal:yes");
        Check(kept == true, "Remove, Keep saves: the saves stay");
        kept = null; surface.ArenaAskRemove(folders, keep => kept = keep); surface.Activate("modal:mid"); Frame("settings-remove-everything");
        Check(kept == null && surface.HasPrompt, "Remove everything asks once more");
        surface.Activate("modal:yes"); Check(kept == false, "Remove everything, confirmed");
        var shared = surface.ArenaSharedValues();
        Check(shared.ContainsKey("region") && shared.ContainsKey("volume") && shared.ContainsKey("complete_save") && !shared.ContainsKey("unlock_fighters"), "the settings both games have are sent, and no other");
        string? changed = null; surface.ArenaSharedChanged += key => changed = key;
        string volume = surface.GetSetting("volume"); surface.ChangeSetting("volume", "55");
        Check(changed == "volume", "a changed volume is sent to SSBU Arena"); surface.ChangeSetting("volume", volume);
        changed = null; surface.ChangeSetting("hide_cursor", surface.GetSetting("hide_cursor"));
        Check(changed == null, "a setting SSBU Arena does not have is not sent");
        window.Close();
        surface.ArenaSupported = OperatingSystem.IsWindows();
    }
}
