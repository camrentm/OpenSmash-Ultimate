#!/usr/bin/env python3
"""The main menu's Nintendo eShop button as OpenSmash's own: its name, its help line and its picture.

Usage:
  menu_button.py make --out <folder> [--romfs-cfg <romfs.cfg>] [--layout <layout.arc>]
      writes <folder>/ui/layout/menu/main_menu/main_menu/layout.arc and <folder>/ui/message/msg_menu.xmsbt
      (a mod's folder: tools/mods.py does it by itself under SSBU_SHOP_MENU=1)
  menu_button.py picture <file.pgm> [--size N] [--preview <file.ppm>]      the pictures this draws, to look at

The game has no shop to open here, so its button for one did nothing. With SSBU_SHOP_MENU=1 the runtime opens
OpenSmash's own menu when the game asks for the shop (runtime/hle_applet.c), and this makes the button say so:
  - its name (the text mnu_top_tip_eshop) and its help line (mnu_top_help_eshop), as a text patch: one for each region the
    game has texts for, in that region's language where we have the words (say());
  - its picture: the main menu's layout holds two for it, icon_main_menu_eshop_normal (the picture) and
    icon_main_menu_eshop_glow (a glow around it), each one channel of 4x4 blocks (BC4) in the console's block-linear
    order. Both are drawn here (OpenSmash's mark, the one the launcher's own pages show: OUTLINE) at the size the
    player's own layout has them and put in the place of the game's two, in a copy of that layout.

  - the round preview in the middle of the menu while the button is picked: one picture of that layout,
    main_menu_lct_center_image_tutorial (colour, 4x4 blocks of BC7), the shop's own art. It is drawn again too
    (preview(): the mark, white with a red shadow, on a dark striped ground), every block in BC7's mode 6.

    Its first block, in the clear corner, is a sign: the runtime knows the picture by it when the game draws it,
    which is how it knows the button is the picked one and opens the menu on A itself (runtime/hle_door.h).

Nothing of the game is in this file: the layout is made from the player's own copy of it, and the picture is drawn
by the code below."""
import argparse
import json
import math
import os
import struct
import sys
from xml.sax.saxutils import escape

sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
from css_layout import Error, sarc_read, sarc_write  # noqa: E402

LAYOUT = "ui/layout/menu/main_menu/main_menu/layout.arc"
TEXT = "ui/message/msg_menu.xmsbt"
TEXTURES = "timg/__Combined.bntx"
PICTURE, SHADOW = "icon_main_menu_eshop_normal^s", "icon_main_menu_eshop_glow^s"
PREVIEW = "main_menu_lct_center_image_tutorial^u"
NAME_LABEL, HELP_LABEL = "mnu_top_tip_eshop", "mnu_top_help_eshop"
NAME, HELP = "OpenSmash", "Mods, ways to play, news and more"
BC4_UNORM = 0x1D01
BC5_UNORM, BC7_SRGB = 0x1E01, 0x2006
GLOW = 155                                      # the shadow's strongest value (the game's own reaches it)
VERSION = 12                                    # (tools/mods.py makes the files again when this changes)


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


def fill(w, h, pieces, sub=8):
    """How much of each pixel of a `w` x `h` picture the pieces cover (0.0 .. 1.0, rows from the top). A piece is one or
    more closed lines of points; what an even number of its lines goes round is a hole. Each row is cut into `sub` lines,
    and a line covers a pixel by the length it really has there: smooth edges without many samples."""
    out = [0.0] * (w * h)
    edges = [[e for line in piece for e in zip(line, line[1:] + line[:1])] for piece in pieces]
    for line in range(h * sub):
        y = (line + 0.5) / sub
        row = line // sub * w
        for piece in edges:
            cuts = sorted(ax + (y - ay) * (bx - ax) / (by - ay) for (ax, ay), (bx, by) in piece if (ay <= y) != (by <= y))
            for a, b in zip(cuts[::2], cuts[1::2]):
                a, b = max(a, 0.0), min(b, float(w))
                for px in range(int(a), min(w, int(b) + 1)):
                    out[row + px] += max(0.0, min(b, px + 1.0) - max(a, px)) / sub
    return out


def cover(w, h, part, shift=0.0, sub=8, middle=None):
    """fill() of the mark: in the middle (or around the point `middle`), as wide as `part` of the shorter side, moved right and
    down by `shift` of its width."""
    scale = min(w, h) * part / (RIGHT - LEFT)
    move = min(w, h) * part * shift
    cx, cy = middle or (w / 2.0, h / 2.0)
    x0 = cx - (LEFT + RIGHT) / 2.0 * scale + move
    y0 = cy - (TOP + BOTTOM) / 2.0 * scale + move
    return fill(w, h, [[[(x0 + x * scale, y0 + y * scale) for x, y in piece]] for piece in OUTLINE], sub)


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


# ---- the row's pictures: one for each of OpenSmash's entries (tools/menu_level.py) --------------------------------------
def _arc(cx, cy, r, a, b, ry=None, steps=24):
    """Points of a circle's arc from angle `a` to `b` (degrees, clockwise from the right as rows go down)."""
    return [(cx + r * math.cos(math.radians(a + (b - a) * i / steps)),
             cy + (ry or r) * math.sin(math.radians(a + (b - a) * i / steps))) for i in range(steps + 1)]


def _gear(teeth=8):
    out = []
    for k in range(teeth):
        for at, r in ((-13, 34), (-9, 46), (9, 46), (13, 34)):
            a = math.radians(360 / teeth * k + at)
            out.append((50 + r * math.cos(a), 50 + r * math.sin(a)))
    return out


def _person(cx, top, size):
    """A head, and shoulders under it."""
    r = 13 * size
    y = top + 2 * r + 4
    return [[_arc(cx, top + r, r, 0, 360)], [_arc(cx, y + 24 * size, 23 * size, 180, 360) + [(cx + 23 * size, y + 34 * size),
                                                                                            (cx - 23 * size, y + 34 * size)]]]


def _round(x, y, w, h, r):
    """A box with round corners."""
    return _arc(x + r, y + r, r, 180, 270) + _arc(x + w - r, y + r, r, 270, 360) + _arc(x + w - r, y + h - r, r, 0, 90) + _arc(x + r, y + h - r, r, 90, 180)


def _of_128(*pieces):
    """Pieces drawn in a square of 128, in the square of 100 the icons are in."""
    return [[[(x / 1.28, y / 1.28) for x, y in line] for line in piece] for piece in pieces]


# A window with the corners of a full picture in it, for the display's settings. The project's own drawing, as heavy as the game's icons in its Options.
DISPLAY = _of_128([_round(6, 16, 116, 96, 6), [(18, 46), (110, 46), (110, 100), (18, 100)], [(92, 24), (110, 24), (110, 36), (92, 36)],
                   [(30, 58), (56, 58), (56, 68), (40, 68), (40, 84), (30, 84)], [(98, 88), (72, 88), (72, 78), (88, 78), (88, 62), (98, 62)]])


# A box with its lid and an arrow down into it, as the launcher's own mark of Manage Install (SettingsMarks.cs), but heavier.
MANAGE = [[[(42, 4), (58, 4), (58, 34), (76, 34), (50, 62), (24, 34), (42, 34)]],
          [[(6, 52), (20, 52), (20, 82), (80, 82), (80, 52), (94, 52), (94, 96), (6, 96)]]]


# (each in a square of 100, as pieces for fill(), by the number of its page, runtime/gpu_pages.h PAGES_AT_ENTRY: replays, mods, controls, settings,
# online, way to play, news, display; 9 and 10 are the game's Controls and Online in Options, which keep the game's icons; profile, manage install)
ICONS = (
    [[_arc(50, 50, 45, -35, 265) + _arc(50, 50, 34, 265, -35)], [[(44, -3), (66, 10), (46, 24)]], [[(41, 33), (69, 50), (41, 67)]]],
    [[[(10, 32), (33, 32)] + _arc(42, 21, 13, 130, 410) + [(51, 32), (74, 32), (74, 54)] + _arc(83, 63, 12, 220, 500)
      + [(74, 72), (74, 95), (51, 95)] + _arc(42, 87, 11, 40, -220) + [(33, 95), (10, 95), (10, 72)] + _arc(18, 63, 11, 130, -130)
      + [(10, 54)]]],
    [[_bend((22, 24), (34, 20), (38, 28), (50, 28)) + _bend((50, 28), (62, 28), (66, 20), (78, 24))
      + _bend((78, 24), (92, 30), (99, 62), (96, 76)) + _bend((96, 76), (92, 88), (80, 82), (70, 66))
      + _bend((70, 66), (62, 62), (38, 62), (30, 66)) + _bend((30, 66), (20, 82), (8, 88), (4, 76))
      + _bend((4, 76), (1, 62), (8, 30), (22, 24)),
      [(25, 36), (32, 36), (32, 42), (38, 42), (38, 49), (32, 49), (32, 55), (25, 55), (25, 49), (19, 49), (19, 42), (25, 42)],
      _arc(68, 50, 5, 0, 360), _arc(78, 40, 5, 0, 360)]],
    [[_gear(), _arc(50, 50, 16, 0, 360)]],
    _person(25, 20, 0.95) + _person(75, 20, 0.95),
    [[[(22, 10), (88, 50), (22, 90)]]],
    [[[(6, 20), (94, 20), (50, 54)]], [[(4, 28), (50, 64), (96, 28), (96, 80), (4, 80)]]],
    DISPLAY,
    None, None,
    _person(50, 9, 1.3),
    MANAGE,
    [piece for x in (24, 76) for piece in (
        [[(x - 22, 8), (x + 22, 8), (x + 22, 94), (x + 14, 94), (x + 14, 16), (x - 14, 16), (x - 14, 94), (x - 22, 94)]],
        [_arc(x, 41, 8, 0, 360)], [_arc(x, 65, 10, 180, 360) + [(x + 10, 94), (x - 10, 94)]])],
)
ROOMS = len(ICONS)                              # (the side bar's: two doorways, someone in each)


def _placed(pieces, cx, cy, size):
    return [[[(cx + (x - 50) * size / 100, cy + (y - 50) * size / 100) for x, y in line] for line in piece] for piece in pieces]


ICON_PART = 0.72                                # an icon's square, as a share of the picture's shorter side


def icon(number, w, h, part=ICON_PART):
    """The icon of page `number` (ICONS; 0: OpenSmash's mark, for the row's header), `w` x `h` bytes, 0 clear .. 255 solid. One so large that it
    would reach over the picture's upper or lower edge, as its drawing is not in the middle of its square, lies a pixel inside it."""
    if not number:
        got = cover(w, h, 0.9)
    else:
        size, ys = min(w, h) * part, [y - 50 for piece in ICONS[number - 1] for line in piece for _x, y in line]
        middle = min(max(h / 2.0, 1 - min(ys) * size / 100), h - 1 - max(ys) * size / 100)
        got = fill(w, h, _placed(ICONS[number - 1], w / 2.0, middle, size))
    return bytes(min(255, round(v * 255)) for v in got)


def row_preview(number, w, h):
    """The large picture at the left of the row while the tile of page `number` is picked, `w` x `h` RGBA bytes: its icon as the mark
    is in the button's round preview. 0: the ground alone, which lies under every one. The game's own of these are a
    circle cut off at the left edge, clear outside it: the menu draws no edge over them, so ours have the same shape."""
    r, size, fall = h * 0.4915, w * 0.6, w * 0.6 * FALL
    cx, cy, x, y = w * 0.98 - r, h / 2.0, w * 0.45, h / 2.0
    none = [0.0] * (w * h)
    over = under = none
    if number:
        over = fill(w, h, _placed(ICONS[number - 1], x - fall / 2, y - fall / 2, size))
        under = fill(w, h, _placed(ICONS[number - 1], x + fall / 2, y + fall / 2, size))
    inside = fill(w, h, [[_arc(cx, cy, r, 0, 360, steps=180)]])
    period = max(8, w // 14)
    out = bytearray(w * h * 4)
    for py in range(h):
        for px in range(w):
            i = py * w + px
            a = inside[i]
            if a <= 0.0:
                continue
            ground = STRIPE if (px + py) % period < period // 3 else GROUND
            white = min(1.0, over[i])
            red = min(1.0, under[i]) * (1.0 - white)
            if white or red:
                ground = [round(WHITE[c] * white + RED[c] * red + ground[c] * (1.0 - white - red)) for c in range(3)]
            out[i * 4:i * 4 + 4] = bytes((*ground, min(255, round(a * 255))))
    return bytes(out)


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


def _marked(w, h, clear, part=PREVIEW_PART, middle=None):
    """`w` x `h` RGBA bytes: the mark as at the head of the launcher's pages, white on dark, with the hard shadow its large one
    has there, in OpenSmash's red (a dark one would be lost on this ground). Slanted stripes behind it; clear(x, y): whether
    the pixel is outside the picture's shape."""
    white = cover(w, h, part, -FALL / 2, middle=middle)   # (the two together are in the middle)
    red = cover(w, h, part, FALL / 2, middle=middle)
    period = max(8, min(w, h) // 12)
    out = bytearray(w * h * 4)
    for py in range(h):
        for px in range(w):
            if clear(px, py):
                continue
            i = py * w + px
            over = min(1.0, white[i])
            under = min(1.0, red[i]) * (1.0 - over)
            ground = STRIPE if (px + py) % period < period // 3 else GROUND
            for c in range(3):
                out[i * 4 + c] = round(WHITE[c] * over + RED[c] * under + ground[c] * (1.0 - over - under))
            out[i * 4 + 3] = 255
    return bytes(out)


def preview(w, h):
    """The round preview: clear outside the circle the picture fills (the menu's ring covers its edge)."""
    r2 = (min(w, h) / 2.0 - 1.0) ** 2
    return _marked(w, h, lambda px, py: (px + 0.5 - w / 2.0) ** 2 + (py + 0.5 - h / 2.0) ** 2 > r2)


CORNER = 14                                     # (round enough that the sign's block, 4 x 4 pixels, is all outside)


def strip(w, h):
    """The flat preview of the game's Online screens, which lies against the screen's right edge: its two left corners are round,
    so that the clear block of the sign in the upper one is no notch."""
    return _marked(w, h, lambda px, py: px < CORNER and (CORNER - px - 0.5) ** 2 + max(CORNER - py - 0.5, CORNER - (h - py) + 0.5, 0) ** 2 > CORNER ** 2)


def card(w, h):
    """The upright preview of the Vault's replay window, which has room on every side: all four corners are round."""
    return _marked(w, h, lambda px, py: max(CORNER - px - 0.5, CORNER - (w - px) + 0.5, 0) ** 2 + max(CORNER - py - 0.5, CORNER - (h - py) + 0.5, 0) ** 2
                   > CORNER ** 2)


def outline(bntx, name):
    """(width, height, how solid each pixel is) of a colour picture of the game's, which is cut to a shape by that: the slanted edge of
    the previews in Online > Smash and in Vault > Replays. Read as ours is made and kept nowhere. Error: it is cut to none."""
    w, h, rgba = read_picture(bntx, name, BC7_SRGB)
    alpha = bytes(0 if a < 8 else 255 if a > 247 else a for a in rgba[3::4])   # (nearly clear or solid is the format's own error)
    if not 0.4 < sum(alpha) / 255 / (w * h) < 0.995:
        raise Error(f"the picture {name} has no edge of its own")
    return w, h, alpha


def cut(w, h, alpha):
    """A flat preview in the shape outline() gives: the mark in the middle of what is left of the picture, and smaller by as much. The
    first block has to be clear, for the sign; where the shape is solid there, that one corner is round, as a smaller notch would look
    like a fault."""
    whole = sum(alpha)
    x = sum(sum(alpha[px::w]) * (px + 0.5) for px in range(w)) / whole
    y = sum(sum(alpha[py * w:(py + 1) * w]) * (py + 0.5) for py in range(h)) / whole
    out = bytearray(_marked(w, h, lambda _x, _y: False, PREVIEW_PART * math.sqrt(whole / 255 / (w * h)), (x, y)))
    out[3::4] = alpha
    if any(alpha[py * w + px] for py in range(4) for px in range(4)):
        for py in range(CORNER):
            for px in range(CORNER):
                if (CORNER - px - 0.5) ** 2 + (CORNER - py - 0.5) ** 2 > CORNER ** 2:
                    out[(py * w + px) * 4 + 3] = 0
    return bytes(out)


def key_sign(w, h):
    """The console's X button as its own menus draw one, a white disc with the letter in it: (how light each pixel is, how solid), `w` x `h`
    bytes each. The disc fills the picture whatever its shape, as the pane that shows it is a square; its thin dark rim keeps it to
    be seen on any ground. Around it is clear, so the sign's block in the corner is no notch."""
    def share(*pieces):
        return [min(1.0, v) for v in fill(w, h, [[[(x * w / 100, y * h / 100) for x, y in line] for line in piece] for piece in pieces])]
    letter = share([[(24, 23), (39, 23), (76, 77), (61, 77)]], [[(61, 23), (76, 23), (39, 77), (24, 77)]])
    disc, rim = share([_arc(50, 50, 44, 0, 360, steps=60)]), share([_arc(50, 50, 48, 0, 360, steps=60)])
    return bytes(round(255 * d * (1.0 - v)) for d, v in zip(disc, letter)), bytes(round(255 * v) for v in rim)


RIM = 20


def rimmed_icon(number, w, h, part=ICON_PART):
    """An icon with a dark soft rim, `w` x `h` RGBA bytes: for the replay window's picked button, whose pictures are RIM larger on each
    side than those of the button that is not picked. That the room is for a rim, and how light the button is then, is not seen."""
    inner = icon(number, w - 2 * RIM, h - 2 * RIM, part)
    row = w - 2 * RIM
    alpha = bytearray(w * h)
    for y in range(h - 2 * RIM):
        alpha[(y + RIM) * w + RIM:(y + RIM) * w + RIM + row] = inner[y * row:(y + 1) * row]
    out = bytearray()
    for a, g in zip(alpha, soften(alpha, w, h, RIM // 7, 2)):
        out += bytes(GROUND[c] + (WHITE[c] - GROUND[c]) * a // 255 for c in range(3)) + bytes((max(a, min(255, 4 * g)),))
    return bytes(out)


# ---- colour in 4x4 blocks (BC7, written in mode 6 only: two RGBA ends of 7 bits and a shared low bit, 16 four-bit picks) ---
BC7_WEIGHTS = (0, 4, 9, 13, 17, 21, 26, 30, 34, 38, 43, 47, 51, 55, 60, 64)
# Every mode, to read the player's own pictures: (parts, bits that say which division, which channel is swapped with alpha, which picks are
# the alpha's; bits of a colour, of an alpha; low bits an end has for itself, a part's two ends share; bits a pick, a second pick).
BC7_MODES = ((3, 4, 0, 0, 4, 0, 1, 0, 3, 0), (2, 6, 0, 0, 6, 0, 0, 1, 3, 0), (3, 6, 0, 0, 5, 0, 0, 0, 2, 0), (2, 6, 0, 0, 7, 0, 1, 0, 2, 0),
             (1, 0, 2, 1, 5, 6, 0, 0, 2, 3), (1, 0, 2, 0, 7, 8, 0, 0, 2, 2), (1, 0, 0, 0, 7, 7, 1, 0, 4, 0), (2, 6, 0, 0, 5, 5, 1, 0, 2, 0))
BC7_PICKS = {2: (0, 21, 43, 64), 3: (0, 9, 18, 27, 37, 46, 55, 64), 4: BC7_WEIGHTS}
# The format's own tables (the Khronos Data Format Specification's): a block's 64 divisions in two parts, a bit a pixel, and in three, two bits a
# pixel, and the pixel of the second and the third part whose pick is a bit shorter (the first part's is pixel 0).
BC7_TWO = (
    0xcccc, 0x8888, 0xeeee, 0xecc8, 0xc880, 0xfeec, 0xfec8, 0xec80, 0xc800, 0xffec, 0xfe80, 0xe800, 0xffe8, 0xff00, 0xfff0, 0xf000,
    0xf710, 0x008e, 0x7100, 0x08ce, 0x008c, 0x7310, 0x3100, 0x8cce, 0x088c, 0x3110, 0x6666, 0x366c, 0x17e8, 0x0ff0, 0x718e, 0x399c,
    0xaaaa, 0xf0f0, 0x5a5a, 0x33cc, 0x3c3c, 0x55aa, 0x9696, 0xa55a, 0x73ce, 0x13c8, 0x324c, 0x3bdc, 0x6996, 0xc33c, 0x9966, 0x0660,
    0x0272, 0x04e4, 0x4e40, 0x2720, 0xc936, 0x936c, 0x39c6, 0x639c, 0x9336, 0x9cc6, 0x817e, 0xe718, 0xccf0, 0x0fcc, 0x7744, 0xee22,
)
BC7_THREE = (
    0xaa685050, 0x6a5a5040, 0x5a5a4200, 0x5450a0a8, 0xa5a50000, 0xa0a05050, 0x5555a0a0, 0x5a5a5050, 0xaa550000, 0xaa555500, 0xaaaa5500, 0x90909090,
    0x94949494, 0xa4a4a4a4, 0xa9a59450, 0x2a0a4250, 0xa5945040, 0x0a425054, 0xa5a5a500, 0x55a0a0a0, 0xa8a85454, 0x6a6a4040, 0xa4a45000, 0x1a1a0500,
    0x0050a4a4, 0xaaa59090, 0x14696914, 0x69691400, 0xa08585a0, 0xaa821414, 0x50a4a450, 0x6a5a0200, 0xa9a58000, 0x5090a0a8, 0xa8a09050, 0x24242424,
    0x00aa5500, 0x24924924, 0x24499224, 0x50a50a50, 0x500aa550, 0xaaaa4444, 0x66660000, 0xa5a0a5a0, 0x50a050a0, 0x69286928, 0x44aaaa44, 0x66666600,
    0xaa444444, 0x54a854a8, 0x95809580, 0x96969600, 0xa85454a8, 0x80959580, 0xaa141414, 0x96960000, 0xaaaa1414, 0xa05050a0, 0xa0a5a5a0, 0x96000000,
    0x40804080, 0xa9a8a9a8, 0xaaaaaa44, 0x2a4a5254,
)
BC7_SHORT_TWO = bytes.fromhex("0f0f0f0f0f0f0f0f0f0f0f0f0f0f0f0f0f0208020208080f02080202080802020f0f060802080f0f02080202020f0f06060206080f0f02020f0f0f0f0f02020f")
BC7_SHORT_THREE = (bytes.fromhex("03030f0f08030f0f08080606060503030303080f0303060a0508080608050f0f080f0305060a080f0f030f050f0f0f0f030f05050508050a050a080d0f0c0303"),
                   bytes.fromhex("0f0808030f0f03080f0f0f0f0f0f0f080f080f030f080f08030f060a0f0f0a080f030f0a0a08090a060f080f030606080f030f0f0f0f0f0f0f0f0f0f030f0f08"))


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
    """The 16 RGBA pixels of a BC7 block (None: of no mode there is)."""
    bits, at = int.from_bytes(block, "little"), 0

    def take(n):
        nonlocal at
        at += n
        return bits >> (at - n) & (1 << n) - 1
    mode = next((m for m in range(8) if bits >> m & 1), None)
    if mode is None:
        return None
    at = mode + 1
    parts, division, swap, other, colour, alpha, own, shared, first, second = BC7_MODES[mode]
    division, swap, other = take(division), take(swap), take(other)
    ends = [[take(colour) for _e in range(2 * parts)] for _c in range(3)] + [[take(alpha) for _e in range(2 * parts)] if alpha else [255] * 2 * parts]
    low = [take(1) for _e in range(2 * parts)] if own else [p for p in [take(1) for _p in range(parts)] for _e in (0, 1)] if shared else None
    for c, wide in ((0, colour), (1, colour), (2, colour), (3, alpha)):
        if low and wide:
            ends[c], wide = [v << 1 | p for v, p in zip(ends[c], low)], wide + 1
        if wide:
            ends[c] = [(v << 8 - wide) | (v << 8 - wide) >> wide for v in ends[c]]
    short = (0,) if parts == 1 else (0, BC7_SHORT_TWO[division]) if parts == 2 else (0, *(t[division] for t in BC7_SHORT_THREE))
    of_colour = of_alpha = [BC7_PICKS[first][take(first - (i in short))] for i in range(16)]
    if second:
        of_alpha = [BC7_PICKS[second][take(second - (i == 0))] for i in range(16)]
    if other:
        of_colour, of_alpha = of_alpha, of_colour
    out = []
    for i in range(16):
        part = 0 if parts == 1 else BC7_TWO[division] >> i & 1 if parts == 2 else BC7_THREE[division] >> 2 * i & 3
        px = [((64 - w) * e[2 * part] + w * e[2 * part + 1] + 32) >> 6 for e, w in zip(ends, (of_colour[i],) * 3 + (of_alpha[i],))]
        if swap:
            px[swap - 1], px[3] = px[3], px[swap - 1]
        out.append(tuple(px))
    return out


def bc7_encode(rgba, w, h):
    """Rows of blocks ((w + 3) // 4 of 16 bytes each) for `w` x `h` RGBA pixels; past an edge the edge repeats."""
    out = bytearray()
    seen = {}
    for by in range(0, h, 4):
        for bx in range(0, w, 4):
            px = []
            for j in range(4):
                row = min(by + j, h - 1) * w
                for i in range(4):
                    at = (row + min(bx + i, w - 1)) * 4
                    px.append(tuple(rgba[at:at + 4]))
            px = tuple(px)
            if px not in seen:   # (most of the picture: one colour a block, or the same stripes again)
                seen[px] = bc7_block(px)
            out += seen[px]
    return bytes(out)


def bc7_decode(data, w, h):
    """`w` x `h` RGBA bytes of the blocks (one of no mode there is stays clear)."""
    bw = (w + 3) // 4
    out, seen = bytearray(w * h * 4), {}
    for by in range((h + 3) // 4):
        for bx in range(bw):
            block = bytes(data[(by * bw + bx) * 16:(by * bw + bx) * 16 + 16])
            vals = seen[block] if block in seen else seen.setdefault(block, bc7_values(block))
            for j in range(4):
                for i in range(4):
                    if vals and by * 4 + j < h and bx * 4 + i < w:
                        at = ((by * 4 + j) * w + bx * 4 + i) * 4
                        out[at:at + 4] = bytes(vals[j * 4 + i])
    return bytes(out)


def _mark_block():
    """The preview's first block (its top left corner, clear): a sign the runtime knows the picture by as the game
    draws it (runtime/hle_door.h door_sign), so it can tell that the button is the picked one. Mode 6, both ends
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
# other, so it says least about which button is picked. 3 is the challenger's: the menu's script shows that button only
# while a beaten challenger waits for another fight, so the level's other eight are what a player sees as a rule:
#   1 Classic Mode, 2 amiibo, 4 Stage Builder, 5 Home-Run Contest, 6 Mii Fighter, 7 Mob Smash, 8 Training, 9 VR.
# OpenSmash's own row (tools/menu_level.py ENTRIES) has pictures of its own with ROW_SIGN + n for its five tiles, 10 Mods, 11 Way to play,
# 12 Profile, 13 Manage install and 14 News, which nothing else shows; 15 and 16 are free. Its
# button in Online > Smash has 18, the one in Vault > Replays 17, the game's three tiles in Options that are ours 21 (display), 19 (controls) and
# 24 (online), the shortcut that is there without them 20, the letter in the side bar 22, and the open side bar itself 23 (menu_level.py ONLINE_SIGN, VAULT_SIGN, OPTION_TILES,
# OPTIONS_SIGN, BAR_SIGN, BAR_OPEN_SIGN; runtime/hle_door.h). Our row in Options > Smash has 25, 26 and 27 for its three choices and
# 28 while the runtime may put it right (menu_level.py FPS_SIGNS, FPS_ASK_SIGN). 30 is no button's: the red mark on the side bar's letter, which
# the runtime shows or not (menu_level.py UNREAD_SIGN; runtime/gpu_texture.h DOOR_DOT).
LEVEL_PREVIEWS = tuple(f"other_top_preview_{n}^u" for n in ("standard", "amiibo", "challengers", "edit_stage", "homerun",
                                                            "make_miifighter", "sparring", "training", "vr"))


ROW_SIGN = 9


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
    """(width, height, bytes) of a picture of the layout: one byte a pixel (BC4) or RGBA (BC7)."""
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


def recoloured(bntx, name, change):
    """The bytes of the picture `name` in other colours: change((r, g, b), 0 to 255) gives the new one, how solid a pixel is stays. A block
    it changes nothing of stays the game's, bit for bit."""
    w, h, bh, at, size, block = _one_level(bntx, name, BC7_SRGB)
    row, rows = (w + 3) // 4 * block, (h + 3) // 4
    out, blocks, colours = bytearray(from_block_linear(bntx[at:at + size], row, rows, bh)), {}, {}
    for i in range(0, len(out), 16):
        was = bytes(out[i:i + 16])
        if was not in blocks:
            blocks[was], px = was, bc7_values(was)
            if px and any(p[3] for p in px):
                # (a clear pixel gets the colour of the most solid one: both then lie better on the one line of colours mode 6 has)
                solid = max(px, key=lambda p: p[3])
                new = []
                for p in px:
                    c = (p if p[3] else solid)[:3]
                    new.append((*(colours[c] if c in colours else colours.setdefault(c, tuple(change(c)))), p[3]))
                if any(abs(a - b) > 1 for p, n in zip(px, new) if p[3] for a, b in zip(p, n)):
                    blocks[was] = bc7_block(new)
        out[i:i + 16] = blocks[was]
    return to_block_linear(out, row, rows, bh)


def picture_like(bntx, like, number, large=False, draw=None, rim=False, key=False, clear=False, part=ICON_PART, place=0):
    """The bytes of a new picture of the size and format of the picture `like`: the icon of page `number`, or (large) its
    row_preview with the sign of the row's tile `place`, or (draw: strip, card) that drawing with the sign `number`, which no entry has to do with, or (key) key_sign with
    that sign, in BC5: the sign's block is clear there too, as its second half, the alpha's, is zeros but for a number no pixel picks; clear: such a
    one with nothing on it but the sign. An icon is
    white with the drawing as its alpha: a BC4 one is its alpha alone, a BC5 one white and alpha, as the menu's own icons of those
    formats are; rim: one in colour has a dark rim (rimmed_icon); part: how large it is in the picture (icon)."""
    found = textures(bntx).get(like)
    fmt = found[0] if found else 0
    if (large or draw) and fmt != BC7_SRGB or (key or clear) and fmt != BC5_UNORM or fmt not in (BC4_UNORM, BC5_UNORM, BC7_SRGB):
        raise Error(f"the picture {like} is " + (f"of another format ({fmt:#x})" if found else "not there"))
    _name, w, h, levels, bh, _at, size = like, *found[1:]
    block = 8 if fmt == BC4_UNORM else 16
    row, rows = (w + 3) // 4 * block, (h + 3) // 4
    if levels != 1 or w < 16 or h < 16 or size != _level(row, rows, bh)[1]:
        raise Error(f"the picture {like} is not as the game's is ({w} x {h}, {levels} levels, {size} bytes)")
    if draw:
        blocks = sign(number) + bc7_encode(draw(w, h), w, h)[16:]
    elif key:
        light, solid = (bc4_encode(p, w, h) for p in key_sign(w, h))
        blocks = sign(number) + b"".join(light[i:i + 8] + solid[i:i + 8] for i in range(8, len(light), 8))
    elif clear:
        blocks = sign(number) + bytes(row * rows - 16)
    elif large:
        blocks = bc7_encode(row_preview(number, w, h), w, h)
        blocks = (sign(ROW_SIGN + place) if place else blocks[:16]) + blocks[16:]
    elif rim and fmt == BC7_SRGB and min(w, h) > 4 * RIM:
        blocks = bc7_encode(rimmed_icon(number, w, h, part), w, h)
    else:
        alpha = icon(number, w, h, part)
        if fmt == BC7_SRGB:
            blocks = bc7_encode(b"".join(b"\xff\xff\xff" + bytes((a,)) for a in alpha), w, h)
        else:
            blocks = bc4_encode(alpha, w, h)
            if fmt == BC5_UNORM:
                white = bc4_block([255] * 16)
                blocks = b"".join(white + blocks[i:i + 8] for i in range(0, len(blocks), 8))
    return to_block_linear(blocks, row, rows, bh)


# ---- new pictures in the layout's (BNTX) ----------------------------------------------------------------------------------
# The file has a list of the pictures' entries, a dictionary of their names (a tree the game walks bit by bit) and a table
# of every place that holds an address, by which the game turns them into pointers as it loads the file. All three are made
# again for new pictures. Formats: public layout tools' documentation; what is read of the player's own file is checked on
# it first (each name found by its dictionary, each address in the table), and a file that differs is refused.
def clear_sign(bntx, like, number):
    """The bytes of a clear BC7 picture with the sign `number`, of the size of the BC4 picture `like` in pixels and in bytes: a small one, whose
    lines both formats fill up to the same length. For a layout with no picture of 16 bytes a block to make one after (the side bar's); in_colour
    then says what it is."""
    w, h, bh, _at, size, _block = _one_level(bntx, like)
    row, rows = (w + 3) // 4 * 16, (h + 3) // 4
    if _level(row, rows, bh)[1] != size:
        raise Error(f"the picture {like} is too large to make a sign after ({w} x {h})")
    return to_block_linear(sign(number) + sign(0) * ((w + 3) // 4 * rows - 1), row, rows, bh)


def in_colour(bntx, names):
    """`bntx` with the pictures `names` said to be BC7, each channel read as itself (public BNTX tools' documentation: the format at 0x1C of
    an entry, where its red, green, blue and alpha come from at 0x58, 2 to 5 being the picture's own four)."""
    out, left = bytearray(bntx), set(names)
    count, table = struct.unpack_from("<I", out, 0x24)[0], struct.unpack_from("<q", out, 0x28)[0]
    for name, at in zip(textures(out), struct.unpack_from(f"<{count}q", out, table)):
        if name in left:
            left.remove(name)
            struct.pack_into("<I", out, at + 0x1C, BC7_SRGB)
            out[at + 0x58:at + 0x5C] = bytes((2, 3, 4, 5))
    if left:
        raise Error("no picture " + ", ".join(sorted(left)))
    return bytes(out)


def coloured_after(bntx, like, name, number, draw):
    """`bntx` with a picture `name` in colour more, with the sign `number`, as many bytes as the BC4 picture `like` and half as wide: a block of
    BC7 has twice the bytes of one of BC4, so the rows are as long as they were and the entry is right but for its format and width.
    draw(w, h): its RGBA. For a layout that has no picture in colour to make one after."""
    w, h, bh, _at, _size, _block = _one_level(bntx, like)
    if w % 8:
        raise Error(f"the picture {like} has no width to halve ({w})")
    blocks = sign(number) + bc7_encode(draw(w // 2, h), w // 2, h)[16:]
    made = add_pictures(bntx, [(name, like, to_block_linear(blocks, w // 8 * 16, (h + 3) // 4, bh))])
    made = bytearray(in_colour(made, [name]))
    entry = struct.unpack_from("<q", made, struct.unpack_from("<q", made, 0x28)[0] + 8 * list(textures(made)).index(name))[0]
    struct.pack_into("<i", made, entry + 0x24, w // 2)
    return bytes(made)


PAGE = 0x1000                                   # (the pictures' memory is given to the GPU by pages)


def _bit(key, n):
    """Bit `n` of a name, counted from its last letter's lowest."""
    return key[-1 - (n >> 3)] >> (n & 7) & 1 if n >> 3 < len(key) else 0


def dictionary_find(nodes, key):
    """The number of the node the tree leads to for `key`; nodes: [(bit, left, right)], the first the root (bit -1)."""
    at, to = 0, nodes[0][1]
    for _ in range(len(nodes) + 1):
        if nodes[at][0] >= nodes[to][0]:
            return to
        at, to = to, nodes[to][1 + _bit(key, nodes[to][0])]
    raise Error("the pictures' dictionary goes round in a circle")


def dictionary(keys):
    """The nodes for `keys` (bytes), in their order after the root."""
    nodes = [[-1, 0, 0]]
    all_keys = [b""] + list(keys)
    for i, key in enumerate(keys, 1):
        near = all_keys[dictionary_find(nodes, key)]
        bit = next((n for n in range(8 * max(len(key), len(near))) if _bit(key, n) != _bit(near, n)), None)
        if bit is None:
            raise Error(f"two pictures named {key.decode('latin-1')}")
        at, side, to = 0, 1, nodes[0][1]
        while nodes[at][0] < nodes[to][0] < bit:
            at, side = to, 1 + _bit(key, nodes[to][0])
            to = nodes[at][side]
        node = [bit, to, to]
        node[1 + _bit(key, bit)] = i
        nodes.append(node)
        nodes[at][side] = i
    return [tuple(n) for n in nodes]


def _address_table(bntx, at):
    """[(start, size, [the places that hold an address in it])] of the table of addresses at `at`."""
    if at + 16 > len(bntx) or bntx[at:at + 4] != b"_RLT" or struct.unpack_from("<I", bntx, at + 4)[0] != at:
        raise Error("the layout's pictures have no table of addresses where it should be")
    many = struct.unpack_from("<I", bntx, at + 8)[0]
    first, out = at + 16 + 24 * many, []
    if many < 2 or first > len(bntx):
        raise Error("the table of addresses is not as this knows it")
    for i in range(many):
        _pointer, start, size, index, count = struct.unpack_from("<QIIII", bntx, at + 16 + 24 * i)
        places = []
        for k in range(index, index + count):
            place, groups, each, gap = struct.unpack_from("<IHBB", bntx, first + 8 * k)
            for _ in range(groups):
                places += range(place, place + 8 * each, 8)
                place += 8 * (each + gap)
        if places and max(places) + 8 > at:
            raise Error("the table of addresses names a place outside the file")
        out.append((start, size, places))
    return out


def add_pictures(bntx, new):
    """`bntx` with pictures added: new = [(name, the picture it is made after, its bytes)]. A new one is a copy of the
    other's entry (size, format, how its channels are read) with a name and bytes of its own."""
    def u32(at):
        return struct.unpack_from("<I", bntx, at)[0]

    def u64(at):
        return struct.unpack_from("<Q", bntx, at)[0]

    old = textures(bntx)
    count, table_at = u32(0x24), u32(0x18)
    list_at, data_at, dict_at = u64(0x28), u64(0x30), u64(0x38)
    parts = _address_table(bntx, table_at)
    entries = [u64(list_at + 8 * i) for i in range(count)]
    names = [n.encode() for n in old]
    if len(old) != count or u32(0x1C) != len(bntx) or bntx[data_at:data_at + 4] != b"BRTD" or bntx[dict_at:dict_at + 4] not in (b"_DIC", bytes(4)) \
            or u32(dict_at + 4) != count or max(entries + [list_at, dict_at]) >= data_at or data_at >= table_at:
        raise Error("the layout's pictures are not put together as this knows them")
    nodes = [struct.unpack_from("<iHH", bntx, dict_at + 8 + 16 * i) for i in range(count + 1)]
    if max(max(n[1:]) for n in nodes) > count or [dictionary_find(nodes, n) for n in names] != list(range(1, count + 1)):
        raise Error("the pictures' dictionary is not read as the game reads it")
    in_part = {place: i for i, (_s, _z, places) in enumerate(parts) for place in places}
    needed = [0x28, 0x30, 0x38] + [list_at + 8 * i for i in range(count)] + [e + o for e in entries for o in (0x60, 0x70)]
    if any(place not in in_part for place in needed) or any(z for _s, z, _p in parts[2:]) or parts[0][0] != 0 \
            or not parts[0][1] <= parts[1][0] <= data_at + PAGE or parts[1][0] < data_at or sum(parts[1][:2]) > table_at:
        raise Error("the pictures' table of addresses is not as this knows it")
    starts = sorted({*entries, list_at, dict_at, data_at, *(u64(p) for p in (0x28, 0x30, 0x38))})
    by_name = dict(zip(old, entries))

    # what goes in before the pictures' bytes: names, entries, the list and the dictionary
    more, places = bytearray(), {i: [] for i in range(len(parts))}

    def here(align=8):
        more.extend(bytes(-(data_at + len(more)) % align))
        return data_at + len(more)
    first_data = -(-table_at // PAGE) * PAGE    # (before the shift: all of them move by the same whole pages)
    data, where_name, where_entry, later = bytearray(), [], [], []
    for name, like, _bytes in new:
        where_name.append(here())
        more += struct.pack("<H", len(name)) + name.encode() + b"\0"
    for (name, like, pixels), name_at in zip(new, where_name):
        if like not in old or len(pixels) != old[like][6]:
            raise Error(f"no picture {like} to make {name} after")
        src = by_name[like]
        levels_at = u64(src + 0x70)
        size = -(-min(next(s for s in starts if s > src) - src, max(u32(src + 8), levels_at + 8 - src)) // 8) * 8
        if not src < levels_at < src + size <= src + PAGE or levels_at not in in_part:
            raise Error(f"the entry of the picture {like} is not as this knows it")
        at = here(16)
        more += bntx[src:src + size]
        base = len(more) - size
        struct.pack_into("<I", more, base + 4, 0)   # (the next block: ours are in no chain)
        for place in range(src, src + size, 8):
            if place not in in_part:
                continue
            value = u64(place)
            if place == src + 0x60:
                value = name_at
            elif place == levels_at:
                data += bytes(-len(data) % PAGE)
                value = first_data + len(data)
                data += pixels
                later.append(base + place - src)
            elif src <= value < src + size:
                value += at - src
            struct.pack_into("<Q", more, base + place - src, value)
            places[in_part[place]].append(at + place - src)
        where_entry.append(at)
    new_list = here()
    more += struct.pack(f"<{count + len(new)}Q", *entries, *where_entry)
    places[in_part[list_at]] += [new_list + 8 * i for i in range(count + len(new))]
    new_dict = here()
    tree = dictionary(names + [n.encode() for n, _l, _b in new])
    keys = [u64(dict_at + 16)] + [u64(e + 0x60) for e in entries] + where_name
    more += bntx[dict_at:dict_at + 4] + struct.pack("<I", len(tree) - 1)
    more += b"".join(struct.pack("<iHHQ", *node, key) for node, key in zip(tree, keys))
    places[in_part[0x38]] += [new_dict + 16 + 16 * i for i in range(len(tree))]
    more += bytes(-len(more) % PAGE)
    data += bytes(-len(data) % PAGE)
    shift, grow = len(more), len(data) + first_data - table_at
    for at in later:   # (ours name places after the shift; the others are moved below)
        struct.pack_into("<Q", more, at, struct.unpack_from("<Q", more, at)[0] + shift)

    head, tail = bytearray(bntx[:data_at]), bytearray(bntx[data_at:table_at])
    for place in in_part:
        value = u64(place)
        if value >= data_at:
            part, base = (head, 0) if place < data_at else (tail, data_at)
            struct.pack_into("<Q", part, place - base, value + shift)
    struct.pack_into("<I", head, 0x24, count + len(new))
    struct.pack_into("<Q", head, 0x28, new_list)
    struct.pack_into("<Q", head, 0x38, new_dict)
    for at in entries:   # (each tells how far the next block is: the last one, the pictures')
        if u32(at + 4) and at + u32(at + 4) >= data_at:
            struct.pack_into("<I", head, at + 4, u32(at + 4) + shift)
    step, size = struct.unpack_from("<II", tail, 4)
    struct.pack_into("<II", tail, 4, step + grow if step else 0, size + grow)
    out = head + more + tail + bytes(first_data - table_at) + data
    table = len(out)
    lines, sections, index = b"", b"", 0
    for i, (start, size, was) in enumerate(parts):
        every = sorted([p if p < data_at else p + shift for p in was] + places[i])
        start, size = (start, size + shift) if i == 0 else (start + shift, table - start - shift) if i == 1 else (start and table, 0)
        sections += struct.pack("<QIIII", 0, start, size, index, len(every))
        lines += b"".join(struct.pack("<IHBB", p, 1, 1, 0) for p in every)
        index += len(every)
    out += b"_RLT" + struct.pack("<III", table, len(parts), 0) + sections + lines
    struct.pack_into("<I", out, 0x18, table)
    struct.pack_into("<I", out, 0x1C, len(out))
    return bytes(out)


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


# ---- the texts, in the game's language ------------------------------------------------------------------------------------
# The game keeps a text file for each region (tools/mods.py REGIONS) and reads the one of its language. A patch named
# <name>+<region>.xmsbt is that file's alone, with ARCropolis and without, so each region is given its own words and nothing
# here has to know the language: it may even be changed in the game's own options. A region that is not named gets English.
LANGUAGE_OF = {"jp_ja": "ja", "us_fr": "fr", "eu_fr": "fr", "us_es": "es", "eu_es": "es", "eu_de": "de", "kr_ko": "ko", "zh_cn": "zh-CN"}
LOCALES = os.path.join(os.path.dirname(os.path.dirname(os.path.abspath(__file__))), "locales")
# The launcher's own translations (locales/*.json) come first in every other text. Here is what they do not have, and the few
# names that would not fit their button as they are there: "\n" where a name goes on two lines, a shorter word for News.
WORDS = {
    HELP: {
        "de": "Mods, Spielweise, News und mehr", "es": "Mods, forma de jugar, noticias y más", "fr": "Mods, façon de jouer, actualités et plus",
        "ja": "MOD、遊び方、ニュースなど", "ko": "모드, 플레이 방식, 소식 등", "zh-CN": "模组、游玩方式、新闻等"},
    "See your profile and sign in.": {
        "de": "Profil ansehen und anmelden.", "es": "Mira tu perfil e inicia sesión.", "fr": "Voir le profil et se connecter.",
        "ja": "プロフィールの確認とログイン。", "ko": "프로필을 보고 로그인합니다.", "zh-CN": "查看个人资料并登录。"},
    "Update or repair OpenSmash.": {
        "de": "OpenSmash aktualisieren oder reparieren.", "es": "Actualiza o repara OpenSmash.", "fr": "Mettre à jour ou réparer OpenSmash.",
        "ja": "OpenSmashを更新、修復します。", "ko": "OpenSmash를 업데이트하거나 복구합니다.", "zh-CN": "更新或修复OpenSmash。"},
    "Host or join a private room.": {
        "de": "Einen privaten Raum eröffnen oder betreten.", "es": "Crea una sala privada o entra en una.",
        "fr": "Créer ou rejoindre un salon privé.", "ja": "プライベートルームを作るか、参加します。",
        "ko": "비공개 방을 만들거나 참가합니다.", "zh-CN": "创建或加入私人房间。"},
    "Way to\nplay": {"es": "Forma\nde jugar", "fr": "Façon\nde jouer", "ko": "플레이\n방식"},
    "Manage\nInstall": {"de": "Installation\nverwalten", "es": "Gestionar\ninstalación", "fr": "Gérer\nl'installation", "ja": "インストール\nを管理", "ko": "설치\n관리", "zh-CN": "管理\n安装"},
    "News": {"de": "News"},
    "Rooms": {"de": "Räume", "es": "Salas", "fr": "Salons", "ja": "ルーム", "ko": "방"},
    # (on two lines, as the button beside it has its name; the Japanese one is shorter than the launcher's, which would not fit)
    "Private\nroom": {"de": "Privater\nRaum", "es": "Sala\nprivada", "fr": "Salon\nprivé", "ja": "専用\nルーム", "ko": "비공개\n방"},
    # (in the game's replay window, beside its own replays: whose they are; on one line, and Spanish short enough for it)
    "OpenSmash replays": {
        "de": "OpenSmash-Replays", "es": "Replays OpenSmash", "fr": "Replays OpenSmash", "ja": "OpenSmashリプレイ",
        "ko": "OpenSmash 리플레이", "zh-CN": "OpenSmash回放"},
    # (in the game's Options, which are settings too; "Settings" as the launcher's translations have it)
    "OpenSmash settings": {
        "de": "OpenSmash-Einstellungen", "es": "Ajustes de OpenSmash", "fr": "Paramètres OpenSmash", "ja": "OpenSmash設定",
        "ko": "OpenSmash 설정", "zh-CN": "OpenSmash设置"},
    # (a row of the game's Options > Smash: French shorter than the launcher's, for the room before the row's choices)
    "Show FPS": {"fr": "Voir les FPS"},
    "Show the frame rate while playing.": {
        "de": "Zeigt die Bildrate beim Spielen an.", "es": "Muestra los fotogramas por segundo durante la partida.",
        "fr": "Afficher la fréquence d'images pendant le jeu.", "ja": "プレイ中にフレームレートを表示します。",
        "ko": "플레이 중 프레임 속도를 표시합니다.", "zh-CN": "游戏时显示帧率。"},
    "Change the window, picture and frame rate.": {
        "de": "Fenster, Bild und Bildrate ändern.", "es": "Cambia la ventana, la imagen y los fotogramas.",
        "fr": "Modifier la fenêtre, l'image et la fréquence d'images.", "ja": "ウィンドウ、画質、フレームレートを変更します。",
        "ko": "창, 화질, 프레임 속도를 바꿉니다.", "zh-CN": "更改窗口、画面和帧率。"},
    "Set up controllers, keys and button actions.": {
        "de": "Controller, Tastatur und Tastenaktionen einrichten.", "es": "Configura los mandos, el teclado y los botones.",
        "fr": "Régler les manettes, le clavier et les actions des boutons.", "ja": "コントローラー、キー、ボタンの操作を設定します。",
        "ko": "컨트롤러, 키, 버튼 동작을 설정합니다.", "zh-CN": "设置手柄、键盘和按键功能。"},
    "Set your name, online profile and connection.": {
        "de": "Name, Online-Profil und Verbindung einstellen.", "es": "Configura tu nombre, tu perfil en línea y la conexión.",
        "fr": "Régler le nom, le profil en ligne et la connexion.", "ja": "名前、オンラインプロフィール、接続を設定します。",
        "ko": "이름, 온라인 프로필, 연결을 설정합니다.", "zh-CN": "设置名字、在线资料和连接。"},
}
# These take the place of a line of the game's under a name that stays the game's. In a language we have no words in (Dutch, Italian, Russian,
# Chinese of Taiwan) its own line stays, as an English one under a name in that language would look like a mistake.
ENGLISH = ("us_en", "eu_en")
SOUND_RESET = "Return sound options to default?"
OR_THEIRS = ("Set up controllers, keys and button actions.", "Set your name, online profile and connection.", SOUND_RESET)
# That one is asked in the game's Options > Sound (tools/menu_level.py reset_labels). In other languages it is the launcher's line of the same
# meaning, asked: the screen it lies over says that it is about the sound.
RESET_LINE = "Back to the defaults"
ASKED = {"de": "{0}?", "es": "¿{0}?", "fr": "{0} ?", "ja": "{0}？", "ko": "{0}?", "zh-CN": "{0}？"}


def catalog(language):
    """The launcher's translations into `language`, {} without them (a copy of the tools alone)."""
    try:
        with open(os.path.join(LOCALES, language + ".json"), encoding="utf-8") as f:
            return json.load(f)["messages"]
    except (OSError, ValueError, KeyError):
        return {}


def say(text, language, words):
    """`text` in `language` (None: English); words: its catalog. As it is where nobody has translated it."""
    if text == SOUND_RESET and language in ASKED and words.get(RESET_LINE):
        return ASKED[language].format(words[RESET_LINE])
    return WORDS.get(text, {}).get(language) or words.get(text.replace("\n", " ")) or text


def text_patch(more=(), region=None, button=True):
    """The two texts (button: without it not these), and `more` (label, text) of the row (tools/menu_level.py), as a patch of
    msg_menu.msbt (.xmsbt: tools/msbt.py, ARCropolis) in `region`'s language."""
    language = LANGUAGE_OF.get(region)
    words = catalog(language) if language else {}
    if region and region not in ENGLISH:
        more = [(label, text) for label, text in more if text not in OR_THEIRS or say(text, language, words) != text]
    entries = "".join(f'\t<entry label="{label}">\n\t\t<text>{escape(say(text, language, words))}</text>\n\t</entry>\n'
                      for label, text in (*(((NAME_LABEL, NAME), (HELP_LABEL, HELP)) if button else ()), *more))
    return ('<?xml version="1.0" encoding="utf-16"?>\n<xmsbt>\n' + entries + "</xmsbt>\n").encode("utf-16")


def text_files(more=(), regions=(), button=True, text=TEXT):
    """[(data.arc path, text_patch)]: one for each of `regions`, none beside them for all (ARCropolis has no order between a
    region's patch and a general one); without regions the one for a game with a single text. text: the patch's own path, for another of the game's text files."""
    stem, ext = os.path.splitext(text)
    return [(f"{stem}+{r}{ext}", text_patch(more, r, button)) for r in regions] or [(text, text_patch(more, None, button))]


def write_mod(folder, layout, level=False, more=None, regions=()):
    """The button's files into `folder`. layout: the main menu's; None: no button, only what `more` gives. level: with the signs of
    the Games & More level's pictures; more: what adds to the layout and says what goes with it, (the layout) -> (the layout, its
    texts, [(path, bytes)] of the menu's joined scripts and other screens' layouts) (tools/mods.py menu_button); regions: the
    regions the game has texts for."""
    made_layout, texts, others = None if layout is None else make_layout(layout, level), (), ()
    if more:
        made_layout, texts, others = more(made_layout)
    made = [(LAYOUT, made_layout)] if layout is not None else []
    made += [*text_files(texts, regions, layout is not None), *others] if made or others else []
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
