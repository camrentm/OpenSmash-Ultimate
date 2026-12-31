"""What does nothing here, left out of the game's menus (SSBU_MENU_LEVEL=1, unless SSBU_MENU_KEEP=1): tools/menu_level.py less_online,
less_other and join_less, tools/mods.py's use of them, and tools/dev/main_menu_probe.py --find. Made-up scripts and layouts of the
game's formats, no game data; names as long as their place allows (test_menu_row.py LONG).
  - the layouts: exactly the buttons left out are hidden, every other byte is as it was but for the places of the two that move;
  - the replay window: as our button's own part makes it, Edit Video too;
  - the scripts, where lua5.3 and luac5.3 are installed: the game's own calls first and as they were, then those buttons alone can be
    neither picked nor taken; the same round the scripts ours is joined to already, and nothing in our own row;
  - whole starts on both routes: each place by itself, under alone and with the game's items kept nothing, and why one stays as it is;
  - the probe's search in scripts and in the program."""
import os
import shutil
import struct
import subprocess
import sys
import tempfile
import unittest
from pathlib import Path
from types import SimpleNamespace
from unittest import mock

ROOT = os.path.dirname(os.path.dirname(os.path.abspath(__file__)))
sys.path.insert(0, os.path.join(ROOT, 'tools'))
sys.path.insert(0, os.path.join(ROOT, 'tools', 'dev'))
import arc  # noqa: E402
import main_menu_probe as probe  # noqa: E402
import menu_button as mb  # noqa: E402
import menu_level as ml  # noqa: E402
import mods  # noqa: E402
import nso  # noqa: E402
import test_main_menu_probe as tprobe  # noqa: E402
import test_menu_button as tmb  # noqa: E402
import test_menu_online as onl  # noqa: E402
import test_menu_row as row  # noqa: E402
import test_menu_vault as vlt  # noqa: E402
from test_css_layout import tag, target  # noqa: E402
from test_menu_row import IN, LONG, OUT, bflan, bflyt, contents, group, pane, part  # noqa: E402

# (places and sizes of our own making: Smash at the left, two over each other at its right, two under it, a banner)
PLACES = (('ONLINE_MELEE', -400.0, 150.0, 1000.0, 500.0), ('ONLINE_WATCH', 300.0, 0.0, 800.0, 200.0), ('ONLINE_OPTION', -800.0, -300.0, 200.0, 180.0),
          ('ONLINE_SHARE', -350.0, -300.0, 600.0, 180.0), ('ONLINE_TOURNAMENT', 300.0, 250.0, 700.0, 250.0), ('ONLINE_BANNER', 370.0, 460.0, 1900.0, 160.0))
BY = 100.0                                      # (Smash from -900, the one at its right to 700: the middle is at -100, not 0)
# (the made-up script of another module, which never asks for the selector as the game's does)
OTHER = row.OTHER.replace("  self.name = 'other'\n", "  self.name = 'other' self.selector = nil\n")
PANES = [f'set_parts_btn_0{k}' for k in range(6)]


def online_top(files, moves=()):
    """The Online row's screen, into the menu's archive."""
    def button(k):
        _name, x, y, w, h = PLACES[k]
        sec = bytearray(part(PANES[k], 'online_top_btn3_0' + str(k)))
        struct.pack_into('<2f', sec, 44, x, y)
        struct.pack_into('<2f', sec, 76, w, h)
        return bytes(sec)
    files['blyt/online_top.bflyt'] = bflyt('online_top', pane(b'pan1', 'RootPane'), IN, *map(button, range(6)), pane(b'pan1', LONG[24]), OUT,
                                           group('RootGroup', []), group('selector_0', PANES), group(LONG[34], [LONG[24]]))
    alpha = [tag(b'FLVC', [target(16, 2, 255.0)])]
    for a in ('show_banner', 'hide_banner'):
        files[f'anim/online_top_{a}.bflan'] = bflan(a, ['banner'], [(PANES[5], alpha), *((n, alpha) for n in moves), (LONG[28], [])])
    files['info/layout.info'] += b'online_top\0show_banner\0hide_banner\0\0'


def menu(change=None):
    def both(files):
        online_top(files)
        if change:
            change(files)
    return onl.arc_with(both)


def seen(files, name):
    """{pane: (is it seen, its place)} of a screen."""
    return {ml.pane_name(s): (s[8] & 1, struct.unpack_from('<2f', s, 44)) for s in ml.Layout(files[f'blyt/{name}.bflyt']).secs if ml.pane_name(s)}


class Layouts(unittest.TestCase):
    @classmethod
    def setUpClass(cls):
        cls.game = menu()
        cls.before = contents(cls.game)

    def test_games_and_more(self):
        after = contents(ml.less_other(self.game))
        self.assertEqual([n for n in after if after[n] != self.before.get(n)], ['blyt/other_top.bflyt'])
        was, now = self.before['blyt/other_top.bflyt'], after['blyt/other_top.bflyt']
        self.assertEqual((len(now), sum(a != b for a, b in zip(was, now))), (len(was), 1))   # (one bit of it)
        self.assertEqual([n for n, (there, _at) in seen(after, 'other_top').items() if not there], ['set_parts_btn_07'])

    def test_online(self):
        said = []
        after = contents(ml.less_online(self.game, said.append))
        self.assertEqual([n for n in after if after[n] != self.before.get(n)], ['blyt/online_top.bflyt'])
        was, now = seen(self.before, 'online_top'), seen(after, 'online_top')
        for name, (_there, (x, y)) in was.items():
            gone, moved = name in ('set_parts_btn_01', 'set_parts_btn_03', 'set_parts_btn_04'), name in ('set_parts_btn_00', 'set_parts_btn_02')
            # (Options lies under Smash's middle, where Down from Smash finds it: beside it the game's cursor did not)
            self.assertEqual(now[name], (0 if gone else 1, (was['set_parts_btn_00'][1][0] + 300.0 if moved else x, y)), name)
        self.assertEqual(now['set_parts_btn_00'][1][0], -BY)
        a, b = (ml.Layout(f['blyt/online_top.bflyt']) for f in (self.before, after))
        self.assertEqual([bytes(s[:8]) + bytes(s[9:44]) + bytes(s[48:]) for s in a.secs], [bytes(s[:8]) + bytes(s[9:44]) + bytes(s[48:]) for s in b.secs])
        self.assertEqual(said, ['Smash 300 to the right, Options under its middle'])

    def test_beside_our_own(self):
        """After our row and our button: those stay as they are, our row's copy of the level too."""
        ours = ml.add_online(ml.add_row(mb.make_layout(self.game, True)))
        before, after = contents(ours), contents(ml.less_online(ml.less_other(ours)))
        self.assertEqual({n for n in after if after[n] != before.get(n)}, {'blyt/online_top.bflyt', 'blyt/other_top.bflyt'})

    def test_refused(self):
        def swapped(files):
            files['blyt/online_top.bflyt'] = files['blyt/online_top.bflyt'].replace(b'set_parts_btn_00', b'set_parts_btn_xx').replace(b'set_parts_btn_01', b'set_parts_btn_00') \
                .replace(b'set_parts_btn_xx', b'set_parts_btn_01')
        for change, word in ((lambda f: online_top(f, [PANES[3]]), 'moves set_parts_btn_03'), (lambda f: online_top(f, [PANES[0]]), 'moves set_parts_btn_00'),
                             (lambda f: f.pop('blyt/online_top.bflyt'), 'online_top'), (swapped, 'do not lie as this knows them'),
                             (lambda f: f.update({'blyt/online_top.bflyt': f['blyt/online_top.bflyt'].replace(b'set_parts_btn_04', b'set_parts_btn_44')}), 'set_parts_btn_04')):
            with self.subTest(word=word), self.assertRaises(ml.Error) as e:
                ml.less_online(menu(change))
            self.assertIn(word, str(e.exception))


# ---- the scripts, run ---------------------------------------------------------------------------------------------------------
ONLINE = '''
local M = {}
''' + ''.join(f"button:add_id('{n}')\n" for n, *_p in PLACES) + '''
function M.initialize(self)
  self.selector_initial_id = button.ONLINE_MELEE
  self.button_table = {}
''' + ''.join(f"  self.button_table[button.{n}] = {{parts = '{PANES[k]}'}}\n" for k, (n, *_p) in enumerate(PLACES)) + '''
end
function M.setup_selector(self)
  tell('setup', self.button_table[button.ONLINE_SHARE].parts, self.button_table[button.ONLINE_TOURNAMENT].parts)
  self.selector:select_button(self.selector_initial_id, true)
  return 'set up'
end
return M
'''
ONLY = '''
local out = {}
function tell(...)
  local t = table.pack(...)
  for i = 1, t.n do t[i] = tostring(t[i]) end
  out[#out + 1] = table.concat(t, ' ')
end
local View = {}
View.__index = View
function View.get_parts(v, name) if name ~= arg[2] then return view(name) end end
function view(name) return setmetatable({name = name}, View) end
button = {add_id = function(t, a, b) t[b and a .. '_' .. b or a] = b and a .. '_' .. b or a end}
common = {play_animation = function(v, a) tell('play', a) end, update_state_in = function() end}
local layer = dofile(arg[1])
layer:initialize()
if arg[3] == 'ours' then button.osmash = true layer:update_state_in() end
layer.selector = {
  select_button = function(_, id, now) tell('select_button', id, now) end,
  get_button = function(_, id)
    return {set_selectable = function(_, on) tell(id, 'selectable', on) end, set_decidable = function(_, on) tell(id, 'decidable', on) end}
  end}
tell('returns', (layer:setup_selector()))
print(table.concat(out, '\\n'))
'''


def off(*names):
    return [f'{n} {what} false' for n in names for what in ('selectable', 'decidable')]


@unittest.skipUnless(shutil.which('lua5.3') and shutil.which('luac5.3'), 'lua5.3 is not installed')
class Scripts(unittest.TestCase):
    def flow(self, data, missing='', ours=''):
        with tempfile.TemporaryDirectory() as d:
            Path(d, 'a.lc').write_bytes(data)
            Path(d, 'flow.lua').write_text(ONLY)
            subprocess.run(['luac5.3', '-p', '-l', '-l', 'a.lc'], cwd=d, check=True, stdout=subprocess.DEVNULL)
            done = subprocess.run(['lua5.3', 'flow.lua', 'a.lc', missing, ours], cwd=d, capture_output=True, text=True, timeout=20)
            self.assertEqual(done.returncode, 0, done.stderr)
            return done.stdout.splitlines()

    def test_online(self):
        game = onl.compiled(ONLINE)
        before, after = self.flow(game), self.flow(ml.join_less(game, ml.ONLINE_GONE))
        self.assertEqual(before[:2], ['setup set_parts_btn_03 set_parts_btn_04', 'select_button ONLINE_MELEE true'])
        self.assertEqual(after, before[:2] + off('ONLINE_WATCH', 'ONLINE_SHARE', 'ONLINE_TOURNAMENT') + before[2:])
        # one that the level has not in its table is passed over, the others are not
        less = onl.compiled(ONLINE.replace("  self.button_table[button.ONLINE_WATCH] = {parts = 'set_parts_btn_01'}\n", ''))
        self.assertEqual(self.flow(ml.join_less(less, ml.ONLINE_GONE)), before[:2] + off('ONLINE_SHARE', 'ONLINE_TOURNAMENT') + before[2:])

    def test_games_and_more(self):
        """Round the script our row is joined to, and round the game's alone; in our row nothing is asked."""
        other = onl.compiled(OTHER)
        for data in (other, ml.join_other(other)):
            before, after = self.flow(data), self.flow(ml.join_less(data, ml.OTHER_GONE))
            self.assertEqual(after, before[:-1] + off('OTHER_VR') + before[-1:])
        ours = ml.join_other(other)
        self.assertEqual(self.flow(ml.join_less(ours, ml.OTHER_GONE), ours='ours'), self.flow(ours, ours='ours'))

    def test_refused(self):
        with self.assertRaises(ml.Error) as e:
            ml.join_less(onl.compiled(ONLINE.replace('ONLINE_WATCH', 'ONLINE_LOOK')), ml.ONLINE_GONE)
        self.assertIn('ONLINE_WATCH', str(e.exception))

    def test_the_stack_is_enough(self):
        for f in ml.read_script(ml.join_less(onl.compiled(ONLINE), ml.ONLINE_GONE)).functions[1:]:
            self.assertLess(max(i >> 6 & 255 for i in f.code if i & 63 != ml.JMP), f.stack)


@unittest.skipUnless(shutil.which('luac5.3'), 'luac5.3 is not installed')
class Starts(tmb.StartsCase):
    layout = None
    LINES = {'online': "main menu's Online: ", 'other': "main menu's Games & More: "}

    def game_files(self):
        row.Scripts.setUpClass()
        if Starts.layout is None:
            Starts.layout, Starts.popup = menu(), vlt.window()
            Starts.scripts = {ml.ONLINE_TOP_SCRIPT: onl.compiled(ONLINE), ml.ONLINE_SCRIPT: onl.compiled(onl.SOURCE), ml.VAULT_SCRIPT: onl.compiled(vlt.SOURCE),
                              ml.SCRIPT: row.Scripts.compiled[0], ml.OTHER_SCRIPT: onl.compiled(OTHER)}
        return {mb.LAYOUT: self.layout, tmb.MSG: tmb.GAME_TEXT, ml.VAULT_LAYOUT: self.popup, **self.scripts}

    def gives(self, arcropolis, path):
        """What the game gets, its own where we made nothing."""
        f = self.root / 'mods' / mods.MENU_BUTTON / path
        return (f.read_bytes() if f.exists() else self.game_files()[path]) if arcropolis else self.reads(path)

    def said_of(self, spot):
        lines = [line for line in self.said if self.LINES[spot] in line and ('left out' in line or ': as it is, with ' in line)]
        self.assertLessEqual(len(lines), 1)
        return lines[0] if lines else ''

    def assert_given(self, arcropolis, online=True, other=True, row_there=True, layout=None):
        want = mb.make_layout(layout or self.layout, True)
        want = ml.add_online(ml.add_row(want) if row_there else want)
        want = ml.less_online(want) if online else want
        want = ml.less_other(want) if other else want
        self.assertEqual(contents(self.gives(arcropolis, mb.LAYOUT)), contents(want))
        get = self.scripts.__getitem__
        script = get(ml.ONLINE_TOP_SCRIPT)
        self.assertEqual(self.gives(arcropolis, ml.ONLINE_TOP_SCRIPT), ml.join_less(script, ml.ONLINE_GONE) if online else script)
        script = ml.join_other(get(ml.OTHER_SCRIPT)) if row_there else get(ml.OTHER_SCRIPT)
        self.assertEqual(self.gives(arcropolis, ml.OTHER_SCRIPT), ml.join_less(script, ml.OTHER_GONE) if other else script)
        self.assert_window(arcropolis)
        for spot, there in (('online', online), ('other', other)):
            self.assertIn('SSBU_MENU_KEEP=1' if there else ": as it is, with ", self.said_of(spot), spot)

    def assert_window(self, arcropolis):
        """Vault > Replays with its four buttons, nothing left out."""
        self.assertEqual((contents(self.gives(arcropolis, ml.VAULT_LAYOUT)), self.gives(arcropolis, ml.VAULT_SCRIPT)),
                         (contents(ml.add_vault(self.popup)), ml.join_vault(self.scripts[ml.VAULT_SCRIPT])))

    def test_all_on_both_routes(self):
        for arcropolis in (False, True):
            if arcropolis:
                self.arcropolis()
            for command in ('vanilla', 'apply', 'apply'):   # (the third: kept as made, and told again)
                self.start(command, True, '1', keep=False)
                self.assert_given(arcropolis)
                self.assertIn('Smash 300 to the right, Options under its middle', self.said_of('online'))
            made = self.files()
            # the game's items kept: what a start without this made, and that again by turns
            self.start('apply', True, '1')
            self.assert_kept(arcropolis)
            self.assertEqual(sum('every item' in line for line in self.said), 1)
            self.start('apply', True, '1', keep=False)
            self.assertEqual(self.files(), made)
            for level in ('alone', 'text', 'row', 'control', '0'):
                self.start('apply', True, level, keep=False)
                self.assert_kept(arcropolis, level)
                self.assertFalse(any('every item' in line for line in self.said))
            self.start('apply', False, '1', keep=False)
            self.assert_nothing_left()

    def assert_kept(self, arcropolis, level='1'):
        """No button of the game's hidden, no script that takes one away."""
        now = contents(self.gives(arcropolis, mb.LAYOUT))
        for name in ('online_top', 'other_top'):
            self.assertEqual(now[f'blyt/{name}.bflyt'], contents(self.layout)[f'blyt/{name}.bflyt'], level)
        self.assertEqual(self.gives(arcropolis, ml.ONLINE_TOP_SCRIPT), self.scripts[ml.ONLINE_TOP_SCRIPT])
        other = self.scripts[ml.OTHER_SCRIPT]
        self.assertIn(self.gives(arcropolis, ml.OTHER_SCRIPT), (other, ml.join_other(other)))
        self.assertIn(self.gives(arcropolis, ml.VAULT_SCRIPT), (self.scripts[ml.VAULT_SCRIPT], ml.join_vault(self.scripts[ml.VAULT_SCRIPT])))
        self.assertEqual([self.said_of(spot) for spot in self.LINES], [''] * 2)

    def test_each_by_itself(self):
        """A mod's own script in one place: that one stays, said why, the others are made."""
        for arcropolis in (False, True):
            if arcropolis:
                self.arcropolis()
            for path, given, spot in ((ml.ONLINE_TOP_SCRIPT, {'online': False}, 'online'), (ml.OTHER_SCRIPT, {'other': False, 'row_there': False}, 'other')):
                with self.subTest(spot=spot, arcropolis=arcropolis):
                    self.mod('Theirs', {path: self.scripts[path]})
                    for _again in range(2):
                        self.start('apply', True, '1', keep=False)
                        self.assert_given(arcropolis, **given)
                        self.assertIn('Theirs has a script of its own', self.said_of(spot))
                    shutil.rmtree(self.root / 'mods' / 'Theirs')

    def test_a_layout_not_as_known(self):
        """An animation that shows one of them again: that place stays, its script too."""
        self.mod('Theirs', {mb.LAYOUT: menu(lambda f: online_top(f, [PANES[1]]))})
        self.start('apply', True, '1', keep=False)
        self.assert_given(False, online=False, layout=menu(lambda f: online_top(f, [PANES[1]])))
        self.assertIn('moves set_parts_btn_01', self.said_of('online'))

    def test_a_menu_that_cannot_be_read(self):
        """What lies in the main menu's layout stays; the replay window is a file of its own."""
        self.mod('Theirs', {mb.LAYOUT: b'not a layout'})
        for _again in range(2):
            self.start('apply', True, '1', keep=False)
            self.assertEqual([('left out' in self.said_of(s)) for s in ('online', 'other')], [False, False], self.said)
            self.assert_window(False)
            self.assertEqual(self.reads(ml.ONLINE_TOP_SCRIPT), self.scripts[ml.ONLINE_TOP_SCRIPT])
            self.assertEqual(self.reads(ml.OTHER_SCRIPT), self.scripts[ml.OTHER_SCRIPT])

    def test_the_switch(self):
        for env, want in (({}, False), ({'SSBU_SHOP_MENU': '1'}, False), ({'SSBU_SHOP_MENU': '1', 'SSBU_MENU_LEVEL': '1'}, True),
                          ({'SSBU_SHOP_MENU': '1', 'SSBU_MENU_LEVEL': 'plate'}, True), ({'SSBU_SHOP_MENU': '1', 'SSBU_MENU_LEVEL': 'alone'}, False),
                          ({'SSBU_SHOP_MENU': '1', 'SSBU_MENU_LEVEL': '1', 'SSBU_MENU_KEEP': '1'}, False),
                          ({'SSBU_SHOP_MENU': '1', 'SSBU_MENU_LEVEL': '1', 'SSBU_MENU_KEEP': '0'}, True), ({'SSBU_MENU_LEVEL': '1'}, False)):
            self.assertEqual(mods.menu_less_wanted(env), want, env)


# ---- the probe's search -------------------------------------------------------------------------------------------------------
class Find(tprobe.Tool):
    def test_in_the_scripts(self):
        far = 'ui/script/made_up/far.lc'
        says = dict(upvalues=[(1, 0)], constants=['open_Pallet', 'A pallet in a sentence', 'other'], code=[
            tprobe.abc(probe.GETTABUP, 0, 0, tprobe.K | 0), tprobe.abx(probe.LOADK, 1, 1), tprobe.abc(probe.CALL, 0, 2, 1), tprobe.abc(probe.RETURN, 0, 1)])
        with mock.patch.object(nso, 'Module', lambda path: program()):
            code, text = self.with_paths({far: tprobe.script(says), probe.SCRIPTS[1]: tprobe.script(tprobe.MAIN), 'ui/script/made_up/bad.lc': b'text'},
                                         '--find', 'PALLET', '--program', 'main')
        self.assertEqual(code, 0, text)
        self.assertIn(f'== {arc.hash40(far):#012x}: 1 functions name it', text)
        self.assertIn('f0 (main): open_Pallet', text)
        self.assertIn('calls: open_Pallet', text)
        self.assertNotIn('sentence', text)
        self.assertIn('pallet: in 1 of 3 compiled scripts, 1 of them not read', text)
        self.assertIn("the game's program: 2 names with pallet", text)
        self.assertIn('0x2010 pallet_menu: 0x8', text)
        self.assertIn('0x2020 pallet_none: nowhere by itself', text)
        self.assertNotIn('main_menu_top', text)   # (the main menu itself is not told)


def program():
    """A module as tools/nso.py gives it, with two names, the first asked for by adrp and add with an instruction between."""
    image = bytearray(0x4000)
    struct.pack_into('<3I', image, 0, 0x90000000 | (2 & 3) << 29 | (2 >> 2) << 5 | 3, 0xD503201F, 0x91000000 | 0x10 << 10 | 3 << 5)
    image[0x2010:0x201C], image[0x2020:0x202C] = b'pallet_menu\0', b'pallet_none\0'
    return SimpleNamespace(image=image, text=nso.Segment('text', 0, 0x1000), rodata=nso.Segment('rodata', 0x2000, 0x1000), data=nso.Segment('data', 0x3000, 0x1000), relocs=[])


for _name in [n for n in dir(tprobe.Tool) if n.startswith('test_')]:
    setattr(Find, _name, None)                  # (only its way to run the probe is used here)


if __name__ == '__main__':
    unittest.main()
