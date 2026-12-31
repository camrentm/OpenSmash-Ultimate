"""OpenSmash's three buttons in the game's Options screen, Brightness gone from it, and the shortcut that takes their place (SSBU_MENU_LEVEL=1, plate): tools/menu_level.py
add_option_buttons, join_options and add_options, their pictures (tools/menu_button.py) and tools/mods.py's use of them. Made-up scripts,
layouts and pictures of the game's formats, no game data; names as long as their place allows (test_menu_row.py LONG).
  - the buttons' layout: three parts more in the selector's group with copies of the screen's button, our labels, icons and a sign seen only in
    the picked look, the names at the game's own letters, the icons as large as the game's; the arrangement of eight, a smaller frame round the picked one of all eight, each in the design's place, and Brightness hidden by it alone; every pane, picture and animation of the game's as it was; what is not as known is said;
  - the script, where lua5.3 and luac5.3 are installed: all calls as they were but for Brightness, which the selector is never given, ours three
    more that can be picked and never told as decided, the help lines; nothing changed over a layout without them, or with a number of ours taken; an error in ours leaves the game's;
  - the shortcut: one plate more, in no group, clear of the picked button's frame; the X with its sign in a clear corner;
  - the words of each region;
  - whole starts on both routes: buttons or plate, never both; each place alone when the others can't be made; a mod's own screen and script.
That A and X are taken only while a sign is drawn: test_menu_level.py test_the_runtime, test_game_pages.py test_the_menus_own_row."""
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
import test_menu_vault as vlt  # noqa: E402
from test_css_layout import tag, target  # noqa: E402
from test_menu_row import DATA, IN, LONG, OUT, WHITE, bflan, bflyt, coloured, contents, game_finds, group, lines, materials, pane, pic, text  # noqa: E402
from test_menu_vault import hidden, linear, sized  # noqa: E402

SCREEN, BUTTON, HELP = 'blyt/option_top.bflyt', 'blyt/option_top_btn0_00.bflyt', 'blyt/com_btn_keyhelp_04.bflyt'
PLACES = [(-440.0, 260.0), (-440.0, 20.0), (-440.0, -220.0), (300.0, 260.0), (300.0, 20.0), (300.0, -220.0)]
BUTTONS = [f'set_btn_0{k}' for k in range(6)]
OURS = [f'set_btn_osmash_{k}' for k in range(3)]
GREY = (90, 90, 90, 255)


def letters(name, material, label):
    sec = bytearray(sized(text(name, material, label), 413.0, 170.0))
    struct.pack_into('<2f', sec, 0x70, 76.0, 136.0)
    return bytes(sec)


def uses(name, layout, at, size=(148.0, 148.0), words=None, icon=1):
    """A part; words: it is given a text with that label and the picture of the material `icon`, as five of the game's six are."""
    own = [('set_txt_off_melee', letters('set_txt_off_melee', 0, words)), ('icon_off_melee', pic('icon_off_melee', icon))] if words else []
    first, table = 0x54 + 12 + 0x28 * len(own) + len(ml.padded(layout)), b''
    for n, sec in own:
        table += n.encode().ljust(24, b'\0') + struct.pack('<4B3I', 1, 0, 0, 0, first, 0, 0)
        first += len(sec)
    return sized(pane(b'prt1', name, struct.pack('<Iff', len(own), 1, 1) + table + ml.padded(layout) + b''.join(sec for _n, sec in own), at=(*at, 0)), *size)


WORDS = [f'mnu_opt_top_{n}' for n in ('melee', 'sound', 'online', 'button', 'video', 'language')]
ANIMS = ('BlinkOff', 'BlinkOn', 'Decide', 'OnOff', 'help_on')


def screen_files(floats=0.0):
    files, info = {}, []

    def add(name, body, anims=(), listed=()):
        files[f'blyt/{name}.bflyt'] = body
        files.update({f'anim/{name}_{a}.bflan': data for a, data in anims})
        info.extend([name + '.bflyt' * (name == 'option_top'), *(a for a, _d in anims), *listed, ''])
    add('option_top', bflyt('option_top', lines(b'txl1', ['com_white16^s', 'option_top_icon_05^s']), lines(b'fnl1', ['menu_font']), materials([('bg', 0), ('icon_off_melee', 1), (LONG[28], None)]),
                            pane(b'pan1', 'RootPane', at=(0, 0, 0)), IN, uses('bg', 'com_lct_bg_stripe_03', (-5.0, 1.0)), pane(b'pan1', 'anim_Rs_Ls_00', at=(0, 0, 0)), IN,
                            *(uses(n, 'option_top_btn0_00', at, (700.0, 220.0), w) for n, at, w in zip(BUTTONS, PLACES, WORDS)),
                            uses('btn_cursor', 'com_csr_lct0_01', (7.0, 9.0)), OUT, pane(b'pan1', LONG[24]), OUT,
                            group('RootGroup', []), group('selector', ['btn_cursor', *BUTTONS]), group('inout', ['anim_Rs_Ls_00']), group(LONG[34], [LONG[24]])),
        [(a, bflan(a, ['inout'], [('anim_Rs_Ls_00', [tag(b'FLPA', [target(0, 2, 0.0)])])])) for a in ('in', 'out')])
    add('com_lct_bg_stripe_03', bflyt('com_lct_bg_stripe_03', pane(b'pan1', 'RootPane')))
    add('option_top_btn0_00', bflyt('option_top_btn0_00', lines(b'txl1', ['com_white16^s', 'option_top_icon_00^s']), lines(b'fnl1', ['menu_font']),
                                    materials([coloured('pic_hl', 0, bytes(4), WHITE, floats), coloured('icon_off_melee', 1, GREY, ORANGE, floats), coloured('set_txt', None, bytes(4), WHITE, floats)]),
                                    pane(b'pan1', 'RootPane'), IN, sized(pane(b'bnd1', 'hit'), 672.0, 200.0), sized(pane(b'bnd1', 'cur_rect'), 724.0, 250.0), hidden(pic('icon_off_melee', 1)), letters('set_txt_off_melee', 2, 'x'), OUT,
                                    group('btn_blink', ['cur_rect', 'icon_off_melee'])),
        [(a, bflan(a, ['btn_blink'], [('icon_off_melee', [tag(b'FLMC', [target(0, 2, 9.0)])])])) for a in ANIMS])
    signs = [bytearray(text(n, k, label)) for n, k, label in (('set_txt_icon', 1, 'mnu_top_howto_play_guide'), ('set_txt_help', 2, 'mnu_top_howto_play'))]
    for sec, size in zip(signs, ((28.8, 43.2), (25.6, 38.4))):
        struct.pack_into('<2f', sec, 0x70, *size)
    bg = bytearray(sized(pane(b'wnd1', 'bg', bytes(0x40), at=(1.0, 0, 0), scale=0.85), 268.0, 52.0))
    add('com_btn_keyhelp_04', bflyt('com_btn_keyhelp_04', lines(b'txl1', ['com_btn_keyhelp_04_cnr1_00_l^s', 'com_btn_keyhelp_04_cnr1_00_r^s']), lines(b'fnl1', ['menu_font']),
                                    materials([('bgLT', 0), ('set_txt_icon', None), ('set_txt_help', None), ('bgRT', 1)]), pane(b'pan1', 'RootPane'), IN, bytes(bg),
                                    bytes(signs[0]), DATA, sized(bytes(signs[1]), 130.0, 48.0), DATA, OUT, group('RootGroup', [])),
        listed=['OnOff'])                       # (listed, and no such file: as the game's own is)
    files['info/layout.info'] = '\0'.join(info).encode() + b'\0' * 5
    return files


ORANGE = (255, 90, 0, 255)
PICTURES = [('com_white16^s', mb.BC4_UNORM, 16, 16, 1, 0), (ml.OPTIONS_LIKE, mb.BC5_UNORM, 48, 192, 1, 3), ('option_top_icon_00^s', mb.BC4_UNORM, 136, 136, 1, 3),
            ('option_top_icon_05^s', mb.BC4_UNORM, 136, 136, 1, 3),
            ('com_btn_keyhelp_04_cnr1_00_l^s', mb.BC4_UNORM, 32, 52, 1, 1)]


def options(change=None, pictures=None, floats=0.0):
    files = screen_files(floats)
    if change:
        change(files)
    return row.menu_arc(files, pictures or PICTURES)


def moved(places):
    """The screen with its buttons elsewhere."""
    def change(files):
        body = files[SCREEN]
        for name, at in zip(BUTTONS, places):
            i = body.index(name.encode().ljust(24, b'\0'))
            body = body[:i + 32] + struct.pack('<2f', *at) + body[i + 40:]
        files[SCREEN] = body
    return change


class Eight(unittest.TestCase):
    """The three buttons."""
    @classmethod
    def setUpClass(cls):
        cls.game, cls.said = options(), []
        cls.before, cls.after = contents(cls.game), contents(ml.add_option_buttons(cls.game, cls.said.append))

    def told(self, files, name):
        return probe.read_layout(files[f'blyt/{name}.bflyt'], True)

    def test_the_games_own_stay(self):
        self.assertEqual({n for n in self.before if self.after[n] != self.before[n]}, {SCREEN, 'info/layout.info', mb.TEXTURES})
        self.assertEqual({n for n in self.after if n not in self.before}, {'anim/option_top_os.bflan', 'anim/option_top_btn0_00_os.bflan'}
                         | {f'blyt/osmash_btn_opt{k}.bflyt' for k in (0, 1, 2)} | {f'anim/osmash_btn_opt{k}_{a}.bflan' for k in (0, 1, 2) for a in (*ANIMS, 'os')})
        a, b = (ml.Layout(f[SCREEN]) for f in (self.before, self.after))
        at, changed = b.pane('set_btn_osmash_0')[0], {b'grp1', b'txl1', b'mat1'}
        self.assertEqual([ml.pane_name(s) for s in b.secs[at - 1:at + 4]], ['set_btn_05', *OURS, 'btn_cursor'])
        self.assertEqual([s for i, s in enumerate(b.secs) if i not in (at, at + 1, at + 2) and bytes(s[:4]) not in changed], [s for s in a.secs if bytes(s[:4]) not in changed])
        self.assertEqual((b.names(b'txl1')[:2], b.materials()[:3]), (a.names(b'txl1'), a.materials()))
        old, new = (mb.textures(f[mb.TEXTURES]) for f in (self.before, self.after))
        self.assertEqual(sorted(list(new)[len(old):]), ['osmash_icon_option_10^s', 'osmash_icon_option_8^s', 'osmash_icon_option_9^s', 'osmash_sign_19^t', 'osmash_sign_21^t', 'osmash_sign_24^t'])
        for name, (*form, at, size) in old.items():
            self.assertEqual((list(new[name][:5]), self.after[mb.TEXTURES][new[name][5]:][:size]), (form, self.before[mb.TEXTURES][at:at + size]))
        for i, name in enumerate(new):
            self.assertEqual(game_finds(self.after[mb.TEXTURES], name), i)
        self.assertNotIn('blyt/osmash_btn_options.bflyt', self.after)      # (no shortcut beside them)

    def test_the_screen(self):
        b, told = ml.Layout(self.after[SCREEN]), self.told(self.after, 'option_top')['told']
        self.assertIn('group selector: btn_cursor ' + ' '.join(BUTTONS + OURS), told)
        for k, (label, entry) in enumerate((('pads', 9), ('connect', 10), ('display', 8))):
            name = f'set_btn_osmash_{k}'
            sec = b.secs[b.pane(name)[0]]
            self.assertEqual((sec[8] & 1, sec[10]), (0, 255))              # (only our arrangement shows it)
            self.assertEqual(b.path(name), ['RootPane', 'anim_Rs_Ls_00', name])
            self.assertIn(f'osmash_btn_opt{k}', self.after[SCREEN].decode('latin-1'))
            self.assertIn(f'{name} sets set_txt_off_melee: text mnu_osm_opt_{label}', told)
            self.assertIn(f'{name} sets icon_off_melee: = osmash_icon_option_{entry}^s', told)
            _w, _h, drawn = mb.read_picture(self.after[mb.TEXTURES], f'osmash_icon_option_{entry}^s')
            self.assertLess(max(abs(p - q) for p, q in zip(drawn, mb.icon(entry, 136, 136, ml.OPTION_ICON))), 40)
            on = [i for i, v in enumerate(drawn) if v > 127]
            wide, high = (max(c) - min(c) + 1 for c in ([i % 136 for i in on], [i // 136 for i in on]))
            self.assertTrue(100 <= max(wide, high) <= 118 and min(wide, high) >= 70, (entry, wide, high))   # (the game's six: 97 to 118 of 136 the longer way)
            self.assertGreater(sum(drawn) / 255 / 136 ** 2, 0.24)          # (and as heavy: its thinnest fills a sixth, its fullest a third)
            middle = [(max(c) + min(c)) / 2 for c in ([i % 136 for i in on], [i // 136 for i in on])]
            self.assertLess(max(abs(m - 67.5) for m in middle), 1.5)
        self.assertTrue(b.secs[b.pane('set_btn_04')[0]][8] & 1)            # (Brightness is hidden by our arrangement alone, which goes with our script)
        self.assertIn('set_btn_05 sets set_txt_off_melee: text mnu_opt_top_language', told)
        self.assertIn('set_btn_05 sets icon_off_melee: = option_top_icon_05^s', told)

    def test_the_buttons(self):
        was = self.told(self.before, 'option_top_btn0_00')
        screen = ml.Layout(self.after[SCREEN])
        for k, sign in enumerate((19, 24, 21)):
            now = self.told(self.after, f'osmash_btn_opt{k}')
            self.assertEqual([p[2] for p in now['panes'] if p[2] != 'osmash_sign'], [p[2] for p in was['panes']])
            mark, = (p for p in now['panes'] if p[2] == 'osmash_sign')
            self.assertFalse(mark[9])           # (not seen until the button is picked)
            self.assertIn(f'= osmash_sign_{sign}^t', mark[10])
            self.assertIn('group btn_blink: cur_rect icon_off_melee osmash_sign', now['told'])
            b = ml.Layout(self.after[f'blyt/osmash_btn_opt{k}.bflyt'])
            given = screen.secs[screen.pane(f'set_btn_osmash_{k}')[0]]
            for sec, at in ((b.secs[b.pane('set_txt_off_melee')[0]], 0), (given, ml.given_to(given)['set_txt_off_melee'])):
                self.assertEqual(struct.unpack_from('<2f', sec, at + 0x70), (76.0, 136.0))   # (whichever of the two texts counts: the game's letters)
                self.assertEqual((sec[at + 0x5D], struct.unpack_from('<H', sec, at + 0x54)[0]), (0, 128))
            theirs = ml.Layout(self.before[SCREEN])
            theirs = theirs.secs[theirs.pane('set_btn_05')[0]]
            a, b = (bytearray(s[at:at + 0x80]) for s, at in ((theirs, ml.given_to(theirs)['set_txt_off_melee']), (given, ml.given_to(given)['set_txt_off_melee'])))
            a[0x54:0x56] = b[0x54:0x56]
            self.assertEqual(a, b)              # (all else of the text too: its size, place, lines and colours)

    def test_the_sign_is_seen_only_while_picked(self):
        for k in (0, 1, 2):
            for a in ANIMS:
                got, theirs = self.after[f'anim/osmash_btn_opt{k}_{a}.bflan'], self.before[f'anim/option_top_btn0_00_{a}.bflan']
                if a.startswith('Blink'):
                    keys, groups, _p = probe.animation_keys(got)
                    self.assertEqual(groups[0], 'btn_blink')
                    self.assertEqual([x for x in keys if x[0] == 'osmash_sign'], [('osmash_sign', 'VI', 0, [(0.0, int(a == 'BlinkOn'))])])
                    self.assertEqual([x for x in keys if x[0] != 'osmash_sign'], probe.animation_keys(theirs)[0])
                else:
                    self.assertEqual(got, theirs)
        for number in (19, 21, 24):
            w, h, got = linear(self.after[mb.TEXTURES], f'osmash_sign_{number}^t', 16)
            self.assertEqual((w, h, got[:16], set(got[16:])), (48, 192, mb.sign(number), {0}))
            self.assertEqual(set(mb.bc4_values(got[8:16])), {0})           # (clear all over)


    def test_the_frame_of_the_picked_one(self):
        """What the cursor is laid on is as much larger than the smaller tile as it is than the whole one, in the game's button and in ours; the
        picked one's frame reaches no neighbour, by what is seen of it (28 less than it is laid on, by a picture of the real game)."""
        scale, = {k[3][0][1] for k in probe.animation_keys(self.after['anim/option_top_os.bflan'])[0] if k[1:3] == ('PA', 6)}
        for name in ('option_top_btn0_00', *(f'osmash_btn_opt{k}' for k in range(3))):
            keys, groups, pictures = probe.animation_keys(self.after[f'anim/{name}_os.bflan'])
            self.assertEqual((groups[0], pictures, [k[:3] for k in keys]), ('btn_blink', [], [('cur_rect', 'PA', 8), ('cur_rect', 'PA', 9)]))
            wide, high = (k[3][0][1] for k in keys)
            self.assertAlmostEqual(wide - 672 * scale, 724 - 672, 1)
            self.assertAlmostEqual(high - 200 * scale, 250 - 200, 1)
            self.assertLess((high * 1.05 - 28) / 2 + 200 * scale / 2, 179)
            self.assertLess((wide * 1.05 - 28) / 2 + 672 * scale / 2, 574)
            b = ml.Layout(self.after[f'blyt/{name}.bflyt'])
            self.assertEqual(struct.unpack_from('<2f', b.secs[b.pane('cur_rect')[0]], 76), (724.0, 250.0))   # (the layout itself is as it was)

    def test_the_arrangement(self):
        body = self.after['anim/option_top_os.bflan']
        keys, groups, pictures = probe.animation_keys(body)
        self.assertEqual((groups[0], pictures, struct.unpack_from('<I', body, 0x0C)[0]), ('selector', [], len(body)))
        self.assertIn(b'os\0', body)
        got = {}
        for name, kind, what, found in keys:
            self.assertEqual((len(found), found[0][0]), (1, 0.0))
            got.setdefault(name, {})[kind, what] = found[0][1]
        self.assertEqual(sorted(got), sorted(BUTTONS + OURS))
        self.assertEqual({n for n, v in got.items() if v.get(('VI', 0)) == 1}, set(OURS))
        self.assertEqual(got.pop('set_btn_04'), {('VI', 0): 0})            # (Brightness: not seen, and nothing else)
        scale = got['set_btn_00']['PA', 6]
        self.assertEqual({v['PA', t] for v in got.values() for t in (6, 7)}, {scale})
        # Smash, Controls, Online, Display; Sound, Devices, Network, Language
        columns = [['set_btn_00', 'set_btn_03', 'set_btn_02', 'set_btn_osmash_2'], ['set_btn_01', 'set_btn_osmash_0', 'set_btn_osmash_1', 'set_btn_05']]
        frame = 250 * 1.05
        for column, was in zip(columns, (-440, 300)):
            self.assertEqual(len({got[n]['PA', 0] for n in column}), 1)
            self.assertAlmostEqual(got[column[0]]['PA', 0], -70 + (was + 70) * scale, 0)   # (closer around the same middle)
            ys = [got[n]['PA', 1] for n in column]
            self.assertEqual(ys, sorted(ys, reverse=True))
            self.assertAlmostEqual(ys[0] + frame / 2 * scale, 260 + frame / 2, 0)
            self.assertAlmostEqual(ys[3] - frame / 2 * scale, -220 - frame / 2, 0)
            for a, b in zip(ys, ys[1:]):
                self.assertGreaterEqual(a - b + 0.2, (frame + 200) / 2 * scale)            # (the picked one's frame ends where the next begins)
        self.assertEqual(self.said, ['four rows in the height of three, 0.78 of their size, at 289, 110, -70, -249, the columns at -357 and 217'])

    def test_places(self):
        """By the numbers of one player's screen, which are not quite even."""
        six = {'a': (-436, 264), 'b': (-436, 20), 'c': (-435, -224), 'd': (304, 264), 'e': (304, 20), 'f': (304, -225)}
        got, scale = ml.option_places(six, 252 * 1.05, 200)
        self.assertEqual((round(scale, 2), got), (0.78, [[(-355.5, y), (223.9, y)] for y in (292.7, 110.7, -71.2, -253.2)]))
        for name, at in (('a', (-400, 264)), ('a', (-436, 240)), ('f', (304, 200)), ('d', (-436, -400))):
            with self.assertRaises(ml.Error) as e:
                ml.option_places(six | {name: at}, 264.6, 200)
            self.assertIn('three high and two wide', str(e.exception))

    def test_the_list(self):
        was, now = (f['info/layout.info'].split(b'\0') for f in (self.before, self.after))
        self.assertEqual(now[:5], [b'option_top.bflyt', b'in', b'out', b'os', b''])
        for k in (0, 1, 2):
            at = now.index(b'osmash_btn_opt%d' % k)
            self.assertEqual((now[at], sorted(now[at + 1:at + len(ANIMS) + 2]), now[at + len(ANIMS) + 2]), (b'osmash_btn_opt%d' % k, sorted([b'os', *(a.encode() for a in ANIMS)]), b''))
            del now[at:at + len(ANIMS) + 3]
        at = now.index(b'option_top_btn0_00')
        self.assertEqual(now[at + len(ANIMS) + 1], b'os')
        now.remove(b'os')
        now.remove(b'os')
        self.assertEqual(now, was)

    def test_nothing_else_of_the_animation_it_is_made_from(self):
        """A section this does not know in the screen's own "in": it is not taken along."""
        def more(files):
            a = bytearray(files['anim/option_top_in.bflan']) + b'pah1' + struct.pack('<I', 12) + b'more'
            struct.pack_into('<I', a, 0x0C, len(a))
            struct.pack_into('<H', a, 0x10, 3)
            files['anim/option_top_in.bflan'] = bytes(a)
        self.assertEqual(contents(ml.add_option_buttons(options(more)))['anim/option_top_os.bflan'], self.after['anim/option_top_os.bflan'])

    def test_refused(self):
        def drop(name):
            return lambda f: f.pop(name)

        def other(name, a, b):
            return lambda f: f.update({name: f[name].replace(a, b)})
        for change, word in ((drop(SCREEN), 'no ' + SCREEN), (drop(BUTTON), 'no ' + BUTTON), (drop('info/layout.info'), 'info/layout.info'),
                             (drop('anim/option_top_in.bflan'), 'no anim/option_top_in'), (drop('anim/option_top_btn0_00_BlinkOff.bflan'), 'two looks'),
                             (other(SCREEN, b'selector\0', b'selected\0'), 'six buttons'), (other(BUTTON, b'cur_rect', b'cut_rect'), 'cur_rect'), (other(BUTTON, b'hit\0', b'hut\0'), 'hit'),
                             (other(BUTTON, b'btn_blink\0', b'btn_blank\0'), 'btn_blink'), (other(SCREEN, b'icon_off_melee\0', b'icon_of_nobody\0'), 'is not given icon_off_melee'),
                             (other(SCREEN, b'mnu_opt_top_language\0', b'mnu_short\0\0\0\0\0\0\0\0\0\0\0\0'), 'no room for the name'),
                             (moved([(x, y / 3) for x, y in PLACES]), 'no room for a fourth button'), (moved([(100 * k, 0) for k in range(6)]), 'three high'),
                             (other(SCREEN, b'mnu_opt_top_video\0', b'mnu_opt_top_light\0'), 'set_btn_04 is not Brightness'),
                             (other(SCREEN, b'set_btn_03', b'set_btn_33'), 'six buttons are not'),
                             (lambda f: f.update({BUTTON: f[BUTTON][:8] + struct.pack('<I', 0x08000000) + f[BUTTON][12:]}), 'one version')):
            with self.subTest(word=word), self.assertRaises(ml.Error) as e:
                ml.add_option_buttons(options(change))
            self.assertIn(word, str(e.exception))
        for name in (ml.OPTIONS_LIKE, 'option_top_icon_05^s'):
            with self.assertRaises(ml.Error) as e:
                ml.add_option_buttons(options(pictures=[p for p in PICTURES if p[0] != name]))
            self.assertIn(name, str(e.exception))

    def test_command(self):
        with tempfile.TemporaryDirectory() as d:
            a, b = Path(d, 'layout.arc'), Path(d, 'out.arc')
            a.write_bytes(self.game)
            ml.main(['options', str(a), str(b)])
            self.assertEqual(contents(b.read_bytes()), self.after)


class Plate(unittest.TestCase):
    @classmethod
    def setUpClass(cls):
        cls.game, cls.said = options(), []
        cls.before, cls.after = contents(cls.game), contents(ml.add_options(cls.game, cls.said.append))

    def told(self, files, name):
        return probe.read_layout(files[f'blyt/{name}.bflyt'], True)

    def test_the_games_own_stay(self):
        self.assertEqual({n for n in self.before if self.after[n] != self.before[n]}, {SCREEN, 'info/layout.info', mb.TEXTURES})
        self.assertEqual({n for n in self.after if n not in self.before}, {'blyt/osmash_btn_options.bflyt'})
        a, b = (ml.Layout(f[SCREEN]) for f in (self.before, self.after))
        at = b.pane(ml.OPTIONS_PANE)[0]
        self.assertEqual(b.secs[:at] + b.secs[at + 1:], a.secs)            # (one section more, the groups untouched)
        old, new = (mb.textures(f[mb.TEXTURES]) for f in (self.before, self.after))
        self.assertEqual(list(new), [*old, ml.OPTIONS_PICTURE])
        for name, (*form, at, size) in old.items():
            self.assertEqual((list(new[name][:5]), self.after[mb.TEXTURES][new[name][5]:][:size]), (form, self.before[mb.TEXTURES][at:at + size]))
        for i, name in enumerate(new):
            self.assertEqual(game_finds(self.after[mb.TEXTURES], name), i)

    def test_where_it_lies(self):
        b = ml.Layout(self.after[SCREEN])
        self.assertEqual(b.path(ml.OPTIONS_PANE), ['RootPane', 'anim_Rs_Ls_00', ml.OPTIONS_PANE])   # (in what slides in and out)
        told = self.told(self.after, 'option_top')
        ours, = (p for p in told['panes'] if p[2] == ml.OPTIONS_PANE)
        _d, kind, _n, x, y, w, h, sx, sy, shown, note = ours
        self.assertEqual((kind, w, h, sx, sy, bool(shown)), ('prt1', 460.0, 52.0, 1.0, 1.0, True))
        self.assertIn('osmash_btn_options', note)
        self.assertEqual(x + w / 2, 300 + 350)                             # (its end that of the right column)
        self.assertGreater(y - h / 2, 260 + 1.05 * 125)                    # (clear of the picked one's frame)
        self.assertLessEqual(y + h / 2, 488)
        self.assertFalse(any(ml.OPTIONS_PANE in t for t in told['told'] if t.startswith('group')))
        self.assertEqual(self.said, [f'over the right column, at {x:.0f}, {y:.0f} (460 x 52)'])

    def test_the_plate(self):
        was, now = self.told(self.before, 'com_btn_keyhelp_04'), self.told(self.after, 'osmash_btn_options')
        panes = {p[2]: p for p in now['panes']}
        self.assertEqual([p[2] for p in now['panes']], ['RootPane', 'bg', 'set_txt_icon', 'osmash_key', 'set_txt_help'])
        self.assertEqual(panes['bg'][3:9], (0.0, 0.0, 460.0, 52.0, 1.0, 1.0))
        self.assertEqual([n for n, p in panes.items() if not p[9]], ['set_txt_icon'])
        key, words = panes['osmash_key'], panes['set_txt_help']
        self.assertEqual(key[5:9], (40.0, 40.0, 1.0, 1.0))
        self.assertGreaterEqual(key[3] - 20, -230)
        self.assertGreaterEqual(words[3] - words[5] / 2, key[3] + 20)      # (the text begins after the X and ends on the plate)
        self.assertLessEqual(words[3] + words[5] / 2, 230)
        self.assertIn('= ' + ml.OPTIONS_PICTURE, key[10])
        self.assertIn('set_txt_help text mnu_osm_option_key', now['told'])
        self.assertIn('set_txt_help text mnu_top_howto_play', was['told'])
        self.assertEqual(sum('letters 28.8x43.2' in t for t in now['told']), 2)
        b, a = (ml.Layout(f[f'blyt/{n}.bflyt']) for f, n in ((self.after, 'osmash_btn_options'), (self.before, 'com_btn_keyhelp_04')))
        self.assertEqual(struct.unpack_from('<2H', b.secs[b.pane('set_txt_help')[0]], 0x54), (128, 12))
        self.assertEqual(b.materials()[:4], a.materials())
        self.assertEqual(ml.cstr(b.secs[b.one(b'lyt1')], 0x1C), 'osmash_btn_options')

    def test_the_x_is_shown_as_it_is_drawn(self):
        """The icon it is made after may be tinted, and hidden: ours is neither, however the colours are kept."""
        for floats in (0.0, 1.0, 255.0):
            after = contents(ml.add_options(options(floats=floats))) if floats else self.after
            b = ml.Layout(after['blyt/osmash_btn_options.bflyt'])
            sec, body = b.secs[b.pane('osmash_key')[0]], b.materials()[-1]
            self.assertEqual((sec[8] & 1, sec[10], bytes(sec[0x54:0x64]), struct.unpack_from('<H', sec, 0x64)[0]), (1, 255, b'\xff' * 16, 4))
            self.assertEqual(ml.cstr(body, 0), 'osmash_key')
            (black, white), size = ml.material_colours(body, 9)
            got = [struct.unpack_from('<4f' if size == 16 else '<4B', body, at) for at in (black, white)]
            self.assertEqual(got, [(0,) * 4, (floats or 255,) * 4])
            self.assertEqual(b.names(b'txl1')[struct.unpack_from('<H', body, ml.picture_place(body, 9))[0]], ml.OPTIONS_PICTURE)

    def test_the_picture(self):
        w, h, got = linear(self.after[mb.TEXTURES], ml.OPTIONS_PICTURE, 16)
        self.assertEqual((w, h, got[:16]), (48, 192, mb.sign(20)))
        self.assertEqual(set(mb.bc4_values(got[8:16])), {0})               # (the sign's block is clear in this format too)
        light, solid = (mb.bc4_decode(b''.join(got[i + at:i + at + 8] for i in range(0, len(got), 16)), w, h) for at in (0, 8))

        def seen(x, y):                         # (in hundredths of the square it is shown as)
            i = int(y * h / 100) * w + int(x * w / 100)
            return light[i], solid[i]
        for x, y in ((2, 2), (97, 2), (2, 97), (97, 97)):
            self.assertEqual(seen(x, y)[1], 0)
        for x, y in ((50, 50), (32, 25), (68, 25), (32, 74), (68, 74)):
            self.assertEqual(seen(x, y), (0, 255), (x, y))                 # (the letter)
        for x, y in ((50, 20), (50, 80), (20, 50), (80, 50)):
            self.assertEqual(seen(x, y), (255, 255), (x, y))               # (the disc)

    def test_the_list(self):
        was, now = (f['info/layout.info'].split(b'\0') for f in (self.before, self.after))
        at = now.index(b'osmash_btn_options')
        self.assertEqual(now[at - 3:at + 2], [b'com_btn_keyhelp_04', b'OnOff', b'', b'osmash_btn_options', b''])
        del now[at:at + 2]
        self.assertEqual(now, was)

    def test_buttons_elsewhere(self):
        """A mod's arrangement: the plate goes with it, or there is no room and it is said."""
        said = []
        ml.add_options(options(moved([(x, y - 40) for x, y in PLACES])), said.append)
        self.assertIn('at 420, 391 ', said[0])
        with self.assertRaises(ml.Error) as e:
            ml.add_options(options(moved([(x, y + 60) for x, y in PLACES])))
        self.assertIn('no room for a shortcut', str(e.exception))

    def test_refused(self):
        def drop(name):
            return lambda f: f.pop(name)

        def other(name, a, b):
            return lambda f: f.update({name: f[name].replace(a, b)})
        for change, word in ((drop(SCREEN), 'no ' + SCREEN), (drop(BUTTON), 'no ' + BUTTON), (drop(HELP), 'no ' + HELP), (drop('info/layout.info'), 'info/layout.info'),
                             (other(SCREEN, b'selector\0', b'selected\0'), 'six buttons'), (other(BUTTON, b'cur_rect', b'cut_rect'), 'cur_rect'),
                             (other(BUTTON, b'icon_off_melee\0', b'icon_of_nobody\0'), 'icon_off_melee'), (other(HELP, b'set_txt_help', b'set_txt_hulp'), 'set_txt_help'),
                             (other(HELP, b'mnu_top_howto_play\0', b'mnu_short\0\0\0\0\0\0\0\0\0\0'), 'no room for the name'),
                             (other('info/layout.info', b'com_btn_keyhelp_04', b'com_btn_keyhelp_05'), 'does not list'),
                             (lambda f: f.update({BUTTON: f[BUTTON][:8] + struct.pack('<I', 0x08000000) + f[BUTTON][12:]}), 'one version')):
            with self.subTest(word=word), self.assertRaises(ml.Error) as e:
                ml.add_options(options(change))
            self.assertIn(word, str(e.exception))
        for pictures in ([p for p in PICTURES if p[0] != ml.OPTIONS_LIKE], [(n, mb.BC4_UNORM if n == ml.OPTIONS_LIKE else f, *r) for n, f, *r in PICTURES]):
            with self.assertRaises(ml.Error) as e:
                ml.add_options(options(pictures=pictures))
            self.assertIn(ml.OPTIONS_LIKE, str(e.exception))

    def test_command(self):
        with tempfile.TemporaryDirectory() as d:
            a, b = Path(d, 'layout.arc'), Path(d, 'out.arc')
            a.write_bytes(self.game)
            ml.main(['options', str(a), str(b), '--plate'])
            self.assertEqual(contents(b.read_bytes()), self.after)


class Words(unittest.TestCase):
    def test_every_region(self):
        self.assertEqual(msbt.read_xmsbt(mb.text_patch(ml.OPTIONS_TEXTS, 'us_en', False)), [('mnu_osm_option_key', 'OpenSmash settings')])
        for region, language in mb.LANGUAGE_OF.items():
            (_label, name), = msbt.read_xmsbt(mb.text_patch(ml.OPTIONS_TEXTS, region, False))
            self.assertIn('OpenSmash', name)
            self.assertIn(mb.catalog(language)['Settings'], name)          # (the launcher's own word for the page)
            self.assertNotIn('\n', name)
            letters = sum(0.5 if ord(c) < 0x2E80 else 1 for c in name)
            self.assertLessEqual(letters * 28.8, ml.TEXT_WIDTH)

    def test_the_label_fits_and_is_its_own(self):
        self.assertLessEqual(len(ml.OPTIONS_NAME), len('mnu_top_howto_play'))
        self.assertNotIn(ml.OPTIONS_NAME, dict(ml.TEXTS + ml.ONLINE_TEXTS + ml.VAULT_TEXTS))
        for name, _text in ml.OPTION_TEXTS[:3]:
            self.assertLessEqual(len(name), len(WORDS[5]))
            self.assertNotIn(name, dict(ml.TEXTS + ml.ONLINE_TEXTS + ml.VAULT_TEXTS + ml.OPTIONS_TEXTS))
        self.assertEqual(len(dict(ml.OPTION_TEXTS)), 6)

    def test_the_three_names(self):
        helps = ['Set up controllers and the keyboard.', 'Choose how you connect and what you see online.', 'Change the window, picture and frame rate.']
        names = ['Devices', 'Network', 'Display']
        self.assertEqual([t for _l, t in msbt.read_xmsbt(mb.text_patch(ml.OPTION_TEXTS, 'us_en', False))], names + helps)
        for region, language in mb.LANGUAGE_OF.items():
            got = [t for _l, t in msbt.read_xmsbt(mb.text_patch(ml.OPTION_TEXTS, region, False))]
            for name, word in zip(got, names):  # (the launcher's own word for the page: one, on one line, at the size of the game's letters)
                self.assertEqual(name, mb.catalog(language)[word])
                self.assertEqual(len(name.split()), 1)
                self.assertLessEqual(sum(0.55 if ord(c) < 0x2E80 else 1 for c in name) * 76.8, 413, name)
            for line, english in zip(got[3:], helps):
                self.assertNotEqual(line, english)


# ---- the script, run -------------------------------------------------------------------------------------------------------------
IDS = ('MELEE', 'SOUND', 'ONLINE', 'BUTTON', 'VIDEO', 'LANGUAGE')
SOURCE = """
local common = UiScriptPlayer.require('common/ui_common')
result = 0
local selector = nil
local function setup(view)
  selector = LayoutButtonSelector:new()
  local config = LayoutButtonSelectorConfig:new()
  selector:setup(view, 'selector', config)
""" + ''.join(f"  selector:setup_button(BUTTON_ID_{n}, 'set_btn_0{i}')\n" for i, n in enumerate(IDS)) + """
  view:get_parts('set_btn_02'):play_animation('help_on', 1.0)
  selector:set_focus(true)
  selector:select_button(BUTTON_ID_INIT, true)
end
local function footer(id)
""" + ' else'.join(f"if id == BUTTON_ID_{n} then ComFrameActor.set_footer_message('help_{n}')" for n in IDS) + """
  else ComFrameActor.set_footer_message('') end
end
function main()
  layout_view = layout_root:get_root_view()
  layout_root:set_enable_input(false)
  coroutine.yield()
  setup(layout_view)
  local last = selector:get_selected_button_id()
  footer(selector:get_selected_button_id())
  common.fade_in(false)
  layout_view:play_animation('in', 1.0)
  layout_root:set_enable_input(true)
  while true do
    if selector:is_cancelled() then
      ComFrameActor.press_cancel()
      result = SCENE_EXIT_CODE_CANCEL
      break
    end
    if last ~= selector:get_selected_button_id() then
      last = selector:get_selected_button_id()
      footer(selector:get_selected_button_id())
    end
    local decided = selector:get_decided_button_id()
    if decided ~= BUTTON_ID_NONE then result = decided break end
    coroutine.yield()
  end
  layout_root:set_enable_input(false)
  common.fade_out(true)
end
"""
FLOW = """
local out = {}
local function tell(...)
  local t = table.pack(...)
  for i = 1, t.n do t[i] = tostring(t[i]) end
  out[#out + 1] = table.concat(t, ' ')
end
local mode = arg[2] or ''
local View = {}
View.__index = View
function View.get_parts(v, name) if not (mode == 'plain' and name:find('osmash')) then return setmetatable({name = name}, View) end end
function View.play_animation(v, name, speed) tell('play', v.name, name, math.type(speed), speed) end
layout_root = {get_root_view = function(r) return setmetatable({name = 'root'}, View) end, set_enable_input = function(r, on) tell('input', on) end}
UiScriptPlayer = {require = function(name) return {fade_in = function(b) tell('fade_in', b) end, fade_out = function(b) tell('fade_out', b) end} end}
BUTTON_ID_NONE = -1
for i, n in ipairs({'MELEE', 'SOUND', 'ONLINE', 'BUTTON', 'VIDEO', 'LANGUAGE'}) do _G['BUTTON_ID_' .. n] = i - 1 end
if mode == 'taken' then BUTTON_ID_NONE = 72 end
if mode == 'no pcall' then pcall = nil end
BUTTON_ID_INIT, SCENE_EXIT_CODE_CANCEL = mode == 'opens on it' and 4 or 1, 'cancel'
ComFrameActor = {set_footer_message = function(...) tell('footer', ...) end, press_cancel = function() tell('press_cancel') end}
LayoutButtonSelectorConfig = {new = function() return 'config' end}
-- (as strict as an object of the program's: each call only with the selector itself)
local steps, real = {}, nil
for step in (arg[3] or ''):gmatch('%S+') do steps[#steps + 1] = step end
LayoutButtonSelector = {new = function(class, ...)
  assert(class == LayoutButtonSelector and select('#', ...) == 0)
  local buttons, picked, decided, cancelled, undecidable = {}, nil, BUTTON_ID_NONE, false, {}
  local methods = {}
  function methods.setup(s, view, name, config) tell('setup', view.name, name, config) end
  function methods.setup_button(s, id, pane)
    if mode == 'fails' and pane:find('osmash') then error('no such button') end
    buttons[id] = pane tell('setup_button', id, math.type(id), pane)
  end
  function methods.get_button(s, id) return buttons[id] and {set_decidable = function(b, on) undecidable[id] = not on tell('decidable', id, on) end} end
  function methods.set_focus(s, on) tell('focus', on) end
  function methods.select_button(s, id, at_once) picked = id tell('select', id, at_once) end
  function methods.get_selected_button_id(s) return picked end
  function methods.get_decided_button_id(s) return decided end
  function methods.is_cancelled(s) return cancelled end
  function methods.step(s, what)
    if what == 'B' then cancelled = true
    elseif what == 'A' then if not undecidable[picked] then decided = picked end
    elseif what == 'FORCE' then decided = picked
    elseif what == 'FORCE4' then decided = 4
    else picked = assert(tonumber(what)) assert(buttons[picked], 'the selector does not know it') decided = BUTTON_ID_NONE end
  end
  real = setmetatable({}, {__index = function(_, name) return function(s, ...)
    assert(rawequal(s, real), name .. ' is called on something else')
    return assert(methods[name], name)(s, ...)
  end end})
  return real
end}
tell('returns', select('#', dofile(arg[1])))
local run = coroutine.create(main)
assert(coroutine.resume(run))
tell('the first frame')
assert(coroutine.resume(run))
for _, step in ipairs(steps) do
  if coroutine.status(run) == 'dead' then break end
  tell('step', step)
  real:step(step)
  assert(coroutine.resume(run))
end
tell(coroutine.status(run), 'result', result)
print(table.concat(out, '\\n'))
"""


@unittest.skipUnless(shutil.which('lua5.3') and shutil.which('luac5.3'), 'lua5.3 is not installed')
class Script(unittest.TestCase):
    @classmethod
    def setUpClass(cls):
        cls.game = onl.compiled(SOURCE)
        cls.joined = ml.join_options(cls.game)

    def flow(self, data, steps='', mode='', known=True):
        with tempfile.TemporaryDirectory() as d:
            Path(d, 'a.lc').write_bytes(data)
            Path(d, 'flow.lua').write_text(FLOW)
            done = subprocess.run(['lua5.3', 'flow.lua', 'a.lc', mode, steps], cwd=d, capture_output=True, text=True, timeout=20)
            if not known:
                return 'not known' if done.returncode and 'the selector does not know it' in done.stderr else done.stdout
            self.assertEqual(done.returncode, 0, done.stderr)
            return done.stdout.splitlines()

    FRAMES = [f'play {name} os float 1.0' for name in ('set_btn_00', 'set_btn_01', 'set_btn_03', 'set_btn_osmash_0', 'set_btn_02', 'set_btn_osmash_1', 'set_btn_osmash_2', 'set_btn_05')]
    OURS = ['play root os float 1.0', *FRAMES] + [line for k in range(3) for line in (f'setup_button {71 + k} integer set_btn_osmash_{k}', f'decidable {71 + k} false')]
    GONE = 'setup_button 4 integer set_btn_04'

    def test_three_more_buttons(self):
        """Every line of the original in its order but the one that gives Brightness to the selector; the eight in their places a frame before the selector is made, ours after the game's."""
        for mode in ('', 'no pcall'):
            before, after = self.flow(self.game, '2 5 A', mode), self.flow(self.joined, '2 5 A', mode)
            self.assertEqual([line for line in after if line not in before], self.OURS)
            self.assertEqual([line for line in after if line not in self.OURS], [line for line in before if line != self.GONE])
            self.assertIn(self.GONE, before)
            self.assertLess(after.index(self.OURS[8]), after.index('the first frame'))
            self.assertEqual(after.index(self.OURS[9]), after.index('setup_button 5 integer set_btn_05') + 2)   # (the Online button's help sign between)
            self.assertEqual(after.index('focus true'), after.index(self.OURS[14]) + 1)
            self.assertEqual(after[-1], 'dead result 5')

    def test_ours_picked(self):
        """Their help lines, and those of the game's again after them; A does nothing, and B leaves as from any other."""
        got = self.flow(self.joined, '71 A 72 A 73 A 3 B')
        self.assertEqual(got[got.index('step 71'):], ['step 71', 'footer mnu_osm_help_pads', 'step A', 'step 72', 'footer mnu_osm_help_connect', 'step A',
                                                      'step 73', 'footer mnu_osm_help_display', 'step A',
                                                      'step 3', 'footer help_BUTTON', 'step B', 'press_cancel', 'input false', 'fade_out true', 'dead result cancel'])

    def test_a_number_of_ours_is_never_told(self):
        """Even from a selector that decides ours all the same: the screen goes on, and the next button is decided as ever."""
        for number in ('71', '72', '73'):
            got = self.flow(self.joined, f'{number} FORCE')
            self.assertEqual(got[-1], 'suspended result 0')
            self.assertEqual(self.flow(self.joined, f'{number} FORCE 5 A')[-1], 'dead result 5')

    def test_brightness_is_nobodys(self):
        """The selector does not know it, even one that decides it all the same comes to nothing, and a screen that is to open on it opens on the
        first button."""
        self.assertEqual(self.flow(self.joined, '4', known=False), 'not known')
        self.assertEqual(self.flow(self.joined, 'FORCE4')[-1], 'suspended result 0')
        self.assertEqual(self.flow(self.joined, 'FORCE4 3 A')[-1], 'dead result 3')
        for mode, there in (('opens on it', '0'), ('', '1')):
            self.assertEqual([line for line in self.flow(self.joined, '', mode) if line.startswith('select ')], [f'select {there} true'])
        self.assertIn('select 4 true', self.flow(self.game, '', 'opens on it'))

    def test_the_games_alone(self):
        """A layout without ours, and a number of ours that stands for something: nothing is changed."""
        for mode in ('plain', 'taken'):
            self.assertEqual(self.flow(self.joined, '2 4 A', mode), self.flow(self.game, '2 4 A', mode))
            self.assertEqual(self.flow(self.joined, '2 B', mode), self.flow(self.game, '2 B', mode))

    def test_an_error_in_ours(self):
        got = self.flow(self.joined, '2 5 A', 'fails')
        self.assertEqual([line for line in got if line not in self.OURS[:9]], [line for line in self.flow(self.game, '2 5 A', 'fails') if line != self.GONE])

    def test_the_players_script(self):
        """All of it is in ours, but for the two names and the place its globals are from; the other uses of those names stay."""
        main = ml.read_script(self.game)
        body = bytearray(self.game[main.at:])
        body[main.upvalues_at - main.at] = 0
        for old, new in ((b'LayoutButtonSelector', b'OpenSmashBtnSelector'), (b'ComFrameActor', b'OpenSmashFoot')):
            body = body.replace(bytes((len(old) + 1,)) + old, bytes((len(new) + 1,)) + new, 1)
        self.assertIn(bytes(body), self.joined)
        self.assertEqual(body.count(b'ComFrameActor'), 1)                  # (main() has its own calls of it)
        self.assertIn(b'LayoutButtonSelectorConfig', body)

    def test_as_the_compiler_reads_it(self):
        with tempfile.TemporaryDirectory() as d:
            Path(d, 'option_top.lc').write_bytes(self.game)
            ml.main(['join', os.path.join(d, 'option_top.lc'), os.path.join(d, 'b.lc')])
            self.assertEqual(Path(d, 'b.lc').read_bytes(), self.joined)
            subprocess.run(['luac5.3', '-p', '-l', '-l', os.path.join(d, 'b.lc')], check=True, stdout=subprocess.DEVNULL)
        for f in [g for h in ml.read_script(self.joined).functions[1:] for g in ml.functions_of(h)]:
            self.assertLess(max(i >> 6 & 255 for i in f.code if i & 63 != ml.JMP), f.stack)
            for at, i in enumerate(f.code):
                if i & 63 == ml.JMP:
                    self.assertLess(at + 1 + (i >> 14) - 131071, len(f.code))

    def test_numbers_of_four_bytes(self):
        """The game's own scripts keep a number in 4 bytes, where the PC's Lua has 8: ours are written by the script's own sizes."""
        for size, number in ((4, struct.pack('<f', 1.0)), (8, struct.pack('<d', 1.0))):
            self.assertIn(b'\x03' + number + b'\x04', ml.options_prepare((4, 8, size)))

    def test_refused(self):
        for source, word in ((SOURCE.replace('setup_button', 'set_a_button'), 'does not name setup_button'), (SOURCE.replace('BUTTON_ID_VIDEO', 'BUTTON_ID_PICTURE'), 'BUTTON_ID_VIDEO'),
                             (SOURCE.replace('function main()', 'function start()') + "\nlocal m = 'main'", 'main'), (SOURCE + 'return 1\n', 'does not leave its main()'),
                             (SOURCE + 'function again() return LayoutButtonSelector:new() end\n', 'LayoutButtonSelector is not used'),
                             (SOURCE + "function again() ComFrameActor.set_footer_message('') end\n", 'ComFrameActor is not used'),
                             (SOURCE.replace("selector:set_focus(true)", "selector.set_focus(selector, true)"), 'its selector is not used')):
            with self.subTest(word=word), self.assertRaises(ml.Error) as e:
                ml.join_options(onl.compiled(source))
            self.assertIn(word, str(e.exception))


@unittest.skipUnless(row.shutil.which('luac5.3'), 'luac5.3 is not installed')
class Starts(tmb.StartsCase):
    files_ = None

    def game_files(self):
        row.Scripts.setUpClass()
        if Starts.files_ is None:
            top, other = row.Scripts.compiled
            Starts.files_ = {mb.LAYOUT: onl.arc_with(), tmb.MSG: tmb.GAME_TEXT, ml.SCRIPT: top, ml.OTHER_SCRIPT: other, ml.ONLINE_SCRIPT: onl.compiled(onl.SOURCE),
                             ml.VAULT_LAYOUT: vlt.window(), ml.VAULT_SCRIPT: onl.compiled(vlt.SOURCE), ml.OPTIONS_LAYOUT: options(),
                             ml.OPTIONS_SCRIPT: onl.compiled(SOURCE)}
        return dict(self.files_)

    def gives(self, arcropolis, path):
        if not arcropolis:
            return self.reads(path)
        f = self.root / 'mods' / mods.MENU_BUTTON / path
        return f.read_bytes() if f.exists() else None

    def assert_options(self, arcropolis, made='buttons', screen=None, script=None):
        """What the game gets of the screen: the buttons, the plate or its own (None), and the one line that says it."""
        theirs, got = screen or self.files_[ml.OPTIONS_LAYOUT], self.gives(arcropolis, ml.OPTIONS_LAYOUT)
        if made:
            self.assertEqual(contents(got), contents({'buttons': ml.add_option_buttons, 'plate': ml.add_options}[made](theirs)))
            self.assertEqual((b'osmash_btn_opt2' in got, b'osmash_btn_options' in got), (made == 'buttons', made == 'plate'))
        else:
            self.assertEqual(got, None if arcropolis else theirs)
        game = script or self.files_[ml.OPTIONS_SCRIPT]
        self.assertEqual(self.gives(arcropolis, ml.OPTIONS_SCRIPT), ml.join_options(game) if made == 'buttons' else None if arcropolis else game)
        if arcropolis:
            patch = self.gives(True, mb.TEXT)
            labels = dict(msbt.read_xmsbt(patch) if patch else ())
            self.assertEqual([ml.OPTIONS_NAME in labels] + [b[5] in labels for b in ml.OPTION_BUTTONS], [made == 'plate'] + [made == 'buttons'] * 3)
        else:
            for text_, there in (('OpenSmash settings', 'plate'), ('Devices', 'buttons'), ('Network', 'buttons'), ('what you see online.', 'buttons')):
                self.assertEqual(text_.encode('utf-16-le') in self.reads(tmb.MSG), made == there, text_)
        said = [line for line in self.said if "the game's Options:" in line]
        self.assertEqual(len(said), 1, self.said)
        self.assertIn({'buttons': '"Devices", "Network" and "Display" are made, Display in the place of the game\'s Brightness, four rows in the height of three, 0.78 of their size',
                       'plate': '"X OpenSmash settings" is made over the right column, at '}.get(made, 'stays as it is (SSBU_MENU_LEVEL: '), said[0])
        return said[0]

    def others(self, arcropolis):
        """Which of the others are made: the button, the row, Online's, the Vault's."""
        theirs = self.files_
        return tuple(self.gives(arcropolis, p) not in (None, theirs[p]) for p in (mb.LAYOUT, ml.OTHER_SCRIPT, ml.ONLINE_SCRIPT, ml.VAULT_LAYOUT))

    def test_all_on_both_routes(self):
        for arcropolis in (False, True):
            if arcropolis:
                self.arcropolis()
            for command in ('vanilla', 'apply', 'apply'):   # (the third: kept as made, and told again)
                self.start(command, True, '1')
                self.assert_options(arcropolis)
                self.assertEqual(self.others(arcropolis), (True,) * 4)
            for _ in range(2):                  # (as asked; the second: kept as made)
                self.start('apply', True, 'plate')
                self.assertIn('and no buttons (SSBU_MENU_LEVEL: as asked)', self.assert_options(arcropolis, 'plate'))
                self.assertEqual(self.others(arcropolis), (True,) * 4)
            self.start('apply', True, '1')
            self.assert_options(arcropolis)
            for level in ('alone', 'text', '0'):
                self.start('apply', True, level)
                self.assertFalse(any("the game's Options" in line for line in self.said))
                for path in (ml.OPTIONS_LAYOUT, ml.OPTIONS_SCRIPT):
                    self.assertEqual(self.gives(arcropolis, path), None if arcropolis else self.files_[path])
            self.start('vanilla', False, '1')
            self.assert_nothing_left()

    def test_the_plate_where_the_buttons_cannot_be(self):
        """A mod's own script, a script and a layout this does not know."""
        self.mod('Theme', {ml.OPTIONS_SCRIPT: b'a script of its own'})
        self.start('apply', True, '1')
        self.assertEqual((self.reads(ml.OPTIONS_SCRIPT), contents(self.reads(ml.OPTIONS_LAYOUT))), (b'a script of its own', contents(ml.add_options(self.files_[ml.OPTIONS_LAYOUT]))))
        self.assertTrue(any("the game's Options: the shortcut" in line and 'Theme has a script of its own there' in line for line in self.said), self.said)
        row.shutil.rmtree(self.root / 'mods' / 'Theme')
        screen = options(moved([(x, y / 1.5) for x, y in PLACES]))         # (room for the plate, none for a row more)
        self.mod('Theme', {ml.OPTIONS_LAYOUT: screen})
        for arcropolis in (False, True):
            if arcropolis:
                self.arcropolis()
            for _ in range(2):
                self.start('apply', True, '1')
                self.assertIn('no room for a fourth button', self.assert_options(arcropolis, 'plate', screen))
                self.assertEqual(self.others(arcropolis), (True,) * 4)
            with mock.patch.object(ml, 'join_options', side_effect=ml.Error('odd')):
                self.start('vanilla', True, '1')
                self.assertIn('odd', self.assert_options(arcropolis, 'plate'))

    def test_the_others_without_it(self):
        """A mod's screen this does not know, and a game without one."""
        screen = options(lambda f: f.pop(BUTTON))
        self.mod('Theme', {ml.OPTIONS_LAYOUT: screen})
        for _ in range(2):
            self.start('apply', True, '1')
            self.assertIn('nor a shortcut', self.assert_options(False, None, screen))
            self.assertEqual(self.others(False), (True,) * 4)
        row.shutil.rmtree(self.root / 'mods' / 'Theme')
        real = mods.menu_layout
        with mock.patch.object(mods, 'menu_layout', lambda *a: (None, None) if a[-1] == ml.OPTIONS_LAYOUT else real(*a)):
            self.start('apply', True, '1')
            self.assertIn('no such screen', self.assert_options(False, None))
            self.assertEqual(self.others(False), (True,) * 4)

    def test_it_without_the_others(self):
        """No Vault, no row, and a main menu that is not known at all: then the shop's button stays too."""
        whole = self.files_[mb.LAYOUT]

        def without(name):
            return {mb.LAYOUT: ml.sarc_write([f for f in ml.sarc_read(whole) if f[0] != name])}
        no_vault = {ml.VAULT_LAYOUT: vlt.window(lambda f: f.pop('info/layout.info'))}
        for files, row_, online, vault in ((no_vault, True, True, False), (without('blyt/other_top_btn3_02.bflyt'), False, True, True),
                                           (without(mb.TEXTURES), False, False, True), (without(mb.TEXTURES) | no_vault, False, False, False)):
            row.shutil.rmtree(self.root / 'mods' / 'Theme', ignore_errors=True)
            self.mod('Theme', files)
            for arcropolis in (False, True):
                nro = self.root / 'skyline/plugins/libarcropolis.nro'
                self.arcropolis() if arcropolis else nro.unlink(missing_ok=True)
                with self.subTest(files=list(files), vault=vault, arcropolis=arcropolis):
                    self.start('apply', True, '1')
                    self.assert_options(arcropolis)
                    for path, made in ((ml.OTHER_SCRIPT, row_), (ml.ONLINE_SCRIPT, online), (ml.VAULT_SCRIPT, vault)):
                        self.assertEqual(self.gives(arcropolis, path) not in (None, self.files_[path]), made, path)

    def test_a_mods_own_screen(self):
        screen = options(lambda f: f.update({'more.txt': b'a mod of its own'}))
        self.start('apply', True, '1')
        self.mod('Theme', {ml.OPTIONS_LAYOUT: screen})
        self.start('apply', True, '1')
        self.assert_options(False, screen=screen)
        self.arcropolis()
        self.start('apply', True, '1')
        self.assert_options(True, screen=screen)
        self.assertIn(f'Theme/{ml.OPTIONS_LAYOUT}', (self.root / 'dump/skyline/hidden.txt').read_text().splitlines())

    def test_nothing_at_all(self):
        self.mod('Theme', {mb.LAYOUT: b'no layout', ml.VAULT_LAYOUT: b'none', ml.OPTIONS_LAYOUT: b'none either'})
        self.start('apply', True, '1')
        self.assertTrue(any('left as the shop button' in line for line in self.said), self.said)
        self.assertEqual(self.reads(tmb.MSG), tmb.GAME_TEXT)
        self.assertEqual(sum("the game's Options: nothing of" in line for line in self.said), 1, self.said)


if __name__ == '__main__':
    unittest.main()
