using System.Reflection;
using System.Text.Json;
using Avalonia.Headless;
using Avalonia.Input;
using Avalonia.Threading;
using OpenSmash;
using OpenSmash.Core;
using OpenSmash.Visuals;

// What someone who comes back every evening is spared: the launcher remembers it, or a key does what it does in other programs.
// Alone: --comfort. Nothing is started but a stand-in that is no program.
static class ComfortChecks
{
    const BindingFlags Any = BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public;
    static void Check(bool ok, string what) { if (!ok) throw new Exception("FAIL comfort: " + what); Console.WriteLine("PASS comfort: " + what); }

    public static void Run(string temporary)
    {
        string root = Path.Combine(temporary, "comfort");
        foreach (string d in new[] { "tools", "runtime", "build", "mods", "config", "dump/modules" }) Directory.CreateDirectory(Path.Combine(root, d));
        File.WriteAllText(Path.Combine(root, "tools", "os_mods.py"), "");
        File.WriteAllText(Path.Combine(root, "data.arc"), ""); File.WriteAllText(Path.Combine(root, "dump", "modules", "romfs.cfg"), Path.Combine(root, "data.arc") + "\n0\n");
        var project = new Project(root, Project.CurrentPlatform); string ini = project.ConfigFile("launcher.ini");
        Directory.CreateDirectory(Path.GetDirectoryName(project.GameExecutable)!); File.WriteAllText(project.GameExecutable, "");
        string mode = Path.Combine(root, "build", "launch_mode.txt"); File.WriteAllText(mode, "vanilla\n");
        var window = new MainWindow([], root, enableBackgroundActions: false); window.Show(); (window.Width, window.Height) = (1280, 720);
        var s = window.Surface; s.FrozenTime = 50; s.HdrSupported = s.ArenaSupported = true;
        object? Get(string field) => typeof(ClassicSurface).GetField(field, Any)!.GetValue(s);
        void Set(string field, object? value) => typeof(ClassicSurface).GetField(field, Any)!.SetValue(s, value);
        void Step() { s.FrozenTime += 1; s.InvalidateVisual(); Dispatcher.UIThread.RunJobs(); using (window.CaptureRenderedFrame()) { } Dispatcher.UIThread.RunJobs(); }
        void Key(PhysicalKey key, RawInputModifiers with = 0) { window.KeyPressQwerty(key, with); window.KeyReleaseQwerty(key, with); Step(); }
        string On() { var choices = (string[])typeof(ClassicSurface).GetProperty("PlayChoices", Any)!.GetValue(s)!; return choices[Math.Clamp((int)Get("_sel")!, 0, choices.Length - 1)]; }
        var asked = new List<string>(); s.ActionRequested += asked.Add;

        // ---- a private room: hosted or joined last, and from which panel ----
        void Again() { s.Navigate("play"); s.SetProject(null); s.SetProject(project); Step(); }
        string Room(string panel) { s.Navigate("play"); s.OpenPlayMenu(panel); s.OpenRoomMenu(panel); Step(); return On(); }
        void Start(bool host)
        {   // (as far as the game, which is no program here: the box that says so is closed)
            var going = (Task)typeof(MainWindow).GetMethod("StartRoom", Any)!.Invoke(window, [host])!; var end = DateTime.UtcNow.AddSeconds(40);
            while (!going.IsCompleted) { Step(); if (s.HasPrompt) s.Activate(Get("_modal")!.GetType().GetField("Mid")!.GetValue(Get("_modal")) is "Join anyway" ? "modal:mid" : "modal:no"); if (DateTime.UtcNow > end) throw new TimeoutException("the room's start"); Thread.Sleep(5); }
            for (int i = 0; i < 5 && s.HasPrompt; i++) { Key(PhysicalKey.Escape); }
        }
        bool asks = MainWindow.AsksForController; MainWindow.AsksForController = false;
        try
        {
            Again(); Check(On() == "play:open:vanilla" && Room("mods") == "play:room:host", "no room was played yet: the launcher opens on the way played last, a room's menu on Host");
            File.WriteAllText(ini, "[opensmash]\nupnp_warn = off\n"); Room("mods"); Start(host: true);
            Check(IniFile.Value(ini, "opensmash", "room_last") == "host mods" && IniFile.Value(ini, "opensmash", "upnp_warn") == "off", "a room hosted from Modded is remembered");
            Again(); Check(On() == "play:open:mods", "the launcher opens on Modded, though Vanilla was started last without a room");
            Room("mods"); s.Activate("play:room:join"); Set("_roomTyped", "3Z00003F43"); Step(); Start(host: false);
            Check(IniFile.Value(ini, "opensmash", "room_last") == "join mods" && Room("mods") == "play:room:join" && Room("vanilla") == "play:room:join", "after one was joined a room's menu starts on Join");
            s.OpenPlayMenu("mods/room/code"); s.OpenPlayMenu("mods/room"); Check(On() == "play:room:join", "back from the code is on Join, as before");
            s.SetLaunchMode("vanilla"); Again();
            Check(On() == "play:open:vanilla" && Room("mods") == "play:room:join" && IniFile.Value(ini, "opensmash", "room_last") == "join", "a plain start since: the launcher opens on that one, and Join stays");
            foreach (string stale in new[] { "", "join hdr", "join nowhere", "leave mods", "mods", "\0 \0 \0", new string('x', 9000) })
            { File.WriteAllText(ini, "[opensmash]\nroom_last = " + stale + "\n"); Again(); Check(On() == "play:open:vanilla", $"remembered \"{(stale.Length > 20 ? "a very long line" : stale.Replace('\0', '0'))}\": the launcher opens as without it"); Room("mods"); }
            File.Delete(ini); s.SetLaunchMode("vanilla"); Check(!File.Exists(ini), "who never plays in a room has nothing written for it");
        }
        finally { MainWindow.AsksForController = asks; }

        // ---- F11 and Alt+Enter: the window as large as the screen, and back ----
        s.Navigate("play"); s.OpenPlayMenu("vanilla"); Step(); asked.Clear();
        Key(PhysicalKey.Enter, RawInputModifiers.Alt); Check(asked.SequenceEqual(["max"]), "Alt+Enter on Play makes the window large and does not start the game");
        Key(PhysicalKey.F11); Check(asked.SequenceEqual(["max", "max"]), "F11 too");
        asked.Clear(); for (int i = 0; i < 5; i++) window.KeyPressQwerty(PhysicalKey.F11, 0); Check(asked.SequenceEqual(["max"]), "held down it does so once"); window.KeyReleaseQwerty(PhysicalKey.F11, 0);
        Key(PhysicalKey.F11); Check(asked.Count == 2, "and again after it was let go"); asked.Clear(); Key(PhysicalKey.Enter); Check(asked.SequenceEqual(["play"]), "Enter alone still plays");
        s.Navigate("mods"); s.Alert("Title", "Words"); Step(); asked.Clear(); Key(PhysicalKey.F11); Check(asked.SequenceEqual(["max"]) && s.HasPrompt, "over a box it leaves the box open"); Key(PhysicalKey.Escape);
        window.KeyPressQwerty(PhysicalKey.F11, 0); s.FrozenTime += 3; asked.Clear(); window.KeyPressQwerty(PhysicalKey.F11, 0); window.KeyReleaseQwerty(PhysicalKey.F11, 0); Check(asked.SequenceEqual(["max"]), "one that was let go over another window is not taken for held");

        // ---- Ctrl+F: the search of Mods ----
        void Mods() { s.SetMods(JsonSerializer.Serialize(new { mods = Enumerable.Range(0, 40).Select(i => new { name = "Mod " + i, title = "Mod " + i, enabled = i % 3 != 0, category = "Stages", author = "Ann" }) })); s.Navigate("news"); s.Navigate("mods"); Step(); }
        Mods(); Key(PhysicalKey.F, RawInputModifiers.Control); Check((bool)Get("_modFindOn")! && (string)Get("_modFind")! == "", "Ctrl+F in Mods goes into the search");
        window.KeyTextInput("39"); Step(); Check((string)Get("_modFind")! == "39" && ((System.Collections.ICollection)Get("_modLines")!).Count == 1, "what is typed is searched"); Key(PhysicalKey.Escape); Check(!(bool)Get("_modFindOn")! && s.CurrentView == "mods", "Esc leaves the search first");
        s.Navigate("settings"); Step(); Key(PhysicalKey.F, RawInputModifiers.Control); Check(s.CurrentView == "settings" && !(bool)Get("_modFindOn")!, "elsewhere it does nothing");
        window.Close();
    }
}
