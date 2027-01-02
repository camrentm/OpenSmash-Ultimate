"""The launcher's pages in the game's window (runtime/gpu_pages.h, gpu_menu.c player_opens): opened in place of the settings menu,
their picture taken from the launcher and faded in and out over the darkened game, pads, keys and the pointer passed on, away by themselves as a match begins, and the
settings menu as before without a launcher. The game is lobbymenutest (tools/dev), the launcher made up here. Loopback only."""
import os
import re
import shutil
import socket
import struct
import sys
import tempfile
import threading
import time
import unittest
from pathlib import Path

ROOT = Path(__file__).resolve().parent.parent
sys.path.insert(0, str(ROOT / 'tests'))
from netproto import until  # noqa: E402
from test_lobby_menu import HAVE_CLANG, AnsweringLobby, Menu, build  # noqa: E402

HEADER = (ROOT / 'runtime' / 'gpu_pages.h').read_text(encoding='utf-8')
W, H, PIXELS = 2560, 1440, 8192
PICTURE = W * H * 4
DARK, DARK_MATCH, FADE = (int(re.search(rf'\b{n} = (\d+)', HEADER)[1]) for n in ('PAGES_DARK', 'PAGES_DARK_MATCH', 'PAGES_FADE_MS'))
MATCH_AT, RUNS, NET = 112, 1, 2
SIZE = PIXELS + 3 * PICTURE
MAGIC = 0x4750534F
OPEN, CLOSED, FRAME, KEY, CHAR, MOUSE = range(1, 7)
CLOSE, SETTINGS, QUIT, GAME_SCREEN, GAME_VALUE = range(1, 6)


class Launcher:
    """The other side: the memory file and the pipe's end that reads."""
    def __init__(self, folder):
        self.file, name = Path(folder, 'pages'), str(Path(folder, 'pipe'))
        head = struct.pack('<IIii', MAGIC, 1, 1, 0)
        with open(self.file, 'wb') as f:
            f.write(head)
            f.truncate(SIZE)
        self.mem = open(self.file, 'r+b', buffering=0)
        self.notes, self.mine, self.orders = [], 0, 0
        self.listen = socket.socket(socket.AF_UNIX)
        self.listen.bind(name)
        self.listen.listen(1)
        self.game = None
        self.setting = f'{self.file}|{name}'
        threading.Thread(target=self.read, daemon=True).start()

    def read(self):
        try:
            self.game, _ = self.listen.accept()
            data = b''
            while got := self.game.recv(4096):
                data += got
                while len(data) >= 16:
                    self.notes.append(struct.unpack('<Iiii', data[:16]))
                    data = data[16:]
        except OSError:
            pass

    def at(self, place, fmt):
        self.mem.seek(place)
        return struct.unpack(fmt, self.mem.read(struct.calcsize(fmt)))

    def put(self, place, data):
        self.mem.seek(place)
        self.mem.write(data)

    def picture(self, w, h, rgba):
        self.put(PIXELS + self.mine * PICTURE, bytes(rgba) * (w * h))
        self.put(16 + self.mine * 8, struct.pack('<ii', w, h))
        was, = self.at(8, '<i')   # (the game stands still between two commands: no exchange needed)
        self.put(8, struct.pack('<i', self.mine | 4))
        self.mine = was & 3

    def order(self, what, a=0, b=0):
        self.put(1792 + self.orders % 32 * 16, struct.pack('<Iiii', what, a, b, 0))
        self.orders += 1
        self.put(12, struct.pack('<i', self.orders))

    def said(self, wait=2.0):
        """The notes so far without the frames', once none has come for a moment."""
        end, n = time.time() + wait, -1
        while time.time() < end and n != len(self.notes):
            n = len(self.notes)
            time.sleep(0.05)
        return [x for x in self.notes if x[0] != FRAME]

    def close(self):
        for s in (self.game, self.listen):
            if s:
                s.close()
        self.mem.close()


@unittest.skipUnless(HAVE_CLANG and os.name == 'posix' and os.uname().sysname == 'Linux', 'needs clang on Linux (a Unix socket; no pages on macOS yet)')
class GamePages(unittest.TestCase):
    @classmethod
    def setUpClass(cls):
        cls.top = tempfile.mkdtemp(prefix='pages')
        cls.exe = build(cls.top)

    @classmethod
    def tearDownClass(cls):
        shutil.rmtree(cls.top, ignore_errors=True)

    def start(self, **more):
        folder = tempfile.mkdtemp(dir=self.top)
        l = Launcher(folder)
        self.addCleanup(l.close)
        m = Menu(self.exe, self.top, SSBU_PAGES=l.setting, **more)
        self.addCleanup(m.p.kill)
        m.ok('frame 0')
        return l, m

    def test_where_to_sign_in(self):
        """Not signed in, with the launcher's pages behind the game: the notice names the page. The sign-in's file is read again
        while the game runs, so with its name signing in is enough; without it the game has to start again."""
        words = b'sign in to OpenSmash (the launcher) to play online'
        ticket = Path(self.top, 'online_pass.txt')
        for file, language, says in ((ticket, 'en', 'Sign in under OpenSmash > Profile to play online.'),
                                     ('', 'en', 'Sign in under OpenSmash > Profile, then restart the game to play online.'),
                                     ('', 'de', 'Melde dich unter OpenSmash > Profil an und starte das Spiel neu, um online zu spielen.')):
            with self.subTest(says):
                lobby = AnsweringLobby(refuses=(7, words))
                self.addCleanup(lobby.close)
                _, m = self.start(SSBU_NET_RELAY=lobby.address, SSBU_OFFICIAL_LOBBY=lobby.address, SSBU_NET_PROTOCOL=3, SSBU_ONLINE_TICKET_FILE=file,
                                  SSBU_UI_LANGUAGE=language)
                m.ask('net 0.1')
                self.assertTrue(until(lambda: m.ask('refused') == 'refused 1', 5), ''.join(m.log))
                self.assertEqual(m.toast(), says)
                if file:   # (signed in on that page: the launcher writes the file, and the lobby lets the game in)
                    ticket.write_text('0123|Alpha|4102444800.sig')
                    lobby.wants = b'0123|Alpha|4102444800.sig'
                    self.assertTrue(until(lambda: m.ask('net 1').split()[-1] == '1', 12), ''.join(m.log))
                    self.assertEqual(m.ask('refused'), 'refused 0')

    def pages(self, m, file=''):
        return tuple(map(int, m.ask(f'pages {file}').split()[1:]))

    def menu(self, m):
        got = int(m.ask('rows').split()[1])
        return got

    def test_numbers_are_the_launchers(self):
        cs = (ROOT / 'OpenSmash.Avalonia' / 'GamePages.cs').read_text(encoding='utf-8')
        for name, value in (('Magic', MAGIC), ('PicturesAt', PIXELS), ('MostWide', W), ('MostHigh', H)):
            self.assertRegex(cs, rf'\b{name} = (0x{value:X}|{value})\b')
        self.assertIn('Order { Close = 1, Settings, Quit, GameScreen, GameValue }', cs)
        self.assertIn('ValuesAt = 44', cs)
        self.assertIn(f'MatchAt = {MATCH_AT}', cs)
        self.assertIn(f'at {MATCH_AT}: PAGES_MATCH_*', HEADER)
        self.assertIn(f'PAGES_MATCH_RUNS = {RUNS}', HEADER)
        self.assertIn(f'PAGES_MATCH_NET = {NET}', HEADER)
        self.assertIn('PAGES_MAGIC = 0x4750534F, PAGES_VERSION = 1, PAGES_W = 2560, PAGES_H = 1440', HEADER)

    def test_picture_and_input(self):
        l, m = self.start()
        m.key('ESC')
        self.assertEqual(self.pages(m), (1, 0, 0))   # (open, nothing painted yet)
        l.picture(320, 180, (1, 2, 3, 255))
        out = Path(l.file.parent, 'shown')
        self.assertEqual(self.pages(m, out), (1, 320, 180))
        self.assertEqual(out.read_bytes(), bytes((1, 2, 3, 255)) * (320 * 180))
        l.picture(640, 360, (9, 8, 7, 255))
        self.assertEqual(self.pages(m), (1, 640, 360))
        self.assertEqual(self.pages(m), (1, 640, 360))   # (nothing new: the same one again)
        m.ok('raw 41 5 6 -7 8')
        self.pages(m)
        name, kind, _, connected, raw, *axis = l.at(256, '<96s24s40sII4i')
        self.assertEqual((name.rstrip(b'\0'), kind.rstrip(b'\0'), connected, raw, axis), (b'Stand-in pad', b'xboxone', 1, 0x41, [5, 6, -7, 8]))
        m.ok('mouse 480 270')
        m.ok('click L')
        m.ok('mouse 5000 270')   # (dragged off the picture: at its edge)
        self.assertEqual(m.ask('mouseup'), 'mouseup 1')
        m.ok('mouse 5000 270')
        m.ok('wheel D')
        self.assertEqual((m.ask('vkey 65 1 1'), m.ask('vkey 65 0'), m.ask('vkey 0x7A 1'), m.ask('text 233')), ('vkey 1', 'vkey 1', 'vkey 0', 'text 1'))
        at, right = 65534 // 4, 1919 * 65534 // 1920
        self.assertEqual(l.said()[1:], [(MOUSE, at, at, 0), (MOUSE, at, at, 1), (MOUSE, right, at, 0), (MOUSE, right, at, 2),
                                        (MOUSE, 65535, 65535, 6), (KEY, 65, 1, 1), (KEY, 65, 0, 0), (CHAR, 233, 0, 0)])

    def fade(self, m, secs, fps=60):
        """That many seconds of presents: [(ms, up, input held back, the game's darkness, the page's alpha, pixels above its place)]."""
        n = int(m.ask(f'fade {secs} {fps}').split()[1])
        return [tuple(float(x) for x in m.answer().split()) for _ in range(n)]

    def asked(self, l, m):
        """Opened by the main menu's button, the launcher's first picture there a present later (one from before they open is none)."""
        m.ok('ask')
        self.fade(m, 1 / 60)
        l.picture(320, 180, (1, 2, 3, 255))

    def rises(self, rows, i, to, fps):
        """Row i goes up without a step back, slowly at both ends, and is there within the fade's time and a present."""
        got = [r[i] for r in rows]
        self.assertGreater(got[0], 0)
        self.assertEqual((got, got[-1]), (sorted(got), to))
        there = got.index(to)
        self.assertGreaterEqual(there, 4 if fps == 30 else 9)
        self.assertLessEqual(rows[there][0], FADE + 1)

    def test_coming_in(self):
        for fps in (30, 60, 120):
            with self.subTest(fps=fps):
                l, m = self.start()
                m.ok('ask')   # (the main menu's button)
                rows = self.fade(m, 0.4, fps)
                self.assertTrue(all(r[1:3] == (1, 1) and r[4] == 0 for r in rows))
                self.rises(rows, 3, DARK, fps)   # (from the very first present on)
                l.picture(320, 180, (1, 2, 3, 255))
                rows = self.fade(m, 0.4, fps)
                self.assertTrue(all(r[3] == DARK for r in rows))
                self.rises(rows, 4, 255, fps)
                above = [r[5] for r in rows]
                self.assertEqual((above, above[-1]), (sorted(above, reverse=True), 0))
                self.assertTrue(20 < above[0] < 40, above[0])

    def test_a_late_picture_and_a_slow_present(self):
        l, m = self.start()
        m.ok('ask')
        self.assertEqual(self.fade(m, 2.8)[-1][1:5], (1, 1, DARK, 0))
        l.picture(320, 180, (1, 2, 3, 255))
        rows = self.fade(m, 1, 5)   # (200 ms a present: it still comes in over several)
        self.assertEqual([r[4] for r in rows], sorted(r[4] for r in rows))
        self.assertGreaterEqual(sum(0 < r[4] < 255 for r in rows), 4)
        self.assertEqual(rows[-1][1], 1)   # (more than 3 s now, and no settings menu: there is a picture)
        m.ok('ask')
        self.assertEqual((self.pages(m)[0], self.menu(m)), (1, 0))

    def test_no_picture_in_three_seconds(self):
        l, m = self.start()
        m.ok('ask')
        rows = self.fade(m, 3.2)
        up = [r[0] for r in rows if r[1]]
        self.assertTrue(2950 < up[-1] < 3050, up[-1])
        self.assertTrue(all(r[2] for r in rows))
        self.assertEqual(self.menu(m), 1)

    def test_going_out(self):
        for fps in (30, 60, 120):
            with self.subTest(fps=fps):
                l, m = self.start()
                m.ok('ask')
                self.fade(m, 0.3)
                l.picture(320, 180, (1, 2, 3, 255))
                self.fade(m, 0.3)
                l.order(CLOSE)
                rows = self.fade(m, 0.4, fps)
                self.assertTrue(all(r[1] == 0 for r in rows))
                seen = [r for r in rows if r[3] or r[4]]
                self.assertLessEqual(len(seen), FADE * fps // 1000 + 1)
                self.assertGreaterEqual(sum(0 < r[4] < 255 for r in seen), 4 if fps == 30 else 9)
                for i in (3, 4):
                    self.assertEqual([r[i] for r in rows], sorted((r[i] for r in rows), reverse=True))
                self.assertTrue(all(r[2] for r in seen))
                self.assertFalse(any(r[2] for r in rows[len(seen) + 1:]))   # (at the latest one present after the last darkness)
                self.assertEqual([x[0] for x in l.said()], [OPEN, CLOSED])

    def test_a_press_while_they_go(self):
        for button in ('A', 'X', 'MINUS', 'UP'):   # (X and -: the settings menu's keys know them not)
            with self.subTest(button=button):
                l, m = self.start()
                self.asked(l, m)
                self.fade(m, 0.3)
                l.order(CLOSE)
                self.fade(m, 0.1)
                m.ok(f'pad {button} 0')
                self.assertTrue(all(r[2] for r in self.fade(m, 0.5)))   # (held still: not a press in the game's menu)
                m.ok('pad - 0')
                self.assertEqual(self.fade(m, 0.02)[0][2], 0)

    def test_turning_round(self):
        l, m = self.start()
        self.asked(l, m)
        a = self.fade(m, 0.1)
        l.order(CLOSE)
        b = self.fade(m, 0.05)
        m.ok('ask')
        c = self.fade(m, 0.05)
        l.picture(640, 360, (1, 2, 3, 255))
        d = self.fade(m, 0.3)
        alphas, darks = ([r[i] for r in a + b + c + d] for i in (4, 3))
        self.assertLess(max(abs(x - y) for x, y in zip(alphas, alphas[1:])), 45)   # (no jump anywhere)
        self.assertLess(max(abs(x - y) for x, y in zip(darks, darks[1:])), 40)
        self.assertTrue(all(r[2] for r in a + b + c + d))
        self.assertLess(c[-1][4], b[-1][4])   # (the old picture goes on leaving)
        self.assertEqual(d[-1][3:], (DARK, 255, 0))

    def test_a_match_does_not_wait(self):
        l, m = self.start()
        self.asked(l, m)
        self.fade(m, 0.3)
        l.order(CLOSE)
        self.fade(m, 0.05)
        m.ok('match 1')   # (as they leave)
        self.assertEqual(self.fade(m, 0.02)[0][1:5], (0, 0, 0, 0))

    def test_the_launcher_dies(self):
        l, m = self.start()
        self.asked(l, m)
        self.fade(m, 0.3)
        l.said()
        l.game.shutdown(socket.SHUT_RDWR)
        l.game.close()
        m.ok('pad A 0')
        rows = self.fade(m, 0.4)
        self.assertGreaterEqual(sum(0 < r[4] < 255 for r in rows), 9)
        self.assertEqual(rows[-1][1:5], (0, 1, 0, 0))   # (gone, and A is still held)
        m.ok('pad - 0')
        self.assertEqual(self.fade(m, 0.02)[0][2], 0)

    def test_what_a_page_lets_through(self):
        """The game darkened behind a page's clear parts, the colours multiplied by the alpha as the launcher paints them."""
        l, m = self.start()
        out = Path(l.file.parent, 'shot')
        def pixel():
            m.ok(f'shot {out}')
            return tuple(out.read_bytes()[:3])
        game = pixel()
        m.ok('ask')
        self.fade(m, 0.3)
        dark = tuple(c * (255 - DARK) / 255 for c in game)
        for rgba in ((0, 0, 0, 0), (100, 50, 0, 128), (10, 20, 30, 255)):
            l.picture(320, 180, rgba)
            self.fade(m, 0.3)
            for got, page, behind in zip(pixel(), rgba, dark):
                self.assertAlmostEqual(got, page + behind * (255 - rgba[3]) / 255, delta=1.5)

    def test_closing(self):
        l, m = self.start()
        for close in ('order', 'home', 'match'):
            m.key('ESC')
            self.assertEqual(self.pages(m)[0], 1)
            if close == 'order':
                l.order(CLOSE)
                m.ok('frame 0')
            elif close == 'home':
                m.ok('home 2')
                m.ok('home 1')
            else:
                m.ok('match 1')
            self.assertEqual((self.pages(m)[0], self.menu(m)), (0, 0), close)
        self.assertEqual([x[:2] for x in l.said()], [(OPEN, 0), (CLOSED, 0), (OPEN, 1920), (CLOSED, 0), (OPEN, 1920), (CLOSED, 1)])
        m.key('ESC')   # (a match under way: the light menu)
        self.assertEqual((self.pages(m)[0], self.menu(m)), (0, 1))

    def test_a_paused_fight_can_have_the_pages(self):
        """A match whose fighters have stood still for half a second is paused, and outside a room the
        pages open over it. They close when it goes on, and a room's match keeps the light menu."""
        l, m = self.start()

        def menu():   # (with its rows read, so that more can be asked)
            first = m.ask('rows').split()
            for _ in range(int(first[4])):
                m.answer(15)
            return int(first[1])

        def shut():
            m.key('ESC')
            self.assertEqual(menu(), 0)
        m.ok('fight 1')
        m.key('ESC')   # (set up, and no line yet: loading)
        self.assertEqual((self.pages(m)[0], menu()), (0, 1))
        shut()
        self.assertEqual(m.ask('line'), 'ok 1')
        m.ok('later 0.3')
        m.key('ESC')   # (running)
        self.assertEqual((self.pages(m)[0], menu()), (0, 1))
        shut()
        m.ok('later 0.6')
        m.key('ESC')   # (paused)
        self.assertEqual((self.pages(m)[0], menu()), (1, 0))
        self.assertEqual(l.said()[-1][::3], (OPEN, 16 + 13))   # (the page made for a pause)
        m.ask('line')   # (it goes on under them: shut, as when a match begins)
        m.ok('frame 0')
        self.assertEqual(self.pages(m)[0], 0)
        m.ok('later 0.6')
        m.ok('match 1')
        m.key('ESC')   # (paused, but a room's)
        self.assertEqual((self.pages(m)[0], menu()), (0, 1))
        shut()
        m.ok('match 0')
        m.ok('fight 0')
        m.ok('frame 0')
        m.ok('fight 1')
        m.ok('later 5')
        m.key('ESC')   # (the next match, not yet running: the one before is forgotten)
        self.assertEqual((self.pages(m)[0], menu()), (0, 1))

    def test_the_countdown_keeps_the_light_menu(self):
        """The fighters run before the fight flag is set, in the 3-2-1, and the pages stay shut there as in the
        match. On the results screen they run too, in the fight's scene, and that is no countdown: a fight that ended is remembered
        until its scene has been left."""
        l, m = self.start()

        def menu():
            first = m.ask('rows').split()
            for _ in range(int(first[4])):
                m.answer(15)
            return int(first[1])
        m.ask('line')
        m.key('ESC')   # (3-2-1)
        self.assertEqual((self.pages(m)[0], menu()), (0, 1))
        m.key('ESC')
        self.assertEqual(menu(), 0)
        m.ok('fight 1')
        m.ask('line')
        m.ok('frame 0')
        m.ok('scene 1')
        m.ok('frame 0')
        m.ok('fight 0')
        m.ok('later 2')
        m.ask('line')
        m.key('ESC')   # (the results screen: the fight's scene still, and its fight over)
        self.assertEqual((self.pages(m)[0], menu()), (1, 0))
        self.assertEqual(l.said()[-1][::3], (OPEN, 0))
        m.ok('scene 0')   # (the selects)
        m.ok('frame 0')
        m.ok('scene 1')
        m.ok('later 2')
        m.ask('line')   # (the next match's 3-2-1: shut, as when a match begins)
        m.ok('frame 0')
        self.assertEqual(self.pages(m)[0], 0)
        m.key('ESC')
        self.assertEqual((self.pages(m)[0], menu()), (0, 1))

    def test_minus_and_plus_over_a_paused_fight(self):
        """Plus is the game's pause button too. While a match outside a room is paused and Minus is down, the game is not shown
        Plus, so the hold that opens the pages does not resume it. A Plus that resumed it a moment before Minus came is shown
        pressed once more, which pauses again."""
        l, m = self.start()
        both, minus = 'hid c00', 'hid 800'
        self.assertEqual(m.ask(both), both)   # (no match)
        m.ok('fight 1')
        m.ask('line')
        m.ok('frame 0')
        self.assertEqual(m.ask(both), both)   # (running, never paused)
        m.ok('later 0.6')
        m.ok('frame 0')
        self.assertEqual(m.ask(both), minus)   # (paused)
        self.assertEqual(m.ask('hid 400'), 'hid 0')   # (Minus let go first: Plus stays held back until it is let go too)
        self.assertEqual(m.ask('hid 0'), 'hid 0')
        self.assertEqual(m.ask('hid 400'), 'hid 400')   # (Plus alone resumes as ever)
        self.assertEqual(m.ask('hid 0'), 'hid 0')
        m.ask('line')   # (resumed by Plus, Minus a moment later)
        m.ok('frame 0')
        self.assertEqual(m.ask(both), minus)   # (let go)
        m.ok('later 0.07')
        self.assertEqual(m.ask(both), minus)
        m.ok('later 0.07')
        self.assertEqual(m.ask(both), both)   # (pressed once more)
        self.assertEqual(m.ask(both), minus)   # (and held back)
        m.ask('line')
        m.ok('frame 0')
        m.ok('later 0.8')   # (it still runs: the game did not take that press)
        m.ask('line')
        m.ok('frame 0')
        self.assertEqual(m.ask(both), minus)
        m.ok('later 0.07')
        self.assertEqual(m.ask(both), minus)
        m.ok('later 0.07')
        self.assertEqual(m.ask(both), both)   # (once more)
        self.assertEqual(m.ask(both), minus)
        self.assertEqual(m.ask('hid 0'), 'hid 0')
        self.assertEqual(m.ask('hid 0'), 'hid 0')
        m.ok('later 0.6')
        m.ok('frame 0')   # (paused again. Plus alone, and Minus while the match still counts as paused)
        self.assertEqual(m.ask('hid 400'), 'hid 400')
        self.assertEqual(m.ask(both), minus)
        m.ask('line')
        m.ok('frame 0')   # (it goes on under the held pair: that Plus resumed it)
        self.assertEqual(m.ask(both), minus)
        m.ok('later 0.07')
        self.assertEqual(m.ask(both), minus)
        m.ok('later 0.07')
        self.assertEqual(m.ask(both), both)   # (pressed once more)
        self.assertEqual(m.ask('hid 0'), 'hid 0')
        m.ok('later 0.6')
        m.ok('match 1')
        m.ok('frame 0')
        m.ok('later 1')
        self.assertEqual(m.ask(both), both)   # (a room's match: as ever)

    def test_a_fight_without_the_switch(self):
        l, m = self.start(SSBU_PAGES_PAUSE='0')
        menu = lambda: self.menu(m)
        m.ok('fight 1')
        self.assertEqual(m.ask('line'), 'ok 0')   # (nobody watches the line: a running match pays nothing)
        m.ok('later 2')
        m.key('ESC')
        self.assertEqual((self.pages(m)[0], menu()), (0, 1))

    def test_a_running_fight_can_have_a_page(self):
        """SSBU_PAGES_MATCH=1, a trial: Esc in a match that runs opens the launcher's page made for it, and the match does not
        shut it. Pages opened before a match still shut when it begins."""
        l, m = self.start(SSBU_PAGES_MATCH='1')
        m.key('ESC')   # (in the menus)
        self.assertEqual((self.pages(m)[0], l.said()[-1][::3]), (1, (OPEN, 0)))
        m.ok('fight 1')
        m.ask('line')
        m.ok('frame 0')
        self.assertEqual(self.pages(m)[0], 0)   # (the match began)
        m.key('ESC')
        self.assertEqual((self.pages(m)[0], l.said()[-1][::3]), (1, (OPEN, 16 + 14)))
        m.ask('line')
        m.ok('frame 0')
        self.assertEqual(self.pages(m)[0], 1)   # (it goes on under the page)
        m.ok('match 1')
        m.ok('frame 0')
        self.assertEqual(self.pages(m)[0], 1)   # (a room's too)

    def test_the_match_under_the_pages_is_told(self):
        """Whether a match runs under them and whether it is a networked one, written before each opening: in the menus neither, in an
        offline fight and over its pause the first alone, in a room's fight both."""
        l, m = self.start(SSBU_PAGES_MATCH='1')
        def told():
            m.key('ESC')
            got = self.pages(m)[0], l.said()[-1][::3], l.at(MATCH_AT, '<I')[0]
            l.order(CLOSE)
            self.fade(m, 0.4)
            return got
        self.assertEqual(told(), (1, (OPEN, 0), 0))
        m.ok('fight 1')
        m.ask('line')
        m.ok('frame 0')
        self.assertEqual(told(), (1, (OPEN, 16 + 14), RUNS))
        time.sleep(0.6)   # (the line has not run for half a second: paused)
        m.ok('frame 0')
        self.assertEqual(told(), (1, (OPEN, 16 + 13), RUNS))
        m.ok('match 1')
        m.ask('line')
        m.ok('frame 0')
        self.assertEqual(told(), (1, (OPEN, 16 + 14), RUNS | NET))
        m.ok('fight 0')
        time.sleep(0.6)   # (the fighters have gone too: no countdown)
        m.ok('frame 0')
        self.assertEqual(told(), (1, (OPEN, 16 + 14), NET))   # (a room between two fights)
        m.ok('match 0')
        m.ok('frame 0')
        self.assertEqual(told(), (1, (OPEN, 0), 0))

    def test_a_running_match_is_darkened_less(self):
        l, m = self.start(SSBU_PAGES_MATCH='1')
        m.ok('fight 1')
        m.ask('line')
        m.key('ESC')
        rows = self.fade(m, 0.3)
        self.assertEqual(rows[-1][3], DARK_MATCH)
        l.picture(320, 180, (0, 0, 0, 0))
        self.fade(m, 0.3)
        l.order(CLOSE)
        rows = self.fade(m, 0.4)   # (on its way out too)
        self.assertLessEqual(rows[0][3], DARK_MATCH)
        m.ok('fight 0')
        m.ok('frame 0')
        m.key('ESC')
        self.assertEqual(self.fade(m, 0.3)[-1][3], DARK)

    def test_a_fight_has_the_menu(self):
        l, m = self.start()
        m.ok('fight 1')
        m.key('ESC')
        self.assertEqual((self.pages(m)[0], self.menu(m)), (0, 1))
        self.assertEqual(l.said(), [])

    def test_the_games_text_box_comes_first(self):
        l, m = self.start()
        m.key('ESC')
        m.osk('AB')
        self.assertEqual(self.pages(m)[0], 0)
        self.assertEqual(m.osk_state()[0], 1)

    def test_the_menus_own_row(self):
        """A on an entry of OpenSmash's row in the main menu, or on its buttons in the game's other screens, and X in Options (hle_door.h): kept from
        the game, every other button given to it, and the launcher is told which page, not from where."""
        l, m = self.start(SSBU_SHOP_MENU='1', SSBU_MENU_LEVEL='1')
        for sign, n in [(10, 2), (11, 6), (12, 11), (13, 12), (14, 7)] + [(17, 1), (18, 5), (19, 9), (20, 4), (21, 8), (24, 10), ('22 23', 7)]:
            m.ok(f'sign {sign}')
            key = 'X' if sign == 20 else 'A'
            for other in 'ABXY'.replace(key, ''):
                self.assertEqual(m.ask(f'press {other}'), 'press 1')
            self.assertEqual(self.pages(m)[0], 0)
            self.assertEqual(m.ask(f'press {key}'), 'press 0')
            self.assertEqual(self.pages(m)[0], 1)
            self.assertEqual(l.said()[-1][::3], (OPEN, 16 + n))
            l.picture(320, 180, (1, 2, 3, 255))
            self.fade(m, 0.3)
            l.order(CLOSE)
            self.assertTrue(self.fade(m, 0.1)[-1][2])
            self.assertEqual(self.fade(m, 0.3)[-1][1:5], (0, 0, 0, 0))   # (gone, and the game has its input again)
        for sign in (0, 1, 9, 15, 16, '-', 22, 23, '12 23', '20 23', '24 23'):   # (the button, the game's own row, nothing, the side bar closed or on another button: the game's)
            m.ok(f'sign {sign}')
            self.assertEqual((m.ask('press A'), m.ask('press X')), ('press 1', 'press 1'))
            self.assertEqual(self.pages(m)[0], 0)
        m.ok('sign 12')   # (an A that came to the game all the same: its call for the shop opens the same page)
        m.ok('shop')
        self.assertEqual(l.said()[-1][3], 16 + 11)
        l.order(CLOSE)
        self.fade(m, 0.4)
        m.ok('sign 18')
        m.ok('shop')
        self.assertEqual(l.said()[-1][3], 16 + 5)
        l.order(CLOSE)
        self.fade(m, 0.4)
        m.ok('sign 0')   # (from the button itself: as ever)
        m.ok('shop')
        self.assertEqual(l.said()[-1][3], 1)

    def test_the_games_own_values(self):
        """What the game's thread tells of its levels is in the memory as the pages open and while they are, and an order for one comes to that
        thread, the last of several, with what follows it not held up."""
        l, m = self.start()
        self.assertEqual(l.at(44, '<I8i'), (0,) * 9)
        m.ok('value 0 70 1')
        m.ok('value 2 61 0')
        self.pages(m)
        self.assertEqual(l.at(44, '<I'), (0,))              # (closed: nothing is written)
        m.key('ESC')
        l.said()
        self.assertEqual(l.at(44, '<I12i'), (6, 70, 1, 0, 0, 61, 0, 0, 0, 0, 0, 0, 0))
        m.ok('value 1 100 1')
        m.ok('value 3 1 1')
        m.ok('value 4 50 1')
        m.ok('value 5 2 1')
        self.pages(m)
        self.assertEqual(l.at(44, '<I12i'), (6, 70, 1, 100, 1, 61, 0, 1, 1, 50, 1, 2, 1))
        self.assertEqual((l.at(40, '<I'), l.at(112, '<36I')), ((0,), (0,) * 36))
        self.assertEqual(m.ask('valued 0'), 'valued -1')
        for level in (65, 60, 0):
            l.order(GAME_VALUE, 0, level)
        for which, level in ((1, 35), (3, 0), (4, 5), (5, 1), (6, 5), (-1, 5), (2, -4)):   # (one it does not know, and no level)
            l.order(GAME_VALUE, which, level)
        self.assertEqual(self.pages(m)[0], 1)
        self.assertEqual([m.ask(f'valued {n}') for n in (0, 1, 2, 3, 4, 5, 0)], ['valued 0', 'valued 35', 'valued -1', 'valued 0', 'valued 5', 'valued 1', 'valued -1'])
        l.order(GAME_VALUE, 0, 45)
        l.order(CLOSE)
        self.fade(m, 0.4)
        self.assertEqual((self.pages(m)[0], m.ask('valued 0')), (0, 'valued 45'))
        l.order(GAME_VALUE, 0, 50)                          # (closed, as a slider that was still held is put back)
        self.fade(m, 0.05)
        self.assertEqual(m.ask('valued 0'), 'valued 50')

    def reads(self, m, n):
        """n frames with nothing held: (what the game got in any of them, in how many it got A)."""
        keys, _level, times = m.ask(f'reads {n}').split()[1:]
        return int(keys, 16), int(times)

    def told(self, m):
        """What the log says of the game's own screens, once no line has come for a moment."""
        end, n = time.time() + 2, -1
        while time.time() < end and n != len(m.log):
            n = len(m.log)
            time.sleep(0.05)
        return [line.strip() for line in m.log if "the game's own" in line]

    def test_the_games_own_screen_behind_a_tile(self):
        """From the page of a tile in Options back into the game's own screen: the pages go, then A is pressed on the tile for some frames, and is the
        game's until the tile is gone. The launcher is told by `ways` which screen there is a way to."""
        for sign, entry, screen, name in ((19, 9, 1, 'controls'), (21, 8, 2, 'display'), (24, 10, 3, 'online')):
            with self.subTest(screen=screen):
                l, m = self.start(SSBU_SHOP_MENU='1', SSBU_MENU_LEVEL='1')
                m.ok(f'sign {sign}')
                self.assertEqual((m.ask('press A'), l.said()[-1][::3], l.at(40, '<I')), ('press 0', (OPEN, 16 + entry), (1 << screen - 1,)))
                l.picture(320, 180, (1, 2, 3, 255))
                self.fade(m, 0.3)
                self.assertEqual(self.reads(m, 5), (0, 0))
                m.ok('pad A 0')                 # (the A that chose the row, still held)
                l.order(GAME_SCREEN, screen)
                self.assertTrue(all(r[2] for r in self.fade(m, 0.4)))
                self.assertEqual((self.reads(m, 5), self.told(m), l.said()[-1][0]), ((0, 0), [], CLOSED))
                m.ok('pad - 0')
                self.fade(m, 0.05)
                self.assertEqual(self.reads(m, 30), (1, 10))
                self.assertEqual(m.ask('press A'), 'press 1')              # (a second press is the game's too)
                self.assertEqual(self.pages(m)[0], 0)
                m.ok('sign -')
                self.assertEqual(self.reads(m, 30), (0, 0))
                self.assertEqual(self.told(m), [f"[menu] the game's own screen of Options ({name}): A is pressed on its tile",
                                                f"[menu] the game's own screen of Options ({name}): the tiles are gone, the game opens it"])
                m.ok(f'sign {sign}')            # (B, and the tiles are there again: A is ours, and nothing is pressed)
                self.assertEqual(self.reads(m, 30), (0, 0))
                self.assertEqual((m.ask('press A'), self.pages(m)[0]), ('press 0', 1))

    def test_no_way_to_a_screen_of_the_games(self):
        """Pages opened from elsewhere, a number nobody knows, another tile than the one asked for: they only close."""
        l, m = self.start(SSBU_SHOP_MENU='1', SSBU_MENU_LEVEL='1')
        for sign, opens, screen in ((20, 'X', 1), (13, 'A', 1), ('-', 'ESC', 2), (19, 'A', 2), (19, 'A', 9), (19, 'A', 0), (19, 'A', -1)):
            with self.subTest(sign=sign, screen=screen):
                m.ok(f'sign {sign}')
                m.key('ESC') if opens == 'ESC' else self.assertEqual(m.ask(f'press {opens}'), 'press 0')
                l.said()
                self.assertEqual(l.at(40, '<I'), (int(sign == 19),))
                l.order(GAME_SCREEN, screen)
                self.fade(m, 0.4)
                self.assertEqual((self.pages(m)[0], self.menu(m), l.said()[-1][0]), (0, 0, CLOSED))
                before = len(self.told(m))
                self.assertEqual(self.reads(m, 30), (0, 0))
                self.assertEqual(['nothing is pressed' in line for line in self.told(m)[before:]], [True] * (screen > 0))
        l.order(GAME_SCREEN, 1)                 # (with no page open: nothing at all)
        m.ok('sign 19')
        self.fade(m, 0.1)
        self.assertEqual(self.reads(m, 30), (0, 0))

    def test_a_tile_that_does_not_open(self):
        """The game does not take the press: A is ours again after a while. A page opened before the press forgets it."""
        l, m = self.start(SSBU_SHOP_MENU='1', SSBU_MENU_LEVEL='1')
        m.ok('sign 19')
        m.ask('press A')
        l.order(GAME_SCREEN, 1)
        self.fade(m, 0.4)
        self.assertEqual(self.reads(m, 310), (1, 10))
        self.assertIn('still there', self.told(m)[-1])
        self.assertEqual((m.ask('press A'), self.pages(m)[0]), ('press 0', 1))
        l.order(GAME_SCREEN, 1)
        self.fade(m, 0.05)
        m.ok('ask')
        self.fade(m, 0.1)
        self.assertEqual(l.at(40, '<I'), (0,))
        l.order(CLOSE)
        self.fade(m, 0.4)
        self.assertEqual(self.reads(m, 30), (0, 0))

    def test_the_menus_button_without_a_level(self):
        l, m = self.start(SSBU_SHOP_MENU='1')
        m.ok('sign 11')
        self.assertEqual(m.ask('press A'), 'press 1')
        m.ok('sign 0')
        self.assertEqual(m.ask('press A'), 'press 0')
        self.assertEqual(l.said()[-1][::3], (OPEN, 1))
        m = Menu(self.exe, self.top, SSBU_SHOP_MENU='1', SSBU_MENU_LEVEL='1')   # (no launcher: the settings menu)
        self.addCleanup(m.p.kill)
        m.ok('sign 13')
        self.assertEqual(m.ask('press A'), 'press 0')
        self.assertEqual((self.pages(m)[0], self.menu(m)), (0, 1))

    def test_nothing_painted_or_nobody_there(self):
        l, m = self.start()
        m.key('ESC')
        m.ok('frame 3.2')
        self.assertEqual((self.pages(m)[0], self.menu(m)), (0, 1))
        l, m = self.start()
        m.key('ESC')
        l.said()
        l.game.shutdown(socket.SHUT_RDWR)
        l.game.close()
        m.ok('frame 0.1')
        self.assertEqual(self.pages(m)[0], 0)
        m.key('ESC')
        self.assertEqual(self.menu(m), 1)

    def test_settings_taken_over(self):
        l, m = self.start()
        ini = m.dir / 'display.ini'
        found = [p for p in m.dir.rglob('display.ini')]
        ini = found[0] if found else ini
        ini.parent.mkdir(exist_ok=True)
        ini.write_text('window = windowed\nvolume = 100\nmotion = off\n', encoding='utf-8')
        m.key('ESC')
        ini.write_text('window = borderless\nvolume = 40\nmotion = off\n', encoding='utf-8')
        l.order(SETTINGS)
        m.ok('frame 0.1')
        said = re.findall(r'\[pages\] (\w+ = .*)', ''.join(m.log))
        self.assertEqual(said, ['window = borderless', 'volume = 40'])
        l.order(SETTINGS)
        m.ok('frame 0.1')
        self.assertEqual(len(re.findall(r'\[pages\] \w+ = ', ''.join(m.log))), 2)   # (nothing changed since)

    def test_quit(self):
        l, m = self.start()
        m.key('ESC')
        l.order(QUIT)
        m.p.stdin.write('frame 0\n')
        m.p.stdin.flush()
        self.assertEqual(m.p.wait(5), 0)

    def test_without_a_launcher(self):
        m = Menu(self.exe, self.top)
        self.addCleanup(m.p.kill)
        m.key('ESC')
        self.assertEqual((self.pages(m)[0], self.menu(m)), (0, 1))


if __name__ == '__main__':
    unittest.main()
