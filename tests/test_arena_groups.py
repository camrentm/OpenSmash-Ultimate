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

HARNESS = r'''
#include <math.h>
#include <stdint.h>
#include <stdio.h>
#include <stdlib.h>
#include <string.h>
typedef uint64_t u64; typedef uint32_t u32; typedef uint8_t u8; typedef int32_t i32;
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
static u8 watch = 1;
static void blank(ArenaLine *l) { memset(l, 0, sizeof *l); memset(l->group, 0xff, sizeof l->group); memset(l->beaten_by, 0xff, sizeof l->beaten_by); l->ring = 2; l->watch = watch; }
static int comes(ArenaLine *l, u8 *kept, u32 rings, u32 i) { int got = arena_ask(l, kept, 2, rings, i, ASK_COME); arena_enter(l, kept, 2, rings, i); return got; }
static void busy(ArenaLine *l, u32 g, int is) { for (u32 k = 0; k < STATIONS; k++) if (l->in[k] && l->group[k] == g && (l->watch || arena_holds(l, k))) l->busy[k] = (u8)is; }
static void begins(ArenaLine *l, u32 g) { for (u32 k = 0; k < STATIONS; k++) if (arena_holds(l, k) && l->group[k] == g) l->last[k] = 0; }
static void spots_right(const ArenaLine *at, const u8 *kept, u32 rings, int now, int players) {
    ArenaLine l = *at;
    for (u32 g = 0; g < RINGS; g++) MUST(arena_used(&l, kept, g) <= (g < rings ? 2u : 0u));
    for (u32 i = 0; i < STATIONS; i++) {
        if (!l.in[i]) continue;
        u32 spot = arena_spot_of(&l, i), is = arena_is(&l, i);
        MUST(l.group[i] < rings && l.ticket[i] >= 0);
        MUST((spot != NO_GROUP) + (is == LOOKS || is == NEXT) == 1);   /* (one place each: a spot, or with the spectators) */
        MUST((arena_rank(&l, i) < 2) == arena_holds(&l, i));           /* (the game's own ring: those who hold its spots, nobody else) */
        if (!l.busy[i]) {
            MUST(is != NEXT || arena_spot_for(&l, kept, 2, rings) == NO_GROUP);                        /* (no free spot while somebody wants it) */
            MUST(spot == NO_GROUP || arena_holds(&l, i) || arena_used(&l, kept, spot) < 2);            /* (an opponent is there: back at once) */
        }
        MUST(is != LOOKS || !l.since[i]);   /* (who only looks on is matched with nobody) */
        for (u32 k = 0; k < i; k++) if (l.in[k]) MUST(l.ticket[i] != l.ticket[k]);   /* (the game would send one of the two to the end) */
    }
}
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
            if (k != loser && k != next) MUST(arena_spot_of(&before, k) == arena_spot_of(&l, k) || arena_next(&before, k) || l.last[k]);   /* (nobody else is moved, but for a new opponent) */
            if (arena_is(&before, k) == LOOKS) MUST(arena_is(&l, k) == LOOKS);
        }
        if (loser != NO_GROUP && next == NO_GROUP) MUST(arena_spot_of(&l, loser) != NO_GROUP);   /* (nobody waits: a spot all the same) */
        if (next != NO_GROUP) {
            u32 there = arena_spot_of(&still, next);
            trades++;
            MUST(arena_holds(&l, next) && l.group[next] == lost_in);
            MUST(there == NO_GROUP ? arena_next(&l, loser) : arena_spot_of(&l, loser) == there);
        }
        arena_settle(&l, kept, 2, rings, NO_GROUP);   /* (the host's next step) */
        u32 same = 0, on_ = 0;
        for (u32 k = 0; k < RINGS; k++) { same += arena_just_fought(&l, k) == 2; on_ |= arena_group_busy(&l, k) || l.locked[k]; } MUST(on_ || same < 2);   /* (nobody fights: never two such rings) */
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
/* Rounds: every full ring fights, they end in any order, nobody starts before all are back. Who met whom, the times two met
 * again at once, and the fewest and most different opponents anybody had in the first (players - 1) rounds. */
static int spots_mix(int players, u32 rings, int rounds, unsigned from) {
    ArenaLine l; u8 kept[STATIONS] = {0}; u32 again = 0, was[STATIONS] = {0}, seen[STATIONS] = {0}, least = 99;
    seed = from; blank(&l);
    for (int i = 0; i < players; i++) { comes(&l, kept, rings, (u32)i); arena_settle(&l, kept, 2, rings, NO_GROUP); }
    for (int r = 0; r < rounds; r++) {
        u32 left_ = 0;
        for (u32 g = 0; g < rings; g++) {
            if (arena_holders(&l, g) < 2) continue;
            u32 a = arena_nth(&l, g, 0), b = arena_nth(&l, g, 1);
            busy(&l, g, 1); begins(&l, g); left_ |= 1u << g;
            again += was[a] == b + 1 && was[b] == a + 1; was[a] = b + 1; was[b] = a + 1;
            if (r < players - 1) { seen[a] |= 1u << b; seen[b] |= 1u << a; }
            if (r < 6) printf("%%c%%c ", 'a' + (int)(a < b ? a : b), 'a' + (int)(a < b ? b : a));
        }
        while (left_) {
            u32 g = (u32)chance((int)rings);
            if (!(left_ >> g & 1)) continue;
            left_ &= ~(1u << g); busy(&l, g, 0);
            arena_settle(&l, kept, 2, rings, arena_nth(&l, g, (u32)chance(2)));
            spots_right(&l, kept, rings, r, players);
        }
        arena_settle(&l, kept, 2, rings, NO_GROUP);
        if (r < 6) printf("/ ");
    }
    for (int i = 0; i < players; i++) { u32 n = (u32)__builtin_popcount(seen[i]); if (n < least) least = n; }
    printf("| %%u %%u\n", again, least);
    return 0;
}
/* what happens, a word each, and who is where after it: a letter is a player; a ring's spots, (x>2): x's, who watches ring 2;
 * then the spectators, each with the ring watched, + plays next */
static int spots_tell(u32 rings, int n, char **w) {
    ArenaLine l; u8 kept[STATIONS] = {0};
    blank(&l);
    for (int k = 0; k < n; k++) {
        static const char *const SAY[] = {"?", "yes", "taken", "busy", "none", "paired"};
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
        if (ask) {
            int got = arena_ask(&l, kept, 2, rings, i, ask);
            printf("%%s ", SAY[got]);
            if (got == SPOT_YOURS && !l.in[i] && w[k][strlen(w[k]) - 1] != 'x') arena_enter(&l, kept, 2, rings, i);   /* (x: it does not join yet) */
        }
        arena_settle(&l, kept, 2, rings, loser);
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
int main(int argc, char **argv) {
    if (argv[1][0] == '-') { watch = 0; argv[1]++; }   /* (-tell: no spectators) */
    if (!strcmp(argv[1], "spots")) return spots_play(atoi(argv[2]), (u32)atoi(argv[3]), atoi(argv[4]), (unsigned)atoi(argv[5]));
    if (!strcmp(argv[1], "wait")) return spots_wait(atoi(argv[2]), (u32)atoi(argv[3]), atoi(argv[4]), (unsigned)atoi(argv[5]));
    if (!strcmp(argv[1], "mix")) return spots_mix(atoi(argv[2]), (u32)atoi(argv[3]), atoi(argv[4]), (unsigned)atoi(argv[5]));
    if (!strcmp(argv[1], "tell")) return spots_tell((u32)atoi(argv[2]), argc - 3, argv + 3);
    if (!strcmp(argv[1], "play")) return play(atoi(argv[2]), (u32)atoi(argv[3]), atoi(argv[4]), atoi(argv[5]), (unsigned)atoi(argv[6]));
    if (!strcmp(argv[1], "one")) return one(argc - 4, argv + 2, argv[argc - 2], atoi(argv[argc - 1]));
    if (!strcmp(argv[1], "mark")) {   /* a maximum as it goes out and comes in; every wrong byte is seen */
        u8 m[RULE_BYTES]; u32 max = (u32)atoi(argv[2]), wrong = 0;
        ArenaMark a = { max, 7, 3 }, b;
        a.one = 1; arena_mark(m, a); if (max >= 1 && max <= RINGS && (arena_mark_read(m, &b) != max || !b.one || b.tally)) { puts("LOST: one ring"); return 0; }
        a.one = 0; arena_mark(m, a); arena_mark_read(m, &b); if (b.one) { puts("one ring from nowhere"); return 0; }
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
    if (!strcmp(argv[1], "glide")) {   /* from x y, to x y: where the chip is every 50 ms, three of the game's frames */
        for (u64 ms = 0; ms <= GLIDE_MS + 50; ms += 50) { float x, y; arena_glide((float)atof(argv[2]), (float)atof(argv[3]), (float)atof(argv[4]), (float)atof(argv[5]), ms, &x, &y); printf("%%.2f,%%.2f ", x, y); }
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
    (2, "ac bc cc dc ec", "| ab cd | e>1"),
    (2, "ac bc cc dc ec en fc a* a!", "yes | be cd | a>1+ f>2"),
    (2, "ac bc cc dc ec en a* c* a! c!", "yes | be da | c>2+"),
    (2, "ac bc cc dc ec fc en fn a* c* a! d!", "yes yes | be cf | a>1+ d>2+"),
    (2, "ac bc cc dc ec en en a* a!", "yes yes | ab cd | e>1"),
    (2, "ac bc cc dc ec ew2 en c* c!", "yes yes | ab de | c>2+"),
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
    (1, "ac bc cc dc a* a!", "| bc | a>1+ d>1+"),
    (1, "ac bc cc dc a* b! c* a!", "| cd | a>1+ b>1+"),
    (2, "ac bc a* a!", "| ab - |"),
    (2, "ac bc cc a* a=", "| bc a |"),
    (2, "ac bc cc a* b! a* a=", "| cb a |"),
    (4, "ac b1 c1", "yes taken | ab - - - |"),
    (4, "a1x b1 c1", "yes yes taken | b - - - |"),
    (4, "ac b1 c2 c1", "yes yes taken | ab c - - |"),
    (2, "ac bc a* a2 cc", "busy | ab c |"),
    (2, "ac bc cc dc ec en a-", "yes | be cd |"),
    (2, "ac bc cc dc ec en ew1 a* c-", "yes yes | ab d | e>1+"),
    (2, "ac bc cc dc ec en ew1 a* c- a!", "yes yes | ab de |"),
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
            command = lambda out, src: [found, "-Wall", "-Werror", "-o", out, src]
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
        source.write_text(HARNESS % rule, encoding="utf-8")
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
                (2, "ac bc cc dc ec fc a* c* a! c!", "| be df | a>1+ c>2+"),
                (2, "ac bc cc dc ec a* c* c! a!", "| bc de | a>1+"),
                (2, "ac bc cc cw1 a* a!", "none | bc a |"),
                (2, "ac bc cc as", "none | ab c |"),
                (2, "ac bc a* a!", "| ab - |"),
                (2, "ac bc cc dc ec c-", "| ab de |"),
                (2, "ac bc cc dc a* c* a!", "| ab cd |"),            # (the other fight is on)
                (2, "ac bc cc dc a* c* a! c!", "| ac db |"),         # (both are over: new opponents)
                (2, "ac bc cc dc a* c* a! a* c!", "| ab cd |"),      # (they play again: nobody is moved)
                (2, "ac bc cc dc a* c* a! a* c! a!", "| ac db |"),   # (until all are back)
                (3, "ac bc cc dc ec fc a* c* e* a! c!", "| ab cd ef |"),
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

    def test_new_opponents_every_round(self):
        for players in range(3, 9):
            for rings in range(1, 5):
                for seed in range(6):
                    said = self.run_it("-mix", players, rings, 60, seed)
                    again, least = map(int, said.split("|")[1].split())
                    self.assertEqual(again, 0, (players, rings, seed, said))   # (never the same two twice running)
                    if players == 4 and rings > 1:
                        self.assertEqual(least, 3, said)   # (all the others in three rounds)
                        pairs = [set(r.split()) for r in said.split("|")[0].split("/")[:6]]
                        self.assertEqual(pairs[:3], pairs[3:], said)   # (and then the same pattern again)
                    if players % 2 == 0 and rings >= players // 2:
                        self.assertGreaterEqual(least, players // 2, said)
        self.assertIn("last_foe[i] = 0; turn[i].fought = 1;", SOURCE)   # (a fight that is on is not one that is over)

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
        self.assertIn("if (now_ms() - over_at > 600 && (!hand.on || hand.still", between(SOURCE, "static int slots_draw(", "\n}\n"))   # (nothing over a menu or a question; a fight's results have no hand)
        self.assertIn("set_down.until = 0;", between(SOURCE, "static void spots_step(", "\n}\n"))   # (the host says no: the chip goes back)
        chip = between(SOURCE, "static void chip_hook(Cpu *c) {", "\n}\n")
        self.assertIn("if (i == chip_self) {", chip)   # (only the own chip is ever in this hand)
        self.assertIn("else if (moved >> i & 1) { stf(chip + 0x160, 0); stf(chip + 0x164, 0);", chip)   # (the normal arena: where the game has it)

    def test_a_chips_way_to_its_new_slot(self):   # (it jumped there, or was there all at once)
        way = lambda *a: [tuple(map(float, p.split(","))) for p in self.run_it("glide", *map(str, a)).split()]
        go = way(-300, 100, 400, 200)
        self.assertEqual((go[-1], go[-2]), ((400, 200), (400, 200)))
        x, game = -300, []
        for frame in range(19):   # (the game's own: 3/10 of what is left, every frame)
            x += (400 - x) * 0.3
            if frame % 3 == 0: game.append(x)
        for (at, y), own in zip(go[:-2], game):
            self.assertAlmostEqual(at, own, delta=1)
            self.assertAlmostEqual((y - 100) / 100, (at + 300) / 700, delta=0.02)   # (straight)
        self.assertLess(400 - go[3][0], 0.05 * 700)   # (as good as there in 150 ms)
        self.assertLess(400 - game[-1], 1)   # (no jump at the end)
        self.assertEqual(set(way(50, 60, 50, 60)), {(50, 60)})

    def test_back_from_a_fight_everybody_is_there(self):   # (only the own ring's two were shown, then the others came one by one)
        back = between(SOURCE, "static void panel_return(", "\n}\n")
        self.assertIn("kept_id[i] != ld64(s + S_LIST + i * STATION + 8)", back)   # (who left meanwhile is not shown)
        self.assertLess(back.index("before = *p;"), back.index("h.over = 1;"))
        self.assertIn("sat[i] = (u8)(1 + g * 2 + k);", back)
        look = between(SOURCE, "static void panel_look(u64 s) {", "\n}\n")
        self.assertLess(look.index("panel_return(s, &p, sat);"), look.index("chips_place(&p, self);"))
        chip = between(SOURCE, "static void chip_way(", "\n}\n")
        self.assertIn("now - way_changed >= 120", chip)   # (all start together)

    def test_the_slots_places(self):
        header = (ROOT / "runtime/gpu_arena_board.h").read_text(encoding="utf-8")
        near = int(re.search(r"ARENA_SLOT_NEAR (\d+)", header)[1])
        half, across, down = (float(re.search(what, header)[1]) for what in (r"seat \? (\d+)\.f", r"([\d.]+)f \* \(float\)\(ring & 1\)", r"([\d.]+)f \* \(float\)\(ring >> 1\)"))
        gap = min(2 * half, across - 2 * half, down)
        self.assertGreater(gap, 110)   # (two chips side by side do not touch: a chip is 110 across)
        self.assertGreater(2 * near, 110)   # (all of a slot counts)

    def test_the_background_of_several_rings(self):
        """The painted rings: every slot on its own ring and none touching another; our picture only with two to four rings."""
        header = (ROOT / "runtime/gpu_arena_board.h").read_text(encoding="utf-8")
        code = "#include <stdio.h>\n#include <string.h>\n" + header.replace("#pragma once", "") + """
volatile int arena_art_shown;
int main(void) {
    for (int art = 0; art < 5; art++) for (unsigned n = 2; n < 5; n++) {
        float x[8], y[8];
        arena_art_shown = art;
        for (unsigned i = 0; i < 2 * n; i++) arena_slot_place(n, i >> 1, i & 1, &x[i], &y[i]);
        for (unsigned i = 0; i < 2 * n; i++) {
            if (arena_slot_at(n, x[i], y[i]) != (int)i + 1 || arena_slot_at(n, x[i] + 50, y[i]) != (int)i + 1 || arena_slot_at(n, x[i], y[i] - 50) != (int)i + 1) return 1;
            if (x[i] < ARENA_BOARD_X + 92 || x[i] > ARENA_BOARD_X + ARENA_BOARD_W - 92 || y[i] < 230 || y[i] > 560) return 2;   /* (its frame is in the layer, and above the Smash! band) */
            for (unsigned k = 0; k < i; k++) if ((x[i] - x[k]) * (x[i] - x[k]) + (y[i] - y[k]) * (y[i] - y[k]) < 116 * 116) return 3;
        }
        if (n == 3 && art == 3 && x[4] + x[5] != 1770) return 4;   /* (a third ring stands in the middle) */
    }
    for (unsigned n = 1; n < 7; n++) for (unsigned i = 0; i < n; i++) {   /* (and who waits is on the screen, none over another) */
        float x, y, a, b;
        arena_wait_place(n, i, &x, &y);
        if (x < 1430 || x > 1850 || y < 400 || y > 600) return 8;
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
        self.assertIn("if (!rings_on || !spots) return 0;", rings)   # (switched off: the game's own picture)
        self.assertIn("return on > 1 && on <= 4 && arena_board_ready() ? (int)on : 0;", rings)   # (one ring: the same)
        for n in (2, 3, 4):   # (a JPEG of the size the game's has: its frame header)
            data = (ROOT / f"media/arena_rings{n}.jpg").read_bytes()
            at = next(m.start() for m in re.finditer(rb"\xff[\xc0\xc2]\x00\x11\x08", data))
            self.assertEqual((int.from_bytes(data[at + 5:at + 7], "big"), int.from_bytes(data[at + 7:at + 9], "big")), (1080, 1920))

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
