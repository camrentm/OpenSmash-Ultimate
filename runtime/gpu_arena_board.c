/* The slots for every ring's fight on the arena's own screen (hle_arena_groups.c, on an arena with more than one ring): a
 * frame for each ring with two round slots in it. The players' chips and the hand are the game's own, below this layer: it
 * is clear where they lie. It is painted into one picture by a thread of its own whenever what it shows changes, and the
 * overlay draws that (ovl_image).
 *
 * Nothing of the game is in here: the menus' font comes from the player's own copy, unpacked to <dump>/arena_ui (eb.otf,
 * ub.otf). Without it, or off Windows, arena_board_ready() is 0 and the caller draws its plain list instead. */
#define _CRT_SECURE_NO_WARNINGS
#include <math.h>
#include <stdio.h>
#include <stdlib.h>
#include <string.h>
#include "gpu_arena_board.h"

volatile int arena_art_shown;

#ifndef _WIN32
int arena_board_ready(void) { return 0; }
void arena_board_show(const ArenaBoard *b) { (void)b; }
const unsigned char *arena_board_picture(unsigned *version) { (void)version; return NULL; }
const unsigned char *arena_art_pixels(int rings) { (void)rings; return NULL; }
#else
#define WIN32_LEAN_AND_MEAN
#include <windows.h>

#define W ARENA_BOARD_W
#define H ARENA_BOARD_H
typedef unsigned char u8;
typedef unsigned int u32;
typedef unsigned long long u64;
#define RGBA(r, g, b, a) ((u32)(r) | (u32)(g) << 8 | (u32)(b) << 16 | (u32)(a) << 24)
#define RGB_(r, g, b) RGBA(r, g, b, 255)

/* ---- the canvas -------------------------------------------------------------------------------- */
static u8 *cv;   /* being painted: W x H RGBA, clear where nothing is */
static void put(int x, int y, u32 col, float a) {
    x -= ARENA_BOARD_X; y -= ARENA_BOARD_Y;   /* (everything is given in the screen's 1920 x 1080) */
    if (x < 0 || y < 0 || x >= W || y >= H) return;
    a *= (float)(col >> 24) / 255.f;
    if (a <= 0) return;
    u8 *p = cv + ((size_t)y * W + (size_t)x) * 4;
    float under = (float)p[3] / 255.f * (1 - a), all = a + under;
    for (int k = 0; k < 3; k++) p[k] = (u8)(((float)(col >> 8 * k & 255) * a + (float)p[k] * under) / all + 0.5f);
    p[3] = (u8)(all * 255.f + 0.5f);
}
static u32 mix(u32 a, u32 b, float t) {
    u32 o = 0;
    t = t < 0 ? 0 : t > 1 ? 1 : t;
    for (int k = 0; k < 4; k++) o |= (u32)((float)(a >> 8 * k & 255) * (1 - t) + (float)(b >> 8 * k & 255) * t + 0.5f) << 8 * k;
    return o;
}
/* how much of the pixel's middle is inside a convex shape (corners clockwise): 0..1, smooth over one pixel */
typedef struct Quad { float x[4], y[4]; } Quad;
static float inside(const Quad *q, float px, float py) {
    float c = 1;
    for (int i = 0; i < 4; i++) {
        int j = (i + 1) & 3;
        float ex = q->x[j] - q->x[i], ey = q->y[j] - q->y[i], l = sqrtf(ex * ex + ey * ey);
        if (l < 0.01f) continue;
        float d = (ex * (py - q->y[i]) - ey * (px - q->x[i])) / l + 0.5f;
        if (d <= 0) return 0;
        if (d < c) c = d;
    }
    return c;
}
/* x, y, w, h with its left and right edges leaning: the top edge begins `l` and ends `r` further right than the bottom one */
static Quad lean(float x, float y, float w, float h, float l, float r) {
    Quad q = {{x + l, x + w + r, x + w, x}, {y, y, y + h, y + h}};
    return q;
}
static void box_of(const Quad *q, int b[4]) {
    float x0 = q->x[0], x1 = x0, y0 = q->y[0], y1 = y0;
    for (int i = 1; i < 4; i++) { x0 = fminf(x0, q->x[i]); x1 = fmaxf(x1, q->x[i]); y0 = fminf(y0, q->y[i]); y1 = fmaxf(y1, q->y[i]); }
    b[0] = (int)floorf(x0); b[1] = (int)floorf(y0); b[2] = (int)ceilf(x1) + 1; b[3] = (int)ceilf(y1) + 1;
}
/* a shape, `a` running into `b` (across: from left to right, else downwards), with the menus' fine slanted stripes if stripes > 0 */
static void fill(Quad q, u32 a, u32 b, int across, float stripes) {
    int e[4];
    box_of(&q, e);
    for (int y = e[1]; y < e[3]; y++)
        for (int x = e[0]; x < e[2]; x++) {
            float c = inside(&q, (float)x + 0.5f, (float)y + 0.5f);
            if (c <= 0) continue;
            u32 col = a == b ? a : mix(a, b, across ? (float)(x - e[0]) / (float)(e[2] - e[0]) : (float)(y - e[1]) / (float)(e[3] - e[1]));
            if (stripes > 0 && (x + y) % 12 < 6) col = mix(col, RGBA(0, 0, 0, col >> 24), stripes);
            put(x, y, col, c);
        }
}
static void rect(float x, float y, float w, float h, u32 c) { fill(lean(x, y, w, h, 0, 0), c, c, 0, 0); }

/* ---- text, in the menus' own font --------------------------------------------------------------- */
enum { EB, UB, FONTS };   /* (its two weights the menus use most) */
static const WCHAR *const FACE[FONTS] = {L"nintendoP_RodinNTLG-EB_003", L"nintendoP_RodinNTLG-UB_003"};
static char folder[600];
static HDC tdc;
static u32 *tbits;
#define TW 1400
#define TH 200
static int font_load(const char *name) {
    char path[700];
    DWORD fonts = 0;
    snprintf(path, sizeof path, "%s/%s", folder, name);
    FILE *f = fopen(path, "rb");
    if (!f) return 0;
    fseek(f, 0, SEEK_END);
    long n = ftell(f);
    fseek(f, 0, SEEK_SET);
    void *d = n > 0 ? malloc((size_t)n) : NULL;
    int ok = d && fread(d, 1, (size_t)n, f) == (size_t)n && AddFontMemResourceEx(d, (DWORD)n, NULL, &fonts) && fonts;
    fclose(f);
    free(d);
    return ok;
}
static HFONT font_of(int face, int size) {
    static struct { int face, size; HFONT f; } made[24];
    static int n;
    for (int i = 0; i < n; i++) if (made[i].face == face && made[i].size == size) return made[i].f;
    HFONT f = CreateFontW(-size, 0, 0, 0, FW_NORMAL, 0, 0, 0, DEFAULT_CHARSET, OUT_DEFAULT_PRECIS, CLIP_DEFAULT_PRECIS, ANTIALIASED_QUALITY, DEFAULT_PITCH, FACE[face]);
    if (n < 24) { made[n].face = face; made[n].size = size; made[n++].f = f; }
    return f;
}
/* A line of text at x (align 0: its left, 1: its middle, 2: its right) with its capitals' middle at y; no wider than room (smaller
 * then); an outline `edge` pixels wide around it, and the menus' small shadow with it. Returns its width. */
static float text(float x, float y, float room, int size, int face, int align, u32 col, int edge, u32 ecol, const char *s) {
    static u8 body[TH][TW], ring[TH][TW];
    WCHAR t[200];
    SIZE sz = {0, 0};
    int n = MultiByteToWideChar(CP_UTF8, 0, s, -1, t, 200) - 1;
    if (n <= 0) return 0;
    SelectObject(tdc, font_of(face, size));
    GetTextExtentPoint32W(tdc, t, n, &sz);
    if (room > 0 && (float)sz.cx > room && size > 12) {
        size = (int)((float)size * room / (float)sz.cx);
        SelectObject(tdc, font_of(face, size < 12 ? 12 : size));
        GetTextExtentPoint32W(tdc, t, n, &sz);
    }
    int w = sz.cx + 2 * edge + 12, h = sz.cy + 2 * edge + 8;
    if (w > TW) w = TW;
    if (h > TH) h = TH;
    memset(tbits, 0, sizeof(u32) * TW * TH);
    TextOutW(tdc, edge + 4, edge + 2, t, n);
    GdiFlush();
    TEXTMETRICW tm;
    GetTextMetricsW(tdc, &tm);
    for (int j = 0; j < h; j++) for (int i = 0; i < w; i++) body[j][i] = (u8)(tbits[j * TW + i] >> 8);
    int left = (int)(x - (align == 1 ? (float)sz.cx / 2 : align == 2 ? (float)sz.cx : 0)) - edge - 4;
    int top = (int)(y - ((float)tm.tmAscent - 0.37f * (float)size)) - edge - 2;
    if (edge) {
        memset(ring, 0, sizeof ring);
        for (int j = 0; j < h; j++)
            for (int i = 0; i < w; i++) {
                if (!body[j][i]) continue;
                for (int b = -edge; b <= edge + 1; b++)
                    for (int a = -edge; a <= edge + 1; a++) {   /* (round, and a pixel more to the lower right) */
                        int m = i + a, k = j + b, da = a > 0 ? a - 1 : a, db = b > 0 ? b - 1 : b;
                        if (da * da + db * db > edge * edge + 1 || m < 0 || k < 0 || m >= w || k >= h) continue;
                        if (ring[k][m] < body[j][i]) ring[k][m] = body[j][i];
                    }
            }
        for (int j = 0; j < h; j++) for (int i = 0; i < w; i++) if (ring[j][i]) put(left + i, top + j, ecol, (float)ring[j][i] / 255.f);
    }
    for (int j = 0; j < h; j++) for (int i = 0; i < w; i++) if (body[j][i]) put(left + i, top + j, col, (float)body[j][i] / 255.f);
    return (float)sz.cx;
}
/* a round button with its letter, as the menus show them */
static void button(float x, float y, float r, const char *t, u32 back, u32 ink) {
    for (int j = (int)(y - r - 1); j <= (int)(y + r + 1); j++)
        for (int i = (int)(x - r - 1); i <= (int)(x + r + 1); i++) {
            float d = r + 0.5f - sqrtf(((float)i + 0.5f - x) * ((float)i + 0.5f - x) + ((float)j + 0.5f - y) * ((float)j + 0.5f - y));
            if (d > 0) put(i, j, back, d < 1 ? d : 1);
        }
    if (*t == '+') { rect(x - r * 0.5f, y - r * 0.09f, r, r * 0.18f, ink); rect(x - r * 0.09f, y - r * 0.5f, r * 0.18f, r, ink); }
    else text(x, y, r * 1.6f, (int)(r * (t[1] ? 1.0f : 1.25f)), EB, 1, ink, 0, 0, t);
}

/* ---- the slots --------------------------------------------------------------------------------- */
#define WHITE RGB_(255, 255, 255)
#define BLACK RGB_(0, 0, 0)
#define SLATE RGB_(47, 62, 70)
#define PALE RGB_(218, 229, 235)
#define ORANGE RGB_(240, 146, 0)
#define YELLOW RGB_(255, 232, 30)
/* a ring from r0 to r1 around cx, cy; dashes > 0: cut into that many */
static void hoop(float cx, float cy, float r0, float r1, int dashes, u32 col) {
    for (int j = (int)(cy - r1 - 1); j <= (int)(cy + r1 + 1); j++)
        for (int i = (int)(cx - r1 - 1); i <= (int)(cx + r1 + 1); i++) {
            float x = (float)i + 0.5f - cx, y = (float)j + 0.5f - cy, d = sqrtf(x * x + y * y), c = fminf(r1 - d, d - r0) + 0.5f;
            if (c <= 0) continue;
            if (dashes) { float t = (atan2f(y, x) / 6.2831853f + 0.5f) * (float)dashes; if (t - floorf(t) > 0.62f) continue; }
            put(i, j, col, c < 1 ? c : 1);
        }
}
static void ring_draw(const ArenaBoard *b, int k) {
    static const char *const WORD[] = {"Free", "1 free slot", "Not started", "Ready!", "Fighting", "Waiting", "Fight over"};
    int state = (int)b->ring[k].state, own = (int)b->ring[k].own, shut = state >= 3;
    float ax, ay, bx, by;
    arena_slot_place(b->rings, (unsigned)k, 0, &ax, &ay);
    arena_slot_place(b->rings, (unsigned)k, 1, &bx, &by);
    float x = ax - 88, y = ay - 92, w = bx - ax + 176, h = 164, bar = 32;
    u32 edge = own ? ORANGE : SLATE, word = state == 4 ? RGB_(214, 32, 28) : state == 3 ? RGB_(36, 150, 70) : SLATE;
    char t[24];
    /* the frame: four sides, or it would lie on the chips */
    rect(x - 4, y - 4, w + 8, bar + 4, edge);
    if (!b->art || own) { rect(x - 4, y + bar, 4, h - bar, edge); rect(x + w, y + bar, 4, h - bar, edge); rect(x - 4, y + h, w + 8, 4, edge); }
    rect(x, y, w, bar - 2, PALE);
    fill(lean(x, y, 104, bar - 2, 0, 18), edge, edge, 0, 0.10f);
    snprintf(t, sizeof t, "Ring %d", k + 1);
    text(x + 12, y + bar / 2 - 1, 0, 24, EB, 0, WHITE, 0, 0, t);
    if (shut && state != 5) fill(lean(x + w - 150, y, 150, bar - 2, 18, 0), word, word, 0, 0.08f);
    text(x + w - 12, y + bar / 2 - 1, 150, 22, EB, 2, shut && state != 5 ? WHITE : SLATE, 0, 0, WORD[state]);
    for (int n = 0; n < 2; n++) {
        float cx = n ? bx : ax, cy = n ? by : ay;
        if (b->ring[k].taken[n]) continue;
        int open = b->holding && !shut, over = open && b->over == k * 2 + n + 1;
        if (open) {
            if (!over) hoop(cx, cy, 0, 50, 0, RGBA(255, 200, 40, 70));   /* (or it would lie on the chip in the hand) */
            hoop(cx, cy, 48, over ? 60 : 55, 0, over ? RGB_(255, 226, 20) : ORANGE);
        } else {
            hoop(cx, cy, 0, 49, 0, RGBA(47, 62, 70, 34));
            hoop(cx, cy, 48, 53, 16, RGBA(47, 62, 70, shut ? 110 : 220));
        }
    }
    if (!b->moving) text((ax + bx) / 2, ay + 2, 0, 24, UB, 1, state == 4 ? YELLOW : WHITE, 4, BLACK, "VS");
}
/* ---- wins --------------------------------------------------------------------------------------- */
static float tongue(float u, float v, float lean_, float wide) {   /* a flame's tongue, its foot at v 0 and its tip at 1: how far inside (< 0: outside) */
    if (v < 0 || v > 1) return -1;
    float half = wide * sqrtf(sinf(3.14159f * powf(v * 0.93f + 0.07f, 0.62f))) * (1 - 0.35f * v), mid = lean_ * v * v + 0.09f * sinf(v * 6.f);
    return half - fabsf(u - mid);
}
/* A flame, drawn here from nothing but sines, `h` high with its foot's middle at x, y, and the wins in a row in it. */
static void flame(float x, float y, float h, u32 streak) {
    char t[12];
    for (int j = (int)(y - h - 4); j <= (int)(y + 4); j++)
        for (int i = (int)(x - h * 0.6f); i <= (int)(x + h * 0.6f); i++) {
            float edge = 0, out = 0, in = 0, v = 0;
            for (int s = 0; s < 9; s++) {
                float u = ((float)i + (float)(s % 3) / 3 + 0.17f - x) / h;
                v = (y - (float)j - (float)(s / 3) / 3 - 0.17f) / h;
                float a = tongue(u, v, 0.10f, 0.36f), b = tongue(u + 0.20f, v / 0.72f, -0.10f, 0.20f), c_ = tongue(u - 0.22f, v / 0.58f, 0.12f, 0.17f), m = fmaxf(a, fmaxf(b, c_));
                edge += tongue(u, (v + 0.05f) / 1.12f, 0.10f, 0.43f) > 0 || tongue(u + 0.20f, (v + 0.05f) / 0.84f, -0.10f, 0.27f) > 0 || tongue(u - 0.22f, (v + 0.05f) / 0.70f, 0.12f, 0.24f) > 0;
                out += m > 0; in += tongue(u, (v - 0.03f) / 0.66f, 0.05f, 0.23f) > 0;
            }
            put(i, j, RGB_(70, 10, 0), edge / 9);
            put(i, j, mix(RGB_(255, 140, 0), RGB_(226, 28, 12), v), out / 9);
            put(i, j, mix(RGB_(255, 240, 110), RGB_(255, 190, 20), v * 1.6f), in / 9);
        }
    snprintf(t, sizeof t, "%u", streak);
    text(x, y - h * 0.27f, h * 0.8f, (int)(h * 0.5f), UB, 1, WHITE, 3, BLACK, t);
}
static void wins_draw(const ArenaBoard *b) {
    for (int i = 0; i < 8; i++) {
        char t[24];
        float x = (float)b->chip[i].x, y = (float)b->chip[i].y, at = b->chip[i].low ? y + 72 : y - 48;
        if (!b->chip[i].x) continue;
        snprintf(t, sizeof t, b->chip[i].wins == 1 ? "%u win" : "%u wins", b->chip[i].wins);
        fill(lean(x - 39, at - 12, 78, 24, 5, 5), BLACK, BLACK, 0, 0);
        if (b->chip[i].won) snprintf(t, sizeof t, "Winner!");
        u32 back = b->chip[i].won ? RGB_(214, 32, 28) : RGB_(38, 50, 58);
        fill(lean(x - 37, at - 10, 74, 20, 4, 4), back, back, 0, 0);
        text(x + 2, at, 68, 19, EB, 1, b->chip[i].wins ? YELLOW : WHITE, 0, 0, t);
        if (b->chip[i].streak >= 3) flame(x + (float)b->chip[i].side * 66, y + 14, 52, b->chip[i].streak);
    }
}
static void hint_draw(void) {   /* (while the chip is held the game shows nothing there) */
    static const char *const KEY[] = {"A", "B"}, *const DOES[] = {"Set down", "Put back"};
    float x = 716, y = 657;
    fill(lean(x - 30, y - 28, 440, 56, 16, 16), RGBA(20, 24, 28, 225), RGBA(20, 24, 28, 225), 0, 0);
    for (int i = 0; i < 2; i++) {
        button(x + 18, y, 18, KEY[i], WHITE, BLACK);
        x += 48 + text(x + 48, y, 0, 28, EB, 0, WHITE, 0, 0, DOES[i]) + 36;
    }
}
/* The rule's row on the Create Arena screen, in the look of that screen's own rows (ARENA_ROW_*). */
static void row_paint(const ArenaBoard *b) {
    float x = ARENA_ROW_X, y = ARENA_ROW_Y, w = ARENA_ROW_W, h = ARENA_ROW_H;
    char t[32];
    rect(x, y, w, h, SLATE);
    rect(x + 4, y + 4, w - 8, h - 8, PALE);
    fill(lean(x + 4, y + 4, 380, h - 8, 0, 34), SLATE, SLATE, 0, 0.10f);
    text(x + 24, y + h / 2, 370, 34, EB, 0, WHITE, 0, 0, "Max fights at once");
    snprintf(t, sizeof t, b->rule > 1 ? "%u" : "%u (normal)", b->rule);
    text(x + 500, y + h / 2, 150, b->rule > 1 ? 46 : 34, EB, 1, SLATE, 0, 0, t);
    button(x + w - 44, y + h / 2, 22, "ZL", SLATE, WHITE);
}
static void hand_cut(float x, float y) {   /* (the hand is below and a little right of its finger's tip) */
    for (int j = 0; j < H; j++)
        for (int i = 0; i < W; i++) {
            float dx = ((float)(i + ARENA_BOARD_X) - x - 18) / 62, dy = ((float)(j + ARENA_BOARD_Y) - y - 40) / 72, d = dx * dx + dy * dy;
            if (d < 1) cv[((size_t)j * W + (size_t)i) * 4 + 3] = (u8)((float)cv[((size_t)j * W + (size_t)i) * 4 + 3] * (d < 0.7f ? 0 : (d - 0.7f) / 0.3f));
        }
}
static void board_paint(const ArenaBoard *b) {
    memset(cv, 0, (size_t)W * H * 4);
    if (b->rule) { row_paint(b); return; }
    for (u32 k = 0; k < b->rings && k < 4; k++) ring_draw(b, (int)k);
    wins_draw(b);
    if (b->holding) hint_draw();
    if (b->hand_x) hand_cut((float)b->hand_x, (float)b->hand_y);
}

/* ---- the background ---------------------------------------------------------------------------- */
typedef struct { UINT32 v; void *cb; BOOL a, b; } GdipIn;
typedef struct { UINT w, h; INT stride, format; void *px; UINT_PTR r; } GdipBits;
static u8 *volatile art_px[5];
static volatile LONG art_asked[5];
static u8 *art_read(int rings) {   /* (Windows' own picture reader) */
    HMODULE m = LoadLibraryW(L"gdiplus.dll");
    if (!m) return NULL;
#define GDIP(name, ...) int(WINAPI *name)(__VA_ARGS__) = (int(WINAPI *)(__VA_ARGS__))(void *)GetProcAddress(m, #name)
    GDIP(GdiplusStartup, ULONG_PTR *, const GdipIn *, void *);
    GDIP(GdipCreateBitmapFromFile, const WCHAR *, void **);
    GDIP(GdipBitmapLockBits, void *, const INT *, UINT, INT, GdipBits *);
    GDIP(GdipBitmapUnlockBits, void *, GdipBits *);
    GDIP(GdipDisposeImage, void *);
#undef GDIP
    ULONG_PTR token;
    GdipIn in = {1, NULL, FALSE, FALSE};
    void *pic = NULL;
    WCHAR path[64];
    GdipBits bits;
    INT all[4] = {0, 0, 1920, 1080};
    u8 *px = NULL;
    if (!GdiplusStartup || !GdipCreateBitmapFromFile || !GdipBitmapLockBits || !GdipBitmapUnlockBits || !GdipDisposeImage || GdiplusStartup(&token, &in, NULL)) return NULL;
    swprintf(path, 64, L"media/arena_rings%d.jpg", rings);
    if (GdipCreateBitmapFromFile(path, &pic) || !pic) return NULL;
    memset(&bits, 0, sizeof bits);
    if (!GdipBitmapLockBits(pic, all, 1, 0x26200A, &bits)) {   /* (fails for a smaller one) */
        if (bits.w == 1920 && bits.h == 1080 && (px = malloc(1920 * 1080 * 4)) != NULL)
            for (int j = 0; j < 1080; j++) memcpy(px + (size_t)j * 1920 * 4, (u8 *)bits.px + (ptrdiff_t)j * bits.stride, 1920 * 4);
        GdipBitmapUnlockBits(pic, &bits);
    }
    GdipDisposeImage(pic);
    return px;
}
static DWORD WINAPI art_reader(void *u) {
    int rings = (int)(INT_PTR)u;
    u8 *px = art_read(rings);
    fprintf(stderr, "[arena] the background with %d rings: %s\n", rings, px ? "ready" : "not available, the game's own instead");
    InterlockedExchangePointer((void *volatile *)&art_px[rings], px);
    return 0;
}
const unsigned char *arena_art_pixels(int rings) {
    if (rings < 2 || rings > 4) return NULL;
    if (!art_asked[rings] && !InterlockedExchange(&art_asked[rings], 1)) {
        HANDLE t = CreateThread(NULL, 0, art_reader, (void *)(INT_PTR)rings, 0, NULL);
        if (t) CloseHandle(t);
    }
    return art_px[rings];
}

/* ---- its thread -------------------------------------------------------------------------------- */
static CRITICAL_SECTION lock;
static HANDLE wake;
static ArenaBoard asked;
static int state = -1, dirty;   /* (state: 1 usable, 0 not) */
static u8 *made[2];
static volatile LONG front = -1, version;
static int start(void) {
    const char *e = getenv("SSBU_ARENA_UI");
    snprintf(folder, sizeof folder, "%s", e && *e ? e : "dump/arena_ui");
    if (e && !strcmp(e, "0")) return 0;
    if (!font_load("eb.otf") || !font_load("ub.otf")) return 0;
    BITMAPINFO bi;
    memset(&bi, 0, sizeof bi);
    bi.bmiHeader = (BITMAPINFOHEADER){sizeof(BITMAPINFOHEADER), TW, -TH, 1, 32, BI_RGB};
    tdc = CreateCompatibleDC(NULL);
    HBITMAP bmp = CreateDIBSection(tdc, &bi, DIB_RGB_COLORS, (void **)&tbits, NULL, 0);
    made[0] = malloc((size_t)W * H * 4);
    made[1] = malloc((size_t)W * H * 4);
    if (!bmp || !made[0] || !made[1]) return 0;
    SelectObject(tdc, bmp);
    SetTextColor(tdc, RGB(255, 255, 255));
    SetBkMode(tdc, TRANSPARENT);
    return 1;
}
static DWORD WINAPI painter(void *u) {
    (void)u;
    for (;;) {
        ArenaBoard b;
        WaitForSingleObject(wake, INFINITE);
        EnterCriticalSection(&lock);
        b = asked;
        int work = dirty;
        dirty = 0;
        LeaveCriticalSection(&lock);
        if (!work) continue;
        LONG to = front == 0 ? 1 : 0;
        cv = made[to];
        board_paint(&b);
        InterlockedIncrement(&version);
        InterlockedExchange(&front, to);
    }
}
int arena_board_ready(void) {
    if (state < 0) {
        state = start();
        if (state) {
            InitializeCriticalSection(&lock);
            wake = CreateEventW(NULL, FALSE, FALSE, NULL);
            HANDLE t = CreateThread(NULL, 0, painter, NULL, 0, NULL);
            if (t) CloseHandle(t); else state = 0;
        }
        fprintf(stderr, "[arena] the rings' slots: %s (font from %s)\n", state ? "ready" : "not available, the plain list instead", folder);
    }
    return state;
}
void arena_board_show(const ArenaBoard *b) {
    if (state != 1 || !memcmp(b, &asked, sizeof asked)) return;
    EnterCriticalSection(&lock);
    asked = *b;
    dirty = 1;
    LeaveCriticalSection(&lock);
    SetEvent(wake);
}
const unsigned char *arena_board_picture(unsigned *v) {
    LONG f = front;
    if (f < 0) return NULL;
    *v = (unsigned)version;
    return made[f];
}

#ifdef ARENA_BOARD_TEST   /* a picture of it without the game: <out.bmp> <rings> <players> <the slot the held chip is at, or -1> <fights> */
int main(int n, char **a) {
    ArenaBoard b;
    memset(&b, 0, sizeof b);
    if (n < 6 || !arena_board_ready()) return 1;
    b.rings = (u32)atoi(a[2]); if (n > 6) b.art = 1, arena_art_shown = (int)b.rings; b.over = atoi(a[4]); b.holding = b.over >= 0;
    for (u32 i = 0; i < (u32)atoi(a[3]) && i / 2 < b.rings; i++) {
        float x, y;
        b.ring[i / 2].taken[i & 1] = 1;
        arena_slot_place(b.rings, i / 2, i & 1, &x, &y);
        b.chip[i].x = (int)x; b.chip[i].y = (int)y; b.chip[i].side = i & 1 ? 1 : -1; b.chip[i].wins = i * 3 % 13; b.chip[i].streak = i * 3 % 13;
        b.ring[i / 2].state = i / 2 < (u32)atoi(a[5]) ? 4 : (i & 1) + 1; b.ring[i / 2].own |= i == 3;
    }
    cv = made[0];
    ULONGLONG t = GetTickCount64();
    board_paint(&b);
    printf("%llu ms\n", GetTickCount64() - t);
    BITMAPFILEHEADER f = {0x4d42, 54 + W * H * 4, 0, 0, 54};
    BITMAPINFOHEADER i = {40, W, -H, 1, 32, 0, W * H * 4, 0, 0, 0, 0};
    for (size_t k = 0; k < (size_t)W * H; k++) { u8 r = cv[k * 4]; cv[k * 4] = cv[k * 4 + 2]; cv[k * 4 + 2] = r; }
    FILE *o = fopen(a[1], "wb");
    fwrite(&f, 1, 14, o); fwrite(&i, 1, 40, o); fwrite(cv, 4, (size_t)W * H, o);
    fclose(o);
    return 0;
}
#endif
#endif
