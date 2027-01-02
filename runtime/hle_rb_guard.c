/* Guards for what a re-run frame leaves behind in the game's render commands (SSBU_RB), ported from SSBU Arena
 * (github.com/SSBUArena/ssbu-arena, GPL-3.0-or-later: r1_ring.c's SSBU_RB_RETAINNULL and SSBU_RB_RETAINFIX,
 * rb_rollback.c's SSBU_RB_CBGUARD; the 13.0.5 addresses from its hostrt.c g_code_13_0_5).
 *
 * A frame run again after a rollback leaves presentation work out (hle_rb_core.c: SSBU_RB_LITE, SSBU_RB_SKIP). Some of
 * that work rewrites lists that later frames draw from, so a list can name a texture view that was destroyed meanwhile.
 * In a game without rollback such an entry never exists, and the game's code does not expect it:
 *  - stale entries (SSBU_RB_RETAINNULL, 1): the two functions that fill a command's binding block from a list take
 *    entries of 0x30 bytes: + 8 the type (1 a texture view, 3 a storage view, or its complement), + 0x18 the object,
 *    + 0x20 the address of its record's generation, + 0x28 the generation the list saw. An entry whose generation is no
 *    longer the record's is given to them as empty, in a copy of the list: what the game itself makes of a dead weak
 *    reference. Unguarded they read through the dead object (Arena's most frequent crash, at 0x7103818540), or make a
 *    reference that is later given back without having been taken.
 *  - dead retainers (SSBU_RB_RETAINFIX, 1): a block's retainers (+ 0x10 the object, + 0x18 its record, + 0x20 the
 *    generation) are checked before the function that releases them: one whose object is destroyed already is dropped,
 *    where its release would delete the object a second time.
 *  - command buffers left open (SSBU_RB_CBGUARD, 1): a render dispatch job that takes a command buffer a dropped frame
 *    left marked as recording is refused, ends without its "done", and the main thread waits for it for good. The stale
 *    mark is cleared first.
 * With SSBU_RB off each wrap only calls the game's function. The counts are in the log at each power of two. */
#include <stdio.h>
#include <stdlib.h>
#include <string.h>
#include "host.h"

extern int rb_on;                 /* (hle_rb_core.c) */
extern volatile LONG rb_fast;     /* (kernel.c) */

#define VT_DESTROYED 0x7105241a68ull   /* nu::Instance's vtable: what a destroyed object is left with */
#define VT_LO 0x7105001000ull          /* main's vtables lie in here */
#define VT_HI 0x7105401000ull
#define LIST_MAX 64

static int guard_on(const char *name) { const char *e = getenv(name); return !(e && *e == '0'); }
static void note(volatile LONG *n, const char *what) {
    LONG k = InterlockedIncrement(n);
    if (!(k & (k - 1))) fprintf(stderr, "[rb] guard: %s: %ld so far%s\n", what, (long)k, rb_fast > 0 ? " (in a frame run again)" : "");
}

/* entry p of a list names an object whose generation has moved on */
static int stale(u64 p) {
    i32 type = (i32)ld32(p + 8);
    type ^= type >> 31;
    if (type != 1 && type != 3) return 0;
    u64 object = ld64(p + 0x18), generation = ld64(p + 0x20);
    return object && (!generation || ld64(generation) != ld64(p + 0x28));
}
static void fill(Cpu *c, GuestFn *orig, int counted) {   /* counted: x2 is the number of entries, else the list's end */
    static int on = -1;
    static volatile LONG seen;
    if (on < 0) on = guard_on("SSBU_RB_RETAINNULL");
    u64 list = c->x[1], n = counted ? c->x[2] : (c->x[2] - list) / 0x30;
    u64 copy[LIST_MAX * 6];
    int any = 0;
    if (rb_on && on && n <= LIST_MAX)
        for (u64 j = 0; j < n; j++) {
            if (!stale(list + 0x30 * j)) continue;
            if (!any) memcpy(copy, G2H(list), (size_t)n * 0x30);
            any = 1;
            copy[6 * j + 3] = copy[6 * j + 4] = copy[6 * j + 5] = 0;
            note(&seen, "a binding list's entry for a destroyed view given as empty");
        }
    if (any) {
        c->x[1] = H2G(copy);
        if (!counted) c->x[2] = c->x[1] + n * 0x30;
    }
    orig(c);
}
/* signature: 16 words, sha256 83fd0ce4e82867f7 */
HLE_WRAP(7103817720) { fill(c, f_7103817720_orig, 0); }
/* signature: 16 words, sha256 f429095955538389 */
HLE_WRAP(7103818540) { fill(c, f_7103818540_orig, 1); }

/* the release of a binding block's retainers (x0 the block) */
/* signature: 16 words, sha256 6f87fca4f2e5d742 */
HLE_WRAP(7103815ca0) {
    static const struct { u32 at, count; } tables[3] = {{0x288, 0x508}, {0x510, 0x5b0}, {0, 0x280}};   /* texture views, storage views, constant buffers */
    static int on = -1;
    static volatile LONG seen;
    if (on < 0) on = guard_on("SSBU_RB_RETAINFIX");
    u64 block = c->x[0];
    for (int t = 0; rb_on && on && block && t < 3; t++) {
        u64 n = ld64(block + tables[t].count);
        if (n > 16) continue;
        for (u64 k = 0; k < n; k++) {
            u64 e = block + tables[t].at + 0x28 * k, record = ld64(e + 0x18);
            if (!record || ld64(record) != ld64(e + 0x20)) continue;   /* (the game releases nothing for it) */
            u64 object = ld64(e + 0x10);
            if (!object) continue;
            u64 vt = ld64(object);
            if (vt != VT_DESTROYED && vt >= VT_LO && vt < VT_HI && ld64(object + 8) == record) continue;
            st64(e + 0x18, 0);
            note(&seen, "a second release of a destroyed view left out");
        }
    }
    f_7103815ca0_orig(c);
}

/* called by a render dispatch thread: its loop (hle_rb_core.c's ra_run_hook names it) is one of the callers */
static int in_dispatch(Cpu *c) {
    u64 lr = c->x[30], frame = c->x[29];
    for (int k = 0; k < 8; k++) {
        if (lr >= 0x7103816730ull && lr < 0x7103816f00ull) return 1;
        if (!frame || (frame & 15) || frame < c->sp || frame - c->sp > 0x10000) return 0;
        lr = ld64(frame + 8);
        u64 up = ld64(frame);
        if (up <= frame) return 0;
        frame = up;
    }
    return 0;
}
/* a command buffer's recording begins (x1 the command buffer, + 0xa0 set while it is recording) */
/* signature: 16 words, sha256 24fbb9dbdae9f952 */
HLE_WRAP(71037f5710) {
    static int on = -1;
    static volatile LONG seen;
    if (on < 0) on = guard_on("SSBU_RB_CBGUARD");
    u64 buffer = c->x[1];
    if (rb_on && on && buffer && ld8(buffer + 0xa0) && in_dispatch(c)) {
        st8(buffer + 0xa0, 0);
        note(&seen, "a command buffer a dropped frame left open taken again");
    }
    f_71037f5710_orig(c);
}
