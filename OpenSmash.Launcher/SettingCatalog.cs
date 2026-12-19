using System;
using System.Collections.Generic;
using System.Linq;

namespace OpenSmash.Launcher
{
    // What a row of the Settings page is: a list to pick from, a text box, a slider, a checkbox, or a button.
    enum SettingKind { Choice, Text, Slider, Check, Button }

    // Which launcher shows a row: OpenSmash.Launcher (WinForms, ships on Windows), OpenSmash.Avalonia (Linux and macOS), or both.
    [Flags]
    enum SettingLaunchers { WinForms = 1, Avalonia = 2, Both = WinForms | Avalonia }

    // One row of the launchers' Settings page.
    sealed class SettingSpec
    {
        public string Key = "";                     // the launcher's name for it (_iniValues, ReadSettings / WriteSettingsFiles)
        public string Tab = "";                     // the Settings tab it is on
        public string Label = "";                   // its name on the row
        public string? GameLabel;                   // the in-game settings menu's (Esc) name for the same setting, if it has one (runtime/gpu_menu.c)
        public string Help = "";                    // the line under the name
        public SettingKind Kind = SettingKind.Choice;
        public string[] Values = Array.Empty<string>();   // what is written to the file, one a choice (empty: the launcher fills it)
        public string[]? Labels;                    // what each value shows as (null: the value itself)
        public SettingLaunchers In = SettingLaunchers.Both;
    }

    // Every setting both launchers show, in one place: its tab, its name, its help line and its choices. OpenSmash.Launcher
    // (LauncherForm.cs) and OpenSmash.Avalonia (Visuals/SettingsDefinitions.cs, which links this file) build their Settings
    // page from it, so a setting is named and explained the same way in both. Where the game's own menu (Esc) has the
    // setting too, GameLabel is its name there; tests/test_setting_catalog.py checks it against runtime/gpu_menu.c and that
    // the lists use SettingDefaults.Choices (checked against the runtime by tests/test_launcher_defaults.py).
    // What each launcher still does on its own: the tabs with no rows (Update, Storage, DLC, Advanced...), the interface
    // languages and the lobby list (filled in code), and how a button or a color row is drawn.
    static class SettingCatalog
    {
        // The tabs with rows, in order. A launcher puts its own pages (Update, Storage...) between them.
        public static readonly string[] Tabs = { "Display", "Graphics", "Audio", "Online", "Controllers", "Save", "Game", "Theme" };

        static readonly string[] OnOff = { "on", "off" };
        static readonly string[] OnOffLabels = { "On", "Off" };

        public static readonly SettingSpec[] All =
        {
            // ---- Display
            new() { Key = "ui_language", Tab = "Display", Label = "Interface language", GameLabel = "Interface language",
                    Help = "The launcher and external menu share this language. The game language is set separately." },
            new() { Key = "window", Tab = "Display", Label = "Window", GameLabel = "Window",
                    Values = SettingDefaults.Choices["window"], Labels = new[] { "A window", "Borderless (whole monitor)", "Full screen" },
                    Help = "A window you can resize, borderless over the monitor, or full screen. F11 switches while playing." },
            new() { Key = "window_size", Tab = "Display", Label = "Window size", GameLabel = "Window size",
                    Values = SettingDefaults.Choices["window_size"],
                    Help = "The inside of the window. The picture stays 16:9." },
            new() { Key = "pacing", Tab = "Display", Label = "Frame pacing", GameLabel = "Frame pacing",
                    Values = SettingDefaults.Choices["pacing"], Labels = new[] { "Steady 60 (any monitor)", "G-Sync / FreeSync monitor", "Follow the monitor's refresh" },
                    Help = "Steady 60 on any monitor. G-Sync / FreeSync shows each frame as soon as it is ready." },
            new() { Key = "preload_shaders", Tab = "Display", Label = "Preload all shaders", Kind = SettingKind.Button, In = SettingLaunchers.Avalonia,
                    Help = "Runs the installer's shader compilation. Progress appears along the bottom; completed work is kept." },

            // ---- Graphics
            new() { Key = "render_scale", Tab = "Graphics", Label = "Render scale", GameLabel = "Render scale",
                    Values = SettingDefaults.Choices["render_scale"], Labels = new[] { "1: 1920x1080 (the game's own)", "Auto: as big as the window", "1.5: 2880x1620", "2: 3840x2160 (4K)", "3: 5760x3240" },
                    Help = "How big the game draws. 2 is four times the pixels of 1." },
            new() { Key = "gpu", Tab = "Graphics", Label = "Graphics card", GameLabel = "Graphics card",
                    Values = new[] { "auto", "warp" }, Labels = new[] { "The fastest (auto)", "WARP (Windows itself, no card: slow)" },
                    Help = "Auto picks the fastest card." },
            new() { Key = "renderer", Tab = "Graphics", Label = "Renderer", GameLabel = "Renderer",
                    Values = SettingDefaults.Choices["renderer"], Labels = new[] { "Auto: Vulkan on AMD, NVIDIA and Intel cards, Direct3D 11 on others", "Direct3D 11", "Vulkan" },
                    Help = "Auto: Vulkan on AMD, NVIDIA and Intel cards, Direct3D 11 on others, and Direct3D 11 whenever Vulkan cannot start." },
            // (was "Frame rate" in both launchers: the game's menu has a "Frame rate" row of its own - 60, 120 or 240 - and calls this one so)
            new() { Key = "overlay", Tab = "Graphics", Label = "Frame rate in the corner", GameLabel = "Frame rate in the corner",
                    Values = new[] { "1", "0" }, Labels = new[] { "Shown", "Hidden" },
                    Help = "The frame rate in the corner. F1 shows or hides it while playing." },
            new() { Key = "hide_cursor", Tab = "Graphics", Label = "Hide the mouse pointer", GameLabel = "Hide the mouse pointer",
                    Values = new[] { "1", "0" }, Labels = new[] { "When it stops moving", "Keep it shown" },
                    Help = "Hides the pointer over the game after 2 seconds without moving it." },

            // ---- Audio
            new() { Key = "volume", Tab = "Audio", Label = "Volume", GameLabel = "Volume", Kind = SettingKind.Slider,
                    Help = "The game's whole sound (display.ini volume, the same setting as the in-game menu's Volume row). 100 is full. It applies the next time you press Play." },

            // ---- Online (the rows a lobby choice does not use are hidden: OpenSmash.Core.OnlineSettings.Shown)
            new() { Key = "name", Tab = "Online", Label = "Your name", GameLabel = "Your name", Kind = SettingKind.Text,
                    Help = "What other players see. Leave it empty and the game picks one." },
            // (GUESS: "Lobby" in both launchers until now; the game's menu says "Play online in")
            // (every choice; "host" is listed only while the game's menu has it set: the launchers filter it)
            new() { Key = "lobby", Tab = "Online", Label = "Play online in", GameLabel = "Play online in",
                    Values = SettingDefaults.Choices["lobby"],
                    Labels = new[] { "Official lobby (relay only, EU / NA East / SA)", "Private lobby (a code)", "Your own server", "Host a room (set in the game's menu)", "This network (LAN)", "Offline" },
                    Help = "Official lobby: your region's server, every match relayed. Private: only players with the same code. LAN: players on this network. Offline: no network." },
            // (the official lobbies, one a region: OpenSmash.Core.ServerRegion; config/server_region.txt, the game's menu writes it too)
            new() { Key = "region", Tab = "Online", Label = "Server region", GameLabel = "Server region",
                    Values = SettingDefaults.Choices["region"], Labels = SettingDefaults.RegionLabels,
                    Help = "Players on another region are not listed." },
            new() { Key = "code", Tab = "Online", Label = "Lobby code", GameLabel = "Lobby code", Kind = SettingKind.Text,
                    Help = "A word your friends type too. Capital letters count." },
            new() { Key = "server", Tab = "Online", Label = "Server", GameLabel = "Server", Kind = SettingKind.Text,
                    Help = "host:port of a lobby you run, for example 192.168.1.20:39420." },
            new() { Key = "direct", Tab = "Online", Label = "Direct connections", GameLabel = "Direct connections",
                    Values = OnOff, Labels = OnOffLabels,
                    Help = "Rooms on this network and private rooms only. On is faster and announces your room. The official lobbies never connect players directly." },
            // (display.ini net_ping, SSBU_NET_PING: each other player's ping and the input delay in an online rollback fight)
            new() { Key = "net_ping", Tab = "Online", Label = "Ping in online fights",
                    Values = new[] { "1", "0" }, Labels = new[] { "Shown, with the input delay", "Hidden" },
                    Help = "Each other player's ping and the input delay, shown during online fights." },   // (GUESS: new; no launcher had a line)
            // (v0.5.0, signed-in players only) what the launcher sends after a game: OpenSmash.Core CrashReport.cs, PerfReport.cs
            new() { Key = "reports", Tab = "Online", Label = "Send crash reports", In = SettingLaunchers.WinForms,
                    Values = OnOff, Labels = OnOffLabels,
                    Help = "When the game crashes, its report is sent so it can be fixed. Signed-in players only." },   // (GUESS: new)
            // (v0.5.5) a failed install, update or build, the launcher's own crash: OpenSmash.Core SetupReport.cs
            new() { Key = "setup_reports", Tab = "Online", Label = "Send setup error reports", In = SettingLaunchers.WinForms,
                    Values = OnOff, Labels = OnOffLabels,
                    Help = "When an install, update or build fails, or the launcher crashes, a report is sent so it can be fixed." },   // (GUESS: new)
            new() { Key = "telemetry", Tab = "Online", Label = "Send performance summaries", In = SettingLaunchers.WinForms,
                    Values = OnOff, Labels = OnOffLabels,
                    Help = "After a game, a summary of how smoothly it ran (totals only, nothing you typed). Signed-in players only." },   // (GUESS: new)

            // ---- Controllers
            new() { Key = "keyboard_player", Tab = "Controllers", Label = "Keyboard plays as", GameLabel = "Keyboard plays as",
                    Values = new[] { "1", "2", "3", "4", "5", "6", "7", "8", "0" },
                    Labels = new[] { "Player 1", "Player 2", "Player 3", "Player 4", "Player 5", "Player 6", "Player 7", "Player 8", "Nobody (no keyboard)" },
                    Help = "The keyboard adds to that player's controller." },
            // (the game's menu calls it "Pads when not focused": the launchers' name is the clearer one, to be used there too)
            new() { Key = "background", Tab = "Controllers", Label = "Controllers in the background", GameLabel = "Pads when not focused",
                    Values = new[] { "1", "0" }, Labels = new[] { "Work while another window is in front", "Only while the game is in front" },
                    Help = "Off: controllers work only while the game's window is in front." },
            new() { Key = "remap", Tab = "Controllers", Label = "Remap a controller", Kind = SettingKind.Button,
                    Values = new[] { "open" }, Labels = new[] { "Press a button for each of the game's" },
                    Help = "Pick a connected controller, then press the button you want for each of the game's buttons. Saved for that model of controller, on any port." },
            new() { Key = "pads", Tab = "Controllers", Label = "controllers.ini", GameLabel = "Open controllers.ini", Kind = SettingKind.Button,
                    Values = new[] { "open" }, Labels = new[] { "Open the file" },
                    Help = "Pins and button layouts. Each controller is also set up in the game, under Controllers." },

            // ---- Save (0.6.0: OpenSmash.Core CompleteSave.cs, written before each start with the game closed, after a copy in save_backups)
            new() { Key = "complete_save", Tab = "Save", Label = "Complete save", Kind = SettingKind.Check, In = SettingLaunchers.WinForms,
                    Values = OnOff, Labels = new[] { "On: everything unlocked, no unlock announcements", "Off: unlock things by playing" },
                    Help = "Everything unlocked and already shown: no unlock announcements. Off: unlock things by playing." },
            new() { Key = "unlock_fighters", Tab = "Save", Label = "Unlock all fighters", Kind = SettingKind.Check, In = SettingLaunchers.WinForms,
                    Values = OnOff, Labels = new[] { "On: every base-game fighter selectable", "Off: unlock them by playing" },
                    Help = "Every base-game fighter selectable, also with Complete save off. DLC fighters stay as the game sets them." },

            // ---- Game
            new() { Key = "game_files", Tab = "Game", Label = "Add DLC or change game files", Kind = SettingKind.Button, In = SettingLaunchers.Avalonia,
                    Help = "DLC bought after the first build, or another game, keys or firmware folder. Only what changed is rebuilt." },

            // ---- Theme (the preset list is filled by the launcher, the color rows show their hex)
            new() { Key = "theme_preset", Tab = "Theme", Label = "Color preset",
                    Values = new[] { "custom" }, Labels = new[] { "Custom colors" },
                    Help = "Built-in palettes and your saved themes. Manual color edits are kept as custom colors." },
            new() { Key = "theme_accent", Tab = "Theme", Label = "Accent color", Kind = SettingKind.Button,
                    Values = new[] { "pick" }, Labels = new[] { "#FF3B30" },
                    Help = "Buttons and highlights. Click to open the color picker." },
            new() { Key = "theme_background", Tab = "Theme", Label = "Background color", Kind = SettingKind.Button,
                    Values = new[] { "pick" }, Labels = new[] { "#050505" },
                    Help = "Click to open the color picker." },
            new() { Key = "theme_text", Tab = "Theme", Label = "Text color", Kind = SettingKind.Button,
                    Values = new[] { "pick" }, Labels = new[] { "#F4F4F2" },
                    Help = "Pick a color readable against your background." },
            new() { Key = "theme_save", Tab = "Theme", Label = "Save your colors", Kind = SettingKind.Button,
                    Values = new[] { "save" }, Labels = new[] { "Save as preset" },
                    Help = "Save all three colors as a named preset. Existing names ask before replacement." },
            new() { Key = "theme_reset", Tab = "Theme", Label = "Default colors", Kind = SettingKind.Button,
                    Values = new[] { "reset" }, Labels = new[] { "Restore the original colors" },
                    Help = "Restore the original launcher colors." },
        };

        static readonly Dictionary<string, SettingSpec> ByKey = All.ToDictionary(s => s.Key);

        public static SettingSpec Get(string key) => ByKey.TryGetValue(key, out var spec) ? spec : throw new KeyNotFoundException(key);

        public static bool Has(string key) => ByKey.ContainsKey(key);

        // The line under a row's name ("" for a row the catalog does not have: SSBU Arena's, a launcher's own).
        public static string Help(string key) => ByKey.TryGetValue(key, out var spec) ? spec.Help : "";

        // The rows one launcher shows on a tab, in order.
        public static string[] Keys(string tab, SettingLaunchers launcher) =>
            All.Where(s => s.Tab == tab && (s.In & launcher) != 0).Select(s => s.Key).ToArray();

        // Every row one launcher shows.
        public static IEnumerable<SettingSpec> For(SettingLaunchers launcher) => All.Where(s => (s.In & launcher) != 0);
    }
}
