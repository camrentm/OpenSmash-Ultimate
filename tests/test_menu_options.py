"""OpenSmash's shortcut in the game's Options screen (SSBU_MENU_LEVEL=1): tools/menu_level.py add_options, its picture (tools/menu_button.py
key_sign) and tools/mods.py's use of them. Made-up layouts and pictures of the game's formats, no game data; names as long as their place
allows (test_menu_row.py LONG).
  - the layout: one plate more, a wider copy of the game's help sign with our text and the X; every pane, picture and animation of the
    game's as it was, and the plate in no group; what is missing or not as known is said;
  - where it lies: over the right column, clear of the picked button's frame;
  - the X: its sign in a clear corner, the disc light, the letter dark;
  - the words of each region;
  - whole starts on both routes: with the row and the two buttons, each alone when the others can't be made, a mod's own screen.
That X is taken only while the sign is drawn: test_menu_level.py test_the_runtime, test_game_pages.py test_the_menus_own_row."""
import os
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
GREY = (90, 90, 90, 255)


def uses(name, layout, at, size=(148.0, 148.0), words=None):
    """A part; words: it is given a text with that label."""
    own = text('set_txt_off_melee', 0, words) if words else b''
    table = b'set_txt_off_melee'.ljust(24, b'\0') + struct.pack('<4B3I', 1, 0, 0, 0, 0x54 + 12 + 0x28 + len(ml.padded(layout)), 0, 0) if words else b''
    return sized(pane(b'prt1', name, struct.pack('<Iff', bool(words), 1, 1) + table + ml.padded(layout) + own, at=(*at, 0)), *size)


def screen_files(floats=0.0):
    files, info = {}, []

    def add(name, body, anims=(), listed=()):
        files[f'blyt/{name}.bflyt'] = body
        files.update({f'anim/{name}_{a}.bflan': data for a, data in anims})
        info.extend([name + '.bflyt' * (name == 'option_top'), *(a for a, _d in anims), *listed, ''])
    add('option_top', bflyt('option_top', lines(b'txl1', ['com_white16^s']), lines(b'fnl1', ['menu_font']), materials([('bg', 0), (LONG[28], None)]),
                            pane(b'pan1', 'RootPane', at=(0, 0, 0)), IN, uses('bg', 'com_lct_bg_stripe_03', (-5.0, 1.0)), pane(b'pan1', 'anim_Rs_Ls_00', at=(0, 0, 0)), IN,
                            *(uses(n, 'option_top_btn0_00', at, (700.0, 220.0), f'mnu_opt_{n}') for n, at in zip(BUTTONS, PLACES)),
                            uses('btn_cursor', 'com_csr_lct0_01', (7.0, 9.0)), OUT, pane(b'pan1', LONG[24]), OUT,
                            group('RootGroup', []), group('selector', ['btn_cursor', *BUTTONS]), group('inout', ['anim_Rs_Ls_00']), group(LONG[34], [LONG[24]])),
        [(a, bflan(a, ['inout'], [('anim_Rs_Ls_00', [tag(b'FLPA', [target(0, 2, 0.0)])])])) for a in ('in', 'out')])
    add('com_lct_bg_stripe_03', bflyt('com_lct_bg_stripe_03', pane(b'pan1', 'RootPane')))
    add('option_top_btn0_00', bflyt('option_top_btn0_00', lines(b'txl1', ['com_white16^s', 'option_top_icon_00^s']), lines(b'fnl1', ['menu_font']),
                                    materials([coloured('pic_hl', 0, bytes(4), WHITE, floats), coloured('icon_off_melee', 1, GREY, ORANGE, floats), coloured('set_txt', None, bytes(4), WHITE, floats)]),
                                    pane(b'pan1', 'RootPane'), IN, sized(pane(b'bnd1', 'cur_rect'), 724.0, 250.0), hidden(pic('icon_off_melee', 1)), text('set_txt_off_melee', 2, 'x'), OUT,
                                    group('btn_blink', ['icon_off_melee'])),
        [('BlinkOn', bflan('BlinkOn', ['btn_blink'], [('icon_off_melee', [tag(b'FLMC', [target(0, 2, 9.0)])])]))])
    letters = [bytearray(text(n, k, label)) for n, k, label in (('set_txt_icon', 1, 'mnu_top_howto_play_guide'), ('set_txt_help', 2, 'mnu_top_howto_play'))]
    for sec, size in zip(letters, ((28.8, 43.2), (25.6, 38.4))):
        struct.pack_into('<2f', sec, 0x70, *size)
    bg = bytearray(sized(pane(b'wnd1', 'bg', bytes(0x40), at=(1.0, 0, 0), scale=0.85), 268.0, 52.0))
    add('com_btn_keyhelp_04', bflyt('com_btn_keyhelp_04', lines(b'txl1', ['com_btn_keyhelp_04_cnr1_00_l^s', 'com_btn_keyhelp_04_cnr1_00_r^s']), lines(b'fnl1', ['menu_font']),
                                    materials([('bgLT', 0), ('set_txt_icon', None), ('set_txt_help', None), ('bgRT', 1)]), pane(b'pan1', 'RootPane'), IN, bytes(bg),
                                    bytes(letters[0]), DATA, sized(bytes(letters[1]), 130.0, 48.0), DATA, OUT, group('RootGroup', [])),
        listed=['OnOff'])                       # (listed, and no such file: as the game's own is)
    files['info/layout.info'] = '\0'.join(info).encode() + b'\0' * 5
    return files


ORANGE = (255, 90, 0, 255)
PICTURES = [('com_white16^s', mb.BC4_UNORM, 16, 16, 1, 0), (ml.OPTIONS_LIKE, mb.BC5_UNORM, 48, 192, 1, 3), ('option_top_icon_00^s', mb.BC4_UNORM, 136, 136, 1, 3),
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


class Layout(unittest.TestCase):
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
            ml.main(['options', str(a), str(b)])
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


@unittest.skipUnless(row.shutil.which('luac5.3'), 'luac5.3 is not installed')
class Starts(tmb.StartsCase):
    files_ = None

    def game_files(self):
        row.Scripts.setUpClass()
        if Starts.files_ is None:
            top, other = row.Scripts.compiled
            Starts.files_ = {mb.LAYOUT: onl.arc_with(), tmb.MSG: tmb.GAME_TEXT, ml.SCRIPT: top, ml.OTHER_SCRIPT: other, ml.ONLINE_SCRIPT: onl.compiled(onl.SOURCE),
                             ml.VAULT_LAYOUT: vlt.window(), ml.VAULT_SCRIPT: onl.compiled(vlt.SOURCE), ml.OPTIONS_LAYOUT: options()}
        return dict(self.files_)

    def gives(self, arcropolis, path):
        if not arcropolis:
            return self.reads(path)
        f = self.root / 'mods' / mods.MENU_BUTTON / path
        return f.read_bytes() if f.exists() else None

    def assert_options(self, arcropolis, made=True, screen=None):
        """What the game gets of the screen, and the one line that says it."""
        theirs, got = screen or self.files_[ml.OPTIONS_LAYOUT], self.gives(arcropolis, ml.OPTIONS_LAYOUT)
        if made:
            self.assertEqual(contents(got), contents(ml.add_options(theirs)))
        else:
            self.assertEqual(got, None if arcropolis else theirs)
        if arcropolis:
            patch = self.gives(True, mb.TEXT)
            self.assertEqual(ml.OPTIONS_NAME in dict(msbt.read_xmsbt(patch) if patch else ()), made)
        else:
            self.assertEqual('OpenSmash settings'.encode('utf-16-le') in self.reads(tmb.MSG), made)
        said = [line for line in self.said if "the game's Options:" in line]
        self.assertEqual(len(said), 1, self.said)
        self.assertIn('"X OpenSmash settings" is made over the right column, at ' if made else 'stays as it is (SSBU_MENU_LEVEL: ', said[0])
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
            for level in ('alone', 'text', '0'):
                self.start('apply', True, level)
                self.assertFalse(any("the game's Options" in line for line in self.said))
                self.assertEqual(self.gives(arcropolis, ml.OPTIONS_LAYOUT), None if arcropolis else self.files_[ml.OPTIONS_LAYOUT])
            self.start('vanilla', False, '1')
            self.assert_nothing_left()

    def test_the_others_without_it(self):
        """A mod's screen this does not know, and a game without one."""
        screen = options(lambda f: f.pop(HELP))
        self.mod('Theme', {ml.OPTIONS_LAYOUT: screen})
        for _ in range(2):
            self.start('apply', True, '1')
            self.assertIn('com_btn_keyhelp_04', self.assert_options(False, False, screen))
            self.assertEqual(self.others(False), (True,) * 4)
        row.shutil.rmtree(self.root / 'mods' / 'Theme')
        real = mods.menu_layout
        with mock.patch.object(mods, 'menu_layout', lambda *a: (None, None) if a[-1] == ml.OPTIONS_LAYOUT else real(*a)):
            self.start('apply', True, '1')
            self.assertIn('no such screen', self.assert_options(False, False))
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
        self.assertEqual(sum("the game's Options: no shortcut" in line for line in self.said), 1, self.said)


if __name__ == '__main__':
    unittest.main()
