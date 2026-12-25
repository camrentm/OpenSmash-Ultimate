"""tools/menu_button.py, the main menu's shop button as OpenSmash's own, and tools/mods.py's use of it
(menu_button): a made-up layout archive with made-up pictures of the game's formats, no game data.

  - one channel in 4x4 blocks (BC4): a flat block is exact, any block within the step between its ends;
  - block linear: there and back gives the same bytes, the size is the console's (64-byte x 8-row GOBs in blocks),
    and the place of a byte is the one runtime/gpu_texture.c reads it from (gob_offset there);
  - colour in 4x4 blocks (BC7's mode 6): flat and two-colour blocks within 1 whichever colour comes first, the
    mode's bit where the format has it; the preview clear outside its circle, with the mark's white and red;
  - the mark: clear at the picture's edge, solid inside, the same at any size; its shadow clear where the mark is;
  - make_layout: the two pictures drawn again where they were, every other byte of the archive's files as it was;
    a picture of another format, or a missing one, is refused;
  - the text patch: the two labels, read by tools/msbt.py;
  - mods.menu_button: made under the switch, kept while nothing changes, gone without it, and a layout it does
    not know left as it is."""
import os
import struct
import sys
import tempfile
import unittest

ROOT = os.path.dirname(os.path.dirname(os.path.abspath(__file__)))
sys.path.insert(0, os.path.join(ROOT, 'tools'))
import css_layout  # noqa: E402
import menu_button as mb  # noqa: E402
import mods  # noqa: E402
import msbt  # noqa: E402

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

    def test_another_mode_is_not_read(self):
        self.assertIsNone(mb.bc7_values(bytes([0x20]) + bytes(15)))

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


class Sign(unittest.TestCase):
    def test_runtime_knows_the_same_block(self):
        import re
        with open(os.path.join(ROOT, 'runtime', 'hle_hid.c'), encoding='utf-8') as f:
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
        arc = layout_arc()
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
        self.assertEqual((w, h), (100, 100))
        want = mb.preview(100, 100)
        self.assertLess(sum(abs(a - b) for a, b in zip(pv, want)) / len(want), 1.5)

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


class FakeTable:
    def __init__(self, layout=None):
        self.files = {mb.LAYOUT: layout_arc() if layout is None else layout}

    def file_targets(self, path):
        return [(path, 0)] if path in self.files else None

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
        from unittest import mock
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
                top = os.path.join(tree.mods, mods.CHARACTERS)
                self.assertTrue(all(os.path.isfile(os.path.join(top, *rel.split('/'))) for rel in (mb.LAYOUT, mb.TEXT)))
                with open(os.path.join(d, 'dump', 'skyline', 'hidden.txt')) as f:
                    self.assertEqual(f.read().split(), ['theme/' + mb.LAYOUT])
            with mock.patch.object(mods, 'RomfsImage', return_value=image), \
                    mock.patch.object(mods, 'romfs_entries', return_value=[('data.arc', 0, 0)]), \
                    mock.patch.object(mods, 'Arc'), mock.patch.object(mods, 'Table', return_value=FakeTable()), \
                    mock.patch.object(mods, 'close_image'), mock.patch.dict(os.environ, {'SSBU_SHOP_MENU': '0'}):
                mods.menu_button_arcropolis(tree, ['theme'], said.append)
                self.assertFalse(os.path.exists(os.path.join(tree.work, 'menu_button')))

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


if __name__ == '__main__':
    unittest.main()
