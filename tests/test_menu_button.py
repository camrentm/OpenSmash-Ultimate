"""tools/menu_button.py, the main menu's shop button as OpenSmash's own, and tools/mods.py's use of it
(menu_button): a made-up layout archive with made-up pictures of the game's formats, no game data.

  - one channel in 4x4 blocks (BC4): a flat block is exact, any block within the step between its ends;
  - block linear: there and back gives the same bytes, the size is the console's (64-byte x 8-row GOBs in blocks),
    and the place of a byte is the one runtime/gpu_texture.c reads it from (gob_offset there);
  - colour in 4x4 blocks (BC7's mode 6): flat and two-colour blocks within 1 whichever colour comes first, the
    mode's bit where the format has it; the preview clear outside its circle, with the mark's white and red;
  - the mark: the launcher's own outline (PlayScenes.cs), four pieces with a clear cross between them, in the middle,
    clear at the picture's edge, the same at any size; its shadow clear where the mark is;
  - make_layout: the two pictures drawn again where they were, every other byte of the archive's files as it was;
    a picture of another format, or a missing one, is refused;
  - the text patch: the two labels, read by tools/msbt.py;
  - mods.menu_button: made under the switch, kept while nothing changes, gone without it, and a layout it does
    not know left as it is;
  - whole starts, Modded and Vanilla (mods.apply, mods.play_vanilla), with the real ARCropolis and without, over a
    made-up game (a RomFS with a data.arc of two files): what the game then reads, and what is left without the switch."""
import hashlib
import json
import os
import random
import struct
import sys
import tempfile
import unittest
from pathlib import Path
from unittest import mock

ROOT = os.path.dirname(os.path.dirname(os.path.abspath(__file__)))
sys.path.insert(0, os.path.join(ROOT, 'tools'))
import css_layout  # noqa: E402
import menu_button as mb  # noqa: E402
import mods  # noqa: E402
import msbt  # noqa: E402
import nca  # noqa: E402
import os_mods  # noqa: E402
import paramconfig  # noqa: E402
import skyline  # noqa: E402
from arc import MAGIC, Arc, V3_TABLE_SIZE, hash40  # noqa: E402
from test_arc_table import FILE_DATA, FS, compress, romfs  # noqa: E402
from test_mod_patches import a_msbt  # noqa: E402

W = H = 140   # (the size the game's two have)
PREVIEW = (mb.PREVIEW, mb.BC7_SRGB, 100, 100, 1, 3)   # (the game's is 452 x 452: smaller here, for the time it takes)


def bntx(pictures):
    """A picture file with `pictures`: [(name, format, w, h, levels, block height log2)], each one's data 0x11.."""
    n = len(pictures)
    table = 0x40
    out = bytearray(table + 8 * n)
    out[:4] = b'BNTX'
    out[0x20:0x24] = b'NX  '
    struct.pack_into('<I', out, 0x24, n)
    struct.pack_into('<q', out, 0x28, table)
    datas = []
    for i, (name, fmt, w, h, levels, bh) in enumerate(pictures):
        at = len(out)
        struct.pack_into('<q', out, table + 8 * i, at)
        info = bytearray(0x90)
        info[:4] = b'BRTI'
        struct.pack_into('<H', info, 0x16, levels)
        struct.pack_into('<IIiiiiI', info, 0x1C, fmt, 0x20, w, h, 1, 1, bh)
        size = mb._level((w + 3) // 4 * (16 if fmt == mb.BC7_SRGB else 8), (h + 3) // 4, bh)[1]
        struct.pack_into('<I', info, 0x50, size)
        struct.pack_into('<q', info, 0x60, at + 0x80)   # (the name after the entry)
        struct.pack_into('<q', info, 0x70, at + 0x78)   # (the level pointers: one)
        out += info[:0x80] + struct.pack('<H', len(name)) + name.encode() + b'\0'
        out += b'\0' * (-len(out) % 8)
        datas.append((at + 0x78, size, 0x11 * (i + 1)))
    for ptr, size, fill in datas:
        struct.pack_into('<q', out, ptr, len(out))
        out += bytes([fill]) * size
    return bytes(out)


def layout_arc(pictures=None):
    if pictures is None:
        pictures = [('other^s', mb.BC4_UNORM, 64, 64, 1, 1), (mb.SHADOW, mb.BC4_UNORM, W, H, 1, 2),
                    (mb.PICTURE, mb.BC4_UNORM, W, H, 1, 2), ('last^u', 0x2006, 32, 32, 1, 0), PREVIEW]
    return css_layout.sarc_write([('blyt/main_menu.bflyt', b'FLYT' + bytes(60), 16), (mb.TEXTURES, bntx(pictures), 0x1000)])


class Blocks(unittest.TestCase):
    def test_flat_and_steps(self):
        for v in (0, 1, 127, 255):
            self.assertEqual(mb.bc4_values(mb.bc4_block([v] * 16)), [v] * 16)
        px = [(i * 37 + 11) % 200 + 20 for i in range(16)]
        back = mb.bc4_values(mb.bc4_block(px))
        self.assertLessEqual(max(abs(a - b) for a, b in zip(px, back)), (max(px) - min(px)) // 14 + 1)

    def test_six_step_form_is_read(self):
        # (first end not above the second: six steps, then 0 and 255 - a form the game's pictures may use)
        block = bytes((10, 200)) + (6 | 7 << 3 | 1 << 6).to_bytes(6, 'little')
        self.assertEqual(mb.bc4_values(block)[:3], [0, 255, 200])

    def test_picture_there_and_back(self):
        px = mb.mark(30, 22)   # (sides that are no multiple of 4)
        back = mb.bc4_decode(mb.bc4_encode(px, 30, 22), 30, 22)
        self.assertEqual(len(mb.bc4_encode(px, 30, 22)), 8 * 6 * 8)
        self.assertLessEqual(max(abs(a - b) for a, b in zip(px, back)), 19)


class ColourBlocks(unittest.TestCase):
    def test_flat(self):
        for colour in ((0, 0, 0, 0), (255, 255, 255, 255), (22, 22, 26, 255), (230, 0, 18, 255)):
            block = mb.bc7_block([colour] * 16)
            self.assertEqual(len(block), 16)
            self.assertEqual(block[0] & 0x7F, 0x40)   # (mode 6: six clear bits, then a set one)
            got = mb.bc7_values(block)
            self.assertLessEqual(max(abs(a - b) for g in got for a, b in zip(g, colour)), 1)

    def test_two_colours_and_the_first_pick(self):
        a, b = (255, 255, 255, 255), (22, 22, 26, 255)
        for px in ([a] * 8 + [b] * 8, [b] * 8 + [a] * 8, [a, b] * 8):
            block = mb.bc7_block(px)
            got = mb.bc7_values(block)
            self.assertLessEqual(max(abs(x - y) for g, p in zip(got, px) for x, y in zip(g, p)), 1)

    def test_a_ramp(self):
        px = [(i * 16, 255 - i * 16, 128, 255) for i in range(16)]
        got = mb.bc7_values(mb.bc7_block(px))
        self.assertLessEqual(max(abs(x - y) for g, p in zip(got, px) for x, y in zip(g, p)), 10)

    def test_every_mode_is_read(self):
        """Blocks of chance, 300 of each mode, as the renderer's own reader (ssbu-recomp/runtime/tex_decode.c) gives their pixels: its result
        is kept as a hash. A block of no mode is not read."""
        chance, got = random.Random(7), hashlib.sha1()
        for mode in range(8):
            for _ in range(300):
                block = bytearray(chance.getrandbits(8) for _ in range(16))
                block[0] = block[0] >> (mode + 1) << (mode + 1) | 1 << mode
                got.update(bytes(v for px in mb.bc7_values(bytes(block)) for v in px))
        self.assertEqual(got.hexdigest(), '3db5ad8ca35ecdd43dad5c868ba51fbd93f17160')
        self.assertIsNone(mb.bc7_values(bytes(16)))

    def test_an_edge_is_kept(self):
        """A drawing in the shape of another: that one's edge, a clear first block, the mark inside with room around it."""
        w, h = 128, 200
        for left in (True, False):
            alpha = bytes(255 if (x > (h - y) * 0.2 if left else x < w - y * 0.25) else 0 for y in range(h) for x in range(w))
            got = mb.cut(w, h, alpha)
            differ = [(i % w, i // w) for i in range(w * h) if got[i * 4 + 3] != alpha[i]]
            self.assertEqual(any(got[(y * w + x) * 4 + 3] for y in range(4) for x in range(4)), False)
            self.assertEqual(bool(differ), not left)   # (a shape that is solid there has that one corner round)
            self.assertTrue(all(x < mb.CORNER and y < mb.CORNER for x, y in differ))
            lit = [i for i in range(w * h) if got[i * 4] > 128]
            self.assertTrue(lit and all(alpha[i + k] for i in lit for k in (-6, 6)))

    def test_preview(self):
        n = 96
        p = mb.preview(n, n)
        self.assertEqual(len(p), n * n * 4)
        self.assertEqual(p[3], 0)                                   # (clear in the corner)
        mid = (n // 2 * n + n // 8) * 4
        self.assertEqual(p[mid + 3], 255)                           # (solid inside the circle)
        colours = {bytes(p[i:i + 4]) for i in range(0, len(p), 4)}
        self.assertIn(bytes(mb.WHITE) + b'\xff', colours)
        self.assertIn(bytes(mb.RED) + b'\xff', colours)
        self.assertEqual(len(mb.bc7_encode(p, n, n)), (n // 4) ** 2 * 16)
        # (white and red together in the middle of the circle, well inside it)
        lit = [(i // 4 % n, i // 4 // n) for i in range(0, len(p), 4) if p[i] > 128]
        for axis in (0, 1):
            lo, hi = min(q[axis] for q in lit), max(q[axis] for q in lit)
            self.assertLessEqual(abs(lo + hi + 1 - n), 2)
        self.assertLess(max(((x + .5 - n / 2) ** 2 + (y + .5 - n / 2) ** 2) ** .5 for x, y in lit), n / 2 * 0.85)


class Sign(unittest.TestCase):
    def test_runtime_knows_the_same_block(self):
        import re
        with open(os.path.join(ROOT, 'runtime', 'hle_door.h'), encoding='utf-8') as f:
            m = re.search(r'door_sign\[16\] = \{([^}]*)\}', f.read())
        sign = bytes(int(v, 16) for v in m.group(1).split(','))
        self.assertEqual(sign + bytes(16 - len(sign)), mb.SIGN)

    def test_sign_is_a_clear_block_and_first(self):
        self.assertEqual({p[3] for p in mb.bc7_values(mb.SIGN)}, {0})
        arc = mb.make_layout(layout_arc())
        tex = {n: b for n, b, _a in css_layout.sarc_read(arc)}[mb.TEXTURES]
        w, h, bh, at, size, block = mb._one_level(tex, mb.PREVIEW, mb.BC7_SRGB)
        self.assertEqual(mb.from_block_linear(tex[at:at + size], (w + 3) // 4 * block, (h + 3) // 4, bh)[:16], mb.SIGN)


class BlockLinear(unittest.TestCase):
    def test_size(self):
        self.assertEqual(mb._level(280, 35, 2), (2, 20480))   # (140 x 140 in BC4: 5 GOBs across, 2 blocks of 4 down)
        self.assertEqual(mb._level(128, 16, 4), (1, 2048))    # (a short level uses a lower block)
        self.assertEqual(mb._level(64, 8, 4), (0, 512))

    def test_place_in_a_gob(self):
        self.assertEqual([mb._gob_offset(x, y) for x, y in ((0, 0), (16, 0), (32, 0), (0, 1), (0, 2), (63, 7))],
                         [0, 32, 256, 16, 64, 511])

    def test_there_and_back(self):
        for row, rows, bh in ((280, 35, 2), (64, 8, 0), (200, 70, 4), (24, 3, 1)):
            linear = bytes((i * 7 + i // 251) % 256 for i in range(row * rows))
            packed = mb.to_block_linear(linear, row, rows, bh)
            self.assertEqual(len(packed), mb._level(row, rows, bh)[1])
            self.assertEqual(mb.from_block_linear(packed, row, rows, bh), linear)

    def test_second_block_row(self):
        # (row 32 of a level of block height 4: the second block, after every GOB column's first)
        linear = bytearray(128 * 40)
        linear[32 * 128] = 0xAA
        self.assertEqual(mb.to_block_linear(bytes(linear), 128, 40, 2).index(0xAA), 2 * 2048)


class Mark(unittest.TestCase):
    def test_shape(self):
        m = mb.mark(W, H)
        self.assertEqual(len(m), W * H)
        edge = [m[x] for x in range(W)] + [m[(H - 1) * W + x] for x in range(W)] + [m[y * W] for y in range(H)]
        self.assertEqual(max(edge), 0)
        solid = sum(v == 255 for v in m) / len(m)
        self.assertTrue(0.05 < solid < 0.30, solid)
        # (what is covered is the outline's own area, by the shoelace formula)
        area = sum(abs(sum(ax * by - bx * ay for (ax, ay), (bx, by) in zip(p, p[1:] + p[:1]))) / 2 for p in mb.OUTLINE)
        scale = W * mb.PART / (mb.RIGHT - mb.LEFT)
        self.assertAlmostEqual(sum(m) / 255 / (area * scale * scale), 1.0, delta=0.005)

    def test_in_the_middle(self):
        at = [i for i, v in enumerate(mb.mark(W, H)) if v]
        for lo, hi in ((min(i % W for i in at), max(i % W for i in at)), (min(at) // W, max(at) // W)):
            self.assertLessEqual(abs(lo + hi + 1 - W), 1)

    def test_four_pieces(self):
        # (the cross between them is clear all the way at the size the menu has it, and through the blocks too)
        m = mb.mark(W, H)
        for px in (m, mb.bc4_decode(mb.bc4_encode(m, W, H), W, H)):
            left, sizes = {i for i, v in enumerate(px) if v > 32}, []
            while left:
                todo, size = [left.pop()], 0
                while todo:
                    i = todo.pop()
                    size += 1
                    for j in (i - 1, i + 1, i - W, i + W):
                        if j in left:
                            left.remove(j)
                            todo.append(j)
                sizes.append(size)
            self.assertEqual(len(sizes), 4)
            self.assertGreater(min(sizes), 300)

    def test_the_launchers_outline(self):
        import re
        with open(os.path.join(ROOT, 'OpenSmash.Avalonia', 'Visuals', 'PlayScenes.cs'), encoding='utf-8') as f:
            text = re.search(r'"vanilla" => \[\[(.*?)\]\],', f.read(), re.S).group(1)
        theirs = []
        for piece in re.split(r'\bE\(', text)[1:]:
            points = []
            for bend, point in re.findall(r'Bend\(([^)]*)\)|\(([\d., ]+)\)', piece):
                v = [float(n) for n in (bend or point).split(',')]
                points += mb._bend(*zip(v[::2], v[1::2])) if bend else [tuple(v)]
            theirs.append(points)
        self.assertEqual(theirs, [[tuple(p) for p in piece] for piece in mb.OUTLINE])
        every = [p for piece in mb.OUTLINE for p in piece]
        self.assertEqual((min(x for x, _y in every), min(y for _x, y in every), max(x for x, _y in every),
                          max(y for _x, y in every)), (mb.LEFT, mb.TOP, mb.RIGHT, mb.BOTTOM))

    def test_same_at_any_size(self):
        small, big = mb.mark(70, 70), mb.mark(140, 140)
        a, b = sum(small) / len(small), sum(big) / len(big)
        self.assertLess(abs(a - b), 1.5)
        wide = mb.mark(200, 100)   # (in the middle of a picture that is not square)
        self.assertEqual(max(wide[y * 200 + x] for y in range(100) for x in list(range(40)) + list(range(160, 200))), 0)

    def test_shadow(self):
        m, s = mb.mark(W, H), mb.shadow(W, H)
        self.assertLessEqual(max(s), mb.GLOW)
        self.assertGreater(max(s), mb.GLOW // 2)
        self.assertEqual(max(sv for mv, sv in zip(m, s) if mv == 255), 0)
        self.assertGreater(sum(1 for mv, sv in zip(m, s) if mv == 0 and sv > 8), sum(v == 255 for v in m))


class Layout(unittest.TestCase):
    def test_two_pictures_only(self):
        # (the preview at the game's own size: a small one has far more blocks where white, red and the ground meet,
        #  which one line of colours cannot hold)
        arc = layout_arc([('other^s', mb.BC4_UNORM, 64, 64, 1, 1), (mb.SHADOW, mb.BC4_UNORM, W, H, 1, 2),
                          (mb.PICTURE, mb.BC4_UNORM, W, H, 1, 2), ('last^u', 0x2006, 32, 32, 1, 0),
                          (mb.PREVIEW, mb.BC7_SRGB, 452, 452, 1, 4)])
        out = mb.make_layout(arc)
        before = {n: b for n, b, _a in css_layout.sarc_read(arc)}
        after = {n: b for n, b, _a in css_layout.sarc_read(out)}
        self.assertEqual(list(before), list(after))
        self.assertEqual(before['blyt/main_menu.bflyt'], after['blyt/main_menu.bflyt'])
        old, new = before[mb.TEXTURES], after[mb.TEXTURES]
        self.assertEqual(len(old), len(new))
        tex = mb.textures(old)
        self.assertEqual(mb.textures(new), tex)
        changed = sorted((tex[n][5], tex[n][5] + tex[n][6]) for n in (mb.PICTURE, mb.SHADOW, mb.PREVIEW))
        at = 0
        for a, b in changed:
            self.assertEqual(old[at:a], new[at:a])
            self.assertNotEqual(old[a:b], new[a:b])
            at = b
        self.assertEqual(old[at:], new[at:])
        w, h, px = mb.read_picture(new, mb.PICTURE)
        self.assertEqual((w, h), (W, H))
        self.assertLessEqual(max(abs(a - b) for a, b in zip(px, mb.mark(W, H))), 19)
        _w, _h, sh = mb.read_picture(new, mb.SHADOW)
        self.assertLessEqual(max(abs(a - b) for a, b in zip(sh, mb.shadow(W, H))), 12)
        w, h, pv = mb.read_picture(new, mb.PREVIEW, mb.BC7_SRGB)
        self.assertEqual((w, h), (452, 452))
        want = mb.preview(452, 452)
        self.assertLess(sum(abs(a - b) for a, b in zip(pv, want)) / len(want), 0.5)

    def test_refused(self):
        two = [(mb.PICTURE, mb.BC4_UNORM, W, H, 1, 2), (mb.SHADOW, mb.BC4_UNORM, W, H, 1, 2)]
        for pictures, word in (([(mb.PICTURE, mb.BC4_UNORM, W, H, 1, 2)], 'has no picture'),
                               (two, 'has no picture'),
                               (two + [(mb.PREVIEW, 0x1C06, 100, 100, 1, 3)], 'not as the game'),
                               ([(mb.PICTURE, 0x2006, W, H, 1, 2), (mb.SHADOW, mb.BC4_UNORM, W, H, 1, 2)], 'not as the game'),
                               ([(mb.PICTURE, mb.BC4_UNORM, W, H, 2, 2), (mb.SHADOW, mb.BC4_UNORM, W, H, 1, 2)], 'not as the game')):
            with self.assertRaises(mb.Error) as e:
                mb.make_layout(layout_arc(pictures))
            self.assertIn(word, str(e.exception))
        with self.assertRaises(mb.Error):
            mb.make_layout(css_layout.sarc_write([('blyt/main_menu.bflyt', b'FLYT', 16)]))

    def test_text_patch(self):
        self.assertEqual(msbt.read_xmsbt(mb.text_patch()), [(mb.NAME_LABEL, 'OpenSmash'), (mb.HELP_LABEL, mb.HELP)])
        self.assertLessEqual(len(mb.HELP), 40)   # (one line under the menu)
        self.assertNotIn('\n', mb.HELP)


class FakeTable:
    def __init__(self, layout=None):
        self.files = {mb.LAYOUT: layout_arc() if layout is None else layout}

    def file_targets(self, path):
        return [(path, 0)] if path in self.files else None

    def region_targets(self, path):
        return [(path, 0, None)] if path in self.files else []

    def original(self, path, _data):
        return self.files[path]


class ModsUse(unittest.TestCase):
    def test_switch(self):
        self.assertFalse(mods.menu_button_wanted({}))
        self.assertFalse(mods.menu_button_wanted({'SSBU_SHOP_MENU': '0'}))
        self.assertTrue(mods.menu_button_wanted({'SSBU_SHOP_MENU': '1'}))

    def test_made_kept_gone(self):
        with tempfile.TemporaryDirectory() as d:
            tree = mods.Tree(d)
            folder = os.path.join(tree.work, 'menu_button')
            said = []
            self.assertEqual(mods.menu_button(tree, [], FakeTable(), folder, said.append, wanted=False), [])
            self.assertFalse(os.path.exists(folder))
            self.assertEqual(said, [])
            made = mods.menu_button(tree, [], FakeTable(), folder, said.append, wanted=True)
            self.assertEqual([p for p, _s in made], [mb.LAYOUT, mb.TEXT])
            self.assertTrue(all(os.path.isfile(s) for _p, s in made))
            self.assertIn("OpenSmash's name and picture", said[-1])
            stamp = os.path.getmtime(made[0][1])
            self.assertEqual(mods.menu_button(tree, [], FakeTable(), folder, said.append, wanted=True), made)
            self.assertEqual(os.path.getmtime(made[0][1]), stamp)     # (kept: nothing it is made from changed)
            self.assertEqual(mods.menu_button(tree, [], FakeTable(), folder, said.append, wanted=False), [])
            self.assertFalse(os.path.exists(folder))

    def test_with_arcropolis(self):
        # (the files in mods/.characters, a mod's own layout hidden from ARCropolis, its text patches not)
        with tempfile.TemporaryDirectory() as d:
            tree = mods.Tree(d)
            for rel in (mb.LAYOUT, mb.TEXT):
                own = os.path.join(tree.mods, 'theme', *rel.split('/'))
                os.makedirs(os.path.dirname(own), exist_ok=True)
                with open(own, 'wb') as f:
                    f.write(layout_arc() if rel == mb.LAYOUT else mb.text_patch())
            said = []
            image = mock.Mock()
            with mock.patch.object(mods, 'RomfsImage', return_value=image), \
                    mock.patch.object(mods, 'romfs_entries', return_value=[('data.arc', 0, 0)]), \
                    mock.patch.object(mods, 'Arc'), mock.patch.object(mods, 'Table', return_value=FakeTable()), \
                    mock.patch.object(mods, 'close_image'), mock.patch.dict(os.environ, {'SSBU_SHOP_MENU': '1'}):
                mods.menu_button_arcropolis(tree, ['theme'], said.append)
                top = os.path.join(tree.mods, mods.MENU_BUTTON)
                self.assertTrue(all(os.path.isfile(os.path.join(top, *rel.split('/'))) for rel in (mb.LAYOUT, mb.TEXT)))
                with open(os.path.join(d, 'dump', 'skyline', 'hidden.txt')) as f:
                    self.assertEqual(f.read().split(), ['theme/' + mb.LAYOUT])
            with mock.patch.object(mods, 'RomfsImage', return_value=image), \
                    mock.patch.object(mods, 'romfs_entries', return_value=[('data.arc', 0, 0)]), \
                    mock.patch.object(mods, 'Arc'), mock.patch.object(mods, 'Table', return_value=FakeTable()), \
                    mock.patch.object(mods, 'close_image'), mock.patch.dict(os.environ, {'SSBU_SHOP_MENU': '0'}):
                mods.menu_button_arcropolis(tree, ['theme'], said.append)
                self.assertFalse(os.path.exists(os.path.join(tree.work, 'menu_button')))
                self.assertFalse(os.path.exists(top))

    def test_a_mods_own_layout(self):
        with tempfile.TemporaryDirectory() as d:
            tree = mods.Tree(d)
            own = os.path.join(tree.mods, 'theme', *mb.LAYOUT.split('/'))
            os.makedirs(os.path.dirname(own))
            with open(own, 'wb') as f:
                f.write(layout_arc([('x^s', mb.BC4_UNORM, 64, 64, 1, 1), (mb.SHADOW, mb.BC4_UNORM, 80, 80, 1, 2),
                                    (mb.PICTURE, mb.BC4_UNORM, 80, 80, 1, 2), PREVIEW]))
            said = []
            made = mods.menu_button(tree, ['theme'], FakeTable(), os.path.join(tree.work, 'mb'), said.append, wanted=True)
            self.assertIn('theme', said[-1])
            with open(made[0][1], 'rb') as f:
                tex = {n: b for n, b, _a in css_layout.sarc_read(f.read())}[mb.TEXTURES]
            self.assertEqual(mb.read_picture(tex, mb.PICTURE)[:2], (80, 80))   # (the mod's size, not the game's)

    def test_unknown_layout_left(self):
        with tempfile.TemporaryDirectory() as d:
            tree = mods.Tree(d)
            folder = os.path.join(tree.work, 'mb')
            said = []
            odd = layout_arc([(mb.PICTURE, 0x2006, W, H, 1, 2), (mb.SHADOW, mb.BC4_UNORM, W, H, 1, 2)])
            self.assertEqual(mods.menu_button(tree, [], FakeTable(odd), folder, said.append, wanted=True), [])
            self.assertIn('left as the shop button', said[-1])
            self.assertFalse(os.path.exists(folder))
            table = FakeTable()
            table.files = {}
            self.assertEqual(mods.menu_button(tree, [], table, folder, said.append, wanted=True), [])


GAME_TEXT = a_msbt([(mb.NAME_LABEL, 'the shop'), (mb.HELP_LABEL, 'its help'), ('other', 'kept')])
MSG = 'ui/message/msg_menu.msbt'


def data_arc(files, regional={}):
    """(its header and file table, its file section) of a data.arc of 13.0.5's form with `files` {path: bytes}, one folder
    each (test_arc_table's, for more than one file). regional: {path: {region: bytes}}, files of those with one for each."""
    n, stored = len(files), {p: compress(b) for p, b in files.items()}
    each = [(p, r, b) for p, by in regional.items() for r, b in by.items()]
    more, regions = len(each), max(map(len, regional.values()), default=0)
    t = bytearray(struct.pack('<11I', 0, n, n, 0, n, 0, n, n + more + len(regional), n + more, 0, 0)) + bytes(0x38 - 44)
    t += struct.pack('<BBHIIIIIII', regions, 0, 0, 0x0D0005, 0, 0, 0, 0, 0, 0) + bytes(12 * regions) + struct.pack('<4I', 0, 0, 0, 0)
    t += struct.pack('<4I', n, 1, 0, n)
    paths = list(files)
    t += b''.join(struct.pack('<Q', v) for v in sorted((hash40(p) | i << 40 for i, p in enumerate(paths)),
                                                       key=lambda v: v & (1 << 40) - 1))
    t += b''.join(struct.pack('<Q', hash40(p) | i << 40) + bytes(24) for i, p in enumerate(paths))
    t += b''.join(struct.pack('<2I', 0, i) for i in range(n))
    chunks, body = [], b''
    theirs, inside, first = [], [], {}   # (each region's data: in its file's folder; what they are listed as)
    for i, p in enumerate(paths):
        chunk = stored[p] + bytes(-len(stored[p]) % 16)
        if p in regional:   # (an entry of none, then one for each region)
            first[p] = n + len(inside)
            inside.append((i, i, 0))
            for r, data in regional[p].items():
                inside.append((i, n + len(theirs), 0))
                theirs.append((len(chunk) // 4, len(compress(data)), len(data), 3))
                chunk += compress(data) + bytes(-len(compress(data)) % 16)
        chunks.append(struct.pack('<QIIIII', len(body), len(files[p]), len(chunk), i, 1, 0xFFFFFF))
        body += chunk
    t += b''.join(chunks)
    t += b''.join(struct.pack('<4I', i, i, first.get(p, i), 0x8000 if p in regional else 0) for i, p in enumerate(paths))
    t += b''.join(struct.pack('<3I', *e) for e in [(i, i, 0) for i in range(n)] + inside)
    t += b''.join(struct.pack('<4I', *e) for e in [(0, len(stored[p]), len(files[p]), 3) for p in paths] + theirs)
    t += bytes(max(0, V3_TABLE_SIZE - len(t)))
    struct.pack_into('<I', t, 0, len(t))
    packed = compress(bytes(t))
    return (struct.pack('<7Q', MAGIC, 0x38, FILE_DATA, 0, FS, 0, 0) + bytes(FS - 0x38)
            + struct.pack('<4I', 0x10, len(t), len(packed), len(packed) + 0x10) + packed), body


def game_image(folder, files, regional={}):
    """The made-up game in `folder`: a RomFS with data_arc's archive, its tables after it as in the game's, read through
    a layer map (the archive's file section starts 2 GB in: a hole). romfs.cfg's bytes."""
    head, body = data_arc(files, regional)
    body += bytes(-len(body) % 16)
    image = romfs(b'')   # (its data starts at 0x100)
    rhdr, tables = list(struct.unpack_from('<10Q', image)), bytearray(image[0x50:0x100])
    size = FILE_DATA + len(body)
    for k in (1, 3, 5, 7):
        rhdr[k] += 0x100 + size - 0x50
    struct.pack_into('<Q', tables, 0x18 + 0x10, size)   # (data.arc's entry: the tables have 0x18 bytes of folders first)
    front = struct.pack('<10Q', *rhdr) + bytes(0xB0) + head
    (folder / 'game.bin').write_bytes(front + body + tables)
    nca.write_layers(str(folder / 'romfs.layers'), 0x100 + size + len(tables),
                     [(0, 0, 0), (len(front), nca.LAYER_ZERO, 0), (0x100 + FILE_DATA, 0, len(front))])
    return f"layered\n{folder / 'romfs.layers'}\n{folder / 'game.bin'}\n".encode()


class StartsCase(unittest.TestCase):
    """The launcher's starts over a made-up game, one after another, as the player would (test_menu_level.py's too)."""

    def game_files(self):
        return {mb.LAYOUT: layout_arc(), MSG: GAME_TEXT}

    def setUp(self):
        self.tmp = tempfile.TemporaryDirectory()
        self.addCleanup(self.tmp.cleanup)
        self.root = Path(self.tmp.name)
        self.tree = mods.Tree(str(self.root))
        self.said = []
        for target in ('hook_lists', 'seed_lists', 'prune_patches', 'write_c', 'cache_mod_plugins'):
            self.patch(skyline, target)
        self.patch(skyline, 'generate_image', return_value=False)
        self.patch(skyline, 'built_in', return_value=True)
        self.patch(skyline, 'module_of', side_effect=lambda _p, source, _r, _f=None: (Path(source).stem.upper(), Path(source).stem))
        self.patch(paramconfig, 'write')
        self.patch(mb, 'preview', side_effect=lambda w, h: b'\x10\x20\x30\xff' * (w * h))   # (its own tests draw it: quicker)
        modules = self.root / 'dump' / 'modules'
        modules.mkdir(parents=True)
        (self.root / 'dump' / 'skyline').mkdir()
        self.game_cfg = game_image(modules, self.game_files())
        (modules / 'romfs.cfg').write_bytes(self.game_cfg)

    def patch(self, *a, **k):
        p = mock.patch.object(*a, **k)
        p.start()
        self.addCleanup(p.stop)

    def arcropolis(self):
        self.put('skyline/plugins/libarcropolis.nro', b'synthetic')

    def put(self, rel, data):
        path = self.root / rel
        path.parent.mkdir(parents=True, exist_ok=True)
        path.write_bytes(data)

    def mod(self, name, files):
        for rel, data in files.items():
            self.put(f'mods/{name}/{rel}', data)
        state = self.tree.load()
        state['mods'][name] = {'enabled': True}
        self.tree.save(state)

    def start(self, command, switch, level=None, keep=True):
        """`os_mods.py <command>` as the launcher runs it. keep: with the game's items kept, as what is told of the places ours are in
        is of them alone (what is left out: test_menu_less.py)."""
        self.said.clear()
        env = {k: v for k, v in os.environ.items() if k not in ('SSBU_SHOP_MENU', 'SSBU_MENU_LEVEL', 'SSBU_MENU_KEEP')}
        env |= {'SSBU_MENU_KEEP': '1'} if keep else {}
        env |= ({'SSBU_SHOP_MENU': '1'} if switch else {}) | ({'SSBU_MENU_LEVEL': level} if level is not None else {})
        with mock.patch.dict(os.environ, env, clear=True), mock.patch.object(os_mods, 'ROOT', str(self.root)), \
                mock.patch.object(os_mods, 'log', self.said.append), mock.patch('sys.stdout'):
            self.assertEqual(os_mods.main(['os_mods.py', command]) or 0, 0, self.said)

    def reads(self, path, region=None):
        """A file of data.arc as romfs.cfg gives it to the game (a file with one for each region: that region's)."""
        image = nca.RomfsImage(self.tree.cfg)
        try:
            at = next(o for p, o, _s in nca.romfs_entries(image) if p == 'data.arc')
            arc = Arc(lambda off, n: image.read(at + off, n))
            if region:
                table = mods.Table(arc)
                return table.original(*next((f, d) for f, d, rs in table.region_targets(path) if region in rs))
            return arc.get(path)
        finally:
            mods.close_image(image)

    def listed(self, name='mods.txt'):
        path = self.root / 'dump' / 'skyline' / name
        return path.read_text().splitlines() if path.exists() else []

    def applied(self):
        return json.loads((self.root / 'dump/mods/applied.json').read_text())

    def files(self):
        """Every file of the install, but mods.py's copy of romfs.cfg (kept from the first start on)."""
        return {str(p.relative_to(self.root)): p.read_bytes() for p in self.root.rglob('*') if p.is_file()}

    def assert_nothing_left(self):
        self.assertEqual(Path(self.tree.cfg).read_bytes(), self.game_cfg)
        for rel in ('mods/' + mods.MENU_BUTTON, 'dump/mods/menu_button', 'dump/mods/overlay.bin', 'dump/modules/romfs_mods.layers'):
            self.assertFalse((self.root / rel).exists(), rel)
        self.assertNotIn(mods.MENU_BUTTON, self.listed() + self.listed('mods_all.txt'))


class Starts(StartsCase):
    def assert_layer(self):
        self.assertEqual(self.reads(mb.LAYOUT), mb.make_layout(layout_arc()))
        self.assertEqual(self.reads(MSG), msbt.patch_bytes(GAME_TEXT, mb.text_patch()))
        self.assertEqual(self.applied()['mods'], [])

    def assert_folder(self, layout=None):
        """mods/.menu-button holds the button's two files and nothing else; the game's own data is as it was."""
        top = self.root / 'mods' / mods.MENU_BUTTON
        self.assertEqual({p.relative_to(top).as_posix(): p.read_bytes() for p in top.rglob('*') if p.is_file()},
                         {mb.LAYOUT: mb.make_layout(layout or layout_arc()), mb.TEXT: mb.text_patch()})
        self.assertEqual(Path(self.tree.cfg).read_bytes(), self.game_cfg)

    def test_without_arcropolis_no_mod_on(self):
        for command in ('vanilla', 'apply'):
            with self.subTest(command):
                self.start(command, True)
                self.assert_layer()
                self.start(command, True)   # (twice in a row: the same)
                self.assert_layer()
                self.start('vanilla' if command == 'apply' else 'apply', False)
                self.assert_nothing_left()

    def test_without_arcropolis_vanilla_has_the_button_alone(self):
        theme = layout_arc([('x^s', mb.BC4_UNORM, 64, 64, 1, 1), (mb.SHADOW, mb.BC4_UNORM, 80, 80, 1, 2),
                            (mb.PICTURE, mb.BC4_UNORM, 80, 80, 1, 2), PREVIEW])
        own = '<?xml version="1.0" encoding="utf-16"?><xmsbt><entry label="other"><text>a mod</text></entry></xmsbt>'
        self.mod('Theme', {mb.LAYOUT: theme, mb.TEXT: own.encode('utf-16')})
        # (what a mod's plugin adds to the select screen, and to files as they load: not Vanilla's either)
        with mock.patch.object(mods, 'plugin_file_callbacks') as callbacks, mock.patch.object(mods.csk, 'load', return_value=[]) as added:
            self.start('vanilla', True)
            callbacks.assert_not_called()
            added.assert_not_called()
        self.assert_layer()
        self.assertTrue(self.tree.load()['mods']['Theme']['enabled'])
        self.start('apply', True)
        self.assertEqual(self.reads(mb.LAYOUT), mb.make_layout(theme))
        self.assertEqual(self.reads(MSG), msbt.patch_bytes(msbt.patch_bytes(GAME_TEXT, own.encode('utf-16')), mb.text_patch()))
        self.assertEqual(self.applied()['mods'], ['Theme'])
        self.start('apply', False)   # (the mod stays, the button goes)
        self.assertEqual(self.reads(mb.LAYOUT), theme)
        self.assertFalse((self.root / 'dump/mods/menu_button').exists())

    def test_with_arcropolis_vanilla(self):
        self.arcropolis()
        self.mod('Theme', {mb.LAYOUT: layout_arc([(mb.PICTURE, 0x2006, W, H, 1, 2)]), 'fighter/mario/x.bin': b'x'})
        self.put('mods/.characters/ui/param/database/ui_chara_db.prc', b'made from a mod')
        self.start('vanilla', True)   # (the very first start: no list there yet)
        self.assertEqual(self.listed(), [mods.MENU_BUTTON])
        self.assert_folder()
        self.assertEqual(self.applied(), {'mods': [], 'files': 0, 'skipped': {}, 'arcropolis': True})
        self.assertFalse(self.tree.is_modded())
        self.assertEqual(os_mods.mods_running(self.tree), 0)
        self.start('vanilla', False)
        self.assert_nothing_left()
        self.assertEqual(self.listed(), [])

    def test_with_arcropolis_modded(self):
        self.arcropolis()
        self.start('apply', True)
        self.assertEqual(self.listed(), [mods.MENU_BUTTON])
        self.assert_folder()
        self.assertEqual(self.applied()['mods'], [])
        theme = layout_arc([(mb.SHADOW, mb.BC4_UNORM, 80, 80, 1, 2), (mb.PICTURE, mb.BC4_UNORM, 80, 80, 1, 2), PREVIEW])
        self.mod('Theme', {mb.LAYOUT: theme})
        self.start('apply', True)
        self.assertEqual(self.listed(), ['Theme', mods.MENU_BUTTON])
        self.assert_folder(theme)
        self.assertEqual(self.listed('hidden.txt'), ['Theme/' + mb.LAYOUT])
        self.assertEqual(os_mods.mods_running(self.tree), 1)
        self.start('vanilla', True)   # (the game's own layout again, not the mod's)
        self.assertEqual(self.listed(), [mods.MENU_BUTTON])
        self.assert_folder()
        self.start('apply', True)
        self.assertEqual(self.listed(), ['Theme', mods.MENU_BUTTON])
        self.start('vanilla', False)
        self.assert_nothing_left()
        self.start('apply', False)
        self.assert_nothing_left()
        self.assertEqual(self.listed(), ['Theme'])
        self.assertEqual(self.listed('hidden.txt'), [])

    def test_without_the_switch_as_if_it_had_never_been(self):
        for arcropolis in (False, True):
            if arcropolis:
                self.arcropolis()
            for command in ('vanilla', 'apply'):
                with self.subTest(arcropolis=arcropolis, command=command):
                    self.start('apply', False)
                    self.start(command, False)
                    before = self.files()
                    self.start('vanilla', True)
                    self.start('apply', True)
                    self.start('apply', False)
                    self.start(command, False)
                    self.assertEqual(self.files(), before)

    def test_a_button_that_cannot_be_made_never_stops_a_start_without_mods(self):
        for arcropolis in (False, True):
            if arcropolis:
                self.arcropolis()
            for name, broken in (('write_mod', mb.Error('odd')), ('write_mod', OSError('disk full'))):
                with self.subTest(arcropolis=arcropolis, broken=broken), mock.patch.object(mb, name, side_effect=broken):
                    self.start('vanilla', True)
                    self.assertTrue(any('left as the shop button' in line for line in self.said), self.said)
                    self.assertEqual(Path(self.tree.cfg).read_bytes(), self.game_cfg)
                    self.assertEqual(self.listed(), [])

    def test_hdr_mode_is_left_alone(self):
        self.arcropolis()
        self.put('dump/hdr/installed.json', b'{}')
        for name in mods.HDR_FOLDERS[:3]:
            self.put(f'mods/{name}/ui/x.bin', b'x')
        self.start('apply', True)
        self.assertEqual(self.listed(), [mods.MENU_BUTTON])
        state = self.tree.load()
        state['hdr_only'] = {'workspace': True, 'mods': list(mods.HDR_FOLDERS[:3])}
        self.tree.save(state)
        skyline.write_mods_list(str(self.root), self.said.append)
        self.assertEqual(self.listed(), list(mods.HDR_FOLDERS[:3]))


if __name__ == '__main__':
    unittest.main()
