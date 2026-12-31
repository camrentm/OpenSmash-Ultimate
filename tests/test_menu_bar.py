"""OpenSmash's News in the game's side bar (SSBU_MENU_LEVEL=1): tools/menu_level.py add_bar, the clear signs (tools/menu_button.py clear_sign, in_colour) and tools/mods.py's use of them. Made-up scripts, layouts and pictures of the
game's formats, no game data; names as long as their place allows (test_menu_row.py LONG).
  - the bar's layout: the letter's button is a copy with our name and a sign seen only while it is picked, the bar has one seen only while it is
    open, both gone when an animation is played backwards; everything else as it was; what is not as known is said;
  - whole starts on both routes; alone when nothing else can be made, and the others without it; a mod's own bar.
That A is taken only while both signs are drawn: test_menu_level.py test_the_runtime, test_game_pages.py test_the_menus_own_row."""
import os
import struct
import sys
import tempfile
import unittest
from pathlib import Path

ROOT = os.path.dirname(os.path.dirname(os.path.abspath(__file__)))
sys.path.insert(0, os.path.join(ROOT, 'tools'))
sys.path.insert(0, os.path.join(ROOT, 'tools', 'dev'))
import main_menu_probe as probe  # noqa: E402
import menu_button as mb  # noqa: E402
import menu_level as ml  # noqa: E402
import mods  # noqa: E402
import test_menu_button as tmb  # noqa: E402
import test_menu_online as onl  # noqa: E402
import test_menu_options as opt  # noqa: E402
import test_menu_row as row  # noqa: E402
import test_menu_vault as vlt  # noqa: E402
from test_css_layout import tag, target  # noqa: E402
from test_menu_row import IN, LONG, OUT, bflan, bflyt, coloured, contents, game_finds, group, lines, materials, pane, pic, text  # noqa: E402

SCREEN, BUTTON = 'blyt/pallet_menu.bflyt', 'blyt/pallet_menu_btn0_00.bflyt'
SLOTS = [f'set_parts_0{k}' for k in range(6)]
WORDS = [f'mnu_pallet_{n}' for n in ('top', 'spirits', 'local', 'inbox', 'option', 'help')]
ANIMS = ('Decide', 'Disable', 'OnOff', 'SelectOff', 'SelectOn', 'unread_off', 'unread_on')
CLEAR = bytes(4)
WHITE = b'\xff' * 4


def slot(name, label, layout='pallet_menu_btn0_00'):
    """A part given an icon and a text, as each of the bar's six is."""
    own = [('set_icn_00', pic('set_icn_00', 1)), ('set_txt_title_00', text('set_txt_title_00', 1, label))]
    first, table = 0x60 + 0x28 * len(own) + len(ml.padded(layout)), b''
    for n, sec in own:
        table += n.encode().ljust(24, b'\0') + struct.pack('<4B3I', 1, 0, 0, 0, first, 0, 0)
        first += len(sec)
    return pane(b'prt1', name, struct.pack('<Iff', len(own), 1, 1) + table + ml.padded(layout) + b''.join(sec for _n, sec in own), at=(127.0, 0, 0))


def bar_files(floats=0.0):
    files, info = {}, []

    def add(name, body, anims=()):
        files[f'blyt/{name}.bflyt'] = body
        files.update({f'anim/{name}_{a}.bflan': data for a, data in anims})
        info.extend([name + '.bflyt' * (name == 'pallet_menu'), *(a for a, _d in anims), ''])

    def moves(name, who):
        return [(who, [tag(b'FLPA', [target(0, 2, 0.0)])])]
    add('pallet_menu', bflyt('pallet_menu', lines(b'txl1', ['com_white16^s', 'mark_0_mail_box^s']), lines(b'fnl1', ['menu_font']),
                             materials([coloured('pic_00', 0, CLEAR, WHITE, floats), coloured('set_icn_00', 1, CLEAR, WHITE, floats), (LONG[28], None)]),
                             pane(b'pan1', 'RootPane', at=(0, 0, 0)), IN, pic('pic_00', 0), pane(b'pan1', 'anim_R_00'), IN, pane(b'pan1', 'all_anim'), IN,
                             *map(slot, SLOTS, WORDS), pane(b'pan1', LONG[24]), OUT, text('set_txt_key', 2, 'mnu_pallet_open_guide'), OUT, OUT,
                             group('RootGroup', []), group('all_onoff', ['pic_00', 'all_anim', 'set_txt_key', LONG[24]]), group('selector_0', SLOTS), group(LONG[34], ['anim_R_00'])),
        [(a, bflan(a, ['all_onoff'] if a.startswith('plt') else ['all'], moves(a, 'all_anim'))) for a in ('in', 'out', 'plt_off', 'plt_on')])
    add('pallet_menu_btn0_00', bflyt('pallet_menu_btn0_00', lines(b'txl1', ['com_white16^s']), lines(b'fnl1', ['menu_font']),
                                     materials([coloured('set_icn_00', 0, CLEAR, WHITE, floats), (LONG[28], None)]),
                                     pane(b'pan1', 'RootPane'), IN, pane(b'pan1', 'btn'), IN, pic('sel_csr', 0), pane(b'pan1', 'disable_alpha'), IN, pic('set_icn_00', 0),
                                     text('set_txt_title_00', 1, 'x'), OUT, pane(b'pan1', 'unread'), IN, text('txt_count', 1, 'mnu_pallet_inbox_unread_n'), OUT, OUT, OUT,
                                     group('btn_grp', ['btn']), group('btn_select_grp', ['sel_csr', 'set_icn_00', 'set_txt_title_00']), group('badge', ['unread'])),
        [(a, bflan(a, ['btn_select_grp'] if a.startswith('Select') else ['btn_grp'], moves(a, 'sel_csr' if a.startswith('Select') else 'btn'))) for a in ANIMS])
    files['info/layout.info'] = '\0'.join(info).encode() + b'\0' * 5
    return files


PICTURES = [('com_white16^s', mb.BC4_UNORM, 16, 16, 1, 0), ('mark_0_mail_box^s', mb.BC4_UNORM, 128, 128, 1, 3), ('pallet_menu_bg_00^s', mb.BC4_UNORM, 64, 64, 1, 3)]


def bar(change=None, pictures=None, floats=0.0):
    files = bar_files(floats)
    if change:
        change(files)
    return row.menu_arc(files, pictures or PICTURES)


class Bar(unittest.TestCase):
    @classmethod
    def setUpClass(cls):
        cls.game = bar()
        cls.before, cls.after = contents(cls.game), contents(ml.add_bar(cls.game))

    def told(self, files, name):
        return probe.read_layout(files[f'blyt/{name}.bflyt'], True)

    def test_the_games_own_stay(self):
        self.assertEqual({n for n in self.before if self.after[n] != self.before[n]},
                         {SCREEN, 'info/layout.info', mb.TEXTURES, 'anim/pallet_menu_plt_on.bflan', 'anim/pallet_menu_plt_off.bflan'})
        self.assertEqual({n for n in self.after if n not in self.before}, {'blyt/osmash_btn_letter.bflyt'} | {f'anim/osmash_btn_letter_{a}.bflan' for a in ANIMS})
        a, b = (ml.Layout(f[SCREEN]) for f in (self.before, self.after))
        changed, ours = {b'grp1', b'txl1', b'mat1'}, (b.pane('osmash_open')[0], b.pane('set_parts_03')[0])
        self.assertEqual([s for i, s in enumerate(b.secs) if i not in ours and bytes(s[:4]) not in changed],
                         [s for i, s in enumerate(a.secs) if i != a.pane('set_parts_03')[0] and bytes(s[:4]) not in changed])
        self.assertEqual((b.names(b'txl1')[:2], b.materials()[:3]), (a.names(b'txl1'), a.materials()))
        old, new = (mb.textures(f[mb.TEXTURES]) for f in (self.before, self.after))
        self.assertEqual(list(new), [*old, 'osmash_sign_22^u', 'osmash_sign_23^u'])
        for name, (*form, at, size) in old.items():
            self.assertEqual((list(new[name][:5]), self.after[mb.TEXTURES][new[name][5]:][:size]), (form, self.before[mb.TEXTURES][at:at + size]))
        for i, name in enumerate(new):
            self.assertEqual(game_finds(self.after[mb.TEXTURES], name), i)

    def test_the_signs_pictures(self):
        data = self.after[mb.TEXTURES]
        for number in (22, 23):
            fmt, w, h, levels, _bh, at, size = mb.textures(data)[f'osmash_sign_{number}^u']
            self.assertEqual((fmt, w, h, levels, size), (mb.BC7_SRGB, 16, 16, 1, 512))
            got = mb.from_block_linear(data[at:at + size], 64, 4, 0)
            self.assertEqual(got, mb.sign(number) + mb.SIGN * 15)
            self.assertEqual(set(mb.bc7_decode(got, w, h)[3::4]), {0})     # (clear all over)
            entry = data.index(b'BRTI', struct.unpack_from('<q', data, struct.unpack_from('<q', data, 0x28)[0] + 8 * (number - 19))[0])
            self.assertEqual(data[entry + 0x58:entry + 0x5C], bytes((2, 3, 4, 5)))   # (its alpha is its own)
        with self.assertRaises(mb.Error):       # (a larger one's bytes would not do)
            mb.clear_sign(data, 'mark_0_mail_box^s', 22)
        with self.assertRaises(mb.Error):
            mb.in_colour(data, ['nobody^u'])

    def test_the_bar(self):
        told, was = self.told(self.after, 'pallet_menu'), self.told(self.before, 'pallet_menu')
        for name, word in zip(SLOTS, WORDS):
            self.assertIn(f"{name} sets set_txt_title_00: text {'mnu_osm_news' if name == 'set_parts_03' else word}", told['told'])
        uses = {p[2]: p[10] for p in told['panes']}
        self.assertEqual(['osmash_btn_letter' in uses[n] for n in SLOTS], [n == 'set_parts_03' for n in SLOTS])
        self.assertEqual([p[2] for p in told['panes'] if p[2] != 'osmash_open'], [p[2] for p in was['panes']])
        mark, = (p for p in told['panes'] if p[2] == 'osmash_open')
        self.assertEqual((bool(mark[9]), mark[3:9]), (False, (0.0, 0.0, 16.0, 16.0, 1.0, 1.0)))
        self.assertIn('= osmash_sign_23^u', mark[10])
        self.assertEqual(ml.Layout(self.after[SCREEN]).path('osmash_open'), ['RootPane', 'anim_R_00', 'osmash_open'])
        self.assertTrue(any(t.startswith('group all_onoff:') and 'osmash_open' in t for t in told['told']))
        self.assertIn('group selector_0: ' + ' '.join(SLOTS), told['told'])   # (the six the program picks from)

    def test_the_letter(self):
        now, was = self.told(self.after, 'osmash_btn_letter'), self.told(self.before, 'pallet_menu_btn0_00')
        self.assertEqual([p[2] for p in now['panes'] if p[2] != 'osmash_sign'], [p[2] for p in was['panes']])
        self.assertEqual({p[2] for p in now['panes'] if not p[9]}, {'osmash_sign', 'unread'})
        self.assertTrue(any(t.startswith('group btn_select_grp:') and 'osmash_sign' in t for t in now['told']))
        self.assertIn('= osmash_sign_22^u', next(p for p in now['panes'] if p[2] == 'osmash_sign')[10])

    def test_the_signs_colours(self):
        """Drawn as they are, however the layout keeps its colours."""
        for floats in (0.0, 1.0, 255.0):
            after = contents(ml.add_bar(bar(floats=floats)))
            for path, name in ((SCREEN, 'osmash_open'), ('blyt/osmash_btn_letter.bflyt', 'osmash_sign')):
                b = ml.Layout(after[path])
                sec = b.secs[b.pane(name)[0]]
                body = b.materials()[struct.unpack_from('<H', sec, ml.MATERIAL)[0]]
                self.assertEqual(ml.cstr(body, 0), name)
                self.assertEqual(b.names(b'txl1')[struct.unpack_from('<H', body, ml.picture_place(body, 9))[0]], f"osmash_sign_{22 if name == 'osmash_sign' else 23}^u")

    def test_seen_only_while_picked_and_while_open(self):
        for ours, theirs, name, shows, hides, others in (('osmash_btn_letter', 'pallet_menu_btn0_00', 'osmash_sign', 'SelectOn', 'SelectOff', ANIMS),
                                                         ('pallet_menu', 'pallet_menu', 'osmash_open', 'plt_on', 'plt_off', ('in', 'out', 'plt_on', 'plt_off'))):
            for a in others:
                got, was = self.after[f'anim/{ours}_{a}.bflan'], self.before[f'anim/{theirs}_{a}.bflan']
                if a not in (shows, hides):
                    self.assertEqual(got, was)
                    continue
                keys, groups, _p = probe.animation_keys(got)
                self.assertEqual(groups, probe.animation_keys(was)[1])
                self.assertEqual([k for k in keys if k[0] != name], probe.animation_keys(was)[0])
                self.assertEqual([k for k in keys if k[0] == name], [(name, 'VI', 0, [(0.0, 0), (1.0, 1)] if a == shows else [(0.0, 0)])])   # (backwards it ends unseen)

    def test_the_list(self):
        was, now = (f['info/layout.info'].split(b'\0') for f in (self.before, self.after))
        at = now.index(b'osmash_btn_letter')
        self.assertEqual(now[at:at + len(ANIMS) + 2], [b'osmash_btn_letter', *(a.encode() for a in ANIMS), b''])
        del now[at:at + len(ANIMS) + 2]
        self.assertEqual(now, was)

    def test_refused(self):
        def drop(name):
            return lambda f: f.pop(name)

        def other(name, a, b):
            return lambda f: f.update({name: f[name].replace(a, b)})
        for change, word in ((drop(SCREEN), 'no ' + SCREEN), (drop(BUTTON), 'no ' + BUTTON), (drop('info/layout.info'), 'info/layout.info'),
                             (drop('anim/pallet_menu_btn0_00_SelectOff.bflan'), 'animations that open it'), (drop('anim/pallet_menu_plt_on.bflan'), 'animations that open it'),
                             (other(SCREEN, b'mnu_pallet_inbox\0', b'mnu_pallet_other\0'), 'is not the inbox'), (other(SCREEN, b'set_parts_03', b'set_parts_33'), 'no pane set_parts_03'),
                             (other(SCREEN, b'pic_00\0', b'pic_09\0'), 'no pane pic_00'), (other(SCREEN, b'all_onoff\0', b'all_other\0'), 'not in the groups all_onoff'),
                             (other(BUTTON, b'unread\0', b'uncut\0\0'), 'no pane unread'), (other(BUTTON, b'btn_select_grp', b'btn_selfie_grp'), 'not in the groups btn_select_grp')):
            with self.subTest(word=word), self.assertRaises(ml.Error) as e:
                ml.add_bar(bar(change))
            self.assertIn(word, str(e.exception))
        with self.assertRaises(ml.Error) as e:
            ml.add_bar(bar(pictures=PICTURES[1:]))
        self.assertIn('com_white16^s', str(e.exception))

    def test_command(self):
        with tempfile.TemporaryDirectory() as d:
            a, b = Path(d, 'layout.arc'), Path(d, 'out.arc')
            a.write_bytes(self.game)
            ml.main(['bar', str(a), str(b)])
            self.assertEqual(contents(b.read_bytes()), self.after)

    def test_the_name(self):
        self.assertLessEqual(len(ml.BAR_NAME), len('mnu_pallet_inbox'))
        self.assertIn(ml.BAR_TEXTS[0], ml.TEXTS)   # (the row's own, in every region's language)


@unittest.skipUnless(row.shutil.which('luac5.3'), 'luac5.3 is not installed')
class Starts(tmb.StartsCase):
    files_ = None

    def game_files(self):
        row.Scripts.setUpClass()
        if Starts.files_ is None:
            top, other = row.Scripts.compiled
            Starts.files_ = {mb.LAYOUT: onl.arc_with(), tmb.MSG: tmb.GAME_TEXT, ml.SCRIPT: top, ml.OTHER_SCRIPT: other, ml.ONLINE_SCRIPT: onl.compiled(onl.SOURCE),
                             ml.VAULT_LAYOUT: vlt.window(), ml.VAULT_SCRIPT: onl.compiled(vlt.SOURCE), ml.OPTIONS_LAYOUT: opt.options(),
                             ml.OPTIONS_SCRIPT: onl.compiled(opt.SOURCE), ml.BAR_LAYOUT: bar()}
        return dict(self.files_)

    def gives(self, arcropolis, path):
        if not arcropolis:
            return self.reads(path)
        f = self.root / 'mods' / mods.MENU_BUTTON / path
        return f.read_bytes() if f.exists() else None

    def one_line(self, begin):
        said = [t for t in self.said if t.startswith(begin)]
        self.assertEqual(len(said), 1, self.said)
        return said[0]

    def assert_bar(self, arcropolis, made=True, screen=None):
        """What the game gets of the bar, and the one line that says it."""
        theirs, got = screen or self.files_[ml.BAR_LAYOUT], self.gives(arcropolis, ml.BAR_LAYOUT)
        self.assertEqual(got, ml.add_bar(theirs) if made else None if arcropolis else theirs)
        said = self.one_line('the side bar:')
        self.assertIn('the letter is OpenSmash\'s "News"' if made else "stays the game's inbox (SSBU_MENU_LEVEL: ", said)
        return said

    def others(self, arcropolis):
        return tuple(self.gives(arcropolis, p) not in (None, self.files_[p]) for p in (mb.LAYOUT, ml.OTHER_SCRIPT, ml.ONLINE_SCRIPT, ml.VAULT_LAYOUT, ml.OPTIONS_LAYOUT))

    def test_on_both_routes(self):
        for arcropolis in (False, True):
            if arcropolis:
                self.arcropolis()
            for command, level in (('vanilla', '1'), ('apply', '1'), ('apply', '1'), ('apply', 'plate')):
                self.start(command, True, level)
                self.assert_bar(arcropolis)
                self.assertEqual(self.others(arcropolis), (True,) * 5)
            self.start('apply', True, 'alone')
            self.assertEqual(self.gives(arcropolis, ml.BAR_LAYOUT), None if arcropolis else self.files_[ml.BAR_LAYOUT])
            self.start('vanilla', False, '1')
            self.assert_nothing_left()

    def test_alone(self):
        """The others without it, and it without the others; a mod's own bar."""
        odd, own = bar(lambda f: f.pop(BUTTON)), bar(lambda f: f.update({'more.txt': b'a mod of its own'}))
        self.mod('Theme', {ml.BAR_LAYOUT: odd})
        self.start('apply', True, '1')
        self.assertIn('no ' + BUTTON, self.assert_bar(False, False, odd))
        self.assertEqual(self.others(False), (True,) * 5)
        self.mod('Theme', {ml.BAR_LAYOUT: own, mb.LAYOUT: b'no layout', ml.VAULT_LAYOUT: b'none', ml.OPTIONS_LAYOUT: b'none either'})
        self.start('apply', True, '1')
        self.assert_bar(False, screen=own)


if __name__ == '__main__':
    unittest.main()
