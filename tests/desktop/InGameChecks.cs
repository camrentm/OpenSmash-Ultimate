using System.IO.MemoryMappedFiles;
using System.IO.Pipes;
using System.Reflection;
using Avalonia.Input;
using Avalonia.Input.Platform;
using Avalonia.Threading;
using OpenSmash;
using OpenSmash.Core;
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
        foreach (var part in new Action<string>[] { Pages, Menu, Row, WayToPlay, Parts, Askers, SignIns, Options, Replays, Cover, Restarts, Carried, Choices })
            try { part(temporary); } catch (Exception e) { Check(false, part.Method.Name + " ended early", (e.InnerException ?? e).ToString()); }
        if (Failed.Count > 0) throw new Exception($"FAIL {Failed.Count} of the pages in the game:\n" + string.Join("\n", Failed));
    }

    // (what Host and Join say about the way to the room screen: the game goes there by itself, or the player does)
    static void RoomLines(Place p, Action frame)
    {
        string Says(string menu, string tile)
        {
            var all = typeof(ClassicSurface).GetMethod("RoomMenuOf", BindingFlags.Instance | BindingFlags.NonPublic)!;
            object panel = Activator.CreateInstance(all.ReturnType, ["vanilla", "", "", "", Array.CreateInstance(all.ReturnType.GetProperty("Items")!.PropertyType.GetElementType()!, 0), "", -1])!;
            var menus = Array.CreateInstance(all.ReturnType, 1); menus.SetValue(panel, 0);
            object made = all.Invoke(p.S, [menu, menus])!;
            foreach (object item in (Array)made.GetType().GetProperty("Items")!.GetValue(made)!)
                if ((string)item.GetType().GetProperty("Id")!.GetValue(item)! == tile) return string.Join("|", item.GetType().GetProperties().Where(x => x.PropertyType == typeof(string)).Select(x => (string?)x.GetValue(item)));
            return "";
        }
        var (before, named) = (p.S.RoomScreenComes, p.S.RoomsNamed); frame();
        var inGame = typeof(ClassicSurface).GetProperty("InGame")!; bool was = p.S.InGame; string spoken = UiLocale.Preference;
        foreach (var (rooms, comes, inside, hostSays, joinSays, what) in new[]
        {
            (true, true, true, "|The game restarts and opens Rooms. Pick Create a Room.", "|The game restarts and opens Rooms. Pick your friend's room.", "Host and Join in the game say that it restarts and goes to its room screen"),
            (true, true, false, "|The game starts and opens Rooms. Pick Create a Room.", "|The game starts and opens Rooms. Pick your friend's room.", "in the launcher's window, that it starts there"),
            (true, false, true, "|In the game: Rooms > Create a Room.", "|In the game: Rooms, then your friend's room.", "the way there where it does not go by itself"),
            (false, false, false, "|In the game: Local Wireless > Create a Room.", "|In the game: Local Wireless > Rooms List.", "and by the game's own name where that stays"),
            (false, true, true, "|In the game: Local Wireless > Create a Room.", "|In the game: Local Wireless > Rooms List.", "also with only one of the two switches"),
        })
        {
            (p.S.RoomsNamed, p.S.RoomScreenComes) = (() => rooms, () => comes); inGame.SetValue(p.S, inside);
            string host = Says("vanilla/room", "play:room:host"), join = Says("vanilla/room/code", "play:room:go"); inGame.SetValue(p.S, was);
            Check(host.Contains(hostSays) && join.Contains(joinSays), what, host + " " + join);
            foreach (string language in UiLocale.Codes.Where(c => c is not ("en" or "auto")))
            {
                UiLocale.Select(language);
                foreach (string line in new[] { hostSays[1..], joinSays[1..] }) if (UiLocale.Text(line) == line) Check(false, line + " in " + language);
            }
            UiLocale.Select(spoken);
        }
        (p.S.RoomScreenComes, p.S.RoomsNamed) = (before, named);
    }

    internal static MemoryMappedViewAccessor Memory(GamePages pages, out IDisposable held)
    {
        string name = pages.Name.Split('|')[0];
        var file = OperatingSystem.IsWindows() ? MemoryMappedFile.OpenExisting(name) : MemoryMappedFile.CreateFromFile(name, FileMode.Open);
        held = file; return file.CreateViewAccessor(0, GamePages.PicturesAt + 3L * GamePages.MostWide * GamePages.MostHigh * 4);
    }

    // (how solid the picture finished last is at a point)
    static int Solid(MemoryMappedViewAccessor memory, int w, float x, float y) => memory.ReadByte(GamePages.PicturesAt + (long)(memory.ReadInt32(8) & 3) * GamePages.MostWide * GamePages.MostHigh * 4 + ((long)y * w + (long)x) * 4 + 3);

    static void Pages(string temporary)
    {
        using var p = new Place(temporary, "pages"); var asked = new List<string>(); p.S.ActionRequested += asked.Add; p.S.WipeWhenFrozen = false;
        using var pages = GamePages.Create()!; using var memory = Memory(pages, out var held); using var _ = held;
        p.S.GameRunning = true; p.Frame(); bool shut = (bool)typeof(ClassicSurface).GetProperty("Busy", BindingFlags.Instance | BindingFlags.NonPublic)!.GetValue(p.S)!;
        p.S.GameBegins(); p.S.OpenInGame(1920, 1080, 0, pages.PadSource);
        Check(shut && p.S.InGame && p.S.CurrentView == "hub", "Esc opens the menu of the pages the first time, and nothing there is shut for the game's sake", p.S.CurrentView);
        Check(p.S.Hints().SelectMany(h => h.Signs).Any(t => t.Set.ToString() == "Keys"), "opened with Esc before anything was used, the help bar has the keys' signs", string.Join(" ", p.S.Hints().SelectMany(h => h.Signs).Select(t => t.Set + ":" + t.Text)));
        void Frame(int w = 1920, int h = 1080) { p.S.FrozenTime += 1; p.S.InvalidateVisual(); p.S.FrameInGame(w, h, pages); }
        p.S.Navigate("settings"); Frame(); int middle = memory.ReadInt32(8), at = middle & 3;
        Check((middle & 4) != 0 && memory.ReadInt32(16 + at * 8) == 1920 && memory.ReadInt32(20 + at * 8) == 1080, "the game gets a picture of its own size", $"{middle}");
        // (the settings' page: its purple band is in the picture, as RGBA, and every point is solid)
        var line = new byte[1920 * 4]; memory.ReadArray(GamePages.PicturesAt + (long)at * GamePages.MostWide * GamePages.MostHigh * 4 + 40 * 1920 * 4, line, 0, line.Length);
        int o = 1300 * 4; Check(line[o + 3] == 255 && line[o + 2] > line[o] && line[o] > line[o + 1], "with the page in it, red first", $"{line[o]} {line[o + 1]} {line[o + 2]} {line[o + 3]}");
        Shot(memory, "in-game", 1920, 1080);
        Frame(1000, 1000); Frame(1000, 1000); int next = memory.ReadInt32(8) & 3; Check(memory.ReadInt32(16 + next * 8) == 992 && memory.ReadInt32(20 + next * 8) == 558, "in a square window it is as wide as fits", $"{memory.ReadInt32(16 + next * 8)}");
        Frame();

        p.S.ChangeSetting("volume", "40"); Check(p.Text("display.ini").Contains("volume = 40") && asked.Contains("game:settings") && p.S.GameWants.Count == 0, "Volume is saved, the game is told, and nothing needs a restart");
        asked.Clear(); p.S.KeyInGame(27, true, 0); Check(p.S.CurrentView == "hub" && asked.Count == 0, "Esc leads to the menu of the pages", p.S.CurrentView + string.Join(",", asked));
        p.S.KeyInGame(27, true, 0); Check(asked.SequenceEqual(["game:back"]), "and from there back to the game", string.Join(",", asked));
        asked.Clear(); p.S.ChangeSetting("language", "ja"); p.S.KeyInGame(27, true, 0); Frame();
        Check(p.S.HasPrompt && !asked.Contains("game:back"), "after the game's language was changed it asks about a restart first");
        p.S.Activate("modal:yes"); Check(asked.Contains("game:again"), "and restarts", string.Join(",", asked));

        // the mouse and typing
        p.S.CloseInGame(); p.S.OpenInGame(1920, 1080, 1, pages.PadSource); Frame(); Check(p.S.CurrentView == "hub", "the main menu's button opens the menu of the pages", p.S.CurrentView);
        var hit = ((List<(string Id, System.Drawing.RectangleF R)>)p.Get("_hits")).Last(h => h.Id == "home:news").R; double x = (hit.X + hit.Width / 2) / 1920, y = (hit.Y + hit.Height / 2) / 1080;
        p.S.MouseInGame(x, y, 0); p.S.MouseInGame(x, y, 1); p.S.MouseInGame(x, y, 2); Check(p.S.CurrentView == "news", "a click on News opens it", p.S.CurrentView);
        asked.Clear(); p.S.MouseInGame(.5, .5, 3); Check(p.S.CurrentView == "hub" && asked.Count == 0, "the mouse's back button leads to the menu", p.S.CurrentView);

        // the window has everything back
        p.S.CloseInGame(); Check(!p.S.InGame && p.S.GameRunning, "closed, the game still runs"); p.S.GameRunning = false; p.Frame();
        Check(p.S.Bounds.Width == p.Window.ClientSize.Width, "and the page is as large as its window again", $"{p.S.Bounds.Width}");
    }

    // The menu behind the main menu's button: every tile leads to its page and back leads to the tile, at every size, with nothing of the
    // launcher's top bar on any page.
    static void Menu(string temporary)
    {
        using var p = new Place(temporary, "menu"); var asked = new List<string>(); p.S.ActionRequested += asked.Add;
        using var pages = GamePages.Create()!; using var memory = Memory(pages, out var held); using var _ = held;
        int W = 1920, H = 1080; void Frame() { p.S.FrozenTime += 1; p.S.InvalidateVisual(); p.S.FrameInGame(W, H, pages); }
        List<(string Id, System.Drawing.RectangleF R)> Hits() => (List<(string, System.Drawing.RectangleF)>)p.Get("_hits");
        string[] choices() => (string[])typeof(ClassicSurface).GetProperty("MenuChoices", BindingFlags.Instance | BindingFlags.NonPublic)!.GetValue(p.S)!;
        string Chosen() => choices()[(int)p.Get("_sel")]; void Key(int code) { p.S.KeyInGame(code, true, 0); p.S.KeyInGame(code, false, 0); Frame(); }
        string[] tiles = ["home:mods", "home:play", "home:profile", "home:manage", "home:news"];   // (the order of the game's own row: runtime/hle_door.h row_entries)
        void NoBar(string page)
        {
            if (p.S.CurrentView != "hub")
            {
                var seen = new List<string>(); for (int y = 0; y < 36; y++) for (int x = 0; x < 64; x++) if (Solid(memory, W, Math.Min(W - 1, x * W / 63f), Math.Min(H - 1, y * H / 35f)) is < 255 and var a) seen.Add($"{x},{y}:{a}");
                Check(seen.Count == 0, $"{page}: solid all over ({W}x{H})", string.Join(" ", seen.Take(8)));
            }
            var bar = Hits().Where(h => h.Id is "close" or "min" or "max" or "brand" or "game:leave" || h.Id.StartsWith("nav:") && h.Id != "nav:back").Select(h => h.Id).ToArray();
            var outside = Hits().Where(h => h.R.X < -1 || h.R.Y < -1 || h.R.Right > W + 1 || h.R.Bottom > H + 1).Select(h => h.Id + h.R).ToArray();
            Check(bar.Length == 0 && outside.Length == 0, $"{page}: no top bar, and all of it in the picture ({W}x{H})", string.Join(",", bar.Concat(outside)));
        }
        p.S.GameRunning = true; p.S.GameBegins();
        foreach (var (w, h) in new[] { (1920, 1080), (1280, 720), (2560, 1440) })
        {
            (W, H) = (w, h); p.S.OpenInGame(W, H, 1, pages.PadSource); Frame(); Frame();
            Check(p.S.CurrentView == "hub" && choices().SequenceEqual(tiles) && (w != 1920 || Chosen() == tiles[0]), $"the button opens the menu ({W}x{H})", p.S.CurrentView + Chosen());
            NoBar("the menu"); var at = Hits().Where(h => tiles.Contains(h.Id)).ToArray(); var before = Hits().Where(h => h.Id == "nav:back").ToArray();
            Check(tiles.All(t => at.Any(h => h.Id == t)) && before.Length == 1 && at.All(a => at.Concat(before).All(b => a.Id == b.Id || a.R.Right <= b.R.X + .5f || b.R.Right <= a.R.X + .5f || a.R.Bottom <= b.R.Y + .5f || b.R.Bottom <= a.R.Y + .5f)), "its tiles do not overlap");
            // (the tiles lie on the game: nothing between them and the picture's edges, nothing see-through in them)
            float left = at.Min(h => h.R.X), right = at.Max(h => h.R.Right), high = at.Min(h => h.R.Y), low = at.Max(h => h.R.Bottom), bar = H - 48 * H / 720f;
            var clear = new (float X, float Y)[] { (2, H / 2f), (W - 2, H / 2f), (2, H * .15f), (W - 2, H * .85f) }; var plate = new (float X, float Y)[] { (left - 24 * H / 720f, H / 2f), (right + 24 * H / 720f, H / 2f), (W / 2f, 66 * H / 720f) };
            Check(clear.All(c => Solid(memory, W, c.X, c.Y) == 0) && plate.All(c => Solid(memory, W, c.X, c.Y) is > 140 and < 200), $"the game shows beside the menu, and through the dark plate under its tiles ({W}x{H})", string.Join(" ", clear.Concat(plate).Select(c => Solid(memory, W, c.X, c.Y))));
            Check(Enumerable.Range(0, 41).All(x => new[] { 0f, 30, 58, 720 - 76, 720 - 50, 719 }.All(y => Solid(memory, W, Math.Min(W - 1, x * W / 40f), y * H / 720f) == 255)), $"the game's two lines of text are covered from edge to edge ({W}x{H})");
            Check(Math.Abs(left + right - W) < 4 && high > 46 * H / 720f && low < bar, "they are in the middle, clear of the name and the help line", $"{left} {right} {high} {low}");
            Check(at.All(h => Enumerable.Range(0, 81).All(i => Solid(memory, W, h.R.X + h.R.Width * (.2f + .075f * (i % 9)), h.R.Y + h.R.Height * (.25f + .0625f * (i / 9))) == 255)) && Solid(memory, W, 30 * H / 720f, 6) == 255 && Solid(memory, W, 0, H - 1) == 255 && Solid(memory, W, W - 1, H - 1) == 255, "the tiles, the name and the help line are solid");
            Shot(memory, W == 1920 ? "hub-five" : $"hub-five-{W}x{H}", W, H);
            foreach (var (tile, view, inner) in new[] { ("home:mods", "mods_home", "hub:mods"), ("home:play", "play", "play:open:"), ("home:profile", "profile", "profile:save"), ("home:manage", "settings", "tab:"), ("home:news", "news", "nav:back") })
            {
                p.Set("_sel", Array.IndexOf(tiles, tile)); Frame(); Key(13); Frame();
                Check(p.S.CurrentView == view && Hits().Any(h => h.Id.StartsWith(inner)) && (tile != "home:manage" || p.S.SettingsTitle == "Manage Install" && p.S.InColumn), $"Enter on {tile} opens its page ({W}x{H})", p.S.CurrentView + " " + string.Join(",", Hits().Select(h => h.Id).Distinct().Take(12)));
                NoBar(tile); Shot(memory, tile[5..] + $"-{W}x{H}", W, H);
                Key(27); Check(p.S.CurrentView == "hub" && Chosen() == tile, $"and Esc comes back to {tile}", p.S.CurrentView);
                if (W != 1920) continue;
                // (with the mouse there and back, and the top bar's keys lead nowhere)
                Click(tile); Check(p.S.CurrentView == view, $"a click on {tile} opens it too", p.S.CurrentView); Frame(); Key(0x22); Check(p.S.CurrentView == view, "Page Down stays on the page", p.S.CurrentView);
                for (int i = 0; i < 3 && p.S.CurrentView != "hub"; i++) { Check(Hits().Any(h => h.Id is "nav:back" or "play:back"), $"{tile} has a way back for the mouse"); Click(Hits().LastOrDefault(h => h.Id is "nav:back" or "play:back").Id ?? "nav:back"); }
                Check(p.S.CurrentView == "hub" && Chosen() == tile, $"which leads to {tile}", p.S.CurrentView);
            }
            // the arrows reach every tile
            var seen = new HashSet<string> { Chosen() }; for (int round = 0; round < 3; round++) foreach (int code in new[] { 0x26, 0x26, 0x25, 0x25, 0x25, 0x27, 0x27, 0x28, 0x25, 0x25, 0x27, 0x27, 0x28, 0x25, 0x27, 0x26, 0x26 }) { Key(code); seen.Add(Chosen()); }
            Check(seen.SetEquals(tiles) && p.S.CurrentView == "hub", "the arrows reach every tile", string.Join(",", tiles.Except(seen)));
            // what is under a page goes back to that page first
            p.S.Activate("home:mods"); Frame(); p.S.Activate("hub:mods"); Frame(); Frame(); NoBar("Your mods"); Shot(memory, $"your-mods-{W}x{H}", W, H); Key(27); Check(p.S.CurrentView == "mods_home", "Your mods goes back to the Mods menu", p.S.CurrentView); Key(27); Check(p.S.CurrentView == "hub" && Chosen() == "home:mods", "and that one to the menu", p.S.CurrentView);
            foreach (string view in new[] { "presets", "mods_downloads", "setup_modding", "rooms" }) { p.S.Navigate(view); Frame(); Frame(); NoBar(view); Shot(memory, $"{view}-{W}x{H}", W, H); }
            p.S.SetNews([new Notice { Id = "one", Title = "A made-up post", Text = "Some words." }, new Notice { Id = "two", Title = "Another", Text = "A few more." }]); p.S.Navigate("news"); Frame(); Frame(); NoBar("News with posts"); Shot(memory, $"posts-{W}x{H}", W, H); p.S.Activate("news:0"); Frame(); Frame(); NoBar("a post"); Shot(memory, $"post-{W}x{H}", W, H);
            Key(27); Check(p.S.CurrentView == "news", "back from a post is the news", p.S.CurrentView); p.S.SetNews([]);
            p.S.Navigate("settings"); foreach (int tab in Enumerable.Range(0, ((Array)p.Get("_settingsTabs")).Length)) { p.S.Activate("tab:" + tab); Frame(); Frame(); NoBar("settings " + tab); Shot(memory, $"settings-{tab}-{W}x{H}", W, H); }
            RoomLines(p, Frame);
            p.S.Navigate("play"); Frame(); p.S.OpenRoomMenu("vanilla"); Frame(); Key(27); Check(p.S.CurrentView == "play" && (string)p.Get("_playOpen") == "vanilla", "a room opened from Vanilla goes back to Vanilla", p.S.CurrentView + p.Get("_playOpen")); Shot(memory, $"vanilla-{W}x{H}", W, H); Key(27); Key(27); Check(p.S.CurrentView == "hub" && Chosen() == "home:play", "and at last to the menu", p.S.CurrentView);
            asked.Clear(); if (p.S.GameWants.Count == 0) { Key(27); Check(asked.SequenceEqual(["game:back"]), "back on the menu goes to the game", string.Join(",", asked)); }
            asked.Clear(); p.S.GameWants.Add("mods"); Click("nav:back"); Check(p.S.HasPrompt && asked.Count == 0, "after a change that needs it the menu asks about a restart"); p.S.Activate("modal:yes"); Check(asked.Contains("game:again"), "and restarts", string.Join(",", asked)); p.S.GameWants.Clear();
            p.S.CloseInGame(); Check(p.S.CurrentView == "play", "the launcher's own window never shows the menu", p.S.CurrentView);
            // Esc in the game's menus: always this menu, on the tile chosen in it last, whatever page was open and however it was closed
            foreach (string tile in tiles)
            {
                p.S.OpenInGame(W, H, 0, pages.PadSource); Check(p.S.CurrentView == "hub", "Esc opens the menu", p.S.CurrentView); p.Set("_sel", Array.IndexOf(tiles, tile)); Frame(); Key(13); string page = p.S.CurrentView; p.S.CloseInGame();
                p.S.OpenInGame(W, H, 0, pages.PadSource); Frame(); Check(page != "hub" && p.S.CurrentView == "hub" && Chosen() == tile, $"and again, on {tile}, after its page was open and a match closed it", page + " " + p.S.CurrentView + Chosen()); p.S.CloseInGame();
            }
            foreach (string view in new[] { "settings", "remap", "presets", "mods", "mods_downloads", "rooms", "play", "profile", "news" }) { p.S.OpenInGame(W, H, 0, pages.PadSource); p.S.Navigate(view); Frame(); p.S.CloseInGame(); p.S.OpenInGame(W, H, 0, pages.PadSource); Check(p.S.CurrentView == "hub" && Chosen() == tiles[^1], $"Esc opens the menu after {view} was open", p.S.CurrentView + Chosen()); p.S.CloseInGame(); }
            p.S.OpenInGame(W, H, 0, pages.PadSource); p.S.Navigate("rooms"); Frame(); Key(27); Check(p.S.CurrentView == "hub", "Esc on the page of a Yuzu room leads to the menu, not to Settings", p.S.CurrentView); p.S.CloseInGame();
        }
        // a controller, as the game hands it over: right, A and B. They are the game's own: its A is the right button (1) and its B the
        // lower one (0) while controllers.ini says nothing else, on an Xbox pad as well.
        memory.WriteArray(GamePages.PadsAt, "Pad"u8.ToArray(), 0, 3); memory.WriteArray(GamePages.PadsAt + 96, "xbox360"u8.ToArray(), 0, 7); memory.Write(GamePages.PadsAt + 160, 1);
        (W, H) = (1920, 1080); void Pad(int bit) { memory.Write(GamePages.PadsAt + 164, 0u); Frame(); memory.Write(GamePages.PadsAt + 164, 1u << bit); Frame(); memory.Write(GamePages.PadsAt + 164, 0u); Frame(); }
        p.Set("_hubWas", ""); p.S.OpenInGame(W, H, 1, pages.PadSource); Frame(); Frame();
        Check(p.S.Hints().SelectMany(h => h.Signs).Any(t => t.Set.ToString() == "Xbox" && t.Text == "B"), "opened from a button of the game, the help bar has the controller's signs before anything is pressed here", string.Join(" ", p.S.Hints().SelectMany(h => h.Signs).Select(t => t.Set + ":" + t.Text)));
        Pad(14); Check(Chosen() == "home:play", "right on the controller goes to Way to play", Chosen()); Pad(1); Check(p.S.CurrentView == "play", "A opens it", p.S.CurrentView);
        Pad(0); Check(p.S.CurrentView == "hub" && Chosen() == "home:play", "B comes back to it", p.S.CurrentView); Shot(memory, "hub-pad", W, H); asked.Clear(); Pad(0); Check(asked.SequenceEqual(["game:back"]), "and B again goes to the game", string.Join(",", asked)); p.S.CloseInGame();
        // what left the menu, with a controller alone: the replays from Profile, and a private room under Vanilla
        foreach (bool signedOut in new[] { true, false })
        {
            p.S.Community.AccountMode = signedOut; p.S.OpenInGame(W, H, 1, pages.PadSource); Frame(); p.Set("_sel", Array.IndexOf(tiles, "home:profile")); Frame(); Pad(1); string Selected() => (string)p.Get("_profSel"); string begins = Selected();
            for (int i = 0; i < 6 && !Selected().StartsWith("comp:tab:"); i++) Pad(i % 2 == 0 ? 14 : 11); for (int i = 0; i < 4 && (string)p.Get("_profTab") != "replays"; i++) Pad(14);
            Check(p.S.CurrentView == "profile" && (string)p.Get("_profTab") == "replays" && Selected() == "comp:tab:replays" && begins == (signedOut ? "community:signin" : "comp:tab:" + ((List<string>)p.Get("_profIds"))[0][9..]), $"the arrows lead from Profile to its Replays tab (an account to sign in to: {signedOut})", begins + " " + Selected() + " " + p.Get("_profTab"));
            if (signedOut) Shot(memory, "profile-replays", W, H);
            for (int i = 0; i < 20 && !Selected().StartsWith("profile:"); i++) Pad(i < 3 ? 13 : i % 2 == 0 ? 12 : 13); Check(Selected().StartsWith("profile:"), "and back to Save data and Privacy, which are there without an account too", Selected()); if (!signedOut) Shot(memory, "profile-no-account", W, H);
            Pad(1); Check(p.S.CurrentView == "settings" && p.S.SettingsTitle == "Profile", "A opens them", p.S.CurrentView + p.S.SettingsTitle); Pad(0); if (p.S.InColumn) Pad(0); Check(p.S.CurrentView == "profile", "and B comes back to Profile", p.S.CurrentView); Pad(0); Check(p.S.CurrentView == "hub" && Chosen() == "home:profile", "and then to the menu", p.S.CurrentView + Chosen()); p.S.CloseInGame();
        }
        p.S.Community.AccountMode = true; p.S.OpenInGame(W, H, 1, pages.PadSource); Frame(); p.Set("_sel", Array.IndexOf(tiles, "home:play")); Frame(); Pad(1); for (int i = 0; i < 4 && Chosen() != "play:open:vanilla"; i++) Pad(14); Pad(1); for (int i = 0; i < 4; i++) Frame();
        for (int i = 0; i < 4 && Chosen() != "play:vanilla:room"; i++) Pad(12); Pad(1); for (int i = 0; i < 4; i++) Frame(); Check(choices().Contains("play:room:host") && choices().Contains("play:room:join"), "signed out, Host and Join are under Way to play > Vanilla > Private room", string.Join(",", choices())); p.S.CloseInGame(); p.S.Community.AccountMode = false;
        {   // SSBU Arena's settings, Remove among them: under Way to play > Ranked, also after an error
            bool supported = p.S.ArenaSupported; var state = p.S.Arena.State; p.S.ArenaSupported = true; var error = ArenaChecks.States().Values.First(x => x is { Kind: OpenSmash.Core.Arena.ArenaStateKind.Error, Installed: true });
            p.S.Arena.State = error; p.Call("ArenaSettingsUpdate"); p.S.OpenInGame(W, H, 22, pages.PadSource); Frame(); p.S.OpenPlayMenu("arena"); for (int i = 0; i < 4; i++) Frame(); Shot(memory, "ranked-error", W, H);
            for (int i = 0; i < 8 && Chosen() != "play:arena:settings"; i++) Pad(i % 2 == 0 ? 12 : 14); bool there = Chosen() == "play:arena:settings"; Pad(1); Frame();
            Check(there && p.S.CurrentView == "settings" && !p.S.InColumn && Hits().Any(h => h.Id.StartsWith("set:")), "after an error of SSBU Arena a controller reaches its settings from Ranked", there + p.S.CurrentView); Pad(0); Check(p.S.CurrentView == "play" && (string)p.Get("_playOpen") == "arena", "and B goes back there", p.S.CurrentView + p.Get("_playOpen")); p.S.CloseInGame();
            (p.S.ArenaSupported, p.S.Arena.State) = (supported, state); p.Call("ArenaSettingsUpdate");
        }
        p.S.GameRunning = false; p.S.Navigate("settings"); p.Frame(); Check(Hits().Any(h => h.Id == "nav:play") && Hits().Any(h => h.Id == "close"), "the launcher's window has its top bar"); p.Press(PhysicalKey.Escape); Check(p.S.CurrentView == "play", "and goes back to Play", p.S.CurrentView);
        void Click(string id)
        {
            var hits = Hits(); var r = hits.Where(h => h.Id == id).OrderByDescending(h => h.R.Width).First().R; double x = (r.X + r.Width / 2) / W, y = (r.Y + r.Height / 2) / H;
            p.S.MouseInGame(x, y, 0); Frame(); p.S.MouseInGame(x, y, 1); p.S.MouseInGame(x, y, 2); Frame();
        }
    }

    // The game's own row of buttons: each opens the page of the tile with its name, the menu of tiles is never seen, and back leads to the game.
    static void Row(string temporary)
    {
        using var p = new Place(temporary, "row"); var asked = new List<string>(); p.S.ActionRequested += id => { if (id.StartsWith("game:")) asked.Add(id); };
        using var pages = GamePages.Create()!; using var memory = Memory(pages, out var held); using var _ = held; bool hub = false;
        void Frame() { p.S.FrozenTime += .3; p.S.InvalidateVisual(); p.S.FrameInGame(1920, 1080, pages); hub |= p.S.CurrentView == "hub"; }
        List<(string Id, System.Drawing.RectangleF R)> Hits() => (List<(string, System.Drawing.RectangleF)>)p.Get("_hits");
        void Key(int code) { p.S.KeyInGame(code, true, 0); p.S.KeyInGame(code, false, 0); Frame(); }
        void Open(int by) { hub = false; asked.Clear(); p.S.OpenInGame(1920, 1080, by, pages.PadSource); Frame(); Frame(); }
        string Shown() => string.Join("|", p.S.CurrentView, p.Get("_profTab"), p.S.CurrentView == "settings" ? p.Get("_settingsTab") : "", p.Get("_playOpen"), p.S.InColumn, p.S.OnPadPage, string.Join(",", Hits().Select(h => h.Id).Distinct().Order()));
        // (16 + n, its page, and its tile in the menu, where it has one: Replays, Controls, Settings and Online have buttons elsewhere in the game's menus only)
        (int N, string View, string Tile)[] buttons = [(1, "profile", ""), (2, "mods_home", "home:mods"), (3, "settings", ""), (4, "settings", ""), (5, "play", ""), (6, "play", "home:play"), (7, "news", "home:news"), (11, "profile", "home:profile"), (12, "settings", "home:manage")];
        p.S.GameRunning = true; p.S.GameBegins();
        Open(1); int chosen = 3; p.Set("_sel", chosen); p.S.CloseInGame();
        foreach (var (n, view, its) in buttons)
        {
            string tile = ""; if (its != "") { Open(1); p.S.Activate(its); Frame(); Frame(); tile = Shown(); Key(27); p.Set("_sel", chosen); p.S.CloseInGame(); } p.S.Navigate("settings"); p.S.Activate("tab:2");
            Open(16 + n); Check(p.S.CurrentView == view && (its == "" || Shown() == tile) && !hub, $"the game's button {n} opens its page{(its == "" ? "" : ", the one of " + its)}", Shown() + " / " + tile);
            Check(n switch { 1 => (string)p.Get("_profTab") == "replays", 3 => p.S.OnPadPage && !p.S.InColumn, 4 => p.S.InColumn && p.S.SettingsTitle == "Settings", 5 => Hits().Any(h => h.Id == "play:room:host"), 12 => p.S.SettingsTitle == "Manage Install", _ => true }, "the right part of it", Shown());
            Key(27); Check(asked.SequenceEqual(["game:back"]) && !hub && !p.S.HasPrompt, "and Esc leads to the game, with no menu between", p.S.CurrentView + string.Join(",", asked)); p.S.CloseInGame();
            Open(16 + n); p.S.Activate(Hits().Last(h => h.Id is "nav:back" or "play:back").Id); Frame(); Check(asked.SequenceEqual(["game:back"]) && !hub, "and so does the arrow in the corner", p.S.CurrentView + string.Join(",", asked)); p.S.CloseInGame();
            Open(16 + n); p.S.GameWants.Add("mods"); Key(27); Check(p.S.HasPrompt && !asked.Contains("game:back") && !hub, "which asks when something needs a restart");
            Key(13); Check(asked.Contains("game:back") && !asked.Contains("game:again") && !p.S.HasPrompt, "with Later marked from the start: Enter takes it", string.Join(",", asked)); asked.Clear(); p.S.GameWants.Add("mods"); Key(27);
            p.S.Activate("modal:yes"); Check(asked.Contains("game:again"), "and restarts", string.Join(",", asked)); p.S.CloseInGame();
            foreach (int by in new[] { 1, 0 }) { Open(16 + n); p.S.CloseInGame(); Open(by); Check(p.S.CurrentView == "hub" && (int)p.Get("_sel") == chosen, $"{(by == 1 ? "the main menu's button" : "Esc")} opens the menu after that, on the tile chosen there last", p.S.CurrentView + p.Get("_sel")); p.S.CloseInGame(); }
        }
        // what lies under a page goes up to that page first
        Open(18); p.S.Activate("hub:mods"); Frame(); Key(27); Check(p.S.CurrentView == "mods_home" && asked.Count == 0, "Your mods goes back to the Mods menu first", p.S.CurrentView); Key(27); Check(asked.Contains("game:back") && !hub, "and that one to the game"); p.S.CloseInGame();
        Open(22); p.S.OpenPlayMenu("vanilla"); Frame(); Key(27); Check(p.S.CurrentView == "play" && (string)p.Get("_playOpen") == "" && !asked.Contains("game:back"), "Vanilla goes back to the ways to play first", p.S.CurrentView + p.Get("_playOpen")); Key(27); Check(asked.Contains("game:back") && !hub, "and those to the game"); p.S.CloseInGame();
        // Esc afterwards: the menu, and from it the game
        Open(23); p.S.CloseInGame(); Open(0); Check(p.S.CurrentView == "hub" && asked.Count == 0, "Esc opens the menu after a page", p.S.CurrentView); Key(27); Check(asked.SequenceEqual(["game:back"]), "and Esc again leads to the game", string.Join(",", asked)); p.S.CloseInGame();
        foreach (int by in new[] { 16, 31, 2, -1, int.MaxValue, int.MinValue }) { Open(0); p.S.Navigate("news"); p.S.CloseInGame(); Open(by); Check(p.S.CurrentView == "hub", $"an opening of no known kind ({by}) is Esc's: the menu", p.S.CurrentView); p.S.CloseInGame(); }
        p.S.GameRunning = false;
    }

    // "Open straight into the game" under the ways to play: only in the game, reached with the pad, and changed only once it was chosen.
    static void WayToPlay(string temporary)
    {
        using var p = new Place(temporary, "way"); bool left = false; p.S.ActionRequested += id => left |= id == "game:back"; using var pages = GamePages.Create()!; using var memory = Memory(pages, out var held); using var _ = held; const string Row = "play:in_game";
        int W = 1920, H = 1080; void Frame() { p.S.FrozenTime += .3; p.S.InvalidateVisual(); p.S.FrameInGame(W, H, pages); }
        List<(string Id, System.Drawing.RectangleF R)> Hits() => (List<(string, System.Drawing.RectangleF)>)p.Get("_hits");
        string[] Choices() => (string[])typeof(OpenSmash.Visuals.ClassicSurface).GetProperty("PlayChoices", BindingFlags.Instance | BindingFlags.NonPublic)!.GetValue(p.S)!;
        string Chosen() => Choices()[(int)p.Get("_sel")]; string Held() => (string?)p.Get("_editRow") ?? "";
        void Pad(int bit) { memory.Write(GamePages.PadsAt + 164, 0u); Frame(); memory.Write(GamePages.PadsAt + 164, 1u << bit); Frame(); memory.Write(GamePages.PadsAt + 164, 0u); Frame(); }
        memory.WriteArray(GamePages.PadsAt, "Pad"u8.ToArray(), 0, 3); memory.WriteArray(GamePages.PadsAt + 96, "xbox360"u8.ToArray(), 0, 7); memory.Write(GamePages.PadsAt + 160, 1);
        const int A = 1, B = 0, Up = 11, Down = 12, Left = 13, Right = 14; bool Says(string value) => p.Text("launcher.ini").Contains("in_game = " + value);
        p.S.Navigate("play"); p.Frame(); Check(!Choices().Contains(Row) && Hits().All(h => h.Id != Row), "the launcher's own window has no such row on Play");
        p.S.GameRunning = true; p.S.GameBegins();
        foreach (var (w, h) in new[] { (1920, 1080), (1280, 720), (1280, 960) })
        {
            (W, H) = (w, h); p.S.OpenInGame(W, H, 22, pages.PadSource); for (int i = 0; i < 5; i++) Frame();
            var row = Hits().Last(x => x.Id == Row).R; Check(row.X >= 0 && row.Right <= W && row.Bottom <= H - 48 && Hits().Where(x => x.Id.StartsWith("play:open:")).All(x => x.R.Bottom <= row.Top), $"the row lies under the panels, in the picture ({W}x{H})", row.ToString());
            Pad(Down); for (int i = 0; i < 4 && Chosen() != Row; i++) Pad(Down); Check(Chosen() == Row, "Down leads to it from the panels", Chosen()); Frame(); Shot(memory, $"way-to-play-{W}", W, H);
            string there = Chosen(); Pad(Down); Check(Chosen() == there, "and it is the last"); Pad(Left); Pad(Right); Check(Held() == "" && !p.S.InGameChosen, "Left and Right alone change nothing");
            Pad(Up); Check(Chosen().StartsWith("play:open:"), "Up goes back to a panel", Chosen()); Pad(Down); Check(Chosen() == Row, "and Down to the row again", Chosen());
            p.S.CloseInGame();
        }
        (W, H) = (1920, 1080); p.S.OpenInGame(W, H, 22, pages.PadSource); Frame(); Frame(); for (int i = 0; i < 4 && Chosen() != Row; i++) Pad(Down);
        Pad(A); Check(Held() == Row && !p.S.InGameChosen, "A holds the row and changes nothing yet", Held()); Pad(Right); Check(Held() == Row && !p.S.InGameChosen, "Right chooses On, not written yet"); Frame(); Shot(memory, "way-to-play-held", W, H);
        Pad(Up); Check(Chosen() == Row && Held() == Row, "held, Up leads nowhere");
        Pad(B); Check(Held() == "" && !p.S.InGameChosen && !Says("1") && p.S.CurrentView == "play" && p.S.InGame, "B puts the old answer back and stays on the page", p.S.CurrentView);
        Pad(A); Pad(Right); Pad(A); Check(Held() == "" && p.S.InGameChosen && Says("1"), "A keeps On: launcher.ini has it", p.Text("launcher.ini"));
        Pad(A); Pad(Left); Pad(A); Check(!p.S.InGameChosen && Says("0"), "and Off the same way", p.Text("launcher.ini"));
        Check(p.S.InGame && p.S.GameRunning && p.S.GameWants.Count == 0 && Hits().Any(h => h.Id == Row), "turned off, the pages stay in the running game, and nothing asks for a restart", string.Join(",", p.S.GameWants));
        void Click(float at) { var r = Hits().Last(x => x.Id == Row).R; double x = (r.X + r.Width * at) / W, y = (r.Y + r.Height / 2) / H; foreach (int what in new[] { 0, 1, 2 }) p.S.MouseInGame(x, y, what); Frame(); }
        Click(.93f); Check(p.S.InGameChosen, "a click on On turns it on"); Click(.93f); Check(p.S.InGameChosen, "and another one leaves it on"); Click(.75f); Check(!p.S.InGameChosen, "a click on Off turns it off");
        p.S.KeyInGame(27, true, 0); p.S.KeyInGame(27, false, 0); Frame(); Check(left, "Esc leaves the page for the game as before", p.S.CurrentView); p.S.CloseInGame(); p.S.GameRunning = false;
    }

    // Profile and Manage install, the two tiles of the game's row that the menu of tiles does not have: their pages, what of Settings they hold, and back.
    static void Parts(string temporary)
    {
        using var p = new Place(temporary, "parts"); var asked = new List<string>(); p.S.ActionRequested += id => { if (id.StartsWith("game:") || id.StartsWith("settings:") || id.StartsWith("update:")) asked.Add(id); };
        using var pages = GamePages.Create()!; using var memory = Memory(pages, out var held); using var _ = held; int W = 1920, H = 1080; bool hub = false;
        void Frame() { p.S.FrozenTime += 1; p.S.InvalidateVisual(); p.S.FrameInGame(W, H, pages); hub |= p.S.CurrentView == "hub"; }
        List<(string Id, System.Drawing.RectangleF R)> Hits() => (List<(string, System.Drawing.RectangleF)>)p.Get("_hits");
        void Key(int code) { p.S.KeyInGame(code, true, 0); p.S.KeyInGame(code, false, 0); Frame(); }
        void Open(int entry) { hub = false; asked.Clear(); p.S.OpenInGame(W, H, 16 + entry, pages.PadSource); Frame(); Frame(); }
        T Of<T>(object of, string name) => (T)of.GetType().GetField(name)!.GetValue(of)!;
        string[] Tabs() => [.. ((Array)p.Get("_settingsTabs")).Cast<object>().Select(t => Of<string>(t, "Name"))]; string Tab() => Tabs()[(int)p.Get("_settingsTab")];
        string[] Rows() => [.. ((Array)p.Call("GetVisibleSettings")!).Cast<object>().Select(r => Of<string>(r, "Key"))]; string Chosen() => Rows()[(int)p.Get("_sel")];
        const int Enter = 13, Esc = 27, Up = 0x26, Right = 0x27, Down = 0x28; string[] manage = ["Update", "DLC", "Storage", "Game files"], own = ["Save data", "Privacy"];
        p.S.Community.HasApp = true; p.S.GameRunning = true; p.S.GameBegins(); p.S.Navigate("settings"); string[] all = Tabs(); p.S.Navigate("play");
        foreach (var (w, h) in new[] { (1920, 1080), (1280, 720), (2560, 1440), (1024, 576) })
        {
            (W, H) = (w, h); string size = $"({W}x{H})", at = W == 1920 ? "" : $"-{W}x{H}";
            bool Inside() => Hits().All(x => x.R.X >= -1 && x.R.Y >= -1 && x.R.Right <= W + 1 && x.R.Bottom <= H + 1) && !Hits().Any(x => x.Id is "close" or "min" or "max" or "brand" || x.Id.StartsWith("nav:") && x.Id != "nav:back");
            Open(12); Check(p.S.CurrentView == "settings" && p.S.OptionsTitle == "Manage Install" && Tabs().SequenceEqual(manage) && Tab() == "Update" && p.S.InColumn && !hub, $"entry 12 opens Manage Install with its own pages alone {size}", p.S.CurrentView + p.S.OptionsTitle + string.Join(",", Tabs()));
            foreach (string page in manage)
            {
                Check(Tab() == page && Inside() && Hits().Count(x => x.Id.StartsWith("tab:")) == 4, $"{page}: all of it in the picture, beside the list of four {size}", Tab()); Shot(memory, "manage-" + page.Replace(" ", "-").ToLowerInvariant() + at, W, H);
                if (page != manage[^1]) Key(Down);
            }
            Check(Rows().SequenceEqual(["game_files"]), "Game files has its one row", string.Join(",", Rows()));
            Key(Esc); Check(asked.SequenceEqual(["game:back"]) && !hub && !p.S.HasPrompt, $"and Esc leads to the game {size}", p.S.CurrentView + string.Join(",", asked)); p.S.CloseInGame(); Check(p.S.OptionsTitle == "Settings" && Tabs().SequenceEqual(all), "Settings has all its pages again", string.Join(",", Tabs()));

            Open(11); Check(p.S.CurrentView == "profile" && !hub && Inside() && Hits().Any(x => x.Id == "community:signin"), $"entry 11 opens Profile, with signing in on its card {size}", p.S.CurrentView + string.Join(",", Hits().Select(x => x.Id)));
            var tiles = new[] { "community:signin", "profile:save", "profile:privacy" }.Select(id => Hits().LastOrDefault(x => x.Id == id).R).ToArray();
            Check(tiles.All(r => r.Width > 60 && r.Height > 30) && tiles[0].Bottom <= tiles[1].Y && tiles[1].Right <= tiles[2].X, "Save data and Privacy side by side under it", string.Join(" ", tiles)); Shot(memory, "profile" + at, W, H);
            Key(Esc); Check(asked.SequenceEqual(["game:back"]) && !hub, "and Esc leads to the game", p.S.CurrentView + string.Join(",", asked)); p.S.CloseInGame();
        }
        (W, H) = (1920, 1080);

        // signed in, the two lie under the account's own tiles
        p.S.Community.AccountMode = true; p.S.Community.Me = new OpenSmash.Core.Profile { Username = "Player", Tag = 7 }; foreach (var (w, h) in new[] { (1280, 720), (1024, 576) })
        {
            (W, H) = (w, h); Open(11); var card = new[] { "community:shown", "community:signout", "profile:save", "profile:privacy" }.Select(id => Hits().LastOrDefault(x => x.Id == id).R).ToArray();
            Check(card.All(r => r.Width > 60 && r.Height > 24 && r.Bottom < H) && card[0].Bottom <= card[1].Y && card[1].Bottom <= card[2].Y && card[2].Right <= card[3].X, $"signed in they lie under Sign out ({W}x{H})", string.Join(" ", card)); Shot(memory, $"profile-signed-in-{W}x{H}", W, H); p.S.CloseInGame();
        }
        (p.S.Community.AccountMode, p.S.Community.Me) = (false, null); (W, H) = (1920, 1080);

        // the arrows on the card, into a part and back onto its tile
        Open(11); Check((string)p.Get("_profSel") == "community:signin", "it begins on signing in", (string)p.Get("_profSel")); Key(Down); Check((string)p.Get("_profSel") is "profile:save" or "profile:privacy", "down from there are the two", (string)p.Get("_profSel"));
        if ((string)p.Get("_profSel") != "profile:save") Key(0x25); Check((string)p.Get("_profSel") == "profile:save" && (string)p.Get("_help") == "Your save is backed up first.", "Save data, with its line", (string)p.Get("_profSel") + p.Get("_help"));
        Key(Enter); Check(p.S.CurrentView == "settings" && p.S.OptionsTitle == "Profile" && Tabs().SequenceEqual(own) && Tab() == own[0] && !p.S.InColumn && Chosen() == "complete_save" && Rows().Take(2).SequenceEqual(["complete_save", "unlock_fighters"]), "A opens its rows", p.S.OptionsTitle + string.Join(",", Tabs().Concat(Rows()))); Shot(memory, "profile-save", W, H);
        string saved = p["complete_save"]; Key(Enter); Key(saved == "on" ? 0x25 : Right); Key(Enter); Check(p["complete_save"] != saved && p.S.GameWants.Count == 1, "a choice there is Settings' own, and wants a restart", p["complete_save"] + saved + p.S.GameWants.Count);
        Key(Esc); Check(p.S.InColumn && asked.All(a => a != "game:back"), "Esc goes to the list of the two first"); Key(Esc); Check(p.S.CurrentView == "profile" && (string)p.Get("_profSel") == "profile:save" && !asked.Contains("game:back"), "then to Profile, on the tile", p.S.CurrentView + p.Get("_profSel"));
        Key(Esc); Check(p.S.HasPrompt && !asked.Contains("game:back"), "and on the way to the game it asks about the restart"); p.S.Activate("modal:yes"); Check(asked.Contains("game:again"), "and restarts", string.Join(",", asked)); p.S.CloseInGame();
        Open(11); Click("profile:privacy"); Check(p.S.OptionsTitle == "Profile" && Tab() == "Privacy" && Chosen() == "reports" && !p.S.InColumn, "a click on Privacy opens that", Tab()); Shot(memory, "profile-privacy", W, H);
        Click("nav:back"); if (p.S.CurrentView == "settings") Click("nav:back"); Check(p.S.CurrentView == "profile" && (string)p.Get("_profSel") == "profile:privacy", "the arrow in the corner leads back to it", p.S.CurrentView + p.Get("_profSel")); p.S.CloseInGame();
        Open(11); Check((string)p.Get("_profSel") == "community:signin", "the next time it begins at the start", (string)p.Get("_profSel")); Click("profile:save"); p.S.CloseInGame(); Check(Tabs().SequenceEqual(all) && p.S.OptionsTitle == "Settings", "closed from there Settings is what it was", string.Join(",", Tabs()));

        // what needs the game closed asks first, through the window's own way (MainWindow.InGame.cs)
        Open(12); Key(Down); Key(Down); Key(Down); Key(Right); Check(Chosen() == "game_files" && !p.S.InColumn, "right goes to the row", p.S.InColumn.ToString()); Key(Enter); Check(asked.SequenceEqual(["settings:game"]), "which asks for what Settings asks for", string.Join(",", asked)); p.S.CloseInGame();
        var leads = typeof(MainWindow).GetMethod("NeedsGameClosed", BindingFlags.Static | BindingFlags.NonPublic)!; var beside = typeof(MainWindow).GetMethod("BesideGame", BindingFlags.Static | BindingFlags.NonPublic)!;
        foreach (var (id, closes) in new[] { ("settings:game", true), ("update:apply", true), ("update:build", true), ("storage:move", true), ("dlc:files", true), ("update:check", false), ("community:signin", false) })
            Check((bool)leads.Invoke(null, [id])! && (bool)beside.Invoke(null, [id])! == !closes, $"{id} {(closes ? "asks to close the game" : "is done beside the game")}");
        // the menus around it: Esc's opens Settings whole, and neither of the two is a tile there
        Open(12); p.S.CloseInGame(); Open(4); Check(Tabs().SequenceEqual(all) && p.S.OptionsTitle == "Settings", "Settings from its own entry is whole", string.Join(",", Tabs())); p.S.CloseInGame(); Open(8); p.S.CloseInGame(); Open(12); Check(Tabs().SequenceEqual(manage), "after a page of Options too", string.Join(",", Tabs())); p.S.CloseInGame();
        p.S.GameRunning = false; p.S.Navigate("profile"); p.Frame(); Check(!Hits().Any(x => x.Id.StartsWith("profile:")), "the launcher's own Profile page is as it was");
        void Click(string id) { var r = Hits().Last(x => x.Id == id).R; double x = (r.X + r.Width / 2) / W, y = (r.Y + r.Height / 2) / H; p.S.MouseInGame(x, y, 0); Frame(); p.S.MouseInGame(x, y, 1); p.S.MouseInGame(x, y, 2); Frame(); }
    }

    // "Close the game?" asked by a button or a row of Manage install: turned down, that one is the chosen one again, whatever turned it down.
    static void Askers(string temporary)
    {
        using var p = new Place(temporary, "askers"); var asks = typeof(MainWindow).GetMethod("ActionInGame", BindingFlags.Instance | BindingFlags.NonPublic)!;
        using var pages = GamePages.Create()!; using var memory = Memory(pages, out var held); using var _ = held; const int W = 1920, H = 1080, Enter = 13, Esc = 27, Up = 0x26, Right = 0x27, Down = 0x28;
        p.S.ActionRequested += id => asks.Invoke(p.Window, [id]);   // (the window's own way, which a test's window has off)
        void Frame() { p.S.FrozenTime += 1; p.Set("_ownFile", "made up"); p.Set("_saveReadAt", p.S.FrozenTime!); p.S.InvalidateVisual(); p.S.FrameInGame(W, H, pages); }
        List<(string Id, System.Drawing.RectangleF R)> Hits() => (List<(string, System.Drawing.RectangleF)>)p.Get("_hits");
        void Key(int code) { p.S.KeyInGame(code, true, 0); p.S.KeyInGame(code, false, 0); Frame(); }
        void Mouse(string id, params int[] what) { var r = Hits().Last(x => x.Id == id).R; foreach (int w in what) p.S.MouseInGame((r.X + r.Width / 2) / W, (r.Y + r.Height / 2) / H, w); Frame(); }
        int pad = GamePages.PadsAt; memory.WriteArray(pad, "Pad"u8.ToArray(), 0, 3); memory.WriteArray(pad + 96, "xbox360"u8.ToArray(), 0, 7); memory.Write(pad + 160, 1);
        void Pad(int button) { memory.Write(pad + 164, 1u << button); Frame(); memory.Write(pad + 164, 0u); Frame(); }
        void To(int page) { p.S.OpenInGame(W, H, 28, pages.PadSource); Frame(); Frame(); for (int i = 0; i < page; i++) Key(Down); Key(Right); }
        string Chosen() => (string)p.Get("_hover");
        p.S.GameRunning = true; p.S.GameBegins(); p.S.ShaderRebuildSupported = true; p.Set("_updateState", "available");
        foreach (var (page, buttons) in new[] { (0, new[] { "update:build", "update:apply" }), (1, ["dlc:files", "dlc:folder"]), (2, ["storage:move", "storage:shaders", "storage:own_copy"]) })
            foreach (string button in buttons)
            {
                To(page); Check(Hits().Any(h => h.Id == button), button + " is on its page", string.Join(",", Hits().Select(h => h.Id)));
                foreach (var (how, ask, no) in new (string, Action, Action)[]
                {
                    ("Enter on Cancel", () => Key(Enter), () => Key(Enter)), ("Esc", () => Key(Enter), () => Key(Esc)), ("A on Cancel", () => Pad(1), () => Pad(1)), ("B", () => Pad(1), () => Pad(0)),
                    ("a click on Cancel", () => Mouse(button, 0, 1, 2), () => Mouse("modal:no", 0, 1, 2)), ("the mouse's back button", () => Mouse(button, 0, 1, 2), () => Mouse("modal:no", 0, 3)),
                })
                {
                    p.Set("_keys", true); p.Set("_hover", button); Frame(); ask(); bool asked = p.S.HasPrompt && Hits().Any(h => h.Id == "modal:yes"); no();
                    Check(asked && !p.S.HasPrompt && !p.S.InColumn && Chosen() == button, $"{button}: chosen again after {how}", $"asked {asked}, chosen {Chosen()}, in the list {p.S.InColumn}");
                }
                if (button == "update:build") Shot(memory, "asker-chosen-again", W, H);
                p.S.MouseInGame(.5, .16, 0); Frame(); Check(Chosen() == button, "a mouse moved over nothing leaves it", Chosen()); Key(Up); Key(Down); Check(Hits().Any(h => h.Id == Chosen()) && !p.S.InColumn, "and the arrows go on from it", Chosen());
                p.S.CloseInGame();
            }
        // nothing chosen at all, as after a mouse that lies on nothing: Right shows where one is
        To(0); p.Set("_hover", ""); p.S.KeyInGame(Right, true, 0); Check(Chosen().StartsWith("update:") && !p.S.InColumn, "Right with nothing chosen marks a button", Chosen()); p.S.CloseInGame();
        // a row: it is marked by its place, for which no button may count as chosen
        To(3); foreach (int no in new[] { Enter, Esc }) { Key(Enter); bool asked = p.S.HasPrompt; Key(no); Check(asked && !p.S.HasPrompt && Chosen() == "" && !p.S.InColumn, "Game files: its row is the chosen one again", $"asked {asked}, chosen {Chosen()}"); }
        Shot(memory, "asker-row", W, H); p.S.CloseInGame(); p.S.GameRunning = false;
    }

    // Signing in or out on Profile in the game: asked about the restart on the way back when the game that runs would not learn of it.
    static void SignIns(string temporary)
    {
        using var p = new Place(temporary, "signins"); var asked = new List<string>(); p.S.ActionRequested += id => { if (id.StartsWith("game:")) asked.Add(id); };
        using var pages = GamePages.Create()!; using var memory = Memory(pages, out var held); using var _ = held; const int Esc = 27;
        void Frame() { p.S.FrozenTime += 1; p.S.InvalidateVisual(); p.S.FrameInGame(1920, 1080, pages); }
        void Key(int code) { p.S.KeyInGame(code, true, 0); p.S.KeyInGame(code, false, 0); Frame(); }
        void Open() { asked.Clear(); p.S.OpenInGame(1920, 1080, 27, pages.PadSource); Frame(); Frame(); }
        void Is(bool signedIn) { p.S.Community.Me = signedIn ? new OpenSmash.Core.Profile { Username = "Player", Tag = 7 } : null; typeof(MainWindow).GetMethod("AccountAndGame", BindingFlags.Instance | BindingFlags.NonPublic)!.Invoke(p.Window, null); Frame(); }
        p.S.Community.HasApp = p.S.Community.AccountMode = true;
        foreach (bool before in new[] { false, true })
        {
            string what = before ? "signing out" : "signing in"; typeof(MainWindow).GetField("_gameSignedIn", BindingFlags.Instance | BindingFlags.NonPublic)!.SetValue(p.Window, before);
            p.S.Community.Me = before ? new OpenSmash.Core.Profile { Username = "Player", Tag = 7 } : null; p.S.GameRunning = true; p.S.GameBegins();
            Open(); Key(Esc); Check(!p.S.HasPrompt && asked.SequenceEqual(["game:back"]), "nothing done on Profile, nothing asked", string.Join(",", asked)); p.S.CloseInGame();
            Open(); Is(!before); Key(Esc); Check(p.S.HasPrompt && asked.Count == 0, $"after {what} the way back asks about the restart", string.Join(",", asked)); p.S.Activate("modal:yes"); Check(asked.SequenceEqual(["game:again"]), "and Restart restarts", string.Join(",", asked)); p.S.CloseInGame();
            Open(); Key(Esc); p.S.Activate("modal:no"); Check(asked.SequenceEqual(["game:back"]), "Later goes back", string.Join(",", asked)); p.S.CloseInGame(); Open(); Key(Esc); Check(!p.S.HasPrompt, "and is not asked again"); p.S.CloseInGame();
            Open(); Is(before); Is(!before); Is(before); Key(Esc); Check(!p.S.HasPrompt, "undone again there is nothing to ask"); p.S.CloseInGame();
            Is(!before); Open(); Key(Esc); Check(p.S.HasPrompt, "done in the browser after the pages were closed: asked the next time"); p.S.Activate("modal:no"); p.S.CloseInGame();
            p.S.GameRunning = false; Is(!before); p.S.GameRunning = true; p.S.GameBegins(); Open(); Key(Esc); Check(!p.S.HasPrompt, "with no game running it waits for nothing"); p.S.CloseInGame(); p.S.GameRunning = false;
        }
    }

    // The pages behind Controls, Display and Online on the game's Options screen: each stands alone on its own rows, under "Options" and its name.
    static void Options(string temporary)
    {
        using var p = new Place(temporary, "options", ("display.ini", "show_advanced = 0\nwindow = borderless\n")); var asked = new List<string>(); p.S.ActionRequested += id => { if (id.StartsWith("game:")) asked.Add(id); };
        using var pages = GamePages.Create()!; using var memory = Memory(pages, out var held); using var _ = held; int W = 1920, H = 1080;
        void Frame() { p.S.FrozenTime += 1; p.S.InvalidateVisual(); p.S.FrameInGame(W, H, pages); }
        List<(string Id, System.Drawing.RectangleF R)> Hits() => (List<(string, System.Drawing.RectangleF)>)p.Get("_hits");
        void Key(int code) { p.S.KeyInGame(code, true, 0); p.S.KeyInGame(code, false, 0); Frame(); }
        void Open(int entry) { asked.Clear(); p.S.OpenInGame(W, H, 16 + entry, pages.PadSource); Frame(); Frame(); }
        T Of<T>(object of, string name) => (T)of.GetType().GetField(name)!.GetValue(of)!;
        object[] Visible() => ((Array)p.Call("GetVisibleSettings")!).Cast<object>().ToArray(); string[] Rows() => [.. Visible().Select(r => Of<string>(r, "Key"))];
        string[] Heads() => (string[])p.Call("OptionsHeadings", new object[] { Rows() })!; string Chosen() => Rows()[(int)p.Get("_sel")];
        void To(string key) { for (int i = 0; i < 20 && Chosen() != key; i++) Key(Array.IndexOf(Rows(), key) > (int)p.Get("_sel") ? 0x28 : 0x26); Check(Chosen() == key, "the arrows go to " + key, Chosen()); }
        string Page() => p.S.OptionsTitle; string Help() => (string)p.Get("_help");
        bool Alone() => !Hits().Any(h => h.Id.StartsWith("tab") || h.Id is "close" or "min" or "max" or "brand" || h.Id.StartsWith("nav:") && h.Id != "nav:back") && Hits().Count(h => h.Id == "nav:back") == 1;
        const int Enter = 13, Esc = 27, Left = 0x25, Right = 0x27, Down = 0x28;
        p.S.GameRunning = true; p.S.GameBegins();
        foreach (var (w, h) in new[] { (1920, 1080), (1280, 720), (2560, 1440) })
        {
            (W, H) = (w, h);
            foreach (var (entry, name) in new[] { (8, "Display"), (9, "Controls"), (10, "Online") })
            {
                Open(entry); Check(p.S.CurrentView == "settings" && Page() == "Options/" + name && Alone() && !p.S.InColumn && !p.S.OnPadPage, $"entry {entry} opens Options > {name}, with nothing beside it ({W}x{H})", p.S.CurrentView + Page() + string.Join(",", Hits().Select(x => x.Id).Distinct()));
                float u = H / 720f; long at = GamePages.PicturesAt + (long)(memory.ReadInt32(8) & 3) * GamePages.MostWide * GamePages.MostHigh * 4; (int R, int G, int B, int A) Dot(float x, float y) { long o = at + ((long)(y * u) * W + (long)(x * u)) * 4; return (memory.ReadByte(o), memory.ReadByte(o + 1), memory.ReadByte(o + 2), memory.ReadByte(o + 3)); }
                var band = Dot(700, 6); var foot = Dot(4, 652); Check(band.B > band.R && band.R > band.G + 40 && foot == (0, 0, 0, 255) && Dot(100, 640).R > 200, "with the purple band and the tall black bar of the game's own", $"{band} {foot} {Dot(100, 640)}");
                Check(Enumerable.Range(0, 400).All(i => Solid(memory, W, i % 20 * (W - 1) / 19f, i / 20 * (H - 1) / 19f) == 255), "solid all over");
                Check(Hits().All(x => x.R.X >= -1 && x.R.Y >= -1 && x.R.Right <= W + 1 && x.R.Bottom <= H + 1), "all of it in the picture");
                Shot(memory, $"options-{name.ToLowerInvariant()}" + (W == 1920 ? "" : $"-{W}x{H}"), W, H);
                Key(Esc); Check(asked.SequenceEqual(["game:back"]) && !p.S.HasPrompt, "and Esc leads to the game", string.Join(",", asked)); p.S.CloseInGame();
                Open(entry); p.S.Activate("nav:back"); Frame(); Check(asked.SequenceEqual(["game:back"]), "and so does the arrow in the corner", string.Join(",", asked)); p.S.CloseInGame();
            }
        }
        (W, H) = (1920, 1080);

        // Display: the rows in their sections, the ones few people touch only with the switch, which is the last and stays chosen
        string[] plain = [.. new[] { "window", "window_size", "aspect", "screen:brightness", "render_scale", "pacing", "volume", "menu_sounds", "overlay", "hide_cursor", "ui_language", "language", "show_advanced" }]; string[] more = OperatingSystem.IsWindows() ? ["renderer", "gpu"] : ["renderer"];
        Open(8); Check(Rows().SequenceEqual(plain) && Heads().Where(h => h != "").SequenceEqual(["Window", "Picture", "Audio", "Interface", "Advanced"]) && Array.IndexOf(Heads(), "Advanced") == 12, "Display has its rows under their headings", string.Join(",", Rows()) + "|" + string.Join(",", Heads()));
        Check(Chosen() == "window", "it begins on the first", Chosen()); Key(Right); Check(p["window"] == "borderless" && p.Get("_editRow") is null, "an arrow alone changes nothing", p["window"]);
        Key(Enter); Key(Left); Check((string?)p.Get("_editRow") == "window" && p["window"] == "borderless", "A holds the row"); Shot(memory, "options-display-held", W, H);
        Key(Esc); Check(asked.Count == 0 && p["window"] == "borderless", "Esc puts it back and stays on the page", p["window"]); Key(Enter); Key(Left); Key(Enter);
        Check(p["window"] == "windowed" && p.Text("display.ini").Contains("window = windowed") && asked.SequenceEqual(["game:settings"]) && p.S.GameWants.Count == 0, "A, an arrow and A change it: saved, the game told, no restart wanted", p.Text("display.ini") + string.Join(",", asked));
        To("render_scale"); Key(Enter); Check((string?)p.Get("_openDropdownKey") == "render_scale", "A opens a list"); Key(Down); Shot(memory, "options-display-list", W, H); Key(Enter); Check(p.Text("display.ini").Contains("render_scale = auto") && Page() == "Options/Display", "and picks from it", p.Text("display.ini"));
        To("show_advanced"); asked.Clear(); Key(Enter); Key(Right); Key(Enter); Check(p.Text("display.ini").Contains("show_advanced = 1") && Rows().SequenceEqual([.. plain[..^1], .. more, "show_advanced"]) && Chosen() == "show_advanced" && p.S.GameWants.Count == 0, "Show advanced settings shows them and stays chosen", string.Join(",", Rows()) + Chosen()); Frame(); Shot(memory, "options-display-advanced", W, H);
        var row = Hits().Last(h => h.Id == "set:" + ((Array)p.Get("_settings")).Cast<object>().ToList().FindIndex(r => Of<string>(r, "Key") == "show_advanced")).R; Check(row.Bottom <= H * 648 / 720f && row.Height > 60 * H / 720f, "in sight, clear of the bar", row.ToString());
        To("renderer"); Check(Help() == "Choose DXVK if the picture is wrong. Applies after a restart.", "a row that waits for a restart says so", Help()); Key(Enter); Key(Down); Key(Down); Key(Enter); if (p["renderer"] != "vulkan") Check(false, "the renderer was changed", p["renderer"]);
        Key(Esc); Check(p.S.HasPrompt && !asked.Contains("game:back"), "it asks about the restart on the way out"); Key(Enter); Check(asked.Contains("game:back") && !asked.Contains("game:again") && !p.S.HasPrompt, "and Later leads to the game", string.Join(",", asked)); p.S.CloseInGame();
        Open(8); Check(Rows().Contains("renderer") && Chosen() == "window", "the switch is remembered"); Key(Esc); Check(asked.SequenceEqual(["game:back"]), "nothing is asked twice"); p.S.CloseInGame();
        // (the mouse: a click on a choice, the wheel, the switch flipped back)
        Open(8); void Click(string id) { var r = Hits().Last(h => h.Id == id).R; double x = (r.X + r.Width / 2) / W, y = (r.Y + r.Height / 2) / H; p.S.MouseInGame(x, y, 0); Frame(); p.S.MouseInGame(x, y, 1); p.S.MouseInGame(x, y, 2); Frame(); }
        string Id(string key) => "set:" + ((Array)p.Get("_settings")).Cast<object>().ToList().FindIndex(r => Of<string>(r, "Key") == key);
        Click(Id("window") + ":opt:1"); Check(p["window"] == "borderless", "a click on a choice takes it", p["window"]); for (int i = 0; i < 20; i++) p.S.MouseInGame(.5, .5, 5); Frame(); Click(Id("show_advanced") + ":opt:1"); Check(p["show_advanced"] == "0" && Rows().SequenceEqual(plain), "the wheel reaches the last row, and a click turns it off", p["show_advanced"]);
        p.S.MouseInGame(.5, .5, 3); Check(asked.Contains("game:back"), "the mouse's back button leads to the game"); p.S.CloseInGame();

        // Online: the profile first, then what the online mode uses, and no more
        foreach (var (mode, rows) in new[] { ("auto", "screen:online,name,lobby,region,net_ping,online_delay"), ("private", "screen:online,name,lobby,region,code,net_ping,online_delay"), ("custom", "screen:online,name,lobby,code,server,direct,net_ping,online_delay") })
        {
            Open(10); p.S.ChangeSetting("lobby", mode); Frame(); Check(string.Join(",", Rows()) == rows && Heads().Where(h => h != "").SequenceEqual(["Profile", "Connection", "In game"]), $"Online has the rows of its online mode ({mode})", string.Join(",", Rows()) + "|" + string.Join(",", Heads())); Shot(memory, "options-online-" + mode, W, H); p.S.CloseInGame();
        }
        Open(10); p.S.ChangeSetting("lobby", "auto"); Frame(); To("net_ping"); Frame(); Shot(memory, "options-online-ping", W, H); string ping = p["net_ping"]; Key(Enter); Key(ping == "1" ? Left : Right); Key(Enter); Check(p["net_ping"] != ping && p.S.GameWants.Contains("net_ping") && p.Text("display.ini").Contains("net_ping = " + p["net_ping"]), "a row there is changed and saved, for the next start", p["net_ping"]);
        To("region"); Check(Help() == "Players on another region are not listed. Applies after a restart.", "its own words come first", Help());
        Key(Esc); Check(p.S.HasPrompt, "asked about on the way out"); p.S.Activate("modal:yes"); Check(asked.Contains("game:again"), "and restarted", string.Join(",", asked)); p.S.CloseInGame();

        // (every row of Settings' Online is somewhere on the page: which ones show is the online mode's)
        var table = (System.Collections.IDictionary)typeof(ClassicSurface).GetField("OptionsRows", BindingFlags.Static | BindingFlags.NonPublic)!.GetValue(null)!; var online = (((string, string[])[])table["Online"]!).SelectMany(r => r.Item2).ToArray();
        Check(SettingCatalog.Keys("Online", SettingLaunchers.Avalonia).All(online.Contains), "no row of Settings' Online is missing there", string.Join(",", SettingCatalog.Keys("Online", SettingLaunchers.Avalonia).Except(online)));

        // the rows for the game's own screens: the game is told which one, once, and closes the page itself
        string[] ownRows = ["screen:controls", "screen:brightness", "screen:online"];
        foreach (var (entry, key, number) in new[] { (9, ownRows[0], 1), (8, ownRows[1], 2), (10, ownRows[2], 3) })
        {
            string to = "game:screen:" + number;
            Open(entry); To(key); Frame(); Shot(memory, "options-opens-" + number, W, H); Check(!Help().Contains("restart") && Help().Length > 20, "its line says what is there", Help());
            Key(Enter); Key(Enter); Check(asked.SequenceEqual([to]) && !p.S.HasPrompt, $"A on {key} asks the game for its screen {number}, once", string.Join(",", asked)); p.S.CloseInGame();
            Open(entry); Click(Id(key)); Check(asked.SequenceEqual([to]), "and so does a click, also when the pages come again", string.Join(",", asked)); p.S.CloseInGame();
            Open(entry); To(key); p.S.GameWants.Add("renderer"); Key(Enter); Check(p.S.HasPrompt && asked.Count == 0, "a restart that waits is asked about first"); Key(Enter); Check(asked.SequenceEqual([to]) && p.S.GameWants.Count == 0, "Later goes on to the game's screen", string.Join(",", asked)); p.S.CloseInGame();
            Open(entry); To(key); p.S.GameWants.Add("renderer"); Key(Enter); p.S.Activate("modal:yes"); Check(asked.SequenceEqual(["game:again"]), "and Restart restarts", string.Join(",", asked)); p.S.CloseInGame();
            p.S.GameScreens = false; Open(entry); Check(!Rows().Any(ownRows.Contains) && Rows().Length > 0 && !Rows().Any(k => k.StartsWith("screen:")), "without a way to the game's screens there is no row for them", string.Join(",", Rows())); p.S.CloseInGame(); p.S.GameScreens = true;
        }
        Open(8); To("volume"); Key(Enter); Key(Left); string volume = p["volume"]; asked.Clear(); Click(Id("screen:brightness")); Check(p["volume"] == volume && p.Get("_editRow") is null && asked.SequenceEqual(["game:screen:2"]), "a level that is still held keeps its old value on the way there", p["volume"] + string.Join(",", asked)); p.S.CloseInGame();
        {   // (what the game finds in its memory: that settings were saved, and the order with its number)
            typeof(MainWindow).GetField("_pages", BindingFlags.Instance | BindingFlags.NonPublic)!.SetValue(p.Window, pages); int before = memory.ReadInt32(12);
            typeof(MainWindow).GetMethod("GameAction", BindingFlags.Instance | BindingFlags.NonPublic)!.Invoke(p.Window, ["game:screen:3"]); int at = GamePages.OrdersAt + (before + 1) % GamePages.Orders * 16;
            Check(memory.ReadInt32(12) == before + 2 && (memory.ReadInt32(at), memory.ReadInt32(at + 4)) == (4, 3), "order 4 carries the screen's number", $"{memory.ReadInt32(12) - before} {memory.ReadInt32(at)} {memory.ReadInt32(at + 4)}"); typeof(MainWindow).GetField("_pages", BindingFlags.Instance | BindingFlags.NonPublic)!.SetValue(p.Window, null);
        }

        // the levels of the game's own sound: rows only where the game says that they can be set, heard while they are held, put back when not kept
        {
            string[] levels = ["game_music", "game_effects", "game_voices"]; void Is(int which, int now, int can) { memory.Write(GamePages.ValuesAt + 4 + which * 8, now); memory.Write(GamePages.ValuesAt + 8 + which * 8, can); }
            bool slow = false; void Obeys(string a) { if (!slow && a.Split(':') is ["game", "value", var which, var to]) Is(int.Parse(which), int.Parse(to), 1); } p.S.ActionRequested += Obeys;   // (the game)
            Open(8); Check(!Rows().Any(levels.Contains), "a game that knows none of its levels has no rows for them", string.Join(",", Rows())); p.S.CloseInGame();
            memory.Write(GamePages.ValuesAt, 3); Is(0, 70, 0); Is(1, 12, 0); Is(2, 61, 0); Open(8); Check(!Rows().Any(levels.Contains), "nor has one that can't set them now");
            To("show_advanced"); Is(0, 70, 1); Is(1, 12, 1); Is(2, 61, 1); Frame();
            Check(Rows().SequenceEqual([.. plain[..^6], .. levels, .. plain[^6..]]) && Chosen() == "show_advanced" && Heads().Count(h => h == "Interface") == 1, "once it can, they stand under Volume, and the chosen row stays it", string.Join(",", Rows()) + Chosen());
            Check(levels.Select(k => p[k]).SequenceEqual(["70", "12", "61"]), "with the game's own numbers", string.Join(",", levels.Select(k => p[k])));
            To("game_music"); Frame(); Shot(memory, "options-display-levels", W, H); Check(Help() == "The same level as in Options > Sound.", "the line says whose level it is", Help());
            string file = p.Text("display.ini"); Key(Left); Check(asked.Count == 0 && p["game_music"] == "70", "an arrow alone changes nothing"); Key(Enter); Key(Left); Key(Left);
            Check(asked.SequenceEqual(["game:value:0:65", "game:value:0:60"]), "held, each step is the game's at once", string.Join(",", asked)); Check((string)p.Get("_editValue") == "60", "and the number follows");
            asked.Clear(); Key(Esc); Check(asked.SequenceEqual(["game:value:0:70"]) && p.S.InGame && p.Get("_editRow") is null && p["game_music"] == "70", "Esc gives the game the old level back", string.Join(",", asked) + p["game_music"]);
            asked.Clear(); slow = true; foreach (int key in new[] { Enter, Right, Enter }) { p.S.KeyInGame(key, true, 0); p.S.FrameInGame(W, H, pages); } Check(asked.SequenceEqual(["game:value:0:75"]) && p["game_music"] == "75", "A keeps the new one", string.Join(",", asked) + p["game_music"]);
            p.S.FrameInGame(W, H, pages); Check(memory.ReadInt32(GamePages.ValuesAt + 4) == 70 && p["game_music"] == "75", "which stays while the game has not said it yet", p["game_music"]); Is(0, 75, 1); slow = false; Frame(); Check(asked.Count == 1 && p["game_music"] == "75" && p.Text("display.ini") == file && p.S.GameWants.Count == 0, "nothing is written here, and no restart wanted");
            Is(0, 37, 1); Frame(); Check(p["game_music"] == "37", "a level the game changes shows here", p["game_music"]); asked.Clear(); Key(Enter); Key(Enter); Key(Enter); Key(Esc); Check(asked.Count == 0, "held and let go without a step nothing is asked", string.Join(",", asked));
            To("game_voices"); Key(Enter); Key(Right); asked.Clear(); Click(Id("menu_sounds")); Frame(); Check(asked.Contains("game:value:2:61"), "a click elsewhere puts a held level back", string.Join(",", asked));
            To("game_effects"); Key(Enter); Key(Left); Check(asked[^1] == "game:value:1:7", "from 12 a step leads to 7", asked[^1]); asked.Clear(); p.S.CloseInGame(); Check(p.Get("_editRow") is null && asked.SequenceEqual(["game:value:1:12"]), "closed by a match the held level is put back too", string.Join(",", asked) + p.Get("_editRow"));
            Open(8); To("game_music"); Is(0, 37, 0); Is(1, 12, 0); Is(2, 61, 0); Frame(); Check(!Rows().Any(levels.Contains) && !asked.Any(a => a.StartsWith("game:value")), "and gone again they are when the game can't", string.Join(",", Rows()));
            Is(0, 100, 1); Is(1, 0, 1); Is(2, 50, 1); Frame(); To("game_voices"); Frame(); var track = Hits().Last(h => h.Id == "vol:game_music").R; asked.Clear(); double y = (track.Y + track.Height / 2) / H; double X(float part) => (track.X + track.Width * part) / W;
            p.S.MouseInGame(X(.5f), y, 0); p.S.MouseInGame(X(.5f), y, 1); p.S.MouseInGame(X(.4f), y, 0); int steps = asked.Count; p.S.MouseInGame(X(.4f), y, 2); Check(steps == 2 && asked.Count == 2 && asked.All(a => a.StartsWith("game:value:0:")) && asked[^1].EndsWith(":" + p["game_music"]), "dragged with the mouse it is heard on the way, and asked for no second time when it is let go", string.Join(",", asked)); p.S.CloseInGame();
            Check(!Visible().Any(r => levels.Contains(Of<string>(r, "Key"))), "Settings' own pages have none of them");
            typeof(MainWindow).GetField("_pages", BindingFlags.Instance | BindingFlags.NonPublic)!.SetValue(p.Window, pages); int before = memory.ReadInt32(12), to = GamePages.OrdersAt + before % GamePages.Orders * 16;
            typeof(MainWindow).GetMethod("GameAction", BindingFlags.Instance | BindingFlags.NonPublic)!.Invoke(p.Window, ["game:value:2:35"]); Check(memory.ReadInt32(12) == before + 1 && (memory.ReadInt32(to), memory.ReadInt32(to + 4), memory.ReadInt32(to + 8)) == (5, 2, 35), "order 5 carries which one and its level"); typeof(MainWindow).GetField("_pages", BindingFlags.Instance | BindingFlags.NonPublic)!.SetValue(p.Window, null);
            p.S.ActionRequested -= Obeys; memory.Write(GamePages.ValuesAt, 0);
        }
        // the game's brightness: a level of ours in the place of the row that opens its screen, while the game can set it
        {
            const string level = "game_brightness", screen = "screen:brightness"; int at = GamePages.ValuesAt + 4 + 4 * 8; void Is(int now, int can) { memory.Write(at, now); memory.Write(at + 4, can); }
            void Obeys(string a) { if (a.Split(':') is ["game", "value", "4", var to]) Is(int.Parse(to), 1); } p.S.ActionRequested += Obeys; string[] with = [.. plain.Select(k => k == screen ? level : k)];
            for (int i = 0; i < 4; i++) memory.Write(GamePages.ValuesAt + 8 + i * 8, 0);   // (the levels are not what this is about)
            memory.Write(GamePages.ValuesAt, 4); Is(50, 1); Open(8); Check(Rows().SequenceEqual(plain), "a game older than it keeps the row that opens its Brightness screen", string.Join(",", Rows())); p.S.CloseInGame();
            memory.Write(GamePages.ValuesAt, 5); Is(0, 0); Open(8); Check(Rows().SequenceEqual(plain), "and so does one that can't set it now", string.Join(",", Rows()));
            To(screen); Is(50, 1); Frame(); Check(Rows().SequenceEqual(with) && Chosen() == level && p[level] == "50" && Heads()[3] == "Picture", "once it can, the level stands in that row's place, with the game's number", string.Join(",", Rows()) + Chosen() + p[level]);
            string file = p.Text("display.ini"); Frame(); Shot(memory, "options-display-brightness", W, H); Check(Help() == "The same level as on the game's own Brightness screen.", "its line says whose it is", Help());
            asked.Clear(); Key(Left); Check(asked.Count == 0 && p[level] == "50", "an arrow alone changes nothing"); Key(Enter); Check((string?)p.Get("_editRow") == level && asked.Count == 0, "A holds it and opens nothing", string.Join(",", asked)); Key(Right); Key(Right);
            Check(asked.SequenceEqual(["game:value:4:311", "game:value:4:316"]), "held, each step is the game's at once, marked as held (256 more) so that it is not saved yet", string.Join(",", asked)); asked.Clear(); Key(Esc); Check(asked.SequenceEqual(["game:value:4:50"]) && p[level] == "50" && p.S.InGame, "Esc gives the game the old one back", string.Join(",", asked) + p[level]);
            asked.Clear(); Key(Enter); Key(Left); Key(Enter); Frame(); Check(asked.SequenceEqual(["game:value:4:301", "game:value:4:45"]) && p[level] == "45" && p.Text("display.ini") == file && p.S.GameWants.Count == 0, "A keeps the new one, told once more as kept, in no file here", string.Join(",", asked) + p[level]);
            {   // (a controller's: in the game its confirm is the game's A, the right button, bit 1, and back the lower one, bit 0)
                int pad = GamePages.PadsAt; void Press(int bit) { memory.Write(pad + 164, 0u); Frame(); memory.Write(pad + 164, 1u << bit); Frame(); memory.Write(pad + 164, 0u); Frame(); }
                memory.WriteArray(pad, "Pad"u8.ToArray(), 0, 3); memory.WriteArray(pad + 96, "xbox360"u8.ToArray(), 0, 7); memory.Write(pad + 160, 1); Frame(); asked.Clear();
                Press(14); Check(asked.Count == 0 && p.Get("_editRow") is null, "an arrow of a controller alone changes nothing", string.Join(",", asked)); Press(1); Check((string?)p.Get("_editRow") == level, "the game's A holds it"); Press(14); Press(0);
                Check(asked.SequenceEqual(["game:value:4:306", "game:value:4:45"]) && p.Get("_editRow") is null && p[level] == "45" && p.S.InGame, "and B gives the old one back, and stays", string.Join(",", asked) + p[level]);
                asked.Clear(); Press(1); Press(14); Press(1); Check(asked.SequenceEqual(["game:value:4:306", "game:value:4:50"]) && p[level] == "50" && p.Get("_editRow") is null, "a second A keeps the new one", string.Join(",", asked) + p[level]); memory.Write(pad + 160, 0); Frame();
            }
            for (int i = 0; i < 8; i++) Frame(); Is(44, 1); Frame(); Check(p[level] == "44", "what the game's own screen changes shows here", p[level]);
            Is(44, 0); Frame(); Check(Rows().SequenceEqual(plain) && Chosen() == screen, "when the game can't any more the old row is back", string.Join(",", Rows()) + Chosen()); asked.Clear(); Key(Enter); Check(asked.SequenceEqual(["game:screen:2"]), "and opens the game's screen", string.Join(",", asked));
            p.S.CloseInGame(); Check(!Visible().Any(r => Of<string>(r, "Key") == level), "Settings' own pages have no row for it"); p.S.ActionRequested -= Obeys; memory.Write(GamePages.ValuesAt, 0);
        }

        // the game's radar: three choices, only while the game offers them
        {
            const string radar = "game_radar"; int at = GamePages.ValuesAt + 4 + 5 * 8; void Is(int now, int can) { memory.Write(at, now); memory.Write(at + 4, can); }
            void Obeys(string a) { if (a.Split(':') is ["game", "value", "5", var to]) Is(int.Parse(to) & 0xff, 1); } p.S.ActionRequested += Obeys; for (int i = 0; i < 5; i++) memory.Write(GamePages.ValuesAt + 8 + i * 8, 0);
            memory.Write(GamePages.ValuesAt, 5); Is(1, 1); Open(8); Check(Rows().SequenceEqual(plain), "a game older than the radar has no row for it", string.Join(",", Rows())); p.S.CloseInGame();
            memory.Write(GamePages.ValuesAt, 6); Is(0, 0); Open(8); Check(Rows().SequenceEqual(plain), "nor has one that can't set it now", string.Join(",", Rows()));
            To("volume"); Is(1, 1); Frame(); int over = Array.IndexOf(plain, "ui_language"); Check(Rows().SequenceEqual([.. plain[..over], radar, .. plain[over..]]) && plain[over - 1] == "hide_cursor" && Chosen() == "volume" && p[radar] == "1" && Heads().Count(h => h == "Interface") == 1, "once it can, Radar stands after Hide mouse cursor with what the game has, and the chosen row stays it", string.Join(",", Rows()) + Chosen() + p[radar]);
            string file = p.Text("display.ini"); To(radar); Frame(); Shot(memory, "options-display-radar", W, H); Check(Help() == "The same as in Options > Smash. Shows in the next match.", "its line says whose it is and when it shows", Help());
            Check(Hits().Count(h => h.Id.StartsWith(Id(radar) + ":opt:")) == 3, "its three choices are side by side"); asked.Clear(); Key(Right); Check(asked.Count == 0 && p[radar] == "1", "an arrow alone changes nothing");
            Key(Enter); Key(Right); Key(Right); Check(asked.SequenceEqual(["game:value:5:258"]) && (string)p.Get("_editValue") == "2", "held, Right leads from Small to Big and no further, marked as held", string.Join(",", asked)); Key(Left); Key(Left); Check(asked[^1] == "game:value:5:256" && asked.Count == 3, "and Left to None", string.Join(",", asked));
            asked.Clear(); Key(Esc); Check(asked.SequenceEqual(["game:value:5:1"]) && p[radar] == "1" && p.S.InGame, "Esc gives the game the old one back", string.Join(",", asked) + p[radar]);
            asked.Clear(); Key(Enter); Key(Right); Key(Enter); Frame(); Check(asked.SequenceEqual(["game:value:5:258", "game:value:5:2"]) && p[radar] == "2" && p.Text("display.ini") == file && p.S.GameWants.Count == 0, "A keeps the new one, told once more as kept, in no file here", string.Join(",", asked) + p[radar]);
            {   // (a controller's confirm is bit 1 in the game, and back bit 0)
                int pad = GamePages.PadsAt; void Press(int bit) { memory.Write(pad + 164, 0u); Frame(); memory.Write(pad + 164, 1u << bit); Frame(); memory.Write(pad + 164, 0u); Frame(); }
                memory.WriteArray(pad, "Pad"u8.ToArray(), 0, 3); memory.WriteArray(pad + 96, "xbox360"u8.ToArray(), 0, 7); memory.Write(pad + 160, 1); Frame(); asked.Clear();
                Press(1); Press(13); Press(0); Check(asked.SequenceEqual(["game:value:5:257", "game:value:5:2"]) && p[radar] == "2" && p.S.InGame, "B on a controller gives the old one back", string.Join(",", asked) + p[radar]);
                asked.Clear(); Press(1); Press(13); Press(1); Check(asked.SequenceEqual(["game:value:5:257", "game:value:5:1"]) && p[radar] == "1" && p.Get("_editRow") is null, "and a second A keeps the new one", string.Join(",", asked) + p[radar]); memory.Write(pad + 160, 0); Frame();
            }
            asked.Clear(); Click(Id(radar) + ":opt:0"); Frame(); Check(asked.SequenceEqual(["game:value:5:0"]) && p[radar] == "0", "a click takes the choice under it", string.Join(",", asked) + p[radar]);
            for (int i = 0; i < 8; i++) Frame(); Is(2, 1); Frame(); Check(p[radar] == "2", "what the game's own screen changes shows here", p[radar]); Is(2, 0); Frame(); Check(Rows().SequenceEqual(plain), "and it is gone when the game can't any more", string.Join(",", Rows()));
            p.S.CloseInGame(); Check(!Visible().Any(r => Of<string>(r, "Key") == radar), "Settings' own pages have no row for it"); p.S.ActionRequested -= Obeys; memory.Write(GamePages.ValuesAt, 0);
        }

        // Controls: its rows, without a controller those for one are grey, and the keyboard's page is one step further in
        string[] controls = ["screen:controls", "page:layout", "page:sticks", "page:keys", "keyboard_player"];
        Open(9); Check(Rows().SequenceEqual(controls) && Heads().Where(h => h != "").SequenceEqual(["Buttons", "Controller", "Keyboard"]) && Chosen() == controls[0], "Controls has its rows under their headings", string.Join(",", Rows()) + "|" + string.Join(",", Heads()));
        {   // the menus' rumble, the game's own: a switch, there only while the game can set it, in no file
            void Obeys(string a) { if (a.Split(':') is ["game", "value", "3", var to]) memory.Write(GamePages.ValuesAt + 4 + 24, int.Parse(to)); } p.S.ActionRequested += Obeys; memory.Write(GamePages.ValuesAt, 4); memory.Write(GamePages.ValuesAt + 4 + 24, 1); memory.Write(GamePages.ValuesAt + 8 + 24, 1); Frame();
            Check(Rows().SequenceEqual([.. controls[..3], "game_rumble", .. controls[3..]]) && Heads().Where(h => h != "").SequenceEqual(["Buttons", "Controller", "Keyboard"]) && p["game_rumble"] == "1", "Menu Rumble stands under Controller once the game can set it", string.Join(",", Rows()) + p["game_rumble"]);
            string file = p.Text("display.ini"); To("game_rumble"); Frame(); Shot(memory, "options-controls-rumble", W, H); Check(Help() == "The same switch as in the game's own controls.", "its line says whose switch it is", Help());
            asked.Clear(); Key(Left); Check(asked.Count == 0, "an arrow alone changes nothing"); Key(Enter); Key(Left); Check(asked.SequenceEqual(["game:value:3:0"]), "held, Left turns it off in the game", string.Join(",", asked)); Key(Esc); Check(asked.SequenceEqual(["game:value:3:0", "game:value:3:1"]) && p["game_rumble"] == "1" && p.S.InGame, "Esc turns it on again", string.Join(",", asked));
            asked.Clear(); Key(Enter); Key(Left); Key(Enter); Frame(); Check(asked.SequenceEqual(["game:value:3:0"]) && p["game_rumble"] == "0", "A keeps it, asked for once", string.Join(",", asked) + p["game_rumble"]);
            asked.Clear(); Click(Id("game_rumble")); Frame(); Check(asked.SequenceEqual(["game:value:3:1"]) && p["game_rumble"] == "1", "a click flips it", string.Join(",", asked)); Check(p.Text("display.ini") == file && p.S.GameWants.Count == 0, "nothing is written here, and no restart wanted");
            memory.Write(GamePages.ValuesAt + 4 + 24, 0); for (int i = 0; i < 8; i++) Frame(); Check(p["game_rumble"] == "0", "what the game changes shows here", p["game_rumble"]);
            memory.Write(GamePages.ValuesAt, 3); Frame(); Check(Rows().SequenceEqual(controls), "a game that knows only the levels has no row for it", string.Join(",", Rows())); memory.Write(GamePages.ValuesAt, 0); p.S.ActionRequested -= Obeys; asked.Clear(); p.S.CloseInGame(); Open(9);
        }
        Key(Down); Check(Chosen() == "page:keys", "without a controller the arrows pass over its rows", Chosen()); Click(Id("page:layout")); Check(!p.S.OnPadPage && Page() == "Options/Controls", "and a click opens none", Page());
        To("page:keys"); Key(Enter); Check(p.S.OnPadPage && p.S.OnKeyboard && Page() == "Options/Keyboard keys" && Alone() && Hits().Any(h => h.Id.StartsWith("keys:set:")), "A on Keyboard keys opens the drawn keyboard", Page() + string.Join(",", Hits().Select(h => h.Id).Distinct().Take(9))); Shot(memory, "options-keys", W, H);
        for (int i = 0; i < 12; i++) Key(Left); Check(Page() == "Options/Keyboard keys" && p.S.OnPadPage && asked.Count == 0, "left at its end leads nowhere", Page());
        Key(Esc); Check(!p.S.OnPadPage && Page() == "Options/Controls" && Chosen() == "page:keys" && asked.Count == 0, "Esc comes back to its row", Page() + Chosen());
        Key(Enter); p.S.Activate("nav:back"); Frame(); Check(Page() == "Options/Controls" && asked.Count == 0, "and so does the arrow in the corner", Page()); To("keyboard_player"); Key(Enter); Key(Down); Frame(); Shot(memory, "options-controls-list", W, H); Key(Enter); Check(p["keyboard_player"] == "2" && p.S.GameWants.Count == 0, "Keyboard player is a row of the page", p["keyboard_player"]);
        Key(Enter); p.S.MouseInGame(.03, .5, 0); Frame(); p.S.MouseInGame(.03, .5, 1); p.S.MouseInGame(.03, .5, 2); Frame(); Check(p.Get("_openDropdownKey") is null && p["keyboard_player"] == "2", "a click beside an open list closes it", p["keyboard_player"]); asked.Clear();
        Key(Esc); Check(asked.SequenceEqual(["game:back"]), "Esc to the game", string.Join(",", asked)); p.S.CloseInGame();
        Open(9); To("page:keys"); Key(Enter); p.S.CloseInGame(); Check(!p.S.OnPadPage || p.S.InColumn, "closed from there it leaves Settings as it was"); Open(9); Check(Page() == "Options/Controls" && !p.S.OnPadPage, "and opens on its rows the next time", Page()); p.S.CloseInGame();
        // Over a paused match (entry 13): one page with what can be changed there, and no row that leads to a screen of the game's.
        memory.Write(GamePages.ValuesAt, 6); for (int i = 0; i < 6; i++) { memory.Write(GamePages.ValuesAt + 4 + 8 * i, 1); memory.Write(GamePages.ValuesAt + 8 + 8 * i, 1); }
        Open(13); Frame(); Check(p.S.CurrentView == "settings" && Page() == "Options/Pause" && Alone(), "entry 13 opens Options > Pause, with nothing beside it", p.S.CurrentView + Page());
        Check(!Rows().Any(r => r.StartsWith("screen:")) && Rows().Contains("game_radar") && Rows().Contains("game_music") && Rows().Contains("page:keys") && Rows().Contains("overlay"), "with the game's values and no screen of the game's", string.Join(",", Rows()));
        Shot(memory, "options-pause", W, H); asked.Clear(); Key(Esc); Check(asked.SequenceEqual(["game:back"]), "Esc goes back to the pause", string.Join(",", asked)); p.S.CloseInGame(); Open(14); Frame(); Check(Page() == "Options/Settings" && Alone() && !Rows().Any(r => r.StartsWith("screen:")) && Rows().Contains("game_radar") && Rows().Contains("page:keys"), "entry 14, over a match that runs, opens the same rows as Options > Settings", Page() + string.Join(",", Rows())); Shot(memory, "options-match", W, H); p.S.CloseInGame();
        {   // the input delay is for a networked match, which the game says (PAGES_MATCH_*: 1 a match runs, 2 a networked one)
            foreach (int entry in new[] { 13, 14 }) foreach (var (word, seen, what) in new[] { (0, false, "a game that says nothing of it"), (1, false, "an offline match"), (3, true, "a networked one") })
            { memory.Write(GamePages.MatchAt, word); Open(entry); Check(Rows().Contains("online_delay") == seen && Heads().Contains("Online") == seen, $"entry {entry}, {what}: the input delay is {(seen ? "there" : "left out")} with the official lobby as Online mode", p["lobby"] + string.Join(",", Rows())); p.S.CloseInGame(); }
        }
        {   // over a match that runs the page is painted less often and no higher than 1080, and its ground lets the match through. Over a pause nothing of that
            int Painted(int w, int h, int entry, double seconds, int fps, bool used) { (W, H) = (w, h); int before = p.S.Painted; for (int i = 0; i < (int)(seconds * fps); i++) { p.S.FrozenTime += 1.0 / fps; if (used) p.S.InvalidateVisual(); p.S.FrameInGame(W, H, pages); } return p.S.Painted - before; }
            foreach (var (w, h, entry, high, least, most) in new[] { (2560, 1440, 14, 1080, 55, 65), (3840, 2160, 14, 1080, 55, 65), (1920, 1080, 14, 1080, 55, 65), (1280, 720, 14, 720, 55, 65), (2560, 1440, 13, 1440, 120, 120), (3840, 2160, 13, 1440, 120, 120), (1920, 1080, 13, 1080, 120, 120) })
            {
                (W, H) = (w, h); Open(entry); int now = Painted(w, h, entry, 2, 60, true), at = memory.ReadInt32(8) & 3, iw = memory.ReadInt32(16 + at * 8), ih = memory.ReadInt32(20 + at * 8);
                Check((iw, ih) == (high * 16 / 9, high) && now >= least && now <= most, $"entry {entry} in a window of {w}x{h}: a picture {high} high, {(least == most ? "each frame" : "about 30 times a second")} while it is used", $"{iw}x{ih}, {now} in 2 s");
                int[] ground = [.. new[] { .2f, .4f, .6f, .8f }.SelectMany(v => new[] { Solid(memory, iw, iw * .03f, ih * v), Solid(memory, iw, iw * .97f, ih * v) }).Distinct()]; var first = Hits().First(x => x.Id.StartsWith("set:")).R;
                Check(ground.Length == 1 && (entry == 13 ? ground[0] == 255 : ground[0] is > 20 and < 110), entry == 13 ? "its ground is solid" : "its ground lets the match through, evenly", string.Join(",", ground));
                Check(Enumerable.Range(0, 200).All(i => Solid(memory, iw, first.X + 3 + (first.Width - 6) * (i % 20) / 19f, first.Y + 3 + (first.Height - 6) * (i / 20) / 9f) == 255) && Enumerable.Range(0, 40).All(i => Solid(memory, iw, i * (iw - 1) / 39f, 2) == 255 && Solid(memory, iw, i * (iw - 1) / 39f, ih - 4) == 255), "a row, the band and the help bar are solid");
                if (entry == 14) { Painted(w, h, entry, 1.3, 60, false); int rests = Painted(w, h, entry, 6, 60, false); Check(rests <= 4, "nothing pressed, it rests", $"{rests} in 6 s"); foreach (int fps in new[] { 120, 144, 240 }) { int fast = Painted(w, h, entry, 2, fps, true); Check(fast is > 50 and < 75, $"and a game at {fps} frames a second has no more of it", $"{fast} in 2 s"); } }
                p.S.CloseInGame();
            }
            (W, H) = (1920, 1080); Open(14); p.S.MouseInGame(.5, .5, 0); var level = Hits().Last(h => h.Id == "vol:game_music").R; double x0 = (level.X + level.Width * .6) / W, y0 = (level.Y + level.Height / 2) / H; p.S.MouseInGame(x0, y0, 0); p.S.MouseInGame(x0, y0, 1); Frame(); Check(asked.Any(a => a.StartsWith("game:value:0:")), "the mouse still finds a level", string.Join(",", asked)); p.S.MouseInGame(x0, y0, 2); p.S.CloseInGame();
            Open(14); To("game_music"); Key(Enter); Key(Right); Shot(memory, "options-match-held", W, H); Check(Solid(memory, W, W * .03f, H * .5f) < 255, "nor is it while a level is held"); Key(Esc); To("page:keys"); Key(Enter); Frame(); Shot(memory, "options-match-keys", W, H);
            Check(Page() == "Options/Keyboard keys" && Solid(memory, W, W * .03f, H * .5f) == 255, "the keyboard's drawing behind a row keeps its own solid ground", $"{Solid(memory, W, W * .03f, H * .5f)}"); Key(Esc); Check(Solid(memory, W, W * .03f, H * .5f) < 255, "and back on the rows the match is there again"); p.S.CloseInGame();
            Open(13); Check(Solid(memory, W, W * .03f, H * .5f) == 255, "a pause after it is solid again"); p.S.CloseInGame();
        }
        {   // its last rows: the delay, the code of a room that is hosted here, and a way to start the game again or end it, which ask first
            string file = Path.Combine(p.Root, "netplay_address.txt"); const string made = "Give your friends this room code to join: 60N00-7G9KW (or the address 193.80.7.129:39420)\n"; string lobby = p["lobby"];
            void Lobby(string to) { Open(10); p.S.ChangeSetting("lobby", to); p.S.GameWants.Clear(); p.S.CloseInGame(); }
            memory.Write(GamePages.MatchAt, 3);   // (a networked match)
            Open(14); Check(Rows()[^3..].SequenceEqual(["online_delay", "do:restart", "do:quit"]) && Heads().Where(h => h != "").ToArray()[^2..].SequenceEqual(["Online", "Game"]), "it ends with the input delay, Restart and Quit", string.Join(",", Rows()) + "|" + string.Join(",", Heads()));
            Check(Visible()[^2..].Select(r => Of<string>(r, "Label")).SequenceEqual(["Restart game", "Quit game"]) && !Rows().Any(r => r is "lobby" or "renderer"), "under their names, with no row that waits for a restart", string.Join(",", Visible().Select(r => Of<string>(r, "Label"))) + UiLocale.Language);
            To("online_delay"); asked.Clear(); Key(Right); Check(p["online_delay"] == "auto" && asked.Count == 0, "an arrow alone leaves the delay"); Check(Help() == "Frames before your inputs count. Fewer is quicker but can stutter.", "which needs no restart", Help());
            Key(Enter); Key(Down); Key(Enter); Check(p["online_delay"] == "0" && p.Text("online_delay.txt").Trim() == "0" && asked.SequenceEqual(["game:settings"]) && p.S.GameWants.Count == 0, "A and a choice set it in the game's own file, without a restart", p["online_delay"] + string.Join(",", asked));
            foreach (var (key, title, yes, does) in new[] { ("do:restart", "Restart the game?", "Restart", "game:again"), ("do:quit", "Quit the game?", "Quit", "game:quit") })
            {
                To(key); Frame(); if (key == "do:quit") Shot(memory, "options-match-game", W, H); asked.Clear(); Key(Enter); object? box = p.Get("_modalShown");
                Check(box != null && asked.Count == 0 && Of<string>(box, "Title") == title && Of<string>(box, "Body") == "A match in progress is lost." && Of<string>(box, "Yes") == yes && Of<string>(box, "No") == "No", $"{key} asks first");
                if (key == "do:quit") { Frame(); Shot(memory, "options-match-quit", W, H); }
                Key(Enter); Check(!p.S.HasPrompt && asked.Count == 0 && p.S.InGame && Chosen() == key, "No is marked from the start: Enter takes it", string.Join(",", asked) + Chosen());
                Key(Enter); Key(Esc); Check(!p.S.HasPrompt && asked.Count == 0 && p.S.InGame && Chosen() == key, "and Esc is No, back on the row", string.Join(",", asked));
                Key(Enter); Key(Right); Key(Enter); Check(asked.SequenceEqual([does]) && !p.S.HasPrompt, "the other answer does it", string.Join(",", asked));
                Key(Enter); p.S.CloseInGame(); Check(!p.S.HasPrompt, "closed by the game, the page takes its question along"); Open(14);
            }
            {   // (a controller: A is bit 1, B bit 0)
                memory.WriteArray(GamePages.PadsAt, "Pad"u8.ToArray(), 0, 3); memory.WriteArray(GamePages.PadsAt + 96, "xbox360"u8.ToArray(), 0, 7); memory.Write(GamePages.PadsAt + 160, 1); Frame();
                void Press(int bit) { memory.Write(GamePages.PadsAt + 164, 0u); Frame(); memory.Write(GamePages.PadsAt + 164, 1u << bit); Frame(); memory.Write(GamePages.PadsAt + 164, 0u); Frame(); }
                for (int i = 0; i < 20 && Chosen() != "do:quit"; i++) Press(12); asked.Clear(); Press(1); Check(p.S.HasPrompt && asked.Count == 0, "A on a controller asks", Chosen()); Press(0); Check(!p.S.HasPrompt && asked.Count == 0 && p.S.InGame && Chosen() == "do:quit", "B is No", string.Join(",", asked));
                Press(1); Press(1); Check(!p.S.HasPrompt && asked.Count == 0, "A twice ends nothing", string.Join(",", asked)); Press(1); Press(14); Press(1); Check(asked.SequenceEqual(["game:quit"]), "A, right and A quit", string.Join(",", asked));
                asked.Clear(); Press(0); Check(asked.SequenceEqual(["game:back"]), "and B on the rows goes back to the match", string.Join(",", asked)); memory.Write(GamePages.PadsAt + 160, 0); Frame(); p.S.CloseInGame();
            }
            Open(13); Check(Rows()[^3..].SequenceEqual(["online_delay", "do:restart", "do:quit"]), "Options > Pause has them too", string.Join(",", Rows())); p.S.CloseInGame();
            // the code: only of a room that this game hosts
            File.WriteAllText(file, made); Open(14); Check(!Rows().Contains("do:code"), "no code without a room of one's own"); p.S.CloseInGame();
            p.S.PrivatePlay = PrivatePlay.Environment(true, ""); File.SetLastWriteTimeUtc(file, DateTime.UtcNow.AddHours(-1)); Open(14); Check(!Rows().Contains("do:code"), "nor one that the last game wrote"); p.S.CloseInGame();
            var copies = new List<string>(); void Copies(string id) { if (id == "room:copycode") copies.Add(id); } p.S.ActionRequested += Copies;
            File.SetLastWriteTimeUtc(file, DateTime.UtcNow.AddSeconds(1)); Open(14); Check(Rows()[^4..].SequenceEqual(["online_delay", "do:code", "do:restart", "do:quit"]) && p.S.HostedCode == "60N00-7G9KW", "a host has a row for the code", string.Join(",", Rows()) + p.S.HostedCode);
            To("do:code"); Frame(); Check(Help() == "Send it only to people you trust: it holds your internet address." && p.Shown("do:code") == "Copy code", "with what it holds said", Help() + p.Shown("do:code")); Shot(memory, "options-match-code", W, H);
            Key(Enter); Check(copies.Count == 1 && !p.S.HasPrompt, "A asks for the copy", string.Join(",", copies)); typeof(MainWindow).GetMethod("Action", BindingFlags.Instance | BindingFlags.NonPublic)!.Invoke(p.Window, [copies[0]]); Dispatcher.UIThread.RunJobs(); var read = Avalonia.Controls.TopLevel.GetTopLevel(p.S)!.Clipboard!.TryGetTextAsync(); for (int i = 0; i < 100 && !read.IsCompleted; i++) { Dispatcher.UIThread.RunJobs(); Thread.Sleep(10); }
            Check(read.IsCompleted && read.Result == "60N00-7G9KW", "onto the clipboard", read.IsCompleted ? read.Result ?? "" : "no answer"); Dispatcher.UIThread.RunJobs(); Check(p.Shown("do:code") == "Code copied", "and the row says so", p.Shown("do:code")); for (int i = 0; i < 5; i++) Frame(); Check(p.Shown("do:code") == "Copy code", "for a moment"); p.S.CloseInGame(); p.S.ActionRequested -= Copies;
            p.S.PrivatePlay = PrivatePlay.Environment(false, "60N00-7G9KW"); Open(14); Check(!Rows().Contains("do:code") && Rows().Contains("online_delay"), "a guest has the delay and no code"); p.S.CloseInGame(); p.S.PrivatePlay = null;
            Lobby("offline"); memory.Write(GamePages.MatchAt, 1); Open(14); Check(!Rows().Contains("online_delay") && !Rows().Contains("do:code") && Rows()[^1] == "do:quit", "offline there is no Online group", string.Join(",", Rows())); p.S.CloseInGame(); Lobby(lobby); File.Delete(file);
            Check(!Visible().Any(r => Of<string>(r, "Key").StartsWith("do:")), "Settings' own pages have none of them");
        }
        memory.Write(GamePages.MatchAt, 0); memory.Write(GamePages.ValuesAt, 0); Open(9); p.S.CloseInGame();   // (Settings opens where the last tile's page was)

        // Settings is what it was, on the category that belonged to the page
        string[] tabs = [.. ((Array)p.Get("_settingsTabs")).Cast<object>().Select(t => Of<string>(t, "Name"))]; Check(tabs.Take(5).SequenceEqual(["Game", "Display & Graphics", "Controls", "Online", "Privacy"]) && !Rows().Contains("show_advanced") && Rows().Contains("renderer") && tabs[(int)p.Get("_settingsTab")] == "Controls", "closed, Settings has its own pages again", string.Join(",", tabs) + p.Get("_settingsTab"));
        Open(-16); Check(p.S.CurrentView == "hub", "and Esc in the game opens the menu", p.S.CurrentView); p.S.CloseInGame();
        // Settings has no tile in that menu: each of its rows is in Options, under Profile, under Manage Install or under Way to play
        {
            var parts = ((System.Collections.IDictionary)typeof(ClassicSurface).GetField("Parts", BindingFlags.Static | BindingFlags.NonPublic)!.GetValue(null)!).Values.Cast<(string Page, string[] Rows)[]>().SelectMany(x => x).ToArray();
            string[] homes = [.. new[] { "Display", "Controls", "Online" }.SelectMany(o => (((string, string[])[])table[o]!).SelectMany(r => r.Item2)), .. parts.SelectMany(x => x.Rows), .. parts.SelectMany(x => SettingCatalog.Keys(x.Page, SettingLaunchers.Avalonia)), "in_game"];
            string[] lost = [.. SettingCatalog.Tabs.SelectMany(t => SettingCatalog.Keys(t, SettingLaunchers.Avalonia)).Except(homes)]; Check(lost.Length == 0, "no row of Settings is without a way to it in the game", string.Join(",", lost));
        }
        foreach (int entry in new[] { 3, 4 }) { Open(8); p.S.CloseInGame(); Open(entry); Check(Page() == "Settings" && p.S.OnPadPage == (entry == 3) && p.S.InColumn == (entry == 4) && Hits().Count(h => h.Id.StartsWith("tab:")) >= 5, $"entry {entry} is as it was", Page()); p.S.CloseInGame(); }

        // a controller there: A, a direction, A, and B out of it; with a pad connected its own pages can be opened
        memory.WriteArray(GamePages.PadsAt, "Pad"u8.ToArray(), 0, 3); memory.WriteArray(GamePages.PadsAt + 96, "xbox360"u8.ToArray(), 0, 7); memory.Write(GamePages.PadsAt + 160, 1);
        void Pad(int bit) { memory.Write(GamePages.PadsAt + 164, 0u); Frame(); memory.Write(GamePages.PadsAt + 164, 1u << bit); Frame(); memory.Write(GamePages.PadsAt + 164, 0u); Frame(); }
        Open(8); Pad(12); Check(Chosen() == "window_size" || Chosen() == "aspect", "down on the controller goes on", Chosen()); Pad(11); Check(Chosen() == "window", "and up back", Chosen()); string mode0 = p["window"]; Pad(1); Pad(14); Pad(1); Check(p["window"] != mode0, "A, right and A change it", p["window"]); foreach (int bit in new[] { 9, 10 }) Pad(bit); Check(Page() == "Options/Display" && asked.All(a => a == "game:settings"), "the shoulders lead nowhere", Page());
        for (int i = 0; i < 20 && Chosen() != "show_advanced"; i++) Pad(12); Check(Chosen() == "show_advanced", "the last row is reached", Chosen()); asked.Clear(); Pad(0); Check(asked.SequenceEqual(["game:back"]), "B leads to the game", string.Join(",", asked)); p.S.CloseInGame();
        foreach (int entry in new[] { 8, 9, 10 })
        {   // (every row there is, one after the other, and round to the first again)
            Open(entry); var all = Enumerable.Range(0, Rows().Length).Where(i => (bool)p.Call("SettingOn", Visible()[i])!).Select(i => Rows()[i]).ToArray(); var seen = new List<string> { Chosen() }; for (int i = 1; i < all.Length; i++) { Pad(12); seen.Add(Chosen()); }
            Check(seen.SequenceEqual(all) && (entry != 9 || all.SequenceEqual(controls)), $"down on the controller goes through every row ({Page()})", string.Join(",", seen)); for (int i = 1; i < all.Length; i++) Pad(11); Check(Chosen() == all[0], "and up back to the first", Chosen());
            seen = [Chosen()]; for (int i = 1; i < all.Length; i++) { Key(Down); seen.Add(Chosen()); } Check(seen.SequenceEqual(all), "and so do the keys", string.Join(",", seen)); p.S.CloseInGame();
        }
        Open(9); Pad(12); Check(Chosen() == "page:layout", "with a controller connected its rows can be used", Chosen()); Shot(memory, "options-controls-pad", W, H); Pad(1); Check(p.S.OnPadPage && !p.S.OnKeyboard && Page() == "Options/Button layout" && Hits().Any(h => h.Id == "remap:set:A") && Hits().Any(h => h.Id == "sticks:open") && Alone(), "A on Button layout opens the controller's drawing", Page() + string.Join(",", Hits().Select(h => h.Id).Distinct().Take(12))); Shot(memory, "options-layout", W, H);
        p.S.Activate("sticks:open"); Frame(); Key(Esc); Check(asked.Count == 0 && Hits().Any(h => h.Id == "sticks:open"), "back from the sticks there is the drawing"); Pad(0); Check(asked.Count == 0 && !p.S.OnPadPage && Chosen() == "page:layout", "and B from there the row", Page() + string.Join(",", asked));
        Pad(12); Pad(1); Check(Page() == "Options/Calibrate sticks" && Hits().Any(h => h.Id == "sticks:dz:0") && Alone(), "A on Calibrate sticks opens them at once", Page() + string.Join(",", Hits().Select(h => h.Id).Distinct().Take(12))); Shot(memory, "options-sticks", W, H); Pad(0); Check(asked.Count == 0 && Chosen() == "page:sticks" && !p.S.OnPadPage, "and B leads straight back to the row", Page());
        Pad(1); p.S.Activate("sticks:done"); Frame(); Check(Chosen() == "page:sticks" && !p.S.OnPadPage, "as Done does", Page()); Pad(0); Check(asked.SequenceEqual(["game:back"]), "and from there the game", string.Join(",", asked)); p.S.CloseInGame();
        Open(9); Pad(12); Pad(1); memory.Write(GamePages.PadsAt + 160, 0); Frame(); for (int i = 0; i < 400 && p.S.OnPadPage; i++) { Thread.Sleep(10); p.Call("PollPads"); } Frame(); Check(!p.S.OnPadPage && Page() == "Options/Controls", "the controller unplugged, its page makes way for the rows", Page()); memory.Write(GamePages.PadsAt + 160, 1); p.S.CloseInGame();

        // how long a picture takes, against the pages Settings has already: said, as a number that fails would depend on the PC
        double Took(int entry) { Open(entry); var took = new List<double>(); for (int i = 0; i < 40; i++) { p.S.FrozenTime += 1 / 60.0; p.S.InvalidateVisual(); p.S.FrameInGame(W, H, pages); took.Add(p.S.GamePaintTook); } p.S.CloseInGame(); took.Sort(); return took[20]; }
        Took(4); double settings = Took(4), pads = Took(3); var ours = new[] { 8, 9, 10 }.Select(Took).ToArray();
        Check(ours[0] < 3 * settings + 5 && ours[1] < 3 * settings + 5 && ours[2] < 3 * settings + 5, FormattableString.Invariant($"a picture takes about as long as on Settings ({W}x{H}: Display {ours[0]:0.0}, Controls {ours[1]:0.0}, Online {ours[2]:0.0} ms; Settings {settings:0.0}, its Controls {pads:0.0})"));
        // in every language the words are the page's own, and none is cut
        try
        {
            foreach (string language in UiLocale.Codes.Skip(1))
            {
                Open(8); p.S.ChangeSetting("ui_language", language); p.S.CloseInGame();   // (kept in display.ini, which a page that opens reads again)
                foreach (int entry in new[] { 8, 10, 9 }) { Open(entry); Shot(memory, $"options-{entry}-{language}", W, H); p.S.CloseInGame(); }
                Open(8); var last = Visible()[^1]; string said = UiLocale.Text(Of<string>(last, "Label")); Check(language == "en" ? said == "Show advanced settings" && Heads().Contains("Picture") : said != Of<string>(last, "Label") && !Heads().Contains("Picture") && Heads().Where(h => h != "").All(h => UiLocale.Text(h) != h || language is "de" or "es" or "fr"), $"{language}: the switch and the headings are in its words", said + "|" + string.Join(",", Heads())); p.S.CloseInGame();
            }
        }
        finally { UiLocale.Select("en"); }
        p.S.GameRunning = false;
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
            // (signed out, with an account to sign in to: that button is what the page begins on otherwise. The clock goes on in the game's
            // steps: with a second between two frames the page never saw its first frame put its beginning off, StartMotions, and this passed
            // while every real start of the page ended on Sign in)
            p.S.Community.Enabled = p.S.Community.AccountMode = true; p.S.GameRunning = true; p.S.GameBegins();
            foreach (string time in new[] { "the first time", "and again" })
            {
                p.S.CloseInGame(); p.S.FrozenTime += 1; p.S.OpenInGame(1920, 1080, 17, pages.PadSource);
                for (int i = 0; i < 4; i++) Frame(1 / 60.0); Wait(() => p.S.ReplayWork); for (int i = 0; i < 30; i++) Frame(1 / 60.0);
                Check(p.S.CurrentView == "profile" && ((List<string>)p.Get("_profIds")).Contains("community:signin") && (string)p.Get("_profSel") == "comp:replay:0", $"Replays begins on the first match, not on Sign in ({time})", (string)p.Get("_profSel"));
            }
            Frame(1); Check((string)p.Get("_profSel") == "comp:replay:0", "and stays there", (string)p.Get("_profSel")); Shot(memory, "replays-list", 1920, 1080);
            p.S.KeyInGame(0x28, true, 0); Frame(1); Check((string)p.Get("_profSel") == "comp:replay:1", "and the arrows go on from there", (string)p.Get("_profSel"));
            p.S.Activate("comp:replay:0"); Wait(() => p.S.ReplayWork); Wait(() => p.S.ReplayModelWork); Frame(.5);
            Check(p.S.CurrentView == "replay" && (bool)p.Get("_replayPlays"), "a match opens from Profile and plays", p.S.CurrentView); Shot(memory, "replay", 1920, 1080);
            double from = (double)p.Get("_replayPos"); int shown = memory.ReadInt32(8); Frame(.05);
            Check((double)p.Get("_replayPos") > from && memory.ReadInt32(8) != shown, "it goes on from picture to picture", $"{from} {p.Get("_replayPos")}");
            p.S.KeyInGame(13, true, 0); Frame(.1); Check(!(bool)p.Get("_replayPlays"), "Enter pauses it");
            p.S.Activate("replay:game"); Check(asked.Any(a => a.StartsWith("replay:game:")), "and it can be watched in the game");
            var again = typeof(MainWindow).GetMethod("StartsAgain", BindingFlags.Static | BindingFlags.NonPublic)!; Check((bool)again.Invoke(null, ["replay:game:m00.ssbv"])!, "which closes the game that runs and starts it on the match");
            p.S.KeyInGame(27, true, 0); Frame(.1); Check(p.S.InGame && p.S.CurrentView == "profile", "Esc goes back to the list", p.S.CurrentView);
        }
        finally { ClassicSurface.ReplayGameHere = here; }
    }

    // From the end of one game to the next this window stands in for the game: its starting screen, without the launcher's top bar.
    static void Cover(string temporary)
    {
        using var p = new Place(temporary, "cover");
        bool Bar() { p.Frame(); return ((List<(string Id, System.Drawing.RectangleF R)>)p.Get("_hits")).Any(h => h.Id is "close" or "min" or "max" or "brand" || h.Id.StartsWith("nav:")); }
        Check(Bar(), "the launcher's window has its top bar"); p.S.StartingGame = true; Check(Bar(), "and keeps it when the game is started from there"); p.S.StartingGame = false;
        p.S.CoverGame(); Check(!Bar() && p.S.StartingGame, "in the game's place it has none"); p.Shot("cover");
        p.S.StartingGame = false; Check(Bar(), "and has it again when the start fails");
        p.S.StartingGame = true; Check(Bar(), "also at the next start from there"); p.S.StartingGame = false;
        p.S.CoverGame(); p.S.GameRunning = true; p.S.GameOpened(); Check(!Bar(), "none until the next game's window is over it");
        p.S.RestBehindGame(); p.S.GameRunning = false; Check(Bar(), "and it is back after that game");
        // (what the start asks for can't be had here: there is no game in this folder)
        p.S.CoverGame(); var goes = (Task)typeof(MainWindow).GetMethod("GoOnAfterGame", BindingFlags.Instance | BindingFlags.NonPublic)!.Invoke(p.Window, ["play"])!;
        for (int i = 0; i < 1000 && !goes.IsCompleted; i++) { Thread.Sleep(10); Dispatcher.UIThread.RunJobs(); }
        bool over = goes.IsCompleted && !p.S.StartingGame; if (p.S.HasPrompt) p.S.Activate("modal:no");
        Check(over && Bar(), "a restart that comes to nothing gives the window its bar back");
    }

    // "Restart" chosen in the game: the question is gone at once, from the picture that the game keeps and from this window, and there is
    // no Cancel while the old game closes, which nothing could stop any more.
    static void Restarts(string temporary)
    {
        using var p = new Place(temporary, "restarts"); p.S.WipeWhenFrozen = true;
        var pages = GamePages.Create()!; using var memory = Memory(pages, out var held); using var _ = held;
        void On(string name, object? value) => typeof(MainWindow).GetField(name, BindingFlags.Instance | BindingFlags.NonPublic)!.SetValue(p.Window, value);
        void Frame() { p.S.FrozenTime += 1 / 60.0; p.S.InvalidateVisual(); p.S.FrameInGame(1920, 1080, pages); }
        bool Cancels() => ((List<(string Id, System.Drawing.RectangleF R)>)p.Get("_hits")).Any(h => h.Id == "play:stop");
        void Later(double by) { p.S.FrozenTime += by; p.S.InvalidateVisual(); Dispatcher.UIThread.RunJobs(); p.Frame(); }
        On("_pages", pages); p.S.GameRunning = true; p.S.GameBegins(); p.S.OpenInGame(1920, 1080, 1, pages.PadSource); for (int i = 0; i < 30; i++) Frame();
        {   // (a mod switched on in Vanilla: said once that it runs in Modded; switched off, or a second time: nothing)
            var tell = typeof(MainWindow).GetMethod("TellModded", BindingFlags.Instance | BindingFlags.NonPublic)!; void Wanted(bool on) => p.S.GetType().GetField("_modWanted", BindingFlags.Instance | BindingFlags.NonPublic)!.SetValue(p.S, (new[] { "a" }, on));
            Wanted(false); tell.Invoke(p.Window, null); Check(!p.S.HasPrompt, "a mod switched off in Vanilla says nothing");
            Wanted(true); tell.Invoke(p.Window, null); Check(p.S.HasPrompt, "a mod switched on in Vanilla says that mods run in Modded"); p.S.Activate("modal:yes"); if (p.S.HasPrompt) p.S.Activate("modal:no");
            tell.Invoke(p.Window, null); Check(!p.S.HasPrompt, "once in a run");
        }
        p.S.Confirm("Restart the game?", "The game closes and opens again for this.", () => typeof(MainWindow).GetMethod("LeaveGameFor", BindingFlags.Instance | BindingFlags.NonPublic)!.Invoke(p.Window, ["play"]), "Restart", main: true);
        for (int i = 0; i < 30; i++) Frame(); Shot(memory, "restart-asks", 1920, 1080); int before = memory.ReadInt32(8) & 3; p.S.Activate("modal:yes");
        // (the box is nearly white, and the starting screen black where its left edge was)
        long at = GamePages.PicturesAt + (long)(memory.ReadInt32(8) & 3) * GamePages.MostWide * GamePages.MostHigh * 4; int light = 0; for (int x = 480; x < 700; x += 4) if (memory.ReadByte(at + (560L * 1920 + x) * 4) > 40) light++;
        Shot(memory, "restart-chosen", 1920, 1080);
        Check(!p.S.InGame && (memory.ReadInt32(8) & 3) != before && light == 0, "the game's last picture is the starting screen, without the question", $"{light}");
        Check(((System.Collections.ICollection)p.Get("_asked")).Count == 0 && p.Get("_askedLast") == null, "and nothing of the question fades over this window's"); Later(.02); Check(p.Get("_askedLast") == null, "nor in its first frame"); p.Shot("restart-window");
        Later(1); Check(p.S.StartingGame && !Cancels(), "no Cancel while the old game closes"); var stops = new List<string>(); p.S.ActionRequested += stops.Add; p.S.Activate("play:stop"); p.Press(PhysicalKey.Escape); Check(stops.Count == 0 && !p.S.StartStopping, "and Esc does not stop it either", string.Join(",", stops));
        p.S.GameRunning = false; p.S.StartingGame = false; p.S.CoverGame(); Later(1); Check(!Cancels(), "nor between the two games");
        p.S.StartingGame = true; Later(1); Check(!Cancels(), "nor while the next one starts: this window stands in the game's place, and a game has no Cancel");
        // (what the last row of the page over a match asks for: the game is told to end, and nothing starts after it)
        On("_endAsked", false); On("_goingOn", false); p.S.Covers = p.S.StartingGame = false; p.S.GameRunning = true; p.S.OpenInGame(1920, 1080, 30, pages.PadSource); Frame(); int told = memory.ReadInt32(12);
        typeof(MainWindow).GetMethod("GameAction", BindingFlags.Instance | BindingFlags.NonPublic)!.Invoke(p.Window, ["game:quit"]); object? Has(string name) => typeof(MainWindow).GetField(name, BindingFlags.Instance | BindingFlags.NonPublic)!.GetValue(p.Window);
        Check(memory.ReadInt32(12) == told + 1 && memory.ReadInt32(GamePages.OrdersAt + told % GamePages.Orders * 16) == (int)GamePages.Order.Quit && (string?)Has("_afterGame") == "close" && Has("_goingOn") is false && !p.S.InGame && !p.S.StartingGame, "Quit tells the game to end, and no game follows", $"{memory.ReadInt32(12) - told} {Has("_afterGame")} {Has("_goingOn")}");
        p.S.GameRunning = false; p.S.StartingGame = false; On("_endAsked", false); On("_goingOn", false); On("_pages", null); pages.Dispose();
    }

    // (the picture that was finished last)
    static void Shot(MemoryMappedViewAccessor memory, string name, int w, int h)
    {
        if (Environment.GetEnvironmentVariable("OPENSMASH_TEST_SCREENSHOT") is not { } to) return;
        var all = new byte[w * h * 4]; memory.ReadArray(GamePages.PicturesAt + (long)(memory.ReadInt32(8) & 3) * GamePages.MostWide * GamePages.MostHigh * 4, all, 0, all.Length);
        using var image = SkiaSharp.SKImage.FromPixelCopy(new SkiaSharp.SKImageInfo(w, h, SkiaSharp.SKColorType.Rgba8888, SkiaSharp.SKAlphaType.Premul), all);
        Directory.CreateDirectory(Path.GetDirectoryName(to)!); using var file = File.Create(Path.Combine(Path.GetDirectoryName(to)!, name + ".png")); image.Encode().SaveTo(file);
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
        {   // (a start held up by the shaders goes on by itself when they are prepared, unless something was pressed meanwhile)
            var any = BindingFlags.Instance | BindingFlags.NonPublic; var w = typeof(MainWindow); var gate = new OpenSmash.Core.ShaderGate(p.Root);
            bool Goes() => (bool)w.GetMethod("PlayGoesOn", any)!.Invoke(p.Window, [gate, false])!; void Held() => w.GetMethod("PlayWaitsForShaders", any)!.Invoke(p.Window, null);
            void Answer(string state) => gate.Answered(new(state, 1, 100, 300, "", "", "", 0, 1), DateTime.UtcNow);
            Answer("ready"); Check(!Goes(), "no start by itself when none was held up");
            Answer("running"); Held(); Check(!Goes(), "a start held up by the shaders waits while they are prepared");
            Answer("ready"); Check(Goes(), "and goes on by itself once they are"); Check(!Goes(), "once");
            Answer("running"); Held(); p.Press(PhysicalKey.ArrowDown); Answer("ready"); Check(!Goes(), "not when a key was pressed meanwhile");
            Held(); p.S.ChangeSetting("in_game", "off"); Check(!Goes(), "nor with a launcher and a game"); p.S.ChangeSetting("in_game", "on");
        }
        var beside = typeof(MainWindow).GetMethod("BesideGame", BindingFlags.Static | BindingFlags.NonPublic)!; bool Beside(string id) => (bool)beside.Invoke(null, [id])!;
        foreach (string id in new[] { "play", "hdr:play", "hdr:install", "room:host", "room:join", "act:add", "act:remove", "act:build", "act:refresh", "mods:update", "modvariant:x", "update:apply", "update:build", "storage:move", "storage:shaders", "dlc:files", "settings:game", "arena:play", "arena:install", "replay:game:x" })
            Check(!Beside(id), id + " is not done beside a game");
        var needs = typeof(MainWindow).GetMethod("NeedsGameClosed", BindingFlags.Static | BindingFlags.NonPublic)!;
        foreach (string id in new[] { "vol:volume", "setscroll", "modscroll", "stick:x" }) Check(!(bool)needs.Invoke(null, [id])!, id + " let go asks nothing");
        foreach (string id in new[] { "play", "act:add", "update:apply", "storage:move", "hdr:install" }) Check((bool)needs.Invoke(null, [id])!, id + " asks to close the game");
        foreach (string id in new[] { "mods:refresh", "act:setup", "community:profile", "modfolder:x", "update:check", "arena:board", "hdr:page" }) Check(Beside(id), id + " is done beside it");
    }
}
