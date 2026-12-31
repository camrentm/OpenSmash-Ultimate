"""A setting of ours as a row of the game's own (SSBU_MENU_ROWS=1, a trial): "Show FPS" in Options > Smash. tools/menu_level.py add_fps_row and
join_fps_row, tools/mods.py's use of them and the runtime's side (runtime/hle_door.h door_row). Made-up scripts, layouts and pictures of the game's
formats, no game data; names as long as their place allows (test_menu_row.py LONG).
  - the layout: two parts more, copies of Radar's with our label, icon and choices, and a sign in each choice's set look; the six rows' places; every
    pane, picture and animation of the game's as it was; what is not as known is said;
  - the script, where lua5.3 and luac5.3 are installed: the game's calls as they were and ours more; left and right on our row and round its ends, by
    touch, exactly one choice set at any time; the row put right by keys that no row of the game's hears; never told as decided; an error in ours
    leaves the game's;
  - whole starts on both routes: with the switch and without, beside a mod's own files, with what is set now, also in files kept;
  - the runtime (tools/dev/lobbymenutest.c): what the row says at first changes nothing, another choice sets the overlay and display.ini, and keys are
    pressed only while the row asks for them."""
import os
import re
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
import test_menu_options as opt  # noqa: E402
import test_menu_row as row  # noqa: E402
from test_css_layout import tag, target  # noqa: E402
from test_lobby_menu import HAVE_CLANG, Menu, build  # noqa: E402
from test_menu_row import IN, LONG, OUT, WHITE, bflan, bflyt, coloured, contents, game_finds, group, lines, materials, pane, pic, text, window  # noqa: E402
from test_menu_vault import linear, sized  # noqa: E402

SCREEN = 'blyt/option_melee_top.bflyt'
HEIGHTS = (308.0, 170.0, 32.0, -106.0, -244.0)
ROWS = [f'set_parts_btn_0{k}' for k in range(5)]
LABELS = [f'mnu_opt_melee_{n}' for n in ('rule', 'fighter_hc', 'dash', 'radar', 'invisible')]
CHOICES = {'set_parts_sub_btns_02': 32.0, 'set_parts_sub_btns_03': -106.0, 'set_parts_sub_btns_04': -245.0}
BUTTON_ANIMS, BAR_ANIMS = ('BlinkOff', 'BlinkOn', 'Decide', 'OnOff'), ('Decide', 'OnOff', 'SelectOff', 'SelectOn', 'pic_close', 'pic_open')
SIX = (336.0, 212.0, 88.0, -36.0, -160.0, -284.0)


def uses(name, layout, at, size, own=()):
    """A part that is given the panes `own`, and one it only places, without a name."""
    first, table = 0x54 + 12 + 0x28 * (len(own) + 1) + len(ml.padded(layout)), b''
    for n, sec in own:
        table += n.encode().ljust(24, b'\0') + struct.pack('<4B3I', 1, 0, 0, 0, first, 0, 0)
        first += len(sec)
    return sized(pane(b'prt1', name, struct.pack('<Iff', len(own) + 1, 1, 1) + table + bytes(0x28) + ml.padded(layout) + b''.join(sec for _n, sec in own), at=(*at, 0)), *size)


def bar(k):
    return uses(ROWS[k], 'option_melee_top_btn0_00', (-89.0, HEIGHTS[k]), (1382.0, 132.0),
                [('set_pic_icn', pic('set_pic_icn', 1)), ('set_txt_title', sized(text('set_txt_title', 0, LABELS[k]), 584.0, 96.0))])


def screen_files():
    files, info = {}, []

    def add(name, body, anims=()):
        files[f'blyt/{name}.bflyt'] = body
        files.update({f'anim/{name}_{a}.bflan': data for a, data in anims})
        info.extend([name + '.bflyt' * (name == 'option_melee_top'), *(a for a, _d in anims), ''])
    parts = [bar(0), bar(1), bar(2)] + [uses(n, 'option_melee_top_lct_btns', (-88.0, y), (1284.0, 62.0)) for n, y in CHOICES.items()]
    parts[4:4], parts[6:6] = [bar(3)], [bar(4)]
    add('option_melee_top', bflyt('option_melee_top', lines(b'txl1', ['com_white16^s', 'option_melee_top_icon_rader^t']), lines(b'fnl1', ['menu_font']),
                                  materials([('bg', 0), ('set_pic_icn', 1), (LONG[28], None)]), pane(b'pan1', 'RootPane', at=(0, 0, 0)), IN,
                                  pane(b'pan1', 'anim_Rs_L_00', at=(0, 0, 0)), IN, *parts, uses('btn_cursor', 'com_csr_lct0_01', (-89.0, 354.0), (148.0, 148.0)), OUT,
                                  pane(b'bnd1', 'set_footer_area'), pane(b'pan1', LONG[24]), OUT, group('RootGroup', []), IN_G,
                                  group('selector_0', [*ROWS, 'btn_cursor', 'set_footer_area']), group('inout', ['anim_Rs_L_00']), group(LONG[34], [LONG[24]]), OUT_G),
        [(a, bflan(a, ['inout'], [('anim_Rs_L_00', [tag(b'FLPA', [target(0, 2, 0.0)])])])) for a in ('in', 'out')])
    add('option_melee_top_btn0_00', bflyt('option_melee_top_btn0_00', lines(b'txl1', ['com_white16^s']), lines(b'fnl1', ['menu_font']),
                                          materials([coloured('set_pic_icn', 0, bytes(4), (90, 90, 90, 255)), coloured('set_txt_title', None, bytes(4), WHITE)]),
                                          pane(b'pan1', 'RootPane'), IN, pane(b'pan1', 'anim_BTN_105_00'), IN, sized(pane(b'bnd1', 'cur_rect'), 1412.0, 162.0),
                                          sized(pane(b'bnd1', 'hit'), 1358.0, 108.0), pic('set_pic_icn', 0), text('set_txt_title', 1, 'x'), OUT, OUT,
                                          group('btn_grp', ['anim_BTN_105_00'])),
        [(a, bflan(a, ['btn_grp'], [('anim_BTN_105_00', [tag(b'FLPA', [target(6, 2, 1.05)])])])) for a in BAR_ANIMS])
    add('option_melee_top_lct_btns', bflyt('option_melee_top_lct_btns', pane(b'pan1', 'RootPane'), IN, pane(b'pan1', 'sub_btns'), IN, pane(b'bnd1', 'hit'),
                                           *(uses(f'set_parts_sub_btn_0{k}', 'com_btn1_02', (254.0 * k, 0.0), (248.0, 62.0)) for k in range(3)), OUT, OUT,
                                           group('selector_0', [f'set_parts_sub_btn_0{k}' for k in (1, 2, 0)]), group('view_grp', [f'set_parts_sub_btn_0{k}' for k in (1, 2, 0)])),
        [(f'view_0{n}', bflan(f'view_0{n}', ['view_grp'], [(f'set_parts_sub_btn_0{k}', [tag(b'FLPA', [target(0, 2, 264.0 * k)])]) for k in range(3)])) for n in (0, 1)])
    add('com_btn1_02', bflyt('com_btn1_02', lines(b'txl1', ['com_btn1_02_cnr_lt_0^s']), lines(b'fnl1', ['menu_font']), materials([('wndC', None), ('wndLT', 0), ('set_txt_00', None)]),
                             pane(b'pan1', 'RootPane'), IN, pane(b'bnd1', 'hit'), pane(b'pan1', 'btn'), IN, window('wnd', 0, [WHITE] * 4, [1]), text('set_txt_00', 2, 'x'), OUT, OUT,
                             group('btn_grp', ['btn']), group('btn_blink_grp', ['set_txt_00', 'wnd'])),
        [(a, bflan(a, ['btn_blink_grp'], [('set_txt_00', [tag(b'FLPA', [target(1, 2, 3.0)])])], ['com_btn1_02_cnr_lt_0^s'])) for a in BUTTON_ANIMS])
    files['info/layout.info'] = '\0'.join(info).encode() + b'\0' * 5
    return files


IN_G, OUT_G = row.section(b'grs1', b''), row.section(b'gre1', b'')
PICTURES = [('com_white16^s', mb.BC4_UNORM, 16, 16, 1, 0), ('com_black16^t', mb.BC5_UNORM, 16, 16, 1, 0), ('com_btn1_02_cnr_lt_0^s', mb.BC4_UNORM, 16, 16, 1, 0),
            ('option_melee_top_icon_rader^t', mb.BC5_UNORM, 128, 128, 1, 3)]


def smash(change=None, pictures=None):
    files = screen_files()
    if change:
        change(files)
    return row.menu_arc(files, pictures or PICTURES)


class Layout(unittest.TestCase):
    @classmethod
    def setUpClass(cls):
        cls.game, cls.said = smash(), []
        cls.before, cls.after = contents(cls.game), contents(ml.add_fps_row(cls.game, cls.said.append))

    def told(self, files, name):
        return probe.read_layout(files[f'blyt/{name}.bflyt'], True)

    def test_the_games_own_stay(self):
        self.assertEqual({n for n in self.before if self.after[n] != self.before[n]}, {SCREEN, 'info/layout.info', mb.TEXTURES})
        self.assertEqual({n for n in self.after if n not in self.before},
                         {'anim/option_melee_top_os.bflan', 'blyt/osmash_lct_fps.bflyt', 'anim/osmash_lct_fps_view_00.bflan', 'anim/osmash_lct_fps_view_01.bflan'}
                         | {f'blyt/osmash_fps{k}.bflyt' for k in range(3)} | {f'anim/osmash_fps{k}_{a}.bflan' for k in range(3) for a in BUTTON_ANIMS})
        a, b = (ml.Layout(f[SCREEN]) for f in (self.before, self.after))
        changed = {b'grp1', b'txl1', b'mat1'}
        self.assertEqual([s for s in b.secs if ml.pane_name(s) not in (ml.FPS_BAR, ml.FPS_CHOICES) and bytes(s[:4]) not in changed], [s for s in a.secs if bytes(s[:4]) not in changed])
        self.assertEqual((b.names(b'txl1')[:2], b.materials()[:3]), (a.names(b'txl1'), a.materials()))
        groups = dict(ml.groups_of(b))
        self.assertEqual(groups.pop('osmash_rows'), [*ROWS, ml.FPS_BAR, *CHOICES, ml.FPS_CHOICES])
        self.assertEqual({k: [n for n in v if n != ml.FPS_BAR] for k, v in groups.items()}, dict(ml.groups_of(a)))
        self.assertEqual([k for k, v in groups.items() if ml.FPS_BAR in v], ['selector_0'])
        old, new = (mb.textures(f[mb.TEXTURES]) for f in (self.before, self.after))
        self.assertEqual(sorted(list(new)[len(old):]), ['osmash_icon_fps^t', *(f'osmash_sign_{n}^t' for n in range(25, 29))])
        for name, (*form, at, size) in old.items():
            self.assertEqual((list(new[name][:5]), self.after[mb.TEXTURES][new[name][5]:][:size]), (form, self.before[mb.TEXTURES][at:at + size]))
        for i, name in enumerate(new):
            self.assertEqual(game_finds(self.after[mb.TEXTURES], name), i)

    def test_the_two_parts(self):
        """As Radar's in all but the label, the icon and the buttons; not seen until our arrangement shows them; before the cursor."""
        b, told = ml.Layout(self.after[SCREEN]), self.told(self.after, 'option_melee_top')['told']
        order = [ml.pane_name(s) for s in b.secs if ml.pane_name(s)]
        self.assertLess(order.index(ml.FPS_BAR), order.index(ml.FPS_CHOICES))
        self.assertLess(order.index(ml.FPS_CHOICES), order.index('btn_cursor'))
        for ours, theirs in ((ml.FPS_BAR, 'set_parts_btn_03'), (ml.FPS_CHOICES, 'set_parts_sub_btns_03')):
            x, y = (bytearray(b.secs[b.pane(n)[0]]) for n in (ours, theirs))
            self.assertEqual((x[8] & 1, x[10], b.path(ours)), (0, 255, ['RootPane', 'anim_Rs_L_00', ours]))
            self.assertEqual(x[44:84], y[44:84])
        self.assertIn(f'{ml.FPS_BAR} sets set_txt_title: text mnu_osm_row_fps', told)
        self.assertIn(f'{ml.FPS_BAR} sets set_pic_icn: = osmash_icon_fps^t', told)
        self.assertIn('set_parts_btn_03 sets set_txt_title: text mnu_opt_melee_radar', told)
        self.assertIn('set_parts_btn_03 sets set_pic_icn: = option_melee_top_icon_rader^t', told)
        few = ml.Layout(self.after['blyt/osmash_lct_fps.bflyt'])
        self.assertEqual([ml.part_uses(few.secs[few.pane(f'set_parts_sub_btn_0{k}')[0]]) for k in range(3)], ['osmash_fps0', 'osmash_fps1', 'osmash_fps2'])
        w, h, drawn = linear(self.after[mb.TEXTURES], 'osmash_icon_fps^t', 16)
        self.assertEqual((w, h, len({drawn[i:i + 8] for i in range(0, len(drawn), 16)})), (128, 128, 1))   # (white all over, its shape in the alpha)

    def test_one_sign_for_each_choice(self):
        """In the group of the button's looks, and there only in the look of the set one."""
        for k, number in enumerate((25, 26, 27)):
            now = self.told(self.after, f'osmash_fps{k}')
            marks = {p[2]: p for p in now['panes'] if p[2].startswith('osmash')}
            self.assertEqual(set(marks), {'osmash_sign', 'osmash_ask'} if not k else {'osmash_sign'})
            for name, sign in (('osmash_sign', number), ('osmash_ask', 28)):
                if name in marks:
                    self.assertFalse(marks[name][9])
                    self.assertIn(f'= osmash_sign_{sign}^t', marks[name][10])
                    self.assertEqual(marks[name][3:7], (0.0, 0.0, 16.0, 16.0))
            self.assertIn('group btn_blink_grp: set_txt_00 osmash_sign wnd', now['told'])
            self.assertFalse(any('osmash_ask' in t for t in now['told'] if t.startswith('group')))   # (the script alone shows that one)
            for a in BUTTON_ANIMS:
                got, theirs = self.after[f'anim/osmash_fps{k}_{a}.bflan'], self.before[f'anim/com_btn1_02_{a}.bflan']
                if a.startswith('Blink'):
                    keys, _groups, pictures = probe.animation_keys(got)
                    self.assertEqual([x for x in keys if x[0] == 'osmash_sign'], [('osmash_sign', 'VI', 0, [(0.0, int(a == 'BlinkOn'))])])
                    self.assertEqual(([x for x in keys if x[0] != 'osmash_sign'], pictures), probe.animation_keys(theirs)[::2])
                else:
                    self.assertEqual(got, theirs)
        for number in range(25, 29):
            w, h, got = linear(self.after[mb.TEXTURES], f'osmash_sign_{number}^t', 16)
            self.assertEqual((w, h, got[:16], set(got[16:]), set(mb.bc4_values(got[8:16]))), (16, 16, mb.sign(number), {0}, {0}))

    def test_the_six_rows(self):
        body = self.after['anim/option_melee_top_os.bflan']
        keys, groups, pictures = probe.animation_keys(body)
        self.assertEqual((groups[0], pictures, struct.unpack_from('<I', body, 0x0C)[0]), ('osmash_rows', [], len(body)))
        got = {}
        for name, kind, what, found in keys:
            got.setdefault(name, {})[kind, what] = found[0][1]
        self.assertEqual(sorted(got), sorted([*ROWS, *CHOICES, ml.FPS_BAR, ml.FPS_CHOICES]))
        self.assertEqual({n for n, v in got.items() if v.get(('VI', 0)) == 1}, {ml.FPS_BAR, ml.FPS_CHOICES})
        self.assertEqual({v['PA', t] for v in got.values() for t in (6, 7)}, {1.0})
        bars = [*ROWS, ml.FPS_BAR]
        self.assertEqual([got[n]['PA', 1] for n in bars], list(SIX))
        self.assertEqual([(got[n]['PA', 0], got[n]['PA', 1]) for n in (*CHOICES, ml.FPS_CHOICES)], [(-88.0, 88.0), (-88.0, -36.0), (-88.0, -161.0), (-88.0, -284.0)])
        self.assertTrue(all((136 + 108) / 2 <= a - b for a, b in zip(SIX, SIX[1:])))   # (the picked one's frame ends before the next bar)
        self.assertLess(SIX[0] + 68, 424)                                  # (the title's foot, the OK button's top, by a picture of the screen)
        self.assertGreater(SIX[5] - 68, -372)
        self.assertEqual(self.said, ["six rows as large as the game's five, 124 apart, at 336, 212, 88, -36, -160, -284"])

    def test_the_list(self):
        now = self.after['info/layout.info'].split(b'\0')
        self.assertEqual(now[:5], [b'option_melee_top.bflyt', b'in', b'out', b'os', b''])
        for name, anims in (('osmash_lct_fps', ('view_00', 'view_01')), *((f'osmash_fps{k}', BUTTON_ANIMS) for k in range(3))):
            at = now.index(name.encode())
            self.assertEqual((sorted(now[at + 1:at + 1 + len(anims)]), now[at + 1 + len(anims)]), (sorted(a.encode() for a in anims), b''))
            del now[at:at + len(anims) + 2]
        now.remove(b'os')
        self.assertEqual(now, self.before['info/layout.info'].split(b'\0'))

    def test_refused(self):
        def drop(name):
            return lambda f: f.pop(name)

        def other(name, a, b):
            return lambda f: f.update({name: f[name].replace(a, b)})
        button, few, thebar = ('blyt/%s.bflyt' % n for n in ('com_btn1_02', 'option_melee_top_lct_btns', 'option_melee_top_btn0_00'))
        for change, word in ((drop(SCREEN), 'no ' + SCREEN), (drop(button), 'no ' + button), (drop(few), 'no ' + few), (drop('info/layout.info'), 'info/layout.info'),
                             (drop('anim/option_melee_top_in.bflan'), 'no anim/option_melee_top_in'), (drop('anim/com_btn1_02_BlinkOn.bflan'), 'two looks'),
                             (drop('anim/option_melee_top_lct_btns_view_01.bflan'), 'view_01'), (other(SCREEN, b'set_parts_btn_04', b'set_parts_btn_44'), 'set_parts_btn_04'),
                             (other(SCREEN, b'mnu_opt_melee_radar', b'mnu_opt_melee_rades'), 'is not Radar'), (other(SCREEN, b'selector_0', b'selector_1'), 'selector_0'),
                             (other(button, b'btn_blink_grp', b'btn_blank_grp'), 'btn_blink_grp'), (other(thebar, b'cur_rect', b'cut_rect'), 'cur_rect'),
                             (other(thebar, struct.pack('<2f', 1412, 162), struct.pack('<2f', 1412, 190)), 'no room for a sixth row'),
                             (other(SCREEN, struct.pack('<2f', -89, 170), struct.pack('<2f', -89, 150)), 'do not lie where'),
                             (lambda f: f.update({button: f[button][:8] + struct.pack('<I', 0x08000000) + f[button][12:]}), 'one version')):
            with self.subTest(word=word), self.assertRaises(ml.Error) as e:
                ml.add_fps_row(smash(change))
            self.assertIn(word, str(e.exception))
        for name in ('com_black16^t', 'option_melee_top_icon_rader^t'):
            with self.assertRaises(ml.Error) as e:
                ml.add_fps_row(smash(pictures=[p for p in PICTURES if p[0] != name]))
            self.assertIn(name, str(e.exception))

    def test_command(self):
        with tempfile.TemporaryDirectory() as d:
            a, b = Path(d, 'layout.arc'), Path(d, 'out.arc')
            a.write_bytes(self.game)
            ml.main(['fps', str(a), str(b)])
            self.assertEqual(contents(b.read_bytes()), self.after)


class Words(unittest.TestCase):
    def test_every_region(self):
        self.assertEqual([t for _l, t in msbt.read_xmsbt(mb.text_patch(ml.FPS_TEXTS, 'us_en', False))],
                         ['Show FPS', 'Show the frame rate while playing.', 'Off', 'FPS', 'Details'])
        self.assertLessEqual(len(ml.FPS_NAME), len('mnu_opt_melee_radar'))
        others = ml.TEXTS + ml.ONLINE_TEXTS + ml.VAULT_TEXTS + ml.OPTIONS_TEXTS + ml.OPTION_TEXTS + ml.BAR_TEXTS + ml.ROOMS_TEXTS
        self.assertFalse(set(dict(ml.FPS_TEXTS)) & set(dict(others)))
        for region, language in mb.LANGUAGE_OF.items():
            name, line, *choices = (t for _l, t in msbt.read_xmsbt(mb.text_patch(ml.FPS_TEXTS, region, False)))
            # (before Radar's slanted edge there are 326 points; its five letters take 133. A choice's button is 248 wide, "Small" 92 in it)
            self.assertLessEqual(sum(27 if ord(c) < 0x2E80 else 42 for c in name), 326, name)
            for word in choices:
                self.assertLessEqual(sum(19 if ord(c) < 0x2E80 else 32 for c in word), 220, word)
            self.assertNotEqual(line, 'Show the frame rate while playing.')
            self.assertEqual(choices, [mb.catalog(language).get(w, w) for w in ('Off', 'FPS', 'Details')])


# ---- the script, run ---------------------------------------------------------------------------------------------------------------
SOURCE = """
local common = UiScriptPlayer.require('common/ui_common')
layout_view, virtual_input, exit_code = nil, nil, nil
local rows, dash, radar = nil, nil, nil
local function setup()
  layout_view = layout_root:get_root_view()
  virtual_input = layout_root:get_virtual_input()
  virtual_input:set_enable(false)
  exit_code = SCENE_EXIT_CODE_NONE
  local config = LayoutButtonSelectorConfig:new()
  config.is_unique_se = true
  rows = LayoutButtonSelector:new()
  rows:setup(layout_view, 'selector_0', config)
  rows:setup_button(BUTTON_ID_RULE, 'set_parts_btn_00')
  rows:setup_button(BUTTON_ID_HANDICAP, 'set_parts_btn_01')
  rows:setup_button(BUTTON_ID_DASH_FIGHTER, 'set_parts_btn_02')
  rows:setup_button(BUTTON_ID_RADAR, 'set_parts_btn_03')
  rows:setup_button(BUTTON_ID_INVISIBLE, 'set_parts_btn_04')
  rows:setup_button(BUTTON_ID_SAVE, 'set_footer_area')
  rows:get_button(BUTTON_ID_RADAR):set_decidable(false)
  config.use_only_touch_control = true
  local parts_2 = layout_view:get_parts('set_parts_sub_btns_02')
  parts_2:stop_animation_at_end('view_00')
  dash = LayoutButtonSelector:new()
  dash:setup(parts_2, 'selector_0', config)
  dash:setup_button(0, 'set_parts_sub_btn_00')
  dash:get_button(0):set_decidable(false)
  dash:setup_button(1, 'set_parts_sub_btn_01')
  dash:get_button(1):set_decidable(false)
  local parts_3 = layout_view:get_parts('set_parts_sub_btns_03')
  parts_3:stop_animation_at_end('view_01')
  radar = LayoutButtonSelector:new()
  radar:setup(parts_3, 'selector_0', config)
  radar:setup_button(0, 'set_parts_sub_btn_00')
  radar:get_button(0):set_decidable(false)
  parts_3:get_parts('set_parts_sub_btn_00'):get_pane('set_txt_00'):set_text_message('radar_0')
  radar:setup_button(1, 'set_parts_sub_btn_01')
  radar:get_button(1):set_decidable(false)
  parts_3:get_parts('set_parts_sub_btn_01'):get_pane('set_txt_00'):set_text_message('radar_1')
  radar:setup_button(2, 'set_parts_sub_btn_02')
  radar:get_button(2):set_decidable(false)
  parts_3:get_parts('set_parts_sub_btn_02'):get_pane('set_txt_00'):set_text_message('radar_2')
end
local function footer(id)
  local line = ''
  if id == BUTTON_ID_RULE then line = 'help_rule' elseif id == BUTTON_ID_RADAR then line = 'help_radar_' .. radar:get_selected_button_id() end
  ComFrameActor.set_footer_message(line)
end
local function look(selector, n, set) for i = 0, n - 1 do selector:get_button(i):check(i == set) end end
local function of(id) if id == BUTTON_ID_RADAR then return radar, 3 elseif id == BUTTON_ID_DASH_FIGHTER then return dash, 2 end end
local function step(id, right)
  local selector, n = of(id)
  if selector == nil then return end
  selector:select_button((selector:get_selected_button_id() + (right and 1 or n - 1)) % n)
  virtual_input:terminate_repeat()
end
function main()
  setup()
  rows:select_button(BUTTON_ID_INIT)
  rows:set_focus(true)
  rows:set_enable(true)
  local was, was_dash, last = RADAR_EDITED, 0, BUTTON_ID_NONE
  radar:select_button(was) radar:set_focus(true) radar:set_enable(true) look(radar, 3, was)
  dash:select_button(0) dash:set_focus(true) dash:set_enable(true) look(dash, 2, 0)
  layout_view:play_animation('in', 1.0)
  common.fade_in(false)
  layout_root:set_enable_input(true)
  while exit_code == SCENE_EXIT_CODE_NONE do
    if rows:is_cancelled() then ComFrameActor.press_cancel() exit_code = SCENE_EXIT_CODE_CANCEL
    elseif rows:get_decided_button_id() ~= BUTTON_ID_NONE then exit_code = rows:get_decided_button_id()
    else
      if virtual_input:is_repeated(BUTTON_EX_LEFT) then step(rows:get_selected_button_id(), false)
      elseif virtual_input:is_repeated(BUTTON_EX_RIGHT) then step(rows:get_selected_button_id(), true) end
      local changed = false
      if was ~= radar:get_selected_button_id() then was = radar:get_selected_button_id() look(radar, 3, was) rows:select_button(BUTTON_ID_RADAR) changed = true end
      if was_dash ~= dash:get_selected_button_id() then was_dash = dash:get_selected_button_id() look(dash, 2, was_dash) changed = true end
      if changed then footer(rows:get_selected_button_id()) UiSoundManager:play_se_label('se_system_cursor') end
      if last ~= rows:get_selected_button_id() then last = rows:get_selected_button_id() footer(last) end
    end
    coroutine.yield()
  end
  radar_edited = radar:get_selected_button_id()
  layout_root:set_enable_input(false)
  common.fade_out(true)
end
"""
# Steps: UP DOWN (the cursor), LEFT RIGHT (a key for one frame), A B, "T n" (our choice n touched), "W n" (n frames).
FLOW = """
local out, mode = {}, arg[2] or ''
local function tell(...)
  local t = table.pack(...)
  for i = 1, t.n do t[i] = type(t[i]) == 'table' and (t[i].name or 'config') or tostring(t[i]) end
  out[#out + 1] = table.concat(t, ' ')
end
local looks, asks, key, selectors = {}, false, nil, {}   -- (our three buttons' looks, by the calls that give them)
local View = {}
View.__index = View
local function view(name) return setmetatable({name = name}, View) end
function View.get_parts(v, name) if not (mode == 'plain' and name:find('_osm')) then return view(v.name .. '/' .. name) end end
function View.get_pane(v, name) return view(v.name .. '/' .. name) end
function View.play_animation(v, name, speed) assert(math.type(speed) == 'float') tell('play', v.name, name) end
function View.stop_animation_at_end(v, name) tell('stop', v.name, name) end
function View.set_text_message(v, label) if mode == 'fails' and label:find('osm') then error('no text') end tell('text', v.name, label) end
function View.set_visible(v, on) assert(v.name:find('osmash_ask')) asks = on tell('asks', on) end
local function strict(name, methods)
  local real
  real = setmetatable({}, {__index = function(_, k) return function(s, ...)
    assert(rawequal(s, real), k .. ' is called on something else')
    return assert(methods[k], name .. ' has no ' .. k)(...)
  end end})
  return real
end
local input = strict('input', {set_enable = function(on) tell('keys', on) end, is_repeated = function(b) return key == b end, terminate_repeat = function() tell('ended') end})
layout_root = {get_root_view = function() return view('root') end, get_virtual_input = function() return input end, set_enable_input = function(_, on) tell('input', on) end}
UiScriptPlayer = {require = function() return {fade_in = function() for _ = 1, 3 do coroutine.yield() end end, fade_out = function() end} end}
UiSoundManager = {play_se_label = function(s, label) assert(s == UiSoundManager) tell('sound', label) end}
ComFrameActor = {set_footer_message = function(...) tell('footer', ...) end, press_cancel = function() tell('press_cancel') end}
BUTTON_ID_NONE, SCENE_EXIT_CODE_NONE, SCENE_EXIT_CODE_CANCEL, BUTTON_EX_LEFT, BUTTON_EX_RIGHT = -1, 'none', 'cancel', 101, 102
for i, n in ipairs({'RULE', 'HANDICAP', 'DASH_FIGHTER', 'RADAR', 'INVISIBLE', 'SAVE'}) do _G['BUTTON_ID_' .. n] = i - 1 end
if mode == 'taken' then BUTTON_ID_SAVE = 71 end
if mode == 'no pcall' then pcall = nil end
BUTTON_ID_INIT, RADAR_EDITED = 0, 2
LayoutButtonSelectorConfig = {new = function() return {} end}
LayoutButtonSelector = {new = function(class)
  assert(class == LayoutButtonSelector)
  local buttons, order, picked, decided, cancelled, fixed, where = {}, {}, nil, BUTTON_ID_NONE, false, {}, ''
  local m = {}
  local function ours() return where:find('btns_osm') end
  function m.setup(v, name, config) where = v.name assert(name == 'selector_0' and config.is_unique_se) tell('setup', v.name, config.use_only_touch_control) selectors[v.name] = m end
  function m.setup_button(id, pane) assert(math.type(id) == 'integer') buttons[id] = pane order[#order + 1] = id tell('setup_button', where, id, pane) end
  function m.get_button(id) assert(buttons[id], 'no such button') return {
    set_decidable = function(_, on) fixed[id] = not on tell('decidable', where, id, on) end,
    check = function(_, on) assert(type(on) == 'boolean') tell('check', where, id, on) end} end
  function m.set_focus(on) tell('focus', where, on) end
  function m.set_enable(on) tell('enable', where, on) end
  function m.select_button(id)
    assert(buttons[id], 'the selector does not know it') picked = id
    if ours() then for i in pairs(buttons) do looks[i] = i == id end end
    tell('select', where, id)
  end
  function m.get_selected_button_id() return picked end
  function m.get_decided_button_id() return decided end
  function m.is_cancelled() return cancelled end
  function m.step(what)
    if what == 'B' then cancelled = true
    elseif what == 'A' then if not fixed[picked] then decided = picked end
    elseif what == 'FORCE' then decided = picked
    else for i, id in ipairs(order) do if id == picked then picked = order[(i - 1 + (what == 'UP' and #order - 1 or 1)) % #order + 1] return end end end
  end
  return strict('selector', m)
end}
tell('returns', select('#', dofile(arg[1])))
local run = coroutine.create(main)
local function frame() assert(coroutine.resume(run)) key = nil end
frame() frame() frame()
local again, wait = nil, nil
for step in (arg[3] or ''):gmatch('%S+') do
  if coroutine.status(run) == 'dead' then break end
  if again == 'W' then for _ = 1, tonumber(step) do frame() end again = nil
  elseif again == 'T' then selectors['root/set_parts_sub_btns_osm'].select_button(tonumber(step)) again = nil frame()
  elseif step == 'W' or step == 'T' then again = step
  else
    tell('step', step)
    if step == 'LEFT' then key = BUTTON_EX_LEFT elseif step == 'RIGHT' then key = BUTTON_EX_RIGHT else selectors.root.step(step) end
    frame()
  end
  if not again then
    local on = {}
    for i = 0, 2 do if looks[i] then on[#on + 1] = i end end
    tell('row', table.concat(on, '+'), asks)
  end
end
if exit_code ~= 'none' and coroutine.status(run) ~= 'dead' then frame() end   -- (the game's loop ends a frame after)
tell(coroutine.status(run), exit_code, radar_edited)
print(table.concat(out, '\\n'))
"""


@unittest.skipUnless(shutil.which('lua5.3') and shutil.which('luac5.3'), 'lua5.3 is not installed')
class Script(unittest.TestCase):
    @classmethod
    def setUpClass(cls):
        cls.game = onl.compiled(SOURCE)
        cls.joined = ml.join_fps_row(cls.game, 1)

    def flow(self, data, steps='', mode=''):
        with tempfile.TemporaryDirectory() as d:
            Path(d, 'a.lc').write_bytes(data)
            Path(d, 'flow.lua').write_text(FLOW)
            done = subprocess.run(['lua5.3', 'flow.lua', 'a.lc', mode, steps], cwd=d, capture_output=True, text=True, timeout=20)
            self.assertEqual(done.returncode, 0, done.stderr)
            return done.stdout.splitlines()

    def rows(self, steps, data=None):
        """What our row says after each step (and whether it asks)."""
        return [line[4:] for line in self.flow(data or self.joined, steps) if line.startswith('row ')]

    OPEN = 'W 61 '                              # (past the second in which the row is put right)

    def test_radars_calls_for_ours(self):
        """Every line of the original in its order; ours: the arrangement before all, the bar before the foot, the choices as Radar's."""
        for mode in ('', 'no pcall'):
            before, after = self.flow(self.game, self.OPEN + 'DOWN DOWN DOWN RIGHT B', mode), self.flow(self.joined, self.OPEN + 'DOWN DOWN DOWN RIGHT B', mode)
            before, after = ([line for line in told if not line.startswith('row ')] for told in (before, after))
            mine = [line for line in after if '_osm' in line or 'root os' in line or ' 71' in line or line.startswith('asks')]
            self.assertEqual([line for line in after if line not in mine], before)
            self.assertEqual(mine[:3], ['play root os', 'setup_button root 71 set_parts_btn_osm', 'decidable root 71 false'])
            self.assertEqual(after[after.index(mine[2]) + 1], 'setup_button root 5 set_footer_area')
            choices = mine[3:-2]
            self.assertEqual(mine[-2:], ['asks true', 'asks false'])
            radar = [line.replace('btns_03', 'btns_osm') for line in before if 'btns_03' in line and not (line.startswith('text') or 'check' in line and before.index(line) > before.index('play root in'))]
            radar = [line for line in radar if not line.startswith(('select', 'check'))]
            self.assertEqual(sorted(line for line in choices if not line.startswith(('select', 'check', 'text'))), sorted(radar))
            sub = 'root/set_parts_sub_btns_osm'
            self.assertEqual([line for line in choices if line.startswith('text')], [f'text {sub}/set_parts_sub_btn_0{k}/set_txt_00 mnu_osm_row_fps_{k}' for k in range(3)])
            self.assertEqual([line for line in choices if line.startswith(('select', 'check'))], [f'select {sub} 1', f'check {sub} 0 false', f'check {sub} 1 true', f'check {sub} 2 false'])

    def test_left_and_right(self):
        """On our row: the next and the one before, round the ends (where the key's repeating stops), with the sound and the looks. One is set, always."""
        there = self.OPEN + 'UP UP '
        self.assertEqual(self.rows(there + 'RIGHT RIGHT RIGHT LEFT LEFT LEFT'), [f'{n} false' for n in (1, 1, 1, 2, 0, 1, 0, 2, 1)])
        got = self.flow(self.joined, there + 'RIGHT RIGHT')
        sub = 'root/set_parts_sub_btns_osm'
        self.assertEqual(got[got.index('step RIGHT'):-1],
                         ['step RIGHT', f'select {sub} 2', f'check {sub} 0 false', f'check {sub} 1 false', f'check {sub} 2 true', 'sound se_system_cursor', 'row 2 false',
                          'step RIGHT', 'ended', f'select {sub} 0', f'check {sub} 0 true', f'check {sub} 1 false', f'check {sub} 2 false', 'sound se_system_cursor', 'row 0 false'])
        self.assertIn('footer mnu_osm_help_fps', got)
        self.assertEqual(self.rows(self.OPEN + 'LEFT RIGHT DOWN DOWN DOWN LEFT RIGHT RIGHT'), ['1 false'] * 9)   # (the cursor on another row: ours stays)

    def test_by_touch(self):
        got = self.flow(self.joined, self.OPEN + 'T 0 W 3 T 2')
        self.assertEqual([line for line in got if line.startswith('row ')], ['row 1 false', 'row 0 false', 'row 0 false', 'row 2 false'])
        self.assertEqual(got.count('select root 71'), 1)                   # (the cursor goes to the row, and is there the second time)
        self.assertEqual(got.count('sound se_system_cursor'), 2)

    def test_put_right_as_the_screen_opens(self):
        """The keys go to our row wherever the cursor is, without a sound, and no row of the game's hears them; the sign is there as long as that is so."""
        for start in range(3):
            data = ml.join_fps_row(self.game, start)
            self.assertEqual(self.rows('W 1 LEFT W 2 RIGHT W 1', data), [f'{n} true' for n in (start, (start - 1) % 3, (start - 1) % 3, start, start)])
        for down in ('', 'DOWN DOWN DOWN '):                               # (on Radar, which would go another way)
            got = self.flow(self.joined, down + 'RIGHT W 36 RIGHT W 5 LEFT W 3 B')
            self.assertEqual([line for line in got if 'btns_03' in line and line.startswith('select')], ['select root/set_parts_sub_btns_03 2'])
            self.assertFalse(any(line.startswith('sound') for line in got))
            self.assertEqual(got[-1], 'dead cancel 2')
        self.assertEqual(self.rows('RIGHT W 36 W 5 RIGHT W 5 LEFT'), ['2 true', '2 true', *['2 false'] * 4])   # (the sign gone: no key counts for a while)
        got = self.flow(self.joined, 'W 60 DOWN DOWN DOWN RIGHT')          # (and then they are the player's again)
        self.assertIn('select root/set_parts_sub_btns_03 0', got)

    def test_never_decided(self):
        self.assertEqual(self.flow(self.joined, self.OPEN + 'UP UP A FORCE')[-1], 'suspended none nil')
        self.assertEqual(self.flow(self.joined, self.OPEN + 'UP UP FORCE DOWN A')[-1], 'dead 5 2')
        self.assertEqual(self.flow(self.joined, self.OPEN + 'UP UP RIGHT B')[-1], 'dead cancel 2')   # (no question, and Radar is what it was)

    def test_the_games_alone(self):
        for mode in ('plain', 'taken'):
            steps = self.OPEN + 'DOWN DOWN DOWN LEFT UP B'
            self.assertEqual(self.flow(self.joined, steps, mode), self.flow(self.game, steps, mode))

    def test_an_error_in_ours(self):
        got = self.flow(self.joined, 'DOWN DOWN DOWN LEFT LEFT B', 'fails')
        self.assertEqual([line for line in got if '_osm' not in line and 'root os' not in line and ' 71' not in line], self.flow(self.game, 'DOWN DOWN DOWN LEFT LEFT B', 'fails'))

    def test_the_players_script(self):
        main = ml.read_script(self.game)
        body = bytearray(self.game[main.at:])
        body[main.upvalues_at - main.at] = 0
        for old, new in ((b'LayoutButtonSelector', b'OpenSmashRowSelector'), (b'ComFrameActor', b'OpenSmashLine')):
            self.assertEqual(len(old), len(new))
            body = body.replace(bytes((len(old) + 1,)) + old, bytes((len(new) + 1,)) + new, 1)
        self.assertIn(bytes(body), self.joined)
        differ = [i for i, (a, b) in enumerate(zip(self.joined, ml.join_fps_row(self.game, 2))) if a != b]
        self.assertEqual(len(differ), 1)                                   # (what it starts at is one number)

    def test_as_the_compiler_reads_it(self):
        with tempfile.TemporaryDirectory() as d:
            Path(d, 'option_melee_top.lc').write_bytes(self.game)
            ml.main(['join', os.path.join(d, 'option_melee_top.lc'), os.path.join(d, 'b.lc'), '--start', '1'])
            self.assertEqual(Path(d, 'b.lc').read_bytes(), self.joined)
            subprocess.run(['luac5.3', '-p', '-l', '-l', os.path.join(d, 'b.lc')], check=True, stdout=subprocess.DEVNULL)
        for f in [g for h in ml.read_script(self.joined).functions[1:] for g in ml.functions_of(h)]:
            self.assertLess(max(i >> 6 & 255 for i in f.code if i & 63 not in (ml.JMP, ml.EQ, ml.LT)), f.stack)
            for at, i in enumerate(f.code):
                if i & 63 == ml.JMP:
                    self.assertLess(at + 1 + (i >> 14) - 131071, len(f.code))
                elif i & 63 == ml.SELF:
                    self.assertLess((i >> 6 & 255) + 1, f.stack)
                elif i & 63 == ml.CALL and i >> 23:
                    self.assertLessEqual((i >> 6 & 255) + (i >> 23), f.stack)

    def test_refused(self):
        for source, word in ((SOURCE.replace('set_footer_area', 'set_header_area'), 'set_footer_area'), (SOURCE.replace('BUTTON_ID_SAVE', 'BUTTON_ID_KEEP'), 'BUTTON_ID_SAVE'),
                             (SOURCE.replace('is_cancelled', 'is_canceled'), 'is_cancelled'), (SOURCE + 'return 1\n', 'does not leave its main()'),
                             (SOURCE + 'function again() return LayoutButtonSelector:new() end\n', 'LayoutButtonSelector is not used')):
            with self.subTest(word=word), self.assertRaises(ml.Error) as e:
                ml.join_fps_row(onl.compiled(source))
            self.assertIn(word, str(e.exception))
        with self.assertRaises(ml.Error):
            ml.join_fps_row(self.game, 3)


@unittest.skipUnless(shutil.which('luac5.3'), 'luac5.3 is not installed')
class Starts(tmb.StartsCase):
    files_ = None

    def game_files(self):
        if Starts.files_ is None:
            row.Scripts.setUpClass()
            top, other = row.Scripts.compiled
            Starts.files_ = {mb.LAYOUT: onl.arc_with(), tmb.MSG: tmb.GAME_TEXT, ml.SCRIPT: top, ml.OTHER_SCRIPT: other, ml.OPTIONS_LAYOUT: opt.options(),
                             ml.OPTIONS_SCRIPT: onl.compiled(opt.SOURCE), ml.FPS_LAYOUT: smash(), ml.FPS_SCRIPT: onl.compiled(SOURCE)}
        return dict(self.files_)

    def begin(self, command='apply', level='1', rows='1', **env):
        """A start with the switch: os_mods.py reads it from the environment, which start() makes from the present one."""
        clean = {k: v for k, v in os.environ.items() if k not in ('SSBU_MENU_ROWS', 'SSBU_OVERLAY', 'SSBU_DISPLAY')}
        with mock.patch.dict(os.environ, clean | ({'SSBU_MENU_ROWS': rows} if rows is not None else {}) | env, clear=True):
            self.start(command, True, level)

    def gives(self, arcropolis, path):
        if not arcropolis:
            return self.reads(path)
        f = self.root / 'mods' / mods.MENU_BUTTON / path
        return f.read_bytes() if f.exists() else None

    def said_of(self):
        got = [line for line in self.said if "the game's Options > Smash:" in line]
        self.assertLessEqual(len(got), 1, self.said)
        return got[0] if got else ''

    def assert_row(self, arcropolis, start=1):
        theirs = self.files_
        self.assertIn('six rows', self.said_of(), self.said)
        self.assertEqual(contents(self.gives(arcropolis, ml.FPS_LAYOUT)), contents(ml.add_fps_row(theirs[ml.FPS_LAYOUT])))
        self.assertEqual(self.gives(arcropolis, ml.FPS_SCRIPT), ml.join_fps_row(theirs[ml.FPS_SCRIPT], start))
        self.assertIn(f'"Show FPS" is made, six rows as large as the game\'s five, 124 apart, at 336, 212, 88, -36, -160, -284; it starts at {("Off", "FPS", "Details")[start]}', self.said_of())
        if arcropolis:
            self.assertIn(ml.FPS_NAME, dict(msbt.read_xmsbt(self.gives(True, mb.TEXT))))
        else:
            self.assertIn('Show FPS'.encode('utf-16-le'), self.reads(tmb.MSG))

    def assert_none(self, arcropolis, why='', layout=None, script=None):
        for path, own in ((ml.FPS_LAYOUT, layout), (ml.FPS_SCRIPT, script)):
            self.assertEqual(self.gives(arcropolis, path), None if arcropolis else own or self.files_[path])
        if not arcropolis:
            self.assertNotIn('Show FPS'.encode('utf-16-le'), self.reads(tmb.MSG))
        self.assertIn(why, self.said_of())
        self.assertEqual(bool(self.said_of()), bool(why))

    def options_made(self, arcropolis):
        return self.gives(arcropolis, ml.OPTIONS_SCRIPT) == ml.join_options(self.files_[ml.OPTIONS_SCRIPT])

    def test_both_routes(self):
        for arcropolis in (False, True):
            if arcropolis:
                self.arcropolis()
            for command in ('vanilla', 'apply', 'apply'):
                self.begin(command)
                self.assert_row(arcropolis)
                self.assertTrue(self.options_made(arcropolis))
            for level, rows in (('1', None), ('1', '0'), ('alone', '1'), ('0', '1')):   # (off unless asked, and only beside the other places)
                self.begin(level=level, rows=rows)
                self.assert_none(arcropolis)
            self.start('vanilla', False, '1')
            self.assert_nothing_left()

    def test_what_is_set_now(self):
        """The row starts at it, also where all is kept as it was made (nothing else is made again for it)."""
        for arcropolis in (False, True):
            if arcropolis:
                self.arcropolis()
            self.put('config/display.ini', b'overlay = 1\r\n')
            self.begin()
            self.assert_row(arcropolis, 1)
            kept = self.root / 'dump/mods/menu_button' / ml.FPS_LAYOUT
            stamp = os.stat(kept).st_mtime_ns
            for text_, env, want in ((b'; overlay = 1\r\noverlay = 2   ; as the menu writes it\r\n', {}, 2), (b'overlay=1\noverlay=0\n', {}, 0), (b'volume = 3\n', {}, 1),
                                     (b'overlay = 0\n', {'SSBU_OVERLAY': '2'}, 1), (b'overlay = 2\n', {'SSBU_OVERLAY': '0'}, 0)):
                self.put('config/display.ini', text_)
                self.begin(**env)
                self.assert_row(arcropolis, want)
                self.assertEqual(os.stat(kept).st_mtime_ns, stamp)

    def test_alone_and_the_others_without_it(self):
        """What stops our row stops nothing else, and is said; a mod's own script or layout is left alone, or taken as it is where it is known."""
        changed = smash(lambda f: f.update({'more.txt': b'a mod of its own'}))
        for files, why in (({ml.FPS_SCRIPT: b'a script of its own'}, 'Theme has a script of its own there'), ({ml.FPS_LAYOUT: b'no layout'}, 'SSBU_MENU_ROWS: ')):
            shutil.rmtree(self.root / 'mods' / 'Theme', ignore_errors=True)
            self.mod('Theme', files)
            for _ in range(2):
                self.begin()
                self.assert_none(False, why, files.get(ml.FPS_LAYOUT), files.get(ml.FPS_SCRIPT))
                self.assertTrue(self.options_made(False))
        shutil.rmtree(self.root / 'mods' / 'Theme')
        self.mod('Theme', {ml.FPS_LAYOUT: changed, ml.OPTIONS_SCRIPT: b'none', ml.OPTIONS_LAYOUT: b'none', mb.LAYOUT: b'no layout'})
        self.begin()
        self.assertTrue(any('left as the shop button' in line for line in self.said))
        self.assertEqual(contents(self.reads(ml.FPS_LAYOUT)), contents(ml.add_fps_row(changed)))
        real = mods.menu_layout
        with mock.patch.object(mods, 'menu_layout', lambda *a: (None, None) if a[-1] == ml.FPS_LAYOUT else real(*a)):
            self.begin()
        self.assertIn('the game has no such screen here', self.said_of())


@unittest.skipUnless(HAVE_CLANG, 'clang is not installed')
class Runtime(unittest.TestCase):
    LEFT, RIGHT = 1 << 12, 1 << 14

    @classmethod
    def setUpClass(cls):
        cls.top = tempfile.mkdtemp(prefix='rows ')
        cls.exe = build(cls.top)

    @classmethod
    def tearDownClass(cls):
        shutil.rmtree(cls.top, ignore_errors=True)

    def game(self, level, **more):
        env = {'SSBU_SHOP_MENU': '1', 'SSBU_MENU_LEVEL': '1', 'SSBU_MENU_ROWS': '1'} | more
        m = Menu(self.exe, self.top, files={'display.ini': f'overlay = {level}\n'}, **env)
        self.addCleanup(lambda: (m.p.kill(), m.p.wait(), m.p.stdin.close(), m.p.stdout.close()))
        m.ok('frame 0')
        if level:
            m.ok('f1')
        self.assertEqual(self.reads(m, '-', 1), (0, min(level, 1)))
        return m

    def reads(self, m, signs, n):
        m.ok(f'sign {signs}')
        keys, level = m.ask(f'reads {n}').split()[1:]
        return int(keys, 16), int(level)

    def kept(self, m):
        return re.search(r'^overlay\s*=\s*(\w+)', m.file('display.ini'), re.M)[1]

    def test_a_change_sets_it(self):
        m = self.game(1)
        self.assertEqual(self.reads(m, 26, 30), (0, 1))
        for sign, level in ((27, 2), (25, 0), (26, 1), (27, 2)):           # (at once, but for the frames a value has to stand)
            self.assertEqual(self.reads(m, sign, 5), (0, {2: 1, 0: 2, 1: 0}[level]))
            self.assertEqual(self.reads(m, sign, 6), (0, level))
            self.assertEqual(self.kept(m), str(level))

    def test_what_it_says_at_first_does_not(self):
        """The row opens on a value that is not true and nothing puts it right: kept as it is, each time the screen comes; then the player sets one."""
        m = self.game(1)
        for _ in range(2):
            self.assertEqual(self.reads(m, 25, 40), (0, 1))
            self.assertEqual(self.reads(m, '-', 10), (0, 1))
            self.assertEqual(self.reads(m, 27, 40), (0, 1))                # (the screen went between the two: that is no change)
            self.assertEqual(self.reads(m, '-', 10), (0, 1))
        self.assertEqual(self.kept(m), '1')
        self.reads(m, 25, 20)
        self.assertEqual(self.reads(m, 26, 20), (0, 1))
        self.assertEqual(self.reads(m, 25, 20), (0, 0))
        self.assertEqual(self.kept(m), '0')

    def test_put_right(self):
        """While the row asks: the key that brings it to what is true, held until it is there; no value it goes through is a change."""
        for level, sign, key, there in ((1, 25, self.RIGHT, 26), (1, 27, self.LEFT, 26), (0, 27, self.RIGHT, 25), (0, 26, self.LEFT, 25)):
            m = self.game(level)
            self.assertEqual(self.reads(m, sign, 5), (0, level))           # (the screen comes, the row does not ask yet)
            self.assertEqual(self.reads(m, f'{sign} 28', 3), (key, level))
            self.assertEqual(self.reads(m, f'{there} 28', 1)[1], level)
            self.assertEqual(self.reads(m, f'{there} 28', 30), (0, level))
            self.assertEqual(self.reads(m, there, 30), (0, level))
            self.assertEqual(self.kept(m), str(level))
            self.assertEqual(self.reads(m, 27, 20), (0, 2))                # (and then the player's)
            self.assertEqual(self.kept(m), '2')

    def test_f1_and_the_screen_again(self):
        m = self.game(1)
        self.assertEqual(self.reads(m, '26 28', 10), (0, 1))
        self.reads(m, 26, 20)
        m.ok('f1')
        self.assertEqual(self.reads(m, 26, 20), (0, 0))                    # (with the screen open: the row stays, the display too)
        self.reads(m, '-', 10)
        self.assertEqual(self.reads(m, '26 28', 4), (self.LEFT, 0))        # (opened again: put right)
        self.assertEqual(self.reads(m, '25 28', 20)[1], 0)
        self.assertEqual(self.reads(m, 25, 20), (0, 0))
        self.assertEqual(self.kept(m), '1')                                # (F1 is not saved, and nor is this)

    def test_a_press_nobody_hears(self):
        """It is let go and tried again, and ends with the sign."""
        m = self.game(1)
        got = [self.reads(m, '25 28', 1)[0] for _ in range(40)]
        presses = ''.join('x' if k else '.' for k in got)
        self.assertRegex(presses, r'^\.{2,3}x{12}\.{8}x{12}\.')
        self.assertEqual(self.reads(m, 25, 4)[1], 1)
        self.assertEqual(self.reads(m, 25, 30), (0, 1))

    def test_off_unless_asked(self):
        for env in ({'SSBU_MENU_ROWS': '0'}, {'SSBU_MENU_LEVEL': 'alone'}, {'SSBU_SHOP_MENU': '0'}):
            m = self.game(1, **env)
            self.assertEqual(self.reads(m, '25 28', 30), (0, 1))
            self.reads(m, 25, 20)
            self.assertEqual(self.reads(m, 27, 20), (0, 1))
            self.assertEqual(self.kept(m), '1')


if __name__ == '__main__':
    unittest.main()
