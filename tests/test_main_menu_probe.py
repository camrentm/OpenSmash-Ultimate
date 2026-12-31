"""tools/dev/main_menu_probe.py, the summary of the main menu's files: made-up layouts, animations, pictures and scripts
of the game's formats, no game data.
  - compiled Lua 5.3 put together here by its published format, with numbers of 4 and of 8 bytes: constants of every
    kind, short and long strings, functions in functions, with and without debug names;
  - names followed through the registers: globals, fields, methods, upvalues, a register that two ways leave different;
  - damaged scripts and layouts refused, not read past;
  - the layout: the selector's tree with places, sizes, parts and pictures; the animations' panes; the pictures' sizes;
  - --full's extras: calls with their arguments, tables key by key, text panes' labels (never a text), what a part is
    given, groups, a pane's own data moved by an animation, the pictures an animation shows and the keys of the two that open and close Games & More;
  - the colours of the backgrounds' pictures;
  - other screens (--scenes, --scene): the files of a made-up path table by name, by hash and by size; a group, one screen, one
    that is not there; no text of a script's told;
  - the lines kept to a few hundred without --full, and no path of the player's in them;
  - where luac5.3 is installed: the same summary for a script it compiled, stripped or not."""
import contextlib
import io
import os
import random
import shutil
import struct
import subprocess
import sys
import tempfile
import unittest
from unittest import mock

ROOT = os.path.dirname(os.path.dirname(os.path.abspath(__file__)))
sys.path.insert(0, os.path.join(ROOT, 'tools', 'dev'))
sys.path.insert(0, os.path.join(ROOT, 'tools'))
import arc  # noqa: E402
import css_layout  # noqa: E402
import main_menu_probe as probe  # noqa: E402
import menu_button as mb  # noqa: E402
import menu_level as ml  # noqa: E402
import nca  # noqa: E402
from test_css_layout import content, pane, section, tag, target  # noqa: E402
from test_menu_button import bntx  # noqa: E402


# ---- compiled Lua, by hand -------------------------------------------------------------------------------
def abc(op, a=0, b=0, c=0):
    return op | a << 6 | c << 14 | b << 23


def abx(op, a, bx):
    return op | a << 6 | bx << 14


def jump(op, a, by):
    return abx(op, a, by + 131071)


K = 0x100   # (an operand that is a constant)


def string(s):
    if s is None:
        return b'\0'
    raw = s.encode()
    size = len(raw) + 1
    return (bytes([size]) if size < 0xFF else b'\xff' + struct.pack('<Q', size)) + raw


def dump(f, number, names=False):
    """A function: dict(code, constants, upvalues, functions, params)."""
    out = string('@made up') + struct.pack('<iiBBB', 1, 9, f.get('params', 0), 0, 20)
    out += struct.pack(f"<i{len(f['code'])}I", len(f['code']), *f['code'])
    out += struct.pack('<i', len(f.get('constants', ())))
    for c in f.get('constants', ()):
        if c is None:
            out += b'\0'
        elif isinstance(c, bool):
            out += bytes((1, c))
        elif isinstance(c, float):
            out += b'\x03' + struct.pack({4: '<f', 8: '<d'}[number], c)
        elif isinstance(c, int):
            out += b'\x13' + struct.pack({4: '<i', 8: '<q'}[number], c)
        else:
            out += (b'\x04' if len(c) <= 40 else b'\x14') + string(c)
    ups = f.get('upvalues', ())
    out += struct.pack('<i', len(ups)) + b''.join(bytes(u) for u in ups)
    out += struct.pack('<i', len(f.get('functions', ()))) + b''.join(dump(g, number, names) for g in f.get('functions', ()))
    if not names:
        return out + bytes(12)
    out += struct.pack(f"<{len(f['code']) + 1}i", len(f['code']), *([1] * len(f['code'])))
    out += struct.pack('<i', 1) + string('self') + struct.pack('<ii', 0, 1)
    return out + struct.pack('<i', len(ups)) + b''.join(string('named') for _ in ups)


def script(main, number=4, names=False):
    test = struct.pack('<if' if number == 4 else '<qd', 0x5678, 370.5)
    return b'\x1bLua\x53\0' + probe.LUA_DATA + bytes((4, 8, 4, number, number)) + test + b'\x01' + dump(main, number, names)


LONG = 'set_parts_btn_' + 'x' * 300
# function Layer:decide(n)  local c = common  if n then c.show_eshop(n) else c.other() end  (same call after both)  end
DECIDE = dict(params=2, upvalues=[(1, 0), (0, 0)], constants=['show_eshop', 'other', 'view', 'play', 'anim_in'], code=[
    abc(probe.GETUPVAL, 2, 0),
    abc(probe.TEST, 1, 0, 0), jump(probe.JMP, 0, 4),
    abc(probe.GETTABLE, 3, 2, K | 0), abc(probe.MOVE, 4, 1), abc(probe.CALL, 3, 2, 1), jump(probe.JMP, 0, 2),
    abc(probe.GETTABLE, 3, 2, K | 1), abc(probe.CALL, 3, 1, 1),
    abc(probe.GETTABLE, 3, 0, K | 2), abc(probe.SELF, 3, 3, K | 3), abx(probe.LOADK, 5, 4), abc(probe.CALL, 3, 3, 1),
    abc(probe.RETURN, 0, 1)])
# function pick(x)  local f = x and a or b  f()  (either: not known)
PICK = dict(params=1, upvalues=[(0, 0)], constants=['a', 'b'], code=[
    abc(probe.TEST, 0, 0, 0), jump(probe.JMP, 0, 2),
    abc(probe.GETTABUP, 1, 0, K | 0), jump(probe.JMP, 0, 1),
    abc(probe.GETTABUP, 1, 0, K | 1), abc(probe.CALL, 1, 1, 1), abc(probe.RETURN, 0, 1)])
# common = require('common_x') (a local); Layer = {}; function Layer.decide; a local function; return Layer
MAIN = dict(upvalues=[(1, 0)], constants=['require', 'common_x', 'Layer', 'decide', 1.5, 77, None, True, LONG],
            functions=[DECIDE, PICK], code=[
    abc(probe.GETTABUP, 0, 0, K | 0), abx(probe.LOADK, 1, 1), abc(probe.CALL, 0, 2, 2),
    abc(probe.NEWTABLE, 1), abc(probe.SETTABUP, 0, K | 2, 1),
    abc(probe.GETTABUP, 1, 0, K | 2), abx(probe.CLOSURE, 2, 0), abc(probe.SETTABLE, 1, K | 3, 2),
    abx(probe.CLOSURE, 2, 1), abc(probe.GETTABUP, 3, 0, K | 2), abc(probe.RETURN, 3, 2), abc(probe.RETURN, 0, 1)])


class Script(unittest.TestCase):
    def test_every_part_is_read(self):
        for number in (4, 8):
            for names in (False, True):
                main = probe.read_script(script(MAIN, number, names))
                self.assertEqual(main.constants, MAIN['constants'])
                self.assertEqual(list(main.code), MAIN['code'])
                self.assertEqual([len(f.code) for f in main.functions], [14, 7])
                self.assertEqual(main.functions[0].upvalues, [(1, 0), (0, 0)])
                self.assertEqual(main.functions[0].params, 2)

    def test_names(self):
        found = probe.functions(probe.read_script(script(MAIN)))
        self.assertEqual([(n, parent, name) for n, parent, name, _f in found], [(0, None, '(main)'), (1, 0, 'Layer.decide'), (2, 0, None)])
        main, decide, pick = (f for *_n, f in found)
        self.assertEqual((list(main.calls), list(main.sets), list(main.returns)), (['require'], ['Layer'], ['Layer']))
        self.assertEqual(decide.calls, {"require('common_x').show_eshop": 1, "require('common_x').other": 1, 'arg1.view:play': 1})
        self.assertEqual(pick.calls, {'?': 1})
        # with its names kept, an upvalue nothing is known of has its own
        found = probe.functions(probe.read_script(script(dict(MAIN, code=[abx(probe.CLOSURE, 5, 0), abc(probe.RETURN, 0, 1)]), names=True)))
        self.assertIn('named.show_eshop', found[1][3].calls)

    def test_loop_ends(self):
        # (n = n.next, again and again: what n is called may not grow for ever)
        loop = dict(params=1, upvalues=[(1, 0)], constants=['next'], code=[
            abc(probe.TEST, 0, 0, 0), jump(probe.JMP, 0, 2), abc(probe.GETTABLE, 0, 0, K | 0), jump(probe.JMP, 0, -4),
            abc(probe.CALL, 0, 1, 1), abc(probe.RETURN, 0, 1)])
        f = probe.read_script(script(loop))
        probe.follow(f, ['_ENV'])
        self.assertEqual(f.calls, {'?': 1})

    def test_damaged(self):
        good = script(MAIN)
        for bad in (good[:-1], good + b'\0', good[:40], b'\x1bLua\x51' + good[5:], good[:6] + b'\0' + good[7:],
                    good[:12] + b'\x03' + good[13:], good[:17] + b'\0' + good[18:]):
            with self.assertRaises(probe.Error):
                probe.read_script(bad)
        rng = random.Random(1)
        for _ in range(1500):
            data = bytearray(good)
            for _k in range(rng.randint(1, 3)):
                data[rng.randrange(len(data))] = rng.randrange(256)
            try:
                probe.functions(probe.read_script(bytes(data)))
            except (probe.Error, struct.error, ValueError, IndexError):
                pass   # (what the tool says as "not read")


# ---- the layout --------------------------------------------------------------------------------------------
def flyt():
    mat = b'panel'.ljust(28, b'\0') + struct.pack('<I', 1) + bytes((0, 2, 4, 8)) + bytes(8) + struct.pack('<HBB', 1, 0, 0)
    secs = [section(b'lyt1', struct.pack('<B3x4f', 1, 1920.0, 1080.0, 0.0, 0.0) + b'menu_top\0\0\0\0'),
            section(b'txl1', struct.pack('<HHII', 2, 0, 8, 14) + b'other\0icon^s\0\0\0\0'),
            section(b'mat1', struct.pack('<HHI', 1, 0, 16) + mat),
            pane(b'pan1', 'RootPane'), section(b'pas1', b''), pane(b'pan1', 'elsewhere'), pane(b'pan1', 'selector_00'), section(b'pas1', b''),
            pane(b'prt1', 'set_parts_btn_00', struct.pack('<Iff', 1, 1.0, 1.0) + b'inner'.ljust(0x28, b'\0') + b'menu_btn\0\0\0\0'),
            pane(b'pic1', 'icon', bytes(16) + struct.pack('<HH', 0, 0)), section(b'pae1', b''), section(b'pae1', b'')]
    body = b''.join(secs)
    return b'FLYT' + struct.pack('<HHIIHH', 0xFEFF, 0x14, 0x09000000, 0x14 + len(body), len(secs), 0) + body


def flan(names, frames=30):
    conts = [content(n, [tag(b'FLPA', [target(0, 2, 5.0)]), tag(b'FLVI', [])]) for n in names]
    offs, pos = [], 0x14 + 4 * len(conts)
    for c in conts:
        offs.append(pos)
        pos += len(c)
    body = section(b'pai1', struct.pack('<HBBHHI', frames, 1, 0, 0, len(conts), 0x14) + struct.pack(f'<{len(conts)}I', *offs) + b''.join(conts))
    return b'FLAN' + struct.pack('<HHIIHH', 0xFEFF, 0x14, 0x09000000, 0x14 + len(body), 1, 0) + body


def archive(more=()):
    return css_layout.sarc_write([('blyt/menu_top.bflyt', flyt(), 16), ('anim/menu_top_anim_in.bflan', flan(['set_parts_btn_00', 'icon']), 16),
                                  (mb.TEXTURES, bntx([('icon^s', mb.BC4_UNORM, 64, 32, 1, 1)]), 0x1000), *more])


def run(*args):
    out = io.StringIO()
    with contextlib.redirect_stdout(out):
        code = probe.main(list(args))
    return code, out.getvalue()


class Tool(unittest.TestCase):
    def setUp(self):
        folder = tempfile.TemporaryDirectory()
        self.addCleanup(folder.cleanup)
        self.folder = folder.name

    def file(self, name, data):
        path = os.path.join(self.folder, name)
        with open(path, 'wb') as f:
            f.write(data)
        return path

    def test_layout(self):
        code, text = run(self.file('layout.arc', archive()))
        self.assertEqual(code, 0)
        self.assertIn('menu_top: 1920x1080, 4 of 5 panes', text)
        self.assertIn('      set_parts_btn_00 prt1 (-864, 415) 144x80 -> menu_btn (sets its inner)', text)
        self.assertIn('icon pic1 (-864, 415) 144x80 = icon^s', text)
        self.assertNotIn('elsewhere', text)
        self.assertIn('menu_top anim_in 30 loop: set_parts_btn_00[PA+VI] icon[PA+VI]', text)
        self.assertIn('icon^s 64x32 0x1d01', text)
        self.assertIn('elsewhere pan1', run(self.file('layout.arc', archive()), '--full')[1])

    def test_full_layout(self):
        def text(name, label, words):
            fixed = bytearray(0x58)   # (what a text pane has after the common part, 0x54 bytes: up to its strings)
            struct.pack_into('<I', fixed, 0x10, 0x54 + len(fixed) + len(label) + 1)
            struct.pack_into('<I', fixed, 0x2C, 0x54 + len(fixed))
            fixed[0x5E - 0x54] = 0x11
            struct.pack_into('<2f', fixed, 0x70 - 0x54, 30.0, 36.0)
            struct.pack_into('<2f8x8B', fixed, 0x84 - 0x54, 3.0, -4.0, 0, 0, 0, 255, 1, 2, 3, 4)
            raw = bytes(fixed) + label.encode() + b'\0' + words.encode('utf-16-le') + b'\0\0'
            return pane(b'txt1', name, raw + bytes(-len(raw) % 4))

        def own(name, at):
            return name.encode().ljust(24, b'\0') + bytes(4) + struct.pack('<III', at, 0, 0)
        inner = bytes(text('txt_on', 'mnu_label_in', 'words in a part'))
        head = struct.pack('<Iff', 2, 1.0, 1.0) + own('txt_on', 0x54 + 12 + 80 + 12) + own('null_nul', 0)
        part = pane(b'prt1', 'set_parts_btn_01', head + b'menu_btn'.ljust(12, b'\0') + inner)
        data = section(b'usd1', struct.pack('<HHIIHBB', 1, 0, 12, 20, 9, 0, 0) + b'msg_key\0' + b'mnu_value\0\0\0')
        group = section(b'grp1', b'G_other'.ljust(34, b'\0') + struct.pack('<H', 1) + b'txt_top'.ljust(24, b'\0'))
        turned = bytearray(pane(b'pan1', 'a_turned_pane'))
        struct.pack_into('<4f', turned, 52, 5.0, 0, 0, -30.0)
        secs = [pane(b'pan1', 'selector_00'), turned, text('txt_top', 'mnu_label', 'secret words'), data, part, group]
        body = b''.join(bytes(s) for s in secs)
        lyt = b'FLYT' + struct.pack('<HHIIHH', 0xFEFF, 0x14, 0x09000000, 0x14 + len(body), len(secs), 0) + body
        path = self.file('layout.arc', archive([('blyt/other.bflyt', lyt, 16)]))
        full = run(path, '--full')[1]
        for line in ('txt_top drawn: flags 0x11, shadow (3, -4) 000000ff 01020304, material ?, letters 30x36', 'a_turned_pane turned (0, 0, -30), depth 5',
                     'txt_top text mnu_label', 'txt_top data msg_key=mnu_value', 'set_parts_btn_01 sets txt_on: text mnu_label_in',
                     'set_parts_btn_01 sets null_nul: place', 'group G_other: txt_top'):
            self.assertIn('    . ' + line + '\n', full)
        self.assertNotIn('words', full)
        self.assertNotIn('    . ', run(path)[1])

    def test_full_colours(self):
        """The backgrounds' and the menu's own: corners and materials as the file has them, a part's pictures too, and only there."""
        import test_menu_row as row
        path = self.file('layout.arc', row.menu_arc())
        full = run(path, '--full')[1]
        self.assertIn('    . coloured bg_00: corners ff5a00ff ff5a00ff ffc896c8 ffc896c8, material 2 colours 09080700 ffffffff\n', full)
        self.assertIn('    . coloured set_parts_btn_eshop/icon_sdw (01000000): corners ff5a00ff', full)
        self.assertIn('    . coloured online_crs eshop_crs eshop_glow: ', full)   # (alike: one line)
        self.assertEqual(full.count('. coloured pic_00: '), 2)
        self.assertNotIn('coloured icon_off', full)
        self.assertNotIn('coloured', run(path)[1])

    def test_full_animations(self):
        def anim(content_of, pictures=(), group=None):
            names = b''.join(p.encode() + b'\0' for p in pictures)
            offs = [4 * len(pictures) + sum(len(q) + 1 for q in pictures[:i]) for i in range(len(pictures))]
            head = struct.pack(f'<{len(pictures)}I', *offs) + names
            head += bytes(-len(head) % 4)
            at = 0x14 + len(head)
            pai = section(b'pai1', struct.pack('<HBBHHI', 20, 0, 0, len(pictures), 1, at) + head + struct.pack('<I', at + 4) + content_of)
            pat = section(b'pat1', struct.pack('<HHII', 0, 1, 32, 36) + bytes(12) + b'an\0\0' + group.encode().ljust(36, b'\0')) if group else b''
            body = pat + pai
            return b'FLAN' + struct.pack('<HHIIHH', 0xFEFF, 0x14, 0x09000000, 0x14 + len(body), 2 if group else 1, 0) + body
        step = struct.pack('<BBBBHHI', 0, 0, 1, 0, 1, 0, 12) + struct.pack('<fHH', 0.0, 1, 0)
        shows = anim(content('preview', [tag(b'FLTP', [step])]), ['one^u', 'two^u'])
        moves = anim(content('menu_anim', [tag(b'FLPA', [target(1, 2, 5.0)])]), group='G_other')
        look = anim(content('txt_on', [tag(b'FLFS', [target(6, 2, 0.0)])]), group='a_name_of_a_group_all_28_wide')
        path = self.file('layout.arc', archive([('anim/menu_top_select_two.bflan', shows, 16), ('anim/menu_top_BlinkOff.bflan', look, 16),
                                                ('anim/menu_top_appear_other_top.bflan', moves, 16)]))
        full = run(path, '--full')[1]
        self.assertIn('    . preview shows two^u\n', full)
        self.assertIn('    . groups: G_other\n    . menu_anim PA1 0:5\n', full)
        self.assertIn('    . groups: a_name_of_a_group_all_28_wid\n    . txt_on FS6 0:0\n', full)   # (as far as its place goes)
        self.assertNotIn('icon PA0', full)   # (only the two animations asked about have their keys told)

    def test_a_panes_own_data_in_an_animation(self):
        """What it does to a pane's own data has its tags 4 bytes later than a pane's or a material's (the Vault's replay window has
        such buttons: their looks were not read). tools/menu_level.py copies and adds to such an animation whole."""
        def data_of(name, targets):
            return name.encode().ljust(28, b'\0') + struct.pack('<BBxxII', 1, 2, 36, 5) + tag(b'FLEU', targets)
        conts = [content('icon_on', [tag(b'FLVC', [target(16, 2, 255.0)])]), data_of('set_txt', [target(0, 2, 7.0), target(1, 2, 8.0)]),
                 content('set_txt', [tag(b'FLPA', [target(1, 2, 9.0)])])]
        offs = [0x14 + 12 + sum(map(len, conts[:i])) for i in range(3)]
        pai = section(b'pai1', struct.pack('<HBBHHI', 0, 0, 0, 0, 3, 0x14) + struct.pack('<3I', *offs) + b''.join(conts))
        anim = b'FLAN' + struct.pack('<HHIIHH', 0xFEFF, 0x14, 0x09000000, 0x14 + len(pai), 1, 0) + pai
        want = [('icon_on', 'VC', 16, [(0.0, 255.0)]), ('set_txt', 'EU', 0, [(0.0, 7.0)]), ('set_txt', 'EU', 1, [(0.0, 8.0)]), ('set_txt', 'PA', 1, [(0.0, 9.0)])]
        self.assertEqual(probe.animation_keys(anim)[0], want)
        self.assertEqual([m[1:] for m in probe.read_animation(anim)[2]], [('pane', ['VC']), ('data', ['EU']), ('pane', ['PA'])])
        path = self.file('layout.arc', archive([('anim/menu_top_BlinkOn.bflan', anim, 16)]))
        full = run(path, '--full')[1]
        self.assertIn('icon_on[VC] d:set_txt[EU] set_txt[PA]', full)
        self.assertNotIn('not read', full)
        self.assertNotIn('icon_on VC16', full)
        scene = self.with_paths({'ui/layout/menu/option_top/option_top/layout.arc': archive([('anim/menu_top_BlinkOn.bflan', anim, 16)])},
                                '--scene', 'option_top', '--full')[1]
        self.assertIn('    . icon_on VC16 0:255\n', scene)   # (of another screen: all a button shows only while it is picked)
        self.assertEqual(list(ml.place_keys(anim)[1]), [('set_txt', 1)])
        self.assertEqual(ml.anim_contents(anim, 'set_txt'), conts[1:])
        more = ml.anim_with(anim, [ml.shown_as('other', 3.0)])
        self.assertEqual(probe.animation_keys(more)[0], want + [('other', 'VC', 16, [(0.0, 3.0)])])

    def test_full_script(self):
        table = dict(params=1, upvalues=[(1, 0)], constants=['buttons', 'parts', 'pane_a', 'state', 'STATE_X', 'setup', 7], code=[
            abc(probe.NEWTABLE, 1, 0, 1), abc(probe.NEWTABLE, 2, 0, 2), abc(probe.SETTABLE, 2, K | 1, K | 2),
            abc(probe.GETTABUP, 3, 0, K | 4), abc(probe.SETTABLE, 2, K | 3, 3), abc(probe.SETTABLE, 1, K | 6, 2),
            abc(probe.SETTABLE, 0, K | 0, 1),
            abc(probe.GETTABUP, 1, 0, K | 3), abc(probe.SELF, 1, 1, K | 5), abc(probe.GETTABUP, 3, 0, K | 4), abc(probe.LOADBOOL, 4, 1),
            abc(probe.LOADNIL, 5, 0), abc(probe.CALL, 1, 5, 1), abc(probe.RETURN, 0, 1)])
        path = self.file('a.lc', script(table))
        full = run(path, '--full')[1]
        self.assertIn('each call: state:setup(STATE_X, true, nil)\n', full)
        self.assertIn("tables: t0 {7: t1}, t1 {'parts': 'pane_a', 'state': STATE_X}, arg1.buttons = t0\n", full)
        self.assertNotIn('tables: ', run(path)[1])

    def test_script_and_no_paths(self):
        code, text = run(self.file('top.lc', script(MAIN)), self.file('mod.lua', b'-- a mod\n'))
        self.assertEqual(code, 0)
        self.assertIn('== top.lc: 3 functions, 33 instructions, numbers of 4 bytes', text)
        self.assertIn('f1 in f0 Layer.decide(2) 14 instructions', text)
        self.assertIn('the others (number, name, instructions): f2 ? 7', text)
        self.assertIn('mod.lua: 9 bytes, Lua source', text)
        self.assertNotIn(self.folder, text)
        self.assertNotIn('made up', text)

    def test_a_bad_file_does_not_stop_the_rest(self):
        flat = css_layout.sarc_write([('blyt/broken.bflyt', b'FLYT' + bytes(8), 16)])
        code, text = run(self.file('a.lc', script(MAIN)[:60]), self.file('b.arc', flat), self.file('c.lc', script(MAIN)))
        self.assertEqual(code, 1)
        self.assertIn('a.lc: not read', text)
        self.assertIn('not read: blyt/broken.bflyt', text)
        self.assertIn('c.lc: 3 functions', text)

    def test_out_of_the_games_data(self):
        have = {mb.LAYOUT: archive(), probe.SCRIPTS[1]: script(MAIN)}
        asked = []
        with mock.patch.object(nca, 'RomfsImage', lambda cfg: asked.append(cfg)), \
                mock.patch.object(nca, 'romfs_entries', lambda image: [('data.arc', 64, 1)]), \
                mock.patch.object(arc, 'Arc', lambda read: mock.Mock(get=have.get)):
            code, text = run('--romfs-cfg', 'some.cfg')
        self.assertEqual((code, asked), (1, ['some.cfg']))   # (1: two of the scripts are not there, and that is said)
        self.assertIn('menu_top: 1920x1080', text)
        self.assertIn(probe.SCRIPTS[1] + ': 3 functions', text)
        self.assertEqual(text.count("the game's data has no such file"), 2)
        with mock.patch.object(nca, 'RomfsImage', lambda cfg: None), \
                mock.patch.object(nca, 'romfs_entries', lambda image: [('data.arc', 64, 1)]), \
                mock.patch.object(arc, 'Arc', lambda read: mock.Mock(get={p: script(MAIN) for p in probe.MORE_SCRIPTS}.get)):
            text = run('--romfs-cfg', 'some.cfg', '--full')[1]
        self.assertTrue(all(p + ': 3 functions' in text for p in probe.MORE_SCRIPTS))

    def with_paths(self, files, *args):
        """The probe run over a data.arc with `files`, {path: bytes}: its path table and what it gives for each."""
        def parts(path):
            folder, leaf = path.rsplit('/', 1)
            return [arc.hash40(p) for p in (path, leaf.rsplit('.', 1)[1], folder + '/', leaf)]
        # (each hash with an index of the table's in the bits above it, as the game has them)
        table = b''.join(struct.pack('<4Q', *(h | (i + 5) << 40 for h in parts(p))) for i, p in enumerate(files))
        by_hash = {arc.hash40(p): (0, 1, len(data), True) for p, data in files.items()}
        by_name = files | {arc.hash40(p): data for p, data in files.items()}
        data_arc = mock.Mock(get=by_name.get, locate=by_hash.get, t=b'before' + table, tab={'paths': (6, 32, len(files))})
        with mock.patch.object(nca, 'RomfsImage', lambda cfg: None), \
                mock.patch.object(nca, 'romfs_entries', lambda image: [('data.arc', 64, 1)]), \
                mock.patch.object(arc, 'Arc', lambda read: data_arc):
            return run('--romfs-cfg', 'some.cfg', *args)

    def test_scenes(self):
        new, elsewhere = 'ui/script/menu/option/made_up_name.lc', 'ui/script/made_up/other.lc'
        far = 'ui/layout/menu/made_up/made_up/layout.arc'
        code, text = self.with_paths({
            'ui/script/menu/option/option_top.lc': bytes(321), new: bytes(12), elsewhere: bytes(77), far: bytes(99),
            'ui/layout/menu/option_top/option_top/layout.arc': bytes(4567), 'ui/layout/patch/colle_replay_edit/colle_replay_edit/layout.arc': bytes(8),
            'fighter/made_up/model.numdlb': bytes(5)}, '--scenes')
        self.assertEqual(code, 0)
        self.assertIn(f'== ui/script/menu/option: 2 files (name or hash, bytes)\n  option_top.lc 321, {arc.hash40(new):#012x} 12\n', text)
        self.assertIn('  not there: option_melee_top.lc, ', text)
        self.assertIn(f'== compiled scripts in other folders: 1 (hash, bytes)\n  {arc.hash40(elsewhere):#012x} 77\n', text)
        self.assertIn('== layout archives: 3, of them named here 2 (name, bytes)\n  option_top 4567, colle_replay_edit (patch) 8\n', text)
        self.assertIn(f'== the other layout archives: 1 (hash, bytes)\n  {arc.hash40(far):#012x} 99\n', text)
        self.assertNotIn('more lines', text)
        self.assertNotIn('main_menu_top', text)          # (the main menu itself is not told)
        self.assertNotIn(' 5\n', text)

    def test_scene(self):
        says = dict(upvalues=[(1, 0)], constants=['print_log', 'A sentence, not a name', 'a_name'], code=[
            abc(probe.GETTABUP, 0, 0, K | 0), abx(probe.LOADK, 1, 1), abx(probe.LOADK, 2, 2), abc(probe.CALL, 0, 3, 1), abc(probe.RETURN, 0, 1)])
        screen, replay = 'ui/layout/menu/colle_popup/colle_popup/layout.arc', 'ui/script/menu/main/main_menu_layer_replay.lc'
        files = {screen: archive([('anim/menu_top_lay_01.bflan', flan(['icon']), 16)]), replay: script(says),
                 mb.LAYOUT: archive(), probe.SCRIPTS[0]: script(MAIN)}
        code, text = self.with_paths(files, '--scene', 'replays', '--full')
        self.assertEqual(code, 0)
        self.assertIn(f'== screen {screen}: {len(files[screen])} bytes', text)
        self.assertIn('    . icon PA0 0:5', text)        # (where lay_01 puts things: how the window looks with fewer buttons)
        self.assertIn(f'== {replay}: 1 functions', text)
        self.assertIn("each call: print_log('(22 characters)', 'a_name')", text)
        self.assertNotIn('sentence', text)
        self.assertNotIn(probe.SCRIPTS[0], text)
        # one of them by its own name, twice asked for and told once; one that is not there; both kinds of question at once
        code, text = self.with_paths(files, '--scene', 'colle_popup', '--scene', 'replays', '--scene', 'made_up', '--scenes')
        self.assertEqual(code, 1)
        self.assertEqual(text.count('== screen '), 1)
        self.assertIn("== made_up: not read: the game's data has no such file", text)
        self.assertIn('colle_popup ', text)
        # every group's screens are looked for, and each is one that --scenes knows
        text = self.with_paths(files, '--scene', 'all')[1]
        for name in (n for names in probe.GROUPS.values() for n in names.split()):
            self.assertIn(name, probe.SCENES + ' '.join(probe.SCRIPT_FOLDERS.values()).split())
            self.assertIn(name, text)
        # a mod's own file beside them is told as ever
        self.assertIn("'A sentence, not a name'", self.with_paths(files, self.file('mod.lc', script(says)), '--scene', 'colle_popup')[1])

    def test_the_programs_names(self):
        """Made-up program: a name whose code gives a function beside it, one in a table before its function, one nobody has."""
        import nso
        text, rodata, data = nso.Segment('text', 0, 0x1000), nso.Segment('rodata', 0x1000, 0x1000), nso.Segment('data', 0x2000, 0x1000)
        image = bytearray(0x3000)

        def adrp_add(at, reg, to):
            by = (to >> 12) - (at >> 12)
            struct.pack_into('<II', image, at, 0x90000000 | (by & 3) << 29 | (by >> 2 & 0x7FFFF) << 5 | reg, 0x91000000 | (to & 0xFFF) << 10 | reg << 5 | reg)
        for at, name in ((0x1010, b'update_made_up'), (0x1030, b'get_made_up'), (0x1050, b'other_made_up'), (0x1070, b'not_asked_for')):
            image[at:at + len(name)] = name
        adrp_add(0x100, 1, 0x1010)
        adrp_add(0x10C, 2, 0x400)
        adrp_add(0x800, 3, 0x500)                # (far from the name: not told)
        program = mock.Mock(image=image, text=text, rodata=rodata, data=data,
                            relocs=[(0x2100, 1027, 0, 0x1030), (0x2108, 1027, 0, 0x600), (0x2200, 1027, 0, 0x1030), (0x2208, 1027, 0, 0x1070)])
        with mock.patch.object(nso, 'Module', lambda path: program):
            code, text = self.with_paths({'ui/script/made_up/other.lc': script(MAIN)}, '--find', 'MADE_UP', '--program', 'some_file')
        self.assertEqual(code, 0)
        self.assertIn('  0x1010 update_made_up: 0x104\n      near: 0x400\n', text)
        self.assertIn('  0x1030 get_made_up:\n      table: 0x2100 -> 0x600, 0x2200\n', text)
        self.assertIn('  0x1050 other_made_up: nowhere by itself', text)
        self.assertNotIn('0x500', text)
        self.assertNotIn('not_asked_for', text)

    def test_length(self):
        many = [(f'anim/menu_top_select_{k:03d}.bflan', flan([f'pane_{j}' for j in range(20)]), 16) for k in range(300)]
        big = dict(MAIN, functions=[DECIDE, PICK] + [DECIDE] * 300)
        args = [self.file('layout.arc', archive(many))] + [self.file(f'{k}.lc', script(big)) for k in range(3)]
        _code, short = run(*args)
        _code, full = run(*args, '--full')
        self.assertLess(len(short.splitlines()), 500)
        self.assertIn('more lines (--full)', short)
        self.assertGreater(len(full.splitlines()), 2000)
        self.assertNotIn('--full', full)

    @unittest.skipUnless(shutil.which('luac5.3'), 'luac5.3 is not installed')
    def test_a_real_compiler(self):
        source = self.file('a.lua', b"local common = require('common_x')\nlocal M = {}\nfunction M.open(self, n)\n"
                           b"  for i, v in ipairs(self.items) do v:play('select_eshop', i) end\n  if n then common.show_eshop(n) end\n"
                           b"  self.t = {1, 2, x = 2.5}\n  return function(...) return common.util.find(self.view, ...) end\nend\nLayer = M\nreturn M\n")
        for strip in ([], ['-s']):
            out = os.path.join(self.folder, 'a.lc')
            subprocess.run(['luac5.3', *strip, '-o', out, source], check=True)
            with open(out, 'rb') as f:
                found = probe.functions(probe.read_script(f.read()))
            self.assertEqual(len(found), 3)
            self.assertEqual(list(found[0][3].sets), ['Layer'])
            self.assertEqual(list(found[1][3].calls), ['ipairs', '?:play', "require('common_x').show_eshop"])
            self.assertEqual(list(found[2][3].calls), ["require('common_x').util.find"])


if __name__ == '__main__':
    unittest.main()
