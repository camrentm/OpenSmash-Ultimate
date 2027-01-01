"""The levels of the game's music, effects and voices, its brightness, its radar and its menus' rumble for the launcher's pages (runtime/hle_game_values.c): run against a made-up game whose
sound settings, options and functions lie where the real one has them. No game files needed: how the real one sounds is not tried here."""
from pathlib import Path
import os
import shutil
import subprocess
import tempfile
import unittest

ROOT = Path(__file__).resolve().parents[1]
SOURCE = ROOT / 'runtime' / 'hle_game_values.c'
KNOWN = '21450C647B8C5940ED5B68218EA128FD3C5D597D'

HARNESS = r'''
#include <math.h>
#include <stdint.h>
#include <stdio.h>
#include <stdlib.h>
#include <string.h>
typedef uint64_t u64; typedef uint32_t u32; typedef uint8_t u8; typedef int LONG;
#define MemoryBarrier() ((void)0)
static LONG InterlockedCompareExchange(volatile LONG *at, LONG to, LONG from) { LONG was = *at; if (was == from) *at = to; return was; }
enum { PAGES_VALUE_MUSIC, PAGES_VALUE_EFFECTS, PAGES_VALUE_VOICES, PAGES_VALUE_MENU_RUMBLE, PAGES_VALUE_BRIGHTNESS, PAGES_VALUE_RADAR, PAGES_VALUES };
enum { PAGES_VALUE_HELD = 0x100 };
typedef union { u64 d[2]; float f[4]; } V128;
typedef struct { u64 x[31], sp; V128 v[32]; } Cpu;
typedef void FrameHookFn(Cpu *c, const u64 args[8], void *ctx);
enum { FRAME_HOOK_END };
static struct { const char *build_id; } rt_module_main;
/* the game's memory: the three places in its data, a heap, and two pieces of the whole save round the options in it: its head and its brightness */
static u8 sets[0x40], page[0x100], mixer[0x10], heap[0x1000], head[8], bright[8], picture[8], shade[8];
static int gone;
enum { HEAP = 0x100000 };
#define WHOLE (HEAP + 0x700ull - 0x3c6030)
#define BRIGHT_AT (WHOLE + 0x424092)
#define SCREEN 0x300000ull   /* (what the game draws with: the factor that darkens the picture is in it) */
static u8 *at_(u64 a) {
    const struct { u64 base, size; u8 *mem; } R[] = {{0x71053082c0ull, sizeof sets, sets}, {0x7105314480ull, sizeof page, page}, {0x710593b430ull, sizeof mixer, mixer}, {HEAP, sizeof heap, heap}, {WHOLE, sizeof head, head}, {BRIGHT_AT & ~7ull, gone ? 0 : sizeof bright, bright},
                                                       {0x7105337ce8ull, sizeof picture, picture}, {SCREEN + 0x9da0, sizeof shade, shade}};
    for (int i = 0; i < 8; i++) if (a >= R[i].base && a + 8 <= R[i].base + R[i].size) return R[i].mem + (a - R[i].base);
    return NULL;
}
static u8 *must(u64 a) { u8 *p = a >> 3 == BRIGHT_AT >> 3 && !gone ? bright + (a & 7) : at_(a); if (!p) { printf("a wrong address %llx\n", (unsigned long long)a); fflush(stdout); exit(3); } return p; }
static u8 ld8(u64 a) { return *must(a); }
static void st8(u64 a, u8 v) { *must(a) = v; }
static void st64(u64 a, u64 v) { memcpy(must(a), &v, 8); }
static void st32(u64 a, u32 v) { memcpy(must(a), &v, 4); }
/* the save's file, only the part that matters: what hle_fs.c does with the real one is tools/dev/fstest.c's */
enum { PART = 0x3c6097, PART_BRIGHT = 0x424092, PART_RADAR = 0x3c6030 };
static u8 file[14], file_bright[1], file_radar[1];
static LONG saves;
static int file_way = 1, reads, writes, bright_reads, bright_writes, radar_reads, radar_writes;
static const char *file_why = "";
LONG system_saves(void) { return saves; }
int system_save_bytes(u64 at, const u8 *had, u8 *bytes, u32 n, const char **why) {
    const int b = at == PART_BRIGHT && n == 1, r = at == PART_RADAR && n == 1;
    u8 *of = b ? file_bright : r ? file_radar : file;
    if (!b && !r && (at != PART || n != sizeof file)) { printf("a wrong place in the file\n"); return -1; }
    *why = file_why;
    ++*(r ? had ? &radar_writes : &radar_reads : b ? had ? &bright_writes : &bright_reads : had ? &writes : &reads);
    if (file_way <= 0) return file_way;
    if (!had) memcpy(bytes, of, n);
    else if (memcmp(of, had, n)) { *why = "something else has changed it"; return -1; }
    else memcpy(of, bytes, n);
    return 1;
}
static void stf(u64 a, float v) { memcpy(must(a), &v, 4); }
static float ldf(u64 a) { float v; memcpy(&v, must(a), 4); return v; }
static int kernel_read64(u64 a, u64 *out) { u8 *p = at_(a); if (p) memcpy(out, p, 8); return p != NULL; }
static FrameHookFn *at_end; static int hooks;
static int frame_hook_add(int point, int order, FrameHookFn *b, FrameHookFn *a, void *ctx) { (void)point; (void)order; (void)b; (void)ctx; at_end = a; hooks++; return 1; }
static u64 missing;
int rt_is_function(u64 a) { return a != missing; }
static int now_[6], can_[6], want_[6] = {-1, -1, -1, -1, -1, -1};
static void pages_value_now(int w, int now, int can) { now_[w] = now; can_[w] = can; }
static int pages_value_asked(int w) { int v = want_[w]; want_[w] = -1; return v; }
static void rt_call(Cpu *c, u64 fn);
@SOURCE@
enum { SOUND = HEAP + 0x100, MIX = HEAP + 0x200, A = HEAP + 0x400, B = HEAP + 0x480, C = HEAP + 0x580, D = HEAP + 0x600, KEPT = HEAP + 0x700, STACK = HEAP + 0xf00 };
static int deaf, calls;
static void rt_call(Cpu *c, u64 fn) {
    int kind = fn == 0x7101d53de0ull ? 0 : fn == 0x7101d53f10ull ? 1 : fn == 0x7101d54020ull ? 2 : -1;
    if (kind < 0 || (u32)c->x[1] || c->sp >= STACK || c->sp & 15) printf("a wrong call %llx\n", (unsigned long long)fn);
    calls++;
    if (!deaf) stf(LEVELS + 4 + 4 * kind, c->v[0].f[0]);
    for (int i = 0; i < 19; i++) c->x[i] = 0xbad;   /* (what a call may change) */
    memset(c->v, 0xee, sizeof c->v);
}
static void frames(int n) {
    for (int i = 0; i < n && at_end; i++) {
        Cpu c = {0}, was;
        c.sp = STACK; c.x[0] = 5; c.v[0].f[0] = 2;
        was = c;
        at_end(&c, NULL, NULL);
        if (memcmp(&c, &was, sizeof c)) printf("the registers are not as the game left them\n");
    }
}
static float shade_as_the_game(int b) { float f = (100 - b) * 0.01010101f + 0.48989904f; return f < 0.5f ? 0.5f : f > 1.5f ? 1.5f : f; }
static void level(int set, int kind, float v) { stf(LEVELS + 16 * set + 4 + 4 * kind, v); }
static void kept(int set, int kind, int v) { st8(KEPT + 0x6a + 4 * set + kind, (u8)v); }
int main(int argc, char **argv) {
    (void)argc;
    setvbuf(stdout, NULL, _IONBF, 0);
    static const int IS[3][3] = {{70, 12, 61}, {50, 60, 70}, {1, 2, 100}};
    for (int s = 0; s < 3; s++) for (int k = 0; k < 3; k++) { level(s, k, IS[s][k]); kept(s, k, IS[s][k]); }
    st8(LEVELS_MADE, 1);
    st64(MIXER, SOUND); st64(SOUND, MIX); st8(MIX + 1, 1);
    st64(OPTIONS_KEPT, A); st64(A, B); st64(B + 0x78, C); st64(C, D); st64(D, KEPT);
    st8(KEPT, 1); st8(KEPT + 0x67, 1);
    rt_module_main.build_id = "@KNOWN@";
    for (int i = 0; i < 14; i++) file[i] = ld8(KEPT + 0x67 + i);
    st8(BRIGHT_AT, 50); file_bright[0] = 50;
    file_radar[0] = ld8(KEPT); st8(KEPT + 1, 7); st8(KEPT + 2, 8); st8(KEPT + 3, 9);   /* (the radar, and three other options behind it) */
    st64(0x7105337ce8ull, HEAP + 0xe00); st64(HEAP + 0xe08, HEAP + 0xe40); st64(HEAP + 0xe40, SCREEN); stf(SCREEN + 0x9da0, shade_as_the_game(50));
    int a = 0, b = 0, v = 0;
    for (char **w = argv + 1; *w; w++) {
        if (!strcmp(*w, "old")) rt_module_main.build_id = "00";
        else if (!strcmp(*w, "moved")) missing = 0x7101d54020ull;
        else if (!strcmp(*w, "install")) game_values_install();
        else if (!strcmp(*w, "unmade")) st8(LEVELS_MADE, 0);
        else if (!strcmp(*w, "made")) st8(LEVELS_MADE, 1);
        else if (!strcmp(*w, "silent")) st8(MIX + 1, 0);
        else if (!strcmp(*w, "mixer")) st8(MIX + 1, 1);
        else if (!strcmp(*w, "nomixer")) st64(SOUND, 0);
        else if (!strcmp(*w, "unread")) st64(C, 0);
        else if (!strcmp(*w, "astray")) st64(C, 0x1234);
        else if (!strcmp(*w, "read")) st64(C, D);
        else if (!strcmp(*w, "zero")) for (int s = 0; s < 3; s++) for (int k = 0; k < 3; k++) { level(s, k, 0); kept(s, k, 0); }
        else if (!strcmp(*w, "empty")) for (int s = 0; s < 3; s++) for (int k = 0; k < 3; k++) level(s, k, 0);   /* (as at each start of the real one) */
        else if (!strcmp(*w, "screen")) for (int s = 0; s < 3; s++) for (int k = 0; k < 3; k++) level(s, k, ld8(KEPT + 0x6a + 4 * s + k));   /* (its Sound screen is opened) */
        else if (!strcmp(*w, "whole")) st64(WHOLE, 0x1b005b4af8ull);   /* (the options lie in the whole save, as in the real one) */
        else if (!strcmp(*w, "otherhead")) st64(WHOLE, 0x1c005b4af8ull);
        else if (!strcmp(*w, "gone")) gone = 1;
        else if (!strcmp(*w, "loadbright")) { st8(HEAP + 0x892, file_bright[0]); game_values_save_seen(HEAP + 0x800, 0x424000, 0x100, 0); }
        else if (sscanf(*w, "slider=%d", &v) == 1) { st8(BRIGHT_AT, (u8)v); stf(SCREEN + 0x9da0, shade_as_the_game(v)); }   /* (the game's own slider: both) */
        else if (sscanf(*w, "byte=%d", &v) == 1) st8(BRIGHT_AT, (u8)v);   /* (the byte alone, as in handheld mode, where another one counts) */
        else if (!strcmp(*w, "noscreen")) st64(0x7105337ce8ull, 0);
        else if (!strcmp(*w, "shade")) printf("shade %.4f\n", ldf(SCREEN + 0x9da0));
        else if (sscanf(*w, "filebright=%d", &v) == 1) file_bright[0] = (u8)v;
        else if (!strcmp(*w, "bright")) printf("bright %d%s/%d file %d reads %d writes %d\n", now_[4], can_[4] ? "" : "-", bright[2], file_bright[0], bright_reads, bright_writes);
        else if (!strcmp(*w, "load")) game_values_save_seen(KEPT, 0x3c6030, 0x100, 0);
        else if (!strcmp(*w, "saves")) { saves++; for (int i = 0; i < 14; i++) file[i] = ld8(KEPT + 0x67 + i); file_bright[0] = ld8(BRIGHT_AT); file_radar[0] = ld8(KEPT); }
        else if (!strcmp(*w, "oldsave")) saves++;   /* (a save that was on its way with what was before) */
        else if (!strcmp(*w, "busy")) file_way = 0;
        else if (!strcmp(*w, "free")) file_way = 1;
        else if (!strcmp(*w, "shut")) { file_way = -1; file_why = "it could not be opened"; }
        else if (!strcmp(*w, "read_to")) game_values_save_seen(HEAP + 0x800, 0x424000, 0x100, 0);
        else if (!strcmp(*w, "written_from")) game_values_save_seen(HEAP + 0x900, 0x424090, 8, 1);
        else if (!strcmp(*w, "elsewhere")) game_values_save_seen(HEAP + 0xa00, 0x424093, 8, 1);
        else if (sscanf(*w, "byte%x=%d", &a, &v) == 2) st8(HEAP + a, (u8)v);
        else if (sscanf(*w, "option%x=%d", &a, &v) == 2) st8(KEPT + a, (u8)v);
        else if (sscanf(*w, "file%d=%d", &a, &v) == 2) file[a] = (u8)v;
        else if (!strcmp(*w, "rumble")) printf("rumble %d%s/%d\n", now_[3], can_[3] ? "" : "-", ld8(KEPT + 0x67));
        else if (!strcmp(*w, "file")) { printf("file"); for (int i = 0; i < 14; i++) printf(" %d", file[i]); printf(" reads %d writes %d\n", reads, writes); }
        else if (sscanf(*w, "fileradar=%d", &v) == 1) file_radar[0] = (u8)v;
        else if (!strcmp(*w, "radar")) printf("radar %d%s/%d file %d reads %d writes %d%s\n", now_[5], can_[5] ? "" : "-", ld8(KEPT), file_radar[0], radar_reads, radar_writes, ld8(KEPT + 1) == 7 && ld8(KEPT + 2) == 8 && ld8(KEPT + 3) == 9 ? "" : " its neighbours differ");
        else if (!strcmp(*w, "nan")) level(1, 1, NAN);
        else if (!strcmp(*w, "deaf")) deaf = 1;
        else if (sscanf(*w, "level%d.%d=%d", &a, &b, &v) == 3) level(a, b, (float)v);
        else if (sscanf(*w, "kept%d.%d=%d", &a, &b, &v) == 3) kept(a, b, v);
        else if (sscanf(*w, "ask%d=%d", &a, &v) == 2) want_[a] = v;
        else if (!strcmp(*w, "say")) {
            for (int k = 0; k < 3; k++) printf("%d%s/%g/%d ", now_[k], can_[k] ? "" : "-", ldf(LEVELS + 4 + 4 * k), ld8(KEPT + 0x6a + k));
            printf("calls %d\n", calls);
        }
        else frames(atoi(*w));
    }
    int moved = 0;
    for (int s = 1; s < 3; s++) for (int k = 0; k < 3; k++) moved |= ldf(LEVELS + 16 * s + 4 + 4 * k) != ld8(KEPT + 0x6a + 4 * s + k);
    printf("hooks %d%s\n", hooks, moved ? " others differ" : "");
    return 0;
}
'''


class GameValues(unittest.TestCase):
    @classmethod
    def setUpClass(cls):
        compiler = shutil.which('clang') or shutil.which('cc')
        if not compiler:
            raise unittest.SkipTest('C compiler not installed')
        cls.tmp = tempfile.TemporaryDirectory(prefix='game values test ')
        text = SOURCE.read_text(encoding='utf-8')
        body = '\n'.join(x for x in text[text.index('#endif') + 6:].splitlines() if not x.startswith('#include'))
        src = Path(cls.tmp.name) / 'values.c'
        src.write_text(HARNESS.replace('@SOURCE@', body).replace('@KNOWN@', KNOWN), encoding='utf-8')
        cls.exe = Path(cls.tmp.name) / ('values.exe' if os.name == 'nt' else 'values')
        subprocess.run([compiler, '-std=gnu11', '-Wall', '-Werror', '-o', str(cls.exe), str(src), *([] if os.name == 'nt' else ['-lm'])], check=True)

    @classmethod
    def tearDownClass(cls):
        cls.tmp.cleanup()

    def go(self, *words, **env):
        env = {k: v for k, v in {**os.environ, 'SSBU_PAGES': 'a|b', 'SSBU_GAME_VALUES': None, **env}.items() if v is not None}
        r = subprocess.run([str(self.exe), *map(str, words)], capture_output=True, text=True, env=env)
        self.assertEqual(r.returncode, 0, r.stdout + r.stderr)
        self.assertNotIn('wrong', r.stdout)
        self.assertNotIn('registers', r.stdout)
        self.assertNotIn('neighbours', r.stdout)
        return r.stdout.splitlines(), r.stderr

    def test_the_levels_are_told_and_set(self):
        out, log = self.go('install', 12, 'say', 60, 'say', 'ask0=65', 1, 'say', 'ask1=0', 'ask2=250', 1, 'say', 120)
        self.assertEqual(out, ['0-/70/70 0-/12/12 0-/61/61 calls 0',      # (not before they were the same for a moment)
                               '70/70/70 12/12/12 61/61/61 calls 0',
                               '65/65/65 12/12/12 61/61/61 calls 1',      # (in the very next frame, and where the save is taken from)
                               '65/65/65 0/0/0 100/100/100 calls 3', 'hooks 1'])
        self.assertIn("[values] the game's levels: music 70, effects 12, voices 61\n", log)
        for line in ('music: 65, was 70', 'effects: 0, was 12', 'voices: 100, was 61'):
            self.assertEqual(log.count(f"[values] {line} (from the launcher's page)\n"), 1, log)

    def test_the_games_own_screen(self):
        """What changes there shows here, and a level it has not kept yet is not written over in the save's place."""
        out, log = self.go('install', 60, 'level0.0=37', 90, 'say', 'ask0=40', 1, 'say', 'kept0.0=40', 'ask0=45', 1, 'say')
        self.assertEqual(out[:3], ['37/37/70 12/12/12 61/61/61 calls 0', '40/40/70 12/12/12 61/61/61 calls 1', '45/45/45 12/12/12 61/61/61 calls 2'])
        self.assertIn('[values] music: 37, was 70 (changed by the game)\n', log)
        self.assertIn('[values] music: not written where the save is taken from, which has 70 and not 37\n', log)

    def test_the_same_level_again_is_no_call(self):
        self.assertEqual(self.go('install', 60, 'ask0=70', 6, 'say')[0][0], '70/70/70 12/12/12 61/61/61 calls 0')

    def test_not_before_it_is_certain(self):
        """The sound's object not made, the save not read or somewhere else, other numbers in it, all 0: nothing is offered or called, and the log
        says it once. Once they agree it goes on."""
        for wrong, right, why in ((['unmade'], ['made'], 'they are not where this looks for them'), (['unread'], ['read'], 'the options of the save are not where this looks for them'),
                                  (['astray'], ['read'], 'the options of the save are not where this looks for them'), (['nan'], ['level1.1=60'], 'they are not where this looks for them'),
                                  (['kept2.2=99'], ['kept2.2=100'], 'the options of the save have other ones'), (['level1.0=101'], ['level1.0=50'], 'they are not where this looks for them')):
            with self.subTest(wrong):
                out, log = self.go(*wrong, 'install', 'ask0=10', 4000, 'say', *right, 60, 'ask0=10', 1, 'say')
                self.assertIn('0- 0- 0- calls 0', ' '.join(p.split('/')[0] for p in out[0].split()[:3]) + out[0][out[0].index(' calls'):])
                self.assertTrue(out[1].startswith('10/10/10 ') and out[1].endswith('calls 1'), out[1])
                self.assertEqual(log.count(f"[values] the game's levels are not known yet: {why}\n"), 1, log)
        out, log = self.go('zero', 'install', 4000, 'say')
        self.assertEqual(out[0], '0-/0/0 0-/0/0 0-/0/0 calls 0')

    def test_from_the_start(self):
        """The game's own sets are empty until its Sound screen is opened: the levels are the save's then, and the first one set fills them, also where
        it is 0, which the game's function would take for the one that is there."""
        out, log = self.go('empty', 'install', 60, 'say', 'ask1=0', 1, 'say', 'ask0=65', 1, 'say', 60, 'say')
        self.assertEqual(out, ['70/0/70 12/0/12 61/0/61 calls 0', '70/70/70 0/0/0 61/61/61 calls 1', '65/65/65 0/0/0 61/61/61 calls 2', '65/65/65 0/0/0 61/61/61 calls 2', 'hooks 1'])
        self.assertIn("[values] the game's levels: music 70, effects 12, voices 61 (the save's: the game has not filled its own yet)\n", log)
        self.assertNotIn('changed by the game', log)
        out, log = self.go('empty', 'install', 60, 'screen', 60, 'say', 'level0.0=0', 'level0.1=0', 'level0.2=0', 60, 'say')
        self.assertEqual(out[:2], ['70/70/70 12/12/12 61/61/61 calls 0', '0/0/70 0/0/12 0/0/61 calls 0'])   # (all three down there: the other sets are not, so it is filled)
        for wrong in ('kept0.0=101', 'option69=3', 'option67=2'):
            out, log = self.go('empty', wrong, 'install', 4000, 'ask0=10', 1, 'say')
            self.assertTrue(out[0].startswith('0-/0/') and out[0].endswith('calls 0'), out)
            self.assertIn("not known yet: the options of the save have other ones\n", log)

    def test_the_menus_rumble(self):
        out, log = self.go('install', 12, 'rumble', 60, 'rumble', 'ask3=0', 1, 'rumble', 120, 'file', 'option67=1', 90, 'rumble', 'ask3=7', 1, 'rumble', 'say')
        self.assertEqual(out[:4], ['rumble 0-/1', 'rumble 1/1', 'rumble 0/0', 'file 0 0 0 70 12 61 0 50 60 70 0 1 2 100 reads 1 writes 1'])
        self.assertEqual(out[4:6], ['rumble 1/1', 'rumble 1/1'])
        self.assertTrue(out[6].endswith('calls 0'))
        self.assertIn("[values] menu rumble: 0, was 1 (from the launcher's page)\n", log)
        self.assertIn('[values] menu rumble: 1, was 0 (changed by the game)\n', log)
        self.assertEqual(self.go('silent', 'install', 60, 'ask3=0', 1, 'rumble')[0][0], 'rumble 0/0')   # (it needs no sound)
        self.assertEqual(self.go('install', 60, 'option67=9', 6, 'ask3=0', 1, 'rumble')[0][0], 'rumble 0-/9')

    def test_into_the_saves_file(self):
        was, now = '1 0 0 70 12 61 0 50 60 70 0 1 2 100', '1 0 0 45 12 61 0 50 60 70 0 1 2 100'
        out, log = self.go('load', 'install', 60, 300, 'file', 'ask0=65', 30, 'ask0=45', 30, 'file', 120, 'file', 600, 'file')
        self.assertEqual(out[:4], [f'file {was} reads 0 writes 0', f'file {was} reads 0 writes 0', f'file {now} reads 1 writes 1', f'file {now} reads 1 writes 1'])   # (once, when it rests)
        self.assertEqual(log.count("[values] the save's file has them: music 45, effects 12, voices 61, menu rumble 1\n"), 1, log)
        # put back before it was written: nothing to write; after that: written once more
        self.assertEqual(self.go('install', 60, 'ask0=65', 12, 'ask0=70', 300, 'file')[0][0], f'file {was} reads 0 writes 0')
        self.assertEqual(self.go('install', 60, 'ask0=65', 120, 'ask0=70', 120, 'file')[0][0], f'file {was} reads 2 writes 2')
        # the game saved first, a save that did not have it yet, and one of the game's afterwards
        out, log = self.go('install', 60, 'ask0=45', 6, 'saves', 120, 'file')
        self.assertEqual(out[0], f'file {now} reads 1 writes 0')
        self.assertIn('menu rumble 1 (by the game\'s own save)\n', log)
        out, log = self.go('install', 60, 'ask0=45', 120, 'file3=70', 'oldsave', 120, 'file', 'saves', 120, 'file')
        self.assertEqual(out[:2], [f'file {now} reads 2 writes 2', f'file {now} reads 3 writes 2'])
        self.assertEqual(log.count("the save's file has them"), 1, log)

    def test_the_file_is_not_for_it(self):
        out, log = self.go('install', 60, 'busy', 'ask0=45', 300, 'file', 'free', 120, 'file')
        self.assertTrue(out[0].endswith('writes 0') and out[1].endswith('writes 1'), out)
        _, log = self.go('install', 60, 'busy', 'ask0=45', 6000)
        self.assertEqual(log.count("the save's file does not have them yet"), 1, log)
        for words, why in ((['shut'], 'it could not be opened'), (['file9=71'], 'it has other options than the game loaded'), (['file0=0'], 'it has other options than the game loaded')):
            with self.subTest(words):
                out, log = self.go('load', 'install', 60, *words, 'ask0=45', 600, 'file', 'ask0=40', 600, 'say')
                self.assertTrue(out[0].endswith('reads 1 writes 0'), out)
                self.assertTrue(out[1].startswith('40/40/40 '), out)   # (in memory all the same)
                self.assertEqual(log.count(f"[values] not written into the save's file: {why}. The game's next save has them\n"), 1, log)
        # (the language there may be another one than the game was given)
        self.assertTrue(self.go('load', 'install', 60, 'file1=5', 'ask0=45', 120, 'file')[0][0].startswith('file 1 5 0 45 '))

    def test_the_brightness(self):
        out, log = self.go('whole', 'install', 12, 'bright', 60, 'bright', 'ask4=60', 1, 'ask4=65', 1, 'bright', 120, 'bright', 'ask4=250', 1, 'bright', 'say')
        self.assertEqual(out[:5], ['bright 0-/50 file 50 reads 0 writes 0', 'bright 50/50 file 50 reads 0 writes 0', 'bright 65/65 file 50 reads 0 writes 0',
                                   'bright 65/65 file 65 reads 1 writes 1', 'bright 100/100 file 65 reads 1 writes 1'])
        self.assertTrue(out[5].endswith('calls 0'))
        self.assertEqual(log.count("[values] the game's brightness: 50\n"), 1, log)
        self.assertEqual(log.count("[values] brightness: 65, was 50 (from the launcher's page)\n"), 1, log)
        self.assertEqual(log.count("[values] the save's file has it: brightness 65\n"), 1, log)
        self.assertNotIn('a second after', log)
        self.assertEqual(self.go('silent', 'whole', 'install', 60, 'ask4=0', 1, 'bright')[0][0], 'bright 0/0 file 50 reads 0 writes 0')   # (it needs no sound)

    def test_the_brightness_darkens_the_picture(self):
        """The game's slider writes the byte and a factor for the picture; the byte alone only counts at the next start. So both are set."""
        out, _ = self.go('whole', 'install', 60, 'shade', 'ask4=25', 1, 'shade', 'bright', 'ask4=50', 1, 'shade', 'ask4=100', 1, 'shade', 'ask4=0', 1, 'shade')
        self.assertEqual(out[:6], ['shade 0.9949', 'shade 1.2475', 'bright 25/25 file 50 reads 0 writes 0', 'shade 0.9949', 'shade 0.5000', 'shade 1.5000'])
        for words in (('noscreen',), ('byte=30',)):   # (nothing to set it in; the picture has another number's, as in handheld mode)
            with self.subTest(words):
                out, log = self.go('whole', *words, 'install', 60, 'ask4=25', 60, 'bright', 'shade')
                self.assertRegex(out[0], r'^bright 0-/(50|30) file 50 reads 0 writes 0$')
                self.assertEqual(out[1], 'shade 0.9949')
                self.assertNotIn("the game's brightness", log)

    def test_the_brightness_can_be_left_to_the_game(self):
        for way in ('nobrightness', 'log,nobrightness'):
            out, log = self.go('whole', 'install', 60, 'ask4=40', 120, 'bright', SSBU_GAME_VALUES=way)
            self.assertEqual(out[0], 'bright 0-/50 file 50 reads 0 writes 0')
            self.assertNotIn("the game's brightness", log)

    def test_a_held_level_is_not_for_the_file(self):
        """A row that is held sets the level at once, and B puts the old one back: the file only gets what was kept."""
        held = 0x100
        out, _ = self.go('whole', 'install', 60, f'ask4={held + 45}', 300, 'bright', 'ask4=50', 300, 'bright', f'ask4={held + 30}', 300, 'bright', 'ask4=30', 300, 'bright')
        self.assertEqual(out[:4], ['bright 45/45 file 50 reads 0 writes 0', 'bright 50/50 file 50 reads 0 writes 0',
                                   'bright 30/30 file 50 reads 0 writes 0', 'bright 30/30 file 30 reads 1 writes 1'])

    def test_no_brightness_where_it_is_not_known(self):
        for words in ((), ('otherhead',), ('whole', 'slider=101'), ('whole', 'gone')):
            with self.subTest(words):
                out, log = self.go(*words, 'install', 60, 'ask4=40', 120, 'bright', 'ask0=65', 1, 'say')
                self.assertRegex(out[0], r'^bright 0-/(50|101) file 50 reads 0 writes 0$')
                self.assertTrue(out[1].startswith('65/65/65 '), out)   # (the levels all the same)
                self.assertNotIn('brightness', log)
        out, _ = self.go('whole', 'install', 60, 'otherhead', 6, 'ask4=40', 1, 'bright', 'whole', 6, 'bright')   # (gone later, and there again)
        self.assertEqual(out[:2], ['bright 0-/50 file 50 reads 0 writes 0', 'bright 50/50 file 50 reads 0 writes 0'])

    def test_the_games_own_brightness_screen(self):
        """Its slider shows here at once. What it has not kept yet is not written into the file, and what it keeps the game saves itself."""
        out, log = self.go('whole', 'install', 60, 'ask4=60', 120, 'slider=44', 6, 'bright', 300, 'bright', 'slider=60', 120, 'bright', 'slider=30', 120, 'saves', 120, 'bright', 'ask4=60', 120, 'bright')
        self.assertEqual(out[:5], ['bright 44/44 file 60 reads 1 writes 1', 'bright 44/44 file 60 reads 1 writes 1', 'bright 60/60 file 60 reads 1 writes 1',
                                   'bright 30/30 file 30 reads 1 writes 1', 'bright 60/60 file 60 reads 2 writes 2'])
        self.assertIn('[values] brightness: 44, was 60 (changed by the game)\n', log)

    def test_whether_the_game_leaves_the_brightness(self):
        words = ('whole', 'install', 60, 'ask4=60', 1)
        _, log = self.go(*words, 120, SSBU_GAME_VALUES='log')
        self.assertEqual(log.count('[values] brightness: a second after it was set to 60 it is still 60\n'), 1, log)
        out, log = self.go(*words, 6, 'slider=50', 120, 'bright', SSBU_GAME_VALUES='log')
        self.assertEqual(log.count('[values] brightness: a second after it was set to 60 it is 50: the game has changed it\n'), 1, log)
        self.assertEqual(out[0], 'bright 50/50 file 50 reads 0 writes 0')

    def test_the_brightness_in_the_saves_file(self):
        out, log = self.go('loadbright', 'whole', 'install', 60, 'filebright=52', 'ask4=60', 300, 'bright', 'ask0=45', 120, 'file')   # (the file is another one)
        self.assertEqual(out[0], 'bright 60/60 file 52 reads 1 writes 0')
        self.assertEqual(log.count("[values] brightness: not written into the save's file: it has another one than the game loaded. The game's next save has it\n"), 1, log)
        self.assertTrue(out[1].endswith('reads 1 writes 1'), out)   # (the levels' part goes on)
        self.assertEqual(self.go('loadbright', 'whole', 'install', 60, 'busy', 'ask4=60', 300, 'bright', 'free', 120, 'bright')[0][:2],
                         ['bright 60/60 file 50 reads 4 writes 0', 'bright 60/60 file 60 reads 5 writes 1'])
        _, log = self.go('whole', 'install', 60, 'busy', 'ask4=60', 6000)
        self.assertEqual(log.count("the save's file does not have the brightness yet"), 1, log)
        out, log = self.go('whole', 'install', 60, 'ask4=60', 6, 'saves', 120, 'bright', 'filebright=50', 'oldsave', 120, 'bright')   # (the game's save was first; then one that had not got it)
        self.assertEqual(out[:2], ['bright 60/60 file 60 reads 1 writes 0', 'bright 60/60 file 60 reads 2 writes 1'])
        self.assertIn("the save's file has it: brightness 60 (by the game's own save)\n", log)
        self.assertEqual(self.go('whole', 'install', 60, 'ask4=60', 12, 'ask4=50', 300, 'bright')[0][0], 'bright 50/50 file 50 reads 0 writes 0')   # (put back in time)

    def test_the_radar(self):
        """The first byte of the options, 0 to 2, set there alone and written into the file as a part of its own."""
        out, log = self.go('load', 'install', 12, 'radar', 60, 'radar', 'ask5=2', 1, 'radar', 120, 'radar', 'file', 'ask5=0', 120, 'radar', 'ask5=9', 1, 'radar', 'say')
        self.assertEqual(out[:7], ['radar 0-/1 file 1 reads 0 writes 0', 'radar 1/1 file 1 reads 0 writes 0', 'radar 2/2 file 1 reads 0 writes 0', 'radar 2/2 file 2 reads 1 writes 1',
                                   'file 1 0 0 70 12 61 0 50 60 70 0 1 2 100 reads 0 writes 0', 'radar 0/0 file 0 reads 2 writes 2', 'radar 2/2 file 0 reads 2 writes 2'])
        self.assertTrue(out[7].endswith('calls 0'))
        for line in ("the game's radar: 1", "radar: 2, was 1 (from the launcher's page)", "the save's file has it: radar 2", "radar: 0, was 2 (from the launcher's page)", "the save's file has it: radar 0"):
            self.assertEqual(log.count(f'[values] {line}\n'), 1, log)
        self.assertNotIn('has them', log)
        self.assertEqual(self.go('silent', 'install', 60, 'ask5=0', 1, 'radar')[0][0], 'radar 0/0 file 1 reads 0 writes 0')   # (it needs no sound)

    def test_no_radar_where_it_is_not_known(self):
        for value in (3, 4, 255):
            with self.subTest(value):
                out, log = self.go(f'option0={value}', 'install', 60, 'ask5=1', 120, 'radar', 'ask0=65', 1, 'say', 'option0=2', 6, 'radar')
                self.assertEqual(out[0], f'radar 0-/{value} file 1 reads 0 writes 0')
                self.assertTrue(out[1].startswith('65/65/65 '), out)   # (the levels all the same)
                self.assertTrue(out[2].startswith('radar 2/2 '), out)
                self.assertEqual(log.count('radar'), 1, log)           # (only told once it is one)
        out, log = self.go('install', 60, 'ask5=2', 1, 'option0=7', 120, 'ask5=1', 120, 'radar')   # (no radar later on: nothing set or filed)
        self.assertEqual(out[0], 'radar 0-/7 file 1 reads 0 writes 0')
        self.assertEqual(self.go('unread', 'install', 60, 'ask5=2', 60, 'radar')[0][0], 'radar 0-/1 file 1 reads 0 writes 0')

    def test_the_games_own_smash_screen(self):
        out, log = self.go('load', 'install', 60, 'option0=0', 120, 'radar', 'ask5=2', 120, 'option0=1', 'saves', 120, 'radar', 'ask5=2', 120, 'radar')
        self.assertEqual(out[:3], ['radar 0/0 file 1 reads 0 writes 0', 'radar 1/1 file 1 reads 2 writes 1', 'radar 2/2 file 2 reads 3 writes 2'])
        self.assertIn('[values] radar: 0, was 1 (changed by the game)\n', log)
        self.assertIn('[values] radar: 1, was 2 (changed by the game)\n', log)

    def test_the_radar_in_the_saves_file(self):
        held = 0x100
        out, _ = self.go('load', 'install', 60, f'ask5={held + 2}', 300, 'radar', 'ask5=1', 300, 'radar', f'ask5={held}', 300, 'radar', 'ask5=0', 120, 'radar')   # (held, put back, held, kept)
        self.assertEqual(out[:4], ['radar 2/2 file 1 reads 0 writes 0', 'radar 1/1 file 1 reads 0 writes 0', 'radar 0/0 file 1 reads 0 writes 0', 'radar 0/0 file 0 reads 1 writes 1'])
        for words, why, reads in ((['fileradar=2'], 'it has another one than the game loaded', 1), (['shut'], 'it could not be opened', 1)):
            with self.subTest(words):
                out, log = self.go('load', 'install', 60, *words, 'ask5=0', 600, 'radar', 'free', 'ask0=45', 120, 'file')
                self.assertTrue(out[0].startswith('radar 0/0 ') and out[0].endswith(f'reads {reads} writes 0'), out)   # (in memory all the same)
                self.assertEqual(log.count(f"[values] radar: not written into the save's file: {why}. The game's next save has it\n"), 1, log)
                self.assertTrue(out[1].endswith('reads 1 writes 1'), out)   # (the levels' part goes on)
        out, _ = self.go('install', 60, 'busy', 'ask5=0', 300, 'radar', 'free', 120, 'radar')
        self.assertTrue(out[0].endswith('writes 0') and out[1].startswith('radar 0/0 file 0 ') and out[1].endswith('writes 1'), out)
        _, log = self.go('install', 60, 'busy', 'ask5=0', 6000)
        self.assertEqual(log.count("[values] the save's file does not have the radar yet: "), 1, log)
        out, log = self.go('install', 60, 'ask5=0', 6, 'saves', 120, 'radar', 'fileradar=1', 'oldsave', 120, 'radar')   # (the game's save was first; then one that had not got it)
        self.assertEqual(out[:2], ['radar 0/0 file 0 reads 1 writes 0', 'radar 0/0 file 0 reads 2 writes 1'])
        self.assertIn("the save's file has it: radar 0 (by the game's own save)\n", log)

    def test_looking_for_the_brightness(self):
        words = ('read_to', 'elsewhere', 'byte892=50', 'install', 60, 300, 'byte892=55', 60, 'written_from', 'written_from', 'byte902=60', 60)
        _, log = self.go(*words, SSBU_GAME_VALUES='log')
        told = [x.split('brightness: ')[1] for x in log.splitlines() if x.startswith('[values] brightness: ')]
        self.assertEqual(len(told), 3, log)
        self.assertTrue(told[0].startswith('read to 100892: 50 of ') and told[0].endswith('no whole save round the options'), told)
        self.assertTrue(told[1].startswith('read to 100892: 55 of '), told)
        self.assertIn('; written from 100902: 60 of ', told[2])
        self.assertNotIn('brightness', self.go(*words)[1])

    def test_no_sound_to_set(self):
        for word in ('silent', 'nomixer'):
            out, _ = self.go(word, 'install', 60, 'ask0=10', 6, 'say')
            self.assertEqual(out[0], '70-/70/70 12-/12/12 61-/61/61 calls 0')
        self.assertEqual(self.go('silent', 'install', 60, 'mixer', 6, 'ask0=10', 1, 'say')[0][0], '10/10/10 12/12/12 61/61/61 calls 1')
        out, _ = self.go('install', 60, 'unread', 6, 'ask0=10', 1, 'say')   # (gone later: shown no more)
        self.assertEqual(out[0], '70-/70/70 12-/12/12 61-/61/61 calls 0')

    def test_every_way_it_ends(self):
        for words, why, hooks in ((('old', 'install', 60), 'this version of the game is not known here', 0),
                                  (('moved', 'install', 60), "the game's functions for them are not where this knows them", 0),
                                  (('deaf', 'install', 60, 'ask1=5', 6, 'ask1=6', 60), 'it did not take one', 1)):
            with self.subTest(why):
                out, log = self.go(*words, 'say')
                self.assertEqual(out, [f'0-/70/70 0-/12/12 0-/61/61 calls {hooks}', f'hooks {hooks}'])
                self.assertEqual(log.count(f"[values] the launcher's page has no levels of the game's: {why}. Its own Options > Sound has them\n"), 1, log)

    def test_the_switch(self):
        for env in ({'SSBU_GAME_VALUES': '0'}, {'SSBU_PAGES': None}):
            self.assertEqual(self.go('install', 60, **env), (['hooks 0'], ''))
        _, log = self.go('unread', 'install', 12, 'read', 12, 'level0.0=37', 12, SSBU_GAME_VALUES='log', SSBU_PAGES=None)
        told = [line for line in log.splitlines() if 'set 0:' in line]
        self.assertEqual(len(told), 3, log)   # (only what changed)
        self.assertTrue(told[0].endswith('kept: not there yet'))
        self.assertTrue(told[1].endswith('kept: +00 01, +67 01 00 00 46 0c 3d 00 32 3c 46 00 01 02 64'), told[1])
        self.assertIn('set 0: mode 0, 37 12 61; ', told[2])


if __name__ == '__main__':
    unittest.main()
