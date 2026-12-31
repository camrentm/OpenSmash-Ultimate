// The three pages behind OpenSmash's own tiles on the game's Options screen: Display, Controllers and Connection. The game opens each by
// itself, and it stands there as the game's own Options > Smash or Options > Sound does: "Options" and the page's name in a black corner on
// the purple band, slanted rows in the middle, a tall black bar with one line under them, and nothing else of the launcher's. The rows,
// what they do and how they are held are Settings' own (DetailsArtwork.cs, SettingsKeyboard.cs, SettingsEdit.cs): while one of these pages
// is open it is the only one in Settings' list of pages. Controllers is Settings' Controls page (ControllerArtwork.cs).
// The colours and sizes were measured on pictures of those two screens of the game, 681 points high there and 720 units here.
using System.Drawing;
using OpenSmash.Launcher;
namespace OpenSmash.Visuals;
public sealed partial class ClassicSurface
{
    string _options = "";             // (the one that is open, by its name; empty: none, and Settings is as ever)
    SettingTab[] _tabsBeside = [];    // (Settings' own pages meanwhile)
    static readonly string[] OptionsPages = ["Display", "Controllers", "Connection"];
    /// <summary>the categories stand beside the rows. Not on these pages</summary>
    bool SideBySide => SettingsSide && _options == "";

    // The game says 24 to 26 for them (runtime/gpu_pages.h, PAGES_NOTE_OPEN), after the entries of its OpenSmash row (Hub.cs RowEntry).
    const int OptionsFrom = 24;
    static string OptionsEntry(int by) => by >= OptionsFrom && by < OptionsFrom + OptionsPages.Length ? OptionsPages[by - OptionsFrom] : "";

    const string AdvancedSwitch = "show_advanced";   // (display.ini's, which the Display page of the game's Esc menu has too: gpu_menu.c R_ADVANCED)
    static readonly (string Section, string[] Keys)[] DisplayRows =
    [
        ("Window", ["window", "window_size", "aspect"]), ("Picture", ["render_scale", "pacing"]), ("Interface", ["overlay", "hide_cursor", "volume"]),
        ("Advanced", ["renderer", "gpu", AdvancedSwitch]),   // (the switch last: always in its place, whatever it shows)
    ];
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
            _settingsTabs = [page switch
            {
                "Display" => new SettingTab { Name = page, SettingKeys = [.. DisplayRows.SelectMany(r => r.Keys)] },
                "Controllers" => new SettingTab { Name = "Controls", Label = page, SettingKeys = _settingsTabs.First(t => t.Name == "Controls").SettingKeys },
                _ => new SettingTab { Name = page, SettingKeys = SettingCatalog.Keys("Online", SettingLaunchers.Avalonia) },
            }];
            _settings.First(s => s.Key == AdvancedSwitch).Label = InWords("Show advanced settings", "Advanced settings");
            (_options, _settingsOpen, _sideColumn, _settingsScroll, _playWay) = (page, true, false, 0, null);
            var rows = GetVisibleSettings(); _sel = RowNear(rows, 0, rows.Length, 0);
            FollowPadPage();   // (ControllerArtwork.cs)
        }
        finally { _choosing = was; }
        _fromRow = true;   // (back leads to the game, whose Options screen is still there)
    }

    // Settings has its own pages again, on the category that the page's rows are in: Esc in the game opens it there the next time.
    void LeaveOptions()
    {
        if (_options == "") return;
        string at = _options switch { "Display" => "Display & Graphics", "Controllers" => "Controls", _ => "Online" };
        (_options, _settingsTabs, _tabsBeside) = ("", _tabsBeside, []);
        (_settingsTab, _settingsOpen, _sideColumn, _settingsScroll, _openDropdownKey) = (Math.Max(0, Array.FindIndex(_settingsTabs, t => t.Name == at)), SettingsSide, true, 0, null);
        _sel = SectionStart(_settingsTab); ArenaSettingsUpdate();   // (it waited: ArenaSettingsArtwork.cs)
    }

    bool AdvancedShown => _iniValues.GetValueOrDefault(AdvancedSwitch, "0") == "1";
    bool OptionsHides(string key) => _options == "Display" && key is "renderer" or "gpu" && !AdvancedShown;
    // The rows it shows come over the switch, which stays the chosen one.
    void AdvancedTurned()
    {
        if (_options == "" || Array.FindIndex(GetVisibleSettings(), s => s.Key == AdvancedSwitch) is not (>= 0 and var row)) return;
        _sel = row; _rowReveal = true;
    }

    string[] OptionsHeadings(string[] keys)
    {
        if (_options != "Display") return SettingCatalog.Headings(keys);
        string Of(string key) => DisplayRows.First(r => r.Keys.Contains(key)).Section is var s && s == "Picture" ? InWords(s, "Graphics") : s;
        return [.. keys.Select((k, i) => i == 0 || Of(k) != Of(keys[i - 1]) ? Of(k) : "")];
    }

    // What the row says, and after it that the game takes it at its next start, where that is so.
    string OptionsHelp(string key)
    {
        const string waits = "Applies after a restart."; string help = SettingHelp(key);
        return LiveSettings.Contains(key) || help == waits ? UiLocale.Text(help) : help == "" ? UiLocale.Text(waits) : UiLocale.Text(help) + " " + UiLocale.Text(waits);
    }

    /// <summary>what stands in the band (for the checks)</summary>
    internal string OptionsTitle => _options == "" ? "Settings" : "Options/" + TabLabel(_settingsTab);

    // ---- the look ----
    static readonly Color OptionsPage = Color.FromArgb(255, 242, 242, 242), OptionsSide = Color.FromArgb(255, 233, 233, 233),
        OptionsBand = Color.FromArgb(255, 104, 38, 188), OptionsBandEnd = Color.FromArgb(255, 137, 65, 228), OptionsName = Color.FromArgb(255, 192, 112, 248),
        OptionsBack = Color.FromArgb(255, 121, 21, 179), OptionsArrow = Color.FromArgb(255, 186, 112, 246), OptionsGrey = Color.FromArgb(255, 132, 132, 132);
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
}
