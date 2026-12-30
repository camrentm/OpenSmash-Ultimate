/* The launcher's pages in the game's window: gpu_pages.h says what goes where. */
#define _CRT_SECURE_NO_WARNINGS
#include <math.h>
#include <stddef.h>
#include <stdio.h>
#include <stdlib.h>
#include <string.h>

#include "gpu_overlay.h"
#include "gpu_pages.h"

#ifdef __APPLE__   /* (its overlay draws no pictures yet) */
int pages_here(void) { return 0; }
int pages_open(int at) { (void)at; return 0; }
void pages_close(int match) { (void)match; }
int pages_up(void) { return 0; }
int pages_frame(const PadInfo pads[PAD_SLOTS]) { (void)pads; return 0; }
int pages_waiting(void) { return 0; }
void pages_draw(float w, float h) { (void)w; (void)h; }
void pages_key(int vk, int down, int repeat, int mods) { (void)vk; (void)down; (void)repeat; (void)mods; }
void pages_char(unsigned c) { (void)c; }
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

_Static_assert(sizeof(PagesPad) == 192 && offsetof(PagesShared, pad) == 256 && offsetof(PagesShared, order) == 1792 &&
               sizeof(PagesShared) <= PAGES_PIXELS && sizeof(PagesNote) == 16 && sizeof(PagesOrder) == 16, "as GamePages.cs reads them");

static PagesShared *mem;
static volatile LONG state;               /* 0 not looked yet, 1 here, -1 not */
static volatile LONG open_;
static LONG orders_done;
static int shown = -1;                    /* the picture the game holds; -1 none since they opened */
static LONG mine;                         /* the picture's number that is the game's to hold */
static unsigned version;                  /* (ovl_image's: the news' own count from 1, these have the top bit) */
static ULONGLONG opened_at, shown_at;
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
    InterlockedExchange(&open_, 0);
    fprintf(stderr, "[pages] the launcher is gone: the settings menu as before\n");
}

int pages_here(void) { return state == 1; }
int pages_up(void) { return open_ != 0; }

int pages_open(int at) {
    if (state != 1) return 0;
    if (open_) return 1;
    shown = -1;
    opened_at = GetTickCount64();
    /* (a picture finished as they were closed the last time is not what they open on) */
    mine = InterlockedExchange(&mem->middle, mine) & 3;
    if (mine > 2) mine = 2;
    InterlockedExchange(&open_, 1);
    note(PAGES_NOTE_OPEN, pic_w, pic_h, at);
    fprintf(stderr, "[pages] open\n");
    return open_ != 0;
}

void pages_close(int match) {
    if (!InterlockedExchange(&open_, 0)) return;
    note(PAGES_NOTE_CLOSED, match, 0, 0);
    fprintf(stderr, "[pages] closed%s\n", match ? ": a match begins" : "");
}

int pages_waiting(void) { return open_ && shown < 0 && GetTickCount64() - opened_at > 3000; }

int pages_frame(const PadInfo pads[PAD_SLOTS]) {
    if (!state) look();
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
        note(PAGES_NOTE_FRAME, pic_w, pic_h, 0);
    }
    LONG n = mem->orders;
    if (n == orders_done) return 0;
    if ((u32)(n - orders_done) > PAGES_ORDERS) orders_done = n - PAGES_ORDERS;
    MemoryBarrier();
    int what = (int)mem->order[(u32)orders_done % PAGES_ORDERS].what;
    orders_done++;
    return what;
}

void pages_draw(float w, float h) {
    pic_w = (int)w;
    pic_h = (int)h;
    if (!open_ || state != 1) return;
    ULONGLONG now = GetTickCount64();
    if (mem->middle & PAGES_FRESH) {
        LONG was = InterlockedExchange(&mem->middle, mine) & 3;
        if (was <= 2) {
            mine = was;
            if (shown < 0) shown_at = now;
            shown = (int)was;
            version = (version + 1) | 0x80000000u;
        }
    }
    /* the game darkens until the first picture is there, which then comes in over it: a launcher that rested needs a moment */
    float dark = (float)(now - opened_at) / 160.0f, in = shown < 0 ? 0 : (float)(now - shown_at) / 120.0f;
    dark = dark > 1 ? 1 : dark;
    in = in > 1 ? 1 : in;
    if (in < 1) ovl_rect(0, 0, w, h, OVL_RGBA(0, 0, 0, (unsigned)(dark * 200)));
    if (shown < 0) return;
    int iw = mem->picture[shown].w, ih = mem->picture[shown].h;
    if (iw <= 0 || ih <= 0 || iw > PAGES_W || ih > PAGES_H) return;
    float k = w / (float)iw < h / (float)ih ? w / (float)iw : h / (float)ih, dw = (float)iw * k, dh = (float)ih * k;
    float x = floorf((w - dw) / 2), y = floorf((h - dh) / 2);
    if (in >= 1) {   /* (a wider picture: black beside the pages) */
        if (x > 0) { ovl_rect(0, 0, x, h, OVL_RGBA(0, 0, 0, 255)); ovl_rect(x + dw, 0, w - x - dw, h, OVL_RGBA(0, 0, 0, 255)); }
        if (y > 0) { ovl_rect(0, 0, w, y, OVL_RGBA(0, 0, 0, 255)); ovl_rect(0, y + dh, w, h - y - dh, OVL_RGBA(0, 0, 0, 255)); }
    }
    ovl_image_tint((const unsigned char *)mem + PAGES_PIXELS + (size_t)shown * PAGES_PICTURE, (unsigned)iw, (unsigned)ih, version, 0, 0,
                   (float)iw, (float)ih, x, y, dw, dh, OVL_RGBA(255, 255, 255, (unsigned)(in * 255)), in < 1);   /* (then under the quads: a message stays readable) */
}

void pages_key(int vk, int down, int repeat, int mods) { if (open_) note(PAGES_NOTE_KEY, vk, down ? repeat ? 2 : 1 : 0, mods); }
void pages_char(unsigned c) { if (open_ && c >= 32 && c != 127) note(PAGES_NOTE_CHAR, (i32)c, 0, 0); }
void pages_mouse(i32 x, i32 y, int what) { if (open_) note(PAGES_NOTE_MOUSE, x, y, what); }
#endif
