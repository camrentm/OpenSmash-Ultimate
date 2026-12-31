/* The arena's layout out of the player's own data.arc (its room, its small pictures and its animation of a fight: gpu_arena_room.c, gpu_arena_clash.c), read on
 * a thread of its own when it is first wanted and kept in memory alone. What can't be read is left out, with a line in the log. */
#include <math.h>
#include <stdio.h>
#include <stdlib.h>
#include <string.h>

#include "host.h"
#include "gpu_arena_board.h"

#ifndef _WIN32
void arena_clash_want(void) {}
#else
#include "zstd_read.h"

int rom_arc_read(u64 at, void *buf, u64 size);   /* (hle_fs.c) data.arc's bytes, 0 when they can't be read */

#define ARC_LOW40 0xFFFFFFFFFFull
/* data.arc's file table (tools/arc.py Arc): where each of its lists begins, and how many entries it has */
typedef struct { u64 at, n; u32 size; } ArcList;
typedef struct {
    u8 *t; u64 size, files;            /* the table; where the files' data begins in data.arc */
    u64 buckets_at; u32 buckets;
    ArcList hashes, paths, indices, infos, to_datas, folders, datas;
} ArcTable;

static const u8 *arc_entry(const ArcTable *a, const ArcList *l, u64 i) {
    return i < l->n && l->at + (i + 1) * l->size <= a->size ? a->t + l->at + i * l->size : NULL;
}
static u32 arc_u32(const u8 *p) { u32 v; memcpy(&v, p, 4); return v; }
static u64 arc_u64(const u8 *p) { u64 v; memcpy(&v, p, 8); return v; }

/* size bytes of data.arc, unpacked from `stored` when packed; to free */
static u8 *arc_bytes(u64 at, u64 stored, u64 size, int packed) {
    if (!stored || !size || stored > 256u << 20 || size > 256u << 20 || (!packed && stored != size)) return NULL;
    u8 *in = malloc(stored + 8), *out = in;
    if (!in) return NULL;
    memset(in + stored, 0, 8);
    int ok = rom_arc_read(at, in, stored);
    if (ok && packed) {
        out = malloc(size);
        ok = out && zstd_read(in, stored, out, size);
        free(in);
    }
    if (ok) return out;
    free(out);
    return NULL;
}

static const char *arc_open(ArcTable *a) {   /* NULL, or what is wrong */
    u64 h[7];
    u32 z[4], c[11], x[8], q[4];
    if (!rom_arc_read(0, h, sizeof h) || h[0] != 0xABCDEF9876543210ull) return "there is no data.arc";
    if (!rom_arc_read(h[4], z, sizeof z) || z[0] != 0x10) return "its file table is not 13.0.5's";
    a->files = h[2]; a->size = z[1];
    if (a->size < 0x100 || !(a->t = arc_bytes(h[4] + z[0], z[2], z[1], 1))) return "its file table can't be unpacked";
    memcpy(c, a->t, sizeof c);
    memcpy(x, a->t + 56, sizeof x);   /* (x[0]: the regions' number is its first byte) */
    u64 o = 0x58 + (u64)(x[0] & 0xFF) * 12;
    if (o + 16 > a->size) return "its file table is too short";
    memcpy(q, a->t + o, sizeof q);
    o += 16 + (u64)q[0] * 12 + (u64)q[1] * 20 + (u64)q[2] * 4 + (u64)q[3] * 16;
    if (o + 8 > a->size) return "its file table is too short";
    u32 groups = arc_u32(a->t + o);
    a->buckets = arc_u32(a->t + o + 4); a->buckets_at = o + 8;
    o = a->buckets_at + (u64)a->buckets * 8;
    if (!a->buckets || o > a->size) return "its file table is too short";
    ArcList skip, *const list[] = {&a->hashes, &a->paths, &a->indices, &skip, &skip, &a->folders, &skip, &a->infos, &a->to_datas, &a->datas};
    const u64 n[] = {groups, c[1], c[2], c[3], c[3], (u64)c[4] + c[9] + x[2], c[5], (u64)c[6] + c[10] + x[5],
                     (u64)c[7] + c[10] + x[6], (u64)c[8] + c[10] + x[7]};
    static const u32 SIZE[] = {8, 32, 8, 8, 0x34, 0x1C, 8, 16, 12, 16};
    for (int i = 0; i < 10; i++) { *list[i] = (ArcList){o, n[i], SIZE[i]}; o += n[i] * SIZE[i]; }
    return o > a->size ? "its file table is too short" : NULL;
}

static u8 *arc_hashed(const ArcTable *a, u64 h, u64 *size) {   /* the file whose path has this hash, to free; NULL: not there */
    u64 b = a->buckets_at + (h % a->buckets) * 8;
    const u8 *e = NULL;
    for (u32 i = arc_u32(a->t + b), left = arc_u32(a->t + b + 4); left; i++, left--) {
        if (!(e = arc_entry(a, &a->hashes, i))) return NULL;
        if ((arc_u64(e) & ARC_LOW40) == h) break;
        e = NULL;
    }
    if (!e || !(e = arc_entry(a, &a->paths, arc_u64(e) >> 40)) || !(e = arc_entry(a, &a->indices, arc_u64(e) >> 40))
        || !(e = arc_entry(a, &a->infos, arc_u32(e + 4)))) return NULL;
    u32 to = arc_u32(e + 8), flags = arc_u32(e + 12);
    if (!(e = arc_entry(a, &a->to_datas, flags & 0x8000 ? (u64)to + 1 : to))) return NULL;   /* (one a region: the first) */
    const u8 *folder = arc_entry(a, &a->folders, arc_u32(e)), *d = arc_entry(a, &a->datas, arc_u32(e + 4));
    if (!folder || !d) return NULL;
    *size = arc_u32(d + 8);
    return arc_bytes(a->files + arc_u64(folder) + (u64)arc_u32(d) * 4, arc_u32(d + 4), *size, arc_u32(d + 12) & 3);
}

enum { CLASH_NONE, CLASH_WANTED, CLASH_THERE, CLASH_NOT };
static volatile LONG clash_is, reading;
static DWORD WINAPI layout_read(LPVOID unused) {
    static ArcTable a;
    (void)unused;
    SetThreadPriority(GetCurrentThread(), THREAD_PRIORITY_BELOW_NORMAL);
    const char *none = arc_open(&a);
    u64 n = 0, was = GetTickCount64();
    u8 *b = none ? NULL : arc_hashed(&a, ARENA_LAYOUT, &n);
    const char *wrong = none ? none : b ? arena_room_read(b, n) : "no such layout";
    if (wrong) fprintf(stderr, "[arena] the room with several rings: %s: the game's own instead\n", wrong);
    else fprintf(stderr, "[arena] the room with several rings: made in %llu ms\n", GetTickCount64() - was);
    was = GetTickCount64();
    wrong = none ? none : b ? arena_clash_read(b, n) : "no such layout";
    free(b);
    if (wrong) fprintf(stderr, "[arena] the fight's animation: %s\n", wrong);
    else fprintf(stderr, "[arena] the fight's animation: read in %llu ms\n", GetTickCount64() - was);
    free(a.t);
    a.t = NULL;
    InterlockedExchange(&clash_is, wrong ? CLASH_NOT : CLASH_THERE);
    InterlockedExchange(&reading, 0);
    return 0;
}
void arena_clash_want(void) {
    if (clash_is == CLASH_NONE) InterlockedExchange(&clash_is, CLASH_WANTED);
    if (clash_is != CLASH_WANTED || InterlockedExchange(&reading, 1)) return;
    HANDLE t = CreateThread(NULL, 0, layout_read, NULL, 0, NULL);
    if (t) CloseHandle(t); else InterlockedExchange(&reading, 0);
}
#endif
