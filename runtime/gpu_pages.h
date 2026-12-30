/* The launcher's pages inside the game's window (gpu_pages.c).
 *
 * The launcher (OpenSmash.Avalonia) starts the game and stays behind it. With SSBU_PAGES set it draws its own pages, the same
 * ones as in its window, into memory that both have open, and the game shows them over its picture as the settings menu is
 * shown (ovl_image). Controllers, keys and the mouse go the other way. So Settings, Controls, Mods, Profile, Replays and News
 * are there in the game with nothing rewritten, and nothing of them runs while they are closed.
 *
 * SSBU_PAGES=<memory>|<pipe>: set by the launcher (OpenSmash.Avalonia/GamePages.cs, whose numbers must equal these).
 *   the memory        (Windows: a named section; elsewhere a file) PAGES_SIZE bytes: PagesShared, then three pictures (RGBA, w * 4 bytes a line). The launcher fills one
 *                     while the game shows another; the third is the newest finished one, and they change hands by an
 *                     exchange of `middle`.
 *   the pipe          game to launcher, PagesNote after PagesNote (a Windows named pipe; elsewhere a Unix socket). Written
 *                     without ever waiting: a launcher that hangs costs pages, never a frame.
 * Without it, or once the launcher is gone, the settings menu (gpu_menu.c) opens as before. macOS: not yet (its overlay draws
 * no pictures: macos/gpu_metal_overlay.m). */
#pragma once
#include "pad.h"

enum { PAGES_MAGIC = 0x4750534F, PAGES_VERSION = 1, PAGES_W = 2560, PAGES_H = 1440, PAGES_PADS = 8, PAGES_ORDERS = 32,
       PAGES_PIXELS = 8192, PAGES_PICTURE = PAGES_W * PAGES_H * 4, PAGES_SIZE = PAGES_PIXELS + 3 * PAGES_PICTURE };

enum { PAGES_FRESH = 4 };   /* (middle's flag: finished since the game last took one) */
typedef struct PagesPad {   /* 192 bytes */
    char name[96], type[24], guid[40];
    u32 connected, raw;     /* raw: PadInfo's */
    i32 axis[4];            /* lx, ly, rx, ry as SDL gives them (+y down) */
    u32 spare[2];
} PagesPad;
typedef struct PagesOrder { u32 what; i32 a, b, spare; } PagesOrder;
typedef struct PagesShared {
    u32 magic, version;
    volatile LONG middle;                 /* a picture's number, | PAGES_FRESH */
    volatile LONG orders;                 /* how many orders the launcher has written, ever */
    struct { i32 w, h; } picture[3];
    u32 spare[54];
    PagesPad pad[PAGES_PADS];             /* at 256 */
    PagesOrder order[PAGES_ORDERS];       /* at 1792: order n lies in n % PAGES_ORDERS */
} PagesShared;

/* game to launcher */
enum { PAGES_NOTE_OPEN = 1,   /* a, b: the picture's size; c: PAGES_AT_* */
       PAGES_NOTE_CLOSED,     /* the game took them away (a: 1 because a match begins) */
       PAGES_NOTE_FRAME,      /* the game showed a frame while they are open: a, b the size */
       PAGES_NOTE_KEY,        /* a: a Windows virtual-key code; b: 1 down, 2 held (repeated), 0 up; c: 1 Shift, 2 Ctrl, 4 Alt */
       PAGES_NOTE_CHAR,       /* a: a typed character's code point */
       PAGES_NOTE_MOUSE };    /* a, b: the place, 0..65535 of the picture; c: 0 moved, 1 left down, 2 left up, 3 right down, 4 wheel up, 5 wheel down, 6 outside */
enum { PAGES_AT_MENU, PAGES_AT_BUTTON };   /* (opened by Esc / Home; by the main menu's OpenSmash button) */
typedef struct PagesNote { u32 what; i32 a, b, c; } PagesNote;

/* launcher to game */
enum { PAGES_ORDER_CLOSE = 1,
       PAGES_ORDER_SETTINGS,  /* the settings files changed: read again */
       PAGES_ORDER_QUIT };    /* the game ends (the player chose something that starts it again, or to quit) */

int pages_here(void);         /* a launcher that can draw them is behind this game */
int pages_open(int at);       /* 1: they open (or are open); 0: not here */
void pages_close(int match);
int pages_up(void);           /* open: keys, pads and the pointer are theirs */
/* At each present, before the overlay (menu_frame): sends the frame and the pads; returns the launcher's next order, 0 none. */
int pages_frame(const PadInfo pads[PAD_SLOTS]);
int pages_waiting(void);      /* open for a while without a picture: the settings menu instead */
void pages_draw(float w, float h);
void pages_key(int vk, int down, int repeat, int mods);
void pages_char(unsigned c);
void pages_mouse(i32 at_x, i32 at_y, int what);
