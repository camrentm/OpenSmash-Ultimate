// Modded's menu, after the game's Games & More: rows of tiles in one long shape that is cut out round the picture at the
// left and rounded at its right end, the main tile over two rows of two. The picture is made of the player's own mods.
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
    }, (41, 25), (ModdedDiscX, ModdedDiscY - ModdedDiscR), (41, 38), (ModdedDiscX, ModdedDiscY + ModdedDiscR), 0, new(0, 0, 384, 616), .3f, new(334, 552, 800, 60), .05f, ModdedSky, Narrow: (w, from, to) =>
    {
        const float x = 40, gap = 14, lean = 16; float h = (to - from - 2 * gap) / 3.5f, y2 = from + 1.5f * h + gap, y3 = y2 + h + gap;
        return [new[] { (x + lean, from), (w - x + lean, from), (w - x, from + 1.5f * h), (x, from + 1.5f * h) },
            .. TileRow(2, x + lean, w - x + lean, (y2, y2), (y2 + h, y2 + h), lean, gap), .. TileRow(2, x + lean, w - x + lean, (y3, y3), (y3 + h, y3 + h), lean, gap)];
    });

    // The pictures of the mods that Play turns on, those of the preset when there is one.
    string[] ModdedShown()
    {
        var preset = _presets.Find(_presets.Default);
        return RealMods.Where(m => preset?.Mods.Contains(m.Name) ?? m.Enabled).Select(m => m.Name).Where(n => _modThumbs.TryGetValue(n, out var t) && t.Width > 0 && t.Height > 0).Distinct().Take(5).ToArray();
    }
    int _modThumbsAt;   // (counts how often the thumbnails were loaded: the same mod may have another one)
    string ModdedPictures => _modThumbsAt + string.Join('|', ModdedShown());

    // Behind Play: the mods' own pictures in slanted strips. Null when none of them has one.
    Bitmap? ModdedPicture(string picture, float w, float h, float middle)
    {
        if (picture != "mods" || ModdedShown() is not { Length: > 0 } shown) return null;
        return Drawn("modded:" + ModdedPictures, w, h, (g, w, h) =>
        {
            int n = shown.Length; float lean = n == 1 ? 0 : h * .07f, gap = 5 * _s, part = (h + lean) / n;
            using (var b = new SolidBrush(Color.Black)) g.FillRectangle(b, 0, 0, w, h);
            for (int i = 0; i < n; i++)
            {
                var pic = _modThumbs[shown[i]];
                float y = i * part, next = y + part - (i == n - 1 ? 0 : gap);
                using var path = PolyPath((0, y), (w, y - lean), (w, next - lean), (0, next));
                var st = g.Save(); g.SetClip(path, CombineMode.Intersect);
                float high = next - y + lean, k = Math.Max(w / pic.Width, high / pic.Height), pw = pic.Width * k, ph = pic.Height * k;
                g.DrawImage(pic, new RectangleF((w - pw) / 2, y - lean + (high - ph) / 2, pw, ph), 1);
                g.Restore(st);
            }
        });
    }
}
