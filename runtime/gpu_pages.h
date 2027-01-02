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
 *
 * The pixels: 8 bits a channel, the colours already multiplied by the alpha (premultiplied, as the launcher's Skia paints), in
 * both renderers' windows (gpu_overlay.h ovl_page). The game's own picture lies behind, darkened by black at PAGES_DARK / 255,
 * and at PAGES_DARK_MATCH / 255 under the page over a match that runs, which the player has to go on following:
 * where a page's alpha is below 255 it shows through, moving. Opaque pages (alpha 255 everywhere) cover it. Beside a page of
 * another shape than the window it is black.
 *
 * Opening, the game darkens from the first frame on, and the first picture, whenever it comes, fades and slides in over
 * PAGES_FADE_MS; closing, the last one goes the same way back. The launcher does nothing for it: it is told PAGES_NOTE_CLOSED as
 * the closing begins, may stop painting then, and its last picture stays the game's until it is gone. The game's own input
 * stays held back until then, and until what is held is let go.
 *
 * Without it, or once the launcher is gone, the settings menu (gpu_menu.c) opens as before. macOS: not yet (its overlay draws
 * no pictures: macos/gpu_metal_overlay.m). */
#pragma once
#include "pad.h"

enum { PAGES_MAGIC = 0x4750534F, PAGES_VERSION = 1, PAGES_W = 2560, PAGES_H = 1440, PAGES_PADS = 8, PAGES_ORDERS = 32,
       PAGES_PIXELS = 8192, PAGES_PICTURE = PAGES_W * PAGES_H * 4, PAGES_SIZE = PAGES_PIXELS + 3 * PAGES_PICTURE };

enum { PAGES_DARK = 200, PAGES_DARK_MATCH = 80, PAGES_FADE_MS = 180 };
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
    u32 ways;                             /* at 40: which of the game's own screens PAGES_ORDER_GAME_SCREEN can open now, 1 << (PAGES_SCREEN_* - 1)
                                             each. Written before each PAGES_NOTE_OPEN and as it is until the next; 0 in a game that has no such way */
    u32 values;                           /* at 44: how many of `value` this game knows; 0 in one older than them */
    struct { i32 now; u32 can; } value[8];   /* at 48, by PAGES_VALUE_*: a value of the game's own, and 1 where PAGES_ORDER_GAME_VALUE can set it now (0: `now`
                                             says nothing). Written before each PAGES_NOTE_OPEN and at each frame while the pages are open */
    u32 match;                            /* at 112: PAGES_MATCH_*, the match under the pages. Written before each PAGES_NOTE_OPEN and as it is until the
                                             next; 0 in the menus, and in a game older than it */
    u32 spare[35];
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
enum { PAGES_MATCH_RUNS = 1,   /* a fight is there, its 3-2-1 and its pause too */
       PAGES_MATCH_NET = 2 };  /* an online or a room's match is set up or under way (host.c net_match_now). Without the other bit: between two fights of a room */
enum { PAGES_AT_MENU, PAGES_AT_BUTTON,     /* (opened by Esc / Home; by the main menu's OpenSmash button) */
       PAGES_AT_ENTRY = 16 };              /* + n: the page of entry n is meant, opened by a tile of OpenSmash's own row in the main menu or a
                                              button of ours elsewhere in the menus (hle_door.h). 1 Replays, 2 Mods, 3 Controls, 4 Settings, 5 Online,
                                              6 Way to play, 7 News; 8 Display, 9 Controllers, 10 Connection, from three tiles of the game's Options alone
                                              (tools/menu_level.py OPTION_TILES); 11 Profile, 12 Manage install. The row has 2, 6, 11, 12 and 7 (ENTRIES).
                                              13 is the page over a paused match and 14 the one over a match that runs (SSBU_PAGES_MATCH=1), which no tile has.
                                              3 has no button now and stays known. Closed, the same tile is picked again */
typedef struct PagesNote { u32 what; i32 a, b, c; } PagesNote;

/* launcher to game */
enum { PAGES_ORDER_CLOSE = 1,
       PAGES_ORDER_SETTINGS,  /* the settings files changed: read again */
       PAGES_ORDER_QUIT,      /* the game ends (the player chose something that starts it again, or to quit) */
       PAGES_ORDER_GAME_SCREEN,   /* a: PAGES_SCREEN_*. The pages close as by PAGES_ORDER_CLOSE, and the game's Options goes into that screen of its
                                       own, as if the player had pressed its tile (hle_door.h door_give); B leads back to the tiles. Where `ways` does
                                       not have it, the pages only close */
       PAGES_ORDER_GAME_VALUE };   /* a: PAGES_VALUE_*, b: what the game has to set it to. Done at its next frame, pages open or not; `value` says what came of it */
enum { PAGES_VALUE_MUSIC, PAGES_VALUE_EFFECTS, PAGES_VALUE_VOICES,   /* (0 to 100: hle_game_values.c) */
       PAGES_VALUE_MENU_RUMBLE,   /* (0 or 1) */
       PAGES_VALUE_BRIGHTNESS,    /* (0 to 100, the television's) */
       PAGES_VALUE_RADAR,         /* (0 none, 1 small, 2 big; a match keeps the one it began with) */
       PAGES_VALUES };
enum { PAGES_VALUE_HELD = 0x100 };   /* added to an order's b: the row is held and not kept yet. Only sent to a game with `values` >= 5 */
enum { PAGES_SCREEN_CONTROLS = 1, PAGES_SCREEN_BRIGHTNESS, PAGES_SCREEN_ONLINE };

int pages_here(void);         /* a launcher that can draw them is behind this game */
int pages_open(int at, u32 match);   /* (match: PAGES_MATCH_*) 1: they open (or are open); 0: not here */
void pages_close(int match);  /* (they fade out; at once for a match, which needs its picture and its input) */
int pages_up(void);           /* open: keys, pads and the pointer are theirs */
int pages_leaving(void);      /* closed, and their last picture still going: the game gets no input yet */
void pages_cut(void);         /* what is still leaving is gone at once: something else takes its place */
float pages_dark(void);       /* how far the game has darkened, 0..1 */
int pages_picture(void);      /* a picture of theirs is on the screen */
/* At each present, before the overlay (menu_frame): sends the frame and the pads; returns the launcher's next order, 0 none, and
 * its `a` in *value. (PAGES_ORDER_GAME_VALUE is kept for pages_value_asked and not returned.) */
int pages_frame(const PadInfo pads[PAD_SLOTS], int *value);
int pages_waiting(void);      /* open for three seconds without a picture: the settings menu instead */
void pages_draw(float w, float h);
void pages_key(int vk, int down, int repeat, int mods);
void pages_char(unsigned c);
/* The game's own values, from its thread: what one is and whether it can be set, and what the launcher asked for since (-1 nothing). */
void pages_value_now(int which, int now, int can);
int pages_value_asked(int which);
void pages_mouse(i32 at_x, i32 at_y, int what);
