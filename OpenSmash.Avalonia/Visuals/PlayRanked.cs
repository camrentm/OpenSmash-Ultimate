// Ranked's menu, after the game's Vault: two large tiles, rounded at the page's corners, and a row under them.
using System.Drawing;
namespace OpenSmash.Visuals;
public sealed partial class ClassicSurface
{
    static MenuLook RankedLook => new(n =>
    {
        const float gap = 14;
        bool two = n > 1; float low = n > 2 ? 316 : 480, right = two ? 800 : 1200;
        var tiles = new List<(float X, float Y)[]> { Rounded([(330, 74), (right, 74), (right, low), (330, low)], 90, two ? 0 : 90) };
        if (two) tiles.Add(Rounded([(800 + gap, 74), (1200, 74), (1200, low), (800 + gap, low)], 0, 90));
        if (n > 2) tiles.AddRange(TileRow(n - 2, 330, 1200, (low + gap, low + gap), (480, 480), 0, gap));
        return tiles;
    }, (42.67f, 25), (300, 0), (40.83f, 36), (262, 600), 0, new(0, 0, 307, 616), .47f, new(330, 500, 870, 60), Big: .66f);
}
