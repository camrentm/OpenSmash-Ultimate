// Rows of ours for values that are the game's own: the levels of its music, effects and voices, on Options > Display under the volume of
// everything (OptionsPages.cs). They are in no file here. The game says what they are and takes a change at once, as from its own Options >
// Sound (GamePages.cs GameValue, runtime/hle_game_values.c), so a level is heard while it is still held, and put back when it is not kept.
// Where the game doesn't say that one can be set there is no row for it.
using OpenSmash.Launcher;
namespace OpenSmash.Visuals;
public sealed partial class ClassicSurface
{
    static readonly (string Key, string Label)[] GameLevels = [("game_music", "Music"), ("game_effects", "Effects"), ("game_voices", "Voices")];   // (in the game's order: gpu_pages.h PAGES_VALUE_MUSIC)
    const string GameLevelHelp = "The same level as in Options > Sound.";
    static int GameLevelOf(string? key) => Array.FindIndex(GameLevels, l => l.Key == key);

    readonly bool[] _gameCan = new bool[GameLevels.Length];
    readonly (int Level, double At)[] _gameSent = [.. GameLevels.Select(_ => (0, -9.0))];   // (what the game was told last: what it says is old until it has taken it)
    (string Key, int Before, int Last)? _gameHeld;   // (the row that is held, its level before, and the one the game has been told since)

    /// <summary>what the game says of them, as the pages open and at each of its frames</summary>
    internal void TakeGameValues(GamePages from)
    {
        SettleGameLevel();
        string chosen = _options != "" && GetVisibleSettings() is var before && _sel >= 0 && _sel < before.Length ? before[_sel].Key : ""; bool rows = false;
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
        _gameSent[which] = (level, Now); ActionRequested?.Invoke($"game:value:{which}:{level}");
    }

    // A row that is no longer held and was not kept: B, a click elsewhere, the page closed by a match.
    void HoldGameLevel(string key, string value) { SettleGameLevel(); _gameHeld = GameLevelOf(key) >= 0 && int.TryParse(value, out int level) ? (key, level, level) : null; }
    void KeepGameLevel(string key, string value) { if (_gameHeld?.Key != key) return; _gameHeld = null; _iniValues[key] = value; }
    void SettleGameLevel(bool closing = false)
    {
        if (_gameHeld is not { } held || _editRow == held.Key && !closing) return;
        if (_editRow == held.Key) _editRow = null;
        _gameHeld = null; if (held.Last != held.Before) SendGameLevel(held.Key, held.Before.ToString());
    }
    void DropGameLevels() { SettleGameLevel(closing: true); Array.Clear(_gameCan); }
}
