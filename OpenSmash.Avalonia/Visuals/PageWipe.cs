// From one page to the next: a slanted band in the new page's colour runs across, the page before it still ahead of the band
// and the new one behind it. Within Play, the menus are flown into instead (PlayArtwork.cs).
using System.Drawing;
using Avalonia.Platform;
using SkiaSharp;
namespace OpenSmash.Visuals;
public sealed partial class ClassicSurface
{
    const float WipeTime = .22f;
    Bitmap? _leaving;   // (the page before, as it was last drawn)
    bool _wipeBack;
    /// <summary>pictures taken at a stopped clock show the page itself; the ones of the move ask for it</summary>
    internal bool WipeWhenFrozen;

    static float PagePlace(string view) => view switch { "play" => 0, "mods" => 1, "mods_browser" or "setup_modding" or "presets" => 1.5f, "news" => 2, "settings" => 3, "profile" => 4, _ => 3.5f };

    void KeepPage(string next)
    {
        _leaving?.Dispose(); _leaving = null;
        if (_frame == null || IsInstaller || next == "setup" || next == _view || FrozenTime != null && !WipeWhenFrozen) return;
        _leaving = CopyFrame(); _wipeBack = PagePlace(next) < PagePlace(_view);
    }

    // The window as it was last drawn.
    Bitmap CopyFrame()
    {
        int w = _frame!.PixelSize.Width, h = _frame.PixelSize.Height; var copy = new Bitmap(w, h);
        using var from = _frame.Lock();
        using var pixels = new SKPixmap(new SKImageInfo(w, h, SKColorType.Bgra8888, SKAlphaType.Premul), from.Address, from.RowBytes);
        pixels.ReadPixels(copy.Native.Info, copy.Native.GetPixels(), copy.Native.RowBytes);
        return copy;
    }

    void PaintWipe(Graphics g, int W, int H)
    {
        if (_leaving == null) return;
        float s = _s, p = (float)(Now - _viewAt) / WipeTime, top = HeaderH * s, bottom = H - StatusH * s;
        if (p >= 1 || _leaving.Width != W || _leaving.Height != H) { _leaving.Dispose(); _leaving = null; return; }
        float lean = 150 * s, wide = 420 * s * MathF.Sin(MathF.PI * Clamp01(p)), e = p * p * (3 - 2 * p), at = W + lean - e * (W + 2 * lean + 40 * s);
        // (measured from the side that the band runs to: the right one on the way back to an earlier page)
        (float X, float Y) V(float x, float y) => (_wipeBack ? W - x : x, y);
        (float X, float Y)[] Slant(float from, float to) => [V(from + lean, top), V(to + lean, top), V(to, bottom), V(from, bottom)];
        var clip = g.Save(); g.SetClip(new RectangleF(0, top, W, bottom - top));
        var st = g.Save();
        using (var ahead = PolyPath(Slant(-2 * W, at))) g.SetClip(ahead, CombineMode.Intersect);
        g.DrawImage(_leaving, new RectangleF(0, 0, W, H), 1); g.Restore(st);
        Color c = PageColor();
        Poly(g, Color.Black, Slant(at - 16 * s, at + wide + 16 * s));
        Poly(g, c, Slant(at, at + wide));
        Poly(g, ArtworkTheme.Mix(c, Color.White, .3f), Slant(at + wide * .16f, at + wide * .3f));
        Poly(g, Color.White, Slant(at + wide * .84f, at + wide));
        g.Restore(clip);
    }
}
