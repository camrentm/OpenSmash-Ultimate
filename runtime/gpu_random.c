/* Random's page over the fighter select, drawn out of the player's own game (gpu_random.h, hle_random_pool.c): its layouts, pictures, letters
 * and sounds are read out of their data.arc while the game runs, on a thread of its own, and none of it is kept on the disk. data.arc's
 * file table is read as tools/arc.py reads it. What is drawn is one picture, the overlay's one a frame; the thread that presents only puts
 * parts of it on the screen. 20 s without the page or a list: the thread ends, and what it read goes. */
#include <math.h>
#include <stdarg.h>
#include <stdio.h>
#include <stdlib.h>
#include <string.h>

#include "host.h"
#include "gpu_random.h"
#include "set_menu_sound.h"

#ifdef __APPLE__   /* (its overlay draws no pictures yet, and tex_decode.c is not in its build: Random stays the game's own there) */
void set_random_show(const SetRandom *n, const SetRandomNow *now, int tag, int open) { (void)n; (void)now; (void)tag; (void)open; }
int set_random_there(void) { return 0; }
int set_random_up(void) { return 0; }
int set_random_draw(float w, float h) { (void)w; (void)h; return 0; }
void set_random_theirs(const SetRandomTheirs *n) { (void)n; }
int set_random_card_up(void) { return 0; }
int set_random_card_draw(float w, float h) { (void)w; (void)h; return 0; }
#else
#include "zstd_read.h"

int rom_arc_read(u64 at, void *buf, u64 size);   /* (hle_fs.c) data.arc's bytes, 0 when they can't be read */
int tex_decode_rgba8(int nvn_format, const void *src, int w, int h, uint8_t *dst);   /* (ssbu-recomp/runtime/tex_decode.c) */
size_t tex_bl_size(int wbytes, int hrows, int depth, int bh_log2, int bd_log2);
void tex_bl_to_linear(void *dst, const void *src, int wbytes, int hrows, int depth, int bh_log2, int bd_log2);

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

static u64 path_hash(const char *s) {   /* (hash40: the CRC-32, the length over it) */
    u32 c = ~0u;
    u64 n = 0;
    for (; s[n]; n++) {
        c ^= (u8)s[n];
        for (int k = 0; k < 8; k++) c = c >> 1 ^ (c & 1 ? 0xEDB88320u : 0);
    }
    return (u64)(u32)~c | n << 32;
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
static u8 *arc_file(const ArcTable *a, const char *path, u64 *size) { return arc_hashed(a, path_hash(path), size); }

#include "gpu_overlay.h"
#include "ui_utf8.h"
#include "net_discord_core.h"
#include "game_ui.h"

#define PAGE_IDLE_MS 20000
/* The game's three fonts by their paths' hashes in data.arc's table: the paths themselves are not known. */
static const u64 FONT[3] = {0x2D24073D3Aull, 0x2C46F6BB68ull, 0x2D58BC0C11ull};
enum { LAY_BACK, LAY_FIGHTERS, LAY_TITLE, LAYS };
enum { ARC_BACK, ARC_FIGHTERS, ARC_BASE, ARCS };
static const char *const LAYOUT_ARC[ARCS] = {"ui/layout/menu/select_bg/select_bg/layout.arc", "ui/layout/menu/chara_select/chara_select/layout.arc",
                                             "ui/layout/menu/chara_select_base/chara_select_base/layout.arc"};
static const struct { u8 arc; const char *name; } LAYOUT[LAYS] = {{ARC_BACK, "select_bg"}, {ARC_FIGHTERS, "chara_select"}, {ARC_BASE, "chara_select_base_btn3_02"}};

static SRWLOCK page_lock = SRWLOCK_INIT;
static struct { int alive, bad; ULONGLONG asked; } page;   /* (page_lock) its thread runs; it can't */
static struct { ArcTable table; GuiArc arc[ARCS]; GuiLay lay[LAYS]; } pg;   /* (its thread) */
#define LAY(i) (&pg.lay[i])

static u8 *page_file(u64 *n, const char *form, ...) {   /* ui/replace/..., or an update's */
    static const char *const FOLDER[] = {"replace", "replace_patch"};
    char name[100], path[140];
    va_list v;
    va_start(v, form);
    vsnprintf(name, sizeof name, form, v);
    va_end(v);
    u8 *b = NULL;
    for (int i = 0; !b && i < 2; i++) {
        snprintf(path, sizeof path, "ui/%s/%s.bntx", FOLDER[i], name);
        b = arc_file(&pg.table, path, n);
    }
    return b;
}
static void page_picture(GuiTex *t, u8 *b, u64 n) { gui_picture(b, n, NULL, t); free(b); }
static GuiArc *page_arc(int i) {
    GuiArc *a = &pg.arc[i];
    if (!a->b) a->b = arc_file(&pg.table, LAYOUT_ARC[i], &a->n);
    return a;
}
static int page_lay(int i) {
    if (LAY(i)->pane) return 1;
    GuiArc *a = page_arc(LAYOUT[i].arc);
    if (a->b && gui_open(LAY(i), a, LAYOUT[i].name)) return 1;
    fprintf(stderr, "[random] the game's layout %s can't be read\n", LAYOUT[i].name);
    return 0;
}
static const char *page_open(void) {   /* NULL, or what is wrong */
    const char *wrong = arc_open(&pg.table);
    if (wrong) return wrong;
    for (int i = 0; i < 3; i++) {
        if (face_state[i]) continue;
        u64 n = 0;
        Face f = {.d = arc_hashed(&pg.table, FONT[i], &n)};
        f.n = (size_t)n;
        if (!f.d || !face_read(&f, 1)) {
            if (i == FACE_ULTRA) { face_state[i] = -1; continue; }   /* (then in the next thickest) */
            return "the game's font can't be read";
        }
        face[i] = f; face_state[i] = 1;
    }
    return page_lay(LAY_BACK) ? NULL : "a layout is missing";
}
static void page_close(void) {
    for (int i = 0; i < LAYS; i++) gui_free(LAY(i));
    for (int i = 0; i < ARCS; i++) {
        for (int j = 0; j < pg.arc[i].texes; j++) free(pg.arc[i].tex[j].t.px);
        free(pg.arc[i].b);
    }
    free(pg.table.t);
    memset(&pg, 0, sizeof pg);
}
static const char *page_named(const char *t) {   /* (as the game writes it: the lists' names are plain letters) */
    static char out[80];
    snprintf(out, sizeof out, "%s%s", strncmp(t, "Pokemon", 7) ? "" : "Pok\xC3\xA9mon", strncmp(t, "Pokemon", 7) ? t : t + 7);
    return out;
}

static void page_fighter_at(int i, int count, float *x, float *y) {   /* (a last row that isn't full: in the middle, as the game's) */
    int rows = (count + SET_RANDOM_COLUMNS - 1) / SET_RANDOM_COLUMNS, row = i / SET_RANDOM_COLUMNS, in = row == rows - 1 ? count - row * SET_RANDOM_COLUMNS : SET_RANDOM_COLUMNS;
    *x = ((float)(i % SET_RANDOM_COLUMNS) - (float)(in - 1) / 2) * 144;
    *y = 169 + ((float)(rows - 1) / 2 - (float)row) * 82;
}
typedef struct { float r, g, b; } Paint;
static Paint paint(unsigned rgb) {   /* 0xRRGGBB, linear */
    return (Paint){(float)gui_linear[rgb >> 16 & 255] / 65535, (float)gui_linear[rgb >> 8 & 255] / 65535, (float)gui_linear[rgb & 255] / 65535};
}
static unsigned letters(unsigned rgb) { return (rgb & 255) << 16 | (rgb & 0xFF00) | (rgb >> 16 & 255); }   /* (gui_text's order) */

/* How much of each pixel lies in the outline xy (n corners, `at`'s units), 0..1; to free */
static float *shape_in(const GuiCanvas *c, GuiAt at, const float *xy, int n) {
    Ink ink = {calloc((size_t)(c->w + 2) * (size_t)c->h, sizeof(float)), c->w, c->h};
    if (!ink.a) return NULL;
    for (int i = 0; i < n; i++) {
        const float *p = xy + 2 * i, *q = xy + 2 * ((i + 1) % n);
        ink_line(&ink, at.a * p[0] + at.c * p[1] + at.x, at.b * p[0] + at.d * p[1] + at.y, at.a * q[0] + at.c * q[1] + at.x, at.b * q[0] + at.d * q[1] + at.y);
    }
    for (int y = 0; y < c->h; y++) {
        const float *row = ink.a + (size_t)y * (size_t)(c->w + 2);
        float *to = ink.a + (size_t)y * (size_t)c->w, sum = 0;   /* (never ahead of what is read) */
        for (int x = 0; x < c->w; x++) { sum += row[x]; float a = fabsf(sum); to[x] = a > 1 ? 1 : a; }
    }
    return ink.a;
}
static void shape(const GuiCanvas *c, GuiAt at, const float *xy, int n, unsigned rgb) {
    float *in = shape_in(c, at, xy, n);
    Paint p = paint(rgb);
    for (size_t i = 0; in && i < (size_t)c->w * (size_t)c->h; i++) gui_put(c->px + i * 4, &p.r, in[i], 0);
    free(in);
}
#define SHAPE(c, at, rgb, ...) do { const float xy_[] = {__VA_ARGS__}; shape(c, at, xy_, (int)(sizeof xy_ / sizeof *xy_ / 2), rgb); } while (0)
static void page_wake(void);
#include "gpu_random_page.h"

static void menu_sounds_step(void) {   /* (its thread, once) */
    static int tried;
    if (tried || !set_menu_sounds_wanted()) return;
    tried = 1;
    ULONGLONG start = GetTickCount64();
    u64 n = 0, m = 0;
    u8 *a = arc_file(&pg.table, "sound/bank/common/se_common.nus3audio", &n), *b = arc_file(&pg.table, "sound/bank/common/se_common.nus3bank", &m);
    int there = set_menu_sounds_read(a, n, b, m);
    fprintf(stderr, "[random] the menu's sounds: %d of %d, read in %llu ms\n", there, MENU_SOUNDS, GetTickCount64() - start);
    free(a); free(b);
}
static DWORD WINAPI page_run(LPVOID unused) {
    (void)unused;
    SetThreadPriority(GetCurrentThread(), THREAD_PRIORITY_BELOW_NORMAL);
    ULONGLONG start = GetTickCount64();
    gui_tables();
    const char *wrong = page_open();
    if (wrong) fprintf(stderr, "[random] the page can't be drawn (%s): Random stays as it was last set\n", wrong);
    else fprintf(stderr, "[random] the game's fighter select is read in %.1f s\n", (double)(GetTickCount64() - start) / 1000.0);
    for (;;) {
        if (!wrong) { random_step(); random_card_step(); menu_sounds_step(); }
        AcquireSRWLockExclusive(&page_lock);
        if (wrong) page.bad = 1;         /* (it stays so while the program runs) */
        if (wrong || GetTickCount64() - page.asked > PAGE_IDLE_MS) {
            page.alive = 0;
            random_free();
            random_card_free();
            page_close();
            ReleaseSRWLockExclusive(&page_lock);
            return 0;
        }
        ReleaseSRWLockExclusive(&page_lock);
        Sleep(4);
    }
}
static void page_wake(void) {   /* (page_lock held) */
    page.asked = GetTickCount64();
    if (page.alive || page.bad) return;
    HANDLE t = CreateThread(NULL, 0, page_run, NULL, 0, NULL);
    if (t) { page.alive = 1; CloseHandle(t); }
    else page.bad = 1;
}
#endif

int random_overlay_shown(void) { return set_random_up() || set_random_card_up(); }
void random_overlay_draw(float w, float h) {   /* (one picture a frame: the page, the other player's list, the tag) */
    if (set_random_up() == 2 && set_random_draw(w, h)) return;
    if (set_random_card_draw(w, h)) return;
    if (set_random_up()) set_random_draw(w, h);
}
