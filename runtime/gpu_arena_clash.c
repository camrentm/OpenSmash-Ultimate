/* Two chips fighting in a ring, as the game's own arena shows it: its layout (online_buddy) has an animation of 150 frames for that,
 * anim_fight_loop_00. The chips run at each other, press together in sparks, burst apart and rest. The game has it once, for its one
 * ring. Here its curves and its sparks are read out of the player's data.arc (arena_arc_file, on that thread), and the sparks are drawn
 * once, a small picture for each frame, for ovl_glow to lay into every ring that fights. Nothing of the game is in here. */
#include <math.h>
#include <stdio.h>
#include <stdlib.h>
#include <string.h>

#include "gpu_arena_layout.h"
#include "gpu_arena_board.h"

/* The next section of a layout or an animation: *at goes from one to the next. */
static int section(Part b, u64 *at, u32 *left, Part *s) {
    if (!*at) { *at = r16(b, 6); *left = r16(b, 16); }
    if (!*left || *at + 8 > b.n) return 0;
    u32 size = r32(b, *at + 4);
    if (size < 8 || size > b.n - *at) return 0;
    *s = (Part){ b.p + *at, size };
    *at += size; --*left;
    return 1;
}
/* What a curve of the animation has at frame f; `rest` when it has none. what: 0, 1 place, 5 turn, 6, 7 scale, 8, 9 size (FLPA); 16 strength (FLVC);
 * 0..4 a texture's place, turn and scale (FLTS, of texture `of`). */
static float curve(Part anim, const char *pane, const char *tag, u32 of, u32 what, float f, float rest) {
    u64 at = 0;
    u32 left = 0;
    Part s;
    while (section(anim, &at, &left, &s)) {
        if (!tagged(s, 0, "pai1")) continue;
        u32 n = r16(s, 14);
        for (u32 i = 0; i < n; i++) {
            u64 e = r32(s, r32(s, 16) + 4 * i);
            if (!named(s, e, pane)) continue;
            for (u32 j = 0; j < (e + 28 < s.n ? s.p[e + 28] : 0); j++) {
                u64 q = e + r32(s, e + 32 + 4 * j);
                if (!tagged(s, q, tag)) continue;
                for (u32 k = 0; k < (r32(s, q + 4) & 255); k++) {
                    u64 z = q + r32(s, q + 8 + 4 * k);
                    if ((r32(s, z) & 0xFFFF) != (of | what << 8)) continue;
                    u32 smooth = (r32(s, z) >> 16 & 255) == 2, keys = r16(s, z + 4), step = smooth ? 12 : 8, a = 0;
                    u64 key = z + r32(s, z + 8);
                    if (!keys || key + (u64)keys * step > s.n) return rest;
                    while (a + 1 < keys && rf(s, key + (u64)(a + 1) * step) <= f) a++;
                    u64 ka = key + (u64)a * step, kb = ka + step;
                    float fa = rf(s, ka), va = smooth ? rf(s, ka + 4) : (float)r16(s, ka + 4);
                    if (!smooth || a + 1 == keys || f <= fa) return va;
                    float h = rf(s, kb) - fa, t = (f - fa) / h, vb = rf(s, kb + 4);
                    return va * (2 * t * t * t - 3 * t * t + 1) + vb * (3 * t * t - 2 * t * t * t) + h * (rf(s, ka + 8) * (t * t * t - 2 * t * t + t) + rf(s, kb + 8) * (t * t * t - t * t));
                }
            }
        }
    }
    return rest;
}

/* A picture out of the archive's .bntx, halved until it is no wider than it needs to be. */
typedef struct { char name[40]; int w, h, full[2]; float *px; } Tex;   /* (0..1; a picture without an alpha has its brightest colour there: it is light) */
static const char *tex_read(Part b, Tex *t) {
    int w, h, across, one;
    u8 *px;
    const char *wrong = pic_read(b, t->name, &w, &h, &across, &one, &px);
    if (wrong) return wrong;
    int by = w > 500 ? 2 : 1;
    t->w = w / by; t->h = h / by; t->full[0] = w; t->full[1] = h;
    if (!(t->px = malloc((size_t)t->w * t->h * 4 * sizeof *t->px))) wrong = "no memory for it";
    for (int y = 0; !wrong && y < t->h; y++)
        for (int x = 0; x < t->w; x++) {
            float sum[3] = { 0 }, *to = t->px + ((size_t)y * t->w + x) * 4;
            for (int s = 0; s < by * by; s++) {
                const u8 *p = px + ((size_t)(y * by + s / by) * across + x * by + s % by) * 4;
                for (int k = 0; k < 3; k++) sum[k] += (float)p[k] / (255.f * (float)(by * by));
            }
            if (one) { to[0] = to[1] = to[2] = 1; to[3] = sum[0]; }
            else { memcpy(to, sum, sizeof sum); to[3] = fmaxf(sum[0], fmaxf(sum[1], sum[2])); }
        }
    free(px);
    return wrong;
}
static float mirrored(float u) { u = fabsf(fmodf(u, 2)); return u > 1 ? 2 - u : u; }
static void tex_at(const Tex *t, float u, float v, int mirror, float out[4]) {
    if (mirror) { u = mirrored(u); v = mirrored(v); }
    float x = fmaxf(0, fminf(u * (float)t->w - 0.5f, (float)t->w - 1.001f)), y = fmaxf(0, fminf(v * (float)t->h - 0.5f, (float)t->h - 1.001f));
    int i = (int)x, j = (int)y, i1 = i + 1 < t->w ? i + 1 : i, j1 = j + 1 < t->h ? j + 1 : j;
    float fx = x - (float)i, fy = y - (float)j;
    const float *a = t->px + ((size_t)j * t->w + i) * 4, *b = t->px + ((size_t)j * t->w + i1) * 4, *c = t->px + ((size_t)j1 * t->w + i) * 4, *d = t->px + ((size_t)j1 * t->w + i1) * 4;
    for (int k = 0; k < 4; k++) out[k] = (a[k] * (1 - fx) + b[k] * fx) * (1 - fy) + (c[k] * (1 - fx) + d[k] * fx) * fy;
}

/* The pictures of the effect, in the order the layout has them, and the panes each hangs from. */
static const struct { const char *name; const char *over[4]; } SPARK[] = {
    { "eff_type3_blur_sub_00", { "type3_sub", "clash_type3" } }, { "eff_type3_spark_sub_00", { "type3_sub", "clash_type3" } }, { "eff_type3_spark_sub_01", { "type3_sub", "clash_type3" } },
    { "eff_battle_spark2_00", { "battle_spark", "clash_type3" } }, { "eff_type3_spark_00", { "type3_add", "clash_type3" } }, { "eff_type3_spark_01", { "type3_add", "clash_type3" } },
    { "eff_type3_spark_02", { "type3_spark_ctrl", "type3_add", "clash_type3" } }, { "eff_type0_burst", { "type0_com", "clash_type3" } } };
typedef struct {   /* a pane of the layout */
    float place[2], turn, scale[2], size[2], strength;
    int pic, texs, less;   /* (less: it takes light away) */
    float black[4], white[4], v1, move[2][5];   /* (v1: how far down its picture goes; move: each texture's place, turn and scale) */
    int tex[2], mirror[2];
    int own[2]; float shown[2][4];        /* (own: that texture lies on it in its own size, times shown[2, 3], from shown[0, 1], and is not drawn out to it) */
    int stages; u32 stage[4][3]; float fixed[7][4];   /* (how the textures are mixed, as the 3DS did it: colour, alpha, which fixed colours) */
} Pane;
static int pane_read(Part lyt, const char *name, Pane *p, Tex *tex, int texs) {
    u64 at = 0, list = 0;
    u32 left = 0;
    Part s, mat = { NULL, 0 }, tx = { NULL, 0 };
    memset(p, 0, sizeof *p);
    while (section(lyt, &at, &left, &s)) {
        if (tagged(s, 0, "txl1")) tx = s;
        if (tagged(s, 0, "mat1")) mat = s;
        p->pic = tagged(s, 0, "pic1");
        if ((!p->pic && !tagged(s, 0, "pan1")) || !named(s, 12, name)) continue;
        p->strength = (float)s.p[10] / 255; p->turn = rf(s, 44 + 20);
        for (int k = 0; k < 2; k++) { p->place[k] = rf(s, 44 + 4 * (u64)k); p->scale[k] = rf(s, 44 + 24 + 4 * (u64)k); p->size[k] = rf(s, 44 + 32 + 4 * (u64)k); }
        if (!p->pic) return 1;
        p->v1 = rf(s, 104 + 20);
        list = r32(mat, 12 + 4 * (u64)r16(s, 100));
        if (list + 44 > mat.n) return 0;
        u32 flags = r32(mat, list + 28), n = flags & 3, moves = flags >> 2 & 3;
        for (int k = 0; k < 4; k++) { p->black[k] = (float)mat.p[list + 36 + (u64)k] / 255; p->white[k] = (float)mat.p[list + 40 + (u64)k] / 255; }
        p->texs = n < 2 ? (int)n : 2;
        u64 m = list + 44 + 4 * n;
        for (int i = 0; i < p->texs; i++) {
            u32 which = r32(mat, list + 44 + 4 * (u64)i);
            p->tex[i] = -1; p->mirror[i] = (which >> 16 & 3) == 2;
            for (int k = 0; k < texs; k++) if (named(tx, 12 + (u64)r32(tx, 12 + 4 * (u64)(which & 0xFFFF)), tex[k].name)) p->tex[i] = k;
            if (p->tex[i] < 0) return 0;
            for (u32 k = 0; k < 5; k++) p->move[i][k] = rf(mat, m + 20 * (u64)i + 4 * k);
        }
        u64 gen = m + 20 * moves, blend = gen + 16 * (flags >> 4 & 3) + 4 * (flags >> 6 & 7), fixed = blend + 8, stage = fixed + 24, own = blend + 4;
        p->less = blend < mat.n && mat.p[blend] == 3;
        if (flags >> 19 & 1) {
            p->stages = (int)(flags >> 6 & 7);
            if (p->stages > 4 || stage + 16 * (u64)p->stages > mat.n) return 0;
            for (int k = 0; k < 4; k++) { p->fixed[0][k] = p->black[k]; p->fixed[1][k] = p->white[k]; for (int i = 0; i < 5; i++) p->fixed[2 + i][k] = (float)mat.p[fixed + 4 * (u64)i + (u64)k] / 255; }
            for (int i = 0; i < p->stages; i++) for (int k = 0; k < 3; k++) p->stage[i][k] = r32(mat, stage + 16 * (u64)i + 4 * (u64)k);
            own = stage + 16 * (u64)p->stages;
        }
        for (int i = 0; i < p->texs && i < (int)(flags >> 4 & 3); i++) {
            if ((r32(mat, gen + 16 * (u64)i) >> 8 & 255) != 4) continue;
            p->own[i] = 1;
            for (int k = 0; k < 4; k++) p->shown[i][k] = rf(mat, own + 4 * (u64)k);
            if (p->shown[i][2] <= 0 || p->shown[i][3] <= 0) return 0;
            own += 20;
        }
        return 1;
    }
    return 0;
}

typedef struct { float a, b, c, d, x, y; } Place;   /* (x' = ax + by + x, y' = cx + dy + y) */
static Place place(Place o, float x, float y, float turn, float sx, float sy) {
    float c = cosf(turn * 0.01745329252f), s = sinf(turn * 0.01745329252f);
    return (Place){ (o.a * c + o.b * s) * sx, (o.b * c - o.a * s) * sy, (o.c * c + o.d * s) * sx, (o.d * c - o.c * s) * sy, o.a * x + o.b * y + o.x, o.c * x + o.d * y + o.y };
}
static Place pane_place(Part anim, const char *name, const Pane *p, float f, Place on, float *strength) {
    *strength *= curve(anim, name, "FLVC", 0, 16, f, p->strength * 255) / 255;
    return place(on, curve(anim, name, "FLPA", 0, 0, f, p->place[0]), curve(anim, name, "FLPA", 0, 1, f, p->place[1]), curve(anim, name, "FLPA", 0, 5, f, p->turn),
                 curve(anim, name, "FLPA", 0, 6, f, p->scale[0]), curve(anim, name, "FLPA", 0, 7, f, p->scale[1]));
}
/* The textures' colours t (0..1) mixed as the pane says; light[3] is how much of it there is. */
static void mixed(const Pane *p, float t[2][4], float strength, float out[4]) {
    static const float none[4];
    float was[4] = { 0 }, kept[4] = { 0 };
    for (int s = 0; s < p->stages; s++) {
        float next[4];
        for (int alpha = 0; alpha < 2; alpha++) {
            u32 w = p->stage[s][alpha], how = w >> 24 & 15, fix = p->stage[s][2] >> 4 * alpha & 15;
            for (int e = alpha ? 3 : 0; e < (alpha ? 4 : 3); e++) {
                float v[3];
                for (int j = 0; j < 3; j++) {
                    u32 from = w >> 4 * j & 15, part = w >> (12 + 4 * j) & 15;
                    float first[4] = { 1, 1, 1, strength };
                    const float *c = from == 3 ? t[0] : from == 4 ? t[1] : from == 13 ? kept : from == 14 ? p->fixed[fix < 7 ? fix : 2] : from == 15 ? was : first;
                    if (from == 5) c = none;   /* (a third texture: the game's empty one) */
                    v[j] = alpha ? c[part < 2 ? 3 : (part - 2) / 2 % 3] : part < 2 ? c[e] : part < 4 ? c[3] : c[(part - 4) / 2 % 3];
                    if (part & 1) v[j] = 1 - v[j];
                }
                float r = how == 1 ? v[0] * v[1] : how == 2 ? v[0] + v[1] : how == 3 ? v[0] + v[1] - 0.5f : how == 4 ? v[0] * v[2] + v[1] * (1 - v[2]) : how == 5 ? v[0] - v[1] : how == 8 || how == 9 ? v[0] * v[1] + v[2] : v[0];
                next[e] = fmaxf(0, fminf(1, r * (float)(1 << (w >> 28 & 3))));
            }
        }
        if (p->stage[s][0] >> 30 & 1) memcpy(kept, was, sizeof kept);   /* (what came in, not what goes out) */
        memcpy(was, next, sizeof was);
    }
    memcpy(out, was, sizeof was);
}
/* One picture of the effect at frame f, into less and more (3 floats a pixel, added up), `u` pixels a unit. */
static void spark_draw(Part anim, int k, const Pane *p, const Pane over[4], const Tex *tex, float f, float u, int w, int h, float *less, float *more) {
    float strength = 1, size[2], move[2][5];
    Place at = { 1, 0, 0, 1, 0, 0 };
    int n = 0;
    while (n < 4 && SPARK[k].over[n]) n++;
    while (n--) at = pane_place(anim, SPARK[k].over[n], &over[n], f, at, &strength);
    at = pane_place(anim, SPARK[k].name, p, f, at, &strength);
    float det = at.a * at.d - at.b * at.c;
    if (strength <= 0.002f || fabsf(det) < 1e-6f) return;
    for (u32 i = 0; i < 2; i++) size[i] = curve(anim, SPARK[k].name, "FLPA", 0, 8 + i, f, p->size[i]);
    for (int i = 0; i < p->texs; i++) for (u32 m = 0; m < 5; m++) move[i][m] = curve(anim, SPARK[k].name, "FLTS", (u32)i, m, f, p->move[i][m]);
    enum { FINE = 3 };
    for (int y = 0; y < h; y++)
        for (int x = 0; x < w; x++) {
            float sum[3] = { 0 };
            for (int s = 0; s < FINE * FINE; s++) {
                float px = ((float)x + ((float)(s % FINE) + 0.5f) / FINE - (float)w / 2) / u - at.x, py = ((float)h / 2 - (float)y - ((float)(s / FINE) + 0.5f) / FINE) / u - at.y;
                float lx = (at.d * px - at.b * py) / det, ly = (at.a * py - at.c * px) / det, tu = lx / size[0] + 0.5f, tv = 0.5f - ly / size[1], col[4] = { 1, 1, 1, 1 }, got[2][4] = { { 0 } };
                if (tu < 0 || tu > 1 || tv < 0 || tv > 1) continue;
                for (int i = 0; i < p->texs; i++) {
                    const float *m = move[i];
                    float c = cosf(m[2] * 0.01745329252f), sn = sinf(m[2] * 0.01745329252f), a = tu - 0.5f, b = tv * p->v1 - 0.5f, *t = got[i];
                    const Tex *of = &tex[p->tex[i]];
                    if (p->own[i]) { a = (lx - p->shown[i][0]) / ((float)of->full[0] * p->shown[i][2]); b = -(ly - p->shown[i][1]) / ((float)of->full[1] * p->shown[i][3]); }
                    tex_at(of, m[3] * (c * a - sn * b) + 0.5f + m[0], m[4] * (sn * a + c * b) + 0.5f + m[1], p->mirror[i], t);
                    for (int e = 0; e < 4; e++) col[e] *= t[e];
                }
                if (p->stages) mixed(p, got, strength, col);
                else { for (int e = 0; e < 4; e++) col[e] = p->black[e] + col[e] * (p->white[e] - p->black[e]); col[3] *= strength; }
                for (int e = 0; e < 3; e++) sum[e] += col[e] * fmaxf(0, fminf(1, col[3])) / (FINE * FINE);
            }
            float *to = (p->less ? less : more) + ((size_t)y * w + x) * 3;
            for (int e = 0; e < 3; e++) to[e] += sum[e];
        }
}

static u8 *sheet;
static float run_in[ARENA_CLASH_LOOP + 1];
static volatile int there;
/* (arena_arc_file's thread) The layout's archive: NULL, or what is wrong with it. */
const char *arena_clash_read(const unsigned char *data, unsigned long long size) {
    Part arc = { data, size }, lyt = sarc_part(arc, "blyt/online_buddy.bflyt"), anim = sarc_part(arc, "anim/online_buddy_anim_fight_loop_00.bflan"), pics = sarc_part(arc, "timg/__Combined.bntx");
    Tex tex[] = { { "online_buddy_eff_battle_00^s" }, { "online_buddy_eff_blur_00^s" }, { "online_buddy_eff_burst0_01^s" }, { "online_buddy_eff_burst2_00^s" }, { "prize_popup_radiant_00^u" }, { "prize_popup_radiant_01^u" } };
    enum { TEXS = sizeof tex / sizeof *tex, SPARKS = sizeof SPARK / sizeof *SPARK, W = ARENA_CLASH_W, H = ARENA_CLASH_H };
    static Pane pane[SPARKS], over[SPARKS][4];
    const char *wrong = there ? NULL : !lyt.p || !anim.p || !pics.p ? "the arena's layout is another one" : NULL;
    if (there) return NULL;
    for (int i = 0; i < TEXS && !wrong; i++) wrong = tex_read(pics, &tex[i]);
    for (int k = 0; k < SPARKS && !wrong; k++) {
        if (!pane_read(lyt, SPARK[k].name, &pane[k], tex, TEXS)) wrong = "a part of the effect is missing";
        for (int n = 0; n < 4 && SPARK[k].over[n] && !wrong; n++) if (!pane_read(lyt, SPARK[k].over[n], &over[k][n], tex, TEXS)) wrong = "a part of the effect is missing";
    }
    float *less = malloc(sizeof(float) * 6 * W * H), *more = less ? less + 3 * W * H : NULL;
    if (!wrong && (!less || (!sheet && !(sheet = calloc((size_t)ARENA_CLASH_SHEET_W * ARENA_CLASH_SHEET_H, 4))))) wrong = "no memory for it";
    if (!wrong) {
        float out = curve(anim, "pos_fight_01", "FLPA", 0, 0, 0, 0);
        for (int f = 0; f <= ARENA_CLASH_LOOP; f++) run_in[f] = out - curve(anim, "pos_fight_01", "FLPA", 0, 0, (float)f, out);
        if (out < 100 || run_in[ARENA_CLASH_FROM + 20] < 10 || run_in[0] != 0) wrong = "its chips go another way";
    }
    for (int f = 0; f < ARENA_CLASH_FRAMES && !wrong; f++) {
        memset(less, 0, sizeof(float) * 6 * W * H);
        for (int k = 0; k < SPARKS; k++) spark_draw(anim, k, &pane[k], over[k], tex, (float)(ARENA_CLASH_FROM + f), ARENA_CLASH_SCALE, W, H, less, more);
        for (int y = 0; y < H; y++)
            for (int x = 0; x < W; x++) {
                const float *l = less + (y * W + x) * 3, *m = more + (y * W + x) * 3;
                u8 *to = sheet + ((size_t)(f / ARENA_CLASH_ACROSS * H + y) * ARENA_CLASH_SHEET_W + f % ARENA_CLASH_ACROSS * W + x) * 4;
                /* (it goes out before its picture's edge, where the burst is wider than a ring) */
                float edge = fminf(1, fminf(fminf((float)x, (float)(W - 1 - x)), fminf((float)y, (float)(H - 1 - y))) / 8);
                for (int e = 0; e < 3; e++) to[e] = (u8)(255 * edge * fminf(1, m[e]) + 0.5f);
                to[3] = (u8)(255 * edge * fminf(1, (l[0] + l[1] + l[2]) / 3) + 0.5f);
            }
    }
    free(less);
    for (int i = 0; i < TEXS; i++) free(tex[i].px);
    if (!wrong) __atomic_store_n(&there, 1, __ATOMIC_RELEASE);
    return wrong;
}
const unsigned char *arena_clash_sheet(void) { return __atomic_load_n(&there, __ATOMIC_ACQUIRE) ? sheet : NULL; }
float arena_clash_run(float frame) {
    if (!__atomic_load_n(&there, __ATOMIC_ACQUIRE) || frame <= 0 || frame >= ARENA_CLASH_LOOP) return 0;
    int f = (int)frame;
    return run_in[f] + (run_in[f + 1] - run_in[f]) * (frame - (float)f);
}
