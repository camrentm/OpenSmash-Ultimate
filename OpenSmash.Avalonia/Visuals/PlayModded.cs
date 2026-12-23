// Modded's menu, after the game's Games & More: rows of tiles in one long shape that is cut out round the picture at the
// left and rounded at its right end, the main tile over two rows of two.
using System.Drawing;
namespace OpenSmash.Visuals;
public sealed partial class ClassicSurface
{
    static readonly Color ModdedPurple = Color.FromArgb(255, 118, 28, 248), ModdedNavy = Color.FromArgb(255, 36, 106, 224), ModdedSky = Color.FromArgb(255, 74, 172, 240);

    PlayMenu ModdedMenu(string together) => new("mods", "Modded", "Play with your mods on.", ModdedLine(), ModdedLine(),
    [
        new("play:mods", "Play", "Start the game with your mods on.", true, !Busy, Tint: ModdedBlue),
        new("play:mods:room", "Private room", together, On: !Busy, Tint: ModdedPurple),
        new("play:mods:presets", "Presets", "Keep sets of mods and choose which one to play.", Tint: ModdedPurple),
        new("play:mods:list", "Your mods", "Turn mods on and off.", Tint: ModdedNavy),
        new("play:mods:get", "Browse mods", "Find new mods and install them.", Tint: ModdedNavy),
    ]);

    bool ActivateModded(string id)
    {
        switch (id)
        {
            case "play:mods:list": Navigate("mods"); return true;
            case "play:mods:get": ActionRequested?.Invoke("act:browse"); return true;
            case "play:mods:presets": Navigate("presets"); _presetsFromPlay = true; return true;
            default: return false;
        }
    }

    // The picture is a disc, the knob of the mark behind the menu; every tile keeps the same distance from it.
    const float ModdedDiscX = 110, ModdedDiscY = 318, ModdedDiscR = 262;
    static MenuLook ModdedLook => new(n =>
    {
        const float gap = 14, away = ModdedDiscR + 36;
        float Left(float y) => ModdedDiscX + MathF.Sqrt(Math.Max(0, away * away - (y - ModdedDiscY) * (y - ModdedDiscY)));
        // (the round side from the bottom up)
        (float X, float Y)[] Round(float top, float bottom) => Enumerable.Range(0, 13).Select(i => bottom + (top - bottom) * i / 12).Select(y => (Left(y), y)).ToArray();
        (float X, float Y)[] First(float top, float bottom, float right) => [(right, top), (right, bottom), .. Round(top, bottom)];
        const float a = 62, b = 254, c = b + gap, d = c + 120, e = d + gap, f = e + 120;
        return
        [
            [.. Rounded([(Left(a), a), (1206, a), (1240, b), (Left(b), b)], 0, 186)[..^1], .. Round(a, b)[..^1]],
            First(c, d, 826), [(826 + gap, c), (1240, c), (1230, d), (826 + gap, d)],
            First(e, f, 782), Rounded([(782 + gap, e), (1227, e), (1190, f), (782 + gap, f)], 0, 0, 112),
        ];
    }, (41, 25), (ModdedDiscX, ModdedDiscY - ModdedDiscR), (41, 38), (ModdedDiscX, ModdedDiscY + ModdedDiscR), 0, new(0, 64, 384, 552), .46f, new(334, 552, 800, 60), .05f, ModdedSky, Big: .7f, Narrow: (w, from, to) =>
    {
        const float x = 40, gap = 14, lean = 16; float h = (to - from - 2 * gap) / 3.5f, y2 = from + 1.5f * h + gap, y3 = y2 + h + gap;
        return [new[] { (x + lean, from), (w - x + lean, from), (w - x, from + 1.5f * h), (x, from + 1.5f * h) },
            .. TileRow(2, x + lean, w - x + lean, (y2, y2), (y2 + h, y2 + h), lean, gap), .. TileRow(2, x + lean, w - x + lean, (y3, y3), (y3 + h, y3 + h), lean, gap)];
    });
}
