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

    // The same five as in the game's own OpenSmash row, in its order (tools/menu_level.py ENTRIES). What the launcher's window has besides is elsewhere in the game:
    // replays on the Profile page, settings in the game's Options (OptionsPages.cs), a private room under each way to play and in Online > Smash.
    PlayMenu HubMenu() => new(Hub, "OpenSmash", "", "",
    [
        new("home:mods", "Mods", "Turn mods on and off, or find new ones.", Icon: "mark:mods", Tint: PageColor(ModsHome)),
        new("home:play", "Way to play", "Choose Vanilla, Modded or HDR.", Icon: "mark:play", Tint: HubRed),
        new("home:profile", "Profile", "See your profile and sign in.", Icon: "mark:person", Tint: PageColor("profile")),
        new("home:manage", ManageInstallGroup, PageHelp(ManageInstallGroup), Icon: "mark:opt:manage", Tint: PageColor("settings")),
        new("home:news", "News", "See what is new in OpenSmash.", Icon: "mark:news", Tint: PlayOrange),
    ]);

    bool ActivateHub(string id)
    {
        if (!id.StartsWith("home:") || !HubShown) return false;
        OpenEntryPage(id[5..]); _hubWas = id;
        _keys = true; _hover = "";
        return true;
    }
    void OpenEntryPage(string page)
    {
        _hubMenu = "";
        switch (page)
        {
            case "mods": OpenFromPlay(Hub, "home:mods", ModsHome, () => Navigate(ModsHome)); break;   // (PlayReturn.cs)
            case "play": OpenPlayPage(); break;
            case "profile": _profBack = ""; Navigate("profile"); break;
            case "manage": OpenPart(ManageInstallGroup); break;   // (SettingsParts.cs)
            case "news": Navigate("news"); break;
            // (these have no tile here, only buttons of the game's own: RowPage)
            case "replays": OpenFromPlay(Hub, "", "profile", () => { Navigate("profile"); Activate("comp:tab:replays"); _listFirst = _visit; }); break;
            case "pad": OpenFromPlay(Hub, "", "settings", () => Navigate("remap")); break;
            case "settings": (_settingsTab, _settingsScroll) = (0, 0); Navigate("settings"); break;   // (from its first page on, whatever Controls or an earlier visit left open)
            case "online":   // (the room of the way that is played now, without the flight through Play's panels)
                OpenPlayPage(); OpenRoomMenu(HdrLaunch ? "hdr" : LaunchMode); _hubMenu = _playOpen; _playOpenAt = Now - FlyIn; break;
        }
    }
    string _hubMenu = "";   // (the menu of Play that the game's Private room button opened: back from there leads to the game, not to the menu above it)

    // The tile that was chosen last, or the one that the page being left belongs to.
    string _hubWas = "";
    int HubAt => Math.Max(0, Array.FindIndex(HubMenu().Items, i => i.Id == _hubWas));
    void HubLeft(string view)
    {
        if (HubShown) _hubWas = MenuChoices.ElementAtOrDefault(_sel) ?? "";
        else if (view == Hub) _hubWas = PartOf(_view) switch { "mods" => "home:mods", "play" => "home:play", "profile" => "home:profile", "news" => "home:news", _ => _hubWas };   // (Settings' pages belong to more than one tile: the one that was opened)
    }
    /// <summary>from the game: on the tile that was chosen there last, whatever the launcher itself shows</summary>
    void OpenHub() { string was = _hubWas; Navigate(Hub); _hubWas = was; _sel = HubAt; }

    // The game's menus have buttons of their own for these entries, some in its OpenSmash row, others elsewhere. Such a page is the tile's, where there is one, but the menu is
    // not seen: back leads to the game, whose row is still there, and the menu stays on the tile that was chosen in it. The game counts from 1 and says 16 more. The numbers
    // between belong to its Options (OptionsPages.cs).
    bool _fromRow;   // (for as long as the pages stay open)
    static string RowPage(int by) => by switch { 17 => "replays", 18 => "mods", 19 => "pad", 20 => "settings", 21 => "online", 22 => "play", 23 => "news", 27 => "profile", 28 => "manage", _ => "" };
    bool OpenRowPage(int by)
    {
        if (RowPage(by) is not { Length: > 0 } page) return false;
        string tile = _hubWas; bool was = _choosing; _choosing = true;   // (the game's button was heard)
        try { Navigate(Hub); OpenEntryPage(page); } finally { _choosing = was; }
        _hubWas = tile; return _fromRow = true;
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

    // Two rows on one block in the middle of the picture, between the name's corner and the line at the bottom, turned a little as the Mods
    // menu's is: the two that are wanted most are the largest.
    static MenuLook HubLook => new(_ =>
    {
        const float x0 = -440, x1 = 440, y0 = -226, y1 = 10, y2 = 28, y3 = 218, gap = 18, turn = 4 * MathF.PI / 180;
        (float X, float Y) At(float x, float y) => (640 + x * MathF.Cos(turn) - y * MathF.Sin(turn), 328 + x * MathF.Sin(turn) + y * MathF.Cos(turn));
        IEnumerable<(float X, float Y)[]> Row(int n, float t, float b) { float w = (x1 - x0 - gap * (n - 1)) / n; for (int i = 0; i < n; i++) { float l = x0 + i * (w + gap); yield return [At(l, t), At(l + w, t), At(l + w, b), At(l, b)]; } }
        return [.. Row(2, y0, y1), .. Row(3, y2, y3)];
    }, default, default, default, default, 0, default, .5f, default, Pattern: "vanilla", Above: 2.6f, Floats: true);
}
