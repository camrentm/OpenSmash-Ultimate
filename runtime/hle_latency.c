/* The game's own buffered frame (less-lag's "frame index"), chosen by SSBU_FRAME_INDEX.
 *
 * Idea from the community's Skyline mods that cut the game's offline delay: "less-lag" (Bluejay's
 * ssbusync, archived at github.com/The-Braxeo/ssbu-less-lag) and its successor in
 * project-ultelier/smash-ultelier's sync-guest, used by saad-script's ssbu-online-deluxe (AGPL-3.0).
 * Reimplemented here from what their hook does; no code taken.
 *
 * FUN 0x710386b0c0 (13.0.4: 0x710386ab10) picks the window texture the game's renderer draws the
 * frame into: entry (count + 2) % 3 of a ring of three at this+0xa0 (count at ring+0x30, entries
 * 0x20 bytes apart from ring+0x50), the instruction `add w9, w9, #2` at +0x3c. ssbusync's inline
 * hook there ("index mode") makes it + 1 ("one behind") or + 0 ("immediate"); vanilla is + 2 ("two
 * behind"). Here the wrap shifts the count the function reads for the time of the call and puts it
 * back after: the function itself only reads it.
 *
 * SSBU_FRAME_INDEX=1 (or unset): one behind, the default since 2026-11-11 - measured with
 * tools/latency_trace.py (Direct3D 11, same fight, 3 presses), a press reaches the screen 65 ms after
 * the game reads it instead of 82 (one frame less), the pictures the same, only a frame sooner;
 * 2: the game's own; 0: immediate (measured slower: 108 ms, the GPU waits on the texture it shows). */
#include <stdio.h>
#include <stdlib.h>

#include "host.h"

static int frame_index_shift(void) {
    static int v = -1;
    if (v < 0) {
        const char *e = getenv("SSBU_FRAME_INDEX");
        int n = e && *e ? atoi(e) : 1;
        if (n < 0 || n > 2) n = 1;
        v = 2 - n;   /* (how far the count is moved back: the game adds 2) */
        if (v) fprintf(stderr, "[latency] frame index: %d behind (the game's own: 2)\n", n);
    }
    return v;
}

/* (SSBU_LAT_TRACE, ipc_vi.c's Q lines) the ring entry the game draws its last frame into, -1 not known: with the window
 * buffer queued beside it, the two must keep one offset for good (buffers handed out in turn: ipc_vi.c vi_last_dq) */
volatile int lat_draw_entry = -1;

/* (SSBU_SHOW_NOW, hle_frame_rate.c) The ring's count moves once for a pass A and its pass B, as the window's buffers do
 * (laptop, 2027-01-02: af46171 took one more off it a pair, and every picture went into one entry while the buffers
 * turned). So the count alone should be right; but what the picture needs is the entry of the buffer it is shown in. So the
 * step from the buffer handed out last to the entry is learnt while the game runs as it always does, and kept with the two
 * passes: the entry follows the buffer whatever the count does. Not learnt (it did not hold for ENTRY_SURE calls): the count. */
#define ENTRY_SURE 60
extern volatile int fr_now_active, fr_phase, fr_late;   /* (hle_frame_rate.c) */
int vi_last_slot(void);              /* (ipc_vi.c: the buffer handed out last, -1 not known) */
static int entry_step = -1, entry_same;
static long long entry_calls, entry_moved;
static u32 entry_for(u32 entry) {
    int slot = vi_last_slot();
    if (slot < 0 || slot > 2) return entry;
    int step = ((int)entry + 3 - slot) % 3;
    if (!fr_now_active) {
        if (step != entry_step) { entry_step = step; entry_same = 0; }
        else if (entry_same < ENTRY_SURE) entry_same++;
        return entry;
    }
    /* (a pass's drawing is submitted in the next pass, so it goes one buffer past the one this pass queues. A late pair's A is
     * shown in its own B, in the buffer both of them have: one less) */
    int late = fr_late && fr_phase == 1;
    u32 want = ((entry_same >= ENTRY_SURE ? (u32)(slot + entry_step) : entry) + (late ? 2 : 0)) % 3;
    if (late) return want;
    entry_moved += want != entry;
    if (entry_calls++ % 1800 == 0)
        fprintf(stderr, "[show now] the picture's ring entry: %d past the buffer (%s); %lld of %lld calls where the game's count said another\n",
                entry_step, entry_same >= ENTRY_SURE ? "learnt" : "NOT learnt: the game's count used", entry_moved, entry_calls);
    return want;
}

/* signature: 16 words, sha256 e5a536ff7e787dcd */
HLE_WRAP(710386b0c0) {
    int shift = frame_index_shift();
    u64 ring = shift || fr_now_active ? ld64(c->x[0] + 0xa0) : 0;
    if (!ring) { f_710386b0c0_orig(c); return; }
    u32 count = ld32(ring + 0x30), entry = entry_for((count + 2 - (u32)shift) % 3);
    lat_draw_entry = (int)entry;
    st32(ring + 0x30, entry + 4);   /* ((entry + 4 + 2) % 3 = entry) */
    f_710386b0c0_orig(c);
    if (ld32(ring + 0x30) == entry + 4) st32(ring + 0x30, count);
}
