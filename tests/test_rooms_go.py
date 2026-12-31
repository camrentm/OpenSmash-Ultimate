"""From Host or Join straight to the game's room screen (runtime/hle_rooms.c): run against a made-up main menu, whose places, scene
and functions lie where the real game has them. No game files needed: what the real one does with the message is not tried here."""
from pathlib import Path
import os
import shutil
import subprocess
import tempfile
import unittest

ROOT = Path(__file__).resolve().parents[1]
SOURCE = ROOT / 'runtime' / 'hle_rooms.c'
KNOWN = '21450C647B8C5940ED5B68218EA128FD3C5D597D'

HARNESS = r'''
#include <stdint.h>
#include <stdio.h>
#include <stdlib.h>
#include <string.h>
typedef uint64_t u64; typedef uint32_t u32; typedef uint8_t u8; typedef int LONG;
typedef struct { u64 x[31], sp; } Cpu;
typedef void GuestFn(Cpu *);
typedef void FrameHookFn(Cpu *c, const u64 args[8], void *ctx);
enum { FRAME_HOOK_END };
#define InterlockedExchange(p, v) __atomic_exchange_n(p, v, __ATOMIC_SEQ_CST)
static struct { const char *build_id; } rt_module_main;
/* the game's memory: its data, and a heap with the stack in it */
static u8 data[0x1000], heap[0x4000];
enum { HEAP = 0x100000 };
static u8 *at_(u64 a) {
    if (a >= 0x710523c800ull && a + 8 <= 0x710523c800ull + sizeof data) return data + (a - 0x710523c800ull);
    if (a >= HEAP && a + 8 <= HEAP + sizeof heap) return heap + (a - HEAP);
    return NULL;
}
static u8 *must(u64 a) { u8 *p = at_(a); if (!p) { printf("a bad address %llx\n", (unsigned long long)a); fflush(stdout); exit(3); } return p; }
static u64 ld64(u64 a) { u64 v; memcpy(&v, must(a), 8); return v; }
static u32 ld32(u64 a) { u32 v; memcpy(&v, must(a), 4); return v; }
static u8 ld8(u64 a) { return *must(a); }
static void st64(u64 a, u64 v) { memcpy(must(a), &v, 8); }
static void st32(u64 a, u32 v) { memcpy(must(a), &v, 4); }
static void st8(u64 a, u8 v) { *must(a) = v; }
static int kernel_read64(u64 a, u64 *out) { u8 *p = at_(a); if (p) memcpy(out, p, 8); return p != NULL; }
static u64 now_ns = 1000000000;
static u64 rt_now_ns(void) { return now_ns; }
static int over, play;
static int menu_blocks_input(void) { return over; }
static int net_private_play(void) { return play; }
static FrameHookFn *at_end;
static int frame_hook_add(int point, int order, FrameHookFn *b, FrameHookFn *a, void *ctx) { (void)point; (void)order; (void)b; (void)ctx; at_end = a; return 1; }
static u64 missing;
int rt_is_function(u64 a) { return a != missing; }
static GuestFn *ours[4]; static u64 of[4]; static int hooks;
static u64 rt_native(GuestFn *fn, const char *name) { (void)name; ours[hooks] = fn; return 1; }
static u64 rt_hook_function(u64 target, u64 with) { (void)with; of[hooks++] = target; return target; }
static void rt_call(Cpu *c, u64 fn);
static int kind;   /* 1: another message than known, 2: the sequence does not take it, 3: the room screen never comes */
@SOURCE@
/* The made-up places: the outer one with the main menu's sequence in it, the inner one with its child, one without a taker, one that is off. */
enum { SCENE = HEAP + 0x100, CONTROL = HEAP + 0x300, CHILD = HEAP + 0x400, TABLE = HEAP + 0x500, OUTER = HEAP + 0x600, BARE = HEAP + 0x700, OFF = HEAP + 0x800,
       TAKE_SEQUENCE = HEAP + 0x900, TAKE_CHILD = HEAP + 0x908, TABLE_CHILD = HEAP + 0xa00, STACK = HEAP + 0x3000 };
static int updates, sent;
static void hooked(u64 fn, Cpu *c) { for (int i = 0; i < hooks; i++) if (of[i] == fn) ours[i](c); }
static u32 hash(const char *s) { u32 h = 0x811c9dc5u; for (; *s; s++) h = h * 0x89 ^ (u8)*s; return h; }
static void rt_call(Cpu *c, u64 fn) {
    if (fn == MENU_UPDATE) { updates++; c->x[0] = 77; }
    else if (fn == SCENE_CHANGE) {
        u64 m = c->x[0];
        for (int k = 0; k < 2; k++) {
            u64 to = m + 8 + 0x48 * k;
            const char *s = (const char *)must(c->x[1 + k] + 8);
            st32(to, hash(s)); st32(to + 4, (u32)strlen(s)); strcpy((char *)must(to + 8), s);
        }
        st64(m, SCENE_CHANGE_TABLE + (kind == 1)); st8(m + 0x98, (u8)c->x[3]);
        for (int i = 0; i < 19; i++) c->x[i] = 0xbad;   /* (what a call may change) */
    } else if (fn == 0x501 || fn == 0x502) {
        u64 place = ld64(c->x[1] + 8), m = c->x[2];
        if (ld64(c->x[1]) != 0x710523cd18ull) printf("a wrong pair\n");
        printf("told %s: %s %s %u\n", place == OUTER ? "the sequence" : place == SCENE + 0x50 ? "the child" : "a wrong place", (char *)must(m + 0x10), (char *)must(m + 0x58), ld8(m + 0x98));
        if (fn == 0x501 && kind != 2) st8(SCENE + 0xe0, 1);
        sent++;
        for (int i = 0; i < 19; i++) c->x[i] = 0xbad;
    } else if (fn != LOCAL_MAKE) printf("a wrong call %llx\n", (unsigned long long)fn);
}
static void place(u64 p, u64 next, u64 takes, int off) { st64(p + 0x10, next ? next + 8 : PLACES); st64(p + 0x38, takes); st8(p + 0x8c, (u8)off); }
static void frames(int n) {
    for (int i = 0; i < n; i++) {
        Cpu c = {0};
        c.sp = STACK; c.x[0] = SCENE; c.x[19] = 19; now_ns += 16666667;
        if (updates >= 0) hooked(MENU_UPDATE, &c);
        if (c.sp != STACK || c.x[19] != 19 || (update_original && c.x[0] != 77)) printf("the registers are not as the game left them\n");
        if (at_end) at_end(&c, NULL, NULL);
    }
}
int main(int argc, char **argv) {
    (void)argc;
    setvbuf(stdout, NULL, _IONBF, 0);
    st64(SCENE + 0x78, CONTROL); st64(CONTROL + 0x60, CHILD); strcpy((char *)must(CHILD + 0x10), "MainMenuScene");
    st64(PLACES + 8, SCENE + 0x50 + 8);
    place(SCENE + 0x50, BARE, TAKE_CHILD, 0); st64(SCENE + 0x78, CONTROL); place(BARE, OFF, 0, 0); place(OFF, OUTER, TAKE_CHILD, 1); place(OUTER, 0, TAKE_SEQUENCE, 0);
    st64(TAKE_SEQUENCE, TABLE); st64(TABLE + 0x40, 0x501); st64(TAKE_CHILD, TABLE_CHILD); st64(TABLE_CHILD + 0x40, 0x502);
    rt_module_main.build_id = "@KNOWN@";
    for (char **a = argv + 1; *a; a++) {
        if (!strcmp(*a, "host")) play = 1;
        else if (!strcmp(*a, "join")) play = 2;
        else if (!strcmp(*a, "old")) rt_module_main.build_id = "00";
        else if (!strcmp(*a, "moved")) missing = MENU_UPDATE;
        else if (!strncmp(*a, "kind", 4)) kind = atoi(*a + 4);
        else if (!strcmp(*a, "install")) rooms_go_install();
        else if (!strcmp(*a, "over")) over = !over;
        else if (!strcmp(*a, "away")) strcpy((char *)must(CHILD + 0x10), "TitleScene");
        else if (!strcmp(*a, "back")) strcpy((char *)must(CHILD + 0x10), "MainMenuScene");
        else if (!strcmp(*a, "room")) { Cpu c = {0}; hooked(LOCAL_MAKE, &c); }
        else if (!strcmp(*a, "bar")) {   /* (the side bar's own) */
            Cpu c = {0};
            c.x[0] = HEAP + 0x2000; c.x[1] = HEAP + 0x2100; c.x[2] = HEAP + 0x2200; c.x[3] = 1;
            strcpy((char *)must(HEAP + 0x2108), "LocalSequenceScene"); strcpy((char *)must(HEAP + 0x2208), "LocalTopScene");
            hooked(SCENE_CHANGE, &c);
        } else frames(atoi(*a));
    }
    printf("hooks %d sent %d\n", hooks, sent);
    return 0;
}
'''


class Rooms(unittest.TestCase):
    @classmethod
    def setUpClass(cls):
        compiler = shutil.which('clang') or shutil.which('cc')
        if not compiler:
            raise unittest.SkipTest('C compiler not installed')
        cls.tmp = tempfile.TemporaryDirectory(prefix='rooms go test ')
        text = SOURCE.read_text(encoding='utf-8')
        body = '\n'.join(x for x in text[text.index('#endif') + 6:].splitlines() if not x.startswith('#include'))
        src = Path(cls.tmp.name) / 'rooms.c'
        src.write_text(HARNESS.replace('@SOURCE@', body).replace('@KNOWN@', KNOWN), encoding='utf-8')
        cls.exe = Path(cls.tmp.name) / ('rooms.exe' if os.name == 'nt' else 'rooms')
        subprocess.run([compiler, '-std=gnu11', '-Wall', '-Werror', '-o', str(cls.exe), str(src)], check=True)

    @classmethod
    def tearDownClass(cls):
        cls.tmp.cleanup()

    def go(self, *words, **env):
        env = {k: v for k, v in {**os.environ, 'SSBU_MENU_LEVEL': '1', **env}.items() if v is not None}
        r = subprocess.run([str(self.exe), *map(str, words)], capture_output=True, text=True, env=env)
        self.assertEqual(r.returncode, 0, r.stdout + r.stderr)
        self.assertNotIn('wrong', r.stdout)
        self.assertNotIn('registers', r.stdout)
        return r.stdout, r.stderr

    TOLD = ['told the child: LocalSequenceScene LocalTopScene 0', 'told the sequence: LocalSequenceScene LocalTopScene 0', 'hooks 3 sent 2']

    def test_host_and_join_go_there_once(self):
        for how, name in (('host', 'hosting'), ('join', 'joining')):
            out, log = self.go(how, 'install', 59)
            self.assertIn('sent 0', out)   # (not in the menu's first second)
            out, log = self.go(how, 'install', 60, 'room', 400)
            self.assertEqual(out.splitlines(), self.TOLD)
            self.assertIn(f'[rooms] {name}: the main menu makes way for the room screen (2 told)', log)
            self.assertIn('[rooms] the room screen opens, 0 ms after', log)
            self.assertNotIn('not opened by itself', log)

    def test_the_title_first_and_whatever_lies_over_the_menu(self):
        out, log = self.go('host', 'install', 'away', 500, 'back', 'over', 900, 'over', 1)
        self.assertEqual(out.splitlines(), self.TOLD)

    def test_a_player_who_goes_on_is_left_alone(self):
        out, log = self.go('host', 'install', 30, 'away', 5, 'back', 500)
        self.assertIn('sent 0', out)
        self.assertEqual(log.count('not opened by itself: the player went on to another screen'), 1)

    def test_every_way_it_can_fail_says_so_and_ends_there(self):
        for words, why, sent in (
                (('old', 'host', 'install', 200), 'this version of the game is not known here', 0),
                (('moved', 'host', 'install', 200), "the game's functions for it are not where this knows them", 0),
                (('kind1', 'host', 'install', 400), "the game's scene change is not as this knows it", 0),
                (('kind2', 'host', 'install', 400), 'the main menu did not take the scene change', 2),
                (('kind3', 'host', 'install', 400), 'the game is still in the main menu after 5 s', 2)):
            with self.subTest(why):
                out, log = self.go(*words)
                self.assertIn(f'sent {sent}', out)
                self.assertEqual(log.count('not opened by itself'), 1, log)
                self.assertIn(f'[rooms] not opened by itself: {why}. Local Wireless in the side bar opens it', log)

    def test_only_where_it_is_wanted(self):
        for env in ({'SSBU_MENU_LEVEL': None}, {'SSBU_MENU_LEVEL': 'alone'}, {'SSBU_MENU_LEVEL': 'plate'}, {'SSBU_ROOMS_GO': '0'}):
            out, log = self.go('host', 'install', 200, **env)
            self.assertEqual((out.splitlines(), log), (['hooks 0 sent 0'], ''))
        out, log = self.go('install', 200)   # (no Host or Join: the menu's update is not touched)
        self.assertEqual((out.splitlines(), log), (['hooks 2 sent 0'], ''))

    def test_the_games_own_way_there_is_told(self):
        out, log = self.go('install', 'bar', 'room')
        self.assertIn('[rooms] the game changes the scene to LocalSequenceScene / LocalTopScene, flag 1', log)
        self.assertIn('[rooms] the room screen opens, as the player asked', log)


if __name__ == '__main__':
    unittest.main()
