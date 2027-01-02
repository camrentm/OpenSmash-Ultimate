using System.IO.MemoryMappedFiles;
using System.IO.Pipes;
using System.Runtime.InteropServices;
using System.Text;
using OpenSmash.Launcher;

namespace OpenSmash;

/// <summary>
/// The launcher's end of its pages in the game's window. The game's end is runtime/gpu_pages.c, and gpu_pages.h says what goes where: the
/// numbers here are the ones there (tests/test_game_pages.py compares them). One for each start of a game, gone with it.
/// </summary>
sealed class GamePages : IDisposable
{
    internal const uint Magic = 0x4750534F, Version = 1;
    internal const int PicturesAt = 8192, MostWide = 2560, MostHigh = 1440, PadsAt = 256, PadSize = 192, Pads = 8, OrdersAt = 1792, Orders = 32, ValuesAt = 44, MatchAt = 112;
    const int PictureSize = MostWide * MostHigh * 4, Fresh = 4;
    const long Size = PicturesAt + 3L * PictureSize;

    internal enum Said { Open = 1, Closed, Frame, Key, Char, Mouse }
    internal enum Order { Close = 1, Settings, Quit, GameScreen, GameValue }   // (GameScreen: the page closes and the game opens a screen of its own: 1 Controls, 2 Brightness, 3 Online. GameValue: one of its own values, and what to set it to)
    internal readonly record struct Note(Said What, int A, int B, int C);

    readonly MemoryMappedFile _memory; readonly MemoryMappedViewAccessor _view; readonly NamedPipeServerStream _pipe; readonly string? _file; readonly unsafe byte* _at;
    readonly CancellationTokenSource _over = new();
    int _mine;   // (the picture that is this side's to fill: the game holds 2 and 1 lies between them at first)
    bool _gone;

    /// <summary>SSBU_PAGES for the game that starts</summary>
    public string Name { get; }

    /// <summary>the game that runs can open one of its own screens for the page it just opened (Order.GameScreen): it says so before each
    /// Open, and only for a page opened from its tile in Options. Where it can't, the rows for them are left out</summary>
    public unsafe bool GameScreens => !_gone && *(uint*)(_at + 40) != 0;

    /// <summary>a value of the game's own (0 music, 1 effects, 2 voices, from 0 to 100, 3 the menus' rumble, 0 or 1, 4 the brightness, 0 to 100, 5 the radar, 0 none, 1 small, 2 big: runtime/hle_game_values.c); null where the game that runs
    /// can't set it from here now, or is older than this</summary>
    /// <summary>how many of them the game that runs knows (5 and more: it also takes a level that is only held, PAGES_VALUE_HELD)</summary>
    public unsafe int GameValueCount => _gone ? 0 : (int)Math.Min(*(uint*)(_at + ValuesAt), 8);
    public unsafe int? GameValue(int which)
    {
        if (_gone || which < 0 || which >= Math.Min(*(uint*)(_at + ValuesAt), 8)) return null;
        var at = (int*)(_at + ValuesAt + 4 + which * 8); return at[1] == 1 ? at[0] : null;
    }

    /// <summary>a networked match is set up or under way under the pages (PAGES_MATCH_NET). The game says it before each Open; one that is older never does</summary>
    public unsafe bool NetMatch => !_gone && (*(uint*)(_at + MatchAt) & 2) != 0;

    /// <summary>null where it can't be had: the game then has its own settings menu, as without a launcher</summary>
    public static GamePages? Create()
    {
        if (OperatingSystem.IsMacOS()) return null;   // (the game draws no pictures over itself there yet)
        try { return new GamePages(); }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or PlatformNotSupportedException or OutOfMemoryException) { return null; }
    }

    unsafe GamePages()
    {
        string id = $"opensmash-pages-{Environment.ProcessId}-{Guid.NewGuid().ToString("N")[..8]}", pipe;
        if (OperatingSystem.IsWindows())
        {
            Name = "Local\\" + id + "|" + id; pipe = id;
            _memory = MemoryMappedFile.CreateNew("Local\\" + id, Size);
        }
        else
        {   // (in memory where the system has such a folder: nothing of a picture is ever written to a disk)
            string folder = Directory.Exists("/dev/shm") ? "/dev/shm" : Path.GetTempPath();
            _file = Path.Combine(folder, id); pipe = Path.Combine(Path.GetTempPath(), id); Name = _file + "|" + pipe;
            Tidy(folder); Tidy(Path.GetTempPath());
            using (var made = new FileStream(_file, new FileStreamOptions { Mode = FileMode.CreateNew, Access = FileAccess.ReadWrite, UnixCreateMode = UnixFileMode.UserRead | UnixFileMode.UserWrite })) made.SetLength(Size);
            _memory = MemoryMappedFile.CreateFromFile(_file, FileMode.Open);
        }
        _view = _memory.CreateViewAccessor(0, Size);
        byte* at = null; _view.SafeMemoryMappedViewHandle.AcquirePointer(ref at); _at = at + _view.PointerOffset;
        ((uint*)_at)[0] = Magic; ((uint*)_at)[1] = Version; Begin();
        _pipe = new NamedPipeServerStream(pipe, PipeDirection.In, 1, PipeTransmissionMode.Byte, PipeOptions.Asynchronous | PipeOptions.CurrentUserOnly, 65536, 0);
    }

    // (what a launcher that was killed left there: up to 44 MB of memory)
    static void Tidy(string folder)
    {
        if (!OperatingSystem.IsLinux()) return;
        foreach (string old in Directory.EnumerateFileSystemEntries(folder, "opensmash-pages-*"))
            if (Path.GetFileName(old).Split('-') is [_, _, var process, _] && !Directory.Exists("/proc/" + process)) try { File.Delete(old); } catch (Exception e) when (e is IOException or UnauthorizedAccessException) { }
    }

    unsafe void Begin() { ((int*)_at)[2] = 1; _mine = 0; }

    /// <summary>what the game says, in order, from a thread of its own, until this is disposed</summary>
    public async Task Listen(Action<Note> said)
    {
        var some = new byte[16 * 64];
        try
        {
            for (;;)
            {   // (a game that starts itself again from its own settings menu is a new one: runtime/hle_settings.c settings_restart)
                await _pipe.WaitForConnectionAsync(_over.Token).ConfigureAwait(false);
                for (int have = 0, n; (n = await _pipe.ReadAsync(some.AsMemory(have), _over.Token).ConfigureAwait(false)) > 0;)
                {
                    have += n; int used = have / 16 * 16;
                    foreach (var note in MemoryMarshal.Cast<byte, Note>(some.AsSpan(0, used)).ToArray()) said(note);
                    some.AsSpan(used, have - used).CopyTo(some); have -= used;
                }
                said(new(Said.Closed, 0, 0, 0)); _pipe.Disconnect(); Begin();
            }
        }
        catch (Exception e) when (e is IOException or OperationCanceledException or ObjectDisposedException) { }
    }

    public unsafe void Send(Order what, int which = 0, int value = 0)
    {
        if (_gone) return;
        int* count = (int*)(_at + 12); int n = Volatile.Read(ref *count); var to = (int*)(_at + OrdersAt + n % Orders * 16);
        (to[0], to[1], to[2], to[3]) = ((int)what, which, value, 0); Volatile.Write(ref *count, n + 1);
    }

    /// <summary>where the next picture goes: RGBA, w * 4 bytes a line. Nobody looks at it until Show</summary>
    public unsafe nint Picture => (nint)(_at + PicturesAt + (long)_mine * PictureSize);

    /// <summary>the picture at Picture is finished: the game takes it for its next frame</summary>
    public unsafe void Show(int w, int h)
    {
        if (_gone) return;
        ((int*)(_at + 16))[_mine * 2] = w; ((int*)(_at + 16))[_mine * 2 + 1] = h;
        _mine = Interlocked.Exchange(ref *(int*)(_at + 8), _mine | Fresh) & 3;
    }

    /// <summary>the largest picture of the page's shape, 16:9, for a game's window of this size, and no higher than `most`: the game makes it as large as its window</summary>
    internal static (int W, int H) Fits(int w, int h, int most = MostHigh)
    {
        int high = Math.Clamp(Math.Min(h, w * 9 / 16), 360, most) / 9 * 9;
        return (high / 9 * 16, high);
    }

    unsafe (string Name, string Type, string Guid, bool Here, uint Held, int[] Axes) Pad(int i)
    {
        byte* p = _at + PadsAt + i * PadSize; var n = (uint*)(p + 160); var a = (int*)(p + 168);
        static string Words(byte* from, int most) { int n = 0; while (n < most && from[n] != 0) n++; return Encoding.UTF8.GetString(from, n); }
        return (Words(p, 96), Words(p + 96, 24), Words(p + 120, 40), n[0] != 0, n[1], [a[0], a[1], a[2], a[3]]);
    }

    /// <summary>the controllers as the game reads them: they are open there, and an adapter for GameCube ones can only be open once</summary>
    public IPadSource PadSource() => new ThroughGame(this);

    sealed class ThroughGame(GamePages from) : IPadSource
    {
        public string Problem => "";
        public IReadOnlyList<PadDevice> Pads()
        {
            var list = new List<PadDevice>();
            for (int i = 0; i < GamePages.Pads && !from._gone; i++) if (from.Pad(i) is { Here: true } p) list.Add(new((uint)i + 1, p.Name, p.Type, p.Guid));
            return list;
        }
        public ISet<string> Pressed(uint id)
        {
            var held = new HashSet<string>(); if (from._gone || id is 0 or > GamePages.Pads) return held;
            uint raw = from.Pad((int)id - 1).Held;
            for (int b = 0; b < 26; b++) if ((raw >> b & 1) != 0) held.Add(PadProfile.Sources[b]);
            if ((raw >> 30 & 1) != 0) held.Add("lefttrigger"); if ((raw >> 31 & 1) != 0) held.Add("righttrigger");
            return held;
        }
        public (int X, int Y) Stick(uint id, bool right)
        {
            if (from._gone || id is 0 or > GamePages.Pads) return (0, 0);
            var a = from.Pad((int)id - 1).Axes; return right ? (a[2], a[3]) : (a[0], a[1]);
        }
        public void Dispose() { }
    }

    public void Dispose()
    {
        if (_gone) return;
        _gone = true; _over.Cancel(); _pipe.Dispose(); _view.SafeMemoryMappedViewHandle.ReleasePointer(); _view.Dispose(); _memory.Dispose();
        if (_file != null) try { File.Delete(_file); } catch (Exception e) when (e is IOException or UnauthorizedAccessException) { }
    }
}
