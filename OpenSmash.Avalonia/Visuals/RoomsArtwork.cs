// The optional yuzu-compatible room client (main's YuzuRoomPage/RoomButton/LauncherForm.Yuzu), Windows only:
// Settings > Online > Online mode's Yuzu room lists the room's rows (SettingsDefinitions.cs), and Play with it opens the
// "rooms" view, which connects and shows how it goes. tools/yuzu_client.ps1 prepares and starts the game.
// Text inputs are Avalonia TextBox overlays, like _username/_settingEdit; the rest is painted.
using System.Diagnostics;
using System.Drawing;
using System.Runtime.CompilerServices;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Threading;
using OpenSmash.Core;
using OpenSmash.Launcher;

[assembly: InternalsVisibleTo("OpenSmash.Tests")]

namespace OpenSmash.Visuals;

public sealed partial class ClassicSurface
{
    public static bool RoomsSupported => OperatingSystem.IsWindows();
    TextBox? _roomServer, _roomNick, _roomPassword;
    readonly Rect[] _roomRects = new Rect[3];
    double _roomFont = 16;
    readonly Queue<string> _roomRecent = new();
    string _roomProfile = "eden", _roomStatus = "Enter a room address, then connect when you are ready.";
    string? _roomConnError;
    bool _roomError, _roomBusy;
    Process? _roomGame;
    StreamReader? _roomLog;
    DispatcherTimer? _roomTimer;

    public bool RoomGameRunning => _roomGame is { HasExited: false };
    public bool RoomBusy => _roomBusy;
    public string RoomStatus => _roomStatus;
    internal string RoomProfile => _roomProfile;
    internal Process? RoomGame => _roomGame;
    internal TextBox RoomField(string name) { EnsureRooms(); return name switch { "server" => _roomServer!, "nickname" => _roomNick!, _ => _roomPassword! }; }

    void EnsureRooms()
    {
        if (_roomServer != null) return;
        TextBox Box(string name, string placeholder, int max, bool secret)
        {
            var box = new TextBox { Name = name, PlaceholderText = placeholder, MaxLength = max, IsVisible = false,
                PasswordChar = secret ? '\u2022' : default, FontFamily = _settingEdit.FontFamily,
                Background = Avalonia.Media.Brushes.Transparent, Foreground = Avalonia.Media.Brush.Parse(Hex(ArtworkTheme.Text)),
                BorderThickness = new Thickness(0), CornerRadius = new CornerRadius(0), Padding = new Thickness(1, 0), MinHeight = 0,
                VerticalContentAlignment = Avalonia.Layout.VerticalAlignment.Center };
            box.KeyDown += (_, e) =>
            {
                if (e.Key == Key.Enter) { _ = RoomLaunch(false); e.Handled = true; }
                else if (e.Key == Key.Escape) { Focus(); Navigate("settings"); e.Handled = true; }
            };
            box.GotFocus += (_, _) => InvalidateVisual(); box.LostFocus += (_, _) => InvalidateVisual();
            LogicalChildren.Add(box); VisualChildren.Add(box);
            return box;
        }
        _roomServer = Box("server", "room.example:24872", 255, false);
        _roomNick = Box("nickname", "", 20, false);
        _roomPassword = Box("password", "", 255, true);
        if (Project == null) return;
        try
        {
            var saved = YuzuRoomSettings.Load(Project.Root);
            _roomServer.Text = saved.Server; _roomNick.Text = saved.Nickname; _roomProfile = saved.Profile;
            if (_roomProfile is not ("eden" or "yuzu")) SetRoomStatus("The saved format is unsupported. Select a compatibility format below.", true);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or System.Text.Json.JsonException)
        { _roomNick.Text = "OpenSmash"; SetRoomStatus("Saved settings could not be read: " + e.Message, true); }
    }

    // Called from UpdateNativeControls and ArrangeOverride.
    void UpdateRoomControls()
    {
        if (_roomServer == null) return;
        bool on = !IsInstaller && _view == "rooms" && !HasPrompt, edit = !_roomBusy && !RoomGameRunning;
        foreach (var box in new[] { _roomServer, _roomNick!, _roomPassword! }) { box.IsVisible = on; box.IsEnabled = edit; }
    }
    void ArrangeRooms()
    {
        if (_roomServer == null) return;
        var boxes = new[] { _roomServer, _roomNick!, _roomPassword! };
        for (int i = 0; i < 3; i++) { boxes[i].FontSize = _roomFont; boxes[i].Measure(_roomRects[i].Size); boxes[i].Arrange(_roomRects[i]); }
    }

    void PaintRooms(Graphics g, int W, int H)
    {
        PaintSectionHead(g, "Yuzu room", sub: true);
        EnsureRooms();
        float s = _s, ox = Gutter * s, oy = ContentTop * s, pw = W - 2 * ox;
        float lw = pw / s * .57f, rx = lw + 28, rw = pw / s - rx;
        float X(float v) => ox + v * s; float Y(float v) => oy + v * s;
        void Text(string text, float x, float y, float w, float h, float size, Color color, bool bold = false, bool wrap = false)
        {
            if (wrap) ArtworkTheme.DrawWrapped(g, text, FB(size * s, bold), A(color), X(x), Y(y), w * s, h * s);
            else ArtworkTheme.DrawText(g, text, FB(size * s, bold), A(color), X(x), Y(y), w * s, h * s);
        }
        bool edit = !_roomBusy && !RoomGameRunning;
        void Field(int i, float x, float y, float w, TextBox box)
        {
            string id = "rooms:field:" + i;
            SettingsBox(g, X(x), Y(y), w * s, 44 * s, Hov(id, _hover == id), box.IsFocused || _keys && _hover == id);
            if (edit) AddHit(id, X(x), Y(y), w * s, 44 * s);
            var r = new Rect((X(x) + 14 * s) / _pixelScale, (Y(y) + 8 * s) / _pixelScale, Math.Max(1, (w - 28) * s / _pixelScale), 28 * s / _pixelScale);
            if (r != _roomRects[i] || Math.Abs(box.FontSize - 16 * s / _pixelScale) > .01) { _roomRects[i] = r; _roomFont = 16 * s / _pixelScale; Dispatcher.UIThread.Post(InvalidateArrange); }
        }
        void Button(string id, string label, float x, float y, float w, float h, bool primary, bool enabled, float size = 13.5f)
        {
            ArtworkTheme.ButtonAnimated(g, label, X(x), Y(y), w * s, h * s, s, primary, Hov(id, enabled && _hover == id), enabled, size * s, _alpha, press: Press(id));
            if (enabled) AddHit(id, X(x), Y(y), w * s, h * s);
        }
        Text("Room details", -2, 0, lw, 24, 17, ArtworkTheme.Text, true);
        Text("Server", 0, 28, lw, 24, 14, ArtworkTheme.Muted, false); Field(0, 0, 53, lw, _roomServer!);
        Text("Nickname", 0, 111, lw * .48f, 22, 14, ArtworkTheme.Muted, false);
        Text("Password (not saved)", lw * .48f + 8, 111, lw * .52f - 8, 22, 14, ArtworkTheme.Muted, false);
        Field(1, 0, 135, lw * .48f - 8, _roomNick!); Field(2, lw * .48f + 8, 135, lw * .52f - 8, _roomPassword!);
        Text("Compatibility", 0, 199, lw, 22, 14, ArtworkTheme.Muted, false);
        Button("rooms:eden", "Eden / compatible", 0, 227, lw * .51f - 5, 42, _roomProfile == "eden", edit);
        Button("rooms:legacy", "Historical Yuzu", lw * .51f + 5, 227, lw * .49f - 5, 42, _roomProfile == "yuzu", edit);
        Text("Eden is the default. Use Historical yuzu for older clients.", 0, 281, lw, 37, 13, ArtworkTheme.Muted, wrap: true);
        Button("rooms:connect", "Connect & play", 0, 333, lw * .48f, 50, true, edit, 14.5f);
        Button("rooms:check", "Check setup", lw * .48f + 12, 333, lw * .31f - 12, 50, false, edit);
        Button("rooms:save", "Save", lw * .79f + 12, 333, lw * .21f - 12, 50, false, edit);
        Text("Your server and nickname are remembered. Password stays private to this launch.", 0, 398, lw, 36, 12.5f, ArtworkTheme.Dim, wrap: true);

        ArtworkTheme.Card(g, X(rx), Y(0), rw * s, 407 * s, s, _alpha);
        Text(_roomError ? "Needs attention" : _roomBusy ? "Preparing" : RoomGameRunning ? "Game session" : "Ready to connect", rx + 22, 18, rw - 44, 24, 17, _roomError ? ArtworkTheme.Bad : ArtworkTheme.Text, true);
        Text(_roomStatus, rx + 22, 55, rw - 44, 93, 15, _roomError ? ArtworkTheme.Bad : ArtworkTheme.Muted, wrap: true);
        using (var line = new Pen(A(ArtworkTheme.Line), Math.Max(1, s))) g.DrawLine(line, X(rx + 22), Y(151), X(rx + rw - 22), Y(151));
        if (_roomRecent.Count == 0)
        {
            Text("1. Connect to the room", rx + 22, 178, rw - 44, 26, 14.5f, ArtworkTheme.Text, true);
            Text("Use the same server as your friends.", rx + 22, 208, rw - 44, 34, 13, ArtworkTheme.Muted, wrap: true);
            Text("2. Open local wireless", rx + 22, 253, rw - 44, 26, 14.5f, ArtworkTheme.Text, true);
            Text("Create a Room, or find a game in Rooms List.", rx + 22, 283, rw - 44, 44, 13, ArtworkTheme.Muted, wrap: true);
        }
        else
        {
            var lines = _roomRecent.TakeLast(9).ToArray();
            for (int i = 0; i < lines.Length; i++)
                ArtworkTheme.DrawText(g, lines[i], FM(11.5f * s), A(ArtworkTheme.Muted), X(rx + 22), Y(166 + i * 18), (rw - 44) * s, 18 * s, localize: false);
        }
        Button("rooms:log:connection", "Connection log", rx + 20, 351, (rw - 48) * .58f, 36, false, true);
        Button("rooms:log:setup", "Setup log", rx + 28 + (rw - 48) * .58f, 351, (rw - 48) * .42f, 36, false, true);
        Text("Use Local Wireless in-game. Current enabled mods apply; rollback and run-ahead are off.", rx + 4, 416, rw - 8, 35, 12.5f, ArtworkTheme.Dim, wrap: true);
    }

    bool RoomFieldFocused => _roomServer is { IsFocused: true } || _roomNick is { IsFocused: true } || _roomPassword is { IsFocused: true };
    // Up and Down leave the box that is typed in; the rest is as on every page of buttons (PadMenu.cs).
    bool HandleRoomsKey(Key key)
    {
        var boxes = new[] { _roomServer, _roomNick, _roomPassword }; int typing = Array.FindIndex(boxes, b => b is { IsFocused: true });
        if (typing < 0) return HandleFocusKey(key);
        if (key is not (Key.Up or Key.Down)) return false;
        _hover = "rooms:field:" + typing; _keys = true; Focus();
        return HandleFocusKey(key);
    }
    void EditRoomField(int i)
    {
        var box = new[] { _roomServer!, _roomNick!, _roomPassword! }[i];
        if (!_padKey) { box.Focus(); box.SelectAll(); return; }
        _boardBack = _hover;
        OpenBoard(new[] { "Server", "Nickname", "Password (not saved)" }[i], box.Text ?? "", box.MaxLength, i == 2, v => box.Text = v);
    }

    bool ActivateRooms(string id)
    {
        if (id == "nav:rooms")
        {
            if (RoomsSupported && Project != null && (!Busy || _roomBusy)) { EnsureRooms(); Navigate("rooms"); }
            return true;
        }
        if (!id.StartsWith("rooms:")) return false;
        bool edit = !_roomBusy && !RoomGameRunning;
        switch (id)
        {
            case "rooms:eden" when edit: _roomProfile = "eden"; break;
            case "rooms:legacy" when edit: _roomProfile = "yuzu"; break;
            case "rooms:field:0" or "rooms:field:1" or "rooms:field:2" when edit: EditRoomField(id[^1] - '0'); break;
            case "rooms:save" when edit: SaveRoom(); PullRoomFields(); break;
            case "rooms:connect": _ = RoomLaunch(false); break;
            case "rooms:check": _ = RoomLaunch(true); break;
            case "rooms:log:connection": OpenRoomLog("yuzu-client.log"); break;
            case "rooms:log:setup": OpenRoomLog("yuzu-ui-prepare.log"); break;
        }
        return true;
    }

    // Play with Online mode's Yuzu room: the rows checked, then the room page connects with them (and the row's password).
    public void PlayRoom()
    {
        if (Project == null || !RoomsSupported) return;
        CommitEdit(); if (!_settingsLoaded) LoadSettings();
        if (_roomBusy || RoomGameRunning) { Navigate("rooms"); return; }
        var room = RoomRowSettings();
        if (room.Validate(GetSetting("room_password")) is string error) { Alert("Check your room", error); return; }
        try { room.Save(Project.Root); }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { Alert("Could not save", e.Message); return; }
        PushRoomFields();
        Navigate("rooms");
        _ = RoomLaunch(false);
    }
    // The rows into the page's fields (when it is not connecting), and the page's back into the rows when it is left.
    void PushRoomFields()
    {
        EnsureRooms();
        if (_roomBusy || RoomGameRunning) return;
        _roomServer!.Text = GetSetting("room_server"); _roomNick!.Text = GetSetting("room_nickname"); _roomPassword!.Text = GetSetting("room_password");
        if (GetSetting("room_format") is "eden" or "yuzu") _roomProfile = GetSetting("room_format");
    }
    void PullRoomFields()
    {
        if (_roomServer == null || Project == null || !_settingsLoaded) return;
        _iniValues["room_password"] = _roomPassword!.Text ?? "";
        bool changed = false;
        foreach (var (key, value) in new[] { ("room_server", (_roomServer.Text ?? "").Trim()), ("room_nickname", _roomNick!.Text ?? ""), ("room_format", _roomProfile) })
            if (GetSetting(key) != value) { _iniValues[key] = value; _changedSettings.Add(key); changed = true; }
        if (changed) try { WriteSettingsFiles(); } catch (Exception e) when (e is IOException or UnauthorizedAccessException) { }
    }

    YuzuRoomSettings ReadRoomSettings() => new() { Server = (_roomServer?.Text ?? "").Trim(), Nickname = _roomNick?.Text ?? "", Profile = _roomProfile };
    void SetRoomStatus(string text, bool error) { _roomStatus = text; _roomError = error; InvalidateVisual(); }
    void SaveRoom()
    {
        if (Project == null) return;
        try { ReadRoomSettings().Save(Project.Root); SetRoomStatus("Settings saved. Password was not saved.", false); }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { SetRoomStatus(e.Message, true); }
    }
    void OpenRoomLog(string name)
    {
        if (Project == null) return;
        string path = Project.PathIn("build", name);
        if (!File.Exists(path)) { SetRoomStatus("No log yet. Run Check setup or Connect & play first.", false); return; }
        try { Commands.OpenPath(path); }
        catch (Exception e) when (e is System.ComponentModel.Win32Exception or InvalidOperationException) { SetRoomStatus(e.Message, true); }
    }
    void SetRoomBusy(bool busy) { _roomBusy = busy; UpdateRoomControls(); InvalidateVisual(); }

    internal async Task RoomLaunch(bool checkOnly)
    {
        if (_roomBusy || RoomGameRunning || Project == null) return;
        EnsureRooms();
        string repo = Project.Root, password = _roomPassword!.Text ?? "";
        var settings = ReadRoomSettings();
        if (settings.Validate(password) is string error) { SetRoomStatus(error, true); return; }
        _roomConnError = null; _roomRecent.Clear(); SetRoomBusy(true);
        SetRoomStatus(checkOnly ? "Checking setup and preparing plugins\u2026" : "Preparing game and client libraries\u2026", false);
        try
        {
            if (!checkOnly)
            {
                if (GameRunning) throw new IOException("Close the current game before starting a room session.");
                if (!ValidateSettingsForPlay()) throw new IOException("Game settings could not be saved.");
            }
            Directory.CreateDirectory(Path.Combine(repo, "build"));
            using var output = new StreamWriter(Path.Combine(repo, "build", "yuzu-ui-prepare.log"), false, new System.Text.UTF8Encoding(false)) { AutoFlush = true };
            var game = await YuzuRoomLaunch.RunAsync(settings.StartInfo(repo, password, checkOnly), line =>
            {
                lock (output) output.WriteLine(line);
                Dispatcher.UIThread.Post(() => { if (_roomRecent.Count >= 60) _roomRecent.Dequeue(); _roomRecent.Enqueue(line); InvalidateVisual(); });
            });
            if (checkOnly) SetRoomStatus("Setup is ready. No connection was made and room settings were not changed.", false);
            else
            {
                _roomGame?.Dispose(); _roomGame = game;   // (the password stays for this run: Settings > Online's Room password row)
                _roomLog?.Dispose(); _roomLog = null;
                if (game == null || game.HasExited) { _roomConnError = YuzuRoomLaunch.EarlyExitMessage(repo); SetRoomStatus(_roomConnError, true); return; }
                SetRoomStatus("Game started. Waiting for the room connection\u2026", false);
                _roomTimer ??= new DispatcherTimer(TimeSpan.FromMilliseconds(700), DispatcherPriority.Background, (_, _) => PollRoomGame());
                _roomTimer.Start(); PollRoomGame();
            }
        }
        catch (Exception e)
        {
            Dispatcher.UIThread.Post(() => { _roomRecent.Enqueue(e.Message); InvalidateVisual(); });
            string summary = e.Message.Split(new[] { '\r', '\n' }, StringSplitOptions.RemoveEmptyEntries).FirstOrDefault() ?? "Unknown error";
            SetRoomStatus("Could not start: " + (summary.Length > 160 ? summary[..160] + "\u2026" : summary), true);
        }
        finally { SetRoomBusy(false); }
    }
    void PollRoomGame()
    {
        if (Project == null) return;
        try
        {
            string path = Project.PathIn("build", "yuzu-client.log");
            if (_roomLog == null && File.Exists(path)) _roomLog = new StreamReader(new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete));
            // Limit each tick so a busy runtime cannot freeze the page.
            for (int i = 0; i < 250 && _roomLog != null; i++)
            {
                string? line = _roomLog.ReadLine(); if (line == null) break;
                if (YuzuRoomLaunch.ConnectionError(line) is string error) _roomConnError = error;
                if (YuzuRoomLaunch.RoomStatus(line) is string text) SetRoomStatus(text, _roomConnError != null);
            }
            if (!RoomGameRunning)
            {
                _roomTimer?.Stop(); _roomLog?.Dispose(); _roomLog = null;
                SetRoomStatus(_roomConnError ?? "Game closed. You can change settings and connect again. See the connection log if it exited unexpectedly.", _roomConnError != null);
                UpdateRoomControls();
            }
        }
        catch (IOException) { /* A running game may briefly hold or rotate its log. Try next tick. */ }
    }
}
