// A picture file of the game's menus (BNTX, the console's texture container) as plain pixels: the first picture in the file,
// its largest size only. Written from public descriptions of the format: the container's fields as BNTX-Extractor and
// Switch Toolbox name them, the order of the bytes in a texture (block linear) from the Tegra X1 manual, BC7 from Khronos'
// Data Format Specification (its partition and anchor tables). BC7 and plain RGBA are read; anything else is null, and so is
// a file cut short.
using System.Buffers.Binary;
namespace OpenSmash.Core;

public static class Bntx
{
    /// <summary>premultiplied BGRA, row by row; null when it is not a picture this reads</summary>
    public static (int Width, int Height, byte[] Pixels)? Read(byte[] file)
    {
        try { return Decode(file); }
        catch (Exception e) when (e is ArgumentException or IndexOutOfRangeException or OverflowException) { return null; }   // (offsets out of a damaged file)
    }

    const int MaxSide = 4096;

    static (int, int, byte[])? Decode(byte[] f)
    {
        int I32(long at) => BinaryPrimitives.ReadInt32LittleEndian(f.AsSpan(checked((int)at), 4));
        long I64(long at) => BinaryPrimitives.ReadInt64LittleEndian(f.AsSpan(checked((int)at), 8));
        bool Is(long at, string magic) => System.Text.Encoding.Latin1.GetString(f, checked((int)at), 4) == magic;
        if (f.Length < 0x40 || !Is(0, "BNTX") || !Is(0x20, "NX  ") || I32(0x24) < 1) return null;
        long info = I64(I64(0x28));   // (a list of offsets, one a picture)
        if (!Is(info, "BRTI")) return null;
        int linear = BinaryPrimitives.ReadUInt16LittleEndian(f.AsSpan(checked((int)info + 0x12), 2));
        int format = I32(info + 0x1C) >> 8, w = I32(info + 0x24), h = I32(info + 0x28), tall = 1 << (I32(info + 0x34) & 7);
        long data = I64(I64(info + 0x70));
        if (w is < 1 or > MaxSide || h is < 1 or > MaxSide || linear != 0) return null;
        bool bc7 = format == 0x20;
        if (!bc7 && format != 0x0B) return null;
        int cell = bc7 ? 4 : 1, size = bc7 ? 16 : 4, cols = (w + cell - 1) / cell, rows = (h + cell - 1) / cell;
        var to = new byte[w * h * 4];
        int across = (cols * size + 63) / 64;
        int from = checked((int)data);
        Parallel.For(0, rows, y =>
        {
            Span<byte> texels = stackalloc byte[64];
            int block = y / (8 * tall) * across * tall * 512 + y % (8 * tall) / 8 * 512;
            for (int x = 0; x < cols; x++)
            {
                int bx = x * size;
                int at = from + block + bx / 64 * tall * 512 + ((bx & 63) >> 5 << 8) + ((y & 7) >> 1 << 6) + ((bx & 31) >> 4 << 5) + ((y & 1) << 4) + (bx & 15);
                if (at < 0 || at + size > f.Length) continue;   // (told below)
                if (!bc7) { Put(to, (y * w + x) * 4, f[at], f[at + 1], f[at + 2], f[at + 3]); continue; }
                Bc7(f.AsSpan(at, 16), texels);
                for (int i = 0; i < 16; i++)
                {
                    int px = x * 4 + (i & 3), py = y * 4 + (i >> 2);
                    if (px < w && py < h) Put(to, (py * w + px) * 4, texels[i * 4], texels[i * 4 + 1], texels[i * 4 + 2], texels[i * 4 + 3]);
                }
            }
        });
        // (the last block's end: a file that stops before it was cut short)
        return from + (long)(rows + 8 * tall - 1) / (8 * tall) * across * tall * 512 > f.Length ? null : (w, h, to);
    }

    static void Put(byte[] to, int at, int r, int g, int b, int a)
    {
        to[at] = (byte)((b * a + 127) / 255); to[at + 1] = (byte)((g * a + 127) / 255); to[at + 2] = (byte)((r * a + 127) / 255); to[at + 3] = (byte)a;
    }

    // ---- BC7: 16 bytes are 4 x 4 pixels ----
    // subsets, partition bits, rotation bits, index selection, colour bits, alpha bits, a P bit per end, a P bit per subset, index bits, second index bits
    static readonly (int Subsets, int Part, int Turn, int Pick, int Colour, int Alpha, int EndP, int SubP, int Index, int Index2)[] Modes =
        [(3, 4, 0, 0, 4, 0, 1, 0, 3, 0), (2, 6, 0, 0, 6, 0, 0, 1, 3, 0), (3, 6, 0, 0, 5, 0, 0, 0, 2, 0), (2, 6, 0, 0, 7, 0, 1, 0, 2, 0),
         (1, 0, 2, 1, 5, 6, 0, 0, 2, 3), (1, 0, 2, 0, 7, 8, 0, 0, 2, 2), (1, 0, 0, 0, 7, 7, 1, 0, 4, 0), (2, 6, 0, 0, 5, 5, 1, 0, 2, 0)];
    static readonly int[][] Weights = [[], [], [0, 21, 43, 64], [0, 9, 18, 27, 37, 46, 55, 64], [0, 4, 9, 13, 17, 21, 26, 30, 34, 38, 43, 47, 51, 55, 60, 64]];
    // which subset a pixel is in: one bit each, then two bits each
    static readonly ushort[] Two =
        [0xcccc, 0x8888, 0xeeee, 0xecc8, 0xc880, 0xfeec, 0xfec8, 0xec80, 0xc800, 0xffec, 0xfe80, 0xe800, 0xffe8, 0xff00, 0xfff0, 0xf000,
         0xf710, 0x008e, 0x7100, 0x08ce, 0x008c, 0x7310, 0x3100, 0x8cce, 0x088c, 0x3110, 0x6666, 0x366c, 0x17e8, 0x0ff0, 0x718e, 0x399c,
         0xaaaa, 0xf0f0, 0x5a5a, 0x33cc, 0x3c3c, 0x55aa, 0x9696, 0xa55a, 0x73ce, 0x13c8, 0x324c, 0x3bdc, 0x6996, 0xc33c, 0x9966, 0x0660,
         0x0272, 0x04e4, 0x4e40, 0x2720, 0xc936, 0x936c, 0x39c6, 0x639c, 0x9336, 0x9cc6, 0x817e, 0xe718, 0xccf0, 0x0fcc, 0x7744, 0xee22];
    static readonly uint[] Three =
        [0xaa685050, 0x6a5a5040, 0x5a5a4200, 0x5450a0a8, 0xa5a50000, 0xa0a05050, 0x5555a0a0, 0x5a5a5050, 0xaa550000, 0xaa555500, 0xaaaa5500, 0x90909090,
         0x94949494, 0xa4a4a4a4, 0xa9a59450, 0x2a0a4250, 0xa5945040, 0x0a425054, 0xa5a5a500, 0x55a0a0a0, 0xa8a85454, 0x6a6a4040, 0xa4a45000, 0x1a1a0500,
         0x0050a4a4, 0xaaa59090, 0x14696914, 0x69691400, 0xa08585a0, 0xaa821414, 0x50a4a450, 0x6a5a0200, 0xa9a58000, 0x5090a0a8, 0xa8a09050, 0x24242424,
         0x00aa5500, 0x24924924, 0x24499224, 0x50a50a50, 0x500aa550, 0xaaaa4444, 0x66660000, 0xa5a0a5a0, 0x50a050a0, 0x69286928, 0x44aaaa44, 0x66666600,
         0xaa444444, 0x54a854a8, 0x95809580, 0x96969600, 0xa85454a8, 0x80959580, 0xaa141414, 0x96960000, 0xaaaa1414, 0xa05050a0, 0xa0a5a5a0, 0x96000000,
         0x40804080, 0xa9a8a9a8, 0xaaaaaa44, 0x2a4a5254];
    // the pixels whose index is a bit shorter, besides the first
    static readonly byte[] AnchorTwo =
        [15, 15, 15, 15, 15, 15, 15, 15, 15, 15, 15, 15, 15, 15, 15, 15, 15, 2, 8, 2, 2, 8, 8, 15, 2, 8, 2, 2, 8, 8, 2, 2,
         15, 15, 6, 8, 2, 8, 15, 15, 2, 8, 2, 2, 2, 15, 15, 6, 6, 2, 6, 8, 15, 15, 2, 2, 15, 15, 15, 15, 15, 2, 2, 15];
    static readonly byte[] AnchorThree =
        [3, 3, 15, 15, 8, 3, 15, 15, 8, 8, 6, 6, 6, 5, 3, 3, 3, 3, 8, 15, 3, 3, 6, 10, 5, 8, 8, 6, 8, 5, 15, 15,
         8, 15, 3, 5, 6, 10, 8, 15, 15, 3, 15, 5, 15, 15, 15, 15, 3, 15, 5, 5, 5, 8, 5, 10, 5, 10, 8, 13, 15, 12, 3, 3];
    static readonly byte[] AnchorThree2 =
        [15, 8, 8, 3, 15, 15, 3, 8, 15, 15, 15, 15, 15, 15, 15, 8, 15, 8, 15, 3, 15, 8, 15, 8, 3, 15, 6, 10, 15, 15, 10, 8,
         15, 3, 15, 10, 10, 8, 9, 10, 6, 15, 8, 15, 3, 6, 6, 8, 15, 3, 15, 15, 15, 15, 15, 15, 15, 15, 15, 15, 3, 15, 15, 8];

    /// <summary>RGBA of the 16 pixels, row by row</summary>
    public static void Bc7(ReadOnlySpan<byte> block, Span<byte> to)
    {
        UInt128 bits = BinaryPrimitives.ReadUInt128LittleEndian(block);
        int mode = System.Numerics.BitOperations.TrailingZeroCount((uint)block[0] | 0x100);
        if (mode == 8) { to[..64].Clear(); return; }   // (reserved: transparent black)
        bits >>= mode + 1;
        int Take(int n) { int v = (int)((uint)bits & ((1u << n) - 1)); bits >>= n; return v; }
        var m = Modes[mode];
        int part = Take(m.Part), turn = Take(m.Turn), pick = Take(m.Pick), ends = m.Subsets * 2;
        Span<int> end = stackalloc int[24];   // (r, g, b, a of each end)
        for (int c = 0; c < 4; c++) for (int e = 0; e < ends; e++) end[e * 4 + c] = c < 3 ? Take(m.Colour) : m.Alpha > 0 ? Take(m.Alpha) : 255;
        int p = m.EndP + m.SubP;
        if (p > 0)
            for (int e = 0; e < ends; e += m.SubP > 0 ? 2 : 1)
            {
                int low = Take(1);
                for (int k = e; k < e + (m.SubP > 0 ? 2 : 1); k++) for (int c = 0; c < (m.Alpha > 0 ? 4 : 3); c++) end[k * 4 + c] = end[k * 4 + c] << 1 | low;
            }
        for (int i = 0; i < ends * 4; i++)
        {
            int n = i % 4 < 3 ? m.Colour + p : m.Alpha + p;
            if (i % 4 == 3 && m.Alpha == 0) continue;
            int v = end[i] << (8 - n); end[i] = v | v >> n;
        }
        Span<int> first = stackalloc int[16], second = stackalloc int[16];
        int Subset(int i) => m.Subsets == 2 ? Two[part] >> i & 1 : m.Subsets == 3 ? (int)(Three[part] >> 2 * i) & 3 : 0;
        for (int i = 0; i < 16; i++)
        {
            bool shorter = i == 0 || m.Subsets == 2 && i == AnchorTwo[part] || m.Subsets == 3 && (i == AnchorThree[part] || i == AnchorThree2[part]);
            first[i] = Take(shorter ? m.Index - 1 : m.Index);
        }
        if (m.Index2 > 0) for (int i = 0; i < 16; i++) second[i] = Take(i == 0 ? m.Index2 - 1 : m.Index2);
        for (int i = 0; i < 16; i++)
        {
            int one = Weights[m.Index][first[i]], two = m.Index2 > 0 ? Weights[m.Index2][second[i]] : one, e = Subset(i) * 8;
            if (pick == 1) (one, two) = (two, one);
            for (int c = 0; c < 4; c++) { int k = c < 3 ? one : two; to[i * 4 + c] = (byte)((64 - k) * end[e + c] + k * end[e + 4 + c] + 32 >> 6); }
            if (turn > 0) (to[i * 4 + turn - 1], to[i * 4 + 3]) = (to[i * 4 + 3], to[i * 4 + turn - 1]);
        }
    }
}
