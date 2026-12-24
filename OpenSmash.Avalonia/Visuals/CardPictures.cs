// The kept pictures as the graphics card holds them. The card can work one out from what was written down, but every curved outline
// and every glow in it then passes through the processor on the render thread, one at a time: a page of them held the window up for
// up to a sixth of a second. So the processor paints them beside the window, and the card is only given the points.
using SkiaSharp;
namespace OpenSmash.Visuals;

static class CardPictures
{
    // (what they may take on the card, in bytes: seven times the window, which is Play with the menu under its selected panel, and the one that was left last. The
    // driver holds copies of its own on top, so every one that stays costs more than its points)
    static long _room = 64L << 20;
    static readonly object _lock = new();
    static readonly LinkedList<Bitmap> _soon = [], _wanted = [];   // (_soon: a menu that is opening needs them)
    static readonly Queue<(Bitmap Of, SKBitmap Points)> _painted = [];
    static readonly List<(Bitmap Of, SKImage Image)> _held = [];
    static readonly List<SKImage> _left = [];   // (let go, but a frame may still show it)
    static readonly Dictionary<Shot, HashSet<SKImage>> _frames = []; static HashSet<SKImage> _open = [];   // (what each frame shows, and the one that is being written down)
    static long _bytes; static int _painters; static IntPtr _card;

    static bool _pretend; internal static bool Pretend { get => _pretend; set { _pretend = value; _card = 0; } }   // (tests/desktop: the points stay where they are, and all else goes as with a card)
    internal static int Held { get { lock (_lock) return _held.Count; } }
    /// <summary>whether there is a card to give them to (a window drawn for tests has none)</summary>
    public static bool Ready => _card != 0;
    /// <summary>set while a game has the PC: the card is given nothing more, works out what is still shown by itself, and says when it has</summary>
    internal static volatile Action? Resting;
    internal static int Waiting { get { lock (_lock) return _soon.Count + _wanted.Count + _painted.Count + _painters; } }

    /// <summary>paints it beside the window's thread, unless the card has it. soon: before the others that wait</summary>
    public static void Want(Bitmap kept, bool soon = false)
    {
        if (!Ready || Resting != null) return;
        lock (_lock)
        {
            kept.Shown = Environment.TickCount64;
            if (kept.OnCard != null || kept.Gone) return;
            if (kept.Wanted) { if (soon && _wanted.Remove(kept)) _soon.AddLast(kept); return; }
            kept.Wanted = true; (soon ? _soon : _wanted).AddLast(kept);
            if (_painters >= Math.Clamp(Environment.ProcessorCount / 8, 1, 2)) return;
            _painters++;
        }
        new Thread(Paint) { IsBackground = true, Priority = ThreadPriority.BelowNormal, Name = "pictures" }.Start();
    }
    /// <summary>whether it can be shown without the card working it out first. If not, it is on its way</summary>
    public static bool Has(Bitmap kept) { if (!Ready || kept.OnCard != null) return true; Want(kept, true); return false; }
    static void Paint()
    {
        while (true)
        {
            Bitmap kept; SKPicture drawn;
            lock (_lock)
            {
                var from = _soon.First != null ? _soon : _wanted;
                if (from.First == null) { _painters--; return; }
                kept = from.First.Value; from.RemoveFirst();
                if (kept.Gone) continue;
                drawn = kept.Lend();
            }
            SKBitmap? points = null;
            try
            {
                points = new SKBitmap(kept.Width, kept.Height, SKColorType.Bgra8888, SKAlphaType.Premul); points.Erase(SKColors.Transparent);
                int parts = (long)kept.Width * kept.Height < 1_000_000 ? 1 : Math.Clamp(Environment.ProcessorCount / 4, 1, 4);
                void Part(int i)
                {   // (one below the other, each by a processor of its own: the ground of a menu has thirty layers of light)
                    int top = kept.Height * i / parts, height = kept.Height * (i + 1) / parts - top;
                    using var surface = SKSurface.Create(new SKImageInfo(kept.Width, height, SKColorType.Bgra8888, SKAlphaType.Premul), points.GetPixels() + top * points.RowBytes, points.RowBytes);
                    surface.Canvas.Translate(0, -top); surface.Canvas.DrawPicture(drawn);
                }
                if (parts == 1) Part(0); else Parallel.For(0, parts, Part);
                points.SetImmutable();
            }
            catch (Exception) { points?.Dispose(); points = null; }   // (no memory for it: the card works it out itself)
            lock (_lock) { kept.GiveBack(); if (kept.Gone) points?.Dispose(); else if (points != null) _painted.Enqueue((kept, points)); }
        }
    }
    /// <summary>shown in the frame that is being written down: its points on the card, or null when they are not there yet</summary>
    public static SKImage? Shown(Bitmap kept)
    {
        lock (_lock) { kept.Shown = Environment.TickCount64; if (kept.OnCard != null) { _open.Add(kept.OnCard); return kept.OnCard; } }
        if (++kept.Frames > 2) Want(kept, true);   // (not for one that only a frame or two show)
        return null;
    }
    /// <summary>the page lets go of it</summary>
    public static void Leave(Bitmap kept)
    {
        lock (_lock)
        {
            if (kept.Gone) return;
            kept.Gone = true; _soon.Remove(kept); _wanted.Remove(kept); kept.Leave();
            int at = _held.FindIndex(h => h.Of == kept); if (at >= 0) Drop(at);
        }
    }
    static void Drop(int at)
    {
        var (of, image) = _held[at]; _held.RemoveAt(at); (of.OnCard, of.Wanted) = (null, false);
        _bytes -= Size(of); _left.Add(image);
    }
    static long Size(Bitmap b) => 4L * b.Width * b.Height;

    /// <summary>what no frame has shown for so many milliseconds leaves the card, but for what keep names. (Counted back from the last frame: at rest there is
    /// one every few seconds)</summary>
    public static void Settle(int unseen, Func<Bitmap, bool> keep)
    {
        lock (_lock) for (int i = _held.Count - 1; i >= 0; i--) if (_begun - _held[i].Of.Shown > unseen && !keep(_held[i].Of)) Drop(i);
    }
    static long _begun;
    /// <summary>a frame is about to be written down, in a window of this size</summary>
    public static void Begin(int w, int h) { _begun = Environment.TickCount64; lock (_lock) (_open, _room) = ([], Math.Clamp(28L * w * h, 48L << 20, 192L << 20)); }
    // (one that holds another shows what that one does: taken from all there are, it is only for the moment of a wipe)
    public static void Written(Shot frame) { lock (_lock) { if (frame.Nested) foreach (var other in _frames.Values) _open.UnionWith(other); _frames[frame] = _open; _open = []; } }
    public static void End(Shot frame) { lock (_lock) _frames.Remove(frame); }

    /// <summary>on the render thread, before a frame is drawn: what was painted meanwhile goes to the card, and what no frame shows any more leaves it</summary>
    public static void Give(GRContext? card)
    {
        if (card == null && !Pretend) return;
        lock (_lock)
        {
            if (_card != (card?.Handle ?? 1))
            {   // (the card was taken away and came back: what it had is gone)
                bool again = _card != 0; _card = card?.Handle ?? 1;
                while (_held.Count > 0) Drop(0);
                if (again) Avalonia.Threading.Dispatcher.UIThread.Post(() => ((Avalonia.Application.Current?.ApplicationLifetime as Avalonia.Controls.ApplicationLifetimes.IClassicDesktopStyleApplicationLifetime)?.MainWindow as MainWindow)?.Surface.InvalidateVisual());
            }
        }
        for (long points = 0; points < 4_500_000;)   // (one of a whole page in each frame, or a few small ones)
        {
            (Bitmap Of, SKBitmap Points) one; lock (_lock) if (!_painted.TryDequeue(out one)) break;
            if (Resting != null) { lock (_lock) one.Of.Wanted = false; one.Points.Dispose(); continue; }   // (it was still being painted)
            using var bitmap = one.Points; using var image = card != null ? SKImage.FromBitmap(bitmap) : null;
            if (one.Of.Gone || (card != null ? image!.ToTextureImage(card, false, false) : SKImage.FromPixelCopy(bitmap.PeekPixels())) is not { } there) continue;   // (refused: it stays Wanted, and the card works it out itself, as before)
            points += (long)bitmap.Width * bitmap.Height;
            lock (_lock)
            {
                _held.Add((one.Of, there)); _bytes += Size(one.Of); one.Of.OnCard = there;
                if (one.Of.Gone) Drop(_held.Count - 1);
                for (long now = Environment.TickCount64; _bytes > _room;)
                {   // (not one that was just shown)
                    int old = -1; for (int i = 0; i < _held.Count; i++) if (now - _held[i].Of.Shown > 1500 && (old < 0 || _held[i].Of.Shown < _held[old].Of.Shown)) old = i;
                    if (old < 0) break;
                    Drop(old);
                }
            }
        }
        SKImage[] gone;
        lock (_lock)
        {
            if (_left.Count == 0) return;
            gone = _left.Where(i => !_open.Contains(i) && !_frames.Values.Any(f => f.Contains(i))).ToArray(); foreach (var one in gone) _left.Remove(one);
        }
        foreach (var one in gone) one.Dispose();
    }
}
