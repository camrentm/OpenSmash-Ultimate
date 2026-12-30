// The menu behind the OpenSmash button on the game's main menu, and what stands above every page in the game's window, where there is no
// top bar (InGame.cs). It is a PlayMenu, laid out and painted as those behind Play's panels are (PlayArtwork.cs), and a page of its own
// like the Mods menu (ModsMenu.cs). Its tiles have the colours of the pages that they lead to.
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
            case "home:replays": OpenFromPlay(Hub, id, "profile", () => { Navigate("profile"); Activate("comp:tab:replays"); }); break;   // (PlayReturn.cs)
            case "home:mods": OpenFromPlay(Hub, id, ModsHome, () => Navigate(ModsHome)); break;
            case "home:pad": OpenFromPlay(Hub, id, "settings", () => Navigate("remap")); break;
            case "home:settings": Navigate("settings"); break;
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

    void PaintHub(Graphics g, int W, int H) => PaintMenuPage(g, HubMenu(), W, H);

    // Three rows on one block, turned a little as the Mods menu's is: the two that are wanted most are the largest.
    static MenuLook HubLook => new(_ =>
    {
        (float X, float Y)[] Tile(float l, float t, float r, float b) => [HomeAt(l, t), HomeAt(r, t), HomeAt(r, b), HomeAt(l, b)];
        const float x0 = 446, x1 = 1240, y0 = 58, y1 = 254, y2 = 272, y3 = 440, y4 = 458, y5 = 560, gap = 18;
        IEnumerable<(float X, float Y)[]> Row(int n, float t, float b) { float w = (x1 - x0 - gap * (n - 1)) / n; for (int i = 0; i < n; i++) yield return Tile(x0 + i * (w + gap), t, x0 + i * (w + gap) + w, b); }
        return [.. Row(2, y0, y1), .. Row(3, y2, y3), .. Row(2, y4, y5)];
    }, (36, 15), HomeAt(410, 168), (36, 47), HomeAt(410, 798), 0, new(0, 0, 470, 616), .42f, default, Shade: .3f, Pattern: "vanilla", Dark: .7f, Big: .62f, Behind: "mods:page");
}
