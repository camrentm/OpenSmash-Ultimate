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
 * preview, 1 to 9 the pictures of the game's own Games & More row, 10 to 16 those of OpenSmash's row, one for each of its
 * entries. The last seven are in no picture of the game's, so one of them drawn says that the row is ours and which entry is
 * picked, whoever opened what before: then A is taken as on the button, and opens the launcher's page for that entry
 * (gpu_pages.h PAGES_AT_ENTRY). 17 to 22 and 24 are for places of ours in screens of the game's (door_places): each
 * opens the page of an entry of the row, so the launcher need not know from where, or, from Options, one of three pages that no entry of
 * the row has. 17, 18, 19, 21 and 24 are buttons, there while they are
 * the picked one, the last three on tiles of the game's own (Controls, Display, Online), so there A can be the game's too: door_give; 20 is a shortcut in
 * Options, made where those tiles can't be ours: it is there for as long as that screen is, so X is
 * taken for it and A stays the game's, whose own buttons are picked with it. 22 is the letter in the side bar, which the game's program runs:
 * whether it stays drawn as picked once the bar is closed is not known, so it counts only beside 23, drawn while the bar is open. Then
 * nothing else of ours counts, as the menu behind the bar is still drawn, the picture of its last picked button too. B, and everything
 * else, stays the game's. In the game's own row nothing is taken. Under "text" our row has the game's pictures and no sign, so A goes to the game, whose
 * call for the shop opens the pages. */
#pragma once
const unsigned char door_sign[16] = {0xC0, 0xE7, 0xB4, 0x1D, 0x9E, 0xA3, 0x01};   /* (tools/menu_button.py SIGN) */
extern u64 gfx_door_seen[29];      /* gpu_texture.c, by sign: frames shown + 1 when its picture was last used for a draw; 0 never */
extern u64 gfx_stat_presented;
void menu_request_open_at(int at); /* gpu_menu.c */
int menu_blocks_input(void);
int menu_game_screen(void);
int pages_here(void);              /* gpu_pages.c */
enum { DOOR_ENTRY = 9, DOOR_ENTRIES = 7,     /* (the sign of entry n is DOOR_ENTRY + n: tools/menu_button.py ROW_SIGN) */
       DOOR_BAR_LETTER = 22, DOOR_BAR = 23,  /* (tools/menu_level.py BAR_SIGN, BAR_OPEN_SIGN) */
       DOOR_FPS = 25, DOOR_FPS_ASKS = 28,    /* (door_row: tools/menu_level.py FPS_SIGNS, FPS_ASK_SIGN) */
       DOOR_TILE = 8,                        /* (the entries from here on are those of the game's own tiles in Options) */
       DOOR_COUNT = 29 };                    /* (gpu_texture.h DOOR_SIGNS) */
/* The places in the game's own screens: sign, the entry whose page it opens (1 to 7 the row's, 8 Display, 9 Controllers, 10 Connection), the button of the pad that does, the place's name for
 * the log (tools/menu_level.py VAULT_SIGN, ONLINE_SIGN, OPTION_TILES, OPTIONS_SIGN, BAR_SIGN). The Options screen has no use for X: its script asks for
 * A, B, the directions and the key of the help sign, which says Y. */
static const struct { u8 sign, entry, key; const char *where; } door_places[] = {
    {17, 1, B_A, "Vault > Replays"}, {18, 5, B_A, "Online > Smash"}, {19, 9, B_A, "Options (controls)"}, {20, 4, B_X, "Options"},
    {21, 8, B_A, "Options (display)"}, {24, 10, B_A, "Options (online)"},
    {DOOR_BAR_LETTER, 7, B_A, "the side bar"}};
enum { DOOR_PLACES = sizeof door_places / sizeof *door_places };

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
 * opens, 1 to 10, or 0. Of two (one has just followed the other) the one drawn last; none while the button's own preview is there,
 * as the row comes or goes. With the side bar open: its letter or none. */
static u32 door_picked(u64 frames, int *entry) {
    u32 at = 0;
    const int bar = door_drawn(DOOR_BAR);
    *entry = 0;
    if (!bar && door_drawn(0)) return 0;
    for (u32 s = DOOR_ENTRY + 1; s < DOOR_COUNT; s++) {
        if ((s == DOOR_BAR_LETTER) != bar) continue;
        int opens = s <= DOOR_ENTRY + DOOR_ENTRIES ? (int)s - DOOR_ENTRY : 0;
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
    if (entry >= DOOR_TILE && !pages_here()) {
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
