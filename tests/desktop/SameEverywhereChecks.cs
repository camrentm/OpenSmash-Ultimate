using System.Reflection;
using System.Text.Json;
using Avalonia.Headless;
using Avalonia.Threading;
using OpenSmash;
using OpenSmash.Core;
using OpenSmash.Launcher;
using OpenSmash.Visuals;

// The same button does the same on every page, sounds the same and is told of the same way. Each rule is tried on all pages
// below with a simulated controller; a new page needs a line in `pages`. Alone: --same.
static class SameEverywhereChecks
{
    const BindingFlags Any = BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public;
    static readonly PadDevice Pad = new(5, "XInput Controller #1", "xboxone", "0300fa67380700002647000000017801");
    static void Check(bool ok, string what) { if (!ok) throw new Exception("FAIL same everywhere: " + what); Console.WriteLine("PASS same everywhere: " + what); }

    public static void Run(string temporary)
    {
        string root = Path.Combine(temporary, "same-everywhere");
        foreach (string d in new[] { "tools", "runtime", "build", "mods", "config" }) Directory.CreateDirectory(Path.Combine(root, d));
        File.WriteAllText(Path.Combine(root, "tools", "os_mods.py"), "");
        string game = new Project(root, Project.CurrentPlatform).GameExecutable; Directory.CreateDirectory(Path.GetDirectoryName(game)!); File.WriteAllText(game, "");
        var window = new MainWindow([], root, enableBackgroundActions: false) { Width = 640, Height = 360 }; window.Show();
        var s = window.Surface; s.FrozenTime = 50; s.WipeWhenFrozen = true; s.HdrSupported = s.ArenaSupported = s.SaveDiskSupported = true;
        var pads = new PadMenuChecks.FakePads(); pads.List.Add(Pad); s.PadSourceFactory = () => pads;
        var heard = new List<MenuSound>(); MenuSounds.Heard = heard.Add; string language = UiLocale.Language; UiLocale.Select("en");

        string asked = ""; s.ActionRequested += id => asked = id;   // (removing a mod: the window reads the list first, then asks)

        object? Get(string field) => typeof(ClassicSurface).GetField(field, Any)!.GetValue(s);
        object? Of(string property) => typeof(ClassicSurface).GetProperty(property, Any)!.GetValue(s);
        void Set(string field, object? value) => typeof(ClassicSurface).GetField(field, Any)!.SetValue(s, value);
        void Step(double t = .5) { s.FrozenTime += t; s.InvalidateVisual(); Dispatcher.UIThread.RunJobs(); using (window.CaptureRenderedFrame()) { } s.PollMenuPads(); Dispatcher.UIThread.RunJobs(); }
        // one press and what it is heard as, until everything stands still
        string Press(string control)
        {
            heard.Clear(); asked = ""; s.FrozenTime += .5; pads.Held.Add(control); s.PollMenuPads(); pads.Held.Clear(); s.PollMenuPads(); Dispatcher.UIThread.RunJobs();
            Step(.02); Step(.02); string sounds = string.Join("+", heard); Step(1); return sounds;
        }
        string Told() => string.Join(" | ", s.Hints().Select(h => string.Join("/", h.Signs.Select(ClassicSurface.SignName)) + " " + h.What));
        string At() => $"{Of("SoundPage")}@{Of("SoundAt")}|{Get("_modBar")}|{Get("_board") != null}|{Get("_folders") != null}|{Get("_modal")?.GetHashCode()}";

        var mods = Enumerable.Range(0, 24).Select(i => new { name = "Mod " + i, title = "Mod " + i, enabled = i % 3 != 0, category = "Stages", author = "Ann", group = "", group_title = "", part = "", gamebanana = i.ToString() });
        s.SetMods(JsonSerializer.Serialize(new { mods }));
        s.SetNews(Enumerable.Range(0, 11).Select(i => new Notice { Id = "n" + i, Title = "Post " + i, Text = "Some words." }).ToList());
        var c = s.Community; c.Enabled = c.AccountMode = c.AccountPage = true; c.RankedAsked = c.TopMasteryAsked = c.MasteryAsked = true; c.Me = new Profile { Username = "Player", Tag = 7 };
        c.Mastery = Mastery.ParseServiceMe("[{\"fighter\":\"kirby\",\"points\":2100,\"veteran\":0,\"total\":2100,\"games\":37,\"wins\":15}]");
        c.TopMastery = Enumerable.Range(0, 10).Select(i => new MasteryRow { Id = "p" + i, Name = "Player " + i, Points = 9000 - i * 500, Veteran = 1000, Pos = i + 1, MainFighter = "fox" }).ToList();
        var tabs = ((Array)Get("_settingsTabs")!).Cast<object>().Select(t => (string)t.GetType().GetField("Name")!.GetValue(t)!).ToArray();
        void Settings(string tab, bool rows) { s.Navigate("settings"); s.Activate("tab:" + Array.IndexOf(tabs, tab)); Step(); if (rows) Press("dpright"); }
        void Presets()
        {
            s.Navigate("presets"); for (int i = ((LaunchPresets)Get("_presets")!).Presets.Count; i < 2; i++) { s.Activate("ps:new"); Step(); ((Avalonia.Controls.TextBox)Get("_presetName")!).Text = "Preset " + i; s.Activate("ps:ask:save"); Step(); }
            foreach (int i in Enumerable.Range(0, 20)) if (((LaunchPresets)Get("_presets")!).Presets[1] is var filled && !filled.Mods.Contains("Mod " + i)) filled.Mods.Add("Mod " + i);
            s.Activate("ps:sel:" + ((LaunchPresets)Get("_presets")!).Presets[1].Id);
        }
        void Downloads(int waiting)
        {
            s.ModEnds("Stopped", false); s.ModQueue.Clear(); s.ModsDone.Clear();
            if (waiting > 0) { s.ModBegins(new("", "", "Done")); s.ModEnds("Installed", true); s.ModBegins(new("", "", "Mod")); s.ModCanStop = true; }
            for (int i = 0; i < waiting; i++) s.ModQueue.Add(new("", "", "Mod " + i)); s.Navigate("mods_downloads");
        }
        void InPreset(string row) { Presets(); Step(); Set("_presetFocus", row); }

        (string Name, Action Open)[] pages =
        [
            ("Play", () => s.Navigate("play")), .. new[] { "vanilla", "mods", "hdr", "arena", "vanilla/room" }.Select(m => ("Play's menu " + m, (Action)(() => { s.Navigate("play"); s.OpenPlayMenu(m); }))),
            ("the Mods menu", () => s.Navigate("mods_home")), ("Mods", () => { s.Navigate("mods"); Set("_modBar", ""); Set("_sel", 4); }), ("Mods' tiles", () => { s.Navigate("mods"); Step(); Set("_modBar", ""); Set("_sel", 0); }), ("Plugins", () => s.Navigate("setup_modding")), ("Downloads with nothing in it", () => { Downloads(0); }), ("Downloads", () => { Downloads(3); }), ("a mod that waits", () => { Downloads(3); Step(); Press("dpdown"); }), ("a mod that is done", () => { Downloads(3); Step(); Press("dpup"); }), ("Presets", Presets), ("a preset's use", () => InPreset("ps:use")), ("a preset's Add mods", () => InPreset("ps:add")), ("a preset's mod", () => InPreset("ps:mod:3")), ("a preset's code patches", () => InPreset("ps:code")),
            ("News", () => s.Navigate("news")), ("a post", () => { s.Navigate("news"); Step(); s.Activate("news:3"); }),
            ("Profile", () => { s.Navigate("profile"); s.Activate("comp:tab:mastery"); }), ("the list of fighters", () => { s.Navigate("profile"); s.Activate("comp:tab:mastery"); Step(); if (!(bool)Get("_fighterPickOpen")!) s.Activate("comp:fighter"); }),
            ("Yuzu room", () => s.Navigate("rooms")), .. new[] { "Game", "Controls", "Update" }.Select(t => ("Settings, " + t, (Action)(() => Settings(t, false)))), .. new[] { "Game", "Display & Graphics", "DLC", "Storage" }.Select(t => ("the rows of " + t, (Action)(() => Settings(t, true)))),
        ];
        void Open(Action open)
        {
            Set("_board", null); Set("_modal", null); Set("_presetAsk", ""); Set("_fighterPickOpen", false); Set("_openDropdownKey", null); s.Navigate("play"); Step();
            Set("_used", Enum.ToObject(typeof(ClassicSurface).GetNestedType("UsedLast", Any)!, 2)); Set("_usedPad", Pad); Set("_keys", true); Set("_hover", "");
            open(); Step(1); Step(1); Set("_edge", "");   // (an end is heard once: here every press counts)
        }

        try
        {
            var wrong = new List<string>(); int tried = 0;
            foreach (var (name, open) in pages)
            {
                void Try(string control, Func<string, bool, string, string?> rule)
                {
                    Open(open); string was = At(), told = Told() + (s.StartPainted != "" ? " Menu on the yellow button" : ""), sound = Press(control); tried++;
                    if (rule(sound, At() != was, told) is { } fault) wrong.Add($"{name}: {control} {fault} (heard: {sound}; the help bar: {told})");
                }
                Try("east", (sound, moved, told) => moved != told.Contains("B ") ? "does not do what the help bar says" : moved && sound != "Back" ? "is not heard as going back" : null);
                foreach (string shoulder in new[] { "leftshoulder", "rightshoulder" })
                    Try(shoulder, (sound, moved, _) => name == "the list of fighters" ? moved ? "leaves an open list" : null : sound != (moved ? "Page" : "Edge") ? "is not a page or the end of them" : null);
                foreach (string trigger in new[] { "lefttrigger", "righttrigger" })
                    Try(trigger, (sound, moved, told) => told.Contains("LT/RT") ? sound is "Page" or "Move" or "Edge" ? null : "is told of and does nothing" : moved || sound != "" ? "jumps and is not told of" : null);
                foreach (string way in new[] { "dpup", "dpdown", "dpleft", "dpright" })
                    Try(way, (sound, moved, _) => moved ? sound is "Move" or "Page" ? null : "moves without the sound of it" : sound is "Edge" ? null : "says nothing at an end");
                Try("south", (sound, _, told) => told.Contains("A ") == (sound is "" or "Edge") ? "does not do what the help bar says" : null);
                Try("north", (sound, moved, told) => told.Contains("Y ") != (moved || sound != "" || asked != "") ? "does not do what the help bar says" : null);
                Try("west", (sound, moved, _) => (Get("_board") != null) != moved || sound != (moved ? "Choose" : "") ? "is not the search, or not heard as a choice" : null);
                Try("start", (sound, moved, told) => told.Contains("Menu ") != (moved || sound != "" || asked == "play") ? "does not do what the help bar says" : null);
            }
            Check(wrong.Count == 0, $"every button does on every page what it does on the others ({tried} presses){string.Concat(wrong.Select(w => "\n  " + w))}");

            // a list held to its end stops there with the soft tick; pressed again it goes round (upwards too, where nothing stands over it)
            void Round(string list, Action open, Func<object?> line, bool both, int last)
            {
                string Hold(string way) { heard.Clear(); pads.Held.Add(way); for (int i = 0; i < 12 + last && !heard.Contains(MenuSound.Edge); i++) Step(.09); Step(.09); pads.Held.Clear(); Step(); return heard.Count == 0 ? "" : heard[^1].ToString(); }
                Open(open); object? first = line(); string held = Hold("dpdown"); object? end = line(); string down = Press("dpdown"); object? round = line();
                if (Equals(first, end) || held != "Edge" || !Equals(round, first) || down != "Move") throw new Exception($"FAIL same everywhere: {list}: held down from {first} to {end} ({held}), pressed again {round} ({down})");
                if (both)
                {
                    string up = Press("dpup"); object? back = line(); string top = Hold("dpup");
                    if (!Equals(back, end) || up != "Move" || !Equals(line(), first) || top != "Edge") throw new Exception($"FAIL same everywhere: {list}: up from the first is {back} ({up}), held on {line()} ({top})");
                }
                Check(true, $"{list}: held it stops at the end, pressed again it goes round");
            }
            object? Row() => Get("_sel"); object? Line() => Get("_dropdownHoverIndex"); object? Focus() => Get("_presetFocus");
            foreach (string tab in new[] { "Game", "Display & Graphics", "Online" }) Round("the rows of " + tab, () => Settings(tab, true), Row, true, 20);
            Round("an open list in Settings", () => { Settings("Display & Graphics", true); s.Activate("set:" + Array.FindIndex((Array.ConvertAll(((Array)Get("_settings")!).Cast<object>().ToArray(), x => (string)x.GetType().GetField("Key")!.GetValue(x)!)), k => k == "pacing")); Set("_dropdownHoverIndex", 0); }, Line, true, 10);
            Round("the mods", () => { s.Navigate("mods"); Step(); Set("_modBar", ""); Set("_sel", 1); Press("dpdown"); if ((string)Get("_modBar")! != "") Press("dpdown"); }, Row, false, 24);
            Round("the list of fighters", pages.First(p => p.Name == "the list of fighters").Open, () => Get("_fighterSel"), true, 90);
            Round("the presets", () => { Presets(); Step(); s.Activate("ps:sel:" + ((LaunchPresets)Get("_presets")!).Presets[0].Id); Set("_presetFocus", "ps:sel:" + ((LaunchPresets)Get("_presets")!).Presets[0].Id); }, Focus, false, 4);
            Round("what is in a preset", () => InPreset("ps:use"), Focus, false, 24);
            Round("the mods to add to a preset", () => { Presets(); s.Activate("ps:sel:" + ((LaunchPresets)Get("_presets")!).Presets[0].Id); Step(); s.Activate("ps:add"); }, () => Get("_hover"), true, 24); s.Activate("ps:ask:cancel"); Step();
            pads.List.Add(new(6, "XInput Controller #2", "xboxone", "0300fa67380700002647000000017802"));
            Round("the list of controllers", () => { Settings("Controls", true); Step(1); s.Activate("remap:pads"); Step(); Set("_remapFocus", "remap:pad:0"); }, () => s.RemapFocus, false, 4); pads.List.RemoveAt(1);

            // a box with one answer: yellow, and back's sign lies on it
            s.Navigate("mods"); s.ShowModCheck("Nothing to do.", []); Step(); var close = Of("BackAnswer") as (string Id, string Word)?; s.Activate("check_prompt:close"); Step();
            s.Alert("Files ready", "All there."); Step(); var ok = Of("BackAnswer") as (string Id, string Word)?; Check(close?.Id == "check_prompt:close" && ok?.Id == "modal:yes", "back's sign is on the answer of a box that has only one");
            Check(Press("east") == "Back" && !s.HasPrompt, "and back closes it");

            // the keyboard on the screen: where back leaves it, its sign is on Cancel and the help bar says the same
            foreach (string text in new[] { "", "ab" })
            {
                Open(() => { s.Navigate("mods"); typeof(ClassicSurface).GetMethod("OpenBoard", Any)!.Invoke(s, ["Name", text, 32, false, (Action<string>)(_ => { }), false]); });
                Check(Told().Contains(text == "" ? "B Cancel" : "B Delete") && Press("east") == (text == "" ? "Back" : "Erase") && (Get("_board") == null) == (text == ""), text == "" ? "back leaves an empty keyboard, and says Cancel like its key" : "and deletes a letter in a filled one");
            }
            var folder = Directory.CreateDirectory(Path.Combine(root, "many")); for (int i = 0; i < 9; i++) folder.CreateSubdirectory("Folder " + i);
            Open(() => { s.Navigate("mods"); _ = s.ChooseFiles("Files", [".zip"], false, folder.FullName); });
            Check(Told().Contains("LT/RT Page") && Press("righttrigger") == "Move", "a long list of folders tells of the triggers too"); while (Get("_folders") != null) Press("east");

            // every category of Settings says what is in it, the last three too
            foreach (string tab in tabs) { Open(() => Settings(tab, false)); if ((string)Get("_help")! == "") throw new Exception("FAIL same everywhere: nothing in the help bar on " + tab); }
            Check(true, "every category of Settings has its line in the help bar");

            Open(pages.First(p => p.Name == "Profile").Open); Set("_profSel", "comp:tab:mastery"); Step(); string sounded = Press("south");
            Check(sounded == "Move" && (string)Get("_profSel")! != "comp:tab:mastery", "confirm on Profile's open tab goes on into it, as on a category of Settings");
            Set("_profSel", "comp:tab:mastery"); Step(); Press("dpdown"); Check((string)Get("_profSel")! == "comp:fighter", "Down from a tab of Profile goes to what its board is chosen by, not past it");
            Set("_profSel", "comp:tab:replays"); s.Activate("comp:tab:replays"); Step(); Press("dpdown"); string under = (string)Get("_profSel")!;
            Check(!under.StartsWith("comp:mine:") && !under.StartsWith("community:"), "and never over to the player's card at the left (" + under + ")");

            // Off and On outside of Settings' rows: held by confirm like theirs, and a click means the answer it is on
            Set("_profSel", "community:shown"); Step(); bool shown = c.Shown; Press("south"); Press(shown ? "dpleft" : "dpright"); Check((string?)Get("_editRow") == "community:shown" && c.Shown == shown && (string)Get("_editValue")! == (shown ? "off" : "on"), "Profile's name on the leaderboards is held, not changed yet");
            Press("dpdown"); Check((string)Get("_profSel")! == "community:shown", "and nothing leads away from it"); Press("east"); Check(Get("_editRow") == null && c.Shown == shown && s.CurrentView == "profile", "back leaves it as it was");
            Open(() => Settings("Storage", false)); Step(1);
            void Click(bool yes) { var (no, on) = ((Dictionary<string, (System.Drawing.RectangleF No, System.Drawing.RectangleF Yes)>)Get("_twoWays")!)["storage:save_disk"]; var r = yes ? on : no; var at = new Avalonia.Point(r.X + r.Width / 2, r.Y + r.Height / 2); window.MouseMove(at); Step(); window.MouseDown(at, Avalonia.Input.MouseButton.Left); window.MouseUp(at, Avalonia.Input.MouseButton.Left); Step(1); }
            Click(true); Check(s.SaveDiskOn, "a click on On turns it on"); Click(true); Check(s.SaveDiskOn, "a second one leaves it on"); Click(false); Check(!s.SaveDiskOn, "a click on Off turns it off"); Click(false); Check(!s.SaveDiskOn, "and leaves it off");

            // a list in Settings is open: LB and RB leave the page under it as it is
            Open(() => Settings("Game", true)); Press("dpdown"); Press("south");
            object? list = Get("_openDropdownKey"); int category = (int)Get("_settingsTab")!; Press("rightshoulder"); Press("leftshoulder");
            Check(list != null && Equals(Get("_openDropdownKey"), list) && (int)Get("_settingsTab")! == category, "LB and RB do not turn the page under an open list of Settings");

            Open(() => Settings("Controls", true)); Step(1); string box = s.RemapFocus; string jumped = Press(box == "remap:set:ZR" ? "lefttrigger" : "righttrigger");
            Check(s.RemapFocus != box && jumped == "Move", $"Controls: a trigger that brings the frame to its box is heard as a move ({box} to {s.RemapFocus}: {jumped})");
        }
        finally { UiLocale.Select(language); MenuSounds.Heard = null; s.PadSourceFactory = null; window.Close(); }
    }
}
