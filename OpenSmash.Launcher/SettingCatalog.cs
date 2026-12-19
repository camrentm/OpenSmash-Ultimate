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
            // Wording: short and plain. A name says what it is, a help line says what the name can't (a shortcut, a
            // catch, when it applies); no help line repeats its name or its choices.

            // ---- Display
            new() { Key = "ui_language", Tab = "Display", Label = "Interface language", GameLabel = "Interface language",
                    Help = "Launcher and in-game menu. Game text has its own setting." },
            new() { Key = "window", Tab = "Display", Label = "Window mode", GameLabel = "Window",
                    Values = SettingDefaults.Choices["window"], Labels = new[] { "Windowed", "Borderless", "Fullscreen" },
                    Help = "F11 switches while playing." },
            new() { Key = "window_size", Tab = "Display", Label = "Window size", GameLabel = "Window size",
                    Values = SettingDefaults.Choices["window_size"],
                    Help = "Windowed mode only." },
            new() { Key = "pacing", Tab = "Display", Label = "Frame pacing", GameLabel = "Frame pacing",
                    Values = SettingDefaults.Choices["pacing"], Labels = new[] { "Steady 60", "G-Sync / FreeSync", "Match monitor refresh" },
                    Help = "Steady 60 works on any monitor." },
            new() { Key = "preload_shaders", Tab = "Display", Label = "Preload shaders", Kind = SettingKind.Button, In = SettingLaunchers.Avalonia,
                    Help = "Compiles them now so the game doesn't stutter later." },

            // ---- Graphics
            new() { Key = "render_scale", Tab = "Graphics", Label = "Render scale", GameLabel = "Render scale",
                    Values = SettingDefaults.Choices["render_scale"], Labels = new[] { "1x (1080p)", "Auto (match window)", "1.5x (1620p)", "2x (4K)", "3x (6K)" },
                    Help = "Higher is sharper but needs a faster graphics card." },
            new() { Key = "gpu", Tab = "Graphics", Label = "Graphics card", GameLabel = "Graphics card",
                    Values = new[] { "auto", "warp" }, Labels = new[] { "Auto (fastest)", "WARP (no card, slow)" },
                    Help = "Leave on Auto unless the game uses the wrong card." },
            new() { Key = "renderer", Tab = "Graphics", Label = "Renderer", GameLabel = "Renderer",
                    Values = SettingDefaults.Choices["renderer"], Labels = new[] { "Auto", "Direct3D 11", "Vulkan" },
                    Help = "Auto: Vulkan on AMD, NVIDIA and Intel, otherwise Direct3D 11." },
            // (the game's menu calls it "Frame rate in the corner"; its "Frame rate" row is the 60/120/240 setting)
            new() { Key = "overlay", Tab = "Graphics", Label = "Show FPS", GameLabel = "Frame rate in the corner",
                    Values = new[] { "1", "0" }, Labels = new[] { "On", "Off" },
                    Help = "F1 toggles it while playing." },
            new() { Key = "hide_cursor", Tab = "Graphics", Label = "Hide mouse cursor", GameLabel = "Hide the mouse pointer",
                    Values = new[] { "1", "0" }, Labels = new[] { "When idle", "Never" },
                    Help = "Hides it after 2 seconds without movement." },

            // ---- Audio
            new() { Key = "volume", Tab = "Audio", Label = "Volume", GameLabel = "Volume", Kind = SettingKind.Slider,
                    Help = "Applies the next time you press Play." },

            // ---- Online (the rows a lobby choice does not use are hidden: OpenSmash.Core.OnlineSettings.Shown)
            new() { Key = "name", Tab = "Online", Label = "Your name", GameLabel = "Your name", Kind = SettingKind.Text,
                    Help = "Shown to other players. Leave blank for a random one." },
            // (every choice; "host" is listed only while the game's menu has it set: the launchers filter it)
            new() { Key = "lobby", Tab = "Online", Label = "Online mode", GameLabel = "Play online in",
                    Values = SettingDefaults.Choices["lobby"],
                    Labels = new[] { "Official servers", "Private lobby", "Your own server", "Host a room", "LAN", "Offline" },
                    Help = "Private lobby: only players with your code." },
            // (the official lobbies, one a region: OpenSmash.Core.ServerRegion; config/server_region.txt, the game's menu writes it too)
            new() { Key = "region", Tab = "Online", Label = "Server region", GameLabel = "Server region",
                    Values = SettingDefaults.Choices["region"], Labels = SettingDefaults.RegionLabels,
                    Help = "Players on another region are not listed." },   // (the same sentence in every UI: test_launcher_defaults.py)
            new() { Key = "code", Tab = "Online", Label = "Lobby code", GameLabel = "Lobby code", Kind = SettingKind.Text,
                    Help = "Friends enter the same code. Case-sensitive." },
            new() { Key = "server", Tab = "Online", Label = "Server address", GameLabel = "Server", Kind = SettingKind.Text,
                    Help = "host:port, for example 192.168.1.20:39420." },
            new() { Key = "direct", Tab = "Online", Label = "Direct connections", GameLabel = "Direct connections",
                    Values = OnOff, Labels = OnOffLabels,
                    Help = "Less lag in LAN and private rooms. Official servers always relay." },
            // (display.ini net_ping, SSBU_NET_PING: each other player's ping and the input delay in an online rollback fight)
            new() { Key = "net_ping", Tab = "Online", Label = "Show ping",
                    Values = new[] { "1", "0" }, Labels = new[] { "On", "Off" },
                    Help = "Each player's ping and the input delay, during online matches." },
            // (v0.5.0, signed-in players only) what the launcher sends after a game: OpenSmash.Core CrashReport.cs, PerfReport.cs
            new() { Key = "reports", Tab = "Online", Label = "Send crash reports", In = SettingLaunchers.WinForms,
                    Values = OnOff, Labels = OnOffLabels,
                    Help = "Helps us fix crashes. Signed-in players only." },
            // (v0.5.5) a failed install, update or build, the launcher's own crash: OpenSmash.Core SetupReport.cs
            new() { Key = "setup_reports", Tab = "Online", Label = "Send setup error reports", In = SettingLaunchers.WinForms,
                    Values = OnOff, Labels = OnOffLabels,
                    Help = "When an install, update or build fails." },
            new() { Key = "telemetry", Tab = "Online", Label = "Send performance stats", In = SettingLaunchers.WinForms,
                    Values = OnOff, Labels = OnOffLabels,
                    Help = "Frame time totals after each game. Signed-in players only." },

            // ---- Controllers
            new() { Key = "keyboard_player", Tab = "Controllers", Label = "Keyboard player", GameLabel = "Keyboard plays as",
                    Values = new[] { "1", "2", "3", "4", "5", "6", "7", "8", "0" },
                    Labels = new[] { "Player 1", "Player 2", "Player 3", "Player 4", "Player 5", "Player 6", "Player 7", "Player 8", "None" },
                    Help = "Adds the keyboard to that player's controller." },
            new() { Key = "background", Tab = "Controllers", Label = "Controllers in background", GameLabel = "Pads when not focused",
                    Values = new[] { "1", "0" }, Labels = new[] { "On", "Off" },
                    Help = "Keep controllers working while another window is in front." },
            new() { Key = "remap", Tab = "Controllers", Label = "Remap controller", Kind = SettingKind.Button,
                    Values = new[] { "open" }, Labels = new[] { "Start" },
                    Help = "Press the button you want for each one. Saved per controller model." },
            new() { Key = "pads", Tab = "Controllers", Label = "controllers.ini", GameLabel = "Open controllers.ini", Kind = SettingKind.Button,
                    Values = new[] { "open" }, Labels = new[] { "Open" },
                    Help = "Advanced controller settings, edited by hand." },

            // ---- Save (0.6.0: OpenSmash.Core CompleteSave.cs, written before each start with the game closed, after a copy in save_backups)
            new() { Key = "complete_save", Tab = "Save", Label = "Complete save", Kind = SettingKind.Check, In = SettingLaunchers.WinForms,
                    Values = OnOff, Labels = OnOffLabels,
                    Help = "Everything unlocked, no unlock pop-ups. Your save is backed up first." },
            new() { Key = "unlock_fighters", Tab = "Save", Label = "Unlock all fighters", Kind = SettingKind.Check, In = SettingLaunchers.WinForms,
                    Values = OnOff, Labels = OnOffLabels,
                    Help = "Base-game fighters, even with Complete save off. DLC isn't changed." },

            // ---- Game
            new() { Key = "game_files", Tab = "Game", Label = "Add DLC or change game files", Kind = SettingKind.Button, In = SettingLaunchers.Avalonia,
                    Help = "Only what changed is rebuilt." },

            // ---- Theme (the preset list is filled by the launcher, the color rows show their hex)
            new() { Key = "theme_preset", Tab = "Theme", Label = "Theme",
                    Values = new[] { "custom" }, Labels = new[] { "Custom colors" },
                    Help = "Built-in and saved palettes. Editing a color switches to custom." },
            new() { Key = "theme_accent", Tab = "Theme", Label = "Accent color", Kind = SettingKind.Button,
                    Values = new[] { "pick" }, Labels = new[] { "#FF3B30" },
                    Help = "Buttons and highlights." },
            new() { Key = "theme_background", Tab = "Theme", Label = "Background color", Kind = SettingKind.Button,
                    Values = new[] { "pick" }, Labels = new[] { "#050505" },
                    Help = "Click to pick a color." },
            new() { Key = "theme_text", Tab = "Theme", Label = "Text color", Kind = SettingKind.Button,
                    Values = new[] { "pick" }, Labels = new[] { "#F4F4F2" },
                    Help = "Keep it readable on your background." },
            new() { Key = "theme_save", Tab = "Theme", Label = "Save theme", Kind = SettingKind.Button,
                    Values = new[] { "save" }, Labels = new[] { "Save" },
                    Help = "Saves these colors as a preset." },
            new() { Key = "theme_reset", Tab = "Theme", Label = "Reset colors", Kind = SettingKind.Button,
                    Values = new[] { "reset" }, Labels = new[] { "Reset" },
                    Help = "Back to the default colors." },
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
