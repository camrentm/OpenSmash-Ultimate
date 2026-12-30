#!/usr/bin/env python3
"""The main menu's Nintendo eShop button as OpenSmash's own: its name, its help line and its picture.

Usage:
  menu_button.py make --out <folder> [--romfs-cfg <romfs.cfg>] [--layout <layout.arc>]
      writes <folder>/ui/layout/menu/main_menu/main_menu/layout.arc and <folder>/ui/message/msg_menu.xmsbt
      (a mod's folder: tools/mods.py does it by itself under SSBU_SHOP_MENU=1)
  menu_button.py picture <file.pgm> [--size N] [--preview <file.ppm>]      the pictures this draws, to look at

The game has no shop to open here, so its button for one did nothing. With SSBU_SHOP_MENU=1 the runtime opens
OpenSmash's own menu when the game asks for the shop (runtime/hle_applet.c), and this makes the button say so:
  - its name (the text mnu_top_tip_eshop) and its help line (mnu_top_help_eshop), as a text patch;
  - its picture: the main menu's layout holds two for it, icon_main_menu_eshop_normal (the picture) and
    icon_main_menu_eshop_glow (a glow around it), each one channel of 4x4 blocks (BC4) in the console's block-linear
    order. Both are drawn here (OpenSmash's mark, a slanted O crossed by two lines: mark()) at the size the player's
    own layout has them and put in the place of the game's two, in a copy of that layout.

  - the round preview in the middle of the menu while the button is picked: one picture of that layout,
    main_menu_lct_center_image_tutorial (colour, 4x4 blocks of BC7), the shop's own art. It is drawn again too
    (preview(): the mark, white with red lines, on a dark striped ground), every block in BC7's mode 6.

    Its first block, in the clear corner, is a sign: the runtime knows the picture by it when the game draws it,
    which is how it knows the button is the picked one and opens the menu on A itself (runtime/hle_hid.c).

Nothing of the game is in this file: the layout is made from the player's own copy of it, and the picture is drawn
by the code below."""
import argparse
import os
import struct
import sys

sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
from css_layout import Error, sarc_read, sarc_write  # noqa: E402

LAYOUT = "ui/layout/menu/main_menu/main_menu/layout.arc"
TEXT = "ui/message/msg_menu.xmsbt"
TEXTURES = "timg/__Combined.bntx"
PICTURE, SHADOW = "icon_main_menu_eshop_normal^s", "icon_main_menu_eshop_glow^s"
PREVIEW = "main_menu_lct_center_image_tutorial^u"
NAME_LABEL, HELP_LABEL = "mnu_top_tip_eshop", "mnu_top_help_eshop"
NAME, HELP = "OpenSmash", "Change OpenSmash settings"
BC4_UNORM = 0x1D01
BC7_SRGB = 0x2006
GLOW = 155                                      # the shadow's strongest value (the game's own reaches it)
VERSION = 3                                     # (tools/mods.py makes the files again when this changes)


# ---- the picture -----------------------------------------------------------------------------------
def _box(x, y, hw, hh, r):
    """Distance from (x, y) to a rounded box around the origin (below 0 inside)."""
    dx, dy = abs(x) - (hw - r), abs(y) - (hh - r)
    return (max(dx, 0.0) ** 2 + max(dy, 0.0) ** 2) ** 0.5 + min(max(dx, dy), 0.0) - r


def _lines(x, y):
    """Distance to the mark's two lines (below 0 on them): one down, widest at its top, one across, widest
    at its right end."""
    t = (y - 0.06) / 0.90
    down = abs(x - (0.375 - 0.06 * t)) - 0.034 * (1.0 - t) if 0.0 <= t <= 1.0 else 1.0
    t = (x - 0.03) / 0.94
    across = abs(y - (0.515 - 0.03 * t)) - 0.050 * t if 0.0 <= t <= 1.0 else 1.0
    return min(down, across)


def _part(x, y):
    """What (x, y) of the unit square (y down) is on OpenSmash's mark: 0 nothing, 1 the letter, 2 a line."""
    cut = _lines(x, y)
    if cut <= 0.0:
        return 2
    if cut < 0.028:   # (a gap between the lines and the letter)
        return 0
    u = x - 0.5 + 0.24 * (y - 0.5)   # (the letter leans to the right)
    return int(_box(u, y - 0.5, 0.31, 0.39, 0.13) <= 0.0 < _box(u, y - 0.5, 0.125, 0.205, 0.05))


def _inside(x, y):
    return _part(x, y) != 0


PART = 0.66                                     # the mark's share of the picture (the game's own fills half of its)


def mark(w, h, sub=4):
    """OpenSmash's mark, `w` x `h` bytes (0 clear .. 255 solid), in the middle of the picture."""
    side = min(w, h) * PART
    x0, y0 = (w - side) / 2.0, (h - side) / 2.0
    out = bytearray(w * h)
    for py in range(h):
        ys = [(py - y0 + (j + 0.5) / sub) / side for j in range(sub)]
        for px in range(w):
            n = 0
            for i in range(sub):
                x = (px - x0 + (i + 0.5) / sub) / side
                for y in ys:
                    n += _inside(x, y)
            out[py * w + px] = n * 255 // (sub * sub)
    return bytes(out)


def soften(pixels, w, h, radius, passes=3):
    """`pixels` blurred (box blurs over 2 * radius + 1, across and down, `passes` times): the shadow."""
    cur = list(pixels)
    span = 2 * radius + 1
    for _ in range(passes):
        for step, count, lines in ((1, w, h), (w, h, w)):
            nxt = [0] * (w * h)
            for line in range(lines):
                base = line * w if step == 1 else line
                acc = 0
                for k in range(-radius, count + radius):
                    if 0 <= k + radius < count:
                        acc += cur[base + (k + radius) * step]
                    if 0 <= k - radius - 1 < count:
                        acc -= cur[base + (k - radius - 1) * step]
                    if 0 <= k < count:
                        nxt[base + k * step] = acc // span
            cur = nxt
    return bytes(cur)


# ---- one channel in 4x4 blocks (BC4), block linear ---------------------------------------------------
def bc4_block(px):
    """16 values (rows of 4) as a BC4 block: two ends and 16 three-bit picks among 8 steps between them."""
    lo, hi = min(px), max(px)
    if lo == hi:
        return bytes((hi, lo, 0, 0, 0, 0, 0, 0))
    steps = [hi, lo] + [((7 - k) * hi + k * lo + 3) // 7 for k in range(1, 7)]   # (hi > lo: the eight-step form)
    bits = 0
    for i, v in enumerate(px):
        best = min(range(8), key=lambda k: abs(steps[k] - v))
        bits |= best << (3 * i)
    return bytes((hi, lo)) + bits.to_bytes(6, "little")


def bc4_values(block):
    """The 16 values of a BC4 block."""
    a, b = block[0], block[1]
    if a > b:
        steps = [a, b] + [((7 - k) * a + k * b + 3) // 7 for k in range(1, 7)]
    else:
        steps = [a, b] + [((5 - k) * a + k * b + 2) // 5 for k in range(1, 5)] + [0, 255]
    bits = int.from_bytes(block[2:8], "little")
    return [steps[(bits >> (3 * i)) & 7] for i in range(16)]


def bc4_encode(pixels, w, h):
    """Rows of blocks ((w + 3) // 4 of 8 bytes each) for `w` x `h` bytes; past an edge the edge repeats."""
    out = bytearray()
    for by in range(0, h, 4):
        for bx in range(0, w, 4):
            out += bc4_block([pixels[min(by + j, h - 1) * w + min(bx + i, w - 1)] for j in range(4) for i in range(4)])
    return bytes(out)


def bc4_decode(data, w, h):
    bw = (w + 3) // 4
    out = bytearray(w * h)
    for by in range((h + 3) // 4):
        for bx in range(bw):
            vals = bc4_values(data[(by * bw + bx) * 8:(by * bw + bx) * 8 + 8])
            for j in range(4):
                for i in range(4):
                    if by * 4 + j < h and bx * 4 + i < w:
                        out[(by * 4 + j) * w + bx * 4 + i] = vals[j * 4 + i]
    return bytes(out)


def _gob_offset(x, y):
    """Byte offset of (x bytes, y rows) inside a GOB (64 bytes x 8 rows; runtime/gpu_texture.c reads the same)."""
    return (x % 64) // 32 * 256 + (y % 8) // 2 * 64 + (x % 32) // 16 * 32 + (y % 2) * 16 + x % 16


def _level(row, rows, block_height):
    """(block height log2 the level uses, its size in bytes) for rows of `row` bytes."""
    bh = block_height
    while bh > 0 and (rows + 7) // 8 <= 1 << (bh - 1):
        bh -= 1
    return bh, (row + 63) // 64 * -(-rows // (8 << bh)) * (512 << bh)


def _places(row, rows, block_height):
    """For each 16-byte piece of each row: (offset in linear rows, offset in the block-linear level, length)."""
    bh, _size = _level(row, rows, block_height)
    gobs_x, block_rows, block = (row + 63) // 64, 8 << bh, 512 << bh
    for y in range(rows):
        line = (y // block_rows) * gobs_x * block + (y % block_rows) // 8 * 512
        for x in range(0, row, 16):
            yield y * row + x, line + (x // 64) * block + _gob_offset(x, y % block_rows), min(16, row - x)


def to_block_linear(linear, row, rows, block_height):
    out = bytearray(_level(row, rows, block_height)[1])
    for src, dst, n in _places(row, rows, block_height):
        out[dst:dst + n] = linear[src:src + n]
    return bytes(out)


def from_block_linear(data, row, rows, block_height):
    out = bytearray(row * rows)
    for dst, src, n in _places(row, rows, block_height):
        out[dst:dst + n] = data[src:src + n]
    return bytes(out)


# ---- the preview: colour ---------------------------------------------------------------------------------
GROUND, STRIPE, WHITE, RED = (22, 22, 26), (34, 34, 40), (255, 255, 255), (230, 0, 18)
PREVIEW_PART = 0.56


def preview(w, h, sub=3):
    """The round preview, `w` x `h` RGBA bytes: the mark, its letter white and its lines red, on a dark ground with
    slanted stripes; clear outside the circle the picture fills (the menu's ring covers its edge)."""
    side = min(w, h) * PREVIEW_PART
    x0, y0 = (w - side) / 2.0, (h - side) / 2.0
    r2 = (min(w, h) / 2.0 - 1.0) ** 2
    period = max(8, min(w, h) // 12)
    out = bytearray(w * h * 4)
    n = sub * sub
    for py in range(h):
        ys = [(py - y0 + (j + 0.5) / sub) / side for j in range(sub)]
        for px in range(w):
            if (px + 0.5 - w / 2.0) ** 2 + (py + 0.5 - h / 2.0) ** 2 > r2:
                continue
            white = red = 0
            xs = (px - x0) / side
            if -0.05 < xs < 1.05 and -0.05 < ys[0] < 1.05:
                for i in range(sub):
                    x = (px - x0 + (i + 0.5) / sub) / side
                    for y in ys:
                        part = _part(x, y)
                        white += part == 1
                        red += part == 2
            ground = STRIPE if (px + py) % period < period // 3 else GROUND
            rest = n - white - red
            at = (py * w + px) * 4
            for c in range(3):
                out[at + c] = (WHITE[c] * white + RED[c] * red + ground[c] * rest) // n
            out[at + 3] = 255
    return bytes(out)


# ---- colour in 4x4 blocks (BC7, mode 6 only: two RGBA ends of 7 bits and a shared low bit, 16 four-bit picks) ---
BC7_WEIGHTS = (0, 4, 9, 13, 17, 21, 26, 30, 34, 38, 43, 47, 51, 55, 60, 64)


def _bc7_end(colour):
    """An RGBA end as mode 6 keeps it: (the four 7-bit values, the low bit they share, the colour that gives)."""
    best = None
    for p in (0, 1):
        q = [min(127, max(0, (v - p + 1) // 2)) for v in colour]
        got = [v << 1 | p for v in q]
        err = sum((a - b) ** 2 for a, b in zip(got, colour))
        if best is None or err < best[0]:
            best = (err, q, p, got)
    return best[1], best[2], best[3]


def bc7_block(px):
    """16 RGBA pixels (rows of 4) as a BC7 block of mode 6."""
    lo = [min(p[c] for p in px) for c in range(4)]
    hi = [max(p[c] for p in px) for c in range(4)]
    axis = [h - l for h, l in zip(hi, lo)]
    if not any(axis):
        e0 = e1 = px[0]
    else:   # (the two pixels furthest apart along the box of the block's colours, a channel that falls
        #    while the widest one rises counted downwards)
        main = axis.index(max(axis))
        mean = [sum(p[c] for p in px) / 16.0 for c in range(4)]
        for c in range(4):
            if sum((p[c] - mean[c]) * (p[main] - mean[main]) for p in px) < 0:
                axis[c] = -axis[c]
        along = [sum(a * v for a, v in zip(axis, p)) for p in px]
        e0, e1 = px[along.index(min(along))], px[along.index(max(along))]
    (q0, p0, c0), (q1, p1, c1) = _bc7_end(e0), _bc7_end(e1)
    steps = [[((64 - w) * a + w * b + 32) >> 6 for a, b in zip(c0, c1)] for w in BC7_WEIGHTS]
    picks = [min(range(16), key=lambda k: sum((s - v) ** 2 for s, v in zip(steps[k], p))) for p in px]
    if picks[0] >= 8:   # (the first pick is kept in 3 bits: the ends change places)
        q0, p0, q1, p1 = q1, p1, q0, p0
        picks = [15 - k for k in picks]
    bits, at = 1 << 6, 7
    for c in range(4):
        bits |= q0[c] << at | q1[c] << (at + 7)
        at += 14
    bits |= p0 << at | p1 << (at + 1)
    at += 2
    bits |= picks[0] << at
    at += 3
    for k in picks[1:]:
        bits |= k << at
        at += 4
    return bits.to_bytes(16, "little")


def bc7_values(block):
    """The 16 RGBA pixels of a BC7 block of mode 6 (None for another mode)."""
    bits = int.from_bytes(block, "little")
    if bits & 0x7F != 0x40:
        return None
    at = 7
    ends = [[], []]
    for _c in range(4):
        ends[0].append(bits >> at & 0x7F)
        ends[1].append(bits >> (at + 7) & 0x7F)
        at += 14
    c0 = [v << 1 | (bits >> at & 1) for v in ends[0]]
    c1 = [v << 1 | (bits >> (at + 1) & 1) for v in ends[1]]
    at += 2
    picks = [bits >> at & 7]
    at += 3
    for _ in range(15):
        picks.append(bits >> at & 15)
        at += 4
    return [tuple(((64 - BC7_WEIGHTS[k]) * a + BC7_WEIGHTS[k] * b + 32) >> 6 for a, b in zip(c0, c1)) for k in picks]


def bc7_encode(rgba, w, h):
    """Rows of blocks ((w + 3) // 4 of 16 bytes each) for `w` x `h` RGBA pixels; past an edge the edge repeats."""
    out = bytearray()
    flat = {}
    for by in range(0, h, 4):
        for bx in range(0, w, 4):
            px = []
            for j in range(4):
                row = min(by + j, h - 1) * w
                for i in range(4):
                    at = (row + min(bx + i, w - 1)) * 4
                    px.append(tuple(rgba[at:at + 4]))
            if px.count(px[0]) == 16:   # (most of the picture: one colour a block)
                if px[0] not in flat:
                    flat[px[0]] = bc7_block(px)
                out += flat[px[0]]
            else:
                out += bc7_block(px)
    return bytes(out)


def bc7_decode(data, w, h):
    """`w` x `h` RGBA bytes of mode 6 blocks (a block of another mode stays clear)."""
    bw = (w + 3) // 4
    out = bytearray(w * h * 4)
    for by in range((h + 3) // 4):
        for bx in range(bw):
            vals = bc7_values(data[(by * bw + bx) * 16:(by * bw + bx) * 16 + 16])
            for j in range(4):
                for i in range(4):
                    if vals and by * 4 + j < h and bx * 4 + i < w:
                        at = ((by * 4 + j) * w + bx * 4 + i) * 4
                        out[at:at + 4] = bytes(vals[j * 4 + i])
    return bytes(out)


def _mark_block():
    """The preview's first block (its top left corner, clear): a sign the runtime knows the picture by as the game
    draws it (runtime/hle_hid.c door_sign), so it can tell that the button is the picked one. Mode 6, both ends
    clear, their colours the letters O S m a s h, every pick the first end."""
    bits, at = 1 << 6, 7
    for letter in b"OSmash":
        bits |= (letter & 0x7F) << at
        at += 7
    return bits.to_bytes(16, "little")


SIGN = _mark_block()


# ---- the layout's pictures (BNTX) ------------------------------------------------------------------------
def textures(bntx):
    """{name: (format, width, height, levels, block height log2, offset of the data, its length)}."""
    if bntx[:4] != b"BNTX" or bntx[0x20:0x24] != b"NX  ":
        raise Error("the layout's pictures are not a BNTX file")
    count = struct.unpack_from("<I", bntx, 0x24)[0]
    table = struct.unpack_from("<q", bntx, 0x28)[0]
    out = {}
    for i in range(count):
        at = struct.unpack_from("<q", bntx, table + 8 * i)[0]
        if bntx[at:at + 4] != b"BRTI":
            raise Error("the layout's pictures: an entry that is not a picture")
        levels = struct.unpack_from("<H", bntx, at + 0x16)[0]
        fmt, _access, w, h, _depth, _layers, layout = struct.unpack_from("<IIiiiiI", bntx, at + 0x1C)
        size = struct.unpack_from("<I", bntx, at + 0x50)[0]
        name_at = struct.unpack_from("<q", bntx, at + 0x60)[0]
        name = bntx[name_at + 2:name_at + 2 + struct.unpack_from("<H", bntx, name_at)[0]].decode()
        data_at = struct.unpack_from("<q", bntx, struct.unpack_from("<q", bntx, at + 0x70)[0])[0]
        out[name] = (fmt, w, h, levels, layout & 7, data_at, size)
    return out


def _one_level(bntx, name, fmt=BC4_UNORM):
    """(width, height, block height log2, offset, length, bytes a block) of a picture this can draw: one level of
    4x4 blocks in format `fmt` (BC4, one channel, or BC7, colour)."""
    found = textures(bntx).get(name)
    if not found:
        raise Error(f"the main menu's layout has no picture {name}")
    got, w, h, levels, bh, at, size = found
    block = 16 if fmt == BC7_SRGB else 8
    row, rows = (w + 3) // 4 * block, (h + 3) // 4
    if got != fmt or levels != 1 or w < 16 or h < 16 or size != _level(row, rows, bh)[1] or at + size > len(bntx):
        raise Error(f"the picture {name} is not as the game's is (format {got:#x}, {w} x {h}, {levels} levels, {size} bytes)")
    return w, h, bh, at, size, block


def read_picture(bntx, name, fmt=BC4_UNORM):
    """(width, height, bytes) of a picture of the layout: one byte a pixel (BC4) or RGBA (BC7, its mode 6 blocks)."""
    w, h, bh, at, size, block = _one_level(bntx, name, fmt)
    linear = from_block_linear(bntx[at:at + size], (w + 3) // 4 * block, (h + 3) // 4, bh)
    return w, h, (bc7_decode if fmt == BC7_SRGB else bc4_decode)(linear, w, h)


def put_picture(bntx, name, draw, fmt=BC4_UNORM):
    """`bntx` (a bytearray) with picture `name` drawn again: draw(w, h) gives its bytes (as read_picture's)."""
    w, h, bh, at, size, block = _one_level(bntx, name, fmt)
    blocks = (bc7_encode if fmt == BC7_SRGB else bc4_encode)(draw(w, h), w, h)
    if fmt == BC7_SRGB:
        blocks = SIGN + blocks[16:]
    bntx[at:at + size] = to_block_linear(blocks, (w + 3) // 4 * block, (h + 3) // 4, bh)


def shadow(w, h):
    """The mark's soft shadow: a glow around it, clear where the mark itself is (as the game's own is)."""
    m = mark(w, h)
    glow = soften(m, w, h, max(1, min(w, h) // 20))
    return bytes(min(GLOW, g * 2) * (255 - a) // 255 for g, a in zip(glow, m))


# ---- the two files -------------------------------------------------------------------------------------
def make_layout(arc):
    files = sarc_read(arc)
    by = {name: i for i, (name, _b, _a) in enumerate(files)}
    if TEXTURES not in by:
        raise Error(f"the layout archive has no {TEXTURES}")
    name, body, align = files[by[TEXTURES]]
    body = bytearray(body)
    put_picture(body, PICTURE, mark)
    put_picture(body, SHADOW, shadow)
    put_picture(body, PREVIEW, preview, BC7_SRGB)
    files[by[TEXTURES]] = (name, bytes(body), align)
    return sarc_write(files)


def text_patch():
    """The two texts, as a patch of msg_menu.msbt (.xmsbt: tools/msbt.py, ARCropolis)."""
    entries = "".join(f'\t<entry label="{label}">\n\t\t<text>{text}</text>\n\t</entry>\n'
                      for label, text in ((NAME_LABEL, NAME), (HELP_LABEL, HELP)))
    return ('<?xml version="1.0" encoding="utf-16"?>\n<xmsbt>\n' + entries + "</xmsbt>\n").encode("utf-16")


def write_mod(folder, layout):
    for path, data in ((LAYOUT, make_layout(layout)), (TEXT, text_patch())):
        out = os.path.join(folder, *path.split("/"))
        os.makedirs(os.path.dirname(out), exist_ok=True)
        with open(out + ".tmp", "wb") as f:
            f.write(data)
        os.replace(out + ".tmp", out)
    return [LAYOUT, TEXT]


def game_layout(romfs_cfg):
    import arc as arcmod
    from nca import RomfsImage, romfs_entries
    image = RomfsImage(romfs_cfg)
    try:
        at = next(o for p, o, s in romfs_entries(image) if p == "data.arc")
        return arcmod.Arc(lambda off, n: image.read(at + off, n)).get(LAYOUT)
    finally:
        getattr(image, "close", lambda: None)()


def main():
    ap = argparse.ArgumentParser(description=__doc__.split("\n\n")[0])
    sub = ap.add_subparsers(dest="cmd", required=True)
    m = sub.add_parser("make")
    m.add_argument("--out", required=True)
    m.add_argument("--romfs-cfg", default=os.path.join(os.path.dirname(os.path.dirname(os.path.abspath(__file__))),
                                                       "dump", "modules", "romfs.cfg"))
    m.add_argument("--layout", help="a layout.arc to start from (a mod's), instead of the game's")
    p = sub.add_parser("picture")
    p.add_argument("file")
    p.add_argument("--size", type=int, default=140)
    p.add_argument("--preview", help="a .ppm file for the round preview too")
    p.add_argument("--preview-size", type=int, default=452)
    args = ap.parse_args()
    if args.cmd == "picture":
        n = args.size
        with open(args.file, "wb") as f:   # (the picture, and its shadow beside it)
            a, b = mark(n, n), shadow(n, n)
            f.write(b"P5\n%d %d\n255\n" % (2 * n, n) + b"".join(a[y * n:(y + 1) * n] + b[y * n:(y + 1) * n] for y in range(n)))
        if args.preview:   # (the round preview as its blocks give it, on grey where it is clear)
            m = args.preview_size
            rgba = bc7_decode(bc7_encode(preview(m, m), m, m), m, m)
            with open(args.preview, "wb") as f:
                f.write(b"P6\n%d %d\n255\n" % (m, m) + b"".join(
                    rgba[i:i + 3] if rgba[i + 3] else b"\x80\x80\x80" for i in range(0, len(rgba), 4)))
        return
    if args.layout:
        with open(args.layout, "rb") as f:
            layout = f.read()
    else:
        layout = game_layout(args.romfs_cfg)
    for path in write_mod(args.out, layout):
        print(os.path.join(args.out, *path.split("/")))


if __name__ == "__main__":
    try:
        main()
    except Error as e:
        sys.exit(f"menu_button: {e}")
