"""Options > Sound without its tabs and Options > Language without the languages that have no letters here (SSBU_MENU_LEVEL=1, unless
SSBU_MENU_KEEP=1): tools/menu_level.py less_sound, join_sound, less_language, join_language, and tools/mods.py's use of them. Made-up scripts and
layouts of the game's formats, no game data; names as long as their place allows (test_menu_row.py LONG).
  - the layouts: the tabs and their keys' signs are hidden and no other byte changes; Language has one arrangement more, in which each button that
    stays is reached by the cursor, and nothing of the game's is changed;
  - the scripts, where lua5.3 and luac5.3 are installed: L and R change no tab, every other key and call is as it was; the languages left out can be
    neither picked nor taken nor seen, unless the game is in one of them; an error in ours leaves the game's;
  - whole starts on both routes: each screen by itself, by the fonts that are there, and kept with the switch;
  - what Sound's Reset asks: found by its English text or its name, in whichever text file, and without a mode in the languages there are words for."""
import math
import os
import shutil
import struct
import subprocess
import sys
import tempfile
import unittest
from itertools import combinations
from pathlib import Path
from unittest import mock

ROOT = os.path.dirname(os.path.dirname(os.path.abspath(__file__)))
sys.path.insert(0, os.path.join(ROOT, 'tools'))
import menu_button as mb  # noqa: E402
import menu_level as ml  # noqa: E402
import mods  # noqa: E402
import msbt  # noqa: E402
import test_menu_button as tmb  # noqa: E402
import test_menu_online as onl  # noqa: E402
import test_menu_row as row  # noqa: E402
from test_css_layout import tag, target  # noqa: E402
from test_menu_row import IN, LONG, OUT, bflan, bflyt, contents, group, pane, part  # noqa: E402

ALL = (0, 8, 9, 10)
PLACES = [(-394.0, 276.0 - 126 * k) for k in range(6)] + [(278.0, 276.0 - 126 * k) for k in range(5)]


def screen_arc(name, secs, moves=()):
    slide = [tag(b'FLPA', [target(0, 2, 40.0)])]
    files = {f'blyt/{name}.bflyt': bflyt(name, *secs), 'info/layout.info': f'{name}.bflyt\0in\0out\0\0\0\0'.encode()}
    files |= {f'anim/{name}_{a}.bflan': bflan(a, ['inout'], [('anim_Rs_L_00', slide), *((n, slide) for n in moves)]) for a in ('in', 'out')}
    return row.menu_arc(files, row.menu_pictures())


def sound(moves=(), uses=ml.SOUND_TAB, more=()):
    tabs = [part(n, uses) for n in ml.SOUND_TABS]
    return screen_arc('option_sound_top', [
        pane(b'pan1', 'RootPane'), IN, pane(b'pan1', 'soundtop'), IN, *tabs, pane(b'pan1', 'set_layer'), IN, pane(b'pan1', 'anim_Rs_L_00'), OUT, OUT,
        pane(b'pan1', 'l_r_btn'), IN, part('sound_top_l_btn', 'com_btn_keyhelp_03'), part('sound_top_r_btn', 'com_btn_keyhelp_03'), *more, OUT,
        pane(b'pan1', LONG[24]), OUT, group('RootGroup', []), group('selector_01', list(ml.SOUND_TABS)), group(LONG[34], [LONG[24]])], moves)


def language(moves=(), places=PLACES, scale=1.0):
    buttons = [part(n, ml.LANGUAGE_BUTTON, at=(*at, 0), scale=scale) for n, at in zip(ml.LANGUAGE_PANES, places)]
    return screen_arc('option_language', [
        pane(b'pan1', 'RootPane'), IN, pane(b'pan1', 'anim_Rs_L_00'), IN, *buttons, part('btn_cursor', 'com_csr_lct0_01'), OUT, pane(b'pan1', LONG[24]), OUT,
        group('RootGroup', []), group('selector_0', [*ml.LANGUAGE_PANES, 'btn_cursor']), group('inout', ['anim_Rs_L_00']), group(LONG[34], [LONG[24]])], moves)


def arrangement(arc):
    """{pane: where our arrangement puts it}"""
    out = {}
    for name, body in ml.anim_every(contents(arc)['anim/option_language_os.bflan']):
        at = struct.unpack_from('<I', body, 32)[0]
        assert bytes(body[at:at + 4]) == b'FLPA'
        targets = [at + o for o in struct.unpack_from(f'<{body[at + 4]}I', body, at + 8)]
        got = {body[t + 1]: struct.unpack_from('<f', body, t + 16)[0] for t in targets}
        out[name] = (got[0], got[1])
    return out


def reached(places, first):
    """The buttons a cursor comes to from `first`, going only to what lies within 30 degrees of a pressed direction, the nearest."""
    seen, todo = {first}, [first]
    while todo:
        x, y = places[todo.pop()]
        for dx, dy in ((1, 0), (-1, 0), (0, 1), (0, -1)):
            near = []
            for n, (a, b) in places.items():
                along, aside = (a - x) * dx + (b - y) * dy, abs((a - x) * dy) + abs((b - y) * dx)
                if along > 0 and math.degrees(math.atan2(aside, along)) <= 30:
                    near.append((math.hypot(along, aside), n))
            if near and min(near)[1] not in seen:
                seen.add(min(near)[1])
                todo.append(min(near)[1])
    return seen


class Layouts(unittest.TestCase):
    def test_sound(self):
        game = sound()
        before, after = contents(game), contents(ml.less_sound(game))
        name = 'blyt/option_sound_top.bflyt'
        self.assertEqual([n for n in after if after[n] != before.get(n)], [name])
        self.assertEqual((len(after[name]), sum(a != b for a, b in zip(before[name], after[name]))), (len(before[name]), 4))   # (a bit of each pane)
        self.assertEqual({ml.pane_name(s) for s in ml.Layout(after[name]).secs if ml.pane_name(s) and not s[8] & 1}, {*ml.SOUND_TABS, 'l_r_btn'})

    def test_sound_refused(self):
        for arc, word in ((sound(moves=[ml.SOUND_TABS[1]]), 'moves set_parts_btn_tab_0_01'), (sound(moves=['l_r_btn']), 'moves l_r_btn'),
                          (sound(uses='another_layout'), 'is not a tab'), (sound(more=[pane(b'pan1', 'other')]), 'not the signs of two keys alone'),
                          (language(), 'option_sound_top')):
            with self.subTest(word=word), self.assertRaises(ml.Error) as e:
                ml.less_sound(arc)
            self.assertIn(word, str(e.exception))

    def test_language(self):
        game = language()
        before, after = contents(game), contents(ml.less_language(game, ALL))
        name = 'blyt/option_language.bflyt'
        self.assertEqual({n for n in after if after[n] != before.get(n)}, {name, 'anim/option_language_os.bflan', 'info/layout.info'})
        a, b = ml.Layout(before[name]), ml.Layout(after[name])
        ours = [s for s in b.secs if s[:4] == b'grp1' and ml.LANGUAGE_GROUP.encode() in s]
        self.assertEqual((len(ours), [s for s in b.secs if s not in ours]), (1, a.secs))   # (every pane as it was)
        self.assertEqual(b.group(ours[0])[2], [f'set_btn_0{k}' for k in range(1, 8)])
        self.assertEqual(after['info/layout.info'], b'option_language.bflyt\0in\0out\0os\0\0\0\0')

    def test_language_every_button_is_reached(self):
        """Whichever fonts are missing: the ones that stay close up in their columns, and the cursor comes from each to all."""
        for many in range(1, 5):
            for gone in combinations(ALL, many):
                places = arrangement(ml.less_language(language(), gone))
                self.assertEqual(sorted(places), [n for k, n in enumerate(ml.LANGUAGE_PANES) if k not in gone])
                for first in places:
                    self.assertEqual(reached(places, first), set(places), (gone, first))
        self.assertEqual(places, {f'set_btn_0{k}': at for k, at in zip(range(1, 8), PLACES[:5] + PLACES[6:8])})

    def test_language_refused(self):
        for arc, word in ((language(moves=['set_btn_03']), 'moves set_btn_03'), (language(places=PLACES[::-1]), 'two columns'),
                          (language(scale=0.9), 'not as large'), (sound(), 'option_language')):
            with self.subTest(word=word), self.assertRaises(ml.Error) as e:
                ml.less_language(arc, ALL)
            self.assertIn(word, str(e.exception))
        for missing in ((), (1,), (0, 11)):
            with self.assertRaises(ml.Error):
                ml.less_language(language(), missing)


# ---- the scripts, run ---------------------------------------------------------------------------------------------------------
SOUND = """
local view, keys, tabs, L, R, LEFT
local function open(mode) last_selected_mode_ = mode tabs:select_button(mode) tell('tab', mode) end
local function change()
  local now = tabs:get_selected_button_id()
  if keys:is_pressed(L) then repeat now = (now - 1) % MODE_NUM until tabs:is_selectable(now)
  elseif keys:is_pressed(R) then repeat now = (now + 1) % MODE_NUM until tabs:is_selectable(now) end
  if now == last_selected_mode_ then return false end
  open(now)
  return true
end
function setup()
  view = LayoutRootList.option_sound_top:get_root_view()
  keys = LayoutRootList.option_sound_top:get_virtual_input()
  L, R, LEFT = 'L', 'R', 'LEFT'
  keys:set_assign(L, {'l', 'lsl'}, false)
  tabs = LayoutButtonSelector:new()
  for k = 0, 2 do tabs:setup_button(k, 'set_parts_btn_tab_0_0' .. k) end
  view:get_pane('set_parts_key')
end
function main()
  keys:set_enable(true)
  open(MODE_INIT)
  while not done do
    if not change() and keys:is_repeated(LEFT) then tell('left') keys:terminate_repeat() end
    coroutine.yield()
  end
end
"""
SOUND_FLOW = """
local out = {}
function tell(...)
  local t = table.pack(...)
  for i = 1, t.n do t[i] = tostring(t[i]) end
  out[#out + 1] = table.concat(t, ' ')
end
local key
local input, root = {}, {}
function input.set_assign(s, a, b, c) assert(s == input) tell('assign', a, #b, c) end
function input.set_enable(s, on) assert(s == input) tell('enable', on) end
function input.is_pressed(s, k) assert(s == input) return key == k end
function input.is_repeated(s, k) assert(s == input) return key == k end
function input.terminate_repeat(s) assert(s == input) tell('ended') end
function root.get_root_view(s) assert(s == root) return {get_pane = function(_, n) tell('pane', n) end} end
function root.get_virtual_input(s) assert(s == root) return input end
LayoutRootList, MODE_NUM, MODE_INIT = {option_sound_top = root}, 3, 0
LayoutButtonSelector = {new = function()
  local now
  return {setup_button = function(_, k, n) tell('button', k, n) end, select_button = function(_, k) now = k end, get_selected_button_id = function() return now end,
          is_selectable = function(_, k) return k ~= 1 end}
end}
tell('returns', select('#', dofile(arg[1])))
setup()
local run = coroutine.create(main)
for k in arg[2]:gmatch('%S+') do key = k assert(coroutine.resume(run)) end
print(table.concat(out, '\\n'))
"""
LANGUAGE = """
local selector
local function prepare(view)
  selector = LayoutButtonSelector:new()
  selector:setup(view, 'selector_0', {})
  for k = 0, LANGUAGE_NUM - 1 do
    selector:setup_button(FIRST + k, string.format('set_btn_%02d', k))
    selector:get_button(FIRST + k):set_auto_check(false)
    local own = view:get_parts(selector:get_button(FIRST + k):get_name())
    own:set_visible(true)
  end
  for k = LANGUAGE_NUM, 10 do view:get_parts(string.format('set_btn_%02d', k)):set_visible(false) end
  selector:clear_selection()
  selector:set_enable(true)
  selector:set_focus(true)
end
function main()
  prepare(layout_view)
  selector:select_button(current_language)
  selector:get_button(current_language):check(true)
  layout_view:play_animation('in', 1.0)
  tell('decided', selector:get_decided_button_id())
end
"""
LANGUAGE_FLOW = """
local out, mode = {}, arg[4]
function tell(...)
  local t = table.pack(...)
  for i = 1, t.n do t[i] = tostring(t[i]) end
  out[#out + 1] = table.concat(t, ' ')
end
layout_view = {
  get_parts = function(_, n) return {set_visible = function(_, on) tell(n, 'visible', on) end} end,
  play_animation = function(_, n, speed) assert(math.type(speed) == 'float') tell('play', n) end}
current_language, LANGUAGE_NUM, FIRST = tonumber(arg[2]), tonumber(arg[3]), mode == 'from one' and 1 or 0
if mode == 'no pcall' then pcall = nil end
LayoutButtonSelector = {}
function LayoutButtonSelector.new(class)
  assert(class == LayoutButtonSelector)
  local names, m = {}, {}
  function m.setup(s, view, name) assert(s == m and view == layout_view) tell('setup', name) end
  function m.setup_button(s, id, name) assert(s == m) names[id] = name tell('button', id, name) end
  function m.get_button(s, id)
    assert(s == m and names[id])
    local b = {get_name = function() return names[id] end}
    for _, call in ipairs({'set_auto_check', 'check', 'set_decidable', 'set_selectable'}) do
      if not (mode == 'fails' and call == 'set_selectable') then b[call] = function(_, on) tell(names[id], call, on) end end
    end
    return b
  end
  for _, call in ipairs({'clear_selection', 'set_enable', 'set_focus', 'select_button'}) do m[call] = function(s, ...) assert(s == m) tell(call, ...) end end
  function m.get_decided_button_id(s) assert(s == m) return 5 end
  return m
end
tell('returns', select('#', dofile(arg[1])))
main()
print(table.concat(out, '\\n'))
"""


def run_lua(flow, data, *args):
    with tempfile.TemporaryDirectory() as d:
        Path(d, 'a.lc').write_bytes(data)
        Path(d, 'flow.lua').write_text(flow)
        subprocess.run(['luac5.3', '-p', '-l', '-l', 'a.lc'], cwd=d, check=True, stdout=subprocess.DEVNULL)
        done = subprocess.run(['lua5.3', 'flow.lua', 'a.lc', *map(str, args)], cwd=d, capture_output=True, text=True, timeout=20)
        assert done.returncode == 0, done.stderr
        return done.stdout.splitlines()


@unittest.skipUnless(shutil.which('lua5.3') and shutil.which('luac5.3'), 'lua5.3 is not installed')
class Scripts(unittest.TestCase):
    def test_sound(self):
        """L and R change nothing, all else goes to the game's keys and comes back as it was."""
        game = onl.compiled(SOUND)
        joined = ml.join_sound(game)
        before = run_lua(SOUND_FLOW, game, '- L - R LEFT')
        self.assertEqual(before[-5:], ['tab 0', 'tab 2', 'tab 0', 'left', 'ended'])
        self.assertEqual(run_lua(SOUND_FLOW, joined, '- L - R LEFT'), before[:-5] + ['tab 0', 'left', 'ended'])
        self.assertEqual(run_lua(SOUND_FLOW, joined, '- LEFT -'), run_lua(SOUND_FLOW, game, '- LEFT -'))

    def test_sound_refused(self):
        for source, word in ((SOUND.replace('is_pressed', 'is_down'), 'is_pressed'), (SOUND + "function more() return x:is_pressed(1) end\n", 'tabs are not changed'),
                             (SOUND + 'function more() return LayoutRootList end\n', 'LayoutRootList is not used'), (SOUND.replace('is_selectable', 'can_be_picked'), 'is_selectable')):
            with self.subTest(word=word), self.assertRaises(ml.Error) as e:
                ml.join_sound(onl.compiled(source))
            self.assertIn(word, str(e.exception))

    def test_language(self):
        game = onl.compiled(LANGUAGE)
        for missing in (ALL, (10,), (0, 9)):
            joined, panes = ml.join_language(game, missing), [f'set_btn_{k:02d}' for k in missing]
            for current, mode in ((1, ''), (7, ''), (2, 'from one'), (1, 'no pcall')):
                before = run_lua(LANGUAGE_FLOW, game, current, 11, mode)
                at = before.index('clear_selection')
                ours = [f'{p} {call} false' for p in panes for call in ('set_selectable', 'set_decidable')] + [f'{p} visible false' for p in panes] + ['play os']
                self.assertEqual(run_lua(LANGUAGE_FLOW, joined, current, 11, mode), before[:at] + ours + before[at:])

    def test_language_the_game_is_in_one_of_them(self):
        """The screen opens on that button, so all is the game's."""
        game = onl.compiled(LANGUAGE)
        joined = ml.join_language(game, ALL)
        for current in ALL:
            self.assertEqual(run_lua(LANGUAGE_FLOW, joined, current, 11, ''), run_lua(LANGUAGE_FLOW, game, current, 11, ''))
            self.assertEqual(run_lua(LANGUAGE_FLOW, joined, current + 1, 11, 'from one'), run_lua(LANGUAGE_FLOW, game, current + 1, 11, 'from one'))

    def test_language_fewer_of_them_and_an_error(self):
        game = onl.compiled(LANGUAGE)
        joined = ml.join_language(game, ALL)
        got = run_lua(LANGUAGE_FLOW, joined, 1, 9, '')   # (two that the script hides itself have no number)
        self.assertFalse([line for line in got if line.startswith(('set_btn_09 set', 'set_btn_10 set'))])
        self.assertIn('play os', got)
        self.assertEqual(run_lua(LANGUAGE_FLOW, joined, 1, 11, 'fails'), run_lua(LANGUAGE_FLOW, game, 1, 11, 'fails'))

    def test_language_refused(self):
        for source, word in ((LANGUAGE.replace('clear_selection', 'clear'), 'clear_selection'), (LANGUAGE + 'function more() return LayoutButtonSelector end\n', 'LayoutButtonSelector is not used'),
                             (LANGUAGE + 'function more(s) s:clear_selection() end\n', 'its selector is not used')):
            with self.subTest(word=word), self.assertRaises(ml.Error) as e:
                ml.join_language(onl.compiled(source), ALL)
            self.assertIn(word, str(e.exception))

    def test_the_players_script(self):
        """Byte for byte, but for where its globals come from and one name; and the stack is enough."""
        for source, join, old, new in ((SOUND, ml.join_sound, ml.ROOTS, ml.SOUND_ROOTS), (LANGUAGE, lambda d: ml.join_language(d, ALL), ml.SELECTOR_CLASS, ml.LANGUAGE_SELECTOR)):
            game = onl.compiled(source)
            main, joined = ml.read_script(game), join(game)
            body = bytearray(game[main.at:])
            body[main.upvalues_at - main.at] = 0
            self.assertIn(bytes(body).replace(old.encode() + b'\x04', new.encode() + b'\x04').replace(old.encode() + b'\x13', new.encode() + b'\x13'), joined)
            for f in [g for h in ml.read_script(joined).functions[:-1] for g in ml.functions_of(h)]:
                for i in f.code:
                    if i & 63 not in (ml.JMP, ml.EQ):
                        self.assertLess((i >> 6 & 255) + (i & 63 == ml.SELF), f.stack)

    def test_by_hand(self):
        with tempfile.TemporaryDirectory() as d:
            for cmd, name, data, want in (('join', 'option_sound_top.lc', onl.compiled(SOUND), lambda x: ml.join_sound(x)),
                                          ('join', 'option_language.lc', onl.compiled(LANGUAGE), lambda x: ml.join_language(x, (0, 10))),
                                          ('sound', 'a.arc', sound(), lambda x: ml.less_sound(x)), ('language', 'b.arc', language(), lambda x: ml.less_language(x, (0, 10)))):
                Path(d, name).write_bytes(data)
                ml.main([cmd, os.path.join(d, name), os.path.join(d, 'out')] + ['--missing', '0,10'] * ('language' in cmd + name))
                self.assertEqual(Path(d, 'out').read_bytes(), want(data))


# What Reset asks, as the game may have it: the tab's name in the text, or a mark that stands for it (two numbers, a size in bytes, and as much more).
NAMED, MARKED = 'Return TV Mode sound options\nto default?', 'Return \x0e\x01\x02\x04\x05\x06 sound options to default?'
KEEPS = [r for r in mods.REGIONS if r not in mb.ENGLISH and r not in mb.LANGUAGE_OF]


class Question(unittest.TestCase):
    def test_found(self):
        asks, tabs = ml.SOUND_ASKS, {ml.SOUND_ASKS + '_tv': 'TV Mode', 'mnu_other': 'Sound options', 'pop_other': 'Return all options to default?'}
        self.assertEqual(ml.reset_labels([{asks: 'fragt', **tabs}, {asks: MARKED, **tabs}]), (asks,))
        self.assertEqual(ml.reset_labels([{'a': NAMED, 'b': NAMED.replace('TV', 'Handheld'), **tabs}]), ('a', 'b'))
        self.assertEqual(ml.reset_labels([{asks: 'in other words', **tabs}]), (asks,))   # (by the name the script has)
        self.assertEqual((ml.reset_labels([tabs]), ml.reset_labels([])), ((), ()))

    def test_the_words(self):
        said = {r: msbt.read_xmsbt(mb.text_patch(((ml.SOUND_ASKS, mb.SOUND_RESET),), r, False)) for r in mods.REGIONS}
        self.assertEqual({r for r, t in said.items() if not t}, set(KEEPS))   # (no words of ours: the game's stay)
        self.assertEqual({said[r][0][1] for r in mb.ENGLISH}, {'Return sound options to default?'})
        for region, language in mb.LANGUAGE_OF.items():
            text = said[region][0][1]
            self.assertIn(mb.catalog(language)[mb.RESET_LINE], text)
            self.assertIn(text[-1], '?？', region)
        self.assertEqual((said['us_es'][0][1][0], said['eu_fr'][0][1][-2:]), ('¿', ' ?'))
        with mock.patch.object(mb, 'LOCALES', 'none'):   # (a copy of the tools alone: English in English only)
            self.assertEqual(msbt.read_xmsbt(mb.text_patch(((ml.SOUND_ASKS, mb.SOUND_RESET),), 'eu_de', False)), [])


@unittest.skipUnless(shutil.which('luac5.3'), 'luac5.3 is not installed')
class Starts(tmb.StartsCase):
    files_ = None
    PATHS = {'sound': (ml.SOUND_LAYOUT, ml.SOUND_SCRIPT), 'language': (ml.LANGUAGE_LAYOUT, ml.LANGUAGE_SCRIPT)}

    def game_files(self):
        if Starts.files_ is None:
            Starts.files_ = {mb.LAYOUT: onl.arc_with(), tmb.MSG: tmb.GAME_TEXT, ml.SOUND_LAYOUT: sound(), ml.SOUND_SCRIPT: onl.compiled(SOUND),
                             ml.LANGUAGE_LAYOUT: language(), ml.LANGUAGE_SCRIPT: onl.compiled(LANGUAGE)}
        return dict(self.files_)

    def gives(self, arcropolis, path):
        """What the game gets; with ARCropolis None where we made nothing."""
        if not arcropolis:
            return self.reads(path)
        f = self.root / 'mods' / mods.MENU_BUTTON / path
        return f.read_bytes() if f.exists() else None

    def said_of(self, spot):
        got = [line for line in self.said if f"the game's Options > {spot.capitalize()}: " in line]
        self.assertLessEqual(len(got), 1)
        return got[0] if got else ''

    def assert_given(self, arcropolis, sound=True, missing=ALL, theirs=None):
        own = self.files_ | (theirs or {})
        want = {}
        if sound:
            want |= {ml.SOUND_LAYOUT: ml.less_sound(own[ml.SOUND_LAYOUT]), ml.SOUND_SCRIPT: ml.join_sound(own[ml.SOUND_SCRIPT])}
        if missing:
            want |= {ml.LANGUAGE_LAYOUT: ml.less_language(own[ml.LANGUAGE_LAYOUT], missing), ml.LANGUAGE_SCRIPT: ml.join_language(own[ml.LANGUAGE_SCRIPT], missing)}
        for path in sum(self.PATHS.values(), ()):
            self.assertEqual(self.gives(arcropolis, path), want.get(path, None if arcropolis else own[path]), path)

    def font(self, name, first=0x00010000):
        """A made-up font as the firmware keeps one: its header, and a first word that is TrueType's once decoded."""
        key = 0x49621806
        self.put(f'dump/fonts/{name}.bfttf', struct.pack('>4I', key ^ 0x7F9A0218, key, first ^ key, 0))

    def test_both_routes(self):
        for arcropolis in (False, True):
            if arcropolis:
                self.arcropolis()
            for command in ('vanilla', 'apply', 'apply'):
                self.start(command, True, '1', keep=False)
                self.assert_given(arcropolis)
                self.assertIn('without its tabs', self.said_of('sound'))
                self.assertIn('no letters for them: Japanese, Simplified Chinese, Traditional Chinese, Korean', self.said_of('language'))
            for level, keep in (('1', True), ('alone', False), ('0', False)):
                self.start('apply', True, level, keep=keep)
                self.assert_given(arcropolis, False, ())
                self.assertEqual((self.said_of('sound'), self.said_of('language')), ('', ''))
                self.assertEqual(any('Options > Sound and Options > Language: every item' in line for line in self.said), keep)
            self.start('apply', False, '1', keep=False)
            self.assert_nothing_left()

    def game(self, files, regional={}):
        (self.root / 'dump' / 'modules' / 'romfs.cfg').write_bytes(tmb.game_image(self.root / 'dump' / 'modules', self.game_files() | files | {p: tmb.GAME_TEXT for p in regional}, regional))

    def test_the_question_in_the_menus_texts(self):
        self.question(tmb.MSG)

    def test_the_question_in_a_file_of_its_own(self):
        self.question(ml.ASK_FILES[1].replace('.xmsbt', '.msbt'))

    def question(self, where):
        """For each region, on both routes; with the game's items kept it is the game's."""
        asks = {r: tmb.a_msbt([('other', 'kept'), (ml.SOUND_ASKS, MARKED if r in mb.ENGLISH else 'words of ' + r)]) for r in mods.REGIONS}
        self.game({}, {tmb.MSG: {r: tmb.a_msbt([('other', 'kept ' + r)]) for r in mods.REGIONS}} | {where: asks})
        ours = {r: mb.say(mb.SOUND_RESET, mb.LANGUAGE_OF.get(r), mb.catalog(mb.LANGUAGE_OF.get(r, 'none'))) for r in mods.REGIONS if r not in KEEPS}
        told = f"its Reset asks for no mode ({Path(where).stem}: {ml.SOUND_ASKS}; the game's own words in {', '.join(sorted(KEEPS))})"
        for keep in (False, False, True, False):   # (the second: kept as made, and told again)
            self.start('apply', True, '1', keep=keep)
            for r in mods.REGIONS:
                theirs = msbt.Msbt(asks[r]).text(ml.SOUND_ASKS)
                self.assertEqual(msbt.Msbt(self.reads(where, r)).text(ml.SOUND_ASKS), theirs if keep else ours.get(r, theirs), r)
            self.assertEqual(told in self.said_of('sound'), not keep, self.said)
        self.arcropolis()
        self.start('apply', True, '1', keep=False)
        top = self.root / 'mods' / mods.MENU_BUTTON / 'ui' / 'message'
        texts = {p.stem.split('+')[1]: dict(msbt.read_xmsbt(p.read_bytes())).get(ml.SOUND_ASKS) for p in top.glob(Path(where).stem + '+*.xmsbt')}
        self.assertEqual({r: t for r, t in texts.items() if t}, ours)

    def test_no_question_found(self):
        """The tabs are gone all the same, and it is told that the question stayed."""
        for _again in range(2):
            self.start('apply', True, '1', keep=False)
            self.assertIn('its Reset still names a mode (its text is not in msg_menu, ', self.said_of('sound'))
            self.assert_given(False)

    def test_the_tabs_that_stay_keep_the_question(self):
        self.game({tmb.MSG: tmb.a_msbt([('other', 'kept'), (ml.SOUND_ASKS, NAMED)])})
        for theirs, want in ((False, mb.SOUND_RESET), (True, NAMED)):
            if theirs:
                self.mod('Theirs', {ml.SOUND_SCRIPT: b'their own'})
            self.start('apply', True, '1', keep=False)
            self.assertEqual(msbt.Msbt(self.reads(tmb.MSG)).text(ml.SOUND_ASKS), want)

    def test_the_fonts_that_are_there(self):
        self.start('apply', True, '1', keep=False)
        for number in (8, 0, 10, 9):
            self.font(ml.LANGUAGE_FONTS[number][1])
            missing = mods.unreadable_languages(self.tree)
            self.assertNotIn(number, missing)
            self.start('apply', True, '1', keep=False)
            self.assert_given(False, missing=missing)
        self.assertEqual(missing, ())
        self.assertIn("fonts are here for every language", self.said_of('language'))
        self.font(ml.LANGUAGE_FONTS[10][1], 0x12345678)   # (no font once decoded: the runtime takes the open one)
        self.put(f'dump/fonts/{ml.LANGUAGE_FONTS[0][1]}.bfttf', b'short')
        self.assertEqual(mods.unreadable_languages(self.tree), (0, 10))

    def test_each_by_itself(self):
        for arcropolis in (False, True):
            if arcropolis:
                self.arcropolis()
            for spot, (layout, script) in self.PATHS.items():
                for path, data, why in ((script, self.files_[script] + b' ', 'Theirs has a script of its own'), (layout, b'no layout', 'as it is, with ')):
                    with self.subTest(spot=spot, path=path, arcropolis=arcropolis):
                        self.mod('Theirs', {path: data})
                        for _again in range(2):
                            self.start('apply', True, '1', keep=False)
                            self.assert_given(arcropolis, spot != 'sound', () if spot == 'language' else ALL, {path: data})
                            self.assertIn(why, self.said_of(spot))
                            self.assertIn('as it is', self.said_of(spot))
                        shutil.rmtree(self.root / 'mods' / 'Theirs')

    def test_a_menu_that_cannot_be_read(self):
        """These screens are files of their own: made without the button too."""
        self.mod('Theirs', {mb.LAYOUT: b'not a layout'})
        for _again in range(2):
            self.start('apply', True, '1', keep=False)
            self.assert_given(False)
            self.assertIn('without its tabs', self.said_of('sound'))

    def test_a_game_without_the_screen(self):
        real = mods.menu_layout
        with mock.patch.object(mods, 'menu_layout', lambda *a: (None, None) if a[-1] == ml.SOUND_LAYOUT else real(*a)):
            self.start('apply', True, '1', keep=False)
        self.assert_given(False, sound=False)
        self.assertIn('the game has no such screen here', self.said_of('sound'))


if __name__ == '__main__':
    unittest.main()
