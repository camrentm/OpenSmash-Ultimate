/* The main menu's OpenSmash button and row: which of them the player is on, and A there (hle_hid.c, at each read of a pad;
 * hle_applet.c shop()). A header of its own so that tools/dev/lobbymenutest.c has the same code.
 *
 * SSBU_SHOP_MENU=1 (a trial): A on the main menu's OpenSmash button opens the menu at once.
 * The game darkens the picture for about 0.3 s before it asks for the shop (hle_applet.c), a black moment before the
 * menu. So the press is taken here instead: while the button is the picked one, a new A opens the menu and is not
 * given to the game, which then neither darkens nor asks. The button is known to be picked by its round preview being
 * drawn: tools/menu_button.py draws that picture with door_sign as its first block, the renderers' shared reader
 * knows it by that and each renderer notes the frames it is used in (gpu_texture.h). Without the made files nothing
 * is taken here and the game's own call opens the menu as before.
 *
 * SSBU_MENU_LEVEL (an experiment: "1", "alone", "plate", "text", "row" or "control", tools/menu_level.py): A on the button is the game's,
 * whose script then opens a level of its menu. The signs drawn are told, each number as it comes and goes: 0 the button's
 * preview, 1 to 9 the pictures of the game's own Games & More row, 10 to 14 those of OpenSmash's row, one for each of its
 * tiles: Mods, Way to play, Profile, Manage install, News (row_entries; 15 and 16 are free). These five are in no picture of the game's, so one of
 * them drawn says that the row is ours and which tile is picked, whoever opened what before: then A is taken as on the button, and opens the launcher's page of that tile's entry
 * (gpu_pages.h PAGES_AT_ENTRY). 17 to 22 and 24 are for places of ours in screens of the game's (door_places): each
 * opens the page of an entry, so the launcher need not know from where. 17, 18, 19, 21 and 24 are buttons, there while they are
 * the picked one, the last three on tiles of the game's own (Controls, Display, Online), so there A can be the game's too: door_give; 20 is a shortcut in
 * Options, made where those tiles can't be ours: it is there for as long as that screen is, so X is
 * taken for it and A stays the game's, whose own buttons are picked with it. 29 is a clear picture that is there as long as the six tiles are,
 * where three of them are ours: door_wait knows the screen by it, and does without. 22 is the letter in the side bar, which the game's program runs:
 * whether it stays drawn as picked once the bar is closed is not known, so it counts only beside 23, drawn while the bar is open. Then
 * nothing else of ours counts, as the menu behind the bar is still drawn, the picture of its last picked button too. B, and everything
 * else, stays the game's. 30, the red mark on that letter, is no button's and opens nothing (gpu_texture.h DOOR_DOT). In the game's own row nothing is taken. Under "text" our row has the game's pictures and no sign, so A goes to the game, whose
 * call for the shop opens the pages. */
#pragma once
const unsigned char door_sign[16] = {0xC0, 0xE7, 0xB4, 0x1D, 0x9E, 0xA3, 0x01};   /* (tools/menu_button.py SIGN) */
extern u64 gfx_door_seen[31];      /* gpu_texture.c, by sign: frames shown + 1 when its picture was last used for a draw; 0 never */
extern u64 gfx_stat_presented;
u64 rt_now_ns(void);
void menu_request_open_at(int at); /* gpu_menu.c */
int menu_blocks_input(void);
int menu_game_screen(void);
int pages_here(void);              /* gpu_pages.c */
enum { DOOR_ROW = 9,                         /* (the sign of the row's tile n is DOOR_ROW + n: tools/menu_button.py ROW_SIGN) */
       DOOR_BAR_LETTER = 22, DOOR_BAR = 23,  /* (tools/menu_level.py BAR_SIGN, BAR_OPEN_SIGN) */
       DOOR_FPS = 25, DOOR_FPS_ASKS = 28,    /* (door_row: tools/menu_level.py FPS_SIGNS, FPS_ASK_SIGN) */
       DOOR_TILES = 29,                      /* (door_wait: the six tiles are on the screen; tools/menu_level.py TILES_SIGN) */
       DOOR_COUNT = 31 };                    /* (gpu_texture.h DOOR_SIGNS) */
/* The places in the game's own screens: sign, the entry whose page it opens (gpu_pages.h PAGES_AT_ENTRY), the button of the pad that does, the place's name for
 * the log (tools/menu_level.py VAULT_SIGN, ONLINE_SIGN, OPTION_TILES, OPTIONS_SIGN, BAR_SIGN). The Options screen has no use for X: its script asks for
 * A, B, the directions and the key of the help sign, which says Y. */
static const struct { u8 sign, entry, key; const char *where; } door_places[] = {
    {17, 1, B_A, "Vault > Replays"}, {18, 5, B_A, "Online > Smash"}, {19, 9, B_A, "Options (controls)"}, {20, 4, B_X, "Options"},
    {21, 8, B_A, "Options (display)"}, {24, 10, B_A, "Options (online)"},
    {DOOR_BAR_LETTER, 7, B_A, "the side bar"}};
enum { DOOR_PLACES = sizeof door_places / sizeof *door_places };
/* The entries of the row's tiles, in their order (tools/menu_level.py ENTRIES): Mods, Way to play, Profile, Manage install, News. */
static const u8 row_entries[] = {2, 6, 11, 12, 7};
enum { DOOR_ROW_TILES = sizeof row_entries };

/* An entry of the game's own tiles in Options (Display, Controls, Online). */
static int door_tile(int entry) { return entry >= 8 && entry <= 10; }

static int door_drawn_in(u32 sign, u64 frames) { return gfx_door_seen[sign] && gfx_stat_presented + 1 - gfx_door_seen[sign] <= frames; }
static int door_drawn(u32 sign) { return door_drawn_in(sign, 3); }

/* The place (door_places) a sign stands for; NULL: none, it is the row's or the game's. */
static const char *door_where(u32 sign, int *entry) {
    for (u32 i = 0; i < DOOR_PLACES; i++)
        if (door_places[i].sign == sign) { *entry = door_places[i].entry; return door_places[i].where; }
    return NULL;
}

/* The pad's button that opens the page of a sign: A, or a shortcut's own. */
static u32 door_key(u32 sign) {
    for (u32 i = 0; i < DOOR_PLACES; i++)
        if (door_places[i].sign == sign) return door_places[i].key;
    return B_A;
}

/* The sign of the button of ours that is picked, in OpenSmash's row or in a screen of the game's; 0: none is. *entry: whose page it
 * opens, 1 to 12, or 0. Of two (one has just followed the other) the one drawn last; none while the button's own preview is there,
 * as the row comes or goes. With the side bar open: its letter or none. */
static u32 door_picked(u64 frames, int *entry) {
    u32 at = 0;
    const int bar = door_drawn(DOOR_BAR);
    *entry = 0;
    if (!bar && door_drawn(0)) return 0;
    for (u32 s = DOOR_ROW + 1; s < DOOR_COUNT; s++) {
        if ((s == DOOR_BAR_LETTER) != bar) continue;
        int opens = s <= DOOR_ROW + DOOR_ROW_TILES ? row_entries[s - DOOR_ROW - 1] : 0;
        if ((opens || door_where(s, &opens)) && door_drawn_in(s, frames) && (!at || gfx_door_seen[s] > gfx_door_seen[at])) { at = s; *entry = opens; }
    }
    return at;
}

static void door_signs_tell(void) {
    static u8 drawn[DOOR_COUNT];
    for (u32 i = 0; i < sizeof drawn; i++) {
        int now = door_drawn(i);
        if (now == drawn[i]) continue;
        drawn[i] = (u8)now;
        fprintf(stderr, "[menu] sign %u %s\n", i, now ? "seen" : "gone");
    }
}

static int door_level(void) {      /* SSBU_MENU_LEVEL is one of its six */
    const char *l = getenv("SSBU_MENU_LEVEL");
    return l && (*l == '1' || !strcmp(l, "control") || !strcmp(l, "row") || !strcmp(l, "text") || !strcmp(l, "alone") || !strcmp(l, "plate"));
}

/* The tile whose A is the game's now, by its sign (door_give); 0 none. */
static u32 door_given;

/* An A that comes with the cursor's step in Options. What is drawn is known some frames late, so for a moment after a step nobody here can say
 * whose tile is picked: an A in the same moment as the arrow opened the game's Brightness screen in 4 of 5 tries, our page came in 7 of 7 with 20 to
 * 200 ms between (Windows, Direct3D 11). So that A is held back, and pressed anew for whoever has the tile once that is known: at once when the sign
 * of another tile of ours comes, else STEP_FRAMES shown and STEP_MS after the step. It needs both: 240 pictures a second are only 60 looks at the pad,
 * and a slow PC's pictures come later than its clock says. door_press runs after this and sees an A like any other. It is down for
 * PRESS_MS at least, so a tap shorter than the wait is not lost, and what is still held then goes on as the same press.
 *
 * Meanwhile the cursor must stay: a direction held so long that the game may be repeating it is taken off the pads, and so is all that is newly pressed,
 * until it is let go. A direction pressed just now stays, or the game might never see it. (That the game does not repeat within STEP_MS is a guess: if
 * it did, the cursor would go one tile too far.) A second A within the wait is part of the first.
 *
 * Only while the tiles are known to be there and the launcher has pages. The sign DOOR_TILES says it. Without that sign: from the first tile of ours
 * that was seen picked until a button goes to the game that may lead away (any but the directions). So the first step of a visit that begins on
 * a tile of the game's is not covered then. door_give's own A comes after all this and is never seen here. */
enum { STEP_FRAMES = 7, STEP_MS = 110,        /* (three frames late, door_drawn's three more in which the last tile's sign still counts, and one) */
       WAIT_MOST_MS = 500, PRESS_FRAMES = 3, PRESS_MS = 50, STICK_STEP = 8192 };
static int tiles_known, tiles_left;           /* (without DOOR_TILES: they are there; a button went to the game since, and a sign still counts) */

static u32 door_tiles_drawn(void) {           /* a bit for each sign of a tile */
    u32 drawn = 0;
    for (u32 i = 0; i < DOOR_PLACES; i++)
        if (door_tile(door_places[i].entry) && door_drawn(door_places[i].sign)) drawn |= 1u << door_places[i].sign;
    return drawn;
}

static void door_tiles_leave(void) { tiles_known = 0; tiles_left = 1; }

static int door_tiles_up(void) {              /* 0, 1, or 2 by the screen's own sign */
    static int told;
    const int own = door_drawn(DOOR_TILES);
    const u32 drawn = door_tiles_drawn();
    told |= own;
    if (door_given) door_tiles_leave();
    for (u32 s = 0; s < 19 && tiles_known; s++)   /* (the main menu, our row, Online > Smash or the Vault) */
        if (door_drawn(s)) tiles_known = 0;
    if (!drawn) tiles_left = 0;
    else if (!tiles_left) tiles_known = 1;
    if (door_drawn(DOOR_BAR)) return 0;
    return told ? own * 2 : tiles_known;
}

static struct { u64 frame, ms; u32 drawn; int any, clean; } step;   /* (the cursor's last: the signs that counted then; clean: the one before had settled) */
static int door_settled(u64 ms) { return !step.any || (gfx_stat_presented - step.frame >= STEP_FRAMES && ms - step.ms >= STEP_MS); }
static void door_step(u64 ms) {
    step.clean = door_settled(ms);
    step.any = 1;
    step.frame = gfx_stat_presented;
    step.ms = ms;
    step.drawn = door_tiles_drawn();
}
static int door_grew(i32 now, i32 was) { return now && (now > 0 ? now > was : now < was); }

static void door_wait(u32 id, u64 *buttons, i32 *lx, i32 *ly) {
    enum { NONE, WAITS, GIVES };
    static struct { u64 was, off, since; i32 x, y; int stick_off, moves; } pads[8];   /* (off: not the game's until let go; since: a direction is held) */
    static int on = -1, phase, was_up;
    static u32 owner;
    static u64 asked, given, given_frame;
    const u64 A = 1ull << B_A, DIRS = 15ull << B_LEFT;    /* (left, up, right, down) */
    if (on < 0) {
        const char *e = getenv("SSBU_SHOP_MENU");
        on = e && *e == '1' && door_level();
    }
    if (!on || id >= 8) return;
    const u64 ms = rt_now_ns() / 1000000;
    if (menu_blocks_input()) {   /* (a page or the menu has the pads: what waited is dropped) */
        phase = NONE;
        memset(pads, 0, sizeof pads);
        return;
    }
    const int up = door_tiles_up();
    if (up == 2 && !was_up) door_step(ms);   /* (the screen has just come: its picked tile is as new as after a step) */
    was_up = up;

    const u64 fresh = *buttons & ~pads[id].was;
    const i32 x = *lx / STICK_STEP, y = *ly / STICK_STEP;
    const int centred = !pads[id].x && !pads[id].y;
    int push = door_grew(x, pads[id].x) || door_grew(y, pads[id].y);   /* (each quarter further is a step: which of them is the game's is not known) */
    pads[id].was = *buttons;
    pads[id].x = x; pads[id].y = y;
    pads[id].off &= *buttons;
    if (!x && !y) pads[id].stick_off = 0;
    if (phase && id != owner && ms - asked > 4 * WAIT_MOST_MS) phase = NONE;   /* (the pad that asked is gone) */
    if (phase) {
        pads[id].off |= fresh;
        if (push && centred) pads[id].stick_off = 1;
    }
    if (pads[id].stick_off) push = 0;
    if ((fresh & ~pads[id].off & DIRS) || push) door_step(ms);
    const int moves = (*buttons & ~pads[id].off & DIRS) || (!pads[id].stick_off && (x || y));
    if (moves && !pads[id].moves) pads[id].since = ms;
    pads[id].moves = moves;

    const int asks = !phase && fresh & A && up && !door_given && pages_here();
    if (!phase && fresh & ~(DIRS | A)) door_tiles_leave();
    if (asks || phase)
        for (int i = 0; i < 8; i++) {   /* (a direction the game may be repeating) */
            if (!pads[i].moves || ms - pads[i].since < STEP_MS) continue;
            pads[i].off |= pads[i].was & DIRS;
            pads[i].stick_off = 1;
            pads[i].moves = 0;
            if (asks) door_step(ms);
        }
    int entry = 0;
    if (asks && !door_settled(ms)) { phase = WAITS; owner = id; asked = ms; }
    else if (!phase && fresh & A && !door_picked(3, &entry)) door_tiles_leave();
    if (phase == WAITS && id == owner) {
        const u32 sign = door_picked(3, &entry);
        const int ours = door_tile(entry), came = ours && step.clean && !(step.drawn >> sign & 1);
        if (came || door_settled(ms) || ms - asked >= WAIT_MOST_MS) {
            phase = GIVES;
            given = ms;
            given_frame = gfx_stat_presented;
            fprintf(stderr, "[menu] Options: A came with a step of the cursor and waited %u ms: the tile is %s\n", (unsigned)(ms - asked), ours ? "ours" : "the game's");
            if (!ours) door_tiles_leave();
        }
    } else if (phase == GIVES && id == owner && gfx_stat_presented - given_frame >= PRESS_FRAMES && ms - given >= PRESS_MS) phase = NONE;
    if (phase == GIVES) {   /* (no direction beside the press, nor on the screen it opens) */
        pads[id].off |= *buttons & DIRS;
        if (x || y) pads[id].stick_off = 1;
        pads[id].moves = 0;
    }
    *buttons &= ~pads[id].off;
    if (pads[id].stick_off) *lx = *ly = 0;
    if (phase == WAITS && id == owner) *buttons &= ~A;
    if (phase == GIVES && id == owner) *buttons |= A;
}

static void door_press(u32 id, u64 *buttons) {
    static int on = -1, level;
    static u64 held[8], taken[8];   /* (of A and X: those that were down at the last read, those of them that are not the game's) */
    static u32 picked;        /* (0 nothing, 1 the row or the button, else the sign of a place) */
    if (on < 0) {
        const char *e = getenv("SSBU_SHOP_MENU");
        level = door_level();
        on = e && *e == '1';
        if (on && level) fprintf(stderr, "[menu] SSBU_MENU_LEVEL=%s: A on the OpenSmash button is the game's\n", getenv("SSBU_MENU_LEVEL"));
    }
    if (!on || id >= 8) return;
    if (level) door_signs_tell();
    int entry = 0, of = 0;
    u32 sign = level ? door_picked(3, &entry) : 0;
    /* (a tile of the game's opens the game's own screen where there is no page to go there from, or the player would never come to it) */
    if (door_tile(entry) && !pages_here()) {
        static int told;
        if (!told++) fprintf(stderr, "[menu] no launcher's pages behind the game: Controls, Display and Online in Options open the game's own screens\n");
        sign = 0; entry = 0;
    }
    u32 now = level ? sign != 0 : door_drawn(0) != 0;
    const char *where = door_where(sign, &of), *was = door_where(picked, &of);
    if (where) now = sign;
    const u32 key = door_key(sign);
    if (now != picked) {
        const int was_key = was && door_key(picked) != B_A;
        picked = now;
        if (was_key) fprintf(stderr, "[menu] OpenSmash's shortcut in %s is no longer on the screen\n", was);
        else if (was) fprintf(stderr, "[menu] OpenSmash's button in %s is no longer the picked one\n", was);
        if (where && key != B_A) fprintf(stderr, "[menu] OpenSmash's shortcut in %s is on the screen: X opens the page of entry %d\n", where, entry);
        else if (where) fprintf(stderr, "[menu] OpenSmash's button in %s is the picked one: A opens the page of entry %d\n", where, entry);
        else if (level && (now || !was)) fprintf(stderr, "[menu] OpenSmash's row is %s\n", now ? "open: A opens the page of its picked entry" : "no longer open");
        else if (!level) fprintf(stderr, "[applet] the OpenSmash button is %s\n", now ? "the picked one: A opens the menu" : "no longer the picked one");
    }
    const u64 down = *buttons & (1ull << B_A | 1ull << B_X), press = down & ~held[id] & 1ull << key;
    held[id] = down;
    taken[id] &= down;
    if (press && now && !(sign && sign == door_given)) {
        taken[id] |= press;
        if (where && key != B_A) fprintf(stderr, "[menu] X on OpenSmash's shortcut in %s: the page of entry %d opens\n", where, entry);
        else if (where) fprintf(stderr, "[menu] A on OpenSmash's button in %s: the page of entry %d opens\n", where, entry);
        else if (level) fprintf(stderr, "[menu] A on entry %d of OpenSmash's row: its page opens\n", entry);
        else fprintf(stderr, "[applet] A on the OpenSmash button: the settings menu opens (SSBU_SHOP_MENU=1)\n");
        menu_request_open_at(level ? PAGES_AT_ENTRY + entry : PAGES_AT_BUTTON);
    }
    *buttons &= ~taken[id];   /* (not the game's, for as long as it is held) */
}

/* A row of our page has asked for the game's own screen behind the tile the page was opened from (gpu_pages.h PAGES_ORDER_GAME_SCREEN). Once the
 * pages are gone and nothing is held, A is pressed on the pad for a moment, and as door_press has had its look by then, it is the game's: its selector
 * decides the tile as by the player's own press, with nothing of the game's changed for it. Only while that tile's sign is drawn; with any other thing
 * picked nothing is pressed. As long as A is down nothing else is, so the cursor can't leave the tile under it. Until the tile's sign has gone A
 * stays the game's there, so that a second press does not open our page over the screen that is just coming.
 * The press is on every pad, as any of them moves the menu (door_row does the same). */
enum { GIVE_HOLD = 10, GIVE_WAIT = 300 };   /* (frames shown: A is down; after so many the game has not taken it) */
static void door_give(u32 id, u64 *buttons, i32 *lx, i32 *ly, i32 *rx, i32 *ry) {
    static const u8 SCREENS[] = {19, 21, 24};   /* (the tiles' signs, by PAGES_SCREEN_* from 1) */
    static u64 from;                        /* (the frame the press began in) */
    static const char *name;
    if (id >= 8 || menu_blocks_input()) return;
    const u32 screen = (u32)menu_game_screen();
    if (screen) {
        const u32 sign = screen <= sizeof SCREENS ? SCREENS[screen - 1] : 0;
        int entry = 0;
        if (sign && door_level() && door_picked(3, &entry) == sign) {
            door_given = sign;
            name = door_where(sign, &entry);
            from = gfx_stat_presented;
            fprintf(stderr, "[menu] the game's own screen of %s: A is pressed on its tile\n", name);
        } else fprintf(stderr, "[menu] the game's own screen %u was asked for, but its tile in Options is not the picked one: nothing is pressed\n", screen);
    }
    if (!door_given) return;
    const u64 since = gfx_stat_presented - from;
    if (!door_drawn(door_given)) {
        fprintf(stderr, "[menu] the game's own screen of %s: the tiles are gone, the game opens it\n", name);
        door_given = 0;
    } else if (since < GIVE_HOLD) {
        *buttons = 1ull << B_A;
        *lx = *ly = *rx = *ry = 0;
    } else if (since >= GIVE_WAIT) {
        fprintf(stderr, "[menu] the game's own screen of %s: the tiles are still there, A on this one opens our page again\n", name);
        door_given = 0;
    }
}

/* (shop()) What the game's call for the shop opens: the page of the picked button of ours when that was on the picture up to a moment
 * ago (the game may darken it before it asks), else what the button does. A shortcut is nobody's pick, so it has no part in this. */
int door_asked(void) {
    int entry = 0;
    if (door_level() && door_key(door_picked(60, &entry)) != B_A) entry = 0;
    return entry ? PAGES_AT_ENTRY + entry : PAGES_AT_BUTTON;
}

/* SSBU_MENU_ROWS=1 (a trial, beside SSBU_MENU_LEVEL=1): our row "Show FPS" in the game's Options > Smash (tools/menu_level.py add_fps_row). Its set
 * choice is told by a sign, 25 Off, 26 FPS, 27 Details: one of the three is drawn for as long as the screen is. Another one than before is the
 * player's change: the overlay is set at once and saved, as by the settings menu's own row (gpu_menu.c). What the row says as the screen
 * opens is no change: it is only kept to compare with.
 * The row can't ask what is true (F1, F2, the settings menu and the launcher change it too), so it is put right from here. For its first 40 frames
 * its script shows the sign 28 and takes left and right for this row alone, wherever the cursor is; nothing else on the screen hears
 * them then, nor for 20 frames more. While 28 is drawn and the row says something else than what is true, left or right is held on the pad until it
 * says that. Without the sign nothing is ever pressed. What is drawn is known a few frames late, so a value counts once it has stood for six. */
int menu_fps_level(void);          /* (gpu_menu.c) 0 off, 1 the frame rate, 2 with its details; -1: not known yet */
void menu_fps_set(int level);
enum { ROW_STANDS = 6, ROW_HOLD = 12, ROW_PAUSE = 8 };   /* (frames shown: a value has settled; the longest press; before the next one) */

static void door_row(u32 id, u64 *buttons) {
    static const char *const SAYS[] = {"Off", "FPS", "Details"};
    static int on = -1, shown = -1, kept = -1, told = -1;   /* (what the row says now, what it said once settled, the last value told as not true) */
    static u64 frame, since, from, press;                   /* (the frame looked at, that `shown` came in, that the press began in, its button) */
    if (on < 0) {
        const char *m = getenv("SSBU_SHOP_MENU"), *l = getenv("SSBU_MENU_LEVEL"), *r = getenv("SSBU_MENU_ROWS");
        on = m && *m == '1' && l && (*l == '1' || !strcmp(l, "plate")) && r && *r == '1';
    }
    if (!on || id >= 8) return;
    if (frame != gfx_stat_presented) {   /* (once a frame, whichever pad is read; the press is on them all, as any of them moves the menu) */
        int now = -1;
        frame = gfx_stat_presented;
        for (int n = 0; n < 3; n++)
            if (door_drawn(DOOR_FPS + n) && (now < 0 || gfx_door_seen[DOOR_FPS + n] > gfx_door_seen[DOOR_FPS + now])) now = n;
        if (now != shown) { shown = now; since = frame; }
        const int level = menu_fps_level();
        if (now < 0) { kept = told = -1; press = 0; }
        else if (door_drawn(DOOR_FPS_ASKS)) {
            kept = -1;
            if (level < 0 || now == level) press = 0;
            else if (press && frame - from >= ROW_HOLD) { press = 0; from = frame; }
            else if (!press && frame - since >= 2 && (!from || frame - from >= ROW_PAUSE)) {
                press = 1ull << ((level - now + 3) % 3 == 1 ? B_RIGHT : B_LEFT);
                from = frame;
                if (told != now) fprintf(stderr, "[menu] Show FPS in Options > Smash says %s, and %s is set: the row is put right\n", SAYS[now], SAYS[level]);
                told = now;
            }
        } else {
            press = 0;
            if (frame - since >= ROW_STANDS && now != kept) {
                if (kept < 0) fprintf(stderr, "[menu] Show FPS in Options > Smash is on the screen: %s%s\n", SAYS[now], level < 0 || now == level ? "" : ", which is not what is set; nothing is changed until the player picks one");
                else {
                    fprintf(stderr, "[menu] Show FPS in Options > Smash: the player sets %s\n", SAYS[now]);
                    menu_fps_set(now);
                }
                kept = now;
            }
        }
    }
    *buttons |= press;
}
