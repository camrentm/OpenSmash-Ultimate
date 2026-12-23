// Settings > SSBU Arena, there on Windows while SSBU Arena is installed or being set up: its version and folder, its own settings
// window, Update and Remove. None of its settings is copied here, as in the Windows launcher; the rows both games have
// (OpenSmash.Core.Arena.ArenaShared: the region, the window...) are set in OpenSmash's tabs and sent on by MainWindow.Arena.cs.
using System.Globalization;
using OpenSmash.Core.Arena;
using OpenSmash.Launcher;

namespace OpenSmash.Visuals;

public sealed partial class ClassicSurface
{
    const string ArenaTab = "SSBU Arena";

    /// <summary>a row SSBU Arena has too was changed (its key)</summary>
    public event Action<string>? ArenaSharedChanged;

    void AddArenaSettings()
    {
        static Setting Button(string key, string label, string action) => new() { Key = key, Label = label, Action = action };
        _settings =
        [
            .. _settings, new Setting { Key = "arena_about", Label = "Version" }, new Setting { Key = "arena_progress", Label = "Installing" },
            Button("arena_open", "SSBU Arena settings", "arena:settings"), Button("arena_update", "Update SSBU Arena", "arena:update"),
            Button("arena_remove", "Remove SSBU Arena", "arena:remove"), Button("arena_cancel", "Stop the setup", "arena:cancel"),
        ];
    }

    /// <summary>the tab put in, taken out or given the state's rows (each time SSBU Arena's state changes)</summary>
    internal void ArenaSettingsUpdate()
    {
        var s = Arena.State;
        bool setup = s.Kind == ArenaStateKind.Installing;
        string[] rows = !RankedShown || !s.Installed && !setup ? []
            : setup ? ["arena_progress", "arena_cancel"]
            : s.Kind == ArenaStateKind.UpdateAvailable ? ["arena_about", "arena_open", "arena_update", "arena_remove"]
            : ["arena_about", "arena_open", "arena_remove"];
        int at = Array.FindIndex(_settingsTabs, t => t.Name == ArenaTab);
        if ((at < 0 ? [] : _settingsTabs[at].SettingKeys).SequenceEqual(rows)) return;
        string open = _settingsTabs[_settingsTab].Name;
        var tabs = _settingsTabs.Where(t => t.Name != ArenaTab).ToList();
        if (rows.Length > 0) tabs.Insert(tabs.FindIndex(t => t.Name == "Controls") + 1, new SettingTab { Name = ArenaTab, SettingKeys = rows });
        _settingsTabs = tabs.ToArray();
        int now = Array.FindIndex(_settingsTabs, t => t.Name == open);
        _settingsTab = Math.Max(0, now);
        if (CurrentView == "settings" && now < 0 && _settingsOpen) CloseSettingsPage();
        if (CurrentView == "settings") { _openDropdownKey = null; _settingsScroll = 0; _sel = SectionStart(_settingsTab); }
    }

    string ArenaSettingHelp(string key)
    {
        var s = Arena.State;
        switch (key)
        {
            case "arena_about" or "arena_progress":
                if (s.Kind != ArenaStateKind.Installing) return s.InstallDir ?? "";
                return s.Progress is not { } p ? "" : UiLocale.Text(ArenaText.Phase(p.Phase, false));
            case "arena_open": return "Opens SSBU Arena's own settings window.";
            case "arena_update": return "A few minutes.";
            case "arena_remove": return "Its folder and files, with or without its saves and replays. OpenSmash stays as it is.";
            case "arena_cancel": return "It goes on where it stopped next time.";
            default: return "";
        }
    }

    bool ArenaSettingOn(string key) => key is "arena_about" or "arena_progress" or "arena_cancel" || key == "arena_open" || !Arena.PlayBusy && !Arena.State.GameRunning;

    string ArenaAbout() => Arena.State is { Kind: ArenaStateKind.Installing } s
        ? s.Progress is { Indeterminate: false } p ? Math.Floor(p.Percent).ToString("0", CultureInfo.InvariantCulture) + "%" : "\u2026"
        : Arena.State.Version is { } version ? "v" + version : "";

    string ArenaSettingButton(string key) => key switch { "arena_about" or "arena_progress" => ArenaAbout(), "arena_open" => "Open", "arena_update" => "Update", "arena_remove" => "Remove\u2026", _ => "Cancel" };

    /// <summary>OpenSmash's values of the rows SSBU Arena has too, by OpenSmash's keys</summary>
    internal Dictionary<string, string> ArenaSharedValues()
    {
        if (!_settingsLoaded) LoadSettings();
        return ArenaShared.Rows.Where(r => _iniValues.ContainsKey(r.OpenSmashKey)).ToDictionary(r => r.OpenSmashKey, r => _iniValues[r.OpenSmashKey]);
    }

    /// <summary>which folders go, then what to do with the saves (removing those is asked once more)</summary>
    internal void ArenaAskRemove(string folders, Action<bool> remove) => Ask(new Prompt
    {
        Title = "Remove SSBU Arena?", Body = folders + "\n\n" + UiLocale.Text("OpenSmash, its files and its saves stay as they are."),
        Yes = "Keep saves", Mid = "Remove everything", No = "Cancel", OnYes = () => remove(true),
        OnMid = () => Ask(new Prompt
        {
            Title = "Remove SSBU Arena?", Body = "Your SSBU Arena saves and replays are removed too. This cannot be undone. Remove them?",
            Yes = "Remove everything", No = "Cancel", OnYes = () => remove(false),
        }),
    });

    void Ask(Prompt prompt) { _modal = prompt; UpdateNativeControls(); InvalidateVisual(); }
}
