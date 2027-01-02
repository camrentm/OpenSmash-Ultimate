/* The launcher's pages in the game's window: gpu_pages.h says what goes where. */
#define _CRT_SECURE_NO_WARNINGS
#include <math.h>
#include <stddef.h>
#include <stdio.h>
#include <stdlib.h>
#include <string.h>

#include "gpu_overlay.h"
#include "gpu_pages.h"
#include "host.h"

#ifdef __APPLE__   /* (its overlay draws no pictures yet) */
int pages_here(void) { return 0; }
int pages_open(int at, u32 match) { (void)at; (void)match; return 0; }
void pages_close(int match) { (void)match; }
int pages_up(void) { return 0; }
int pages_leaving(void) { return 0; }
void pages_cut(void) {}
float pages_dark(void) { return 0; }
int pages_picture(void) { return 0; }
int pages_frame(const PadInfo pads[PAD_SLOTS], int *value) { (void)pads; (void)value; return 0; }
int pages_waiting(void) { return 0; }
void pages_draw(float w, float h) { (void)w; (void)h; }
void pages_key(int vk, int down, int repeat, int mods) { (void)vk; (void)down; (void)repeat; (void)mods; }
void pages_char(unsigned c) { (void)c; }
void pages_value_now(int which, int now, int can) { (void)which; (void)now; (void)can; }
int pages_value_asked(int which) { (void)which; return -1; }
void pages_mouse(i32 x, i32 y, int what) { (void)x; (void)y; (void)what; }
#else
#ifndef _WIN32
#include <errno.h>
#include <fcntl.h>
#include <sys/mman.h>
#include <sys/socket.h>
#include <sys/un.h>
#include <unistd.h>
#endif

_Static_assert(sizeof(PagesPad) == 192 && offsetof(PagesShared, ways) == 40 && offsetof(PagesShared, values) == 44 && offsetof(PagesShared, value) == 48 && offsetof(PagesShared, match) == 112 && offsetof(PagesShared, pad) == 256 && offsetof(PagesShared, order) == 1792 &&
               sizeof(PagesShared) <= PAGES_PIXELS && sizeof(PagesNote) == 16 && sizeof(PagesOrder) == 16, "as GamePages.cs reads them");

static PagesShared *mem;
static volatile LONG state;               /* 0 not looked yet, 1 here, -1 not */
static volatile LONG open_;
static LONG orders_done;
static int shown = -1;                    /* the picture the game shows; -1 none since they opened */
static int fresh;                         /* a picture came since they opened (while an old one leaves, shown is set without it) */
/* Their coming and going (the renderer's thread; the game's thread asks for `going`): how dark the game is and how far in the
 * picture is, 0..1, before ease(). */
#define MOST_MS 40.0f                     /* (a present counts as no longer than this: more than one of 30 a second) */
#define FIRST_MS (1000.0f / 60)
#define SLIDE 0.03f                       /* how far above its place the picture starts, of the window's height */
static float dark, in;
static volatile LONG going;               /* closed, and still to be seen */
static int dark_most = PAGES_DARK;        /* (of the pages that are open or leaving) */
static u64 opened, stepped;
static LONG mine;                         /* the picture's number that is the game's to hold */
static unsigned version;                  /* (ovl_image's: the news' own count from 1, these have the top bit) */
static int pic_w, pic_h;                  /* the picture's place, as drawn last */
static SRWLOCK pipe_lock = SRWLOCK_INIT;  /* (the window's thread and the renderer's both write) */

#ifdef _WIN32
static HANDLE pipe_ = INVALID_HANDLE_VALUE;
static int connect_to(const char *file, const char *name) {
    HANDLE m = OpenFileMappingA(FILE_MAP_READ | FILE_MAP_WRITE, FALSE, file);
    if (!m) return 0;
    mem = MapViewOfFile(m, FILE_MAP_READ | FILE_MAP_WRITE, 0, 0, PAGES_SIZE);
    CloseHandle(m);   /* (the view keeps it) */
    if (!mem) return 0;
    char path[300];
    snprintf(path, sizeof path, "\\\\.\\pipe\\%s", name);
    pipe_ = CreateFileA(path, GENERIC_WRITE, 0, NULL, OPEN_EXISTING, SECURITY_SQOS_PRESENT | SECURITY_IDENTIFICATION, NULL);
    DWORD mode = PIPE_READMODE_BYTE | PIPE_NOWAIT;
    if (pipe_ != INVALID_HANDLE_VALUE && !SetNamedPipeHandleState(pipe_, &mode, NULL, NULL)) { CloseHandle(pipe_); pipe_ = INVALID_HANDLE_VALUE; }
    return pipe_ != INVALID_HANDLE_VALUE;
}
/* 1 sent, 0 no room now, -1 nobody there any more */
static int put(const PagesNote *n) {
    DWORD done = 0;
    if (!WriteFile(pipe_, n, sizeof *n, &done, NULL)) return -1;
    return done == sizeof *n;
}
#else
static int pipe_ = -1;
static int connect_to(const char *file, const char *name) {
    int f = open(file, O_RDWR | O_CLOEXEC);
    if (f < 0) return 0;
    void *m = lseek(f, 0, SEEK_END) >= PAGES_SIZE ? mmap(NULL, PAGES_SIZE, PROT_READ | PROT_WRITE, MAP_SHARED, f, 0) : MAP_FAILED;
    close(f);
    if (m == MAP_FAILED) return 0;
    mem = m;
    struct sockaddr_un a = {.sun_family = AF_UNIX};
    if (snprintf(a.sun_path, sizeof a.sun_path, "%s", name) >= (int)sizeof a.sun_path) return 0;
    pipe_ = socket(AF_UNIX, SOCK_STREAM | SOCK_CLOEXEC, 0);
    if (pipe_ >= 0 && connect(pipe_, (struct sockaddr *)&a, sizeof a)) { close(pipe_); pipe_ = -1; }
    return pipe_ >= 0;
}
static int put(const PagesNote *n) {
    ssize_t k = send(pipe_, n, sizeof *n, MSG_DONTWAIT | MSG_NOSIGNAL);
    if (k < 0) return errno == EAGAIN || errno == EWOULDBLOCK || errno == EINTR ? 0 : -1;
    return k == sizeof *n ? 1 : -1;   /* (a part of one: what follows would be read wrong. A local socket takes 16 bytes whole or not) */
}
#endif

static void look(void) {   /* (the renderer's thread, once) */
    const char *e = getenv("SSBU_PAGES"), *bar = e ? strchr(e, '|') : NULL;
    if (!bar) { state = -1; return; }
    char file[1024];
    snprintf(file, sizeof file, "%.*s", (int)(bar - e), e);
    if (!connect_to(file, bar + 1) || mem->magic != PAGES_MAGIC || mem->version != PAGES_VERSION) {
        fprintf(stderr, "[pages] the launcher's pages can't be reached: the settings menu as before\n");
        state = -1;
        return;
    }
    orders_done = mem->orders;
    mine = 2;   /* (the launcher fills 0 first; 1 is in the middle) */
    state = 1;
    fprintf(stderr, "[pages] the launcher's pages are here\n");
}

static void note(u32 what, i32 a, i32 b, i32 c) {
    if (state != 1) return;
    PagesNote n = {what, a, b, c};
    AcquireSRWLockExclusive(&pipe_lock);
    int r = state == 1 ? put(&n) : 1;
    ReleaseSRWLockExclusive(&pipe_lock);
    if (r >= 0) return;
    InterlockedExchange(&state, -1);
    if (open_) InterlockedExchange(&going, 1);   /* (their last picture, still in this memory, leaves as when they are closed) */
    InterlockedExchange(&open_, 0);
    fprintf(stderr, "[pages] the launcher is gone: the settings menu as before\n");
}

int pages_here(void) { return state == 1; }
int pages_up(void) { return open_ != 0; }
int pages_leaving(void) { return going != 0; }

/* The news window's curve (gpu_menu.c news_close_ease): slow at both ends. The amounts it is taken of go up and down evenly, so
 * pages opened again as they leave, or closed as they come, turn round from where they are without a jump. */
static float ease(float u) { return u * u * (3 - 2 * u); }
float pages_dark(void) { return ease(dark); }
int pages_picture(void) { return shown >= 0 && in > 0; }

static float toward(float at, int up, float by) {
    at += up ? by : -by;
    return at < 0 ? 0 : at > 1 ? 1 : at;
}

/* One present further. By the clock, so 30 presents a second take as long as 60; but one that came late (the first picture's
 * texture being made, a hitch of the game's) counts as MOST_MS, or a fade would be over before anybody saw it. */
static void step(void) {
    if (!open_ && !going) return;
    u64 now = rt_now_ns();
    float ms = (float)(now - stepped) / 1e6f, by = (ms > MOST_MS ? MOST_MS : ms) / PAGES_FADE_MS;
    stepped = now;
    dark = toward(dark, open_ != 0, by);
    in = toward(in, open_ && fresh, by);
    if (!open_ && dark <= 0 && in <= 0) pages_cut();
}

void pages_cut(void) {
    if (open_) return;
    dark = in = 0;
    shown = -1;
    InterlockedExchange(&going, 0);
}

/* The game's own values: between its thread and the renderer's, one word each. */
static volatile LONG value_is[PAGES_VALUES];      /* now << 1 | can */
static volatile LONG value_wanted[PAGES_VALUES];  /* + 1; 0 nothing */
void pages_value_now(int which, int now, int can) { InterlockedExchange(&value_is[which], (LONG)now << 1 | (can != 0)); }
int pages_value_asked(int which) { return value_wanted[which] ? (int)InterlockedExchange(&value_wanted[which], 0) - 1 : -1; }
static void values_told(void) {
    for (int i = 0; i < PAGES_VALUES; i++) {
        const LONG v = value_is[i];
        mem->value[i].now = v >> 1;
        mem->value[i].can = v & 1;
    }
    mem->values = PAGES_VALUES;
}

/* The game's own screens that can be gone to from pages opened by `at`: the one behind the tile of Options that opened them, which is still the
 * picked one under them. From anywhere else the game is not in Options, or on another tile. */
static u32 ways_from(int at) {
    static const struct { u8 entry, screen; } TILES[] = {{9, PAGES_SCREEN_CONTROLS}, {8, PAGES_SCREEN_BRIGHTNESS}, {10, PAGES_SCREEN_ONLINE}};
    for (u32 i = 0; i < sizeof TILES / sizeof *TILES; i++)
        if (at == PAGES_AT_ENTRY + TILES[i].entry) return 1u << (TILES[i].screen - 1);
    return 0;
}

int pages_open(int at, u32 match) {
    if (state != 1) return 0;
    if (open_) return 1;
    if (!going) shown = -1;   /* (else the last picture goes on leaving until a new one is there) */
    fresh = 0;
    opened = stepped = rt_now_ns();
    dark = toward(dark, 1, FIRST_MS / PAGES_FADE_MS);   /* (the frame that asked darkens already) */
    /* (a picture finished as they were closed the last time is not what they open on) */
    InterlockedAnd(&mem->middle, ~(LONG)PAGES_FRESH);
    InterlockedExchange(&open_, 1);
    InterlockedExchange(&going, 0);
    dark_most = at == PAGES_AT_ENTRY + 14 ? PAGES_DARK_MATCH : PAGES_DARK;
    mem->ways = ways_from(at);
    mem->match = match;
    values_told();
    MemoryBarrier();
    note(PAGES_NOTE_OPEN, pic_w, pic_h, at);
    if (!open_) { pages_cut(); return 0; }   /* (nobody there any more: the settings menu, at once) */
    fprintf(stderr, "[pages] open\n");
    return 1;
}

void pages_close(int match) {
    if (!open_) return;
    InterlockedExchange(&going, 1);   /* (first: the game must not see a moment of neither) */
    if (!InterlockedExchange(&open_, 0)) return;   /* (the launcher went just now: leaving already) */
    note(PAGES_NOTE_CLOSED, match, 0, 0);
    fprintf(stderr, "[pages] closed%s\n", match ? ": a match begins" : "");
    dark = toward(dark, 0, FIRST_MS / PAGES_FADE_MS);   /* (this frame already is less than the one before) */
    in = toward(in, 0, FIRST_MS / PAGES_FADE_MS);
    if (match) pages_cut();
}

int pages_waiting(void) { return open_ && !fresh && rt_now_ns() - opened > 3000000000ull; }

int pages_frame(const PadInfo pads[PAD_SLOTS], int *value) {
    if (!state) look();
    step();
    if (state != 1) return 0;
    if (open_) {
        for (int i = 0; i < PAGES_PADS && i < PAD_SLOTS; i++) {   /* (read there once a frame: a value that is half new is put right by the next) */
            PagesPad *o = &mem->pad[i];
            const PadInfo *p = &pads[i];
            if (p->connected) {
                if (!o->connected || strcmp(o->guid, p->guid) || strcmp(o->name, p->name)) {
                    o->connected = 0;
                    snprintf(o->name, sizeof o->name, "%s", p->name);
                    snprintf(o->type, sizeof o->type, "%s", p->type);
                    snprintf(o->guid, sizeof o->guid, "%s", p->guid);
                }
                o->raw = p->raw;
                memcpy(o->axis, p->axis, sizeof o->axis);
            }
            MemoryBarrier();
            o->connected = p->connected != 0;
        }
        values_told();
        MemoryBarrier();
        note(PAGES_NOTE_FRAME, pic_w, pic_h, 0);
    }
    LONG n = mem->orders;
    if (n == orders_done) return 0;
    if ((u32)(n - orders_done) > PAGES_ORDERS) orders_done = n - PAGES_ORDERS;
    MemoryBarrier();
    while (orders_done != n) {
        const volatile PagesOrder *o = &mem->order[(u32)orders_done % PAGES_ORDERS];
        int what = (int)o->what, a = o->a, b = o->b;
        orders_done++;
        if (what != PAGES_ORDER_GAME_VALUE) { *value = a; return what; }
        if (a >= 0 && a < PAGES_VALUES && b >= 0 && b <= 0xffff) InterlockedExchange(&value_wanted[a], b + 1);   /* (a slider sends many: the last one counts) */
    }
    return 0;
}

void pages_draw(float w, float h) {
    pic_w = (int)w;
    pic_h = (int)h;
    if (!open_ && !going) return;
    if (open_ && mem->middle & PAGES_FRESH) {   /* (once closed, the picture held stays the last) */
        LONG was = InterlockedExchange(&mem->middle, mine) & 3;
        if (was <= 2) {
            mine = was;
            shown = (int)was;
            version = (version + 1) | 0x80000000u;
            if (!fresh) {
                fresh = 1;
                in = toward(in, 1, FIRST_MS / PAGES_FADE_MS);
                fprintf(stderr, "[pages] the first picture after %u ms\n", (unsigned)((rt_now_ns() - opened) / 1000000));
            }
        }
    }
    /* the game darkens from the first frame on, and stays dark behind the picture: a page may let it through */
    ovl_rect(0, 0, w, h, OVL_RGBA(0, 0, 0, (unsigned)(ease(dark) * (float)dark_most + 0.5f)));
    if (!pages_picture()) return;
    int iw = mem->picture[shown].w, ih = mem->picture[shown].h;
    if (iw <= 0 || ih <= 0 || iw > PAGES_W || ih > PAGES_H) return;
    float k = w / (float)iw < h / (float)ih ? w / (float)iw : h / (float)ih, dw = (float)iw * k, dh = (float)ih * k;
    float x = floorf((w - dw) / 2), y = floorf((h - dh) / 2), a = ease(in);
    unsigned black = OVL_RGBA(0, 0, 0, (unsigned)(a * 255 + 0.5f));   /* (a wider picture: black beside the pages) */
    if (x > 0) { ovl_rect(0, 0, x, h, black); ovl_rect(x + dw, 0, w - x - dw, h, black); }
    if (y > 0) { ovl_rect(0, 0, w, y, black); ovl_rect(0, y + dh, w, h - y - dh, black); }
    /* (it comes a little way down into its place and leaves the same way, as the news window does: gpu_menu.c news_slide) */
    ovl_page((const unsigned char *)mem + PAGES_PIXELS + (size_t)shown * PAGES_PICTURE, (unsigned)iw, (unsigned)ih, version,
             x, y - (1 - a) * SLIDE * h, dw, dh, a);
}

void pages_key(int vk, int down, int repeat, int mods) { if (open_) note(PAGES_NOTE_KEY, vk, down ? repeat ? 2 : 1 : 0, mods); }
void pages_char(unsigned c) { if (open_ && c >= 32 && c != 127) note(PAGES_NOTE_CHAR, (i32)c, 0, 0); }
void pages_mouse(i32 x, i32 y, int what) { if (open_) note(PAGES_NOTE_MOUSE, x, y, what); }
#endif
