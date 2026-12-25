// Modded's menu, after the game's Games & More: rows of tiles in one long shape that is cut out round the picture at the
// left and rounded at its right end, the main tile over two rows of two.
using System.Drawing;
namespace OpenSmash.Visuals;
public sealed partial class ClassicSurface
{
    static readonly Color ModdedPurple = Color.FromArgb(255, 118, 28, 248), ModdedNavy = Color.FromArgb(255, 36, 106, 224), ModdedSky = Color.FromArgb(255, 74, 172, 240);

    PlayMenu ModdedMenu(string together) => new("mods", "Modded", "Play with your mods on.", ModdedLine(),
    [
        new("play:mods", "Play", ModdedPlayHelp, true, !Taken, Tint: ModdedBlue),
        new("play:mods:room", "Private room", together, On: !Taken, Tint: ModdedPurple),
        new("play:mods:presets", "Presets", "Keep sets of mods and choose which one to play.", Tint: ModdedPurple),
        new("play:mods:list", "Your mods", "Turn mods on and off.", Tint: ModdedNavy),
        new("play:mods:get", "Browse mods", "Find new mods and install them.", Tint: ModdedNavy),
    ]);

    string ModdedPlayHelp => _presets.Find(_presets.Default) is { } used ? used.Mods.Count == 0 ? "This preset has no mods yet. It plays like Vanilla." : OpenSmash.Launcher.UiLocale.Format("Start the game with the preset \"{0}\".", used.Name)
        : NoModsYet ? "No mods yet. This plays like Vanilla." : "Start the game with your mods on.";

    bool ActivateModded(string id)
    {
        switch (id)
        {
            case "play:mods:list": OpenFromPlay("mods", id, "mods", () => Navigate("mods")); return true;   // (PlayReturn.cs)
            case "play:mods:get": OpenFromPlay("mods", id, "mods_browser", () => ActionRequested?.Invoke("act:browse")); return true;
            case "play:mods:presets": OpenFromPlay("mods", id, "presets", () => Navigate("presets")); return true;
            default: return false;
        }
    }

    // As in the game's Games & More, the right ends of all rows lie on one half circle, as high as the rows together.
    // The picture is a disc, the knob of the mark behind the menu; every tile keeps the same distance from it.
    static float ModdedPlace(float wide) => ModdedDiscX * Math.Min(1, 1.4f / wide);
    const float ModdedDiscX = 110, ModdedDiscY = 318, ModdedDiscR = 262;
    // `wide` is how much wider the window is than 16:9. On a wider one the disc stays a circle while its place moves to the right: no
    // further than where the rest of the mark would show beside it, and the logo in the middle of what is seen of it.
    static MenuLook ModdedLook(float wide) => new(n =>
    {
        const float gap = 14, away = ModdedDiscR + 36;
        float Left(float y) => ModdedDiscX + MathF.Sqrt(Math.Max(0, away * away - (y - ModdedDiscY) * (y - ModdedDiscY)));
        // (the round side from the bottom up)
        (float X, float Y)[] Round(float top, float bottom) => Enumerable.Range(0, 33).Select(i => bottom + (top - bottom) * i / 32).Select(y => (Left(y), y)).ToArray();
        (float X, float Y)[] First(float top, float bottom, float right) => [(right, top), (right, bottom), .. Round(top, bottom)];
        const float a = 64, b = 248, c = b + 26, d = c + 117, e = d + gap, f = e + 117, turn = (f - a) / 2, turnY = a + turn, turnX = 1240 - turn;
        // (the half circle's part between two heights, from the top down)
        (float X, float Y)[] End(float top, float bottom)
        {
            float from = MathF.Asin((top - turnY) / turn), to = MathF.Asin((bottom - turnY) / turn);
            return Enumerable.Range(0, 49).Select(i => from + (to - from) * i / 48).Select(q => (turnX + turn * MathF.Cos(q), turnY + turn * MathF.Sin(q))).ToArray();
        }
        return
        [
            [.. End(a, b), .. Round(a, b)],
            First(c, d, 826), [(826 + gap, c), .. End(c, d), (826 + gap, d)],
            First(e, f, 716), [(716 + gap, e), .. End(e, f), (716 + gap, f)],
        ];
    }, (41, 25), (ModdedPlace(wide), ModdedDiscY - ModdedDiscR), (41, 38), (ModdedPlace(wide), ModdedDiscY + ModdedDiscR), 0, new(0, 64, 384, 552), wide <= 1 ? .46f : .46f * (ModdedPlace(wide) + ModdedDiscR / wide) / (ModdedDiscX + ModdedDiscR), new(334, 552, 800, 60), .05f, ModdedSky, Big: .7f, Narrow: (w, from, to) =>
    {
        const float x = 40, gap = 14, lean = 16; float h = (to - from - 2 * gap - 10) / 3.5f, y2 = from + 1.5f * h + gap + 10, y3 = y2 + h + gap;
        return [new[] { (x + lean, from), (w - x + lean, from), (w - x, from + 1.5f * h), (x, from + 1.5f * h) },
            .. TileRow(2, x + lean, w - x + lean, (y2, y2), (y2 + h, y2 + h), lean, gap), .. TileRow(2, x + lean, w - x + lean, (y3, y3), (y3 + h, y3 + h), lean, gap)];
    });
}
