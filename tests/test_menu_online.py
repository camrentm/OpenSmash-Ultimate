"""OpenSmash's button in the game's Online > Smash (SSBU_MENU_LEVEL=1): tools/menu_level.py add_online and join_online, its
picture (tools/menu_button.py strip) and tools/mods.py's use of them. Made-up scripts, layouts and pictures of the game's formats,
no game data; names as long as their place allows (test_menu_row.py LONG).
  - the layout: a copy of the event's button with our label and icons, in the same place and group, in the colours of the screen's
    other buttons (the event's where they can't be had, and said so), its picture, cut as the game's own is, and its animation; every pane, picture and animation of the game's as it was; what is missing or not as known is said;
  - the script, where lua5.3 and luac5.3 are installed: the game's own buttons and calls as they were, ours one more entry; hidden
    and not to be picked while the game has an event on; nothing changed over a layout without our button;
  - the preview where the game's has no edge to be read: flat, its sign in a clear corner;
  - the words of each region;
  - whole starts on both routes: with the row, and each of the two alone when the other can't be made."""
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
import test_menu_row as row  # noqa: E402
from test_css_layout import content, tag, target  # noqa: E402
from test_main_menu_probe import run  # noqa: E402
from test_menu_row import BROWN, DATA, IN, LONG, OUT, WHITE, bflan, bflyt, coloured, contents, game_finds, group, lines, materials, pane, part, pic, shows, text, window, with_colours  # noqa: E402

EVENT = ml.EVENT_BUTTON
ANIMS = ('BlinkOff', 'BlinkOn', 'Decide', 'Disable', 'OnOff', 'SelectOff', 'SelectOn', 'event_off', 'event_on', 'hide', 'show')
SCREEN = (('set_parts_btn_00', 'online_top_btn3_03'), ('set_parts_btn_01', 'online_top_btn3_04'), ('set_parts_btn_02', 'online_top_btn3_05'),
          ('set_parts_btn_03', EVENT))
PREVIEWS = {'anyone': 'anyone', 'room': 'buddy', 'parallel': 'wait', 'convention': 'convention'}
LABEL = 'mnu_onl_mel_top_event_convention'
RED, TAN, PINK, CLEAR = (40, 3, 0, 255), (190, 135, 97, 255), (240, 130, 120, 255), (0, 0, 0, 0)


def colours_of(name, tag_name, first, values):
    """What an animation does to the colours of a pane (its four corners) or of a material (its black)."""
    return name, [tag(tag_name, [target(first + k, 2, float(v)) for k, v in enumerate(values)])]


def looks(ground, picked, more=()):
    """What BlinkOff and BlinkOn do to a button: its ground flat, or its shading seen; its icons and texts."""
    out = {}
    for anim, colour, black in (('BlinkOff', ground, 255), ('BlinkOn', picked, 0)):
        on = anim == 'BlinkOn'
        out[anim] = [(n, [tag(b'FLVC', [target(16, 2, 255.0 * (on == n.endswith('on')))])]) for n in ('icon_on', 'icon_off', 'txt_off', 'txt_on')]
        out[anim][2:2] = [colours_of('base', b'FLVC', 0, colour * 4)]
        out[anim] += [colours_of('baseLT', b'FLMC', 0, (black,) * 3), *more]
    return out


THEIR_LOOKS = looks(BROWN, (255, 90, 1, 255))


def online_files():
    """What test_menu_row's made-up menu lacks: the Online > Smash screen, its event button and its preview."""
    files, info = {}, ['online_melee', '']   # (the screen has no animations of its own)

    def add(name, body, anims):
        files[f'blyt/{name}.bflyt'] = body
        files.update({f'anim/{name}_{a}.bflan': data for a, data in anims})
        info.extend([name, *(a for a, _d in anims), ''])
    files['blyt/online_melee.bflyt'] = bflyt('online_melee', pane(b'pan1', 'RootPane'), IN, *(part(n, lay) for n, lay in SCREEN), pane(b'pan1', LONG[24]), OUT,
                                             group('RootGroup', []), group('selector_0', [n for n, _l in SCREEN]), group(LONG[34], [LONG[24]]))
    # (Battle Arenas: brown; it keeps its materials' colours as fractions, the event's as bytes)
    like = ml.ONLINE_LIKE
    add(like, bflyt(like, lines(b'txl1', [f'{like}_cnr3_l^u', f'{like}_icon_off^s']), lines(b'fnl1', ['menu_font']),
                    materials([coloured('baseLT', 0, WHITE, WHITE, 1.0), coloured('icon_off', 1, CLEAR, TAN, 1.0), coloured('txt_off', None, CLEAR, TAN, 1.0)]),
                    pane(b'pan1', 'RootPane'), IN, window('base', 0, [BROWN] * 4, [0]), row.sheet('icon_off', 1, [WHITE] * 4), with_colours(text('txt_off', 2, 'mnu_onl_mel_top_room'), WHITE, WHITE), OUT),
        [(a, bflan(a, ['blink_grp'], [(LONG[28][::-1], []), *THEIR_LOOKS[a]])) for a in ('BlinkOff', 'BlinkOn')])
    mats = [('base_icon', 0), coloured('icon_off', 1, CLEAR, PINK), ('icon_on', 2), ('txt_on', None), coloured('txt_off', None, CLEAR, PINK), ('txt_event_status', None), (LONG[28], None),
            coloured('baseC', 3, CLEAR, WHITE), coloured('baseLT', 3, CLEAR, WHITE)]
    event_looks = looks(RED, (255, 4, 1, 255), [('base_icon', [])])
    add(EVENT, bflyt(EVENT, lines(b'txl1', [f'{EVENT}_{n}' for n in ('base_icon^s', 'icon_off^s', 'icon_on^t', 'cnr3_c^t')]), lines(b'fnl1', ['menu_font']), materials(mats),
                     pane(b'pan1', 'RootPane'), IN, pane(b'pan1', 'btn_visible'), IN, window('base', 7, [RED] * 4, [8]), pic('base_icon', 0), row.sheet('icon_off', 1, [WHITE] * 4), pic('icon_on', 2),
                     text('txt_on', 3, LABEL), DATA, with_colours(text('txt_off', 4, LABEL), WHITE, PINK), pane(b'pan1', 'event'), IN, text('txt_event_status', 5, LABEL + '_in_session'), OUT, OUT,
                     pane(b'bnd1', 'hit_00'), pane(b'pan1', LONG[24]), OUT, group('RootGroup', []), group('visible_grp', ['btn_visible']), group(LONG[34], [LONG[24]])),
        [(a, bflan(a, ['visible_grp'], [('btn_visible', [tag(b'FLVC', [target(16, 2, 255.0 * (a == 'show'))])]), *event_looks.get(a, ()), (LONG[28], [])])) for a in ANIMS])
    add('online_melee_preview', bflyt('online_melee_preview', lines(b'txl1', ['online_top_preview_anyone^u']), materials([('preview', 0)]), pane(b'pan1', 'RootPane'), IN,
                                      pic('preview', 0), OUT, group('select', ['preview'])),
        [(f'select_{a}', bflan(f'select_{a}', ['select'], [('preview', [shows(0)])], [f'online_top_preview_{p}^u'])) for a, p in PREVIEWS.items()])
    return files, info


def files_with(change=None):
    files = row.menu_files()
    more, info = online_files()
    files.update(more)
    files['info/layout.info'] += '\0'.join(info).encode() + b'\0'
    if change:
        change(files)
    return files


def pictures_with():
    return row.menu_pictures() + [(f'{EVENT}_base_icon^s', mb.BC4_UNORM, 32, 24, 1, 0), (f'{EVENT}_icon_off^s', mb.BC4_UNORM, 32, 24, 1, 0),
                                  (f'{EVENT}_icon_on^t', mb.BC5_UNORM, 32, 24, 1, 0)] + [(f'online_top_preview_{p}^u', mb.BC7_SRGB, 126, 38, 1, 1) for p in PREVIEWS.values()]


def arc_with(change=None, pictures=None):
    return row.menu_arc(files_with(change), pictures or pictures_with())


class Layout(unittest.TestCase):
    @classmethod
    def setUpClass(cls):
        cls.game, cls.said = arc_with(), []
        cls.before, cls.after = contents(cls.game), contents(ml.add_online(cls.game, cls.said.append))

    def told(self, files, name):
        return probe.read_layout(files[f'blyt/{name}.bflyt'], True)

    def test_the_games_own_stay(self):
        self.assertEqual({n for n in self.before if self.after[n] != self.before[n]}, {'blyt/online_melee.bflyt', 'info/layout.info', mb.TEXTURES})
        self.assertEqual({n for n in self.after if n not in self.before},
                         {'blyt/osmash_btn_online.bflyt', 'anim/online_melee_preview_select_osmash.bflan', *(f'anim/osmash_btn_online_{a}.bflan' for a in ANIMS)})
        old, new = (mb.textures(f[mb.TEXTURES]) for f in (self.before, self.after))
        self.assertEqual(list(new), list(old) + ['osmash_icon_online_off^s', 'osmash_icon_online_on^t', ml.ONLINE_PICTURE])
        for name, (*form, at, size) in old.items():
            self.assertEqual((list(new[name][:5]), self.after[mb.TEXTURES][new[name][5]:][:size]), (form, self.before[mb.TEXTURES][at:at + size]))
        for i, name in enumerate(new):
            self.assertEqual(game_finds(self.after[mb.TEXTURES], name), i)

    def test_the_screen(self):
        a, b = (ml.Layout(f['blyt/online_melee.bflyt']) for f in (self.before, self.after))
        at = b.pane(ml.ONLINE_PANE)[0]
        theirs, ours = bytearray(b.secs[at - 1]), b.secs[at]
        self.assertEqual(ml.pane_name(theirs), 'set_parts_btn_03')
        self.assertEqual(ours[36:0x60], theirs[36:0x60])            # (its place, turn, size)
        self.assertEqual((ours[8:12], ours[10]), (theirs[8:12], 255))   # (as visible as the game's own: no animation shows it but its own)
        self.assertEqual(ml.cstr(ours, 0x60), 'osmash_btn_online')
        rest = [s for i, s in enumerate(b.secs) if i != at]
        groups = [i for i, s in enumerate(rest) if s[:4] == b'grp1' and b'selector_0' in s]
        self.assertEqual([s for i, s in enumerate(rest) if i not in groups], [s for i, s in enumerate(a.secs) if i not in groups])
        self.assertIn(f'group selector_0: {" ".join(n for n, _l in SCREEN)} {ml.ONLINE_PANE}', self.told(self.after, 'online_melee')['told'])

    def test_the_button(self):
        was, now = self.told(self.before, EVENT), self.told(self.after, 'osmash_btn_online')
        self.assertEqual([p[:9] for p in now['panes']], [p[:9] for p in was['panes']])
        panes = {p[2]: p for p in now['panes']}
        self.assertEqual({n for n, p in panes.items() if not p[9]}, {'event', 'base_icon'})
        self.assertEqual([panes[n][10] for n in ('icon_off', 'icon_on')], ['= osmash_icon_online_off^s', '= osmash_icon_online_on^t'])
        for line in ('txt_on text mnu_osm_private_room', 'txt_off text mnu_osm_private_room', f'group {LONG[34]}: {LONG[24]}'):
            self.assertIn(line, now['told'])
        self.assertIn(LONG[28].encode(), [bytes(m[:28]) for m in ml.Layout(self.after['blyt/osmash_btn_online.bflyt']).materials()])
        for a in ANIMS:
            if not a.startswith('Blink'):
                self.assertEqual(self.after[f'anim/osmash_btn_online_{a}.bflan'], self.before[f'anim/{EVENT}_{a}.bflan'])
        self.assertEqual(self.said, [])

    def test_the_brown_of_the_others(self):
        """Picked and not: the ground, the icon and the text have the colours of the button beside, by themselves and by what the two
        animations do, which do all else as they did. The colours are kept in our materials' own form."""
        ours, theirs = (ml.Layout(self.after[f'blyt/{n}.bflyt']) for n in ('osmash_btn_online', ml.ONLINE_LIKE))
        for name in ('base', 'icon_off', 'txt_off'):
            got = []
            for lay in (ours, theirs):
                sec = lay.secs[lay.pane(name)[0]]
                corners = [bytes(sec[p:p + 4]) for p in ml.coloured_by(sec)[0]]
                bodies = ml.materials_of(lay, sec)
                self.assertEqual(len({bytes(m[:28]) for m in bodies}), 2 if name == 'base' and lay is ours else 1)
                got.append((corners, {tuple(tuple(round(v * 255) for v in struct.unpack_from('<3f', m, p)) if size == 16 else tuple(m[p:p + 3])
                                            for p in ml.material_colours(m, lay.version)[0]) for m in bodies for size in (ml.material_colours(m, lay.version)[1],)}))
            self.assertEqual(got[0], got[1], name)
        for a, change in THEIR_LOOKS.items():
            was, now = (ml.anim_every(self.after[f'anim/{n}_{a}.bflan']) for n in (EVENT, 'osmash_btn_online'))
            taken = [n for n, _c in change]
            self.assertEqual([c for n, c in now if n in taken], [content(*c) for c in change])
            self.assertEqual([(n, c) for n, c in now if n not in taken], [(n, c) for n, c in was if n not in taken])
            self.assertEqual(sorted(n for n, _c in now), sorted(n for n, _c in was))
            groups = [probe.animation_keys(self.after[f'anim/{n}_{a}.bflan'])[1] for n in (EVENT, 'osmash_btn_online')]
            self.assertEqual(*groups)

    def test_what_is_less_is_told(self):
        """The button is made all the same: in the event's colours, all of them, or with a preview of straight edges."""
        def other(name, a, b):
            return lambda f: f.update({name: f[name].replace(a, b)})
        like, plain = f'blyt/{ml.ONLINE_LIKE}.bflyt', [p for p in pictures_with() if p[0] != ml.ONLINE_SEEN]
        for change, word in ((lambda f: f.pop(like), "keeps the event's red"), (other(like, b'wnd1', b'pic1'), "keeps the event's red"), (lambda f: f.update({n: b.replace(b'baseLT', b'baseXX') for n, b in f.items() if ml.ONLINE_LIKE in n}), "keeps the event's red"),
                             (lambda f: f.pop(f'anim/{ml.ONLINE_LIKE}_BlinkOn.bflan'), "keeps the event's red")):
            said = []
            files = files_with(change)
            after = contents(ml.add_online(row.menu_arc(files, pictures_with()), said.append))
            self.assertEqual([word in t for t in said], [True], said)
            for a in ANIMS:
                self.assertEqual(after[f'anim/osmash_btn_online_{a}.bflan'], files[f'anim/{EVENT}_{a}.bflan'])
            self.assertEqual(ml.Layout(after['blyt/osmash_btn_online.bflyt']).materials(), ml.Layout(files[f'blyt/{EVENT}.bflyt']).materials())
        said = []
        after = contents(ml.add_online(arc_with(pictures=plain), said.append))
        self.assertEqual(['straight edges' in t and ml.ONLINE_SEEN in t for t in said], [True], said)
        fmt, w, h, _levels, bh, at, size = mb.textures(after[mb.TEXTURES])[ml.ONLINE_PICTURE]
        got = mb.from_block_linear(after[mb.TEXTURES][at:at + size], (w + 3) // 4 * 16, (h + 3) // 4, bh)
        self.assertEqual(got, mb.sign(18) + mb.bc7_encode(mb.strip(w, h), w, h)[16:])

    def test_the_picture(self):
        keys, groups, _p = probe.animation_keys(self.after['anim/online_melee_preview_select_osmash.bflan'])
        self.assertEqual(([k[3] for k in keys], groups[0]), ([[(0.0, ml.ONLINE_PICTURE)]], 'select'))
        self.assertIn(b'select_osmash\0', self.after['anim/online_melee_preview_select_osmash.bflan'])
        fmt, w, h, _levels, bh, at, size = mb.textures(self.after[mb.TEXTURES])[ml.ONLINE_PICTURE]
        self.assertEqual((fmt, w, h), (mb.BC7_SRGB, 126, 38))
        got = mb.from_block_linear(self.after[mb.TEXTURES][at:at + size], (w + 3) // 4 * 16, (h + 3) // 4, bh)
        self.assertEqual(got[:16], mb.sign(18))
        alpha = mb.outline(self.before[mb.TEXTURES], ml.ONLINE_SEEN)[2]
        self.assertEqual(got[16:], mb.bc7_encode(mb.cut(w, h, alpha), w, h)[16:])
        seen = mb.bc7_decode(got, w, h)[3::4]   # (where the game's is clear so is ours, and where solid, solid)
        self.assertTrue(all(abs(a - b) < 3 for i, (a, b) in enumerate(zip(seen, alpha))))
        self.assertEqual((seen[0], seen[8 * w], seen[(h - 1) * w + 4], seen[w - 1]), (0, 0, 254, 254))   # (mode 6 with an even low bit)

    def test_the_strip(self):
        w, h = 1006, 290                        # (the size the game's have)
        got = mb.strip(w, h)

        def alpha(x, y):
            return got[(y * w + x) * 4 + 3]
        self.assertEqual({alpha(x, y) for x in range(4) for y in range(4)}, {0})   # (the sign's block, which is clear, is all outside)
        self.assertEqual([alpha(0, h - 1), alpha(w - 1, 0), alpha(w - 1, h - 1), alpha(0, h // 2), alpha(mb.CORNER, 0)], [0, 255, 255, 255, 255])
        colours = {bytes(got[i:i + 3]) for i in range(0, len(got), 4)}
        self.assertLessEqual({bytes(mb.WHITE), bytes(mb.RED), bytes(mb.GROUND)}, colours)

    def test_the_list(self):
        was, now = (f['info/layout.info'].split(b'\0') for f in (self.before, self.after))
        at = now.index(b'osmash_btn_online')
        self.assertEqual(now[at - 1:at + len(ANIMS) + 2], [b'', b'osmash_btn_online', *(a.encode() for a in ANIMS), b''])
        del now[at:at + len(ANIMS) + 2]
        at = now.index(b'select_osmash')
        self.assertEqual(now[at - 5:at + 2], [b'online_melee_preview', *(f'select_{a}'.encode() for a in PREVIEWS), b'select_osmash', b''])
        del now[at]
        self.assertEqual(now, was)

    def test_with_the_row_in_either_order(self):
        """Neither step touches what the other makes."""
        both = contents(ml.add_online(ml.add_row(self.game)))
        alone = contents(ml.add_row(self.game))
        for name, body in alone.items():
            if name not in ('info/layout.info', mb.TEXTURES, 'blyt/online_melee.bflyt'):
                self.assertEqual(both[name], body, name)
        for name in set(self.after) - set(self.before) | {'blyt/online_melee.bflyt'}:
            self.assertEqual(both[name], self.after[name], name)
        found = mb.textures(both[mb.TEXTURES])
        self.assertEqual(len(found), len(pictures_with()) + 24 + 3)
        signs = {both[mb.TEXTURES][f[5]:f[5] + 16] for n, f in found.items() if n.startswith('osmash_preview')}
        self.assertLessEqual({mb.sign(n) for n in (*range(10, 17), 18)}, signs)
        self.assertEqual(set(contents(ml.add_row(ml.add_online(self.game)))), set(both))

    def test_refused(self):
        def drop(name):
            return lambda f: f.pop(name)

        def other(name, a, b):
            return lambda f: f.update({name: f[name].replace(a, b)})
        event, info = f'blyt/{EVENT}.bflyt', 'info/layout.info'
        for change, word in ((drop('blyt/online_melee.bflyt'), 'no blyt/online_melee'), (drop(event), EVENT), (drop(f'anim/{EVENT}_hide.bflan'), 'show and hide'),
                             (drop('anim/online_melee_preview_select_convention.bflan'), 'select_convention'), (drop(info), info),
                             (other('blyt/online_melee.bflyt', EVENT.encode(), b'mod_online_top_btn3_6'), 'does not use the layout'),
                             (other('blyt/online_melee.bflyt', b'set_parts_btn_03', b'set_parts_btn_33'), 'set_parts_btn_03'),
                             (lambda f: f.update({'blyt/online_melee.bflyt': ungrouped()}), 'no group of buttons'),
                             (other(event, b'_icon_off', b'_ikon_off'), 'two icons'), (other(event, b'txt_off\0', b'txt_oof\0'), 'txt_off'),
                             (other(event, b'base_icon\0', b'base_ikon\0'), 'base_icon'),
                             (other(event, LABEL.encode(), b'mnu_short\0'.ljust(len(LABEL), b'\0')), 'no room for the name'),
                             (other(info, b'online_melee_preview\0', b'online_melee_proview\0'), 'does not list')):
            with self.subTest(word=word), self.assertRaises(ml.Error) as e:
                ml.add_online(arc_with(change))
            self.assertIn(word, str(e.exception))
        with self.assertRaises(ml.Error) as e:
            ml.add_online(arc_with(pictures=[p for p in pictures_with() if p[0] != ml.EVENT_PICTURE]))
        self.assertIn(ml.EVENT_PICTURE, str(e.exception))

    def test_the_probe_tells_it(self):
        with tempfile.TemporaryDirectory() as d:
            Path(d, 'layout.arc').write_bytes(self.game)
            _code, full = run(os.path.join(d, 'layout.arc'), '--full')
        self.assertIn('    . coloured base_icon icon_on: ', full)
        self.assertIn('    . coloured base: corners 280300ff 280300ff 280300ff 280300ff, material 2 colours 00000000 ffffffff\n', full)
        self.assertIn('    . base VC0 0:60\n', full)
        self.assertIn('    . baseLT MC0 0:255\n', full)
        self.assertIn(', letters 0x0\n', full)
        self.assertIn('    . btn_visible VC16 0:0\n', full)
        self.assertIn('    . btn_visible VC16 0:255\n', full)

    def test_command(self):
        with tempfile.TemporaryDirectory() as d:
            a, b = Path(d, 'layout.arc'), Path(d, 'out.arc')
            a.write_bytes(self.game)
            ml.main(['online', str(a), str(b)])
            self.assertEqual(contents(b.read_bytes()), self.after)


def ungrouped():
    return bflyt('online_melee', pane(b'pan1', 'RootPane'), IN, *(part(n, lay) for n, lay in SCREEN), OUT, group('RootGroup', []))


class Words(unittest.TestCase):
    def test_every_region(self):
        english = dict(msbt.read_xmsbt(mb.text_patch(ml.ONLINE_TEXTS)))
        self.assertEqual((english['mnu_osm_private_room'], english['mnu_osm_help_online']), ('Private room', 'Host or join a private room.'))
        for region, language in mb.LANGUAGE_OF.items():
            with open(os.path.join(ROOT, 'locales', language + '.json'), encoding='utf-8') as f:
                catalog = json.load(f)['messages']
            got = dict(msbt.read_xmsbt(mb.text_patch(ml.ONLINE_TEXTS, region)))
            self.assertEqual(got['mnu_osm_private_room'].replace('\n', ''), catalog['Private room'])
            self.assertLessEqual(max(map(len, got['mnu_osm_private_room'].split('\n'))), 13)
            self.assertNotEqual(got['mnu_osm_help_online'], english['mnu_osm_help_online'])

    def test_named_after_the_launchers_page(self):
        with open(os.path.join(ROOT, 'OpenSmash.Avalonia', 'Visuals', 'PlayRoom.cs'), encoding='utf-8') as f:
            self.assertIn(f'return new(id, "{ml.ONLINE_TEXTS[0][1]}"', f.read())
        self.assertEqual(ml.ENTRIES[ml.ONLINE_ENTRY - 1][4], 'online')

    def test_the_help_line_is_the_rows(self):
        self.assertIn(ml.ONLINE_TEXTS[1], ml.TEXTS)
        self.assertNotIn(ml.ONLINE_NAME, dict(ml.TEXTS))


# ---- the script, run ----------------------------------------------------------------------------------------------------------
KINDS = (('ANYONE', 0, 1), ('ROOM', 1, 2), ('PARALLEL', 2, 3), ('CONVENTION', 3, 4))
SOURCE = '''
local M = {}
''' + ''.join(f"button:add_id('ONLINE_MELEE', '{n}', {i})\n" for n, _p, i in KINDS) + '''
function M.initialize(self)
  self.layout_view = view('main_menu')
  self.selector, self.selector_parts = selector, 'set_menu_online_melee'
  self.button_table, self.footer_table, self.preview_table = {}, {}, {layout_view = self.layout_view:get_parts('set_menu_preview_on_m')}
''' + ''.join(f'''  self.button_table[button.ONLINE_MELEE_{n}] = {{parts = 'set_parts_btn_0{p}', sequence = 'SEQ_{n}'}}
  self.footer_table[button.ONLINE_MELEE_{n}] = {{label = 'help_{n}'}}
  self.preview_table[button.ONLINE_MELEE_{n}] = {{tag = 'select_{n}'}}
''' for n, p, _i in KINDS) + '''  return 'made'
end
function M.setup_selector(self, more)
  local on = prg_func.is_enable_online_convention()
  local id = button.ONLINE_MELEE_CONVENTION
  common.play_animation(self.layout_view:get_parts(self.selector_parts):get_parts(self.button_table[id].parts), on and 'show' or 'hide')
  self.selector:get_button(id):set_selectable(on)
  self.selector:get_button(id):set_decidable(on)
  return more
end
return M
'''
FLOW = '''
local out = {}
local function tell(...)
  local t = table.pack(...)
  for i = 1, t.n do t[i] = tostring(t[i]) end
  out[#out + 1] = table.concat(t, ' ')
end
local event, missing = arg[2] == '1', arg[3]
local View = {}
View.__index = View
function View.get_parts(v, name) if name ~= missing then return view(v.name .. '/' .. name) end end
function view(name) return setmetatable({name = name}, View) end
button = {ONLINE_MELEE = 0x0105}
function button.add_id(t, parent, name, n)   -- (as the game's: the number goes into the next byte that is free)
  local at = 0
  while t[parent] >> at ~= 0 do at = at + 8 end
  t[parent .. '_' .. name] = t[parent] | n << at
  tell('add_id', name, n, math.type(n))
end
prg_func = {is_enable_online_convention = function() return event end}
common = {play_animation = function(v, a) tell('play', v.name, a) end, wait = function(n) tell('wait', n) end,
          show_eshop = function(id) tell('show_eshop', id) end}
selector = {get_button = function(_, id)
  return {set_selectable = function(_, v) tell('selectable', id, v) end, set_decidable = function(_, v) tell('decidable', id, v) end}
end}
local layer = dofile(arg[1])
tell('initialize', layer:initialize())
tell('setup', layer:setup_selector('more'))
local ids = {}
for id in pairs(layer.button_table) do ids[#ids + 1] = id end
table.sort(ids)
for _, id in ipairs(ids) do
  local b = layer.button_table[id]
  tell('button', id, b.parts, b.sequence, layer.footer_table[id].label, layer.preview_table[id].tag)
  if b.func_decide then b.func_decide(layer, b.func_arg) end
end
for k in pairs(_G) do if k:find('smash') then tell('global', k) end end
print(table.concat(out, '\\n'))
'''


def compiled(source):
    with tempfile.TemporaryDirectory() as d:
        Path(d, 'a.lua').write_text(source)
        subprocess.run(['luac5.3', '-s', '-o', os.path.join(d, 'a.lc'), os.path.join(d, 'a.lua')], check=True)
        return Path(d, 'a.lc').read_bytes()


@unittest.skipUnless(shutil.which('lua5.3') and shutil.which('luac5.3'), 'lua5.3 is not installed')
class Script(unittest.TestCase):
    @classmethod
    def setUpClass(cls):
        cls.game = compiled(SOURCE)
        cls.joined = ml.join_online(cls.game)

    def flow(self, data, event, missing=''):
        with tempfile.TemporaryDirectory() as d:
            Path(d, 'a.lc').write_bytes(data)
            Path(d, 'flow.lua').write_text(FLOW)
            done = subprocess.run(['lua5.3', 'flow.lua', 'a.lc', str(int(event)), missing], cwd=d, capture_output=True, text=True, timeout=20)
            self.assertEqual(done.returncode, 0, done.stderr)
            return done.stdout.splitlines()

    def test_one_more_button(self):
        """No event: ours is shown, can be picked and asks for the shop (where the runtime does not take the press before); an event: it is
        hidden and can't be. Every line of the original is there, in its order."""
        for event, look, able in ((False, 'show', 'true'), (True, 'hide', 'false')):
            before, after = self.flow(self.game, event), self.flow(self.joined, event)
            ours = ['add_id OSMASH 5 integer', f'play main_menu/set_menu_online_melee/set_parts_btn_osmash {look}', f'selectable {0x050105} {able}',
                    f'decidable {0x050105} {able}', f'button {0x050105} set_parts_btn_osmash nil mnu_osm_help_online select_osmash', 'wait 1', 'show_eshop nil']
            self.assertEqual([line for line in after if line not in before], ours)
            self.assertEqual([line for line in after if line not in ours], before)
            self.assertLess(after.index(before[-len(KINDS) - 2]), after.index(ours[1]))   # (after the game's own set-up)
            self.assertIn('setup more', after)
            self.assertIn('initialize made', after)

    def test_a_layout_without_ours(self):
        for missing in ('set_parts_btn_osmash', 'set_menu_online_melee'):
            if missing == 'set_parts_btn_osmash':
                self.assertEqual(self.flow(self.joined, False, missing), self.flow(self.game, False, missing))
            else:                               # (the original stops there by itself: ours must not before it)
                source = SOURCE.replace("  common.play_animation(self", "  if false then common.play_animation(self").replace("or 'hide')\n", "or 'hide') end\n")
                game = compiled(source)
                self.assertEqual(self.flow(ml.join_online(game), False, missing), self.flow(game, False, missing))

    def test_as_the_compiler_reads_it(self):
        with tempfile.TemporaryDirectory() as d:
            Path(d, 'main_menu_layer_online_melee.lc').write_bytes(self.game)
            ml.main(['join', os.path.join(d, 'main_menu_layer_online_melee.lc'), os.path.join(d, 'b.lc')])
            self.assertEqual(Path(d, 'b.lc').read_bytes(), self.joined)
            subprocess.run(['luac5.3', '-p', '-l', '-l', os.path.join(d, 'b.lc')], check=True, stdout=subprocess.DEVNULL)
        for f in ml.read_script(self.joined).functions[1:]:
            self.assertLess(max(i >> 6 & 255 for i in f.code if i & 63 != ml.JMP), f.stack)
            for at, i in enumerate(f.code):
                if i & 63 == ml.JMP:
                    self.assertLess(at + 1 + (i >> 14) - 131071, len(f.code))

    def test_refused(self):
        for a, b in (('is_enable_online_convention', 'is_event'), ('ONLINE_MELEE_CONVENTION', 'ONLINE_MELEE_ROOM')):
            with self.assertRaises(ml.Error) as e:
                ml.join_online(compiled(SOURCE.replace(a, b)))
            self.assertIn('does not name ' + a, str(e.exception))


@unittest.skipUnless(shutil.which('luac5.3'), 'luac5.3 is not installed')
class Starts(tmb.StartsCase):
    layout = None

    def game_files(self):
        row.Scripts.setUpClass()
        if Starts.layout is None:
            Starts.layout, Starts.online = arc_with(), compiled(SOURCE)
        self.top, self.other = row.Scripts.compiled
        return {mb.LAYOUT: self.layout, tmb.MSG: tmb.GAME_TEXT, ml.SCRIPT: self.top, ml.OTHER_SCRIPT: self.other, ml.ONLINE_SCRIPT: self.online}

    def gives(self, arcropolis, path):
        if not arcropolis:
            return self.reads(path)
        f = self.root / 'mods' / mods.MENU_BUTTON / path
        return f.read_bytes() if f.exists() else None

    def assert_given(self, arcropolis, row_there, online_there, layout=None):
        """What the game gets: the row's files or its own, the button's in Online > Smash or its own, and what is said of it."""
        want = mb.make_layout(layout or self.layout, True)
        want = ml.add_row(want) if row_there else want
        want = ml.add_online(want) if online_there else want
        self.assertEqual(contents(self.gives(arcropolis, mb.LAYOUT)), contents(want))
        ours = {ml.SCRIPT: (row_there, self.top, ml.join(self.top, '1')), ml.OTHER_SCRIPT: (row_there, self.other, ml.join_other(self.other)),
                ml.ONLINE_SCRIPT: (online_there, self.online, ml.join_online(self.online))}
        for path, (there, theirs, joined) in ours.items():
            self.assertEqual(self.gives(arcropolis, path), joined if there else None if arcropolis else theirs, path)
        patch = mb.text_patch(tuple(dict((ml.TEXTS if row_there else ()) + (ml.ONLINE_TEXTS if online_there else ())).items()))
        if arcropolis:
            self.assertEqual(self.gives(True, mb.TEXT), patch)
        else:
            self.assertEqual(self.reads(tmb.MSG), msbt.patch_bytes(tmb.GAME_TEXT, patch))
        said = [line for line in self.said if "main menu's Online > Smash:" in line]
        self.assertEqual(len(said), 1, self.said)
        self.assertIn('"Private room" is made' if online_there else 'stays as it is (SSBU_MENU_LEVEL: ', said[0])
        self.assertEqual(any('own row: it opens with' in line for line in self.said), row_there, self.said)
        return said[0]

    def test_both_on_both_routes(self):
        for arcropolis in (False, True):
            if arcropolis:
                self.arcropolis()
            for command in ('vanilla', 'apply', 'apply'):   # (the third: kept as made, and told again)
                self.start(command, True, '1')
                self.assert_given(arcropolis, True, True)
            for level in ('alone', 'text', 'row', 'control'):
                self.start('apply', True, level)
                self.assertFalse(any('Online > Smash' in line for line in self.said))
                self.assertEqual(self.gives(arcropolis, ml.ONLINE_SCRIPT), None if arcropolis else self.online)
                self.assertNotIn('blyt/osmash_btn_online.bflyt', contents(self.gives(arcropolis, mb.LAYOUT)))
                self.assertEqual('blyt/osm_row.bflyt' in contents(self.gives(arcropolis, mb.LAYOUT)), level in ('alone', 'text'))
            self.start('vanilla', False, '1')
            self.assert_nothing_left()

    def test_kept_and_made_again_with_a_new_version(self):
        self.start('apply', True, '1')
        with mock.patch.object(mb, 'write_mod', side_effect=mb.Error('made again')):
            self.start('apply', True, '1')
            self.assertFalse(any('made again' in line for line in self.said), self.said)
            with mock.patch.object(ml, 'VERSION', ml.VERSION + 1):
                self.start('apply', True, '1')
            self.assertTrue(any('made again' in line for line in self.said), self.said)

    def test_what_is_less_is_told_at_every_start(self):
        layout = arc_with(lambda f: f.pop(f'blyt/{ml.ONLINE_LIKE}.bflyt'))
        self.mod('Theme', {mb.LAYOUT: layout})
        for _ in range(2):                      # (made, then kept)
            self.start('apply', True, '1')
            self.assert_given(False, True, True, layout)
            self.assertEqual(sum("OpenSmash's button in Online > Smash: it keeps the event's red (" in line for line in self.said), 1, self.said)
        shutil.rmtree(self.root / 'mods' / 'Theme')
        self.start('apply', True, '1')
        self.assertFalse(any("OpenSmash's button in" in line for line in self.said), self.said)

    def test_the_row_without_the_button_in_online(self):
        """A layout without the event's button, a mod's own script (HDR has one) and a script this does not know."""
        layout = arc_with(lambda f: f.pop(f'blyt/{EVENT}.bflyt'))
        self.mod('Theme', {mb.LAYOUT: layout})
        for _ in range(2):
            self.start('apply', True, '1')
            self.assertIn(f'has no blyt/{EVENT}', self.assert_given(False, True, False, layout))
        shutil.rmtree(self.root / 'mods' / 'Theme')
        self.mod('Other', {ml.ONLINE_SCRIPT: b'a script of its own'})
        self.start('apply', True, '1')
        self.assertTrue(any('Other has a script of its own there' in line and 'Online > Smash' in line for line in self.said), self.said)
        self.assertEqual(self.reads(ml.ONLINE_SCRIPT), b'a script of its own')
        self.assertEqual((self.reads(ml.SCRIPT), self.reads(ml.OTHER_SCRIPT)), (ml.join(self.top, '1'), ml.join_other(self.other)))
        self.assertEqual(contents(self.reads(mb.LAYOUT)), contents(ml.add_row(mb.make_layout(self.layout, True))))

    def test_the_button_in_online_without_the_row(self):
        """A layout without a button of Games & More's, and a mod's own script for that row."""
        layout = arc_with(lambda f: f.pop('blyt/other_top_btn3_02.bflyt'))
        self.mod('Theme', {mb.LAYOUT: layout})
        for arcropolis in (False, True):
            if arcropolis:
                self.arcropolis()
            for _ in range(2):
                self.start('apply', True, '1')
                self.assert_given(arcropolis, False, True, layout)
                self.assertTrue(any('own row: not made' in line for line in self.said), self.said)
        (self.root / 'skyline/plugins/libarcropolis.nro').unlink()
        shutil.rmtree(self.root / 'mods' / 'Theme')
        self.mod('Other', {ml.OTHER_SCRIPT: b'a script of its own'})
        self.start('apply', True, '1')
        self.assertEqual((self.reads(ml.SCRIPT), self.reads(ml.OTHER_SCRIPT)), (self.top, b'a script of its own'))
        self.assertEqual(self.reads(ml.ONLINE_SCRIPT), ml.join_online(self.online))
        self.assertEqual(contents(self.reads(mb.LAYOUT)), contents(ml.add_online(mb.make_layout(self.layout, True))))

    def test_neither(self):
        layout = arc_with(lambda f: f.pop('info/layout.info'))
        self.mod('Theme', {mb.LAYOUT: layout})
        self.start('apply', True, '1')
        self.assert_given(False, False, False, layout)


if __name__ == '__main__':
    unittest.main()
