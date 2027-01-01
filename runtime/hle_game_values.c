/* The game's own option values, read and set while it runs: the levels of its music, effects and voices, its brightness and its radar, for the
 * launcher's page Options > Display, and its menus' rumble, for Options > Controls (gpu_pages.h, PAGES_ORDER_GAME_VALUE).
 *
 * The levels are set as the sliders in the game's Options > Sound set them: by the game's own functions, on the thread of its main loop
 * (frame_hooks.h FRAME_HOOK_END). 13.0.5; seen in the binary unless it says otherwise:
 *   main+0x53082c8  three sets of 16 bytes: the sound mode (an int), then music, effects and voices (floats, 0 to 100). The first is the
 *                   television's (measured: it is what the Sound screen shows and what is heard here). It lies in an object that is there
 *                   once bit 0 of main+0x53144d8 is set. Measured: all of it is 0 from the start until the game's Sound screen is opened,
 *                   though the saved levels are heard. What fills it then was not found.
 *   main+0x1d53de0  sets the music's level: w1 the set, s0 the level. Heard at once, and kept in the set. x0 is not read. It does
 *                   nothing where the set has that level already, so an empty set is filled first (sets_fill): else 0 would not be taken.
 *   main+0x1d53f10  the same for the effects, main+0x1d54020 for the voices.
 *   main+0x1d53a00  gives a whole set to the sound: from the sets, not from the save. Called while they are empty it would silence the
 *                   game, so it is not used.
 *   main+0x593b438  the sound's own object, by two pointers. The music's function writes into it without a look, so nothing is
 *                   called before it is there; its byte 1 is not 0 once levels are taken.
 *   main+0x5314510  the options as the save has them, by a few pointers (options_kept); system_data.bin has them at SAVE_OPTIONS.
 *                   Measured by changing them in the game: + 0 the radar, + 0x67 the menus' rumble (0 or 1), + 0x6a the television's three
 *                   levels, a byte each. Behind each set of levels comes the next set's mode. Leaving Options > Controls compares the
 *                   rumble's byte and writes it, and nothing else with it, so the byte is taken for the place the rumble is read from:
 *                   inferred, its reader was not seen.
 *
 * The brightness is a byte of the same save, 0 to 100, at SAVE_BRIGHTNESS of system_data.bin. The options lie inside the whole save in
 * memory (told by its first 8 bytes, the file's size and format), and the byte there follows the slider of the game's own Brightness
 * screen as it moves (measured), while the file has it after OK. So that byte is what is read and set here. The byte alone changed the
 * picture only after a restart (measured): the game's slider also writes a factor for the picture (shade_at), and so does this.
 * Tried in the real game: the picture follows each step as with the game's slider, also at 0 and 100, in a match and after a restart.
 * =log says a second after a level was set whether the game has left it there (brightness_after). This is the television's; where the
 * handheld's lies is not known, and it is left alone.
 *
 * The radar is the first byte of the options: 2 big, 1 small, 0 none. Measured by watching that byte in the running game: a match reads
 * it once, 2 to 3 seconds before its clock starts, and keeps it as a number of its own (anything over 2 becomes 2). It does not look
 * again, so a running match keeps its radar and the next one has the new one. The game's Options > Smash fills a copy from the options
 * each time it is opened and writes them on OK, so nothing but the byte is set here. The three bytes behind it are other options of that
 * screen and are left alone. Not tried in the real game: the radar's size on the screen after a change from the page.
 *
 * So the levels are known from the moment the save is read: from its bytes while the sets are empty, after that only while both
 * places say the same.
 *
 * What is set here is written to the save's bytes in memory, which the game's next save writes, and into the save's file (file_keep,
 * hle_fs.c system_save_bytes), as the game may be closed before it saves again. The game asks for a save by an entry in a list of
 * its own, made in the middle of the code that leaves Options > Controls: there is no function to call for it, and what else hangs on
 * such an entry is not known, so that way is not taken.
 *
 * A level that the page still holds (PAGES_VALUE_HELD) is set but not written into the file: B puts the old one back, and a crash in
 * between must not keep a number nobody chose.
 * SSBU_GAME_VALUES=0 leaves this out; =log also tells every change of the bytes around, and where the save's brightness lies in
 * memory (brightness_told), for finding where the game takes that from. Tried in the real game: setting the levels. So were the levels
 * from the start, the rumble's switch and the file. */
#ifdef _WIN32
#define _CRT_SECURE_NO_WARNINGS
#endif
#include <stdio.h>
#include <stdlib.h>
#include <string.h>
#include "host.h"
#include "module.h"
#include "frame_hooks.h"
#include "gpu_pages.h"

int rt_is_function(u64 addr);   /* (host.c) */
int system_save_bytes(u64 at, const u8 *had, u8 *bytes, u32 n, const char **why);   /* (hle_fs.c) */
LONG system_saves(void);

#define LEVELS 0x71053082c8ull
#define LEVELS_MADE 0x71053144d8ull
#define MIXER 0x710593b438ull
#define OPTIONS_KEPT 0x7105314510ull
#define PICTURE 0x7105337ce8ull
enum { SHADE = 0x9da0 };
enum { SETS = 3, KINDS = 3, VALUES = PAGES_VALUES, RUMBLE = PAGES_VALUE_MENU_RUMBLE, BRIGHTNESS = PAGES_VALUE_BRIGHTNESS, RADAR = PAGES_VALUE_RADAR, KEPT_RADAR = 0, KEPT_RUMBLE = 0x67, KEPT_LEVELS = 0x6a, LOOK_EVERY = 6, SURE = 5, LATE = 60 * 30 / LOOK_EVERY, SETTLED = 60 / LOOK_EVERY };
static const u64 SETTER[KINDS] = {   /* (in the order of gpu_pages.h PAGES_VALUE_MUSIC) */
    0x7101d53de0ull, 0x7101d53f10ull, 0x7101d54020ull};

typedef struct Sets { u32 mode[SETS]; float level[SETS][KINDS]; } Sets;

static const char *const NAME[VALUES] = {"music", "effects", "voices", "menu rumble", "brightness", "radar"};

/* The save's bytes for them: from the rumble's to the last level of the last set. The brightness and the radar are a byte each, elsewhere. */
#define SAVE_HEAD (0x1bull << 32 | 0x5b4af8)   /* (how the whole save begins: its size, its format) */
enum { SAVE_OPTIONS = 0x3c6030, SAVE_BRIGHTNESS = 0x424092, FILED = KEPT_LEVELS + 4 * SETS - 1 - KEPT_RUMBLE, FILE_TRIES = 60 };

static int logs, sure, looks, late_told, given_up_;   /* (the game's thread) */
/* (SSBU_GAME_VALUES=nobrightness leaves the row to the game's own Brightness screen) */
static int bright_on;
static u8 held[VALUES];                               /* (a row of the page is held and not kept yet: not for the file) */
static int radar_known;
static int bright_known, bright_age = -1;             /* (the looks since the brightness was set here, -1: told, or never set) */
static int ours[VALUES];                              /* what was set here last, -1 nothing */
static int told[VALUES], last[VALUES], steady[VALUES];

static void given_up(const char *why) {
    given_up_ = 1;
    for (int k = 0; k < VALUES; k++) pages_value_now(k, 0, 0);
    fprintf(stderr, "[values] the launcher's page has no levels of the game's: %s. Its own Options > Sound has them\n", why);
}

static int sets_read(Sets *s) {
    u64 made, at[2 * SETS];
    if (!kernel_read64(LEVELS_MADE, &made) || !(made & 1)) return 0;
    for (int i = 0; i < 2 * SETS; i++)
        if (!kernel_read64(LEVELS + 8ull * i, &at[i])) return 0;
    for (int i = 0; i < SETS; i++) {
        s->mode[i] = (u32)at[2 * i];
        memcpy(s->level[i], (const char *)&at[2 * i] + 4, sizeof s->level[i]);
        for (int k = 0; k < KINDS; k++)
            if (!(s->level[i][k] >= 0 && s->level[i][k] <= 100)) return 0;   /* (no number at all is none either) */
    }
    return 1;
}

/* Where the options lie as the save has them, 0 while they are not there. */
static u64 options_kept(void) {
    static const u8 STEPS[] = {0, 0x78, 0, 0};
    u64 at, rest;
    if (!kernel_read64(OPTIONS_KEPT, &at)) return 0;
    for (u32 i = 0; i < sizeof STEPS; i++)
        if (!at || !kernel_read64(at + STEPS[i], &at)) return 0;
    return at && kernel_read64(at, &rest) && kernel_read64(at + 0x68, &rest) && kernel_read64(at + 0x70, &rest) ? at : 0;
}
static u64 kept_level(u64 kept, int set, int kind) { return kept + KEPT_LEVELS + 4ull * set + kind; }
static u32 file_place(int k) { return k == BRIGHTNESS ? SAVE_BRIGHTNESS : SAVE_OPTIONS + (k == RADAR ? KEPT_RADAR : k == RUMBLE ? KEPT_RUMBLE : KEPT_LEVELS + k); }
static u64 kept_value(u64 kept, int k) { return kept - SAVE_OPTIONS + file_place(k); }   /* (the brightness: only where bright_there) */

/* What darkens the picture: a factor the game keeps with its screen, 1 at 50, higher is darker. Its own slider writes the byte and
 * this factor by this formula; the game makes it from the saved byte when it starts (read in its code, and measured: the byte alone
 * changed the picture only after a restart). 0: not there now. */
static float shade_of(int brightness) {
    const float f = (float)(100 - brightness) * 0.01010101f + 0.48989904f;
    return f < 0.5f ? 0.5f : f > 1.5f ? 1.5f : f;
}
static u64 shade_at(void) {
    u64 at, rest;
    if (!kernel_read64(PICTURE, &at) || !at || !kernel_read64(at + 8, &at) || !at || !kernel_read64(at, &at) || !at) return 0;
    return !(at & 3) && kernel_read64((at + SHADE) & ~7ull, &rest) ? at + SHADE : 0;
}
static int shade_fits(int brightness) {
    const u64 at = shade_at();
    u64 around;
    float f;
    if (!at || !kernel_read64(at & ~7ull, &around)) return 0;
    const u32 bits = (u32)(at & 4 ? around >> 32 : around);
    memcpy(&f, &bits, 4);
    const float off = f - shade_of(brightness);
    return off > -0.004f && off < 0.004f;   /* (a step of the slider is 0.0101) */
}
/* The options lie inside the whole save, and its brightness is one. It is only known while the picture's factor is the one that this
 * number gives: in handheld mode the game takes another byte, and nothing is set on a guess. */
static int bright_there(u64 kept) {
    u64 head, around;
    return kept && kernel_read64(kept - SAVE_OPTIONS, &head) && head == SAVE_HEAD && kernel_read64(kept_value(kept, BRIGHTNESS) & ~7ull, &around) &&
           ld8(kept_value(kept, BRIGHTNESS)) <= 100 && shade_fits(ld8(kept_value(kept, BRIGHTNESS)));
}

static int radar_there(u64 kept) { return kept && ld8(kept + KEPT_RADAR) <= 2; }

static int mixer_there(void) {
    u64 at, state;
    return kernel_read64(MIXER, &at) && at && kernel_read64(at, &at) && at && kernel_read64(at, &state) && (state >> 8 & 0xff) && kernel_read64(at + 0x178, &state);
}

static int same(u8 kept, float level) { return (u8)level == kept; }

/* All nine levels in both places, and one of them not 0: both are 0 before the save is read. */
static int agree(const Sets *s, u64 kept) {
    int some = 0;
    for (int i = 0; i < SETS; i++)
        for (int k = 0; k < KINDS; k++) {
            if (!same(ld8(kept_level(kept, i, k)), s->level[i][k])) return 0;
            some |= s->level[i][k] > 0;
        }
    return some;
}

/* The save's bytes can be the options: levels up to 100, the modes and the rumble as small as the game takes them. */
static int kept_fine(u64 kept) {
    if (ld8(kept + KEPT_RUMBLE) > 1) return 0;
    for (int i = 0; i < SETS; i++) {
        if (ld8(kept_level(kept, i, 0) - 1) > 2) return 0;
        for (int k = 0; k < KINDS; k++)
            if (ld8(kept_level(kept, i, k)) > 100) return 0;
    }
    return 1;
}

/* The game has not filled its sets yet: then `s` gets the save's levels. 1 if so. */
static int sets_empty(Sets *s, u64 kept) {
    for (int i = 0; i < SETS; i++)
        for (int k = 0; k < KINDS; k++)
            if (s->level[i][k] != 0) return 0;
    if (!kept_fine(kept)) return 0;
    for (int i = 0; i < SETS; i++)
        for (int k = 0; k < KINDS; k++) s->level[i][k] = ld8(kept_level(kept, i, k));
    return 1;
}

/* The game's own sets as they are once its Sound screen was opened, but for the modes, whose numbers there are not known. */
static void sets_fill(const Sets *s) {
    for (int i = 0; i < SETS; i++)
        for (int k = 0; k < KINDS; k++) {
            u32 bits;
            memcpy(&bits, &s->level[i][k], 4);
            st32(LEVELS + 16ull * i + 4 + 4 * k, bits);
        }
}

static void bytes_told(const Sets *s, u64 kept) {
    static char was[400];
    char now[400];
    int n = 0;
    if (s) for (int i = 0; i < SETS; i++) n += snprintf(now + n, sizeof now - n, "set %d: mode %u, %g %g %g; ", i, s->mode[i], s->level[i][0], s->level[i][1], s->level[i][2]);
    else n = snprintf(now, sizeof now, "no levels yet; ");
    if (kept) {
        n += snprintf(now + n, sizeof now - n, "kept: +00 %02x, +67", ld8(kept));
        for (int i = 0x67; i < 0x75; i++) n += snprintf(now + n, sizeof now - n, " %02x", ld8(kept + i));
    } else snprintf(now + n, sizeof now - n, "kept: not there yet");
    if (!strcmp(now, was)) return;
    memcpy(was, now, sizeof was);
    fprintf(stderr, "[values] %s\n", now);
}

/* One level, as the game's slider sets it. */
static void set_level(Cpu *c, const Sets *s, u64 kept, int kind, int to) {
    const int before = (int)s->level[0][kind];
    const u64 at = kept_level(kept, 0, kind);
    if (to == before) return;
    Cpu saved = *c;
    c->sp = (c->sp - 0x200) & ~15ull;   /* (below the caller's frame) */
    c->x[0] = c->x[1] = 0;              /* (the first set) */
    memset(&c->v[0], 0, sizeof c->v[0]);
    c->v[0].f[0] = (float)to;
    rt_call(c, SETTER[kind]);
    *c = saved;
    Sets now;
    if (!sets_read(&now) || (int)now.level[0][kind] != to) { given_up("it did not take one"); return; }
    ours[kind] = to;
    /* (another number there: the game's own Sound screen has changed the level and not kept it yet) */
    if (same(ld8(at), s->level[0][kind])) st8(at, (u8)to);
    else fprintf(stderr, "[values] %s: not written where the save is taken from, which has %u and not %d\n", NAME[kind], ld8(at), before);
}

static void set_rumble(u64 kept, int to) {
    if (ld8(kept + KEPT_RUMBLE) == to) return;
    st8(kept + KEPT_RUMBLE, (u8)to);
    ours[RUMBLE] = to;
}

static void set_radar(u64 kept, int to) {
    if (ld8(kept + KEPT_RADAR) == to) return;
    st8(kept + KEPT_RADAR, (u8)to);
    ours[RADAR] = to;
}

static void set_brightness(u64 kept, int to) {
    const u64 at = kept_value(kept, BRIGHTNESS), shade = shade_at();
    if (ld8(at) == to || !shade) return;
    const float f = shade_of(to);
    u32 bits;
    memcpy(&bits, &f, 4);
    st8(at, (u8)to);
    st32(shade, bits);   /* (as the game's own slider does: the byte is only what it saves) */
    ours[BRIGHTNESS] = to;
    bright_age = 0;
}
/* For =log: whether the game has left it as it was set, a second later. */
static void brightness_after(u64 kept) {
    if (bright_age < 0 || ++bright_age <= SETTLED) return;
    const int now = ld8(kept_value(kept, BRIGHTNESS));
    bright_age = -1;
    if (!logs) return;
    if (now == ours[BRIGHTNESS]) fprintf(stderr, "[values] brightness: a second after it was set to %d it is still %d\n", ours[BRIGHTNESS], now);
    else fprintf(stderr, "[values] brightness: a second after it was set to %d it is %d: the game has changed it\n", ours[BRIGHTNESS], now);
}

static int value_now(const Sets *s, u64 kept, int k) { return k < KINDS ? (int)s->level[0][k] : ld8(kept_value(kept, k)); }

/* Told once a value stays where it is, not for each step of a slider. */
static void values_told(const Sets *s, u64 kept) {
    for (int k = 0; k < VALUES; k++) {
        if (k == BRIGHTNESS && !(bright_on && bright_there(kept))) continue;
        if (k == RADAR && !(radar_known && radar_there(kept))) continue;
        const int now = value_now(s, kept, k);
        steady[k] = now == last[k] ? steady[k] + 1 : 0;
        last[k] = now;
        if (steady[k] < SETTLED || now == told[k]) continue;
        fprintf(stderr, "[values] %s: %d, was %d (%s)\n", NAME[k], now, told[k], now == ours[k] ? "from the launcher's page" : "changed by the game");
        told[k] = now;
    }
}

/* What was set here, into the save's file: once it stays for a second, and again after a save of the game's that did not have it
 * yet. Only those bytes, and only where the file has the ones the game loaded, or a save of its own since. The options, the
 * brightness and the radar lie apart in it, so each is a part with a state of its own. */
enum { OPTIONS, BRIGHT, RADARS, PARTS };
static struct Part {
    u32 at, n;
    const char *one;       /* what it is, where it is a single value */
    u8 filed[FILED];       /* what the file has, as far as is known */
    LONG filed_saves;      /* the game's saves until then */
    u8 loaded[FILED];      /* as the game read them from it (game_values_save_seen) */
    LONG loaded_saves;
    volatile LONG loaded_known;
    int off, rest, tries;
} part[PARTS] = {{.at = SAVE_OPTIONS + KEPT_RUMBLE, .n = FILED}, {.at = SAVE_BRIGHTNESS, .n = 1, .one = "brightness"}, {.at = SAVE_OPTIONS + KEPT_RADAR, .n = 1, .one = "radar"}};
static void file_known(struct Part *p, u64 kept) {
    if (p->loaded_known) { memcpy(p->filed, p->loaded, p->n); p->filed_saves = p->loaded_saves; return; }
    for (u32 i = 0; i < p->n; i++) p->filed[i] = ld8(kept - SAVE_OPTIONS + p->at + i);
    p->filed_saves = system_saves();
}
static int file_same(const struct Part *p, const u8 *is) {   /* (without the language, which is read as another one than the file has: hle_fs.c. And without the modes: not measured there) */
    if (is[0] != p->filed[0]) return 0;
    for (int i = 0; p == &part[OPTIONS] && i < SETS; i++)
        if (memcmp(is + KEPT_LEVELS - KEPT_RUMBLE + 4 * i, p->filed + KEPT_LEVELS - KEPT_RUMBLE + 4 * i, KINDS)) return 0;
    return 1;
}
/* The number of `k` is one for this part of the file. The brightness only while it is the one set here: the game's own slider moves
 * the byte before the player has kept it, and what is kept there the game saves itself. */
static int file_takes(const struct Part *p, u64 kept, int k) {
    if (ours[k] < 0 || held[k] || p != &part[k == BRIGHTNESS ? BRIGHT : k == RADAR ? RADARS : OPTIONS]) return 0;
    if (k == RADAR) return radar_there(kept);
    return k != BRIGHTNESS || (bright_there(kept) && ld8(kept_value(kept, k)) == ours[k]);
}
static void file_keep(struct Part *p, u64 kept) {
    u8 is[FILED], want[FILED];
    const char *why;
    const LONG saves = system_saves();
    int set = 0, differs = 0;
    for (int k = 0; k < VALUES; k++)
        if (file_takes(p, kept, k)) { set = 1; differs |= ld8(kept_value(kept, k)) != p->filed[file_place(k) - p->at]; }
    if (p->off || !set || (!differs && saves == p->filed_saves)) return;
    if (p->rest) { p->rest--; return; }
    int r = system_save_bytes(p->at, NULL, is, p->n, &why);
    if (r > 0 && saves == p->filed_saves && !file_same(p, is)) { r = -1; why = p->one ? "it has another one than the game loaded" : "it has other options than the game loaded"; }
    if (r > 0) {
        memcpy(want, is, p->n);
        for (int k = 0; k < VALUES; k++)
            if (file_takes(p, kept, k)) want[file_place(k) - p->at] = ld8(kept_value(kept, k));
        if (memcmp(want, is, p->n)) r = system_save_bytes(p->at, is, want, p->n, &why);
    }
    if (r > 0) {
        const char *by = memcmp(want, is, p->n) ? "" : " (by the game's own save)";
        memcpy(p->filed, want, p->n);
        p->filed_saves = saves;
        p->tries = 0;
        if (differs && p->one) fprintf(stderr, "[values] the save's file has it: %s %d%s\n", p->one, want[0], by);
        else if (differs) fprintf(stderr, "[values] the save's file has them: music %d, effects %d, voices %d, menu rumble %d%s\n", want[3], want[4], want[5], want[0], by);
    } else if (!r) {
        p->rest = SETTLED;
        if (++p->tries == FILE_TRIES) fprintf(stderr, "[values] the save's file does not have %s%s yet: there is none, or the game is not done with a save\n", p->one ? "the " : "", p->one ? p->one : "them");
    } else {
        p->off = 1;
        fprintf(stderr, "[values] %s%snot written into the save's file: %s. The game's next save has %s\n", p->one ? p->one : "", p->one ? ": " : "", why, p->one ? "it" : "them");
    }
}

/* Where the save's brightness lies in memory, for =log only: every place the game read that part of the file to or wrote it from, and
 * the one beside the options, if the save lies there as a whole. Told as they change, a second apart: the one that follows the
 * game's own Brightness slider is the one to set. A place that the game has given away since says something else, or nothing. */
enum { PLACES = 6 };
static struct { volatile LONG taken; volatile LONG written; volatile u64 at; } place[PLACES];
void game_values_save_seen(u64 memory, u64 offset, u64 size, int written) {   /* (hle_fs.c, on any thread) */
    for (struct Part *p = part; p < part + PARTS && !written && !sure; p++) {
        if (offset > p->at || p->at + p->n > offset + size) continue;
        for (u32 i = 0; i < p->n; i++) p->loaded[i] = ld8(memory + (p->at - offset) + i);
        p->loaded_saves = system_saves();
        MemoryBarrier();
        p->loaded_known = 1;
    }
    if (offset > SAVE_BRIGHTNESS || SAVE_BRIGHTNESS - offset >= size) return;
    const u64 at = memory + (SAVE_BRIGHTNESS - offset);
    for (int i = 0; i < PLACES; i++) {
        if (place[i].at == at) return;
        if (InterlockedCompareExchange(&place[i].taken, 1, 0)) continue;
        place[i].written = written;
        place[i].at = at;
        return;
    }
}
static int brightness_at(char *out, size_t n, const char *what, u64 at) {
    u64 around;
    if (!kernel_read64(at & ~7ull, &around)) return snprintf(out, n, "%s %llx: gone; ", what, (unsigned long long)at);
    return snprintf(out, n, "%s %llx: %u of %016llx; ", what, (unsigned long long)at, (u32)(around >> 8 * (at & 7) & 0xff), (unsigned long long)around);
}
static void brightness_told(u64 kept) {
    static char was[600];
    char now[600] = "";
    u64 head;
    int n = 0;
    for (int i = 0; i < PLACES; i++)
        if (place[i].at) n += brightness_at(now + n, sizeof now - n, place[i].written ? "written from" : "read to", place[i].at);
    if (kept) {
        const u64 whole = kept - SAVE_OPTIONS;
        if (kernel_read64(whole, &head) && head == SAVE_HEAD) brightness_at(now + n, sizeof now - n, "beside the options", whole + SAVE_BRIGHTNESS);
        else snprintf(now + n, sizeof now - n, "no whole save round the options");
    }
    if (!strcmp(now, was)) return;
    memcpy(was, now, sizeof was);
    fprintf(stderr, "[values] brightness: %s\n", now);
}

/* After the game's frame end, on the thread of its main loop. */
static void frame_end(Cpu *c, const u64 args[8], void *ctx) {
    static int frame, second;
    (void)args; (void)ctx;
    if (given_up_ && !logs) return;
    int asked[VALUES], any = 0;
    for (int k = 0; k < VALUES; k++) {   /* (PAGES_VALUE_HELD: the row is still held, B would put the old one back) */
        any |= (asked[k] = pages_value_asked(k)) >= 0;
        if (asked[k] >= 0) { held[k] = (asked[k] & PAGES_VALUE_HELD) != 0; asked[k] &= PAGES_VALUE_HELD - 1; }
    }
    if (!any && ++frame % LOOK_EVERY) return;
    Sets s;
    const int there = sets_read(&s);
    const u64 kept = options_kept();
    if (logs) bytes_told(there ? &s : NULL, kept);
    if (logs && !any && ++second % SETTLED == 0) brightness_told(kept);
    if (given_up_) return;
    const int empty = there && kept && sets_empty(&s, kept);
    if (sure < SURE) {
        sure = there && kept && kept_fine(kept) && agree(&s, kept) ? sure + 1 : 0;
        if (sure == SURE) {
            for (int k = 0; k < VALUES; k++) { ours[k] = -1; if (k != BRIGHTNESS && k != RADAR) told[k] = last[k] = value_now(&s, kept, k); }
            file_known(&part[OPTIONS], kept);
            fprintf(stderr, "[values] the game's levels: music %d, effects %d, voices %d%s\n", told[0], told[1], told[2], empty ? " (the save's: the game has not filled its own yet)" : "");
        } else if (++looks >= LATE && !late_told) {
            late_told = 1;
            fprintf(stderr, "[values] the game's levels are not known yet: %s\n", !there ? "they are not where this looks for them" : !kept ? "the options of the save are not where this looks for them" : "the options of the save have other ones");
        }
        if (sure < SURE) return;
    }
    const int can = there && kept && mixer_there(), can_rumble = kept && ld8(kept + KEPT_RUMBLE) <= 1;
    const int can_bright = bright_on && bright_there(kept), can_radar = radar_there(kept);
    if (can_bright && !bright_known) {
        bright_known = 1;
        told[BRIGHTNESS] = last[BRIGHTNESS] = value_now(&s, kept, BRIGHTNESS);
        file_known(&part[BRIGHT], kept);
        fprintf(stderr, "[values] the game's brightness: %d\n", told[BRIGHTNESS]);
    }
    if (can_radar && !radar_known) {
        radar_known = 1;
        told[RADAR] = last[RADAR] = value_now(&s, kept, RADAR);
        file_known(&part[RADARS], kept);
        fprintf(stderr, "[values] the game's radar: %d\n", told[RADAR]);
    }
    if (can_radar && asked[RADAR] >= 0) set_radar(kept, asked[RADAR] > 2 ? 2 : asked[RADAR]);
    if (can_rumble && asked[RUMBLE] >= 0) set_rumble(kept, asked[RUMBLE] != 0);
    if (can_bright && asked[BRIGHTNESS] >= 0) set_brightness(kept, asked[BRIGHTNESS] > 100 ? 100 : asked[BRIGHTNESS]);
    if (can && (asked[0] >= 0 || asked[1] >= 0 || asked[2] >= 0)) {
        if (empty) sets_fill(&s);
        for (int k = 0; k < KINDS && !given_up_; k++)
            if (asked[k] >= 0) set_level(c, &s, kept, k, asked[k] > 100 ? 100 : asked[k]);
        if (given_up_ || !sets_read(&s)) return;
    }
    if (any) for (int i = 0; i < PARTS; i++) part[i].rest = SETTLED;
    else if (there && kept) {
        values_told(&s, kept);
        if (can_bright) brightness_after(kept);
        for (int i = 0; i < PARTS; i++) file_keep(&part[i], kept);
    }
    for (int k = 0; k < KINDS; k++) pages_value_now(k, there ? (int)s.level[0][k] : 0, can);
    pages_value_now(RUMBLE, can_rumble && ld8(kept + KEPT_RUMBLE), can_rumble);
    pages_value_now(BRIGHTNESS, can_bright ? ld8(kept_value(kept, BRIGHTNESS)) : 0, can_bright);
    pages_value_now(RADAR, can_radar ? ld8(kept + KEPT_RADAR) : 0, can_radar);
}

/* (hle_fs.c, when the game mounts its data) */
void game_values_install(void) {
    static int done;
    const char *way = getenv("SSBU_GAME_VALUES"), *pages = getenv("SSBU_PAGES");
    if (done || (way && *way == '0')) return;
    logs = way && strstr(way, "log") != NULL;
    bright_on = !(way && strstr(way, "nobrightness"));
    if (!logs && (!pages || !*pages)) return;   /* (nobody would ask) */
    done = 1;
    if (!rt_module_main.build_id || strcmp(rt_module_main.build_id, "21450C647B8C5940ED5B68218EA128FD3C5D597D")) { given_up("this version of the game is not known here"); return; }
    for (int k = 0; k < KINDS; k++)
        if (!rt_is_function(SETTER[k])) { given_up("the game's functions for them are not where this knows them"); return; }
    if (!frame_hook_add(FRAME_HOOK_END, 300, NULL, frame_end, NULL)) given_up("a hook missed");
}
