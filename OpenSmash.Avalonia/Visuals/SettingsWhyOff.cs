// A row of Settings that cannot be changed as things are is grey, and the arrows pass over it. With the mouse on it the help bar
// says why, in the words of the row it depends on.
using System.Drawing;
namespace OpenSmash.Visuals;
public sealed partial class ClassicSurface
{
    string WhyOff(Setting s)
    {
        if (s.Key.StartsWith("arena")) return "Close SSBU Arena's game first.";
        switch (s.Key)
        {
            case "window_size": return "Only in windowed mode.";
            case "game_files" or "preload_shaders":
                return Project?.IsBuilt != true ? "Set up the game first" : GameRunning ? "Close the game first." : "OpenSmash is busy: wait for it to finish.";
            case "unlock_fighters": return "Complete save already unlocks them.";
            case "name" or "net_ping" or "online_delay":
                return RoomMode ? "Not used in Yuzu rooms." : "Not used offline.";
            case "setup_reports": return "Only with crash reports on.";
            default: return "";
        }
    }

    // (nothing can be pressed there, so the pointer is on no hit of the page: it is looked for among the grey rows that were drawn)
    void OffRowPointedAt(IEnumerable<(Setting Row, RectangleF At)> off)
    {
        if (_keys || _pressed != "" || _hover != "" || _editRow != null || _openDropdownKey != null || _editingKey != null || HasPrompt || _pointerAt is not { } p) return;
        foreach (var (row, at) in off) if (at.Contains(p)) _help = OpenSmash.Launcher.UiLocale.Text(WhyOff(row));
    }
}
