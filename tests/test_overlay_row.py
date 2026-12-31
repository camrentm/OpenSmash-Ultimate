"""Where the frame rate lies (runtime/overlay_row.h, runtime/gpu_overlay.c and macos/gpu_metal_overlay.m hud): in a match the panel at the
top left, outside one a row at the bottom edge, under the game's help line and left of its OK button. Both renderers' hud is taken from
its source and built alone with clang, with a rect and a text that note where they are asked to draw."""
import os
import re
import shutil
import subprocess
import sys
import tempfile
import unittest
from pathlib import Path

ROOT = Path(__file__).resolve().parent.parent
sys.path.insert(0, str(ROOT / 'tools'))
import cc  # noqa: E402

HAVE_CLANG = shutil.which(cc.CLANG if os.name == 'nt' else 'clang') is not None or (os.name == 'nt' and os.path.exists(cc.CLANG))
SOURCE = r'''#include <stdio.h>
#include <stdlib.h>
#include <string.h>
#include "ui_font.h"
typedef unsigned long long u64;
#define TEXT_W 12
#define TEXT_H 24
#define HISTORY 240
#define OVL_RGBA(r, g, b, a) ((unsigned)(r) | (unsigned)(g) << 8 | (unsigned)(b) << 16 | (unsigned)(a) << 24)
#define RGBA OVL_RGBA
static double history[HISTORY];
static unsigned head, filled;
static float x0, y0, x1, y1;
static char said[4096], status[1024];
static int fight, stale;
static u64 clock_ms = 1;
int game_fight_on(void) { return fight; }
int game_fight_stale(void) { return stale; }
void net_status(char *out, size_t n) { snprintf(out, n, "%s", status); }
static u64 now_ms(void) { return clock_ms += 500; }   /* (asked again at each look) */
#define GetTickCount64 now_ms
static void rect(float x, float y, float w, float h, unsigned c) {
    (void)c;
    if (x < x0) x0 = x; if (y < y0) y0 = y; if (x + w > x1) x1 = x + w; if (y + h > y1) y1 = y + h;
}
static float text(float x, float y, unsigned c, const char *s) {
    int n = 1;
    for (const char *p = s; *p; p++) n += *p == '\n';
    rect(x, y, (float)(ui_text_columns(s) * TEXT_W), (float)(n * TEXT_H), c);
    strcat(strcat(said, s), "|");
    return y + n * TEXT_H;
}
static int lines_of(const char *s, int *widest) { int n = 1; for (const char *p = s; *p; p++) n += *p == '\n'; *widest = ui_text_columns(s); return n; }
#include "overlay_row.h"
@@HUD@@
int main(int argc, char **argv) {   /* w h fight stale status detail */
    (void)argc;
    for (; filled < 100; filled++) history[head++] = 1000.0 / 60;
    fight = atoi(argv[3]); stale = atoi(argv[4]);
    snprintf(status, sizeof status, "%s", argv[5]);
    x0 = y0 = 1e9f;
    hud(argv[6], (float)atoi(argv[1]), (float)atoi(argv[2]));
    printf("%g %g %g %g\n%s", x0, y0, x1, y1, said);
    return 0;
}
'''
ONLINE = 'Online: 37 players, 4 rooms - you are Alpha, ping 48 ms'
DETAILS = 'renderer 2.3 ms/frame\nEsc settings  F1 overlay\n' + ONLINE + '\npads: none (keyboard only)'


@unittest.skipUnless(HAVE_CLANG, 'needs clang')
class Places(unittest.TestCase):
    @classmethod
    def setUpClass(cls):
        cls.folder = tempfile.TemporaryDirectory(prefix='overlayrow ')
        cls.addClassCleanup(cls.folder.cleanup)
        cls.exes = []
        for n, source in enumerate(('gpu_overlay.c', 'macos/gpu_metal_overlay.m')):
            hud = re.search(r'^static void hud\([^;]*?\{\n.*?^\}\n', (ROOT / 'runtime' / source).read_text(encoding='utf-8'), re.M | re.S)[0]
            src, exe = (os.path.join(cls.folder.name, f'row{n}{e}') for e in ('.c', '.exe'))
            Path(src).write_text(SOURCE.replace('@@HUD@@', hud), encoding='utf-8')
            if os.name == 'nt':
                cmd = [cc.CLANG, '/nologo', *cc.LINK_FLAGS, '/utf-8', '/I', str(ROOT / 'runtime'), src, '/Fe' + exe, '/Fo' + cls.folder.name + os.sep,
                       '/link', *cc.LINK_OPTIONS]
            else:
                cmd = ['clang', '-O1', '-w', '-I', str(ROOT / 'runtime'), src, '-o', exe]
            r = subprocess.run(cmd, capture_output=True, text=True)
            if r.returncode:
                raise AssertionError(r.stdout + r.stderr)
            cls.exes.append(exe)

    def hud(self, w=1920, h=1080, fight=0, stale=0, status='', detail='F2 details  Esc settings'):
        out = []
        for exe in self.exes:
            r = subprocess.run([exe, *map(str, (w, h, fight, stale)), status, detail], capture_output=True, encoding='utf-8', timeout=30)
            self.assertEqual(r.returncode, 0, r.stderr)
            out.append(r.stdout)
        self.assertEqual(out[0], out[1])   # (both renderers the same)
        place, said = out[0].split('\n', 1)
        return tuple(map(float, place.split())), said.strip('|').split('|')

    def assert_row(self, place, w, h):
        self.assertEqual((place[0], place[1], place[3]), (0, h - 24, h))
        self.assertLessEqual(place[2], w / 2 + 280 * h / 1080)

    def test_in_a_match_as_ever(self):
        place, said = self.hud(fight=1, status=ONLINE, detail=DETAILS)
        self.assertEqual(place[:2], (8, 10))
        self.assertEqual(said[-1], DETAILS)

    def test_a_row_outside_one(self):
        for fight, stale in ((0, 0), (1, 1)):   # (the second: a match left from its pause menu)
            place, said = self.hud(fight=fight, stale=stale)
            self.assert_row(place, 1920, 1080)
            self.assertGreaterEqual(place[1], 1050)   # (the help line's lowest letters: 1049)
            self.assertEqual(said, [' 60.0 FPS   16.7 ms'])

    def test_the_connection_is_whole_at_1080p(self):
        place, said = self.hud(status=ONLINE)
        self.assert_row(place, 1920, 1080)
        self.assertEqual(said[1:], [ONLINE])
        self.assertEqual(self.hud(w=3840, h=2160, status=ONLINE + '\nRoom: Beta direct')[1][1], ONLINE + '   Room: Beta direct')

    def test_the_pads_with_the_details(self):
        said = self.hud(w=3840, h=2160, status=ONLINE, detail=DETAILS)[1]
        self.assertEqual(said[1], 'pads: none (keyboard only)   ' + ONLINE)
        self.assertEqual(self.hud(detail=DETAILS)[1][1], 'pads: none (keyboard only)')

    def test_never_over_the_ok_button(self):
        for w, h in ((640, 360), (1280, 720), (1920, 1080), (1440, 1080), (2560, 1080), (3840, 2160)):
            for status in ('x' * 500, '\u6f22' * 160, 'a\n' * 200):
                place, said = self.hud(w=w, h=h, status=status)
                self.assert_row(place, w, h)
                self.assertTrue(said[1].endswith('...'), said)


if __name__ == '__main__':
    unittest.main()
