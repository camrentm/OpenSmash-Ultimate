"""OpenSmash's News and Rooms in the game's side bar and in the main menu's running text (SSBU_MENU_LEVEL=1): tools/menu_level.py add_bar and join_line,
the clear signs (tools/menu_button.py clear_sign, in_colour) and tools/mods.py's use of them. Made-up scripts, layouts and pictures of the
game's formats, no game data; names as long as their place allows (test_menu_row.py LONG).
  - the bar's layout: the letter's button is a copy with our name and a sign seen only while it is picked, the bar has one seen only while it is
    open, both gone when an animation is played backwards; everything else as it was; what is not as known is said;
  - the red mark: a picture of ours where the game's own is, always drawn, which the runtime (gpu_texture.c, compiled) gives clear or red;
  - Rooms: Local Wireless with another name and a picture of ours, nothing else of it changed, the game's picture neither, and no sign;
  - the script, where lua5.3 and luac5.3 are installed: our posts' names are what is shown, whatever the program gives; none: the blank text;
  - the names are left out where the runtime's NEWS tab lies on that line (tools/mods.py news_tab_comes);
  - the names: how many, how long, no letters the game's texts can't have;
  - whole starts on both routes; each of the two alone when the other can't be made, or nothing else can; a mod's own bar and script.
That A is taken only while both signs are drawn: test_menu_level.py test_the_runtime, test_game_pages.py test_the_menus_own_row."""
import os
import shutil
import struct
import subprocess
import sys
import tempfile
import types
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
            self.assertEqual(contents(b.read_bytes()), contents(ml.add_unread(ml.add_bar(ml.add_rooms(self.game)))))

    def test_the_name(self):
        self.assertLessEqual(len(ml.BAR_NAME), len('mnu_pallet_inbox'))
        self.assertIn(ml.BAR_TEXTS[0], ml.TEXTS)   # (the row's own, in every region's language)


class Unread(unittest.TestCase):
    """The red mark on the letter (add_unread)."""
    LETTER, MARK = 'blyt/osmash_btn_letter.bflyt', 'osmash_sign_30^u'

    @classmethod
    def setUpClass(cls):
        def place(files):                       # (the game's mark lies where the readout of the real file has it)
            b = ml.Layout(files[BUTTON])
            struct.pack_into('<10f', b.secs[b.pane('unread')[0]], 44, 38.0, 25.5, 0, 0, 0, 0, 1, 1, 48, 48)
            files[BUTTON] = b.write()
        cls.game = ml.add_bar(bar(place))
        cls.before, cls.after = contents(cls.game), contents(ml.add_unread(cls.game))

    def test_the_pane(self):
        self.assertEqual({n for n in self.after if self.after[n] != self.before.get(n)}, {self.LETTER, mb.TEXTURES})
        now, was = (probe.read_layout(f[self.LETTER], True) for f in (self.after, self.before))
        self.assertEqual([p[2] for p in now['panes'] if p[2] != 'osmash_unread'], [p[2] for p in was['panes']])
        mark, = (p for p in now['panes'] if p[2] == 'osmash_unread')
        self.assertEqual((bool(mark[9]), mark[3:9]), (True, (38.0, 25.5, 48.0, 48.0, 1.0, 1.0)))
        self.assertIn('= ' + self.MARK, mark[10])
        self.assertEqual(next(p for p in now['panes'] if p[2] == 'unread')[9], next(p for p in was['panes'] if p[2] == 'unread')[9])   # (the game's stays hidden)
        b = ml.Layout(self.after[self.LETTER])
        self.assertEqual(b.path('osmash_unread'), ['RootPane', 'btn', 'osmash_unread'])   # (in the button, so that it goes where that goes)
        self.assertFalse(any('osmash_unread' in t for t in now['told'] if t.startswith('group ')))   # (no animation of the game's hides it)
        body = b.materials()[struct.unpack_from('<H', b.secs[b.pane('osmash_unread')[0]], ml.MATERIAL)[0]]
        self.assertEqual(ml.cstr(body, 0), 'osmash_unread')

    def test_the_picture(self):
        data = self.after[mb.TEXTURES]
        fmt, w, h, levels, bh, at, size = mb.textures(data)[self.MARK]
        self.assertEqual((fmt, w, h, levels, size), (mb.BC7_SRGB, 64, 128, 1, 128 * 128 // 2))
        self.assertEqual(mb._level(w // 4 * 16, h // 4, bh)[1], size)
        old, new = mb.textures(self.before[mb.TEXTURES]), mb.textures(data)
        self.assertEqual(list(new), [*old, self.MARK])
        for name, (*form, was, long) in old.items():
            self.assertEqual((list(new[name][:5]), data[new[name][5]:][:long]), (form, self.before[mb.TEXTURES][was:was + long]))
        for i, name in enumerate(new):
            self.assertEqual(game_finds(data, name), i)
        blocks = mb.from_block_linear(data[at:at + size], w // 4 * 16, h // 4, bh)
        self.assertEqual(blocks[:16], mb.sign(30))
        px = mb.bc7_decode(blocks, w, h)

        def seen(x, y):                         # (in the layout's units from the middle)
            i = (int((y / 48 + 0.5) * h) * w + int((x / 48 + 0.5) * w)) * 4
            return px[i:i + 4]
        for x, y in ((0, 0), (9, 0), (0, 9), (-7, -7)):
            r, g, b, a = seen(x, y)
            self.assertTrue(r > 200 and g < 70 and b < 70 and a > 250, (x, y, r, g, b, a))
        for x, y in ((14.5, 0), (0, -14.5)):
            r, g, b, a = seen(x, y)
            self.assertTrue(r < 90 and g < 40 and a > 200, (x, y, r, g, b, a))
        self.assertEqual({seen(x, y)[3] for x, y in ((20, 0), (0, 20), (15, 15), (-23, -23), (23, 23))}, {0})

    def test_the_runtime(self):
        """gpu_texture.c gives the picture red while a post is not read and clear otherwise, and texture_dot says when to read it again."""
        compiler = shutil.which('clang') or shutil.which('cc')
        if not compiler or os.name == 'nt':
            self.skipTest('no C compiler here')
        _fmt, w, h, _levels, bh, at, size = mb.textures(self.after[mb.TEXTURES])[self.MARK]
        source = f"""
#include <assert.h>
#include "gpu_texture.c"
const unsigned char door_sign[16] = {{{', '.join(map(str, mb.SIGN))}}};
u64 gfx_stat_presented;
int main(int argc, char **argv) {{
    static u8 file[{size}], linear[{w // 4 * 16 * (h // 4)}], out[sizeof linear];
    FILE *f = fopen(argv[1], "rb"); (void)argc;
    assert(fread(file, 1, sizeof file, f) == sizeof file && fread(linear, 1, sizeof linear, f) == sizeof linear); fclose(f);
    TextureDesc d = {{0}};
    d.width = {w}; d.height = {h}; d.depth = d.levels = 1; d.block_height = {bh}; d.bytes = 16; d.bw = d.bh = 4;
    const u64 g = (u64)(size_t)file;
    assert(texture_dot(g) == 0);               /* (not known yet) */
    texture_read(&d, g, 0, 0, out);
    assert(texture_dot(g) == 1 && gfx_door_guest[DOOR_DOT] == g && texture_dot(g + 16) == 0);
    for (size_t i = 0; i < sizeof out; i += 16) assert(!memcmp(out + i, linear, 16));   /* (every block the first one: clear) */
    gfx_door_dot = 1;
    assert(texture_dot(g) == 2);
    texture_read(&d, g, 0, 0, out);
    assert(!memcmp(out, linear, sizeof out));
    file[0] ^= 1; texture_read(&d, g, 0, 0, out);
    assert(texture_dot(g) == 0);               /* (another picture lies there now) */
    return 0;
}}"""
        data = self.after[mb.TEXTURES][at:at + size]
        with tempfile.TemporaryDirectory() as d:
            Path(d, 't.c').write_text(source, encoding='utf-8')
            Path(d, 'picture').write_bytes(data + mb.from_block_linear(data, w // 4 * 16, h // 4, bh))
            built = subprocess.run([compiler, '-w', *(a for part in ('macos/include', 'linux/include', '') for a in ('-I', os.path.join(ROOT, 'runtime', part))), '-o', d + '/t', d + '/t.c'], capture_output=True, text=True)
            self.assertEqual(built.returncode, 0, built.stderr)
            ran = subprocess.run([d + '/t', d + '/picture'], capture_output=True, text=True)
        self.assertEqual((ran.returncode, ran.stderr.splitlines()),
                         (0, ["[menu] the side bar's letter: no mark, all news read", "[menu] the side bar's letter: a red mark, news not read yet"]), ran.stderr)

    def test_the_renderers_read_it_again(self):
        """Each keeps the look a texture was read for, wherever it keeps one, and asks before it uses it again."""
        for name in ('gpu_d3d11.c', 'gpu_vk.c', 'macos/gpu_metal.m'):
            text = Path(ROOT, 'runtime', name).read_text(encoding='utf-8')
            self.assertEqual((text.count('t->sample_hash = sh; t->dot = dot;'), text.count('t->sample_hash = sh;')), (2 if 'd3d11' in name else 1,) * 2, name)
            self.assertEqual((text.count('hit->sample_hash == sh) && hit->dot == dot)'), text.count('const u32 dot = texture_dot(g);')), (1, 1), name)
        self.assertIn(f'#define DOOR_DOT {ml.UNREAD_SIGN}\n', Path(ROOT, 'runtime/gpu_texture.h').read_text(encoding='utf-8'))
        self.assertIn('gfx_door_dot = news_unread() != 0;', Path(ROOT, 'runtime/gpu_menu.c').read_text(encoding='utf-8'))

    def test_refused(self):
        for game, word in ((bar(), 'no blyt/osmash_btn_letter'), (ml.add_bar(bar(pictures=[PICTURES[0], ('mark_0_mail_box^s', mb.BC4_UNORM, 128, 128, 2, 3), PICTURES[2]])), 'mark_0_mail_box^s')):
            with self.subTest(word=word), self.assertRaises((ml.Error, mb.Error)) as e:
                ml.add_unread(game)
            self.assertIn(word, str(e.exception))


class Rooms(unittest.TestCase):
    @classmethod
    def setUpClass(cls):
        cls.game = bar()
        cls.before, cls.after = contents(cls.game), contents(ml.add_rooms(cls.game))

    def test_the_name_and_the_picture_alone(self):
        self.assertEqual({n for n in self.after if self.after[n] != self.before.get(n)}, {SCREEN, mb.TEXTURES})
        a, b = (ml.Layout(f[SCREEN]) for f in (self.before, self.after))
        ours, lists = b.pane('set_parts_02')[0], [b.one(k) for k in (b'txl1', b'mat1')]
        self.assertEqual([i for i, (x, y) in enumerate(zip(a.secs, b.secs)) if x != y], sorted([*lists, ours]))
        self.assertEqual(len(a.secs), len(b.secs))
        self.assertEqual((b.names(b'txl1'), b.materials()[:-1]), ([*a.names(b'txl1'), 'osmash_icon_rooms^s'], a.materials()))
        was, now = a.secs[ours], b.secs[ours]
        icon = ml.given_to(now)['set_icn_00']
        self.assertEqual(ml.given_to(now), ml.given_to(was))
        self.assertEqual(struct.unpack_from('<H', now, icon + ml.MATERIAL)[0], len(a.materials()))
        self.assertLessEqual({i for i, (x, y) in enumerate(zip(was, now)) if x != y},   # (the label's own bytes and the material's number)
                             {icon + ml.MATERIAL, icon + ml.MATERIAL + 1, *range(was.index(b'mnu_pallet_local'), was.index(b'mnu_pallet_local') + 16)})
        body, theirs = b.materials()[-1], a.materials()[struct.unpack_from('<H', was, icon + ml.MATERIAL)[0]]
        self.assertEqual((len(body), body[:28], sum(x != y for x, y in zip(body, theirs))), (len(theirs), theirs[:28], 1))   # (its picture's number)
        told = probe.read_layout(self.after[SCREEN], True)['told']
        for name, word in zip(SLOTS, WORDS):
            self.assertIn(f"{name} sets set_txt_title_00: text {'mnu_osm_rooms' if name == 'set_parts_02' else word}", told)
            self.assertIn(f"{name} sets set_icn_00: = {'osmash_icon_rooms^s' if name == 'set_parts_02' else 'mark_0_mail_box^s'}", told)

    def test_the_drawing(self):
        old, new = (mb.textures(f[mb.TEXTURES]) for f in (self.before, self.after))
        self.assertEqual(list(new), [*old, 'osmash_icon_rooms^s'])
        for name, (*form, at, size) in old.items():
            self.assertEqual((list(new[name][:5]), self.after[mb.TEXTURES][new[name][5]:][:size]), (form, self.before[mb.TEXTURES][at:at + size]))
        for i, name in enumerate(new):
            self.assertEqual(game_finds(self.after[mb.TEXTURES], name), i)
        w, h, got = mb.read_picture(self.after[mb.TEXTURES], 'osmash_icon_rooms^s')
        self.assertEqual((w, h), (128, 128))
        self.assertLess(max(abs(p - q) for p, q in zip(got, mb.icon(mb.ROOMS, w, h, ml.ROOMS_ICON))), 40)
        self.assertEqual([got[y * w + x] > 127 for x, y in ((64, 64), (37, 54), (37, 90), (91, 54), (20, 64), (4, 4))], [False, True, True, True, True, False])
        self.assertEqual(mb.sign(0)[:8] in self.after[mb.TEXTURES], mb.sign(0)[:8] in self.before[mb.TEXTURES])   # (no sign: A stays the game's)

    def test_beside_the_letter(self):
        both = contents(ml.add_bar(ml.add_rooms(self.game)))
        told, alone = (probe.read_layout(f[SCREEN], True) for f in (both, contents(ml.add_bar(self.game))))
        self.assertIn('set_parts_02 sets set_txt_title_00: text mnu_osm_rooms', told['told'])
        self.assertIn('set_parts_03 sets set_txt_title_00: text mnu_osm_news', told['told'])
        self.assertEqual([p[:9] for p in told['panes']], [p[:9] for p in alone['panes']])

    def test_refused(self):
        for a, b, word in ((b'mnu_pallet_local\0', b'mnu_pallet_other\0', 'is not Local Wireless'), (b'set_parts_02', b'set_parts_22', 'no pane set_parts_02'),
                           (b'set_icn_00\0', b'set_ico_00\0', 'is not given the picture set_icn_00')):
            with self.subTest(word=word), self.assertRaises(ml.Error) as e:
                ml.add_rooms(bar(lambda f: f.update({SCREEN: f[SCREEN].replace(a, b)})))
            self.assertIn(word, str(e.exception))
        with self.assertRaises(ml.Error) as e:
            ml.add_rooms(bar(pictures=PICTURES[:1]))
        self.assertIn('mark_0_mail_box^s', str(e.exception))

    def test_the_words(self):
        self.assertLessEqual(len(ml.ROOMS_NAME), len('mnu_pallet_local'))
        got = {region: msbt.read_xmsbt(mb.text_patch(ml.ROOMS_TEXTS, region, False))[0][1] for region in ('us_en', *mb.LANGUAGE_OF)}
        self.assertEqual(got, {'us_en': 'Rooms', 'jp_ja': 'ルーム', 'us_fr': 'Salons', 'eu_fr': 'Salons', 'us_es': 'Salas', 'eu_es': 'Salas', 'eu_de': 'Räume',
                               'kr_ko': '방', 'zh_cn': '房间'})

    def test_the_title_over_its_screens(self):
        """Every title with the bar's words for Local Wireless, also with a reading over them or on two lines, and nothing else that has them."""
        english = {'mnu_pallet_local': 'Local\nWireless', 'mnu_header_a': 'Local Wireless', 'mnu_header_b': 'Create a Room', 'mnu_other': 'Local Wireless', 'mnu_header_c': ''}
        japanese = {'mnu_pallet_local': '無線', 'mnu_header_a': 'x', 'mnu_header_b': 'y', 'mnu_header_d': '\x0e\x00\x00\x04むせ無\x0f\x00\x00線'}
        self.assertEqual(ml.rooms_titles([english]), (('mnu_header_a', 'Rooms'),))
        self.assertEqual(ml.rooms_titles([japanese, english]), (('mnu_header_a', 'Rooms'), ('mnu_header_d', 'Rooms')))
        for texts in ([], [{}], [{'mnu_pallet_local': '', 'mnu_header_a': ''}], [{'mnu_pallet_local': 'Local Wireless', 'mnu_header_a': 'Local'}]):
            with self.assertRaises(ml.Error) as e:
                ml.rooms_titles(texts)
        self.assertIn('mnu_pallet_local', str(e.exception))


class Tab(unittest.TestCase):
    def test_where_the_news_tab_comes(self):
        for system, env, comes in (('nt', {}, True), ('posix', {}, False), ('nt', {'SSBU_NEWS': '0'}, False), ('nt', {'SSBU_NEWS': '1'}, True),
                                   ('nt', {'SSBU_INPUT': '5:A'}, False), ('nt', {'SSBU_SEQ': 'A 5'}, False), ('nt', {'SSBU_BENCH': 'mario'}, False),
                                   ('nt', {'SSBU_INPUT': '', 'SSBU_SEQ': ' '}, True)):
            with self.subTest(system=system, env=env), mock.patch.object(mods, 'os', types.SimpleNamespace(environ={}, name=system)):
                self.assertEqual(mods.news_tab_comes(env), comes)

    def test_the_runtime_knows_the_same(self):
        news = Path(mods.__file__).parent.parent.joinpath('runtime/gpu_news.c').read_text(encoding='utf-8')
        start = news[news.index('void news_start(void) {'):]
        start = start[:start.index('CreateThread')]
        for word in ('getenv("SSBU_NEWS")', '!strcmp(off, "0")', 'getenv("SSBU_INPUT")', 'bench_on()', 'input_seq_on()'):
            self.assertIn(word, start)


class Names(unittest.TestCase):
    def test_the_posts(self):
        self.assertEqual(ml.line_texts([]), ())
        self.assertEqual(ml.line_texts(['One', '', ' \x0e ', 'Two', 'Three', 'Four']), (('mnu_osm_line_1', 'One'), ('mnu_osm_line_2', 'Two'), ('mnu_osm_line_3', 'Three')))
        (_label, long), = ml.line_texts(['word ' * 40])
        self.assertTrue(long.startswith('word word ') and long.endswith('...') and len(long) <= ml.LINE_LETTERS, long)
        (_label, odd), = ml.line_texts(['A\x0e\x01b\n\U0001F600 c\x9f <&> é ス'])   # (a command's begin, emoji)
        self.assertEqual(odd, 'A b c <&> é ス')
        self.assertEqual(msbt.read_xmsbt(mb.text_patch((('mnu_osm_line_1', odd),), 'us_fr', False)), [('mnu_osm_line_1', odd)])

    def test_the_file(self):
        with tempfile.TemporaryDirectory() as d:
            tree = mods.Tree(d)
            self.assertEqual(mods.our_news(tree), [])
            Path(d, 'build/work/news').mkdir(parents=True)
            Path(d, 'build/work/news/news.txt').write_text('id\ta\ntitle\tNew\\nnames \\\\n\ntext\ttitle\tno\nid\tb\ntext\tx\nid\tc\ntitle\tOld\ntext\ty\n', encoding='utf-8')
            self.assertEqual(mods.our_news(tree), ['New names \\n', 'Old'])


# ---- the running text's script, run --------------------------------------------------------------------------------------------
SOURCE = """
local t = {}
t.initialize = function(self)
  self.layout_root = LayoutRootList.main_menu
  self.layout_view = self.layout_root:get_root_view():get_parts('set_parts_text_scroll')
  self.main_pane = self.layout_view:get_pane('set_txt_main')
  self.main_pane:clear_text_string()
  self.data = actor:get_information_data()
  if #self.data == 0 then self.data = {'mnu_top_notices_space', 'mnu_top_notices_connect_net_latest_info', 'mnu_top_notices_smashbros'} end
end
t.finalize = function(self) end
t.update = function(self)
  while true do
    for _, label in ipairs(self.data) do self.main_pane:set_text_message(label) coroutine.yield() end
    coroutine.yield()
  end
end
t.co_update = coroutine.create(function() t.update(t) end)
return t
"""
FLOW = """
local shown = {}
local pane = {set_text_message = function(_, l) shown[#shown + 1] = l end, clear_text_string = function() end}
local view = {get_pane = function() return pane end}
LayoutRootList = {main_menu = {get_root_view = function() return {get_parts = function() return view end} end}}
actor = {get_information_data = function() return arg[2] == 'news' and {'theirs'} or {} end}
local layer = dofile(arg[1])
layer:initialize()
for _ = 1, tonumber(arg[3]) do assert(coroutine.resume(layer.co_update)) end
print(table.concat(shown, ' '))
"""


@unittest.skipUnless(row.shutil.which('lua5.3') and row.shutil.which('luac5.3'), 'lua5.3 is not installed')
class Line(unittest.TestCase):
    @classmethod
    def setUpClass(cls):
        cls.game = onl.compiled(SOURCE)

    def shown(self, data, mode='', frames=8):
        with tempfile.TemporaryDirectory() as d:
            Path(d, 'a.lc').write_bytes(data)
            Path(d, 'flow.lua').write_text(FLOW)
            done = subprocess.run(['lua5.3', 'flow.lua', 'a.lc', mode, str(frames)], cwd=d, capture_output=True, text=True, timeout=20)
            self.assertEqual(done.returncode, 0, done.stderr)
            return done.stdout.split()

    def test_ours_whatever_the_program_gives(self):
        texts = ml.line_texts(['One', 'Two', 'Three'])
        ours = ['mnu_top_notices_space', 'mnu_osm_line_1', 'mnu_osm_line_2', 'mnu_osm_line_3']
        self.assertEqual(self.shown(self.game)[:3], ['mnu_top_notices_space', 'mnu_top_notices_connect_net_latest_info', 'mnu_top_notices_smashbros'])
        for mode in ('', 'news'):
            self.assertEqual(self.shown(ml.join_line(self.game, texts), mode), ours + ours[:3])
            self.assertEqual(set(self.shown(ml.join_line(self.game), mode)), {'mnu_top_notices_space'})

    def test_the_players_script_is_all_there(self):
        main, joined = ml.read_script(self.game), ml.join_line(self.game, ml.line_texts(['One']))
        body = bytearray(self.game[main.at:])
        body[main.upvalues_at - main.at] = 0
        self.assertIn(bytes(body), joined)
        with tempfile.TemporaryDirectory() as d:
            Path(d, 'main_menu_information.lc').write_bytes(self.game)
            ml.main(['join', os.path.join(d, 'main_menu_information.lc'), os.path.join(d, 'b.lc'), '--line', 'One'])
            self.assertEqual(Path(d, 'b.lc').read_bytes(), joined)
            subprocess.run(['luac5.3', '-p', '-l', os.path.join(d, 'b.lc')], check=True, stdout=subprocess.DEVNULL)

    def test_refused(self):
        for source, word in ((SOURCE.replace('latest_info', 'other_info'), 'latest_info'), (SOURCE.replace('self.data', 'self.texts'), 'does not name data'),
                             (SOURCE.replace('ipairs(self.data)', 'ipairs(self.texts)'), 'not kept as this knows')):
            with self.subTest(word=word), self.assertRaises(ml.Error) as e:
                ml.join_line(onl.compiled(source))
            self.assertIn(word, str(e.exception))


@unittest.skipUnless(row.shutil.which('luac5.3'), 'luac5.3 is not installed')
class Starts(tmb.StartsCase):
    files_ = None

    def setUp(self):
        super().setUp()
        tab = mock.patch.object(mods, 'news_tab_comes', return_value=False)   # (the names are for where it does not come; Windows has it)
        self.tab = tab.start()
        self.addCleanup(tab.stop)

    def game_files(self):
        row.Scripts.setUpClass()
        if Starts.files_ is None:
            top, other = row.Scripts.compiled
            Starts.files_ = {mb.LAYOUT: onl.arc_with(), tmb.MSG: tmb.GAME_TEXT, ml.SCRIPT: top, ml.OTHER_SCRIPT: other, ml.ONLINE_SCRIPT: onl.compiled(onl.SOURCE),
                             ml.VAULT_LAYOUT: vlt.window(), ml.VAULT_SCRIPT: onl.compiled(vlt.SOURCE), ml.OPTIONS_LAYOUT: opt.options(),
                             ml.BAR_LAYOUT: bar(), ml.LINE_SCRIPT: onl.compiled(SOURCE)}
        return dict(self.files_)

    def news(self, *titles):
        self.put('build/work/news/news.txt', ''.join(f'id\tp{i}\ntitle\t{t}\ntext\tx\n' for i, t in enumerate(titles)).encode())

    def gives(self, arcropolis, path):
        if not arcropolis:
            return self.reads(path)
        f = self.root / 'mods' / mods.MENU_BUTTON / path
        return f.read_bytes() if f.exists() else None

    def one_line(self, begin):
        said = [t for t in self.said if t.startswith(begin)]
        self.assertEqual(len(said), 1, self.said)
        return said[0]

    def assert_two(self, arcropolis, bar_=True, line=True, titles=(), screen=None, script=None, rooms=None):
        """What the game gets of the bar and of the running text, and the one line of each that says it."""
        theirs, game, texts = screen or self.files_[ml.BAR_LAYOUT], script or self.files_[ml.LINE_SCRIPT], ml.line_texts(titles)
        got = self.gives(arcropolis, ml.BAR_LAYOUT)
        rooms = bar_ if rooms is None else rooms
        want = ml.add_rooms(theirs) if rooms else theirs
        self.assertEqual(got, ml.add_unread(ml.add_bar(want)) if bar_ else want if rooms else None if arcropolis else theirs)
        self.assertEqual(self.gives(arcropolis, ml.LINE_SCRIPT), ml.join_line(game, texts) if line else None if arcropolis else game)
        if arcropolis:
            patch = self.gives(True, mb.TEXT)
            labels = dict(msbt.read_xmsbt(patch) if patch else ())
            self.assertEqual({k: v for k, v in labels.items() if k.startswith('mnu_osm_line')}, dict(texts) if line else {})
            if bar_:
                self.assertEqual(labels['mnu_osm_news'], 'News')
            self.assertEqual(labels.get('mnu_osm_rooms'), 'Rooms' if rooms else None)
        else:
            got = msbt.Msbt(self.reads(tmb.MSG))
            self.assertEqual({k: got.text(k) for k in got.labels if k.startswith('mnu_osm_line')}, dict(texts) if line else {})
        a, b = self.one_line('the side bar: the letter'), self.one_line("the main menu's running text:")
        self.assertIn('the letter is OpenSmash\'s "News"' if bar_ else "stays the game's inbox (SSBU_MENU_LEVEL: ", a)
        self.assertIn(("the names of our newest posts (%d)" % len(texts) if texts else 'empty, as') if line else "the game's own (SSBU_MENU_LEVEL: ", b)
        self.assertIn('is "Rooms", with a picture of our own' if rooms else 'stays as it is (SSBU_MENU_LEVEL: ', self.one_line('the side bar: Local Wireless'))
        return a, b

    def others(self, arcropolis):
        return tuple(self.gives(arcropolis, p) not in (None, self.files_[p]) for p in (mb.LAYOUT, ml.OTHER_SCRIPT, ml.ONLINE_SCRIPT, ml.VAULT_LAYOUT, ml.OPTIONS_LAYOUT))

    def test_both_on_both_routes(self):
        for arcropolis in (False, True):
            if arcropolis:
                self.arcropolis()
            (self.root / 'build/work/news/news.txt').unlink(missing_ok=True)
            self.start('vanilla', True, '1')
            self.assert_two(arcropolis)
            self.news('A new version', 'Older news')
            for command in ('vanilla', 'apply', 'apply'):   # (the third: kept as made, and told again)
                self.start(command, True, '1')
                self.assert_two(arcropolis, titles=('A new version', 'Older news'))
                self.assertEqual(self.others(arcropolis), (True,) * 5)
            self.news('A newer one', 'A new version')       # (made again with it)
            self.start('apply', True, 'plate')
            self.assert_two(arcropolis, titles=('A newer one', 'A new version'))
            for level in ('alone', '0'):
                self.start('apply', True, level)
                self.assertFalse(any('the side bar:' in t or 'running text' in t for t in self.said))
                for path in (ml.BAR_LAYOUT, ml.LINE_SCRIPT):
                    self.assertEqual(self.gives(arcropolis, path), None if arcropolis else self.files_[path])
            self.start('vanilla', False, '1')
            self.assert_nothing_left()

    def test_without_the_red_mark(self):
        """The mark alone can't be made: the letter is ours all the same, and it is said, also of files kept as they were made."""
        with mock.patch.object(ml, 'add_unread', side_effect=ml.Error('made up')):
            self.start('vanilla', True, '1')
        for _ in range(2):
            self.assertEqual(self.reads(ml.BAR_LAYOUT), ml.add_bar(ml.add_rooms(self.files_[ml.BAR_LAYOUT])))
            self.assertIn('the letter is OpenSmash\'s "News"', self.one_line('the side bar: the letter'))
            self.assertIn('no red mark for news not read yet (made up)', self.one_line("OpenSmash's button in the side bar:"))
            self.start('apply', True, '1')

    def test_no_names_under_the_news_tab(self):
        """Where the runtime shows its NEWS tab the line is left empty, on both routes, and made again when that changes."""
        self.news('A new version')
        for arcropolis in (False, True):
            if arcropolis:
                self.arcropolis()
            for tab in (True, False, True):
                self.tab.return_value = tab
                for _ in range(2):                          # (the second: kept as made, and told again)
                    self.start('apply', True, '1')
                    said = self.one_line("the main menu's running text:")
                    self.assertIn('empty, as our NEWS tab lies there' if tab else 'the names of our newest posts (1)', said)
                    texts = () if tab else ml.line_texts(['A new version'])
                    self.assertEqual(self.gives(arcropolis, ml.LINE_SCRIPT), ml.join_line(self.files_[ml.LINE_SCRIPT], texts))

    def test_the_title_of_the_room_screen(self):
        """It says Rooms where the bar does, on both routes and in files kept as they were made; without such a title that is told."""
        texts = tmb.a_msbt([('mnu_pallet_local', 'Local Wireless'), ('mnu_header_x', 'Local Wireless'), ('mnu_header_y', 'Rooms List')])
        for texts_, there in ((texts, True), (tmb.GAME_TEXT, False)):
            self.game_cfg = tmb.game_image(self.root / 'dump' / 'modules', dict(self.files_) | {tmb.MSG: texts_})
            (self.root / 'dump/modules/romfs.cfg').write_bytes(self.game_cfg)
            for arcropolis in (False, True):
                nro = self.root / 'skyline/plugins/libarcropolis.nro'
                self.arcropolis() if arcropolis else nro.unlink(missing_ok=True)
                for keep in (True, True, False):    # (SSBU_MENU_KEEP says nothing here)
                    self.start('apply', True, '1', keep)
                    got = dict(msbt.read_xmsbt(self.gives(True, mb.TEXT))) if arcropolis else {k: msbt.Msbt(self.reads(tmb.MSG)).text(k) for k in msbt.Msbt(self.reads(tmb.MSG)).labels}
                    self.assertEqual(got.get('mnu_header_x'), 'Rooms' if there else None)
                    self.assertEqual(got.get('mnu_header_y'), 'Rooms List' if there and not arcropolis else None)
                    self.assertIn('with "Rooms" at its top too' if there else 'still says Local Wireless at its top (no title', self.one_line('the side bar: Local Wireless'))
            nro.unlink()
            self.start('apply', True, 'alone')
            self.assertEqual(self.reads(tmb.MSG), msbt.patch_bytes(texts_, mb.text_patch(ml.TEXTS)))

    def test_each_without_the_other(self):
        self.news('A post')
        odd = bar(lambda f: f.pop(BUTTON))
        no_rooms = bar(lambda f: f.update({SCREEN: f[SCREEN].replace(b'mnu_pallet_local\0', b'mnu_pallet_other\0')}))
        for files, bar_, line in (({ml.BAR_LAYOUT: odd}, False, True), ({ml.BAR_LAYOUT: no_rooms}, True, True),
                                   ({ml.LINE_SCRIPT: b'a script of its own'}, True, False)):
            row.shutil.rmtree(self.root / 'mods' / 'Theme', ignore_errors=True)
            self.mod('Theme', files)
            for arcropolis in (False, True):
                nro = self.root / 'skyline/plugins/libarcropolis.nro'
                self.arcropolis() if arcropolis else nro.unlink(missing_ok=True)
                for _ in range(2):
                    self.start('apply', True, '1')
                    said = self.assert_two(arcropolis, bar_, line, ('A post',), files.get(ml.BAR_LAYOUT), files.get(ml.LINE_SCRIPT), files.get(ml.BAR_LAYOUT) is not no_rooms)
                    if files.get(ml.BAR_LAYOUT) is no_rooms:
                        self.assertIn('set_parts_02 is not Local Wireless', self.one_line('the side bar: Local Wireless'))
                    else:
                        self.assertIn('no ' + BUTTON if line else 'Theme has a script of its own there', said[line is False])
                    self.assertEqual(self.others(arcropolis), (True,) * 5)

    def test_without_all_the_others(self):
        self.news('A post')
        self.mod('Theme', {mb.LAYOUT: b'no layout', ml.VAULT_LAYOUT: b'none', ml.OPTIONS_LAYOUT: b'none either'})
        for _ in range(2):
            self.start('apply', True, '1')
            self.assert_two(False, titles=('A post',))
            self.assertEqual(self.reads(ml.VAULT_LAYOUT), b'none')
        self.mod('Theme', {ml.BAR_LAYOUT: b'nor this', ml.LINE_SCRIPT: b'nor that'})
        self.start('apply', True, '1')
        self.assertEqual(self.reads(tmb.MSG), tmb.GAME_TEXT)
        self.assertIn("the game's inbox", self.one_line('the side bar: the letter'))
        self.assertIn("stays as it is", self.one_line('the side bar: Local Wireless'))
        self.assertIn("the game's own", self.one_line("the main menu's running text:"))

    def test_a_game_without_them(self):
        real, script = mods.menu_layout, mods.menu_script

        def no_script(tree, on, table, path):
            if path == ml.LINE_SCRIPT:
                raise ml.Error('the game has no such script here')
            return script(tree, on, table, path)
        with mock.patch.object(mods, 'menu_layout', lambda *a: (None, None) if a[-1] == ml.BAR_LAYOUT else real(*a)), mock.patch.object(mods, 'menu_script', no_script):
            self.start('apply', True, '1')
        said = self.assert_two(False, False, False)
        self.assertIn('no such bar', said[0])
        self.assertIn('no such script', said[1])
        self.assertEqual(self.others(False), (True,) * 5)

    def test_a_mods_own_bar(self):
        screen = bar(lambda f: f.update({'more.txt': b'a mod of its own'}))
        self.mod('Theme', {ml.BAR_LAYOUT: screen})
        for arcropolis in (False, True):
            if arcropolis:
                self.arcropolis()
            self.start('apply', True, '1')
            self.assert_two(arcropolis, screen=screen)


if __name__ == '__main__':
    unittest.main()
