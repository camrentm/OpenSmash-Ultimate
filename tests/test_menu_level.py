"""tools/menu_level.py, our few lines joined to the main menu's compiled script (SSBU_MENU_LEVEL), tools/mods.py's use of it
and the numbered signs: made-up scripts and layouts, no game data.
  - put together by hand, with numbers of 4 and of 8 bytes: the player's script is in the joined one byte for byte but for
    the one that says where its globals are; the header is its own; the same bytes every time;
  - a script of another form, damaged, or without the names ours needs is refused, and why is said;
  - where lua5.3 is installed the joined script is run (and where luac5.3 is, scripts it compiled, stripped or not): what the
    original returns comes back with the shop's entry changed, nothing else is; the control changes nothing; globals and
    arguments reach the original; a table that is not as expected is left alone;
  - whole starts on both routes, the switch off, row, control and off again (1 and text: tests/test_menu_row.py);
  - the signs in the layout's pictures, and the runtime's own functions for them compiled and run (where a compiler is)."""
import os
import shutil
import struct
import subprocess
import sys
import tempfile
import unittest
from pathlib import Path

ROOT = os.path.dirname(os.path.dirname(os.path.abspath(__file__)))
sys.path.insert(0, os.path.join(ROOT, 'tools'))
import css_layout  # noqa: E402
import menu_button as mb  # noqa: E402
import menu_level as ml  # noqa: E402
import mods  # noqa: E402
import test_menu_button as tmb  # noqa: E402
from test_main_menu_probe import K, abc, abx, script  # noqa: E402

# The shape of the menu's own script, by hand:
#   local M = {}  function M.initialize(self) self.button_table = {[button.OTHER] = {parts = 'set_parts_btn_other', state =
#   STATE_OTHER_IN}, [button.ESHOP] = {parts = 'set_parts_btn_eshop', func_decide = true}}  end  M.given = ...  return M
INITIALIZE = dict(params=1, upvalues=[(0, 0)], constants=['button_table', 'button', 'OTHER', 'ESHOP', 'parts', 'state', 'set_parts_btn_other',
                                                          'set_parts_btn_eshop', 'STATE_OTHER_IN', 'func_decide', True], code=[
    abc(ml.NEWTABLE, 1), abc(ml.GETTABUP, 2, 0, K | 1),
    abc(ml.NEWTABLE, 3), abc(ml.SETTABLE, 3, K | 4, K | 6), abc(ml.GETTABUP, 4, 0, K | 8), abc(ml.SETTABLE, 3, K | 5, 4),
    abc(ml.GETTABLE, 4, 2, K | 2), abc(ml.SETTABLE, 1, 4, 3),
    abc(ml.NEWTABLE, 3), abc(ml.SETTABLE, 3, K | 4, K | 7), abc(ml.SETTABLE, 3, K | 9, K | 10),
    abc(ml.GETTABLE, 4, 2, K | 3), abc(ml.SETTABLE, 1, 4, 3),
    abc(ml.SETTABLE, 0, K | 0, 1), abc(ml.RETURN, 0, 1)])
LAYER = dict(upvalues=[(1, 0)], constants=['initialize', 'given'], functions=[INITIALIZE], code=[
    abc(ml.NEWTABLE, 0), abx(ml.CLOSURE, 1, 0), abc(ml.SETTABLE, 0, K | 0, 1),
    abc(ml.VARARG, 1, 2), abc(ml.SETTABLE, 0, K | 1, 1), abc(ml.RETURN, 0, 2), abc(ml.RETURN, 0, 1)])


def varargs(data):
    """`data` with its main function taking `...` (test_main_menu_probe's scripts take nothing)."""
    b = ml.Bytecode(data)
    b.header()
    b.byte()
    main = b.function()
    at = main.source_end + 2 * b.int_size + 1
    return data[:at] + b'\x01' + data[at + 1:]


SOURCE = '''
local M = {}
local up = 'up'
button:add_id('OTHER') button:add_id('ESHOP') button:add_id('MELEE')
M.given = {...}
function M.initialize(self, more)
  self.more = more
  self.label = 'mnu_top_help_eshop'
  self.button_table = {
    [button.MELEE] = {parts = 'set_parts_btn_melee', state = STATE_MELEE_IN},
    [button.OTHER] = {parts = 'set_parts_btn_other', state = STATE_OTHER_IN},
    [button.ESHOP] = {parts = 'set_parts_btn_eshop', func_decide = self.decide},
  }
  if spoil then spoil(self) end
  return up
end
function M.decide() count = (count or 0) + 1 return up, common end
return M
'''
# What runs a script as the game does (its own table of globals, `...`), and tells what came of it.
RUN = '''
local spoil = arg[2] ~= '' and load(arg[2]) or nil
local env = {STATE_MELEE_IN = 3, STATE_OTHER_IN = 0, common = 'common', spoil = spoil,
             button = {OTHER = 'o', ESHOP = 'e', MELEE = 'm', add_id = function(t, n) t[n] = 'id_' .. n end}}
local function tell(v, deep)
  if type(v) ~= 'table' then return type(v) == 'function' and 'function' or tostring(v) end
  local keys = {}
  for k, x in pairs(v) do keys[#keys + 1] = tostring(k) .. '=' .. tell(x) end
  table.sort(keys)
  return '{' .. table.concat(keys, ' ') .. '}'
end
local main = assert(loadfile(arg[1], 'b', env))
local got = table.pack(main('one', 'two'))
local t = got[1]
print('returned ' .. got.n .. ' ' .. tell(t.given))
print('initialize ' .. tell(t:initialize('more')))
print('more ' .. tostring(t.more))
for _, k in ipairs{'MELEE', 'OTHER', 'ESHOP'} do print(k .. ' ' .. tell((t.button_table or {})[env.button[k]])) end
if t.decide then print('decide ' .. tell(t.decide()) .. ' ' .. tostring(env.count)) end
for k in pairs(env) do if not ({STATE_MELEE_IN=1, STATE_OTHER_IN=1, common=1, spoil=1, button=1, count=1})[k] then print('global ' .. k) end end
'''


class Join(unittest.TestCase):
    def test_the_original_is_in_it_as_it_was(self):
        for number in (4, 8):
            for names in (False, True):
                data = script(LAYER, number, names)
                start = 4 + 2 + 6 + 5 + 2 * number + 1
                for change in (True, False):
                    joined = ml.join(data, 'row' if change else 'control')
                    self.assertEqual(joined[:start], data[:start])
                    self.assertEqual(joined, ml.join(data, 'row' if change else 'control'))
                    main = ml.read_script(joined)
                    theirs, ours = main.functions
                    end = theirs.at + len(data) - start
                    differ = [i for i, (a, b) in enumerate(zip(data[start:], joined[theirs.at:end])) if a != b]
                    self.assertEqual(differ, [theirs.upvalues_at - theirs.at])
                    self.assertEqual((main.upvalues, theirs.upvalues, ours.upvalues), ([(1, 0)], [(0, 0)], [(1, 1), (0, 0)]))
                    self.assertEqual((main.params, main.vararg, ours.params, ours.vararg), (0, 1, 1, 1))
                    self.assertEqual('set_parts_btn_eshop' in ours.constants, change)
                self.assertNotEqual(ml.join(data, 'row'), ml.join(data, 'control'))

    def test_registers_stay_in_the_stack(self):
        for f in (ml.read_script(ml.join(script(LAYER))), ml.read_script(ml.join(script(LAYER))).functions[1]):
            self.assertLess(max(i >> 6 & 255 for i in f.code), f.stack)
            for at, i in enumerate(f.code):
                if i & 63 == ml.JMP:
                    self.assertLess(at + 1 + (i >> 14) - 131071, len(f.code))

    def test_refused(self):
        good = script(LAYER)
        for bad, word in ((b'-- source', 'not a compiled Lua script'), (good[:4] + b'\x52' + good[5:], "not 5.3's own"),
                          (good[:5] + b'\x01' + good[6:], "not 5.3's own"), (good[:12] + b'\x02' + good[13:], 'sizes this does not know'),
                          (good[:14] + b'\x08' + good[15:], 'sizes this does not know'),
                          (good[:17] + good[17:21][::-1] + good[21:], 'another byte order'),
                          (good[:-1], ''), (good + b'\0', "after the script's end"),
                          (script(dict(LAYER, upvalues=[(1, 0), (1, 1)])), 'the globals alone'),
                          (script(dict(LAYER, upvalues=[(0, 0)])), 'the globals alone'),
                          (script(dict(LAYER, functions=[])), 'does not name button_table')):
            with self.assertRaises(ml.Error) as e:
                ml.join(bad)
            self.assertIn(word, str(e.exception))

    def test_command(self):
        with tempfile.TemporaryDirectory() as d:
            a, b = os.path.join(d, 'a.lc'), os.path.join(d, 'b.lc')
            Path(a).write_bytes(script(LAYER))
            ml.main(['join', a, b, '--row'])
            self.assertEqual(Path(b).read_bytes(), ml.join(script(LAYER)))
            ml.main(['join', a, b, '--control'])
            self.assertEqual(Path(b).read_bytes(), ml.join(script(LAYER), 'control'))


@unittest.skipUnless(shutil.which('lua5.3'), 'lua5.3 is not installed')
class Run(unittest.TestCase):
    def run_it(self, data, spoil=''):
        with tempfile.TemporaryDirectory() as d:
            Path(d, 'a.lc').write_bytes(data)
            Path(d, 'run.lua').write_text(RUN)
            done = subprocess.run(['lua5.3', os.path.join(d, 'run.lua'), os.path.join(d, 'a.lc'), spoil], capture_output=True, text=True, timeout=20)
            self.assertEqual(done.returncode, 0, done.stderr)
            return done.stdout.splitlines()

    def check(self, data):
        before, control, after = self.run_it(data), self.run_it(ml.join(data, 'control')), self.run_it(ml.join(data))
        self.assertEqual(control, before)
        self.assertIn('ESHOP {func_decide=', next(line for line in before if line.startswith('ESHOP')))
        self.assertEqual(after, ['ESHOP {parts=set_parts_btn_eshop state=0}' if line.startswith('ESHOP') else line for line in before])
        return after

    def test_by_hand(self):
        after = self.check(varargs(script(LAYER, 8)))
        self.assertIn('returned 1 one', after)
        self.check(varargs(script(LAYER, 8, True)))

    @unittest.skipUnless(shutil.which('luac5.3'), 'luac5.3 is not installed')
    def test_compiled(self):
        with tempfile.TemporaryDirectory() as d:
            Path(d, 'a.lua').write_text(SOURCE)
            for strip in ([], ['-s']):
                with self.subTest(strip=strip):
                    subprocess.run(['luac5.3', *strip, '-o', os.path.join(d, 'a.lc'), os.path.join(d, 'a.lua')], check=True)
                    data = Path(d, 'a.lc').read_bytes()
                    after = self.check(data)
                    self.assertIn('returned 1 {1=one 2=two}', after)
                    self.assertIn('initialize up', after)
                    self.assertIn('more more', after)
                    self.assertIn('decide up 1', after)
                    self.assertFalse([line for line in after if line.startswith('global')])
                    Path(d, 'b.lc').write_bytes(ml.join(data))   # (luac checks nothing but reads it all, as the game does)
                    subprocess.run(['luac5.3', '-p', '-l', '-l', os.path.join(d, 'b.lc')], check=True, stdout=subprocess.DEVNULL)
                    # (entries that are not as expected: everything stays as the original made it)
                    for spoil in ("(...).button_table = {}", "(...).button_table.id_OTHER = nil", "(...).button_table.id_OTHER.state = nil"):
                        self.assertEqual(self.run_it(ml.join(data), spoil), self.run_it(data, spoil))


LEVEL_PICTURES = [(name, mb.BC7_SRGB, 32, 48, 1, 1) for name in mb.LEVEL_PREVIEWS]


def level_layout():
    return tmb.layout_arc([(mb.SHADOW, mb.BC4_UNORM, 64, 64, 1, 2), (mb.PICTURE, mb.BC4_UNORM, 64, 64, 1, 2), tmb.PREVIEW] + LEVEL_PICTURES)


def pictures(arc):
    return {n: b for n, b, _a in css_layout.sarc_read(arc)}[mb.TEXTURES]


class Signs(unittest.TestCase):
    def test_blocks(self):
        self.assertEqual(mb.sign(0), mb.SIGN)
        self.assertEqual(len(mb.LEVEL_PREVIEWS), 9)
        self.assertEqual(mb.LEVEL_PREVIEWS[0], 'other_top_preview_standard^u')   # (1: the one that may always be drawn)
        for n in range(1, 10):
            self.assertEqual([i for i in range(16) if mb.sign(n)[i] != mb.SIGN[i]], [9])
            self.assertEqual({p[3] for p in mb.bc7_values(mb.sign(n))}, {0})

    def test_first_block_only(self):
        before, plain, signed = (pictures(a) for a in (level_layout(), mb.make_layout(level_layout()), mb.make_layout(level_layout(), True)))
        tex = mb.textures(before)
        want = bytearray(plain)
        for number, name in enumerate(mb.LEVEL_PREVIEWS, 1):
            at, size = tex[name][5:7]
            self.assertEqual(plain[at:at + size], before[at:at + size])   # (without the switch: untouched)
            want[at:at + 16] = mb.sign(number)
        self.assertEqual(signed, bytes(want))

    def test_a_picture_missing_or_of_another_form(self):
        some = [tuple(p) for p in LEVEL_PICTURES[2:]]
        some[0] = (some[0][0], 0x1C06) + some[0][2:]
        arc = tmb.layout_arc([(mb.SHADOW, mb.BC4_UNORM, 64, 64, 1, 2), (mb.PICTURE, mb.BC4_UNORM, 64, 64, 1, 2), tmb.PREVIEW] + some)
        before, after = pictures(arc), pictures(mb.make_layout(arc, True))
        tex = mb.textures(before)
        signs = [after[tex[p[0]][5]:][:16] for p in some]
        self.assertEqual(signs, [before[tex[some[0][0]][5]:][:16]] + [mb.sign(n) for n in range(4, 10)])

    def test_the_runtime(self):
        compiler = shutil.which('clang') or shutil.which('cc')
        if not compiler or os.name == 'nt':
            self.skipTest('no C compiler here')
        with open(os.path.join(ROOT, 'runtime', 'gpu_texture.h'), encoding='utf-8') as f:
            head = f.read()
        with open(os.path.join(ROOT, 'runtime', 'hle_door.h'), encoding='utf-8') as f:
            hid = f.read()
        head = head[head.index('#define DOOR_SIGNS'):head.index('u64 texture_3d_size(')]
        hid = hid[hid.index('const unsigned char door_sign[16]'):]
        DOORS = 31
        blocks = ', '.join('{' + ', '.join(map(str, mb.sign(n))) + '}' for n in range(DOORS + 1))
        source = f'''
#include <assert.h>
#include <stdint.h>
#include <stdio.h>
#include <stdlib.h>
#include <string.h>
typedef uint64_t u64; typedef uint32_t u32; typedef uint8_t u8; typedef int32_t i32;
enum {{ B_A = 0, B_X = 2, B_LEFT = 12, B_RIGHT = 14, PAGES_AT_BUTTON = 1, PAGES_AT_ENTRY = 16 }};
{head}
{hid}
u64 gfx_door_guest[DOOR_SIGNS], gfx_door_seen[DOOR_SIGNS], gfx_stat_presented;
u32 gfx_door_signs;
volatile u32 gfx_door_dot;
u64 rt_now_ns(void) {{ return 0; }}
static int opened, at;
void menu_request_open_at(int what) {{ opened++; at = what; }}
int menu_fps_level(void) {{ return -1; }}
void menu_fps_set(int level) {{ (void)level; }}
static int here = 1;
int pages_here(void) {{ return here; }}
int menu_blocks_input(void) {{ return 0; }}
int menu_game_screen(void) {{ return 0; }}
static u64 frame(const u64 *drawn, u64 buttons) {{
    for (; *drawn; drawn++) texture_door_used(*drawn);
    gfx_stat_presented += 4;   /* (a sign counts for 3 frames: here each step stands alone) */
    gfx_stat_presented -= 3;
    door_press(0, &buttons);
    gfx_stat_presented += 3;
    return buttons;
}}
int main(void) {{
    static const u8 blocks[{DOORS + 1}][16] = {{{blocks}}};
    assert(DOOR_COUNT == DOOR_SIGNS);
    for (int n = 0; n < {DOORS}; n++) assert(door_sign_number(blocks[n]) == n);
    u8 other[16]; memcpy(other, blocks[3], 16); other[12] = 1;
    assert(door_sign_number(blocks[{DOORS}]) == -1 && door_sign_number(other) == -1);
    texture_door_used(0); assert(!gfx_door_seen[0]);
    texture_door_read(0x1000, 0); assert(gfx_door_signs == 1);
    if (!getenv("SSBU_MENU_LEVEL")) {{   /* (as ever: the press is ours while the button is the picked one) */
        assert(frame((u64[]){{0x1000, 0}}, 1) == 0 && opened == 1 && at == PAGES_AT_BUTTON && door_asked() == PAGES_AT_BUTTON);
        assert(frame((u64[]){{0x1000, 0}}, 0) == 0);
        assert(frame((u64[]){{0}}, 1) == 1 && opened == 1);
        return 0;
    }}
    texture_door_read(0x2000, 1); texture_door_read(0x3000, 5);
    assert(frame((u64[]){{0x1000, 0}}, 1) == 1 && !opened);
    frame((u64[]){{0x2000, 0x3000, 0}}, 0);
    frame((u64[]){{0x2000, 0}}, 0);
    texture_door_read(0x3000, -1);       /* (another picture where the fifth was) */
    texture_door_read(0x2000, 7);        /* (another sign where the first was) */
    frame((u64[]){{0x2000, 0x3000, 0}}, 0);
    /* OpenSmash's row: A is ours there, while the button's own preview is gone, and says whose page: tile 1 (sign 10) is Mods, 5 (14) News */
    texture_door_read(0x4000, 10); texture_door_read(0x5000, 14);
    assert(frame((u64[]){{0x1000, 0x4000, 0}}, 1) == 1 && !opened);      /* (it opens: the button's preview is still there) */
    frame((u64[]){{0x4000, 0}}, 1); assert(!opened);                     /* (the same press, held) */
    frame((u64[]){{0x4000, 0}}, 0);
    assert(frame((u64[]){{0x4000, 0}}, 1) == 0 && opened == 1 && at == PAGES_AT_ENTRY + 2);
    assert(frame((u64[]){{0x4000, 0}}, 3) == 2 && opened == 1);          /* (held on: not again, and the rest is the game's) */
    frame((u64[]){{0x5000, 0}}, 0);
    assert(frame((u64[]){{0x5000, 0}}, 2) == 2);
    texture_door_used(0x4000); gfx_stat_presented++;                     /* (from one entry to the next: the one drawn last) */
    assert(frame((u64[]){{0x5000, 0}}, 1) == 0 && opened == 2 && at == PAGES_AT_ENTRY + 7 && door_asked() == PAGES_AT_ENTRY + 7);
    here = 0;                            /* (Profile and Manage install, whose entries lie behind the tiles' of Options: the row's all the same) */
    static const int OPENS[] = {{2, 6, 11, 12, 7, 0, 0}};
    for (int n = 10; n <= 16; n++) {{
        texture_door_read(0x5000, n);
        frame((u64[]){{0}}, 0);
        gfx_stat_presented += 60;
        opened = at = 0;
        assert(frame((u64[]){{0x5000, 0}}, 1) == (u64)!OPENS[n - 10] && opened == (OPENS[n - 10] != 0));
        assert(!opened || (at == PAGES_AT_ENTRY + OPENS[n - 10] && door_asked() == at));
    }}
    here = 1; opened = 2;
    texture_door_read(0x4000, 10);
    frame((u64[]){{0x2000, 0}}, 0);
    assert(frame((u64[]){{0x2000, 0}}, 1) == 1 && opened == 2);          /* (the game's own row) */
    /* OpenSmash's button in Online > Smash: sign 18, the page of entry 5 */
    texture_door_read(0x6000, 18); texture_door_read(0x7000, 17); texture_door_read(0x8000, 21);
    texture_door_read(0x9000, 19); texture_door_read(0xA000, 20); texture_door_read(0xD000, 24);
    frame((u64[]){{0}}, 0);
    gfx_stat_presented += 60;            /* (the row is long gone: door_asked looks back that far) */
    assert(frame((u64[]){{0}}, 5) == 5 && opened == 2 && door_asked() == PAGES_AT_BUTTON);
    frame((u64[]){{0x6000, 0}}, 0);
    assert(frame((u64[]){{0x6000, 0}}, 2) == 2);
    assert(frame((u64[]){{0x6000, 0}}, 1) == 0 && opened == 3 && at == PAGES_AT_ENTRY + 5 && door_asked() == PAGES_AT_ENTRY + 5);
    frame((u64[]){{0x4000, 0}}, 0);      /* (to the row and back to nothing: each says its own) */
    frame((u64[]){{0}}, 0);
    frame((u64[]){{0x7000, 0}}, 0);      /* (the Vault's) */
    assert(frame((u64[]){{0x7000, 0}}, 1) == 0 && opened == 4 && at == PAGES_AT_ENTRY + 1);
    frame((u64[]){{0}}, 4);              /* (X held since before Options is there: the game's, and no press of ours) */
    assert(frame((u64[]){{0xA000, 0}}, 4) == 4 && opened == 4);
    assert(frame((u64[]){{0xA000, 0}}, 1) == 1 && opened == 4);          /* (A picks the game's own buttons there) */
    assert(frame((u64[]){{0xA000, 0}}, 0xFFF) == 0xFFB && opened == 5 && at == PAGES_AT_ENTRY + 4);
    assert(frame((u64[]){{0xA000, 0}}, 4) == 0 && opened == 5 && door_asked() == PAGES_AT_BUTTON);   /* (the shop is asked for elsewhere) */
    assert(frame((u64[]){{0}}, 4) == 0 && opened == 5);                  /* (still the same press: not the next screen's either) */
    frame((u64[]){{0}}, 0);
    assert(frame((u64[]){{0}}, 4) == 4 && opened == 5);                  /* (a sub-screen, which has uses for X) */
    frame((u64[]){{0}}, 0);              /* (our three tiles in Options, one after the other: A, and never X) */
    frame((u64[]){{0x8000, 0}}, 0);
    assert(frame((u64[]){{0x8000, 0}}, 4) == 4 && opened == 5);
    assert(frame((u64[]){{0x8000, 0}}, 0xFFF) == 0xFFE && opened == 6 && at == PAGES_AT_ENTRY + 8);
    frame((u64[]){{0x8000, 0}}, 0);
    texture_door_used(0x8000); gfx_stat_presented++;                     /* (from the one to the other: the one drawn last) */
    assert(frame((u64[]){{0x9000, 0}}, 1) == 0 && opened == 7 && at == PAGES_AT_ENTRY + 9);
    frame((u64[]){{0xD000, 0}}, 0);
    assert(frame((u64[]){{0xD000, 0}}, 1) == 0 && opened == 8 && at == PAGES_AT_ENTRY + 10); opened = 7;
    assert(frame((u64[]){{0}}, 1) == 0 && opened == 7);                  /* (on to a button of the game's with A held: not its press) */
    frame((u64[]){{0}}, 0);
    assert(frame((u64[]){{0}}, 1) == 1 && opened == 7);
    frame((u64[]){{0xD000, 0}}, 0);      /* (without a launcher's pages the tiles are the game's) */
    here = 0;
    assert(frame((u64[]){{0xD000, 0}}, 1) == 1 && opened == 7);
    here = 1;
    frame((u64[]){{0xD000, 0}}, 1); assert(opened == 7);                 /* (held since: no press of ours) */
    frame((u64[]){{0}}, 0);
    /* the side bar: its letter only while the bar is open too, and nothing else of ours then, whatever is still drawn behind it */
    texture_door_read(0xB000, 22); texture_door_read(0xC000, 23);
    frame((u64[]){{0xB000, 0}}, 0);
    assert(frame((u64[]){{0xB000, 0}}, 1) == 1 && opened == 7);          /* (picked, but the bar is closed) */
    frame((u64[]){{0xC000, 0x4000, 0x6000, 0x8000, 0xD000, 0}}, 0);
    assert(frame((u64[]){{0xC000, 0x4000, 0x6000, 0x8000, 0xD000, 0}}, 1) == 1 && opened == 7);   /* (another button of the bar's) */
    frame((u64[]){{0xC000, 0xA000, 0}}, 0);
    assert(frame((u64[]){{0xC000, 0xA000, 0}}, 4) == 4 && opened == 7);
    frame((u64[]){{0xB000, 0xC000, 0x1000, 0x4000, 0}}, 0);
    assert(frame((u64[]){{0xB000, 0xC000, 0x1000, 0x4000, 0}}, 3) == 2 && opened == 8 && at == PAGES_AT_ENTRY + 7);
    frame((u64[]){{0}}, 0);
    return 0;
}}'''
        with tempfile.TemporaryDirectory() as d:
            Path(d, 'a.c').write_text(source, encoding='utf-8')
            exe = os.path.join(d, 'a')
            subprocess.run([compiler, '-Wall', '-Werror', '-Wno-unused-function', '-o', exe, os.path.join(d, 'a.c')], check=True, timeout=50)
            env = {k: v for k, v in os.environ.items() if k != 'SSBU_MENU_LEVEL'} | {'SSBU_SHOP_MENU': '1'}
            plain = subprocess.run([exe], env=env, capture_output=True, text=True, timeout=20)
            self.assertEqual(plain.returncode, 0, plain.stderr)
            self.assertNotIn('[menu]', plain.stderr)
            for level in ('1', 'alone', 'plate', 'control', 'row', 'text'):
                done = subprocess.run([exe], env=env | {'SSBU_MENU_LEVEL': level}, capture_output=True, text=True, timeout=20)
                self.assertEqual(done.returncode, 0, done.stderr)
                said = done.stderr.splitlines()[1:]
                self.assertEqual(said[:7], [f'[menu] sign {s}' for s in ('0 seen', '0 gone', '1 seen', '5 seen', '5 gone', '1 gone', '7 seen')])
                self.assertEqual([line for line in said if ' sign ' not in line], [
                    "[menu] OpenSmash's row is open: A opens the page of its picked entry", "[menu] A on entry 2 of OpenSmash's row: its page opens",
                    "[menu] A on entry 7 of OpenSmash's row: its page opens", "[menu] OpenSmash's row is no longer open",
                    *(line for entry in (2, 6, 11, 12, 7) for line in (
                        "[menu] OpenSmash's row is open: A opens the page of its picked entry", f"[menu] A on entry {entry} of OpenSmash's row: its page opens",
                        "[menu] OpenSmash's row is no longer open")),
                    "[menu] OpenSmash's button in Online > Smash is the picked one: A opens the page of entry 5",
                    "[menu] A on OpenSmash's button in Online > Smash: the page of entry 5 opens",
                    "[menu] OpenSmash's button in Online > Smash is no longer the picked one",
                    "[menu] OpenSmash's row is open: A opens the page of its picked entry", "[menu] OpenSmash's row is no longer open"]
                    + ["[menu] OpenSmash's button in Vault > Replays is the picked one: A opens the page of entry 1",
                       "[menu] A on OpenSmash's button in Vault > Replays: the page of entry 1 opens",
                       "[menu] OpenSmash's button in Vault > Replays is no longer the picked one",
                       "[menu] OpenSmash's shortcut in Options is on the screen: X opens the page of entry 4",
                       "[menu] X on OpenSmash's shortcut in Options: the page of entry 4 opens",
                       "[menu] OpenSmash's shortcut in Options is no longer on the screen",
                       *(line for name, entry in (('display', 8), ('controls', 9), ('online', 10)) for line in (
                           f"[menu] OpenSmash's button in Options ({name}) is the picked one: A opens the page of entry {entry}",
                           f"[menu] A on OpenSmash's button in Options ({name}): the page of entry {entry} opens",
                           f"[menu] OpenSmash's button in Options ({name}) is no longer the picked one")),
                       "[menu] OpenSmash's button in Options (online) is the picked one: A opens the page of entry 10",
                       "[menu] no launcher's pages behind the game: Controls, Display and Online in Options open the game's own screens",
                       "[menu] OpenSmash's button in Options (online) is no longer the picked one",
                       "[menu] OpenSmash's button in Options (online) is the picked one: A opens the page of entry 10",
                       "[menu] OpenSmash's button in Options (online) is no longer the picked one",
                       "[menu] OpenSmash's button in the side bar is the picked one: A opens the page of entry 7",
                       "[menu] A on OpenSmash's button in the side bar: the page of entry 7 opens",
                       "[menu] OpenSmash's button in the side bar is no longer the picked one"])


class ModsUse(unittest.TestCase):
    def test_switch(self):
        for env, want in (({}, ''), ({'SSBU_MENU_LEVEL': '1'}, ''), ({'SSBU_SHOP_MENU': '1'}, ''),
                          ({'SSBU_SHOP_MENU': '1', 'SSBU_MENU_LEVEL': '0'}, ''), ({'SSBU_SHOP_MENU': '1', 'SSBU_MENU_LEVEL': '1'}, '1'),
                          ({'SSBU_SHOP_MENU': '1', 'SSBU_MENU_LEVEL': 'control'}, 'control'),
                          ({'SSBU_SHOP_MENU': '1', 'SSBU_MENU_LEVEL': 'row'}, 'row'), ({'SSBU_SHOP_MENU': '1', 'SSBU_MENU_LEVEL': 'text'}, 'text'),
                          ({'SSBU_SHOP_MENU': '1', 'SSBU_MENU_LEVEL': 'alone'}, 'alone'), ({'SSBU_SHOP_MENU': '1', 'SSBU_MENU_LEVEL': 'plate'}, 'plate'),
                          ({'SSBU_SHOP_MENU': '0', 'SSBU_MENU_LEVEL': 'control'}, '')):
            self.assertEqual(mods.menu_level_wanted(env), want, env)


class Starts(tmb.StartsCase):
    script = script(LAYER)

    def game_files(self):
        return {mb.LAYOUT: level_layout(), tmb.MSG: tmb.GAME_TEXT, ml.SCRIPT: self.script}

    def made(self):
        folder = self.root / 'dump/mods/menu_button'
        return {p.relative_to(folder).as_posix() for p in folder.rglob('*') if p.is_file()}

    def assert_level(self, arcropolis, level):
        """What the game gets under `level` ('': the button alone)."""
        want = {mb.LAYOUT: mb.make_layout(level_layout(), bool(level)), mb.TEXT: mb.text_patch()}
        if level:
            want[ml.SCRIPT] = ml.join(self.script, level)
        self.assertEqual(self.made(), set(want) | {'made.txt'})
        if arcropolis:
            top = self.root / 'mods' / mods.MENU_BUTTON
            self.assertEqual({p.relative_to(top).as_posix(): p.read_bytes() for p in top.rglob('*') if p.is_file()}, want)
            self.assertEqual(Path(self.tree.cfg).read_bytes(), self.game_cfg)
            self.assertEqual(self.listed(), [mods.MENU_BUTTON])
        else:
            self.assertEqual(self.reads(mb.LAYOUT), want[mb.LAYOUT])
            self.assertEqual(self.reads(ml.SCRIPT), want.get(ml.SCRIPT, self.script))

    def test_off_row_control_off(self):
        for arcropolis in (False, True):
            if arcropolis:
                self.arcropolis()
            for command in ('vanilla', 'apply'):
                for level in (None, 'row', 'row', 'control', 'row', '0'):
                    with self.subTest(arcropolis=arcropolis, command=command, level=level):
                        self.start(command, True, level)
                        self.assert_level(arcropolis, '' if level == '0' else level or '')
                self.start(command, True, 'row')
                self.start(command, False, '1')   # (never without SSBU_SHOP_MENU)
                self.assert_nothing_left()

    def test_kept_while_nothing_changes(self):
        self.start('vanilla', True, 'row')
        stamp = self.root / 'dump/mods/menu_button/made.txt'
        first, when = stamp.read_text(), os.stat(self.root / 'dump/mods/menu_button' / ml.SCRIPT).st_mtime_ns
        self.start('vanilla', True, 'row')
        self.assertEqual((stamp.read_text(), os.stat(self.root / 'dump/mods/menu_button' / ml.SCRIPT).st_mtime_ns), (first, when))
        self.start('vanilla', True, 'control')
        self.assertNotEqual(stamp.read_text(), first)

    def test_a_mods_own_script_is_left_alone(self):
        self.mod('Theme', {ml.SCRIPT: b'a script of its own'})
        self.start('apply', True, 'row')
        self.assertEqual(self.reads(ml.SCRIPT), b'a script of its own')
        self.assertEqual(self.made(), {mb.LAYOUT, mb.TEXT, 'made.txt'})
        self.assertTrue(any('Theme has a script of its own' in line for line in self.said), self.said)
        self.start('vanilla', True, 'row')   # (no mod there: joined)
        self.assertEqual(self.reads(ml.SCRIPT), ml.join(self.script))


class OddScript(tmb.StartsCase):
    odd = b'\x1bLua\x54' + script(LAYER)[5:]

    def game_files(self):
        return {mb.LAYOUT: level_layout(), tmb.MSG: tmb.GAME_TEXT, ml.SCRIPT: self.odd}

    def test_the_button_stays_as_it_is_without_this(self):
        self.start('vanilla', True, 'row')
        self.assertTrue(any("left as it is" in line and "Lua 5.4" in line for line in self.said), self.said)
        self.assertEqual(self.reads(ml.SCRIPT), self.odd)
        self.assertEqual(self.reads(mb.LAYOUT), mb.make_layout(level_layout(), True))


if __name__ == '__main__':
    unittest.main()
