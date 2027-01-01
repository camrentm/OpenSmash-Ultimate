// Some of Settings' pages by themselves, under another name: Manage Install, which the game's main menu has a tile for, and what of the
// settings belongs to the player, behind two tiles on the Profile page while that is open in the game (ProfileArtwork.cs). They are
// Settings' own pages and rows, in the same column (SettingsColumn.cs): while a part is open they are the only ones in its list, as on the
// pages of the game's Options screen (OptionsPages.cs). In Settings itself every row stays where it was.
using System.Drawing;
namespace OpenSmash.Visuals;
public sealed partial class ClassicSurface
{
    string _part = "";                // (the one that is open, by its name; empty: none, and Settings has all its pages)
    const string ProfilePart = "Profile", SaveTab = "Save data", FilesTab = "Game files";

    // Each part's pages, in their order. One that Settings has is taken as it is there; the others are only here, with these rows.
    static readonly Dictionary<string, (string Page, string[] Rows)[]> Parts = new()
    {
        [ManageInstallGroup] = [("Update", []), ("DLC", []), ("Storage", []), (FilesTab, ["game_files", "preload_shaders"])],
        [ProfilePart] = [(SaveTab, ["complete_save", "unlock_fighters"]), ("Privacy", [])],
    };

    void OpenPart(string part, string page = "")
    {
        _settingsTab = 0; Navigate("settings");
        _tabsBeside = _settingsTabs; _part = part;
        _settingsTabs = [.. Parts[part].Select(p => p.Rows.Length > 0 ? new SettingTab { Name = p.Page, SettingKeys = p.Rows } : _tabsBeside.First(t => t.Name == p.Page))];
        // (from the Profile page straight to the rows, which its tile has named; from the game's menu to the list of pages)
        (_settingsTab, _settingsOpen, _sideColumn, _settingsScroll, _playWay) = (Math.Max(0, Array.FindIndex(_settingsTabs, t => t.Name == page)), SettingsSide, page == "", 0, null);
        _sel = SectionStart(_settingsTab);
    }

    // Settings has all its pages again, and is on the one that was open, where that is one of its own.
    void LeavePart()
    {
        if (_part == "") return;
        string at = _settingsTabs[Math.Clamp(_settingsTab, 0, _settingsTabs.Length - 1)].Name;
        (_part, _settingsTabs, _tabsBeside) = ("", _tabsBeside, []);
        (_settingsTab, _settingsOpen, _sideColumn, _settingsScroll, _openDropdownKey) = (Math.Max(0, Array.FindIndex(_settingsTabs, t => t.Name == at)), SettingsSide, true, 0, null);
        _sel = SectionStart(_settingsTab); ArenaSettingsUpdate();   // (it waited: ArenaSettingsArtwork.cs)
    }

    /// <summary>what stands in the band over Settings' pages</summary>
    internal string SettingsTitle => _part != "" ? _part : "Settings";

    // ---- the two tiles under the player's card

    const string SaveTile = "profile:save", PrivacyTile = "profile:privacy";
    string _profBack = "";            // (the tile that was opened: chosen again when one comes back)
    bool ActivatePart(string id)
    {
        if (id is not (SaveTile or PrivacyTile) || !InGame) return false;
        OpenPart(ProfilePart, id == SaveTile ? SaveTab : "Privacy"); _profBack = id;
        return true;
    }

    // In the launcher's window Settings is one key away. In the game nothing else on the page leads there.
    // (without accounts in this copy there is no card, and the two tiles are still there)
    void PaintPlayerCard(Graphics g, float x, float y, float w, float bottom)
    {
        if (!InGame) { PaintAccount(g, x, y, w, bottom); return; }
        float s = _s, gap = 14 * s, over = (Community.SignedIn ? 14 : 22) * s, h = (bottom - y < 460 * s ? 44 : 50) * s, half = (w - gap) / 2, px = TileSize(20 * s, half, SaveTab, "Privacy");
        if (HasCard) PaintAccount(g, x, y, w, bottom - h - over);   // (the frame round Sign in is a thick one)
        ProfileTile(g, SaveTile, SaveTab, "opt:drive", x, bottom - h, half, h, false, px, 0, 0, true);
        ProfileTile(g, PrivacyTile, "Privacy", "opt:privacy", x + half + gap, bottom - h, half, h, false, px, 0, 0, true);
    }
}
