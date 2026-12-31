"""OpenSmash's button in the game's Vault > Replays (SSBU_MENU_LEVEL=1): tools/menu_level.py add_vault and join_vault, its pictures
(tools/menu_button.py card, rimmed_icon) and tools/mods.py's use of them. Made-up scripts, layouts and pictures of the game's formats,
no game data; names as long as their place allows (test_menu_row.py LONG).
  - the layout: one more part with a copy of the window's button, our label and icons; every pane, picture and animation of the
    game's as it was; what is missing or not as known is said;
  - the arrangement: four in the height of three, none reaching into the next, ours second; the game's three as they were in all else;
  - the script, where lua5.3 and luac5.3 are installed: the game's own buttons and calls as they were, ours one more entry, our
    arrangement in the place of theirs, and nothing changed over a window without our button;
  - the preview: cut as the game's own is, its sign in a clear corner; upright where that has no edge to be read, and said so; the icon's
    size and rim;
  - the words of each region;
  - whole starts on both routes: with the row and the button in Online > Smash, and each alone when the others can't be made."""
import json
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
import main_menu_probe as probe  # noqa: E402
import menu_button as mb  # noqa: E402
import menu_level as ml  # noqa: E402
import mods  # noqa: E402
import msbt  # noqa: E402
import test_menu_button as tmb  # noqa: E402
import test_menu_online as onl  # noqa: E402
import test_menu_row as row  # noqa: E402
from test_css_layout import tag, target  # noqa: E402
from test_menu_row import DATA, IN, LONG, OUT, bflan, bflyt, contents, game_finds, group, lines, materials, pane, part, pic, section, shows  # noqa: E402

PART = ml.VAULT_PART
ANIMS = ('BlinkOff', 'BlinkOn', 'Decide', 'Disable', 'OnOff', 'SelectOff', 'SelectOn')
WORDS = ('mnu_replay_replay_data', 'mnu_replay_movie', 'mnu_replay_movie_edit')
HEIGHTS = {'lay_00': (150.0, -130.0, -900.0), 'lay_01': (250.0, 10.0, -230.0)}
GIVEN = ('set_icon_off_disable', 'set_icon_on_disable', 'set_txt_disable', 'set_icon_off', 'set_icon_on', 'set_txt')


def sized(sec, w, h):
    sec = bytearray(sec)
    struct.pack_into('<2f', sec, 76, w, h)
    return bytes(sec)


def words(name, material, label):
    sec = bytearray(row.text(name, material, label))
    struct.pack_into('<2f', sec, 0x70, 60.0, 100.0)
    return bytes(sec)


def gives(name, k):
    """The window's button `k`: a part that is given icons and texts, and a last thing with no name."""
    own = [pic(n, 1 + 2 * k + ('_on' in n)) if 'icon' in n else words(n, 7, WORDS[k]) for n in GIVEN]
    first = 0x60 + 0x28 * (len(own) + 1) + len(ml.padded(PART))
    table = b''
    for n, sec in zip(GIVEN, own):
        table += n.encode().ljust(24, b'\0') + struct.pack('<4B3I', 1, 0, 0, 0, first, 0, 0)
        first += len(sec)
    sec = pane(b'prt1', name, struct.pack('<Iff', len(own) + 1, 1, 1) + table + bytes(0x28) + ml.padded(PART) + b''.join(own), at=(120.0, HEIGHTS['lay_00'][k], 0))
    return sized(sec, 900.0, 250.0)


def hidden(sec):
    sec = bytearray(sec)
    sec[8] &= 0xFE
    return bytes(sec)


def at_height(y, seen):
    """What an arrangement does to a button: its height, whether it is seen (a step)."""
    return [tag(b'FLPA', [target(1, 2, y)]), tag(b'FLVI', [struct.pack('<BBBBHHI', 0, 0, 1, 0, 1, 0, 12) + struct.pack('<fHH', 0.0, seen, 0)])]


def window_files():
    files, info = {}, []

    def add(name, body, anims, listed=None):
        files[f'blyt/{name}.bflyt'] = body
        files.update({f'anim/{name}_{a}.bflan': data for a, data in anims})
        info.extend([listed or name, *(a for a, _d in anims), ''])
    rows = [f'set_parts_btn_0{k}' for k in range(3)]
    pictures = ['colle_popup_image_00^u'] + [f'colle_popup_ico_0{k}_0{on}^{"su"[on]}' for k in (1, 2, 3) for on in (0, 1)]
    mats = [('pic_image', 0)] + [('set_icon', 1 + k) for k in range(6)] + [('set_txt', None), (LONG[28], None)]
    add('colle_popup', bflyt('colle_popup', lines(b'txl1', pictures), lines(b'fnl1', ['menu_font']), materials(mats), pane(b'pan1', 'RootPane'), IN,
                             pane(b'pan1', 'preview'), IN, pic('pic_image', 0), OUT,
                             pane(b'pan1', 'content'), IN, gives(rows[0], 0), gives(rows[1], 1), hidden(gives(rows[2], 2)), OUT, pane(b'pan1', LONG[24]), OUT,
                             group('RootGroup', []), group('selector_0', rows), group('btn_grp', rows), group('preview', ['pic_image']), group(LONG[34], [LONG[24]])),
        [(a, bflan(a, ['in_out_grp'], [('content', [tag(b'FLPA', [target(5, 2, 0.0)])])])) for a in ('in', 'out')]
        + [(a, bflan(a, ['btn_grp'], [(n, at_height(y, y > -850)) for n, y in zip(rows, ys)])) for a, ys in HEIGHTS.items()]
        + [(f'preview_0{k}', bflan(f'preview_0{k}', ['preview'], [('pic_image', [shows(0)])], [f'colle_popup_image_0{k}^u'])) for k in range(3)], 'colle_popup.bflyt')
    mats = [('set_icon_off', 0), ('set_txt', None), ('set_txt_disable', None), (LONG[28], None)]
    add(PART, bflyt(PART, lines(b'txl1', ['com_white32^s']), lines(b'fnl1', ['menu_font']), materials(mats), pane(b'pan1', 'RootPane'), IN,
                    words('set_txt_disable', 2, 'words_of_no_message'), pic('set_icon_off', 0), pic('set_icon_on', 0), words('set_txt', 1, 'words_of_no_message'), DATA,
                    part('set_pats_btn_key_help', 'com_btn_keyhelp_04'), sized(pane(b'bnd1', 'hit'), 820.0, 180.0), pane(b'pan1', LONG[24]), OUT,
                    group('RootGroup', []), group(LONG[34], [LONG[24]])),
        [(a, bflan(a, ['blink_grp'], [('set_txt', [tag(b'FLVC', [target(16, 2, 255.0)])]), (LONG[28], [])])) for a in ANIMS])
    files['info/layout.info'] = '\0'.join(info).encode() + b'\0'
    return files


# (each of another size, the picked one's 40 larger; the preview far smaller than the game's: quicker)
PICTURES = [(f'colle_popup_image_0{k}^u', mb.BC7_SRGB, 64, 100, 1, 1) for k in range(3)] + [
    (f'colle_popup_ico_0{k}_0{on}^{"su"[on]}', (mb.BC4_UNORM, mb.BC7_SRGB)[on], w + 40 * on, h + 40 * on, 1, 1)
    for k, w, h in ((1, 96, 72), (2, 104, 88), (3, 112, 100)) for on in (0, 1)]


def window(change=None, pictures=None):
    files = window_files()
    if change:
        change(files)
    return row.menu_arc(files, pictures or PICTURES)


def linear(data, name, block):
    _f, w, h, _levels, bh, at, size = mb.textures(data)[name]
    return w, h, mb.from_block_linear(data[at:at + size], (w + 3) // 4 * block, (h + 3) // 4, bh)


class Layout(unittest.TestCase):
    @classmethod
    def setUpClass(cls):
        cls.game, cls.said = window(), []
        cls.before, cls.after = contents(cls.game), contents(ml.add_vault(cls.game, cls.said.append))

    def told(self, files, name):
        return probe.read_layout(files[f'blyt/{name}.bflyt'], True)

    def test_the_games_own_stay(self):
        self.assertEqual({n for n in self.before if self.after[n] != self.before[n]}, {'blyt/colle_popup.bflyt', 'info/layout.info', mb.TEXTURES})
        self.assertEqual({n for n in self.after if n not in self.before},
                         {'blyt/osmash_btn_replays.bflyt', 'anim/colle_popup_lay_os.bflan', 'anim/colle_popup_preview_os.bflan', *(f'anim/osmash_btn_replays_{a}.bflan' for a in ANIMS)})
        old, new = (mb.textures(f[mb.TEXTURES]) for f in (self.before, self.after))
        self.assertEqual(list(new), list(old) + ['osmash_icon_replays_off^s', 'osmash_icon_replays_on^u', ml.VAULT_PICTURE])
        for name, (*form, at, size) in old.items():
            self.assertEqual((list(new[name][:5]), self.after[mb.TEXTURES][new[name][5]:][:size]), (form, self.before[mb.TEXTURES][at:at + size]))
        for i, name in enumerate(new):
            self.assertEqual(game_finds(self.after[mb.TEXTURES], name), i)

    def test_the_window(self):
        a, b = (ml.Layout(f['blyt/colle_popup.bflyt']) for f in (self.before, self.after))
        at = b.pane(ml.VAULT_PANE)[0]
        theirs, ours = b.secs[at - 1], b.secs[at]
        self.assertEqual(ml.pane_name(theirs), 'set_parts_btn_02')
        self.assertEqual((ours[36:0x60], ours[8:12]), (theirs[36:0x60], theirs[8:12]))
        self.assertEqual(ours[8] & 1, 0)        # (hidden: only our arrangement shows it)
        self.assertEqual(b.path(ml.VAULT_PANE)[:-1], b.path('set_parts_btn_02')[:-1])
        changed = {b'grp1', b'txl1', b'mat1'}
        self.assertEqual([s for i, s in enumerate(b.secs) if i != at and bytes(s[:4]) not in changed], [s for s in a.secs if bytes(s[:4]) not in changed])
        self.assertEqual((b.names(b'txl1')[:7], b.materials()[:9]), (a.names(b'txl1'), a.materials()))
        self.assertEqual([bytes(m[:28]).rstrip(b'\0') for m in b.materials()[9:]], [b'set_icon'] * 4)
        told = self.told(self.after, 'colle_popup')['told']
        for g in ('selector_0', 'btn_grp'):
            self.assertIn(f'group {g}: set_parts_btn_00 set_parts_btn_01 set_parts_btn_02 {ml.VAULT_PANE}', told)
        for line in ('set_icon_off: = osmash_icon_replays_off^s', 'set_icon_on: = osmash_icon_replays_on^u', 'set_icon_off_disable: = osmash_icon_replays_off^s',
                     'set_icon_on_disable: = osmash_icon_replays_on^u', 'set_txt: text mnu_osm_vault_replays', 'set_txt_disable: text mnu_osm_vault_replays', ': place'):
            self.assertIn(f'{ml.VAULT_PANE} sets {line}', told)
        self.assertIn('set_parts_btn_02 sets set_txt: text mnu_replay_movie_edit', told)

    def test_the_button(self):
        was, now = self.told(self.before, PART), self.told(self.after, 'osmash_btn_replays')
        self.assertEqual([p[:9] for p in now['panes']], [p[:9] for p in was['panes']])
        self.assertEqual({p[2] for p in now['panes'] if not p[9]}, {'set_pats_btn_key_help'})
        self.assertEqual([t.replace('letters 48x80', 'letters 60x100') for t in now['told']], was['told'])
        self.assertEqual(sum('letters 48x80' in t for t in now['told']), 2)
        ours = ml.Layout(self.after['blyt/colle_popup.bflyt'])
        ours = ours.secs[ours.pane(ml.VAULT_PANE)[0]]
        for name in ml.VAULT_WORDS:             # (the same where the window gives the button its text)
            self.assertAlmostEqual(struct.unpack_from('<f', ours, ml.given_to(ours)[name] + 0x70)[0], 48.0, 3)
        for a in ANIMS:
            self.assertEqual(self.after[f'anim/osmash_btn_replays_{a}.bflan'], self.before[f'anim/{PART}_{a}.bflan'])

    def test_four_in_the_place_of_three(self):
        body = self.after['anim/colle_popup_lay_os.bflan']
        keys, groups, pictures = probe.animation_keys(body)
        self.assertEqual((groups, pictures), (probe.animation_keys(self.before['anim/colle_popup_lay_01.bflan'])[1], []))
        self.assertIn(b'lay_os\0', body)
        self.assertEqual(struct.unpack_from('<I', body, 0x0C)[0], len(body))
        got = {}
        for name, kind, what, found in keys:
            self.assertEqual((len(found), found[0][0]), (1, 0.0))
            got.setdefault(name, {})[kind, what] = found[0][1]
        self.assertEqual(sorted(got), ['set_parts_btn_00', 'set_parts_btn_01', 'set_parts_btn_02', ml.VAULT_PANE])
        for v in got.values():
            self.assertEqual(sorted(v), [('PA', 1), ('PA', 6), ('PA', 7), ('VI', 0)])
            self.assertEqual((v['VI', 0], v['PA', 6]), (1, v['PA', 7]))
        self.assertEqual(sorted(got, key=lambda n: -got[n]['PA', 1]), ['set_parts_btn_00', ml.VAULT_PANE, 'set_parts_btn_01', 'set_parts_btn_02'])
        ys, scale = sorted((v['PA', 1] for v in got.values()), reverse=True), got[ml.VAULT_PANE]['PA', 6]
        self.assertAlmostEqual(ys[0] + 125 * scale, 250 + 125, 0)          # (no higher and no lower than the game's three)
        self.assertAlmostEqual(ys[3] - 125 * scale, -230 - 125, 0)
        for a, b in zip(ys, ys[1:]):
            self.assertAlmostEqual(a - b, 175.4, 0)
            self.assertGreaterEqual(a - b + 0.2, (125 + 90) * scale)       # (the picked one's frame ends where the next can be picked)
        self.assertEqual(self.said, ['four buttons in the height of three, 0.82 of their size, at 273, 98, -78, -253'])

    def test_places(self):
        self.assertEqual(ml.vault_places([400, 0, -400], 250, 180), ([400.0, 133.3, -133.3, -400.0], 1.0))   # (room enough: as large as they were)
        for heights, cursor, hit in (([100, 0, -100], 250, 180), ([250, 10, -230], 250, 0), ([250, 10, -230], 100, 180)):
            with self.assertRaises(ml.Error) as e:
                ml.vault_places(heights, cursor, hit)
            self.assertIn('no room', str(e.exception))

    def test_the_picture(self):
        keys, groups, _p = probe.animation_keys(self.after['anim/colle_popup_preview_os.bflan'])
        self.assertEqual(([k[3] for k in keys], groups[0]), ([[(0.0, ml.VAULT_PICTURE)]], 'preview'))
        w, h, got = linear(self.after[mb.TEXTURES], ml.VAULT_PICTURE, 16)
        self.assertEqual((w, h, got[:16]), (64, 100, mb.sign(17)))
        alpha = mb.outline(self.before[mb.TEXTURES], ml.VAULT_SEEN)[2]
        self.assertEqual(got[16:], mb.bc7_encode(mb.cut(w, h, alpha), w, h)[16:])
        self.assertEqual((alpha[w - 2], alpha[-1], alpha[0]), (255, 0, 255))
        seen = mb.bc7_decode(got, w, h)[3::4]
        self.assertEqual({(i % w < mb.CORNER, i // w < mb.CORNER) for i, (a, b) in enumerate(zip(seen, alpha)) if abs(a - b) > 40}, {(True, True)})   # (that corner alone)
        said = []
        after = contents(ml.add_vault(window(pictures=[p for p in PICTURES if p[0] != ml.VAULT_SEEN]), said.append))
        self.assertEqual(['straight edges' in t and ml.VAULT_SEEN in t for t in said], [False, True], said)
        self.assertEqual(linear(after[mb.TEXTURES], ml.VAULT_PICTURE, 16)[2], mb.sign(17) + mb.bc7_encode(mb.card(w, h), w, h)[16:])

    def test_the_card(self):
        w, h = 512, 796                         # (the size the game's have)
        got = mb.card(w, h)

        def alpha(x, y):
            return got[(y * w + x) * 4 + 3]
        self.assertEqual({alpha(x, y) for x in range(4) for y in range(4)}, {0})   # (the sign's block, which is clear, is all outside)
        self.assertEqual([alpha(x, y) for x in (0, w - 1) for y in (0, h - 1)], [0] * 4)
        self.assertEqual([alpha(mb.CORNER, 0), alpha(w // 2, h - 1), alpha(0, h // 2), alpha(w - 1, h // 2)], [255] * 4)
        self.assertLessEqual({bytes(mb.WHITE), bytes(mb.RED), bytes(mb.GROUND)}, {bytes(got[i:i + 3]) for i in range(0, len(got), 4)})

    def test_the_icon_of_the_picked_one(self):
        w, h, off = linear(self.after[mb.TEXTURES], 'osmash_icon_replays_off^s', 8)
        self.assertEqual((w, h, mb.bc4_decode(off, w, h)), (112, 100, mb.bc4_decode(mb.bc4_encode(mb.icon(1, w, h, ml.VAULT_ICON), w, h), w, h)))
        px = mb.icon(1, w, h, ml.VAULT_ICON)
        self.assertGreater(max(i // w for i, v in enumerate(px) if v) - min(i // w for i, v in enumerate(px) if v), 0.95 * h)
        self.assertFalse(any(px[:w] + px[-w:]))   # (all of it inside the picture)
        w, h, on = linear(self.after[mb.TEXTURES], 'osmash_icon_replays_on^u', 16)
        self.assertNotEqual(on[:16], mb.sign(17))
        rgba, inner = mb.rimmed_icon(1, w, h, ml.VAULT_ICON), mb.icon(1, w - 40, h - 40, ml.VAULT_ICON)
        self.assertEqual(rgba[3::4][:w] + rgba[3::4][-w:], bytes(2 * w))
        dark = 0
        for y in range(h):
            for x in range(w):
                r, _g, _b, a = rgba[(y * w + x) * 4:(y * w + x) * 4 + 4]
                was = inner[(y - 20) * (w - 40) + x - 20] if 20 <= x < w - 20 and 20 <= y < h - 20 else 0
                self.assertTrue(a >= was and (was < 255 or (r, a) == (255, 255)))   # (the drawing itself white, as large as when not picked)
                dark += a > 200 and r < 40
        self.assertGreater(dark, 300)

    def test_the_list(self):
        was, now = (f['info/layout.info'].split(b'\0') for f in (self.before, self.after))
        at = now.index(b'osmash_btn_replays')
        self.assertEqual(now[at:at + len(ANIMS) + 2], [b'osmash_btn_replays', *(a.encode() for a in ANIMS), b''])
        del now[at:at + len(ANIMS) + 2]
        self.assertEqual(now[:11], [b'colle_popup.bflyt', b'in', b'out', b'lay_00', b'lay_01', b'preview_00', b'preview_01', b'preview_02', b'lay_os', b'preview_os', b''])
        self.assertEqual([n for n in now if n not in (b'lay_os', b'preview_os')], was)

    def test_refused(self):
        def drop(name):
            return lambda f: f.pop(name)

        def other(name, a, b):
            return lambda f: f.update({name: f[name].replace(a, b)})

        def lay(moves):
            return lambda f: f.update({'anim/colle_popup_lay_01.bflan': bflan('lay_01', ['btn_grp'], moves)})
        screen, info, three = 'blyt/colle_popup.bflyt', 'info/layout.info', [(f'set_parts_btn_0{k}', at_height(y, 1)) for k, y in enumerate(HEIGHTS['lay_01'])]
        for change, word in ((drop(screen), 'no blyt/colle_popup'), (drop(f'blyt/{PART}.bflyt'), PART), (drop('anim/colle_popup_lay_01.bflan'), 'lay_01'),
                             (drop('anim/colle_popup_preview_02.bflan'), 'does not list'), (drop(info), info), (other(f'blyt/{PART}.bflyt', b'hit\0', b'hut\0'), 'hit'),
                             (other(f'blyt/{PART}.bflyt', b'set_txt_disable', b'set_txt_disavow'), 'set_txt_disable'),
                             (other(screen, b'btn_grp\0', b'btn_gap\0'), 'btn_grp'), (other(screen, b'set_icon_on\0', b'set_icon_an\0'), 'not given the picture set_icon_on'),
                             (other(screen, b'set_txt\0', b'set_tat\0'), 'not given the text set_txt'), (other(screen, WORDS[2].encode(), b'mnu_short'.ljust(21, b'\0')), 'no room for the name'),
                             (lay(three[:2]), 'one height'), (lay(three + [three[0]]), 'one height'),
                             (lay([(n, [tag(b'FLPA', [target(k, 2, 1.0) for k in (0, 1)])]) for n, _t in three]), 'one height'),
                             (lay([(n, at_height(y / 3, 1)) for (n, _t), y in zip(three, HEIGHTS['lay_01'])]), 'no room for a fourth button')):
            with self.subTest(word=word), self.assertRaises(ml.Error) as e:
                ml.add_vault(window(change))
            self.assertIn(word, str(e.exception))
        with self.assertRaises(ml.Error) as e:
            ml.add_vault(window(pictures=[p for p in PICTURES if p[0] != ml.VAULT_LIKE_PICTURE]))
        self.assertIn(ml.VAULT_LIKE_PICTURE, str(e.exception))

    def test_command(self):
        with tempfile.TemporaryDirectory() as d:
            a, b = Path(d, 'layout.arc'), Path(d, 'out.arc')
            a.write_bytes(self.game)
            ml.main(['vault', str(a), str(b)])
            self.assertEqual(contents(b.read_bytes()), self.after)


class Words(unittest.TestCase):
    def test_every_region(self):
        english = dict(msbt.read_xmsbt(mb.text_patch(ml.VAULT_TEXTS)))
        self.assertEqual((english['mnu_osm_vault_replays'], english['mnu_osm_help_replays']), ('OpenSmash replays', 'Watch your matches again.'))
        for region, language in mb.LANGUAGE_OF.items():
            got = dict(msbt.read_xmsbt(mb.text_patch(ml.VAULT_TEXTS, region)))
            name = got['mnu_osm_vault_replays']
            self.assertIn('OpenSmash', name)
            self.assertNotIn('\n', name)
            self.assertLessEqual(sum(1 if ord(c) < 0x2E80 else 2 for c in name), 19)   # (as wide as our longest or little more: menu_level.py VAULT_LETTERS)
            with open(os.path.join(ROOT, 'locales', language + '.json'), encoding='utf-8') as f:
                self.assertEqual(got['mnu_osm_help_replays'], json.load(f)['messages']['Watch your matches again.'])

    def test_the_label_fits_and_is_its_own(self):
        self.assertLessEqual(len(ml.VAULT_NAME), len(WORDS[2]))
        self.assertEqual({label for label, _t in ml.VAULT_TEXTS} & set(dict(ml.TEXTS)), set())
        self.assertNotIn(ml.VAULT_NAME, dict(ml.TEXTS + ml.ONLINE_TEXTS))

    def test_a_patch_without_the_button(self):
        self.assertEqual(msbt.read_xmsbt(mb.text_patch(ml.VAULT_TEXTS, None, False)), list(ml.VAULT_TEXTS))


# ---- the script, run ----------------------------------------------------------------------------------------------------------
SETUP = "function M.setup_selector(self) common.play_animation(self.layout_view, 'lay_01') end\n"
KINDS = (('DATA', 1), ('VIDEO', 2), ('EDIT', 3))
SOURCE = '''
local M = {}
''' + ''.join(f"button:add_id('COLLECTION_REPLAY', '{n}', {i})\n" for n, i in KINDS) + '''
function M.initialize(self)
  self.layout_view = view('colle_popup')
  self.selector_initial_id = button.COLLECTION_REPLAY_DATA
  self.button_table, self.footer_table, self.preview_table = {}, {}, {layout_view = self.layout_view}
''' + ''.join(f'''  self.button_table[button.COLLECTION_REPLAY_{n}] = {{parts = 'set_parts_btn_0{i - 1}', sequence = 'SEQ_{n}'}}
  self.footer_table[button.COLLECTION_REPLAY_{n}] = {{label = 'help_{n}'}}
  self.preview_table[button.COLLECTION_REPLAY_{n}] = {{tag = 'preview_0{i - 1}'}}
''' for n, i in KINDS) + '''  self.howto_table = {[button.COLLECTION_REPLAY_DATA] = {id = 'howto'}}
  return 'made'
end
''' + SETUP + '''
function M.update_state_main(self) return 'main' end
return M
'''
FLOW = '''
local out = {}
local function tell(...)
  local t = table.pack(...)
  for i = 1, t.n do t[i] = tostring(t[i]) end
  out[#out + 1] = table.concat(t, ' ')
end
local missing = arg[2]
local View = {}
View.__index = View
function View.get_parts(v, name) if name ~= missing then return view(v.name .. '/' .. name) end end
function view(name) return setmetatable({name = name}, View) end
button = {COLLECTION_REPLAY = 0x0204}
function button.add_id(t, parent, name, n)   -- (as the game's: the number goes into the next byte that is free)
  local at = 0
  while t[parent] >> at ~= 0 do at = at + 8 end
  t[parent .. '_' .. name] = t[parent] | n << at
  tell('add_id', name, n, math.type(n))
end
common = {play_animation = function(v, a) tell('play', v.name, a) end, wait = function(n) tell('wait', n) end,
          show_eshop = function(id) tell('show_eshop', id) end}
local layer = dofile(arg[1])
tell('initialize', layer:initialize())
tell('setup', (layer:setup_selector()))
tell('first', layer.selector_initial_id, layer:update_state_main())
local ids = {}
for id in pairs(layer.button_table) do ids[#ids + 1] = id end
table.sort(ids)
for _, id in ipairs(ids) do
  local b = layer.button_table[id]
  tell('button', id, b.parts, b.sequence, layer.footer_table[id].label, layer.preview_table[id].tag, layer.howto_table[id] and 'howto')
  if b.func_decide then b.func_decide(layer, b.func_arg) end
end
for k in pairs(_G) do if k:find('smash') then tell('global', k) end end
print(table.concat(out, '\\n'))
'''


@unittest.skipUnless(shutil.which('lua5.3') and shutil.which('luac5.3'), 'lua5.3 is not installed')
class Script(unittest.TestCase):
    @classmethod
    def setUpClass(cls):
        cls.game = onl.compiled(SOURCE)
        cls.joined = ml.join_vault(cls.game)

    def flow(self, data, missing=''):
        with tempfile.TemporaryDirectory() as d:
            Path(d, 'a.lc').write_bytes(data)
            Path(d, 'flow.lua').write_text(FLOW)
            done = subprocess.run(['lua5.3', 'flow.lua', 'a.lc', missing], cwd=d, capture_output=True, text=True, timeout=20)
            self.assertEqual(done.returncode, 0, done.stderr)
            return done.stdout.splitlines()

    def test_one_more_button(self):
        """Every line of the original is there in its order, but for the arrangement: ours is played in its place, not after it."""
        before, after = self.flow(self.game), self.flow(self.joined)
        ours = ['add_id OSMASH 4 integer', 'play colle_popup lay_os',
                f'button {0x040204} set_parts_btn_osmash nil mnu_osm_help_replays preview_os nil', 'wait 1', 'show_eshop nil']
        self.assertEqual([line for line in after if line not in before], ours)
        self.assertEqual([line for line in after if line not in ours], [line for line in before if line != 'play colle_popup lay_01'])
        self.assertIn('initialize made', after)
        self.assertIn(f'first {0x010204} main', after)

    def test_a_window_without_ours(self):
        self.assertEqual(self.flow(self.joined, 'set_parts_btn_osmash'), self.flow(self.game, 'set_parts_btn_osmash'))
        self.assertIn('play colle_popup lay_01', self.flow(self.joined, 'set_parts_btn_osmash'))

    def test_as_the_compiler_reads_it(self):
        with tempfile.TemporaryDirectory() as d:
            Path(d, 'main_menu_layer_replay.lc').write_bytes(self.game)
            ml.main(['join', os.path.join(d, 'main_menu_layer_replay.lc'), os.path.join(d, 'b.lc')])
            self.assertEqual(Path(d, 'b.lc').read_bytes(), self.joined)
            subprocess.run(['luac5.3', '-p', '-l', '-l', os.path.join(d, 'b.lc')], check=True, stdout=subprocess.DEVNULL)
        for f in ml.read_script(self.joined).functions[1:]:
            self.assertLess(max(i >> 6 & 255 for i in f.code if i & 63 != ml.JMP), f.stack)
            for at, i in enumerate(f.code):
                if i & 63 == ml.JMP:
                    self.assertLess(at + 1 + (i >> 14) - 131071, len(f.code))

    def test_refused(self):
        """Another arrangement, or one played with something else beside it: a mod's, or a later version's."""
        for source, word in ((SOURCE.replace('lay_01', 'lay_02'), 'does not name lay_01'), (SOURCE.replace('footer_table', 'other_table'), 'footer_table'),
                             (SOURCE.replace(SETUP, SETUP.replace(' end', " common.play_animation(self.layout_view, 'more') end")), 'not played as this knows it'),
                             (SOURCE.replace('return M\n', "M.again = 'lay_01'\nreturn M\n"), 'not played as this knows it')):
            with self.subTest(word=word), self.assertRaises(ml.Error) as e:
                ml.join_vault(onl.compiled(source))
            self.assertIn(word, str(e.exception))


@unittest.skipUnless(shutil.which('luac5.3'), 'luac5.3 is not installed')
class Starts(tmb.StartsCase):
    layout = None

    def game_files(self):
        row.Scripts.setUpClass()
        if Starts.layout is None:
            Starts.layout, Starts.online, Starts.popup, Starts.replay = onl.arc_with(), onl.compiled(onl.SOURCE), window(), onl.compiled(SOURCE)
        self.top, self.other = row.Scripts.compiled
        return {mb.LAYOUT: self.layout, tmb.MSG: tmb.GAME_TEXT, ml.SCRIPT: self.top, ml.OTHER_SCRIPT: self.other, ml.ONLINE_SCRIPT: self.online,
                ml.VAULT_LAYOUT: self.popup, ml.VAULT_SCRIPT: self.replay}

    def gives(self, arcropolis, path):
        if not arcropolis:
            return self.reads(path)
        f = self.root / 'mods' / mods.MENU_BUTTON / path
        return f.read_bytes() if f.exists() else None

    def assert_given(self, arcropolis, row_there=True, online=True, vault=True, button=True, layout=None, popup=None):
        """What the game gets of each: ours or its own, and what is said of the Vault's."""
        layout = layout or self.layout
        if button:
            want = mb.make_layout(layout, True)
            want = ml.add_row(want) if row_there else want
            want = ml.add_online(want) if online else want
            self.assertEqual(contents(self.gives(arcropolis, mb.LAYOUT)), contents(want))
        else:
            self.assertEqual(self.gives(arcropolis, mb.LAYOUT), None if arcropolis else layout)
        popup = popup or self.popup
        got = self.gives(arcropolis, ml.VAULT_LAYOUT)
        if vault:
            self.assertEqual(contents(got), contents(ml.add_vault(popup)))
        else:
            self.assertEqual(got, None if arcropolis else popup)
        ours = {ml.SCRIPT: (row_there, self.top, ml.join(self.top, '1')), ml.OTHER_SCRIPT: (row_there, self.other, ml.join_other(self.other)),
                ml.ONLINE_SCRIPT: (online, self.online, ml.join_online(self.online)), ml.VAULT_SCRIPT: (vault, self.replay, ml.join_vault(self.replay))}
        for path, (there, theirs, joined) in ours.items():
            self.assertEqual(self.gives(arcropolis, path), joined if there else None if arcropolis else theirs, path)
        patch = mb.text_patch(tuple(dict((ml.TEXTS if row_there else ()) + (ml.ONLINE_TEXTS if online else ()) + (ml.VAULT_TEXTS if vault else ())).items()), None, button)
        if arcropolis:
            self.assertEqual(self.gives(True, mb.TEXT), patch)
        else:
            self.assertEqual(self.reads(tmb.MSG), msbt.patch_bytes(tmb.GAME_TEXT, patch))
        said = [line for line in self.said if "main menu's Vault > Replays:" in line]
        self.assertEqual(len(said), 1, self.said)
        self.assertIn('is made as the second entry, four buttons in the height of three, 0.82 of their size' if vault else 'stays as it is (SSBU_MENU_LEVEL: ', said[0])
        return said[0]

    def test_all_on_both_routes(self):
        for arcropolis in (False, True):
            if arcropolis:
                self.arcropolis()
            for command in ('vanilla', 'apply', 'apply'):   # (the third: kept as made, and told again)
                self.start(command, True, '1')
                self.assert_given(arcropolis)
            for level in ('alone', 'text', 'row', 'control', '0'):
                self.start('apply', True, level)
                self.assertFalse(any('Vault > Replays' in line for line in self.said))
                self.assertEqual(self.gives(arcropolis, ml.VAULT_SCRIPT), None if arcropolis else self.replay)
                self.assertEqual(self.gives(arcropolis, ml.VAULT_LAYOUT), None if arcropolis else self.popup)
            self.start('vanilla', False, '1')
            self.assert_nothing_left()

    def test_kept_and_made_again_with_a_new_version_or_window(self):
        self.start('apply', True, '1')
        with mock.patch.object(mb, 'write_mod', side_effect=mb.Error('made again')):
            self.start('apply', True, '1')
            self.assertFalse(any('made again' in line for line in self.said), self.said)
            self.mod('Theme', {ml.VAULT_LAYOUT: window(lambda f: f.update({'more.txt': b'a mod of its own'}))})
            self.start('apply', True, '1')
            self.assertTrue(any('made again' in line for line in self.said), self.said)

    def test_the_others_without_the_vaults(self):
        """A mod's window without its arrangement, a window there is not, a mod's own script and a script this does not know."""
        popup = window(lambda f: f.pop('anim/colle_popup_lay_01.bflan'))
        self.mod('Theme', {ml.VAULT_LAYOUT: popup})
        for _ in range(2):
            self.start('apply', True, '1')
            self.assertIn('lay_01', self.assert_given(False, vault=False, popup=popup))
        shutil.rmtree(self.root / 'mods' / 'Theme')
        self.mod('Other', {ml.VAULT_SCRIPT: b'a script of its own'})
        self.start('apply', True, '1')
        self.assertTrue(any('Vault > Replays' in line and 'Other has a script of its own there' in line for line in self.said), self.said)
        self.assertEqual((self.reads(ml.VAULT_SCRIPT), self.reads(ml.VAULT_LAYOUT)), (b'a script of its own', self.popup))
        self.assertEqual(self.reads(ml.ONLINE_SCRIPT), ml.join_online(self.online))
        shutil.rmtree(self.root / 'mods' / 'Other')
        for whole, name, word in ((mods, 'menu_layout', 'no such window'), (ml, 'join_vault', 'odd')):
            real = getattr(whole, name)

            def fails(*a):
                if name == 'join_vault':
                    raise ml.Error('odd')
                return (None, None) if a[-1] == ml.VAULT_LAYOUT else real(*a)
            with mock.patch.object(whole, name, fails):
                self.start('apply', True, '1')
                said = [line for line in self.said if 'Vault > Replays:' in line]
            self.assertEqual((len(said), word in said[0], self.reads(ml.VAULT_LAYOUT)), (1, True, self.popup), said)
            self.assertIn(b'osmash_btn_online', self.reads(mb.LAYOUT))

    def test_a_mods_own_window_is_built_on(self):
        popup = window(lambda f: f.update({'more.txt': b'a mod of its own'}))
        self.mod('Theme', {ml.VAULT_LAYOUT: popup})
        self.start('apply', True, '1')
        self.assert_given(False, popup=popup)
        self.assertIn('more.txt', contents(self.reads(ml.VAULT_LAYOUT)))
        self.arcropolis()
        self.start('apply', True, '1')
        self.assert_given(True, popup=popup)
        hidden_ = (self.root / 'dump/skyline/hidden.txt').read_text().splitlines()
        self.assertIn(f'Theme/{ml.VAULT_LAYOUT}', hidden_)

    def test_the_vaults_without_the_others(self):
        """No row, no button in Online > Smash, neither, and a main menu that is not known at all: then the shop's button stays too."""
        for drops, kept in ((('blyt/other_top_btn3_02.bflyt',), dict(row_there=False)), (('blyt/online_melee.bflyt',), dict(online=False)),
                            (('info/layout.info',), dict(row_there=False, online=False)), ((mb.TEXTURES,), dict(row_there=False, online=False, button=False))):
            layout = ml.sarc_write([f for f in ml.sarc_read(self.layout) if f[0] not in drops])
            self.mod('Theme', {mb.LAYOUT: layout})
            for arcropolis in (False, True):
                nro = self.root / 'skyline/plugins/libarcropolis.nro'
                self.arcropolis() if arcropolis else nro.unlink(missing_ok=True)
                for _ in range(2):              # (the second: as kept)
                    self.start('apply', True, '1')
                    with self.subTest(drops=drops, arcropolis=arcropolis):
                        self.assert_given(arcropolis, layout=layout, **kept)
                        self.assertEqual(any('left as the shop button' in line for line in self.said), 'button' in kept, self.said)

    def test_nothing_at_all(self):
        self.mod('Theme', {mb.LAYOUT: ml.sarc_write([f for f in ml.sarc_read(self.layout) if f[0] != mb.TEXTURES]),
                           ml.VAULT_LAYOUT: window(lambda f: f.pop('info/layout.info'))})
        self.start('apply', True, '1')
        self.assertEqual((self.reads(ml.VAULT_SCRIPT), self.reads(ml.ONLINE_SCRIPT), self.reads(tmb.MSG)), (self.replay, self.online, tmb.GAME_TEXT))
        self.assertTrue(any('left as the shop button' in line for line in self.said), self.said)
        self.assertTrue(any('Vault > Replays: no button' in line and 'layout.info' in line for line in self.said), self.said)


if __name__ == '__main__':
    unittest.main()
