"""bntx.py: textures(data) -> (name, format, width, height, blocks as laid out, block height, channels) of each picture; rgba(t) -> its PIL image.
For unpack.py. The first level only."""
import struct, io
import numpy as np
from PIL import Image
KIND = {0x1A: (8, 71), 0x1B: (16, 74), 0x1C: (16, 77), 0x1D: (8, 80), 0x1E: (16, 83), 0x20: (16, 98)}   # BC1-5, BC7: bytes a block, DXGI number
def textures(d):
    if d[:4] != b'BNTX': return
    b = d.find(b'BRTI')
    while b >= 0:
        fmt, _, w, h, _, _, bh = struct.unpack_from('<IIiiiii', d, b + 0x1C); size = struct.unpack_from('<I', d, b + 0x50)[0]
        ch = d[b + 0x58:b + 0x5C]; name = struct.unpack_from('<Q', d, b + 0x60)[0]; mip = struct.unpack_from('<Q', d, b + 0x70)[0]
        n = struct.unpack_from('<H', d, name)[0]; off = struct.unpack_from('<Q', d, mip)[0]
        if 0 < w <= 8192 and 0 < h <= 8192: yield d[name + 2:name + 2 + n].decode('utf8', 'replace'), fmt >> 8, w, h, bytes(d[off:off + size]), 1 << (bh & 7), ch
        b = d.find(b'BRTI', b + 4)
def linear(data, wb, rows, bh):   # the Tegra's block layout undone: wb bytes a row
    gx = (wb + 63) // 64; x = np.arange(wb); y = np.arange(rows)[:, None]
    a = (y // (8 * bh)) * bh * 512 * gx + (x // 64) * bh * 512 + (y % (8 * bh) // 8) * 512
    a = a + ((x % 64) // 32) * 256 + ((y % 8) // 2) * 64 + ((x % 32) // 16) * 32 + (y % 2) * 16 + x % 16
    s = np.frombuffer(data, np.uint8); out = np.zeros(a.shape, np.uint8); ok = a < len(s); out[ok] = s[a[ok]]
    return out
def rgba(t):
    name, fmt, w, h, data, bh, ch = t
    if fmt == 0x0B: im = Image.fromarray(linear(data, w * 4, h, bh).reshape(h, w, 4), 'RGBA')
    elif fmt in KIND:
        n, dx = KIND[fmt]; bw, br = (w + 3) // 4, (h + 3) // 4; px = linear(data, bw * n, br, bh).tobytes()
        dds = b'DDS ' + struct.pack('<7I44x', 124, 0x81007, h, w, len(px), 0, 1) + struct.pack('<II4s5I', 32, 4, b'DX10', 0, 0, 0, 0, 0)
        dds += struct.pack('<5I', 0x1000, 0, 0, 0, 0) + struct.pack('<5I', dx, 3, 0, 1, 0)
        im = Image.open(io.BytesIO(dds + px)); im.load()
        if im.mode == 'L': g = np.asarray(im); im = Image.fromarray(np.dstack([g, 0 * g, 0 * g, 0 * g + 255]), 'RGBA')
        im = im.convert('RGBA')
    else: raise ValueError(f'{name}: format {fmt:#x}')
    if bytes(ch) not in (b'\2\3\4\5', b'\0\0\0\0'):   # (0 none, 1 one, 2 red, 3 green, 4 blue, 5 alpha)
        a = np.asarray(im); src = {0: 0 * a[..., 0], 1: 0 * a[..., 0] + 255, 2: a[..., 0], 3: a[..., 1], 4: a[..., 2], 5: a[..., 3]}
        im = Image.fromarray(np.dstack([src.get(c, src[0]) for c in ch]).astype(np.uint8), 'RGBA')
    return im
