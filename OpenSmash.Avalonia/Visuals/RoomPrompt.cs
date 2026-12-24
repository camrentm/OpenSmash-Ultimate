// The private room's box (MainWindow.HostJoin.cs): Host a room at the top, under it the code of a friend's room and Join a room.
// It stays open while the host or the router is asked, and steps aside for a question about the answer.
using System.Drawing;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Input.Platform;
using Avalonia.Threading;
using OpenSmash.Core;
using OpenSmash.Launcher;
namespace OpenSmash.Visuals;
public sealed partial class ClassicSurface
{
    bool _roomAsk, _roomAskMods, _roomAskBusy, _roomAskWrong;
    TaskCompletionSource<(bool Host, string Code)?>? _roomAskChoice;
    TextBox? _roomCode;
    Rect _roomCodeRect;

    /// <summary>opens the box; RoomChoice says what is picked in it, and it is there until RoomAskClose</summary>
    public void RoomAskOpen(string code, bool withMods)
    {
        if (_roomCode == null)
        {
            _roomCode = new TextBox { MaxLength = 16, PlaceholderText = "XXXXX-XXXXX", IsVisible = false, FontFamily = new("avares://OpenSmash.Avalonia/Assets/MPLUS1p-Medium.ttf#M PLUS 1p"),
                Background = Avalonia.Media.Brushes.Transparent, BorderThickness = new Thickness(0), CornerRadius = new CornerRadius(0),
                Padding = new Thickness(1, 0), MinHeight = 0, VerticalContentAlignment = Avalonia.Layout.VerticalAlignment.Center };
            foreach (string state in new[] { "PointerOver", "Focused", "Disabled" })
            {
                _roomCode.Resources["TextControlBackground" + state] = Avalonia.Media.Brushes.Transparent;
                _roomCode.Resources["TextControlBorderBrush" + state] = Avalonia.Media.Brushes.Transparent;
            }
            _roomCode.Foreground = Avalonia.Media.Brush.Parse(Hex(ArtworkTheme.Text));
            _roomCode.PlaceholderForeground = Avalonia.Media.Brush.Parse("#9AA1AA");
            _roomCode.SelectionBrush = Avalonia.Media.Brush.Parse(Hex(PillYellow));
            _roomCode.TextChanged += (_, _) => { _roomAskWrong = false; InvalidateVisual(); };
            _roomCode.GotFocus += (_, _) => InvalidateVisual(); _roomCode.LostFocus += (_, _) => InvalidateVisual();
            LogicalChildren.Add(_roomCode); VisualChildren.Add(_roomCode);
        }
        _roomAsk = true; _roomAskMods = withMods; _roomAskBusy = _roomAskWrong = false; _hover = "";
        _roomCode.Text = code;
        UpdateNativeControls(); InvalidateVisual();
        if (code != "") Dispatcher.UIThread.Post(() => { if (_roomAsk) { _roomCode.Focus(); _roomCode.SelectAll(); } });
        else if (_keys) _hover = "proom:host";
    }

    /// <summary>host, or join by a code that reads as one; null once the box is closed</summary>
    public Task<(bool Host, string Code)?> RoomChoice()
    {
        if (!_roomAsk) return Task.FromResult<(bool, string)?>(null);
        _roomAskBusy = false; _roomAskChoice = new(TaskCreationOptions.RunContinuationsAsynchronously);
        UpdateNativeControls(); InvalidateVisual();
        return _roomAskChoice.Task;
    }
    public bool RoomAsking => _roomAsk;

    public void RoomAskClose()
    {
        if (!_roomAsk) return;
        _roomAsk = false; Focus();
        UpdateNativeControls(); InvalidateVisual();
        _roomAskChoice?.TrySetResult(null); _roomAskChoice = null;
    }

    /// <summary>a question over the box: "yes", "mid" or "no"</summary>
    public Task<string> RoomWarn(string title, string text, string yes, string mid = "")
    {
        var answer = new TaskCompletionSource<string>(TaskCreationOptions.RunContinuationsAsynchronously);
        void Done(string choice) { UpdateNativeControls(); answer.TrySetResult(choice); }
        _modal = new Prompt { Title = title, Body = text, Yes = yes, Mid = mid, No = "Back", OnYes = () => Done("yes"), OnMid = () => Done("mid"), OnNo = () => Done("no") };
        UpdateNativeControls(); InvalidateVisual();
        return answer.Task;
    }

    void RoomPick(bool host)
    {
        if (_roomAskBusy || _roomAskChoice == null) return;
        string code = OpenSmash.Core.PrivatePlay.CleanCode(_roomCode!.Text);
        if (!host && !OnlineSettings.IsRoomCode(code)) { _roomAskWrong = true; Sound(MenuSound.Bump); InvalidateVisual(); return; }
        _roomAskBusy = true; Focus();
        UpdateNativeControls(); InvalidateVisual();
        _roomAskChoice.TrySetResult((host, host ? _roomCode.Text ?? "" : code));
    }

    async void RoomPaste()
    {
        string copied = "";
        // (a clipboard that fails to answer must not end the launcher: this handler has no caller to catch it)
        try { if (TopLevel.GetTopLevel(this)?.Clipboard is { } clipboard) copied = OpenSmash.Core.PrivatePlay.CleanCode(await clipboard.TryGetTextAsync()); }
        catch (Exception) { }
        if (!_roomAsk || _roomAskBusy) return;
        if (copied != "") _roomCode!.Text = copied.Length > _roomCode.MaxLength ? copied[.._roomCode.MaxLength] : copied;
        _roomCode!.Focus(); _roomCode.CaretIndex = (_roomCode.Text ?? "").Length;
    }

    bool ActivateRoomAsk(string id)
    {
        if (!_roomAsk || id is "close" or "min" or "max") return false;
        if (id == "proom:host") RoomPick(true);
        else if (id == "proom:join") RoomPick(false);
        else if (id == "proom:paste") RoomPaste();
        else if (id == "proom:code") { if (_padKey) OpenBoard("Room code", _roomCode!.Text ?? "", _roomCode.MaxLength, false, v => _roomCode.Text = v); else _roomCode!.Focus(); }   // (PadBoard.cs)
        else if (id == "proom:cancel") RoomAskClose();
        return true;
    }

    void RoomAskKey(Key key)
    {
        bool typing = _roomCode!.IsFocused;
        if (key == Key.Escape) RoomAskClose();
        else if (key == Key.Enter) { if (typing) RoomPick(false); else if (_hover.StartsWith("proom:")) Activate(_hover); }
        else if (key is Key.Up or Key.Down || key is Key.Left or Key.Right && !typing)
        {
            var all = _hits.Where(h => h.Id.StartsWith("proom:") && h.Id != "proom:block").ToList();
            if (all.Count == 0) return;
            string from = typing ? "proom:code" : _hover; _keys = true;
            _hover = all.Any(h => h.Id == from) ? FocusStep(all, from, key) : all[0].Id;
            if (_hover == "proom:code" && !_padKey) _roomCode.Focus(); else if (typing) Focus();
        }
        InvalidateVisual();
    }

    // Called from UpdateNativeControls and ArrangeOverride.
    void UpdateRoomCode() { if (_roomCode != null) { _roomCode.IsVisible = _roomAsk && _modal == null && _board == null; _roomCode.IsEnabled = !_roomAskBusy; } }
    void ArrangeRoomCode() { if (_roomCode == null) return; _roomCode.Measure(_roomCodeRect.Size); _roomCode.Arrange(_roomCodeRect); }

    void PaintRoomAsk(Graphics g, int W, int H)
    {
        const string hostText = "The game copies a room code to give to friends. It holds your internet address, so only share it with people you trust.", hostWhere = "In the game: Local Wireless > Create a Room.",
            joinWhere = "In the game: Local Wireless > Rooms List, then the host's room.", wrong = "That is not a room code: it has 10 letters and digits, like XXXXX-XXXXX.";
        float s = _s, inner = Math.Min(780 * s, W - 40 * s) - 2 * AskPad * s, gap = 16 * s, px = 18 * s;
        float tile = Math.Min(inner * .42f, new[] { "Host a room", "Join a room" }.Max(t => ArtworkTheme.TextWidth(g, t, FB(px, true))) + 56 * s), left = inner - tile - gap - 8 * s;
        float Tall(string text, float size, float w) => g.MeasureString(UiLocale.Text(text), FB(size * s), (int)w).Height + 4 * s;
        string note = _roomAskWrong ? wrong : _roomAskBusy ? "Checking…" : joinWhere;
        float one = Tall(hostText, 17, left), two = Tall(hostWhere, 15, left), top = Math.Max(one + two + 6 * s, AskButton * s), foot = Math.Max(Tall(joinWhere, 15, inner), Tall(wrong, 15, inner));
        AddHit("proom:block", 0, 0, W, H);
        Ask(g, W, H, new("room", "Private room", _roomAskMods ? [("Everyone in the room needs the same mods.", 18)] : [], [new("proom:cancel", "Cancel")], 780, (top + foot + (AskButton + 78 + (_roomAskMods ? 8 : 0)) * s) / s, (d, x, y, w) =>
        {
            Color soft = ArtworkTheme.Mix(AskInk, Color.White, .3f);
            if (_roomAskMods) y += 8 * s;
            ArtworkTheme.DrawWrapped(d, hostText, FB(17 * s), A(AskInk), x - 2 * s, y, left + 4 * s, one);
            ArtworkTheme.DrawWrapped(d, hostWhere, FB(15 * s), A(soft), x - 2 * s, y + one + 6 * s, left + 4 * s, two);
            PaintAnswer(d, new("proom:host", "Host a room", true, !_roomAskBusy), x + w - tile, y + (top - AskButton * s) / 2, tile, AskButton * s, px);
            y += top + 28 * s;
            using (var b = new SolidBrush(A(Color.FromArgb(255, 205, 210, 216)))) d.FillRectangle(b, x, y, w, 2 * s);
            y += 30 * s;
            float bh = AskButton * s, paste = Math.Min(w * .24f, ArtworkTheme.TextWidth(d, "Paste code", FB(16 * s, true)) + 44 * s), field = w - tile - paste - 2 * gap;
            SettingsBox(d, x + 3 * s, y + 3 * s, field - 3 * s, bh - 6 * s, 0, _roomCode!.IsFocused || _keys && _hover == "proom:code", !_roomAskBusy);
            if (!_roomAskBusy) AddHit("proom:code", x, y, field, bh);
            PaintAnswer(d, new("proom:paste", "Paste code", false, !_roomAskBusy), x + field + gap, y, paste, bh, 16 * s);
            PaintAnswer(d, new("proom:join", "Join a room", true, !_roomAskBusy), x + w - tile, y, tile, bh, px);
            ArtworkTheme.DrawWrapped(d, note, FB(15 * s), A(_roomAskWrong ? Color.FromArgb(255, 196, 28, 40) : soft), x - 2 * s, y + bh + 14 * s, w + 4 * s, foot);
            var r = new Rect((x + 18 * s) / _pixelScale, (y + 11 * s) / _pixelScale, Math.Max(1, (field - 34 * s) / _pixelScale), (bh - 22 * s) / _pixelScale);
            double font = 20 * s / _pixelScale;
            if (r != _roomCodeRect || Math.Abs(_roomCode.FontSize - font) > .01)
            { _roomCodeRect = r; Dispatcher.UIThread.Post(() => { _roomCode.FontSize = font; InvalidateArrange(); }); }
        }, true));
    }
}
