/* Reading the arena's own layout.arc (online_buddy) out of the player's data.arc: for gpu_arena_clash.c and gpu_arena_room.c. */
#pragma once
#include <math.h>
#include <stdlib.h>
#include <string.h>
#include "host.h"

int tex_decode_rgba8(int nvn_format, const void *src, int w, int h, uint8_t *dst);   /* (ssbu-recomp/runtime/tex_decode.c) */
size_t tex_bl_size(int wbytes, int hrows, int depth, int bh_log2, int bd_log2);
void tex_bl_to_linear(void *dst, const void *src, int wbytes, int hrows, int depth, int bh_log2, int bd_log2);

typedef struct { const u8 *p; u64 n; } Part;   /* (a file in the archive, or a piece of one) */
static inline u32 r16(Part b, u64 at) { return at < b.n && b.n - at >= 2 ? (u32)b.p[at] | (u32)b.p[at + 1] << 8 : 0; }
static inline u32 r32(Part b, u64 at) { return r16(b, at) | r16(b, at + 2) << 16; }
static inline u64 r64(Part b, u64 at) { return r32(b, at) | (u64)r32(b, at + 4) << 32; }
static inline float rf(Part b, u64 at) { u32 v = r32(b, at); float f; memcpy(&f, &v, 4); return isfinite(f) ? f : 0; }
static inline int named(Part b, u64 at, const char *name) { size_t n = strlen(name) + 1; return at < b.n && n <= b.n - at && !memcmp(b.p + at, name, n); }
static inline int tagged(Part b, u64 at, const char *tag) { return at < b.n && b.n - at >= 4 && !memcmp(b.p + at, tag, 4); }

static inline Part sarc_part(Part a, const char *name) {
    Part none = { NULL, 0 };
    if (!tagged(a, 0, "SARC")) return none;
    u64 list = r16(a, 4), data = r32(a, 12), n = r16(a, list + 6), names = list + 12 + 16 * n + 8;
    for (u64 i = 0; i < n; i++) {
        u64 e = list + 12 + 16 * i, from = r32(a, e + 8), to = r32(a, e + 12);
        if (named(a, names + (u64)(r32(a, e + 4) & 0xFFFFFF) * 4, name)) return data + to <= a.n && from < to ? (Part){ a.p + data + from, to - from } : none;
    }
    return none;
}
/* A picture out of the archive's .bntx, RGBA, *across pixels a row (its blocks are whole). one: it has one channel alone. Free *px. */
static inline const char *pic_read(Part b, const char *name, int *w, int *h, int *across, int *one, u8 **px) {
    *px = NULL;
    for (u64 at = 0; at + 0x78 < b.n; at += 8) {
        if (!tagged(b, at, "BRTI") || !named(b, r64(b, at + 0x60) + 2, name)) continue;
        u32 form = r32(b, at + 0x1C), wide = r32(b, at + 0x24), high = r32(b, at + 0x28), block = r32(b, at + 0x34) & 7;
        *one = form == 0x1D01;
        if ((!*one && form != 0x2001 && form != 0x2006) || !wide || !high || wide > 2048 || high > 2048 || block > 5) return "of another kind";
        int bw = (int)(wide + 3) / 4, bh = (int)(high + 3) / 4, bytes = *one ? 8 : 16;
        u64 data = r64(b, r64(b, at + 0x70));
        if (data > b.n || b.n - data < tex_bl_size(bw * bytes, bh, 1, (int)block, 0)) return "cut short";
        u8 *blocks = malloc((size_t)bw * bh * bytes);
        const char *wrong = "no memory for it";
        *w = (int)wide; *h = (int)high; *across = bw * 4;
        if (blocks && (*px = malloc((size_t)bw * bh * 64))) {
            tex_bl_to_linear(blocks, b.p + data, bw * bytes, bh, 1, (int)block, 0);
            wrong = tex_decode_rgba8(*one ? 0x49 : 0x4D, blocks, bw * 4, bh * 4, *px) ? "not decoded" : NULL;   /* (NVN's BC4, BC7) */
        }
        free(blocks);
        if (wrong) { free(*px); *px = NULL; }
        return wrong;
    }
    return "not there";
}
