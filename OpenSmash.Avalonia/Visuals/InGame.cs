// The launcher's pages in the game's window. While a game runs that MainWindow.InGame.cs started, this window is hidden, and the same pages
// are painted for the game instead, which shows them over its picture (GamePages.cs, runtime/gpu_pages.c). The game says when it
// has shown a frame, and what was pressed, typed and pointed at; nothing runs while they are closed.
using System.Drawing;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.VisualTree;
using OpenSmash.Launcher;
namespace OpenSmash.Visuals;
public sealed partial class ClassicSurface
{
    /// <summary>the pages are open in the game's window</summary>
    public bool InGame { get; private set; }
    /// <summary>a game runs and is in the way of what changes it. Not from its own pages: what can't be done beside it is asked about there
    /// (MainWindow.InGame.cs)</summary>
    bool GameShut => GameRunning && !InGame;

    Func<IPadSource>? _gamePads; int _gameW, _gameH; double _gamePainted = -9; bool _cardBefore, _keyTaken, _shutBefore;
    internal double GamePaintTook;   // (ms, the last one: tests/desktop, and the log of a slow PC)

    // ---- open and closed

    /// <param name="by">what the game opened them with: 1 the main menu's button, 17 to 23, 27 and 28 one of the game's own buttons,
    /// a page each (Hub.cs RowPage), 24 to 26 the pages of its Options screen 29 and 30 the pages over a paused and a running match (OptionsPages.cs), and Esc for everything else</param>
    internal void OpenInGame(int w, int h, int by, Func<IPadSource> pads)
    {
        if (InGame || IsInstaller) return;
        // (its pictures lie on a card that draws nothing for a hidden window: here the processor paints them)
        _cardBefore = WindowFrame.OnCard; if (_cardBefore) WindowFrame.UseCard(false);
        GameButtons = Project?.ConfigFile("controllers.ini");   // (confirm and back as the game has them: PadMenu.cs)
        InGame = true; _overMatch = by == OptionsMatch; (_gameW, _gameH) = GameFits(w, h); _gamePainted = -9; _keyTaken = false;
        if (_scenes.Count > 0) DropPictures();   // (made for pages under the top bar, which begin elsewhere)
        (_shutBefore, _behindGame, _startOn, _startAt) = (_behindGame, false, false, -9);
        DropMenuPads(); _gamePads = pads; _keysHeld.Clear();
        _padFirst = by != 0 && _used != UsedLast.Pad; _menuScanAt = -1;
        if (by == 0 && _used == UsedLast.Mouse) _used = UsedLast.Keys;   // (Esc before anything was used here: the keys' signs, not none)   // (PadMenu.cs: Esc is a key, everything else may have been a controller)
        ReloadSettingsIfChanged(); AccountWants();
        // A button of the game's own row opens its page. Esc and the main menu's button open the menu of these pages, whatever was open last:
        // the same press always leads to the same place.
        _fromRow = false;
        if (OptionsEntry(by) is { Length: > 0 } options) OpenOptions(options); else if (!OpenRowPage(by)) OpenHub();
        _leaving?.Dispose(); _leaving = null;   // (what the launcher's window showed last has no place here)
        _keys = true; _hover = ""; _pressed = ""; _pointerAt = null;
        SizeForGame(); InvalidateVisual();
    }

    /// <summary>closed, by the player or because a match begins</summary>
    internal void CloseInGame()
    {
        if (!InGame) return;
        CommitEdit(); LeaveRemap() /* (or Controls went on reading the pads under the game) */; DropSliders(); _board = null; _openDropdownKey = null; _keysHeld.Clear(); _pressed = _hover = "";
        DropGameLevels();   // (GameValues.cs)
        GameButtons = null;
        InGame = _overMatch = _fromRow = false; DropMenuPads(); _gamePads = null; GameWants.Clear(); LeaveOptions();   // (OptionsPages.cs)
        StopAskEnds();   // (a question about the match goes with its page: MatchRows.cs)
        (_behindGame, _startOn, _startAt) = (_shutBefore, _shutBefore, -9);
        if (_cardBefore) WindowFrame.UseCard(true); if (_scenes.Count > 0) DropPictures();
        _frame?.Dispose(); _frame = null;
        if (_view == Hub) Navigate("play");   // (the launcher's window has the top bar in its place)
        InvalidateMeasure(); InvalidateVisual();
    }
    /// <summary>a new game</summary>
    internal void GameBegins() { GameWants.Clear(); _accountWaits = false; _gameBegan = DateTime.UtcNow; }

    /// <summary>Settings > Game > Open straight into the game (config/launcher.ini in_game): off until it is switched on</summary>
    internal bool InGameChosen
    {
        get => Project != null && Reading(() => IniValue(Project.ConfigFile("launcher.ini"), "opensmash", "in_game"), "") is "1" or "on";
        set
        {
            try { if (Project != null) SetIni(Project.ConfigFile("launcher.ini"), "opensmash", "in_game", value ? "1" : "0"); }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException) { Alert("Could not save", e.Message); }
        }
    }
    internal string PresetInUse => _presets.Default ?? "";

    /// <summary>the starting screen, shut: this window takes the place of a game that ends to start again.
    /// Without the top bar, as the game has none, until this window is hidden behind the next one or the start is over</summary>
    internal void CoverGame() { _behindGame = false; Covers = true; StartingGame = true; StartWaits = true; (_startOn, _startAt) = (true, -9); _startColor = PanelColor(HdrLaunch ? "hdr" : LaunchMode == "vanilla" ? "vanilla" : "mods"); }

    /// <summary>what was asked for ends the game: the question is gone at once, from the last picture that the game keeps as well, which
    /// shows the starting screen where another game follows</summary>
    internal void GameEnds(GamePages to, bool again)
    {
        DropQuestions(); if (!InGame) return;
        if (again) CoverGame();
        SizeForGame(); PaintInGame(to);
    }

    internal bool Covers;
    bool Covering => Covers && (StartingGame || _behindGame);
    bool _coverWas;
    void CoverSeen() { if (_coverWas == Covering) return; _coverWas = Covering; if (_scenes.Count > 0) DropPictures(); }   // (made for pages that begin elsewhere)

    // ---- painting

    // The page over a match that runs (entry 14) is painted beside a fight that needs the processor itself. Painted for every frame of the
    // game at 2560x1440 it took about 1.5 cores of a real PC while it was used. So it comes 30 times a second, no higher than
    // 1080 (the game makes the picture as large as its window), and what only breathes rests as soon as nothing more is pressed.
    bool _overMatch; const int MatchHigh = 1080; const double MatchPace = 1 / 30.0 - .005;   // (less than 1/30 by a part of a frame: one of the game's that comes a little early would else put the picture off to the next)
    (int W, int H) GameFits(int w, int h) => GamePages.Fits(w, h, _overMatch ? MatchHigh : GamePages.MostHigh);

    // The page is as large as the game's picture, not as the hidden window.
    void SizeForGame()
    {
        var size = new Avalonia.Size(_gameW, _gameH); if (Bounds.Size == size) return;
        _pixelScale = 1; Measure(size); Arrange(new Avalonia.Rect(size));
    }

    /// <summary>the game has shown a frame: time goes on here, and the next picture is made if there is something to show</summary>
    internal void FrameInGame(int w, int h, GamePages to)
    {
        if (!InGame) return;
        TakeGameValues(to);
        if (w > 0 && h > 0 && GameFits(w, h) is var fits && fits != (_gameW, _gameH)) { (_gameW, _gameH) = fits; InvalidateVisual(); }
        SizeForGame(); Tick(); PollMenuPads();
        if (!InGame) return;
        // (as in the window, Pace.cs. A picture painted here takes the processor from the game, so what only breathes comes half as often)
        double since = Now - _wokenAt, pace = StartingGame ? 0 : since < Full ? _overMatch ? MatchPace : 0 : _view == "replay" && _replayPlays ? 1 / 30.0 : _loadOn || Now - _movesAt < 1 || since < Living && !Plain && !_overMatch ? 1 / 20.0 : 2;
        if (Now - _gamePainted < pace) return;
        _gamePainted = Now; PaintInGame(to);
    }

    void PaintInGame(GamePages to)
    {
        int W = _gameW, H = _gameH; _pixelScale = 1; _s = (float)PageScale(W, H); _built = Project?.IsBuilt == true;
        if (_frame == null || _frame.PixelSize.Width != W || _frame.PixelSize.Height != H) { _frame?.Dispose(); _frame = new WindowFrame(new Avalonia.PixelSize(W, H)); }
        double from = _clock.Elapsed.TotalMilliseconds; Painted++; StopAskEnds();
        _frame.PaintFor(to.Picture, g => PadFile.InOneFrame(() => { PaintWindow(g, W, H); PaintTextBoxes(g); }), clear: !SeeThrough || _leaving != null);   // (SmashLook.cs PaintBackdropOnce)
        to.Show(W, H); StartMotions(); if (_entering) { _entering = false; StartEntranceClock(); AfterOpening(); }
        GamePaintTook = _clock.Elapsed.TotalMilliseconds - from;
    }

    // The few real text boxes are drawn by the window, and here there is none: what they say, in their place. (They are typed into on the
    // keyboard on the screen, which a real one types into as well.)
    void PaintTextBoxes(Graphics g)
    {
        if (HasPrompt && _presetAsk == "" || _board != null) return;
        foreach (var box in this.GetVisualChildren().OfType<TextBox>())
        {
            if (!box.IsVisible || box.Bounds.Width < 2) continue;
            string text = box.Text ?? ""; bool none = text == ""; if (none) text = box.PlaceholderText ?? ""; else if (box.PasswordChar != 0) text = new string(box.PasswordChar, text.Length);
            var font = FM((float)box.FontSize); float w = (float)box.Bounds.Width;
            ArtworkTheme.Label(g, none ? ArtworkTheme.FitText(g, text, font, 0, w) : Fit(g, text, font, w), font, A(none ? ArtworkTheme.Muted : ArtworkTheme.Text), (float)box.Bounds.X + 1, (float)box.Bounds.Y, (float)box.Bounds.Height);
        }
    }

    // ---- what the player does

    static readonly Dictionary<int, Key> GameKeys = MakeGameKeys();
    static Dictionary<int, Key> MakeGameKeys()
    {
        var keys = new Dictionary<int, Key> { [0x21] = Key.PageUp, [0x22] = Key.PageDown, [0x23] = Key.End, [0x24] = Key.Home, [0x2D] = Key.Insert, [0x2E] = Key.Delete };
        foreach (var key in Enum.GetValues<Key>()) if (KeyCode(key) is > 0 and var code) keys.TryAdd(code, key);
        return keys;
    }

    /// <param name="code">a Windows virtual-key code</param> <param name="held">1 Shift, 2 Ctrl, 4 Alt</param>
    internal void KeyInGame(int code, bool down, int held)
    {
        if (!InGame || !GameKeys.TryGetValue(code, out var key)) return;
        if (down) _padFirst = false;
        var with = (held & 1) != 0 ? KeyModifiers.Shift : 0; if ((held & 2) != 0) with |= KeyModifiers.Control; if ((held & 4) != 0) with |= KeyModifiers.Alt;
        var e = new KeyEventArgs { RoutedEvent = down ? KeyDownEvent : KeyUpEvent, Key = key, KeyModifiers = with, Source = this };
        if (down && !_keys && (HasPrompt || key is Key.Up or Key.Down or Key.Left or Key.Right)) _keys = true;   // (a question came by a key: Enter answers it at once)
        RaiseEvent(e); if (down) _keyTaken = e.Handled;
        InvalidateVisual();
    }
    internal void TextInGame(int point)
    {   // (a key that did something is no letter as well)
        if (!InGame || _keyTaken || !System.Text.Rune.TryCreate(point, out var letter)) return;
        RaiseEvent(new TextInputEventArgs { RoutedEvent = TextInputEvent, Text = letter.ToString(), Source = this });
    }

    /// <summary>the mouse, as in the window (ClassicSurface.cs OnPointer...): x and y from 0 to 1 over the picture</summary>
    internal void MouseInGame(double x, double y, int what)
    {
        if (!InGame) return;
        _padFirst = false;
        if (what == 6) { _hover = ""; _pointerAt = null; InvalidateVisual(); return; }
        float px = (float)(x * _gameW), py = (float)(y * _gameH); var p = new Avalonia.Point(px, py);
        switch (what)
        {
            case 0:
                _keys = false; _used = UsedLast.Mouse; _inputAt = Now; PointedAt(p, px, py); break;
            case 1:
                if (SkipOpening()) return;
                _pressed = HitAt(p); if (_pressed != "") _editRow = null;
                if (_pressed is "modscroll" or "setscroll") ScrollDetailsTo(py);
                if (_pressed.StartsWith("vol:")) DragLevel(px);
                DragStickSlider(_pressed, px); ReplayDrag(true); break;
            case 2:
                string hit = HitAt(p), pressed = _pressed; _pressed = ""; DropSliders();
                if (hit != "" && hit == pressed && !JustChanged(hit) && !AnsweredSo(hit)) Activate(hit); break;
            case 3: MouseBack(); return;
            case 4 or 5: Wheel(new(0, what == 4 ? 1 : -1), px); break;
        }
        InvalidateVisual();
    }

    // ---- the way back to the game

    /// <summary>what was changed here and counts once the game has started again (settings by their name, "mods")</summary>
    internal readonly HashSet<string> GameWants = [];
    // What the game takes over while it runs (runtime/gpu_menu.c LIVE_KEYS, and controllers.ini), and what is only the launcher's.
    static readonly HashSet<string> LiveSettings = ["window", "window_size", "width", "height", "pacing", "render_scale", "aspect", "hide_cursor", "overlay", "volume", "ui_language", AdvancedSwitch,
        "keyboard_player", "background", "menu_sounds", "online_delay" /* (read again all through an online match: hle_online_delay.c) */, "reports", "setup_reports", "telemetry", "in_game", "room_server", "room_nickname", "room_format", "room_password"];
    void GameNeeds(string key) { if (InGame && !LiveSettings.Contains(key)) GameWants.Add(key); }

    // Signing in or out on Profile is known to the launcher at once, but not always to the game (MainWindow.Account.cs AccountAndGame). It can
    // also come after the pages were closed, as the browser takes its time: then the next way back to the game asks.
    bool _accountWaits;
    internal void AccountNeedsGame(bool wants) { _accountWaits = wants && GameRunning; AccountWants(); }
    void AccountWants() { if (!InGame) return; if (_accountWaits) GameWants.Add("account"); else GameWants.Remove("account"); }

    // Back out of the pages: from the menu that leads to them all (Hub.cs). On every other page back leads there, or to the game where
    // its own row of buttons opened the page: that row is the menu then (Navigate).
    bool GameLeft(Key key)
    {
        if (!InGame || key != Key.Escape || HasPrompt || _board != null || _folders != null || StartingGame || !HubShown) return false;
        LeaveForGame(); return true;
    }
    /// <summary>back to the game; first asked whether it starts again, when something waits for that</summary>
    /// <param name="to">or on to a screen of the game's own (OptionsPages.cs)</param>
    internal void LeaveForGame(string to = "game:back")
    {
        if (!InGame) return;
        if (GameWants.Count == 0) { ActionRequested?.Invoke(to); return; }
        _keys = true;   // (in the game the question comes by a key or the pad: an answer is marked from the start)
        Choose("Restart the game?", "Some of your changes need a restart.", "Restart", "Later",
            () => ActionRequested?.Invoke("game:again"), () => { GameWants.Clear(); _accountWaits = false; ActionRequested?.Invoke(to); });
    }
}
