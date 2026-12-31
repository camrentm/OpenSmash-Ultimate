/* The settings menu, drawn over the game (gpu_menu.c): Esc, the pad's Home / PS / Xbox button,
 * or Minus and Plus held together for a second open and close it. The game keeps running; while
 * the menu is open it sees every pad and the keyboard pressing nothing. */
#pragma once

int menu_is_open(void);
int menu_blocks_input(void);         /* open, or just closed: still leaving (the launcher's pages), or its keys or buttons still held */
int menu_takes_text(void);           /* open, and typed characters mean something in it: not while it waits for the key to bind */
int menu_visible(void);              /* open, or a message showing */
int menu_tab_visible(void);          /* (not menu_visible) only the NEWS tab on the game's main menu, or menu_corner's button: menu_draw draws it */
/* HDR's custom game modes at the character select: a button right of the screen's title, "Custom Modes" and the modes on
 * ("" for none; NULL: no button), lit while a hand is on it. menu_corner_hit: whether a point is on it (from the middle of
 * a 1920x1080 picture, y up, as the game's hands). */
void menu_corner(const char *modes, int lit);
int menu_corner_hit(float x, float y);

/* The window's thread (Win32 window procedure, Linux's SDL loop): keys while the menu is open
 * (Esc also while it is closed), and typed characters (printable ASCII). */
enum { MENU_KEY_ESC = 1, MENU_KEY_UP, MENU_KEY_DOWN, MENU_KEY_LEFT, MENU_KEY_RIGHT, MENU_KEY_ENTER, MENU_KEY_BACKSPACE,
       MENU_KEY_TAB, MENU_KEY_SHIFT_TAB, MENU_KEY_DELETE, MENU_KEY_PAGE_UP, MENU_KEY_PAGE_DOWN };
void menu_key(int key);
void menu_char(unsigned ch);
/* The pointer while the menu is open: where it is, in any units as long as the window's size w x h
 * is in the same ones, and its button presses and wheel notches through menu_key. */
enum { MENU_MOUSE_LEFT = 32, MENU_MOUSE_RIGHT, MENU_WHEEL_UP, MENU_WHEEL_DOWN };
void menu_mouse_move(int x, int y, int w, int h);
/* The same threads, for the launcher's pages (gpu_pages.h), each 0 while they are not up: a key (a Windows virtual-key code;
 * mods: 1 Shift, 2 Ctrl, 4 Alt), a typed character, and the left button let go. */
int menu_window_key(int vk, int down, int repeat, int mods);
int menu_window_text(unsigned c);
int menu_mouse_up(void);

/* The renderer, at each present before the overlay: the pads, the queued keys and what they
 * change. overlay is the frame-rate overlay's switch (F1). Returns MENU_SHOT when a screenshot
 * with the menu on it is wanted (F3 while it is open; SSBU_MENU_KEYS' SHOT). */
enum { MENU_SHOT = 1 };
int menu_frame(int *overlay, int f3);
/* The renderer, before menu_frame: the switch of the overlay's details (F2), so that Show FPS has its three steps. */
void menu_overlay_details(int *details);
/* Show FPS for our row in the game's own Options (hle_door.h door_row), from the game's thread: 0 off, 1 the frame rate, 2 with its details; -1
 * before the first frame. Set: at the next present, and saved as the menu's row saves it. */
int menu_fps_level(void);
void menu_fps_set(int level);
/* The screen of the game's own that the launcher's pages closed for (gpu_pages.h PAGES_SCREEN_*; hle_door.h door_give), from the game's thread: told
 * once, 0 none. */
int menu_game_screen(void);
/* (gpu_overlay.c) draws the menu or the message, in a w x h picture. */
void menu_draw(float w, float h);
/* The wait before the game's first picture, while the shaders are prepared (the renderer, before each present of that wait): shows
 * p, over everything; NULL ends it. Returns what the player chose under a preparation that failed: MENU_WAIT_AGAIN,
 * MENU_WAIT_ANYWAY (offered after the second failure), or 0. */
struct ShaderPrep;
enum { MENU_WAIT_AGAIN = 1, MENU_WAIT_ANYWAY };
int menu_shader_wait(const struct ShaderPrep *p);
/* The OpenSmash news (gpu_news.h), over the game like the menu: the start popup at the main menu: the first post not seen yet. Its buttons (the post's own, previous, next, Close) by the arrows / d-pad and Enter / A, or the pointer; the post's
 * button asks the launcher for its page (gpu_news.h news_open_page), else opens its link in the browser. Esc / B / a right
 * click: close; L / R, Tab, the wheel: the other posts. */
/* A message at the bottom of the picture for a few seconds (from any thread). */
/* Opens the menu at the next present, as the Home button would (from any thread; nothing if it is open): the main
 * menu's Nintendo eShop button under SSBU_SHOP_MENU=1 (hle_applet.c). */
void menu_request_open(void);
/* ... with what opened it (gpu_pages.h PAGES_AT_*, not 0), told to the launcher whose pages open. */
void menu_request_open_at(int at);
/* The same from the game's own thread, which waits here until the menu is closed again (the last frame shown again
 * under it, as for the game's text box): 1, or 0 where the renderer can't show a frame again (nothing was opened). */
int menu_run_open(void);
void menu_toast(const char *text);
void menu_toast_rooms(const char *text);   /* (the same, in the menu's language, with the name the game has for its rooms at {0}: rooms_name.h) */
int menu_too_old(void);   /* the lobby or the host refuses this game for its version: said, and what to do (1); else 0 */
int menu_lobby_refused(void);   /* that, or the lobby's words when the player has to sign in first */
void menu_not_connected(void);   /* the game wanted a connection and has none: said in the words that fit */
int menu_private_room(void);   /* Online failed because this game is in a private room: said, with where to meet (1); else 0 */
void menu_toast_for(const char *text, unsigned ms);   /* (the same, shown ms from its first draw) */

/* A page of choices the game's thread asks for and waits on (hle_applet.c: a web page that is a list of switches,
 * HDR's custom game modes): a Play row, one row cycling through cycle[] (left out when ncycle is 0) and a switch a
 * toggle, at most max_on of them on. on[] and *cycle_at go in as the choices shown first and come back as picked.
 * 1: Play, 0: backed out (B, Esc, the menu closed), -1: no frame to draw it over (the caller answers by itself). */
typedef struct MenuPick { char id[32], label[64], help[320]; } MenuPick;
enum { MENU_PICKS = 32 };
int menu_picks_run(const char *title, const MenuPick *toggles, int ntoggles, int max_on, const MenuPick *cycle, int ncycle,
                   int *on, int *cycle_at);
/* The same page without the wait, over a game that goes on: menu_picks_open (1 if it opens; live: its first row says Done,
 * and backing out changes nothing), then menu_picks_done until it is not -1 (1 Done with on and *cycle_at filled, 0 backed
 * out). The lists must stay until then. menu_picks_busy: a page is asked for, open or not read yet. */
int menu_picks_open(const char *title, const MenuPick *toggles, int ntoggles, int max_on, const MenuPick *cycle, int ncycle,
                    const int *on, int cycle_at, int live);
int menu_picks_done(int *on, int *cycle_at);
int menu_picks_busy(void);
