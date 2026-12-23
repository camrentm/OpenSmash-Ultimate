// Modded's menu, after the game's Games & More: a long tile round the picture at the left, rounded at its end.
using System.Drawing;
namespace OpenSmash.Visuals;
public sealed partial class ClassicSurface
{
    static MenuLook ModdedLook => new(n =>
    {
        const float gap = 14;
        var tiles = new List<(float X, float Y)[]> { Rounded([(200, 74), (1190, 74), (1222, 300), (392, 300)], 0, 150, 0, 0) };
        if (n < 2) return tiles;
        var row = TileRow(n - 1, 410, 1222, (320, 320), (462, 462), 0, gap).ToArray();
        row[0][3].X -= 34;
        row[^1] = Rounded(row[^1], 0, 0, 110, 0);
        tiles.AddRange(row);
        return tiles;
    }, (41, 25), (110, 78), (41, 38), (110, 602), 0, new(0, 64, 384, 552), .46f, new(392, 486, 808, 60), Big: .7f);
}
