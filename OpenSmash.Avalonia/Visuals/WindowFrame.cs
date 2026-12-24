// How what is painted reaches the window. With a graphics card a frame is only written down (an SKPicture) and the card draws it,
// on Avalonia's own render thread: the menus then keep the screen's pace, however large the window is. Without one it is painted
// into a bitmap by the processor. The window opens on one black frame that finds out which it is. OPENSMASH_RENDERER=cpu, gpu or gdi (WindowsRasterizer.cs)
// chooses by hand.
using Avalonia;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using Avalonia.Platform;
using Avalonia.Rendering.SceneGraph;
using Avalonia.Skia;
using SkiaSharp;
namespace OpenSmash.Visuals;

/// <summary>a frame written down; gone once nobody holds it (the window's render thread does, for a while)</summary>
sealed class Shot(SKPicture picture, bool nested, SKPicture? ahead = null, bool tidy = false)
{
    int _held = 1;
    public SKPicture Picture => picture;
    /// <summary>a kept picture that a later frame needs, drawn under this one for the card to have it by then</summary>
    public SKPicture? Ahead => ahead;
    /// <summary>whether there is time to clear up after it</summary>
    public bool Tidy => tidy;
    /// <summary>whether another frame lies in it: one that lay in this one too would make a chain without an end</summary>
    public bool Nested => nested;
    public Shot Hold() { Interlocked.Increment(ref _held); return this; }
    public void Release() { if (Interlocked.Decrement(ref _held) == 0) { picture.Dispose(); ahead?.Dispose(); } }
}

sealed class WindowFrame(PixelSize size) : IDisposable
{
    static readonly string Asked = (Environment.GetEnvironmentVariable("OPENSMASH_RENDERER") ?? "").ToLowerInvariant();
    static volatile int _card = Asked switch { "gpu" => 1, "cpu" or "skia" or "gdi" => -1, _ => 0 };   // (0: not known yet)
    internal static void UseCard(bool yes) => _card = yes ? 1 : -1;   // (tests/desktop)

    public static bool OnCard => _card > 0;

    public PixelSize PixelSize => size;
    WriteableBitmap? _pixels; Shot? _shot;
    internal WriteableBitmap Pixels => _pixels!;   // (tests/desktop: what the processor painted)

    // The card makes a kept picture when it first draws it, which for one of a whole page can take longer than a frame lasts. Those
    // made ahead wait here, and each frame of the window takes one along: a single point of it, which the page then covers.
    static readonly Queue<SKPicture> _ahead = [], _soon = [];   // (_soon: needed in a moment, so they go along whatever is being pressed)
    internal static int Waiting => _ahead.Count + _soon.Count;   // (tests/desktop)
    public static void Ahead(Bitmap kept, bool soon = false)
    {
        if (!OnCard) return;
        using var recorder = new SKPictureRecorder(); recorder.BeginRecording(new SKRect(0, 0, 1, 1)).DrawImage(kept.Image(), new SKRect(0, 0, 1, 1));
        (soon ? _soon : _ahead).Enqueue(recorder.EndRecording());   // (it holds the picture, also when the page lets go of it meanwhile)
    }
    public static void DropAhead() { while (_ahead.TryDequeue(out var one) || _soon.TryDequeue(out one)) one.Dispose(); }

    // (what waits for the answer: the page's pictures, painted by the processor for a frame that the card then draws, held the launcher up
    // for a fifth of a second as it opened. No answer in half a second: it is painted without one)
    static long _askedAt;

    /// <summary>quiet: nothing was pressed just now, so that there is time for a picture made ahead. false when the page was not painted yet: only black, to be painted again at the next frame of the screen</summary>
    public bool Paint(DrawingContext context, Rect bounds, double scale, Action<Graphics> paint, bool mayWait = false, bool quiet = true)
    {
        int w = size.Width, h = size.Height;
        if (_card == 0 && mayWait)
        {
            if (_askedAt == 0) _askedAt = System.Diagnostics.Stopwatch.GetTimestamp();
            if (System.Diagnostics.Stopwatch.GetElapsedTime(_askedAt).TotalSeconds < .5)
            {
                context.FillRectangle(Avalonia.Media.Brushes.Black, bounds); context.Custom(new Operation(null, bounds, scale, size));
                return false;
            }
        }
        if (_card > 0)
        {
            using var recorder = new SKPictureRecorder(); bool nested;
            using (var g = Graphics.ForCard(recorder.BeginRecording(new SKRect(0, 0, w, h)))) { paint(g); nested = g.HoldsShot; }
            _shot?.Release(); _shot = new Shot(recorder.EndRecording(), nested, _soon.TryDequeue(out var ahead) || quiet && _ahead.TryDequeue(out ahead) ? ahead : null, quiet); _pixels?.Dispose(); _pixels = null;
            context.Custom(new Operation(_shot.Hold(), bounds, scale, size));
            return true;
        }
        _pixels ??= new WriteableBitmap(size, new Vector(96, 96), PixelFormat.Bgra8888, AlphaFormat.Premul);
        using (var fb = _pixels.Lock())
        using (var surface = SKSurface.Create(new SKImageInfo(w, h, SKColorType.Bgra8888, SKAlphaType.Premul), fb.Address, fb.RowBytes))
        using (var g = Graphics.ForFrame(surface.Canvas, w, h, fb.Address, fb.RowBytes)) { paint(g); surface.Canvas.Flush(); }
        // Avalonia takes DrawImage's source rect as pixels but derives it from the DPI-scaled size; at 96 DPI both agree.
        context.DrawImage(_pixels, bounds);
        if (_card == 0) context.Custom(new Operation(null, bounds, scale, size));
        return true;
    }

    /// <summary>the window as it was last drawn</summary>
    public Bitmap Copy()
    {
        if (_shot != null) return new Bitmap(_shot.Hold(), size.Width, size.Height);
        var copy = new Bitmap(size.Width, size.Height);
        if (_pixels == null) return copy;
        using var from = _pixels.Lock();
        using var pixels = new SKPixmap(new SKImageInfo(size.Width, size.Height, SKColorType.Bgra8888, SKAlphaType.Premul), from.Address, from.RowBytes);
        pixels.ReadPixels(copy.Native.Info, copy.Native.GetPixels(), copy.Native.RowBytes);
        return copy;
    }

    public void Dispose() { _pixels?.Dispose(); _shot?.Release(); (_pixels, _shot) = (null, null); }

    sealed class Operation(Shot? shot, Rect bounds, double scale, PixelSize size) : ICustomDrawOperation
    {
        public Rect Bounds => bounds;
        public bool HitTest(Avalonia.Point p) => bounds.Contains(p);
        public bool Equals(ICustomDrawOperation? other) => ReferenceEquals(this, other);
        public void Dispose() => Interlocked.Exchange(ref shot, null)?.Release();
        public void Render(ImmediateDrawingContext context)
        {
            using var lease = context.TryGetFeature<ISkiaSharpApiLeaseFeature>()?.Lease();
            if (shot == null) { if (_card == 0) { _card = lease?.GrContext != null ? 1 : -1; StartTimes.Mark(_card > 0 ? "card" : "no-card"); } return; }
            if (lease == null) return;
            var canvas = lease.SkCanvas; int save = canvas.Save(); canvas.Scale((float)(1 / scale));
            // (point for point: a window scaled by 125 % comes out as good as 1, which would soften every edge)
            var m = canvas.TotalMatrix;
            if (Math.Abs(m.ScaleX - 1) < .002f && Math.Abs(m.ScaleY - 1) < .002f && m.SkewX == 0 && m.SkewY == 0) canvas.SetMatrix(SKMatrix.CreateTranslation(MathF.Round(m.TransX), MathF.Round(m.TransY)));
            canvas.ClipRect(new SKRect(0, 0, size.Width, size.Height)); if (shot.Ahead != null) canvas.DrawPicture(shot.Ahead); canvas.DrawPicture(shot.Picture); canvas.RestoreToCount(save); StartTimes.Drawn();
            // (the outlines in a kept picture reach the card as pictures of their own, tens of MB for one of a whole page. Nobody asks for them
            // again, and left there they push out what was made before)
            if (shot is { Ahead: not null, Tidy: true } && lease.GrContext is { } card) { card.Flush(); card.PurgeUnlockedResources(true); }
        }
    }
}
