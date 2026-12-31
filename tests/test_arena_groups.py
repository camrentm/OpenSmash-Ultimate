"""Up to four rings in one Battle Arena (runtime/hle_arena_groups.c, SSBU_ARENA_GROUPS): the rule, the line as the game's sort
sees it, and that nothing is hooked without the switch. No game files needed: the pieces are compiled from the
runtime's source with a made-up station list."""
from pathlib import Path
import os
import re
import shutil
import subprocess
import sys
import tempfile
import unittest

ROOT = Path(__file__).resolve().parents[1]
SOURCE = (ROOT / "runtime/hle_arena_groups.c").read_text(encoding="utf-8")

CLOCK_HARNESS = r'''
#include <math.h>
#include <stdint.h>
#include <stdio.h>
#include <string.h>
typedef uint64_t u64; typedef uint32_t u32; typedef uint8_t u8;
#define RINGS 4u
#define ARENA_CLASH_LOOP 150
#define ARENA_CLASH_REACH 0.45f
#ifdef _MSC_VER
#define __atomic_load_n(p, how) (*(p))
#endif
enum { RING_EMPTY, RING_ALONE, RING_FULL, RING_READY, RING_FIGHT };
typedef struct { u32 on, ready; u8 seat[RINGS][2]; struct { u32 state; } of[RINGS]; } Panel;
static Panel panel[2];
static volatile u32 panel_at, way_mask;
static int up = 1;
static u64 clock_ns = 1000000000u;
static u64 rt_now_ns(void) { return clock_ns; }
static int slots_up(const Panel *p) { return p->on > 1 && up; }
static float arena_clash_run(float f) {   /* (as the game's: rest, in, press, out, rest) */
    return f <= 30 || f >= 120 ? 0 : f < 50 ? 35 * (f - 30) * (f - 30) / 400 : f < 100 ? 35 + (f - 50) / 10 : f < 110 ? 40 - (f - 100) * 3.5f : 5 - (f - 110) / 2;
}
CODE
static float was[8];
static int run(int frames, float most, int moves) {   /* (no chip goes further than `most` in a frame; moves: whether any may, must) */
    int any = 0;
    for (int n = 0; n < frames; n++) {
        clock_ns += 16666667u + (u64)(n % 3) * 900000u - 900000u;
        clash_frame();
        for (u32 i = 0; i < 8; i++) {
            float x = clash_x(i);
            if (fabsf(x - was[i]) > most) { printf("chip %u jumps from %.2f to %.2f in frame %d\\n", i, was[i], x, n); return 0; }
            if (fabsf(x) > 0.01f) any = 1;
            was[i] = x;
        }
    }
    if (moves >= 0 && any != moves) printf("%s\\n", any ? "it moves" : "nothing moves");
    return moves < 0 || any == moves;
}
#define MUST(x) do { if (!(x)) { printf("line %d: %s\\n", __LINE__, #x); return 1; } } while (0)
int main(void) {
    Panel *p = panel;
    p->on = 4;
    for (u8 g = 0; g < 3; g++) { p->seat[g][0] = (u8)(1 + 2 * g); p->seat[g][1] = (u8)(2 + 2 * g); p->of[g].state = RING_READY; }
    MUST(run(200, 0, 0));
    p->of[0].state = RING_FIGHT; way_mask = 2;
    MUST(run(100, 0, 0));                                  /* (one is still on its way there) */
    way_mask = 0;
    MUST(run(45, 0, 0));                                   /* (the game's start, and its rest) */
    MUST(run(40, 2, 1) && was[0] > 14 && was[1] < -14);    /* (at each other) */
    p->of[1].state = RING_FIGHT;
    MUST(run(45, 2, 1) && was[2] == 0);                    /* (each ring by itself) */
    while (clash[1].frame < 70) MUST(run(1, 2, -1));
    MUST(was[2] > 14);
    p->of[1].state = RING_FULL;
    MUST(run(8, 3, 1));
    p->of[1].state = RING_FIGHT;                           /* (the next fight, before they are home) */
    MUST(run(300, 3, 1));
    p->seat[1][1] = 0; p->of[1].state = RING_ALONE;        /* (one leaves in the middle of it) */
    MUST(run(40, 3, -1));
    MUST(was[2] == 0 && was[3] == 0 && !clash_of[2] && !clash_of[3]);
    up = 0; MUST(run(40, 3, -1)); MUST(was[0] == 0);   /* (the results are up) */
    up = 1; clock_ns += 60000000000u; clash_frame();       /* (back from the own fight: it goes on somewhere in it) */
    MUST(clash[0].much == 1);
    float high = 0, last = 0;
    p->ready = 2;                                          /* (ready: one small hop, from rest to rest, and no second one while it stays so) */
    for (int n = 0; n < 200; n++) {
        hop_frame(p, 1);
        MUST(fabsf(hop_y(1) - last) < 3 && hop_y(0) == 0 && hop_y(1) >= 0);
        last = hop_y(1);
        if (last > high) high = last;
        MUST(n < 40 || last == 0);
    }
    MUST(high > 6 && high < 12);
    p->ready = 0; hop_frame(p, 1); MUST(hop_y(1) == 0);
    puts("ok");
    return 0;
}
'''

SCENE_HARNESS = r'''
#include <stdio.h>
#include <stdlib.h>
#include <stdint.h>
typedef uint8_t u8; typedef uint32_t u32; typedef uint64_t u64;
enum { ROUND_IDLE, ROUND_READY, ROUND_RUN };
#define ROUND_SCENE_MS SCENE_MS_
#define S_MATCH_ON 0
#define S_LIST 0x100
#define STATION 0x78
typedef struct { u32 on, round, seen; int over; u32 stands; u8 seat[4][2], wait[8]; } Panel;
static u64 ms = 100000, id[8]; static int spots = 1, watching, hill_on; static u32 chip_self;
static struct { int held; } hand;
static struct { u32 on, phase, who, won, no; u64 until, run_at, phase_at; } round_now;
static u64 now_ms(void) { return ms; } static u64 rt_now_ns(void) { return ms * 1000000u; }
static u32 ld8(u64 a) { return 0; } static u64 ld64(u64 a) { return id[(a - S_LIST - 8 - 1) / STATION]; }
static int screen = 1; static int arena_screen_up(void) { return screen; }
#define fprintf(...) ((void)0)
SCENE
#undef fprintf
#define MUST(x) do { if (!(x)) { printf("line %d: %s (seed %u)\n", __LINE__, #x, seed); return 1; } } while (0)
static u32 dice; static u32 chance(u32 n) { dice = dice * 1103515245u + 12345u; return (dice >> 16) % n; }
/* the places of this moment: 1 .. 8 in seats, then the line */
static void seats(Panel *p, const u8 *who, u32 n) { memset(p->seat, 0, 8); p->seen = 0; for (u32 k = 0; k < n; k++) if (k < 2 * p->on) p->seat[k >> 1][k & 1] = who[k]; else p->wait[p->seen++] = who[k]; }
int main(int argc, char **argv) {
    u32 part = (u32)atoi(argv[1]), scenes = 0, swept = 0, tags = 0, out_ = 0; float worst = 0;
    for (u32 seed = 1 + part; seed <= 3000; seed += 3) {
        Panel p; u8 who[8]; dice = seed * 7919; memset(&p, 0, sizeof p);
        u32 n = 2 + chance(7), won = 0; p.on = 2 + chance(3); hill_on = (int)chance(2); hand.held = 0; chip_self = 8;
        for (u32 i = 0; i < 8; i++) { who[i] = (u8)(i + 1); id[i] = i < n ? seed * 16 + i + 1 : 0; }
        for (u32 i = n - 1; i; i--) { u32 k = chance(i + 1); u8 x = who[i]; who[i] = who[k]; who[k] = x; }
        seats(&p, who, n); p.round = 1 + ROUND_RUN; round_now.phase = ROUND_RUN; round_now.no++; round_now.run_at = ms; round_now.won = 0;
        scene_look(1, &p); ms += 60000;
        { Panel none; memset(&none, 0, sizeof none); screen = 0; scene_look(1, &none); screen = 1; }   /* (back from the own fight, the arena not yet up: the scene was lost there) */
        for (u32 g = 0; g < p.on; g++) if (p.seat[g][0] && p.seat[g][1]) won |= 1u << (p.seat[g][chance(2)] - 1);
        round_now.won = won;
        Panel stood = p;
        if (n > 2 * p.on && chance(4) == 0) { p.stands = 1u << (p.wait[0] - 1); p.seen--; memmove(p.wait, p.wait + 1, 7); }   /* (one goes to the stands while they fight) */
        scene_look(1, &p); MUST(!scene_at);
        u8 old[8]; scene_places(&p, old);
        int early = chance(2);   /* (the places come before the word that the round is over) */
        if (!early) { p.round = 1 + ROUND_READY; round_now.phase = ROUND_READY; round_now.phase_at = ms; }
        /* the next round: king of the hill as the host does it, or anyhow */
        u8 next[8]; u32 m = 0; u32 r_ = p.on; Panel b = p;
        for (u32 k = 0; k < 2 * r_; k++) if (p.seat[k >> 1][k & 1]) next[m++] = p.seat[k >> 1][k & 1];
        for (u32 k = 0; k < p.seen; k++) next[m++] = p.wait[k];
        for (u32 i = m - 1; i && m; i--) { u32 k = chance(i + 1); u8 x = next[i]; next[i] = next[k]; next[k] = x; }
        seats(&b, next, m);
        scene_look(1, &b);
        if (!scene_at) { u8 a_[8]; scene_places(&b, a_); u32 moved = 0; for (u32 i = 0; i < 8; i++) moved |= scene_slot(a_[i]) && old[i] != a_[i]; MUST(early && !moved); continue; }
        scenes++;
        if (early) { ms += 40; b.round = 1 + ROUND_READY; round_now.phase = ROUND_READY; round_now.phase_at = ms; scene_look(1, &b); MUST(scene_at); }
        u64 from = scene_at; u32 left = 0, act = chance(6), at = 200 + chance(5000), who_ = chance(n), done = 0; ScenePt was[8]; int had[8] = {0};
        while (scene_at) {
            ms += 16; MUST(ms - from <= ROUND_SCENE_MS + 60);
            if (!done && ms - from >= at) {
                done = 1;
                if (act == 1) { id[who_] = 0; for (u32 k = 0; k < 2 * r_; k++) if (b.seat[k >> 1][k & 1] == who_ + 1) b.seat[k >> 1][k & 1] = 0; for (u32 k = 0; k < b.seen; k++) if (b.wait[k] == who_ + 1) { b.seen--; memmove(b.wait + k, b.wait + k + 1, 7 - k); } b.stands &= ~(1u << who_); left = 1; }
                if (act == 2 && n < 8) { id[n] = 5; b.wait[b.seen++] = (u8)(n + 1); left = 1; }
                if (act == 3 && !(b.stands >> who_ & 1)) { for (u32 k = 0; k < 2 * r_; k++) if (b.seat[k >> 1][k & 1] == who_ + 1) b.seat[k >> 1][k & 1] = 0; for (u32 k = 0; k < b.seen; k++) if (b.wait[k] == who_ + 1) { b.seen--; memmove(b.wait + k, b.wait + k + 1, 7 - k); } b.stands |= 1u << who_; left = 1; }
                if (act == 4) { chip_self = who_; hand.held = 1; left = 1; }
            }
            scene_look(1, &b);
            u8 to[8]; scene_places(&b, to);
            ArenaScene s; float t;
            if (!scene_now(&s, &t)) continue;
            for (u32 i = 0; i < 8; i++) {
                float x, y, size, dim;
                if (!scene_chip(i, &x, &y, &size, &dim)) { had[i] = 0; continue; }
                MUST(x == x && y == y && fabsf(x) < 1200 && fabsf(y) < 700 && size >= 1 && size < 1.2f && dim > 0.5f && dim <= 1);
                if (s.planned) MUST(to[i] == s.to[i] && !(hand.held && i == chip_self));   /* (who got another place is not held by the scene) */
                if (had[i]) MUST(hypotf(x - was[i].x, y - was[i].y) < 80);          /* (nobody jumps) */
                was[i].x = x; was[i].y = y; had[i] = 1;
            }
            if (s.planned && t > (float)s.start[SCENE_NEW]) for (u32 i = 0; i < 8; i++) if (!(s.loose >> i & 1)) {   /* (all stand where the host has them) */
                u32 l = 0; for (u32 j = 0; j < 8; j++) l += s.to[j] >= PLACE_LINE && s.to[j] < PLACE_STANDS;
                ScenePt q = arena_scene_chip(&s, i, t), h = scene_place(s.rings, to[i], l); MUST(fabsf(q.x - h.x) + fabsf(q.y - h.y) < 1);
            }
            if (s.planned && !left) for (u32 i = 0; i < 8; i++) {   /* (and only true things are said) */
                u32 a = s.from[i], c = s.to[i], ra = (a - 1) >> 1, rc = (c - 1) >> 1, g = s.tag[i], foe = 8, had_ = 8;
                for (u32 j = 0; j < 8; j++) if (j != i) { if (scene_slot(s.to[j]) && scene_slot(c) && (s.to[j] - 1) >> 1 == rc) foe = j; if (scene_slot(s.from[j]) && scene_slot(a) && (s.from[j] - 1) >> 1 == ra) had_ = j; }
                tags += g != 0;
                if (g == TAG_UP) MUST(s.hill && rc < ra && s.num[i] == rc + 1);
                if (g == TAG_DOWN) MUST(s.hill && rc > ra && s.num[i] == rc + 1);
                if (g == TAG_TOP) MUST(s.hill && !ra && !rc && s.won >> i & 1);
                if (g == TAG_LINE) { MUST(scene_slot(a) && c >= PLACE_LINE && c < PLACE_STANDS); out_++; }
                if (g == TAG_NEXT) MUST(a >= PLACE_LINE && scene_slot(c));
                if (g == TAG_NEW) MUST(!s.hill && foe < 8 && foe != had_);
                if (g == TAG_WAITS) MUST(foe == 8);
                if (scene_slot(c) && a) MUST(g != TAG_NONE);
            }
        }
        swept += left; (void)stood; (void)worst;
        ms += 1000; scene_look(1, &b); MUST(!scene_at);   /* (once) */
    }
    if (scenes < 660 || swept < 260 || !tags || !out_) { printf("too little: %u %u\n", scenes, swept); return 1; }
    printf("ok\n"); return 0;
}
'''
CROSS_HARNESS = r'''
#include <math.h>
#include <stdint.h>
#include <stdio.h>
#include <stdlib.h>
#include <string.h>
typedef uint64_t u64; typedef uint32_t u32; typedef uint8_t u8; typedef int32_t i32;
#include "SCENE"
#define SEAT 0x1e0u
#define STATIONS 16
#define STATION 0x78u
#define NO_GROUP 0xffu
#define RINGS 4u
RULE
/* From a chip's edge to the other one and to his name (62 to each side, 30 to 58 below his middle); below 0: on it. */
static float free_(ScenePt a, ScenePt b) {
    float least = hypotf(a.x - b.x, a.y - b.y) - 106;
    for (int k = 0; k < 2; k++) {
        ScenePt c = k ? b : a, n = k ? a : b;
        float x = fabsf(c.x - n.x) - 62, up = n.y + 30 - c.y, down = c.y - n.y - 58, y = up > down ? up : down;
        float d = hypotf(x > 0 ? x : 0, y > 0 ? y : 0) - 53;
        if (d < least) least = d;
    }
    return least;
}
static u8 seen[60000][16]; static u32 many, met_[105][4][2], ways_;
static void all_pairs(u32 used, u32 n, u8 now[4][2]) {
    u32 a = 0;
    if (n == 4) { for (u32 k = 0; k < 4; k++) { met_[ways_][k][0] = now[k][0]; met_[ways_][k][1] = now[k][1]; } ways_++; return; }
    while (used >> a & 1) a++;
    for (u32 b = a + 1; b < 8; b++) if (!(used >> b & 1)) { now[n][0] = (u8)a; now[n][1] = (u8)b; all_pairs(used | 1u << a | 1u << b, n + 1, now); }
}
int main(int argc, char **argv) {
    u32 hill = (u32)atoi(argv[1]), rings = (u32)atoi(argv[2]), part = (u32)atoi(argv[3]), of = (u32)atoi(argv[4]), bad = 0, looked = 0;
    float worst = 1e9f, fast = 0;
    u8 now[4][2];
    all_pairs(0, 0, now);
    for (u32 way = 0; way < ways_; way++) for (u32 won = 0; won < 1u << rings; won++) {   /* (the host's own rule, for every pairing that can be next and every result) */
        ArenaLine l; ArenaRound r; u8 from[8], to[8], line[STATIONS]; u32 waits, news[4], n_news = 0;
        memset(&l, 0, sizeof l); memset(&r, 0, sizeof r); memset(l.group, 0xff, sizeof l.group); memset(l.beaten_by, 0xff, sizeof l.beaten_by);
        l.ring = 2; l.hill = (u8)hill; r.no = 5; r.up = 1;
        for (u32 i = 0; i < 8; i++) {
            if (i < 2 * rings) { arena_put(&l, i, i >> 1); from[i] = (u8)(1 + i); l.fights[i] = 1; r.result[i] = (won >> (i >> 1) & 1) == (i & 1) ? WON : LOST; }
            else { arena_round_out(&l, i); from[i] = (u8)(PLACE_LINE + i - 2 * rings); }
            r.came[i] = i + 1;
            for (u32 j = 0; j < 8; j++) r.met[i][j] = 3;
        }
        for (u32 k = 0; k < 4; k++) r.met[met_[way][k][0]][met_[way][k][1]] = r.met[met_[way][k][1]][met_[way][k][0]] = 0;
        u8 was_[STATIONS] = {0};
        for (u32 i = 0; i < 2 * rings; i++) was_[i] = (u8)(1 + (i >> 1));
        arena_round_move(&l, &r, rings);
        u32 shows = arena_round_shows(&l, was_);
        if (rings == 4 && !hill) for (u32 k = 0; k < 4; k++) if (l.group[met_[way][k][0]] != l.group[met_[way][k][1]]) { puts("another pairing"); return 1; }
        memset(to, 0, 8);
        waits = arena_round_line(&l, &r, line);
        for (u32 k = 0; k < waits; k++) to[line[k]] = (u8)(PLACE_LINE + k);
        for (u32 g = 0; g < rings; g++) {
            u32 a = 8, b = 8;
            for (u32 i = 0; i < 8; i++) if (arena_holds(&l, i) && l.group[i] == g) { if (a == 8) a = i; else b = i; }
            if (b == 8) { puts("a section is not full"); return 1; }
            u32 swap = (a < 2 * rings && a >> 1 == g && a & 1) || (b < 2 * rings && b >> 1 == g && !(b & 1));   /* (who stays in his section keeps his side; of two new ones either may be on the left) */
            if (!(a < 2 * rings && a >> 1 == g) && !(b < 2 * rings && b >> 1 == g)) news[n_news++] = g;
            to[a] = (u8)(1 + 2 * g + swap); to[b] = (u8)(2 + 2 * g - swap);
        }
        for (u32 side = 0; side < 1u << n_news; side++) {
            u8 at[8]; u32 k = 0;
            memcpy(at, to, 8);
            for (u32 i = 0; i < 8; i++) for (u32 m = 0; m < n_news; m++) if (side >> m & 1 && at[i] <= 8 && (at[i] - 1u) >> 1 == news[m]) { at[i] = (u8)(((at[i] - 1) ^ 1) + 1); break; }
            while (k < many && memcmp(seen[k], at, 8)) k++;
            if (k < many) continue;
            memcpy(seen[many++], at, 8);
            if ((many - 1) % of != part) continue;
            ArenaScene s;
            memset(&s, 0, sizeof s);
            s.rings = rings; s.hill = hill; s.line = (u8)(8 - 2 * rings); memcpy(s.from, from, 8); memcpy(s.to, at, 8);
            for (u32 i = 0; i < 2 * rings; i++) if (r.result[i] == WON) s.won |= 1u << i;
            arena_scene_plan(&s);
            if (s.start[SCENE_END] != shows) { printf("the host counts on %u ms, the screens take %u\n", shows, s.start[SCENE_END]); return 1; }
            float here = 1e9f; ScenePt was[8];
            looked++;
            for (u32 t = s.start[SCENE_MOVE]; t <= s.start[SCENE_OUT]; t += 5) for (u32 i = 0; i < 8; i++) {
                ScenePt p = arena_scene_chip(&s, i, (float)t);
                if (t > s.start[SCENE_MOVE]) fast = fmaxf(fast, hypotf(p.x - was[i].x, p.y - was[i].y) / 5);
                was[i] = p;
                for (u32 j = 0; j < i; j++) here = fminf(here, free_(p, was[j]));
                if (from[i] <= 8 && (p.y < 250 || p.y > 700 || fabsf(p.x - ARENA_BIG_X) > arena_mat_half(p.y))) { printf("off the mat: %.0f %.0f\n", p.x, p.y); return 1; }
            }
            worst = fminf(worst, here);
            bad += here < 0;
        }
    }
    printf("%u %u %u %.1f %.2f\n", many, looked, bad, worst, fast);
    return 0;
}
'''
CLASH_HARNESS = r'''
#include <stdio.h>
#include <stdlib.h>
#include <string.h>
#include <stdint.h>
#include "CLASH"
#include "ROOM"
int tex_decode_rgba8(int f, const void *s, int w, int h, uint8_t *d) { memset(d, 9, (size_t)w * h * 4); return 0; }
size_t tex_bl_size(int w, int h, int d, int a, int b) { return (size_t)w * h; }
void tex_bl_to_linear(void *d, const void *s, int w, int h, int e, int a, int b) { memcpy(d, s, (size_t)w * h); }
int main(void) {   /* (nonsense that begins as the real one does, in blocks of just its size) */
    unsigned seed = 7;
    for (int n = 0; n < 4000; n++) {
        size_t size = (size_t)(n % 700);
        unsigned char *b = malloc(size + 1);
        for (size_t i = 0; i < size; i++) { seed = seed * 1103515245u + 12345u; b[i] = (unsigned char)(n & 1 ? seed >> 16 : (seed >> 16) % 9); }
        if (size > 4) memcpy(b, "SARC", 4);
        if (size > 20) { b[4] = 20; b[5] = 0; }
        if (!arena_clash_read(b, size) || !arena_room_read(b, size) || arena_art_pixels(4, &seed) || arena_sprite(0) || arena_clash_sheet() || arena_clash_run(60) != 0) return 1;
        free(b);
    }
    puts("ok");
    return 0;
}
'''

HARNESS = r'''
#include <math.h>
#include <stdint.h>
#include <stdio.h>
#include <stdlib.h>
#include <string.h>
typedef uint64_t u64; typedef uint32_t u32; typedef uint8_t u8; typedef int32_t i32;
#define SEAT 0x1e0u
#define STATIONS 16
#define STATION 0x78u
#define NO_GROUP 0xffu
#define RINGS 4u
%s
/* An arena as the host sees it, played by the rule alone. Every turn something happens: a fight starts in a ring that is
 * full and free (all of that ring's line look on, so they are busy), or some end, or a player leaves or comes. A fight
 * goes on in the first ring for long (slow), and nobody may have to wait for it who has another free opponent. */
#define MUST(x) do { if (!(x)) { printf("turn %%d, %%d players, %%u rings: %%s\n", now, players, rings, #x); show(&l); exit(1); } } while (0)
static unsigned seed;
static int chance(int n) { seed = seed * 1103515245u + 12345u; return (int)(seed >> 16 & 0x7fff) %% n; }
static void show(const ArenaLine *l) {
    for (u32 g = 0; g < RINGS; g++) { printf("  ring %%u:", g); for (u32 k = 0; k < arena_size(l, g); k++) { u32 i = arena_nth(l, g, k); printf(" %%u%%s", i, l->busy[i] ? "*" : ""); } printf("\n"); }
}
static u32 holds(const int *fighting) { u32 h = 0; for (u32 g = 0; g < RINGS; g++) for (u32 o = 0; o < RINGS; o++) if (o != g && fighting[o]) h |= 1u << g; return h; }
static void over_now(ArenaLine *l, int *fighting, u32 g) { fighting[g] = 0; for (u32 i = 0; i < STATIONS; i++) if (l->group[i] == g) l->busy[i] = 0; }
static int play(int players, u32 rings, int turns, int changes, unsigned with) {
    ArenaLine l; int fighting[RINGS] = {0}, idle[STATIONS] = {0}, now = 0, fights = 0, repeats = 0, last[STATIONS], worst = 0, most = 0;
    memset(&l, 0, sizeof l); memset(l.beaten_by, 0xff, sizeof l.beaten_by); memset(l.group, 0xff, sizeof l.group);
    seed = with;
    for (int i = 0; i < STATIONS; i++) last[i] = -1;
    for (int i = 0; i < players; i++) { arena_to_back(&l, (u32)i, arena_join(&l, 2, rings)); arena_rotate(&l, 2, rings, NO_GROUP, 0); }
    for (now = 0; now < turns; now++) {
        int there = 0, on = 0, used = 0;
        for (u32 g = 0; g < rings; g++) {   /* start */
            u32 a = arena_nth(&l, g, 0), b = arena_nth(&l, g, 1);
            if (fighting[g] || a == NO_GROUP || b == NO_GROUP || l.busy[a] || l.busy[b] || chance(3) == 0) continue;
            fighting[g] = 1; fights++;
            repeats += last[a] == (int)b && last[b] == (int)a;
            last[a] = (int)b; last[b] = (int)a;
            for (u32 i = 0; i < STATIONS; i++) if (l.in[i] && l.group[i] == g) { l.busy[i] = 1; l.beaten_by[i] = NO_GROUP; }
            for (u32 i = 0; i < STATIONS; i++) if (l.in[i]) { if (i == a || i == b) idle[i] = 0; else if (++idle[i] > worst) worst = idle[i]; }
        }
        for (u32 g = 0; g < rings; g++) on += fighting[g];
        if (on > most) most = on;
        u32 lost[RINGS]; int over[RINGS];
        for (u32 g = 0; g < rings; g++) {   /* (all have ended before any loser is moved) */
            over[g] = fighting[g] && chance(g ? 4 : 12) == 0; lost[g] = NO_GROUP;
            if (over[g]) { lost[g] = arena_nth(&l, g, (u32)chance(2)); over_now(&l, fighting, g); }
        }
        for (u32 g = 0; g < rings; g++) if (over[g]) arena_rotate(&l, 2, rings, lost[g], holds(fighting));
        if (changes && chance(6) == 0) {
            u32 who = (u32)chance(players);
            if (l.in[who]) {
                u32 g = l.group[who];
                if (fighting[g] && arena_rank(&l, who) < 2) over_now(&l, fighting, g);   /* (left in the fight: it is called off) */
                l.in[who] = l.busy[who] = 0; l.group[who] = NO_GROUP; l.beaten_by[who] = NO_GROUP; idle[who] = 0; last[who] = -1; memset(l.left[who], 0, sizeof l.left[who]);
            } else arena_to_back(&l, who, arena_join(&l, 2, rings));
        }
        u32 hold = holds(fighting);
        arena_rotate(&l, 2, rings, NO_GROUP, hold);
        ArenaLine again = l; arena_rotate(&again, 2, rings, NO_GROUP, hold);
        MUST(!memcmp(&again, &l, sizeof l));   /* (it comes to rest: nobody is moved for ever) */
        for (u32 i = 0; i < STATIONS; i++) {
            there += l.in[i];
            MUST(!l.in[i] || (l.group[i] < rings && l.ticket[i] >= 0));
            for (u32 j = 0; j < i; j++) MUST(!l.in[i] || !l.in[j] || l.group[i] != l.group[j] || l.ticket[i] != l.ticket[j]);
            MUST(idle[i] <= 6 * players * (int)rings);   /* (nobody is left out for good) */
        }
        if (!changes) MUST(there == players);
        on = 0;
        u32 free_waits = 0, empty = 0, alone = 0;
        for (u32 g = 0; g < rings; g++) {
            u32 n = arena_size(&l, g);
            on += fighting[g]; used += n >= 2; empty += !n;
            if (fighting[g]) MUST(n >= 2 && l.busy[arena_nth(&l, g, 0)] && l.busy[arena_nth(&l, g, 1)]);   /* (the fighters stay) */
            for (u32 k = 2; k < n; k++) free_waits += !l.busy[arena_nth(&l, g, k)];
        }
        for (u32 g = 0; g < rings; g++) if (arena_size(&l, g) == 1) {   /* (alone only while its one free opponent is whom it just beat) */
            u32 a = arena_nth(&l, g, 0);
            alone++;
            for (u32 i = 0; i < STATIONS; i++) MUST(!l.in[i] || i == a || l.busy[i] || arena_rank(&l, i) < 2 || (l.beaten_by[i] == a && hold >> g & 1));
        }
        MUST(alone < 2);
        MUST(!empty || free_waits < 2);   /* (two who wait and a ring to be had: it opens) */
        if (!on) MUST(used == (there / 2 < (int)rings ? there / 2 : (int)rings));
    }
    printf("%%d %%d %%d %%d\n", fights, most, repeats, worst);
    return 0;
}
/* "abc" "de" .. a ring each and who lost -> the same after the rule; a capital is busy; hold: other fights go on */
static int one(int rings, char **in, const char *loser, int hold) {
    ArenaLine l;
    memset(&l, 0, sizeof l); memset(l.beaten_by, 0xff, sizeof l.beaten_by); memset(l.group, 0xff, sizeof l.group);
    for (int g = 0; g < rings; g++) for (const char *p = in[g]; *p; p++) if (*p != '-') { u32 i = (u32)((*p | 32) - 'a'); arena_to_back(&l, i, (u32)g); l.busy[i] = !(*p & 32); }
    for (; *loser; loser++) arena_rotate(&l, 2, (u32)rings, *loser == '-' ? NO_GROUP : (u32)(*loser - 'a'), hold ? 15 : 0);
    for (int g = 0; g < rings; g++) { u32 n = arena_size(&l, (u32)g); if (!n) putchar('-'); for (u32 k = 0; k < n; k++) { u32 i = arena_nth(&l, (u32)g, k); putchar((l.busy[i] ? 'A' : 'a') + (int)i); } putchar(g == rings - 1 ? '\n' : ' '); }
    return 0;
}
/* ---- spots ---- Players do what they like: come, take a spot, hop, go to the spectators, say "play next", look on elsewhere
 * from their spot, leave; rings with both players there fight, and end with a loser or without. */
static u8 watch = 1, hill;
static void blank(ArenaLine *l) { memset(l, 0, sizeof *l); memset(l->group, 0xff, sizeof l->group); memset(l->beaten_by, 0xff, sizeof l->beaten_by); l->ring = 2; l->watch = watch; l->hill = hill; }
static int comes(ArenaLine *l, u8 *kept, u32 rings, u32 i) { int got = arena_ask(l, kept, 2, rings, i, ASK_COME); arena_enter(l, kept, 2, rings, i); return got; }
static void busy(ArenaLine *l, u32 g, int is) { for (u32 k = 0; k < STATIONS; k++) if (l->in[k] && l->group[k] == g && (l->watch || arena_holds(l, k))) l->busy[k] = (u8)is; }
static void begins(ArenaLine *l, u32 g) { for (u32 k = 0; k < STATIONS; k++) if (arena_holds(l, k) && l->group[k] == g) l->last[k] = 0; }
static void spots_right_(const ArenaLine *at, const u8 *kept, u32 rings, int now, int players, int hill) {
    ArenaLine l = *at;
    for (u32 g = 0; g < RINGS; g++) MUST(arena_used(&l, kept, g) <= (g < rings ? 2u : 0u));
    for (u32 i = 0; i < STATIONS; i++) {
        if (!l.in[i]) continue;
        u32 spot = arena_spot_of(&l, i), is = arena_is(&l, i);
        MUST(l.group[i] < rings && l.ticket[i] >= 0);
        MUST((spot != NO_GROUP) + (is == LOOKS || is == NEXT) == 1);   /* (one place each: a spot, or with the spectators) */
        MUST((arena_rank(&l, i) < 2) == arena_holds(&l, i));           /* (the game's own ring: those who hold its spots, nobody else) */
        if (!l.busy[i]) {
            MUST(hill || is != NEXT || arena_spot_for(&l, kept, 2, rings) == NO_GROUP);                        /* (no free spot while somebody wants it) */
            MUST(spot == NO_GROUP || arena_holds(&l, i) || arena_used(&l, kept, spot) < 2);            /* (an opponent is there: back at once) */
        }
        MUST(is != LOOKS || !l.since[i]);   /* (who only looks on is matched with nobody) */
        for (u32 k = 0; k < i; k++) if (l.in[k]) MUST(l.ticket[i] != l.ticket[k]);   /* (the game would send one of the two to the end) */
    }
}
static void spots_right(const ArenaLine *at, const u8 *kept, u32 rings, int now, int players) { spots_right_(at, kept, rings, now, players, 0); }
static int spots_play(int players, u32 rings, int turns, unsigned from) {
    ArenaLine l; u8 kept[STATIONS] = {0}; int fighting[RINGS] = {0}, now = 0; u32 most = 0, hops = 0, trades = 0, away = 0;
    seed = from; blank(&l);
    for (now = 0; now < turns; now++) {
        u32 i = (u32)chance(players), g = (u32)chance((int)RINGS + 1), loser = NO_GROUP, on = 0, spot = arena_spot_of(&l, i), used = g < rings ? arena_used(&l, kept, g) : 2;
        ArenaLine was = l;
        int got;
        switch (chance(10)) {
        case 0: case 1: if (!l.in[i]) comes(&l, kept, rings, i); break;
        case 2: case 3:   /* the picker: a spot */
            got = arena_ask(&l, kept, 2, rings, i, ASK_RING + g);
            if (got != SPOT_YOURS) { MUST(!memcmp(&was, &l, sizeof l)); MUST((got == SPOT_NONE) == (g >= rings)); MUST(got != SPOT_TAKEN || used >= 2); break; }
            if (!l.in[i]) { MUST(kept[i] == g + 1 && used < 2); if (chance(4)) arena_enter(&l, kept, 2, rings, i); else { kept[i] = 0; break; } }
            MUST(arena_holds(&l, i) && l.group[i] == g); hops += spot != NO_GROUP && spot != g;
            break;
        case 4: got = arena_ask(&l, kept, 2, rings, i, ASK_WATCH + g);
            if (got != SPOT_YOURS) { MUST(!memcmp(&was, &l, sizeof l)); break; }
            if (!l.in[i]) { arena_enter(&l, kept, 2, rings, i); MUST(arena_is(&l, i) == LOOKS); break; }
            MUST(arena_spot_of(&l, i) == spot && l.group[i] == g); away += spot != NO_GROUP && spot != g;   /* (the spot stays) */
            break;
        case 5: got = arena_ask(&l, kept, 2, rings, i, chance(2) ? ASK_SECTION : ASK_NEXT);
            if (got != SPOT_YOURS) MUST(!memcmp(&was, &l, sizeof l) && (l.watch ? l.busy[i] : got == SPOT_NONE));
            if (!l.in[i]) kept[i] = 0;
            break;
        case 6: if (l.in[i] && !l.busy[i] && !chance(3)) { l.in[i] = 0; l.group[i] = 0xff; } break;   /* gone */
        case 7: case 8: if (g < rings && !fighting[g] && arena_holders(&l, g) == 2 && !arena_group_busy(&l, g)) { fighting[g] = 1; busy(&l, g, 1); begins(&l, g); } break;
        case 9: if (g < rings && fighting[g]) {
                fighting[g] = 0; busy(&l, g, 0);
                loser = chance(5) ? arena_nth(&l, g, (u32)chance(2)) : arena_longest(&l, arena_nth(&l, g, 0), arena_nth(&l, g, 1));
            } break;
        }
        ArenaLine before = l, still = l;
        memset(still.last, 0, sizeof still.last);   /* (who is next, before anybody gets a new opponent) */
        arena_settle(&still, kept, 2, rings, NO_GROUP);
        u32 lost_in = loser == NO_GROUP ? NO_GROUP : l.group[loser], next = loser == NO_GROUP ? NO_GROUP : arena_first(&still, 0, lost_in);
        arena_settle(&l, kept, 2, rings, loser);
        for (u32 k = 0; k < STATIONS; k++) {
            MUST(l.in[k] == before.in[k]);
            if (!l.in[k]) continue;
            if (before.busy[k]) MUST(before.group[k] == l.group[k] && before.ticket[k] == l.ticket[k]);
            if (k != loser && k != next && (loser == NO_GROUP || (arena_spot_of(&before, k) != lost_in && !still.since[k]))) MUST(arena_spot_of(&before, k) == arena_spot_of(&l, k) || arena_next(&before, k) || l.last[k] || rings == 1);   /* (nobody else is moved, but for a new opponent) */
            if (rings > 1 && arena_is(&before, k) == LOOKS) MUST(arena_is(&l, k) == LOOKS);
        }
        if (loser != NO_GROUP && next == NO_GROUP) MUST(arena_spot_of(&l, loser) != NO_GROUP);   /* (nobody waits: a spot all the same) */
        if (next != NO_GROUP) {
            trades++;
            MUST(arena_holds(&l, next) && l.group[next] == lost_in);
            MUST(arena_spot_of(&l, loser) != NO_GROUP || arena_next(&l, loser));
        }
        arena_settle(&l, kept, 2, rings, NO_GROUP);   /* (the host's next step) */
        spots_right(&l, kept, rings, now, players);
        for (u32 k = 0; k < rings; k++) on += (u32)fighting[k];
        if (on > most) most = on;
    }
    printf("%%u at once%%s%%s%%s\n", most, hops ? ", hops" : "", trades ? ", trades" : "", away ? ", away" : "");
    return 0;
}
/* Everybody comes and only fights; who is alone or with the spectators looks on at any ring (and is then not free when another
 * fight ends). How long anybody waits, in fights that end; and how many are without an opponent. */
static int spots_wait(int players, u32 rings, int turns, unsigned from) {
    ArenaLine l; u8 kept[STATIONS] = {0}; int now = 0, waited[STATIONS] = {0}, worst = 0, fights = 0;
    seed = from; blank(&l);
    for (int i = 0; i < players; i++) { MUST(comes(&l, kept, rings, (u32)i) == SPOT_YOURS); if (arena_is(&l, (u32)i) == LOOKS) arena_ask(&l, kept, 2, rings, (u32)i, ASK_NEXT); arena_settle(&l, kept, 2, rings, NO_GROUP); spots_right(&l, kept, rings, now, players); }
    u32 pairs = (u32)players / 2 < rings ? (u32)players / 2 : rings;
    for (now = 0; now < turns; now++) {
        u32 full = 0, there = 0;
        for (u32 g = 0; g < rings; g++) {
            if (arena_holders(&l, g) < 2) continue;
            full++;
            if (!arena_group_busy(&l, g)) busy(&l, g, 1);
        }
        for (u32 i = 0; i < STATIONS; i++) there += l.in[i];
        MUST(full == pairs && there == (u32)players);
        u32 i = (u32)chance(players), g = (u32)chance((int)rings);
        if (l.watch && l.since[i] && !l.busy[i]) { arena_ask(&l, kept, 2, rings, i, ASK_WATCH + g); arena_settle(&l, kept, 2, rings, NO_GROUP); if (arena_group_busy(&l, l.group[i]) && chance(2)) l.busy[i] = 1; }
        g = (u32)chance((int)rings);
        if (!arena_group_busy(&l, g)) continue;
        busy(&l, g, 0); fights++;
        u32 loser = arena_nth(&l, g, (u32)chance(2));
        arena_settle(&l, kept, 2, rings, loser);
        spots_right(&l, kept, rings, now, players);
        for (u32 k = 0; k < (u32)players; k++) { waited[k] = l.since[k] ? waited[k] + 1 : 0; if (waited[k] > worst) worst = waited[k]; }
    }
    printf("%%d %%d\n", fights, worst);
    return 0;
}
/* what happens, a word each, and who is where after it: a letter is a player; a ring's spots, (x>2): x's, who watches ring 2;
 * then the spectators, each with the ring watched, + plays next */
static int spots_tell(u32 rings, int n, char **w) {
    ArenaLine l; u8 kept[STATIONS] = {0};
    blank(&l);
    for (int k = 0; k < n; k++) {
        static const char *const SAY[] = {"?", "yes", "taken", "busy", "none", "paired", "ladder"};
        u32 i = (u32)(w[k][0] - 'a'), loser = NO_GROUP, g = l.group[i], ask = 0; char what = w[k][1];
        if (what >= '1' && what <= '9') ask = ASK_RING + (u32)(what - '1');
        else if (what == 'w') ask = ASK_WATCH + (u32)(w[k][2] - '1');
        else if (what == 's') ask = ASK_SECTION;
        else if (what == 'n') ask = ASK_NEXT;
        else if (what == 'c') comes(&l, kept, rings, i);
        else if (what == '+') arena_enter(&l, kept, 2, rings, i);
        else if (what == '-') { l.in[i] = 0; l.group[i] = 0xff; }
        else if (what == '*') { busy(&l, g, 1); begins(&l, g); l.locked[g] = 0; }
        else if (what == 'r') { busy(&l, g, 1); l.locked[g] = 1; }                 /* getting ready */
        else if (what == '!') { busy(&l, g, 0); loser = i; }
        else if (what == '=') { busy(&l, g, 0); loser = arena_longest(&l, arena_nth(&l, g, 0), arena_nth(&l, g, 1)); }
        else if (what == '~') { busy(&l, g, 0); loser = i; l.tie = 1; }                 /* no loser */
        else if (what == 't') l.now += 31000;
        if (ask) {
            int got = arena_ask(&l, kept, 2, rings, i, ask);
            printf("%%s ", SAY[got]);
            if (got == SPOT_YOURS && !l.in[i] && w[k][strlen(w[k]) - 1] != 'x') arena_enter(&l, kept, 2, rings, i);   /* (x: it does not join yet) */
        }
        arena_settle(&l, kept, 2, rings, loser);
        l.tie = 0;
    }
    putchar('|');
    for (u32 g = 0; g < rings; g++) {
        putchar(' ');
        for (u32 k = 0, i; (i = arena_spot_nth(&l, g, k)) != NO_GROUP; k++) if (arena_holds(&l, i)) putchar('a' + (int)i); else printf("(%%c>%%u)", 'a' + (int)i, l.group[i] + 1);
        if (!arena_used(&l, 0, g)) putchar('-');
    }
    printf(" |");
    for (u32 i = 0; i < STATIONS; i++) if (l.in[i] && arena_spot_of(&l, i) == NO_GROUP) printf(" %%c>%%u%%s", 'a' + (int)i, l.group[i] + 1, arena_next(&l, i) ? "+" : "");
    printf("\n"); return 0;
}
/* ---- rounds ---- A second a step. Fights take one to five minutes, some end without a loser. wild: players come and leave, before a fight
 * and in it, some press + late and one in five never does for a while; else everybody is ready within seconds. */
static int rounds_play(int hill, int players, u32 rings, int secs, unsigned from, int wild) {
    int now = 0, gap = 0, worst_gap = 0, fights = 0, again = 0, rounds = 0, longest = 0, most_sat = 0, ups = 0, twice = 0;
    ArenaLine l; ArenaRound r; int ends[RINGS] = {0}, press[STATIONS] = {0}, line[STATIONS] = {0}, sat[STATIONS] = {0}, off[STATIONS] = {0}, cool[STATIONS] = {0};
    u32 last[STATIONS] = {0}, seen[STATIONS] = {0}, first_all = 0, was_ready = 0; u8 kept[STATIONS] = {0};
    memset(&r, 0, sizeof r); seed = from; blank(&l); l.hill = (u8)hill; l.watch = 0;
    for (int i = 0; i < players; i++) arena_round_out(&l, (u32)i);
    for (now = 1; now < secs; now++) {
        l.now = 1000ull * (u32)now;
        ArenaLine was = l; ArenaRound before = r;
        int changed = 0;
        for (u32 g = 0; g < rings; g++) if (ends[g] && now >= ends[g]) {   /* a fight is over */
            u32 a = arena_nth(&l, g, 0), b = arena_nth(&l, g, 1);
            ends[g] = 0;
            if (a != NO_GROUP && !arena_holds(&l, a)) a = NO_GROUP;
            if (b != NO_GROUP && !arena_holds(&l, b)) b = NO_GROUP;
            if (a != NO_GROUP) l.busy[a] = l.hot[a] = 0;
            if (b != NO_GROUP) l.busy[b] = l.hot[b] = 0;
            if (a == NO_GROUP || b == NO_GROUP) continue;   /* (the other one has left) */
            l.tie = !chance(12);
            arena_round_over(&l, &r, l.tie || chance(2) ? a : b);
            l.tie = 0;
        }
        for (u32 i = 0; wild && i < (u32)players; i++) {
            if (chance(900)) continue;
            changed = 1;
            if (l.in[i]) {
                if (l.hot[i]) for (u32 g = 0; g < rings; g++) if (g == l.group[i] && ends[g]) ends[g] = now + 3;
                l.in[i] = 0; l.busy[i] = l.hot[i] = 0; l.group[i] = 0xff; off[i] = 0; last[i] = 0;
            } else if (arena_round_ask(&l, &r, kept, rings, i, ASK_COME) == SPOT_YOURS) { arena_round_out(&l, i); }
        }
        if (wild && !chance(150)) {   /* (a chip is carried to the stands, the waiting area or a section) */
            u32 i = (u32)chance(players), to = (u32)chance((int)rings + 2);
            if (l.in[i]) { changed = 1; if (arena_round_ask(&l, &r, kept, rings, i, to == rings ? ASK_SECTION : to > rings ? ASK_NEXT : ASK_RING + to) == SPOT_YOURS) press[i] = 0; }
        }
        for (u32 i = 0; i < (u32)players; i++) {   /* + */
            if (!l.in[i] || r.ready >> i & 1 || now < off[i]) { press[i] = 0; continue; }
            if (arena_is(&l, i) == LOOKS) { if (!chance(60)) arena_round_ask(&l, &r, kept, rings, i, chance(2) ? ASK_READY : ASK_NEXT); continue; }
            if (r.phase != ROUND_READY || !arena_holds(&l, i)) { press[i] = 0; continue; }
            if (!press[i]) { if (wild && !chance(5)) { off[i] = now + 200; continue; } press[i] = now + 2 + chance(wild ? 20 : 8); }
            if (now >= press[i]) { MUST(arena_round_ask(&l, &r, kept, rings, i, ASK_READY) == SPOT_YOURS); press[i] = 0; }
        }
        u32 on = 0, full = 0;
        for (u32 g = 0; g < rings; g++) { if (!arena_holders(&l, g)) ends[g] = 0; on |= (u32)!!ends[g] << g; }   /* (both have left) */
        ArenaLine pre = l;
        was_ready = r.ready;
        int ran = r.phase == ROUND_RUN;
        arena_round_step(&l, &r, rings, on);
        for (u32 g = 0; g < rings; g++) { u32 h = arena_holders(&l, g); MUST(h <= 2); full |= (u32)(h == 2) << g; }
        for (u32 i = 0; i < STATIONS; i++) {
            MUST(l.in[i] == pre.in[i]);
            if (!l.in[i]) continue;
            MUST(arena_holds(&l, i) || arena_next(&l, i) || arena_is(&l, i) == LOOKS);
            if (arena_is(&pre, i) == LOOKS) MUST(arena_is(&l, i) == LOOKS);   /* (nobody is called in from the stands) */
            if (!wild) MUST(arena_is(&l, i) != LOOKS);
            for (u32 k = 0; k < STATIONS; k++) if (k != i && arena_next(&l, i) && arena_next(&l, k)) MUST((l.ticket[i] < l.ticket[k]) == (l.since[i] < l.since[k]));
            MUST((arena_rank(&l, i) < 2) == arena_holds(&l, i));
            for (u32 k = 0; k < i; k++) if (l.in[k]) MUST(l.ticket[i] != l.ticket[k]);
            if (pre.hot[i] || on || (ran && r.phase == ROUND_RUN)) MUST(arena_holds(&pre, i) == arena_holds(&l, i) && (!arena_holds(&l, i) || pre.group[i] == l.group[i]));   /* (nobody is moved while a fight is on) */
        }
        for (u32 g = 1; g < rings && r.phase == ROUND_READY && r.no > 1; g++) MUST(!(full >> g & 1) || full >> (g - 1) & 1);   /* (no gap: the one alone is at the bottom) */
        if (!changed && hill && ran && r.phase == ROUND_READY) for (u32 i = 0; i < STATIONS; i++) if (arena_holds(&pre, i) && arena_holds(&l, i) && before.result[i]) {
            u32 a = pre.group[i], b = l.group[i], whole = 1;
            for (u32 g = 0; g < rings; g++) whole &= arena_holders(&pre, g) == 2 || (!arena_holders(&pre, g) && (g + 1 == rings || !arena_holders(&pre, g + 1)));
            if (whole && before.result[i] == WON) MUST(b == (a ? a - 1 : 0));
            if (whole && before.result[i] == LOST) MUST(b == a + 1 || b == a);
            ups += b < a;
        }
        if (!ran && r.phase == ROUND_RUN) {   /* all start */
            u32 all = 0;
            MUST(r.open == full && full && !on && l.now >= r.scene);
            for (u32 i = 0; i < STATIONS; i++) if (arena_holds(&l, i) && full >> l.group[i] & 1) { MUST(was_ready >> i & 1); all++; }
            rounds++;
            for (u32 g = 0; g < rings; g++) if (full >> g & 1) {
                u32 a = arena_nth(&l, g, 0), b = arena_nth(&l, g, 1);
                ends[g] = now + 60 + chance(240); busy(&l, g, 1); l.hot[a] = l.hot[b] = 1; fights++;
                if (last[a] == b + 1 && last[b] == a + 1) { again++; if (all > 2) twice++; }
                last[a] = b + 1; last[b] = a + 1; seen[a] |= 1u << b; seen[b] |= 1u << a; sat[a] = sat[b] = 0;
            }
            if (rounds == (players & 1 ? players : players - 1)) { first_all = 1; for (int i = 0; i < players; i++) first_all &= __builtin_popcount(seen[i]) == players - 1; }
            for (u32 i = 0; i < (u32)players; i++) if (l.in[i] && !l.busy[i] && arena_is(&l, i) != LOOKS) { if (++sat[i] > most_sat) most_sat = sat[i]; } else sat[i] = 0;
        }
        gap = r.phase == ROUND_READY ? gap + 1 : 0;
        if (gap > worst_gap) worst_gap = gap;
        MUST(gap <= 102);   /* (never stuck: 90 s and the moves before, and a little when somebody leaves in that very second) */
        for (u32 i = 0; i < (u32)players; i++) { line[i] = l.in[i] && arena_next(&l, i) && arena_is(&l, i) != LOOKS ? line[i] + 1 : 0; if (line[i] > longest) longest = line[i]; }
        cool[0] = 0; (void)was;
    }
    printf("%%d %%d %%d %%d %%d %%d %%d %%u %%d\n", rounds, fights, worst_gap, longest, most_sat, again, twice, first_all, ups);
    return 0;
}
/* King of the hill or not, a word each: who comes (a, b, ..), then rounds "1a 2d": those who have lost, "=2": nobody in section 2; who is where after it */
static int rounds_tell(int hill, u32 rings, int n, char **w) {
    ArenaLine l; ArenaRound r; u32 on = 0;
    memset(&r, 0, sizeof r); blank(&l); l.hill = (u8)hill; l.watch = 0;
    for (int k = 0; k < n; k++) {
        const char *t = w[k];
        for (l.now += ROUND_SCENE_MS; *t; t++) {
            u32 i = (u32)(*t - 'a');
            if (*t == '+') { arena_round_step(&l, &r, rings, 0); for (u32 j = 0; j < STATIONS; j++) if (l.in[j] && !strchr(t, (int)('a' + j))) r.ready |= 1u << j; break; }          /* all are ready but these */
            if (*t == '.') { l.now += READY_ALL_MS; break; }
            if (*t == '-') { l.in[t[1] - 'a'] = 0; l.group[t[1] - 'a'] = 0xff; break; }
            if (*t == '^') {   /* (^a2: as in the game, he is out of the line while his chip is in his hand; ^as: to the stands) */
                u8 kept[STATIONS] = {0}; u32 j = (u32)(t[1] - 'a');
                arena_round_step(&l, &r, rings, on); l.in[j] = 0; l.group[j] = 0xff; l.now += 100; arena_round_step(&l, &r, rings, on);
                printf("%%d ", arena_round_ask(&l, &r, kept, rings, j, t[2] == 's' ? ASK_SECTION : ASK_RING + (u32)(t[2] - '1')));
                l.in[j] = 1; l.group[j] = 0; l.ticket[j] = LINE_FIRST; arena_round_came(&l, &r, kept, rings, j); break;
            }
            if (*t == '=') { u32 a = arena_nth(&l, (u32)(t[1] - '1'), 0); l.tie = 1; arena_round_over(&l, &r, a); l.tie = 0; break; }
            if (t[1] == '>') { u8 kept[STATIONS] = {0}; printf("%%d ", arena_round_ask(&l, &r, kept, rings, i, t[2] == 's' ? ASK_SECTION : t[2] == 'w' ? ASK_NEXT : ASK_RING + (u32)(t[2] - '1'))); break; }   /* (carried: a>2, to the stands: a>s, the waiting area: a>w) */
            if (!l.in[i]) arena_round_out(&l, i); else arena_round_over(&l, &r, i);
        }
        arena_round_step(&l, &r, rings, on);
        l.now += ROUND_TOLD_MS; arena_round_step(&l, &r, rings, on);
    }
    printf("%%s", r.phase == ROUND_RUN ? "on" : r.phase == ROUND_READY ? "ready" : "idle");
    for (u32 g = 0; g < rings; g++) { putchar(' '); u32 any = 0; for (u32 k = 0; k < STATIONS; k++) if (arena_holds(&l, k) && l.group[k] == g) { putchar('a' + (int)k); any = 1; } if (!any) putchar('-'); }
    u8 who[STATIONS]; u32 m = arena_round_line(&l, &r, who);
    printf(" |"); for (u32 k = 0; k < m; k++) putchar('a' + who[k]);
    printf("|"); for (u32 k = 0; k < STATIONS; k++) if (arena_is(&l, k) == LOOKS) putchar('a' + (int)k);
    printf("\n"); return 0;
}
int main(int argc, char **argv) {
    if (!strcmp(argv[1], "rounds")) return rounds_play(atoi(argv[2]), atoi(argv[3]), (u32)atoi(argv[4]), atoi(argv[5]), (unsigned)atoi(argv[6]), atoi(argv[7]));
    if (!strcmp(argv[1], "round")) return rounds_tell(atoi(argv[2]), (u32)atoi(argv[3]), argc - 4, argv + 4);
    if (!strcmp(argv[1], "word")) {   /* the round on its way */
        ArenaRound r; memset(&r, 0, sizeof r); u8 m[RULE_BYTES]; ArenaMark b;
        r.phase = ROUND_READY; r.ready = 0x85; r.until = 21500;
        u32 v = arena_round_pack(&r, 2000); ArenaMark a = { 4, v & 255, v >> 8, 2, 0, 1 };
        arena_mark(m, a);
        if (arena_mark_read(m, &b) != 4 || b.tally != 2 || !b.hill) return 1;
        v = b.turn | b.what << 8; printf("%%u %%x %%u ", v & 3, v >> 2 & 255, v >> 10);
        r.phase = ROUND_RUN; r.result[1] = WON; r.result[2] = LOST; v = arena_round_pack(&r, 2000); printf("%%u %%x %%u\n", v & 3, v >> 2 & 255, v >> 10); return 0;
    }
    if (argv[1][0] == '-') { watch = 0; argv[1]++; }   /* (-tell: no spectators) */
    if (!strcmp(argv[1], "spots")) return spots_play(atoi(argv[2]), (u32)atoi(argv[3]), atoi(argv[4]), (unsigned)atoi(argv[5]));
    if (!strcmp(argv[1], "wait")) return spots_wait(atoi(argv[2]), (u32)atoi(argv[3]), atoi(argv[4]), (unsigned)atoi(argv[5]));
    if (!strcmp(argv[1], "tell")) return spots_tell((u32)atoi(argv[2]), argc - 3, argv + 3);
    if (!strcmp(argv[1], "play")) return play(atoi(argv[2]), (u32)atoi(argv[3]), atoi(argv[4]), atoi(argv[5]), (unsigned)atoi(argv[6]));
    if (!strcmp(argv[1], "one")) return one(argc - 4, argv + 2, argv[argc - 2], atoi(argv[argc - 1]));
    if (!strcmp(argv[1], "mark")) {   /* a maximum as it goes out and comes in; every wrong byte is seen */
        u8 m[RULE_BYTES]; u32 max = (u32)atoi(argv[2]), wrong = 0;
        ArenaMark a = { max, 7, 3 }, b;
        a.one = 1; arena_mark(m, a); if (max >= 1 && max <= RINGS && (arena_mark_read(m, &b) != max || !b.one || b.tally)) { puts("LOST: one ring"); return 0; }
        a.one = 0; arena_mark(m, a); arena_mark_read(m, &b); if (b.one || b.hill) { puts("one ring from nowhere"); return 0; }
        a.hill = 1; arena_mark(m, a); if (max >= 1 && max <= RINGS && (arena_mark_read(m, &b) != max || !b.hill)) { puts("LOST: the hill"); return 0; } a.hill = 0; arena_mark(m, a);
        for (u32 i = 0; i < RULE_BYTES; i++) for (u32 v = 1; v < 256; v++) { u8 x[RULE_BYTES]; memcpy(x, m, sizeof x); x[i] ^= (u8)v; wrong += arena_mark_read(x, &b) != 0; }
        u32 max_read = arena_mark_read(m, &b); printf("%%u %%u%%s\n", max_read, wrong, max_read && (b.turn != 7 || b.what != 3 || b.tally) ? " LOST" : ""); return 0;
    }
    if (!strcmp(argv[1], "wins")) {   /* fights as "<winner><loser>" by the players' letters, "-": nobody's; then each one's wins and wins in a row, as another game reads them */
        static ArenaTally t[TALLIES];
        for (int i = 2; i < argc; i++) if (argv[i][0] != '-') arena_won(t, (u64)argv[i][0], (u64)argv[i][1]);
        for (u32 i = 0; i < 4; i++) {
            ArenaTally *w = arena_tally(t, 'a' + i); u8 m[RULE_BYTES];
            u32 v = arena_tally_pack(i + 4, w->wins, w->streak);
            ArenaMark a = { 4, v & 255, v >> 8, 1 }, b;
            arena_mark(m, a);
            if (arena_mark_read(m, &b) != 4 || !b.tally || ((b.turn | b.what << 8) & 7) != i + 4) return 1;
            v = b.turn | b.what << 8;
            printf("%%s%%u/%%u", i ? " " : "", v >> 3 & WINS_MOST, v >> 10 & STREAK_MOST);
        }
        return 0;
    }
    if (!strcmp(argv[1], "mate")) {   /* the arena's maximum, what the other says, ms here */
        int is = arena_mate((u32)atoi(argv[2]), (u32)atoi(argv[3]), (u64)atoi(argv[4]));
        printf("%%d %%u\n", is, arena_rings_for((u32)atoi(argv[2]), is != 2)); return 0;
    }
    if (!strcmp(argv[1], "pad")) {   /* own button, then was open:open:held for each moment: what the game sees */
        u64 hide = 0;
        for (int k = 3; k < argc; k++) printf("%%x ", (u32)arena_pad_seen(&hide, argv[k][0] == '1', argv[k][1] == '1', (u64)atoi(argv[2]), strtoul(argv[k] + 2, NULL, 16)));
        return 0;
    }
    if (!strcmp(argv[1], "again")) { printf("%%d\n", arena_wait_repeat((u32)atoi(argv[2]), (u32)atoi(argv[3]))); return 0; }
    if (!strcmp(argv[1], "due")) { printf("%%d\n", arena_wait_due((u32)atoi(argv[2]), (u32)atoi(argv[3]), (u64)atoi(argv[4]), (u64)atoi(argv[5]))); return 0; }
    if (!strcmp(argv[1], "foe")) { printf("%%d\n", (int)arena_opponent((u32)strtoul(argv[2], NULL, 0), (u32)strtoul(argv[3], NULL, 0), (u32)atoi(argv[4]))); return 0; }
    if (!strcmp(argv[1], "left")) { printf("%%u\n", arena_round_left((u64)atoi(argv[2]), (u64)atoi(argv[3]))); return 0; }
    if (!strcmp(argv[1], "setup")) { u8 taken[12] = {0}; for (u32 i = 0; i < 6; i++) taken[2 * i] = argv[2][i] == '1'; printf("%%u\n", arena_setup_spot(taken, 6, (u32)atoi(argv[3]), (u32)atoi(argv[4]))); return 0; }
    if (!strcmp(argv[1], "full")) {   /* everybody's ring before and after a swap, the viewer's; every spot is taken or not: passes until all stand right */
        u8 taken[3][32]; u32 at[STATIONS] = {0}, right[STATIONS] = {0}, n = (u32)strlen(argv[2]), pass = 0, done = 0;
        memset(taken, 0, sizeof taken);
        for (int turn = 0; turn < 2; turn++) {
            u8 group[STATIONS]; i32 ticket[STATIONS]; u32 own = (u32)atoi(argv[4 + turn]), mine = 0, slot;
            memset(group, 0xff, sizeof group);
            for (u32 i = 0; i < n; i++) { group[i] = (u8)(argv[2 + turn][i] - '0'); ticket[i] = (i32)i; mine += group[i] == own; }
            for (u32 i = 0; i < n; i++) { u32 to = arena_token_place(group[i] != own, arena_rank_of(group, ticket, i, own, 0), mine, 2, &slot); right[i] = to | slot << 8; if (!turn) { at[i] = right[i]; taken[to][2 * slot] = 1; taken[to][2 * slot + 1] = (u8)i; } }
        }
        while (!done && pass < 50) {
            pass++; done = 1;
            for (u32 i = 0; i < n; i++) {
                u32 to = right[i] & 0xff, want = right[i] >> 8, spots = to == 1 ? 2 : 6, slot;
                if (at[i] == right[i] && taken[to][2 * want] && taken[to][2 * want + 1] == i) continue;
                done = 0;
                slot = arena_free_slot(taken[to], spots, want);
                if (slot != want) { u32 k = arena_free_slot(taken[2], 6, 0); if (k != NO_GROUP) { to = 2; slot = k; } else if (arena_spot_holder(taken[to], spots, want, to, right) != NO_GROUP) slot = want; else continue; }
                u8 *was = &taken[at[i] & 0xff][2 * (at[i] >> 8)];
                if (was[0] && was[1] == i) was[0] = 0;
                taken[to][2 * slot] = 1; taken[to][2 * slot + 1] = (u8)i; at[i] = to | slot << 8;
            }
        }
        printf("%%u\n", done ? pass : 0); return 0;
    }
    if (!strcmp(argv[1], "two")) { u8 kind[8], place[8]; for (int i = 0; i < 8; i++) { kind[i] = argv[2][i] == '-' ? 2 : 0; place[i] = argv[2][i] == '-' ? 8 : (u8)(argv[2][i] - '0'); } printf("%%d\n", arena_two_places(kind, place)); return 0; }
    if (!strcmp(argv[1], "seat")) {   /* kept so far, now: as fighter, + 2, + 0x4c -> is the new one kept; and the new one mended out of the old */
        u8 seat[2][SEAT]; memset(seat, 0, sizeof seat);
        for (int i = 0; i < 2; i++) {
            u64 f = strtoull(argv[2 + 3 * i], NULL, 16); u32 w = (u32)strtoul(argv[4 + 3 * i], NULL, 16), state = i ? 1 : 8;
            memcpy(seat[i] + 0x30, &f, 8); memcpy(seat[i] + 0x4c, &w, 4); memcpy(seat[i] + 0x48, &state, 4);
            seat[i][0] = 4; seat[i][2] = (u8)atoi(argv[3 + 3 * i]); seat[i][4] = i ? 0x30 : 2;
        }
        printf("%%d%%d %%d ", arena_seat_whole(seat[0]), arena_seat_whole(seat[1]), arena_seat_better(seat[1], seat[0]));
        arena_seat_mend(seat[1], seat[0]);
        u64 f; u32 w, state; memcpy(&f, seat[1] + 0x30, 8); memcpy(&w, seat[1] + 0x4c, 4); memcpy(&state, seat[1] + 0x48, 4);
        printf("%%llx %%u %%x %%u %%u\n", (unsigned long long)f, seat[1][2], w, state, seat[1][4]); return 0;
    }
    if (!strcmp(argv[1], "salt")) { printf("%%u\n", arena_salt(strtoull(argv[2], NULL, 0), strtoull(argv[3], NULL, 0))); return 0; }
    if (!strcmp(argv[1], "who")) {   /* games 1..n tell each other who they are, some words get lost: what game 1 makes of each */
        int n = atoi(argv[2]); static ArenaWho w[9][STATIONS]; const char *lost = argv[3];
        for (u64 t = 1000; t <= 3000; t += 1000) for (int a = 1; a <= n; a++) for (int b = 1; b <= n; b++) {
            u8 m[WHO_BYTES]; u64 id, hears = 0; char k[3] = {(char)('0' + a), (char)('0' + b), 0};
            if (a == b || strstr(lost, k)) continue;
            for (u32 i = 0; i < STATIONS; i++) if (w[a][i].ip == (u32)b) hears = w[a][i].id;
            arena_who_write(m, 100 + (u64)a, hears);
            if (arena_who_read(m, sizeof m, &id, &hears)) arena_who_note(w[b], (u32)a, id, hears, t);
        }
        for (int b = 2; b <= n; b++) printf("%%u%%u ", arena_who_ip(w[1], 100 + (u64)b, 101, 3000 + (u64)atoi(argv[4])), arena_who_ip(w[b], 101, 100 + (u64)b, 3000 + (u64)atoi(argv[4])));
        printf("\n"); return 0;
    }
    if (!strcmp(argv[1], "glide")) {   /* from x y, to x y, own?, then after so many frames to another x y: where the chip is each frame */
        float x = (float)atof(argv[2]), y = (float)atof(argv[3]), tx = (float)atof(argv[4]), ty = (float)atof(argv[5]), fx = x, fy = y, vx = 0, vy = 0, sx = 0, sy = 0;
        int own = atoi(argv[6]), turn = argc > 7 ? atoi(argv[7]) : -1;
        u32 n = 0, frames = arena_glide_frames(tx - x, ty - y, own);
        printf("%%.3f,%%.3f ", x, y);
        for (int k = 0; k < 60 && n < frames; k++) {
            if (k == turn) { fx = x; fy = y; sx = vx; sy = vy; tx = (float)atof(argv[8]); ty = (float)atof(argv[9]); n = 0; frames = arena_glide_frames(tx - x, ty - y, own); }
            n++;
            x = arena_glide(fx, sx, tx, n, frames, &vx); y = arena_glide(fy, sy, ty, n, frames, &vy);
            printf("%%.3f,%%.3f ", x, y);
        }
        printf("\n"); return 0;
    }
    if (!strcmp(argv[1], "stale")) {   /* now, moved, pressed, state */
        printf("%%d\n", arena_start_is_stale((u64)atoi(argv[2]), (u64)atoi(argv[3]), (u64)atoi(argv[4]), (u32)atoi(argv[5])));
        return 0;
    }
    if (!strcmp(argv[1], "join")) { ArenaLine l; memset(&l, 0, sizeof l); for (int g = 0, i = 0; g < argc - 2; g++) for (int k = atoi(argv[2 + g]); k--; ) arena_to_back(&l, (u32)i++, (u32)g); printf("%%u\n", arena_join(&l, 2, (u32)argc - 2)); return 0; }
    if (!strcmp(argv[1], "ranks")) {   /* each player's ring; the viewer's: everybody's place on that screen */
        u8 group[STATIONS]; i32 ticket[STATIONS]; u32 own = (u32)atoi(argv[3]), n = 0, mine = 0;
        memset(group, 0xff, sizeof group);
        for (; argv[2][n]; n++) { group[n] = argv[2][n] == '-' ? NO_GROUP : (u8)(argv[2][n] - '0'); ticket[n] = (i32)n; mine += group[n] == own; }
        for (u32 i = 0; i < n; i++) { u32 slot, to; if (group[i] == NO_GROUP) continue; to = arena_token_place(group[i] != own, arena_rank_of(group, ticket, i, own, 0), mine, 2, &slot); printf("%%u/%%u ", to, slot); }
        printf("\n"); return 0;
    }
    for (u32 i = 0; i < STATIONS; i++) arena_ring[i] = (u8)(i & 1);
    static u8 list[8 + STATIONS * STATION];
    u32 asked = (u32)atoi(argv[1]);
    if (argc == 7) {   /* a loop of the game over tokens that are never moved, or moved about in their place */
        u8 place[8], spot[8]; u32 given = 0, turns = 0, k;
        for (u32 i = 0; i < 8; i++) { place[i] = (u8)(argv[2][i] - '0'); spot[i] = (u8)i; }
        while ((k = arena_next_token(&given, place, spot, asked, 0)) != TOKENS && turns < 1000) { turns++; if (argv[3][0] == 'm') spot[k] = (u8)((spot[k] + 3) %% 8); }
        printf("%%u\n", turns); return 0;
    }
    if (argc == 8) { printf("%%u\n", arena_group_mask((u32)atoi(argv[2]), asked)); return 0; }
    if (argc == 6) { u8 taken[8]; for (u32 i = 0; i < 4; i++) { taken[2 * i] = argv[2][i] == '1'; taken[2 * i + 1] = 0xAA; } printf("%%u\n", arena_free_slot(taken, (u32)atoi(argv[3]), asked)); return 0; }
    if (argc == 5) { u32 slot, to = arena_token_place(asked, (u32)atoi(argv[2]), (u32)atoi(argv[3]), (u32)atoi(argv[4]), &slot); printf("%%u/%%u\n", to, slot); return 0; }
    if (argc == 4) { printf("%%u\n", arena_leader_of(asked, (u32)atoi(argv[2]), (u32)strtoul(argv[3], NULL, 0))); return 0; }
    if (argc == 3) { for (u32 t = 0; t < 0x200; t++) if (arena_fight_message(t)) printf("%%x ", t); return 0; }
    memset(list, 0xAA, sizeof list);
    /* stations 0-5 in the line by the rule, the rest in no group */
    for (u32 i = 0; i < STATIONS; i++) list[i * STATION + 0x64] = (u8)(i < 6 ? arena_group_of(i) : NO_GROUP);
    arena_line_view(list, asked, 0, 0);
    for (u32 i = 0; i < STATIONS; i++) printf("%%u ", list[i * STATION + 0x64]);
    u32 other = 0;
    for (u32 k = 0; k < sizeof list; k++) other += k %% STATION != 0x64 && list[k] != 0xAA;
    printf("changed %%u\n", other);
    return 0;
}
'''

SPOTS = (
    (4, "ac bc cc dc ec", "| ab cd e - |"),
    (2, "ac bc cc dc ec", "| ab cd | e>1+"),
    (2, "ac bc cc dc ec fc a* a!", "| ef cd | a>1+ b>1+"),
    (2, "ac bc cc dc ec a* c* a! c!", "| be da | c>2+"),
    (2, "ac bc cc dc ec fc a* c* a! d!", "| be fa | c>2+ d>2+"),
    (2, "ac bc cc dc ec en a* a!", "yes | ab cd | e>1"),
    (2, "ac bc cc dc ec ew2 c* c!", "yes | ab de | c>2+"),
    (2, "ac bc cc cw1 a* a!", "yes | bc a |"),
    (2, "ac bc cc cw1 a* dc", "yes | ab d(c>1) |"),
    (2, "ac bc cc cw1 a* dc a!", "yes | ab dc |"),
    (3, "ac bc cc cw1 dc", "yes | ab dc - |"),
    (3, "ac bc ar cc cw1", "busy | ab c - |"),
    (2, "ac bc cc dc aw2", "paired | ab cd |"),
    (2, "ac bc cc dc as", "yes | b cd | a>2"),
    (2, "ac bc cc dc as ec", "yes | be cd | a>2"),
    (2, "ac bc cc dc as a1", "yes yes | ba cd |"),
    (2, "ac bc as a* b!", "yes | b - | a>1"),
    (2, "ac bc cc as aw2", "yes yes | b c | a>2"),
    (2, "ac bc a* as", "busy | ab - |"),
    (2, "ac bc cs c+", "yes | ab c |"),
    (1, "ac bc cc dc a* a!", "| cd | a>1+ b>1+"),
    (1, "ac bc cc dc a* b! c* a!", "| cd | a>1+ b>1+"),
    (2, "ac bc a* a!", "| ab - |"),
    (2, "ac bc cc a* a=", "| bc a |"),
    (2, "ac bc cc a* b! a* a=", "| cb a |"),
    (4, "ac b1 c1", "yes taken | ab - - - |"),
    (4, "a1x b1 c1", "yes yes taken | b - - - |"),
    (4, "ac b1 c2 c1", "yes yes taken | ab c - - |"),
    (2, "ac bc a* a2 cc", "busy | ab c |"),
    (2, "ac bc cc dc ec a-", "| be cd |"),
    (2, "ac bc cc dc ec ew1 a* c-", "yes | ab d | e>1+"),
    (2, "ac bc cc dc ec ew1 a* c- a!", "yes | ab de |"),
    (2, "a5", "none | - - |"),
)


def between(text, first, last):
    begin = text.index(first)
    return text[begin:text.index(last, begin)]


class ArenaGroups(unittest.TestCase):
    @classmethod
    def setUpClass(cls):
        command = None
        found = shutil.which("clang") or shutil.which("gcc") or shutil.which("cc")
        if found:
            command = lambda out, src: [found, "-Wall", "-Werror", "-o", out, src, "-lm"]
        elif os.name == "nt":   # (the build's own compiler)
            sys.path.insert(0, str(ROOT / "tools"))
            try:
                import cc
                root = ["/winsysroot", cc.WINSYSROOT] if cc.WINSYSROOT else []
                if cc.CLANG:
                    command = lambda out, src: [cc.CLANG, *root, "/nologo", "/W3", "/WX", "/D_CRT_SECURE_NO_WARNINGS", "-fuse-ld=lld",
                                                src, "/Fo" + out + ".obj", "/Fe" + out]
            except (ImportError, SystemExit):
                pass
        if not command:
            raise unittest.SkipTest("no C compiler")
        cls.folder = tempfile.TemporaryDirectory()
        cls.addClassCleanup(cls.folder.cleanup)
        source = Path(cls.folder.name) / "groups.c"
        cls.exe = Path(cls.folder.name) / ("groups.exe" if os.name == "nt" else "groups")
        rule = between(SOURCE, "/* ---- the rule and the line", "/* ---- */")
        source.write_text('#include "%s"\n' % (ROOT / "runtime/gpu_arena_times.h").as_posix() + HARNESS % rule, encoding="utf-8")
        cls.command = staticmethod(command)
        built = subprocess.run(command(str(cls.exe), str(source)), capture_output=True, text=True)
        if built.returncode:
            raise AssertionError(built.stdout + built.stderr)

    def view(self, group):
        out = subprocess.run([str(self.exe), str(group)], capture_output=True, text=True, check=True).stdout.split()
        self.assertEqual(out[16:], ["changed", "0"])   # only the group bytes of the copy differ
        return [int(n) for n in out[:16]]

    def test_each_group_has_its_own_line(self):
        self.assertEqual(self.view(0), [0, 255, 0, 255, 0, 255] + [255] * 10)
        self.assertEqual(self.view(1), [255, 0, 255, 0, 255, 0] + [255] * 10)

    def run_it(self, *args):
        return subprocess.run([str(self.exe), *map(str, args)], capture_output=True, text=True, check=True).stdout.strip()

    def test_a_half_seat_is_not_kept_and_is_mended(self):
        """as read out of two games that both said "ready" and never began: the fighter there, the rest of the seat not"""
        me, none, new = "c1002c0ef976808c", "c1ffff0000000000", "c100341013cb83d3"
        mended = me + " 2 501 1 48"   # (its place, and how far its player is, stay)
        self.assertEqual(self.run_it("seat", me, 2, "501", me, 1, "1"), "10 0 " + mended)
        self.assertEqual(self.run_it("seat", me, 2, "501", none, 1, "1"), "10 0 " + mended)
        self.assertEqual(self.run_it("seat", me, 2, "501", new, 1, "1"), "10 1 " + mended)   # (another fighter: his new choice)
        self.assertEqual(self.run_it("seat", me, 1, "1", me, 2, "501")[:4], "01 1")

    def test_who_starts_a_group(self):
        for group, host, here, starter in ((0, 0, 0xf, 0), (1, 0, 0xf, 1), (1, 0, 0xd, 3), (1, 0, 0x5, 255), (0, 3, 0xe, 2), (1, 3, 0xe, 3), (1, 255, 0xf, 1)):
            self.assertEqual(self.run_it(group, host, here), str(starter), (group, host, here))

    def test_where_the_screen_shows_a_player(self):   # (other group?, rank, the own group's players, ring size)
        for given, shown in (((0, 0, 2, 2), "1/0"), ((0, 1, 2, 2), "1/1"), ((0, 2, 3, 2), "2/0"), ((1, 0, 2, 2), "2/0"), ((1, 1, 3, 2), "2/2"), ((1, 0, 0, 2), "2/0")):
            self.assertEqual(self.run_it(*given), shown, given)

    def test_a_token_that_must_move_gets_a_free_spot(self):   # (wanted, taken spots, how many) a taken one froze the screen
        for wanted, taken, spots, given in ((1, "0000", 4, 1), (1, "0100", 4, 0), (0, "1100", 4, 2), (1, "1100", 2, 255), (5, "1000", 4, 1), (0, "0000", 0, 255)):
            self.assertEqual(self.run_it(wanted, taken, spots, "spot", "-"), str(given), (wanted, taken, spots))

    def test_only_the_own_group_is_waited_for(self):   # (all four came back from two fights: each game waits for its two)
        for group, mask, own in ((0, 0b1111, 0b0101), (1, 0b1111, 0b1010), (0, 0b0101, 0b0101), (1, 0b0101, 0)):
            self.assertEqual(self.run_it(group, mask, "-", "-", "-", "mask", "-"), str(own), (group, mask))

    def test_the_games_loops_over_tokens_end(self):   # (place, each token's place, still or moved about in it)
        for how in ("still", "moved"):
            for want, places, turns in ((5, "55115522", 4), (2, "22222222", 8), (1, "55225522", 0)):
                self.assertEqual(self.run_it(want, places, how, "-", "-", "-"), str(turns), (want, places, how))

    def test_who_goes_where_after_a_fight(self):   # (ring and line of each ring; who lost; do other fights go on) capitals: busy
        for given, after in (
            (("ab", "CD", "b", 1), "a CDb"),        # four: the loser waits at the other ring, and is not sent straight back
            (("a", "cdb", "d", 0), "ad cb"),        # ... whose loser takes the free place: opponents have changed
            (("ab", "cd", "bd", 1), "ad cb"),       # both end together
            (("abe", "CD", "b", 1), "ae CDb"),      # five: the shorter line
            (("ABe", "cd", "d", 1), "ABd ce"),      # nobody waits at the own ring: not the same fight again
            (("abe", "CDf", "b", 1), "ae CDfb"),    # as long: the one it has been away from longer
            (("abeg", "CDf", "a", 1), "beg CDfa"),
            (("abe", "CDfg", "b", 1), "aeb CDfg"),  # the own line is the shorter one
            (("abc", "-", "b", 0), "acb -"),        # three: one ring, one waiting
            (("ab", "-", "b", 0), "ab -"),          # two: again
            (("a", "CDe", "-", 0), "ae CD"),        # someone left: a waiting player comes over
            (("a", "CDE", "-", 0), "a CDE"),        # ... once done looking on
            (("a", "cd", "-", 0), "- cda"),         # nobody waits: the one left alone joins the line
            (("abcd", "-", "-", 0), "ab cd"),       # a fourth came: a second ring
            (("abcd", "-", 0), "abcd"),             # ... but not in an arena with one
            (("abc", "b", 0), "acb"),               # one ring: the game's own turns
            (("ab", "CD", "EF", "b", 1), "a CDb EF"),            # six in three rings
            (("a", "CDb", "ef", "f", 1), "af CD eb"),            # ... the next loser takes the free place, and the one who waited the next
            (("ab", "cd", "ef", "bdf", 1), "adf cb e"),          # ... all three at once: the last two are held apart (HOLD_MAX at the most)
            (("adf", "cb", "e", "-", 0), "ad cb ef"),            # ... and then play again
            (("ab", "CD", "EF", "GH", "b", 1), "a CDb EF GH"),   # eight in four: nobody waited
            (("a", "CDb", "ef", "GH", "e", 1), "ae CD fb GH"),
            (("a", "CDb", "EF", "gh", "h", 0), "ah CD EF gb"),   # (the hold is over: everybody plays, nobody the same one again)
            (("abcdefgh", "-", "-", "-", "-", 0), "ab cd ef gh"),
            (("ABcd", "-", "-", "-", 0), "AB cd -"),
            (("a", "b", "CD", "-", 0), "ab - CD"),               # two alone: together, the other ring closes
            (("a", "b", "-", 0), "ab -"),
            (("a", "BC", "DE", "-", 0), "- BCa DE"),
        ):
            self.assertEqual(self.run_it("one", *given), after, given)

    def test_a_lower_number_of_rings_clears_the_others(self):   # (the third ring is one too many: the harness has room for two)
        self.assertIn("l->group[i] < rings) continue;", between(SOURCE, "static void arena_rotate(", "\n}\n"))

    def test_nobody_is_lost_or_left_out(self):   # (random fights; the harness checks every turn)
        for players in range(2, 9):
            for rings in range(1, 5):
                for changes in (0, 1):
                    for seed in range(1, 11):
                        fights, most, repeats, worst = map(int, self.run_it("play", players, rings, 1200, changes, seed).split())
                        self.assertGreater(fights, 20 if changes else 50, (players, rings, changes, seed))
                        self.assertLessEqual(most, min(rings, players // 2))
                        if not changes:   # (with some away there are seldom enough for all rings)
                            self.assertEqual(most, min(rings, players // 2), (players, rings, seed))
                        if players >= 4 and not changes:
                            self.assertLess(repeats, fights * 0.35, (players, rings, seed))

    def test_the_other_rings_players_stand_behind_each_other(self):   # (two of one spot would never come to rest)
        for groups, own, shown in (("0011", 0, "1/0 1/1 2/0 2/1"), ("00112233", 1, "2/0 2/1 1/0 1/1 2/2 2/3 2/4 2/5"), ("0012020", 0, "1/0 1/1 2/2 2/3 2/0 2/4 2/1"),
                                   ("0-11", 1, "2/0 1/0 1/1")):
            self.assertEqual(self.run_it("ranks", groups, own), shown, (groups, own))

    def test_a_move_that_crosses_a_ready_press(self):
        for now, moved, pressed, state, stale in (
            (2000, 1000, 990, 4, 1),    # pressed in the old ring, then moved: the window is still up a second later
            (2000, 1000, 1000, 2, 1),   # both in the same moment
            (1900, 1000, 990, 4, 0),    # the game may still do it by itself
            (2000, 1000, 1500, 4, 0),   # pressed in the new ring since: its own start
            (2000, 1000, 990, 1, 0),    # waiting: nothing is up
            (2000, 1000, 990, 5, 0),    # a battle is on
            (2000, 0, 990, 4, 0),       # never moved
        ):
            self.assertEqual(int(self.run_it("stale", now, moved, pressed, state)), stale, (now, moved, pressed, state))
        look = between(SOURCE, "static void start_look(Cpu *c, u64 view) {", "\n}\n")
        self.assertLess(look.index("st8(screen + SCREEN_CALLED_OFF, 0)"), look.index("rt_call(c, ARENA_CALL_OFF)"))   # (or the game does nothing)
        hook = between(SOURCE, "static void room_msg_hook(Cpu *c) {", "\n}\n")
        self.assertLess(hook.index("dropped("), hook.index("own_pressed_at ="))   # (only the own ring's presses count)

    def test_spots_with_any_number_of_players(self):   # (the harness checks every turn: see spots_play)
        for players in range(2, 9):
            for rings in range(2, 5):
                said = [self.run_it("spots", players, rings, 4000, seed) for seed in range(6)]
                self.assertIn(f"{min(rings, players // 2)} at once", " ".join(said))
                for word in ("hops", "away") + (("trades",) if players > 2 else ()):
                    self.assertIn(word, " ".join(said), (players, rings))

    def test_nobody_waits_for_good(self):   # (all want to play: as many fights as can be, and the longest-waiting is always next)
        for players in range(2, 9):
            for rings in range(1, 5):
                without = players - 2 * min(rings, players // 2)
                for seed in range(4):
                    fights, worst = map(int, self.run_it("wait", players, rings, 4000, seed).split())
                    self.assertGreater(fights, 300)
                    self.assertEqual(worst > 0, without > 0, (players, rings))
                    if rings == 1:   # (one ring: strictly in turn)
                        self.assertLess(worst, without + 1)
                    self.assertLess(worst, 60, (players, rings))   # (more rings: not free while watching another one)

    def round(self, hill, rings, what):
        return self.run_it("round", hill, rings, *what.split())

    def test_king_of_the_hill(self):   # ("+": everybody is ready; "a": a has lost; "=1": nobody has, in section 1)
        for rings, what, after in (
                (2, "abcd + a", "on ab cd ||"),                    # (the other fight is on: nobody moves)
                (2, "abcd + a c", "ready bd ac ||"),
                (2, "abcd + c a", "ready bd ac ||"),
                (2, "abcd + =1 c", "ready ad bc ||"),              # (nobody lost: who has been here longer counts as the winner)
                (3, "abcdef + a c e", "ready bd af ce ||"),
                (2, "abcdef + a c", "ready bd ae |fc|"),           # (the lowest loser goes for the first in line)
                (3, "abcde + a c", "ready bd ae c ||"),
                (3, "abcdef + b -d f", "ready ac be f ||"),        # (d has left the fight: c has won)
                (2, "abcd +", "on ab cd ||")):
            self.assertEqual(self.round(1, rings, what), after, what)

    def test_everybody_starts_together(self):   # ("+a": all but a are ready; ".": their time is up; behind the sections: the line, then the stands)
        for hill in (0, 1):
            for what, after in (("abcd +a", "ready ab cd ||"), ("abcd +a .", "ready ab cd ||"),   # (nobody waits: a is called in again, with 15 s more)
                                ("abcd +a . .", "on cd b ||a"),                                   # (too late twice: to the stands)
                                ("abcde +ae .", "ready be cd |a|"), ("abcde +ae . +", "on be cd |a|"),
                                ("ab c +", "on ab c ||"), ("a", "idle a - ||"), ("ab +ab . .", "idle - - ||ab")):
                self.assertEqual(self.round(hill, 2, what), after, (hill, what))

    def test_the_line_and_the_stands(self):   # (a chip on the waiting area: the back of the line; on the stands: out, until he says so)
        for hill in (0, 1):
            for what, after in (("abcde a>s", "1 ready be cd ||a"), ("abcde a>s a>w", "1 1 ready be cd |a|"), ("abcde a>w", "1 ready be cd |a|"),
                                ("abcd a>s e", "1 ready be cd ||a"), ("abc a>s .", "1 ready bc - ||a"), ("abc a>s a>2", "1 1 ready b ac ||"),
                                ("abcd + a>s", "3 on ab cd ||"), ("abcd + a a>s", "1 on b cd ||a")):
                self.assertEqual(self.round(hill, 2, what), after, (hill, what))

    def test_a_chip_is_carried_between_rounds(self):   # (1: yes, 2: taken, 3: busy, 6: the next round decides)
        for hill in (0, 1):
            for what, after in (("ab b>3", "1 idle a - b ||"), ("ab b>3 .", "1 ready ab - - ||"), ("abcd a>2", "2 ready ab cd - ||"), ("abcd + a>3", "3 on ab cd - ||"), ("abcd + a c a>3", "6 ready ")):
                self.assertIn(after, self.round(hill, 3, what), (hill, what))

    def test_a_chip_in_the_hand_is_out_of_the_line(self):   # (it was put back at once: he counted as somebody new)
        for hill in (0, 1):
            self.assertIn("1 ready a cd b || ", self.round(hill, 3, "abcd ^b3") + " ", hill)
            self.assertIn("1 ready ab cd ", self.round(hill, 2, "abcd ^b2"), hill)                       # (no room there: back to his place)
            self.assertIn("on ab cd ", self.round(hill, 2, "abcd + b ^a2"), hill)                       # (the others still fight: the same)
            self.assertNotIn("a", self.round(hill, 2, "abcd ^as").split("||")[0].replace("ready", ""), hill)

    def test_normal_rotation(self):
        self.assertIn(self.round(0, 2, "abcd + a c"), ("ready ac bd ||", "ready ad bc ||"))
        self.assertEqual(self.round(0, 2, "abcdef + a c").split("|")[1], "ac")          # (two come in: for the two losers, all have fought as often)
        self.assertEqual(self.round(0, 1, "abc + a").split("|")[1], "a")

    def test_rounds_with_any_number_of_players(self):   # (the harness looks at every second: see rounds_play)
        for hill in (0, 1):
            for players in range(2, 9):
                for rings in range(2, 5):
                    for wild in (0, 1):
                        with self.subTest(hill=hill, players=players, rings=rings, wild=wild):
                            for seed in range(4):
                                rounds, fights, gap, line, sat, again, twice, met, ups = map(int, self.run_it("rounds", hill, players, rings, 20000, seed, wild).split())
                                self.assertGreater(rounds, 5)
                                if not wild:
                                    self.assertLess(gap, 15)
                                    if not hill and players > 2:
                                        self.assertEqual(again, 0)
                                    if not hill and 2 * rings >= players:
                                        self.assertEqual(met, 1)   # (everybody meets everybody before any rematch)

    def test_the_round_on_its_way(self):
        self.assertEqual(self.run_it("word"), "1 85 20 2 2 0")

    def tell(self, cases):
        for rings, what, after in cases:
            self.assertEqual(self.run_it("tell", rings, *what.split()), after, what)

    def test_spots(self):
        # ac: a comes; a2: a asks for ring 2; a+ joins on the game's own ring; ar, a*: its ring gets ready, fights; a!: that is
        # over and a lost; a=: over without a loser; aw2: a watches ring 2; as: to the spectators; an: play next; a-: gone
        self.tell(SPOTS)

    def test_a_start_carries_every_seat(self):   # (a seat left out was the other fighter's own, older copy: its game stopped)
        body = between(SOURCE, "static void seats_send(", "\n}\n")
        self.assertIn("seat < 8", body)
        self.assertIn("arena_other(s, of)", body)
        hook = between(SOURCE, "static void send_all_hook(", "\n}\n")
        self.assertLess(hook.index("0xc2"), hook.index("rt_call(c, ARENA_SEND_ONE)"))
        self.assertIn("seats_send(c, s, self)", hook)

    def test_without_spectators(self):   # (the way it is unless SSBU_ARENA_WATCH=1: who has no spot plays next, and nobody looks on)
        for rings, what, after in (
                (4, "ac bc cc dc ec", "| ab cd e - |"),
                (2, "ac bc cc dc ec", "| ab cd | e>1+"),
                (2, "ac bc cc dc ec fc a* c* a! c!", "| ef db | a>1+ c>2+"),
                (2, "ac bc cc dc ec a* c* c! a!", "| bc de | a>1+"),
                (2, "ac bc cc cw1 a* a!", "none | bc a |"),
                (2, "ac bc cc as", "none | ab c |"),
                (2, "ac bc a* a!", "| ab - |"),
                (2, "ac bc cc dc ec c-", "| ab de |"),
                (2, "ac bc cc dc a* c* a!", "| ab cd |"),            # (the other fight is on)
                (2, "ac bc cc dc a* a! c2 b2", "yes taken | ab cd |"),
                (3, "ac bc cc dc a* c* a! a3 b3 c!", "yes yes | - cd ab |")):   # (their own choice stands)
            self.assertEqual(self.run_it("-tell", rings, *what.split()), after, what)
        for players in range(2, 9):
            for rings in range(2, 5):
                for seed in range(3):
                    self.assertNotIn("away", self.run_it("-spots", players, rings, 4000, seed))
                    fights, worst = map(int, self.run_it("-wait", players, rings, 2000, seed).split())
                    self.assertGreater(fights, 100)
                    self.assertLessEqual(worst, max(0, players - 2 * min(rings, players // 2)))   # (strictly in turn)
        self.assertIn("g = WAITS", between(SOURCE, "static void arena_follow(", "\n}\n"))   # (in no ring's fight: a group of their own)
        self.assertIn("watching = w && *w == '1'", SOURCE)

    def test_the_section_and_play_next(self):   # (what the picker sends is what the host knows)
        pad = between(SOURCE, "void arena_rule_pad(", "\n}\n")
        for word in ("ASK_RING + at", "ASK_WATCH + at", "ASK_SECTION", "ASK_NEXT"):
            self.assertIn(word, pad)
        step = between(SOURCE, "static void spots_step(", "\n}\n")
        self.assertIn("want = came ? ASK_SECTION : ASK_COME", step)   # (a newcomer gets a spot, one that was put out sits down)

    def test_the_picker_and_the_games_own_ring_agree(self):
        self.assertIn("rt_call(c, ARENA_JOIN)", between(SOURCE, "static void spots_step(", "\n}\n"))   # (it joins as the game does)
        self.assertIn("arena_enter(&line, kept,", between(SOURCE, "static void register_hook(", "\n}\n"))
        pad = between(SOURCE, "void arena_rule_pad(", "\n}\n")
        self.assertIn("if (pick_open) { stick[0] = stick[1] = stick[2] = stick[3] = 0; }", pad)
        slots = between(pad, "if (rings && slots_up(now_up)) {", "\n    kept_from[id] = 0;")   # (the slots: the game's own hand does the picking up)
        self.assertIn("else if (press & A && !chip_down(now_up, hand.x, hand.y)) kept_from[id] |= A;", slots)
        self.assertIn("if (hand.held && !hand.back) {", slots)   # (with nothing in the hand every button is the game's, + and ZR always)
        self.assertNotIn("PLUS", slots)
        self.assertNotIn("ZR", slots)
        self.assertIn("!p->busy", between(SOURCE, "static int slots_up(", "\n"))   # (the game's own fighter panels are never covered)

    def test_a_on_an_empty_slot(self):
        pad = between(SOURCE, "void arena_rule_pad(", "\n}\n")
        line = "else if (press & A && hand.on && hand.went && slot_empty(now_up, hand.x, hand.y)) { chip_down(now_up, hand.x, hand.y); kept_from[id] |= A; }"
        self.assertIn(line, pad)   # (the checks are chip_down's: a ring in a fight refuses it too)
        self.assertLess(pad.index("if (hand.held && !hand.back)"), pad.index(line))
        self.assertLess(pad.index("hand.still = 0;   /* (answered)"), pad.index(line))   # (an answer to a question is no hop)
        rest = "else if (!hand.on || now_up->over) hand.still = 0;"
        self.assertLess(pad.index(rest), pad.index("hand.still = 1;"))   # (a stick pushed while the results are up hides no labels afterwards)
        self.assertIn("if (now - hand.seen > 500) hand.went = 0;", pad)   # (the hand rests on a slot when the screen opens: only a moved one chooses)
        self.assertLess(pad.index("hand.went = 1;"), pad.index(line))
        self.assertIn("!p->seat[", between(SOURCE, "static int slot_empty(", "\n}\n"))   # (a taken one is the game's: the own chip is picked up)

    def test_setting_a_chip_down(self):
        down = between(SOURCE, "static int chip_down(", "\n}\n")
        self.assertLess(down.index("why = 0"), down.index("ASK_RING + g"))   # (a taken slot, a ring in a fight: refused before anything is asked)
        self.assertLess(down.index("state >= RING_READY"), down.index("ASK_RING + g"))
        self.assertLess(down.index("y < 95) why = 4"), down.index("return 1;   /* (the waiting"))   # (never into the bar)
        self.assertIn("int up = !p->busy && (now - over_at <= 600 || (hand.on && !hand.still", between(SOURCE, "static void slots_draw(", "\n}\n"))   # (nothing over a menu or a question; a fight's results have no hand)
        self.assertIn("set_down.until = 0;", between(SOURCE, "static void spots_step(", "\n}\n"))   # (the host says no: the chip goes back)
        chip = between(SOURCE, "static void chip_hook(Cpu *c) {", "\n}\n")
        self.assertIn("if (i == chip_self) {", chip)   # (only the own chip is ever in this hand)
        self.assertIn("else if (moved >> i & 1) { stf(chip + 0x160, 0); stf(chip + 0x164, 0);", chip)   # (the normal arena: where the game has it)

    def test_a_chips_way_to_its_new_slot(self):   # (it jumped there: a third of the way in the first picture)
        way = lambda *a: [tuple(map(float, p.split(","))) for p in self.run_it("glide", *a).split()]
        far = lambda a, b: ((a[0] - b[0]) ** 2 + (a[1] - b[1]) ** 2) ** .5
        for start, end, own, frames in (((-300, 100), (260, 290), 0, 20), ((-150, 100), (0, 100), 0, 14), ((40, 30), (0, 0), 1, 8), ((400, 0), (0, 0), 1, 20)):
            go = way(*start, *end, own)
            steps = [far(a, b) for a, b in zip(go, go[1:])]
            self.assertEqual((len(steps), go[0], go[-1]), (frames, start, end))
            self.assertLess(max(steps), 1.55 * far(start, end) / frames)   # (no picture has much more of the way than another)
            self.assertLess(max(steps), 55 * 1.5)   # (55 pixels of 1280)
            for edge in (steps[:3], steps[:-4:-1]):   # (a soft start, a soft stop)
                self.assertLess(edge[0], 0.25 * max(steps) if frames > 8 else 0.4 * max(steps))
                self.assertEqual(edge, sorted(edge))
            for x, y in go:   # (straight)
                self.assertAlmostEqual((x - start[0]) * (end[1] - start[1]), (y - start[1]) * (end[0] - start[0]), delta=1)
        self.assertEqual(way(50, 60, 50, 60, 0), [(50, 60)])
        for other in ((400, -200), (-300, 100)):   # (another place on the way there: no jump, and no jump in its speed)
            go = way(-300, 100, 400, 100, 0, 9, *other)
            self.assertEqual(go[-1], other)
            speed = [(b[0] - a[0], b[1] - a[1]) for a, b in zip(go, go[1:])]
            self.assertLess(max(map(far, speed, speed[1:])), 0.3 * max(map(lambda v: far(v, (0, 0)), speed)))

    def test_back_from_a_fight_everybody_is_there(self):   # (only the own ring's two were shown, then the others came one by one)
        back = between(SOURCE, "static void panel_return(", "\n}\n")
        self.assertIn("kept_id[i] != ld64(s + S_LIST + i * STATION + 8)", back)   # (who left meanwhile is not shown)
        self.assertLess(back.index("before = *p;"), back.index("h.over = 1;"))
        self.assertIn("sat[i] = (u8)(1 + g * 2 + k);", back)
        look = between(SOURCE, "static void panel_look(u64 s) {", "\n}\n")
        self.assertLess(look.index("panel_return(s, &p, sat);"), look.index("chips_place(&p, self);"))
        chip = between(SOURCE, "static void chip_way(", "\n}\n")
        self.assertIn("else if (!own && !swap.go && swap_due && !swap_held) {", chip)   # (after fights they wait for each other, else each goes at once ...
        self.assertIn("swap.frame - swap.last >= 8 || swap.frame - swap.first >= 20", SOURCE)   # ... and nobody holds the others for long)
        self.assertIn("2 * chip_to[i].ring", chip)   # (ring by ring)
        hook = between(SOURCE, "static void chip_hook(", "\n}\n")
        self.assertIn("(placed || loose) && kernel_read64(chip + 0x80", hook)   # (a chip that comes from the waiting area is never moved by the game: it would jump)
        self.assertIn("way[i].held = 10;", chip)

    def test_nothing_blinks_as_a_chip_moves(self):
        draw = between(SOURCE, "static void slots_draw(", "\n}\n")
        board = (ROOT / "runtime/gpu_arena_board.h").read_text(encoding="utf-8")
        board = board[board.index("typedef struct ArenaBoard {"):board.index("} ArenaBoard;")]
        for word in ("hand", "moving", "holding", "taken"):   # (what is painted does not change with them: it would come late, and in jumps)
            self.assertNotIn(word, board)
        self.assertNotIn("moving", between(draw, "for (u32 k = 0; k < b.rings * 2; k++) {", "lay_part("))   # (an empty slot stays while a chip moves)
        self.assertIn("u32 on = art_wanted;", between(SOURCE, "int arena_art_rings(void) {", "\n}\n"))

    def test_a_fights_animation_in_every_ring(self):
        clock = between(SOURCE, "static void clash_frame(void) {", "\n}\n")
        self.assertIn("p->of[g].state == RING_FIGHT && one < 8 && two < 8", clock)   # (not while they get ready, nor with one of them gone)
        self.assertIn("for (u32 g = 0; g < RINGS; g++)", clock)
        self.assertIn("if (clash_of[i] && clash[(clash_of[i] - 1) >> 1].much <= 0) clash_of[i] = 0;", clock)   # (a chip whose fight is over glides home first)
        hook = between(SOURCE, "static void chip_hook(", "\n}\n")
        self.assertIn("stf(chip + 0x140, way[i].x + run);", hook)
        self.assertIn("ld8(chip + 0x184) ? to[0] : way[i].x + run", hook)   # (the chip in the hand is where the hand is)
        draw = between(SOURCE, "static void slots_draw(", "\n}\n")
        self.assertNotIn('"VS"', (ROOT / "runtime/gpu_arena_board.c").read_text(encoding="utf-8"))   # (no word between the two, in no state)
        self.assertIn("tag[i].x + clash_x(i)", draw)                      # (its wins go with it)
        self.assertLess(draw.index("arena_clash_sheet()"), draw.index("fade(&hint, holding"))
        read = (ROOT / "runtime/gpu_arena_clash.c").read_text(encoding="utf-8")
        self.assertNotIn("fopen", read)   # (nothing of the game is kept on the disk)
        self.assertIn('"anim/online_buddy_anim_fight_loop_00.bflan"', read)

    def test_the_chips_never_jump_in_a_fight(self):   # (start, end in the middle of it, a new fight at once, one who leaves, back from the own fight)
        code = between(SOURCE, "static struct { volatile float frame, much; int on; } clash[RINGS];", "static void chip_frame(")
        with tempfile.TemporaryDirectory() as d:
            source, exe = Path(d) / "run.c", Path(d) / ("run.exe" if os.name == "nt" else "run")
            source.write_text(CLOCK_HARNESS.replace("CODE", code), encoding="utf-8")
            made = subprocess.run(self.command(str(exe), str(source)), capture_output=True, text=True)
            self.assertEqual(made.returncode, 0, (made.stdout + made.stderr)[-1500:])
            ran = subprocess.run([str(exe)], capture_output=True, text=True, timeout=60)
            self.assertEqual((ran.returncode, ran.stdout.strip()), (0, "ok"))

    def test_a_layout_that_is_cut_short_is_no_stop(self):   # (what is read there comes from the player's own file: checked at every step)
        with tempfile.TemporaryDirectory() as d:
            source, exe = Path(d) / "clash.c", Path(d) / ("clash.exe" if os.name == "nt" else "clash")
            source.write_text(CLASH_HARNESS.replace("CLASH", (ROOT / "runtime/gpu_arena_clash.c").as_posix()).replace("ROOM", (ROOT / "runtime/gpu_arena_room.c").as_posix()), encoding="utf-8")
            made = subprocess.run(self.command(str(exe), str(source)), capture_output=True, text=True)
            self.assertEqual(made.returncode, 0, (made.stdout + made.stderr)[-1500:])
            ran = subprocess.run([str(exe)], capture_output=True, text=True, timeout=60)
            self.assertEqual((ran.returncode, ran.stdout.strip()), (0, "ok"))

    def test_who_is_ready_is_heard_of_every_ring(self):
        hook = between(SOURCE, "static void room_msg_hook(", "\n}\n")
        self.assertLess(hook.index("sure_heard(type, from"), hook.index("dropped(c,"))   # (before the other rings' messages are left out)
        heard = between(SOURCE, "static void sure_heard(", "\n}\n")
        self.assertIn("if (type == 0x190) { sure_none(g);", heard)      # (asked anew: nobody has answered)
        self.assertIn("!(ld32(data) >> 31)) sure_none(g);", heard)      # (called off: gone for both at once)
        self.assertIn("sure[i].id == ld64(", between(SOURCE, "static int is_sure(", "\n}\n"))   # (another player in that station is not)
        look = between(SOURCE, "static void panel_look(u64 s) {", "\n}\n")
        self.assertIn("if (is_sure(s, i)) { ready++; p.ready |= 1u << i; }", look)
        self.assertIn("if (n < 2 || fight) p.ready &=", look)           # (nor who has no opponent, or fights already)
        self.assertIn("h.ready = 0;", between(SOURCE, "static void panel_return(", "\n}\n"))

    def test_the_words_follow_the_ring(self):
        board = (ROOT / "runtime/gpu_arena_board.c").read_text(encoding="utf-8")
        ring = between(board, "static void ring_draw(", "\n}\n")
        self.assertNotIn("Not started", ring)
        self.assertLess(ring.index("Starting!\" : "), ring.index("Press + to ready up"))   # (both are ready: nobody is asked to press anything)
        self.assertIn("&& own ?", ring)

    def test_who_is_ready_is_shown_on_the_chips(self):
        """No window and no fighter: a ring around each chip, the word below its name, and the colour on the mat, below the game's own chips and names."""
        draw = between(SOURCE, "static void slots_draw(", "\n}\n")
        self.assertIn("int there = b.ring[k].state == RING_READY && p->seat[k][0] && p->seat[k][1]", draw)   # (a fight, a start called off, a player who leaves: it goes)
        self.assertIn("if (!fight) fade(&go[k].lit[n], there && p->ready >> (seat - 1) & 1, ms, READY_IN, READY_OUT);", draw)
        self.assertLess(draw.index("lay_turn(&l, PART_DONE"), draw.index("lay_part(&l, PART_CHIP"))   # (medal and flame stay to be seen)
        self.assertIn("arena_art_ready(ready);", draw)
        room = (ROOT / "runtime/gpu_arena_room.c").read_text(encoding="utf-8")
        ring = between(room, "static void ring_paint(", "\n}\n")
        self.assertLess(ring.index("ready_paint("), ring.index("ROPE_FRONT) + 12"))   # (the front ropes pass over it)
        way = between(SOURCE, "static float ease(float t) {", "}")
        ease = eval("lambda t: " + re.search(r"return (.*);", way)[1])
        steps = [ease((i + 1) / 18) - ease(i / 18) for i in range(18)]
        self.assertAlmostEqual(sum(steps), 1)
        self.assertLess(max(steps), 1.95 / 18)
        self.assertIn("l->chip", between(SOURCE, "static float lay_clear(", "\n}\n"))   # (a chip carried over it is seen)
        after, frames = (int(re.search(r"#define HOP_%s (\d+)" % n, SOURCE)[1]) for n in ("AFTER", "FRAMES"))
        self.assertTrue(after * 1000 / 60 < int(re.search(r"#define READY_IN (\d+)", SOURCE)[1]) < (after + frames) * 1000 / 60)   # (it hops as the ring closes)
        faces = (ROOT / "runtime/gpu_arena_faces.c").read_text(encoding="utf-8")
        self.assertNotIn("fopen", faces)   # (nothing of the game is kept on the disk)
        self.assertNotIn("chara_1", faces)
        self.assertIn("CreateThread", faces)

    def test_a_chip_shows_one_thing(self):
        wins = between((ROOT / "runtime/gpu_arena_board.c").read_text(encoding="utf-8"), "static void wins_draw(", "\n}\n")
        self.assertIn("b->chip[i].streak); continue; }", wins)
        self.assertIn("if (!b->chip[i].won && !b->chip[i].wins) continue;", wins)   # (no "0 wins")

    def test_the_chips_have_room_in_their_section(self):
        """One big ring cut into sections: chips, names, wins, flame, the run at each other and the ready-up windows all inside their own section."""
        header = (ROOT / "runtime/gpu_arena_board.h").read_text(encoding="utf-8")
        code = "#pragma clang diagnostic ignored \"-Wunused-function\"\n#include <stdio.h>\n#include <math.h>\n" + header.replace("#pragma once", "") + """
volatile int arena_art_shown;
static float edge(const float x[4], const float y[4], int right, float at) { int a = right ? 1 : 0, b = right ? 2 : 3; return x[a] + (x[b] - x[a]) * (at - y[a]) / (y[b] - y[a]); }
static int bad(int line, unsigned n, unsigned k) { printf("line %d: %u sections, number %u\\n", line, n, k + 1); return 1; }
#define NEED(a) do { if (!(a)) return bad(__LINE__, n, k); } while (0)
int main(void) {
    for (unsigned n = 2; n < 5; n++) {
        float area = 0;
        for (unsigned k = 0; k < n; k++) {
            const ArenaMat *m = &ARENA_MAT[n][k];
            float x[4], y[4], ax, ay, bx, by, head = 4 + ARENA_HEAD_H;
            arena_section(n, k, x, y);
            arena_slot_place(n, k, 0, &ax, &ay); arena_slot_place(n, k, 1, &bx, &by);
            float l = edge(x, y, 0, ay), r = edge(x, y, 1, ay), low = y[2] == ARENA_BIG_LOW ? ARENA_ROPES : y[2];
            area += (y[2] - y[0]) * (x[1] - x[0] + x[2] - x[3]) / 2;
            NEED(ay == by && m->top == y[0] && fabsf(m->half * 2 - (r - l)) < 3);                       /* (the table and the shapes say the same) */
            NEED(fabsf((ax - l) - (r - bx)) <= 26);                                                       /* (in the middle) */
            NEED(ax - ARENA_CHIP_R - l >= 30 && r - bx - ARENA_CHIP_R >= 30);
            NEED(r - bx - ARENA_FLAME_OUT >= 8 && bx - ax - 2 * ARENA_CHIP_R >= 80);                         /* (the flame; room to run at each other) */
            NEED(ay - ARENA_WINS_UP - (y[0] + head) >= 8);                                               /* (wins below the strip) */
            NEED(low - (ay + ARENA_NAME_DOWN) >= 24);                                                    /* (names off the line, or the front ropes) */
            NEED(ay - ARENA_TURN_R - 8 >= y[0] + head && ax - ARENA_TURN_R - 8 >= l && bx + ARENA_TURN_R + 8 <= r && bx - ax > 2 * ARENA_TURN_R + 16);   /* (the rings around the chips) */
            NEED(ay + ARENA_READY_DOWN + 14 + 2 <= low && ay + ARENA_READY_DOWN - 14 >= ay + ARENA_NAME_DOWN);   /* (READY: below the name, off the line or the ropes) */
        }
        unsigned k = 0;
        NEED(fabsf(area - (ARENA_BIG_LOW - ARENA_BIG_TOP) * (arena_mat_half(ARENA_BIG_TOP) + arena_mat_half(ARENA_BIG_LOW))) < 2);   /* (all of the mat, nothing twice) */
        NEED(arena_band_y(n) - 33 > ARENA_BIG_LOW + 40 && arena_band_y(n) + 33 < 846);                    /* (the game's band, 66 high: on the ring's front) */
        NEED(1410 - ARENA_CHIP_R > ARENA_BIG_X + 398 + 9);                                              /* (who is in no line: the game's first place for them is off the ring) */
    }
    puts("ok");
    return 0;
}
"""
        with tempfile.TemporaryDirectory() as folder:
            (Path(folder) / "room.c").write_text(code, encoding="utf-8")
            exe = Path(folder) / "room.exe"
            built = subprocess.run(self.command(str(exe), str(Path(folder) / "room.c")), capture_output=True, text=True)
            self.assertEqual(built.returncode, 0, built.stdout + built.stderr)
            done = subprocess.run([str(exe)], capture_output=True, text=True)
            self.assertEqual(done.stdout.strip(), "ok")

    def test_between_two_rounds(self):
        """The scene ends where the host has everybody, whoever leaves, comes or takes his chip meanwhile; nobody jumps, and its tags are true."""
        scene = between(SOURCE, '#include "gpu_arena_scene.h"', "static float ldf(").replace('#include "gpu_arena_scene.h"', '#include "%s"' % (ROOT / "runtime/gpu_arena_scene.h").as_posix()).replace('_Static_assert(SCENE_ALL_MS <= ROUND_SCENE_MS, "a start has to wait for it");', "")
        length = re.search(r"#define ROUND_SCENE_MS (\d+u)", SOURCE).group(1)
        with tempfile.TemporaryDirectory() as folder:
            source, exe = Path(folder) / "scene.c", Path(folder) / "scene.exe"
            source.write_text(SCENE_HARNESS.replace("SCENE_MS_", length).replace("\nSCENE\n", "\n" + scene + "\n"), encoding="utf-8")
            built = subprocess.run(self.command(str(exe), str(source)), capture_output=True, text=True)
            self.assertEqual(built.returncode, 0, built.stdout + built.stderr)
            parts = [subprocess.Popen([str(exe), str(k)], stdout=subprocess.PIPE, text=True) for k in range(3)]
            self.assertEqual([(p.communicate()[0].strip(), p.returncode) for p in parts], [("ok", 0)] * 3)
        self.assertIn('_Static_assert(SCENE_ALL_MS <= ROUND_SCENE_MS', SOURCE)
        self.assertNotIn("arena_scene_plan(", SOURCE)   # (all of its work at once would hold up the game: a piece a frame)
        self.assertIn("chip_next >> i & 1 && !scene_at ? 1 : 2;", SOURCE)   # (the new first in the line had "Next" while the old one still came in)

    def test_chips_pass_each_other(self):
        """Every way the host can reshuffle eight players, with two to four sections: no chip runs over another one or over his name."""
        rule = between(SOURCE, "/* ---- the rule and the line", "/* ---- */")
        with tempfile.TemporaryDirectory() as folder:
            source, exe = Path(folder) / "cross.c", Path(folder) / "cross.exe"
            source.write_text("#pragma clang diagnostic ignored \"-Wunused-function\"\n" + CROSS_HARNESS.replace("\nRULE\n", "\n" + rule + "\n").replace('"SCENE"', '"%s"' % (ROOT / "runtime/gpu_arena_scene.h").as_posix()), encoding="utf-8")
            built = subprocess.run(self.command(str(exe), str(source)), capture_output=True, text=True)
            self.assertEqual(built.returncode, 0, built.stdout + built.stderr)
            for hill, rings, least in ((0, 4, 233), (1, 4, 64), (0, 3, 96), (1, 3, 32), (0, 2, 48), (1, 2, 8)):
                with self.subTest(hill=hill, rings=rings):
                    parts = [subprocess.Popen([str(exe), str(hill), str(rings), str(k), "4"], stdout=subprocess.PIPE, text=True) for k in range(4)]
                    looked = 0
                    for p in parts:
                        out = p.communicate()[0].split()
                        self.assertEqual((p.returncode, len(out)), (0, 5), out)
                        looked += int(out[1])
                        self.assertEqual(out[2], "0", out)          # (nobody on anybody, at any time)
                        self.assertLess(float(out[4]), 1.6, out)    # (and none too fast to follow: pixels a ms)
                    self.assertEqual(looked, int(out[0]))
                    self.assertGreaterEqual(looked, least)

    def test_the_clock_begins_as_the_scene_ends(self):
        """Told in whole seconds, before the scene is over: never more than 30 on a screen, and 30 as the scene ends there; no start before that."""
        rule = between(SOURCE, "/* ---- the rule and the line", "/* ---- */")
        heard = between(SOURCE, "static volatile struct { u32 on, phase, who, won, no;", "static ArenaTally tally[")
        code = HARNESS[:HARNESS.index("%s")] + rule + """
#define fprintf(...) ((void)0)
""" + heard + """
#undef fprintf
#define NEED(a) do { if (!(a)) { printf("line %d: %u sections, hill %u, result %u, late %u, part %u\\n", __LINE__, rings, hill, won, late, part); return 1; } } while (0)
int main(void) {
    u32 looked = 0;
    for (u32 rings = 2; rings < 5; rings++) for (u32 hill = 0; hill < 2; hill++) for (u32 won = 0; won < 1u << rings; won++) for (u32 late = 0; late < 400; late += 130) for (u32 part = 0; part < 1000; part += 170) {
        ArenaLine l; ArenaRound r; u8 was[STATIONS] = {0};
        memset(&l, 0, sizeof l); memset(&r, 0, sizeof r); memset(l.group, 0xff, sizeof l.group); memset(l.beaten_by, 0xff, sizeof l.beaten_by); l.ring = 2; l.hill = (u8)hill;
        memset((void *)&round_now, 0, sizeof round_now);
        for (u32 i = 0; i < 8; i++) arena_round_out(&l, i);
        for (l.now = 100000 + part; r.phase != ROUND_RUN; l.now += 100) { arena_round_step(&l, &r, rings, 0); r.ready = 0xff; NEED(l.now < 200000); }
        for (u32 g = 0; g < rings; g++) arena_round_over(&l, &r, arena_nth(&l, g, won >> g & 1));
        for (u32 i = 0; i < 8; i++) if (arena_holds(&l, i)) was[i] = (u8)(l.group[i] + 1);
        while (r.phase == ROUND_RUN) { l.now += 50; arena_round_step(&l, &r, rings, 0); }
        u64 moved = l.now, ends = moved + late + arena_round_shows(&l, was);   /* (on a screen that heard of it `late` ms after) */
        int thirty = 0;
        for (u64 t = moved; t < moved + 45000; t += 50) {
            l.now = t; r.ready = 0xff; arena_round_step(&l, &r, rings, 0);   /* (all are ready at once: it still waits for the scene) */
            if (r.phase == ROUND_RUN) { NEED(t >= ends); break; }
        }
        NEED(r.phase == ROUND_RUN);
        /* the same again, and nobody is ready */
        r.phase = ROUND_READY; r.ready = 0; r.since = r.scene; r.until = r.since + READY_ALL_MS;
        u32 last = 99;
        for (u64 t = moved; t < r.until; t += 50) {
            if (t >= moved + late && !((t - moved) % 1000)) round_heard(arena_round_pack(&r, t - late), t);
            if (t < moved + 1000 + late) continue;
            u32 is = arena_round_left(round_now.until, t);
            NEED(is <= 30 && is <= last);
            if (t >= ends && t < ends + 50) { NEED(is == 30); thirty = 1; }
            last = is;
        }
        NEED(thirty && last <= 2);
        looked++;
    }
    printf("ok %u\\n", looked); return 0;
}
"""
        out = self.build_and_run(code, "clock2")
        self.assertEqual([self.run_it("left", until, 1000) for until in (0, 1000, 1001, 30900, 31000, 31001, 37700)], ["0", "0", "1", "30", "30", "30", "30"])
        self.assertRegex(out, r"^ok \d{3,}$")

    def test_who_waits_is_on_the_screen_after_a_fight(self):
        """A token the game would put on a spot that is not there, or taken, gets a free one: 255 (who still fights) and 254 (who waits in line)."""
        code = """#include <stdio.h>
#include <stdint.h>
typedef uint8_t u8; typedef uint32_t u32;
#define NO_GROUP 0xffu
""" + between(SOURCE, "static u32 arena_free_slot(", "/* Eight players fill all eight") + """
int main(void) {
    static const u32 IN[][6][2] = { {{2, 254}, {2, 254}, {2, 255}, {2, 255}, {1, 0}, {1, 1}}, {{2, 0}, {2, 0}, {2, 1}, {2, 254}, {2, 6}, {1, 1}}, {{2, 3}, {2, 254}, {2, 1}, {2, 3}, {2, 255}, {1, 0}} };
    for (int k = 0; k < 3; k++) {
        u8 taken[12] = {0};
        for (int i = 0; i < 6; i++) {
            u32 place = IN[k][i][0], spot = IN[k][i][1], to = arena_setup_spot(taken, 6, place, spot);
            if (to == NO_GROUP) { if (place != 2) return 1; to = spot; }
            if (to >= 6 || taken[2 * to]) { printf("%d: token %d at %u\\n", k, i, to); return 1; }
            taken[2 * to] = 1;
        }
        if (arena_setup_spot(taken, 6, 1, 0) != NO_GROUP) return 2;   /* (all full: left as it is) */
    }
    u8 none[12] = {0};
    if (arena_setup_spot(none, 6, 2, 4) != NO_GROUP) return 3;        /* (right already) */
    puts("ok"); return 0;
}
"""
        self.assertEqual(self.build_and_run(code, "setup"), "ok")
        self.assertEqual([self.run_it("setup", *of) for of in (("000000", 2, 254), ("100000", 2, 255), ("110000", 2, 1), ("110000", 2, 3), ("100000", 1, 1), ("111111", 2, 254))], ["0", "1", "2", "255", "1", "255"])
        hook = between(SOURCE, "static void put_token_hook(Cpu *c) {", "\n}\n")
        self.assertIn("arena_setup_spot(taken, spots, place, (u32)c->x[3] & 0xff)", hook)
        self.assertNotIn("0xff) == 0xff)", hook)   # (it was for 255 alone)

    def test_the_band_while_the_other_fights_go_on(self):
        code = """#include <stdio.h>
#include <stdint.h>
#include <string.h>
typedef uint8_t u8; typedef uint32_t u32;
#define RINGS 4
enum { ROUND_IDLE, ROUND_READY, ROUND_RUN };
enum { RING_EMPTY, RING_ALONE, RING_FULL, RING_READY, RING_FIGHT, RING_AWAY, RING_OVER };
typedef struct { u32 on, round, over; struct { u32 state, own; } of[RINGS]; } Panel;
""" + between(SOURCE, "static int band_waits(", "\n}\n") + """
}
static int is(u32 round, u32 over, int own, const char *states) {   /* (F: fights, S: about to start, o: over, -: alone) */
    Panel p; memset(&p, 0, sizeof p); p.on = (u32)strlen(states); p.round = 1 + round; p.over = over;
    for (u32 g = 0; g < p.on; g++) { p.of[g].state = states[g] == 'F' ? RING_FIGHT : states[g] == 'S' ? RING_READY : states[g] == 'o' ? RING_OVER : RING_ALONE; p.of[g].own = (int)g == own; }
    return band_waits(&p);
}
int main(void) {
    printf("%d%d%d %d%d%d %d%d %d%d%d\\n", is(ROUND_RUN, 0, 0, "oF"), is(ROUND_RUN, 0, 1, "FoFF"), is(ROUND_RUN, 0, -1, "Fo"),   /* waited for: by who is back, and by who is in line */
        is(ROUND_RUN, 0, 0, "Fo"), is(ROUND_RUN, 0, 0, "SF"), is(ROUND_READY, 0, 0, "oo"),   /* the own one is on or starts; the next round: the game's own */
        is(ROUND_RUN, 1, 0, "oF"), is(ROUND_RUN, 0, 0, "ooo"),                              /* the results are up; all are over, the next places not yet here: none at all */
        is(ROUND_RUN, 0, 0, "F"), is(ROUND_IDLE, 0, 0, "oo"), is(ROUND_RUN, 0, 2, "FF-"));
    return 0;
}
"""
        self.assertEqual(self.build_and_run(code, "band"), "222 000 11 002")
        place = between(SOURCE, "static void panes_place(u64 chip) {", "\n}\n")
        self.assertIn("int away = scene_at || band_waits(", place)
        self.assertIn("k || away ? one[k].was + 2000 :", place)
        draw = between(SOURCE, "static void slots_draw(", "\n}\n")
        self.assertIn("fade(&band, up && !playing && !holding && band_waits(p) == 2, ms, 200, 160);", draw)
        board = (ROOT / "runtime/gpu_arena_board.c").read_text(encoding="utf-8")
        self.assertIn('!b->scene ? "Waiting for the other fights" :', board)
        self.assertIn("    band_paint(b);\n    if (b->scene) tags_paint(b);", board)

    def test_the_hand_between_two_rounds(self):
        """It goes and comes back, the game's own strength is left alone otherwise; and no chip is picked up with it meanwhile."""
        code = """#include <stdio.h>
#include <stdint.h>
#include <string.h>
#include <stdlib.h>
#include <math.h>
typedef uint8_t u8; typedef uint32_t u32; typedef uint64_t u64; typedef int32_t i32;
#define RINGS 4u
#define STATIONS 16
static u8 m[0x80]; static u32 ld8(u64 a) { return m[a - 0x1000]; } static void st8(u64 a, u32 v) { m[a - 0x1000] = (u8)v; }
enum { ROUND_IDLE, ROUND_READY, ROUND_RUN };
enum { SPOT_NONE, ASK_RING = 1, ASK_WATCH = 0x20, ASK_SECTION = 0x40, ASK_NEXT };
typedef struct { u32 on, own, busy, over, mine, ready, round; u8 seat[RINGS][2]; struct { u32 own; } of[RINGS]; } Panel;
static Panel panel[2]; static u32 panel_at;
static u64 ms = 100000, scene_at; static u64 now_ms(void) { return ms; }
static struct { int held; float x, y, from_x, from_y; u64 back, moved, seen; u32 on, still, went; float much; } hand;
static struct { u64 at; u32 plus, sure; } go; static struct { u32 want; } my;
static int rule_ready = 1, spots = 1, rings_on = 1, watching, row_up, pick_open, pick_at, held_press, hill_pick; static u32 rule_pick = 1;
#define RULE_SCENE "x"
static int scene_is(u64 n[6]) { return 0; }
static int slots_up(const Panel *p) { return 1; }
static int downs; static int chip_down(const Panel *p, float x, float y) { downs++; return 1; } static int slot_empty(const Panel *p, float x, float y) { return 1; }
static u64 arena_pad_seen(u64 *h, int a, int b, u64 o, u64 k) { return k; }
#define __atomic_load_n(p, how) (*(p))
#define __atomic_store_n(p, v, how) (*(p) = (v))
""" + between(SOURCE, "static int hand_rests(", "static void chip_hook(Cpu *c) {") + between(SOURCE, "void arena_rule_pad(", "static int row_draw(") + """
#define NEED(a) do { if (!(a)) { printf("line %d\\n", __LINE__); return 1; } } while (0)
static u64 pad(u64 b) { i32 s[4] = {0}; hand.seen = ms += 16; arena_rule_pad(0, &b, s); return b; }
int main(void) {
    m[0x59] = 255; m[0x58] = 1;
    hand_look(0x1000, 1); NEED(m[0x59] == 255 && m[0x58] == 1);
    for (int k = 9; k >= 0; k--) { hand_look(0x1000, (float)k / 10); NEED(m[0x59] == (u8)(255 * ((float)k / 10) + 0.5f) && m[0x58] == 0x11); }
    for (int k = 1; k <= 10; k++) hand_look(0x1000, (float)k / 10);
    NEED(m[0x59] == 255);
    hand_look(0x1000, 0.5f); m[0x59] = 77; hand_look(0x1000, 0.4f); NEED(m[0x59] == 77);   /* (the game's own word) */
    m[0x59] = 255; hand_look(0x1000, 1); NEED(m[0x59] == 255);
    NEED(hand_rests(1, 1, 0, 0) && !hand_rests(0, 1, 0, 0) && !hand_rests(1, 0, 0, 0) && !hand_rests(1, 1, 1, 0) && !hand_rests(1, 1, 0, 1));

    panel[0].on = 4; panel[0].round = 1 + ROUND_READY; hand.on = 1; hand.x = 700; hand.y = 330; hand.much = 1; hand.went = 1;
    pad(0); NEED(!(pad(1) & 1) && downs == 1);           /* (as ever: A over a free slot asks for it) */
    pad(0); scene_at = ms; downs = 0;
    NEED(!(pad(1) & 1) && !(pad(1) & 1) && !downs);      /* (the scene: the game does not see it, nor is anything asked for) */
    hand.y = 40; pad(0); NEED(!(pad(1) & 1));            /* (nor the bar's buttons) */
    scene_at = 0; NEED(!(pad(1) & 1));                   /* (held on until after it: still not) */
    hand.y = 700; hand.went = 0; pad(0); NEED(pad(1) & 1);   /* (pressed anew: the game's) */
    pad(0); scene_at = ms; hand.on = 0; NEED(pad(1) & 1);    /* (a menu is open: it gets its buttons) */
    pad(0); hand.on = 1; hand.still = 1; NEED(pad(1) & 1);   /* (a question of the bar) */
    pad(0); hand.still = 0; hand.held = 1; hand.back = 0;
    pad(0); NEED(hand.back);                             /* (the chip in it is put back, with the game's own A) */
    int put = 0; for (int k = 0; k < 20; k++) put |= (int)pad(0) & 1;
    NEED(put && !downs);
    puts("ok"); return 0;
}
"""
        self.assertEqual(self.build_and_run(code, "hand"), "ok")
        chip = between(SOURCE, "static void chip_hook(Cpu *c) {", "\n}\n")
        self.assertIn("hand_rests(scene_at != 0, hand.on, hand.still, held) ? -step : step", chip)
        self.assertIn("kernel_read64(pane + 0x38, &pane) && pane) hand_look(pane, hand.much);", chip)

    def build_and_run(self, code, name):
        with tempfile.TemporaryDirectory() as folder:
            source, exe = Path(folder) / (name + ".c"), Path(folder) / (name + ".exe")
            source.write_text("#pragma clang diagnostic ignored \"-Wunused-function\"\n#include \"%s\"\n" % (ROOT / "runtime/gpu_arena_times.h").as_posix() + code, encoding="utf-8")
            built = subprocess.run(self.command(str(exe), str(source)), capture_output=True, text=True)
            self.assertEqual(built.returncode, 0, built.stdout + built.stderr)
            done = subprocess.run([str(exe)], capture_output=True, text=True)
            self.assertEqual(done.returncode, 0, done.stdout)
            return done.stdout.strip()

    def test_a_chips_size_is_a_part_of_the_games_own(self):
        """The game's own size of a chip is 0.8: a winner grows from there, a loser gets fainter, and after it all is as the game had it."""
        look = between(SOURCE, "static void chip_look(", "\n}\n")
        code = r"""#include <stdio.h>
#include <stdint.h>
#include <string.h>
typedef uint8_t u8; typedef uint32_t u32; typedef uint64_t u64;
static u8 m[0x80]; static float ldf(u64 a) { float f; memcpy(&f, m + a - 0x1000, 4); return f; } static void stf(u64 a, float f) { memcpy(m + a - 0x1000, &f, 4); }
static u32 ld8(u64 a) { return m[a - 0x1000]; } static void st8(u64 a, u32 v) { m[a - 0x1000] = (u8)v; }
LOOK
#define IS(x, a) do { if (ldf(0x1048) != (float)(x) || ldf(0x104c) != (float)(x) || ld8(0x1059) != (a)) { printf("line %d: %f %u\n", __LINE__, ldf(0x1048), ld8(0x1059)); return 1; } } while (0)
int main(void) {
    float own = 0.8f; stf(0x1048, own); stf(0x104c, own); st8(0x1059, 255);
    chip_look(0, 0x1000, 1, 1); IS(own, 255);
    for (int k = 0; k < 5; k++) chip_look(0, 0x1000, 1.12f, 1);
    IS(own * 1.12f, 255);   /* (once, not again and again) */
    chip_look(0, 0x1000, 1.05f, 1); IS(own * 1.05f, 255);
    chip_look(0, 0x1000, 1, 1); IS(own, 255);
    chip_look(0, 0x1000, 1, 0.62f); IS(own, 158);
    chip_look(0, 0x1000, 1, 1); IS(own, 255);
    chip_look(0, 0x1000, 1.1f, 0.62f); stf(0x1048, 1); stf(0x104c, 1); chip_look(0, 0x1000, 1.1f, 0.62f); IS(1, 255);   /* (the game sets another size) */
    chip_look(0, 0x1000, 1.1f, 1); IS(1.1f, 255); chip_look(0, 0x1000, 1, 1); IS(1, 255);
    chip_look(0, 0x1000, 1.1f, 1); st8(0x1059, 90); chip_look(0, 0x1000, 1.1f, 1); IS(1, 90); chip_look(0, 0x1000, 1.1f, 1); IS(1, 90);   /* (the game fades it: hands off) */
    puts("ok"); return 0;
}
""".replace("LOOK", "static void chip_look(" + look.split("static void chip_look(")[-1] + "\n}")
        with tempfile.TemporaryDirectory() as folder:
            source, exe = Path(folder) / "look.c", Path(folder) / "look.exe"
            source.write_text(code, encoding="utf-8")
            built = subprocess.run(self.command(str(exe), str(source)), capture_output=True, text=True)
            self.assertEqual(built.returncode, 0, built.stdout + built.stderr)
            self.assertEqual(subprocess.run([str(exe)], capture_output=True, text=True).stdout.strip(), "ok")

    def test_only_the_mat_changes(self):
        """What goes on in a section changes the big ring's mat and nothing around it: only that part goes to the graphics card again."""
        code = """#include <stdio.h>
#include <stdlib.h>
#include "%s"
int tex_decode_rgba8(int f, const void *s, int w, int h, uint8_t *d) { memset(d, 9, (size_t)w * h * 4); return 0; }
size_t tex_bl_size(int w, int h, int d, int a, int b) { return (size_t)w * h; }
void tex_bl_to_linear(void *d, const void *s, int w, int h, int e, int a, int b) { memcpy(d, s, (size_t)w * h); }
int main(void) {
    unsigned char *a = malloc(W * H * 4), *b = malloc(W * H * 4), one[4] = {0}, two[4] = {4, 2, 3, 6};
    ArenaReady off[4] = {{{0}}}, on[4] = {{{15, 7}, 15, 0}, {{0, 15}, 9, 8}, {{15, 15}, 15, 15}, {{3, 0}, 15, 1}}, same[4] = {{{0, 0}, 15, 0}, {{9, 3}, 0, 0}};
    unsigned count = 0, was;
    plate = calloc(W * H, 4); there = 1;
    for (int n = 2; n < 5; n++) {
        int inside = 0;
        if (!arena_room_paint(a, n, one, -1, NULL, 0) || !arena_room_paint(b, n, two, 1, on, n == 3 ? 15 : 0)) return 1;
        for (int y = 0; y < H; y++) for (int x = 0; x < W; x++) if (memcmp(a + (y * W + x) * 4, b + (y * W + x) * 4, 4)) {
            if (x < ARENA_MAT_X0 || x >= ARENA_MAT_X1 || y < ARENA_MAT_Y0 || y >= ARENA_MAT_Y1) return 2;
            inside++;
        }
        if (inside < 100000) return 3;
        arena_art_state(one, -1); arena_art_ready(off); arena_art_open(0);
        const unsigned char *p = arena_art_pixels(n, &count);   /* (at once: other rings) */
        if (!p || memcmp(p, a, W * H * 4)) return 4;
        was = count;
        if (arena_art_pixels(n, &count) != p || count != was) return 5;
        arena_art_ready(same);
        if (arena_art_pixels(n, &count) != p || count != was) return 8;   /* (nothing to see of it: not painted anew) */
        arena_art_state(two, 1); arena_art_ready(on); arena_art_open(n == 3 ? 15 : 0);
        for (int i = 0; i < 400 && count == was; i++) { p = arena_art_pixels(n, &count); if (!p) return 6; Sleep(5); }   /* (never without one meanwhile) */
        if (count != was + 1 || memcmp(p, b, W * H * 4)) return 7;
    }
    puts("ok");
    return 0;
}
""" % (ROOT / "runtime/gpu_arena_room.c").as_posix()
        with tempfile.TemporaryDirectory() as folder:
            (Path(folder) / "mat.c").write_text(code, encoding="utf-8")
            exe = Path(folder) / "mat.exe"
            built = subprocess.run(self.command(str(exe), str(Path(folder) / "mat.c")), capture_output=True, text=True)
            self.assertEqual(built.returncode, 0, built.stdout + built.stderr)
            done = subprocess.run([str(exe)], capture_output=True, text=True)
            self.assertEqual((done.returncode, done.stdout.strip()), (0, "ok"))

    def test_the_games_own_band_and_label(self):
        place = between(SOURCE, "static void panes_place(u64 chip) {", "\n}\n")
        self.assertIn("!on ? one[k].was :", place)       # (one ring, or the game's own picture: where the game has them)
        self.assertIn("!pane_is(one[k].at, NAME[k])) continue;", place)   # (never written to what is another pane by now)
        self.assertIn("one[k].at != had[k]", place)      # (where it was: read before it is moved)

    def test_the_background_of_several_rings(self):
        """The big ring's slots: every one found where it is and none touching another; with one ring the game's own picture stays."""
        header = (ROOT / "runtime/gpu_arena_board.h").read_text(encoding="utf-8")
        code = "#pragma clang diagnostic ignored \"-Wunused-function\"\n#include <stdio.h>\n#include <string.h>\n" + header.replace("#pragma once", "") + """
volatile int arena_art_shown;
int main(void) {
    for (int art = 0; art < 5; art++) for (unsigned n = 2; n < 5; n++) {
        float x[8], y[8];
        arena_art_shown = art;
        for (unsigned i = 0; i < 2 * n; i++) arena_slot_place(n, i >> 1, i & 1, &x[i], &y[i]);
        for (unsigned i = 0; i < 2 * n; i++) {
            if (arena_slot_at(n, x[i], y[i]) != (int)i + 1 || arena_slot_at(n, x[i] + 50, y[i]) != (int)i + 1 || arena_slot_at(n, x[i], y[i] - 50) != (int)i + 1) return 1;
            if (x[i] < ARENA_BOARD_X + 92 || x[i] > ARENA_BOARD_X + ARENA_BOARD_W - 92 || y[i] < 200 || y[i] > 600) return 2;
            for (unsigned k = 0; k < i; k++) if ((x[i] - x[k]) * (x[i] - x[k]) + (y[i] - y[k]) * (y[i] - y[k]) < 116 * 116) return 3;
        }
        if (n == 3 && art == 3 && x[0] + x[1] != 2 * ARENA_BIG_X) return 4;   /* (of three the first goes across) */
    }
    if (arena_band_y(1) != 657 || arena_band_y(2) != ARENA_BAND_Y) return 13;
    for (int i = 0; i < ARENA_PARTS; i++) {   /* (the picture's parts: in it, below the board, none over another) */
        int a[6], b[6];
        arena_part(i, a, a + 1, a + 2, a + 3, a + 4, a + 5);
        if (a[0] < 0 || a[1] < ARENA_BOARD_H || a[0] + a[2] > ARENA_BOARD_W || a[1] + a[3] > ARENA_PIC_H) return 10;
        for (int k = 0; k < i; k++) { arena_part(k, b, b + 1, b + 2, b + 3, b + 4, b + 5); if (a[0] < b[0] + b[2] && b[0] < a[0] + a[2] && a[1] < b[1] + b[3] && b[1] < a[1] + a[3]) return 11; if (i >= PART_READY && a[0] < b[0] + b[2] + 2 && b[0] < a[0] + a[2] + 2 && a[1] < b[1] + b[3] + 2 && b[1] < a[1] + a[3] + 2) return 12; }   /* (the later ones with a gap: at its edge a part shows a little of what is beside it) */
    }
    for (unsigned n = 1; n < 7; n++) for (unsigned i = 0; i < n; i++) {   /* (and who waits is on the screen, none over another) */
        float x, y, a, b;
        arena_wait_place(n, i, &x, &y);
        if (x < 1500 || x > 1840 || y < 260 || y > 540) return 8;   /* (right of the rings, below the arena's number, on the walkway or behind it) */
        for (unsigned k = 0; k < i; k++) { arena_wait_place(n, k, &a, &b); if ((x - a) * (x - a) + (y - b) * (y - b) < 120 * 120) return 9; }
    }
    if (arena_art_which(1920, 1080, 0xdd404a5c717a6cf3ull) != ARENA_ART_ROOM || arena_art_which(258, 760, 0xe0bc10b51b4b4a25ull) != ARENA_ART_POST) return 5;
    if (!arena_art_size(1920, 1080) || !arena_art_size(258, 760) || arena_art_size(1280, 720)) return 7;
    if (arena_art_which(1920, 1080, 1) || arena_art_which(258, 760, 0xdd404a5c717a6cf3ull) || arena_art_which(1280, 720, 0xdd404a5c717a6cf3ull)) return 6;
    puts("ok");
    return 0;
}
"""
        with tempfile.TemporaryDirectory() as folder:
            (Path(folder) / "art.c").write_text(code, encoding="utf-8")
            exe = Path(folder) / "art.exe"
            built = subprocess.run(self.command(str(exe), str(Path(folder) / "art.c")), capture_output=True, text=True)
            self.assertEqual(built.returncode, 0, built.stdout + built.stderr)
            done = subprocess.run([str(exe)], capture_output=True, text=True)
            self.assertEqual((done.returncode, done.stdout.strip()), (0, "ok"))
        rings = between(SOURCE, "int arena_art_rings(void) {", "\n}\n")
        self.assertIn("return rule_ready && spots && rings_on && on > 1 && on <= 4 && arena_board_ready() ? (int)on : 0;", rings)   # (one ring, or switched off: all of it the game's own)
        room = (ROOT / "runtime/gpu_arena_room.c").read_text(encoding="utf-8")
        for name in ("online_buddy_bg_00^u", "online_buddy_bg_01^u"):   # (made of the game's own picture, read where the player has it ...
            self.assertIn(name, room)
        self.assertNotIn("fopen", room)                                 # ... and not kept on the disk)
        self.assertEqual(list((ROOT / "media").glob("arena_rings*")), [])

    def test_the_game_gets_its_buttons(self):   # (1: A, 2: B, 100: ZL. A kept from it with the picker closed: no fighter confirmed, no fight)
        for moments, seen in (("001 000 002", "1 0 2"),                       # closed: all of them
                              ("00100 00101 001", "0 1 1"),                   # ... but ZL
                              ("01100 111 101 101 000 001", "0 0 0 0 0 1"),   # A in the open picker closes it; held on: hidden until let go
                              ("011 101 001 000 001", "0 0 0 0 1"),
                              ("113 103 002 000 002", "0 0 0 0 2")):
            self.assertEqual(self.run_it("pad", 256, *moments.split()), seen, moments)
        self.assertEqual(self.run_it("pad", 0, "00100"), "100")   # (no rings to pick: ZL is the game's, a shield in a fight)

    def test_a_newcomers_ring(self):
        for have, ring in (((0, 0), 0), ((1, 0), 0), ((2, 0), 0), ((2, 1), 1), ((1, 3), 0), ((2, 2), 0), ((3, 2), 1), ((0, 2), 1), ((2,), 0), ((5,), 0), ((2, 2, 1), 2), ((3, 2, 2, 3), 1), ((0, 0, 0), 0)):
            self.assertEqual(self.run_it("join", *have), str(ring), have)

    def test_only_the_host_gives_places(self):
        turn = between(SOURCE, "static void step_hook(Cpu *c) {", "\n}\n")
        self.assertIn("if (arena_is_host(s)) {", turn)
        self.assertEqual(SOURCE.count("arena_host_turn(c, s)"), 1)
        self.assertIn("now - ring_busy_at[o] < HOLD_MS", SOURCE)   # (another fight still on: no rematch ...
        self.assertIn("others && since < HOLD_MAX", SOURCE)        # ... for so long)
        line = between(SOURCE, "static void arena_line_read(u64 s, ArenaLine *l) {", "\n}\n")   # (nobody is moved out of a ring that gets ready)
        self.assertIn("now - ready_at[l->group[i]] < READY_MS", line)
        record = between(SOURCE, "static void record_hook(Cpu *c) {", "\n}\n")   # (a player's own record does not undo the host's word)
        self.assertIn("st8(at + 0x64, group); st32(at + 0x6c, ticket);", record)
        overlay = (ROOT / "runtime/gpu_overlay.c").read_text(encoding="utf-8")
        self.assertEqual(overlay.count("if (arena) arena_panel_draw("), 2)
        self.assertIn("return row_up || (rings_on && panel[", between(SOURCE, "int arena_panel_wanted(void) {", "\n"))   # (nothing with the switch off)

    def test_a_fights_messages(self):   # (places and records, 0xa3-0xbd, must go on reaching both groups)
        self.assertEqual(self.run_it(0, "types"), "be bf c0 c1 c2 c3 c4 cc")

    def test_the_rule_on_its_way(self):   # (in bytes the game leaves as they are: an old game's can be anything)
        for most in range(1, 5):
            self.assertEqual(self.run_it("mark", most), f"{most} 0")
        for most in (0, 5):
            self.assertEqual(self.run_it("mark", most).split()[0], "0", most)
        hook = between(SOURCE, "static void send_record_hook(Cpu *c) {", "\n}\n")
        self.assertLess(hook.index("0x79 + i"), hook.index("send_record_orig(c)"))

    def test_wins_and_wins_in_a_row(self):
        for fights, after in (("", "0/0 0/0 0/0 0/0"), ("ab ac ad", "3/3 0/0 0/0 0/0"), ("ab ac ad ba", "3/0 1/1 0/0 0/0"), ("ab ac ad ba ab", "4/1 1/0 0/0 0/0"),
                              ("ab - ac -", "2/2 0/0 0/0 0/0"), ("aa", "0/0 0/0 0/0 0/0"), ("ab " * 200, "127/63 0/0 0/0 0/0")):
            self.assertEqual(self.run_it("wins", *fights.split()), after, fights)
        turn = between(SOURCE, "static void arena_host_turn(Cpu *c, u64 s) {", "\n}\n")
        count = turn[turn.index("if (ring == 2 && turn[loser].lost_at"):turn.index("arena_won(")]
        for must in ("turn[loser].fought", "turn[other].fought", "!turn[other].lost_at"):   # (once a fight, and only when just one of them was named)
            self.assertIn(must, count)
        self.assertLess(turn.index("arena_won("), turn.index("turn[i].fought = 0"))
        self.assertLess(turn.index("no loser in ring"), turn.index("arena_won("))   # (that way names no loser: lost_at is 0 there)
        heard = between(SOURCE, "static void mark_heard(", "\n}\n")
        self.assertIn("if (id != ld64(s + S_LEADER) || arena_is_host(s)", heard)   # (the host's word alone)

    def test_the_panels_lists_hold_eight(self):   # (they were filled for 16 stations: the flame's number was gone)
        look = between(SOURCE, "static void panel_look(u64 s) {", "\n}\n")
        tally = look.index("ArenaTally t = shown_for(")
        self.assertEqual(look[look.rindex("for (", 0, tally):tally].split(")")[0], "for (u32 i = 0; i < 8; i++")

    def test_a_fighter_of_the_start_message_is_there(self):   # (its seat not marked as playing: the fight was cut short at once, in both games)
        mend = between(SOURCE, "static void seat_mend(", "\n}\n")
        self.assertIn("arena_other(s, station) || !(ld32(s + S_MASKS) >> station & 1)", mend)   # (the own ring's fighters alone)
        self.assertLess(mend.index("ld8(is + 0x18)) return;"), mend.index("st8(at + 0x18, 1);"))   # (a right seat stays as it is)
        self.assertIn("if (lr == ARENA_STEP_SEAT && s && l == s + S_LIST && ld8(s + S_MATCH_ON)) seat_mend(", between(SOURCE, "static void seat_hook(Cpu *c) {", "\n}\n"))

    def test_an_old_game_in_the_arena_means_one_ring(self):   # (maximum, what the other says, ms here): what it is, the rings
        for given, after in (((4, 0, 1000), "1 4"), ((4, 4, 1000), "0 4"), ((4, 4, 90000), "0 4"), ((4, 0, 6000), "2 1"), ((4, 1, 90000), "2 1"), ((2, 0, 90000), "2 1")):
            self.assertEqual(self.run_it("mate", *given), after, given)
        self.assertIn("return ld8(s + S_RING) != 2 ? 1 :", SOURCE)   # (one-on-one only)

    def test_a_full_arena_swaps(self):   # eight players fill every spot of the screen: a swap must still come out right on each game
        for before, after in (("00112233", "01031223"), ("00112233", "10321032"), ("01230123", "00112233"), ("0011223", "0101223"), ("001122", "010212")):
            for viewer in range(len(before)):
                passes = int(self.run_it("full", before, after, before[viewer], after[viewer]))
                self.assertTrue(1 <= passes <= 12, (before, after, viewer, passes))

    def test_a_decided_fight_keeps_its_result(self):   # (one first and one second; else the game's own word stands)
        for places, two in (("--01----", 1), ("10------", 1), ("00------", 0), ("--------", 0), ("0-------", 0), ("012-----", 0), ("11------", 0)):
            self.assertEqual(self.run_it("two", places), str(two), places)
        hook = between(SOURCE, "static void screen_up_hook(Cpu *c) {", "\n}\n")
        self.assertIn("if (!two || !decided || !rings_on ||", hook)

    def test_a_lost_word_before_a_sudden_death_is_said_again(self):   # (both games stood for 30 s, no result)
        for given, due in (((4, 1, 1000, 1000), 1), ((4, 1, 999, 999), 0), ((4, 1, 5000, 400), 0), ((4, 2, 5000, 5000), 0), ((4, 3, 5000, 5000), 0), ((1, 1, 5000, 5000), 0)):
            self.assertEqual(self.run_it("due", *given), str(due), given)
        for own, theirs, what in ((0, 1, 0), (1, 1, 0), (2, 1, 1), (3, 1, 2), (0, 2, 0), (1, 2, 0), (2, 2, 0)):   # (0 the game takes it, 1 answered, 2 left out)
            self.assertEqual(self.run_it("again", own, theirs), str(what), (own, theirs))
        hook = between(SOURCE, "static void message_hook(Cpu *c) {", "\n}\n")
        self.assertLess(hook.index('dropped(c, "session")'), hook.index("wait_repeat(c, s, from)"))   # (the own ring's alone)
        self.assertIn("arena_other(s, k)", between(SOURCE, "static void wait_tell(", "\n}\n"))

    def test_the_other_fighter(self):   # (taking part, in the ring, this station)
        for taking, ring, own, foe in ((0x3, 0x3, 0, 1), (0x3, 0x3, 1, 0), (0x90, 0x90, 7, 4), (0x7, 0x3, 0, 255), (0x7, 0x3, 2, 255), (0x3, 0x3, 2, 255), (0x1, 0x1, 0, 255), (0x7, 0x7, 0, 255), (0, 0, 0, 255)):
            self.assertEqual(self.run_it("foe", taking, ring, own), str(foe), (taking, ring, own))
        for players in range(4, 9):   # (both fighters of every pair name each other, from the same start)
            for a in range(players):
                for b in range(players):
                    if a != b:
                        self.assertEqual(self.run_it("foe", 1 << a | 1 << b, 1 << a | 1 << b, a), str(b))

    def test_two_pairs_with_the_same_fighters_are_kept_apart(self):
        ids = [101, 102, 103, 104, 0x1122334455667788, 0x1122334455667789, 7, 1 << 63]
        salts = {}
        for a in ids:
            for b in ids:
                if a < b:
                    self.assertEqual(self.run_it("salt", a, b), self.run_it("salt", b, a))
                    salts[a, b] = self.run_it("salt", a, b)
        self.assertEqual(len(set(salts.values())), len(salts))
        core = (ROOT / "runtime/hle_rb_core.c").read_text(encoding="utf-8")
        self.assertIn("key ^= ring.salt", core)
        self.assertLess(core.index("in_ring && ring.ip"), core.index("online_up.n = peers;"))   # (nobody else's messages count)

    def test_the_other_fighters_address(self):   # (what game 1 has for each other game, and that one for game 1; 0: the game's own netcode)
        for players in range(4, 9):
            self.assertEqual(self.run_it("who", players, "-", 0).split(), [f"{b}1" for b in range(2, players + 1)])
        self.assertEqual(self.run_it("who", 4, "12", 0).split(), ["00", "31", "41"])   # (one way only: neither counts)
        self.assertEqual(self.run_it("who", 4, "21", 0).split(), ["00", "31", "41"])
        self.assertEqual(self.run_it("who", 4, "-", 15001).split(), ["00", "00", "00"])   # (nothing heard for long)

    def test_a_maximum_of_one_is_the_games_own_arena(self):
        self.assertIn("static u32 rule_pick = 1;", SOURCE)
        install = between(SOURCE, "void arena_groups_install(void) {", "\n}\n")
        self.assertIn('if (done || (e && !strcmp(e, "0"))) return;', install)
        self.assertEqual(install.count("arena_hook("), 3)   # (the step, a record in, a record out)
        self.assertIn("if (log_only) all &= rings_on = rings_install();", install)
        self.assertIn("if (max > 1 && !rings_install())", between(SOURCE, "static void rule_step(", "\n}\n"))
        self.assertEqual(SOURCE.count("rings_install()"), 2)
        self.assertIn("return rings_on && s && ", between(SOURCE, "static u64 arena_session(u64 list) {", "\n}\n"))   # (nothing after a maximum above one, either)
        self.assertNotIn("HLE_WRAP(", SOURCE)
        self.assertEqual(SOURCE.count("rt_hook_function("), 1)

    def test_the_start_message_leaves_the_seats_sent_before_it(self):   # (the host's old seats over them: two fighters on one seat, a stop in round 2)
        hook = between(SOURCE, "static void message_hook(Cpu *c) {", "\n}\n")
        self.assertIn("arena_within(c, message_orig, 0);", hook)
        self.assertNotIn("arena_copy_block", hook)
        self.assertIn("if (copy && !ld8(s + S_MATCH_ON)) arena_copy_block(", SOURCE)
        for sender in ("ready_hook", "ready_msg_hook", "start_hook"):   # (the starter takes the host's before it sends)
            self.assertRegex(SOURCE, rf"static void {sender}\(Cpu \*c\) {{ arena_within\(c, \w+_orig, 1\); }}")

    def test_a_message_before_the_next_arena_is_known(self):   # (one left an arena with rings and joined again: read through no session, a stop)
        body = SOURCE.split("static void message_hook(Cpu *c) {")[1].split("\n}")[0]
        self.assertIn("if (!s || !arena_fight_message(type))", body)
        for line in body.split("return;")[0].splitlines():
            if "s + S_" in line:
                self.assertIn("if (s && ", line)

    def test_only_arenas(self):
        session = between(SOURCE, "static u64 arena_session(u64 list) {", "\n}\n")
        self.assertIn("ld32(s + S_KIND) - 7u < 2u", session)
        for hook in ("line_hook", "register_hook", "in_ring_hook"):
            self.assertIn("arena_session(", between(SOURCE, f"static void {hook}(Cpu *c) {{", "\n}\n"))


if __name__ == "__main__":
    unittest.main()
