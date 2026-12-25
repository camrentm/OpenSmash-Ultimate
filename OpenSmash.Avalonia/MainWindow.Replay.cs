using OpenSmash.Core;
using OpenSmash.Core.Arena;

namespace OpenSmash;

// "Watch in the game" on a replay: OpenSmash's game started for that match alone (OpenSmash.Core/Arena/ReplayGame.cs). The starting
// screen stays until the fighters stand on the stage, which is when the game shows its window. The replay's page is there again after.
public sealed partial class MainWindow
{
    /// <summary>how long the way to the match may take: a first start prepares shaders for minutes</summary>
    static readonly TimeSpan ReplayPatience = TimeSpan.FromMinutes(5);

    async Task WatchInGame(string replay)
    {
        var p = RequireProject();
        if (Surface.GameRunning || Surface.RoomGameRunning || Surface.IsInstalling || Surface.ModsRunning || Surface.OperationRunning) return;
        if (_playPreflight || _checkingChanges || Surface.HasPrompt || ArenaInTheWay() || GameMissing(p)) return;
        using var stop = _startStop = new CancellationTokenSource();
        bool opened = false, late = false; DateTime started = DateTime.UtcNow;
        Surface.StartReplay = true; Surface.StartStopping = false; Surface.StartingGame = true;
        try
        {
            string no = await Task.Run(() => CompleteSave.GameRunning(p.Root) ? "open" : !ReplayGame.Knows(p.GameExecutable) ? "old" : !ReplayGame.HasSave(p.Root) ? "save" : "");
            stop.Token.ThrowIfCancellationRequested();
            if (no != "")
            {
                var (title, text) = no switch { "open" => ("The game is already open", "Close it first, then try again."), "old" => ("The game needs an update", "Update the game to watch replays in it."), _ => ("Play the game once first", "Replays in the game need a save.") };
                Surface.Alert(title, text); return;
            }
            var with = await Task.Run(() => ReplayGame.Prepare(p.Root, replay)); stop.Token.ThrowIfCancellationRequested();
            Surface.GameRunning = true; Surface.InvalidateVisual(); PresenceStop(); Surface.GivePads(); started = DateTime.UtcNow; string log = GameLog(p);
            using var waits = CancellationTokenSource.CreateLinkedTokenSource(stop.Token); waits.CancelAfter(ReplayPatience);
            try
            {
                int exit = await GameLaunch.Monitor(Commands.Play(p, false) with { Environment = with }, log, () => { opened = true; Surface.GameOpened(); _ = HideForGame(); }, cancellation: waits.Token, unseen: LooksForUnseen(p));
                if (_unseenEnded) exit = 0;
                RestoreAfterGame(exit, log, p.PathIn("build"), opened, started, again: false);
            }
            catch (OperationCanceledException) when (!stop.IsCancellationRequested) { late = true; }
            if (late) { ShowAfterGame(); Surface.Alert("The replay didn't start", "The game didn't get to the match. You can still watch it here."); }
        }
        catch (OperationCanceledException) when (stop.IsCancellationRequested) { ShowAfterGame(); }   // (Cancel)
        catch (NotSupportedException) { Surface.Alert("The replay didn't start", "The game can't set up this match. You can still watch it here."); }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or InvalidDataException or System.ComponentModel.Win32Exception or InvalidOperationException)
        {
            if (!_closed) Surface.ShowGameFailure(new("The replay didn't start", SmartAppControl.Blocked(error) ? SmartAppControl.Advice : FetchError(error.Message), ""), () => Surface.OpenOrSay(p.PathIn("build")), again: false);
            ShowAfterGame();
        }
        finally { Surface.GameRunning = false; StartEnded(); Surface.StartReplay = false; PresenceStart(); }
    }
}
