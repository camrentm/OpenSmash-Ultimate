"""OpenSmash's pages behind three of the six tiles of the game's Options, and the shortcut that takes their place (SSBU_MENU_LEVEL=1, plate):
tools/menu_level.py add_option_tiles and add_options, their pictures (tools/menu_button.py) and tools/mods.py's use of them. Made-up layouts and
pictures of the game's formats, no game data; names as long as their place allows (test_menu_row.py LONG).
  - the tiles: every byte of the screen the game's but for which button's layout Controls, Brightness and Online use, Brightness's name, and one clear
    picture more that is there as long as the six are; those layouts
    the game's with a sign that is seen only in the picked look; what is not as known is said;
  - the shortcut: one plate more, in no group, clear of the picked button's frame; the X with its sign in a clear corner;
  - the words of each region;
  - whole starts on both routes: tiles or plate, never both, the screen's script never touched; each place alone when the others can't be made; a
    mod's own screen and script.
That A and X are taken only while a sign is drawn, and the way back to the game's own screens: test_menu_level.py test_the_runtime, test_game_pages.py
test_the_menus_own_row and test_the_games_own_screen_behind_a_tile."""
import os
import re
import struct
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
TILES = (('set_btn_03', 'osmash_btn_opt0', 19), ('set_btn_04', 'osmash_btn_opt1', 21), ('set_btn_02', 'osmash_btn_opt2', 24))
SCRIPT = 'ui/script/menu/option/option_top.lc'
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


class Tiles(unittest.TestCase):
    """The three of the six."""
    @classmethod
    def setUpClass(cls):
        cls.game = options()
        cls.before, cls.after = contents(cls.game), contents(ml.add_option_tiles(cls.game))

    def told(self, files, name):
        return probe.read_layout(files[f'blyt/{name}.bflyt'], True)

    def test_the_games_own_stay(self):
        self.assertEqual({n for n in self.before if self.after[n] != self.before[n]}, {SCREEN, 'info/layout.info', mb.TEXTURES})
        self.assertEqual({n for n in self.after if n not in self.before}, {f'blyt/{n}.bflyt' for _p, n, _s in TILES} | {f'anim/{n}_{a}.bflan' for _p, n, _s in TILES for a in ANIMS})
        a, b = (ml.Layout(f[SCREEN]) for f in (self.before, self.after))
        at = b.pane(ml.TILES_PANE)[0]
        del b.secs[at]
        self.assertEqual([ml.pane_name(s) for s in b.secs], [ml.pane_name(s) for s in a.secs])
        changed = [ml.pane_name(t) or bytes(t[:4]) for s, t in zip(a.secs, b.secs) if bytes(s) != bytes(t)]
        self.assertEqual(changed, [b'txl1', b'mat1', 'set_btn_02', 'set_btn_03', 'set_btn_04'])   # (no group, and not the other three)
        self.assertEqual(b.names(b'txl1'), [*a.names(b'txl1'), 'osmash_sign_29^t'])
        self.assertEqual(b.materials()[:-1], a.materials())
        old, new = (mb.textures(f[mb.TEXTURES]) for f in (self.before, self.after))
        self.assertEqual(sorted(list(new)[len(old):]), ['osmash_sign_19^t', 'osmash_sign_21^t', 'osmash_sign_24^t', 'osmash_sign_29^t'])
        for name, (*form, at, size) in old.items():
            self.assertEqual((list(new[name][:5]), self.after[mb.TEXTURES][new[name][5]:][:size]), (form, self.before[mb.TEXTURES][at:at + size]))
        for i, name in enumerate(new):
            self.assertEqual(game_finds(self.after[mb.TEXTURES], name), i)

    def test_what_changes_of_the_three(self):
        a, b = (ml.Layout(f[SCREEN]) for f in (self.before, self.after))
        theirs = b'option_top_btn0_00'
        for pane_, layout, _sign in TILES:
            was, now = (bytearray(x.secs[x.pane(pane_)[0]]) for x in (a, b))
            self.assertEqual(was.count(theirs), 1)
            was = was.replace(theirs, layout.encode().ljust(len(theirs), b'\0'))
            if pane_ == 'set_btn_04':
                text_ = ml.given_to(now)['set_txt_off_melee']
                self.assertEqual(struct.unpack_from('<H', now, text_ + 0x54)[0], 128)   # (room for the letters)
                was[text_ + 0x54:text_ + 0x56] = now[text_ + 0x54:text_ + 0x56]
                was = was.replace(b'mnu_opt_top_video', b'mnu_osm_opt_video')
            self.assertEqual(was, now)
        told = self.told(self.after, 'option_top')['told']
        for name, label in zip(BUTTONS, WORDS):
            self.assertIn(f"{name} sets set_txt_off_melee: text {'mnu_osm_opt_video' if label == 'mnu_opt_top_video' else label}", told)
        self.assertEqual([t for t in told if ' icon_off_melee: ' in t], [t for t in self.told(self.before, 'option_top')['told'] if ' icon_off_melee: ' in t])

    def test_the_buttons(self):
        was = self.told(self.before, 'option_top_btn0_00')
        for _pane, layout, sign in TILES:
            now = self.told(self.after, layout)
            self.assertEqual([p for p in now['panes'] if p[2] != 'osmash_sign'], was['panes'])
            mark, = (p for p in now['panes'] if p[2] == 'osmash_sign')
            self.assertFalse(mark[9])           # (not seen until the button is picked)
            self.assertIn(f'= osmash_sign_{sign}^t', mark[10])
            self.assertIn('group btn_blink: cur_rect icon_off_melee osmash_sign', now['told'])
            b = ml.Layout(self.after[f'blyt/{layout}.bflyt'])
            self.assertEqual(ml.cstr(b.secs[b.one(b'lyt1')], 0x1C), layout)

    def test_the_sign_is_seen_only_while_picked(self):
        for _pane, layout, sign in TILES:
            for a in ANIMS:
                got, theirs = self.after[f'anim/{layout}_{a}.bflan'], self.before[f'anim/option_top_btn0_00_{a}.bflan']
                if a.startswith('Blink'):
                    keys, groups, _p = probe.animation_keys(got)
                    self.assertEqual(groups[0], 'btn_blink')
                    self.assertEqual([x for x in keys if x[0] == 'osmash_sign'], [('osmash_sign', 'VI', 0, [(0.0, int(a == 'BlinkOn'))])])
                    self.assertEqual([x for x in keys if x[0] != 'osmash_sign'], probe.animation_keys(theirs)[0])
                else:
                    self.assertEqual(got, theirs)
            w, h, got = linear(self.after[mb.TEXTURES], f'osmash_sign_{sign}^t', 16)
            self.assertEqual((w, h, got[:16], set(got[16:])), (48, 192, mb.sign(sign), {0}))
            self.assertEqual(set(mb.bc4_values(got[8:16])), {0})           # (clear all over)

    def test_the_screens_own_sign(self):
        """Seen from the start, in what slides in and out with the six, as the plate is; no group has it and no animation names it, so none hides it alone."""
        b, told = ml.Layout(self.after[SCREEN]), self.told(self.after, 'option_top')
        self.assertEqual(b.path(ml.TILES_PANE), ['RootPane', 'anim_Rs_Ls_00', ml.TILES_PANE])
        self.assertEqual({b.path(n)[-2] for n in BUTTONS}, {'anim_Rs_Ls_00'})
        ours, = (p for p in told['panes'] if p[2] == ml.TILES_PANE)
        self.assertEqual((ours[1], ours[3:9], bool(ours[9])), ('pic1', (0.0, 0.0, 16.0, 16.0, 1.0, 1.0), True))
        self.assertIn('= osmash_sign_29^t', ours[10])
        sec = b.secs[b.pane(ml.TILES_PANE)[0]]
        self.assertEqual((sec[10], struct.unpack_from('<H', sec, ml.MATERIAL)[0], ml.cstr(b.materials()[-1], 0)), (255, len(b.materials()) - 1, ml.TILES_PANE))
        self.assertFalse([name for name, panes in ml.groups_of(b) if ml.TILES_PANE in panes])
        for name, body in self.after.items():
            if name.startswith('anim/'):
                self.assertNotIn(ml.TILES_PANE.encode(), body, name)
        w, h, got = linear(self.after[mb.TEXTURES], 'osmash_sign_29^t', 16)
        self.assertEqual((w, h, got[:16], set(got[16:])), (48, 192, mb.sign(29), {0}))
        self.assertEqual(set(mb.bc4_values(got[8:16])), {0})               # (clear all over)
        self.assertNotIn(b'osmash_sign_29', ml.add_options(self.game))     # (the plate's screen has none: its six are the game's)

    def test_the_runtime_knows_them(self):
        """Its signs, entries and screens are these (runtime/hle_door.h, gpu_pages.c)."""
        door, pages = (Path(ROOT, 'runtime', n).read_text(encoding='utf-8') for n in ('hle_door.h', 'gpu_pages.c'))
        for sign, entry, _pane, _layout, _theirs, _name in ml.OPTION_TILES:
            self.assertIn(f'{{{sign}, {entry}, B_A, "Options (', door)
        self.assertEqual([(t[2], t[3], t[0]) for t in ml.OPTION_TILES], list(TILES))
        self.assertIn('SCREENS[] = {19, 21, 24}', door)
        self.assertIn(f'DOOR_TILES = {ml.TILES_SIGN},', door)
        count, = {int(re.search(p, t)[1]) for p, t in ((r'DOOR_COUNT = (\d+)', door), (r'#define DOOR_SIGNS (\d+)', Path(ROOT, 'runtime/gpu_texture.h').read_text(encoding='utf-8')),
                                                       (r'gfx_door_seen\[(\d+)\]', door))}
        self.assertGreater(count, ml.TILES_SIGN)
        self.assertIn('TILES[] = {{9, PAGES_SCREEN_CONTROLS}, {8, PAGES_SCREEN_BRIGHTNESS}, {10, PAGES_SCREEN_ONLINE}}', pages)

    def test_the_list(self):
        was, now = (f['info/layout.info'].split(b'\0') for f in (self.before, self.after))
        for _pane, layout, _sign in TILES:
            at = now.index(layout.encode())
            self.assertEqual((sorted(now[at + 1:at + len(ANIMS) + 1]), now[at + len(ANIMS) + 1]), (sorted(a.encode() for a in ANIMS), b''))
            del now[at:at + len(ANIMS) + 2]
        self.assertEqual(now, was)

    def test_buttons_elsewhere(self):
        """A mod's arrangement: the tiles are where it has them."""
        change = moved([(100 * k, 7 * k) for k in range(6)])
        a, b = (ml.Layout(contents(x)[SCREEN]) for x in (options(change), ml.add_option_tiles(options(change))))
        for name in BUTTONS:
            self.assertEqual(*(x.secs[x.pane(name)[0]][44:84] for x in (a, b)))

    def test_refused(self):
        def drop(name):
            return lambda f: f.pop(name)

        def other(name, a, b):
            return lambda f: f.update({name: f[name].replace(a, b)})
        for change, word in ((drop(SCREEN), 'no ' + SCREEN), (drop(BUTTON), 'no ' + BUTTON), (drop('info/layout.info'), 'info/layout.info'),
                             (drop('anim/option_top_btn0_00_BlinkOff.bflan'), 'two looks'), (other(SCREEN, b'selector\0', b'selected\0'), 'six buttons'),
                             (other(BUTTON, b'btn_blink\0', b'btn_blank\0'), 'btn_blink'), (other(BUTTON, b'icon_off_melee\0', b'icon_of_nobody\0'), 'icon_off_melee'),
                             (other(SCREEN, b'mnu_opt_top_video\0', b'mnu_opt_top_light\0'), 'set_btn_04 is not the one named mnu_opt_top_video'),
                             (other(SCREEN, b'mnu_opt_top_button\0', b'mnu_opt_top_melee\0\0'), 'set_btn_03 is not the one'),
                             (other(SCREEN, b'set_btn_02', b'set_btn_22'), 'set_btn_02 is not the one'),
                             (lambda f: f.update({BUTTON: f[BUTTON][:8] + struct.pack('<I', 0x08000000) + f[BUTTON][12:]}), 'one version')):
            with self.subTest(word=word), self.assertRaises(ml.Error) as e:
                ml.add_option_tiles(options(change))
            self.assertIn(word, str(e.exception))
        with self.assertRaises(ml.Error) as e:
            ml.add_option_tiles(options(pictures=[p for p in PICTURES if p[0] != ml.OPTIONS_LIKE]))
        self.assertIn(ml.OPTIONS_LIKE, str(e.exception))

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
        self.assertLessEqual(len(ml.OPTION_NAME), len(WORDS[4]))
        self.assertNotIn(ml.OPTION_NAME, dict(ml.TEXTS + ml.ONLINE_TEXTS + ml.VAULT_TEXTS + ml.OPTIONS_TEXTS))

    def test_display(self):
        """Brightness's tile by its new name, and the help lines under the three that are ours, the game's messages in our words."""
        english = [('mnu_osm_opt_video', 'Display'), ('mnu_opt_top_help_video', 'Change the window, picture and frame rate.'),
                   ('mnu_opt_top_help_button', 'Set up controllers, keys and button actions.'), ('mnu_opt_top_help_online', 'Set your name, online profile and connection.')]
        for region in ('us_en', 'eu_en', None):
            self.assertEqual(msbt.read_xmsbt(mb.text_patch(ml.OPTION_TEXTS, region, False)), english)
        for region in set(mods.REGIONS) - set(mb.LANGUAGE_OF) - {'us_en', 'eu_en'}:   # (no words of ours in that language: the game's own two lines stay)
            self.assertEqual(msbt.read_xmsbt(mb.text_patch(ml.OPTION_TEXTS, region, False)), english[:2])
        for region, language in mb.LANGUAGE_OF.items():
            name, *lines_ = (t for _l, t in msbt.read_xmsbt(mb.text_patch(ml.OPTION_TEXTS, region, False)))
            self.assertEqual(name, mb.catalog(language)['Display'])        # (the launcher's own word for the page: one, on one line, at the size of the game's letters)
            self.assertEqual(len(name.split()), 1)
            self.assertLessEqual(sum(0.55 if ord(c) < 0x2E80 else 1 for c in name) * 76.8, 413, name)
            self.assertEqual(len(lines_), 3)
            self.assertFalse(set(lines_) & {t for _l, t in english})


@unittest.skipUnless(row.shutil.which('luac5.3'), 'luac5.3 is not installed')
class Starts(tmb.StartsCase):
    files_ = None

    def game_files(self):
        row.Scripts.setUpClass()
        if Starts.files_ is None:
            top, other = row.Scripts.compiled
            Starts.files_ = {mb.LAYOUT: onl.arc_with(), tmb.MSG: tmb.GAME_TEXT, ml.SCRIPT: top, ml.OTHER_SCRIPT: other, ml.ONLINE_SCRIPT: onl.compiled(onl.SOURCE),
                             ml.VAULT_LAYOUT: vlt.window(), ml.VAULT_SCRIPT: onl.compiled(vlt.SOURCE), ml.OPTIONS_LAYOUT: options(),
                             SCRIPT: onl.compiled('function main() end')}
        return dict(self.files_)

    def gives(self, arcropolis, path):
        if not arcropolis:
            return self.reads(path)
        f = self.root / 'mods' / mods.MENU_BUTTON / path
        return f.read_bytes() if f.exists() else None

    def assert_options(self, arcropolis, made='tiles', screen=None):
        """What the game gets of the screen: our signs on the tiles, the plate or its own (None), its own script always, and the one line that says it."""
        theirs, got = screen or self.files_[ml.OPTIONS_LAYOUT], self.gives(arcropolis, ml.OPTIONS_LAYOUT)
        if made:
            self.assertEqual(contents(got), contents({'tiles': ml.add_option_tiles, 'plate': ml.add_options}[made](theirs)))
            self.assertEqual((b'osmash_btn_opt2' in got, b'osmash_sign_29^t' in got, b'osmash_btn_options' in got), (made == 'tiles', made == 'tiles', made == 'plate'))
        else:
            self.assertEqual(got, None if arcropolis else theirs)
        if arcropolis:
            patch = self.gives(True, mb.TEXT)
            labels = dict(msbt.read_xmsbt(patch) if patch else ())
            self.assertEqual([n in labels for n in (ml.OPTIONS_NAME, *dict(ml.OPTION_TEXTS))], [made == 'plate'] + [made == 'tiles'] * 4)
        else:
            for text_, there in (('OpenSmash settings', 'plate'), ('Change the window, picture', 'tiles'), ('Set up controllers, keys', 'tiles'), ('Set your name, online', 'tiles')):
                self.assertEqual(text_.encode('utf-16-le') in self.reads(tmb.MSG), made == there, text_)
        said = [line for line in self.said if "the game's Options:" in line]
        self.assertEqual(len(said), 1, self.said)
        self.assertIn({'tiles': "the game's six tiles, of which Controls, Display (the game's Brightness) and Online open OpenSmash's pages (SSBU_MENU_LEVEL=1)",
                       'plate': '"X OpenSmash settings" is made over the right column, at '}.get(made, 'stays as it is (SSBU_MENU_LEVEL: '), said[0])
        return said[0]

    def assert_their_script(self, arcropolis):
        self.assertEqual(self.gives(arcropolis, SCRIPT), None if arcropolis else self.files_[SCRIPT])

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
                self.assert_their_script(arcropolis)
                self.assertEqual(self.others(arcropolis), (True,) * 4)
            for _ in range(2):                  # (as asked; the second: kept as made)
                self.start('apply', True, 'plate')
                self.assertIn("and all six tiles stay the game's (SSBU_MENU_LEVEL: as asked)", self.assert_options(arcropolis, 'plate'))
                self.assert_their_script(arcropolis)
                self.assertEqual(self.others(arcropolis), (True,) * 4)
            self.start('apply', True, '1')
            self.assert_options(arcropolis)
            for level in ('alone', 'text', '0'):
                self.start('apply', True, level)
                self.assertFalse(any("the game's Options" in line for line in self.said))
                for path in (ml.OPTIONS_LAYOUT, SCRIPT):
                    self.assertEqual(self.gives(arcropolis, path), None if arcropolis else self.files_[path])
            self.start('vanilla', False, '1')
            self.assert_nothing_left()

    def test_the_plate_where_the_tiles_cannot_be(self):
        """A layout whose Controls is not where this knows it."""
        screen = options(lambda f: f.update({SCREEN: f[SCREEN].replace(b'mnu_opt_top_button\0', b'mnu_mod_controls\0\0\0')}))
        self.mod('Theme', {ml.OPTIONS_LAYOUT: screen})
        for arcropolis in (False, True):
            if arcropolis:
                self.arcropolis()
            for _ in range(2):
                self.start('apply', True, '1')
                self.assertIn('set_btn_03 is not the one named mnu_opt_top_button', self.assert_options(arcropolis, 'plate', screen))
                self.assertEqual(self.others(arcropolis), (True,) * 4)

    def test_a_mods_own_script(self):
        """It stays, and the tiles are ours all the same: nothing of theirs is in the script."""
        self.mod('Theme', {SCRIPT: b'a script of its own'})
        self.start('apply', True, '1')
        self.assert_options(False)
        self.assertEqual(self.reads(SCRIPT), b'a script of its own')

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
