// The fighters in the pictures of Play and its menus, once the player's own game has given them (Core/FighterArt.cs): who is
// in which and where. SceneImage (PlayScenes.cs) draws the paper behind them, and the launcher's mark where there are none.
// Drawn with Skia on every system: GDI+ has no quick way to draw a picture as a flat shadow.
using System.Drawing;
using OpenSmash.Core;
using SkiaSharp;
namespace OpenSmash.Visuals;

public sealed partial class ClassicSurface
{
    // A fighter in a picture. X, Y: where the upper body goes, from the picture's middle, in units of its shorter side.
    // Size: how large the figure is, in the same units (FighterPicture.Side, so that everyone's body has its size whatever the
    // pose; a whole figure is about twice as high). Turn: degrees. Flip: looks the other way.
    readonly record struct Cast(string Fighter, float X, float Y, float Size, float Turn = 0, bool Flip = false);

    // From the back to the front. A picture shows only when everyone in it is there.
    static readonly Dictionary<string, Cast[]> Casts = new()
    {
        ["vanilla"] = [new("samus", .27f, -.24f, .45f), new("fox", .33f, .16f, .37f), new("link", -.27f, -.06f, .50f), new("mario", .02f, -.18f, .45f), new("kirby", .27f, .3f, .22f), new("pikachu", -.1f, .27f, .29f)],
        ["mods"] = [new("cloud", -.24f, -.12f, .53f), new("inkling", .25f, -.02f, .45f), new("jack", .02f, .1f, .56f)],
        ["hdr"] = [new("captain", -.18f, -.1f, .59f), new("fox", .18f, .12f, .53f)],
        ["arena"] = [new("ike", .2f, -.14f, .62f), new("sonic", -.16f, .12f, .50f)],
    };

    /// <summary>everyone who is in a picture, by the game's name</summary>
    public static readonly string[] ArtFighters = Casts.Values.SelectMany(c => c).Select(c => c.Fighter).Distinct().ToArray();

    IReadOnlyDictionary<string, FighterPicture> _art = new Dictionary<string, FighterPicture>();
    int _artCount;   // (in the name of every kept picture with a scene in it, so that it is drawn again when the fighters arrive)

    /// <summary>the fighters' pictures, premultiplied, by the game's name; they are the page's from now on</summary>
    public void SetFighterArt(IReadOnlyDictionary<string, FighterPicture> art)
    {
        var old = _art;
        _art = art; _artCount++; _warm = "";
        foreach (var picture in old.Values) picture.Image.Dispose();
        InvalidateVisual();
    }

    Cast[]? CastOf(string menu) => Casts.TryGetValue(menu, out var cast) && cast.All(f => _art.ContainsKey(f.Fighter)) ? cast : null;

    void PaintFighters(SKCanvas to, Cast[] cast, Color c, float cx, float w, float h)
    {
        float cy = h * .5f, unit = Math.Min(w, h);
        // (a tall picture has room above and below: the figures grow into it and stand further apart)
        float big = unit * Math.Clamp(MathF.Sqrt(Math.Max(w, h) / unit), 1, 1.35f), wide = Math.Max(1, w / unit * .8f), high = Math.Max(1, h / unit * .8f);
        using var flat = SKColorFilter.CreateBlendMode(Graphics.C(ArtworkTheme.Mix(c, Color.FromArgb(255, 8, 4, 20), .8f)), SKBlendMode.SrcIn);
        using var plain = new SKPaint { IsAntialias = true };
        using var shadow = new SKPaint { IsAntialias = true, ColorFilter = flat };   // (hard, as under the mark)
        var smooth = new SKSamplingOptions(SKFilterMode.Linear, SKMipmapMode.Linear);
        foreach (var who in cast)
        {
            var art = _art[who.Fighter];
            using var image = SKImage.FromBitmap(art.Image);
            float k = who.Size * big / art.Side;
            foreach (var (off, paint) in new[] { (unit * .018f, shadow), (0f, plain) })
            {
                to.Save();
                to.Translate(cx + who.X * unit * wide + off, cy + who.Y * unit * high + off);
                to.RotateDegrees(who.Turn); to.Scale(who.Flip ? -k : k, k);
                to.DrawImage(image, -art.X, -art.Y + art.Side * .3f, smooth, paint);
                to.Restore();
            }
        }
    }
}
