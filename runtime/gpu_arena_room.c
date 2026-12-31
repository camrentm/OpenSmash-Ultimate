/* The arena with one big ring for two to four fights at once. The room around it is the game's own picture of it, read from the player's
 * data.arc (gpu_arena_faces.c's thread) with its small ring taken out: a clean spot of the game's floor over and over goes there. The big
 * ring is drawn here, flat shapes and few colours.
 * Nothing of the game is in here: only where its pieces are, in the 1920 x 1080 of its picture. */
#include <stdio.h>
#include <windows.h>
#include "gpu_arena_layout.h"
#include "gpu_arena_board.h"

enum { W = 1920, H = 1080, POST_X = 1181, POST_Y = 125, POST_W = 258, POST_H = 760 };
static u8 *plate;   /* (the room without a ring) */
static ArenaSprite sprite[SPRITES];
static volatile int there;

static u8 *out;      /* being made: W x H RGBA */
static float *mask;
static float clamp1(float v) { return v < 0 ? 0 : v > 1 ? 1 : v; }
static int fold(int v, int lo, int hi) {   /* there and back again between two places: a spot repeated without a seam */
    int n = hi - lo, t = (v - lo) % (2 * n);
    if (t < 0) t += 2 * n;
    return lo + (t < n ? t : 2 * n - t);
}
static void at(const u8 *p, int w, int h, float x, float y, float to[4]) {
    x = fmaxf(0, fminf(x, (float)w - 1.001f)); y = fmaxf(0, fminf(y, (float)h - 1.001f));
    int i = (int)x, j = (int)y;
    float u = x - (float)i, v = y - (float)j;
    const u8 *a = p + ((size_t)j * w + i) * 4, *b = a + (size_t)w * 4;
    for (int k = 0; k < 4; k++) to[k] = ((float)a[k] * (1 - u) + (float)a[k + 4] * u) * (1 - v) + ((float)b[k] * (1 - u) + (float)b[k + 4] * u) * v;
}
static void over(int x, int y, const float *c, float a) {
    u8 *p = out + ((size_t)y * W + x) * 4;
    if (a > 0) for (int k = 0; k < 3; k++) p[k] = (u8)(fmaxf(0, fminf(255, (float)p[k] * (1 - a) + c[k] * a)) + 0.5f);
}
static void outline(const short (*q)[2], int n) {   /* the mask: 1 inside of it */
    memset(mask, 0, sizeof(float) * W * H);
    for (int y = 0; y < H; y++) {
        float cross[16];
        int c = 0;
        for (int i = 0; i < n; i++) {
            const short *a = q[i], *b = q[(i + 1) % n];
            if ((a[1] <= y) != (b[1] <= y)) cross[c++] = (float)a[0] + (float)(y - a[1]) * (float)(b[0] - a[0]) / (float)(b[1] - a[1]);
        }
        for (int i = 0; i < c; i++) for (int k = i + 1; k < c; k++) if (cross[k] < cross[i]) { float t = cross[i]; cross[i] = cross[k]; cross[k] = t; }
        for (int i = 0; i + 1 < c; i += 2) for (int x = (int)fmaxf(0, ceilf(cross[i])); x < W && (float)x <= cross[i + 1]; x++) mask[y * W + x] = 1;
    }
}
static void smear(float *p, int n, int step, int r, float *line) {   /* (a line's mean over 2 r + 1; beyond its ends it goes on as there) */
    float sum = 0;
    for (int i = 0; i < n; i++) line[i] = p[(size_t)i * step];
    for (int i = -r; i <= r; i++) sum += line[i < 0 ? 0 : i >= n ? n - 1 : i];
    for (int i = 0; i < n; i++) {
        p[(size_t)i * step] = sum / (float)(2 * r + 1);
        sum += line[i + r + 1 >= n ? n - 1 : i + r + 1] - line[i - r < 0 ? 0 : i - r];
    }
}
static void soften(int r) {
    static float line[W];
    for (int pass = 0; pass < 3; pass++) {
        for (int y = 0; y < H; y++) smear(mask + (size_t)y * W, W, 1, r, line);
        for (int x = 0; x < W; x++) smear(mask + x, H, W, r, line);
    }
}
#define EACH(x0, y0, x1, y1) for (int y = (y0); y < (y1); y++) for (int x = (x0); x < (x1); x++)

/* The floor without its ring. b: the game's picture, v: with the ring's right side on it, as the game shows it. */
enum { PIT_TOP = 158, PIT_UP = 232 - PIT_TOP, PIT_L0 = 500, PIT_L1 = 318, PIT_LOW = 948, BENCH = 26, SPOT = 150, SPOT_X = 1450, SPOT_Y = 738 };
static float pit_left(float y) { return PIT_L0 + (float)(PIT_L1 - PIT_L0) * (y - PIT_TOP) / (PIT_LOW - PIT_TOP); }
static float pit_right(float y) { return 1475 + (y - 232) * 0.328f; }
static int floor_make(const u8 *b, const u8 *v) {
    static const short BACK[][2] = { { 470, 112 }, { 1320, 112 }, { 1320, 236 }, { 470, 236 } }, LEFT[][2] = { { -60, 190 }, { 560, 190 }, { 420, 846 }, { -60, 846 } },
        PIT[][2] = { { PIT_L0, PIT_TOP }, { 1446, PIT_TOP }, { 1470, 232 }, { 1700, PIT_LOW }, { PIT_L1, PIT_LOW } },
        STANDS[][2] = { { 222, 232 }, { 306, 246 }, { 312, 276 }, { 345, 262 }, { 424, 276 }, { 430, 302 }, { 466, 304 }, { 474, 356 }, { 392, 640 }, { 343, 832 }, { 45, 832 }, { 0, 756 }, { 0, 735 } };
    enum { CELL = 2 * SPOT };
    float c[4], *cell = malloc(sizeof(float) * CELL * CELL * 3), *low = malloc(sizeof(float) * CELL * CELL * 3), mean[3] = { 0 };
    if (!cell || !low) { free(cell); free(low); return 0; }
    memcpy(out, b, (size_t)W * H * 4);
    /* floor over the ring's back, from right above it, and over where the benches were, from the off side */
    outline(BACK, 4); soften(5);
    EACH(440, 80, 1350, 270) { at(v, W, H, (float)x, (float)(y - 108), c); over(x, y, c, mask[y * W + x]); }
    outline(LEFT, 4); soften(16);
    EACH(0, 140, 620, 900) { at(v, W, H, (float)fold(1919 - x, 1580, 1915), (float)fold(y, 100, 425), c); over(x, y, c, mask[y * W + x]); }
    /* the sunken floor, its left side further out and its back further up: a clean spot of it, its large lights evened out (or they would repeat, too) */
    EACH(0, 0, CELL, CELL) for (int k = 0; k < 3; k++) {
        cell[(y * CELL + x) * 3 + k] = b[((size_t)fold(SPOT_Y + y, SPOT_Y, SPOT_Y + SPOT) * W + fold(SPOT_X + x, SPOT_X, SPOT_X + SPOT)) * 4 + k];
        mean[k] += cell[(y * CELL + x) * 3 + k] / (CELL * CELL);
    }
    memcpy(low, cell, sizeof(float) * CELL * CELL * 3);
    for (int pass = 0; pass < 3; pass++) for (int way = 0; way < 2; way++) for (int l = 0; l < CELL; l++) for (int k = 0; k < 3; k++) {   /* (round and round: the cell's ends meet) */
        static float line[CELL];
        enum { R = 26 };
        float sum = 0;
        for (int i = 0; i < CELL; i++) line[i] = low[(way ? i * CELL + l : l * CELL + i) * 3 + k];
        for (int i = -R; i <= R; i++) sum += line[(i + CELL) % CELL];
        for (int i = 0; i < CELL; i++) { low[(way ? i * CELL + l : l * CELL + i) * 3 + k] = sum / (2 * R + 1); sum += line[(i + R + 1) % CELL] - line[(i - R + CELL) % CELL]; }
    }
    outline(PIT, 5); soften(3);
    EACH(280, 110, 1600, 970) {
        int walk = y > 368 && y < 708;   /* (the walkway is there: it goes on up to the ring) */
        const float *s = cell + (((y - SPOT_Y) % CELL + CELL) % CELL * CELL + ((x - SPOT_X) % CELL + CELL) % CELL) * 3, *f = low + (s - cell);
        float light = fmaxf(0.7f, fminf(1.05f, 0.72f + 0.32f * (float)(y - PIT_TOP) / 820));
        for (int k = 0; k < 3; k++) c[k] = s[k] - f[k] + mean[k] * light;
        float ours = fmaxf(clamp1((float)(1560 - x) / 120), clamp1((float)(300 - y) / 40));   /* (into the game's own on the right; behind the old back edge there is none) */
        if (y > 330 && y <= 368) ours = fminf(ours, fmaxf(clamp1((float)(1352 - x) / 6), clamp1((float)(366 - y) / 34)));
        over(x, y, c, mask[y * W + x] * (walk ? clamp1((float)(1352 - x) / 6) : ours));
    }
    free(cell); free(low);
    /* its edges: the game's own edge, moved */
    EACH(PIT_L0 - 3, PIT_TOP - 3, 1450, PIT_TOP + 16) { at(b, W, H, (float)fold(x, 1300, 1440), (float)(y - PIT_TOP + 232), c); over(x, y, c, 1); }
    EACH(300, PIT_TOP - 5, 420, PIT_LOW - 2) {
        float d = (float)x - pit_left((float)y), from = (float)fold(y, 660, 925);
        if (d > -6 && d < 12) { at(b, W, H, pit_right(from) - d, from, c); over(x, y, c, 1); }
    }
    EACH(1400, PIT_TOP - 2, 1530, 369) {   /* (on the right further up it is the one from below; from the old back edge on its own) */
        float d = (float)x - pit_right((float)y);
        int up = y < 236 ? PIT_UP + 4 : 0;
        if (d > -14 && d < (up ? 0 : 5)) { at(b, W, H, (float)x + 0.328f * (float)up, (float)(y + up), c); over(x, y, c, clamp1((d + 14) / 4)); }
    }
    /* the benches (a post's top lay over one: that bit of it from further up) */
    outline(STANDS, 13); soften(1);
    EACH(0, 220, 480 - BENCH, 845) {
        float other[4], post = clamp1((float)(x + BENCH - 335) / 6) * clamp1((float)(y - 669) / 6) * clamp1((float)(809 - y) / 6);
        at(b, W, H, (float)(x + BENCH), (float)y, c);
        if (post > 0) { at(b, W, H, (float)(x + BENCH) + 47.3f, (float)(y - 170), other); for (int k = 0; k < 3; k++) c[k] += (other[k] - c[k]) * post; }
        over(x, y, c, mask[y * W + x + BENCH]);
    }
    return 1;
}
static int plate_make(const u8 *b, const u8 *post) {
    u8 *v = malloc((size_t)W * H * 4);
    if (!plate) plate = malloc((size_t)W * H * 4);
    mask = malloc(sizeof(float) * W * H);
    int ok = v && plate && mask;
    if (ok) {
        memcpy(v, b, (size_t)W * H * 4);
        out = v;
        EACH(0, 0, POST_W, POST_H) { const u8 *p = post + ((size_t)y * POST_W + x) * 4; float c[3] = { p[0], p[1], p[2] }; over(POST_X + x, POST_Y + y, c, (float)p[3] / 255); }
        out = plate;
        ok = floor_make(b, v);
    }
    free(v); free(mask);
    mask = NULL; out = NULL;
    return ok;
}
/* ---- flat shapes, their edges smooth: in the screen's 1920 x 1080 ---------------------------------- */
typedef struct { float x, y; } Pt;
#define RGB3(r, g, b) ((u32)(r) << 16 | (u32)(g) << 8 | (u32)(b))
#define SHAPE(a, b, s, ...) do { const Pt p_[] = { __VA_ARGS__ }; shape(p_, (int)(sizeof p_ / sizeof *p_), a, b, s); } while (0)
static void shape(const Pt *p, int n, u32 top, u32 low, float much) {   /* (from one colour above to the other below) */
    enum { FINE = 5 };
    float y0 = 1e9f, y1 = -1e9f, cov[W + 2];
    for (int i = 0; i < n; i++) { y0 = fminf(y0, p[i].y); y1 = fmaxf(y1, p[i].y); }
    for (int y = (int)fmaxf(0, floorf(y0)); y < H && (float)y < y1; y++) {
        int lo = W, hi = -1;
        memset(cov, 0, sizeof cov);
        for (int f = 0; f < FINE; f++) {
            float at_ = (float)y + ((float)f + 0.5f) / FINE, cross[64];
            int c = 0;
            for (int i = 0; i < n && c < 64; i++) { Pt a = p[i], b = p[(i + 1) % n]; if ((a.y <= at_) != (b.y <= at_)) cross[c++] = a.x + (at_ - a.y) * (b.x - a.x) / (b.y - a.y); }
            for (int i = 0; i < c; i++) for (int k = i + 1; k < c; k++) if (cross[k] < cross[i]) { float t = cross[i]; cross[i] = cross[k]; cross[k] = t; }
            for (int i = 0; i + 1 < c; i += 2) {
                float l = fmaxf(0, cross[i]), r = fminf(W, cross[i + 1]);
                if (r <= l) continue;
                int a = (int)l, b = (int)r;
                if (a < lo) lo = a;
                if (b > hi) hi = b;
                if (a == b) { cov[a] += r - l; continue; }
                cov[a] += (float)(a + 1) - l;
                for (int x = a + 1; x < b; x++) cov[x] += 1;
                cov[b] += r - (float)b;
            }
        }
        float t = clamp1(((float)y + 0.5f - y0) / fmaxf(1, y1 - y0)), c[3];
        for (int k = 0; k < 3; k++) c[k] = (float)(top >> (16 - 8 * k) & 255) * (1 - t) + (float)(low >> (16 - 8 * k) & 255) * t;
        for (int x = lo; x <= hi && x < W; x++) over(x, y, c, much * cov[x] / FINE);
    }
}
static void stroke(float x0, float y0, float x1, float y1, float w, u32 c) {
    float dx = x1 - x0, dy = y1 - y0, l = sqrtf(dx * dx + dy * dy), a = -dy / l * w / 2, b = dx / l * w / 2;
    SHAPE(c, c, 1, { x0 + a, y0 + b }, { x1 + a, y1 + b }, { x1 - a, y1 - b }, { x0 - a, y0 - b });
}
static void disc(float x, float y, float rx, float ry, u32 c) {
    Pt p[48];
    for (int i = 0; i < 48; i++) p[i] = (Pt){ x + rx * cosf((float)i * 0.1308997f), y + ry * sinf((float)i * 0.1308997f) };
    shape(p, 48, c, c, 1);
}
/* ---- the big ring ---------------------------------------------------------------------------------- */
#define BX(d) (float)(ARENA_BIG_X + side * (d))   /* (that off from the ring's middle, on one side or the other) */
static void post(int side, float d, float y0, float y1, float w) {
    SHAPE(RGB3(150, 142, 116), RGB3(74, 72, 58), 1, { BX(d) - w / 2, y0 }, { BX(d) + w / 2, y0 }, { BX(d) + w / 2, y1 }, { BX(d) - w / 2, y1 });
    SHAPE(RGB3(186, 178, 150), RGB3(108, 104, 84), 1, { BX(d) - w / 2, y0 }, { BX(d) - w / 6, y0 }, { BX(d) - w / 6, y1 }, { BX(d) - w / 2, y1 });
    disc(BX(d), y0, w / 2 + 1.5f, w / 4 + 1, RGB3(244, 246, 246));
}
/* Who is ready in a section with these corners: from each outer edge its colour runs in to the middle, where the two meet on a slant. */
static Pt between(const float x[4], const float y[4], float t, int low) {   /* (that far across, 0 .. 1, on its upper or its lower edge) */
    int a = low ? 3 : 0, b = low ? 2 : 1;
    return (Pt){ x[a] + (x[b] - x[a]) * t, y[a] };
}
static void strip(const float x[4], const float y[4], float t0, float l0, float t1, float l1, u32 c, float much) {   /* (from t0 above and l0 below to t1 and l1) */
    if (t1 > t0 || l1 > l0) SHAPE(c, c, much, between(x, y, clamp1(t0), 0), between(x, y, clamp1(t1), 0), between(x, y, clamp1(l1), 1), between(x, y, clamp1(l0), 1));
}
static void ready_paint(const float x[4], const float y[4], const ArenaReady *r) {
    static const u32 SIDE[2] = { RGB3(255, 92, 80), RGB3(70, 140, 255) };
    const float slant = 12 / (x[1] - x[0]), much = (float)r->much / 15, edge = 7 / (x[1] - x[0]);
    for (int s = 0; s < 2; s++) {
        float t = (float)r->side[s] / 15, up = (0.5f + (s ? -slant : slant)) * t, low = (0.5f + (s ? slant : -slant)) * t;
        if (!r->side[s] || !r->much) continue;
        if (s) { strip(x, y, 1 - up, 1 - low, 1, 1, SIDE[1], 0.5f * much); strip(x, y, 1 - up, 1 - low, 1 - up + edge, 1 - low + edge, RGB3(255, 255, 255), 0.9f * much); }
        else { strip(x, y, 0, 0, up, low, SIDE[0], 0.5f * much); strip(x, y, up - edge, low - edge, up, low, RGB3(255, 255, 255), 0.9f * much); }
    }
    if (r->light) {
        float t = (float)r->light / 15 * 1.5f - 0.25f;
        strip(x, y, t - 0.16f + slant, t - 0.16f - slant, t + 0.16f + slant, t + 0.16f - slant, RGB3(255, 255, 255), 0.55f);
        strip(x, y, t - 0.08f + slant, t - 0.08f - slant, t + 0.08f + slant, t + 0.08f - slant, RGB3(255, 255, 255), 0.75f);
    }
}
static void ring_paint(int rings, const u8 state[4], int own, const ArenaReady *ready, int open) {
    static const u32 ROPE[3] = { RGB3(232, 240, 246), RGB3(48, 108, 206), RGB3(214, 58, 48) }, BLUE = RGB3(38, 92, 170);
    const float X = ARENA_BIG_X, T = ARENA_BIG_TOP, B = ARENA_BIG_LOW, t = arena_mat_half(T), b = arena_mat_half(B);
    enum { ROPE_IN = 367, ROPE_FRONT = 453, POST_IN = 398, POST_FRONT = 516, BACK = 132, STEP = 17, APRON = 740, FOOT = 846 };
    SHAPE(RGB3(14, 34, 40), RGB3(14, 34, 40), 0.45f, { X - 498, 800 }, { X + 498, 800 }, { X + 506, FOOT + 14 }, { X - 506, FOOT + 14 });   /* (its shadow) */
    for (int side = -1; side < 2; side += 2) {
        post(side, POST_IN, 104, 226, 17);
        for (int i = 0; i < 3; i++) stroke(BX(POST_IN - 6), (float)(BACK - 6 + STEP * i), BX(ROPE_IN), (float)(BACK + STEP * i), 4, RGB3(206, 160, 62));
    }
    SHAPE(RGB3(22, 58, 108), RGB3(40, 52, 66), 1, { X - 482, APRON }, { X + 482, APRON }, { X + 474, FOOT }, { X - 474, FOOT });
    SHAPE(RGB3(112, 190, 212), RGB3(146, 212, 224), 1, { X - 390, 174 }, { X + 390, 174 }, { X + 482, APRON }, { X - 482, APRON });
    SHAPE(RGB3(38, 124, 200), RGB3(30, 100, 176), 1, { X - 482, APRON }, { X + 482, APRON }, { X + 481, APRON + 12 }, { X - 481, APRON + 12 });
    SHAPE(BLUE, BLUE, 1, { X - t - 5, T - 4 }, { X + t + 5, T - 4 }, { X + b + 5, B + 4 }, { X - b - 5, B + 4 });
    for (int k = 0; k < rings; k++) {   /* (a light colour says what goes on: a fight, two who get ready, free) */
        float x[4], y[4];
        int s = state[k];
        u32 c = s == 4 ? RGB3(220, 229, 255) : s == 2 || s == 3 ? RGB3(255, 240, 216) : s == 0 ? RGB3(228, 234, 237) : RGB3(248, 250, 250);
        arena_section((unsigned)rings, (unsigned)k, x, y);
        for (int i = 0; i < 4; i++) {   /* (half of the lines between them) */
            x[i] += i == 0 || i == 3 ? (x[i] == X ? 2.5f : 0) : (x[i] == X ? -2.5f : 0);
            y[i] += i < 2 ? (y[i] == ARENA_BIG_CUT ? 2.5f : 0) : (y[i] == ARENA_BIG_CUT ? -2.5f : 0);
        }
        if (k == own) { u32 o = RGB3(255, 186, 20); SHAPE(o, o, 1, { x[0], y[0] }, { x[1], y[1] }, { x[2], y[2] }, { x[3], y[3] }); for (int i = 0; i < 4; i++) { x[i] += i == 0 || i == 3 ? 7 : -7; y[i] += i < 2 ? 7 : -7; } }
        SHAPE(c, c, 1, { x[0], y[0] }, { x[1], y[1] }, { x[2], y[2] }, { x[3], y[3] });
        if (ready) ready_paint(x, y, &ready[k]);
    }
    if (open) SHAPE(RGB3(250, 249, 243), RGB3(243, 246, 250), (float)open / 15, { X - t + 2.5f, T + 2.5f }, { X + t - 2.5f, T + 2.5f }, { X + b - 2.5f, B - 2.5f }, { X - b + 2.5f, B - 2.5f });
    for (int i = 0; i < 3; i++) stroke(X - ROPE_IN, (float)(BACK + STEP * i), X + ROPE_IN, (float)(BACK + STEP * i), 3, ROPE[i]);
    for (int side = -1; side < 2; side += 2) {
        for (int i = 0; i < 3; i++) stroke(BX(ROPE_IN), (float)(BACK + STEP * i), BX(ROPE_FRONT), (float)(ARENA_ROPES + 18 * i), 3.5f, ROPE[i]);
        u32 c = side < 0 ? RGB3(232, 178, 44) : RGB3(54, 110, 220), f = side < 0 ? RGB3(198, 48, 40) : RGB3(226, 170, 40);
        SHAPE(c, c, 1, { BX(ROPE_IN) - 8, BACK - 14 }, { BX(ROPE_IN) + 8, BACK - 14 }, { BX(ROPE_IN) + 8, 190 }, { BX(ROPE_IN) - 8, 190 });
        for (int i = 0; i < 3; i++) stroke(BX(ROPE_FRONT), (float)(ARENA_ROPES + 18 * i), BX(POST_FRONT), (float)(ARENA_ROPES + 26 + 20 * i), 7, RGB3(206, 160, 62));
        SHAPE(f, f, 1, { BX(ROPE_FRONT) - 12, ARENA_ROPES - 20 }, { BX(ROPE_FRONT) + 12, ARENA_ROPES - 20 }, { BX(ROPE_FRONT) + 12, APRON + 2 }, { BX(ROPE_FRONT) - 12, APRON + 2 });
    }
    for (int i = 0; i < 3; i++) stroke(X - ROPE_FRONT + 12, (float)(ARENA_ROPES + 18 * i), X + ROPE_FRONT - 12, (float)(ARENA_ROPES + 18 * i), 3.5f, ROPE[i]);
    for (int side = -1; side < 2; side += 2) post(side, POST_FRONT, 678, 882, 32);
}
int arena_room_paint(unsigned char *to, int rings, const unsigned char state[4], int own, const ArenaReady ready[4], int open) {
    if (!to || rings < 2 || rings > 4 || !__atomic_load_n(&there, __ATOMIC_ACQUIRE)) return 0;
    out = to;
    memcpy(to, plate, (size_t)W * H * 4);
    ring_paint(rings, state, own, ready, open);
    for (size_t i = 0; i < (size_t)W * H; i++) { u8 *p = to + i * 4, t = p[0]; p[0] = p[2]; p[2] = t; p[3] = 255; }   /* (as arena_art_pixels has it) */
    out = NULL;
    return 1;
}
/* (gpu_arena_faces.c's thread) The layout's archive: NULL, or what is wrong with it. */
const char *arena_room_read(const unsigned char *data, unsigned long long size) {
    static const char *const NAME[SPRITES] = { "online_buddy_icon_other^u", "online_buddy_icon_player^u", "com_enemy_count^u", "com_eff_fire_05_04^u" };
    Part arc = { data, size }, pics = sarc_part(arc, "timg/__Combined.bntx");
    u8 *b = NULL, *post = NULL;
    int w = 0, h = 0, across = 0, one = 0;
    if (there) return NULL;
    if (!pics.p) return "the arena's layout is another one";
    const char *wrong = pic_read(pics, "online_buddy_bg_00^u", &w, &h, &across, &one, &b);
    if (!wrong && (w != W || h != H || across != W || one)) wrong = "the arena's picture is another one";
    if (!wrong) wrong = pic_read(pics, "online_buddy_bg_01^u", &w, &h, &across, &one, &post);
    if (!wrong && (w != POST_W || h != POST_H || one)) wrong = "the arena's picture is another one";
    for (int y = 1; !wrong && y < h; y++) memmove(post + (size_t)y * w * 4, post + (size_t)y * across * 4, (size_t)w * 4);
    for (int i = 0; i < SPRITES && !wrong; i++) {
        ArenaSprite *s = &sprite[i];
        u8 *px = NULL;
        if (s->px) continue;
        wrong = pic_read(pics, NAME[i], &w, &h, &across, &one, &px);
        for (int y = 1; !wrong && y < h; y++) memmove(px + (size_t)y * w * 4, px + (size_t)y * across * 4, (size_t)w * 4);
        if (!wrong) { s->w = w; s->h = h; s->px = px; }
    }
    if (!wrong && !plate_make(b, post)) wrong = "no memory for it";
    free(b); free(post);
    if (!wrong) __atomic_store_n(&there, 1, __ATOMIC_RELEASE);
    return wrong;
}
/* Painted while nobody waits for it: in one picture while the other is shown. The first for its rings at once, or the game's own would be
 * seen for a moment. */
static struct { u8 *px; unsigned key; unsigned long long ready; } pic[2];
static volatile unsigned wanted_state = 0xf0000;   /* (a section's state in 4 bits each; above them the own one, 15: none) */
static volatile unsigned wanted_open;
static volatile unsigned long long wanted_ready;   /* (ArenaReady's, 4 bits each) */
static volatile LONG painting;                     /* (1: the thread is at pic[!front]) */
static int front;
static HANDLE wake;
void arena_art_state(const unsigned char state[4], int own) {
    unsigned k = (own < 0 ? 15u : (unsigned)own) << 16;
    for (int i = 0; i < 4; i++) k |= (state[i] & 15u) << (4 * i);
    wanted_state = k;
}
void arena_art_open(int much) { wanted_open = (unsigned)(much < 0 ? 0 : much > 15 ? 15 : much); }
void arena_art_ready(const ArenaReady ready[4]) {
    unsigned long long r = 0;
    for (int i = 0; i < 4; i++) {
        const ArenaReady *q = &ready[i];
        unsigned one = q->light & 15u;
        if (q->much && (q->side[0] || q->side[1])) one |= (q->side[0] & 15u) << 12 | (q->side[1] & 15u) << 8 | (q->much & 15u) << 4;   /* (nothing to see: one and the same) */
        r |= (unsigned long long)one << (16 * i);
    }
    __atomic_store_n(&wanted_ready, r, __ATOMIC_RELAXED);
}
static int paint_key(int i, unsigned key, unsigned long long ready) {
    u8 s[4] = { key & 15, key >> 4 & 15, key >> 8 & 15, key >> 12 & 15 };
    ArenaReady r[4];
    for (int k = 0; k < 4; k++) { unsigned q = (unsigned)(ready >> (16 * k)) & 0xffff; r[k] = (ArenaReady){ { (u8)(q >> 12), (u8)(q >> 8 & 15) }, (u8)(q >> 4 & 15), (u8)(q & 15) }; }
    if (!pic[i].px) pic[i].px = malloc((size_t)W * H * 4);
    int ok = arena_room_paint(pic[i].px, (int)(key >> 20 & 15), s, (key >> 16 & 15) == 15 ? -1 : (int)(key >> 16 & 15), r, (int)(key >> 24));
    pic[i].key = ok ? key : 0; pic[i].ready = ready;
    return ok;
}
static DWORD WINAPI painter(void *u) {
    (void)u;
    for (;;) { WaitForSingleObject(wake, INFINITE); paint_key(!front, pic[!front].key, pic[!front].ready); InterlockedExchange(&painting, 0); }
}
const unsigned char *arena_art_pixels(int rings, unsigned *count) {
    static unsigned made, asked;   /* (asked: a picture is on its way) */
    unsigned key = wanted_open << 24 | (unsigned)rings << 20 | wanted_state;
    unsigned long long ready = __atomic_load_n(&wanted_ready, __ATOMIC_RELAXED);
    if (rings < 2 || rings > 4 || !__atomic_load_n(&there, __ATOMIC_ACQUIRE)) return NULL;
    if (InterlockedCompareExchange(&painting, 0, 0) == 0) {
        if (asked) { asked = 0; if (pic[!front].key) { front = !front; made++; } }
        if ((pic[front].key >> 20 & 15) != (unsigned)rings) { if (!paint_key(!front, key, ready)) return NULL; front = !front; made++; }
        else if (pic[front].key != key || pic[front].ready != ready) {
            if (!wake && (wake = CreateEventW(NULL, FALSE, FALSE, NULL))) { HANDLE t = CreateThread(NULL, 0, painter, NULL, 0, NULL); if (t) CloseHandle(t); else { CloseHandle(wake); wake = NULL; } }
            if (wake) { pic[!front].key = key; pic[!front].ready = ready; asked = 1; InterlockedExchange(&painting, 1); SetEvent(wake); }
            else if (paint_key(!front, key, ready)) { front = !front; made++; }
        }
    }
    *count = made;
    return (pic[front].key >> 20 & 15) == (unsigned)rings ? pic[front].px : NULL;
}
const ArenaSprite *arena_sprite(int which) { return __atomic_load_n(&there, __ATOMIC_ACQUIRE) ? &sprite[which] : NULL; }
