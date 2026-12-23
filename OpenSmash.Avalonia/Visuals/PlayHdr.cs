// HDR's menu, after the game's Spirits: one tall tile, the others stacked beside it.
using System.Drawing;
namespace OpenSmash.Visuals;
public sealed partial class ClassicSurface
{
    static MenuLook HdrLook => new(n =>
    {
        const float gap = 14;
        var tiles = new List<(float X, float Y)[]> { new[] { (400f, 92f), (810, 72), (730, 512), (262, 512) } };
        for (int i = 0; i < n - 1; i++)
        {
            float h = (450 - gap * (n - 2)) / (n - 1), y = 62 + i * (h + gap);
            float Left(float at) => 832 - 80 * (at - 72) / 440;
            float Right(float at) => 1216 - 40 * (at - 62) / 450;
            tiles.Add([(Left(y), y), (Right(y), y), (Right(y + h), y + h), (Left(y + h), y + h)]);
        }
        return tiles;
    }, (36, 24.17f), (348, -10), (28.9f, 32.23f), (196, 640), 0, new(0, 0, 371, 616), .42f, new(262, 532, 938, 60), Big: .62f);
}
