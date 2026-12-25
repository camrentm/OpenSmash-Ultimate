// Keys that a player at a PC tries in any program. No page shows them; a controller has its own (PadMenu.cs).
using Avalonia.Input;
namespace OpenSmash.Visuals;
public sealed partial class ClassicSurface
{
    // F11 and Alt+Enter make the window as large as the screen and back, as F11 does in the game. (Alt+Enter was Enter before: on Play it
    // started the game.) Held down it does so once. A key that is being chosen for the keyboard's layout is not taken from it.
    bool _largeHeld; double _largeAt = -9;   // (a key let go over another window is never seen going up: after a moment it counts as let go)
    bool LargeKey(KeyEventArgs e)
    {
        if (_padKey || _keyMap?.Capturing != null || !(e.Key == Key.F11 && e.KeyModifiers == 0 || e.Key == Key.Enter && e.KeyModifiers == KeyModifiers.Alt)) return false;
        bool held = _largeHeld && Now - _largeAt < 1.5; (_largeHeld, _largeAt) = (true, Now);
        if (!held) ActionRequested?.Invoke("max");
        return true;
    }

    // Ctrl+F (Cmd+F) in Mods: into the search, as a click on it. (Letters typed there search too, but nobody knows that beforehand.)
    bool FindKey(KeyEventArgs e)
    {
        if (_padKey || _view != "mods" || !PadFindHere || e.Key != Key.F || (e.KeyModifiers & (KeyModifiers.Control | KeyModifiers.Meta)) == 0) return false;
        (_keys, _hover) = (true, ""); Activate("modfind"); return true;
    }

    // Home and End in the long lists: the first and the last of the mods, the presets, a preset's mods and the news.
    bool EndKey(Key key)
    {
        if (_padKey || key is not (Key.Home or Key.End) || IsInstaller || HasPrompt || _openDropdownKey != null) return false;
        bool end = key == Key.End; Key along = end ? Key.Down : Key.Up;
        switch (_view)
        {
            case "mods" when _modLines.Count > 0:
                int row = end ? _modLines.Count - 1 : 0; bool there = _modBar == "" && _sel == ModActionCount + row;
                if (_modBar == "" && _sel < ModActionCount) _modTile = _sel;   // (Up from the list goes back to it)
                (_keys, _hover, _modHover, _modBar, _modPart, _sel) = (true, "", "", "", "", ModActionCount + row); ModShowRow(row);
                if (there) Bump(along);
                return true;
            case "news" when !_newsOpen && _news.Count > 0:
                int post = end ? _news.Count - 1 : 0; (_keys, _hover) = (true, "");
                if (post == _newsSel) Bump(along); else SelectNews(post);
                return true;
            case "presets" when _presets.Find(_presetEdit) is { } p:
                bool mods = _presetFocus.StartsWith("ps:mod:"); int last = (mods ? PresetMods(p).Count : _presets.Presets.Count) - 1, to = end ? last : 0;
                if (last < 0) return false;
                string was = _presetFocus; (_keys, _hover, _presetHover) = (true, "", "");
                if (mods) (_presetModFirst, _presetFocus) = (RowInView(_presetModFirst, _presetModRows, to), "ps:mod:" + to);
                else { _presetFirst = RowInView(_presetFirst, _presetRows, to); PresetSelect(_presets.Presets[to].Id); _presetFocus = "ps:sel:" + _presetEdit; }
                if (_presetFocus == was) Bump(along);
                return true;
            default: return false;
        }
    }
}
