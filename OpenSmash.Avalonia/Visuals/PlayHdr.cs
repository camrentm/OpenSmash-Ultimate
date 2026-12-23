// HDR's menu, after the game's Spirits: one tall tile beside the picture, the others to its right, all sloped the same way.
using System.Drawing;
namespace OpenSmash.Visuals;
public sealed partial class ClassicSurface
{
    static MenuLook HdrLook => new(n =>
    {
        // the main tile; the others keep to its right side and to the slope of its top
        const float slope = -.063f, apart = 36, between = 26, top = 74, bottom = 492;
        var tiles = new List<(float X, float Y)[]> { new[] { (358f, 150f), (772, 124), (690, 536), (188, 568) } };
        float Left(float y) => 772 + apart - .2f * (y - 124);
        float Right(float y) => 1216 - .06f * (y - 48);
        (float X, float Y)[] Tile(float y, float h, float from = 0, float to = 1, float cut = 0)
        {   // (y is where its left side starts; from..to is its part of the row)
            (float X, float Y) At(float yy, float part, float off) { float l = Left(yy), r = Right(yy), x = l + (r - l) * part + off; return (x, yy + slope * (x - l)); }
            return [At(y, from, cut), At(y, to, to < 1 ? -cut : 0), At(y + h, to, to < 1 ? -cut : 0), At(y + h, from, cut)];
        }
        if (n == 2) tiles.Add(Tile(top, bottom - top));
        if (n < 3) return tiles;
        float low = 126, high = bottom - top - between - low;
        tiles.Add(Tile(top, high));
        for (int i = 0; i < n - 2; i++) tiles.Add(Tile(bottom - low, low, i / (n - 2f), (i + 1) / (n - 2f), i == 0 ? 0 : 13));
        return tiles;
    }, (36, 24.17f), (384, 0), (28.9f, 32.23f), (131, 616), 0, new(0, 0, 392, 616), .33f, new(728, 522, 488, 60), Shade: .3f, Lit: Color.FromArgb(255, 92, 190, 32), Pattern: "hdr", Dark: .73f, Big: .58f);
}
