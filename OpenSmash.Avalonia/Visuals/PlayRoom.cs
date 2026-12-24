// The private room, a menu under Vanilla's, Modded's and HDR's: two large panels, Host and Join, and behind Join the page where a
// friend's room code goes in. MainWindow.HostJoin.cs asks the host or the router and starts the game.
using System.Drawing;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Input.Platform;
using OpenSmash.Core;
namespace OpenSmash.Visuals;
public sealed partial class ClassicSurface
{
    // A menu's name says where it is: "vanilla", "vanilla/room", "vanilla/room/code".
    static string PanelOf(string menu) => menu.Split('/')[0];
    static string MenuAbove(string menu) => menu.LastIndexOf('/') is var at and > 0 ? menu[..at] : "";
    // The choice that opens a menu from the one above it, and the mark on it, which becomes the white behind the menu.
    static string WayInto(string menu) => menu.EndsWith("/code") ? "play:room:join" : PanelOf(menu) == "hdr" ? "hdr:room" : "play:" + PanelOf(menu) + ":room";
    static string MenuKind(string menu) => menu.EndsWith("/code") ? "join" : menu.EndsWith("/room") ? "room" : menu;

    PlayMenu? MenuOf(string id, PlayMenu[] menus)
    {
        if (menus.FirstOrDefault(m => m.Id == PanelOf(id)) is not { } panel) return null;
        if (id == panel.Id) return panel;
        bool on = !Taken && _roomAsking == null;
        if (id.EndsWith("/code"))
            return new(id, "Join", "", _roomAsking != null ? "Checking…" : _roomWrong ? "That is not a room code: it has 10 letters and digits, like XXXXX-XXXXX." : "",
            [
                new("play:room:code", "Room code", "Type or paste your friend's room code.", true, on),
                new("play:room:paste", "Paste code", "Type or paste your friend's room code.", On: on),
                new("play:room:go", "Join", "In the game: Local Wireless > Rooms List, then the host's room.", On: on),
            ]);
        return new(id, "Private room", "", _roomAsking != null ? "Checking…" : "The room code holds your internet address. Only share it with people you trust.",
        [
            new("play:room:host", "Host", "In the game: Local Wireless > Create a Room.", true, on),
            new("play:room:join", "Join", "Enter a friend's room code.", true, on),
        ], panel.Id == "mods" && _roomAsking == null ? "Everyone in the room needs the same mods." : "");
    }

    // Two buttons of the size of Vanilla's, one over the other, beside the logo in a head of the room's mark. The code's page is laid out alike, with its own mark whole.
    static MenuLook RoomLook => new(_ =>
        [[(168, 118), (708, 156), (702, 328), (138, 304)], [(136, 326), (700, 350), (680, 510), (112, 508)]],
        (13.5f, 17), (1022, 272), (35, 17), (1702, 240), 0, new(800, 40, 444, 464), .5f, new(66, 548, 770, 60), Big: .7f, Behind: "room");
    static MenuLook CodeLook => new(_ =>
        [[(158, 130), (836, 160), (826, 316), (134, 306)], [(132, 328), (470, 333), (452, 458), (114, 460)], [(496, 333), (824, 338), (814, 454), (478, 458)]],
        (23, 24), (1040, 292), (44, 24), (1181, 287), 0, default, 0, new(66, 548, 770, 60), Behind: "join");

    // ---- the code ----
    const int CodeLetters = 10;
    string _roomTyped = ""; bool _roomWrong; object? _roomAsking;
    bool CodeOpen => !IsInstaller && _view == "play" && _playOpen.EndsWith("/code");

    /// <summary>the way to play that the open room menu belongs to</summary>
    public string RoomPanel => PanelOf(_playOpen);
    public string RoomCode => _roomTyped.Length == CodeLetters ? _roomTyped[..5] + "-" + _roomTyped[5..] : _roomTyped;
    /// <summary>the menu waits for the host's or the router's answer; it can be left meanwhile, and RoomAsked is false from then on</summary>
    public object RoomAsk() { _roomAsking = new(); InvalidateVisual(); return _roomAsking; }
    public bool RoomAsked(object asked) => ReferenceEquals(asked, _roomAsking);
    public void RoomAskEnd(object asked) { if (RoomAsked(asked)) { _roomAsking = null; InvalidateVisual(); } }

    /// <summary>a question about the answer: "yes", "mid" or "no"</summary>
    public Task<string> RoomWarn(string title, string text, string yes, string mid = "")
    {
        var answer = new TaskCompletionSource<string>(TaskCreationOptions.RunContinuationsAsynchronously);
        _modal = new Prompt { Title = title, Body = text, Yes = yes, Mid = mid, No = "Back", OnYes = () => answer.TrySetResult("yes"), OnMid = () => answer.TrySetResult("mid"), OnNo = () => answer.TrySetResult("no") };
        UpdateNativeControls(); InvalidateVisual();
        return answer.Task;
    }

    /// <summary>opens the private room's menu under a panel's</summary>
    public void OpenRoomMenu(string panel) { if (!Busy) OpenPlayMenu(panel + "/room"); }

    void OpenRoomCode()
    {   // (with the code that was last joined)
        string kept = Project?.ConfigFile("join_code.txt") ?? "";
        try { _roomTyped = File.Exists(kept) ? CodeOnly(File.ReadAllText(kept)) : ""; } catch (Exception e) when (e is IOException or UnauthorizedAccessException) { _roomTyped = ""; }
        _roomWrong = false; OpenPlayMenu(PanelOf(_playOpen) + "/room/code");
        if (_roomTyped.Length == CodeLetters) _sel = 2;
    }

    static string CodeOnly(string text) => string.Concat(OpenSmash.Core.PrivatePlay.CleanCode(text).Where(char.IsAsciiLetterOrDigit).Take(CodeLetters));

    void RoomType(string text)
    {
        if (_roomAsking != null) return;
        string more = CodeOnly(text), now = _roomTyped;
        if (more == "") return;
        _roomTyped = CodeOnly(now.Length == CodeLetters ? now : now + more); _roomWrong = false; _hover = ""; _keys = true;
        if (_roomTyped == now) { _sel = 2; Bump(Key.Right); return; }
        _sel = _roomTyped.Length == CodeLetters ? 2 : 0;   // (a full code: on to Join)
        InvalidateVisual();
    }
    void RoomErase()
    {
        if (_roomAsking != null) return;
        if (_roomTyped == "") { Bump(Key.Left); return; }
        _roomTyped = _roomTyped[..^1]; _roomWrong = false; _hover = ""; _sel = 0; InvalidateVisual();
    }
    async void RoomPaste()
    {
        string copied = "";
        // (a clipboard that fails to answer must not end the launcher: this handler has no caller to catch it)
        try { if (TopLevel.GetTopLevel(this)?.Clipboard is { } clipboard) copied = CodeOnly(await clipboard.TryGetTextAsync() ?? ""); }
        catch (Exception) { }
        if (!CodeOpen || copied == "") return;
        _roomTyped = ""; RoomType(copied);
    }
    void RoomGo()
    {
        if (OnlineSettings.IsRoomCode(RoomCode)) { ActionRequested?.Invoke("room:join"); return; }
        _roomWrong = true; _hover = ""; _sel = 0; Bump(Key.Right); InvalidateVisual();
    }

    bool ActivateRoom(string id)
    {
        switch (id)
        {
            case "play:room:host": if (!Busy && _roomAsking == null) ActionRequested?.Invoke("room:host"); return true;
            case "play:room:join": if (_roomAsking == null) OpenRoomCode(); return true;
            case "play:room:code" when _padKey:   // (a controller has the keyboard on the screen: PadBoard.cs)
                if (!Busy && _roomAsking == null) OpenBoard("Room code", RoomCode, CodeLetters + 1, false, v => { _roomTyped = ""; _roomWrong = false; RoomType(v); }); return true;
            case "play:room:code":
            case "play:room:go": if (!Busy && _roomAsking == null) RoomGo(); return true;
            case "play:room:paste": RoomPaste(); return true;
            default: return false;
        }
    }

    // The ten places of the code on their tile, turned the way it is: the letters like the names of the menus, the next place framed.
    void PaintRoomCode(Graphics g, (float X, float Y)[] at, Color c, bool on)
    {
        float s = _s, w = (at[1].X - at[0].X + at[2].X - at[3].X) / 2, h = (at[3].Y - at[0].Y + at[2].Y - at[1].Y) / 2;
        var tile = new Perspective(w, h, new(at[0].X, at[0].Y), new(at[1].X, at[1].Y), new(at[2].X, at[2].Y), new(at[3].X, at[3].Y));
        float gap = w * .012f, dash = w * .05f, one = (w * .9f - 8 * gap - dash) / CodeLetters, high = Math.Min(h * .62f, one * 1.5f), y = (h - high) / 2, x = w * .05f;
        void Box(float l, float t, float r, float b, Color k)
        {   // (slanted like the tiles)
            float lean = high * .07f; (float X, float Y) P(float px, float py) => tile.At(px + lean * (1 - 2 * (py - y) / high), py) is var p ? (p.X, p.Y) : default;
            using var path = PolyPath([P(l, t), P(r, t), P(r, b), P(l, b)]); using var fill = new SolidBrush(A(k)); g.FillPath(fill, path);
        }
        for (int i = 0; i < CodeLetters; i++)
        {
            bool full = i < _roomTyped.Length, next = on && i == _roomTyped.Length; float k = 5 * s;
            if (next) Box(x - k, y - k, x + one + k, y + high + k, Color.FromArgb(255, 255, 244, 58));
            Box(x, y, x + one, y + high, next || !full ? Color.FromArgb(next ? 255 : 150, 12, 9, 6) : Color.FromArgb(215, 12, 9, 6));
            Box(x + one * .14f, y + high * .86f, x + one * .86f, y + high * .9f, full ? ArtworkTheme.Fade(Color.White, .35f) : ArtworkTheme.Mix(c, Color.White, .6f));
            if (full)
            {
                string letter = _roomTyped[i].ToString(); float px = high * .66f; var (_, nw, ntop, cap) = NamePath(letter); float q = px / 100; var f = FH(px);
                using var p = new GraphicsPath(); p.AddString(letter, f.FontFamily, (int)f.Style, px, new PointF(x + (one - nw * q) / 2, y + high * .46f - (ntop + cap / 2) * q), ArtworkTheme.Typo);
                p.Warp(tile); InkName(g, p, px, _roomWrong ? Color.FromArgb(255, 255, 190, 176) : Color.White, 1, Color.Transparent);
            }
            x += one + gap;
            if (i == CodeLetters / 2 - 1) { Box(x + dash * .12f - gap * .5f, y + high * .46f, x + dash * .88f - gap * .5f, y + high * .54f, ArtworkTheme.Mix(c, Color.White, .8f)); x += dash - gap; }
        }
    }
}
