using System.Diagnostics;
using System.Runtime.InteropServices;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Threading;
using OpenSmash.Core;

namespace OpenSmash;

// OpenSmash as one program: the launcher starts the game, stays behind it, and its pages open in the game's window (GamePages.cs carries
// them, Visuals/InGame.cs paints them). What can't be done beside a running game, such as an update, new mods or another way to play, ends
// the game first, with this window in its place, and starts it again where that is what was asked for.
//
// Settings > Game > Open straight into the game turns it on (launcher.ini in_game), and with it the launcher goes straight on to the game when
// it opens and closes when the game does. OPENSMASH_IN_GAME=1 or 0 chooses for one run. Off: a launcher and a game, as before.
public sealed partial class MainWindow
{
    static readonly string InGameAsked = Environment.GetEnvironmentVariable("OPENSMASH_IN_GAME") ?? "";
    /// <summary>(macOS: the game draws no pictures over itself there yet)</summary>
    bool OneProgram => !OperatingSystem.IsMacOS() && (InGameAsked != "" ? InGameAsked != "0" : _project != null && Surface.InGameChosen);

    GamePages? _pages; int _frameDue, _frameW, _frameH;
    string _afterGame = "", _playedAs = ""; bool _endAsked, _goingOn; int _left;   // (_goingOn: from the end of one game to the start of the next, the starting screen stays. _left: how many games were left for something)

    /// <summary>the way the game is played: starting it the same way again is only going back to it</summary>
    string PlayedAs() => Surface.LaunchMode + "|" + (Surface.LaunchMode == "mods" ? Surface.PresetInUse : "") + "|" + Surface.HdrLaunch + "|" + (Surface.PrivatePlay != null);

    // The main menu's OpenSmash button is made by the mods' step before a start (tools/mods.py menu_button), under the switch the game
    // opens the pages from it with. Whoever set that switch themselves keeps it.
    static readonly string? ShopAsked = Environment.GetEnvironmentVariable("SSBU_SHOP_MENU");
    static readonly string? LevelAsked = Environment.GetEnvironmentVariable("SSBU_MENU_LEVEL");
    void ShopButton()
    {
        if (string.IsNullOrEmpty(ShopAsked)) Environment.SetEnvironmentVariable("SSBU_SHOP_MENU", OneProgram ? "1" : null);
        // (the button's own row of the game's buttons, tools/menu_level.py: where it can't be made the button opens the pages as before)
        if (string.IsNullOrEmpty(LevelAsked)) Environment.SetEnvironmentVariable("SSBU_MENU_LEVEL", OneProgram ? "1" : null);
    }

    // Host and Join, also from their page in a running game, start the game anew, and that one goes to its room screen by itself with the
    // main menu's own places (runtime/hle_rooms.c, which has the same conditions).
    static readonly bool RoomsAsked = !(Environment.GetEnvironmentVariable("SSBU_ROOMS_GO") ?? "").StartsWith('0');
    bool RoomScreenComes() => RoomsAsked && (string.IsNullOrEmpty(LevelAsked) ? OneProgram : LevelAsked == "1");
    // (with the same switches the side bar and the room screen say Rooms, else Local Wireless: tools/mods.py menu_level_wanted)
    bool RoomsNamed() => (string.IsNullOrEmpty(ShopAsked) ? OneProgram : ShopAsked[0] == '1') && (string.IsNullOrEmpty(LevelAsked) ? OneProgram : LevelAsked[0] == '1' || LevelAsked == "plate");

    IReadOnlyDictionary<string, string>? WithPages(IReadOnlyDictionary<string, string>? environment)
    {
        PagesEnd(); (_afterGame, _endAsked, _playedAs) = ("", false, PlayedAs());
        if (!OneProgram || GamePages.Create() is not { } pages) return environment;
        _pages = pages; Surface.GameBegins();
        _ = Task.Run(() => pages.Listen(note => PageNote(pages, note)));
        return new Dictionary<string, string>(environment ?? new Dictionary<string, string>()) { ["SSBU_PAGES"] = pages.Name, ["SSBU_SHOP_MENU"] = "1" };
    }
    void PagesEnd() { Surface.CloseInGame(); _pages?.Dispose(); _pages = null; }

    // (on the pipe's thread) Frames come as fast as the game shows them: one that is still waiting for this window's thread stands for the next as well.
    void PageNote(GamePages pages, GamePages.Note note)
    {
        if (note.What == GamePages.Said.Frame) { (_frameW, _frameH) = (note.A, note.B); if (Interlocked.Exchange(ref _frameDue, 1) == 1) return; }
        Dispatcher.UIThread.Post(() =>
        {
            if (note.What == GamePages.Said.Frame) Volatile.Write(ref _frameDue, 0);
            if (_pages != pages || _closed) return;
            switch (note.What)
            {
                case GamePages.Said.Open: Surface.GameScreens = pages.GameScreens; Surface.TakeGameValues(pages); Surface.OpenInGame(note.A, note.B, note.C, pages.PadSource); break;
                case GamePages.Said.Closed: Surface.CloseInGame(); break;
                case GamePages.Said.Frame: Surface.FrameInGame(_frameW, _frameH, pages); break;
                case GamePages.Said.Key: Surface.KeyInGame(note.A, note.B != 0, note.C); break;
                case GamePages.Said.Char: Surface.TextInGame(note.A); break;
                case GamePages.Said.Mouse: Surface.MouseInGame(note.A / 65535.0, note.B / 65535.0, note.C); break;
            }
        }, note.What == GamePages.Said.Frame ? DispatcherPriority.Background : DispatcherPriority.Input);
    }

    // ---- what is pressed there

    // What is only looked at, or done beside the game. Everything else needs it closed.
    static bool BesideGame(string id) => id is "newsagain" or "newslink" or "project:ready" or "play:stop" or "settings:remap" or "settings:pads" or "mods:refresh" or "act:open" or "act:logs"
        or "act:setup" or "act:check" or "act:share" or "mods:set" or "mods:copycode" or "mods:export" or "mods:stop" or "shaders:why" or "update:check" or "update:report" or "storage:refresh" or "room:playing" or "room:over" or "room:copycode"
        or "replay:mode:off" or "hdr:page" or "hdr:room" or "hdr:about" or "hdr:details" or "hdr:cancel"
        or "arena:look" or "arena:board" or "arena:settings" or "arena:details" or "arena:logs" or "arena:rumble" or "arena:signin" or "arena:cancel" || id.StartsWith("community:") || id.StartsWith("modfolder:");
    // What Action does something for, and so can't do beside a game unless BesideGame lists it. Anything else that is pressed is the page's own.
    static readonly string[] ActionWords = ["arena:", "hdr:", "replay:", "room:", "act:", "mods:", "update:", "storage:", "dlc:", "settings:", "pick:", "clear:", "project:", "bootstrap:", "setup_", "shaders:", "community:", "modvariant:", "modfolder:"];
    static bool NeedsGameClosed(string id) => id == "play" || ActionWords.Any(id.StartsWith);
    static bool StartsAgain(string id) => id is "play" or "room:host" or "room:join" or "hdr:play" or "hdr:skip" || id.StartsWith("replay:game:");   // (a match played in the game: afterwards its page is there, in this window)

    /// <summary>said once in a run: a mod switched on in Vanilla would otherwise seem to do nothing</summary>
    bool _toldModded;
    void TellModded() { if (!Surface.ModWanted.On || _toldModded) return; _toldModded = true; Surface.TellAfter("Mods run in Modded", "Choose Modded under Way to play to use them."); }
    /// <summary>true: done here, or asked about first</summary>
    async Task<bool> ActionInGame(string id)
    {
        if (id.StartsWith("game:")) { GameAction(id); return true; }
        if (!Surface.InGame) return false;
        if (id == "mods:set") { await ModCommand("switch", [.. Surface.ModWanted.Names, Surface.ModWanted.On ? "on" : "off"]); if (Surface.LaunchMode == "mods") Surface.GameWants.Add("mods"); else TellModded(); return true; }   // (counts at the next start: tools/os_mods.py)
        if (id is "close" or "min" or "max") return true;   // (the game's window has its own)
        if (BesideGame(id)) return false;
        if (id == "play" && Surface.PrivatePlay == null && !Surface.HdrLaunch && _playedAs == PlayedAs() && Surface.GameWants.Count == 0) { GameAction("game:back"); return true; }
        if (!NeedsGameClosed(id)) return false;   // (a slider let go, a list scrolled: nothing of the launcher's own to do)
        if (StartsAgain(id)) Surface.Confirm("Restart the game?", "The game closes and opens again for this.", () => LeaveGameFor(id), "Restart", main: true);
        else Surface.Confirm("Close the game?", "This can't be done while the game is open.", () => LeaveGameFor(id), "Close game");
        return true;
    }

    void GameAction(string id)
    {
        switch (id)
        {
            case "game:back": _pages?.Send(GamePages.Order.Settings); _pages?.Send(GamePages.Order.Close); break;
            case "game:settings": _pages?.Send(GamePages.Order.Settings); break;
            case "game:again": LeaveGameFor(Surface.HdrLaunch && Surface.PrivatePlay == null ? "hdr:play" : "play"); break;
            case "game:quit": LeaveGameFor("close"); break;
            case "game:screen:1" or "game:screen:2" or "game:screen:3": _pages?.Send(GamePages.Order.Settings); _pages?.Send(GamePages.Order.GameScreen, id[^1] - '0'); break;   // (it closes the page itself)
            case var level when level.StartsWith("game:value:") && level.Split(':') is [_, _, var which, var to]: _pages?.Send(GamePages.Order.GameValue, int.Parse(which), int.Parse(to)); break;   // (GameValues.cs)
        }
    }

    /// <summary>the game ends, and what was asked for goes on once it has (AfterGame)</summary>
    void LeaveGameFor(string id)
    {
        if (_pages is not { } pages || _endAsked) return;
        (_afterGame, _endAsked, _goingOn) = (id, true, StartsAgain(id)); _left++;
        // (this window stands there before the game's goes: with its starting screen when it comes back at once)
        Surface.GameEnds(pages, _goingOn); Surface.CloseInGame(); if (id != "close") { if (StartsAgain(id)) Surface.CoverGame(); else Surface.InFrontOfGame(); TakeGamePlace(); ShowAfterGame(); }
        pages.Send(GamePages.Order.Quit);
        DispatcherTimer.RunOnce(() => { if (_pages == pages && _endAsked && !_closed) { (_afterGame, _endAsked, _goingOn) = ("", false, false); Surface.StartingGame = false; Surface.Alert("The game is still open", "Close it, then try again."); } }, TimeSpan.FromSeconds(20));
    }

    int _gamePid; (WindowState State, PixelPoint Place, double W, double H)? _ownPlace;
    /// <summary>this window goes where the game's is, as large, so that nothing jumps from one to the other (Windows; elsewhere it comes back where it was)</summary>
    void TakeGamePlace()
    {
        if (!OperatingSystem.IsWindows() || IsVisible || _ownPlace != null) return;
        IntPtr window = IntPtr.Zero;
        try { using var game = Process.GetProcessById(_gamePid); window = game.MainWindowHandle; } catch (Exception e) when (e is ArgumentException or InvalidOperationException or System.ComponentModel.Win32Exception) { }
        var corner = new PixelPoint(); if (window == IntPtr.Zero || !GetClientRect(window, out var inner) || !ClientToScreen(window, ref corner) || inner.Right < 320 || inner.Bottom < 180) return;
        _ownPlace = (_stateBefore ?? WindowState, _placeBefore, Width, Height);
        bool whole = Screens.All.Any(s => s.Bounds.X == corner.X && s.Bounds.Y == corner.Y && s.Bounds.Width == inner.Right && s.Bounds.Height == inner.Bottom);
        double scale = Screens.ScreenFromPoint(corner)?.Scaling ?? 1;
        // (a window's place is its frame's, and the frame's unseen edge lies left of the page: 9 points on the first real try. The page goes where the game's picture was)
        var mine = new PixelPoint(); var place = corner;
        if (!whole && TryGetPlatformHandle()?.Handle is { } handle && handle != IntPtr.Zero && ClientToScreen(handle, ref mine)) place = new PixelPoint(corner.X - (mine.X - Position.X), corner.Y - (mine.Y - Position.Y));
        (_stateBefore, _placeBefore) = (whole ? WindowState.FullScreen : WindowState.Normal, place);
        if (whole) Position = corner; else (Width, Height) = (inner.Right / scale, inner.Bottom / scale);
    }
    /// <summary>hidden behind the next game: the place it had of its own is its own again</summary>
    void Uncover()
    {
        if (_ownPlace is not { } own) return;
        _ownPlace = null; (Width, Height) = (own.W, own.H); (_stateBefore, _placeBefore) = (own.State, own.Place);
    }
    [DllImport("user32.dll", ExactSpelling = true)] [return: MarshalAs(UnmanagedType.Bool)] static extern bool ClientToScreen(IntPtr window, ref PixelPoint at);

    /// <summary>after a game: true when it ended for something that goes on now</summary>
    bool GameLeftFor(out string next) { next = _afterGame; _afterGame = ""; bool asked = _endAsked; _endAsked = false; PagesEnd(); return asked && next != ""; }

    async Task GoOnAfterGame(string next)
    {
        if (_closed) return;
        if (next == "close") { Close(); return; }
        // (this is there until the game that it started has ended. Where that one was left for the next in turn, the starting screen is the next one's)
        int mine = _left; try { await Action(next); } finally { if (mine == _left) _goingOn = false; }
        if (mine != _left) return;
        if (!_closed && _startStop == null && !_playPreflight && _playQueued == "" && !Surface.GameRunning) Surface.StartingGame = false;   // (it did not come to a start)
    }
}
