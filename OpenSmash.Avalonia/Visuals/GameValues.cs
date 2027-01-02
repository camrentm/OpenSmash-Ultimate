// Rows of ours for values that are the game's own: the levels of its music, effects and voices, on Options > Display under the volume of
// everything, its brightness there in the place of the row that opens the game's own Brightness screen, its radar there too, and its menus' rumble on Options >
// Controls (OptionsPages.cs). They are in no file here. The game says what they are and takes
// a change at once, as from its own Options > Sound and Options > Controls (GamePages.cs GameValue, runtime/hle_game_values.c), so a level is
// heard while it is still held, and put back when it is not kept.
// Where the game doesn't say that one can be set there is no row for it, and for the brightness the row that opens the game's screen stays.
using OpenSmash.Launcher;
namespace OpenSmash.Visuals;
public sealed partial class ClassicSurface
{
    static readonly (string Key, string Label)[] GameLevels = [("game_music", "Music"), ("game_effects", "Effects"), ("game_voices", "Voices"), (GameRumble, "Menu Rumble"), (GameBrightness, "Brightness"), (GameRadar, "Radar")];   // (in the game's order: gpu_pages.h PAGES_VALUE_MUSIC)
    const string GameRumble = "game_rumble", GameBrightness = "game_brightness", GameRadar = "game_radar";   // (the rumble is 0 or 1, the radar 0 to 2, the others 0 to 100)
    static string GameLevelHelp(string key) => key switch { GameRumble => "The same switch as in the game's own controls.", GameBrightness => "The same level as on the game's own Brightness screen.", GameRadar => "The same as in Options > Smash. Shows in the next match.", _ => "The same level as in Options > Sound." };
    static Setting GameLevelRow((string Key, string Label) of) => of.Key switch
    {
        GameRumble => new Setting { Key = of.Key, Label = of.Label, Values = ["1", "0"], Labels = ["On", "Off"] },
        GameRadar => new Setting { Key = of.Key, Label = of.Label, Values = ["0", "1", "2"], Labels = ["None", "Small", "Big"] },
        _ => new Setting { Key = of.Key, Label = of.Label, Slider = true },
    };
    static int GameLevelOf(string? key) => Array.FindIndex(GameLevels, l => l.Key == key);

    readonly bool[] _gameCan = new bool[GameLevels.Length]; bool _gameTakesHeld, _netMatch;   // (_netMatch: MatchRows.cs)
    readonly (int Level, double At)[] _gameSent = [.. GameLevels.Select(_ => (0, -9.0))];   // (what the game was told last: what it says is old until it has taken it)
    (string Key, int Before, int Last)? _gameHeld;   // (the row that is held, its level before, and the one the game has been told since)

    /// <summary>what the game says of them, as the pages open and at each of its frames</summary>
    internal void TakeGameValues(GamePages from)
    {
        SettleGameLevel(); _gameTakesHeld = from.GameValueCount >= 5;
        string chosen = _options != "" && GetVisibleSettings() is var before && _sel >= 0 && _sel < before.Length ? before[_sel].Key : ""; bool rows = _netMatch != from.NetMatch;
        if (rows) { _netMatch = !_netMatch; InvalidateVisual(); }
        for (int i = 0; i < GameLevels.Length; i++)
        {
            string key = GameLevels[i].Key; int? now = from.GameValue(i);
            if (_gameCan[i] != now.HasValue) { _gameCan[i] = now.HasValue; rows = true; InvalidateVisual(); }
            if (now is not { } level || _levelHeld == key || _editRow == key || level != _gameSent[i].Level && Now - _gameSent[i].At is >= 0 and < 1) continue;
            string text = level.ToString(); if (_iniValues.GetValueOrDefault(key) == text) continue;
            _iniValues[key] = text; InvalidateVisual();
        }
        if (rows && chosen != "" && Array.FindIndex(GetVisibleSettings(), r => r.Key == chosen) is >= 0 and var at) _sel = at;   // (a row that came or went over it)
    }

    void SendGameLevel(string key, string value)
    {
        if (GameLevelOf(key) is not (>= 0 and var which) || !InGame || !_gameCan[which]) return;
        int level = int.Parse(value);
        if (_gameHeld is { } held && held.Key == key) _gameHeld = held with { Last = level };
        // (while the row is held the game sets it but does not write it into its save: runtime/gpu_pages.h PAGES_VALUE_HELD)
        bool only = _gameHeld?.Key == key && _gameTakesHeld;
        _gameSent[which] = (level, Now); ActionRequested?.Invoke($"game:value:{which}:{level + (only ? 0x100 : 0)}");
    }

    // A row that is no longer held and was not kept: B, a click elsewhere, the page closed by a match.
    void HoldGameLevel(string key, string value) { SettleGameLevel(); _gameHeld = GameLevelOf(key) >= 0 && int.TryParse(value, out int level) ? (key, level, level) : null; }
    void KeepGameLevel(string key, string value) { if (_gameHeld?.Key != key) return; bool told = _gameHeld.Value.Last != _gameHeld.Value.Before; _gameHeld = null; _iniValues[key] = value; if (told && _gameTakesHeld) SendGameLevel(key, value); }   // (kept: now it may go into the save)
    void SettleGameLevel(bool closing = false)
    {
        if (_gameHeld is not { } held || _editRow == held.Key && !closing) return;
        if (_editRow == held.Key) _editRow = null;
        _gameHeld = null; if (held.Last != held.Before) SendGameLevel(held.Key, held.Before.ToString());
    }
    void DropGameLevels() { SettleGameLevel(closing: true); Array.Clear(_gameCan); }
}
