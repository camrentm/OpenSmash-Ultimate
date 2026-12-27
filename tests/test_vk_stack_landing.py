"""The compiling threads' landing past their stacks' top (runtime/gpu_vk_landing.c, SSBU_VK_STACK_LANDING) and
gpu_vk.c's skip list (SSBU_VK_SKIP_PIPE), compiled into small test programs (Windows: Win32 threads).

No GeForce RTX 50 card here: a made-up reader stands in for its driver's shader compiler, which reads past the top
of the stack of the thread that asked for the pipeline (0.5.3: the top + 0 to 8; 0.5.4, with #629's 64 KB of zeros:
the top + 0x10004)."""
from pathlib import Path
import os
import subprocess
import sys
import tempfile
import unittest

ROOT = Path(__file__).resolve().parent.parent
sys.path.insert(0, str(ROOT / 'tools'))
import cc

PRELUDE = r'''
#define _CRT_SECURE_NO_WARNINGS
#include <windows.h>
#include <stdio.h>
#include <stdlib.h>
#include <psapi.h>
typedef unsigned char u8;
typedef unsigned int u32;
typedef unsigned long long u64;
'''

# Threads made as gpu_vk.c's are (vk_landing_thread), all alive at once, their stacks side by side as the makers'.
# Each reads the 4 bytes at its stack top + OFFSET; SCAN=1: it reads 4-byte words upward from its top
# until one is all ones (the driver's read as a search), and says where it stopped. WALK=<bytes>: it reads a word
# every 12 bytes from its top up to that far past it, as the driver's loop of 2026-12-24 did (152 MB past the top),
# then one near the top again; what was not all ones is counted. The process's committed memory in MB is the fifth
# number (the threads still alive: their landings as the walks left them). The report's lines after.
LANDING_MAIN = r'''
HANDLE vk_landing_thread(SIZE_T stack, DWORD flags, LPTHREAD_START_ROUTINE fn, void *arg);
void vk_landing_report(void (*line)(const char *text));
int vk_landing_status(char *text, size_t n);
int vk_landing_guard(int on);
int vk_landing_gave_up(void *info);
__declspec(thread) int rt_probing;   /* (host.c's: its crash handler lets a fault by while it is set) */
static volatile LONG faults, fine, caught, given, probing_left;
static volatile unsigned last;
static volatile LONG64 stopped = -1, other;
static __declspec(noinline) unsigned past(const u8 *p) { return *(volatile const unsigned *)p; }
static DWORD WINAPI worker(void *arg) {
    const u8 *top = (const u8 *)((NT_TIB *)NtCurrentTeb())->StackBase;
    const char *scan = getenv("SCAN");
    if (getenv("GUARD")) {   /* (as gpu_vk.c's guarded_graphics_pipeline: the read stands in for the driver's compile) */
        vk_landing_guard(1);
        __try {
            last = past(top + (size_t)arg);
            InterlockedIncrement(&fine);
        }
        __except (vk_landing_gave_up(GetExceptionInformation())) { InterlockedIncrement(&caught); }
        if (vk_landing_guard(0)) InterlockedIncrement(&given);
        if (rt_probing) InterlockedIncrement(&probing_left);
        Sleep(300);
        return 0;
    }
    __try {
        const char *walk = getenv("WALK");
        if (walk && *walk) {
            size_t reach = (size_t)strtoull(walk, NULL, 0);
            LONG64 n = 0;
            for (size_t at = 0; at < reach; at += 12) n += past(top + at) != 0xffffffffu;
            n += past(top + 0x20000) != 0xffffffffu;   /* (given back behind the walk: read again, filled the same) */
            InterlockedAdd64(&other, n);
            last = 0xffffffffu;
        } else if (scan && *scan == '1') {
            const u8 *p = top;   /* (from the top: the stack below it has words of all ones of its own) */
            while (past(p) != 0xffffffffu) p += 4;
            stopped = (LONG64)(p - top);
        } else {
            last = past(top + (size_t)arg);
        }
        InterlockedIncrement(&fine);
    }
    __except (EXCEPTION_EXECUTE_HANDLER) { InterlockedIncrement(&faults); }
    Sleep(getenv("WALK") ? 3000 : 300);
    return 0;
}
static void say(const char *text) { printf("REPORT %s", text); }
int main(void) {
    const char *o = getenv("OFFSET");
    size_t offset = o ? (size_t)strtoull(o, NULL, 0) : 4;
    HANDLE t[24];
    for (int i = 0; i < 24; i++) t[i] = vk_landing_thread(i == 23 ? 0 : 64ull << 20, i == 23 ? 0 : STACK_SIZE_PARAM_IS_A_RESERVATION, worker, (void *)offset);
    PROCESS_MEMORY_COUNTERS_EX before = {sizeof before}, after = {sizeof after};
    K32GetProcessMemoryInfo(GetCurrentProcess(), (PROCESS_MEMORY_COUNTERS *)&before, sizeof before);
    if (getenv("WALK")) {   /* (measured while the threads are alive, after their walks: all at their last Sleep) */
        while (fine + faults < 24) Sleep(20);
        K32GetProcessMemoryInfo(GetCurrentProcess(), (PROCESS_MEMORY_COUNTERS *)&after, sizeof after);
    }
    WaitForMultipleObjects(24, t, TRUE, INFINITE);
    printf("%ld %ld %08x %lld %lld %lld %ld %ld %ld\n", fine, faults, last, (long long)stopped,
           (long long)((after.PrivateUsage > before.PrivateUsage ? after.PrivateUsage - before.PrivateUsage : 0) >> 20), (long long)other,
           caught, given, probing_left);
    vk_landing_report(say);
    char status[300];
    if (vk_landing_status(status, sizeof status)) printf("STATUS %s", status);
    return 0;
}
'''


def block(start, end):
    source = (ROOT / 'runtime/gpu_vk.c').read_text()
    a = source.index(start)
    return source[a:source.index(end, a)]


@unittest.skipUnless(os.name == 'nt', 'the compiling threads are Win32 threads')
class StackLandingTests(unittest.TestCase):
    def build(self, code, directory, *more):
        src, exe = Path(directory) / 't.c', Path(directory) / 't.exe'
        src.write_text(code)
        result = subprocess.run([cc.CLANG, '/nologo', '/O2', *cc.LINK_FLAGS, str(src), *map(str, more), '/Fo' + directory + os.sep,
                                 '/Fe' + str(exe), '/link', *cc.LINK_OPTIONS], capture_output=True, text=True)
        self.assertEqual(result.returncode, 0, result.stdout + result.stderr)
        return exe

    def build_and_run(self, code, env=None):
        with tempfile.TemporaryDirectory() as directory:
            exe = self.build(code, directory)
            return subprocess.run([str(exe)], capture_output=True, text=True, env={**os.environ, **(env or {})})

    def landing(self, **env):
        if not hasattr(type(self), 'exe'):
            type(self).dir = tempfile.TemporaryDirectory()
            type(self).exe = self.build(PRELUDE + LANDING_MAIN, type(self).dir.name, ROOT / 'runtime' / 'gpu_vk_landing.c')
        clean = {k: v for k, v in os.environ.items() if not k.startswith(('SSBU_VK_STACK_LANDING', 'SSBU_VK_COMPILE_GUARD'))}
        run = subprocess.run([str(self.exe)], capture_output=True, text=True, timeout=120, env={**clean, **env})
        self.assertEqual(run.returncode, 0, run.stdout + run.stderr)
        lines = run.stdout.splitlines()
        fine, faults, value, stopped, type(self).grew_mb, type(self).not_ones, *guard = lines[0].split()
        type(self).guard = tuple(map(int, guard))   # (compiles whose fault the filter took, given up, threads left with rt_probing set)
        return int(fine), int(faults), value, int(stopped), '\n'.join(lines[1:])

    @classmethod
    def tearDownClass(cls):
        if hasattr(cls, 'dir'):
            cls.dir.cleanup()

    def test_default_reads_past_the_top_are_ones(self):
        fine, faults, value, _s, report = self.landing()
        self.assertEqual((fine, faults, value), (24, 0, 'ffffffff'))
        self.assertIn('SSBU_VK_STACK_LANDING=2, 4096 MB, filled with 0xff', report)
        self.assertIn('24 of their own, 0 shared, 0 none', report)

    def test_past_the_first_64_kb_it_grows_as_read(self):
        """0.5.4's read (the top + 0x10004): committed as it is read, filled the same, and said"""
        fine, faults, value, _s, report = self.landing(OFFSET='0x10004')
        self.assertEqual((fine, faults, value), (24, 0, 'ffffffff'))
        self.assertIn('grown 24 times as read, farthest read the top + 0x10004', report)
        self.assertIn('STATUS [status] vulkan: the driver read past a compiling thread', report)
        fine, faults, _v, _s, report = self.landing(OFFSET=hex(15 << 20))
        self.assertEqual((fine, faults), (24, 0))

    def test_past_the_landing_the_fault_is_named(self):
        fine, faults, _v, _s, report = self.landing(OFFSET='0x1000004', SSBU_VK_STACK_LANDING_MB='16')   # (16 MB + 4: past it)
        self.assertEqual((fine, faults), (0, 24))
        self.assertIn("a read past a compiling thread's stack top the landing did not take: thread ", report)
        self.assertIn('at the stack top + 0x1000004', report)
        fine, faults, _v, _s, report = self.landing(OFFSET='0x100004', SSBU_VK_STACK_LANDING_MB='1')
        self.assertEqual((fine, faults), (0, 24))
        self.assertIn('1 MB, filled with 0xff', report)

    def test_a_long_read_is_taken_and_holds_1_mb(self):
        """The crash of 2026-12-24: a word every 12 bytes up to 0x979254c past the top (the old 16 MB landing ended
        it at the top + 0x1000008). All of it reads as ones, and only the window behind each read stays committed."""
        fine, faults, value, _s, report = self.landing(WALK='0x979254c')
        self.assertEqual((fine, faults, value), (24, 0, 'ffffffff'))
        self.assertEqual(int(self.not_ones), 0)
        self.assertIn('farthest read the top + 0x9790008', report)   # (the first word in the 64 KB taken last)
        # (24 threads: 152 MB each would be 3.6 GB; the window is 1 MB each, with the first 64 KB and the stacks' own)
        self.assertLess(int(self.grew_mb), 64)
        fine, faults, _v, _s, report = self.landing(WALK='0x979254c', SSBU_VK_STACK_LANDING_MB='16')
        self.assertEqual((fine, faults), (0, 24))   # (as it was: the fault where the report of that day had it)
        self.assertIn('at the stack top + 0x1000008', report)

    def test_a_compile_that_reads_far_is_given_up(self):
        """SSBU_VK_COMPILE_GUARD (default 1): with a pipeline at the driver, a read past the first 64 KB is not
        taken: the fault goes to the __except around the driver's call, and the thread goes on"""
        fine, faults, _v, _s, report = self.landing(GUARD='1', OFFSET='0x10004')
        self.assertEqual((fine, faults, self.guard), (0, 0, (24, 24, 0)))
        self.assertIn("compiles given up at a read past a compiling thread's stack top (SSBU_VK_COMPILE_GUARD=1): 24, the last at the stack top + 0x10004", report)
        self.assertIn('grown 0 times', report)
        # (within the first 64 KB, 0.5.3's read: taken as before, nothing given up)
        fine, faults, value, _s, report = self.landing(GUARD='1')
        self.assertEqual((fine, faults, value, self.guard), (24, 0, 'ffffffff', (0, 0, 0)))
        self.assertNotIn('given up', report)
        # (0: the landing takes the read, as before the guard)
        fine, faults, value, _s, report = self.landing(GUARD='1', OFFSET='0x10004', SSBU_VK_COMPILE_GUARD='0')
        self.assertEqual((fine, faults, value, self.guard), (24, 0, 'ffffffff', (0, 0, 0)))
        self.assertIn('grown 24 times', report)
        # (past the whole landing too; and with #629's landing)
        fine, faults, _v, _s, _r = self.landing(GUARD='1', OFFSET='0x100004', SSBU_VK_STACK_LANDING_MB='1')
        self.assertEqual((fine, faults, self.guard), (0, 0, (24, 24, 0)))
        fine, faults, _v, _s, _r = self.landing(GUARD='1', OFFSET='0x10004', SSBU_VK_STACK_LANDING='1')
        self.assertEqual((fine, faults, self.guard), (0, 0, (24, 24, 0)))

    def test_a_search_for_an_end_stops_at_the_top(self):
        """A reader looking for an all-ones word past the top: the landing's first word"""
        fine, faults, _v, stopped, _r = self.landing(SCAN='1')
        self.assertEqual((fine, faults, stopped), (24, 0, 0))
        fine, faults, _v, _s, report = self.landing(SCAN='1', SSBU_VK_STACK_LANDING_FILL='zero', SSBU_VK_STACK_LANDING_MB='1')
        self.assertEqual((fine, faults), (0, 24))   # (zeros: it reads on to the landing's end, as 0.5.4's did)
        self.assertIn('at the stack top + 0x100000', report)

    def test_fill(self):
        self.assertEqual(self.landing(OFFSET='0x20000', SSBU_VK_STACK_LANDING_FILL='zero')[:3], (24, 0, '00000000'))
        self.assertEqual(self.landing(OFFSET='0x20000', SSBU_VK_STACK_LANDING_FILL='5a')[:3], (24, 0, '5a5a5a5a'))

    def test_629_as_it_was(self):
        """SSBU_VK_STACK_LANDING=1: #629's 64 KB of zeros; past them a fault, which the report now places"""
        fine, faults, value, _s, report = self.landing(SSBU_VK_STACK_LANDING='1')
        self.assertEqual((fine, faults, value), (24, 0, '00000000'))
        self.assertIn('(SSBU_VK_STACK_LANDING=1): 24 of their own, 0 shared, 0 none', report)
        fine, faults, _v, _s, report = self.landing(SSBU_VK_STACK_LANDING='1', OFFSET='0x10004')
        self.assertEqual((fine, faults), (0, 24))
        self.assertIn('at the stack top + 0x10004', report)
        self.assertNotIn('STATUS', report)

    def test_off_is_as_before(self):
        # (without it a read just past a 64 MB stack's top faults, as the driver's did: the test proves the case is real)
        fine, faults, _v, _s, report = self.landing(SSBU_VK_STACK_LANDING='0')
        self.assertEqual((fine, faults), (0, 24))
        self.assertEqual(report, '')

    def test_gpu_vk_starts_its_compiling_threads_so(self):
        source = (ROOT / 'runtime/gpu_vk.c').read_text()
        self.assertIn('return vk_landing_thread(stack, flags, fn, arg);', source)
        self.assertEqual(source.count('guarded_graphics_pipeline('), 2)   # (its definition and pipe_make's call: the guard around the driver)
        self.assertEqual(source.count('guarded_compute_pipeline('), 3)
        self.assertEqual(source.count('compile_thread('), 4)   # (its definition, the makers, the preparation, the warm threads)
        self.assertIn('vk_landing_report(line);', source)
        self.assertEqual(source.count('compile_mem_watch_go();'), 1)   # (a compile that takes memory without end ends the game: SSBU_VK_COMPILE_MEM_MB)

    def skip_program(self):
        skip = block('/* SSBU_VK_SKIP_PIPE: record sums', 'static DWORD WINAPI maker_main')
        return PRELUDE + 'static unsigned lost_driver = 0x80015a;\n' + skip + r'''
static const char *cache_dir(void) { const char *d = getenv("TEST_CACHE_DIR"); return d ? d : "."; }
int main(void) {
    int a = pipe_skip_listed(0x1a2b3c4d, 0, 0), b = pipe_skip_listed(5, 0x0123456789abcdefull, 0),
        c = pipe_skip_listed(5, 6, 0xfedcba9876543210ull), d = pipe_skip_listed(5, 6, 7), e = pipe_skip_listed(0, 0, 0);
    printf("%d %d %d %d %d %d\n", nskip_pipes, a, b, c, d, e);
    return 0;
}
'''

    def test_skip_list(self):
        run = self.build_and_run(self.skip_program(), {'SSBU_VK_SKIP_PIPE': '1a2b3c4d, 0123456789abcdef;FEDCBA9876543210',
                                                       'SSBU_VK_AUTO_SKIP': '0'})
        self.assertEqual(run.returncode, 0, run.stdout + run.stderr)
        self.assertEqual(run.stdout.split()[:6], ['3', '1', '1', '1', '0', '0'])

    def test_skip_list_unset_skips_nothing(self):
        run = self.build_and_run(self.skip_program(), {'SSBU_VK_SKIP_PIPE': ''})
        self.assertEqual(run.returncode, 0, run.stdout + run.stderr)
        self.assertEqual(run.stdout.split(), ['0', '0', '0', '0', '0', '0'])

    def test_auto_skip_file(self):
        # (0.6.3) vulkan_skip_auto.txt: the pipelines a driver's compiler crashed on, read with SSBU_VK_SKIP_PIPE's
        with tempfile.TemporaryDirectory() as cache:
            with open(os.path.join(cache, 'vulkan_skip_auto.txt'), 'w') as f:
                f.write('1a2b3c4d\n\nnot hex\n')
            old = {'SSBU_VK_SKIP_PIPE': '', 'TEST_CACHE_DIR': cache, 'SSBU_VK_LOAD_ALL': '0'}
            run = self.build_and_run(self.skip_program(), old)
            self.assertEqual(run.returncode, 0, run.stdout + run.stderr)
            self.assertEqual(run.stdout.split(), ['1', '1', '0', '0', '0', '0'])
            self.assertIn('crashed on before are left out', run.stderr)
            run = self.build_and_run(self.skip_program(), {**old, 'SSBU_VK_AUTO_SKIP': '0'})
            self.assertEqual(run.stdout.split(), ['0', '0', '0', '0', '0', '0'])

    def test_old_auto_skip_file_is_not_read_with_every_shader_loaded(self):
        # (0.6.4) what it names is made again, and it stays as it was; this driver version's own list is read, another's is not,
        # and what the player set by hand (SSBU_VK_SKIP_PIPE) counts as ever
        with tempfile.TemporaryDirectory() as cache:
            old = os.path.join(cache, 'vulkan_skip_auto.txt')
            with open(old, 'w') as f:
                f.write('1a2b3c4d\n0123456789abcdef\n')
            with open(os.path.join(cache, 'vulkan_skip_80015b.txt'), 'w') as f:
                f.write('1a2b3c4d\n')
            run = self.build_and_run(self.skip_program(), {'SSBU_VK_SKIP_PIPE': '', 'TEST_CACHE_DIR': cache})
            self.assertEqual(run.returncode, 0, run.stdout + run.stderr)
            self.assertEqual(run.stdout.split(), ['0', '0', '0', '0', '0', '0'])
            self.assertEqual(run.stderr.count('is not read any more'), 1)
            self.assertNotIn('are left out', run.stderr)
            run = self.build_and_run(self.skip_program(), {'SSBU_VK_SKIP_PIPE': '1a2b3c4d', 'TEST_CACHE_DIR': cache})
            self.assertEqual(run.stdout.split(), ['1', '1', '0', '0', '0', '0'])
            with open(os.path.join(cache, 'vulkan_skip_80015a.txt'), 'w') as f:
                f.write('0123456789abcdef\n')
            run = self.build_and_run(self.skip_program(), {'SSBU_VK_SKIP_PIPE': '', 'TEST_CACHE_DIR': cache})
            self.assertEqual(run.stdout.split(), ['1', '0', '1', '0', '0', '0'])
            with open(old) as f:
                self.assertEqual(f.read(), '1a2b3c4d\n0123456789abcdef\n')

    def test_a_draw_does_not_give_the_driver_what_was_passed_over(self):
        # (0.6.4) the preparation's list (<list>.passed-over: guilty_sums), asked for by a draw of the game's own: a pipeline by its sum,
        # also by the shipped record's (Z24S8, drawn as D32S8 on a card without it), a compute program by its hash
        guilty = block('static int compute_guilty(u64 hash) {', '/* One record made')
        run = self.build_and_run(PRELUDE + r'''
typedef enum { VK_FORMAT_D24_UNORM_S8_UINT = 129, VK_FORMAT_D32_SFLOAT_S8_UINT = 130 } VkFormat;
typedef struct Pipe { struct { VkFormat depth; } key; struct { u64 hash; } wvs, wps; u32 is; } Pipe;
static VkFormat warm_z24 = VK_FORMAT_D32_SFLOAT_S8_UINT;
static u64 guilty_sums[4];
static u32 nguilty;
static u32 pipe_sum(const Pipe *e) { return e->is + (e->key.depth == VK_FORMAT_D24_UNORM_S8_UINT ? 0x1000 : 0); }
''' + guilty + r'''
int main(void) {
    Pipe a = {{VK_FORMAT_D32_SFLOAT_S8_UINT}, {1}, {2}, 0x831aa03d}, b = a, c = a;
    b.is = 0x500; c.is = 7;
    printf("%d ", draw_guilty(&a, pipe_sum(&a)));
    guilty_sums[0] = 0x831aa03d; guilty_sums[1] = 0x1500; guilty_sums[2] = 0x628b1312ccf3cda6ull; nguilty = 3;
    printf("%d %d %d ", draw_guilty(&a, pipe_sum(&a)), draw_guilty(&b, pipe_sum(&b)), draw_guilty(&c, pipe_sum(&c)));
    warm_z24 = VK_FORMAT_D24_UNORM_S8_UINT;
    printf("%d %d %d\n", draw_guilty(&b, pipe_sum(&b)), compute_guilty(0x628b1312ccf3cda6ull), compute_guilty(0x628b1312ccf3cda7ull));
    return 0;
}
''')
        self.assertEqual(run.returncode, 0, run.stdout + run.stderr)
        self.assertEqual(run.stdout.split(), ['0', '1', '1', '0', '0', '1', '0'])
        self.assertEqual(run.stderr.count('the draw is skipped'), 2)
        for start, asked, given in (('static void pipe_make(Pipe *e) {', 'draw_guilty(e, sum)', 'guarded_graphics_pipeline('),
                                    ('static void shader_make(VShader *s, const char *hlsl) {', 'compute_guilty(s->hash)', 'guarded_compute_pipeline(')):
            made = block(start, '\n}\n')
            self.assertLess(made.index(asked), made.index(given))

    def test_auto_skip_names_the_faulting_threads_pipeline(self):
        # The crash of 2026-12-24: four warm threads were making pipelines, so nothing was written. The compiler runs
        # on the thread that asked: the faulting thread's own pipeline is written; a thread of the driver's own with
        # several being made, nothing; with one being made, that one (as before). With every shader loaded only one a draw
        # asked for: the preparation finds its own.
        making = block('/* What each compiling thread is making', 'static DWORD WINAPI maker_main')
        note = block('extern unsigned long rt_crash_thread;', 'static char warm_marker')
        program = PRELUDE + "#include <string.h>\n#include <stdint.h>\nstatic unsigned lost_driver = 0x80015a;\n" + making + r'''
static const char *cache_dir(void) { return getenv("TEST_CACHE_DIR"); }
unsigned long rt_crash_thread;
static int load_all(void) { return strcmp(getenv("SSBU_VK_LOAD_ALL"), "0") != 0; }
static int pass_apart(void) { return 0; }
''' + note + r'''
static HANDLE go;
static volatile LONG ready;
static DWORD WINAPI maker(void *arg) {
    making_begin(atoi(getenv("DRAWN")) ? MAKING_PIPE : MAKING_WARM_PIPE, (u32)(uintptr_t)arg, 1, 2);
    InterlockedIncrement(&ready);
    WaitForSingleObject(go, INFINITE);
    making_end();
    return 0;
}
int main(void) {
    static const u32 sums[4] = {0x55e2752b, 0x11eb4d69, 0x6d9b549e, 0x80f2413c};
    int n = atoi(getenv("MAKERS"));
    HANDLE t[4];
    DWORD id[4];
    go = CreateEventW(NULL, TRUE, FALSE, NULL);
    for (int i = 0; i < n; i++) t[i] = CreateThread(NULL, 0, maker, (void *)(uintptr_t)sums[i], 0, &id[i]);
    while (ready < n) Sleep(5);
    pipe_skip_listed(1, 0, 0);   /* (the first one asked sets the file's path) */
    rt_crash_thread = !strcmp(getenv("CRASHED"), "own") ? id[1] : GetCurrentThreadId();
    auto_skip_note();
    SetEvent(go);
    WaitForMultipleObjects(n, t, TRUE, INFINITE);
    return 0;
}
'''
        for makers, crashed, every, drawn, written in (('4', 'own', '0', '0', '11eb4d69\n'), ('4', 'drivers', '0', '0', ''), ('1', 'drivers', '0', '0', '55e2752b\n'),
                                                       ('4', 'own', '1', '0', ''), ('1', 'drivers', '1', '0', ''), ('4', 'own', '1', '1', '11eb4d69\n')):
            with tempfile.TemporaryDirectory() as cache:
                run = self.build_and_run(program, {'SSBU_VK_SKIP_PIPE': '', 'TEST_CACHE_DIR': cache, 'MAKERS': makers, 'CRASHED': crashed,
                                                   'SSBU_VK_LOAD_ALL': every, 'DRAWN': drawn})
                self.assertEqual(run.returncode, 0, run.stdout + run.stderr)
                path = Path(cache) / ('vulkan_skip_auto.txt' if every == '0' else 'vulkan_skip_80015a.txt')
                self.assertEqual(path.read_text() if path.exists() else '', written, (makers, crashed, every, drawn))


if __name__ == '__main__':
    unittest.main()
