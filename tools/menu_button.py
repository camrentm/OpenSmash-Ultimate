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
    order. Both are drawn here (OpenSmash's mark, the one the launcher's own pages show: OUTLINE) at the size the
    player's own layout has them and put in the place of the game's two, in a copy of that layout.

  - the round preview in the middle of the menu while the button is picked: one picture of that layout,
    main_menu_lct_center_image_tutorial (colour, 4x4 blocks of BC7), the shop's own art. It is drawn again too
    (preview(): the mark, white with a red shadow, on a dark striped ground), every block in BC7's mode 6.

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
NAME, HELP = "OpenSmash", "Replays, mods, controls and more"
BC4_UNORM = 0x1D01
BC7_SRGB = 0x2006
GLOW = 155                                      # the shadow's strongest value (the game's own reaches it)
VERSION = 4                                     # (tools/mods.py makes the files again when this changes)


# ---- the picture -----------------------------------------------------------------------------------
def _bend(p0, p1, p2, p3, steps=16):
    """A curve (cubic, from p0 to p3) as points, fine enough to stay round at the preview's size."""
    out = []
    for i in range(steps + 1):
        t = i / steps
        u = 1.0 - t
        k = (u * u * u, 3 * u * u * t, 3 * u * t * t, t * t * t)
        out.append(tuple(sum(f * p[c] for f, p in zip(k, (p0, p1, p2, p3))) for c in (0, 1)))
    return out


# OpenSmash's mark: a slanted O in four pieces, the gaps between them a cross. The same outline as the launcher's
# (OpenSmash.Avalonia/Visuals/PlayScenes.cs, the mark "vanilla"), in its units: whoever changes one changes both.
OUTLINE = (
    [(207, 326), (92, 331)] + _bend((124, 172), (131, 133), (155, 97), (200, 78)),
    [(275, 70), (672, 70), (622, 306), (458, 313), (484, 190)] + _bend((300, 190), (286, 190), (280, 204), (270, 222)),
    [(75, 404), (210, 413), (217, 628), (28, 628)],
    [(266, 509)] + _bend((398, 509), (413, 509), (417, 502), (419, 492)) + [(431, 431), (594, 443)]
    + _bend((574, 536), (562, 594), (518, 628), (450, 628)) + [(264, 628)],
)
LEFT, TOP, RIGHT, BOTTOM = 28, 70, 672, 628      # (what the outline fills)
PART = 0.66                                     # the mark's share of the picture (the game's own fills half of its)


def cover(w, h, part, shift=0.0, sub=8):
    """How much of each pixel of a `w` x `h` picture the mark covers (0.0 .. 1.0, rows from the top): the mark in the
    middle, as wide as `part` of the shorter side, moved right and down by `shift` of its width. Each row is cut into
    `sub` lines, and a line covers a pixel by the length it really has there: smooth edges without many samples."""
    scale = min(w, h) * part / (RIGHT - LEFT)
    move = min(w, h) * part * shift
    x0 = w / 2.0 - (LEFT + RIGHT) / 2.0 * scale + move
    y0 = h / 2.0 - (TOP + BOTTOM) / 2.0 * scale + move
    pieces = [[(x0 + x * scale, y0 + y * scale) for x, y in piece] for piece in OUTLINE]
    out = [0.0] * (w * h)
    for line in range(h * sub):
        y = (line + 0.5) / sub
        row = line // sub * w
        for piece in pieces:
            cuts = sorted(ax + (y - ay) * (bx - ax) / (by - ay)
                          for (ax, ay), (bx, by) in zip(piece, piece[1:] + piece[:1]) if (ay <= y) != (by <= y))
            for a, b in zip(cuts[::2], cuts[1::2]):
                a, b = max(a, 0.0), min(b, float(w))
                for px in range(int(a), min(w, int(b) + 1)):
                    out[row + px] += max(0.0, min(b, px + 1.0) - max(a, px)) / sub
    return out


def mark(w, h):
    """OpenSmash's mark, `w` x `h` bytes (0 clear .. 255 solid), in the middle of the picture."""
    return bytes(min(255, round(v * 255)) for v in cover(w, h, PART))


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
FALL = 0.045                                    # how far the shadow falls (a share of the mark's width)


def preview(w, h):
    """The round preview, `w` x `h` RGBA bytes: the mark as at the head of the launcher's pages, white on dark, with
    the hard shadow its large one has there, in OpenSmash's red (a dark one would be lost on this ground). Slanted
    stripes behind it; clear outside the circle the picture fills (the menu's ring covers its edge)."""
    white = cover(w, h, PREVIEW_PART, -FALL / 2)   # (the two together are in the middle)
    red = cover(w, h, PREVIEW_PART, FALL / 2)
    r2 = (min(w, h) / 2.0 - 1.0) ** 2
    period = max(8, min(w, h) // 12)
    out = bytearray(w * h * 4)
    for py in range(h):
        for px in range(w):
            if (px + 0.5 - w / 2.0) ** 2 + (py + 0.5 - h / 2.0) ** 2 > r2:
                continue
            i = py * w + px
            over = min(1.0, white[i])
            under = min(1.0, red[i]) * (1.0 - over)
            ground = STRIPE if (px + py) % period < period // 3 else GROUND
            for c in range(3):
                out[i * 4 + c] = round(WHITE[c] * over + RED[c] * under + ground[c] * (1.0 - over - under))
            out[i * 4 + 3] = 255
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

# The Games & More level's preview pictures, each with a sign of its own under SSBU_MENU_LEVEL (tools/menu_level.py): SIGN
# with a number in its byte 9, where only picks lie (both ends are clear, so the block stays clear whatever they are).
# Number 0 is SIGN itself, the button's. 1 is the picture two of that level's panes start with: it may be drawn beside any
# other, so it says least about which button is picked.
LEVEL_PREVIEWS = tuple(f"other_top_preview_{n}^u" for n in ("standard", "amiibo", "challengers", "edit_stage", "homerun",
                                                            "make_miifighter", "sparring", "training", "vr"))


def sign(number):
    return SIGN[:9] + bytes((number,)) + SIGN[10:]


def put_signs(bntx):
    """The numbered signs into the first block of LEVEL_PREVIEWS, the pictures as they are otherwise. One that is missing or
    of another form (a mod's layout) goes without: the runtime then only does not see it."""
    for number, name in enumerate(LEVEL_PREVIEWS, 1):
        try:
            _w, _h, _bh, at, _size, block = _one_level(bntx, name, BC7_SRGB)
        except Error:
            continue
        bntx[at:at + block] = sign(number)   # (the first block is the first 16 bytes in the block-linear order too)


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
def make_layout(arc, signs=False):
    files = sarc_read(arc)
    by = {name: i for i, (name, _b, _a) in enumerate(files)}
    if TEXTURES not in by:
        raise Error(f"the layout archive has no {TEXTURES}")
    name, body, align = files[by[TEXTURES]]
    body = bytearray(body)
    put_picture(body, PICTURE, mark)
    put_picture(body, SHADOW, shadow)
    put_picture(body, PREVIEW, preview, BC7_SRGB)
    if signs:
        put_signs(body)
    files[by[TEXTURES]] = (name, bytes(body), align)
    return sarc_write(files)


def text_patch():
    """The two texts, as a patch of msg_menu.msbt (.xmsbt: tools/msbt.py, ARCropolis)."""
    entries = "".join(f'\t<entry label="{label}">\n\t\t<text>{text}</text>\n\t</entry>\n'
                      for label, text in ((NAME_LABEL, NAME), (HELP_LABEL, HELP)))
    return ('<?xml version="1.0" encoding="utf-16"?>\n<xmsbt>\n' + entries + "</xmsbt>\n").encode("utf-16")


def write_mod(folder, layout, level=False, script=None):
    """The button's files into `folder`. level: with the signs of the Games & More level's pictures; script: (path, bytes)
    of the menu's joined script (tools/menu_level.py), when there is one."""
    made = [(LAYOUT, make_layout(layout, level)), (TEXT, text_patch())] + ([script] if script else [])
    for path, data in made:
        out = os.path.join(folder, *path.split("/"))
        os.makedirs(os.path.dirname(out), exist_ok=True)
        with open(out + ".tmp", "wb") as f:
            f.write(data)
        os.replace(out + ".tmp", out)
    return [path for path, _data in made]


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
