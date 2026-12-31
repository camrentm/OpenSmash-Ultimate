"""OpenSmash's own row in the main menu (SSBU_MENU_LEVEL=1, text): tools/menu_level.py join_other and add_row, the new pictures
of tools/menu_button.py, and tools/mods.py's use of them. Made-up scripts, layouts and pictures of the game's formats, no game
data.
  - where lua5.3 and luac5.3 are installed: the menu's flow played over a small menu of our own (top level, a level, back) with
    the two joined scripts: opened by the game's own button every call is the one the original makes, in its order; opened by
    OpenSmash's, the panes, animations, texts and buttons are ours, and by the game's button again they are the game's;
  - new pictures in a picture file with its dictionary and table of addresses: every name found as the game looks for it, each
    address in the table, the old pictures byte for byte as they were; files that are not so are refused;
  - the row in a made-up layout archive: ours beside the originals, which stay as they were; what is missing is said;
  - names as long as their place allows, with no closing zero, in every kind of place there is (the game has such ones);
  - the five tiles: their places, that none covers another and each is found by the cursor, and what is left where they can't be moved;
  - the row's own place and zoom in the menu, reckoned as the console does it;
  - the row's own colour: our copy of the background and our tile alone, with its frame, its cursor's rim and its name, Online's and
    Games & More's as they were, the shop's where it can't be made, and how far the menu's buttons and the name stand out on it;
  - the texts in each region's language;
  - whole starts on both routes and what is left when the layout can't take the row."""
import cmath
import json
import math
import os
import shutil
import struct
import subprocess
import sys
import tempfile
import unittest
from pathlib import Path
from unittest import mock

ROOT = os.path.dirname(os.path.dirname(os.path.abspath(__file__)))
sys.path.insert(0, os.path.join(ROOT, 'tools'))
sys.path.insert(0, os.path.join(ROOT, 'tools', 'dev'))
import css_layout  # noqa: E402
import main_menu_probe as probe  # noqa: E402
import menu_button as mb  # noqa: E402
import menu_level as ml  # noqa: E402
import mods  # noqa: E402
import msbt  # noqa: E402
import test_menu_button as tmb  # noqa: E402
from test_css_layout import content, section, tag, target  # noqa: E402

BTN = [e[2] for e in ml.ENTRIES]
# (the game's nine buttons: the pane's number, the layout it uses, its place and size)
THEIRS = ((0, 'other_top_btn3_00', (-48, 268), 1), (1, 'other_top_btn3_01', (-304, 6), 1), (2, 'other_top_btn3_02', (80, 6), 1), (3, 'other_top_btn3_03', (-332, -196), 1),
          (4, 'other_top_btn3_04', (-24, -197), 1), (5, 'other_top_btn3_06', (596, -284), 0.95), (6, 'other_top_btn3_05', (386, -197), 1),
          (7, 'p3_other_top_btn3_07', (577, 439), 0.92), (8, 'p5_other_top_btn3_07', (453, 6), 1))
LOGO = 'other_top_btn3_04'                      # (amiibo's: a logo in place of a text)
THERE = BTN + ['other_top_btn3_02', LOGO]       # (the ones the made-up archive has whole)
ANIMS = ('BlinkOff', 'BlinkOn', 'Decide', 'Disable', 'OnOff', 'SelectOff', 'SelectOn')
PAGE = 0x1000


# ---- a picture file put together as the console's are -------------------------------------------------------------------
def picture_file(pictures):
    """[(name, format, w, h, levels, block height log2)] with names, a dictionary, entries with room for the game's own
    objects, the pictures' block at the end of a page and the table of addresses last."""
    out = bytearray(0x58 + 0x40)
    out[:8] = b'BNTX' + bytes(4)
    struct.pack_into('<IHBBIHH', out, 8, 0x00040000, 0xFEFF, 12, 64, 0, 0, 0x100)
    out[0x20:0x24] = b'NX  '
    n = len(pictures)
    struct.pack_into('<I', out, 0x24, n)
    first, second = [0x28, 0x38, 0x40], [0x30]
    struct.pack_into('<Q', out, 0x40, 0x58)
    listed = len(out)
    struct.pack_into('<Q', out, 0x28, listed)
    first += [listed + 8 * i for i in range(n)]
    out += bytes(8 * n)
    out += bytes(-len(out) % 16)
    blocks = [len(out)]
    out += b'_STR' + bytes(12) + struct.pack('<I', n) + bytes(4)
    where = []
    empty = len(out) - 4
    for name, *_ in pictures:
        where.append(len(out))
        out += struct.pack('<H', len(name)) + name.encode() + b'\0'
        out += bytes(len(out) % 2)
    out += bytes(-len(out) % 8)
    struct.pack_into('<Q', out, 0x38, len(out))
    out += b'_DIC' + struct.pack('<I', n)
    for (bit, left, right), key in zip(mb.dictionary([p[0].encode() for p in pictures]), [empty] + where):
        first.append(len(out) + 8)
        out += struct.pack('<iHHQ', bit, left, right, key)
    pointers = []
    for i, (name, fmt, w, h, levels, bh) in enumerate(pictures):
        out += bytes(-len(out) % 16)
        at = len(out)
        blocks.append(at)
        struct.pack_into('<Q', out, listed + 8 * i, at)
        info = bytearray(0x2A8)
        info[:4] = b'BRTI'
        struct.pack_into('<H', info, 0x16, levels)
        struct.pack_into('<IIiiiiI', info, 0x1C, fmt, 0x20, w, h, 1, 1, bh)
        size = mb._level((w + 3) // 4 * (8 if fmt == mb.BC4_UNORM else 16), (h + 3) // 4, bh)[1]
        struct.pack_into('<II', info, 0x50, size, 0x200)
        struct.pack_into('<QQQQQQ', info, 0x60, where[i], 0x20, at + 0x2A0, 0, at + 0xA0, at + 0x1A0)
        first += [at + o for o in (0x60, 0x68, 0x70, 0x80, 0x88)]
        pointers.append((at + 0x2A0, size))
        out += info
    out += bytes((-len(out) - 16) % PAGE)
    data = len(out)
    blocks.append(data)
    struct.pack_into('<Q', out, 0x30, data)
    out += b'BRTD' + bytes(12)
    for i, (at, size) in enumerate(pointers):
        out += bytes(-len(out) % 0x200)
        struct.pack_into('<Q', out, at, len(out))
        second.append(at)
        out += bytes([0x11 * (i % 15 + 1)]) * size
    for a, b in zip(blocks, blocks[1:]):
        struct.pack_into('<II', out, a + 4, b - a, b - a)
    end = len(out)
    out += bytes(-len(out) % PAGE)
    struct.pack_into('<II', out, data + 4, len(out) - data, len(out) - data)
    table = len(out)
    lines = b''.join(struct.pack('<IHBB', p, 1, 1, 0) for p in sorted(first) + sorted(second))
    out += b'_RLT' + struct.pack('<III', table, 2, 0)
    out += struct.pack('<QIIII', 0, 0, data + 16, 0, len(first)) + struct.pack('<QIIII', 0, data + 16, end - data - 16, len(first), len(second)) + lines
    struct.pack_into('<II', out, 0x18, table, len(out))
    return bytes(out)


def game_finds(data, name):
    """The number of the picture `name`, looked up as the console's library does (its own words: the name as one number)."""
    at = struct.unpack_from('<Q', data, 0x38)[0] + 8
    number = int.from_bytes(name.encode(), 'big')

    def node(i):
        return struct.unpack_from('<iHHQ', data, at + 16 * i)
    a, b = node(0), node(0)[1]
    while a[0] < node(b)[0]:
        a = node(b)
        b = a[2] if number >> a[0] & 1 else a[1]
    key = node(b)[3]
    return b - 1 if data[key + 2:key + 2 + struct.unpack_from('<H', data, key)[0]].decode() == name else None


class NewPictures(unittest.TestCase):
    PICTURES = [('a_icon^s', mb.BC4_UNORM, 40, 24, 1, 1), ('a_icon^t', mb.BC5_UNORM, 24, 40, 1, 1), ('b_icon_on^u', mb.BC7_SRGB, 32, 32, 1, 0),
                ('large^u', mb.BC7_SRGB, 44, 108, 1, 2), ('last^s', mb.BC4_UNORM, 64, 64, 1, 2)]

    def check(self, data):
        """Every place the table of addresses names holds an address inside the file, and every picture is found."""
        table = struct.unpack_from('<I', data, 0x18)[0]
        self.assertEqual(struct.unpack_from('<I', data, 0x1C)[0], len(data))
        pages, starts = struct.unpack_from('<Q', data, 0x30)[0] + 16, []
        self.assertEqual(pages % PAGE, 0)
        for part, (start, size, places) in enumerate(mb._address_table(data, table)):
            self.assertEqual(len(places), len(set(places)))
            for p in places:
                value = struct.unpack_from('<Q', data, p)[0]
                self.assertTrue(value < table and (value >= pages - 16) == (part == 1), (hex(p), hex(value)))
            starts.append((start, start + size))
        self.assertEqual((starts[0][0], starts[1][0]), (0, pages))
        self.assertLessEqual(starts[1][1], table)
        for i, name in enumerate(mb.textures(data)):
            self.assertEqual(game_finds(data, name), i)

    def test_added(self):
        before = picture_file(self.PICTURES)
        self.check(before)
        new = [(f'ours_{n}{like[-2:]}', like, mb.picture_like(before, like, n, like == 'large^u'))
               for n, (like, *_r) in enumerate(self.PICTURES, 1)] + [('ours_9^u', 'last^s', mb.picture_like(before, 'last^s', 0))]
        after = mb.add_pictures(before, new)
        self.check(after)
        old, now = mb.textures(before), mb.textures(after)
        self.assertEqual(list(now), list(old) + [n for n, _l, _b in new])
        for name, (*form, at, size) in old.items():
            self.assertEqual((list(now[name][:5]), after[now[name][5]:][:size]), (form, before[at:at + size]))
        entries = struct.unpack_from(f'<{len(now)}Q', after, struct.unpack_from('<Q', after, 0x28)[0])
        self.assertEqual(len({struct.unpack_from('<Q', after, e + 0x80)[0] for e in entries}), len(now))   # (each its own object)
        for name, like, pixels in new:
            self.assertEqual(now[name][:5], old[like][:5])
            self.assertEqual(after[now[name][5]:now[name][5] + now[name][6]], pixels)
            self.assertEqual(now[name][5] % PAGE, 0)
        again = mb.add_pictures(after, [('more^u', 'large^u', mb.picture_like(after, 'large^u', 2, True))])
        self.check(again)

    def test_dictionary_of_many(self):
        names = [f'{a}{b}_{i}^{c}'.encode() for i in range(40) for a, b in (('icon', ''), ('x', 'icon')) for c in 'sut']
        nodes = mb.dictionary(names)
        self.assertEqual([mb.dictionary_find(nodes, n) for n in names], list(range(1, len(names) + 1)))
        with self.assertRaises(mb.Error):
            mb.dictionary([b'a', b'a'])

    def test_refused(self):
        good = picture_file(self.PICTURES)
        table = struct.unpack_from('<I', good, 0x18)[0]
        tree = struct.unpack_from('<Q', good, 0x38)[0]
        one = [('n^s', 'last^s', mb.picture_like(good, 'last^s', 1))]

        def changed(at, data):
            return good[:at] + data + good[at + len(data):]
        for bad, word in ((changed(table, b'_XXX'), 'no table'), (changed(tree + 8 + 16 + 4, bytes(4)), 'dictionary'), (good + b'\0', 'put together'),
                          (changed(table + 16 + 24 + 20, bytes(4)), 'table of addresses')):
            with self.assertRaises(mb.Error) as e:
                mb.add_pictures(bad, one)
            self.assertIn(word, str(e.exception))
        for new in ([('n^s', 'none^s', b'')], [('n^s', 'last^s', b'short')], [('last^s', *one[0][1:])]):
            with self.assertRaises(mb.Error):
                mb.add_pictures(good, new)
        with self.assertRaises(mb.Error):
            mb.picture_like(good, 'last^s', 1, True)

    def test_what_is_drawn(self):
        data = picture_file(self.PICTURES)
        w, h = 44, 108
        linear = mb.from_block_linear(mb.picture_like(data, 'large^u', 5, True, place=3), 11 * 16, 27, 2)
        self.assertEqual(linear[:16], mb.sign(mb.ROW_SIGN + 3))
        got, want = mb.bc7_decode(linear, w, h), mb.row_preview(5, w, h)
        self.assertEqual((want[3], want[(h // 2 * w + 2) * 4 + 3], want[(3 * w - 1) * 4 + 3]), (0, 255, 0))   # (round, cut at the left)
        self.assertLess(sum(abs(a - b) for a, b in zip(got, want)) / len(want), 12)   # (small here: many edges a block)
        self.assertNotIn(mb.picture_like(data, 'large^u', 0, True)[:16], [mb.sign(n) for n in range(20)])   # (the ground says nothing)
        five = mb.from_block_linear(mb.picture_like(data, 'a_icon^t', 1), 6 * 16, 10, 1)
        self.assertEqual({five[i:i + 2] for i in range(0, len(five), 16)}, {b'\xff\xff'})
        self.assertEqual(mb.bc4_decode(b''.join(five[i + 8:i + 16] for i in range(0, len(five), 16)), 24, 40),
                         mb.bc4_decode(mb.bc4_encode(mb.icon(1, 24, 40), 24, 40), 24, 40))
        seen = {mb.icon(n, 60, 50) for n in range(8)}
        self.assertEqual(len(seen), 8)
        for px in seen:
            self.assertEqual(max(px[:60] + px[-60:] + px[::60] + px[59::60]), 0)
            self.assertGreater(sum(v == 255 for v in px), 200)


# ---- a main menu's layout, made up ----------------------------------------------------------------------------------------
def lines(kind, names):
    offs, text = [], b''
    for n in names:
        offs.append(4 * len(names) + len(text))
        text += ml.padded(n)
    return section(kind, struct.pack('<HH', len(names), 0) + struct.pack(f'<{len(names)}I', *offs) + text)


def coloured(name, picture, black, white, floats=0.0):
    """A material with its picture's number and two colours (r, g, b, a); floats: kept as fractions of that."""
    flags, both = 0 if picture is None else 1, (*black, *white)
    colours = struct.pack('<8f', *(v / 255 * floats for v in both)) if floats else bytes(both)
    return name.encode().ljust(28, b'\0') + struct.pack('<IBBxx', flags, bool(floats), 2) + colours + (b'' if picture is None else struct.pack('<HH', picture, 0))


def materials(entries):
    """[(name, the number of its picture or None)], or a material as it is"""
    bodies = [n if isinstance(n, bytes) else coloured(*n, bytes(4), bytes(4)) for n in entries]
    offs, at = [], 12 + 4 * len(bodies)
    for b in bodies:
        offs.append(at)
        at += len(b)
    return section(b'mat1', struct.pack('<HH', len(bodies), 0) + struct.pack(f'<{len(bodies)}I', *offs) + b''.join(bodies))


def pane(kind, name, extra=b'', alpha=255, at=(1.0, 2.0, 0.0), turn=0.0, scale=1.0):
    body = bytearray(0x4C)
    body[0], body[2] = 1, alpha
    body[4:28] = name.encode().ljust(24, b'\0')
    struct.pack_into('<10f', body, 0x24, *at, 0, 0, turn, scale, scale, 144.0, 80.0)
    return section(kind, bytes(body) + extra)


def pic(name, material):
    return pane(b'pic1', name, bytes(16) + struct.pack('<HH', material, 0))


def sheet(name, material, corners, at=(0, 0, 0), height=1080.0):
    """A picture with a colour at each corner."""
    out = bytearray(pane(b'pic1', name, b''.join(map(bytes, corners)) + struct.pack('<HH', material, 0), at=at))
    struct.pack_into('<2f', out, 76, 4000.0, height)
    return bytes(out)


def given(name, layout, pictures):
    """A part that is given pictures of its own: [(pane, material, corners)]."""
    table, own = b'', b''
    first = 0x60 + 0x28 * len(pictures) + len(ml.padded(layout))
    for n, m, corners in pictures:
        table += n.encode().ljust(24, b'\0') + struct.pack('<4B3I', 1, 0, 0, 0, first + len(own), 0, 0)
        own += sheet(n, m, corners)
    return pane(b'prt1', name, struct.pack('<Iff', len(pictures), 1, 1) + table + ml.padded(layout) + own)


def text(name, material, label, font=0):
    return pane(b'txt1', name, struct.pack('<HHHHHBx', 40, 12, material, font, 0, 0x11) + bytes(0x80 - 0x60) + struct.pack('<I', 0x90) + bytes(12) + ml.padded(label))


def with_colours(sec, *corners):
    """A text with the colours of its letters' top and foot."""
    out = bytearray(sec)
    out[0x68:0x70] = b''.join(map(bytes, corners))
    return bytes(out)


def window(name, middle, corners, frames=()):
    """A window: its middle's material and four corners, its frame's materials."""
    table = 0x84 + 4 * len(frames)
    return pane(b'wnd1', name, bytes(16) + struct.pack('<BBxxII', len(frames), 1, 0x70, 0x84) + b''.join(map(bytes, corners)) + struct.pack('<HBB', middle, 0, 0)
                + struct.pack(f'<{len(frames)}I', *(table + 4 * k for k in range(len(frames)))) + b''.join(struct.pack('<HBB', m, 0, 0) for m in frames))


def part(name, layout, props=0, alpha=255, **place):
    return pane(b'prt1', name, struct.pack('<Iff', props, 1, 1) + (LONG[24].encode() + bytes(16)) * props + ml.padded(layout), alpha, **place)


def group(name, panes):
    return section(b'grp1', name.encode().ljust(34, b'\0') + struct.pack('<H', len(panes)) + b''.join(p.encode().ljust(24, b'\0') for p in panes))


# (a name for each width a place has: as long as it can be, so with no zero after it)
LONG = {n: ('a_name_that_fills_all_the_place_it_is_in'[:n - 2] + str(n)) for n in (24, 28, 34)}
IN, OUT = section(b'pas1', b''), section(b'pae1', b'')
DATA = section(b'usd1', bytes(4))


def bflyt(name, *secs):
    secs = (section(b'lyt1', bytes(4) + struct.pack('<4f', 1920, 1080, 0, 0) + ml.padded(name)), *secs)
    body = b''.join(secs)
    return b'FLYT' + struct.pack('<HHIIHH', 0xFEFF, 0x14, 0x09000000, 0x14 + len(body), len(secs), 0) + body


def bflan(name, groups, moves, pictures=()):
    """moves: [(pane or material, [tag])]"""
    text_, offs = b'', []
    for p in pictures:
        offs.append(4 * len(pictures) + len(text_))
        text_ += ml.padded(p)
    front = 0x14 + 4 * len(pictures) + len(text_)
    conts, at = [], front + 4 * len(moves)
    where = []
    for who, tags in moves:
        where.append(at)
        conts.append(content(who, tags))
        at += len(conts[-1])
    pai = section(b'pai1', struct.pack('<HBBHHI', 20, 0, 0, len(pictures), len(moves), front) + struct.pack(f'<{len(offs)}I', *offs) + text_
                  + struct.pack(f'<{len(where)}I', *where) + b''.join(conts))
    raw = ml.padded(name)
    groups = groups + [LONG[28]]
    pat = section(b'pat1', struct.pack('<HHIIHHI', 0, len(groups), 0x1C, 0x1C + len(raw), 0, 20, 0) + raw + b''.join(g.encode().ljust(28, b'\0') for g in groups))
    return b'FLAN' + struct.pack('<HHIIHH', 0xFEFF, 0x14, 0x09000000, 0x14 + len(pat + pai), 2, 0) + pat + pai


def moved_by(index, *keys):
    """A place's target with these keys: (frame, value, slope)."""
    return struct.pack('<BBBBHHI', 0, index, 2, 0, len(keys), 0, 12) + b''.join(struct.pack('<3f', *k) for k in keys)


def shows(at):
    """A tag that picks the picture `at` (a step at frame 0)."""
    return tag(b'FLTP', [struct.pack('<BBBBHHI', 0, 0, 1, 0, 1, 0, 12) + struct.pack('<fHH', 0.0, at, 0)])


def button(name, words):
    """A button's layout: icons, a base, its text (`words`: a list of (pane, label), or none: a logo), its help sign."""
    number = name if name != 'other_top_btn3_05' else 'p2_' + name
    on = '^t' if name in ('p5_other_top_btn3_07', 'other_top_btn3_05') else '^u'
    pictures = [f'{number}_icon_off^s', f'{number}_icon_on{on}', f'{name}_cnr3_c^u'] + ([] if words else [f'{name}_logo_ami_on^u'])
    mats = [('icon_off', 0), ('icon_on', 1), ('baseLT', 2)] + ([(p, None) for p, _l in words] or [('pic_logo_on', 3)])
    mats.append((LONG[28], None))
    inner = []
    for k, (p, label) in enumerate(words):
        inner += [text(p, 3 + k, label), DATA] if len(words) == 1 else [pane(b'pan1', 'nul_' + p), IN, text(p, 3 + k, label), DATA, OUT]
    if not words:
        inner = [pane(b'pan1', 'nul_logo'), IN, pic('pic_logo_on', 3), OUT]
    return bflyt(name, lines(b'txl1', pictures), *([lines(b'fnl1', ['other_font', 'menu_font'][:2 if len(words) == 1 else 1])] if words else []),
                 materials(mats), pane(b'pan1', 'RootPane'), IN,
                 pane(b'pan1', 'enable'), IN, pic('icon_off', 0), pic('icon_on', 1), *inner, OUT, part('set_pats_btn_key_help', 'com_btn_keyhelp_04', 1),
                 pane(b'pan1', LONG[24]), OUT, group('RootGroup', []), group(LONG[34], [LONG[24]]), group('blink_grp', ['icon_on', 'icon_off'] + [p for p, _l in words]))


ZOOM = {0: -500.0, 1: -80.0, 2: 1000.0, 5: -30.0}   # (the menu's place, depth and turn as Games & More is open)
LABELS = {'other_top_btn3_03': 'mnu_oth_top_make_miifighter_02', 'other_top_btn3_05': 'mnu_oth_top_build_stage_02'}
MENU_PARTS = (('set_menu_other', 'other_top', 0), ('set_header_other', 'main_menu_lct_header_title', 5), ('set_menu_preview_other', 'other_top_preview', 0))


ORANGE, PEACH, WHITE = (255, 90, 0, 255), (255, 200, 150, 200), (255, 255, 255, 255)
YELLOW, BROWN = (255, 230, 0, 255), (60, 20, 2, 255)
FRAME = 'a_tiles_frame^u'


def frame_of(w, h):
    """The tile's frame: orange at the top and the left, clear inside, and a grey foot."""
    return b''.join(bytes((230, 170, 90, 255) if y < 4 else (190, 135, 70, 128) if x < 4 else (90, 90, 90, 255) if y >= h - 4 else (0, 0, 0, 0)) for y in range(h) for x in range(w))


def slanted(left):
    """A picture cut by a slanted edge at its left, or at its right."""
    def draw(w, h):
        return b''.join(bytes((90, 160, 40, 255 if (x > (h - y) * 0.4 if left else x < w - (y + 1) * 0.3) else 0)) for y in range(h) for x in range(w))
    return draw


# (what is in the pictures a drawing of ours is made after: their names, how each is drawn; the others have bytes of no meaning)
DRAWN = {FRAME: frame_of, 'online_top_preview_anyone^u': slanted(True), 'colle_popup_image_00^u': slanted(False)}


def filled(data):
    data = bytearray(data)
    for name, draw in DRAWN.items():
        if name in mb.textures(data):
            _f, w, h, _levels, bh, at, size = mb.textures(data)[name]
            data[at:at + size] = mb.to_block_linear(mb.bc7_encode(draw(w, h), w, h), (w + 3) // 4 * 16, (h + 3) // 4, bh)
    return bytes(data)


def ground(name, floats=0.0):
    """A background: two white sheets with colours at their corners, or in their material, and a pattern over them."""
    return bflyt(name, lines(b'txl1', ['com_white32^s', 'a_pattern^s']),
                 materials([coloured('bg', 0, (9, 8, 7, 0), WHITE, floats), coloured('bg_up', 0, (0, 0, 0, 0), ORANGE, floats), coloured('pic', 1, (0, 0, 0, 0), (200, 100, 0, 90), floats)]),
                 pane(b'pan1', 'RootPane', at=(0, 0, 0)), IN, sheet('bg_00', 0, [ORANGE, ORANGE, PEACH, PEACH]), sheet('bg_02', 1, [WHITE] * 4, (0, 872.0, 0), 665.0),
                 sheet('pic_00', 2, [WHITE] * 4), sheet('pic_01', 2, [PEACH] * 4), OUT, group('anim', ['pic_00', 'pic_01']))


def menu_files():
    files, info = {}, []

    def add(name, body, anims=()):
        files[f'blyt/{name}.bflyt'] = body
        for a, data in anims:
            files[f'anim/{name}_{a}.bflan'] = data
        if anims or name == 'main_menu':
            info.extend([name + ('.bflyt' if name == 'main_menu' else ''), *(a for a, _d in anims), ''])
    moves = [(p[0], [tag(b'FLVC', [target(16, 2, 255.0)])]) for p in MENU_PARTS] + [('null_btn_other', [tag(b'FLVC', [target(16, 2, 0.0)])])]

    def zoom(*frames):
        """The menu moved from nothing to ZOOM, or back: the values at the frames, their slopes 1 / 10 of them."""
        return [('menu_anim', [tag(b'FLPA', [moved_by(k, *((float(f), v * by, v / 10) for f, by in frames)) for k, v in ZOOM.items()])])]
    # (the tile's pane is somewhere else in the file than where the menu's coming in leaves it)
    comes = [('eshop', [tag(b'FLPA', [moved_by(0, (0, 900.0, 0), (9, 100.0, 0)), moved_by(1, (0, 0, 0), (9, -500.0, 0))])])]
    add('main_menu', bflyt('main_menu', lines(b'txl1', ['com_white32^s', FRAME]), materials([('bg', 0), (LONG[28], None), coloured('icon', 0, (0, 0, 0, 0), ORANGE), coloured('frame', 1, (0, 0, 0, 0), WHITE)]), pane(b'pan1', 'RootPane', at=(0, 0, 0)), IN,
                           pane(b'pan1', 'online'), IN, part('set_parts_bg_online', 'online_bg'), given('set_parts_btn_online', 'main_menu_btn3_00', [('icon_off', 2, [PEACH] * 4), ('frame', 3, [WHITE] * 4)]), OUT,
                           pane(b'pan1', 'menu_anim', at=(0, 0, 0)), IN, pane(b'pan1', 'other', at=(10.0, 20.0, 0)), IN, pane(b'pan1', 'null_btn_other'),
                           pane(b'pan1', 'null_menu_other', at=(390.0, 480.0, 5.0), turn=30.0), IN,
                           *(part(n, l, p, 7) for n, l, p in MENU_PARTS[:2]), OUT, OUT,
                           pane(b'pan1', 'eshop', at=(1.0, 1.0, 0)), IN, pane(b'pic1', 'mask_eshop', bytes(16) + bytes(4), at=(600.0, 200.0, 0)), IN, part('set_parts_bg_eshop', 'online_bg'), OUT,
                           pane(b'pan1', 'null_btn_eshop', at=(0, 0, 0)), IN, given('set_parts_btn_eshop', 'main_menu_btn3_00', [('icon_sdw', 2, [ORANGE] * 4), ('icon_off', 2, [PEACH] * 4), ('frame', 3, [WHITE] * 4)]), OUT, OUT,
                           pane(b'pan1', 'center', at=(0, 0, 0)), OUT, pane(b'pan1', 'nul_preview_other'), IN, part(*MENU_PARTS[2][:2]), OUT, pane(b'pan1', LONG[24]), OUT,
                           group('RootGroup', []), group(LONG[34][:33], [LONG[24]]),
                           group('menu_anim_grp', ['menu_anim', LONG[24], 'null_menu_other', 'null_btn_other', 'set_menu_other', 'set_header_other', 'set_menu_preview_other'])),
        [(a, bflan(a, ['menu_anim_grp'], k + moves + [(LONG[28], [])])) for a, k in (('appear_other_top', zoom((0, 0), (20, 1))), ('disappear_other_top', zoom((0, 1), (15, 0))))]
        + [('in', bflan('in', ['anim_in'], comes))])
    for name in ('online_bg', 'other_bg'):
        add(name, ground(name))
        info.extend([name, ''])
    add('main_menu_lct_center_00', bflyt('main_menu_lct_center_00', lines(b'txl1', ['a_cursor^t']), lines(b'fnl1', ['menu_font']),
                                         materials([coloured('crs', 0, ORANGE, WHITE), coloured('blueLT', 0, (0, 0, 0, 0), (0, 60, 255, 255)), coloured('orangeC', 0, (0, 0, 0, 0), WHITE),
                                                    coloured('orangeLT', 0, (0, 0, 0, 0), ORANGE), coloured('lightLT', 0, (0, 0, 0, 0), YELLOW), coloured('light_osLT', 0, (0, 0, 0, 0), ORANGE),
                                                    coloured('txt', None, (0, 0, 0, 0), WHITE)]), pane(b'pan1', 'RootPane'), IN,
                                         *(sheet(n, 0, [WHITE] * 4) for n in ('online_crs', 'eshop_crs', 'eshop_glow')),
                                         pane(b'pan1', 'other_crs_square_01'), IN, window('blink_04', 1, [WHITE] * 4, [1]), *(window(f'light_0{k}', 4, [WHITE] * 4, [4]) for k in (3, 4)), OUT,
                                         pane(b'pan1', 'online_crs_square_00'), IN, window('blink_09', 2, [WHITE] * 4, [3]), OUT,
                                         pane(b'pan1', 'echop_crs_square_01'), IN, window('blink_11', 2, [WHITE] * 4, [3]), window('light_11', 4, [WHITE] * 4, [4]), window('light_12', 5, [WHITE] * 4, [5]), OUT,
                                         with_colours(text('txt_eshop', 6, 'mnu_top_tip_eshop'), BROWN, BROWN), OUT))
    every = [f'set_parts_btn_0{k}' for k in range(9)]
    add('other_top', bflyt('other_top', lines(b'fnl1', ['menu_font']), materials([('txt_play', None), ('txt_edit', None)]), pane(b'pan1', 'RootPane'), IN,
                           *(part(f'set_parts_btn_0{k}', layout, at=(*at, 0), scale=scale) for k, layout, at, scale in THEIRS), text('txt_play', 0, 'mnu_oth_top_play'), text('txt_edit', 1, 'mnu_oth_top_edit'), OUT,
                           group('RootGroup', []), group('selector_0', every)))
    for name in THERE:
        words = [] if name == LOGO else [('txt_jp', LABELS[name]), ('txt_other', LABELS[name])] if name in LABELS else [('txt', 'mnu_oth_top_standard')]
        looks = [('icon_on', [tag(b'FLVC', [target(16, 2, 1.0)])])] + [(p, [tag(b'FLMC', [target(0, 2, 9.0)]), tag(b'FLFS', [])]) for p, _l in words]
        extra = [(a, bflan(a, ['language_grp'], [])) for a in ('view_jp', 'view_other')] if len(words) == 2 else []
        add(name, button(name, words), [(a, bflan(a, ['blink_grp'], looks if a.startswith('Blink') else [('enable', [])])) for a in ANIMS] + extra)
    names = [n[:-2] for n in mb.LEVEL_PREVIEWS]
    add('other_top_preview', bflyt('other_top_preview', lines(b'txl1', ['other_top_preview_standard^u']), materials([('bg_00', 0), ('preview', 0)]),
                                   pane(b'pan1', 'RootPane'), IN, pic('bg_00', 0), pic('preview', 1), OUT, group('select_grp', ['preview'])),
        [('anim_in', bflan('anim_in', ['anim_grp'], [('bg_01', [])]))]
        + [(f'select_{n[18:]}', bflan(f'select_{n[18:]}', ['select_grp'], [('preview', [shows(0)])], [n + '^u'])) for n in names])
    for name in ('main_menu_lct_header_title', 'main_menu_lct_header_title_3rd'):
        add(name, bflyt(name, lines(b'txl1', ['main_menu_lct_header_title_bg^u', 'icon_main_menu_02_s^s']), lines(b'fnl1', ['menu_font']),
                        materials([('bg', 0), ('icon_s', 1), ('txt', None)]), pane(b'pan1', 'RootPane'), IN, text('txt', 2, 'mnu_top_other'), DATA, OUT),
            [('anim_in', bflan('anim_in', ['anim'], [('anim', [])]))])
    files['info/layout.info'] = '\0'.join(info).encode() + b'\0'
    return files


def menu_pictures():
    out = [(mb.SHADOW, mb.BC4_UNORM, 64, 64, 1, 2), (mb.PICTURE, mb.BC4_UNORM, 64, 64, 1, 2), tmb.PREVIEW, ('icon_main_menu_02_s^s', mb.BC4_UNORM, 32, 32, 1, 1),
           (FRAME, mb.BC7_SRGB, 40, 24, 1, 1)]
    for name in THERE:
        number, on = ('p2_' + name if name == 'other_top_btn3_05' else name), name in ('p5_other_top_btn3_07', 'other_top_btn3_05')
        out += [(f'{number}_icon_off^s', mb.BC4_UNORM, 32, 24, 1, 0),
                (f'{number}_icon_on^t', mb.BC5_UNORM, 32, 24, 1, 0) if on else (f'{number}_icon_on^u', mb.BC7_SRGB, 32, 24, 1, 0)]
    return out + [(name, mb.BC7_SRGB, 32, 48, 1, 1) for name in mb.LEVEL_PREVIEWS]


def menu_arc(files=None, pictures=None):
    files = menu_files() if files is None else files
    return css_layout.sarc_write([(n, b, 16) for n, b in files.items()] + [(mb.TEXTURES, filled(picture_file(pictures or menu_pictures())), 0x1000)])


def contents(arc):
    return {n: b for n, b, _a in css_layout.sarc_read(arc)}


class Row(unittest.TestCase):
    @classmethod
    def setUpClass(cls):
        cls.game, cls.told_of = menu_arc(), []
        cls.before, cls.after, cls.plain = contents(cls.game), contents(ml.add_row(cls.game, True, cls.told_of.append)), contents(ml.add_row(cls.game, False))

    def told(self, files, name):
        return probe.read_layout(files[f'blyt/{name}.bflyt'], True)

    def test_the_games_own_stay(self):
        for after in (self.after, self.plain):
            changed = {n for n in self.before if after[n] != self.before[n]}
            self.assertLessEqual(changed, {'blyt/main_menu.bflyt', 'blyt/main_menu_lct_center_00.bflyt', 'info/layout.info', mb.TEXTURES})
            self.assertTrue(all('osmash' in n or 'osm_row' in n for n in set(after) - set(self.before)))
        self.assertEqual(self.plain[mb.TEXTURES], self.before[mb.TEXTURES])
        self.assertEqual({n for n in self.after if n.startswith('blyt/') and n not in self.before},
                         {f'blyt/{n}.bflyt' for n in ('osm_row', 'osmash_bg', 'osmash_preview', 'osmash_header', *(f'osmash_btn_{k}' for k in range(1, 6)))})

    def test_the_menu_has_ours_beside_its_own(self):
        before, after = self.told(self.before, 'main_menu'), self.told(self.after, 'main_menu')
        ours = {'set_menu_osmash': 'osm_row', 'set_header_osmash': 'osmash_header', 'set_menu_preview_osmash': 'osmash_preview'}
        self.assertEqual([p for p in after['panes'] if p[2] not in ours and p[2] != 'null_menu_osmash'],
                         [(*p[:10], '-> osmash_bg') if p[2] == 'set_parts_bg_eshop' else p for p in before['panes']])
        for (name, layout), (old, *_r) in zip(ours.items(), MENU_PARTS):
            a, b = (next(p for p in after['panes'] if p[2] == n) for n in (old, name))
            self.assertEqual((b[:2], b[3:10], b[10].split()[1]), (a[:2], a[3:10], layout))
        self.assertIn(f'group menu_anim_grp: menu_anim {LONG[24]} null_menu_other null_btn_other null_btn_eshop set_menu_other set_menu_osmash set_header_other set_header_osmash '
                      'set_menu_preview_other set_menu_preview_osmash', after['told'])
        lay = ml.Layout(self.after['blyt/main_menu.bflyt'])
        self.assertEqual([lay.secs[lay.pane(n)[0]][10] for n in ('set_menu_other', 'set_menu_osmash')], [7, 0])
        for old, new in (('appear_other_top', 'appear_osmash'), ('disappear_other_top', 'disappear_osmash')):
            (a, ga, _p), (b, gb, _q) = (probe.animation_keys(self.after[f'anim/main_menu_{n}.bflan']) for n in (old, new))
            self.assertEqual((ga, gb), (['menu_anim_grp', LONG[28]],) * 2)
            swap = dict(zip((p[0] for p in MENU_PARTS), ours)) | {'null_btn_other': 'null_btn_eshop'}
            self.assertEqual([(swap.get(k[0], k[0]), *k[1:]) for k in a if k[0] != 'menu_anim'], [k for k in b if k[0] != 'menu_anim'])
            self.assertIn(new.encode() + b'\0', self.after[f'anim/main_menu_{new}.bflan'])

    def screen(self, files, anim, name, first=False):
        """Where the pane `name` is on the screen, its size with its turn, and its depth, at an end of the animation: every pane
        it lies in reckoned with, as the console does (scaled, turned, then moved)."""
        lay = ml.Layout(files['blyt/main_menu.bflyt'])
        keys = {}
        for a in ('in', anim):
            keys |= {(k[0], k[2]): k[3][0 if first and a != 'in' else -1][1] for k in probe.animation_keys(files[f'anim/main_menu_{a}.bflan'])[0] if k[1] == 'PA'}
        b, z, a = 0j, 0.0, 1 + 0j
        for n in lay.path(name):
            v = [keys.get((n, i), v) for i, v in enumerate(struct.unpack_from('<8f', lay.secs[lay.pane(n)[0]], 44))]
            b, z, a = b + a * complex(*v[:2]), z + v[2], a * cmath.rect(v[6], math.radians(v[5]))
        return b, a, z

    def test_the_zoom_goes_to_our_tile(self):
        """At its end our row is where the game's would be, reckoned pane by pane; and it is our tile that lies there."""
        def near(a, b):
            self.assertTrue(all(abs(x - y) < 0.01 for x, y in zip(a, b)), (a, b))
        for theirs, ours, first in (('appear_other_top', 'appear_osmash', False), ('disappear_other_top', 'disappear_osmash', True)):
            for old, new in (('set_menu_other', 'set_menu_osmash'), ('set_header_other', 'set_header_osmash')):
                near(self.screen(self.after, ours, new, first), self.screen(self.after, theirs, old, first))
            tile, row, back = (self.screen(self.after, ours, n, first) for n in ('mask_eshop', 'null_menu_osmash', 'menu_anim'))
            self.assertLess(abs(tile[0] - row[0]), 0.01)
            near((back[1],), (1,))   # (our tile is not turned)
            near(self.screen(self.after, ours, 'menu_anim', not first), (0, 1, 0))   # (closed: the menu is where it was)
        lay = ml.Layout(self.after['blyt/main_menu.bflyt'])
        self.assertEqual(lay.path('set_menu_osmash'), ['RootPane', 'menu_anim', 'eshop', 'null_menu_osmash', 'set_menu_osmash'])
        self.assertEqual([lay.path(n)[-2] for n in ('set_menu_other', 'center', 'set_menu_preview_osmash')], ['null_menu_other', 'menu_anim', 'nul_preview_other'])
        self.assertTrue(any('zoom to its own button' in t and '(700, -300)' in t for t in self.told_of), self.told_of)

    def test_no_zoom_where_the_place_is_not_known(self):
        files = menu_files()
        files['blyt/main_menu.bflyt'] = files['blyt/main_menu.bflyt'].replace(b'mask_eshop', b'mask_other')
        said = []
        after = contents(ml.add_row(menu_arc(files), False, said.append))
        self.assertTrue(any('with no zoom' in t and 'mask_eshop' in t for t in said), said)
        for name, old in (('appear_osmash', 'appear_other_top'), ('disappear_osmash', 'disappear_other_top')):
            ours, theirs = ({k[2]: k[3] for k in probe.animation_keys(after[f'anim/main_menu_{n}.bflan'])[0] if k[0] == 'menu_anim'} for n in (name, old))
            for k, found in ours.items():
                self.assertEqual({v for _f, v in found}, {theirs[k][-1][1]})   # (where it ends, from the first frame on)
        self.assertEqual(ml.Layout(after['blyt/main_menu.bflyt']).path('set_menu_osmash')[-2], 'null_menu_other')

    def test_names_that_fill_their_place(self):
        """A pane, a material, a part's own, a group, a group's pane and an animation's: each kept whole, one letter more refused."""
        for name in ('main_menu', 'osmash_btn_1', 'osmash_btn_5'):
            lay = ml.Layout(self.after[f'blyt/{name}.bflyt'])
            self.assertIn(LONG[24], [ml.pane_name(s) for s in lay.secs])
            self.assertIn(LONG[28].encode(), [bytes(m[:28]) for m in lay.materials()])
            grouped = [n for s in lay.secs if s[:4] == b'grp1' for n in lay.group(s)[2]]
            self.assertEqual(grouped.count(LONG[24]), 2 if name == 'main_menu' else 1)
            self.assertTrue(any(t.startswith(f'group {LONG[34][:33]}') for t in self.told(self.after, name)['told']))
        self.assertIn(f'(sets its {LONG[24]} ', next(p[10] for p in self.told(self.after, 'main_menu')['panes'] if p[2] == 'set_header_osmash'))
        self.assertIn(LONG[28], [m[0] for m in probe.read_animation(self.after['anim/main_menu_appear_osmash.bflan'])[2]])
        for change in (lambda names: names + ['x' * 25], lambda names: names + ['é' * 13]):
            with self.assertRaises(ml.Error) as e:
                ml.Layout(self.before['blyt/main_menu.bflyt']).regroup(change)
            self.assertIn('too long for a group (24 bytes)', str(e.exception))
        lay = ml.Layout(self.before['blyt/main_menu.bflyt'])
        lay.copy_part('set_menu_other', LONG[24][::-1], 'other_top', 'osm_row')
        self.assertIn(LONG[24][::-1], lay.path(LONG[24][::-1]))
        with self.assertRaises(ml.Error) as e:
            lay.copy_part('set_menu_other', 'x' * 25, 'other_top', 'osm_row')
        self.assertIn('too long for a pane (24 bytes)', str(e.exception))
        anim, old = self.before['anim/main_menu_appear_other_top.bflan'], 'appear_other_top'
        longest = ml.anim_named(anim, old, old, {'set_menu_other': LONG[28][::-1]})
        self.assertIn(LONG[28][::-1], [m[0] for m in probe.read_animation(longest)[2]])
        self.assertEqual(len(ml.anim_contents(longest, LONG[28][::-1])), 1)
        with self.assertRaises(ml.Error) as e:
            ml.anim_named(anim, old, old, {'set_menu_other': 'x' * 29})
        self.assertIn('too long for an animation (28 bytes)', str(e.exception))

    def test_the_row(self):
        for files in (self.after, self.plain):
            row = self.told(files, 'osm_row')
            self.assertEqual([(p[2], p[10].split()[1]) for p in row['panes'] if p[1] == 'prt1'],
                             sorted((e[1], f'osmash_btn_{n}') for n, e in enumerate(ml.ENTRIES, 1)))
            self.assertIn('group selector_0: ' + ' '.join(sorted(e[1] for e in ml.ENTRIES)), row['told'])
            self.assertEqual({p[2] for p in row['panes'] if p[1] == 'prt1'} & set(ml.NOT_OURS), set())
            self.assertEqual([p[9] for p in row['panes'] if p[1] == 'txt1'], [False, False])
            self.assertIn('txt text ' + ml.TITLE, self.told(files, 'osmash_header')['told'])

    def places(self, files):
        """{the tile's number: (x, y, size across, size up)}"""
        lay = ml.Layout(files['blyt/osm_row.bflyt'])
        secs = [lay.secs[lay.pane(e[1])[0]] for e in ml.ENTRIES]
        return {n: struct.unpack_from('<2f', s, 44) + struct.unpack_from('<2f', s, 68) for n, s in enumerate(secs, 1)}

    def test_the_tiles_places(self):
        """What each tile fills, by its button's own ground in one player's files (its middle beside the pane's, and its size): none covers another,
        all end above the help line and before the side bar, and from each the cursor finds the next within 30 degrees of the pressed direction."""
        ground = {1: (0, 0, 1430, 304), 2: (0, 0, 444, 180), 3: (0, 0, 422, 180), 4: (-89, 0, 432, 172), 5: (0, 0, 458, 172)}
        for files in (self.after, self.plain):
            at = {n: (x + dx * sx, y + dy * sy, w * sx / 2, h * sy / 2) for n, (x, y, sx, sy) in self.places(files).items() for dx, dy, w, h in (ground[n],)}
            for a in at:
                x, y, w, h = at[a]
                self.assertTrue(y - h > -379 and x + w < 694 and x - w > -960, a)
                for b in range(a + 1, 6):
                    self.assertTrue(abs(x - at[b][0]) >= w + at[b][2] or abs(y - at[b][1]) >= h + at[b][3], (a, b))

            def found(a, b, way):
                turn = cmath.phase(complex(at[b][0] - at[a][0], at[b][1] - at[a][1]) / way)
                return abs(math.degrees(turn)) < 30
            for a, b, way in ((1, 2, -1j), (2, 1, 1j), (2, 3, 1), (3, 2, -1), (2, 4, -1j), (4, 2, 1j), (3, 5, -1j), (5, 3, 1j), (4, 5, 1), (5, 4, -1)):
                self.assertTrue(found(a, b, way), (a, b))
        self.assertFalse(any('with gaps' in t for t in self.told_of))
        self.assertEqual([self.places(self.after)[n][2:] for n in (2, 3)], [self.places(self.after)[2][2:]] * 2)   # (two medium ones, alike)

    def test_tiles_that_cannot_be_moved(self):
        """A button somewhere else, or one that an animation moves: the row is made, with the tiles where the layout has them."""
        other, moved = menu_files(), menu_files()
        lay = ml.Layout(other['blyt/other_top.bflyt'])
        struct.pack_into('<f', lay.secs[lay.pane('set_parts_btn_08')[0]], 44, 500.0)
        other['blyt/other_top.bflyt'] = lay.write()
        moved['anim/other_top_in.bflan'] = bflan('in', ['selector_0'], [('set_parts_btn_03', [tag(b'FLPA', [moved_by(0, (0, 1.0, 0), (9, 2.0, 0))])])])
        moved['info/layout.info'] += b'other_top\0in\0\0'
        for files, x, why in ((other, 500.0, 'the pane set_parts_btn_08 lies at (500, 6)'), (moved, 453.0, 'the animation in of other_top moves set_parts_btn_03')):
            said = []
            after = contents(ml.add_row(menu_arc(files), False, said.append))
            self.assertEqual([why in t for t in said if 'with gaps' in t], [True], said)
            self.assertEqual([v[:3] for v in self.places(after).values()], [(-48, 268, 1), (-304, 6, 1), (x, 6, 1), (-332, -196, 1), (386, -197, 1)])

    def test_the_buttons(self):
        for files, own in ((self.after, True), (self.plain, False)):
            found = mb.textures(files[mb.TEXTURES])
            for n, e in enumerate(ml.ENTRIES, 1):
                told = self.told(files, f'osmash_btn_{n}')
                panes = {p[2]: p for p in told['panes']}
                was = self.told(self.before, e[2])
                self.assertFalse(panes['set_pats_btn_key_help'][9])
                self.assertIn(('txt_other' if n in (4, 5) else 'txt') + f' text mnu_osm_{e[4]}', told['told'])
                for icon in ('icon_on', 'icon_off'):
                    name = panes[icon][10][2:]
                    self.assertIn(name, found)
                    self.assertEqual(name.startswith(f'osmash_icon_{n}_o'), own)
                if n in (4, 5):
                    self.assertEqual((panes['nul_txt_jp'][9], panes['nul_txt_other'][9]), (False, True))
                self.assertEqual([p[2] for p in told['panes']], [p[2] for p in was['panes']])
                for a in ANIMS:
                    self.assertEqual(files[f'anim/osmash_btn_{n}_{a}.bflan'], self.before[f'anim/{e[2]}_{a}.bflan'])

    def picture(self, name):
        data, (_f, _w, _h, _l, _bh, at, size) = self.after[mb.TEXTURES], mb.textures(self.after[mb.TEXTURES])[name]
        return bytes(data[at:at + size])

    def test_the_large_pictures(self):
        found = mb.textures(self.after[mb.TEXTURES])
        panes = {p[2]: p[10] for p in self.told(self.after, 'osmash_preview')['panes']}
        self.assertEqual((panes['bg_00'], panes['preview']), ('= osmash_preview_0^u', '= osmash_preview_1^u'))
        for n, e in enumerate(ml.ENTRIES, 1):
            keys, _g, _p = probe.animation_keys(self.after[f'anim/osmash_preview_select_{n}.bflan'])
            self.assertEqual([k[3] for k in keys], [[(0.0, f'osmash_preview_{n}^u')]])
            at = found[f'osmash_preview_{n}^u'][5]
            self.assertEqual(self.after[mb.TEXTURES][at:at + 16], mb.sign(9 + n))
            keys, _g, _p = probe.animation_keys(self.plain[f'anim/osmash_preview_select_{n}.bflan'])
            self.assertEqual([k[3] for k in keys], [[(0.0, f'other_top_preview_{e[3]}^u')]])
        self.assertEqual(len(found), len(menu_pictures()) + 18)
        for n, (*_e, entry) in enumerate(ml.ENTRIES, 1):   # (the drawing is the page's, whatever place the tile has)
            like = f'other_top_preview_{ml.ENTRIES[n - 1][3]}^u'
            self.assertEqual(mb.picture_like(self.before[mb.TEXTURES], like, entry, True, place=n), self.picture(f'osmash_preview_{n}^u'))
        for i, name in enumerate(found):
            self.assertEqual(game_finds(self.after[mb.TEXTURES], name), i)

    def test_the_list(self):
        names = self.after['info/layout.info'].split(b'\0')
        was, now = (dict((r[0], r[1:]) for r in (run.split(b'\0') for run in f['info/layout.info'].split(b'\0\0')) if r[0])
                    for f in (self.before, self.after))
        self.assertEqual({n: r for n, r in now.items() if b'osm' not in n and n[:10] != b'main_menu.'}, {n: r for n, r in was.items() if n[:10] != b'main_menu.'})
        self.assertEqual({n for n in now if b'osm' in n}, {b'osmash_bg', b'osmash_preview', b'osmash_header', *(b'osmash_btn_%d' % n for n in range(1, 6))})
        self.assertEqual(names[:7], [b'main_menu.bflyt', b'appear_other_top', b'appear_osmash', b'disappear_other_top', b'disappear_osmash', b'in', b''])
        at = names.index(b'osmash_btn_1')
        self.assertEqual(names[at - 1:at + 9], [b'', b'osmash_btn_1', *(a.encode() for a in sorted(ANIMS)), b''])
        self.assertEqual(names[names.index(b'osmash_preview'):][:7], [b'osmash_preview', b'anim_in', *(b'select_%d' % n for n in range(1, 6))])

    def colours(self, layout, section, at=0):
        """(the corners, what the material makes of black and of white) of a picture's pane, each as on the screen."""
        def screen(v):
            return round(255 * (v * 12.92 if v <= 0.0031308 else 1.055 * v ** (1 / 2.4) - 0.055))
        body = layout.materials()[struct.unpack_from('<H', section, at + 0x64)[0]]
        full, form, place = (1.0, '<4f', 16) if body[32] else (255, '4B', 4)
        both = [struct.unpack_from(form, body, 36 + place * k) for k in range(2)]
        corners = [struct.unpack_from('4B', section, at + 0x54 + 4 * k) for k in range(4)]
        return ([(*(screen(v / 255) for v in c[:3]), c[3]) for c in corners], [(*(screen(v / full) for v in c[:3]), c[3]) for c in both], body)

    def seen(self, layout, name):
        """What a white sheet is at its four corners on the screen: material and corner together, as light."""
        def light(v):
            return v / 12.92 if v <= 0.04045 else ((v + 0.055) / 1.055) ** 2.4
        corners, (black, white), _b = self.colours(layout, layout.secs[layout.pane(name)[0]])
        self.assertEqual(black[:3], white[:3])
        return [tuple(round(255 * (1.055 * (light(a / 255) * light(b / 255)) ** (1 / 2.4) - 0.055)) for a, b in zip(c[:3], white[:3])) for c in corners]

    def test_the_rows_own_colour(self):
        """The background our tile uses is ours and slate, for colours kept as bytes and as fractions of 1 or of 255; Online's and
        Games & More's are what they were."""
        for floats in (0.0, 1.0, 255.0):
            files, said = menu_files(), []
            files['blyt/online_bg.bflyt'] = ground('online_bg', floats)
            after = contents(ml.add_row(menu_arc(files), False, said.append))
            for name in ('online_bg', 'other_bg'):
                self.assertEqual(after[f'blyt/{name}.bflyt'], files[f'blyt/{name}.bflyt'])
            self.assertTrue(any('colour of its own (536877 to 617a8b)' in t for t in said), said)
            self.assertEqual({p[2]: p[10] for p in self.told(after, 'main_menu')['panes'] if '_bg_' in p[2]}, {'set_parts_bg_online': '-> online_bg', 'set_parts_bg_eshop': '-> osmash_bg'})
            b = ml.Layout(after['blyt/osmash_bg.bflyt'])
            if floats == 255.0:                 # (screen values from fractions of 255: as from fractions of 1)
                bodies = b.materials()
                for m in bodies:
                    struct.pack_into('<8f', m, 36, *(v / 255 for v in struct.unpack_from('<8f', m, 36)))
                b.set_materials(bodies)
            for name, want in (('bg_00', [ml.ROW_TOP] * 2 + [ml.ROW_BOTTOM] * 2), ('bg_02', [ml.ROW_TOP] * 4)):
                for got, wanted in zip(self.seen(b, name), want):
                    self.assertTrue(all(abs(x - y) <= 1 for x, y in zip(got, wanted)), (floats, name, got, wanted))
            corners, (black, white), _body = self.colours(b, b.secs[b.pane('pic_00')[0]])
            self.assertEqual((corners, black), ([WHITE] * 4, (0, 0, 0, 0)))
            self.assertTrue(white[0] < white[1] < white[2], white)
            self.assertAlmostEqual(white[3], 90 if not floats else 90 / 255, places=4)
            self.assertEqual(self.told(after, 'osmash_bg')['told'], self.told(files, 'online_bg')['told'])   # (the group the game moves)

    def test_the_tiles_icon_and_cursor_follow(self):
        before, after = (ml.Layout(f['blyt/main_menu.bflyt']) for f in (self.before, self.after))
        self.assertEqual(before.materials(), after.materials()[:4])
        self.assertEqual(before.secs[before.pane('set_parts_btn_online')[0]], after.secs[after.pane('set_parts_btn_online')[0]])
        for (section, at), alpha in zip(ml.part_pictures(after, 'set_parts_btn_eshop'), (255, 200)):
            corners, (_black, white), body = self.colours(after, section, at)
            for c in (*corners, white):
                self.assertTrue(c[0] < c[1] < c[2] == 255, c)
            self.assertEqual((corners[0][3], body[:28].rstrip(b'\0')), (alpha, b'icon'))
        center = ml.Layout(self.after['blyt/main_menu_lct_center_00.bflyt'])
        numbers = [struct.unpack_from('<H', center.secs[center.pane(n)[0]], 0x64)[0] for n in ('online_crs', *ml.TILE_CURSOR)]
        self.assertEqual(numbers, [0, 7, 8])
        self.assertEqual(center.materials()[0], coloured('crs', 0, ORANGE, WHITE))
        self.assertEqual(self.colours(center, center.secs[center.pane('eshop_crs')[0]])[1][1], WHITE)

    def test_the_tiles_frame(self):
        """Its picture is orange in itself: ours is that picture in slate, as solid and as light, and Online's stays the game's."""
        before, after = (ml.Layout(f['blyt/main_menu.bflyt']) for f in (self.before, self.after))
        shown = {}
        for lay, tile in ((before, 'set_parts_btn_eshop'), (after, 'set_parts_btn_eshop'), (after, 'set_parts_btn_online')):
            sec = lay.secs[lay.pane(tile)[0]]
            body = lay.materials()[struct.unpack_from('<H', sec, ml.given_to(sec)['frame'] + ml.MATERIAL)[0]]
            shown[lay is after, tile] = lay.names(b'txl1')[struct.unpack_from('<H', body, ml.picture_place(body, lay.version))[0]], bytes(body[:28]).rstrip(b'\0')
        self.assertEqual(shown, {(False, 'set_parts_btn_eshop'): (FRAME, b'frame'), (True, 'set_parts_btn_eshop'): ('osmash_tile_frame^u', b'frame'),
                                 (True, 'set_parts_btn_online'): (FRAME, b'frame')})
        w, h, was = mb.read_picture(self.before[mb.TEXTURES], FRAME, mb.BC7_SRGB)
        self.assertEqual(mb.read_picture(self.after[mb.TEXTURES], FRAME, mb.BC7_SRGB), (w, h, was))
        now = mb.read_picture(self.after[mb.TEXTURES], 'osmash_tile_frame^u', mb.BC7_SRGB)[2]

        def bright(p):
            return sum(k * ml.light(v) for k, v in zip(ml.BRIGHT, p))
        for i in range(0, len(was), 4):
            a, b = was[i:i + 4], now[i:i + 4]
            self.assertLessEqual(abs(a[3] - b[3]), 2)
            if a[3] > 100:
                self.assertLess(abs(bright(a) - bright(b)), 0.03)
                self.assertTrue(b[0] < b[1] < b[2] if a[0] > a[2] + 9 else b[:3] == a[:3], (tuple(a), tuple(b)))
        self.assertNotIn(b'osmash_tile_frame', self.plain['blyt/main_menu.bflyt'])   # (with the game's own pictures it stays)
        self.assertFalse(any('orange' in t for t in self.told_of), self.told_of)

    def test_the_cursors_rim_and_the_name(self):
        """The rim is the row's colour, a light that Games & More's has too stays, one of our tile's own follows; the name is dark slate; all
        else in the layout is what it was."""
        before, after = (ml.Layout(f['blyt/main_menu_lct_center_00.bflyt']) for f in (self.before, self.after))
        self.assertEqual(after.materials()[:7], before.materials())
        ours = {'eshop_crs', 'eshop_glow', 'blink_11', 'light_12', 'txt_eshop'}
        self.assertEqual({ml.pane_name(a) for a, b in zip(before.secs, after.secs) if a != b} - {None}, ours)

        def seen(name):
            sec = after.secs[after.pane(name)[0]]
            places, numbers = ml.coloured_by(sec)
            for p in numbers:
                body = after.materials()[struct.unpack_from('<H', sec, p)[0]]
                for c in ml.material_colours(body, after.version)[0]:
                    for q in places:
                        yield tuple(round(255 * a / 255 * b / 255) for a, b in zip(body[c:c + 3], sec[q:q + 3]))
        for name, colour in (('blink_11', ml.ROW_BOTTOM), ('txt_eshop', ml.NAME_COLOUR)):
            self.assertEqual(set(seen(name)), {tuple(round(255 * ml.light(v)) for v in colour)})
        self.assertTrue(all(c[0] < c[1] < c[2] for c in seen('light_12') if any(c)))
        self.assertEqual(max(seen('light_11')), YELLOW[:3])
        self.assertEqual([bytes(m[:28]).rstrip(b'\0') for m in after.materials()[9:]], [b'orangeC', b'orangeLT', b'light_osLT', b'txt'])   # (an animation finds them by these)

    def test_the_name_can_be_read(self):
        """On the bubble's white, as measured on a picture of the menu, better than the shop's brown."""
        ground, name, brown = (sum(k * ml.light(v) for k, v in zip(ml.BRIGHT, c)) + 0.05 for c in ((231, 231, 231), ml.NAME_COLOUR, (122, 60, 8)))
        self.assertGreater(ground / name, max(7.0, ground / brown))

    def test_what_of_the_tile_stays_orange_is_told(self):
        def other(name, a, b):
            return lambda f: f.update({name: f[name].replace(a, b)})
        center, menu = 'blyt/main_menu_lct_center_00.bflyt', 'blyt/main_menu.bflyt'
        for change, word in ((other(menu, b'frame\0', b'fraim\0'), "tile's frame keeps the shop's orange"), (other(center, b'echop_crs', b'eshop_krs'), "rim of its tile's cursor keeps"),
                             (other(center, b'txt_eshop', b'txt_ashop'), "its name keeps the shop's orange")):
            files, said = menu_files(), []
            change(files)
            after = contents(ml.add_row(menu_arc(files), True, said.append))
            self.assertEqual([word in t for t in said if 'orange' in t], [True], said)
            self.assertIn('blyt/osm_row.bflyt', after)

    def test_the_shops_colour_where_ours_cannot_be_made(self):
        """The row is there all the same, nothing is half done, and the line says why."""
        good = menu_files()
        for change, word in ((lambda f: f.pop('blyt/online_bg.bflyt'), 'has no blyt/online_bg'),
                             (lambda f: f.update({'blyt/online_bg.bflyt': good['blyt/online_bg.bflyt'].replace(b'com_white32', b'mod_picture')}), 'no plain sheet'),
                             (lambda f: f.update({'blyt/main_menu.bflyt': good['blyt/main_menu.bflyt'].replace(b'set_parts_bg_eshop', b'set_parts_bg_other')}), 'set_parts_bg_eshop'),
                             (lambda f: f.update({'blyt/online_bg.bflyt': good['blyt/online_bg.bflyt'][:-200]}), 'background stays')):
            files, said = menu_files(), []
            change(files)
            after = contents(ml.add_row(menu_arc(files), False, said.append))
            self.assertTrue(any("its tile's background stays the shop's (" in t and word in t for t in said), said)
            self.assertNotIn('blyt/osmash_bg.bflyt', after)
            self.assertNotIn(b'osmash_bg', after['info/layout.info'] + after['blyt/main_menu.bflyt'])
            self.assertIn('blyt/osm_row.bflyt', after)
            self.assertEqual(after['blyt/main_menu_lct_center_00.bflyt'], good['blyt/main_menu_lct_center_00.bflyt'])
            a, b = (ml.Layout(f['blyt/main_menu.bflyt']) for f in (files, after))
            self.assertEqual((a.materials(), a.secs[a.pane('set_parts_btn_eshop')[0]]), (b.materials(), b.secs[b.pane('set_parts_btn_eshop')[0]]))
        files, said = menu_files(), []          # (the cursor alone)
        del files['blyt/main_menu_lct_center_00.bflyt']
        self.assertIn('blyt/osmash_bg.bflyt', contents(ml.add_row(menu_arc(files), False, said.append)))
        self.assertTrue(any("cursor keeps the shop's tint" in t for t in said), said)

    def test_buttons_stand_out_on_the_colour(self):
        """WCAG's contrast, with the buttons' colours as measured on a picture of the row and where each lies (0: the top)."""
        def bright(c):
            return sum(k * ml.light(v) for k, v in zip((0.2126, 0.7152, 0.0722), c)) + 0.05
        top, bottom = bright(ml.ROW_TOP), bright(ml.ROW_BOTTOM)
        for colour, at in (((0, 0, 114), 0.15), ((40, 0, 97), 0.5), ((0, 39, 80), 0.72)):
            self.assertGreaterEqual((top + (bottom - top) * at) / bright(colour), 3.0)
        self.assertGreaterEqual(1.05 / bottom, 4.5)
        self.assertGreaterEqual(bright((255, 255, 5)) / bottom, 4.0)

    def test_refused(self):
        def without(name):
            return {n: b for n, b in menu_files().items() if n != name}

        def other(name, a, b):
            return {n: d.replace(a, b) if n == name else d for n, d in menu_files().items()}
        for files, word in ((without('blyt/other_top_btn3_03.bflyt'), 'has no blyt/other_top_btn3_03'), (without('info/layout.info'), 'info/layout.info'),
                            (without('anim/main_menu_appear_other_top.bflan'), 'appear_other_top'),
                            (other('blyt/other_top.bflyt', b'set_parts_btn_03', b'set_parts_btn_33'), 'set_parts_btn_03'),
                            (other('info/layout.info', b'other_top_btn3_00', b'some_top_btn3_00'), 'does not list'),
                            (other('info/layout.info', b'select_vr\0', b'select_vr2\0'), 'does not list'),
                            (other('blyt/other_top_btn3_01.bflyt', b'_icon_off', b'_ikon_off'), 'two icons')):
            with self.subTest(word=word), self.assertRaises(ml.Error) as e:
                ml.add_row(menu_arc(files))
            self.assertIn(word, str(e.exception))
        with self.assertRaises(ml.Error):
            ml.add_row(menu_arc(pictures=menu_pictures()[:-3]))
        no_table = [(n, b.replace(b'_RLT', b'_XXX'), a) for n, b, a in css_layout.sarc_read(self.game)]
        with self.assertRaises(ml.Error):
            ml.add_row(css_layout.sarc_write(no_table))
        ml.add_row(css_layout.sarc_write(no_table), False)   # (with the game's own pictures nothing of that is needed)

    def test_the_texts(self):
        got = dict(msbt.read_xmsbt(mb.text_patch(ml.TEXTS)))
        self.assertEqual(len(got), 2 + 1 + 10)
        self.assertEqual((got['mnu_osm_title'], got['mnu_osm_way'], got['mnu_osm_help_way']), ('OpenSmash', 'Way to\nplay', 'Choose Vanilla, Modded or HDR.'))
        self.assertTrue(all(len(t) <= 40 for t in got.values()))


class Languages(unittest.TestCase):
    """Each region's words. The row's names are the launcher's, letter for letter, but for those said here."""

    def words(self, region):
        return dict(msbt.read_xmsbt(mb.text_patch(ml.TEXTS, region)))

    def test_every_text_in_every_language(self):
        english = self.words(None)
        self.assertEqual(self.words('us_en'), english)
        self.assertEqual(self.words('eu_it'), english)    # (no such catalog)
        for region, language in mb.LANGUAGE_OF.items():
            self.assertIn(region, mods.REGIONS)
            with open(os.path.join(ROOT, 'locales', language + '.json'), encoding='utf-8') as f:
                catalog = json.load(f)['messages']
            got = self.words(region)
            self.assertEqual(set(got), set(english))
            for entry in ml.ENTRIES:
                name, wanted, gap = got[f'mnu_osm_{entry[4]}'], catalog[entry[5].replace('\n', ' ')], '' if language in ('ja', 'zh-CN') else ' '
                if (language, entry[4]) != ('de', 'news'):   # (the launcher's word is longer than the button's text)
                    self.assertEqual(name.replace('\n', gap), wanted)
                # (by about how wide a letter is, in letters of a common width: the button's own names in one player's files go up to 13)
                self.assertLessEqual(max(sum(2 if ord(c) > 0x2E80 else 0.5 if c in "il'jft" else 1 for c in line) for line in name.split('\n')), 13)
                self.assertNotEqual(got[f'mnu_osm_help_{entry[4]}'], english[f'mnu_osm_help_{entry[4]}'], (region, entry[4]))
            self.assertNotEqual(got[mb.HELP_LABEL], english[mb.HELP_LABEL])
            self.assertEqual((got[mb.NAME_LABEL], got[ml.TITLE]), ('OpenSmash', 'OpenSmash'))
            self.assertLessEqual(max(map(len, got.values())), 60)
        self.assertEqual((self.words('eu_fr')['mnu_osm_way'], self.words('eu_de')['mnu_osm_manage']), ('Façon\nde jouer', 'Installation\nverwalten'))

    def test_the_name_of_a_post(self):
        """In the News tile's help line: the newest that has a name, cleaned as in the running text, no wider than what the row has there already."""
        self.assertIn(ml.NEWS_HELP, dict(ml.TEXTS))
        self.assertEqual((ml.news_help([]), ml.news_help(['', ' \x0e '])), ((), ()))
        self.assertEqual(ml.news_help([' \x0e ', 'A\x0e\x01b\n\U0001F600 c', 'Old']), ((ml.NEWS_HELP, 'A b c'),))
        widest = max(ml.letter_width(self.words(region)[f'mnu_osm_help_{e[4]}']) for region in ('eu_de', 'eu_fr', 'eu_es') for e in ml.ENTRIES)
        self.assertEqual(ml.HELP_WIDE, widest)
        for title in ('word ' * 40, 'W' * 80, 'ニュース' * 20, 'il' * 200):
            (_label, line), = ml.news_help([title])
            self.assertTrue(line.endswith('...') and not line.endswith(' ...') and title.startswith(line[:-3]), line)
            self.assertTrue(ml.HELP_WIDE - 6 < ml.letter_width(line) <= ml.HELP_WIDE, (line, ml.letter_width(line)))
        whole = 'x' * 55
        self.assertEqual(ml.news_help([whole])[0][1], whole)
        self.assertEqual(msbt.read_xmsbt(mb.text_patch(ml.news_help(['Größer & "neu"']), 'eu_de', False)), [(ml.NEWS_HELP, 'Größer & "neu"')])   # (as it is in every language)

    def test_no_word_of_the_table_is_left_over(self):
        self.assertLessEqual(set(mb.WORDS), {mb.HELP, *(t for _l, t in ml.TEXTS + ml.ONLINE_TEXTS + ml.VAULT_TEXTS + ml.OPTION_TEXTS + ml.OPTIONS_TEXTS + ml.ROOMS_TEXTS + ml.FPS_TEXTS)})

    def test_without_the_catalogs(self):
        with mock.patch.object(mb, 'LOCALES', os.path.join(ROOT, 'no such folder')):
            got = self.words('eu_fr')
        self.assertEqual((got['mnu_osm_profile'], got['mnu_osm_help_profile']), ('Profile', 'Voir le profil et se connecter.'))

    def test_a_file_for_each_region(self):
        self.assertEqual([p for p, _b in mb.text_files()], [mb.TEXT])
        files = dict(mb.text_files(ml.TEXTS, ['eu_fr', 'us_en']))
        self.assertEqual({p: mods.strip_region(p) for p in files}, {f'ui/message/msg_menu+{r}.xmsbt': (mb.TEXT, r) for r in ('eu_fr', 'us_en')})
        self.assertEqual(msbt.read_xmsbt(files['ui/message/msg_menu+us_en.xmsbt'])[0][1], 'OpenSmash')


# ---- the scripts, run -----------------------------------------------------------------------------------------------------
TOP = '''
local M = {}
button:add_id('OTHER') button:add_id('ESHOP')
function M.initialize(self)
  self.name = 'top'
  self.button_table = {[button.OTHER] = {parts = 'set_parts_btn_other', state = 10}, [button.ESHOP] = {parts = 'set_parts_btn_eshop', func_decide = self.shop}}
end
function M.shop() common.wait(1) common.show_eshop() end
function M.update_state_in(self) common.update_state_in(self) end
function M.update_state_main(self) common.update_state_main(self) end
return M
'''
SLOTS = [(e[0], e[1], e[3]) for e in ml.ENTRIES] + [('OTHER_KUMITE', 'set_parts_btn_02', 'sparring'), ('OTHER_AMIIBO', 'set_parts_btn_04', 'amiibo'), ('OTHER_CHALLENGER', 'set_parts_btn_05', 'challengers'), ('OTHER_VR', 'set_parts_btn_07', 'vr')]
OTHER = '''
local M = {}
''' + ''.join(f"button:add_id('{s}')\n" for s, _p, _t in SLOTS) + '''
function M.initialize(self)
  self.name = 'other'
  self.layout_view = view('main_menu')
  self.in_anim = 'appear_other_top' self.out_anim = 'disappear_other_top'
  self.header = {layout_view = self.layout_view:get_parts('set_header_other')}
  self.selector_parts = 'set_menu_other'
  self.button_table = {} self.footer_table = {} self.preview_table = {} self.howto_table = {}
  self.preview_table.layout_view = self.layout_view:get_parts('set_menu_preview_other')
''' + ''.join(f"""
  self.button_table[button.{s}] = {{parts = '{p}', sequence = 'SEQ_{t}'}}
  self.footer_table[button.{s}] = {{label = 'mnu_oth_top_help_{t}'}}
  self.preview_table[button.{s}] = {{tag = 'select_{t}'}}
  self.howto_table[button.{s}] = {{id = 'HOWTO_{t}'}}""" for s, p, t in SLOTS) + '''
end
function M.setup_selector(self) tell('setup', self.button_table[button.OTHER_CHALLENGER].parts) end
function M.update_state_in(self) common.update_state_in(self) end
function M.update_state_main(self) common.update_state_main(self) end
function M.update_state_out(self) common.update_state_out(self) end
return M
'''
FLOW = '''
local out = {}
function tell(...) out[#out + 1] = table.concat({...}, ' ') end
local missing = arg[3]
local View = {}
View.__index = View
function View.get_parts(v, name) tell('get_parts', v.name, name) if name ~= missing then return view(v.name .. '/' .. name) end end
function View.play(v, a) tell('play', v.name, a) end
function view(name) return setmetatable({name = name}, View) end
button = {add_id = function(t, n) t[n] = 'id_' .. n end}
common = {}
function common.wait(n) tell('wait', n, math.type(n)) end
function common.show_eshop(id) tell('show_eshop', tostring(id)) end
function common.update_state_in(l)
  l.layout_view, l.header = l.layout_view or view('main_menu'), l.header or {layout_view = view('none')}
  l.layout_view:play(l.in_anim or 'in')
  l.header.layout_view:play('anim_in')
  if l.preview_table then l.preview_table.layout_view:play('anim_in') end
  if l.selector_parts then l.layout_view:get_parts(l.selector_parts) end
  local ids = {}
  for id, b in pairs(l.button_table) do ids[#ids + 1] = 'button ' .. id .. ' ' .. b.parts end
  table.sort(ids)
  for _, t in ipairs(ids) do tell(t) end
  if l.setup_selector then l:setup_selector() end
end
function common.update_state_main(l)
  local id, b = l.selector_id, l.button_table[l.selector_id]
  if l.footer_table then
    tell('picked', id, l.footer_table[id].label, l.preview_table[id].tag, l.howto_table[id] and l.howto_table[id].id or '-')
  end
  if l.pressed then
    if b.func_decide then b.func_decide(l, b.func_arg) elseif b.sequence then tell('sequence', b.sequence) end
    if b.state then tell('state', b.state) end
  end
end
function common.update_state_out(l) l.layout_view:play(l.out_anim) end
local top, other = dofile(arg[1]), dofile(arg[2])
top:initialize() other:initialize()
local function open(by)
  top.selector_id, top.pressed = button[by == 'OTHER' and 'ESHOP' or 'OTHER'], false
  top:update_state_main()
  top.selector_id, top.pressed = button[by], true
  top:update_state_main()
  other:update_state_in()
  for _, id in ipairs{%s} do
    other.selector_id = button[id]
    if other.button_table[button[id]] then
      other.pressed = false other:update_state_main() other.pressed = true other:update_state_main()
    else tell('no', id) end
  end
  other:update_state_out()
end
for _, by in ipairs{'OTHER', 'ESHOP', 'OTHER'} do tell('== ' .. by) open(by) end
print(table.concat(out, '\\n'))
''' % ', '.join(f"'{s}'" for s, _p, _t in SLOTS)


@unittest.skipUnless(shutil.which('lua5.3') and shutil.which('luac5.3'), 'lua5.3 is not installed')
class Scripts(unittest.TestCase):
    @classmethod
    def setUpClass(cls):
        cls.compiled = []
        with tempfile.TemporaryDirectory() as d:
            for source in (TOP, OTHER):
                Path(d, 'a.lua').write_text(source)
                subprocess.run(['luac5.3', '-s', '-o', os.path.join(d, 'a.lc'), os.path.join(d, 'a.lua')], check=True)
                cls.compiled.append(Path(d, 'a.lc').read_bytes())

    def flow(self, top, other, missing=''):
        """{what opened the row, in its order: the calls}"""
        with tempfile.TemporaryDirectory() as d:
            for name, data in (('top.lc', top), ('other.lc', other), ('flow.lua', FLOW.encode())):
                Path(d, name).write_bytes(data)
            done = subprocess.run(['lua5.3', 'flow.lua', 'top.lc', 'other.lc', missing], cwd=d, capture_output=True, text=True, timeout=20)
            self.assertEqual(done.returncode, 0, done.stderr)
            return [part.splitlines() for part in done.stdout.split('== ')]

    def test_the_flow(self):
        top, other = self.compiled
        before = self.flow(top, other)
        start, first, ours, again = self.flow(ml.join(top, '1'), ml.join_other(other))
        self.assertEqual(start[:len(before[0])], before[0])
        self.assertEqual(start[len(before[0]):], ['get_parts main_menu set_header_osmash', 'get_parts main_menu set_menu_preview_osmash'])
        self.assertEqual((first, again), (before[1], before[1]))   # (opened by the game's button: its own calls, before and after ours)
        at = ours.index('play main_menu appear_osmash')
        self.assertEqual(ours[:at], ['ESHOP', 'state 10'])
        want = ['play main_menu appear_osmash', 'play main_menu/set_header_osmash anim_in', 'play main_menu/set_menu_preview_osmash anim_in',
                'get_parts main_menu set_menu_osmash'] + sorted(f'button id_{e[0]} {e[1]}' for e in ml.ENTRIES)
        for n, e in enumerate(ml.ENTRIES, 1):
            picked = f'picked id_{e[0]} mnu_osm_help_{e[4]} select_{n} -'
            want += [picked, picked, 'wait 1 integer', 'show_eshop nil']
        self.assertEqual(ours[at:], want + ['no OTHER_KUMITE', 'no OTHER_AMIIBO', 'no OTHER_CHALLENGER', 'no OTHER_VR', 'play main_menu disappear_osmash'])

    def test_the_row_step_is_the_games_own(self):
        top, other = self.compiled
        before, after = self.flow(top, other), self.flow(ml.join(top, 'row'), other)
        self.assertEqual((after[0], after[1], after[3]), (before[0], before[1], before[1]))
        self.assertEqual(after[2][1:], before[1][1:])
        self.assertEqual(self.flow(ml.join(top, 'control'), other), before)

    def test_a_layout_without_ours(self):
        top, other = self.compiled
        before = self.flow(top, other)[1]
        for pane_ in ('set_header_osmash', 'set_menu_preview_osmash'):
            self.assertEqual(self.flow(ml.join(top, '1'), ml.join_other(other), pane_)[2][1:], before[1:])

    def test_the_other_script_alone_changes_nothing(self):
        top, other = self.compiled
        self.assertEqual(self.flow(top, ml.join_other(other))[1:], self.flow(top, other)[1:])

    def test_as_the_compiler_reads_it(self):
        top, other = self.compiled
        with tempfile.TemporaryDirectory() as d:
            for i, data in enumerate((ml.join(top, '1'), ml.join_other(other))):
                Path(d, 'a.lc').write_bytes(data)
                subprocess.run(['luac5.3', '-p', '-l', '-l', os.path.join(d, 'a.lc')], check=True, stdout=subprocess.DEVNULL)
                for f in ml.read_script(data).functions[1:]:
                    self.assertLess(max(i >> 6 & 255 for i in f.code if i & 63 != ml.JMP), f.stack)
            with self.assertRaises(ml.Error) as e:
                ml.join_other(top)
            self.assertIn('OTHER_STANDARD', str(e.exception))
            a, b = os.path.join(d, 'main_menu_layer_other.lc'), os.path.join(d, 'b.lc')
            Path(a).write_bytes(other)
            ml.main(['join', a, b])
            self.assertEqual(Path(b).read_bytes(), ml.join_other(other))


@unittest.skipUnless(shutil.which('luac5.3'), 'luac5.3 is not installed')
class Starts(tmb.StartsCase):
    layout = None

    def game_files(self):
        Scripts.setUpClass()
        if Starts.layout is None:
            Starts.layout = menu_arc()
        self.top, self.other = Scripts.compiled
        return {mb.LAYOUT: self.layout, tmb.MSG: tmb.GAME_TEXT, ml.SCRIPT: self.top, ml.OTHER_SCRIPT: self.other}

    def gives(self, arcropolis, path):
        """What the game reads at `path` (ARCropolis: the file in our folder, None without one)."""
        if not arcropolis:
            return self.reads(path)
        f = self.root / 'mods' / mods.MENU_BUTTON / path
        return f.read_bytes() if f.exists() else None

    def test_every_step_on_both_routes(self):
        plain = mb.make_layout(self.layout)
        signed = mb.make_layout(self.layout, True)
        rows = {'text': ml.add_row(signed, False), '1': ml.add_row(signed)}
        for arcropolis in (False, True):
            if arcropolis:
                self.arcropolis()
            theirs = (None, None) if arcropolis else (self.top, self.other)
            for command in ('vanilla', 'apply'):
                for level in ('1', 'text', 'row', 'control', None):
                    with self.subTest(arcropolis=arcropolis, command=command, level=level):
                        self.start(command, True, level)
                        self.assertEqual(self.gives(arcropolis, mb.LAYOUT), rows.get(level, signed if level else plain))
                        self.assertEqual(self.gives(arcropolis, ml.SCRIPT), ml.join(self.top, level) if level else theirs[0])
                        self.assertEqual(self.gives(arcropolis, ml.OTHER_SCRIPT), ml.join_other(self.other) if level in rows else theirs[1])
                        patch = mb.text_patch(ml.TEXTS if level in rows else ())
                        if arcropolis:
                            self.assertEqual(self.gives(True, mb.TEXT), patch)
                        else:
                            self.assertEqual(self.reads(tmb.MSG), msbt.patch_bytes(tmb.GAME_TEXT, patch))
                self.start(command, False, '1')
                self.assert_nothing_left()

    def test_the_texts_of_each_region(self):
        """The game with a text file for each region: each is given its own language's words, on both routes."""
        regions = {r: tmb.a_msbt([('other', 'kept ' + r), (mb.NAME_LABEL, 'the shop')]) for r in mods.REGIONS}
        game = tmb.game_image(self.root / 'dump' / 'modules', self.game_files(), {tmb.MSG: regions})
        (self.root / 'dump' / 'modules' / 'romfs.cfg').write_bytes(game)
        for _ in range(2):   # (the second start: kept as made, and told again)
            self.start('apply', True, 'text')
            self.assertTrue(any('own row: it opens with a zoom' in line for line in self.said), self.said)
        self.assertFalse(any('left out' in line for line in self.said), self.said)
        for r, theirs in regions.items():
            got = self.reads(tmb.MSG, r)
            self.assertEqual(got, msbt.patch_bytes(theirs, mb.text_patch(ml.TEXTS, r)), r)
        self.assertEqual(msbt.Msbt(self.reads(tmb.MSG, 'eu_fr')).text('mnu_osm_news'), 'Actualités')
        self.assertEqual(msbt.Msbt(self.reads(tmb.MSG, 'us_en')).text('mnu_osm_news'), 'News')
        with mock.patch.object(mb, 'LOCALES', 'none'), mock.patch.object(mb, 'write_mod', side_effect=mb.Error('made again')):
            self.start('apply', True, 'text')   # (the launcher's words changed: made again)
            self.assertTrue(any('made again' in line for line in self.said), self.said)
        self.arcropolis()
        self.start('apply', True, 'text')
        top = self.root / 'mods' / mods.MENU_BUTTON / 'ui' / 'message'
        self.assertEqual({p.name: p.read_bytes() for p in top.iterdir()}, {f'msg_menu+{r}.xmsbt': mb.text_patch(ml.TEXTS, r) for r in regions})

    def test_the_newest_post_under_news(self):
        """The News tile's help line is the newest post's name, on both routes, made again when that changes; without a post the fixed line."""
        def post(*titles):
            self.put('build/work/news/news.txt', ''.join(f'id\tp{i}\ntitle\t{t}\ntext\tx\n' for i, t in enumerate(titles)).encode())
        for arcropolis in (False, True):
            if arcropolis:
                self.arcropolis()
            for titles, line in (((), 'See what is new in OpenSmash.'), (('OpenSmash 0.6.5 & friends', 'Old'), 'OpenSmash 0.6.5 & friends'), (('Newer', 'Old'), 'Newer')):
                post(*titles)
                for _ in range(2):              # (the second: kept as it was made, and told again)
                    self.start('apply', True, 'text')
                    patch = mb.text_patch(tuple((label, line if label == ml.NEWS_HELP else text) for label, text in ml.TEXTS))
                    self.assertEqual(self.gives(True, mb.TEXT) if arcropolis else self.reads(tmb.MSG), patch if arcropolis else msbt.patch_bytes(tmb.GAME_TEXT, patch))
                    self.assertEqual([t for t in self.said if 'help line of News' in t],
                                     [f"the OpenSmash button's own row: the help line of News is the newest post's name, \"{line}\""] if titles else [])
            self.start('apply', True, 'row')    # (the game's own row: it has no such tile)
            self.assertFalse(any('help line of News' in t for t in self.said))
            self.start('vanilla', False, '1')
            self.assert_nothing_left()

    def test_a_layout_that_cannot_take_it(self):
        self.mod('Theme', {mb.LAYOUT: menu_arc({n: b for n, b in menu_files().items() if n != 'info/layout.info'})})
        for _ in range(2):   # (the second start: kept as it was made, and said again)
            self.start('apply', True, '1')
            self.assertEqual((self.reads(ml.SCRIPT), self.reads(ml.OTHER_SCRIPT)), (self.top, self.other))
            self.assertTrue(any('own row: not made' in line and 'info/layout.info' in line for line in self.said), self.said)
            with mock.patch.object(mb, 'write_mod', side_effect=AssertionError('made again')):
                self.start('apply', True, '1')
        self.assertEqual(self.reads(tmb.MSG), msbt.patch_bytes(tmb.GAME_TEXT, mb.text_patch()))

    def test_a_mods_own_script(self):
        self.mod('Theme', {ml.OTHER_SCRIPT: b'a script of its own'})
        self.start('apply', True, '1')
        self.assertEqual((self.reads(ml.SCRIPT), self.reads(ml.OTHER_SCRIPT)), (self.top, b'a script of its own'))
        self.start('apply', True, 'row')   # (that step leaves the script alone)
        self.assertEqual(self.reads(ml.SCRIPT), ml.join(self.top, 'row'))


if __name__ == '__main__':
    unittest.main()
