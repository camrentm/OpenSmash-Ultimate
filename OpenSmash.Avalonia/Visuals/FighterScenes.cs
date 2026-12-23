// The pictures of the menus with fighters in them, once the player's own game has given them (Core/FighterArt.cs): who is in
// which, where, and how they are put together. Without them, or for a mark that has no cast, SceneImage (PlayScenes.cs)
// draws its own picture. Drawn with Skia on every system, for the soft shadows between the figures.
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
        ["room"] = [new("mario", -.25f, .04f, .53f), new("sonic", .27f, .04f, .53f, 0, true)],
        ["pad"] = [new("robot", 0, 0, .65f)],
        ["list"] = [new("inkling", 0, 0, .68f)],
        ["get"] = [new("kirby", 0, .08f, .59f)],
        ["about"] = [new("palutena", 0, -.02f, .74f)],
        ["board"] = [new("ike", 0, 0, .78f)],
        ["screen"] = [new("ness", 0, .02f, .65f)],
        ["person"] = [new("miifighter", 0, .02f, .68f)],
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

    Bitmap? FighterScene(string mark, Color c, float w, float h, float middle)
    {
        if (!Casts.TryGetValue(mark, out var cast) || !cast.All(f => _art.ContainsKey(f.Fighter))) return null;
        return Drawn("fighters:" + _artCount + mark + c.ToArgb() + middle, w, h, (g, w, h) => PaintFighters(g.Canvas, mark, cast, c, w, h, middle));
    }

    void PaintFighters(SKCanvas to, string mark, Cast[] cast, Color c, float w, float h, float middle)
    {
        float cx = w * middle, cy = h * .5f, far = MathF.Sqrt(w * w + h * h), unit = Math.Min(w, h);
        // (a tall picture has room above and below: the figures grow into it)
        float big = unit * Math.Clamp(MathF.Sqrt(Math.Max(w, h) / unit), 1, 1.35f);
        bool two = mark == "room";
        SKColor K(Color k, float a = 1) => Graphics.C(ArtworkTheme.Fade(k, a));
        Color light = Lit(c), deep = ArtworkTheme.Mix(c, Color.Black, .62f);
        to.Clear(K(deep));
        void Ball(float x, float y, float r, Color k, float strength)
        {
            using var shade = SKShader.CreateRadialGradient(new(x, y), r, [K(k, strength), K(k, strength * .35f), K(k, 0)], [0, .45f, 1], SKShaderTileMode.Clamp);
            using var p = new SKPaint { Shader = shade, IsAntialias = true, IsDither = true };
            to.DrawCircle(x, y, r, p);
        }
        if (two)
        {   // (a side each: red and blue, met in the middle)
            Ball(w * .05f, h * .5f, far * .75f, Color.FromArgb(255, 236, 48, 32), 1);
            Ball(w * .95f, h * .5f, far * .75f, Color.FromArgb(255, 36, 108, 240), 1);
        }
        else Ball(cx, cy, far * .75f, light, 1);
        var rnd = new Random(mark.Sum(k => k) + 5);
        float R(float a, float b) => a + (b - a) * (float)rnd.NextDouble();
        for (int i = 0; i < 26; i++)
        {   // (light from behind them)
            float a = i * 6.283f / 26 + R(-.09f, .09f), half = R(.012f, .06f);
            using var ray = new SKPath(); ray.MoveTo(cx, cy); ray.LineTo(cx + far * MathF.Cos(a - half), cy + far * MathF.Sin(a - half)); ray.LineTo(cx + far * MathF.Cos(a + half), cy + far * MathF.Sin(a + half)); ray.Close();
            using var p = new SKPaint { Color = K(Color.FromArgb(255, 255, 240, 200), R(.05f, .2f)), IsAntialias = true };
            to.DrawPath(ray, p);
        }
        Ball(cx, cy, unit * .55f, Color.FromArgb(255, 255, 250, 225), .9f);
        for (int i = 0; i < cast.Length; i++)
        {
            var who = cast[i]; var art = _art[who.Fighter];
            float k = who.Size * big / art.Side;
            to.Save();
            to.Translate(cx + who.X * unit * MathF.Max(1, w / unit * .8f), cy + who.Y * unit * MathF.Max(1, h / unit * .8f));
            to.RotateDegrees(who.Turn); to.Scale(who.Flip ? -k : k, k);
            // (a soft dark edge parts each from those behind)
            using var edge = SKImageFilter.CreateDropShadow(0, unit * .012f / k, unit * .02f / k, unit * .02f / k, K(ArtworkTheme.Mix(c, Color.Black, .85f), .8f));
            using var p = new SKPaint { ImageFilter = edge, IsAntialias = true };
            using var image = SKImage.FromBitmap(art.Image);
            to.DrawImage(image, -art.X, -art.Y + art.Side * .3f, new SKSamplingOptions(SKFilterMode.Linear, SKMipmapMode.Linear), p);
            to.Restore();
        }
        for (int i = 0; i < 34; i++)
        {   // (sparks before them)
            float a = R(0, 6.283f), at = far * R(.16f, .6f), z = unit * R(.002f, .008f), x = cx + at * MathF.Cos(a), y = cy + at * MathF.Sin(a);
            Ball(x, y, z * 5, Color.FromArgb(255, 255, 200, 90), .7f);
            using var p = new SKPaint { Color = SKColors.White, IsAntialias = true }; to.DrawCircle(x, y, z, p);
        }
    }
}
