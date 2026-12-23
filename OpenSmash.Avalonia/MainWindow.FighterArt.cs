using Avalonia.Threading;
using OpenSmash.Core;
using OpenSmash.Visuals;

namespace OpenSmash;

// The fighters in the menus' pictures, from the player's own game (Core/FighterArt.cs): asked for once a project whose game
// is installed is open, in the background, and handed to the page all at once.
public sealed partial class MainWindow
{
    bool _artAsked;

    async Task FighterArtStart()
    {
        if (_artAsked || !_backgroundActions || _project is not { IsBuilt: true } project) return;
        _artAsked = true;
        var art = await Task.Run(() => FighterArt.Load(project, ClassicSurface.ArtFighters, CancellationToken.None));
        if (_closed || art.Count == 0) return;
        await Dispatcher.UIThread.InvokeAsync(() => Surface.SetFighterArt(art));
    }
}
