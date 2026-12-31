/* The slots for every ring's fight on the arena's own screen (hle_arena_groups.c, on an arena with more than one ring): a
 * strip for each ring with its number and what goes on there, and two round slots. The players' chips and the hand are the game's own, below this layer: it
 * is clear where they lie. It is painted into one picture by a thread of its own whenever what it shows changes, and the
 * overlay draws that (ovl_image).
 *
 * Nothing of the game is in here: its small pictures (arena_sprite) and the menus' font come from the player's own copy, unpacked to <dump>/arena_ui (eb.otf,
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
#else
#define WIN32_LEAN_AND_MEAN
#include <windows.h>

#define W ARENA_BOARD_W
#define H ARENA_PIC_H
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
/* One of the game's own small pictures, w x h around x, y, turned to the left by `turn`. */
static void picture(int which, float x, float y, float w, float h, float turn, float a) {
    const ArenaSprite *s = arena_sprite(which);
    if (!s) return;
    float c = cosf(turn), d = sinf(turn), r = fabsf(c) * w / 2 + fabsf(d) * h / 2, q = fabsf(d) * w / 2 + fabsf(c) * h / 2;
    int n = (int)ceilf(fmaxf((float)s->w / w, (float)s->h / h));
    n = n < 2 ? 2 : n > 8 ? 8 : n;
    for (int j = (int)(y - q - 1); j <= (int)(y + q + 1); j++)
        for (int i = (int)(x - r - 1); i <= (int)(x + r + 1); i++) {
            float sum[4] = {0};
            for (int k = 0; k < n * n; k++) {
                float px = (float)i + ((float)(k % n) + 0.5f) / (float)n - x, py = (float)j + ((float)(k / n) + 0.5f) / (float)n - y;
                int u = (int)floorf(((px * c - py * d) / w + 0.5f) * (float)s->w), v = (int)floorf(((px * d + py * c) / h + 0.5f) * (float)s->h);
                if (u < 0 || v < 0 || u >= s->w || v >= s->h) continue;
                const u8 *p = s->px + ((size_t)v * s->w + u) * 4;
                for (int e = 0; e < 3; e++) sum[e] += (float)p[e] * (float)p[3];
                sum[3] += (float)p[3];
            }
            if (sum[3] > 0) put(i, j, RGB_((u32)(sum[0] / sum[3] + 0.5f), (u32)(sum[1] / sum[3] + 0.5f), (u32)(sum[2] / sum[3] + 0.5f)), a * sum[3] / (255.f * (float)(n * n)));
        }
}
static void ring_draw(const ArenaBoard *b, int k) {   /* (along the section's upper edge: its number, and what goes on in it) */
    static const char *const WORD[] = {"Free", "Waiting for opponents...", "Not ready yet", "Getting ready", "Battle in progress", "Waiting", "Fight over"};   /* (the game's own words where it has some) */
    int state = (int)b->ring[k].state, own = (int)b->ring[k].own, both = state == 3 && b->ring[k].both, holds = (int)b->ring[k].holds, asks = both || ((state == 2 || state == 3) && own && !holds);
    static const char *const HOLDS[] = {"Waiting for the other fights", "Ready! Waiting for the others", "You are ready", "Plays in the next round", "Round over", "New match"};
    const char *said = both ? "Starting!" : holds ? HOLDS[holds - 1] : (state == 2 || state == 3) && own ? "Press + to ready up" : WORD[state];
    u32 back = asks ? RGB_(255, 140, 47) : state == 4 ? RGB_(0, 0, 100) : state ? RGB_(38, 84, 104) : RGB_(196, 212, 218), ink = asks || (state && state != 4) ? WHITE : state ? RGB_(255, 235, 40) : SLATE;
    float x[4], y[4], h = ARENA_HEAD_H, lean_ = 0.1357f * ARENA_HEAD_H;
    arena_section(b->rings, (unsigned)k, x, y);
    float l0 = x[0] + 4, l1 = l0 - (x[0] < ARENA_BIG_X ? lean_ : 0), r0 = x[1] - 4, r1 = r0 + (x[1] > ARENA_BIG_X ? lean_ : 0), t0 = y[0] + 4;
    Quad all = {{l0, r0, r1, l1}, {t0, t0, t0 + h, t0 + h}}, tab = {{l0, l0 + 46, l0 + 40, l1}, {t0, t0, t0 + h, t0 + h}};
    char t[8];
    fill(all, back, back, 0, 0);
    fill(tab, own ? RGB_(255, 214, 30) : RGB_(16, 38, 52), own ? RGB_(255, 214, 30) : RGB_(16, 38, 52), 0, 0);
    snprintf(t, sizeof t, "%d", k + 1);
    text(l0 + 20, t0 + h / 2, 0, 30, UB, 1, own ? RGB_(16, 38, 52) : WHITE, 0, 0, t);
    int left_ = (int)b->ring[k].left_;
    if (left_) { snprintf(t, sizeof t, "%d", left_); text(r0 - 24, t0 + h / 2, 0, 28, UB, 1, left_ <= 10 && !asks ? RGB_(255, 214, 30) : WHITE, asks ? 2 : 0, RGB_(120, 50, 0), t); }   /* (the clock) */
    text((l0 + 44 + r0 - (left_ ? 44 : 0)) / 2, t0 + h / 2, r0 - l0 - (left_ ? 108 : 64), 26, EB, 1, ink, asks ? 2 : 0, RGB_(120, 50, 0), said);
}
/* ---- wins --------------------------------------------------------------------------------------- */
#define FLAME_ALL 1.133f   /* (its picture, turned: its size for what there is of it to see, and its foot from its middle) */
#define FLAME_X -0.063f
#define FLAME_Y 0.527f
/* The game's flame, upright, its foot's middle at x, y and `h` high to its tip, and the wins in a row in it. */
static void flame(float x, float y, float h, u32 streak) {
    char t[12];
    float all = h * FLAME_ALL;   /* (its picture is wider than what there is of it to see) */
    picture(SPRITE_FLAME, x + all * FLAME_X, y - all * FLAME_Y, all, all, 0.7853982f, 1);
    snprintf(t, sizeof t, "%u", streak);
    text(x, y - h * 0.2f, h * 0.6f, 26, UB, 1, WHITE, 3, BLACK, t);
}
static void part_middle(int k, float *cx, float *cy) {   /* (as if on the screen: put) */
    int x, y, w, h, mx, my;
    arena_part(k, &x, &y, &w, &h, &mx, &my);
    *cx = (float)(ARENA_BOARD_X + x + mx); *cy = (float)(ARENA_BOARD_Y + y + my);
}
static void slots_paint(void) {
    float x, y;
    part_middle(PART_FREE, &x, &y);   /* (the rim of the game's own chips, faint) */
    if (arena_sprite(SPRITE_RIM)) picture(SPRITE_RIM, x, y, 116, 116, 0, 0.45f); else hoop(x, y, 46, 53, 0, RGBA(47, 62, 70, 120));
    part_middle(PART_SHUT, &x, &y);
    if (arena_sprite(SPRITE_RIM)) picture(SPRITE_RIM, x, y, 116, 116, 0, 0.25f); else hoop(x, y, 46, 53, 0, RGBA(47, 62, 70, 60));
    part_middle(PART_OPEN, &x, &y);
    if (arena_sprite(SPRITE_OWN)) picture(SPRITE_OWN, x, y, 116, 116, 0, 0.8f); else hoop(x, y, 46, 54, 0, ORANGE);
    part_middle(PART_OVER, &x, &y); hoop(x, y, 48, 60, 0, RGB_(255, 226, 20));   /* (not filled: that would lie on the chip in the hand) */
}
static void wins_draw(const ArenaBoard *b) {   /* (one thing a chip: just won, else the flame of a row of wins, else how many, from the first on) */
    for (int i = 0; i < 8; i++) {
        char t[24];
        float x, y, at;
        if (!b->chip[i].on) continue;
        part_middle(PART_CHIP + i, &x, &y);
        if (!b->chip[i].won && b->chip[i].streak >= 3) { flame(x + (float)b->chip[i].side * 58, y + 30, 94, b->chip[i].streak); continue; }
        if (!b->chip[i].won && !b->chip[i].wins) continue;
        at = b->chip[i].low ? y + 72 : y - 47;
        if (b->chip[i].won) { text(x, at, 150, 24, EB, 1, YELLOW, 3, BLACK, "Winner!"); continue; }
        snprintf(t, sizeof t, "%u", b->chip[i].wins);
        picture(SPRITE_MEDAL, x - 14, at, 36, 36, 0, 1);
        text(x + 4, at, 60, 24, EB, 0, WHITE, 3, BLACK, t);
    }
}
/* ---- who is ready ------------------------------------------------------------------------------- */
static const u32 SIDE[2] = {RGB_(226, 40, 36), RGB_(36, 104, 232)};   /* (the game's own colours of its first and second player) */
static void turn(float cx, float cy, float half, u32 col) {   /* (round the chip but for where its name is, with round ends) */
    const float open = ARENA_TURN_OPEN * 6.2831853f, r = ARENA_TURN_R, ex = r * sinf(open), ey = r * cosf(open);
    for (int y = (int)(cy - r - half - 2); y <= (int)(cy + r + half + 2); y++)
        for (int x = (int)(cx - r - half - 2); x <= (int)(cx + r + half + 2); x++) {
            float dx = (float)x + 0.5f - cx, dy = (float)y + 0.5f - cy, off = fabsf(atan2f(dx, dy)) >= open ? fabsf(hypotf(dx, dy) - r) : hypotf(fabsf(dx) - ex, dy - ey), a = half + 0.5f - off;
            if (a > 0) put(x, y, col, a > 1 ? 1 : a);
        }
}
static void ready_paint(void) {   /* (around the chips and below their names: nothing of this lies on them) */
    float x, y;
    part_middle(PART_WAIT, &x, &y);
    turn(x, y, 3.5f, RGBA(255, 255, 255, 235));
    turn(x, y, 1.5f, RGB_(38, 84, 104));
    for (int s = 0; s < 2; s++) {
        part_middle(PART_DONE + s, &x, &y);
        turn(x, y, 6.5f, WHITE);
        turn(x, y, 4.5f, SIDE[s]);
        part_middle(PART_READY + s, &x, &y);
        fill(lean(x - 53, y - 14, 98, 28, 8, 8), WHITE, WHITE, 0, 0);
        fill(lean(x - 50, y - 11.5f, 93, 23, 7, 7), SIDE[s], SIDE[s], 0, 0.10f);
        text(x, y, 84, 23, UB, 1, WHITE, 0, 0, "READY");
    }
}
/* ---- between two rounds (gpu_arena_scene.h) ------------------------------------------------------- */
static void arrow(float x, float y, float r, int up, u32 col) {   /* (its middle; up or down) */
    float d = up ? -1.f : 1.f;
    Quad head = {{x - r, x, x + r, x}, {y, y + d * r, y, y}}, back = {{x + r, x, x - r, x}, {y, y + d * r, y, y}};
    fill(up ? head : back, col, col, 0, 0);
    rect(x - r * 0.36f, up ? y - 1 : y - r * 0.85f, r * 0.72f, r * 0.85f + 1, col);
}
static void crown(float x, float y, float r, u32 col) {
    Quad l = {{x - r, x - r * 0.2f, x + r * 0.2f, x - r * 0.8f}, {y - r * 0.55f, y + r * 0.2f, y + r * 0.5f, y + r * 0.5f}}, m = {{x, x + r * 0.5f, x, x - r * 0.5f}, {y - r * 0.85f, y + r * 0.5f, y + r * 0.5f, y + r * 0.5f}}, q = {{x + r, x + r * 0.8f, x - r * 0.2f, x + r * 0.2f}, {y - r * 0.55f, y + r * 0.5f, y + r * 0.5f, y + r * 0.2f}};
    fill(l, col, col, 0, 0); fill(m, col, col, 0, 0); fill(q, col, col, 0, 0);
    rect(x - r * 0.8f, y + r * 0.6f, r * 1.6f, r * 0.26f, col);
}
static void tags_paint(const ArenaBoard *b) {
    static const struct { const char *says; u32 back, ink; } TAG[] = {
        {"", 0, 0}, {"Up to %u", RGB_(24, 150, 70), WHITE}, {"Down to %u", RGB_(200, 44, 40), WHITE}, {"Stays on top", RGB_(255, 206, 30), RGB_(60, 40, 0)}, {"Stays", SLATE, WHITE},
        {"To the line", RGB_(70, 74, 84), WHITE}, {"Next up", RGB_(24, 96, 214), WHITE}, {"New opponent", RGB_(240, 118, 10), WHITE}, {"No opponent", SLATE, WHITE}, {"To the stands", RGB_(70, 74, 84), WHITE}};
    float x, y;
    for (int i = 0; i < 8; i++) {
        u32 k = b->chip[i].tag, sign = k == TAG_UP || k == TAG_DOWN || k == TAG_TOP;
        char t[40];
        if (!k || k >= sizeof TAG / sizeof *TAG) continue;
        part_middle(PART_TAG + i, &x, &y);
        fill(lean(x - 95, y - 19, 182, 38, 8, 8), WHITE, WHITE, 0, 0);
        fill(lean(x - 91, y - 16, 175, 32, 7, 7), TAG[k].back, TAG[k].back, 0, 0);
        snprintf(t, sizeof t, TAG[k].says, b->chip[i].num);
        if (k == TAG_TOP) crown(x - 70, y - 1, 13, TAG[k].ink);
        else if (sign) arrow(x - 68, y, 13, k == TAG_UP, TAG[k].ink);
        text(sign ? x + 13 : x, y, sign ? 132 : 164, 28, EB, 1, TAG[k].ink, 0, 0, t);
    }
    part_middle(PART_DOT, &x, &y);
    hoop(x, y, 0, 13, 0, RGB_(24, 150, 70)); hoop(x, y, 0, 9, 0, RGB_(120, 226, 130));
}
static void band_paint(const ArenaBoard *b) {   /* (in the place of the game's own band: between two rounds, and while the other fights are waited for) */
    float x, y;
    part_middle(PART_BAND, &x, &y);
    rect(x - 474, y - 35, 948, 70, RGB_(12, 20, 70)); rect(x - 474, y - 35, 948, 3, RGB_(255, 206, 30)); rect(x - 474, y + 32, 948, 3, RGB_(255, 206, 30));
    text(x, y, 900, 38, EB, 1, WHITE, 0, 0, !b->scene ? "Waiting for the other fights" : b->hill ? "Winners go up, losers go down" : "New opponents for the next round");
}
static void hint_draw(void) {   /* (while the chip is held the game shows nothing there) */
    static const char *const KEY[] = {"A", "B"}, *const DOES[] = {"Set down", "Put back"};
    float x, y;
    part_middle(PART_HINT, &x, &y);
    x += 32;
    fill(lean(x - 30, y - 28, 440, 56, 14, 14), RGBA(20, 24, 28, 225), RGBA(20, 24, 28, 225), 0, 0);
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
    if (b->rule < 2) return;
    x = ARENA_TURN_X; y = ARENA_TURN_Y; w = ARENA_TURN_W; h = ARENA_TURN_H;
    rect(x, y, w, h, SLATE);
    rect(x + 4, y + 4, w - 8, h - 8, PALE);
    fill(lean(x + 4, y + 4, 196, h - 8, 0, 25), SLATE, SLATE, 0, 0.10f);
    text(x + 20, y + h / 2, 180, 28, EB, 0, WHITE, 0, 0, "Rotation");
    text(x + 380, y + h / 2, 300, 28, EB, 1, SLATE, 0, 0, b->hill ? "King of the hill" : "Normal");
    button(x + w - 34, y + h / 2, 18, "L", SLATE, WHITE);
}
static void board_paint(const ArenaBoard *b) {
    memset(cv, 0, (size_t)W * H * 4);
    if (b->rule) { row_paint(b); return; }
    for (u32 k = 0; k < b->rings && k < 4; k++) ring_draw(b, (int)k);
    slots_paint();
    wins_draw(b);
    ready_paint();
    band_paint(b);
    if (b->scene) tags_paint(b);
    hint_draw();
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

#ifdef ARENA_BOARD_TEST   /* a picture of it without the game: <out.bmp> <rings> <players> <the slot the held chip is at, or -1> <fights> [art] */
int main(int n, char **a) {
    ArenaBoard b;
    memset(&b, 0, sizeof b);
    if (n < 6 || !arena_board_ready()) return 1;
    b.rings = (u32)atoi(a[2]); if (n > 6) b.art = 1, arena_art_shown = (int)b.rings;
    FILE *lay = getenv("ARENA_LAYOUT_ARC") ? fopen(getenv("ARENA_LAYOUT_ARC"), "rb") : NULL;   /* (the game's, for its small pictures) */
    if (lay) {
        static u8 arc[24 << 20];
        const char *wrong = arena_room_read(arc, fread(arc, 1, sizeof arc, lay));
        fclose(lay);
        if (wrong) puts(wrong);
    }
    for (u32 i = 0; i < (u32)atoi(a[3]) && i / 2 < b.rings; i++) {
        b.chip[i].on = 1; b.chip[i].side = i & 1 ? 1 : -1; b.chip[i].wins = i * 3 % 13; b.chip[i].streak = i % 4 == 1 ? i * 3 % 13 : 0;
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
