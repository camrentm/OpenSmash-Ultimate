"""Who Random can be (runtime/hle_random_pool.c), against a made-up fighter select that keeps its lists as the game does: who is drawn
with some fighters off, with True Random, in Smashdown; what the page's buttons do, that the game gets none of them, and what is kept
in random.ini. How it is drawn: gpu_random_page.h."""
from collections import Counter
from pathlib import Path
import os
import subprocess
import sys
import tempfile
import unittest

ROOT = Path(__file__).resolve().parent.parent
sys.path.insert(0, str(ROOT / 'tools'))
sys.path.insert(0, str(ROOT / 'tests'))
from test_net_client_v3 import HAVE_CLANG  # noqa: E402

A, B, X, LEFT, UP, RIGHT, DOWN = 1, 2, 4, 1 << 12, 1 << 13, 1 << 14, 1 << 15
FIGHTERS = 86
PYRA = 83

HARNESS = r'''
#define _CRT_SECURE_NO_WARNINGS
#include <windows.h>
#include <stdint.h>
#include <stdio.h>
#include <stdlib.h>
#include <string.h>
typedef uint8_t u8; typedef uint16_t u16; typedef uint32_t u32; typedef uint64_t u64; typedef int32_t i32; typedef int64_t i64;
static ULONGLONG fake = 100000;
#define GetTickCount64() fake
typedef struct Cpu { u64 x[31]; } Cpu;
typedef void GuestFn(Cpu *c);
#define G2H(a) ((void *)(uintptr_t)(a))
static u64 ld64(u64 a) { return *(u64 *)G2H(a); }
static u32 ld32(u64 a) { return *(u32 *)G2H(a); }
static u8 ld8(u64 a) { return *(u8 *)G2H(a); }
static void st64(u64 a, u64 v) { *(u64 *)G2H(a) = v; }
static void st8(u64 a, u8 v) { *(u8 *)G2H(a) = v; }
static struct { const char *build_id; } rt_module_main = {"21450C647B8C5940ED5B68218EA128FD3C5D597D"};
static GuestFn *hooked[3];
static u64 rt_native(GuestFn *f, const char *name) { (void)name; return (u64)(uintptr_t)f; }
static u64 rt_hook_function(u64 at, u64 f) { static int n; (void)at; hooked[n++] = (GuestFn *)(uintptr_t)f; return (u64)n; }   /* (the originals: 1, 2, 3) */
static void rt_call(Cpu *c, u64 at);
static u64 deck[3], match_at[600], files_at[2], session_at[1], scene_at[1];
static int kernel_read64(u64 a, u64 *out) { if (a < 65536) return 0; memcpy(out, G2H(a), 8); return 1; }
%s
/* the game's side: ids are their number + 0x1000; a list has Pyra and Mythra each, and one of a mod's */
#define ID(n) (0xC1ull << 56 | (0x1000 + (u64)(n)))
enum { MYTHRA = 90, MOD = 95 };
static int extra, builds, drawn_mii;
static u64 room[4][128];
static u32 seed = 12345;
static u32 roll(u32 n) { seed ^= seed << 13; seed ^= seed >> 17; seed ^= seed << 5; return (u32)((u64)seed * n >> 32); }
int set_fighter_number_of(u64 id) { int n = (int)(id & LOW40) - 0x1000; return n == MYTHRA ? 83 : n >= 0 && n < 86 ? n : -1; }
int set_fighter_can_pick(Cpu *c, u64 id) { (void)c; (void)id; return 1; }
unsigned long long set_fighter_id(int n) { return ID(n); }
static void list_build(u64 l) {
    u64 b = ld64(l), n = 0;
    builds++;
    for (int i = 0; i < 86; i++) st64(b + 8 * n++, ID(i));
    if (extra) { st64(b + 8 * n++, ID(MYTHRA)); st64(b + 8 * n++, ID(MOD)); }
    st64(l + 8, b + 8 * n); st64(l + 16, b + 8 * 128);
}
static u64 list_pop(u64 l) {
    u64 b = ld64(l), n = (ld64(l + 8) - b) / 8;
    if (!n) return 0xC1FFFF0000000000ull;
    for (u64 i = n - 1; i; i--) { u64 j = roll((u32)i + 1), t = ld64(b + 8 * i); st64(b + 8 * i, ld64(b + 8 * j)); st64(b + 8 * j, t); }
    st64(l + 8, b + 8 * (n - 1));
    return ld64(b + 8 * (n - 1));
}
static int rolls, asked;
static void rt_call(Cpu *c, u64 at) {
    if (at == BUILD) list_build(c->x[0]);
    else if (at == ROLL) { rolls = 10 * rolls + (int)*(int *)(uintptr_t)(ld64(c->x[1] + 8) + 0x150); u64 p = ld64(c->x[1] + 8); st64(p + 0x208, ID(20)); *(u8 *)(uintptr_t)(p + 0x210) = 3; c->x[0] = c->x[1] = 0; }
    else if (at == FILES_ASK) asked = 10 * asked + (int)c->x[1];
    else if (at == 1) {
        u64 l = c->x[2];
        if ((ld64(c->x[0] + 0x10) & LOW40) != RANDOM_ID) return;
        if (ld64(l) == ld64(l + 8)) list_build(l);
        st64(c->x[0] + 0x18, list_pop(l));
    } else if (at == 2) {
        for (int i = 0; i < 100000; i++) {
            if (ld64(DECK) == ld64(DECK + 8)) list_build(DECK);
            c->x[0] = list_pop(DECK);
            int n = (int)(c->x[0] & LOW40) - 0x1000;
            if (n < 71 || n > 73) return;
        }
        exit(9);
    }
}
static SetRandom page_shown; static SetRandomNow shown; static int up, there = 1, said_sound;
void set_random_show(const SetRandom *n, const SetRandomNow *now, int tag, int open) { page_shown = *n; shown = *now; up = open ? 2 : tag; }
static int peers, sends; static u8 sent[64]; static u32 sent_len; static NetRbFirst first_take;
int set_random_there(void) { return there; }
int net_recent_peers(u32 *out, int max, u32 ms) { (void)max; (void)ms; for (int i = 0; i < peers; i++) out[i] = 100 + (u32)i; return peers; }
void net_rb_send(u32 to, const void *d, u32 len) { (void)to; sends++; memcpy(sent, d, len); sent_len = len; }
void net_rb_first(NetRbFirst f) { first_take = f; }
void set_menu_sound_play(int w) { said_sound = w; }
void set_menu_sounds_want(void) {}
void perf_session_clean_exit(void) {}
static SetRandomTheirs card;
void set_random_theirs(const SetRandomTheirs *n) { card = *n; }
const char *config_path(enum ConfigFile f) { (void)f; return getenv("RANDOM_INI"); }

/* script: "kind n", "extra 0/1", "resolve n": n draws of the fighter select from one list, "pick n", "used n": only fighters from n on
 * are in the list, "hold PAD BUTTONS MS" (Random is the first player's), "random 0/1" */
int main(int argc, char **argv) {
    static u64 scene[64], holder[32], view[512], hands[4], hand[2][16], panels[4], panel[2][256], fighter[8], list[3];
    int first = 0, pads = 2;
    static u64 arm[2][64], place[2][16], grid[2], tile[2][22];
    #define AT(p) ((u64)(uintptr_t)(p))
    #define PUT(p, by, v) st64(AT(p) + (by), v)
    PUT(scene, 0xe8, AT(holder)); PUT(holder, 0x80, AT(view));
    *(u32 *)((u8 *)view + 0x138) = 4;
    PUT(view, 0x238, AT(hands)); PUT(view, 0x240, AT(hands + 4)); PUT(view, 0x250, AT(panels)); PUT(view, 0x258, AT(panels + 4));
    for (int i = 0; i < 2; i++) { hands[2 * i + 1] = AT(hand[i]); panels[2 * i + 1] = AT(panel[i]); *(int *)((u8 *)hand[i] + 0x28) = i; *(int *)((u8 *)hand[i] + 0x30) = -1; PUT(panel[i], 0x200, ID(i)); *(int *)((u8 *)panel[i] + 0x150) = i + 1; }
    PUT(panel[0], 0x200, 0xC1ull << 56 | 77ull << 40 | RANDOM_ID);
    list[0] = list[1] = AT(room[0]); list[2] = AT(room[0] + 128); deck[0] = deck[1] = AT(room[1]); deck[2] = AT(room[1] + 128);
    PUT(view, 0xdd0, AT(grid)); grid[0] = AT(tile); grid[1] = AT(tile + 2); tile[0][0] = ID(5); tile[1][0] = 0xC1ull << 56 | RANDOM_ID;
    for (int i = 0; i < 2; i++) {   /* (two tiles beside each other: x 0 to 10 and 10 to 20, y -5 to 5) */
        float *e = (float *)((u8 *)tile[i] + 0x48); e[0] = 10.0f * (float)i; e[1] = e[0] + 10; e[2] = -5; e[3] = 5;
        PUT(hand[i], 0x20, AT(arm[i])); PUT(arm[i], 0x100, AT(place[i])); ((float *)((u8 *)place[i] + 0x60))[0] = 5;
    }
    static u64 squad[512];                     /* (Squad Strike's view: the same hands and tiles in other places, no panels as those) */
    PUT(squad, 0x198, AT(hands)); PUT(squad, 0x1a0, AT(hands + 4)); PUT(squad, 0x1f0, AT(grid));
    static u64 holder_of[3][8], object[3][8], layout[3][8], pane[3][32];
    for (int i = 0; i < 2; i++) {   /* (two panels: their middles at -500 and 400) */
        PUT(panel[i], 0x5e8, AT(holder_of[i])); PUT(holder_of[i], 0x10, AT(object[i])); PUT(object[i], 8, AT(layout[i])); PUT(layout[i], 0x18, AT(pane[i]));
        strcpy((char *)pane[i] + 0xb0, "set_panel_1p"); *(float *)((u8 *)pane[i] + 0x30) = i ? 400.0f : -500.0f;
    }
    files_at[0] = AT(files_at); files_at[1] = 1;
    for (int j = 1; j < 3; j++) { match_at[7 + 57 * j + 2] = j == 1 ? RANDOM_ID : ID(4); match_at[7 + 57 * j + 3] = ID(4); }   /* (the second is not on Random there) */
    /* (an arena: its session with 16 places, and the scene's name) */
    static u64 s_root[2], s_mid[0x12]; static u8 arena_s[0x26a00]; static u64 sc1[5], sc2[13], sc3[5];
    session_at[0] = AT(s_root); s_root[1] = AT(s_mid); s_mid[0x11] = AT(arena_s); *(u64 *)(arena_s + 0x9ff8) = 500;
    scene_at[0] = AT(sc1); sc1[4] = AT(sc2); sc2[12] = AT(sc3);
    #define NET(at, T) (*(T *)(arena_s + (at)))
    random_pool_start();
    for (int i = 1; i < argc; i++) {
        int a = 0, b = 0, n = 0;
        Cpu c = {{0}};
        if (sscanf(argv[i], "extra %%d", &extra) == 1) continue;
        if (sscanf(argv[i], "random %%d", &n) == 1) { PUT(panel[0], 0x200, n ? RANDOM_ID : ID(3)); continue; }
        if (sscanf(argv[i], "panel %%d %%d", &a, &n) == 2) { PUT(panel[a], 0x200, n == -1 ? RANDOM_ID : n < 0 ? 0 : ID(n)); continue; }   /* (-1: Random, -2: nobody) */
        if (sscanf(argv[i], "pads %%d", &pads) == 1) continue;
        if (sscanf(argv[i], "menu %%d", &n) == 1) { random_menu_set(n); continue; }
        if (!strcmp(argv[i], "squad")) { static u64 h2[32]; PUT(scene, 0x128, 1); PUT(scene, 0xf8, AT(h2)); PUT(h2, 0x80, AT(squad)); continue; }
        if (!strcmp(argv[i], "rolls")) { printf("rolls %%d files %%d match", rolls, asked); for (int j = 1; j < 3; j++) printf(" %%d/%%d", (int)(match_at[7 + 57 * j + 3] & LOW40) - 0x1000, (int)(match_at[7 + 57 * j + 4] & 255)); printf("\n"); continue; }
        if (sscanf(argv[i], "floor %%d", &n) == 1) { for (int j = 0; j < 2; j++) for (int m = 0; m < 2; m++) ((float *)((u8 *)place[j] + 0x70))[m] = (float)(m ? n : -960); continue; }
        if (sscanf(argv[i], "over %%d %%d %%d", &n, &a, &b) == 3) { float *p = (float *)((u8 *)place[n] + 0x60); p[0] = (float)a; p[1] = (float)b; continue; }
        if (sscanf(argv[i], "kind %%d", &n) == 1) { *(u32 *)((u8 *)scene + 0xd8) = (u32)n; c.x[0] = AT(scene); if (hooked[2]) hooked[2](&c); continue; }
        if (sscanf(argv[i], "used %%d", &first) == 1) {
            list_build(AT(list)); memmove(room[0], room[0] + first, (size_t)(86 - first) * 8); list[1] -= 8 * (u64)first; builds = 0; continue; }
        if (sscanf(argv[i], "resolve %%d", &n) == 1 || sscanf(argv[i], "pick %%d", &a) == 1) {
            for (int j = 0; j < n + a; j++) {
                fighter[2] = 0xC1ull << 56 | RANDOM_ID;
                c.x[0] = AT(fighter); c.x[2] = AT(list);
                if (a) { if (hooked[1]) hooked[1](&c); else rt_call(&c, 2); fighter[3] = c.x[0]; }
                else if (hooked[0]) hooked[0](&c); else rt_call(&c, 1);
                printf("%%d ", (int)(fighter[3] & LOW40) - 0x1000);
            }
            printf("\n");
            continue;
        }
        if (sscanf(argv[i], "say %%d %%d", &n, &a) == 2) {   /* (what the other game is told: a fighter, from Random or not) */
            int random, sure, on = 0; u8 bits[16];
            int is = random_pool_mine(a ? RANDOM_ID : ID(n), ID(n), &random, &sure, bits);
            for (int j = 0; j < 128; j++) on += bits[j / 8] >> j %% 8 & 1;
            printf("say %%d random %%d sure %%d on %%d has %%d\n", is, random, sure, on, bits[n / 8] >> n %% 8 & 1);
            continue;
        }
        if (sscanf(argv[i], "hear %%d %%d %%d", &n, &a, &b) == 3) {   /* (theirs: fighter n, those from a to b - 1 are on) */
            u8 bits[16] = {0};
            for (int j = a; j < b; j++) bits[j / 8] |= (u8)(1 << j %% 8);
            random_theirs(1, 1, 0, ID(n), bits); random_theirs_name("Rival"); random_theirs_when(1);
            printf("%%s there %%d, %%d/%%d, rolled %%d, odd %%d\n", card.name, card.there, card.ons, card.count, card.rolled, card.odd);
            continue;
        }
        if (!strcmp(argv[i], "forget")) { random_theirs_when(0); printf("there %%d when %%d\n", card.there, card.when); continue; }
        if (sscanf(argv[i], "arena %%d", &n) == 1) {   /* (so many are in it, this player the second: ids 499, 500.. ; 0: gone) */
            NET(0x269c0, u32) = n ? 7 : 0; NET(0xa000, u64) = (1u << n) - 1;
            for (int j = 0; j < 16; j++) { NET(0xa018 + 0x78 * j, u64) = j < n ? 499u + (u64)j : 0; NET(0xa048 + 0x78 * j, u16) = (u16)('a' + j); }
            memcpy(sc3 + 2, n ? "OnlineMeleeRoomSequence" : "OnlineMeleeFightSequence", 23); continue; }
        if (!strcmp(argv[i], "fight")) { memcpy(sc3 + 2, "OnlineMeleeFightSequence", 23); continue; }
        if (sscanf(argv[i], "peers %%d", &peers) == 1) continue;
        if (sscanf(argv[i], "told %%d %%d %%d", &n, &a, &b) == 3) {   /* (from address a: player n has only fighter b on, true random) */
            u8 m[32] = {13, 'R', 'L', 'S', 1, 1}; *(u64 *)(m + 8) = (u64)n; m[16 + b / 8] = (u8)(1 << b %% 8);
            int took = first_take((u32)a, m, 32), other = first_take((u32)a, "\x09xxxxxxxxxxxxxxxxxxxxxxxxxxxxxxx", 32), little = first_take((u32)a, m, 31); m[4] = 2;
            printf("took %%d %%d %%d %%d\n", took, other, little, first_take((u32)a, m, 32)); continue; }
        if (!strcmp(argv[i], "sent")) { int on = 0; for (int j = 0; j < 128; j++) on += sent[16 + j / 8] >> j %% 8 & 1; printf("sent %%d, %%u bytes, of %%d, %%d on, %%s\n", sends, sent_len, (int)*(u64 *)(sent + 8), on, sent[5] ? "true" : "standard"); continue; }
        if (!strcmp(argv[i], "lists")) {
            int on = 0; for (int j = 0; j < 86; j++) on += shown.on[j];
            printf("%%s %%d:", up == 2 ? "page" : up ? "tag" : "-", shown.player); for (int j = 0; j < page_shown.players; j++) printf(" %%s%%s%%s%%s", page_shown.player[j].name, page_shown.player[j].known ? "+" : "-", page_shown.player[j].own ? "me" : "", page_shown.player[j].sure ? "T" : "");
            printf(" | %%d/%%d%%s\n", on, page_shown.count, shown.sure ? " true" : ""); continue; }
        if (sscanf(argv[i], "press %%d %%d %%d", &n, &a, &b) == 3) {   /* (no fighter select: a controller alone) */
            u64 got = 0; up = 0;
            for (int ms = 0; ms < b; ms += 16, fake += 16) { got = (u64)a; i32 x = 0, y = 0; random_menu_pad((u32)n, &got, &x, &y); }
            printf("%%d\n", (int)got); continue; }
        if (sscanf(argv[i], "hold %%d %%d %%d", &n, &a, &b) != 3) return 1;
        u64 got = 0;
        for (int ms = 0; ms < b; ms += 16, fake += 16) {
            up = 0;
            c.x[0] = AT(scene); if (hooked[2]) hooked[2](&c);
            for (int p = 0; p < pads; p++) { u64 g = p == n ? (u64)a : 0; i32 x = 0, y = 0; random_menu_pad((u32)p, &g, &x, &y); if (p == n) got = g; }
        }
        int on = 0;
        for (int j = 0; j < 86; j++) on += shown.on[j];
        printf("%%d %%s at %%d, %%d on%%s\n", (int)got, up == 2 ? "page" : up ? "tag" : "-", shown.cursor, on, shown.sure ? ", true" : "");
    }
    return 0;
}
'''


@unittest.skipUnless(HAVE_CLANG and os.name == 'nt', 'needs clang-cl')
class Pool(unittest.TestCase):
    @classmethod
    def setUpClass(cls):
        import cc
        cls.dir = tempfile.TemporaryDirectory()
        cls.addClassCleanup(cls.dir.cleanup)
        code = (ROOT / 'runtime/hle_random_pool.c').read_text(encoding='utf-8')
        code = code.replace('#include "random_pool.h"\n', 'void random_menu_pad(u32 id, u64 *buttons, i32 *lx, i32 *ly);\nvoid random_pool_start(void);\nint random_menu_on(void);\nvoid random_menu_set(int on);\n'
                            'int set_fighter_number_of(u64 id);\nint set_fighter_can_pick(Cpu *c, u64 id);\nunsigned long long set_fighter_id(int n);\n'
                            'int random_pool_mine(u64, u64, int *, int *, u8 *);\nvoid random_theirs(int, int, int, u64, const u8 *);\nvoid random_theirs_name(const char *);\nvoid random_theirs_when(int);\n')
        code = code.replace('0x710530e308ull', '((u64)(uintptr_t)deck)').replace('0x7105308760ull', '((u64)(uintptr_t)match_at)').replace('0x710532f8c8ull', '((u64)(uintptr_t)files_at)')
        code = code.replace('#include "net.h"\n', 'typedef int (*NetRbFirst)(u32 src_ip, const void *data, u32 len);\nvoid net_rb_first(NetRbFirst first);\nvoid net_rb_send(u32 dst_ip, const void *data, u32 len);\nint net_recent_peers(u32 *out, int max, u32 within_ms);\n')
        code = code.replace('0x71052c4c58ull', '((u64)(uintptr_t)session_at)').replace('0x710523cd78ull', '((u64)(uintptr_t)scene_at)')
        source = Path(cls.dir.name) / 'pool.c'
        source.write_text(HARNESS % code, encoding='utf-8')
        cls.exe = str(Path(cls.dir.name) / 'pool.exe')
        more = [str(ROOT / 'runtime' / f) for f in ('hle_settings.c', 'net_discord_core.c')]
        r = subprocess.run([cc.CLANG, *cc.CFLAGS, '/std:c11', '/W3', '/I' + str(ROOT / 'runtime'), str(source), *more, '/Fe' + cls.exe, '/Fo' + cls.dir.name + '\\'],
                           capture_output=True, text=True)
        assert not r.returncode, r.stdout + r.stderr

    def setUp(self):
        self.ini = Path(self.dir.name) / f'{self.id()}.ini'

    def run_it(self, *script, off=None, true=False, menu='1'):
        if off is not None or true:
            self.ini.write_text(f'[random]\ntrue_random = {"on" if true else "off"}\noff = {" ".join(off or ())}\n', encoding='utf-8')
        r = subprocess.run([self.exe, *script], capture_output=True, text=True, timeout=60, env=dict(os.environ, SSBU_RANDOM_MENU=menu, RANDOM_INI=str(self.ini)))
        self.assertEqual(r.returncode, 0, (script, r.stderr[-500:]))
        return r.stdout.split('\n')[:-1]

    def draws(self, *script, **how):
        return [int(n) for n in self.run_it(*script, **how)[-1].split()]

    def key(self, number):
        import re
        keys = re.findall(r'"(\w+)"', (ROOT / 'runtime/net_discord_core.c').read_text(encoding='utf-8').split('KEYS[] = {', 1)[1].split('}')[0])
        self.assertEqual(len(keys), FIGHTERS)
        return keys[number]

    def test_arena_lists(self):
        """In an arena everybody's list can be looked at with minus, left and right; nobody speaks for another; who leaves is forgotten."""
        M, B, L, R = 1 << 11, 2, 1 << 12, 1 << 14
        wait, off = 'press 0 0 2100', [self.key(i) for i in range(10, FIGHTERS)]
        got = self.run_it('arena 3', 'peers 2', wait, 'lists', 'sent', 'told 499 100 7', 'told 501 101 9', wait, 'lists',
                          f'press 0 {M} 64', 'press 0 0 200', 'lists', f'press 0 {R} 64', 'press 0 0 200', 'lists', f'press 0 {R} 64', 'press 0 0 200', 'lists', f'press 0 {L} 64', wait, 'lists',
                          f'press 0 {B} 64', 'press 0 0 200', 'lists', f'press 0 {B} 32', off=off)
        self.assertEqual(got[1], 'tag 0: a- b+me c- | 0/83')
        self.assertRegex(got[2], r'^sent [46], 32 bytes, of 500, 10 on, standard$')
        self.assertEqual(got[3:5], ['took 1 0 0 0'] * 2)
        self.assertEqual(got[6], 'tag 0: a+T b+me c+T | 1/83 true')
        self.assertEqual([got[i] for i in (9, 12, 15, 18)], ['page 0: a+T b+me c+T | 1/83 true', 'page 1: a+T b+me c+T | 10/83', 'page 2: a+T b+me c+T | 1/83 true', 'page 1: a+T b+me c+T | 10/83'])
        self.assertEqual([got[i] for i in (7, 10, 13, 16, 19)], ['0'] * 5)    # (the game gets none of these)
        self.assertEqual(got[21:], ['tag 1: a+T b+me c+T | 10/83', str(B)])
        # another address says something else for 499; then all but the first two leave, and come again
        got = self.run_it('arena 3', wait, 'told 499 100 7', 'told 499 101 8', 'told 501 101 9', wait, 'lists', 'arena 2', wait, 'lists', 'arena 3', wait, 'lists', off=off)
        self.assertEqual([x for x in got if '|' in x], ['tag 0: a+T b+me c+T | 1/83 true', 'tag 0: a+T b+me | 1/83 true', 'tag 0: a+T b+me c- | 1/83 true'])

    def test_settings_switch(self):
        """The settings' switch, off while the game runs: the game's own draws, X and minus are the game's, nobody is told; kept; and back on."""
        off, M, wait = [self.key(i) for i in range(5, FIGHTERS)], 1 << 11, 'press 0 0 2100'
        own = self.draws('kind 1', 'pick 300')
        self.assertEqual(self.draws('menu 0', 'kind 1', 'pick 300', off=off), own)
        self.assertEqual(self.ini.read_text(encoding='utf-8').count('menu = off'), 1)
        self.assertIn('mario', self.ini.read_text(encoding='utf-8') + self.key(0))
        self.assertEqual(self.draws('kind 1', 'pick 300'), own)               # (the next start)
        self.assertLess(max(self.draws('menu 1', 'kind 1', 'pick 300')), 5)     # (the list was kept)
        self.assertEqual(self.run_it('menu 0', 'kind 1', 'hold 0 0 100', f'hold 0 {X} 32')[-1].split()[:2], [str(X), '-'])
        self.assertEqual(self.run_it('menu 0', 'arena 2', 'peers 1', wait, 'sent', f'press 0 {M} 32')[1:], ['sent 0, 0 bytes, of 0, 0 on, standard', str(M)])

    def test_arena_fight_closes_it(self):
        """The page goes with the arena's screen; the list is told in the fight too; outside an arena nothing is told and minus is the game's."""
        M, wait = 1 << 11, 'press 0 0 2100'
        got = self.run_it('arena 2', 'peers 1', wait, f'press 0 {M} 64', 'press 0 0 200', 'lists', 'fight', 'press 0 0 200', 'lists', 'press 0 0 3000', 'sent', f'press 0 {M} 32', 'arena 0', wait, 'sent', wait, 'sent')
        self.assertEqual([x for x in got if '|' in x], ['page 0: a- b+me | 0/83', '-'  + got[5][1:]])
        says = [x for x in got if x.startswith('sent')]
        self.assertIn('83 on, standard', says[0])
        self.assertEqual(says[1], says[2])
        self.assertEqual(got[8], str(M))
        self.assertEqual(self.run_it('peers 1', wait, 'sent', f'press 0 {M} 32')[1:], ['sent 0, 0 bytes, of 0, 0 on, standard', str(M)])
        self.assertEqual(self.run_it('arena 2', 'peers 1', wait, 'sent', f'press 0 {M} 32', menu='0')[1:], ['sent 0, 0 bytes, of 0, 0 on, standard', str(M)])

    def test_arena_select_has_its_own_page(self):
        """The fighter select of an arena shows its tag and page, not the arena's."""
        got = self.run_it('arena 2', 'press 0 0 200', 'lists', 'kind 1', 'random 1', 'hold 0 0 200', 'lists', 'press 0 0 2100', 'lists')
        self.assertEqual([x for x in got if '|' in x], ['tag 0: a- b+me | 0/83', 'tag 0: | 83/83', 'tag 0: a- b+me | 0/83'])

    def test_all_on_is_the_game(self):
        """The same numbers in the same order as without any of this."""
        for what in ('resolve 300', 'pick 300'):
            self.assertEqual(self.draws('kind 1', what), self.draws('kind 1', what, menu='0'))

    def test_some_off(self):
        """Only those that are on; and as in the game all of them have been before one comes again."""
        on = list(range(5, 17))
        off = [self.key(i) for i in range(FIGHTERS) if i not in on]
        for what in ('resolve 120', 'pick 120'):
            got = self.draws('kind 1', what, off=off)
            for i in range(0, 120, 12):
                self.assertEqual(sorted(got[i:i + 12]), on, what)

    def test_one_on(self):
        off = [self.key(i) for i in range(FIGHTERS) if i != 40]
        self.assertEqual(set(self.draws('kind 1', 'resolve 20', off=off)), {40})

    def test_none_on_is_everyone(self):
        off = [self.key(i) for i in range(FIGHTERS)]
        self.assertEqual(self.draws('kind 1', 'resolve 100', off=off), self.draws('kind 1', 'resolve 100', menu='0'))

    def test_no_miis(self):
        """They are not to be had once anything is changed; a file that has only them on is as one with nobody on."""
        for what in ('resolve 400', 'pick 400'):
            for how in (dict(off=['mario']), dict(true=True)):
                got = set(self.draws('kind 1', what, **how))
                self.assertFalse(got & {71, 72, 73}, (what, how))
                self.assertGreater(len(got), 78)
        off = [self.key(i) for i in range(FIGHTERS) if not 71 <= i <= 73]
        for what in ('resolve 50', 'pick 50'):
            self.assertEqual(self.draws('kind 1', what, off=off), self.draws('kind 1', what, menu='0'))

    def test_true_random(self):
        """Each has the same chance every time, whoever came before; Pyra and Mythra are one."""
        n, expected = 41500, 41500 / 83
        got = self.draws('extra 1', 'kind 1', f'resolve {n}', off=['others'], true=True)
        count = Counter(PYRA if i == 90 else i for i in got)
        self.assertEqual(set(count), set(range(FIGHTERS)) - {71, 72, 73})
        self.assertLess(sum((c - expected) ** 2 / expected for c in count.values()), 140)     # (82 degrees of freedom: 1 in 5000)
        again = sum(a == b for a, b in zip(got, got[1:]))
        self.assertTrue(400 < again < 610, again)                                              # (one in 83: 500)

    def test_true_random_of_a_few(self):
        off = [self.key(i) for i in range(FIGHTERS) if i not in (1, 2, 3)]
        count = Counter(self.draws('kind 1', 'pick 9000', off=off, true=True))
        self.assertEqual(set(count), {1, 2, 3})
        self.assertTrue(all(2800 < c < 3200 for c in count.values()), count)

    def test_smashdown(self):
        """Who has been played does not come back, on or off, true random or not; when only those that are off are left, they come."""
        for true in (False, True):
            got = self.draws('kind 5', 'used 70', 'resolve 16', off=[self.key(i) for i in range(80)], true=true)
            self.assertEqual(sorted(got[:6]), list(range(80, 86)), true)
            self.assertEqual(sorted(got), list(range(70, 86)), true)

    def test_page(self):
        go = lambda *b: [s for i in b for s in (f'hold 0 {i} 32', 'hold 0 0 32')]
        got = self.run_it('kind 1', 'hold 0 0 100', f'hold 1 {X} 32', f'hold 1 0 32', f'hold 0 {X} 32', 'hold 0 0 200', f'hold 1 {A} 32', 'hold 1 0 32', *go(A, RIGHT, A, UP, A, A, A), f'hold 0 {B} 64', 'hold 0 0 32', f'hold 0 {B} 32')
        self.assertEqual(got[:2], ['0 tag at 0, 83 on', f'{X} tag at 0, 83 on'])                # (the other player has no Random)
        self.assertEqual(got[3][0], '0')
        self.assertEqual(got[4:7], ['0 page at 0, 83 on'] * 3)                                  # (the other player's A is nobody's)
        self.assertEqual(got[8:21:2], ['0 page at 0, 82 on', '0 page at 1, 82 on', '0 page at 1, 81 on', '0 page at -1, 81 on', '0 page at -1, 81 on, true', '0 page at -1, 81 on', '0 page at -1, 81 on, true'])
        self.assertEqual(got[21], '0 tag at -1, 81 on, true')                                   # (B is not the game's until it is let go)
        self.assertEqual(got[23], f'{B} tag at -1, 81 on, true')
        self.assertEqual(self.ini.read_text(encoding='utf-8').split('\n')[1:3], ['true_random = on', 'off = mario donkey'])
        self.assertEqual(self.run_it('kind 1', 'hold 0 0 100'), ['0 tag at 0, 81 on, true'])    # (the next start)

    def test_all_off_all_on(self):
        go = lambda *b: [s for i in b for s in (f'hold 0 {i} 32', 'hold 0 0 32')]
        got = self.run_it('kind 1', 'hold 0 0 100', *go(X), 'hold 0 0 200', *go(UP, RIGHT, A, RIGHT, A, A, DOWN, A, UP, LEFT, A))
        self.assertEqual([g[7:] for g in got[5::2]], ['at -1, 83 on', 'at -2, 83 on', 'at -2, 83 on', 'at -3, 83 on', 'at -3, 0 on', 'at -3, 0 on', 'at 11, 0 on', 'at 11, 1 on', 'at -3, 1 on', 'at -2, 1 on', 'at -2, 83 on'])

    def test_rows(self):
        """Down each column and round; the last row is shorter; held it goes on."""
        go = lambda *b: [s for i in b for s in (f'hold 0 {i} 32', 'hold 0 0 32')]
        got = self.run_it('kind 1', 'hold 0 0 100', *go(X), 'hold 0 0 200', *go(LEFT, DOWN, DOWN, DOWN, DOWN, DOWN, DOWN, RIGHT, RIGHT, DOWN, RIGHT, UP, DOWN, RIGHT, RIGHT, DOWN, UP, LEFT, UP))
        self.assertEqual([int(g.split(' at ')[1].split(',')[0]) for g in got[5::2]], [11, 23, 35, 47, 59, 71, 82, 72, 73, -1, -2, 81, -2, -3, -1, 3, -1, -3, 82])
        held = self.run_it('kind 1', 'hold 0 0 100', *go(X), 'hold 0 0 200', f'hold 0 {RIGHT} 800')
        self.assertIn(held[-1].split(' at ')[1].split(',')[0], ('7', '8', '9'))

    def test_no_random_no_button(self):
        self.assertEqual(self.run_it('random 0', 'kind 1', 'hold 0 0 100', f'hold 0 {X} 32')[-1], f'{X} - at 0, 83 on')
        self.assertEqual(self.run_it('kind 1', f'hold 0 {X} 32', menu='0')[-1].split()[0], str(X))

    def test_computer_player(self):
        """Random is the computer player's: X is the player's who has no fighter yet; with a fighter it is the game's (its costume)."""
        def it(own, other, *more):
            return self.run_it(f'panel 0 {own}', f'panel 1 {other}', 'pads 1', 'kind 0', 'hold 0 0 100', f'hold 0 {X} 32', *more)
        self.assertEqual(it(-2, -1), ['0 tag at 0, 83 on', '0 page at 0, 83 on'])
        self.assertEqual(it(12, -1), ['0 - at 0, 83 on', f'{X} - at 0, 83 on'])                 # (nor is there a tag nobody can use)
        self.assertEqual(it(-2, 12), ['0 - at 0, 83 on', f'{X} - at 0, 83 on'])
        self.assertEqual(it(-1, 12), ['0 tag at 0, 83 on', '0 page at 0, 83 on'])

    def test_over_the_tile(self):
        """With a fighter taken X is its costume, but with the hand over the tile for Random it opens the page; the tag says so just there."""
        def it(x, y):
            return self.run_it('panel 0 12', 'panel 1 7', 'pads 1', 'kind 0', f'over 0 {x} {y}', 'hold 0 0 100', f'hold 0 {X} 32')
        no, yes = ['0 - at 0, 83 on', f'{X} - at 0, 83 on'], ['0 tag at 0, 83 on', '0 page at 0, 83 on']
        self.assertEqual([it(5, 0), it(15, 0), it(15, 4), it(21, 0)], [no, yes, yes, no])
        self.assertEqual(it(15, 6), no)
        self.assertEqual(it(15, -1), no)      # (nowhere less than + 0x70, which is 0 here: the hand is not there)

    def test_over_a_panel(self):
        """The same over a panel with Random, a computer player's; not over one's own, nor above them."""
        def it(x, y, other=-1):
            return self.run_it('panel 0 12', f'panel 1 {other}', 'pads 1', 'kind 0', 'floor -400', f'over 0 {x} {y}', 'hold 0 0 100', f'hold 0 {X} 32')[-1]
        no, yes = f'{X} - at 0, 83 on', '0 page at 0, 83 on'
        self.assertEqual([it(400, -260), it(0, -260), it(-100, -260), it(-300, -260), it(400, -100), it(400, -260, 7), it(900, -260)], [yes, yes, no, no, no, no, no])

    def test_rolls_again(self):
        """Closed with a change, each panel with Random rolls again, once, and the match gets who it is; without one, or in Smashdown, none does."""
        def it(*presses, kind=0):
            return self.run_it('panel 1 -1', 'pads 1', f'kind {kind}', 'hold 0 0 100', f'hold 0 {X} 32', 'hold 0 0 200', *presses, 'hold 0 0 100', f'hold 0 {B} 32', 'hold 0 0 100', 'rolls')[-1]
        self.assertEqual([it(f'hold 0 {A} 32'), it(), it(f'hold 0 {A} 32', kind=5)], ['rolls 12 files 1 match 20/3 4/0', 'rolls 0 files 0 match 4/0 4/0', 'rolls 0 files 0 match 4/0 4/0'])

    def test_squad_strike(self):
        """Its view: over the tile for Random the page opens, elsewhere X stays the game's, also with Random in a panel of the other view."""
        def it(x):
            return self.run_it('squad', 'pads 1', 'kind 1', f'over 0 {x} 0', 'hold 0 0 100', f'hold 0 {X} 32')[-1]
        self.assertEqual([it(15), it(5)], ['0 page at 0, 83 on', f'{X} - at 0, 83 on'])

    def test_said_to_the_other_game(self):
        """The list the fighter was drawn from, not the one of now: turning everyone on again after the draw does not hide it."""
        off = [self.key(i) for i in range(FIGHTERS) if i not in (40, 41)]
        go = lambda *b: [s for i in b for s in (f'hold 0 {i} 32', 'hold 0 0 32')]
        got = self.run_it('kind 1', 'hold 0 0 100', 'resolve 1', 'say 40 1', 'say 41 1', *go(X), 'hold 0 0 200', *go(UP, RIGHT, A), 'say 40 1', 'say 41 1', 'say 7 0', off=off)
        first = int(got[1])
        says = [g for g in got if g.startswith('say')]
        self.assertEqual(says[:2], [f'say 1 random 1 sure 0 on 2 has 1'] * 2)
        self.assertEqual(says[2:4], [f'say 1 random 1 sure 0 on {2 if n == first else 83} has 1' for n in (40, 41)])
        self.assertEqual(says[4], 'say 1 random 0 sure 0 on 83 has 1')
        self.assertEqual(self.run_it('kind 1', 'say 3 1', off=[self.key(i) for i in range(FIGHTERS)], true=True)[-1], 'say 1 random 1 sure 1 on 83 has 1')   # (nobody on: anyone)
        self.assertEqual(self.run_it('kind 1', 'say 3 1', menu='0')[-1], 'say 0 random 1 sure 0 on 0 has 0'.replace('random 1', 'random 0'))

    def test_the_other_players_list(self):
        got = self.run_it('kind 1', 'hear 12 10 20', 'hear 30 10 20', 'hear 30 0 86', 'forget')
        self.assertEqual(got, ['Rival there 1, 10/83, rolled 12, odd 0', 'Rival there 1, 10/83, rolled 30, odd 1', 'Rival there 1, 83/83, rolled 30, odd 0', 'there 0 when 0'])

    def test_quick_reads(self):
        """VirtualQuery took milliseconds a call in the game's memory: five frames a second in the fighter select."""
        self.assertNotIn('VirtualQuery(', (ROOT / 'runtime/hle_random_pool.c').read_text(encoding='utf-8'))


if __name__ == '__main__':
    unittest.main()
