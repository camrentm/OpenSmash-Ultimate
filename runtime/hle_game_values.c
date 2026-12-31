/* The game's own option values, read and set while it runs: the levels of its music, effects and voices, for the launcher's
 * page Options > Display (gpu_pages.h, PAGES_ORDER_GAME_VALUE).
 *
 * They are set as the sliders in the game's Options > Sound set them: by the game's own functions, on the thread of its main loop
 * (frame_hooks.h FRAME_HOOK_END). 13.0.5; seen in the binary unless it says otherwise:
 *   main+0x53082c8  three sets of 16 bytes: the sound mode (an int), then music, effects and voices (floats, 0 to 100). Which set is for
 *                   what is not in the code: the first is taken for the television's, the one of a docked console, which this
 *                   runtime always is. It lies in an object that is there once bit 0 of main+0x53144d8 is set.
 *   main+0x1d53de0  sets the music's level: w1 the set, s0 the level. Heard at once, and kept in the set. x0 is not read.
 *   main+0x1d53f10  the same for the effects, main+0x1d54020 for the voices.
 *   main+0x593b438  the sound's own object, by two pointers. The music's function writes into it without a look, so nothing is
 *                   called before it is there; its byte 1 is not 0 once levels are taken.
 *   main+0x5314510  the options as the save has them, by a few pointers (options_kept). + 0x67 is the menus' rumble, which leaving Options >
 *                   Controls writes there. In system_data.bin that byte is at 0x3c6097, and the levels were measured at 0x3c609a to
 *                   0x3c609c, with two sets more behind them, so they should be at + 0x6a here, a byte each. That is
 *                   inferred, and therefore looked at: nothing is offered before all nine levels are the same in both places.
 *
 * A level set here is written to both, so that the game's next save has it. When the game saves is its own affair: one that is
 * closed before it saves again starts with the old level.
 *
 * SSBU_GAME_VALUES=0 leaves this out; =log also tells every change of the bytes around, for finding the rest (the radar and the
 * menus' rumble). Not tried in the real game yet. */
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

#define LEVELS 0x71053082c8ull
#define LEVELS_MADE 0x71053144d8ull
#define MIXER 0x710593b438ull
#define OPTIONS_KEPT 0x7105314510ull
enum { SETS = 3, KINDS = 3, KEPT_LEVELS = 0x6a, LOOK_EVERY = 6, SURE = 5, LATE = 60 * 30 / LOOK_EVERY, SETTLED = 60 / LOOK_EVERY };
static const struct { u64 set; const char *name; } KIND[KINDS] = {   /* (in the order of gpu_pages.h PAGES_VALUE_MUSIC) */
    {0x7101d53de0ull, "music"}, {0x7101d53f10ull, "effects"}, {0x7101d54020ull, "voices"}};

typedef struct Sets { u32 mode[SETS]; float level[SETS][KINDS]; } Sets;

static int logs, sure, looks, late_told, given_up_;   /* (the game's thread) */
static int ours[KINDS];                               /* the level set here last, -1 none */
static int told[KINDS], last[KINDS], steady[KINDS];

static void given_up(const char *why) {
    given_up_ = 1;
    for (int k = 0; k < KINDS; k++) pages_value_now(k, 0, 0);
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
    rt_call(c, KIND[kind].set);
    *c = saved;
    Sets now;
    if (!sets_read(&now) || (int)now.level[0][kind] != to) { given_up("it did not take one"); return; }
    ours[kind] = to;
    /* (another number there: the game's own Sound screen has changed the level and not kept it yet) */
    if (same(ld8(at), s->level[0][kind])) st8(at, (u8)to);
    else fprintf(stderr, "[values] %s: not written where the save is taken from, which has %u and not %d\n", KIND[kind].name, ld8(at), before);
}

/* Told once a level stays where it is, not for each step of a slider. */
static void levels_told(const Sets *s) {
    for (int k = 0; k < KINDS; k++) {
        const int now = (int)s->level[0][k];
        steady[k] = now == last[k] ? steady[k] + 1 : 0;
        last[k] = now;
        if (steady[k] < SETTLED || now == told[k]) continue;
        fprintf(stderr, "[values] %s: %d, was %d (%s)\n", KIND[k].name, now, told[k], now == ours[k] ? "from the launcher's page" : "changed by the game");
        told[k] = now;
    }
}

/* After the game's frame end, on the thread of its main loop. */
static void frame_end(Cpu *c, const u64 args[8], void *ctx) {
    static int frame;
    (void)args; (void)ctx;
    if (given_up_ && !logs) return;
    int asked[KINDS], any = 0;
    for (int k = 0; k < KINDS; k++) any |= (asked[k] = pages_value_asked(k)) >= 0;
    if (!any && ++frame % LOOK_EVERY) return;
    Sets s;
    const int there = sets_read(&s);
    const u64 kept = options_kept();
    if (logs) bytes_told(there ? &s : NULL, kept);
    if (given_up_) return;
    if (sure < SURE) {
        sure = there && kept && agree(&s, kept) ? sure + 1 : 0;
        if (sure == SURE) {
            for (int k = 0; k < KINDS; k++) { told[k] = last[k] = (int)s.level[0][k]; ours[k] = -1; }
            fprintf(stderr, "[values] the game's levels: music %d, effects %d, voices %d\n", told[0], told[1], told[2]);
        } else if (++looks >= LATE && !late_told) {
            late_told = 1;
            fprintf(stderr, "[values] the game's levels are not known yet: %s\n", !there ? "they are not where this looks for them" : !kept ? "the options of the save are not where this looks for them" : "the options of the save have other ones");
        }
        if (sure < SURE) return;
    }
    const int can = there && kept && mixer_there();
    if (can && any) {
        for (int k = 0; k < KINDS && !given_up_; k++)
            if (asked[k] >= 0) set_level(c, &s, kept, k, asked[k] > 100 ? 100 : asked[k]);
        if (given_up_ || !sets_read(&s)) return;
    }
    if (there && !any) levels_told(&s);
    for (int k = 0; k < KINDS; k++) pages_value_now(k, there ? (int)s.level[0][k] : 0, can);
}

/* (hle_fs.c, when the game mounts its data) */
void game_values_install(void) {
    static int done;
    const char *way = getenv("SSBU_GAME_VALUES"), *pages = getenv("SSBU_PAGES");
    if (done || (way && *way == '0')) return;
    logs = way && !strcmp(way, "log");
    if (!logs && (!pages || !*pages)) return;   /* (nobody would ask) */
    done = 1;
    if (!rt_module_main.build_id || strcmp(rt_module_main.build_id, "21450C647B8C5940ED5B68218EA128FD3C5D597D")) { given_up("this version of the game is not known here"); return; }
    for (int k = 0; k < KINDS; k++)
        if (!rt_is_function(KIND[k].set)) { given_up("the game's functions for them are not where this knows them"); return; }
    if (!frame_hook_add(FRAME_HOOK_END, 300, NULL, frame_end, NULL)) given_up("a hook missed");
}
