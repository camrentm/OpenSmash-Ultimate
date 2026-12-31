"""An A in the moment of the cursor's step in the game's Options (runtime/hle_door.h door_wait): a made-up screen of six tiles, three of them ours, whose
picture is known one to three frames late, played through at 30 to 240 pictures a second. Whatever the time between the arrow and A, the tile the cursor
is on by then opens, once: our page on a tile of ours, the game's screen on the others. Built alone with clang; nothing of the game's is in it."""
import os
from pathlib import Path
import shutil
import subprocess
import tempfile
import unittest

ROOT = Path(__file__).resolve().parent.parent

SOURCE = r"""
#include <assert.h>
#include <stdint.h>
#include <stdio.h>
#include <stdlib.h>
#include <string.h>
typedef uint64_t u64; typedef uint32_t u32; typedef uint8_t u8; typedef int32_t i32;
enum { B_A = 0, B_B = 1, B_X = 2, B_LEFT = 12, B_RIGHT = 14, PAGES_AT_BUTTON = 1, PAGES_AT_ENTRY = 16 };
@@HEAD@@
@@DOOR@@
u64 gfx_door_guest[DOOR_SIGNS], gfx_door_seen[DOOR_SIGNS], gfx_stat_presented;
u32 gfx_door_signs;
static u64 clock_ns = 1000000000;
u64 rt_now_ns(void) { return clock_ns; }
static int pages, blocked, here = 1, wanted;
void menu_request_open_at(int what) { pages++; blocked = what; }
int menu_fps_level(void) { return -1; }
void menu_fps_set(int level) { (void)level; }
int pages_here(void) { return here; }
int menu_blocks_input(void) { return blocked != 0; }
int menu_game_screen(void) { int w = wanted; wanted = 0; return w; }

static const int SIGN[6] = {24, 0, 19, 0, 21, 0};    /* (ours: the first, third and fifth) */
static int own_sign, late, fps, reads, no_wait;
static int cursor, on_screen, opened, opened_at, presses, moves;
static int shown[8];                                 /* (the tile in the last pictures made, -1 none; the newest first) */
static u64 game_held, repeat_at, first_a;

static u64 ms(void) { return clock_ns / 1000000; }
static void picture(void) {                          /* one present: the picture made `late` frames ago is the one whose draws are seen */
    memmove(shown + 1, shown, sizeof shown - sizeof *shown);
    shown[0] = on_screen ? cursor : -1;
    const int at = shown[late];
    if (at >= 0 && SIGN[at]) gfx_door_seen[SIGN[at]] = gfx_stat_presented + 1;
    if (at >= 0 && own_sign) gfx_door_seen[DOOR_TILES] = gfx_stat_presented + 1;
    gfx_stat_presented++;
    clock_ns += 1000000000ull / (u64)fps;
}
static void game(const u64 pad_now[2], const i32 stick[2]) {   /* a logic frame: pads read, then what the screen does with them */
    u64 b = 0;
    i32 sx = 0;
    for (u32 id = 0; id < 2; id++)
        for (int n = 0; n < reads; n++) {            /* (the last read counts) */
            u64 k = blocked ? 0 : pad_now[id];
            i32 x = blocked ? 0 : stick[id], y = 0, zero = 0;
            if (!no_wait) door_wait(id, &k, &x, &y);
            door_press(id, &k);
            door_give(id, &k, &x, &y, &zero, &zero);
            if (n == reads - 1) { b |= k; if (x) sx = x; }
        }
    if (sx > 16384) b |= 1ull << B_RIGHT;
    if (sx < -16384) b |= 1ull << B_LEFT;
    const u64 fresh = b & ~game_held, dirs = b & (1ull << B_LEFT | 1ull << B_RIGHT);
    game_held = b;
    if (on_screen && fresh & dirs) repeat_at = ms() + 300;
    if (on_screen && (fresh & dirs || (dirs && ms() >= repeat_at))) {
        if (!(fresh & dirs)) repeat_at = ms() + 80;
        cursor = (cursor + (dirs >> B_RIGHT & 1 ? 1 : 5)) % 6;
        moves++;
    }
    /* (the step first, then A: both at once opened the tile that was stepped on in the real game) */
    if (fresh & 1ull << B_A) { presses++; if (!first_a) first_a = ms(); if (on_screen) { opened++; opened_at = cursor; on_screen = 0; } }
}
/* frames until `until`; the pads from the made-up player: a direction from dir_at to dir_to on pad dir_pad (by stick or not), A from a_at to a_to */
typedef struct { u64 dir_at, dir_to, a_at, a_to; int stick, dir_pad; u64 dir2_at; } Play;
static int at_a;                                     /* (the cursor's tile once the pad read that first had A was used, had it not waited) */
static void play(const Play *p, u64 until) {
    int logic = 0;
    at_a = -1;
    while (ms() < until) {
        const u64 t = ms();
        if (fps <= 60 || logic++ % (fps / 60) == 0) {
            u64 pad[2] = {0};
            i32 stick[2] = {0};
            const int dir = t >= p->dir_at && t < p->dir_to, a = t >= p->a_at && t < p->a_to;
            if (dir && !p->stick) pad[p->dir_pad] |= 1ull << B_RIGHT;
            if (dir && p->stick) stick[p->dir_pad] = t - p->dir_at < 15 ? 12000 : t - p->dir_at < 30 ? 20000 : 32767;   /* (pushed over in some frames) */
            if (p->dir2_at && t >= p->dir2_at && t < p->dir2_at + 60) pad[0] |= 1ull << B_LEFT;
            if (a) pad[0] |= 1ull << B_A;
            game(pad, stick);
            if (a && at_a < 0) at_a = cursor;
        }
        picture();
    }
}
static void begin(int start) {
    static const Play nothing;
    on_screen = 0; blocked = 0;                      /* (another screen for a while, then the tiles) */
    play(&nothing, ms() + 400);
    cursor = start; on_screen = 1;
    play(&nothing, ms() + 400);
    opened = pages = presses = moves = 0;
    first_a = 0;
}
static int tries, wrong;
static void one(int start, u64 dir_ms, int gap, u64 a_ms, int stick, int dir_pad, int dir2) {
    begin(start);
    const u64 t = ms() + 3;
    Play p = {t, t + dir_ms, t + (u64)gap, t + (u64)gap + a_ms, stick, dir_pad, dir2 ? t + (u64)gap + 30 : 0};
    play(&p, t + 1500);
    /* a push of the stick reaches the game's edge a frame or two after A of the same moment: then the tile is the one it leads to */
    int want = at_a;
    if (stick && gap < 60) want = (start + 1) % 6;
    const int right = SIGN[want] ? pages == 1 && !opened && !presses : opened == 1 && opened_at == want && !pages && presses == 1;
    /* never later than a tenth of a second and seven pictures after the step (two logic frames for the reads between) */
    const int soon = SIGN[want] || first_a - p.a_at <= 110 + 7000 / (u64)fps + 40;
    if (at_a < 0) return;                            /* (a tap between two looks at the pad: no program can see it) */
    tries++;
    if (right && soon) return;
    if (!wrong++ || getenv("ALL"))
        fprintf(stderr, "start %d, held %u, gap %d, A %u, stick %d, pad %d, then left %d, %d fps, %d late, own sign %d, %d reads: tile %d wanted, "
                "pages %d, opened %d at %d, presses %d, after %d ms\n", start, (unsigned)dir_ms, gap, (unsigned)a_ms, stick, dir_pad, dir2, fps, late,
                own_sign, reads, want, pages, opened, opened_at, presses, (int)(first_a - p.a_at));
}

int main(int argc, char **argv) {
    no_wait = argc > 1 && !strcmp(argv[1], "without");
    static const int FPS[] = {30, 60, 120, 240}, GAPS[] = {0, 5, 17, 34, 50, 84, 100, 117, 150, 200}, HOLDS[] = {17, 40, 120, 700};
    for (int k = 0; k < 8; k++) shown[k] = -1;
    if (argc > 1 && !strcmp(argv[1], "cases")) {
        fps = 60; late = 2; reads = 1; own_sign = 0;
        /* no step: A is the game's in the same frame, or ours */
        begin(2); Play p = {0, 0, ms() + 3, ms() + 40, 0, 0, 0};
        play(&p, ms() + 200); assert(pages == 1 && !presses);
        begin(2); p = (Play){ms() + 3, ms() + 40, ms() + 300, ms() + 340, 0, 0, 0};
        play(&p, ms() + 600); assert(opened == 1 && opened_at == 3 && first_a - p.a_at < 17);
        /* a visit that begins on a tile of the game's: not known without the screen's own sign (the first step as before), known with it */
        begin(3); p = (Play){ms() + 3, ms() + 40, ms() + 3, ms() + 40, 0, 0, 0};
        play(&p, ms() + 600); assert(opened == 1 && opened_at == 4 && !pages);
        /* the launcher's pages are not there: the game's, at once */
        begin(2); here = 0; p = (Play){ms() + 3, ms() + 40, ms() + 3, ms() + 40, 0, 0, 0};
        play(&p, ms() + 600); assert(opened == 1 && opened_at == 3 && first_a - p.a_at < 17); here = 1;
        /* B led away: a step and A elsewhere are not held back, though the tiles' last pictures came after it */
        begin(2);
        u64 back = 1ull << B_B; i32 no = 0;
        door_wait(0, &back, &no, &no); assert(back == 1ull << B_B);
        on_screen = 0; presses = 0; p = (Play){ms() + 120, ms() + 160, ms() + 120, ms() + 160, 0, 0, 0};
        play(&p, ms() + 300); assert(presses == 1 && first_a - p.a_at < 17);
        /* a page or the menu comes while A waits: it is dropped, and no press comes after */
        begin(2); p = (Play){ms() + 3, ms() + 40, ms() + 3, ms() + 40, 0, 0, 0};
        play(&p, ms() + 30); blocked = 1;
        play(&p, ms() + 300); blocked = 0;
        play(&p, ms() + 600); assert(!presses && !pages && !opened);
        /* door_give's own A, right after a step: neither held back nor ours */
        begin(1); p = (Play){ms() + 3, ms() + 40, 0, 0, 0, 0, 0};
        play(&p, ms() + 70); assert(cursor == 2); wanted = 1;
        play(&p, ms() + 400); assert(opened == 1 && opened_at == 2 && !pages && presses == 1);
        /* Online > Smash's button: ours in the same frame, whatever was pressed just before */
        begin(5); on_screen = 0;
        gfx_door_seen[18] = gfx_stat_presented + 1;
        u64 k = 1ull << B_RIGHT;
        door_wait(0, &k, &no, &no); door_press(0, &k); assert(k == 1ull << B_RIGHT);
        k = 1ull << B_A;
        door_wait(0, &k, &no, &no); assert(k == 1ull << B_A);
        door_press(0, &k); assert(!k && pages == 1);
        return 0;
    }
    for (own_sign = 0; own_sign < 2; own_sign++)     /* (the sign once seen, its absence says that the tiles are gone: so last) */
        for (int f = 0; f < 4; f++) for (late = 1; late <= 3; late++) for (reads = 1; reads <= 2; reads++) {
            fps = FPS[f];
            for (int start = 0; start < 6; start++) {
                if (!own_sign && !SIGN[start]) continue;
                for (int g = 0; g < 10; g++) {
                    for (int h = 0; h < 4; h++)
                        for (int stick = 0; stick < 2; stick++) one(start, 60, GAPS[g], (u64)HOLDS[h], stick, 0, 0);
                    if (GAPS[g] >= 34) one(start, 60, GAPS[g], 60, 0, 1, 0);   /* (another pad's step; in the same frame the pads come one by one) */
                    one(start, 60, GAPS[g], 60, 0, 0, 1);        /* (the other direction, just after A) */
                }
                for (int gap = 250; gap < 1200; gap += 37) one(start, 1400, gap, 60, 0, 0, 0);   /* (the direction still held, the cursor running) */
            }
        }
    printf("%d %d\n", tries, wrong);
    return 0;
}
"""


@unittest.skipIf(os.name == 'nt' or not (shutil.which('clang') or shutil.which('cc')), 'no C compiler here')
class Waiting(unittest.TestCase):
    @classmethod
    def setUpClass(cls):
        head = (ROOT / 'runtime' / 'gpu_texture.h').read_text(encoding='utf-8')
        door = (ROOT / 'runtime' / 'hle_door.h').read_text(encoding='utf-8')
        cls.folder = tempfile.mkdtemp(prefix='menu wait ')
        cls.addClassCleanup(shutil.rmtree, cls.folder, ignore_errors=True)
        source = SOURCE.replace('@@HEAD@@', head[head.index('#define DOOR_SIGNS'):head.index('u64 texture_3d_size(')])
        source = source.replace('@@DOOR@@', door[door.index('const unsigned char door_sign[16]'):])
        Path(cls.folder, 'a.c').write_text(source, encoding='utf-8')
        cls.exe = os.path.join(cls.folder, 'a')
        subprocess.run([shutil.which('clang') or shutil.which('cc'), '-O1', '-Wall', '-Werror', '-Wno-unused-function', '-o', cls.exe,
                        os.path.join(cls.folder, 'a.c')], check=True, timeout=100)

    def run_it(self, *args):
        env = {k: v for k, v in os.environ.items() if not k.startswith('SSBU_')} | {'SSBU_SHOP_MENU': '1', 'SSBU_MENU_LEVEL': '1'}
        done = subprocess.run([self.exe, *args], env=env, capture_output=True, text=True, timeout=100)
        self.assertEqual(done.returncode, 0, done.stderr[-2000:])
        return done

    def test_the_tile_under_the_cursor_opens_once(self):
        done = self.run_it()
        tries, wrong = map(int, done.stdout.split())
        self.assertGreater(tries, 10000)
        self.assertEqual(wrong, 0, '\n'.join(line for line in done.stderr.splitlines() if line.startswith('start '))[:2000])
        self.assertRegex(done.stderr, r"\[menu\] Options: A came with a step of the cursor and waited \d+ ms: the tile is ours\n")
        self.assertRegex(done.stderr, r"\[menu\] Options: A came with a step of the cursor and waited \d+ ms: the tile is the game's\n")

    def test_the_fault_is_there_without_it(self):
        """The made-up screen does show what was seen in the real game."""
        self.assertGreater(int(self.run_it('without').stdout.split()[1]), 1000)

    def test_where_nothing_waits(self):
        self.run_it('cases')


if __name__ == '__main__':
    unittest.main()
