"""The launcher's pages in the game's window (runtime/gpu_pages.h, gpu_menu.c player_opens): opened in place of the settings menu,
their picture taken from the launcher, pads, keys and the pointer passed on, away by themselves as a match begins, and the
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
from test_lobby_menu import HAVE_CLANG, Menu, build  # noqa: E402

HEADER = (ROOT / 'runtime' / 'gpu_pages.h').read_text(encoding='utf-8')
W, H, PIXELS = 2560, 1440, 8192
PICTURE = W * H * 4
SIZE = PIXELS + 3 * PICTURE
MAGIC = 0x4750534F
OPEN, CLOSED, FRAME, KEY, CHAR, MOUSE = range(1, 7)
CLOSE, SETTINGS, QUIT = range(1, 4)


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

    def order(self, what):
        self.put(1792 + self.orders % 32 * 16, struct.pack('<Iiii', what, 0, 0, 0))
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

    def pages(self, m, file=''):
        return tuple(map(int, m.ask(f'pages {file}').split()[1:]))

    def menu(self, m):
        got = int(m.ask('rows').split()[1])
        return got

    def test_numbers_are_the_launchers(self):
        cs = (ROOT / 'OpenSmash.Avalonia' / 'GamePages.cs').read_text(encoding='utf-8')
        for name, value in (('Magic', MAGIC), ('PicturesAt', PIXELS), ('MostWide', W), ('MostHigh', H)):
            self.assertRegex(cs, rf'\b{name} = (0x{value:X}|{value})\b')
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
