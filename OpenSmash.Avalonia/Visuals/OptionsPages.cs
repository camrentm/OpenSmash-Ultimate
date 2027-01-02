// The game's Options screen: its Controls, Display and Online tiles open these three pages, each by itself. A page stands there as the
// game's own Options > Smash or Options > Sound does: "Options" and the page's name in a black corner on
// the purple band, slanted rows in the middle, a tall black bar with one line under them, and nothing else of the launcher's. The rows,
// what they do and how they are held are Settings' own (DetailsArtwork.cs, SettingsKeyboard.cs, SettingsEdit.cs): while one of these pages
// is open it is the only one in Settings' list of pages. What the game itself has under that tile is one row more, which opens the game's
// own screen for it; and what needs a page to itself, the controller's and the keyboard's drawings (ControllerArtwork.cs), opens from a
// row too, one step further in.
// The colours and sizes were measured on pictures of those screens of the game, 681 points high there and 720 units here.
using System.Drawing;
using OpenSmash.Launcher;
namespace OpenSmash.Visuals;
public sealed partial class ClassicSurface
{
    string _options = "";             // (the one that is open, by its name; empty: none, and Settings is as ever)
    SettingTab[] _tabsBeside = [];    // (Settings' own pages meanwhile)
    static readonly string[] OptionsPages = ["Display", "Controls", "Online"];
    /// <summary>the categories stand beside the rows. Not on these pages</summary>
    bool SideBySide => SettingsSide && _options == "";

    // The game says 24 to 26 for them, in this order (runtime/gpu_pages.h, PAGES_NOTE_OPEN), after its buttons for single pages (Hub.cs RowPage).
    const int OptionsFrom = 24;
    // 29 is the page over a paused match, which no tile has: what can be changed there, and nothing that leads to a screen of the game's.
    // 30 is the same over a match that runs (the game's SSBU_PAGES_MATCH=1), under Settings' name: nothing is paused there.
    const int OptionsPause = 29, OptionsMatch = 30; const string PausePage = "Pause", MatchPage = "Settings";
    static string OptionsEntry(int by) => by == OptionsPause ? PausePage : by == OptionsMatch ? MatchPage : by >= OptionsFrom && by < OptionsFrom + OptionsPages.Length ? OptionsPages[by - OptionsFrom] : "";

    const string AdvancedSwitch = "show_advanced";   // (display.ini's, which the Display page of the game's Esc menu has too: gpu_menu.c R_ADVANCED)
    // (the menu in the game has no tile for Settings, Hub.cs: a row of it that is neither here nor in SettingsParts.cs could not be reached there)
    static readonly (string Section, string[] Keys)[] InMatch =
    [
        ("Audio", ["volume", "game_music", "game_effects", "game_voices"]), ("Display", [GameBrightness, GameRadar, "overlay"]),
        ("Controller", ["page:layout", "page:sticks", GameRumble]), ("Keyboard", ["page:keys"]),
        ("Online", ["online_delay", MatchCode]), ("Game", [MatchRestart, MatchQuit]),   // (MatchRows.cs. No lobby, mods or experimental rows: they wait for a restart or do nothing in a match)
    ];
    static readonly Dictionary<string, (string Section, string[] Keys)[]> OptionsRows = new()
    {
        ["Controls"] = [("Buttons", ["screen:controls", "page:layout"]), ("Controller", ["page:sticks", GameRumble]), ("Keyboard", ["page:keys", "keyboard_player"])],
        ["Display"] =
        [
            ("Window", ["window", "window_size", "aspect"]), ("Picture", ["screen:brightness", GameBrightness, "render_scale", "pacing"]), ("Audio", ["volume", "game_music", "game_effects", "game_voices", "menu_sounds"]),   // (a group of its own: between Radar and the languages the levels were hard to find)
            ("Interface", ["overlay", "hide_cursor", GameRadar, "ui_language", "language"]),
            ("Advanced", ["renderer", "gpu", AdvancedSwitch]),   // (the switch last: always in its place, whatever it shows)
        ],
        ["Online"] =
        [
            ("Profile", ["screen:online", "name"]), ("Connection", ["lobby", "room_server", "room_nickname", "room_password", "room_format", "region", "code", "server", "direct"]),
            ("In game", ["net_ping", "online_delay"]),
        ],
        [PausePage] = InMatch, [MatchPage] = InMatch,
    };

    // The rows that open something: no settings, so they are not in the catalog, and their lines are here. Screen: the game's own, by the
    // number that it knows it by (GamePages.cs Order.GameScreen); 0: a page of the launcher's.
    const string OptionsLayout = "Button layout", OptionsSticks = "Calibrate sticks", OptionsKeys = "Keyboard keys";
    static readonly (string Key, string Label, string Help, int Screen)[] OptionsOpeners =
    [
        ("screen:controls", "Button actions", "Choose what each button does in a fight.", 1),
        ("page:layout", OptionsLayout, "Swap buttons on your controller.", 0),
        ("page:sticks", OptionsSticks, "Dead zone, range and calibration.", 0),
        ("page:keys", OptionsKeys, "Choose a key for each button.", 0),
        ("screen:brightness", "Brightness", "Make the game brighter or darker.", 2),
        ("screen:online", "Online profile", "Your tag, icon and messages for online play.", 3),
    ];
    /// <summary>the game can open its own screens from here (set as the pages open: MainWindow.InGame.cs). Where it can't, their rows are left out</summary>
    internal bool GameScreens { get; set; } = true;
    double _screenAsked = -9;   // (a second press before the game has closed the page would open the screen twice)
    bool OpensFromOptions(string key)
    {
        if (MatchRowDoes(key)) return true;   // (MatchRows.cs)
        if (_options == "" || Array.Find(OptionsOpeners, o => o.Key == key) is not { Key: not null } to) return false;
        if (to.Screen == 0) { OptionsInto(to.Label); return true; }
        if (Now - _screenAsked is >= 0 and < 2) return true;
        // (what is held or typed is settled first, and a restart asked about, as on the way back to the game)
        CommitEdit(); (_editRow, _openDropdownKey) = (null, null); DropSliders();
        if (GameWants.Count == 0) _screenAsked = Now;
        LeaveForGame("game:screen:" + to.Screen); return true;
    }

    // A page of the launcher's behind a row: its name while it is open. Back leads to that row.
    string _optionsUnder = "";
    void OptionsInto(string page)
    {
        _optionsUnder = page; _settingsTabs = [new SettingTab { Name = "Controls", Label = page, SettingKeys = [] }];
        (_settingsScroll, _hover) = (0, ""); MoveSettings(1); FollowPadPage();   // (ControllerArtwork.cs)
        if (page == OptionsKeys) _keyboardPicked = _padPinned = true;
        if (page == OptionsSticks) { _sticksOpen = true; _remapFocus = _keys ? "sticks:dz:0" : ""; }
        InvalidateVisual();
    }
    bool OptionsUp()
    {
        if (_optionsUnder == "") return false;
        StopWaiting(); string from = Array.Find(OptionsOpeners, o => o.Label == _optionsUnder).Key;
        _optionsUnder = ""; _settingsTabs = [OptionsTab()]; (_settingsScroll, _hover) = (0, "");
        MoveSettings(-1); FollowPadPage(); ReloadSettingsIfChanged();   // (Keyboard player can be changed on the keyboard's page too)
        var rows = GetVisibleSettings(); _sel = RowNear(rows, 0, rows.Length, Math.Max(0, Array.FindIndex(rows, r => r.Key == from))); _rowReveal = true;
        InvalidateVisual(); return true;
    }
    // (its name in the list is its own: "Controls" there is the page with the drawing)
    SettingTab OptionsTab() => new() { Name = "Options " + _options, Label = _options, SettingKeys = [.. OptionsRows[_options].SelectMany(r => r.Keys)] };

    // A controller is connected. The menu looks for them only a moment after a page has come, so the first answer is from here.
    bool _padThere;
    bool PadThere => _menuPads != null && _menuScanAt >= 0 ? _menuList.Count > 0 : _padThere;

    // (two texts of the game's Esc menu have no translation, and one added would build every player's game again: tools/localization.py.
    // In another language these say it in words that have one)
    static string InWords(string english, string other) => UiLocale.Language == "en" ? english : other;

    void OpenOptions(string page)
    {
        bool was = _choosing; _choosing = true;   // (the game's button was heard)
        try
        {
            _settingsTab = 0; Navigate("settings");
            _tabsBeside = _settingsTabs;
            _settings.First(s => s.Key == AdvancedSwitch).Label = InWords("Show advanced settings", "Advanced settings");
            (_options, _optionsUnder, _settingsOpen, _sideColumn, _settingsScroll, _playWay, _screenAsked) = (page, "", true, false, 0, null, -9);
            MatchRowsOpen();   // (MatchRows.cs)
            _settingsTabs = [OptionsTab()]; _padThere = Project != null && MenuPads(Project.Root).Pads().Count > 0;
            var rows = GetVisibleSettings(); _sel = RowNear(rows, 0, rows.Length, 0);
            FollowPadPage();   // (ControllerArtwork.cs)
        }
        finally { _choosing = was; }
        _fromRow = true;   // (back leads to the game, whose Options screen is still there)
    }

    // Settings has its own pages again, on the category that the page's rows are in.
    void LeaveOptions()
    {
        LeavePart();   // (SettingsParts.cs)
        if (_options == "") return;
        string at = _options switch { "Display" => "Display & Graphics", var page => page };
        (_options, _optionsUnder, _settingsTabs, _tabsBeside) = ("", "", _tabsBeside, []);
        (_settingsTab, _settingsOpen, _sideColumn, _settingsScroll, _openDropdownKey) = (Math.Max(0, Array.FindIndex(_settingsTabs, t => t.Name == at)), SettingsSide, true, 0, null);
        _sel = SectionStart(_settingsTab); ArenaSettingsUpdate();   // (it waited: ArenaSettingsArtwork.cs)
    }

    bool AdvancedShown => _iniValues.GetValueOrDefault(AdvancedSwitch, "0") == "1";
    bool OptionsHides(string key) => GameLevelOf(key) is >= 0 and var level && !_gameCan[level] || key == "screen:brightness" && _gameCan[GameLevelOf(GameBrightness)] || !GameScreens && key.StartsWith("screen:") || InMatchPage && MatchHides(key) || _options == "Display" && key is "renderer" or "gpu" && !AdvancedShown;
    // The rows it shows come over the switch, which stays the chosen one.
    void AdvancedTurned()
    {
        if (_options == "" || Array.FindIndex(GetVisibleSettings(), s => s.Key == AdvancedSwitch) is not (>= 0 and var row)) return;
        _sel = row; _rowReveal = true;
    }

    string[] OptionsHeadings(string[] keys)
    {
        string Of(string key) => OptionsRows[_options].First(r => r.Keys.Contains(key)).Section is var s && s == "Picture" ? InWords(s, "Graphics") : s;
        return [.. keys.Select((k, i) => i == 0 || Of(k) != Of(keys[i - 1]) ? Of(k) : "")];
    }

    // What the row says, and after it that the game takes it at its next start, where that is so.
    string OptionsHelp(string key)
    {
        if (Array.Find(OptionsOpeners, o => o.Key == key).Help is { } line) return UiLocale.Text(line);
        if (key.StartsWith("do:")) return UiLocale.Text(MatchHelp(key));   // (MatchRows.cs)
        if (GameLevelOf(key) >= 0) return UiLocale.Text(GameLevelHelp(key));   // (GameValues.cs)
        const string waits = "Applies after a restart."; string help = SettingHelp(key);
        return LiveSettings.Contains(key) || help == waits ? UiLocale.Text(help) : help == "" ? UiLocale.Text(waits) : UiLocale.Text(help) + " " + UiLocale.Text(waits);
    }

    /// <summary>what stands in the band (for the checks)</summary>
    internal string OptionsTitle => _options == "" ? SettingsTitle : "Options/" + TabLabel(_settingsTab);

    // ---- the look ----
    static readonly Color OptionsPage = Color.FromArgb(255, 242, 242, 242), OptionsSide = Color.FromArgb(255, 233, 233, 233),
        OptionsBand = Color.FromArgb(255, 104, 38, 188), OptionsBandEnd = Color.FromArgb(255, 137, 65, 228), OptionsName = Color.FromArgb(255, 192, 112, 248),
        OptionsBack = Color.FromArgb(255, 121, 21, 179), OptionsArrow = Color.FromArgb(255, 186, 112, 246), OptionsGrey = Color.FromArgb(255, 132, 132, 132),
        OptionsPurple = Color.FromArgb(255, 132, 40, 245), OptionsTitleBar = Color.FromArgb(255, 124, 0, 198);   // (the purple comes to 152, 42, 255 on a row: PlayArtwork.cs Vivid)
    // Its frame round a row runs between these two.
    static readonly Color OptionsGold = Color.FromArgb(255, 255, 246, 20), OptionsCopper = Color.FromArgb(255, 217, 100, 4);
    // The choice that is set. The game's is a purer yellow than the launcher's.
    Color ChosenYellow => _options != "" ? Color.FromArgb(255, 255, 199, 0) : Color.FromArgb(255, 248, 202, 66);
    const float OptionsRow = 64, OptionsStep = 80, OptionsHead = 42, OptionsTop = 100;   // (the game's: 72 every 92, which leaves room for five rows and no headings)

    // The black corner with both names, the band behind it that runs out to the right, and the way back in front.
    void PaintOptionsBand(Graphics g, int W)
    {
        float s = _s, high = 114 * s; string title = TabLabel(_settingsTab);
        g.DrawImage(Drawn($"options:{title}:{s}:{UiLocale.Language}", W, high, (d, w, _) =>
        {
            (float X, float Y)[] band = [(0, 0), (w, 0), (w, 17 * s), (180 * s, 60 * s), (0, 67 * s)];
            using (var path = PolyPath(band))
            {
                using (var b = new LinearGradientBrush(new RectangleF(0, 0, w, 68 * s), OptionsBand, OptionsBandEnd, LinearGradientMode.Horizontal)) d.FillPath(b, path);
                // (a few flat pieces that catch the light, as if it were folded)
                var st = d.Save(); d.SetClip(path, CombineMode.Intersect); float from = 300 * s, room = w - from;
                void Fold(float a, float b, float c, float e, float k) => Poly(d, ArtworkTheme.Fade(OptionsBandEnd, k), (from + room * a, 0), (from + room * b, 0), (from + room * c, 68 * s), (from + room * e, 68 * s));
                Fold(.06f, .34f, .02f, -.16f, .5f); Fold(.4f, .56f, .3f, .1f, .3f); Fold(.72f, 1.02f, 1.02f, .48f, .5f); d.Restore(st);
            }
            Poly(d, Color.Black, (0, 0), (391 * s, 0), (180 * s, 60 * s), (0, 112 * s));
            const float at = 97, mid = 31.5f; float px = 27 * s, first = WordWidth("Options", px), x = at * s + first + 13 * s, y = mid * s;
            PaintWord(d, "Options", at * s + first / 2, y, px, OptionsName);
            Poly(d, OptionsGrey, (x, y - 7.5f * s), (x + 14 * s, y), (x, y + 7.5f * s));
            // (with an edge of its own, as a long name ends on the purple)
            float left = x + 25 * s, wide = WordWidth(title, px); px *= Math.Min(1, (w - left - 20 * s) / Math.Max(1, wide));
            PaintWord(d, title, left + WordWidth(title, px) / 2, y, px, Color.White, 1);
        }), new RectangleF(0, 0, W, MathF.Ceiling(high)), 1);
        float hv = ArtworkTheme.Ease(Hov("nav:back", _hover == "nav:back"));
        Poly(g, ArtworkTheme.Mix(OptionsBack, Color.White, .22f * hv), (0, 0), (89 * s, 0), (59 * s, 70 * s), (0, 55 * s));
        var big = g.Save(); g.TranslateTransform(37 * s, 32 * s); g.ScaleTransform(1.45f, 1.45f); PaintBackArrow(g, 0, 0, OptionsArrow); g.Restore(big);
        AddHit("nav:back", 0, 0, 84 * s, 64 * s);
    }

    // A longer list opens as the game's Icon and Color do: a white window with its name on a purple bar, over the whole page in the shade.
    // Returns where its lines go.
    (float X, float Y, float W) OptionsList(Graphics g, int W, int H, Setting set, int idx, float wide, float high, float e, bool open)
    {
        float s = _s, head = 54 * s, foot = 14 * s, bottom = H - StatusH * s, r = 11 * s, px = 27 * s, name = WordWidth(set.Label, px);
        float w = Math.Min(Math.Max(Math.Max(wide, 520 * s), name + 72 * s), W - 80 * s), h = head + high + foot, x = MathF.Round((W - w) / 2), y = MathF.Round((bottom - h) / 2 + 24 * s + (1 - e) * 14 * s);
        using (var b = new SolidBrush(ArtworkTheme.Fade(Color.Black, .43f * _alpha))) g.FillRectangle(b, 0, 0, W, bottom);
        using (var p = ArtworkTheme.RoundRect(x, y, w, h, r)) using (var b = new SolidBrush(A(Color.White))) g.FillPath(b, p);
        var st = g.Save(); g.SetClip(new RectangleF(x, y, w, head), CombineMode.Intersect);
        using (var p = ArtworkTheme.RoundRect(x, y, w, head + 2 * r, r)) using (var b = new SolidBrush(A(OptionsTitleBar))) g.FillPath(b, p);
        g.Restore(st);
        PaintWord(g, set.Label, x + 32 * s + name / 2, y + head / 2, px, A(Color.White));
        if (open) AddHit($"set:{idx}", 0, 0, W, bottom);   // (a click beside the lines closes it)
        return (x + 12 * s, y + head + foot / 2, w - 24 * s);
    }
}
