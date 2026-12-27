/* SPDX-License-Identifier: GPL-3.0-or-later */
/* Readable memory past the top of the stacks of the threads that make Vulkan pipelines (gpu_vk.c's makers, warm
 * threads and preparation), for NVIDIA's shader compiler on GeForce RTX 50 cards (nvgpucomp64.dll, called by
 * nvoglv64.dll), which reads PAST THE TOP of the stack of the thread that asked for the pipeline.
 *
 * What the reports show. 0.5.3 (no landing): every such crash read the stack top + 0 to 8 ("not a guest address"),
 * with the stack pointer 16 to 18 KB below that top: few frames above the driver's, ours. 0.5.4 (#629: 64 KB of zeros
 * past the top, SSBU_VK_STACK_LANDING=1): the one report read the top + 0x10004, just past the landing - so the driver
 * did not stop at the zeros, it went on reading upward through all 64 KB of them. rcx was -1 in every report, rbx too
 * (as 32 bits) in 0.5.4's. The driver's code was not looked at; why it reads up there, and what makes it stop, is not
 * known. A bigger stack from creation alone would not change it: the makers' and warm threads' stacks are already
 * 64 MB reservations, and the read is past the top (where the thread started), not past the bottom.
 *
 * SSBU_VK_STACK_LANDING:
 *   0  nothing (before #629);
 *   1  #629: 64 KB of zeros of its own past the top where that address space is free, else, where the bottom of another
 *      of these threads' stacks is there, that one page committed read-only;
 *   2  (default) a landing much larger (SSBU_VK_STACK_LANDING_MB, default 4096, 1..32768) reserved past the top, its
 *      first 64 KB committed and filled when the thread starts, the rest committed as it is read (a vectored handler,
 *      the first one: a read there commits the 64 KB around it, filled the same, and the driver goes on) and given
 *      back behind the read: of what is read only the last 1 MB stays committed (the window), so a read of the whole
 *      landing costs 1 MB of memory, not the landing. Filled with
 *      SSBU_VK_STACK_LANDING_FILL: "ones" (default: 0xff bytes, all-ones words - an end marker in much code, -1 as the
 *      registers showed, and no valid pointer: not canonical), "zero" (as #629), or a byte in hex ("5a"). The
 *      compute preparation's thread gets a 64 MB stack like the others. What is not free past the top (another
 *      stack's bottom) is as mode 1.
 *
 * The crash of 2026-12-24 (0.6.x, RTX 5070 Laptop, driver 596.49, nvgpucomp64.dll 32.0.15.9649; the first time the
 * driver's code was looked at: the faulting function in the DLL on the player's PC, and the thread's stack in the
 * report's minidump there). The read is a loop over 12-byte entries of a 0x4c-byte record the compiler has copied to
 * its stack: from the record's start to its start + 12 * the count at its offset 0x48, stopping only when the two
 * addresses are equal. It writes nothing: for each entry whose first word is a valid index it takes a number from a
 * table and keeps the largest; an entry that reads as -1 is passed over (which is why "ones" is the fill). The record
 * comes from a lookup by the instruction's kind, and here it was not a record at all: its 0x4c bytes are found once
 * in the DLL's constant data, among other things, and the "count" was the word 0xca1e25 there. So the loop's end was
 * 152 MB past the stack's top (the old 16 MB landing: 255 growths, then the fault at the top + 0x1000008), the same
 * every time this driver compiles that instruction - the same pipeline crashes at each start, as #430's and Kirby's
 * hammer did. Inferred, not seen: that other instructions get other words of that data for a count. Those around
 * this one are mostly the DLL's own offsets (up to 0x4f00000: 950 MB of reading), a few larger, some negative. Hence
 * 4 GB by default; a negative count never ends, and no landing takes that.
 *
 * The first run on that card with the 4 GB landing (2026-12-25, a windowless warm start in a test copy, 16 warm
 * threads busy): the landing took one such read whole (grown 2,425 times, farthest the top + 0x9790004) and the
 * compile went on - into a second loop of the same function (the call at nvgpucomp64.dll +0x3204fcc, the fault at
 * +0x288b130) that walks the same record where it lies, in the DLL's constant data, by the same count: it read to
 * the end of the DLL's image and faulted there, on another pipeline than the first day's (4059acc6). No landing
 * reaches that. So the landing alone does not save such a pipeline: what does is leaving it out (gpu_vk.c's
 * auto_skip_note wrote 4059acc6 to vulkan_skip_auto.txt in that run, as meant). Not known: whether every pipeline
 * that reads far past its stack top goes on to that second loop.
 *
 * SSBU_VK_COMPILE_GUARD (with landings 1 and 2), for that:
 *   0  nothing: the landing takes what is read, as above;
 *   1  (default) while a compiling thread has a pipeline at the driver (vk_landing_guard, around gpu_vk.c's
 *      vkCreate*Pipelines), a read past its stack top that the first 64 KB do not take is not taken at all: the
 *      compile is given up. The fault is left to the frames' own handlers (rt_probing set: host.c's crash handler
 *      lets it by), gpu_vk.c's __except takes it (vk_landing_gave_up), the system unwinds the driver's frames, and
 *      the pipeline is left out from then on. A read within the first 64 KB (0.5.3's top + 0 to 8) is taken as before.
 *   2  also any other access violation inside a driver's compiler (nvgpucomp64.dll, nvoglv64.dll, amdvlk64.dll,
 *      amdxc64.dll, igvk64.dll, igc64.dll) on such a thread, while it has a pipeline there: for trying whether a
 *      crash like Kirby's hammer's (gpu_vk.c) can be given up the same way. Not the default: what such a compile
 *      has already written is not known.
 * With 1 and 2 a crash or freeze report says where the driver's read was (the stack top + offset, which thread) and
 * how far the landings were read (vk_landing_report); a status line says it when a landing grew. This is not
 * reproduced here (no RTX 50 card): tests/test_vk_landing.py checks the mechanism with a made-up reader. */
#ifdef _WIN32
#define _CRT_SECURE_NO_WARNINGS
#define WIN32_LEAN_AND_MEAN
#include <windows.h>
#include <stdint.h>
#include <stdio.h>
#include <stdlib.h>
#include <string.h>

#define CHUNK 0x10000ull   /* (64 KB: the allocation granularity; the first part committed, and each growth) */
#define WINDOW (16 * CHUNK)   /* (1 MB: what stays committed behind a read that walks up the landing) */

static int mode_v = -1, mb_v, fill_v, guard_v;
static void settings(void) {
    if (mode_v >= 0) return;
    const char *e = getenv("SSBU_VK_STACK_LANDING");
    int m = 2;
    if (e && *e) m = *e == '0' ? 0 : *e == '1' && !e[1] ? 1 : 2;
    const char *s = getenv("SSBU_VK_STACK_LANDING_MB");
    int mb = s && *s ? atoi(s) : 4096;
    mb_v = mb < 1 ? 1 : mb > 32768 ? 32768 : mb;
    const char *f = getenv("SSBU_VK_STACK_LANDING_FILL");
    int fill = 0xff;
    if (f && *f) {
        if (!_stricmp(f, "zero") || !strcmp(f, "0")) fill = 0;
        else if (_stricmp(f, "ones")) {
            char *end;
            long v = strtol(f, &end, 16);
            if (!*end && v >= 0 && v <= 0xff) fill = (int)v;
        }
    }
    fill_v = fill;
    const char *g = getenv("SSBU_VK_COMPILE_GUARD");
    guard_v = g && *g ? (*g == '0' ? 0 : *g == '2' ? 2 : 1) : 1;
    mode_v = m;
}
int vk_landing_mode(void) { settings(); return mode_v; }

/* the landings: a stack top, how far past it is committed from the start, how far it may be read, and the window
 * [lo, hi) committed behind the read. A thread whose stack is put where an ended one's was (the same top) takes that
 * one's landing on. */
typedef struct Landing { uint8_t *top, *filled, *end, *lo, *hi; } Landing;
static Landing landings[256];
static volatile LONG nlandings;
static _Thread_local Landing *this_landing;   /* (this thread's, a compiling thread's) */
static void *volatile stack_bases[256];   /* (the allocation bases of these threads' stacks: mode 1's shared page) */
static volatile LONG nstack_bases;
static volatile LONG64 n_own, n_shared, n_none, n_grown, farthest;   /* (farthest: the highest offset past a top read) */
static volatile LONG64 fault_offset;   /* (the read past a top the landing did not take: the crash's, most likely) */
static volatile DWORD fault_tid;
static volatile LONG fault_seen;
static PVOID handler;
/* a compile at the driver, on this thread (vk_landing_guard), and whether it was given up; how many were */
extern __declspec(thread) int rt_probing;   /* host.c: its crash handler leaves this thread's fault to the frames' handlers */
static _Thread_local int guard_armed, guard_gave_up, guard_probing_was;
static volatile LONG64 n_gave_up, gave_up_offset;

static int fill_part(uint8_t *at, SIZE_T n) {
    if (!VirtualAlloc(at, n, MEM_COMMIT, PAGE_READWRITE)) return 0;
    memset(at, fill_v, n);
    DWORD old;
    VirtualProtect(at, n, PAGE_READONLY, &old);
    return 1;
}

static void note_farthest(LONG64 off) {
    LONG64 was = farthest;
    while (off > was) {
        LONG64 got = InterlockedCompareExchange64(&farthest, off, was);
        if (got == was) break;
        was = got;
    }
}

/* The 64 KB at c (in the landing's reserved part, not committed) committed and filled. The one after the window's
 * end makes the window longer, and what is then more than WINDOW behind is given back (the driver's read walks
 * upward and does not come back); any other starts the window again there, the old one given back - a read of
 * something given back is taken the same way, filled the same. */
static int window_take(Landing *l, uint8_t *c) {
    uint8_t *to = c + CHUNK > l->end ? l->end : c + CHUNK;
    if (c != l->hi) {
        if (l->hi > l->lo) VirtualFree(l->lo, (SIZE_T)(l->hi - l->lo), MEM_DECOMMIT);
        l->lo = l->hi = c;
    }
    if (!fill_part(c, (SIZE_T)(to - c))) return 0;
    l->hi = to;
    if ((SIZE_T)(l->hi - l->lo) > WINDOW) {
        uint8_t *keep = l->hi - WINDOW;
        VirtualFree(l->lo, (SIZE_T)(keep - l->lo), MEM_DECOMMIT);
        l->lo = keep;
    }
    return 1;
}

/* First of the vectored handlers: a read past this thread's stack top, in its landing's reserved part, commits the
 * 64 KB around it (window_take) and the read is done again. Any other fault within reach of a top is noted for
 * the report and left to the other handlers (runtime/host.c's report). Only this thread's own landing is looked at:
 * a thread that is not a compiling one returns at once (the rollback's write tracking faults often). */
/* (SSBU_VK_COMPILE_GUARD=2) Whether pc is in a graphics driver's shader compiler. */
static int in_a_compiler(void *pc) {
    static const char *const compilers[] = {"nvgpucomp64.dll", "nvoglv64.dll", "amdvlk64.dll", "amdxc64.dll", "igvk64.dll", "igc64.dll"};
    HMODULE mod = NULL;
    char path[MAX_PATH];
    if (!GetModuleHandleExA(GET_MODULE_HANDLE_EX_FLAG_FROM_ADDRESS | GET_MODULE_HANDLE_EX_FLAG_UNCHANGED_REFCOUNT, (LPCSTR)pc, &mod)) return 0;
    DWORD n = GetModuleFileNameA(mod, path, sizeof path);
    if (!n || n >= sizeof path) return 0;
    const char *name = strrchr(path, '\\') ? strrchr(path, '\\') + 1 : path;
    for (unsigned i = 0; i < sizeof compilers / sizeof *compilers; i++)
        if (!_stricmp(name, compilers[i])) return 1;
    return 0;
}
/* This thread's compile is given up: the fault goes on to the frames' handlers (gpu_vk.c's __except). */
static LONG give_up(LONG64 offset) {
    if (!guard_gave_up) { guard_probing_was = rt_probing; InterlockedIncrement64(&n_gave_up); gave_up_offset = offset; }
    guard_gave_up = 1;
    rt_probing = 1;
    return EXCEPTION_CONTINUE_SEARCH;
}

static LONG CALLBACK landing_fault(EXCEPTION_POINTERS *e) {
    const EXCEPTION_RECORD *r = e->ExceptionRecord;
    Landing *l = this_landing;
    if (!l || r->ExceptionCode != EXCEPTION_ACCESS_VIOLATION || r->NumberParameters < 2) return EXCEPTION_CONTINUE_SEARCH;
    uint8_t *at = (uint8_t *)r->ExceptionInformation[1];
    if (guard_armed && guard_gave_up) return EXCEPTION_CONTINUE_SEARCH;   /* (a fault of the unwinding: not taken twice) */
    if (at < l->top || at >= l->end + (512ull << 20))
        return guard_armed && guard_v == 2 && in_a_compiler(r->ExceptionAddress) ? give_up(-1) : EXCEPTION_CONTINUE_SEARCH;
    if (guard_armed && guard_v && r->ExceptionInformation[0] == 0) {
        note_farthest((LONG64)(at - l->top));
        return give_up((LONG64)(at - l->top));
    }
    if (r->ExceptionInformation[0] == 0 && at >= l->filled && at < l->end && !(at >= l->lo && at < l->hi)) {
        if (window_take(l, (uint8_t *)((uintptr_t)at & ~(uintptr_t)(CHUNK - 1)))) {
            InterlockedIncrement64(&n_grown);
            note_farthest((LONG64)(at - l->top));
            return EXCEPTION_CONTINUE_EXECUTION;
        }
    }
    fault_offset = (LONG64)(at - l->top);
    fault_tid = GetCurrentThreadId();
    InterlockedExchange(&fault_seen, 1);
    note_farthest((LONG64)(at - l->top));
    return EXCEPTION_CONTINUE_SEARCH;
}

/* At the start of a compiling thread, before it gives the driver anything */
static void landing_make(void) {
    int mode = vk_landing_mode();
    if (!mode) return;
    uint8_t *top = (uint8_t *)((NT_TIB *)NtCurrentTeb())->StackBase;
    MEMORY_BASIC_INFORMATION mine, above;
    if (VirtualQuery(top - 1, &mine, sizeof mine)) {
        LONG i = InterlockedIncrement(&nstack_bases) - 1;
        if (i < (LONG)(sizeof stack_bases / sizeof *stack_bases)) stack_bases[i] = mine.AllocationBase;
    }
    LONG nl = nlandings < (LONG)(sizeof landings / sizeof *landings) ? nlandings : (LONG)(sizeof landings / sizeof *landings);
    for (LONG i = 0; i < nl; i++)
        if (landings[i].top == top) {   /* (an ended thread's stack was here: its landing is this one's) */
            this_landing = &landings[i];
            InterlockedIncrement64(&n_own);
            return;
        }
    LONG slot = InterlockedIncrement(&nlandings) - 1;
    static Landing spare;   /* (past 256 of them: noted in none, never grown) */
    Landing *l = slot < (LONG)(sizeof landings / sizeof *landings) ? &landings[slot] : &spare;
    l->top = l->filled = l->end = l->lo = l->hi = top;
    this_landing = l;   /* (from here a fault within reach of the top is noted) */
    if (!VirtualQuery(top, &above, sizeof above)) { InterlockedIncrement64(&n_none); return; }
    if (mode == 2 && above.State == MEM_FREE && above.RegionSize >= CHUNK) {
        SIZE_T want = (SIZE_T)mb_v << 20, size = above.RegionSize < want ? above.RegionSize & ~(SIZE_T)(CHUNK - 1) : want;
        if (VirtualAlloc(top, size, MEM_RESERVE, PAGE_NOACCESS)) {
            if (fill_part(top, CHUNK)) {
                l->filled = l->lo = l->hi = top + CHUNK;
                l->end = top + size;
                InterlockedIncrement64(&n_own);
                return;
            }
            VirtualFree(top, 0, MEM_RELEASE);
        }
        if (!VirtualQuery(top, &above, sizeof above)) { InterlockedIncrement64(&n_none); return; }
    }
    if (above.State == MEM_FREE && above.RegionSize >= CHUNK && VirtualAlloc(top, CHUNK, MEM_RESERVE | MEM_COMMIT, PAGE_READONLY)) {
        l->filled = l->end = top + CHUNK;   /* (mode 1, #629: zeros) */
        InterlockedIncrement64(&n_own);
        return;
    }
    if (above.State == MEM_COMMIT && (above.Protect & (PAGE_READONLY | PAGE_READWRITE | PAGE_EXECUTE_READ | PAGE_EXECUTE_READWRITE))) {
        InterlockedIncrement64(&n_shared);   /* (readable already) */
        return;
    }
    if (above.State == MEM_RESERVE && above.Type == MEM_PRIVATE && above.AllocationBase == (void *)top) {
        LONG n = nstack_bases < (LONG)(sizeof stack_bases / sizeof *stack_bases) ? nstack_bases : (LONG)(sizeof stack_bases / sizeof *stack_bases);
        for (LONG i = 0; i < n; i++)
            if (stack_bases[i] == (void *)top) {   /* (the bottom of another compiling thread's stack) */
                if (VirtualAlloc(top, 0x1000, MEM_COMMIT, PAGE_READONLY)) {
                    l->filled = l->end = top + 0x1000;
                    InterlockedIncrement64(&n_shared);
                    return;
                }
                break;
            }
    }
    InterlockedIncrement64(&n_none);
}

typedef struct Start { LPTHREAD_START_ROUTINE fn; void *arg; HANDLE ready; } Start;
static DWORD WINAPI thread_main(void *p) {
    Start s = *(Start *)p;
    landing_make();
    SetEvent(s.ready);   /* (the creator's: it frees p once this is set) */
    return s.fn(s.arg);
}

/* CreateThread for a thread that makes pipelines: with SSBU_VK_STACK_LANDING its landing made before it is returned
 * (one at a time, so the next one's stack is not put where this one's landing goes). Mode 2: at least a 64 MB stack. */
HANDLE vk_landing_thread(SIZE_T stack, DWORD flags, LPTHREAD_START_ROUTINE fn, void *arg) {
    int mode = vk_landing_mode();
    if (!mode) return CreateThread(NULL, stack, fn, arg, flags, NULL);
    if (mode == 2) {
        if (!handler) {
            PVOID h = AddVectoredExceptionHandler(1, landing_fault);
            if (InterlockedCompareExchangePointer(&handler, h, NULL) != NULL && h) RemoveVectoredExceptionHandler(h);
        }
        if (stack < (64ull << 20)) { stack = 64ull << 20; flags |= STACK_SIZE_PARAM_IS_A_RESERVATION; }
    } else if (!handler) {   /* (mode 1: the handler only notes where a read past a top was, for the report) */
        PVOID h = AddVectoredExceptionHandler(1, landing_fault);
        if (InterlockedCompareExchangePointer(&handler, h, NULL) != NULL && h) RemoveVectoredExceptionHandler(h);
    }
    Start *s = malloc(sizeof *s);
    HANDLE ready = s ? CreateEventW(NULL, TRUE, FALSE, NULL) : NULL;
    if (!ready) { free(s); return CreateThread(NULL, stack, fn, arg, flags, NULL); }
    s->fn = fn; s->arg = arg; s->ready = ready;
    HANDLE t = CreateThread(NULL, stack, thread_main, s, flags, NULL);
    if (t) {
        HANDLE both[2] = {ready, t};
        if (WaitForMultipleObjects(2, both, FALSE, 5000) == WAIT_TIMEOUT) s = NULL;   /* (not seen started: s left to it) */
    }
    if (s) { CloseHandle(ready); free(s); }
    return t;
}

/* Around a compile given to the driver by this thread (gpu_vk.c). on = 0 returns 1 when it was given up, whichever
 * frame's handler took the fault: gpu_vk.c's (vk_landing_gave_up) or one of the driver's own. */
int vk_landing_guard(int on) {
    settings();
    if (on) { guard_gave_up = 0; guard_armed = mode_v && guard_v; return 0; }
    guard_armed = 0;
    if (!guard_gave_up) return 0;
    guard_gave_up = 0;
    rt_probing = guard_probing_was;
    return 1;
}
/* gpu_vk.c's __except filter around the driver's call: the fault of a compile given up, and no other. */
int vk_landing_gave_up(void *info) {
    (void)info;
    return guard_armed && guard_gave_up ? EXCEPTION_EXECUTE_HANDLER : EXCEPTION_CONTINUE_SEARCH;
}

/* A crash or freeze report's lines (only snprintf and the line: the faulting thread may hold locks) */
void vk_landing_report(void (*line)(const char *text)) {
    char text[400];
    int mode = vk_landing_mode();
    if (!mode || !(n_own || n_shared || n_none)) return;
    if (fault_seen) {
        snprintf(text, sizeof text, "a read past a compiling thread's stack top the landing did not take: thread %lu, at the stack top + 0x%llx\n",
                 (unsigned long)fault_tid, (unsigned long long)fault_offset);
        line(text);
    }
    if (n_gave_up) {
        if (gave_up_offset >= 0)
            snprintf(text, sizeof text, "compiles given up at a read past a compiling thread's stack top (SSBU_VK_COMPILE_GUARD=%d): %lld, the last at the stack top + 0x%llx\n",
                     guard_v, (long long)n_gave_up, (unsigned long long)gave_up_offset);
        else
            snprintf(text, sizeof text, "compiles given up (SSBU_VK_COMPILE_GUARD=%d): %lld, the last at a fault inside the driver's compiler\n",
                     guard_v, (long long)n_gave_up);
        line(text);
    }
    if (mode == 2)
        snprintf(text, sizeof text, "the compiling threads' landings past their stacks (SSBU_VK_STACK_LANDING=2, %d MB, filled with 0x%02x): "
                 "%lld of their own, %lld shared, %lld none; grown %lld times as read, farthest read the top + 0x%llx\n",
                 mb_v, fill_v, (long long)n_own, (long long)n_shared, (long long)n_none, (long long)n_grown, (unsigned long long)farthest);
    else
        snprintf(text, sizeof text, "the compiling threads' landings past their stacks (SSBU_VK_STACK_LANDING=1): %lld of their own, %lld shared, %lld none\n",
                 (long long)n_own, (long long)n_shared, (long long)n_none);
    line(text);
}

/* A status line when a landing grew since the last one (it is the driver reading past a stack top): 1 when said */
int vk_landing_status(char *text, size_t n) {
    static LONG64 said;
    LONG64 grown = n_grown;
    if (grown == said) return 0;
    said = grown;
    snprintf(text, n, "[status] vulkan: the driver read past a compiling thread's stack top: its landing grew %lld times, farthest the top + 0x%llx "
                      "(SSBU_VK_STACK_LANDING=2)\n", (long long)grown, (unsigned long long)farthest);
    return 1;
}
#else
/* (elsewhere: a plain thread. The read past a stack's top was seen in Windows' driver only) */
#include <windows.h>
#include <stddef.h>
HANDLE vk_landing_thread(SIZE_T stack, DWORD flags, LPTHREAD_START_ROUTINE fn, void *arg) { return CreateThread(NULL, stack, fn, arg, flags, NULL); }
void vk_landing_report(void (*line)(const char *text)) { (void)line; }
int vk_landing_status(char *text, size_t n) { (void)text; (void)n; return 0; }
#endif
