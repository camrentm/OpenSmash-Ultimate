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
}
