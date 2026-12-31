// The menu behind the OpenSmash button on the game's main menu, and what stands above every page in the game's window, where there is no
// top bar (InGame.cs). It is a PlayMenu, laid out and painted as those behind Play's panels are (PlayArtwork.cs), and a page of its own
// like the Mods menu (ModsMenu.cs). Its tiles have the colours of the pages that they lead to, and only a dark plate behind them: the
// game's main menu, which it opens from, shows through and beside it, darkened.
using System.Drawing;
namespace OpenSmash.Visuals;
public sealed partial class ClassicSurface
{
    const string Hub = "hub";   // (the page's name and the menu's)
    static readonly Color HubRed = Color.FromArgb(255, 196, 34, 30);
    bool HubShown => _view == Hub && !IsInstaller;

    PlayMenu HubMenu() => new(Hub, "OpenSmash", "", "",
    [
        new("home:replays", "Replays", "Watch your matches again.", Icon: "mark:replays", Tint: PageColor("profile")),
        new("home:mods", "Mods", "Turn mods on and off, or find new ones.", Icon: "mark:mods", Tint: PageColor(ModsHome)),
        new("home:pad", "Controls", "Choose what each button does.", Icon: "mark:pad", Tint: PageColor("settings")),
        new("home:settings", "Settings", "Change the picture, sound, language and more.", Icon: "mark:gear", Tint: PageColor("settings")),
        new("home:online", "Online", "Host a private room or join a friend's.", Icon: "mark:room", Tint: ModdedBlue),
        new("home:play", "Way to play", "Choose Vanilla, Modded or HDR.", Icon: "mark:play", Tint: HubRed),
        new("home:news", "News", "See what is new in OpenSmash.", Icon: "mark:news", Tint: PlayOrange),
    ]);

    bool ActivateHub(string id)
    {
        if (!id.StartsWith("home:") || !HubShown) return false;
        _hubMenu = "";
        switch (id)
        {
            case "home:replays": OpenFromPlay(Hub, id, "profile", () => { Navigate("profile"); Activate("comp:tab:replays"); _listFirst = _visit; }); break;   // (PlayReturn.cs)
            case "home:mods": OpenFromPlay(Hub, id, ModsHome, () => Navigate(ModsHome)); break;
            case "home:pad": OpenFromPlay(Hub, id, "settings", () => Navigate("remap")); break;
            case "home:settings": (_settingsTab, _settingsScroll) = (0, 0); Navigate("settings"); break;   // (from its first page on, whatever Controls or an earlier visit left open)
            case "home:online":   // (the room of the way that is played now, without the flight through Play's panels)
                OpenPlayPage(); OpenRoomMenu(HdrLaunch ? "hdr" : LaunchMode); _hubMenu = _playOpen; _playOpenAt = Now - FlyIn; break;
            case "home:play": OpenPlayPage(); break;
            case "home:news": Navigate("news"); break;
        }
        _keys = true; _hover = "";
        return true;
    }
    string _hubMenu = "";   // (the menu of Play that Online opened: back from there leads here, not to the menu above it)

    // The tile that was chosen last, or the one that the page being left belongs to.
    string _hubWas = "";
    int HubAt => Math.Max(0, Array.FindIndex(HubMenu().Items, i => i.Id == _hubWas));
    void HubLeft(string view)
    {
        if (HubShown) _hubWas = MenuChoices.ElementAtOrDefault(_sel) ?? "";
        else if (view == Hub) _hubWas = PartOf(_view) switch
        {
            "mods" => "home:mods", "profile" => "home:replays", "news" => "home:news", "settings" => _playWay is { Menu: Hub, Choice: "home:pad" } ? "home:pad" : "home:settings",
            "play" => _playOpen != "" && _playOpen == _hubMenu ? "home:online" : "home:play", _ => _hubWas,
        };
    }
    /// <summary>from the game: on the tile that was chosen there last, whatever the launcher itself shows</summary>
    void OpenHub() { string was = _hubWas; Navigate(Hub); _hubWas = was; _sel = HubAt; }

    // The game's menus have buttons of their own for these entries, some in its OpenSmash row, others elsewhere. A page opened from there is the tile's, but the menu is not
    // seen: back leads to the game, whose row is still there. The game counts from 1 and says 16 more.
    const int RowFrom = 17;
    bool _fromRow;   // (for as long as the pages stay open)
    // Two of its tiles have no counterpart in the menu above: Profile and Manage install. The numbers between belong to the game's Options (OptionsPages.cs).
    const int RowProfile = 27, RowManage = 28;
    bool OpenRowPage(int by)
    {
        if (by is not (RowProfile or RowManage)) return false;
        bool was = _choosing; _choosing = true;   // (the game's button was heard)
        try { if (by == RowProfile) { _profBack = ""; Navigate("profile"); } else OpenPart(ManageInstallGroup); } finally { _choosing = was; }
        return _fromRow = true;
    }
    int RowEntry(int by) => by >= RowFrom && by < RowFrom + HubMenu().Items.Length ? by - RowFrom : -1;
    void OpenEntry(int entry)
    {
        OpenHub(); _sel = entry; bool was = _choosing; _choosing = true;   // (the game's button was heard)
        try { ActivateHub(HubMenu().Items[entry].Id); } finally { _choosing = was; }
        _fromRow = true;
    }

    // The game's own words end anywhere round the tiles. A dark plate from the top bar to the bottom one lies between the two, slanted as the tiles' sides
    // are, and the black over and under it covers the game's two lines of text whole: they are higher than the name's corner and the help bar.
    const float HubHead = 60, HubFoot = 78;
    void PaintHub(Graphics g, int W, int H)
    {
        float s = _s, head = HeaderH * s + HubHead * s, foot = H - HubFoot * s, lean = (foot - head) * MathF.Tan(4 * MathF.PI / 180) / 2, half = Math.Min(556 * W / 1280f, W / 2f - lean);
        Poly(g, Color.FromArgb(166, 0, 0, 0), (W / 2f - half + lean, head), (W / 2f + half + lean, head), (W / 2f + half - lean, foot), (W / 2f - half - lean, foot));
        void Bar(string name, float y, float h) => g.DrawImage(Drawn("hub" + name + ":" + s, W, h, (d, w, h) => { using (var b = new SolidBrush(Color.Black)) d.FillRectangle(b, 0, 0, w, h); Hatch(d, 0, 0, w, h, .07f); }), new RectangleF(0, MathF.Round(y), W, MathF.Ceiling(h)), 1);
        Bar("head", 0, head); Bar("foot", foot, H - foot);
        PaintMenuPage(g, HubMenu(), W, H);
    }

    // Three rows on one block in the middle of the picture, between the name's corner and the line at the bottom, turned a little as the Mods
    // menu's is: the two that are wanted most are the largest.
    static MenuLook HubLook => new(_ =>
    {
        const float x0 = -440, x1 = 440, y0 = -234, y1 = -54, y2 = -36, y3 = 124, y4 = 142, y5 = 234, gap = 18, turn = 4 * MathF.PI / 180;
        (float X, float Y) At(float x, float y) => (640 + x * MathF.Cos(turn) - y * MathF.Sin(turn), 328 + x * MathF.Sin(turn) + y * MathF.Cos(turn));
        IEnumerable<(float X, float Y)[]> Row(int n, float t, float b) { float w = (x1 - x0 - gap * (n - 1)) / n; for (int i = 0; i < n; i++) { float l = x0 + i * (w + gap); yield return [At(l, t), At(l + w, t), At(l + w, b), At(l, b)]; } }
        return [.. Row(2, y0, y1), .. Row(3, y2, y3), .. Row(2, y4, y5)];
    }, default, default, default, default, 0, default, .5f, default, Pattern: "vanilla", Above: 2.6f, Floats: true);
}
