"""The levels of the game's music, effects and voices for the launcher's page (runtime/hle_game_values.c): run against a made-up game whose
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
typedef uint64_t u64; typedef uint32_t u32; typedef uint8_t u8;
typedef union { u64 d[2]; float f[4]; } V128;
typedef struct { u64 x[31], sp; V128 v[32]; } Cpu;
typedef void FrameHookFn(Cpu *c, const u64 args[8], void *ctx);
enum { FRAME_HOOK_END };
static struct { const char *build_id; } rt_module_main;
/* the game's memory: the three places in its data, and a heap */
static u8 sets[0x40], page[0x100], mixer[0x10], heap[0x1000];
enum { HEAP = 0x100000 };
static u8 *at_(u64 a) {
    const struct { u64 base, size; u8 *mem; } R[] = {{0x71053082c0ull, sizeof sets, sets}, {0x7105314480ull, sizeof page, page}, {0x710593b430ull, sizeof mixer, mixer}, {HEAP, sizeof heap, heap}};
    for (int i = 0; i < 4; i++) if (a >= R[i].base && a + 8 <= R[i].base + R[i].size) return R[i].mem + (a - R[i].base);
    return NULL;
}
static u8 *must(u64 a) { u8 *p = at_(a); if (!p) { printf("a wrong address %llx\n", (unsigned long long)a); fflush(stdout); exit(3); } return p; }
static u8 ld8(u64 a) { return *must(a); }
static void st8(u64 a, u8 v) { *must(a) = v; }
static void st64(u64 a, u64 v) { memcpy(must(a), &v, 8); }
static void stf(u64 a, float v) { memcpy(must(a), &v, 4); }
static float ldf(u64 a) { float v; memcpy(&v, must(a), 4); return v; }
static int kernel_read64(u64 a, u64 *out) { u8 *p = at_(a); if (p) memcpy(out, p, 8); return p != NULL; }
static FrameHookFn *at_end; static int hooks;
static int frame_hook_add(int point, int order, FrameHookFn *b, FrameHookFn *a, void *ctx) { (void)point; (void)order; (void)b; (void)ctx; at_end = a; hooks++; return 1; }
static u64 missing;
int rt_is_function(u64 a) { return a != missing; }
static int now_[3], can_[3], want_[3] = {-1, -1, -1};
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
