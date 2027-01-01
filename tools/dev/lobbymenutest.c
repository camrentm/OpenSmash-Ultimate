/* The settings menu (runtime/gpu_menu.c) with no game around it, for tests/test_lobby_menu.py: its
 * Lobby page (the room browser and matchmaking) and Online > Netplay version, over the game's own
 * netplay client (runtime/net_relay.c) and settings files (runtime/hle_settings.c), as the game runs
 * them. The menu's keys are pressed and its rows read line by line; the client joins the lobby the
 * environment names (SSBU_NET_RELAY, SSBU_NET_HOST, SSBU_NET_PROTOCOL, ...: net.h), or, with
 * --online, the one in online_server.txt. The settings files are read and written in the folder it
 * runs in. Made-up data only: the build id it says is LOBBYMENUTEST_BUILD's (none without it).
 *
 *   Windows: clang-cl /O1 <cc.CFLAGS> tools/dev/lobbymenutest.c runtime/net_relay.c runtime/hle_settings.c
 *   Linux:   clang -O1 -I <stubs> -I runtime/macos/include -I runtime/linux/include -I runtime tools/dev/lobbymenutest.c
 *            runtime/net_relay.c runtime/hle_settings.c runtime/linux/win32.c -lpthread
 *   macOS:   the same with runtime/macos/memory.c and runtime/macos/platform.c in place of -lpthread
 *   (<stubs>: a folder with a d3d11.h that names the three types gpu_overlay.h needs; the test writes it)
 *
 * Commands (a line each), and their answers:
 *   key NAME [N]   press a key N times (ESC UP DOWN LEFT RIGHT ENTER BKSP TAB SHTAB DEL PGUP PGDN), a frame after each: "ok"
 *   pad BUTTONS [N] press pad 1's buttons (A B X Y L R PLUS UP DOWN LEFT RIGHT, joined by +) N times: held a frame,
 *                  let go a frame: "ok". N 0: held from the next frame on, until another "pad" ("pad - 0": let go)
 *   type TEXT      type the characters (5: the Lobby page), then a frame: "ok"
 *   frame SECS     the menu's frames for that long, as the vsync thread runs them (0: one): "ok"
 *   rows           a frame, then "rows OPEN PAGE SEL N FOOT" (FOOT: 1 on Restart game, 2 on Quit game, else 0) and N
 *                  lines "row ID KIND|LABEL|VALUE|NOTE|HELP"
 *                  (a HELP of several lines on one, " / " between them)
 *   draw           the menu drawn at 1920 x 1080: "draw N", then N lines, the text drawn
 *   where          a frame, then "where PAGES ADJUSTING" (PAGES: 1 the cursor is on the pages' names; ADJUSTING: 1 a
 *                  row's value was chosen with A, so Left / Right change it)
 *   picture FILE [W H]  a frame, then the menu drawn at W x H (1920 x 1080) into FILE, a line a shape or text
 *                  ("R x y w h colour", "Q"/"S" (soft) and 8 corner numbers, "T x y size colour text", "F" the same without its shadow): "picture N"
 *   cost N         N frames of the menu (input and drawing; the overlay's calls are counted and dropped) timed: "cost NANOSECONDS_A_FRAME"
 *   mouse X Y [W H] the pointer moved to X, Y in a window of W x H (1920 x 1080), after a draw, then a frame: "ok"
 *   click L|R      a button pressed, after a draw, then a frame: "ok"
 *   wheel U|D      a wheel notch, then a frame: "ok"
 *   toast          the last message since the last "toast" ("" for none): "toast TEXT"
 *   net SECS       wait until joined: "net WANTED SPOKEN LOBBY" (net_protocol_wanted, _spoken, net_lobby)
 *   osk MIN MAX INITIAL|TITLE|GUIDE   the game asks for text (menu_osk_run, on a thread of its own, as the game's):
 *                  frames until the keyboard is open: "ok"
 *   oskstate       a frame, then "oskstate EDITING ROW COL|TEXT" (EDITING: 1 the game's text box is open)
 *   oskresult SECS wait for the game's answer: "oskresult OK|TEXT" (OK 1 typed, 0 cancelled; "oskresult pending")
 *   wait STATE TRIES DONE TOTAL LEFT CODE [WHY]   the wait for the shaders before the first picture (menu_shader_wait; STATE:
 *                  gpu_backend.h's number; "wait off": over), then a frame: "wait CHOSEN BLOCKS" (what the player had chosen
 *                  before it; whether the game's input is held back)
 *   shapes FILE    the menu drawn at 1920 x 1080 into FILE: "R x y w h colour" and "T x y size colour text" lines: "ok"
 *   picks MAX N CYCLE  the game asks for its page of switches (menu_picks_run, on a thread of its own, as hle_applet.c's
 *                  web pages): N made-up switches "Mode 1".. (ids m1..), at most MAX on, and with CYCLE 1 an "Overhaul"
 *                  row cycling none / Big / Small; frames until the page is open: "ok"
 *   picksresult SECS wait for the answer: "picksresult OK CYCLE ONS" (OK 1 Play, 0 backed out; ONS a 0 or 1 a
 *                  switch; "picksresult pending")
 *   corner [MODES] the character select's button (menu_corner; "corner -": no modes on, none without MODES): "ok"
 *   cornerhit X Y  whether a hand there is on it, as drawn last: "cornerhit 0|1"
 *   livepicks      the same page over a running game (menu_picks_open, live), two modes: "ok"; livedone: "livedone
 *                  OK ONS" once it is answered, "livedone -1" before
 *   match 0|1      an online match set up or under way (net_match_now), then a frame: "ok"
 *   line           the fighters' frame line runs once, for whoever watches it (not with SSBU_PAGES_PAUSE=0): "ok 1", "ok 0" nobody
 *   later SECS     the clock is that much further: "ok"
 *   hid HEX        what the game is shown of pad 1's buttons HEX (menu_pause_combo): "hid HEX"
 * With SSBU_PAGES set, the launcher's pages (runtime/gpu_pages.h) in place of the menu:
 *   show SECS      presents (menu_frame, then menu_draw) at 60 a second for that long: "show PRESENTS PICTURES"
 *   ask            the main menu's OpenSmash button pressed (menu_request_open; taken by the next present): "ok"
 *   sign N         the main menu's picture with sign N is the one drawn from now on (hle_door.h: 0 the button, 1..9 the game's row,
 *                  10..14 OpenSmash's row, 17 to 24 its places in the game's screens: door_places), at every present; "sign N M": both; "sign -": none: "ok"
 *   press A|B|X|Y  the pad read once with that button newly down, as hle_hid.c reads it, then a frame, then once with nothing
 *                  held: "press GIVEN" (1: the game got the press)
 *   reads N        N frames, each a present with those signs drawn and the pad read once with nothing held: "reads KEYS LEVEL TIMES" (KEYS: the
 *                  buttons the game got in any of them, hex; LEVEL: Show FPS, 0, 1, 2; TIMES: in how many of them it got A)
 *   online         the game's Online failed (hle_env.c, 2306): "online 1" if it was said that this is a private room, else "online 0"
 *   f1             F1 pressed: the overlay's switch turned, then a frame: "ok"
 *   shop           the game asks for the shop (hle_applet.c), then a frame: "ok"
 *   fade SECS FPS  presents for that long, FPS a second by a clock of their own: "fade N", then N lines "MS UP BLOCKS DARK
 *                  ALPHA RISE": the time since the first, whether the pages are up, whether the game's input is held back, the
 *                  black over the game and the page's alpha (0..255), and how far above its place the page is (pixels of 1080)
 *   shot FILE      menu_draw's shapes and page (no letters) composed over a made-up picture of the game at 960 x 540, as the
 *                  renderers blend them, into FILE (RGB bytes): "ok"
 *   pages [FILE]   a present, then "pages UP W H" (0 x 0: no picture yet), the picture as RGBA bytes into FILE
 *   value N NOW CAN   the game's own value N as its thread tells it (pages_value_now): "ok"
 *   valued N       what the launcher asked for it since: "valued WHAT", -1 nothing
 *   raw HEX [LX LY RX RY]   player 1's pad with those controls held (PadInfo raw, axis) until the next raw: "ok"
 *   vkey VK DOWN [MODS]   a key as the window passes it: "vkey TAKEN"
 *   text CODE      a typed character: "text TAKEN"
 *   mouseup        the left button let go: "mouseup TAKEN"
 *   quit           ends (net_relay.c's exit handler sends LEAVE)
 * Anything else: "error". */
#ifdef __APPLE__   /* (macos/platform.c has a menu_blocks_input of its own: the Mac program has no menu yet) */
#define menu_blocks_input lobbymenutest_menu_blocks_input
#endif
#include "../../runtime/gpu_menu.c"

#ifdef _WIN32
#pragma comment(lib, "ws2_32.lib")
#pragma comment(lib, "iphlpapi.lib")
#pragma comment(lib, "advapi32.lib")
#pragma comment(lib, "user32.lib")
#pragma comment(lib, "ole32.lib")
#pragma comment(lib, "oleaut32.lib")
#else
#include <time.h>
#endif

/* ---- the main menu's OpenSmash button and row (hle_hid.c's part of it) --------------------------- */
enum { B_A, B_B, B_X, B_Y, B_LEFT = 12, B_RIGHT = 14 }; /* (hle_hid.c's) */
#include "../../runtime/hle_door.h"
u64 gfx_door_seen[DOOR_COUNT], gfx_stat_presented; volatile u32 gfx_door_dot; /* (gpu_texture.c's, the renderer's) */
static int signs = -1, sign_beside = -1;
static void sign_drawn(void) {
    gfx_stat_presented += 4;                       /* (what was drawn before is out of sight) */
    if (signs >= 0 && signs < DOOR_COUNT) gfx_door_seen[signs] = gfx_stat_presented + 1;
    if (sign_beside >= 0 && sign_beside < DOOR_COUNT) gfx_door_seen[sign_beside] = gfx_stat_presented + 1;
}

/* ---- what the menu and net_relay.c reach outside themselves ---------------------------------- */
static char build_text[41];
const char *rt_data_dir = ".";
const RtModule rt_module_main = {.build_id = build_text};
#include "../../runtime/net_backend.h"
static const char *const FILES[CONFIG_FILES] = {"display.ini", "controllers.ini", "launcher.ini", "online_server.txt",
                                                "online_name.txt", "online_direct.txt", "online_protocol.txt",
                                                "online_rollback.txt", "online_delay.txt"};
const char *config_path(enum ConfigFile file) { return (unsigned)file < CONFIG_FILES ? FILES[file] : NULL; }   /* (this folder's) */
static u64 clock_held, clock_ahead;   /* (fade: the presents' own clock, so a busy computer changes no number; then that far ahead) */
#ifdef _WIN32
u64 rt_now_ns(void) {
    static LARGE_INTEGER freq, t0;
    LARGE_INTEGER t;
    if (!freq.QuadPart) { QueryPerformanceFrequency(&freq); QueryPerformanceCounter(&t0); }
    QueryPerformanceCounter(&t);
    return clock_held ? clock_held : (u64)((double)(t.QuadPart - t0.QuadPart) * 1e9 / (double)freq.QuadPart) + clock_ahead;
}
int gfx_adapter_names(char names[][64], int max) { (void)names; (void)max; return 0; }
#else
u64 rt_now_ns(void) {
    struct timespec t;
    clock_gettime(CLOCK_MONOTONIC, &t);
    return clock_held ? clock_held : (u64)t.tv_sec * 1000000000ull + (u64)t.tv_nsec + clock_ahead;
}
int rt_upnp_add(u16 port_, const char *lan, const char *what, char *pub, size_t n) { (void)port_; (void)lan; (void)what; (void)pub; (void)n; return 2; }
void rt_upnp_remove(void) {}
SHORT GetAsyncKeyState(int vk) { (void)vk; return 0; }   /* (no keys held: the window's) */
#endif
int online_delay_setting(void) { return -1; }   /* (hle_online_delay.c: auto) */
int online_delay_last_auto(void) { return -1; }
void display_fit(unsigned w, unsigned h, unsigned *x, unsigned *y, unsigned *fw, unsigned *fh) {   /* (gpu_display.c's: the picture's 16:9 place) */
    if ((unsigned long long)w * 9 > (unsigned long long)h * 16) { *fh = h; *fw = h * 16 / 9; }
    else { *fw = w; *fh = w * 9 / 16; }
    *x = (w - *fw) / 2;
    *y = (h - *fh) / 2;
}
int gfx_window_focused(void) { return 1; }
void gfx_closing(void) {}
static volatile LONG osk_frames;   /* (osk: a "renderer" that shows frames again, so the keyboard is the menu's) */
int gfx_present_again(void) { return osk_frames; }
static int renderer_saved;   /* (the Display page's Renderer row: what it saved, shown again) */
void display_settings(DisplaySettings *out) {
    memset(out, 0, sizeof *out);
    out->width = 1920; out->height = 1080; out->latency = 1; out->render_scale = 1;
    snprintf(out->gpu, sizeof out->gpu, "auto");
    out->renderer = renderer_saved;
}
const char *display_ini_path(void) { return FILES[CONFIG_DISPLAY]; }
void display_set_mode(int mode) { (void)mode; }
void display_set_pacing(Pacing pacing) { (void)pacing; }
void display_set_hide_cursor(int on) { (void)on; }
void display_set_latency(int frames) { (void)frames; }
int display_runahead(void) { return 0; }                     /* (run-ahead: gpu_display.c, hle_rb_core.c) */
int display_clipboard_copy(const char *text) { fprintf(stderr, "[test] copied %s\n", text); return 0; }   /* (never the real one; the log says so) */
void display_set_runahead(int frames) { (void)frames; }
static int frame_rate_saved = 60, motion_saved;                /* (frame rate and motion between frames: gpu_display.c) */
int display_frame_rate(void) { return frame_rate_saved; }
void display_set_frame_rate(int fps) { frame_rate_saved = fps; }
int display_motion(void) { return motion_saved; }
void display_set_motion(int mode) { motion_saved = mode; }
int kernel_rb_switch(void) { return 0; }
int kernel_rb_auto_allowed(void) { return 1; }   /* (kernel.c: rollback netplay by the Online setting; the toggle row, as on Windows) */
void display_set_render_scale(float scale) { (void)scale; }
void display_set_renderer(int renderer) { renderer_saved = renderer; }
void display_set_gpu(const char *gpu) { (void)gpu; }
int display_renderer(void) { return RENDERER_DEFAULT; }   /* (the setting this start began with: auto, which drew with Direct3D 11) */
/* (gpu_display.c: the picture shape, view, timer and window size, as a fresh install has them) */
float display_aspect(void) { return 16.0f / 9; }
int display_shape_locked(void) { return 0; }
const char *display_aspect_setting(void) { return "16:9"; }
void display_set_aspect(const char *text) { (void)text; }
int display_view(void) { return VIEW_HYBRID; }
void display_set_view(int view) { (void)view; }
int display_timer(void) { return TIMER_RIGHT; }
void display_set_timer(int timer) { (void)timer; }
int display_uw_online_saved(void) { return 0; }
void display_set_uw_online(int on) { (void)on; }
int display_window_height_fits(int height) { (void)height; return 1; }
void display_set_window_height(int height) { (void)height; }
int gfx_renderer(void) { return RENDERER_D3D11; }
int audio_master_volume(void) { return 100; }                 /* (ipc_audio.c: the master volume) */
void audio_set_master_volume(int percent) { (void)percent; }
/* (hle_mod_switch.c: no mods here, or with LOBBYMENUTEST_MODS=<n> n made-up mods, every third one off; a switch turned stays turned) */
static int fake_mod_on[40], fake_mods = -1;
int mods_switch_list(ModSwitch *out, int max, int *code) {
    static const char *const TITLES[] = {"Made-up stage pack", "Another costume", "Longer names of a mod that somebody made up", "Menu music"};
    if (fake_mods < 0) {
        const char *e = getenv("LOBBYMENUTEST_MODS");
        fake_mods = e ? atoi(e) : 0;
        if (fake_mods > 40) fake_mods = 40;
        for (int i = 0; i < fake_mods; i++) fake_mod_on[i] = i % 3 != 2;
    }
    *code = -1;
    for (int i = 0; i < fake_mods && i < max; i++) {
        snprintf(out[i].name, sizeof out[i].name, "made-up-%d", i + 1);
        snprintf(out[i].title, sizeof out[i].title, "%s %d", TITLES[i % 4], i + 1);
        out[i].on = fake_mod_on[i];
    }
    return fake_mods < max ? fake_mods : max;
}
int mods_switch_set(const char *name, int on) {
    int i = 0;
    if (sscanf(name, "made-up-%d", &i) == 1 && i >= 1 && i <= fake_mods) { fake_mod_on[i - 1] = on; return 1; }
    return 0;
}
int mods_switch_state(char *msg, size_t n) { if (msg && n) msg[0] = 0; return MODS_SWITCH_IDLE; }
int mods_running_count(void) { return 0; }
int rt_code_patches_on(void) { return 0; }
static int cal_phase, cal_turned[2];   /* (cal <left> <right>: the directions, in hex, as rolled by now) */
void pad_cal_start(u32 slot) { (void)slot; cal_phase = PAD_CAL_CENTRE; }
void pad_cal_stop(u32 slot) { (void)slot; cal_phase = PAD_CAL_OFF; }
/* (no controllers; with LOBBYMENUTEST_PCPAD=1 (scaled) or 2 (a zone of its own), one GameCube adapter in PC mode as player 1) */
static int fake_raw_on;    /* (raw) */
static u32 fake_raw;
static i32 fake_axis[4];
static int fake_home;   /* (home: 1 let go, 2 held) */
int pad_info(u32 slot, PadInfo *out) {
    memset(out, 0, sizeof *out);
    if (!slot && fake_raw_on) {
        out->connected = 1; out->usb_port = -1; out->raw = fake_raw;
        memcpy(out->axis, fake_axis, sizeof fake_axis);
        snprintf(out->name, sizeof out->name, "Stand-in pad");
        snprintf(out->type, sizeof out->type, "xboxone");
        snprintf(out->guid, sizeof out->guid, "030000005e0400008e02000000000000");
        return 1;
    }
    if (!slot && fake_home) { out->connected = 1; out->usb_port = -1; out->raw = fake_home > 1 ? 1u << PAD_RAW_GUIDE_BIT : 0; return 1; }
    const char *e = getenv("LOBBYMENUTEST_PCPAD");
    if (slot || !e || !*e) return 0;
    if (*e == '3') {   /* an Xbox pad with sticks to calibrate */
        out->connected = 1; out->usb_port = -1; out->cal_phase = cal_phase;
        out->cal_turn[0] = cal_phase == PAD_CAL_REACH ? (u32)cal_turned[0] : 0; out->cal_turn[1] = cal_phase == PAD_CAL_REACH ? (u32)cal_turned[1] : 0;
        static const i32 CAL[2][PAD_CAL_N] = {{100, -200, 30000, 31000, 29000, 32000}, {1, 2, 20000, 21000, 22000, 23000}};
        memcpy(out->cal, CAL, sizeof CAL);
        snprintf(out->name, sizeof out->name, "Xbox pad");
        snprintf(out->guid, sizeof out->guid, "0300");
        snprintf(out->cal_section, sizeof out->cal_section, "0300");
        return 1;
    }
    out->connected = 1; out->slot = 0; out->usb_port = -1; out->gc = 1; out->pc_mode = 1;
    out->dz_default = *e == '1'; out->pc_scaled = *e == '1';
    out->deadzone = *e == '1' ? 10 : 25;
    snprintf(out->name, sizeof out->name, "PC mode adapter");
    return 1;
}
static PadState fake_pad;   /* (pad: player 1's pad, its buttons held for a frame) */
int pad_get(u32 slot, PadState *out) {
    memset(out, 0, sizeof *out);
    if (slot || !fake_pad.connected) return 0;
    *out = fake_pad;
    return 1;
}
void pad_reset_axes(u32 slot) { (void)slot; }
int padusb_axes(int port, PadUsbAxes *out) { (void)port; memset(out, 0, sizeof *out); return 0; }
void padusb_recalibrate(int port) { (void)port; }
int padusb_rate(int port) { (void)port; return 0; }
void pad_rumble(u32 slot, int side, float amplitude) { (void)slot; (void)side; (void)amplitude; }
void pad_reload(void) {}
const char *pad_ini_path(void) { return FILES[CONFIG_CONTROLLERS]; }
const char *pad_button_name(int npad) { (void)npad; return "A"; }
const char *pad_raw_name(int bit) { (void)bit; return "south"; }
const char *pad_key_label(int i) { (void)i; return "A"; }
void pad_key_names(int i, char *out, int size) { (void)i; snprintf(out, (size_t)size, "Z"); }
void pad_key_name(int vk, char *out, int size) { (void)vk; snprintf(out, (size_t)size, "Z"); }
int pad_rumble_on(void) { return 1; }
/* (the row's own setting, read back from the file the menu writes) */
int pad_keyboard_movement(void) {
    char line[128];
    int m = PAD_MOVE_LEVERLESS;
    FILE *f = fopen(pad_ini_path(), "r");
    while (f && fgets(line, sizeof line, f))
        for (int i = 0; i < PAD_MOVES; i++) {
            char want[40];
            snprintf(want, sizeof want, "movement = %s\n", pad_movement_name(i));
            if (!strncmp(line, want, strlen(want))) m = i;
        }
    if (f) fclose(f);
    return m;
}
const char *pad_movement_name(int m) { static const char *const N[] = {"full", "ssf2", "leverless"}; return N[m]; }
const char *pad_key_section(void) { int m = pad_keyboard_movement(); return m >= PAD_MOVE_LEVERLESS ? pad_movement_name(m) : "keyboard"; }
int pad_key_count(void) { return pad_keyboard_movement() >= PAD_MOVE_LEVERLESS ? PAD_KEYS : PAD_KEYS - 1; }
int pad_gc_switch(void) { return 1; }
int pad_keyboard_slot(void) { return 0; }
int pad_background(void) { return 0; }
u64 pad_keyboard_buttons(int (*down)(int vk)) { (void)down; return 0; }   /* (the news window's keyboard Y: none here) */
int pad_key_index(const char *label) { (void)label; return -1; }
void vsock_deliver(u32 src_ip, u16 src_port, u32 dst_ip, u16 dst_port, const void *data, u32 len) {
    (void)src_ip; (void)src_port; (void)dst_ip; (void)dst_port; (void)data; (void)len;
}
int ldn_in_network(u32 ip) { (void)ip; return 0; }
void ldn_listing(u32 seq, u32 owner, const u8 *info) { (void)seq; (void)owner; (void)info; }
void ldn_list_end(u32 seq) { (void)seq; }

/* The overlay: the text the menu draws, kept while "draw" asks for it; and, while "picture" asks, every shape and
 * line of text with its place, size and colour, a line each in the file it names (tools/dev/menu_pictures.py paints them). */
static char drawn[128][700];
static int ndrawn, drawing;
static FILE *shapes, *picture;
static int npicture;
static struct { unsigned dark, alpha; float rise; } faded;   /* (fade: what the frame drew) */
static unsigned char (*canvas)[3];                             /* (shot) */
enum { CANVAS_W = 960, CANVAS_H = 540 };
/* one pixel: straight alpha as the quads', or already multiplied as ovl_page's (gpu_overlay.c blend, page_blend) */
static void put_pixel(int x, int y, const float c[4], int multiplied) {
    if (x < 0 || y < 0 || x >= CANVAS_W || y >= CANVAS_H) return;
    unsigned char *p = canvas[y * CANVAS_W + x];
    for (int i = 0; i < 3; i++) p[i] = (unsigned char)(c[i] * (multiplied ? 1 : c[3]) + (float)p[i] * (1 - c[3]) + 0.5f);
}
void ovl_rect(float x, float y, float w, float h, unsigned color) {
    if (w >= 1920 && h >= 1080 && !(color & 0xFFFFFF)) faded.dark = color >> 24;
    if (canvas) {
        const float c[4] = {(float)(color & 255), (float)(color >> 8 & 255), (float)(color >> 16 & 255), (float)(color >> 24) / 255};
        for (int j = (int)y; j < (int)(y + h); j++) for (int i = (int)x; i < (int)(x + w); i++) put_pixel(i, j, c, 0);
    }
    if (shapes) fprintf(shapes, "R %.1f %.1f %.1f %.1f %08x\n", x, y, w, h, color);
    if (picture) { fprintf(picture, "R %.3f %.3f %.3f %.3f %08x\n", x, y, w, h, color); npicture++; }
}
static float picture_text(char kind, float x, float y, float size, unsigned color, const char *s) {
    if (shapes) {   /* (its lines one by one; the return is the y below the last, as gpu_overlay.c's) */
        for (;; s++) {
            size_t n = strcspn(s, "\n");
            fprintf(shapes, "T %.1f %.1f %.1f %08x %.*s\n", x, y, size, color, (int)n, s);
            y += size;
            if (!s[n]) return y;
            s += n;
        }
    }
    if (drawing && ndrawn < (int)(sizeof drawn / sizeof *drawn)) snprintf(drawn[ndrawn++], sizeof drawn[0], "%s", s);
    if (picture) {   /* (the text last on its line: '\n' and '\\' escaped) */
        fprintf(picture, "%c %.3f %.3f %.3f %08x ", kind, x, y, size, color);
        for (const char *c = s; *c; c++) { if (*c == '\n') fputs("\\n", picture); else if (*c == '\\') fputs("\\\\", picture); else fputc(*c, picture); }
        fputc('\n', picture);
        npicture++;
    }
    for (const char *c = s; *c; c++) if (*c == '\n') y += size;   /* (gpu_overlay.c's: the y below the text) */
    return y + size;
}
float ovl_text(float x, float y, float size, unsigned color, const char *s) { return picture_text('T', x, y, size, color, s); }
float ovl_text_flat(float x, float y, float size, unsigned color, const char *s) { return picture_text('F', x, y, size, color, s); }
static void picture_quad(char kind, const float p[8], unsigned color) {
    if (!picture) return;
    fprintf(picture, "%c %.3f %.3f %.3f %.3f %.3f %.3f %.3f %.3f %08x\n", kind, p[0], p[1], p[2], p[3], p[4], p[5], p[6], p[7], color);
    npicture++;
}
void ovl_quad(const float p[8], unsigned color) { picture_quad('Q', p, color); }
void ovl_quad_soft(const float p[8], unsigned color) { picture_quad('S', p, color); }
void ovl_image(const unsigned char *rgba, unsigned w, unsigned h, unsigned version, float sx, float sy, float sw, float sh, float x, float y,
               float dw, float dh) {
    (void)rgba; (void)w; (void)h; (void)version; (void)sx; (void)sy; (void)sw; (void)sh; (void)x; (void)y; (void)dw; (void)dh;
}
static struct { const unsigned char *rgba; unsigned w, h, version, count; } seen;   /* (the picture drawn last) */
void ovl_image_tint(const unsigned char *rgba, unsigned w, unsigned h, unsigned version, float sx, float sy, float sw, float sh, float x,
                    float y, float dw, float dh, unsigned color, int over) {
    (void)rgba; (void)w; (void)h; (void)version; (void)sx; (void)sy; (void)sw; (void)sh; (void)x; (void)y; (void)dw; (void)dh; (void)color; (void)over;
}
void ovl_page(const unsigned char *rgba, unsigned w, unsigned h, unsigned version, float x, float y, float dw, float dh, float alpha) {
    faded.alpha = (unsigned)(alpha * 255 + 0.5f);
    faded.rise = -y;
    if (canvas)
        for (int j = 0; j < CANVAS_H; j++)
            for (int i = 0; i < CANVAS_W; i++) {
                float u = ((float)i + 0.5f - x) / dw, v = ((float)j + 0.5f - y) / dh;
                if (u < 0 || v < 0 || u >= 1 || v >= 1) continue;
                const unsigned char *p = rgba + ((size_t)(v * (float)h) * w + (size_t)(u * (float)w)) * 4;
                const float c[4] = {p[0] * alpha, p[1] * alpha, p[2] * alpha, p[3] * alpha / 255};
                put_pixel(i, j, c, 1);
            }
    if (version != seen.version) seen.count++;
    seen.rgba = rgba; seen.w = w; seen.h = h; seen.version = version;
}

/* The game's news (gpu_news.c, not built here): no posts, no popup, never on the main menu. */
void news_start(void) {}
int news_take_start(void) { return -1; }
const News *news_now(void) { return NULL; }
int news_unread(void) { return 0; }
int news_on_main_menu(void) { return 0; }
int news_main_menu_entries(unsigned long long *since, int *back) { if (since) *since = 0; if (back) *back = 0; return 0; }
int news_first_unread(const News *n) { (void)n; return -1; }
void news_ask_read(const char *id) { (void)id; }
int news_open_url(const char *url) { (void)url; return 0; }
int news_open_page(const char *page) { (void)page; return 0; }

/* ---- the commands ----------------------------------------------------------------------------- */
static void say(const char *fmt, ...) {
    va_list a;
    va_start(a, fmt);
    vprintf(fmt, a);
    va_end(a);
    putchar('\n');
    fflush(stdout);
}

static void one_line(const char *s, char *out, size_t n) {   /* (newlines as " / ", and no '|' inside a field) */
    size_t k = 0;
    for (; *s && k + 4 < n; s++) {
        if (*s == '\n') { memcpy(out + k, " / ", 3); k += 3; }
        else out[k++] = *s == '|' ? '/' : *s;
    }
    out[k] = 0;
}

static int overlay_switch, details_switch;
static void frame(void) { menu_overlay_details(&details_switch); menu_frame(&overlay_switch, 0); }

static void frames(double secs) {
    u64 end = GetTickCount64() + (u64)(secs * 1000);
    do { frame(); Sleep(16); } while (GetTickCount64() < end);
}

static void cmd_rows(void) {
    frame();
    /* (the empty rows between choosable and other rows are left out, and the counts are without them) */
    int spacers = 0, before = 0;
    for (int i = 0; i < nrows; i++) {
        spacers += rows[i].id == R_SPACER || rows[i].id == R_HEADER;
        if (i < sel[page]) before += rows[i].id == R_SPACER || rows[i].id == R_HEADER;
    }
    say("rows %d %d %d %d %d", open_, page, sel[page] - before, nrows - spacers, at_foot() ? foot : 0);
    float gaps = 0; /* (the empty rows and section names above this one: its place on the screen is its index plus these) */
    for (int i = 0; i < nrows; i++) {
        char label[120], value[240], note[140], help[900];
        if (rows[i].id == R_SPACER) { gaps += 1; continue; }
        if (rows[i].id == R_HEADER) { gaps += i == 0 ? 1.1f : 1.7f; continue; }
        one_line(rows[i].label, label, sizeof label);
        one_line(rows[i].value, value, sizeof value);
        one_line(rows[i].note, note, sizeof note);
        one_line(rows[i].help ? rows[i].help : "", help, sizeof help);
        say("row %d %d %.2f|%s|%s|%s|%s", rows[i].id, rows[i].kind, gaps, label, value, note, help);
    }
}

static void cmd_draw(void) {
    frame();
    ndrawn = 0;
    drawing = 1;
    menu_draw(1920, 1080);
    drawing = 0;
    say("draw %d", ndrawn);
    for (int i = 0; i < ndrawn; i++) {
        char t[1000];
        one_line(drawn[i], t, sizeof t);
        say("%s", t);
    }
}

static void cmd_picture(const char *line) {
    char file[400];
    int w = 1920, h = 1080;
    if (sscanf(line, "picture %399s %d %d", file, &w, &h) < 1 || !(picture = fopen(file, "w"))) { say("error"); return; }
    frame();
    npicture = 0;
    menu_draw((float)w, (float)h);
    fclose(picture);
    picture = NULL;
    say("picture %d", npicture);
}

static void cmd_toast(void) {
    char t[sizeof toast];
    AcquireSRWLockExclusive(&toast_lock);
    snprintf(t, sizeof t, "%s", toast);
    toast[0] = 0;
    ReleaseSRWLockExclusive(&toast_lock);
    for (char *c = t; *c; c++) if (*c == '\n') *c = '/';
    say("toast %s", t);
}

/* The game's thread asking for text (hle_applet.c), as menu_osk_run is called there. */
static struct { char title[160], guide[160], initial[200], out[1024]; int min, max; volatile LONG done; int ok; } osk_ask;
static DWORD WINAPI osk_thread(LPVOID p) {
    (void)p;
    osk_ask.ok = menu_osk_run(osk_ask.title, osk_ask.guide, osk_ask.initial, osk_ask.min, osk_ask.max, osk_ask.out, sizeof osk_ask.out);
    InterlockedExchange(&osk_ask.done, 1);
    return 0;
}

static void cmd_osk(const char *line) {
    char rest[600] = "";
    int at = 0;
    memset((void *)&osk_ask, 0, sizeof osk_ask);
    if (sscanf(line, "osk %d %d %n", &osk_ask.min, &osk_ask.max, &at) < 2 || !at) { say("error"); return; }
    snprintf(rest, sizeof rest, "%s", line + at);
    char *f[3] = {rest, NULL, NULL};
    for (int i = 1; i < 3 && f[i - 1]; i++) {
        char *bar = strchr(f[i - 1], '|');
        if (bar) { *bar = 0; f[i] = bar + 1; }
    }
    snprintf(osk_ask.initial, sizeof osk_ask.initial, "%s", f[0]);
    snprintf(osk_ask.title, sizeof osk_ask.title, "%s", f[1] ? f[1] : "");
    snprintf(osk_ask.guide, sizeof osk_ask.guide, "%s", f[2] ? f[2] : "");
    osk_frames = 1;
    CloseHandle(CreateThread(NULL, 0, osk_thread, NULL, 0, NULL));
    for (int i = 0; i < 300 && !(editing == R_OSK && osk_state == 2); i++) { frame(); Sleep(5); }
    say(editing == R_OSK ? "ok" : "error");
}

/* The game's thread asking for its page of switches (hle_applet.c), as menu_picks_run is called there. */
static struct { MenuPick toggles[MENU_PICKS], cycle[3]; int n, ncycle, most, on[MENU_PICKS], cycle_at, ok; volatile LONG done; } picks_ask;
static DWORD WINAPI picks_thread(LPVOID p) {
    (void)p;
    picks_ask.ok = menu_picks_run("Made-up Modes", picks_ask.toggles, picks_ask.n, picks_ask.most, picks_ask.cycle, picks_ask.ncycle,
                                  picks_ask.on, &picks_ask.cycle_at);
    InterlockedExchange(&picks_ask.done, 1);
    return 0;
}

static void cmd_picks(const char *line) {
    int most = 0, n = 0, cycle = 0;
    if (sscanf(line, "picks %d %d %d", &most, &n, &cycle) < 3 || n < 1 || n > MENU_PICKS) { say("error"); return; }
    memset((void *)&picks_ask, 0, sizeof picks_ask);
    for (int k = 0; k < n; k++) {
        snprintf(picks_ask.toggles[k].id, sizeof picks_ask.toggles[k].id, "m%d", k + 1);
        snprintf(picks_ask.toggles[k].label, sizeof picks_ask.toggles[k].label, "Mode %d", k + 1);
        snprintf(picks_ask.toggles[k].help, sizeof picks_ask.toggles[k].help, "What mode %d does.", k + 1);
    }
    static const char *const CYCLE[3] = {"Overhaul", "Big", "Small"};
    for (int k = 0; cycle && k < 3; k++) {
        snprintf(picks_ask.cycle[k].label, sizeof picks_ask.cycle[k].label, "%s", CYCLE[k]);
        snprintf(picks_ask.cycle[k].help, sizeof picks_ask.cycle[k].help, "%s help.", CYCLE[k]);
    }
    picks_ask.n = n;
    picks_ask.ncycle = cycle ? 3 : 0;
    picks_ask.most = most;
    osk_frames = 1;
    CloseHandle(CreateThread(NULL, 0, picks_thread, NULL, 0, NULL));
    for (int i = 0; i < 300 && !(page == P_PICKS && picks_state == 2); i++) { frame(); Sleep(5); }
    say(page == P_PICKS ? "ok" : "error");
}

static void cmd_pad(const char *names, int n) {
    static const struct { const char *name; u64 bit; } B[] = {{"A", 1ull << 0}, {"B", 1ull << 1}, {"X", 1ull << 2}, {"Y", 1ull << 3},
        {"L", 1ull << 6}, {"R", 1ull << 7}, {"PLUS", 1ull << 10}, {"MINUS", 1ull << 11}, {"LEFT", 1ull << 12}, {"UP", 1ull << 13},
        {"RIGHT", 1ull << 14}, {"DOWN", 1ull << 15}};
    u64 held = 0;
    char copy[200];
    snprintf(copy, sizeof copy, "%s", names);
    for (char *t = strtok(copy, "+"); t && strcmp(names, "-"); t = strtok(NULL, "+")) {
        u64 bit = 0;
        for (u32 i = 0; i < sizeof B / sizeof *B; i++) if (!strcmp(t, B[i].name)) bit = B[i].bit;
        if (!bit) { say("error"); return; }
        held |= bit;
    }
    fake_pad.connected = 1;
    if (!n) fake_pad.buttons = held;
    for (int i = 0; i < n; i++) {
        fake_pad.buttons = held;
        frame();
        fake_pad.buttons = 0;
        frame();
    }
    say("ok");
}

static int fight, net_match;
int net_match_now(void) { return net_match; }   /* (host.c's, not linked here) */
int game_fight_on(void) { return fight; }      /* (hle_fight_test.c's, not linked here) */
/* (hle_each_frame.c's, not linked here: the fighters' frame line is run by the word "line") */
static void (*line_hook)(Cpu *, const u64 *, void *);
int frame_hook_add(int point, int order, FrameHookFn *before, FrameHookFn *after, void *ctx) { (void)order; (void)after; (void)ctx; if (point == FRAME_HOOK_LINE) line_hook = before; return 1; }
int game_fight_stale(void) { return 0; }
static int fight_scene = -1;
int game_fight_scene(void) { return fight_scene; }

int main(int argc, char **argv) {
    settings_args(argc, argv);   /* (--online: the lobby from online_server.txt, as Play SSBU.bat starts the game) */
    const char *b = getenv("LOBBYMENUTEST_BUILD");
    snprintf(build_text, sizeof build_text, "%s", b ? b : "");
    static const struct { const char *name; int key; } KEYS[] = {
        {"ESC", MENU_KEY_ESC}, {"UP", MENU_KEY_UP}, {"DOWN", MENU_KEY_DOWN}, {"LEFT", MENU_KEY_LEFT}, {"RIGHT", MENU_KEY_RIGHT},
        {"ENTER", MENU_KEY_ENTER}, {"BKSP", MENU_KEY_BACKSPACE}, {"TAB", MENU_KEY_TAB}, {"SHTAB", MENU_KEY_SHIFT_TAB}, {"DEL", MENU_KEY_DELETE},
        {"PGUP", MENU_KEY_PAGE_UP}, {"PGDN", MENU_KEY_PAGE_DOWN}};
    char line[512];
    while (fgets(line, sizeof line, stdin)) {
        char what[16] = "", arg[400] = "";
        double secs = 0;
        int n = 1;
        line[strcspn(line, "\r\n")] = 0;
        sscanf(line, "%15s", what);
        if (!strcmp(what, "key") && sscanf(line, "key %399s %d", arg, &n) >= 1) {
            int key = 0;
            for (u32 i = 0; i < sizeof KEYS / sizeof *KEYS; i++) if (!strcmp(arg, KEYS[i].name)) key = KEYS[i].key;
            if (!key) { say("error"); continue; }
            for (int i = 0; i < n; i++) { menu_key(key); frame(); }
            say("ok");
        } else if (!strcmp(what, "type") && sscanf(line, "type %399s", arg) == 1) {
            for (const char *c = arg; *c; c++) menu_char((unsigned char)*c);
            frame();
            say("ok");
        } else if (!strcmp(what, "frame") && sscanf(line, "frame %lf", &secs) == 1) { frames(secs); say("ok"); }
        else if (!strcmp(what, "rows")) cmd_rows();
        else if (!strcmp(what, "draw")) cmd_draw();
        else if (!strcmp(what, "picture")) cmd_picture(line);
        else if (!strcmp(what, "cost")) {
            int n = 100000;
            sscanf(line, "cost %d", &n);
            u64 t0 = rt_now_ns();
            for (int i = 0; i < n; i++) { frame(); menu_draw(1920, 1080); }
            say("cost %.1f", (double)(rt_now_ns() - t0) / n);
        }
        else if (!strcmp(what, "where")) { frame(); say("where %d %d", on_pages, adjusting != 0); }
        else if (!strcmp(what, "toast")) cmd_toast();
        else if (!strcmp(line, "wait off")) { int c = menu_shader_wait(NULL); frame(); say("wait %d %d", c, menu_blocks_input()); }
        else if (sscanf(line, "home %d", &n) == 1) {   /* pad 1's Home button held (1) or let go (0) */
            fake_pad.connected = 1;
            fake_home = n ? 2 : 1;
            frame();
            say("ok");
        }
        else if (!strcmp(what, "wait")) {
            ShaderPrep p;
            memset(&p, 0, sizeof p);
            if (sscanf(line, "wait %d %d %d %d %d %15s %159[^\n]", &p.state, &p.tries, &p.done, &p.total, &p.left_s, p.code, p.why) < 6) { say("error"); continue; }
            int c = menu_shader_wait(&p);
            frame();
            say("wait %d %d", c, menu_blocks_input());
        }
        else if (!strcmp(what, "shapes") && sscanf(line, "shapes %399s", arg) == 1) {
            shapes = fopen(arg, "wb");
            if (shapes) { menu_draw(1920, 1080); fclose(shapes); }
            shapes = NULL;
            say("ok");
        }
        else if (!strcmp(what, "fight")) { fight = atoi(line + 5); say("ok"); }
        else if (!strcmp(what, "scene")) { fight_scene = atoi(line + 5); say("ok"); }   /* (game_fight_scene: 1, 0 or -1) */
        else if (!strcmp(what, "hid")) { unsigned long long b = strtoull(line + 4, NULL, 16); menu_pause_combo(0, &b); say("hid %llx", b); }
        else if (!strcmp(line, "line")) { if (line_hook) line_hook(NULL, NULL, NULL); say("ok %d", line_hook != NULL); }
        else if (!strcmp(what, "later") && sscanf(line, "later %lf", &secs) == 1) { clock_ahead += (u64)(secs * 1e9); say("ok"); }
        else if (!strcmp(what, "match")) { net_match = atoi(line + 5); frame(); say("ok"); }
        else if (!strcmp(what, "show") && sscanf(line, "show %lf", &secs) == 1) {
            u64 t0 = GetTickCount64(), presents = 0;
            unsigned before = seen.count;
            do {
                frame();
                menu_draw(1920, 1080);
                presents++;
                while (GetTickCount64() - t0 < presents * 1000 / 60) Sleep(1);
            } while (GetTickCount64() - t0 < (u64)(secs * 1000));
            say("show %u %u", (unsigned)presents, seen.count - before);
        }
        else if (!strcmp(what, "ask")) { menu_request_open(); say("ok"); }
        else if (!strcmp(what, "sign")) { signs = sign_beside = -1; sscanf(line + 4, "%d %d", &signs, &sign_beside); say("ok"); }
        else if (!strcmp(what, "press")) {
            static const char KEYS[] = "ABXY";   /* (in the order of B_A.. above) */
            const char *key = line[5] && line[6] ? strchr(KEYS, line[6]) : NULL;
            u64 b = 1ull << (key ? (unsigned)(key - KEYS) : (unsigned)B_A), was = b, none = 0;
            sign_drawn();
            i32 stick[2] = {0};
            if (menu_blocks_input()) b = 0;
            door_wait(0, &b, &stick[0], &stick[1]);
            door_press(0, &b);
            frame();
            door_wait(0, &none, &stick[0], &stick[1]);
            door_press(0, &none);
            say("press %d", b == was);
        }
        else if (!strcmp(what, "reads")) {
            u64 got = 0;
            i32 stick[4] = {0};
            int pressed = 0;
            for (int i = atoi(line + 5); i > 0; i--) {
                u64 b = 0;
                gfx_stat_presented++;
                if (signs >= 0 && signs < DOOR_COUNT) gfx_door_seen[signs] = gfx_stat_presented + 1;
                if (sign_beside >= 0 && sign_beside < DOOR_COUNT) gfx_door_seen[sign_beside] = gfx_stat_presented + 1;
                door_wait(0, &b, &stick[0], &stick[1]);
                door_press(0, &b);
                door_row(0, &b);
                door_give(0, &b, &stick[0], &stick[1], &stick[2], &stick[3]);
                if (b >> B_A & 1) pressed++;
                got |= b;
                frame();
            }
            say("reads %llx %d %d", (unsigned long long)got, menu_fps_level(), pressed);
        }
        else if (!strcmp(line, "f1")) { overlay_switch = !overlay_switch; frame(); say("ok"); }
        else if (!strcmp(what, "shop")) { sign_drawn(); menu_request_open_at(door_asked()); frame(); say("ok"); }
        else if (!strcmp(what, "fade")) {
            static struct { double ms; int up, blocks; unsigned dark, alpha; float rise; } f[1024];
            int fps = 60, k = 0;
            sscanf(line, "fade %lf %d", &secs, &fps);
            u64 t0 = rt_now_ns();
            for (; k < (int)(secs * fps + 0.5) && k < 1024; k++) {
                clock_held = t0 + (u64)k * 1000000000ull / (u64)fps;
                memset(&faded, 0, sizeof faded);
                frame();
                if (menu_visible()) menu_draw(1920, 1080);
                f[k].ms = (double)(clock_held - t0) / 1e6; f[k].up = pages_up(); f[k].blocks = menu_blocks_input();
                f[k].dark = faded.dark; f[k].alpha = faded.alpha; f[k].rise = faded.rise;
            }
            t0 += (u64)k * 1000000000ull / (u64)fps;
            clock_held = 0;
            clock_ahead += t0 - rt_now_ns();
            say("fade %d", k);
            for (int i = 0; i < k; i++) say("%.1f %d %d %u %u %.2f", f[i].ms, f[i].up, f[i].blocks, f[i].dark, f[i].alpha, f[i].rise);
        }
        else if (!strcmp(what, "shot") && sscanf(line, "shot %399s", arg) == 1) {
            static unsigned char picture[CANVAS_W * CANVAS_H][3];
            for (int i = 0; i < CANVAS_W * CANVAS_H; i++) {   /* (a sky over a chequered floor) */
                int x = i % CANVAS_W, y = i / CANVAS_W, light = (x / 60 + y / 60) % 2;
                picture[i][0] = (unsigned char)(y < 360 ? 90 : light ? 220 : 120);
                picture[i][1] = (unsigned char)(y < 360 ? 120 + y / 4 : light ? 190 : 90);
                picture[i][2] = (unsigned char)(y < 360 ? 230 : 60);
            }
            canvas = picture;
            if (menu_visible()) menu_draw(CANVAS_W, CANVAS_H);
            canvas = NULL;
            FILE *o = fopen(arg, "wb");
            if (o) { fwrite(picture, 3, CANVAS_W * CANVAS_H, o); fclose(o); }
            say(o ? "ok" : "error");
        }
        else if (!strcmp(what, "pages")) {
            seen.w = seen.h = 0;
            frame();
            menu_draw(1920, 1080);
            if (sscanf(line, "pages %399s", arg) == 1 && seen.w) {
                FILE *f = fopen(arg, "wb");
                if (f) { fwrite(seen.rgba, 4, (size_t)seen.w * seen.h, f); fclose(f); }
            }
            say("pages %d %u %u", pages_up(), seen.w, seen.h);
        }
        else if (!strcmp(what, "value")) {
            int is = 0, can = 0;
            sscanf(line, "value %d %d %d", &n, &is, &can);
            pages_value_now(n, is, can);
            say("ok");
        }
        else if (!strcmp(what, "valued") && sscanf(line, "valued %d", &n) == 1) say("valued %d", pages_value_asked(n));
        else if (!strcmp(what, "raw")) {
            memset(fake_axis, 0, sizeof fake_axis);
            sscanf(line, "raw %x %d %d %d %d", &fake_raw, &fake_axis[0], &fake_axis[1], &fake_axis[2], &fake_axis[3]);
            fake_raw_on = 1;
            say("ok");
        }
        else if (!strcmp(what, "vkey")) {
            int down = 0, mods = 0;
            sscanf(line, "vkey %i %d %d", &n, &down, &mods);
            say("vkey %d", menu_window_key(n, down, 0, mods));
        }
        else if (!strcmp(what, "text")) say("text %d", menu_window_text((unsigned)atoi(line + 4)));
        else if (!strcmp(what, "mouseup")) say("mouseup %d", menu_mouse_up());
        else if (!strcmp(what, "refused")) say("refused %d", menu_lobby_refused());
        else if (!strcmp(what, "online")) say("online %d", menu_private_room());
        else if (!strcmp(what, "old")) say("old %d", menu_too_old());
        else if (!strcmp(what, "present")) { menu_visible(); say("ok"); }   /* (as every present asks: private_play_notices) */
        else if (!strcmp(what, "mouse")) {
            int x = 0, y = 0, w = 1920, h = 1080;
            if (sscanf(line, "mouse %d %d %d %d", &x, &y, &w, &h) < 2) { say("error"); continue; }
            frame();
            menu_draw(1920, 1080);
            menu_mouse_move(x, y, w, h);
            frame();
            say("ok");
        }
        else if (!strcmp(what, "click") || !strcmp(what, "wheel")) {
            int key = !strcmp(line, "click L") ? MENU_MOUSE_LEFT : !strcmp(line, "click R") ? MENU_MOUSE_RIGHT
                    : !strcmp(line, "wheel U") ? MENU_WHEEL_UP : !strcmp(line, "wheel D") ? MENU_WHEEL_DOWN : 0;
            if (!key) { say("error"); continue; }
            frame();
            menu_draw(1920, 1080);
            menu_key(key);
            frame();
            say("ok");
        }
        else if (!strcmp(what, "net") && sscanf(line, "net %lf", &secs) == 1) {
            u64 end = GetTickCount64() + (u64)(secs * 1000);
            if (net_configured()) while (!net_local_ip() && GetTickCount64() < end) Sleep(20);
            say("net %d %d %d", net_protocol_wanted(), net_protocol_spoken(), net_lobby());
        } else if (!strcmp(what, "cal") && sscanf(line, "cal %x %x", (unsigned *)&cal_turned[0], (unsigned *)&cal_turned[1]) == 2) {
            cal_phase = PAD_CAL_REACH; frame(); say("ok");
        } else if (!strcmp(what, "pad") && sscanf(line, "pad %399s %d", arg, &n) >= 1) cmd_pad(arg, n);
        else if (!strcmp(what, "osk")) cmd_osk(line);
        else if (!strcmp(what, "oskstate")) {
            frame();
            say("oskstate %d %d %d|%s", editing == R_OSK, grid_r, grid_c, edit_buf);
        } else if (!strcmp(what, "oskresult") && sscanf(line, "oskresult %lf", &secs) == 1) {
            u64 end = GetTickCount64() + (u64)(secs * 1000);
            while (!osk_ask.done && GetTickCount64() < end) { frame(); Sleep(5); }
            if (osk_ask.done) say("oskresult %d|%s", osk_ask.ok, osk_ask.ok == 1 ? osk_ask.out : "");
            else say("oskresult pending");
        } else if (!strcmp(what, "corner")) {
            const char *modes = line[6] ? line + 7 : NULL;
            menu_corner(modes && !strcmp(modes, "-") ? "" : modes, 0);
            say("ok");
        } else if (!strcmp(what, "cornerhit")) {
            float x = 0, y = 0;
            if (sscanf(line, "cornerhit %f %f", &x, &y) < 2) { say("error"); continue; }
            say("cornerhit %d", menu_corner_hit(x, y));
        } else if (!strcmp(what, "livepicks")) {
            static const MenuPick two[2] = {{"m1", "Mode 1", "One."}, {"m2", "Mode 2", "Two."}};
            int opened = menu_picks_open("Made-up Modes", two, 2, 0, NULL, 0, NULL, 0, 1);
            frame();
            say(opened ? "ok" : "error");
        } else if (!strcmp(what, "livedone")) {
            int on[MENU_PICKS] = {0};
            frame();
            int ok = menu_picks_done(on, NULL);
            say("livedone %d %d%d", ok, on[0], on[1]);
        }
        else if (!strcmp(what, "picks")) cmd_picks(line);
        else if (!strcmp(what, "picksresult") && sscanf(line, "picksresult %lf", &secs) == 1) {
            u64 end = GetTickCount64() + (u64)(secs * 1000);
            while (!picks_ask.done && GetTickCount64() < end) { frame(); Sleep(5); }
            if (!picks_ask.done) { say("picksresult pending"); continue; }
            char ons[MENU_PICKS + 1];
            for (int k = 0; k < picks_ask.n; k++) ons[k] = picks_ask.on[k] ? '1' : '0';
            ons[picks_ask.n] = 0;
            say("picksresult %d %d %s", picks_ask.ok, picks_ask.cycle_at, ons);
        } else if (!strcmp(what, "quit")) break;
        else say("error");
    }
    fflush(stdout);
    exit(0);   /* (net_relay.c's exit handler: LEAVE) */
}

/* (debug_perf_session.c, not linked here: the session summary's clean end, kernel.c svcExitProcess, gpu_menu.c Quit, hle_settings.c restart) */
void perf_session_clean_exit(void) {}
