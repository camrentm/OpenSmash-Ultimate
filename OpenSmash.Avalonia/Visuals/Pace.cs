// How often the window is painted. While something happens, every frame of the screen; then what breathes and floats goes on a
// little and comes to rest; and at rest the launcher does next to nothing. Behind other windows it rests at once.
using Avalonia.Controls;
using Avalonia.Threading;
namespace OpenSmash.Visuals;
public sealed partial class ClassicSurface
{
    internal const double Full = 1.2, Living = 12;   // (seconds since the last thing happened)
    double _wokenAt, _paintedAt = -9; bool _resting; DispatcherTimer? _rest;
    internal int Painted;   // (tests/desktop/PaceChecks.cs)

    /// <summary>something has changed: it is painted, and what it sets moving is seen at the screen's own pace</summary>
    public new void InvalidateVisual() { _wokenAt = Now; base.InvalidateVisual(); if (_resting) { Rested(); NextFrame(); } }

    /// <summary>1 while what is selected breathes and pictures float, 0 once they rest</summary>
    float Life => FrozenTime != null ? 1 : Clamp01((float)(Living - (Now - _wokenAt)) / 1.5f);

    /// <summary>called while painting by what goes on by itself until its work is done (a bar that runs, a light over a job): it is
    /// not left standing when the rest of the page comes to rest</summary>
    void KeepsMoving() => _movesAt = Now;
    double _movesAt = -9;

    // Seconds between two frames: 0 is as fast as the screen.
    double Pace()
    {
        double since = Now - _wokenAt; bool front = TopLevel.GetTopLevel(this) is not Window w || w.IsActive;
        bool busy = _loadOn || Now - _movesAt < 1;
        if (StartingGame) return 0;
        if (GameRunning) return since < Full && front ? 0 : 10;   // (and nothing is painted behind the game: Tick)
        if (IsInstaller && (_running || _bootstrapBusy)) return SetupPace(since, front);   // (SetupMenu.cs)
        if (since < Full) return front ? 0 : 1 / 30.0;
        if (front && (busy || since < Living)) return 1 / 60.0;
        return busy ? .25 : front ? 2 : 10;
    }

    void NextFrame()
    {
        if (!_animating) return;
        double pace = Pace();
        if (pace > 0)
        {   // (a timer, not a frame of the screen: those would go on 60 to 165 times a second for nothing. And one that nothing is painted
            // in is followed by the next only 1/60 s later: skipping those until it was time gave 33 a second in place of 60)
            _resting = true;
            if (_rest == null) { _rest = new DispatcherTimer(); _rest.Tick += (_, _) => Waken(); }
            _rest.Interval = TimeSpan.FromSeconds(pace < .1 && OperatingSystem.IsWindows() ? pace - .005 : pace);   // (Windows' own timer goes in steps of 1/64 s, up from what is asked)
            _rest.Start(); return;
        }
        TopLevel.GetTopLevel(this)?.RequestAnimationFrame(_ => { if (!_animating) return; Tick(); NextFrame(); });
    }
    void Waken() { Rested(); if (!_animating) return; Tick(); NextFrame(); }
    void Rested() { _rest?.Stop(); _resting = false; }
}
