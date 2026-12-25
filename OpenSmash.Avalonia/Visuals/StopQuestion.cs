// Cancel under an install of HDR or SSBU Arena asks first, as the setup does. Its menu starts on Cancel, the one choice there, so
// confirm pressed twice (which starts the game anywhere else in Play) would end a download of many minutes.
using OpenSmash.Core.Arena;
namespace OpenSmash.Visuals;
public sealed partial class ClassicSurface
{
    Prompt? _stopAsk; Func<bool> _stopRuns = () => false;

    bool HdrCanStop => HdrJob != "" && HdrPercent >= 0 && !HdrStopping;
    bool ArenaInstalls => Arena.State.Kind == ArenaStateKind.Installing;

    // (a start of its game is stopped at once)
    void ArenaStop()
    {
        if (!ArenaInstalls) ActionRequested?.Invoke("arena:cancel");
        else AskStop(Arena.State.Operation == "update", "Nothing that finished is lost. You can go on later.", () => ArenaInstalls, () => ActionRequested?.Invoke("arena:cancel"));
    }

    void AskStop(bool update, string lost, Func<bool> runs, Action stop)
    {
        Confirm(update ? "Stop the update?" : "Stop the install?", lost, () => { if (runs()) stop(); }, "Stop", "Keep going");
        (_stopAsk, _stopRuns) = (_modal, runs);
    }

    // The job got to its end under the question: nothing is left to stop.
    void StopAskEnds()
    {
        if (_stopAsk == null) return;
        if (_modal != _stopAsk && _modal?.Under != _stopAsk) { _stopAsk = null; return; }   // (answered)
        if (_stopRuns()) return;
        if (_modal == _stopAsk) _modal = _stopAsk.Under; else _modal!.Under = _stopAsk.Under;
        _stopAsk = null; TellLate(); UpdateNativeControls();
    }
}
