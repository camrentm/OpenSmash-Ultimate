/* Several fights at once in one Battle Arena: the arena's rule "Max fights at once", 1 to 4, set by its maker on the Create
 * Arena screen ("the rule on the screen" below). 1, as it starts, is the game's own arena: nothing of the rings is hooked
 * before an arena has more. SSBU_ARENA_GROUPS=1..4 sets the rule beforehand (tests); 0: no such rule at all.
 *
 * The game (13.0.5, read off the binary; session kinds 7 and 8 are the arenas) keeps a group number for each of the
 * session's 16 stations: S + 0xa010 is the station list L, station i is L + 0x78 * i: + 8 its id, + 0x60 present,
 * + 0x64 its group (0xff: none), + 0x6c its ticket in the line, + 0x70 its state. In an arena it is always 0:
 *   main+0x16f75f0 (L, station, request): the host gives a station its place: the group asked for (request + 1;
 *                  0xff: the asker's own), the group's highest ticket + 1. The answer goes to that station, which
 *                  keeps it in its own record, and each station's record goes to all the others. So the host decides
 *                  and the game itself carries it;
 *   main+0x16eade0 (L, group, out): the tickets of a group, sorted: the line. For an arena it takes group 0 whatever
 *                  it was asked for;
 *   main+0x168eb40 (S, group, seat) -> 1: that seat is in the ring: its ticket is among the first <ring size>
 *                  (S + 0x26071) of its station's group.
 * In an arena with more than one ring:
 *   - the host alone gives rings and tickets (arena_join, arena_rotate: "the rule" below) and its records carry them;
 *     every game keeps the rings it heard in arena_ring, which stands still for the own fight while that is on;
 *   - the line is the asked group's own. Without this the split would mean nothing: a station of group 1 would be in
 *     no line and no ring.
 *   - each group starts its own fights (below, "a start for one group"). The results, the turns after a fight and the
 *     arena's screen are the game's own and know of one ring.
 * All games of an arena go by the host's number ("the rule on its way" below).
 * SSBU_ARENA_GROUPS=log: the lines about each station only, the game's own groups (for comparing).
 * Log: "[arena] station i: group g, ticket t, in the ring yes/no", when one of them changes. */
#define _CRT_SECURE_NO_WARNINGS
#include "gpu_arena_board.h"
#include <stdio.h>
#include <stdlib.h>
#include <string.h>

#include "host.h"

#define ARENA_LINE      0x71016eade0ull   /* (L, group, out vector): a group's tickets, sorted */
#define ARENA_REGISTER  0x71016f75f0ull   /* (L, station, request): the host's place for a station */
#define ARENA_IN_RING   0x710168eb40ull   /* (S, group, seat) -> 1: in the ring */
#define ARENA_SEAT      0x71016f6a40ull   /* (L, group, seat) -> the seat's entry: + 0 its station */

#define ARENA_COUNT     0x71016f64b0ull   /* (L, group): how many of a group are ready to play */
#define ARENA_TAKES     0x710168f020ull   /* (S, station, w2) -> 1: the station takes part */
#define ARENA_SEND_ALL  0x7101685cb0ull   /* (S, type, data, bytes, self): to every station with a seat */
#define ARENA_SEND_ONE  0x7101685ac0ull   /* (S, station, type, data, bytes, w5) */
#define ARENA_READY     0x71016b9830ull   /* (S): the ring screen's Start */
#define ARENA_READY_MSG 0x71016a1df0ull   /* (S, with): the ready message, or the leader's start step set going */
#define ARENA_START     0x71016a20e0ull   /* the leader's start step: all ready -> settings, 0xc2 (masks), 0xc3 (go) */
#define ARENA_START_2   0x71016a3210ull   /* its follow-up */
#define ARENA_MESSAGE   0x7101698160ull   /* (S, station, type, message): the session's messages */
#define ARENA_FIGHT_MSG 0x71016cb360ull   /* (.., station, type, message): a fight's own messages */
#define ARENA_SCENE_MSG 0x710156a7a0ull   /* the same for the fight's scene */
#define ARENA_ROOM_MSG  0x7101893050ull   /* the same for the arena's screen */
#define ARENA_PICK      0x71016a15d0ull   /* (S, test) -> mask: the ring's seats that pass a test */
#define ARENA_SETTINGS  0x71016ebe80ull   /* (L) -> the leader's block: the match's settings */
#define ARENA_END       0x710169edd0ull   /* (S, w1): a match ends or is called off */
#define ARENA_NEXT_TOKEN 0x7101890660ull /* (the tokens, place, spot): the place's first token from that spot on, or 8 */
#define ARENA_PUT_TOKEN 0x7101c60ad0ull   /* (the tokens, station, place, spot, w4): puts a token down, whatever lies there */
#define ARENA_AWAITED   0x7101890340ull   /* (mask) -> the stations of it that are still here */
#define ARENA_TOKEN     0x71018907e0ull   /* (screen, station, place, slot): puts a player's token in the ring (1), in the line (2).. */
#define ARENA_CHANGED   0x7101895570ull   /* (the screen's callback, station): a station's record changed */
#define ARENA_WAITING   0x7101c50320ull   /* (room), each frame: the ring waits for its players, and for the button */
#define ARENA_CHIP      0x7101c75780ull   /* (a player's chip, the hand), each frame: it glides to its place, or is held */
#define ARENA_LEADER    0x71016e4b20ull   /* (L, group) -> the station that leads it: its block has the seats and rules */
#define ARENA_SEAT_COPY 0x71016ea530ull   /* (to, seat): a seat as a message carries it */
#define ARENA_STEP      0x7101686850ull   /* (session): its work of a frame */
#define ARENA_WHO       0x71016b6e40ull   /* (session) -> the stations that take part */
#define ARENA_STEP_WAITS 0x71016892d8ull  /* the step, back from ARENA_WHO: from here to its end it looks who has loaded */
#define SESSION_ROOT    0x71052c4c58ull

#define S_LEADER   0x9ff0u   /* the arena's host, as an id */
#define S_SELF     0x9ff8u
#define S_PRESENT  0xa000u
#define S_BLOCKS   0xa798u   /* a block for each station: its 8 seats of 0x1e0, then the rules */
#define BLOCK      0x1350u
#define SEAT       0x1e0u
#define S_MASKS    0x26074u  /* the match's: taking part, in the ring; + 0xc: the seats */
#define S_READY    0x26a34u
#define S_MATCH_ON 0x26a62u
#define S_LIST     0xa010u
#define S_KIND     0x269c0u
#define S_RING     0x26071u
#define STATIONS   16
#define STATION    0x78u
#define LIST_BYTES (8 + STATIONS * STATION)
#define NO_GROUP   0xffu

static GuestFn *line_orig, *register_orig, *in_ring_orig;
static int log_only;
static int split;   /* 1: rings of their own; 0: the log only */
#define RINGS 4u       /* at the most: eight players in an arena, two in a ring */
static u32 rule_pick = 1;    /* the rule as this player sets it, for the next arena made here */
static u32 arena_max = 1;    /* this arena's: its host's */
static int rings_on;         /* this arena has more than one: the hooks below do something */

/* ---- the rule and the line (tests/test_arena_groups.py runs these) ---- */
static u8 arena_ring[STATIONS] = { NO_GROUP, NO_GROUP, NO_GROUP, NO_GROUP, NO_GROUP, NO_GROUP, NO_GROUP, NO_GROUP,
                                   NO_GROUP, NO_GROUP, NO_GROUP, NO_GROUP, NO_GROUP, NO_GROUP, NO_GROUP, NO_GROUP };
/* (those in no line count as the first ring's onlookers, as in the game's own one-ring arena) */
static u32 arena_group_of(u32 station) { return station < STATIONS && arena_ring[station] != NO_GROUP ? arena_ring[station] : 0; }

/* Who starts a group's fights: the arena's host for its own group, else the group's lowest station that is here. */
static u32 arena_leader_of(u32 group, u32 host, u32 present) {
    if (host < STATIONS && arena_group_of(host) == group) return host;
    for (u32 i = 0; i < STATIONS; i++) if (present >> i & 1 && arena_ring[i] == group) return i;
    return NO_GROUP;
}

/* Who stands where, as the host sees it. The first <ring size> tickets of a group are its ring, the rest its line. */
typedef struct ArenaLine {
    u8 in[STATIONS], busy[STATIONS], beaten_by[STATIONS], group[STATIONS];
    i32 ticket[STATIONS];
    u32 left[STATIONS][RINGS], turn;   /* when each last lost in each ring, counted in fights (0 never) */
    u32 ring, since[STATIONS], fights[STATIONS], clock;   /* (spots; ring 0: none of that) players a ring; since when each waits; fights in a row */
    u32 met[STATIONS][STATIONS], mets;   /* when each two last fought, counted in fights (0 never) */
    u8 last[STATIONS];   /* station + 1 of whom each just fought, until it fights again or chooses a spot by hand (0 nobody) */
    u8 locked[RINGS];   /* getting ready: nobody in or out, not even to look on */
    u8 watch;           /* spectators are on (SSBU_ARENA_WATCH=1); else who has no spot only waits, and is in no ring's fight */
} ArenaLine;
#define LINE_FIRST 100   /* (spots, below) from this ticket on: no fighter's place, whoever else is there */
static u32 arena_missing(const ArenaLine *l, u32 group) {   /* a ring's empty places, if somebody looks on behind them */
    u32 n = 0;
    for (u32 i = 0; i < STATIONS; i++) n += l->in[i] && l->group[i] == group && l->ticket[i] < LINE_FIRST;
    return n < l->ring ? l->ring - n : 0;
}

static u32 arena_size(const ArenaLine *l, u32 group) {
    u32 n = 0;
    for (u32 i = 0; i < STATIONS; i++) n += l->in[i] && l->group[i] == group;
    return n;
}
static u32 arena_rank(const ArenaLine *l, u32 station) {
    u32 n = 0;
    for (u32 i = 0; i < STATIONS; i++)
        n += l->in[i] && l->group[i] == l->group[station] && (l->ticket[i] < l->ticket[station] || (l->ticket[i] == l->ticket[station] && i < station));
    return l->ticket[station] >= LINE_FIRST ? n + arena_missing(l, l->group[station]) : n;
}
static u32 arena_nth(const ArenaLine *l, u32 group, u32 rank) {
    for (u32 i = 0; i < STATIONS; i++) if (l->in[i] && l->group[i] == group && arena_rank(l, i) == rank) return i;
    return NO_GROUP;
}
static u32 arena_waiting(const ArenaLine *l, u32 group, u32 ring) { u32 n = arena_size(l, group); return n > ring ? n - ring : 0; }
/* No two players may have the same ticket, whatever their rings: the game (main+0x16e5000) sends one of two such to the end of its
 * line, again and again, and two in a ring change sides. */
static void arena_to_back(ArenaLine *l, u32 station, u32 group) {
    i32 last = -1;
    for (u32 i = 0; i < STATIONS; i++) if (i != station && l->in[i] && l->ticket[i] > last) last = l->ticket[i];
    l->in[station] = 1; l->group[station] = (u8)group; l->ticket[station] = last + 1;
}
/* The line to join: a ring that lacks a player, else the shortest line of the rings in use, of those the one the player has
 * been away from longest. skip: not this one (NO_GROUP: any). NO_GROUP: no ring is in use. */
static u32 arena_line_for(const ArenaLine *l, u32 station, u32 ring, u32 rings, u32 skip) {
    u32 best = NO_GROUP, waits = 0, away = 0;
    for (u32 g = 0; g < rings; g++) {
        u32 n = arena_size(l, g), w = n < ring ? 0 : 1 + arena_waiting(l, g, ring), a = station < STATIONS ? l->left[station][g] : 0;
        if (!n || g == skip) continue;
        if (best == NO_GROUP || w < waits || (w == waits && a < away)) { best = g; waits = w; away = a; }
    }
    return best;
}
static u32 arena_join(const ArenaLine *l, u32 ring, u32 rings) { u32 g = arena_line_for(l, NO_GROUP, ring, rings, NO_GROUP); return g == NO_GROUP ? 0 : g; }

/* The next free player of any line (the longest one first, there the first in line), or NO_GROUP. not_from: whom that player
 * did not just lose to (NO_GROUP: anybody will do); but: not this one. */
static u32 arena_free_one(const ArenaLine *l, u32 ring, u32 not_from, u32 but) {
    u32 best = NO_GROUP, longest = 0;
    for (u32 g = 0; g < RINGS; g++) {
        u32 n = arena_size(l, g);
        for (u32 at = ring; at < n && n > longest; at++) {
            u32 i = arena_nth(l, g, at);
            if (l->busy[i] || i == but || (not_from != NO_GROUP && l->beaten_by[i] == not_from)) continue;
            best = i; longest = n;
        }
    }
    return best;
}

/* The rule. rings: how many may be in use at once. The winner stays, and the first in line moves up by its ticket. loser (or
 * NO_GROUP) goes to the back of the shortest line (arena_line_for), the own one only if somebody waits there: else it would
 * be the same fight again. Then, until nothing changes:
 *   - a ring that is one too many is cleared;
 *   - a player alone in a ring gets the next free one of any line; hold (a bit a ring): but not whom it just beat, while
 *     another fight's loser may still come;
 *   - two players alone come together, and one alone while nobody waits anywhere joins the shortest line: a ring that cannot be
 *     filled closes;
 *   - two free players who wait open another ring.
 * Nobody busy (in a fight, looking on, at the results, in a ring that gets ready) is moved. */
static void arena_rotate(ArenaLine *l, u32 ring, u32 rings, u32 loser, u32 hold) {
    if (loser < STATIONS && l->in[loser] && l->group[loser] < RINGS) {
        u32 g = l->group[loser];
        l->beaten_by[loser] = NO_GROUP;
        for (u32 k = 0; k < ring; k++) { u32 i = arena_nth(l, g, k); if (i != NO_GROUP && i != loser) l->beaten_by[loser] = (u8)i; }
        l->left[loser][g] = ++l->turn;
        u32 to = arena_line_for(l, loser, ring, rings, arena_waiting(l, g, ring) ? NO_GROUP : g);
        arena_to_back(l, loser, to == NO_GROUP ? g : to);
    }
    for (u32 turn = 0; turn < 4 * STATIONS; turn++) {
        u32 moved = 0, waiting = 0, empty = NO_GROUP;
        for (u32 i = 0; i < STATIONS && !moved; i++) {
            if (!l->in[i] || l->busy[i] || l->group[i] < rings) continue;
            u32 to = arena_line_for(l, i, ring, rings, NO_GROUP);
            arena_to_back(l, i, to == NO_GROUP ? 0 : to);
            moved = 1;
        }
        for (u32 g = 0; g < rings; g++) { waiting += arena_waiting(l, g, ring); if (!arena_size(l, g) && empty == NO_GROUP) empty = g; }
        for (u32 g = 0; g < rings && !moved; g++) {
            u32 lone = arena_size(l, g) == 1 ? arena_nth(l, g, 0) : NO_GROUP, to = NO_GROUP;
            if (lone == NO_GROUP || l->busy[lone]) continue;
            u32 i = arena_free_one(l, ring, hold >> g & 1 ? lone : NO_GROUP, NO_GROUP);
            if (i != NO_GROUP) { arena_to_back(l, i, g); moved = 1; break; }
            for (u32 o = 0; o < rings && to == NO_GROUP; o++)
                if (o != g && arena_size(l, o) == 1 && (o < g || l->busy[arena_nth(l, o, 0)])) to = o;
            if (to == NO_GROUP && !waiting) {
                to = arena_line_for(l, lone, ring, rings, g);
                if (to != NO_GROUP && arena_size(l, to) < ring) to = NO_GROUP;   /* (that one comes here) */
            }
            if (to != NO_GROUP) { arena_to_back(l, lone, to); moved = 1; }
        }
        if (!moved && empty != NO_GROUP) {
            u32 a = arena_free_one(l, ring, NO_GROUP, NO_GROUP), b = a == NO_GROUP ? a : arena_free_one(l, ring, a, a);
            if (b != NO_GROUP) { arena_to_back(l, a, empty); arena_to_back(l, b, empty); moved = 1; }
        }
        if (!moved) return;
    }
}

/* ---- spots ---- Each ring is a pair of spots. Everybody who comes gets a free one, beside a player who is alone if there is
 * one, and may hop to any other; or goes to the spectators, who each look on at a ring they choose and play again by taking a
 * spot or by saying "play next". A player who is alone may look on elsewhere too and keeps the spot. After a fight the loser
 * trades places with whoever has waited longest (alone at a spot, or a spectator who plays next); nobody waits: both stay.
 * All of it is in the two numbers the game's own records carry. A holder's ticket is below LINE_FIRST; that of one who looks on
 * is LINE_FIRST + 8 * a number of its own + what it is: LOOKS, NEXT, or AWAY + the ring in which it has its spot; the group is
 * then the ring looked on at. (arena_rotate, above, is the other way: the rings fill themselves; SSBU_ARENA_SPOTS=0.)
 * With one ring (an old game is here) it is the game's own line: who has no spot plays next.
 * kept: a place kept for a moment for one that is on its way: the ring + 1, or KEPT_SECTION. */
#define RING_TICKETS 24   /* ring g's holders have g * 24 .. g * 24 + 23: no ticket is there twice (arena_to_back) */
enum { SPOT_YOURS = 1, SPOT_TAKEN, SPOT_BUSY, SPOT_NONE, SPOT_PAIRED };
enum { ASK_RING = 1, ASK_WATCH = 0x11, ASK_SECTION = 0x20, ASK_NEXT, ASK_COME };   /* (+ the ring; next: on and off; come: a newcomer) */
enum { LOOKS, NEXT, AWAY };
#define KEPT_SECTION 0x20
static int arena_holds(const ArenaLine *l, u32 i) { return l->in[i] && l->group[i] < RINGS && l->ticket[i] < LINE_FIRST; }
static u32 arena_is(const ArenaLine *l, u32 i) { return l->in[i] && l->ticket[i] >= LINE_FIRST ? (u32)(l->ticket[i] - LINE_FIRST) % 8 : 0xff; }
static int arena_next(const ArenaLine *l, u32 i) { return arena_is(l, i) == NEXT; }
/* The ring in which a player has a spot, there or looking on elsewhere. */
static u32 arena_spot_of(const ArenaLine *l, u32 i) {
    u32 is = arena_is(l, i);
    return arena_holds(l, i) ? l->group[i] : is >= AWAY && is < AWAY + RINGS ? is - AWAY : NO_GROUP;
}
static u32 arena_holders(const ArenaLine *l, u32 group) {   /* those who are there */
    u32 n = 0;
    for (u32 i = 0; i < STATIONS; i++) n += arena_holds(l, i) && l->group[i] == group;
    return n;
}
static u32 arena_behind(const ArenaLine *l, u32 group) { return arena_size(l, group) - arena_holders(l, group); }
static u32 arena_used(const ArenaLine *l, const u8 *kept, u32 group) {   /* spots that are somebody's */
    u32 n = 0;
    for (u32 i = 0; i < STATIONS; i++) n += arena_spot_of(l, i) == group || (kept && kept[i] == group + 1 && !l->in[i]);
    return n;
}
static u32 arena_spot_nth(const ArenaLine *l, u32 group, u32 n) {   /* whose a ring's spots are: those there first */
    for (u32 there = 2; there--; )
        for (u32 k = 0; k < STATIONS; k++) {
            u32 best = NO_GROUP;
            if (there) best = arena_nth(l, group, k);
            else if (!arena_holds(l, k)) best = k;
            if (best == NO_GROUP || arena_holds(l, best) != (int)there || arena_spot_of(l, best) != group) continue;
            if (!n--) return best;
        }
    return NO_GROUP;
}
static int arena_group_busy(const ArenaLine *l, u32 group) {
    for (u32 i = 0; i < STATIONS; i++) if (arena_holds(l, i) && l->group[i] == group && l->busy[i]) return 1;
    return 0;
}
static void arena_number(ArenaLine *l, u32 group) {   /* its holders' tickets, from the ring's first; their order stays */
    u32 who[STATIONS], n = 0;
    for (u32 k = 0; k < STATIONS; k++) { u32 i = arena_nth(l, group, k); if (i != NO_GROUP && arena_holds(l, i)) who[n++] = i; }
    for (u32 k = 0; k < n; k++) l->ticket[who[k]] = (i32)(group * RING_TICKETS + k);
}
static void arena_put(ArenaLine *l, u32 station, u32 group) {   /* (behind the ring's holder: that one keeps its side) */
    i32 first = (i32)(group * RING_TICKETS), last = first - 1;
    l->in[station] = 0;
    for (u32 k = 0; k < 2; k++, last = first - 1) {
        int good = 1;
        for (u32 i = 0; i < STATIONS; i++) if (arena_holds(l, i) && l->group[i] == group) { good &= l->ticket[i] >= first && l->ticket[i] < first + RING_TICKETS - 1; if (l->ticket[i] > last) last = l->ticket[i]; }
        if (good) break;
        arena_number(l, group);   /* (many fights on: from the first again) */
    }
    for (u32 i = 0; i < STATIONS; i++) if (arena_holds(l, i) && l->group[i] == group && l->ticket[i] > last) last = l->ticket[i];
    l->in[station] = 1; l->group[station] = (u8)group; l->ticket[station] = last + 1;
}
static void arena_sit(ArenaLine *l, u32 station, u32 group, u32 is) {   /* among those who look on, at that ring */
    u32 taken = 0, n = 0;
    for (u32 i = 0; i < STATIONS; i++) if (i != station && l->in[i] && l->ticket[i] >= LINE_FIRST) taken |= 1u << (l->ticket[i] - LINE_FIRST) / 8 % 32;
    if (l->in[station] && l->ticket[station] >= LINE_FIRST) n = (u32)(l->ticket[station] - LINE_FIRST) / 8;
    while (taken >> n & 1) n = (n + 1) % 32;
    l->in[station] = 1; l->group[station] = (u8)group; l->ticket[station] = (i32)(LINE_FIRST + 8 * n + is);
}
/* The spot for one that comes, or that joins on the game's own ring: with a player who is alone, else in the first empty ring;
 * NO_GROUP: all are taken. */
static u32 arena_spot_for(const ArenaLine *l, const u8 *kept, u32 ring, u32 rings) {
    u32 best = NO_GROUP, most = 0;
    for (u32 g = 0; g < rings; g++) {
        u32 n = arena_used(l, kept, g);
        if (n >= ring || arena_group_busy(l, g)) continue;
        if (best == NO_GROUP || n > most) { best = g; most = n; }
    }
    return best;
}
/* Whom somebody looks on at who has not chosen: a ring that can fight, and there the one with the fewest spectators. */
static u32 arena_watch(const ArenaLine *l, u32 rings) {
    u32 best = 0, least = ~0u;
    for (u32 g = 0; g < rings; g++) {
        u32 n = (l->locked[g] ? 1000 : 0) + 100 * (STATIONS - arena_holders(l, g)) + arena_behind(l, g);
        if (n < least) { best = g; least = n; }
    }
    return best;
}
static int arena_waits(const ArenaLine *l, const u8 *kept, u32 i) {   /* for an opponent, or to play next */
    u32 g = arena_spot_of(l, i);
    return arena_next(l, i) || (g != NO_GROUP && arena_used(l, kept, g) < 2);
}
static void arena_clock(ArenaLine *l, const u8 *kept) {
    for (u32 i = 0; i < STATIONS; i++) {
        if (!arena_waits(l, kept, i)) { l->since[i] = 0; if (arena_spot_of(l, i) == NO_GROUP) l->fights[i] = 0; }
        else if (!l->since[i]) { l->since[i] = ++l->clock; l->fights[i] = 0; }
    }
}
static u32 arena_first(const ArenaLine *l, int only_next, u32 but) {   /* who has waited longest, of those who can move now; not of ring `but` */
    u32 best = NO_GROUP;
    for (u32 i = 0; i < STATIONS; i++) {
        if (!l->in[i] || !l->since[i] || l->busy[i] || (only_next && !arena_next(l, i)) || (but != NO_GROUP && arena_spot_of(l, i) == but)) continue;
        if (best == NO_GROUP || l->since[i] < l->since[best]) best = i;
    }
    return best;
}
static u32 arena_longest(const ArenaLine *l, u32 a, u32 b) { return l->fights[b] > l->fights[a] ? b : a; }
/* New opponents, once no fight is on: a ring whose two have just fought each other, and nobody waited for the loser's spot. Two such rings
 * exchange a player each, so that those meet who have not met for longest: four players go ab cd, ac bd, ad bc, ab cd ...
 * One such ring by itself exchanges with one that has new opponents and has not begun. */
static int arena_just_fought(const ArenaLine *l, u32 group) {   /* 2: each other; 1: others, and may still be moved; 0: leave them */
    if (arena_holders(l, group) != 2 || arena_group_busy(l, group) || l->locked[group]) return 0;
    u32 a = arena_nth(l, group, 0), b = arena_nth(l, group, 1);
    return l->last[a] == b + 1 && l->last[b] == a + 1 ? 2 : l->last[a] && l->last[b];
}
static void arena_mix(ArenaLine *l, u32 rings) {
    for (u32 g = 0; g < RINGS; g++) if (arena_group_busy(l, g) || l->locked[g]) return;   /* (once everybody is back: until then who likes plays again) */
    for (u32 turn = 0; turn < RINGS; turn++) {
        u32 to = NO_GROUP, from = 0, stays = 0, goes = 0, late = 0, early = 0;
        for (u32 g = 0; g < rings; g++)
            for (u32 o = 0; o < rings; o++) {
                int is = arena_just_fought(l, o);
                if (o == g || arena_just_fought(l, g) != 2 || !is || (is == 2 && o < g)) continue;
                u32 a = arena_nth(l, g, 0), b = arena_nth(l, g, 1);
                for (u32 k = 0; k < 2; k++) {
                    u32 x = arena_nth(l, o, k), y = arena_nth(l, o, 1 - k), p = l->met[a][x], q = l->met[b][y], hi = p > q ? p : q, lo = p > q ? q : p;
                    if (l->last[a] == x + 1 || l->last[b] == y + 1 || l->last[x] == a + 1 || l->last[y] == b + 1) continue;
                    if (is == 1) hi += l->mets;   /* (two that are both over: rather) */
                    if (to != NO_GROUP && (hi > late || (hi == late && lo >= early))) continue;
                    to = g; from = o; stays = b; goes = x; late = hi; early = lo;
                }
            }
        if (to == NO_GROUP) return;
        arena_put(l, stays, from); arena_put(l, goes, to);
    }
}
/* After every change. loser: of the fight that is over (or NO_GROUP). Nobody who is busy is moved, and nobody at all but the
 * loser, who takes the loser's spot, who plays next, who gets a new opponent (arena_mix), and who comes back to the own spot because an opponent is there. */
static void arena_settle(ArenaLine *l, const u8 *kept, u32 ring, u32 rings, u32 loser) {
    for (u32 i = 0; i < STATIONS; i++) {   /* (one too many in a ring, or its ring is closed) */
        u32 g = arena_spot_of(l, i);
        if (!l->in[i] || l->busy[i]) continue;
        if (g != NO_GROUP && (g >= rings || (arena_holds(l, i) && arena_rank(l, i) >= ring))) arena_sit(l, i, arena_watch(l, rings), NEXT);
        if (l->group[i] >= rings) l->group[i] = (u8)arena_watch(l, rings);
        if (rings == 1 && arena_is(l, i) != 0xff && !arena_next(l, i)) arena_sit(l, i, 0, NEXT);
    }
    for (u32 g = 0; g < RINGS; g++)   /* (a number the game gave) */
        for (u32 i = 0; i < STATIONS; i++) if (arena_holds(l, i) && l->group[i] == g && (u32)l->ticket[i] / RING_TICKETS != g && !arena_group_busy(l, g)) arena_number(l, g);
    arena_clock(l, kept);
    for (u32 i, g; (i = arena_first(l, 1, NO_GROUP)) != NO_GROUP && (g = arena_spot_for(l, kept, ring, rings)) != NO_GROUP; ) { arena_put(l, i, g); arena_clock(l, kept); }
    for (u32 i = 0; i < STATIONS; i++) {   /* (an opponent is there: back) */
        u32 g = arena_spot_of(l, i);
        if (g != NO_GROUP && !arena_holds(l, i) && !l->busy[i] && arena_used(l, kept, g) >= 2) arena_put(l, i, g);
    }
    if (loser >= STATIONS || !arena_holds(l, loser) || l->busy[loser]) { arena_mix(l, rings); return; }
    u32 g = l->group[loser], i = arena_first(l, 0, g);
    for (u32 k = 0; k < STATIONS; k++) if (arena_holds(l, k) && l->group[k] == g) l->fights[k]++;
    if (arena_holders(l, g) == 2) {
        u32 a = arena_nth(l, g, 0), b = arena_nth(l, g, 1);
        l->met[a][b] = l->met[b][a] = ++l->mets; l->last[a] = (u8)(b + 1); l->last[b] = (u8)(a + 1);
    }
    if (i == NO_GROUP) { arena_mix(l, rings); return; }
    u32 there = arena_spot_of(l, i);
    if (there == NO_GROUP) arena_sit(l, loser, g, NEXT); else arena_put(l, loser, there);
    arena_put(l, i, g);
    arena_clock(l, kept);   /* (arena_mix: at the host's next step) */
}
/* What a player asks for (ASK_*). Somebody not in the arena's line yet has it kept (kept) and then joins. */
static int arena_ask(ArenaLine *l, u8 *kept, u32 ring, u32 rings, u32 station, u32 what) {
    u32 to = what >= ASK_WATCH && what < ASK_WATCH + RINGS ? what - ASK_WATCH : what - ASK_RING, has;
    if (!l->watch && what >= ASK_WATCH && what < ASK_COME) return SPOT_NONE;
    if (station >= STATIONS || (what < ASK_SECTION && to >= rings) || what > ASK_COME) return SPOT_NONE;
    kept[station] = 0;
    has = arena_spot_of(l, station);
    if (what == ASK_COME || !l->in[station]) {
        if (l->in[station]) return SPOT_YOURS;
        if (what == ASK_COME) { to = arena_spot_for(l, kept, ring, rings); kept[station] = to == NO_GROUP ? KEPT_SECTION : (u8)(to + 1); return SPOT_YOURS; }
        if (what >= ASK_WATCH) { kept[station] = KEPT_SECTION; return SPOT_YOURS; }
    }
    if (what < ASK_WATCH && arena_holds(l, station) && has == to) return SPOT_YOURS;
    if (l->in[station] && l->busy[station]) return SPOT_BUSY;
    if (what == ASK_NEXT) {
        if (has != NO_GROUP) return SPOT_YOURS;
        arena_sit(l, station, l->group[station], arena_next(l, station) ? LOOKS : NEXT);
    } else if (what == ASK_SECTION) {
        if (has == NO_GROUP) return SPOT_YOURS;
        l->in[station] = !arena_holds(l, station);
        to = l->in[station] ? l->group[station] : arena_watch(l, rings);
        arena_sit(l, station, to, LOOKS);
    } else if (what >= ASK_WATCH) {
        if (has != NO_GROUP && arena_used(l, kept, has) >= ring) return SPOT_PAIRED;
        if (l->locked[to]) return SPOT_BUSY;
        if (has == to) { if (!arena_holds(l, station)) arena_put(l, station, to); }
        else arena_sit(l, station, to, has == NO_GROUP ? arena_is(l, station) : AWAY + has);
    } else {
        if (has != to && arena_used(l, kept, to) >= ring) return SPOT_TAKEN;
        if (arena_group_busy(l, to)) return SPOT_BUSY;
        l->last[station] = 0;   /* (its own choice stands) */
        if (l->in[station]) arena_put(l, station, to); else kept[station] = (u8)(to + 1);
    }
    return SPOT_YOURS;
}
/* One that joins, as it asked (kept) or by the game's own ring: that means to play. */
static void arena_enter(ArenaLine *l, u8 *kept, u32 ring, u32 rings, u32 station) {
    u32 to = kept[station], has = arena_spot_of(l, station);
    kept[station] = 0;
    if (l->in[station] && l->busy[station]) return;
    if (has != NO_GROUP) { if (!arena_holds(l, station)) arena_put(l, station, has); return; }
    if (to == KEPT_SECTION) { arena_sit(l, station, arena_watch(l, rings), l->watch ? LOOKS : NEXT); return; }
    if (to && arena_used(l, kept, to - 1) < ring && to <= rings) { arena_put(l, station, to - 1); return; }
    to = arena_spot_for(l, kept, ring, rings);
    if (to != NO_GROUP) arena_put(l, station, to);
    else arena_sit(l, station, l->in[station] ? l->group[station] : arena_watch(l, rings), NEXT);
}

/* A move to the other ring can cross a ready press in the old one. The moved player's screen then has a start under way
 * that is no longer its own. The game calls such a start off itself when somebody leaves the ring on that screen, but if
 * the start takes its next step in the same moment, that is lost, and "already called off" keeps it from being tried
 * again: "The battle is about to start" stays up for good, and the new ring cannot start. So a start that is still under
 * way this long after the move (ms), with no press in the new ring since, is called off once more. moved, pressed: when
 * (0 never); state: the ring's on the screen. */
#define STALE_MS 1000u
static int arena_start_is_stale(u64 now, u64 moved, u64 pressed, u32 state) {
    return moved && now - moved >= STALE_MS && pressed <= moved && state >= 2 && state <= 4;
}

/* The session messages that belong to one group's fight: ready (0xbe, 0xbf), the start (0xc0-0xc3), its end (0xc4) and
 * the count of fights (0xcc). The others (places, records, the clock) are the whole arena's. */
static int arena_fight_message(u32 type) { return (type >= 0xbe && type <= 0xc4) || type == 0xcc; }

/* The games of a fight tell each other once that they are there for the sudden death (0xc0, all of them asked: 4). Seen lost
 * once in some 40 sudden deaths over 120 ms: both games then stand for 30 s and the fight has no result. So a game that has waited
 * WAIT_AGAIN_MS says so again, with a mark in the entry's unused last byte, and one that is through already answers.
 * What to do with such a repeat, by the own entry's state (0 not begun, 1 waiting, 2 there, 3 too late): 0 take it as the
 * first word, 1 leave it out and answer (the game would copy the "waiting" over its own "there"), 2 leave it out. */
#define WAIT_AGAIN_MS 1000u
#define WAIT_AGAIN_MARK 0xa6u
static int arena_wait_repeat(u32 own, u32 theirs) { return theirs != 1 || own < 2 ? 0 : own == 2 ? 1 : 2; }
static int arena_wait_due(u32 asks, u32 state, u64 waited, u64 last) { return asks == 4 && state == 1 && waited >= WAIT_AGAIN_MS && last >= WAIT_AGAIN_MS; }

/* Where a game's screen shows a player of the line: the own group's first ones in the ring (1), the rest of it in the
 * waiting line (2) and the other group behind them. rank: the player's place in the own group's line, or
 * among all the others (arena_rank_of); own: how many
 * the viewer's group has. The screen offers Start only to those it shows in the ring. */
static u32 arena_token_place(int other, u32 rank, u32 own, u32 ring, u32 *slot) {
    u32 waiting = own > ring ? own - ring : 0;
    if (!other && rank < ring) { *slot = rank; return 1; }
    *slot = other ? waiting + rank : rank - ring;
    return 2;
}

/* A player's place as another one's screen counts it: in the own group's line, or among the players of all other groups, one
 * group after the other. */
static u32 arena_rank_of(const u8 *group, const i32 *ticket, u32 station, u32 own, u32 ring) {   /* (group: NO_GROUP, in no line; ring: ArenaLine) */
    u32 n = 0, hold = 0;
    for (u32 i = 0; i < STATIONS; i++) hold += group[i] == own && ticket[i] < LINE_FIRST;
    if (ring && group[station] == own && ticket[station] >= LINE_FIRST && hold < ring) n = ring - hold;
    for (u32 i = 0; i < STATIONS; i++) {
        if (i == station || group[i] == NO_GROUP) continue;
        if (group[i] == group[station]) n += ticket[i] < ticket[station] || (ticket[i] == ticket[station] && i < station);
        else n += group[station] != own && group[i] != own && group[i] < group[station];
    }
    return n;
}

/* The rule's mark in a record (RULE_BYTES): the number it says, or 0 (an old game leaves anything there). */
#define RULE_BYTES 7u
#define NEW_MS 6000u   /* so long a newcomer may take to answer before it counts as an old game */
typedef struct ArenaMark { u32 max, turn, what, tally, one; } ArenaMark;   /* one: the host keeps one ring for now, an old game is here; turn, what: a player asks for a spot (the ring + 1), or the host's answer to that turn (SPOT_*); tally: the two are arena_tally_pack's */
static void arena_mark(u8 *m, ArenaMark a) {
    u32 h = 2166136261u;
    m[0] = 'O'; m[1] = 'R'; m[2] = (u8)((a.tally ? 0x40 : 0x20) | (a.one ? 8 : 0) | a.max); m[3] = (u8)a.turn; m[4] = (u8)a.what;
    for (u32 i = 0; i < 5; i++) h = (h ^ m[i]) * 16777619u;
    m[5] = (u8)(h >> 8); m[6] = (u8)(h >> 20);
}
static u32 arena_mark_read(const u8 *m, ArenaMark *a) {
    u8 want[RULE_BYTES];
    a->max = m[2] & 7; a->turn = m[3]; a->what = m[4]; a->tally = m[2] >> 6 & 1; a->one = m[2] >> 3 & 1;
    arena_mark(want, *a);
    return !memcmp(m, want, RULE_BYTES) && a->max >= 1 && a->max <= RINGS ? a->max : 0;
}
/* ---- wins --------------------------------------------------------------------------------------
 * The game's own arena keeps no count of them. The host counts, for it hears of every fight's end: one win for each fight in which
 * a loser was named, and the wins in a row, which a loss ends. They belong to the player (id), so a change of place or station
 * and leaving and coming back leave them alone; a fight without a loser (No Contest, one who left) changes nothing. */
typedef struct ArenaTally { u64 id; u32 wins, streak; } ArenaTally;
#define TALLIES 64u   /* (all who were ever here) */
#define WINS_MOST 127u
#define STREAK_MOST 63u
static ArenaTally *arena_tally(ArenaTally *t, u64 id) {   /* NULL: none, or no room for one more */
    if (!id) return NULL;
    for (u32 i = 0; i < TALLIES; i++) {
        if (!t[i].id) t[i] = (ArenaTally){ id, 0, 0 };
        if (t[i].id == id) return &t[i];
    }
    return NULL;
}
static int arena_won(ArenaTally *t, u64 winner, u64 loser) {
    ArenaTally *w = arena_tally(t, winner), *l = arena_tally(t, loser);
    if (!w || !l || w == l) return 0;
    w->wins += w->wins < WINS_MOST; w->streak += w->streak < STREAK_MOST; l->streak = 0;
    return 1;
}
static u32 arena_tally_pack(u32 station, u32 wins, u32 streak) { return (station & 7) | (wins & WINS_MOST) << 3 | (streak & STREAK_MOST) << 10; }

/* What the host makes of another game here that says a number (0: nothing yet) this long after it came: 0 it goes by the
 * same maximum, 1 it may still say so, 2 it is an old game. One old game there: one ring. */
static int arena_mate(u32 max, u32 says, u64 here_ms) { return says == max ? 0 : here_ms < NEW_MS ? 1 : 2; }
static u32 arena_rings_for(u32 max, int all_know) { return all_know ? max : 1; }

/* ---- rollback in a ring ---- The fight a start is for, from its message's masks (alike in every game of the ring): the other
 * fighter's station, or NO_GROUP: this game does not fight, or somebody looks on (their games follow the game's netcode). */
static u32 arena_opponent(u32 taking, u32 in_ring, u32 self) {
    u32 other = in_ring & ~(1u << self);
    if (self >= STATIONS || !(in_ring >> self & 1) || taking != in_ring || !other || other & (other - 1)) return NO_GROUP;
    u32 i = 0;
    while (!(other >> i & 1)) i++;
    return i;
}
/* Alike on both sides, another for each two players: two rings may have the same fighters on the same places. */
static u32 arena_salt(u64 a, u64 b) {
    u64 x = a < b ? a : b, y = a < b ? b : a;
    u32 h = 2166136261u;
    for (u32 k = 0; k < 8; k++) h = (h ^ (u32)(x >> 8 * k & 255)) * 16777619u;
    for (u32 k = 0; k < 8; k++) h = (h ^ (u32)(y >> 8 * k & 255)) * 16777619u;
    return h;
}
/* Whose game is at which address: every game says its player's id to those it talks to, and whose id it heard from there.
 * Only an address that said both the wanted id and this game's own counts: then the other game knows this one as well. */
#define WHO_BYTES 22u   /* (12 | "RING" | 1 | the sender's id | the id it heard from the receiver, 0 none) */
#define WHO_MS 15000u
typedef struct ArenaWho { u32 ip; u64 id, hears, at; } ArenaWho;
static void arena_who_write(u8 *b, u64 id, u64 hears) {
    b[0] = 12; b[1] = 'R'; b[2] = 'I'; b[3] = 'N'; b[4] = 'G'; b[5] = 1;
    for (u32 k = 0; k < 8; k++) { b[6 + k] = (u8)(id >> 8 * k); b[14 + k] = (u8)(hears >> 8 * k); }
}
static int arena_who_read(const u8 *b, u32 len, u64 *id, u64 *hears) {
    if (len != WHO_BYTES || b[0] != 12 || b[1] != 'R' || b[2] != 'I' || b[3] != 'N' || b[4] != 'G' || b[5] != 1) return 0;
    *id = *hears = 0;
    for (u32 k = 0; k < 8; k++) { *id |= (u64)b[6 + k] << 8 * k; *hears |= (u64)b[14 + k] << 8 * k; }
    return *id != 0;
}
static void arena_who_note(ArenaWho *w, u32 ip, u64 id, u64 hears, u64 now) {
    u32 at = 0;
    for (u32 i = 0; i < STATIONS; i++) { if (w[i].ip == ip) { at = i; break; } if (w[i].at < w[at].at) at = i; }
    w[at].ip = ip; w[at].id = id; w[at].hears = hears; w[at].at = now;
}
static u32 arena_who_ip(const ArenaWho *w, u64 id, u64 self, u64 now) {   /* 0: not known, or two say so */
    u32 ip = 0;
    for (u32 i = 0; i < STATIONS; i++) {
        if (!w[i].ip || w[i].id != id || w[i].hears != self || now - w[i].at > WHO_MS) continue;
        if (ip) return 0;
        ip = w[i].ip;
    }
    return ip;
}

/* A free spot of a place for a token that must move: the wanted one, else the first free one, else NO_GROUP.
 * (taken: two bytes a spot, the first set when a token has it.) */
static u32 arena_free_slot(const u8 *taken, u32 spots, u32 want) {
    if (want < spots && !taken[2 * want]) return want;
    for (u32 i = 0; i < spots; i++) if (!taken[2 * i]) return i;
    return NO_GROUP;
}

/* Eight players fill all eight spots of the screen (two in the ring, six in the line): with none free nobody could move, and
 * after a swap every start was called off. Then the one who belongs on a spot may take it from one who does not: whose
 * spot that is (right: each token's own, place | spot << 8), or NO_GROUP: left as it is. The other one is moved at its turn. */
static u32 arena_spot_holder(const u8 *taken, u32 spots, u32 want, u32 place, const u32 *right) {
    if (want >= spots || !taken[2 * want]) return NO_GROUP;
    u32 who = taken[2 * want + 1];
    return who < STATIONS && right[who] != (place | want << 8) ? who : NO_GROUP;
}

static int arena_two_places(const u8 *kind, const u8 *place) {   /* exactly one first and one second */
    u32 n = 0, first = 0, second = 0;
    for (u32 i = 0; i < 8; i++) if (kind[i] != 2) { n++; first += place[i] == 0; second += place[i] == 1; }
    return n == 2 && first == 1 && second == 1;
}

/* After a battle the game's three loops (ring, line, winners' stand) ask for a place's first token from a spot on, move
 * it, and ask again until none is left. A token moved to the same place again, or not at all, would be named for ever:
 * here each loop is given each token at most once, so it ends after eight at the most. 8: none left. */
#define TOKENS 8u
static u32 arena_next_token(u32 *given, const u8 *place, const u8 *spot, u32 want, u32 from) {
    u32 found = TOKENS;
    for (u32 i = 0; i < TOKENS; i++)
        if (place[i] == want && spot[i] >= from && spot[i] < 8 && !(*given >> i & 1) && (found == TOKENS || spot[i] < spot[found])) found = i;
    if (found < TOKENS) *given |= 1u << found;
    return found;
}

/* A chip's way to another place, as the game moves its own (main + 0x1c75af4): straight, 3/10 of what is left with every
 * 60th of a second, the first of them at once. */
#define GLIDE_MS 300u
static void arena_glide(float fx, float fy, float tx, float ty, u64 ms, float *x, float *y) {
    float left = ms >= GLIDE_MS ? 0 : powf(0.7f, 1 + (float)ms * 0.06f);
    *x = tx + (fx - tx) * left;
    *y = ty + (fy - ty) * left;
}

/* The stations of a mask that are of one group. */
static u32 arena_group_mask(u32 mask, u32 group) {
    for (u32 i = 0; i < 32; i++) if (arena_group_of(i) != group) mask &= ~(1u << i);
    return mask;
}

/* The station list as the game's sort may see it: the asked group's stations are group 0's, all others in none. */
static void arena_line_view(u8 *list, u32 group, u32 ring, int only) {   /* (ring: ArenaLine; who looks on at a ring that is not full is no fighter there; only: the spots' holders alone) */
    u32 hold = 0;
    i32 ticket[STATIONS];
    for (u32 i = 0; i < STATIONS; i++) { memcpy(&ticket[i], list + i * STATION + 0x6c, 4); hold += list[i * STATION + 0x64] == group && ticket[i] < LINE_FIRST; }
    for (u32 i = 0; i < STATIONS; i++) {
        u8 *g = list + i * STATION + 0x64;
        *g = *g != NO_GROUP && *g == group && !((only || hold < ring) && ticket[i] >= LINE_FIRST) ? 0 : NO_GROUP;
    }
}
/* What the game sees of a controller's buttons where the picker can be opened (own: the button that opens it, never the game's
 * there): nothing while it is open, nor what is still held as it closes; all else as pressed, or nobody could confirm a fighter. */
static u64 arena_pad_seen(u64 *hide, int was_open, int open, u64 own, u64 buttons) {
    *hide |= own | (was_open || open ? buttons : 0);
    *hide &= buttons;
    return open ? 0 : buttons & ~*hide;
}
/* ---- */

static u64 arena_session(u64 list) {   /* the session of a station list, or 0: not an arena's */
    u64 p = list ? ld64(list) : 0, s = p ? ld64(p) : 0;
    return rings_on && s && s + S_LIST == list && ld32(s + S_KIND) - 7u < 2u ? s : 0;
}

/* One line for each station whose group, ticket or in-ring answer changed. ring: the game's own answer for station
 * `who`, or -1. (Several threads ask; one that finds another at it leaves the look to it.) */
static void arena_look(u64 s, u32 who, int ring) {
    static volatile char busy;
    static struct { u64 id; u32 group; i32 ticket; int ring; u32 state; } seen[STATIONS];
    if (__atomic_test_and_set(&busy, __ATOMIC_ACQUIRE)) return;
    for (u32 i = 0; i < STATIONS; i++) {
        u64 at = s + S_LIST + i * STATION, id = ld64(at + 8);
        u32 group = id ? ld8(at + 0x64) : NO_GROUP;
        i32 ticket = id ? (i32)ld32(at + 0x6c) : -1;
        u32 state = id ? ld32(at + 0x70) : 0;
        if (state != seen[i].state) { fprintf(stderr, "[arena] station %u: state %u -> %u\n", i, seen[i].state, state); seen[i].state = state; }
        int in = !id || group == NO_GROUP ? 0 : i == who && ring >= 0 ? ring : seen[i].ring;
        if (id == seen[i].id && group == seen[i].group && ticket == seen[i].ticket && in == seen[i].ring) continue;
        if (!id) fprintf(stderr, "[arena] station %u: gone\n", i);
        else if (group == NO_GROUP) fprintf(stderr, "[arena] station %u: group none, ticket %d, in the ring no\n", i, ticket);
        else fprintf(stderr, "[arena] station %u: group %u, ticket %d, in the ring %s (ring size %u)\n", i, group, ticket, in ? "yes" : "no", ld8(s + S_RING));
        seen[i].id = id; seen[i].group = group; seen[i].ticket = ticket; seen[i].ring = in;
    }
    __atomic_clear(&busy, __ATOMIC_RELEASE);
}

/* Calls f(L, group, ..) with a copy of the list in which the asked group is group 0 and all others are in none.
 * (The copy is on this thread's own stack: the list itself is read by other threads.) */
static int spots = 1;
static u32 line_ring(u64 s) { return spots && rings_on ? ld8(s + S_RING) : 0; }   /* (ArenaLine's ring) */
/* Spectators are for later: with watching off, nobody without a spot belongs to a ring. They are a group of their own (WAITS), in
 * which nobody ever fights, and no ring's start takes them along. A 1-on-1 arena of several rings only: any other is the game's own. */
static int watching;
#define WAITS RINGS
static u32 rings_now(u64 s);
static int waits_rule(u64 s) { return spots && !watching && split && rings_on && arena_max > 1 && ld8(s + S_RING) == 2; }
static int waits_out(u64 s) { return waits_rule(s) && rings_now(s) > 1; }   /* (one ring for now, an old game is here: the game's own line, whose players look on) */
static void arena_with_view(Cpu *c, GuestFn *f) {
    u64 list = c->x[0], sp = c->sp, view = (sp - LIST_BYTES - 0x20) & ~0xFull;
    u8 copy[LIST_BYTES];
    for (u32 i = 0; i < LIST_BYTES; i += 8) { u64 v = ld64(list + i); memcpy(copy + i, &v, 8); }
    arena_line_view(copy, (u32)c->x[1] & 0xff, line_ring(ld64(ld64(list))), waits_out(ld64(ld64(list))));
    for (u32 i = 0; i < LIST_BYTES; i += 8) { u64 v; memcpy(&v, copy + i, 8); st64(view + i, v); }
    c->x[0] = view; c->x[1] = 0; c->sp = view;
    f(c);
    c->sp = sp;
}

static void line_hook(Cpu *c) {
    if (!arena_session(c->x[0]) || !split || ((u32)c->x[1] & 0xff) == NO_GROUP) line_orig(c);
    else arena_with_view(c, line_orig);
}

static u64 ready_at[RINGS];   /* when somebody last got ready in a ring (screen message 0x190), as this game heard it */
#define READY_MS 12000u   /* the game gives a start up after some 5 s; one that goes through is in the states by then */
/* ---- the host's turns ------------------------------------------------------------------------
 * A station's record (message 0xb3) comes from its own game too, with the ring and the ticket that one knew: only the
 * arena host's word on these two counts (record_hook). After a fight each game that shows the results names who goes to the
 * back of the line (main+0x16f6810; message 0xc7 to the host). With the switch that is a report to the host, which moves the
 * player by the rule once both fighters' games have said so. States: 6 free in the arena, 7 ready, 8 and 12 in a fight. */
#define S_CHANGED  0x26120u   /* what the screens look at again: 0x2000000 << station */
#define SETTLE_MS  8000u      /* one fighter's game has named the loser and the other says nothing */
#define RESULTS_MS 45000u     /* back in the arena, and nobody has named a loser */
#define HOLD_MS    30000u     /* a lone winner does not get back whom it beat before all rings have been idle that long */
#define HOLD_MAX   60000u     /* ... but does not wait for a slow fight elsewhere longer than that */
static struct { u32 state, reports; int fought; u64 back_at, lost_at, placed_at; u8 beaten_by; } turn[STATIONS];
static u64 ring_busy_at[RINGS], settled_at[RINGS];
static u32 left[STATIONS][RINGS], left_turn;   /* (ArenaLine) */
/* Tests only, SSBU_ARENA_TEST_CROSS=<ms>[,in|,fight][,lost]: the arena's host hears of the arena's first ready press that
 * much later, and half way there moves a player who waits at that ring to the other one, as if move and press had crossed
 * on a slow line; in: one who waits at the other ring is moved to the ring that gets ready; fight: the moved player gets a
 * fighter's place at once (the second fighter there goes behind). lost (on the moved player's game): the game's own
 * calling off is lost, as described at STALE_MS; keep: and nothing is done about it. */
static struct { u32 ms; int keep, in, fight, lost, done[RINGS]; u64 heard[RINGS]; } cross;
static int cross_begun(u32 but) { for (u32 g = 0; g < RINGS; g++) if (g != but && cross.heard[g]) return 1; return 0; }
static __thread u32 message_from = 0xffu;
static u64 now_ms(void) { return rt_now_ns() / 1000000u; }
static u32 station_of(u64 s, u64 id), stations_here(u64 s);
static u64 arena_now(void);

static int arena_is_host(u64 s) { return s && ld64(s + S_SELF) && ld64(s + S_SELF) == ld64(s + S_LEADER); }

/* ---- the rule on its way ----------------------------------------------------------------------
 * A station's record goes out as message 0xb3 (ARENA_SEND_RECORD): 0x80 bytes, of which the game fills 0x78 and the station's
 * number and leaves the last seven as they are; no game reads them (main+0x16f03b0). They carry a mark and a number: from
 * the arena's host the maximum, from anybody else the maximum that game goes by. So it comes with the arena's own data, to
 * those who join later too. A game that knows nothing of this never answers: while one is there the host keeps one ring, the
 * game's own kind of arena (arena_rings_for). */
#define ARENA_SEND_RECORD 0x71016eb0e0ull /* (L, station, to; 0xff: all): message 0xb3 */
#define ARENA_RECORD    0x71016f03b0ull   /* (L, station, type, message): the station list's messages */
enum { MATE_KNOWS, MATE_NEW, MATE_OLD };
static struct { u64 id, since; u32 says, one; int fresh; } mate[STATIONS];
static int mate_is(u64 s, u32 i, u64 now) {
    u64 id = ld64(s + S_LIST + i * STATION + 8);
    if (id == ld64(s + S_SELF)) return MATE_KNOWS;
    if (mate[i].id != id) return MATE_NEW;
    return arena_mate(arena_max, mate[i].says, now - mate[i].since);
}
static int mates_known(u64 s) {   /* no game here is an old one */
    u32 here = stations_here(s);
    for (u32 i = 0; i < STATIONS; i++) if (here >> i & 1 && mate_is(s, i, now_ms()) == MATE_OLD) return 0;
    return 1;
}
/* Asking for a spot (ASK_*): the own game says what and a turn in its record until the host's record to it answers that turn. The
 * host keeps what was asked in the order it came (order) and answers each (answer: turn << 8 | SPOT_*). */
static struct { u32 want, turn, what, answered, tries; u64 at; int join; } my;   /* (want: the picker's, taken up by the game's thread) */
static const char *const SPOT_WORD[] = { "?", "yes", "taken", "busy", "no such ring", "has an opponent" };
static struct { u32 turn, what, order, answer; u64 kept_at; } asked[STATIONS];
static u8 kept[STATIONS];
static u32 ask_order;
static u32 since[STATIONS], fights[STATIONS], line_clock, met[STATIONS][STATIONS], mets;   /* (ArenaLine) */
static u8 last_foe[STATIONS];
static ArenaTally tally[TALLIES], shown[STATIONS];   /* (the host's; what is shown for each station, on every game) */
static u32 tally_say;   /* (the next own record carries this one's: station + 1) */
static ArenaTally shown_for(u64 s, u32 i) { u64 id = ld64(s + S_LIST + i * STATION + 8); return id && shown[i].id == id ? shown[i] : (ArenaTally){ id, 0, 0 }; }
static void tally_send(Cpu *c, u64 s);
static GuestFn *send_record_orig;
static void send_record_hook(Cpu *c) {   /* (its message is at sp - 0x90, on its own stack, not yet in use) */
    u8 mark[RULE_BYTES];
    u64 l = c->x[0], p = l ? ld64(l) : 0, s = p ? ld64(p) : 0;
    u32 to = (u32)c->x[2] & 0xff;
    ArenaMark a = { rings_on ? arena_max : 1, 0, 0, 0, rings_on && s && arena_is_host(s) && !mates_known(s) };
    if (rings_on && s && ((u32)c->x[1] & 0xff) == station_of(s, ld64(s + S_SELF))) {
        if (tally_say) {
            u32 i = tally_say - 1, t = arena_tally_pack(i, shown[i].wins, shown[i].streak);
            a.tally = 1; a.turn = t & 255; a.what = t >> 8;
        } else if (!arena_is_host(s)) { a.turn = my.turn; a.what = my.what; }
        else if (to < STATIONS) { a.turn = asked[to].answer >> 8; a.what = asked[to].answer & 0xff; }
    }
    arena_mark(mark, a);
    for (u32 i = 0; i < RULE_BYTES; i++) st8(c->sp - 0x90 + 0x79 + i, mark[i]);
    send_record_orig(c);
}
static void mark_heard(u64 list, u32 from, u32 type, u64 message) {
    u64 p = list ? ld64(list) : 0, s = p ? ld64(p) : 0, d = message ? ld64(message + 8) : 0, id;
    u8 mark[RULE_BYTES];
    if (type != 0xb3 || !s || !d || from >= STATIONS || s + S_LIST != list || ld32(s + S_KIND) - 7u > 1u || ld32(message) < 0x79 + RULE_BYTES) return;
    for (u32 i = 0; i < RULE_BYTES; i++) mark[i] = ld8(d + 0x79 + i);
    ArenaMark a;
    u32 says = arena_mark_read(mark, &a);
    if (!says || !(id = ld64(list + from * STATION + 8)) || id == ld64(s + S_SELF)) return;
    if (mate[from].id != id) { mate[from].id = id; mate[from].since = now_ms(); mate[from].fresh = 1; mate[from].says = mate[from].one = 0; }
    if (mate[from].says != says) fprintf(stderr, "[arena] rule: station %u%s says %u\n", from, id == ld64(s + S_LEADER) ? " (the host)" : "", says);
    mate[from].says = says; mate[from].one = a.one;
    if (a.tally) {
        u32 t = a.turn | a.what << 8, i = t & 7;
        if (id != ld64(s + S_LEADER) || arena_is_host(s) || ld8(d + 0x78) != from) return;
        ArenaTally was = shown[i];
        shown[i] = (ArenaTally){ ld64(list + i * STATION + 8), t >> 3 & WINS_MOST, t >> 10 & STREAK_MOST };
        if (memcmp(&was, &shown[i], sizeof was) && (was.wins | was.streak | shown[i].wins | shown[i].streak)) fprintf(stderr, "[arena] wins: station %u has %u, %u in a row (the host's word)\n", i, shown[i].wins, shown[i].streak);
        return;
    }
    if (!a.what || !rings_on || ld8(d + 0x78) != from) return;
    if (arena_is_host(s)) {
        if (a.turn == asked[from].turn) return;   /* (said again: answered again, spots_step) */
        asked[from].turn = a.turn; asked[from].what = a.what; asked[from].order = ++ask_order; asked[from].answer = 0;
    } else if (id == ld64(s + S_LEADER) && a.turn == my.turn && my.what) my.answered = a.what;
}
/* ---- rollback in a ring ---- (the pieces: "the rule" above) */
#include "arena_ring.h"
#include "net.h"
#include "hle_rb_match.h"
static ArenaWho whos[STATIONS];
static char whos_lock;
static void whos_take(void) { while (__atomic_test_and_set(&whos_lock, __ATOMIC_ACQUIRE)) ; }
static void whos_give(void) { __atomic_clear(&whos_lock, __ATOMIC_RELEASE); }
static int arena_rb_take(u32 src, const void *data, u32 len) {   /* (the netplay client's thread) */
    u64 id, hears;
    if (!arena_who_read(data, len, &id, &hears)) return 0;
    whos_take(); arena_who_note(whos, src, id, hears, now_ms()); whos_give();
    return 1;
}
static void who_step(u64 self, u64 now) {
    static u64 at;
    static u32 known;
    u32 ips[8], n, both = 0;
    if (now - at < 1000) return;
    at = now;
    n = (u32)net_recent_peers(ips, 8, 15000);
    for (u32 i = 0; i < n; i++) {
        u64 hears = 0;
        u8 b[WHO_BYTES];
        whos_take();
        for (u32 k = 0; k < STATIONS; k++) if (whos[k].ip == ips[i] && now - whos[k].at < WHO_MS) { hears = whos[k].id; both += whos[k].hears == self; }
        whos_give();
        arena_who_write(b, self, hears);
        net_rb_send(ips[i], b, WHO_BYTES);
    }
    if (both != known) fprintf(stderr, "[arena] addresses: %u of the %u games talked to know this one and are known\n", both, n);
    known = both;
}
static u64 mate_fights;   /* (the other fighter's account id in this game's own ring's fight) */
int arena_ring_mate_left(void) {
    static double since;
    u64 s = arena_now();
    if (!s || !mate_fights || !ld64(s + S_SELF) || station_of(s, mate_fights) < STATIONS || station_of(s, ld64(s + S_SELF)) >= STATIONS) { since = 0; return 0; }
    if (since <= 0) since = (double)now_ms();
    return (double)now_ms() - since > 500;
}
int arena_ring_fight(ArenaFight *f) {
    u64 s = arena_now(), self = s ? ld64(s + S_SELF) : 0;
    memset(f, 0, sizeof *f);
    if (!s || !self || arena_max < 2) return 0;
    u32 taking = ld32(s + S_MASKS), ring = ld32(s + S_MASKS + 4), other = arena_opponent(taking, ring, station_of(s, self));
    u64 id = other == NO_GROUP ? 0 : ld64(s + S_LIST + other * STATION + 8);
    static int off = -1;
    if (off < 0) { const char *e = getenv("SSBU_ARENA_RING_RB"); off = e && *e == '0'; }   /* (=0: the game's own netcode in every ring) */
    mate_fights = id;
    if (!id || off) f->why = RBM_WATCHER;
    else {
        whos_take(); f->ip = arena_who_ip(whos, id, self, now_ms()); whos_give();
        f->salt = arena_salt(id, self);
        u32 mine = station_of(s, self);
        f->own = mine > other; f->at[f->own] = (int)mine; f->at[!f->own] = (int)other;
        if (!f->ip) f->why = RBM_NO_ADDRESS;
    }
    fprintf(stderr, "[arena] rollback: taking part %#x, in the ring %#x: %s (the other fighter: station %d)\n", taking, ring,
            off ? "SSBU_ARENA_RING_RB=0" : f->why == RBM_WATCHER ? "somebody looks on" : f->why ? "the other fighter's address is not known both ways" : "nobody looks on", other == NO_GROUP ? -1 : (int)other);
    return 1;
}
#include "gpu_menu.h"
static int rings_install(void);
static void rings_forget(void);
/* Each sixth step: whose word counts, and saying one's own. */
static void rule_step(Cpu *c, u64 step) {
    static u64 self_was, said_at;
    static u32 said, times;
    static int made, heard, one_ring, format_said;
    u64 a = ld64(SESSION_ROOT), b = a ? ld64(a + 8) : 0, s = b ? ld64(b + 0x88) : 0, now = now_ms(), self = s ? ld64(s + S_SELF) : 0;
    if (s && s != step) return;
    if (!s || !self || ld32(s + S_KIND) - 7u > 1u || self != self_was) {
        if (rings_on) { fprintf(stderr, "[arena] rule: this arena is left\n"); rings_forget(); }
        self_was = s && ld32(s + S_KIND) - 7u < 2u ? self : 0;
        rings_on = !split && log_only; arena_max = 1; made = heard = one_ring = format_said = 0; said = times = 0;
        memset(mate, 0, sizeof mate);
        return;
    }
    u32 here = stations_here(s), host = station_of(s, ld64(s + S_LEADER)), max = arena_max;
    int is_host = arena_is_host(s);
    for (u32 i = 0; i < STATIONS; i++) {
        u64 id = ld64(s + S_LIST + i * STATION + 8);
        if (!(here >> i & 1)) mate[i].id = 0;
        else if (mate[i].id != id) { mate[i].id = id; mate[i].since = now; mate[i].says = mate[i].one = 0; mate[i].fresh = 1; }
    }
    if (is_host && !made && !(here & (here - 1)) && here) max = rule_pick;   /* (made here: nobody else yet) */
    if (is_host || host < STATIONS) made = 1;
    if (!is_host && host < STATIONS) {   /* (a host that says nothing is an old game: its arena is the game's own) */
        if (mate[host].says) { max = mate[host].says; heard = 1; }
        else if (!heard || now - mate[host].since > NEW_MS) max = 1;
    }
    if (max != arena_max) {
        if (max > 1 && !rings_install()) { fprintf(stderr, "[arena] rule: NOT ALL HOOKED: one ring\n"); return; }
        arena_max = max;
        if (max > 1) { split = 1; rings_on = 1; }
        fprintf(stderr, "[arena] rule: at most %u fights at once in this arena (%s)\n", max, is_host ? "made here" : "the host's");
        times = 0;
    }
    if (arena_max < 2) return;
    if (is_host) {
        int known = mates_known(s);
        if (known == one_ring) {
            one_ring = !known;
            fprintf(stderr, "[arena] rule: %s\n", one_ring ? "a game here knows nothing of rings: one ring" : "every game here knows rings");
            if (one_ring) menu_toast("One fight at a time for now: a player here has an OpenSmash without \"Max fights at once\"");
        }
        if (ld8(s + S_RING) != 2 && !format_said) { format_said = 1; menu_toast("\"Max fights at once\" is for 1-on-1 arenas: here it is one fight at a time"); }
    }
    who_step(self, now);
    u32 word = arena_max | here << 8 | (u32)(is_host && one_ring) << 24;   /* (again when somebody comes; a few times over, then now and then) */
    if (word != said) { said = word; times = 0; }
    if (ld8(s + S_MATCH_ON) || now - said_at < (times < 5 ? 1000u : 10000u)) return;
    said_at = now; times++;
    u32 mine = station_of(s, self);
    if (mine >= STATIONS) return;
    Cpu after = *c;
    c->x[0] = s + S_LIST; c->x[1] = mine; c->x[2] = 0xff;
    rt_call(c, ARENA_SEND_RECORD);
    *c = after;
    if (is_host) tally_send(c, s);
}

static void arena_line_read(u64 s, ArenaLine *l) {
    u32 here = stations_here(s);
    u64 now = now_ms();
    for (u32 i = 0; i < STATIONS; i++) {
        u64 at = s + S_LIST + i * STATION;
        l->group[i] = ld8(at + 0x64); l->ticket[i] = (i32)ld32(at + 0x6c);
        l->in[i] = (here >> i & 1) && l->group[i] < RINGS && l->ticket[i] >= 0;
        /* (once somebody of a ring is ready, its line's screens show "The battle is about to start": one moved to the
         * other ring then would never leave that window) */
        l->busy[i] = ld32(at + 0x70) != 6 || (turn[i].back_at && now - turn[i].back_at < RESULTS_MS) || (l->in[i] && (watching || l->ticket[i] < LINE_FIRST) && ready_at[l->group[i]] && now - ready_at[l->group[i]] < READY_MS);
        if (arena_is_host(s) && mate_is(s, i, now) == MATE_NEW) l->busy[i] = 1;   /* (not moved before it says it knows rings) */
        l->beaten_by[i] = turn[i].fought ? NO_GROUP : turn[i].beaten_by;
    }
    memcpy(l->left, left, sizeof left);
    l->turn = left_turn;
    memcpy(l->since, since, sizeof since); memcpy(l->fights, fights, sizeof fights);
    memcpy(l->met, met, sizeof met); memcpy(l->last, last_foe, sizeof last_foe); l->mets = mets;
    l->clock = line_clock; l->ring = line_ring(s); l->watch = (u8)!waits_rule(s);
    for (u32 g = 0; g < RINGS; g++) {
        l->locked[g] = ready_at[g] && now - ready_at[g] < READY_MS;
        for (u32 i = 0; i < STATIONS; i++) if (l->in[i] && l->group[i] == g && (ld32(s + S_LIST + i * STATION + 0x70) | 4) == 12) l->locked[g] = 0;   /* (it has begun) */
    }
}
/* (more than one ring for one-on-one fights only: eight players, two a ring) */
/* (only the host judges who is an old game, and says so: the others, going by the maximum alone, drew rings that were not there) */
static u32 rings_now(u64 s) {
    u32 host = station_of(s, ld64(s + S_LEADER));
    return ld8(s + S_RING) != 2 ? 1 : arena_rings_for(arena_max, arena_is_host(s) ? mates_known(s) : host >= STATIONS || !mate[host].one);
}

/* The rings as this game goes by them: the records', but nobody comes into or leaves the own fight's group while it is on. */
static u64 own_moved_at, own_pressed_at;   /* ms: when this player last changed rings; when a ready press in the own ring was last taken in */
static void arena_follow(u64 s) {
    u32 self = station_of(s, ld64(s + S_SELF)), mine = arena_group_of(self);
    int on = ld8(s + S_MATCH_ON);
    for (u32 i = 0; i < STATIONS; i++) {
        u64 at = s + S_LIST + i * STATION;
        u8 g = ld64(at + 8) ? ld8(at + 0x64) : NO_GROUP;
        if (g >= RINGS) g = NO_GROUP;
        if (ld64(at + 8) && waits_out(s) && (g == NO_GROUP || (i32)ld32(at + 0x6c) >= LINE_FIRST)) g = WAITS;
        if (g == arena_ring[i] || (on && (arena_group_of(i) == mine || (g == NO_GROUP ? 0 : g) == mine))) continue;
        fprintf(stderr, "[arena] ring of station %u: %d -> %d\n", i, arena_ring[i] == NO_GROUP ? -1 : arena_ring[i], g == NO_GROUP ? -1 : g);
        if (i == self && g <= WAITS && arena_ring[i] <= WAITS) own_moved_at = now_ms();
        arena_ring[i] = g;
    }
}

#define KEEP_MS 4000u      /* a spot is kept so long for one that has asked and is yet to join */
static void record_to(Cpu *c, u64 s, u32 to) {   /* the own record, to one station or to all (0xff) */
    u32 mine = station_of(s, ld64(s + S_SELF));
    if (mine >= STATIONS) return;
    Cpu after = *c;
    c->x[0] = s + S_LIST; c->x[1] = mine; c->x[2] = to;
    rt_call(c, ARENA_SEND_RECORD);
    *c = after;
}
static void tally_send(Cpu *c, u64 s) {   /* (the host tells everybody everybody's, now and with the rule: a newcomer hears it too, and one it missed comes again) */
    for (u32 i = 0; i < STATIONS; i++) {
        u64 id = ld64(s + S_LIST + i * STATION + 8);
        ArenaTally *t = arena_tally(tally, id);
        if (!t) continue;
        shown[i] = *t;
        tally_say = i + 1;
        record_to(c, s, 0xff);
        tally_say = 0;
    }
}
static void arena_host_turn(Cpu *c, u64 s) {
    u64 now = now_ms(), l = s + S_LIST;
    u32 ring = ld8(s + S_RING), rings = rings_now(s), loser = NO_GROUP, pending = 0, hold = 0, answer = 0, counted = 0;
    if (ring < 2) return;
    for (u32 i = 0; i < STATIONS; i++) {
        u64 at = l + i * STATION;
        u32 state = ld64(at + 8) ? ld32(at + 0x70) : 0, was = turn[i].state;
        int in = (state | 4) == 12, was_in = (was | 4) == 12;
        if (!state) { memset(&turn[i], 0, sizeof turn[i]); memset(left[i], 0, sizeof left[i]); memset(&asked[i], 0, sizeof asked[i]); kept[i] = 0; since[i] = fights[i] = 0; last_foe[i] = 0; for (u32 k = 0; k < STATIONS; k++) met[i][k] = met[k][i] = 0; }
        if (in && !was_in) { last_foe[i] = 0; turn[i].fought = 1; turn[i].reports = 0; turn[i].lost_at = 0; turn[i].back_at = 0; turn[i].beaten_by = NO_GROUP; }
        if (was_in && state == 6) turn[i].back_at = now;
        turn[i].state = state;
    }
    ArenaLine line, before;
    arena_line_read(s, &line);
    for (u32 g = 0; g < RINGS; g++)
        for (u32 k = 0; k < ring; k++) { u32 i = arena_nth(&line, g, k); if (i != NO_GROUP && line.busy[i]) ring_busy_at[g] = now; }
    for (u32 i = 0; i < STATIONS; i++) {
        if (!turn[i].lost_at || !line.in[i]) continue;
        pending = 1;
        u32 fighters = 0, g = line.group[i];
        int free = 1;
        for (u32 k = 0; k < ring; k++) { u32 j = arena_nth(&line, g, k); if (j != NO_GROUP) { fighters |= 1u << j; free &= turn[j].state == 6; } }
        if (spots && now - turn[i].lost_at < SETTLE_MS) for (u32 j = 0; j < STATIONS; j++) free &= !line.in[j] || line.group[j] != g || turn[j].state == 6;   /* (those who looked on are next: back first) */
        if (free && ((turn[i].reports & fighters) == fighters || now - turn[i].lost_at > SETTLE_MS)) { loser = i; break; }
    }
    for (u32 g = 0; spots && !pending && g < rings; g++) {   /* (over, and nobody has named a loser: a tie or No Contest) */
        u32 a = arena_nth(&line, g, 0), b = arena_nth(&line, g, 1);
        if (ring != 2 || a == NO_GROUP || b == NO_GROUP || !turn[a].fought || !turn[b].fought || turn[a].state != 6 || turn[b].state != 6) continue;
        if (!turn[a].back_at || !turn[b].back_at || now - turn[a].back_at < RESULTS_MS || now - turn[b].back_at < RESULTS_MS) continue;
        loser = arena_longest(&line, a, b);
        fprintf(stderr, "[arena] host: no loser in ring %u: station %u has fought longest\n", g, loser);
        break;
    }
    if (pending && loser == NO_GROUP) return;
    before = line;
    for (u32 g = 0; cross.ms && g < rings; g++) {
        u32 other = (g + 1) % rings;
        if (!cross.heard[g]) continue;
        if (!cross.done[g] && now - cross.heard[g] >= cross.ms / 2) {
            u32 who = arena_nth(&line, cross.in ? other : g, ring);
            cross.done[g] = 1;
            fprintf(stderr, "[arena] TEST: ring %u is getting ready and the host has not heard: station %d is moved to ring %u\n", g, who == NO_GROUP ? -1 : (int)who, cross.in ? g : other);
            if (who != NO_GROUP) {
                u32 to = cross.in ? g : other, second = arena_nth(&line, to, 1);
                arena_to_back(&line, who, to);
                if (cross.fight && second != NO_GROUP) arena_to_back(&line, second, to);
                goto apply;
            }
        }
        if (cross.done[g] == 1 && now - cross.heard[g] >= cross.ms) { cross.done[g] = 2; ready_at[g] = now; }
        if (cross.done[g] < 2) return;   /* (nothing else is decided meanwhile) */
    }
    if (loser != NO_GROUP) {   /* (that fight is settled: its people are free) */
        u32 g = line.group[loser], other = arena_nth(&line, g, 0);
        if (other == loser) other = arena_nth(&line, g, 1);
        if (ring == 2 && turn[loser].lost_at && turn[loser].fought && other != NO_GROUP && turn[other].fought && !turn[other].lost_at) {   /* (both were named: nobody's) */
            u64 w = ld64(l + other * STATION + 8), b = ld64(l + loser * STATION + 8);
            counted = (u32)arena_won(tally, w, b);
            if (counted) fprintf(stderr, "[arena] host: station %u (%llx) beat station %u (%llx) in ring %u: %u wins, %u in a row\n", other, (unsigned long long)w, loser, (unsigned long long)b, g, arena_tally(tally, w)->wins, arena_tally(tally, w)->streak);
        }
        turn[loser].lost_at = 0;
        for (u32 i = 0; i < STATIONS; i++) if (line.in[i] && line.group[i] == g) { turn[i].back_at = 0; turn[i].fought = 0; line.busy[i] = turn[i].state != 6; line.beaten_by[i] = turn[i].beaten_by; }
        settled_at[g] = now;
    }
    for (u32 g = 0; g < rings; g++) {
        u64 since = now - settled_at[g];
        int others = since < HOLD_MS;
        for (u32 o = 0; o < rings; o++) others |= o != g && ring_busy_at[o] && now - ring_busy_at[o] < HOLD_MS;
        if (settled_at[g] && others && since < HOLD_MAX) hold |= 1u << g;
    }
    for (u32 i = 0; i < STATIONS; i++) {   /* (a newcomer waited in the first line until it said that it knows rings) */
        if (!mate[i].fresh || !line.in[i] || line.busy[i] || mate_is(s, i, now) != MATE_KNOWS) continue;
        mate[i].fresh = 0;
        if (spots || arena_rank(&line, i) < ring) continue;
        ArenaLine without = line;
        without.in[i] = 0;
        u32 to = arena_join(&without, ring, rings);
        if (to != line.group[i]) arena_to_back(&line, i, to);
    }
    if (spots) {
        for (u32 i = 0; i < STATIONS; i++) if (kept[i] && (line.in[i] || !(stations_here(s) >> i & 1) || now - asked[i].kept_at > KEEP_MS)) kept[i] = 0;
        arena_settle(&line, kept, ring, rings, loser);
        for (;;) {   /* (what was asked, in the order it came) */
            u32 i = NO_GROUP;
            for (u32 k = 0; k < STATIONS; k++) if (asked[k].what && !asked[k].answer && (i == NO_GROUP || asked[k].order < asked[i].order)) i = k;
            if (i == NO_GROUP) break;
            int got = arena_ask(&line, kept, ring, rings, i, asked[i].what);
            asked[i].answer = asked[i].turn << 8 | (u32)got;
            asked[i].kept_at = now;
            answer |= 1u << i;
            fprintf(stderr, "[arena] host: station %u asks for %#x: %s\n", i, asked[i].what, SPOT_WORD[got]);
            arena_settle(&line, kept, ring, rings, NO_GROUP);
        }
        memcpy(since, line.since, sizeof since); memcpy(fights, line.fights, sizeof fights);
        memcpy(met, line.met, sizeof met); memcpy(last_foe, line.last, sizeof last_foe); mets = line.mets;
        line_clock = line.clock;
    } else arena_rotate(&line, ring, rings, loser, hold);
    memcpy(left, line.left, sizeof left);
    left_turn = line.turn;
    if (loser != NO_GROUP) turn[loser].beaten_by = line.beaten_by[loser];
apply:
    for (u32 i = 0; i < STATIONS; i++) {
        if (!line.in[i] || (line.group[i] == before.group[i] && line.ticket[i] == before.ticket[i])) continue;
        fprintf(stderr, "[arena] host: station %u%s: ring %u, ticket %d -> ring %u, ticket %d\n", i, i == loser ? " (lost)" : "", before.group[i], before.ticket[i], line.group[i], line.ticket[i]);
        st32(l + i * STATION + 0x6c, (u32)line.ticket[i]);
        st8(l + i * STATION + 0x64, line.group[i]);
        st64(s + S_CHANGED, ld64(s + S_CHANGED) | 0x2000000ull << i);
        turn[i].placed_at = now;
        Cpu after = *c;
        c->x[0] = l; c->x[1] = i; c->x[2] = 0xff;
        rt_call(c, ARENA_SEND_RECORD);
        *c = after;
    }
    u32 self = station_of(s, ld64(s + S_SELF));
    if (self < STATIONS && answer >> self & 1) my.answered = asked[self].answer & 0xff;
    for (u32 i = 0; i < STATIONS; i++) if (i != self && answer >> i & 1) record_to(c, s, i);
    if (counted) tally_send(c, s);
}

static GuestFn *back_orig, *record_orig;
static void back_hook(Cpu *c) {
    u64 s = arena_session(c->x[0]);
    u32 station = (u32)c->x[1] & 0xff;
    if (!s || station >= STATIONS) { back_orig(c); return; }
    u64 at = c->x[0] + station * STATION;
    if (arena_is_host(s)) {
        u32 from = message_from < STATIONS ? message_from : station_of(s, ld64(s + S_SELF));
        fprintf(stderr, "[arena] host: station %u says station %u goes to the back of the line%s\n", from, station, turn[station].fought ? "" : " (settled already)");
        if (!turn[station].fought || from >= STATIONS) return;
        turn[station].reports |= 1u << from;
        if (!turn[station].lost_at) turn[station].lost_at = now_ms();
        return;
    }
    u8 group = ld8(at + 0x64);
    u32 ticket = ld32(at + 0x6c);
    back_orig(c);   /* (it tells the host) */
    st8(at + 0x64, group); st32(at + 0x6c, ticket);
}
static void record_hook(Cpu *c) {
    mark_heard(c->x[0], (u32)c->x[1] & 0xff, (u32)c->x[2] & 0xffff, c->x[3]);
    u64 s = arena_session(c->x[0]), m = c->x[3], d = m ? ld64(m + 8) : 0;
    u32 from = (u32)c->x[1] & 0xff, who = s && d && ((u32)c->x[2] & 0xffff) == 0xb3 ? ld8(d + 0x78) : NO_GROUP;
    if (who >= STATIONS || from == station_of(s, ld64(s + S_LEADER))) { record_orig(c); }
    else {
        u64 at = c->x[0] + who * STATION, id = ld64(at + 8);
        u8 group = ld8(at + 0x64), says = ld8(d + 0x5c);
        u32 ticket = ld32(at + 0x6c);
        record_orig(c);
        /* (out of the line is the player's own word, unless it was put in it this moment and has not heard) */
        int out = says == NO_GROUP && !(arena_is_host(s) && now_ms() - turn[who].placed_at < 3000);
        if (id && ld64(at + 8) == id && !out) { st8(at + 0x64, group); st32(at + 0x6c, ticket); }
    }
    if (s) { arena_follow(s); arena_look(s, STATIONS, -1); }
}

static void register_hook(Cpu *c) {
    u64 s = arena_session(c->x[0]), request = c->x[2];
    u32 station = (u32)c->x[1] & 0xff;
    if (!s || !request || station >= STATIONS) { register_orig(c); return; }
    u32 asked = ld8(request + 1), group = asked;
    i32 ticket = -1;
    if (split) {   /* (one that is in a line already keeps its ring) */
        ArenaLine line;
        arena_line_read(s, &line);
        u32 rings = rings_now(s);
        if (spots) {
            arena_enter(&line, kept, ld8(s + S_RING), rings, station);
            group = line.group[station]; ticket = line.ticket[station];
        } else if (line.in[station]) group = line.group[station];
        else group = mate_is(s, station, now_ms()) != MATE_KNOWS ? 0 : arena_join(&line, ld8(s + S_RING), rings);
        turn[station].placed_at = now_ms();
    }
    if (split) st8(request + 1, (u8)group);
    u64 l = c->x[0];
    register_orig(c);
    if (split) st8(request + 1, (u8)asked);
    if (ticket >= 0 && ld8(l + station * STATION + 0x64) == group) st32(l + station * STATION + 0x6c, (u32)ticket);   /* (at once, before the game compares them) */
    fprintf(stderr, "[arena] host: a place for station %u: group %u (asked for %#x)\n", station, group, asked);
    if (split) arena_follow(s);
    arena_look(s, STATIONS, -1);
}

static int own_only(u64 s), arena_other(u64 s, u32 station);   /* (below) */
static void in_ring_hook(Cpu *c) {
    u64 s = c->x[0], list = s + S_LIST;
    u32 group = (u32)c->x[1] & 0xff, seat = (u32)c->x[2] & 0xff;
    in_ring_orig(c);
    if (!s || arena_session(list) != s || seat >= 8) return;
    (void)group;   /* (an arena has one table of seats, asked with group 0: the game's own call here does too) */
    Cpu after = *c;
    c->x[0] = list; c->x[1] = 0; c->x[2] = seat;
    rt_call(c, ARENA_SEAT);
    u32 station = c->x[0] ? ld8(c->x[0]) : NO_GROUP;
    *c = after;
    if (station < STATIONS) arena_look(s, station, (int)(c->x[0] & 1));
    if (split && own_only(s) && arena_other(s, station)) c->x[0] = 0;
}

/* ---- a start for one group -------------------------------------------------------------------
 * In the game the arena's host starts every fight: it alone gathers the ready messages, has one match flag (so no
 * second start while it fights) and tells every station. The match's settings and the seats are read from the
 * host's own block (S + 0xa798 + 0x1350 * its station); the masks of 0xc2 say who fights, and each game sets its fight
 * up from the masks it was sent. So, with the switch:
 *   - a group without the host has a starter of its own (arena_leader_of). While that group's game is in the start
 *     code (`within`), the session's leader (S + 0x9ff0) reads as the starter, and the starter's block has been given
 *     the host's seats and rules;
 *   - in there only the own group's stations are ready, in the ring or taking part, and messages go to them alone;
 *   - messages of the other group's fight, its scene and its battle notices are dropped on arrival.
 * What is not a fight's (places, lines, records) stays with the arena's host. */
static GuestFn *count_orig, *takes_orig, *send_all_orig, *ready_orig, *ready_msg_orig, *start_orig, *start2_orig, *message_orig,
               *fight_msg_orig, *scene_msg_orig, *room_msg_orig, *pick_orig, *settings_orig, *end_orig, *token_orig, *chip_orig, *put_token_orig, *awaited_orig, *next_orig, *changed_orig, *waiting_orig, *send_one_orig, *leader_orig, *seat_orig, *step_orig, *who_orig;
static __thread int within, only_own;   /* in the start code; only the own group's stations count */
static __thread u64 host_id, starter_id;

static u64 arena_now(void) {   /* the session, if it is an arena's */
    u64 a = ld64(SESSION_ROOT), b = a ? ld64(a + 8) : 0, s = b ? ld64(b + 0x88) : 0;
    return s && arena_session(s + S_LIST) == s ? s : 0;
}
static void panel_look(u64 s), tokens_look(Cpu *c, u64 s), spots_step(Cpu *c, u64 s);   /* (below) */
static u32 station_of(u64 s, u64 id) {
    for (u32 i = 0; id && i < STATIONS; i++) if (ld64(s + S_LIST + i * STATION + 8) == id) return i;
    return NO_GROUP;
}
static u32 stations_here(u64 s) {
    u32 m = 0;
    for (u32 i = 0; i < STATIONS; i++) if (ld64(s + S_LIST + i * STATION + 8)) m |= 1u << i;
    return m & ld32(s + S_PRESENT);
}

/* SSBU_ARENA_GROUPS_SEATS=1: each change of a seat, as station.number.sum of what it holds, in the blocks of the host (h), the own
 * ring's starter (s) and the match (m), and what made it (tests: two fighters with one number, or a seat gone empty, stop the game). */
static int seats_log;
static void seats_look(u64 s, const char *what, u32 from) {
    static u32 was[3][8];
    static const char *const name[] = { "h", "s", "m" };
    if (!seats_log || !s) return;
    u32 self = station_of(s, ld64(s + S_SELF)), h = arena_is_host(s) ? self : station_of(s, starter_id ? host_id : ld64(s + S_LEADER));
    u32 l = self < STATIONS ? arena_leader_of(arena_group_of(self), h, stations_here(s)) : NO_GROUP;
    for (u32 b = 0; b < 3; b++) {
        u64 at = b == 2 ? s + 0x23738 : (b ? l : h) < STATIONS ? s + S_BLOCKS + (b ? l : h) * BLOCK : 0;
        u32 now[8] = { 0 }, new = 0;
        for (u32 i = 0; at && i < 8; i++) {
            u32 sum = 0;
            for (u32 k = 0; k < SEAT; k += 4) if (k != 8 && k != 0x18) sum = sum * 31 + ld32(at + i * SEAT + k);
            now[i] = (u32)ld8(at + i * SEAT) << 24 | (u32)ld8(at + i * SEAT + 8) << 16 | (sum & 0xffff);
            new |= now[i] != was[b][i];
        }
        if (!new) continue;
        fprintf(stderr, "[arena] seats %s%u, %s %u:", name[b], b == 2 ? 0 : b ? l : h, what, from);
        for (u32 i = 0; i < 8; i++) fprintf(stderr, " %d.%d.%04x%s", (int)(signed char)(now[i] >> 24), (int)(signed char)(now[i] >> 16), now[i] & 0xffff, now[i] != was[b][i] ? "*" : "");
        fprintf(stderr, "\n");
        memcpy(was[b], now, sizeof now);
    }
}

/* (hle_online_delay.c, as a fight's network step begins and when it is cut short) Who has which seat in the host's and the starter's
 * block: station, + 2 (2: a player's), + 8 (its number) and + 0x18 (plays). A player whose seat says anything else is not there. */
void arena_seats_say(const char *when) {
    u64 a = ld64(SESSION_ROOT), b = a ? ld64(a + 8) : 0, s = b ? ld64(b + 0x88) : 0;
    if (!s || !split || ld32(s + S_KIND) - 7u > 1u) return;
    u32 self = station_of(s, ld64(s + S_SELF)), h = station_of(s, starter_id ? host_id : ld64(s + S_LEADER)), l = self < STATIONS ? arena_leader_of(arena_group_of(self), h, stations_here(s)) : NO_GROUP;
    for (u32 k = 0; k < 2; k++) {
        u32 of = k ? l : h;
        if (of >= STATIONS || (k && l == h)) continue;
        fprintf(stderr, "[arena] seats of %s %u, %s:", k ? "the starter" : "the host", of, when);
        for (u32 i = 0; i < 8; i++) { u64 at = s + S_BLOCKS + of * BLOCK + i * SEAT; fprintf(stderr, " %d.%u.%d.%u", (int)(signed char)ld8(at), ld8(at + 2), (int)ld32(at + 8), ld8(at + 0x18)); }
        fprintf(stderr, "\n");
    }
}

/* SSBU_ARENA_TEST_STALE=1..3 (tests; from this game's second fight on): what this game has of its ring's seats is out of date when
 * the start comes: 1 the number a fighter had with the places the other way round, 2 the seat as it was before its last change,
 * 3 no such seat yet. SSBU_ARENA_TEST_FEW_SEATS=1: a start carries only the seats it has changed (as before seats_send). */
static int stale, few_seats, fights_seen;
static u8 seat_now[8][SEAT], seat_before[8][SEAT];   /* (the host's block, by its changes) */
static void stale_look(u64 s, u32 host) {
    if (stale != 2 || host >= STATIONS) return;
    for (u32 i = 0; i < 8; i++) {
        u8 seat[SEAT];
        for (u32 k = 0; k < SEAT; k++) seat[k] = ld8(s + S_BLOCKS + host * BLOCK + i * SEAT + k);
        if (memcmp(seat, seat_now[i], SEAT)) { memcpy(seat_before[i], seat_now[i], SEAT); memcpy(seat_now[i], seat, SEAT); }
    }
}
static void stale_put(u64 s, u32 starter, u32 self) {
    if (!stale || stale > 3 || !fights_seen || self == starter) return;
    for (u32 i = 0; i < 8; i++) {
        u64 at = s + S_BLOCKS + starter * BLOCK + i * SEAT;
        u32 of = ld8(at);
        if (of >= STATIONS || arena_group_of(of) != arena_group_of(self)) continue;
        if (stale == 1 && of == self) st8(at + 8, ld8(at + 8) ? 0 : 1);
        if (stale == 2) for (u32 k = 0; k < SEAT; k++) if (k != 0x18) st8(at + k, seat_before[i][k]);
        if (stale == 3 && of == self) { st8(at, NO_GROUP); for (u32 k = 0; k < 4; k++) st8(at + 8 + k, 0xff); }
        fprintf(stderr, "[arena] TEST: seat %u of station %u is out of date now (%d)\n", i, of, stale);
    }
}

/* The host's seats and rules into the starter's block (the starter's own seat, in its own game, is the newer one). */
static void arena_copy_block(u64 s, u32 host, u32 starter, u32 self) {
    u64 from = s + S_BLOCKS + host * BLOCK, to = s + S_BLOCKS + starter * BLOCK;
    for (u32 seat = 0; seat < 8; seat++) {
        if (self == starter && ld8(from + seat * SEAT) == self) continue;
        u8 plays = ld8(to + seat * SEAT + 0x18);   /* (each game's own note, made at the start: the seat's player plays) */
        for (u32 i = 0; i < SEAT; i += 8) st64(to + seat * SEAT + i, ld64(from + seat * SEAT + i));
        st8(to + seat * SEAT + 0x18, plays);
    }
    for (u32 i = 8 * SEAT; i < 0xfc8; i += 4) {
        if (i >= 0xf90 && i < 0xfa4) continue;   /* (the match's seed and the last stages: the starter draws and sends its own) */
        st32(to + i, ld32(from + i));
    }
    stale_put(s, starter, self);
    seats_look(s, "the copy", starter);
}

/* Runs a piece of the start for this game's group. copy: bring the starter's block up to date first. */
static void arena_within(Cpu *c, GuestFn *f, int copy) {
    u64 s = arena_now();
    u32 self = s ? station_of(s, ld64(s + S_SELF)) : NO_GROUP;
    if (!s || self == NO_GROUP || within) { f(c); return; }
    u64 host = ld64(s + S_LEADER);
    u32 h = station_of(s, host), l = arena_leader_of(arena_group_of(self), h, stations_here(s));
    int swap = h != NO_GROUP && l != NO_GROUP && l != h;
    if (swap) {
        if (copy && !ld8(s + S_MATCH_ON)) arena_copy_block(s, h, l, self);   /* (in a match the starter's own word stands) */
        host_id = host; starter_id = ld64(s + S_LIST + l * STATION + 8);
        st64(s + S_LEADER, starter_id);
    }
    within = 1;
    f(c);
    within = 0;
    if (swap && ld64(s + S_LEADER) == starter_id) st64(s + S_LEADER, host_id);
    starter_id = 0;
}
static void ready_hook(Cpu *c) { arena_within(c, ready_orig, 1); }
static void ready_msg_hook(Cpu *c) { arena_within(c, ready_msg_orig, 1); }
/* The start step looks each frame whether it may go on, and says nothing when it may not: once a ring with both players ready
 * was never started. So what it looks at is told when the wait is over 3 s, and again when that changes. (S + 0x60: the step
 * itself; + 0x30: its follow-up is under way; + 0x70: a request of the session is; + 0x26a34: who is ready; + 0x26918, + 0x26948:
 * work still queued; + 0x210e0 + 0x1e0 * seat: how far that seat's player is: 7 is wanted, and an id, + 0x210c8.) */
#define START_HELD_MS 3000u
static void start_held(u64 s) {
    static u64 since, told;
    u32 ready = ld32(s + 0x26a34), many = 0, busy = 0;
    if (!ld64(s + 0x60)) { since = told = 0; return; }
    for (u32 i = 0; i < 32; i++) many += ready >> i & 1;
    if (many < 2) { since = 0; return; }
    u64 now = rt_now_ns() / 1000000u;
    if (!since) since = now;
    if (now - since < START_HELD_MS) return;
    u64 a = ld64(0x710533a0a0ull), b = a ? ld64(a + 0x30) : 0, d = b ? ld64(b) : 0, table = d ? ld64(d + 0x40) : 0;
    for (u32 i = 0; table && i < 16; i++) busy += ld8(table + 0x28 + 0x20 * i) == 1 && ld64(table + 0x20 + 0x20 * i);
    u64 word = 1ull << 63 | (u64)(ld64(s + 0x30) != 0) << 62 | (u64)(ld32(s + 0x70) & 0xffff) << 32 | busy << 16 | ld8(s + 0x26a60) << 8 | ld8(s + 0x26aa0);
    u32 seats = 0, ids = 0;
    for (u32 i = 0; i < 4; i++) { seats |= (ld32(s + 0x210e0 + 0x1e0 * i) & 0xff) << 8 * i; ids |= (u32)(ld64(s + 0x210c8 + 0x1e0 * i) >> 56 == 0xc1) << i; }
    word ^= (u64)seats << 24 ^ ids ^ (u64)(ld64(s + 0x26918) != 0) << 60 ^ (u64)(ld64(s + 0x26948) != 0) << 61;
    if (word == told) return;
    told = word;
    fprintf(stderr, "[arena] the start is held: queued %d %d, the seats at %08x, ids %#x\n", (int)ld64(s + 0x26918), (int)ld64(s + 0x26948), seats, ids);
    fprintf(stderr, "[arena] the start is held for %u ms: ready %#x, follow-up %s, request %d, others %u, %#x, %#x\n", (u32)(now - since), ready,
            ld64(s + 0x30) ? "under way" : "none", (i32)ld32(s + 0x70), busy, ld8(s + 0x26a60), ld8(s + 0x26aa0));
}
static void start_hook(Cpu *c) { arena_within(c, start_orig, 1); }
static void start2_hook(Cpu *c) { arena_within(c, start2_orig, 0); }

/* The step's wait for "loaded" (message 0xc0) asks for the arena host's word alone (0x1689460), up to 30 s: in the fight
 * of a group without the host nobody gives it. For that part of the step, to its end, the group's starter leads. */
static __thread u64 step_s;
/* What the games of a fight wait for from each other (S + S_WAITS, 12 bytes each: number, what is asked, the stations heard as
 * 16 bits, 0 none / 1 waiting / 2 there / 3 too late): said when one of the first four has changed. */
#define S_WAITS 0x26a78u
static void waits_look(u64 s, const char *what, u32 from) {
    static u64 last[4];
    u64 at = s ? ld64(s + S_WAITS) : 0;
    u32 n = at ? (u32)((ld64(s + S_WAITS + 8) - at) / 12) : 0;
    for (u32 i = 0; i < n && i < 4; i++) {
        u64 v = (u64)ld8(at + 12 * i + 4) << 32 | ld32(at + 12 * i);
        if (v == last[i]) continue;
        last[i] = v;
        fprintf(stderr, "[arena] wait %u, %s %d: number %u, asks %u, heard %#x, state %u (match on %u)\n", i, what, (i32)from, (u32)v & 0xff, (u32)(v >> 8) & 0xff, (u32)(v >> 16) & 0xffff, (u32)(v >> 32), ld8(s + S_MATCH_ON));
    }
}
static int arena_other(u64 s, u32 station);
static int lose_there;   /* (SSBU_ARENA_TEST_LOSE_THERE=1, tests: the first words "there for the sudden death" get lost on the way here) */
/* The own entry i of that list to one station, or to the whole ring (NO_GROUP): marked as a repeat */
static void wait_tell(Cpu *c, u64 s, u32 i, u32 to) {
    u64 at = ld64(s + S_WAITS) + 12 * i;
    u32 self = station_of(s, ld64(s + S_SELF)), here = stations_here(s);
    Cpu after = *c;
    u64 msg = (c->sp - 0x40) & ~0xFull;
    if (self == NO_GROUP) return;
    c->sp = msg;
    for (u32 k = 0; k < 5; k++) st8(msg + k, ld8(at + k));
    st8(msg + 5, WAIT_AGAIN_MARK);
    for (u32 k = 0; k < STATIONS; k++) {
        if (k == self || !(here >> k & 1) || arena_other(s, k) || (to != NO_GROUP && k != to)) continue;
        c->x[0] = s; c->x[1] = k; c->x[2] = 0xc0; c->x[3] = msg; c->x[4] = 6; c->x[5] = 0;
        rt_call(c, ARENA_SEND_ONE);
    }
    *c = after;
}
static u32 waits_of(u64 s) { u64 at = ld64(s + S_WAITS); return at ? (u32)((ld64(s + S_WAITS + 8) - at) / 12) : 0; }
static void waits_again(Cpu *c, u64 s) {
    static u64 since[4], last[4];
    u64 at = ld64(s + S_WAITS), now = now_ms();
    u32 n = waits_of(s), self = station_of(s, ld64(s + S_SELF));
    for (u32 i = 0; i < 4; i++) {
        if (i >= n || self == NO_GROUP || !ld8(s + S_MATCH_ON) || ld8(at + 12 * i + 4) != 1 || !(ld16(at + 12 * i + 2) >> self & 1)) { since[i] = 0; continue; }   /* (not begun here: the own bit is missing) */
        if (!since[i]) { since[i] = last[i] = now; continue; }
        if (!arena_wait_due(ld8(at + 12 * i + 1), 1, now - since[i], now - last[i])) continue;
        last[i] = now;
        fprintf(stderr, "[arena] wait %u: %u ms, heard %#x: said again\n", i, (u32)(now - since[i]), ld16(at + 12 * i + 2));
        wait_tell(c, s, i, NO_GROUP);
    }
}
/* 1: a repeat this game is done with */
static int wait_repeat(Cpu *c, u64 s, u32 from) {
    u64 message = c->x[3], data = message && ld32(message) >= 6 ? ld64(message + 8) : 0;
    if (!data) return 0;
    u32 i = ld8(data);
    if (lose_there && i == 1 && ld8(data + 5) != WAIT_AGAIN_MARK && from != station_of(s, ld64(s + S_SELF))) {
        fprintf(stderr, "[arena] TEST: station %u's word for wait %u (state %u) is lost\n", from, i, ld8(data + 4));
        return 1;
    }
    if (ld8(data + 5) != WAIT_AGAIN_MARK || i >= waits_of(s) || !ld8(s + S_MATCH_ON)) return 0;
    int what = arena_wait_repeat(ld8(ld64(s + S_WAITS) + 12 * i + 4), ld8(data + 4));
    fprintf(stderr, "[arena] wait %u: station %u says it again (state %u), here %u%s\n", i, from, ld8(data + 4), ld8(ld64(s + S_WAITS) + 12 * i + 4), what == 1 ? ": answered" : "");
    if (what == 1) wait_tell(c, s, i, from);
    return what != 0;
}
static void step_hook(Cpu *c) {
    static u32 frame;
    u64 s = c->x[0];
    if (s && s == arena_now()) waits_look(s, "before the step", ~0u);
    step_orig(c);
    if (s && s == arena_now()) waits_look(s, "the step", ~0u);
    if (step_s) {
        step_s = 0;
        within = 0;
        if (ld64(s + S_LEADER) == starter_id) st64(s + S_LEADER, host_id);
        starter_id = 0;
    }
    if (split && s && s == arena_now() && !within) waits_again(c, s);
    if (++frame % 6) return;
    if (!within) rule_step(c, s);
    if (!split) return;
    if (!s || s != arena_now() || within) { if (!within) tokens_look(c, 0); panel_look(0); return; }
    start_held(s);
    if (arena_is_host(s)) { Cpu after = *c; arena_host_turn(c, s); *c = after; }
    arena_follow(s);
    if (spots) spots_step(c, s);
    tokens_look(c, s);
    panel_look(s);
}
static void who_hook(Cpu *c) {
    u64 s = c->x[0];
    if (c->x[30] == ARENA_STEP_WAITS && s && s == arena_now() && !within && !step_s && ld8(s + S_MATCH_ON)) {
        u64 host = ld64(s + S_LEADER);
        u32 self = station_of(s, ld64(s + S_SELF)), h = station_of(s, host);
        u32 l = self == NO_GROUP ? NO_GROUP : arena_leader_of(arena_group_of(self), h, stations_here(s));
        if (h != NO_GROUP && l != NO_GROUP && l != h) {
            host_id = host; starter_id = ld64(s + S_LIST + l * STATION + 8);
            st64(s + S_LEADER, starter_id);
            within = 1; step_s = s;
        }
    }
    who_orig(c);
}

/* 1: the station is of the other group than this game */
static int arena_other(u64 s, u32 station) {
    u32 self = station_of(s, ld64(s + S_SELF));
    return self != NO_GROUP && station < STATIONS && arena_group_of(station) != arena_group_of(self);
}
static int own_only(u64 s) { return within || only_own || ld8(s + S_MATCH_ON); }

static int dropped(Cpu *c, const char *what) {   /* a message of the other group's fight? */
    static u8 said[0x400];
    u64 s = arena_now();
    u32 station = (u32)c->x[1] & 0xff, type = (u32)c->x[2] & 0xffff;
    if (!s || !arena_other(s, station)) return 0;
    if (type < sizeof said && !said[type]) {
        said[type] = 1;
        fprintf(stderr, "[arena] %s message %#x of station %u: the other group's, left out (said once)\n", what, type, station);
    }
    return 1;
}
/* The arena screen's own state, when a message changed it: its step (+ 0x1c8, + 0x1cc) and the ring's (its room + 0x2c0;
 * 5-8: a battle is on). */
static u64 screen_now(u64 screen) {
    u64 a = screen ? ld64(screen + 0x1e8) : 0, room = a ? ld64(a + 0x80) : 0;
    return room ? (u64)(ld32(screen + 0x1c8) & 0xffff) << 48 | (u64)(ld32(screen + 0x1cc) & 0xffff) << 32 | ld32(room + 0x2c0) : 0;
}
static void room_msg_look(Cpu *c) {
    static u64 last;
    u64 screen = c->x[0], message = c->x[3], before = screen_now(screen), data = message ? ld64(message + 8) : 0;
    u32 from = (u32)c->x[1] & 0xff, type = (u32)c->x[2] & 0xffff, bytes = message ? ld32(message) : 0, first = data && bytes >= 4 ? ld32(data) : 0;
    room_msg_orig(c);
    u64 after = screen_now(screen);
    if (after == last && type == 0x193) return;
    fprintf(stderr, "[arena] screen message %#x of station %u (%u bytes, %#x): step %#x/%#x ring %d; before it %#x/%#x %d; at the last one %#x/%#x %d\n", type, from, bytes, first,
            (u32)(after >> 48), (u32)(after >> 32) & 0xffff, (i32)after, (u32)(before >> 48), (u32)(before >> 32) & 0xffff, (i32)before, (u32)(last >> 48), (u32)(last >> 32) & 0xffff, (i32)last);
    last = after;
}
static void fight_msg_hook(Cpu *c) { if (!dropped(c, "fight")) fight_msg_orig(c); }
static void scene_msg_hook(Cpu *c) { if (!dropped(c, "scene")) scene_msg_orig(c); }
static void room_msg_hook(Cpu *c) {   /* 0x190-0x193: a ring's players, who gets ready, who fights, how it goes (0x194: a hello) */
    u32 type = (u32)c->x[2] & 0xffff, from = (u32)c->x[1] & 0xff;
    if (type == 0x190 && from < STATIONS && arena_ring[from] < RINGS) {   /* (READY_MS) */
        u32 g = arena_ring[from];
        if (!cross.ms || cross.done[g] == 2 || cross_begun(g)) ready_at[g] = rt_now_ns() / 1000000u;
        else if (!cross.heard[g]) cross.heard[g] = rt_now_ns() / 1000000u;
    }
    if (type >= 0x190 && type <= 0x193 && dropped(c, "battle notice")) return;
    if (type == 0x190) own_pressed_at = rt_now_ns() / 1000000u;
    room_msg_look(c);
}
static void message_hook(Cpu *c) {
    u32 type = (u32)c->x[2] & 0xffff, from = (u32)c->x[1] & 0xff;
    u64 s = arena_now();
    if (!s || !arena_fight_message(type)) {
        char what[16];
        message_from = from; message_orig(c); message_from = NO_GROUP;
        if (s && type == 0xb6) stale_look(s, station_of(s, ld64(s + S_LEADER)));   /* (none yet: the seats of the next arena come before it says it has rings) */
        if (seats_log) { snprintf(what, sizeof what, "%#x of", type); seats_look(s, what, from); }
        return;
    }
    if (dropped(c, "session")) return;
    if (type == 0xc0 && split && wait_repeat(c, s, from)) return;
    u8 on = ld8(s + S_MATCH_ON);
    arena_within(c, message_orig, 0);   /* (the starter has just sent its seats and rules: the host's may be a round old) */
    fprintf(stderr, "[arena] message %#x of station %u: ready %#x, match on %u -> %u, taking part %#x, in the ring %#x, seats %#x\n", type, from,
            ld32(s + S_READY), on, ld8(s + S_MATCH_ON), ld32(s + S_MASKS), ld32(s + S_MASKS + 4), ld32(s + S_MASKS + 0xc));
    seats_look(s, "a fight's message of", from);
    if (type == 0xc0) waits_look(s, "a message of", from);
    fights_seen += !on && ld8(s + S_MATCH_ON);
}
/* A starter tells its group only the seats its own start has changed. The others have the rest from their own copies of the
 * host's block, and those can be older than the starter's: one player's seat as it was a fight ago, or empty, and that game
 * stops while the fight loads. So the group's seats all go out with every start, ahead of its masks (0xc2). */
#define SEAT_MESSAGE 0x1e8u   /* 0xb6: the seat, whose block, which seat */
static void seats_send(Cpu *c, u64 s, u32 self) {
    u32 here = stations_here(s);
    Cpu after = *c;
    u64 msg = (c->sp - SEAT_MESSAGE - 0x20) & ~0xFull;
    c->sp = msg;
    for (u32 seat = 0; seat < 8; seat++) {
        u64 at = s + S_BLOCKS + self * BLOCK + seat * SEAT;
        u32 of = ld8(at);
        if (of >= STATIONS || !(here >> of & 1) || arena_other(s, of)) continue;
        for (u32 i = 0; i < SEAT_MESSAGE; i += 8) st64(msg + i, 0);
        c->x[0] = msg; c->x[1] = at;
        rt_call(c, ARENA_SEAT_COPY);
        st8(msg + SEAT, (u8)self); st8(msg + SEAT + 1, (u8)seat);
        for (u32 i = 0; i < STATIONS; i++) {
            if (i == self || !(here >> i & 1) || arena_other(s, i)) continue;
            c->x[0] = s; c->x[1] = i; c->x[2] = 0xb6; c->x[3] = msg; c->x[4] = SEAT_MESSAGE; c->x[5] = 0;
            rt_call(c, ARENA_SEND_ONE);
        }
    }
    *c = after;
}
static void send_all_hook(Cpu *c) {
    u64 s = arena_now();
    if (s && ((u32)c->x[1] & 0xffff) == 0xc0) waits_look(s, "told to all", ~0u);
    if (!within || !s || c->x[0] != s) {
        if (s && ((u32)c->x[1] & 0xffff) == 0xc0) fprintf(stderr, "[arena] sending 0xc0 to all\n");
        send_all_orig(c); return;
    }
    Cpu in = *c;
    u32 self = station_of(s, ld64(s + S_SELF)), here = stations_here(s);
    fprintf(stderr, "[arena] sending %#x to the own group's stations\n", (u32)in.x[1] & 0xffff);
    if (((u32)in.x[1] & 0xffff) == 0xc2 && !few_seats && starter_id && self < STATIONS && ld64(s + S_SELF) == starter_id) seats_send(c, s, self);
    for (u32 i = 0; i < STATIONS; i++) {
        if (!(here >> i & 1) || arena_other(s, i) || (i == self && !(in.x[4] & 1))) continue;
        *c = in;
        c->x[1] = i; c->x[2] = in.x[1]; c->x[3] = in.x[2]; c->x[4] = in.x[3]; c->x[5] = i == self;
        rt_call(c, ARENA_SEND_ONE);
    }
}
/* A message to the session's leader goes over the network's own way to the arena's host. So the real host is the
 * leader again for the sending itself, or a message to a group's starter would end up at the host. */
static void send_one_hook(Cpu *c) {
    u64 s = c->x[0];
    int swapped = within && starter_id && s == arena_now() && ld64(s + S_LEADER) == starter_id && starter_id != host_id;
    u32 to = (u32)c->x[1] & 0xff, type = (u32)c->x[2] & 0xffff;
    if (swapped) st64(s + S_LEADER, host_id);
    send_one_orig(c);
    if (type == 0xc0 && !(u32)c->x[0] && to != station_of(s, ld64(s + S_SELF))) fprintf(stderr, "[arena] 0xc0 to station %u: not sent (present %#x)\n", to, ld32(s + S_PRESENT));
    if (swapped && ld64(s + S_LEADER) == host_id) st64(s + S_LEADER, starter_id);
}
static void takes_hook(Cpu *c) {
    u64 s = arena_now();
    if (s && c->x[0] == s && own_only(s) && arena_other(s, (u32)c->x[1] & 0xff)) { c->x[0] = 0; return; }
    takes_orig(c);
}
static void count_hook(Cpu *c) {   /* (it takes group 0 whatever it was asked for, as the line does) */
    u64 s = arena_session(c->x[0]);
    u32 self = s ? station_of(s, ld64(s + S_SELF)) : NO_GROUP;
    if (self == NO_GROUP) { count_orig(c); return; }
    c->x[1] = arena_group_of(self);
    arena_with_view(c, count_orig);
}
static void pick_hook(Cpu *c) { int was = only_own; only_own = 1; pick_orig(c); only_own = was; }
/* A game in a fight reads the settings, the seats and whom to send its inputs to from its own starter's block: asked
 * by the fight's set-up (0x16b6700.., 0x16ba6b0..) or by its network session (0x16c9f80..), while its match is on. */
static int fight_code(u64 s, u64 lr) {
    lr -= 0x7100000000ull;
    return s && ld8(s + S_MATCH_ON) && ((lr >= 0x16b6700 && lr < 0x16b8c00) || (lr >= 0x16ba6b0 && lr < 0x16baaf0) || (lr >= 0x16c9f80 && lr < 0x16d9c70));
}
static void in_fight(Cpu *c, GuestFn *f) {
    if (fight_code(arena_session(c->x[0]), c->x[30])) arena_within(c, f, 0);
    else f(c);
}
static void settings_hook(Cpu *c) { in_fight(c, settings_orig); }
static void leader_hook(Cpu *c) { in_fight(c, leader_orig); }
/* The step's wait for "loaded" wants a word of every seat whose player is in a match, whichever match it is (the calls
 * at 0x1689380 and 0x16893b8): the other group's seats read empty there, or a second fight waits for the first one's
 * players, up to 30 s, and is then cut short. */
/* The set-up of a fight's network step (0x16cad64..) asks here for each fighter's seat, and leaves a fighter out whose seat is
 * empty (+ 0), no player's (+ 2) or not marked as playing (+ 0x18): "not there", and the fight is cut short on its first frame,
 * in both games. Seen in 2 of 5 fights of ring 4, always the ring's starter. The start's own message says who fights: a
 * fighter of it whose seat does not say so gets the seat right here, from the host's block, and a line in the log with what it
 * was. SSBU_ARENA_TEST_STALE=4 (tests): the starter's mark is gone each time. */
#define ARENA_STEP_SEAT 0x71016cae04ull
static void seat_mend(Cpu *c, u64 s, u32 station, u32 seat) {
    u32 self = station_of(s, ld64(s + S_SELF)), h = station_of(s, starter_id ? host_id : ld64(s + S_LEADER));
    if (self == NO_GROUP || station >= 8 || arena_other(s, station) || !(ld32(s + S_MASKS) >> station & 1)) return;
    u32 l = arena_leader_of(arena_group_of(self), h, stations_here(s));
    if (l >= STATIONS || h >= STATIONS) return;
    u64 is = c->x[0], at = s + S_BLOCKS + l * BLOCK + station * SEAT, from = s + S_BLOCKS + h * BLOCK + station * SEAT;
    if (stale == 4 && station == l && is == at) st8(at + 0x18, 0);
    if (ld8(is) == station && ld8(is + 2) == 2 && ld8(is + 0x18)) return;
    fprintf(stderr, "[arena] the fight's set-up: station %u's seat (%u) says %d.%u.%d.%u%s, starter %u, host %u: put right\n", station, seat,
            (int)(signed char)ld8(is), ld8(is + 2), (int)ld32(is + 8), ld8(is + 0x18), is == at ? "" : ", not the starter's own", l, h);
    if (ld8(at) != station || ld8(at + 2) != 2) {
        if (ld8(from) != station || ld8(from + 2) != 2) return;
        for (u32 i = 0; i < SEAT; i += 8) st64(at + i, ld64(from + i));
    }
    st8(at + 0x18, 1);
    c->x[0] = at;
}
static void seat_hook(Cpu *c) {
    u64 lr = c->x[30], l = c->x[0], s = arena_now();
    int waits = (lr == 0x7101689384ull || lr == 0x71016893bcull) && s && l == s + S_LIST && ld8(s + S_MATCH_ON);
    u32 seat = (u32)c->x[2] & 0xff;
    in_fight(c, seat_orig);
    if (lr == ARENA_STEP_SEAT && s && l == s + S_LIST && ld8(s + S_MATCH_ON)) seat_mend(c, s, ld8(c->sp + 0x18), seat);
    if (!waits || !arena_other(s, ld8(c->x[0]))) return;
    c->x[0] = l; c->x[1] = NO_GROUP; c->x[2] = NO_GROUP; c->x[30] = lr;   /* (the game's own empty seat) */
    seat_orig(c);
}
static volatile u32 chip_tag[8];   /* (chip_hook: 1 "Next", 2 none; 0: not known) */
static u64 token_view(u64 screen) { return ld64(ld64(screen + 0x1e8) + 0x80); }
static u32 token_free(u64 view, u32 place, u32 want) {   /* a free spot of the ring (1) or the line (2) */
    u64 at = view + (place == 1 ? 0x4f8 : 0x548), first = ld64(at);
    u32 spots = first ? (u32)((ld64(at + 8) - first) >> 1) : 0;
    u8 taken[32];
    if (spots > 16) spots = 16;
    for (u32 i = 0; i < 2 * spots; i++) taken[i] = ld8(first + i);
    return arena_free_slot(taken, spots, want);
}
/* The screen, set up again after a battle, puts each fighter back on the ring spot it fought from: with two fights, two
 * tokens a spot, and the last one counts as the fighter there. The other group's go into the line. So do those of them who still
 * fight: they come with spot 255, which there is none of, and were not to be seen until they were back. */
static void put_token_hook(Cpu *c) {
    u64 s = arena_now();
    u32 station = (u32)c->x[1] & 0xff, spot;
    if (c->x[30] == 0x71018984c4ull && s && (((u32)c->x[2] & 0xff) == 1 || ((u32)c->x[2] & 0xff) == 2) && arena_other(s, station) &&
        (((u32)c->x[2] & 0xff) == 1 || ((u32)c->x[3] & 0xff) == 0xff) && (spot = token_free(c->x[0], 2, 0)) != NO_GROUP) {
        fprintf(stderr, "[arena] screen set up: station %u is the other group's: from %u/%u to 2/%u\n", station, (u32)c->x[2] & 0xff, (u32)c->x[3] & 0xff, spot);
        c->x[2] = 2; c->x[3] = spot;
    }
    if (station < 8) chip_tag[station] = 0;
    put_token_orig(c);
}
/* The arena's screen as it comes up (screen + 0x231: after a battle; + 0x232: with its result; + 0x233: a No Contest). It
 * then takes each fighter's place from the results table, by its spot in the ring, to a table of its own (RESULT_OF: 8
 * bytes a spot, the place + 1 first, 0: none; and each spot's station). Once, with four fights at once, that table stayed
 * empty on both games of a fight that had gone to its end, places and all: no loser, no win counted. Why is not known. So
 * when the fight was decided (online_fight_decided) and the results table names a first and a second, what is missing is
 * put in from there. */
#define ARENA_SCREEN_UP 0x7101896640ull
#define END_WORD        0x71052E8B41ull
#define RESULT_ROW(i)   (0x71052CC63Aull + (u64)(i) * 0x3860)   /* (2: nobody; + 0x2c: the place, from 0) */
#define RESULT_OF(screen, spot)  ((screen) + 0x204 + 8 * (u64)(spot))
#define RESULT_WHO(screen, spot) ((screen) + 0x224 + (spot))
static int lose_result;   /* (SSBU_ARENA_TEST_NO_RESULT=<n>: at the n-th return that table is emptied) */
static GuestFn *screen_up_orig;
static volatile u64 chip_screen;   /* (the arena's screen, as chip_hook needs it from its first frame on) */
static volatile u32 own_won;   /* (a bit for the station that won the fight just over) */
static volatile u64 returned;   /* (since when a fight's results are up, 0: they are not) */
static void screen_up_hook(Cpu *c) {
    int online_fight_decided(void);
    u64 screen = c->x[0];
    int back = arena_now() && screen && ld8(screen + 0x231);
    u32 with = back ? ld8(screen + 0x232) | ld8(screen + 0x233) << 1 : 0;
    screen_up_orig(c);
    if (!back) return;
    chip_screen = screen;
    own_won = 0;
    returned = now_ms();
    static int returns;
    if (lose_result && ++returns == lose_result) {
        for (u32 k = 0; k < 4; k++) { st64(RESULT_OF(screen, k), 0); st8(RESULT_WHO(screen, k), 0xff); }
        fprintf(stderr, "[arena] TEST: the fight's result is lost\n");
    }
    u8 kind[8], place[8];
    for (u32 i = 0; i < 8; i++) { kind[i] = ld8(RESULT_ROW(i)); place[i] = ld8(RESULT_ROW(i) + 0x2c); }
    int two = arena_two_places(kind, place), decided = online_fight_decided();
    fprintf(stderr, "[arena] back from a fight: its end %u/%u, screen %u; the fight %s, places %s; the ring's results %u %u of stations %d %d\n", ld8(END_WORD), ld8(END_WORD + 1), with,
            decided ? "decided" : "not decided", two ? "first and second" : "not two", ld8(RESULT_OF(screen, 0)), ld8(RESULT_OF(screen, 1)), (int8_t)ld8(RESULT_WHO(screen, 0)), (int8_t)ld8(RESULT_WHO(screen, 1)));
    for (u32 i = 0; two && decided && i < 8; i++) if (kind[i] != 2 && !place[i]) own_won = 1u << i;
    if (!two || !decided || !rings_on || (ld8(RESULT_OF(screen, 0)) && ld8(RESULT_OF(screen, 1)))) return;
    for (u32 i = 0; i < 8; i++) {
        u32 spot = ld8(RESULT_ROW(i) + 0xa) - 1u;
        if (kind[i] == 2 || spot > 1) continue;
        st8(RESULT_OF(screen, spot), place[i] + 1); st8(RESULT_OF(screen, spot) + 1, ld8(RESULT_ROW(i) + 0x2d) + 1);
        st32(RESULT_OF(screen, spot) + 4, place[i] == 0);   /* (won in a row, as the game's screen says it) */
        st8(RESULT_WHO(screen, spot), (u8)i);
    }
    fprintf(stderr, "[arena] back from a fight: the ring's results were missing: put in, %u %u of stations %u %u\n", ld8(RESULT_OF(screen, 0)), ld8(RESULT_OF(screen, 1)), ld8(RESULT_WHO(screen, 0)), ld8(RESULT_WHO(screen, 1)));
}
/* It then waits for a word of all who were in a battle at that moment. The other group's words are left out here (0x193),
 * so when both fights end together it would wait for ever: only the own group is waited for. */
static void awaited_hook(Cpu *c) {
    u64 s = arena_now();
    u32 self = s ? station_of(s, ld64(s + S_SELF)) : NO_GROUP;
    if (self != NO_GROUP) c->x[0] = arena_group_mask((u32)c->x[0], arena_group_of(self));
    awaited_orig(c);
}
static void next_hook(Cpu *c) {
    static u32 given[3];
    u64 lr = c->x[30], view = c->x[0];
    u32 loop = lr == 0x710188c498ull ? 0 : lr == 0x710188c588ull ? 1 : lr == 0x710188c774ull ? 2 : 3, want = (u32)c->x[1] & 0xff, from = (u32)c->x[2] & 0xff;
    if (loop == 3 || !arena_now()) { next_orig(c); return; }
    if (loop == 0 && from == 1) memset(given, 0, sizeof given);   /* (the first loop's first question: always asked first) */
    u8 place[TOKENS], spot[TOKENS];
    for (u32 i = 0; i < TOKENS; i++) { place[i] = ld8(view + 0xaf8 + 0x1e8 * i); spot[i] = ld8(view + 0xaf9 + 0x1e8 * i); }
    u32 before = given[loop], all = 0, again = arena_next_token(&all, place, spot, want, from);
    c->x[0] = arena_next_token(&given[loop], place, spot, want, from);
    if (again < TOKENS && before >> again & 1)
        fprintf(stderr, "[arena] screen: loop %u would have been given station %u again (place %u, spot %u); given %u instead\n", loop + 1, again, want, spot[again], (u32)c->x[0]);
}
static u32 token_groups(u64 s, u32 self, u8 *group, i32 *ticket);   /* (below) */
static u64 room_screen;   /* (above too) the arena's screen, as its tokens were last asked for; 0 while another scene may be up */
static int token_trade(u64 s, u64 view, u32 self, u32 own, const u8 *group, const i32 *ticket, u32 station, u32 place, u32 spot) {
    u64 at = view + (place == 1 ? 0x4f8 : 0x548), first = ld64(at);
    u32 spots = first ? (u32)((ld64(at + 8) - first) >> 1) : 0, right[STATIONS], slot;
    u8 taken[32];
    if (spots > 16) spots = 16;
    for (u32 i = 0; i < 2 * spots; i++) taken[i] = ld8(first + i);
    for (u32 i = 0; i < STATIONS; i++) {
        right[i] = 0;
        if (group[i] == NO_GROUP) continue;
        u32 to = arena_token_place(arena_other(s, i), arena_rank_of(group, ticket, i, arena_group_of(self), line_ring(s)), own, ld8(s + S_RING), &slot);
        right[i] = to | slot << 8;
    }
    u32 who = arena_spot_holder(taken, spots, spot, place, right);
    if (who == NO_GROUP || who == station) return 0;
    st16(first + 2 * spot, 0);
    fprintf(stderr, "[arena] screen: every spot is taken: station %u takes %u/%u from station %u\n", station, place, spot, who);
    return 1;
}
static void token_hook(Cpu *c) {
    u64 s = arena_now();
    room_screen = chip_screen = c->x[0];
    u32 station = (u32)c->x[1] & 0xff, place = (u32)c->x[2] & 0xff;
    u32 self = s ? station_of(s, ld64(s + S_SELF)) : NO_GROUP;
    if (self != NO_GROUP && station < STATIONS && (place == 1 || place == 2)) {
        i32 mine = (i32)ld32(s + S_LIST + station * STATION + 0x6c);
        u32 slot;
        u8 group[STATIONS];
        i32 ticket[STATIONS];
        u32 own = token_groups(s, self, group, ticket);
        if (mine >= 0) {
            u32 to = arena_token_place(arena_other(s, station), arena_rank_of(group, ticket, station, arena_group_of(self), line_ring(s)), own, ld8(s + S_RING), &slot);
            static u32 told[STATIONS], stuck[STATIONS];   /* (asked many times a second: said when it changes) */
            u32 now_at = place | ((u32)c->x[3] & 0xff) << 8 | to << 16 | slot << 24;
            if (told[station] != now_at) { told[station] = now_at; fprintf(stderr, "[arena] screen: station %u at %u/%u -> %u/%u\n", station, place, (u32)c->x[3] & 0xff, to, slot); }
            /* A taken spot moves nobody. After a battle the screen empties the winners' stand one token at a time until none
             * is left on it: only a free spot may be named there (else the game's own choice stands). And to swap two in the
             * ring the game first asks one back into the line: then it goes there, or the two would keep their spots and
             * the games of a pair, each with an order of its own, would call every start off. */
            int loop = c->x[30] - 0x710188c490ull < 0x4d0;
            u32 wanted = slot, at = to;
            if (loop || place == 2 || to == 1) {
                u32 had = station < TOKENS ? ld16(token_view(c->x[0]) + 0xaf8 + 0x1e8 * station) : 0;
                if (had != (to | slot << 8)) slot = token_free(token_view(c->x[0]), to, slot);
                if (!loop && slot != wanted) { to = 2; slot = token_free(token_view(c->x[0]), to, 0); }
                u32 moved = at | wanted << 8 | to << 16 | slot << 24;
                if (slot != NO_GROUP && (slot != wanted || to != at) && stuck[station] != moved) fprintf(stderr, "[arena] screen: spot %u/%u is taken or missing; station %u gets %u/%u\n", at, wanted, station, to, slot);
                if (slot == NO_GROUP && token_trade(s, token_view(c->x[0]), self, own, group, ticket, station, at, wanted)) { to = at; slot = wanted; }
                stuck[station] = moved;
                if (slot == NO_GROUP) { token_orig(c); return; }
            }
            c->x[2] = to; c->x[3] = slot;
        }
    }
    token_orig(c);
}
/* The screen turns to "Battle in progress" when any station's record says it is in a match (state 8 or 12), unless it
 * shows a battle already (screen + 0x24e). For a station of the other group it is told that, for the call only. */
static void changed_hook(Cpu *c) {
    u64 s = arena_now(), screen = c->x[0] ? ld64(c->x[0] + 8) : 0;
    u32 station = c->x[1] ? ld8(c->x[1]) : NO_GROUP;
    if (!s || !screen || !arena_other(s, station) || (ld32(s + S_LIST + station * STATION + 0x70) | 4) != 12 || ld8(screen + 0x24e)) { changed_orig(c); return; }
    st8(screen + 0x24e, 1);
    changed_orig(c);
    st8(screen + 0x24e, 0);
}
/* A waiting ring takes the button only when all players with a token (room + 0xafc + 0x1e8 * station) are back in the
 * arena, so one fight would hold up the other ring. The other group's tokens do not count, for the call only. */
#define TOKEN(i) (0xafc + (u64)(i) * 0x1e8)
static void waiting_hook(Cpu *c) {
    u64 s = arena_now(), room = c->x[0];
    u8 was[8] = { 0 };
    int look = s && room && ld32(room + 0x2c4);   /* (its first frame sets the ring up, with all tokens) */
    for (u32 i = 0; look && i < 8; i++)
        if (arena_other(s, i) && (was[i] = ld8(room + TOKEN(i)))) st8(room + TOKEN(i), 0);
    waiting_orig(c);
    for (u32 i = 0; look && i < 8; i++)
        if (was[i] && !ld8(room + TOKEN(i))) st8(room + TOKEN(i), was[i]);
}
/* (each one's group as the rings are played by, and how many places the own one's line takes) */
static u32 token_groups(u64 s, u32 self, u8 *group, i32 *ticket) {
    u32 mine = arena_group_of(self), own = 0, hold = 0, behind = 0, ring = line_ring(s);
    for (u32 i = 0; i < STATIONS; i++) {
        u64 at = s + S_LIST + i * STATION;
        ticket[i] = (i32)ld32(at + 0x6c);
        group[i] = !ld64(at + 8) || ld8(at + 0x64) == NO_GROUP || ticket[i] < 0 ? NO_GROUP : (u8)arena_group_of(i);
        if (group[i] != mine) continue;
        own++;
        if (ticket[i] < LINE_FIRST) hold++; else behind++;
    }
    return own + (behind && hold < ring ? ring - hold : 0);
}
/* The game moves a token only when its own player's record changes, and moves nobody to a taken spot. When someone comes
 * from the other ring that is not enough: all of the own ring may stand elsewhere now. So while the arena waits for a
 * fight, a token that is not where its player's ticket says for half a second is looked at again (its "changed" bit). */
static int arena_screen_up(void);
#define ARENA_CALL_OFF 0x7101891fd0ull   /* (screen, stations, set the ring's size again): a start under way is called off */
#define SCREEN_STARTING 0x24du            /* everybody is ready */
#define SCREEN_CALLED_OFF 0x24fu          /* and it has been called off: not again until the next time */
static void start_look(Cpu *c, u64 view) {
    static u32 last;
    static u64 lost_for;
    u64 screen = room_screen, now = now_ms();
    u32 state = ld32(view + 0x2c0), word = state | (u32)ld8(screen + SCREEN_STARTING) << 8 | (u32)ld8(screen + SCREEN_CALLED_OFF) << 16;
    if (word != last && own_moved_at && now - own_moved_at < 20000u)
        fprintf(stderr, "[arena] screen: ring state %u, everybody ready %u, called off %u, %u ms after the move\n", state, word >> 8 & 0xff, word >> 16, (u32)(now - own_moved_at));
    last = word;
    if (cross.lost && own_moved_at && lost_for != own_moved_at && state >= 2 && state <= 4 && own_pressed_at <= own_moved_at) {
        lost_for = own_moved_at;
        st8(screen + SCREEN_CALLED_OFF, 1);
        fprintf(stderr, "[arena] TEST: the game's calling off is lost (ring state %u)\n", state);
    }
    if (cross.keep || !arena_start_is_stale(now, own_moved_at, own_pressed_at, state)) return;
    own_moved_at = 0;
    fprintf(stderr, "[arena] screen: the old ring's start is still up (ring state %u): called off\n", state);
    Cpu after = *c;
    st8(screen + SCREEN_CALLED_OFF, 0);
    c->x[0] = screen; c->x[1] = 0; c->x[2] = 0;
    rt_call(c, ARENA_CALL_OFF);
    *c = after;
}
/* The player's own spot (the game's thread): what the picker asked for goes to the host, and its answer is told. Who is in no
 * line joins as by putting the token in the ring: main+0x1693ef0 (S, a request of 0x25 bytes: any group, no seat). That is
 * asked for by itself: a newcomer gets a spot, and one that was put out (a start not confirmed in time, or the token taken out
 * of the ring) goes to the spectators. */
#define ARENA_JOIN  0x7101693ef0ull
#define COME_MS 2500u
static void name_of(u64 s, u32 station, char out[48]);
static struct { volatile u32 at; volatile u64 until; } set_down;   /* the slot this player's chip was last set in, 1 + ring * 2 + seat; until: before the host has answered */
static int came;
static void spots_step(Cpu *c, u64 s) {
    static u64 out_at;
    static u32 told;
    static int looked_on, waited;
    u64 now = now_ms();
    u32 self = station_of(s, ld64(s + S_SELF)), want = __atomic_exchange_n(&my.want, 0, __ATOMIC_ACQ_REL);
    if (self >= STATIONS) return;
    ArenaLine l;
    arena_line_read(s, &l);
    u32 has = arena_spot_of(&l, self), other = NO_GROUP;
    if (has != NO_GROUP && !arena_holds(&l, self)) for (u32 i = 0; i < STATIONS; i++) if (i != self && arena_spot_of(&l, i) == has) other = i;
    if (other != NO_GROUP && !told) {
        char name[48], t[160];
        name_of(s, other, name);
        snprintf(t, sizeof t, "%s is waiting for you in Ring %u: you play after this fight", name, has + 1);
        menu_toast(t);
        fprintf(stderr, "[arena] spot: %s\n", t);
    }
    told = other != NO_GROUP;
    if (ld8(s + S_MATCH_ON)) { out_at = 0; return; }
    int in = l.in[self], free = ld32(s + S_LIST + self * STATION + 0x70) == 6 && !(in && (watching || arena_holds(&l, self)) && l.locked[l.group[self]]);
    if (in) came = 1;
    if (in || want || my.what || !arena_screen_up() || rings_now(s) < 2) out_at = 0;
    else if (!out_at) out_at = now;
    else if (now - out_at >= COME_MS && (watching || !came)) { want = came ? ASK_SECTION : ASK_COME; out_at = 0; }
    int sits = watching ? in && has == NO_GROUP && !arena_next(&l, self) && rings_now(s) > 1 : out_at && came && now - out_at >= COME_MS;
    if (sits && !looked_on) menu_toast(watching ? "You are with the spectators. To play: ZL, then a free spot or \"play next\"" : arena_board_ready() ? "Pick up your chip and set it in the arena" : "You are out of your spot. To play: ZL, then pick a ring");
    int next_up = !watching && in && has == NO_GROUP && rings_now(s) > 1;
    if (next_up && !waited) menu_toast("Every spot is taken: you play next, after a fight");
    waited = next_up;
    looked_on = sits;
    if (want && in && !free) { menu_toast("Your ring is getting ready: you can move after this fight"); return; }
    if (want) {
        my.turn = my.turn % 255 + 1; my.what = want; my.answered = 0; my.tries = 0; my.at = 0; my.join = !in;
        fprintf(stderr, "[arena] spot: asking for %#x (%s)\n", want, in ? "in the arena's line" : "not in it yet");
        if (arena_is_host(s)) { asked[self].turn = my.turn; asked[self].what = want; asked[self].order = ++ask_order; asked[self].answer = 0; }
    }
    if (!my.what) return;
    if (!my.answered) {
        if (arena_is_host(s) || now - my.at < 1000) return;
        if (my.tries++ == 5) { my.what = 0; menu_toast("The arena's host did not answer"); return; }
        my.at = now;
        record_to(c, s, 0xff);
        return;
    }
    u32 got = my.answered, what = my.what, ring = (what >= ASK_WATCH ? what - ASK_WATCH : what - ASK_RING) + 1;
    my.what = my.answered = 0;
    fprintf(stderr, "[arena] spot: the host says %s\n", got <= SPOT_PAIRED ? SPOT_WORD[got] : "?");
    if (got != SPOT_YOURS) {
        char t[120];
        set_down.until = 0;   /* (the chip goes back) */
        if (got == SPOT_PAIRED) snprintf(t, sizeof t, "You have an opponent here: go to the spectators first (X)");
        else if (what >= ASK_SECTION) snprintf(t, sizeof t, "You can move after this fight");
        else snprintf(t, sizeof t, got == SPOT_TAKEN ? "Ring %u: both spots are taken" : got == SPOT_BUSY ? "Ring %u is busy right now" : "Ring %u is not open", ring);
        menu_toast(t);
        return;
    }
    if (what >= ASK_WATCH && what < ASK_SECTION) {   /* (a game enters a fight at its start alone: all games there load it together) */
        char t[120];
        u32 on = 0;
        for (u32 i = 0; i < STATIONS; i++) on |= arena_holds(&l, i) && l.group[i] == ring - 1 && (ld32(s + S_LIST + i * STATION + 0x70) | 4) == 12;
        snprintf(t, sizeof t, on ? "Ring %u is fighting already: you will watch its next fight" : "You will watch Ring %u's next fight", ring);
        if (has != ring - 1) menu_toast(t);
    }
    if (!my.join || in) return;
    Cpu after = *c;
    u64 req = c->sp - 0x100;
    for (u32 i = 0; i < 0x28; i += 8) st64(req + i, 0);
    st8(req, 0xff); st8(req + 2, 0xff); st8(req + 3, 1);
    c->sp -= 0x200; c->x[0] = s; c->x[1] = req;
    rt_call(c, ARENA_JOIN);
    fprintf(stderr, "[arena] spot: joined (%#x)\n", (u32)c->x[0]);
    *c = after;
}
static void tokens_look(Cpu *c, u64 s) {
    static u64 wrong_at[TOKENS];
    static u32 asked;
    u64 view = 0, now = now_ms();
    u32 self = s ? station_of(s, ld64(s + S_SELF)) : NO_GROUP, again = 0, ring_state;
    if (self == NO_GROUP || ld8(s + S_MATCH_ON) || !arena_screen_up()) { room_screen = 0; return; }
    if (!room_screen || !kernel_read64(room_screen + 0x1e8, &view) || !view || !kernel_read64(view + 0x80, &view) || !view) return;
    start_look(c, view);
    ring_state = ld32(view + 0x2c0);
    ArenaLine l;
    arena_line_read(s, &l);
    u8 group[STATIONS];
    i32 ticket[STATIONS];
    u32 own = token_groups(s, self, group, ticket);
    for (u32 i = 0; i < TOKENS; i++) {
        u64 at = view + 0xaf8 + 0x1e8 * i;
        u32 slot, to = l.in[i] ? arena_token_place(arena_other(s, i), arena_rank_of(group, ticket, i, arena_group_of(self), l.ring), own, ld8(s + S_RING), &slot) : 0;
        if (ring_state < 1 || ring_state > 4 || !l.in[i] || !ld8(at + 4) || ld32(s + S_LIST + i * STATION + 0x70) != 6 || (ld8(at) == to && ld8(at + 1) == slot)) { wrong_at[i] = 0; continue; }
        if (!wrong_at[i]) { wrong_at[i] = now; continue; }
        if (now - wrong_at[i] < 500) continue;
        wrong_at[i] = now;
        again |= 1u << i;
        if (asked++ < 200) fprintf(stderr, "[arena] screen: station %u stands at %u/%u, not %u/%u: looked at again (ring state %u, fighter %s)\n", i, ld8(at), ld8(at + 1), to, slot, ring_state,
                                   ld64(view + 0x968 + 0x1e8 * i) >> 56 == 0xc1 && ld64(view + 0x968 + 0x1e8 * i) << 24 ? "known" : "NOT KNOWN");
    }
    if (again) st64(s + S_CHANGED, ld64(s + S_CHANGED) | (u64)again << 25);
}
/* ---- the rings, on the screen ------------------------------------------------------------------
 * OpenSmash's own panel (gpu_overlay.c draws it with arena_panel_draw), on the arena's screen only: the game's screen
 * shows one ring. It lists every ring with its two spots, and the line; ZL makes it the picker (arena_rule_pad). Names are the ones in the stations' records (+ 0x38, UTF-16). The game's thread writes the texts, the
 * presenting thread draws them. */
#include "gpu_overlay.h"
#include "ui_utf8.h"
#define S_NAME 0x38u
#define ROOM_SCENE_1 0x654d656e696c6e4full   /* "OnlineMe" */
#define ROOM_SCENE_2 0x536d6f6f5265656cull   /* "leeRoomS": the arena's screen; its fights have other scenes */
#define RULE_SCENE "OnlineMeleeRoomTopScene"
#define SCENE_ROOT 0x710523cd78ull           /* (hle_fight_test.c scene_name) */
enum { RING_EMPTY, RING_ALONE, RING_FULL, RING_READY, RING_FIGHT, RING_AWAY, RING_OVER };
typedef struct Panel { u32 on, in, own, next, seen, busy, players, mine, over, won; u8 seat[RINGS][2], wait[8]; u8 wins[8], streak[8];   /* (busy: this player is getting ready or fights; mine: the own slot, 1 + ring * 2 + seat; seat, wait: stations + 1) */
     struct { char spot[2][80]; u32 state, own; } of[RINGS]; char line[200]; struct { char name[80]; u32 own; } watch[8]; } Panel;   /* (over: back from a fight, its results are up: everybody where they were before it, won: who has won since; on: how many; in: this player has a spot or looks on; own: is with the spectators; next: and plays next; seen: how many are there) */
static Panel panel[2];
static volatile u32 panel_at;   /* the one to draw; the other one is written */

static int arena_screen_up(void) {
    u64 q, x, p, a, b;
    return kernel_read64(SCENE_ROOT, &q) && q && kernel_read64(q + 0x20, &x) && x && kernel_read64(x + 0x60, &p) && p &&
           kernel_read64(p + 0x10, &a) && kernel_read64(p + 0x18, &b) && a == ROOM_SCENE_1 && b == ROOM_SCENE_2;
}
static void name_of(u64 s, u32 station, char out[48]) {
    size_t k = 0;
    u64 at = s + S_LIST + station * STATION + S_NAME;
    for (u32 i = 0; i < 10; i++) {
        u32 ch = ld16(at + 2 * i);
        if (!ch) break;
        if (ch >= 0xd800 && ch < 0xe000) ch = '?';
        if (ch < 0x80) out[k++] = (char)ch;
        else if (ch < 0x800) { out[k++] = (char)(0xc0 | ch >> 6); out[k++] = (char)(0x80 | (ch & 63)); }
        else { out[k++] = (char)(0xe0 | ch >> 12); out[k++] = (char)(0x80 | (ch >> 6 & 63)); out[k++] = (char)(0x80 | (ch & 63)); }
    }
    out[k] = 0;
}
static const char *const RING_WORD[] = { "Free", "Waiting for an opponent", "Ready to start", "Getting ready", "Fighting now", "One is still watching", "Fight over" };
/* ---- the chips and the slots -------------------------------------------------------------------
 * On an arena with more than one ring the game's own chips stand in the slots of the rings (gpu_arena_board.c draws those):
 * two for each ring, on the mat. A chip's place each frame is its spot in the screen's layout plus an offset of its own
 * (chip + 0x160), and it glides there: so the offset is all that is set here, and the game's own spots stay what they were for its
 * code. Picking up and carrying the own chip is the game's too (chip + 0x184: it is held, at the hand's place). */
static struct { float x, y; } chip_to[8];   /* (in the layout's own measure: from the middle, up) */
static volatile u32 chip_placed, chip_next;   /* (a bit for each station: it has a place of ours; it is the next to play) */
static volatile u32 chip_self = NO_GROUP;
static volatile u32 way_new;   /* (another player has this station now) */
static struct { volatile int held; volatile float x, y, from_x, from_y; volatile u64 back, moved, seen; volatile u32 on, still, went; } hand;   /* (x, y: on the screen; from: where the chip was; back: since when it is being put back; on: the game shows it, no menu is open; still: a question has the stick, until it moves again) */
static int slots_up(const Panel *p) { return p->on > 1 && spots && !watching && !p->busy && arena_board_ready(); }
static void chips_place(const Panel *p, u32 self) {
    u32 have = 0, next_up = 0;
    if (p->on > 1 && spots && !watching && arena_board_ready()) {
        u64 now = now_ms();
        for (u32 g = 0; g < p->on; g++)
            for (u32 n = 0; n < 2; n++) {
                u32 i = p->seat[g][n] - 1u, at = g * 2 + n;
                float x, y;
                if (i >= 8) continue;
                if (i == self && now < set_down.until) at = set_down.at - 1;   /* (the host has not answered yet) */
                arena_slot_place(p->on, at >> 1, at & 1, &x, &y);
                chip_to[i].x = x - 960; chip_to[i].y = 540 - y;
                have |= 1u << i;
            }
        for (u32 k = 0; k < p->seen && k < 6; k++) {   /* (who waits: on the walkway, the next one first) */
            u32 i = p->wait[k] - 1u;
            if (i >= 8) continue;
            float x, y;
            arena_wait_place(p->seen, k, &x, &y);
            chip_to[i].x = x - 960; chip_to[i].y = 540 - y;
            have |= 1u << i;
            if (!k) next_up |= 1u << i;
        }
    }
    static u64 whose[8];
    u64 s = arena_now();
    for (u32 i = 0; s && i < 8; i++) { u64 id = ld64(s + S_LIST + i * STATION + 8); if (id != whose[i]) { whose[i] = id; way_new |= 1u << i; } }
    chip_next = next_up;
    chip_self = self;
    __atomic_store_n(&chip_placed, have, __ATOMIC_RELEASE);
}
/* Back from a fight the game shows its two fighters and the result, and only then the arena. Here all the rings are there at once,
 * everybody in the slot they had before the fight (before), and with the results gone all go to their new ones together. */
static Panel before;
static u64 kept_id[8];
static volatile u64 ring_seen;   /* (chip_hook: when the arena was last up without a fight or its results) */
static void panel_return(u64 s, Panel *p, u8 *sat) {
    static u32 fought;   /* (the rings seen fighting since this return: their win comes a moment after their players) */
    u64 now = now_ms();
    if (now - ring_seen < 300 || now - returned > 20000) returned = 0;
    if (p->on < 2 || !spots || watching) return;
    if (!returned) {
        if (now - ring_seen >= 300) return;   /* (a fight is about to be on, or the arena not yet up) */
        before = *p; fought = 0;
        for (u32 i = 0; i < 8; i++) kept_id[i] = ld64(s + S_LIST + i * STATION + 8);
        return;
    }
    if (before.on != p->on) return;
    Panel h = *p;
    h.over = 1; h.busy = 0; h.mine = before.mine; h.seen = 0;
    memset(h.wait, 0, sizeof h.wait);
    memset(sat, 0, STATIONS);
    for (u32 i = 0; i < 8; i++) if (p->wins[i] > before.wins[i] && kept_id[i] == ld64(s + S_LIST + i * STATION + 8)) h.won |= 1u << i;
    h.won |= own_won;
    for (u32 g = 0; g < h.on; g++) {
        u32 n = 0, fight = 0, won = 0;
        for (u32 k = 0; k < 2; k++) {
            u32 i = before.seat[g][k] - 1u;
            if (i < 8 && kept_id[i] != ld64(s + S_LIST + i * STATION + 8)) i = NO_GROUP;
            h.seat[g][k] = i < 8 ? (u8)(i + 1) : 0;
            memcpy(h.of[g].spot[k], before.of[g].spot[k], sizeof h.of[g].spot[k]);
            if (i >= 8) continue;
            n++;
            fight += (ld32(s + S_LIST + i * STATION + 0x70) | 4) == 12;
            won |= h.won >> i & 1;
            sat[i] = (u8)(1 + g * 2 + k);   /* (who stays in a ring stays on that side) */
        }
        h.of[g].own = before.of[g].own;
        if (fight) fought |= 1u << g;
        h.of[g].state = before.of[g].own || won || (!fight && fought >> g & 1) ? RING_OVER : fight ? RING_FIGHT : n;
    }
    for (u32 k = 0; k < before.seen && k < 8; k++) {
        u32 i = before.wait[k] - 1u;
        if (i < 8 && kept_id[i] == ld64(s + S_LIST + i * STATION + 8)) h.wait[h.seen++] = (u8)(i + 1);
    }
    *p = h;
}
static float ldf(u64 at) { u32 v = ld32(at); float f; memcpy(&f, &v, 4); return f; }
static void stf(u64 at, float f) { u32 v; memcpy(&v, &f, 4); st32(at, v); }
/* Where each chip is on its way (in the layout's measure). The game's own glide is over in a few frames, and a chip at rest jumps: so
 * each frame it is put where it should be by then. All that move start together, once nobody's place has changed for a moment. */
static struct { int on, go; float x, y, fx, fy, tx, ty; u64 at; } way[8];
static u64 way_changed;
static volatile u32 way_mask;   /* (who is on the move) */
static void chip_way(u32 i, float tx, float ty, int at_once, const float *from) {   /* (from: where a newcomer's chip is now, NULL: not shown yet) */
    u64 now = now_ms();
    if (__atomic_fetch_and(&way_new, ~(1u << i), __ATOMIC_RELAXED) >> i & 1) way[i].on = 0;
    if (!way[i].on) { way[i].on = 1; way[i].go = 0; way[i].x = way[i].tx = from ? from[0] : tx; way[i].y = way[i].ty = from ? from[1] : ty; }
    if (way[i].tx != tx || way[i].ty != ty) { way[i].tx = tx; way[i].ty = ty; way[i].go = 1; way_changed = now; }
    if (way[i].go == 1 && (at_once || now - way_changed >= 120)) { way[i].go = 2; way[i].fx = way[i].x; way[i].fy = way[i].y; way[i].at = now; }
    if (way[i].go == 2) {
        arena_glide(way[i].fx, way[i].fy, tx, ty, now - way[i].at, &way[i].x, &way[i].y);
        if (now - way[i].at >= GLIDE_MS) way[i].go = 0;
    }
    if (way[i].go) __atomic_fetch_or(&way_mask, 1u << i, __ATOMIC_RELAXED); else __atomic_fetch_and(&way_mask, ~(1u << i), __ATOMIC_RELAXED);
}
/* The game's two result cards (room + 0x830, 0x18 apart; whose: + 0x8c0) are moved out of sight: they would lie over the slots, where the winner is marked. */
static void cards_place(u64 view, int over) {
    static u64 pane[2];
    static float was[2];
    u64 list = 0;
    if (over && !kernel_read64(view + 0x8c0, &list)) list = 0;
    for (u32 k = 0; k < 2; k++) {
        u64 q = 0;
        if (over && list && ld8(list + 2 * k) && kernel_read64(view + 0x830 + 0x18 * k, &q) && q && kernel_read64(q + 0x18, &q) && q && kernel_read64(q, &q) && q) {
            if (pane[k] != q) { pane[k] = q; was[k] = ldf(q + 0x34); }
            stf(q + 0x34, was[k] + 2000);
            st8(q + 0x58, ld8(q + 0x58) | 0x10);
        } else if (pane[k] && !over) {
            stf(pane[k] + 0x34, was[k]);
            st8(pane[k] + 0x58, ld8(pane[k] + 0x58) | 0x10);
            pane[k] = 0;
        }
    }
}
static void chip_hook(Cpu *c) {
    static u32 moved;
    u64 chip = c->x[0], cursor = c->x[1], view = 0, chips = 0, spot = 0, at = 0;
    if (!chip_screen || !kernel_read64(chip_screen + 0x1e8, &view) || !view || !kernel_read64(view + 0x80, &view) || !view || !kernel_read64(view + 0x450, &chips) || chip < chips + 0x10 ||
        (chip - chips - 0x10) % 0x1e0 || (chip - chips - 0x10) / 0x1e0 >= 8) { chip_orig(c); return; }
    u32 i = (u32)((chip - chips - 0x10) / 0x1e0), room = ld32(view + 0x2c0);
    static u64 results, seen, seen_at;   /* (the return whose results have been up: on its first frame the arena says it is open, 1, and only then come 7 and 9 to 11) */
    if (seen != returned) { seen = returned; seen_at = now_ms(); }
    if (returned && room >= 7 && room <= 11) results = returned;
    u32 up = room >= 1 && room <= 4 && (!returned || results == returned || now_ms() - seen_at > 1000);
    u32 shown_over = panel[__atomic_load_n(&panel_at, __ATOMIC_ACQUIRE)].over, over = !up && returned && now_ms() - returned < 20000 && rings_on && spots && !watching && before.on > 1;   /* (a fight's results are up) */
    u32 stay = over && !shown_over && way[i].on && !(way_new >> i & 1);   /* (its first frames: where they were) */
    u32 placed = stay || ((up || over) && __atomic_load_n(&chip_placed, __ATOMIC_ACQUIRE) >> i & 1);
    if (up) ring_seen = now_ms();
    if (!i) cards_place(view, (int)over);
    if (placed && kernel_read64(chip + 0x80, &spot) && spot && kernel_read64(spot, &spot) && spot) {
        static u32 in_hand;
        if (ld8(chip + 0x184)) { way[i].on = 1; way[i].go = 0; way[i].x = ldf(chip + 0x140); way[i].y = ldf(chip + 0x144); way[i].tx = 1e9f; in_hand |= 1u << i; }
        else {
            u64 pane = 0;
            float from[2] = { ldf(chip + 0x140), ldf(chip + 0x144) };
            int shown = kernel_read64(chip + 0x20, &pane) && pane && kernel_read64(pane + 0x18, &pane) && pane && kernel_read64(pane, &pane) && pane && ld8(pane + 0x58) & 1;
            chip_way(i, stay ? way[i].tx : chip_to[i].x, stay ? way[i].ty : chip_to[i].y, in_hand >> i & 1, shown ? from : NULL);
            if (!way[i].go) in_hand &= ~(1u << i);
            stf(chip + 0x140, way[i].x); stf(chip + 0x144, way[i].y);
        }
        float x = ld8(chip + 0x184) ? chip_to[i].x : way[i].x, y = ld8(chip + 0x184) ? chip_to[i].y : way[i].y;
        stf(chip + 0x160, x - ldf(spot + 0x30)); stf(chip + 0x164, y - ldf(spot + 0x34));
        moved |= 1u << i;
        u32 tag = chip_next >> i & 1 ? 1 : 2;
        u64 pane = ld64(chip + 0x20);
        if (chip_tag[i] != tag && pane) {   /* (the game gives it to the first on its own walkway, who may be in another ring) */
            Cpu after = *c;
            float one = 1;
            c->x[0] = pane; c->x[1] = tag == 1 ? 0x71042f8a23ull : 0x7104443dfbull;
            memset(&c->v[0], 0, sizeof c->v[0]); memcpy(&c->v[0], &one, 4);
            rt_call(c, 0x7103778300ull);
            *c = after;
            chip_tag[i] = tag;
        }
    } else if (moved >> i & 1) { stf(chip + 0x160, 0); stf(chip + 0x164, 0); moved &= ~(1u << i); chip_tag[i] = 0; }
    if (i == chip_self) {
        static u32 flag_was = ~0u, state_was = ~0u;
        static u64 at_was, called;
        u64 q = 0, now = now_ms();
        u32 state = ld32(view + 0x2c0), flag = kernel_read64(cursor + 8, &q) && q ? ld8(q + 0x159) : 99;
        if (q) kernel_read64(q + 0xf8, &at);
        if (flag != flag_was || state != state_was || at != at_was || now - called > 300)
            fprintf(stderr, "[arena] hand: place at %llx, on %u, ring state %u, %llu ms since the last\n", (unsigned long long)(at + 0x70), flag, state, (unsigned long long)(now - called));
        flag_was = flag; state_was = state; at_was = at; called = now;
        int held = ld8(chip + 0x184) != 0 && kernel_read64(cursor + 8, &at) && at && kernel_read64(at + 0xf8, &at) && at;
        if (at) {
            float x = 960 + ldf(at + 0x70), y = 540 - ldf(at + 0x74);
            if (x != hand.x || y != hand.y) { hand.moved = now; hand.still = 0; }
            hand.x = x; hand.y = y;
        }
        if (flag == 1 && !hand.on) hand.moved = now;
        hand.on = flag == 1; hand.seen = now;
        if (held) {
            if (!hand.held) { hand.from_x = ldf(chip + 0x140); hand.from_y = ldf(chip + 0x144); hand.back = 0; }
            if (hand.back) { stf(at + 0x70, hand.from_x); stf(at + 0x74, hand.from_y); }
        } else hand.back = 0;
        hand.held = held;
    }
    chip_orig(c);
}
/* What A does with the chip in the hand: 1 the game puts it down (for a slot the ring is asked for with it), 0 nothing, and why is told. */
static int chip_down(const Panel *p, float x, float y) {
    static const char *const NO[] = { "That slot is taken", "That ring is busy: wait for its fight to end", "Set your chip in a free slot", "Watching a fight comes later: pick a slot, or wait", "Put your chip back first (B)" };
    int at = arena_slot_at(p->on, x, y), why = -1;
    if (at) {
        u32 g = (u32)(at - 1) >> 1, n = (u32)(at - 1) & 1;
        if (p->seat[g][n] && p->mine != (u32)at) why = 0;
        else if (p->of[g].state >= RING_READY) why = 1;
        else {
            set_down.at = (u32)at;
            if (p->of[g].own) set_down.until = now_ms() + 300;   /* (the other slot of its own ring) */
            else { set_down.until = now_ms() + 3000; __atomic_store_n(&my.want, ASK_RING + g, __ATOMIC_RELEASE); }
            return 1;
        }
    } else if (y < 95) why = 4;   /* (not on the bar's buttons) */
    else if (y > 200 && y < 800 && x > 1330) return 1;   /* (the waiting area and the walkway: the game's own) */
    else why = x < 470 ? 3 : 2;
    menu_toast(NO[why]);
    return 0;
}
static int slot_empty(const Panel *p, float x, float y) {
    int at = arena_slot_at(p->on, x, y);
    return at && !p->seat[(u32)(at - 1) >> 1][(u32)(at - 1) & 1];
}
static void panel_look(u64 s) {
    static Panel p;
    static u8 sat[STATIONS];   /* (the slot each was in, 1 + ring * 2 + seat) */
    u8 sits[STATIONS] = { 0 };
    u32 self = s ? station_of(s, ld64(s + S_SELF)) : NO_GROUP, next = !panel_at, rings = s ? rings_now(s) : 1;
    memset(&p, 0, sizeof p);
    if (self != NO_GROUP && !ld8(s + S_MATCH_ON) && arena_screen_up()) {
        ArenaLine l;
        u32 ring = ld8(s + S_RING), waits = 0;
        arena_line_read(s, &l);
        for (u32 g = rings; g < RINGS; g++) if (arena_size(&l, g)) rings = g + 1;   /* (closing, its fight still on) */
        p.on = rings > 1 ? rings : 0;
        p.in = l.in[self];
        p.busy = ld32(s + S_LIST + self * STATION + 0x70) != 6;
        for (u32 i = 0; i < 8; i++) { ArenaTally t = shown_for(s, i); p.wins[i] = (u8)t.wins; p.streak[i] = (u8)t.streak; }
        for (u32 i = 0; i < STATIONS; i++) p.players += l.in[i] != 0;
        for (u32 g = 0; g < p.on; g++) {
            u32 n = 0, fight = 0, ready = 0;
            u32 away = 0;
            for (u32 k = 0; k < STATIONS && n < 2; k++) {
                u32 i = spots ? arena_spot_nth(&l, g, k) : k < ring ? arena_nth(&l, g, k) : NO_GROUP, is;
                if (i == NO_GROUP) break;
                is = ld32(s + S_LIST + i * STATION + 0x70);
                p.of[g].own |= i == self;
                if (i == self) p.mine = g * 2 + n + 1;
                name_of(s, i, p.of[g].spot[n]);
                p.seat[g][n] = (u8)(i + 1);
                if (spots && !arena_holds(&l, i)) {
                    away++;
                    snprintf(p.of[g].spot[n] + strlen(p.of[g].spot[n]), 32, " (watching Ring %u)", l.group[i] + 1);
                } else { fight += (is | 4) == 12; ready += is == 7; }
                n++;
            }
            u32 one = p.seat[g][0] - 1u, two = p.seat[g][1] - 1u, left_ = g * 2 + 1;
            if ((one < STATIONS && sat[one] == left_ + 1) || (two < STATIONS && sat[two] == left_ && !(one < STATIONS && sat[one] == left_))) {   /* (each stays in the slot it had, on this screen) */
                char t[80];
                memcpy(t, p.of[g].spot[0], sizeof t); memcpy(p.of[g].spot[0], p.of[g].spot[1], sizeof t); memcpy(p.of[g].spot[1], t, sizeof t);
                p.seat[g][0] = (u8)(two + 1); p.seat[g][1] = (u8)(one + 1);
                if (p.mine && (p.mine - 1) >> 1 == g) p.mine = 2 * left_ + 1 - p.mine;
            }
            for (u32 k = 0; k < 2; k++) if (p.seat[g][k]) sits[p.seat[g][k] - 1] = (u8)(left_ + k);
            p.of[g].state = fight ? RING_FIGHT : ready ? RING_READY : n == 2 && away ? RING_AWAY : n;
        }
        if (now_ms() < set_down.until && set_down.at) sits[self] = (u8)set_down.at;   /* (on its way there) */
        memcpy(sat, sits, sizeof sat);
        for (u32 i = 0; p.on && spots && i < STATIONS; i++) {
            if (!l.in[i] || arena_spot_of(&l, i) != NO_GROUP) continue;
            int next_up = arena_next(&l, i);
            if (i == self) { p.own = 1; p.next = (u32)next_up; }
            if (p.seen < 8) {
                char *t = p.watch[p.seen].name;
                name_of(s, i, t);
                p.wait[p.seen] = (u8)(i + 1);
                if (watching) snprintf(t + strlen(t), 32, ": Ring %u%s", l.group[i] + 1, next_up ? ", plays next" : "");
                p.watch[p.seen].own = i == self;
            }
            p.seen++;
        }
        for (u32 k = 0; p.on && !spots && k < STATIONS; k++) {   /* (without spots each ring's own line, the first ring's first) */
            u32 i = NO_GROUP;
            for (u32 g = 0, left_ = k; g < p.on && i == NO_GROUP; g++) { u32 w = arena_waiting(&l, g, ring); if (left_ < w) i = arena_nth(&l, g, ring + left_); else left_ -= w; }
            if (i == NO_GROUP) break;
            char name[48];
            name_of(s, i, name);
            if (waits++ < 4) snprintf(p.line + strlen(p.line), sizeof p.line - strlen(p.line), "%s%s", k ? ", " : "Line: ", name);
        }
        if (waits > 4) snprintf(p.line + strlen(p.line), sizeof p.line - strlen(p.line), " +%u", waits - 4);
    }
    if (s) panel_return(s, &p, sat);
    chips_place(&p, self);
    if (!memcmp(&p, &panel[panel_at], sizeof p)) return;
    for (u32 k = 0; k < p.on; k++) fprintf(stderr, "[arena] panel: ring %u%s: %s | %s | %s\n", k + 1, p.of[k].own ? " (own)" : "", p.of[k].spot[0], p.of[k].spot[1], RING_WORD[p.of[k].state]);
    for (u32 k = 0; k < p.seen && k < 8; k++) fprintf(stderr, "[arena] panel: spectator %s\n", p.watch[k].name);
    if (p.on) fprintf(stderr, "[arena] panel: %s\n", p.line[0] ? p.line : p.seen ? "that is all" : "no spectators");
    else fprintf(stderr, "[arena] panel: hidden\n");
    panel[next] = p;
    __atomic_store_n(&panel_at, next, __ATOMIC_RELEASE);
}
/* ---- the rule on the screen -------------------------------------------------------------------
 * A row of OpenSmash's own at the top of the game's Create Arena screen, ZL to change it (ZR opens the game's side menu): the game's rows are fixed parts
 * of its layout, each written by code of its own, so there is no adding one there. */
static int rule_ready;
static volatile int row_up;
static u32 scene_is(u64 name[6]) {   /* the scene's name */
    u64 q, x, p;
    if (!kernel_read64(SCENE_ROOT, &q) || !q || !kernel_read64(q + 0x20, &x) || !x || !kernel_read64(x + 0x60, &p) || !p) return 0;
    for (u32 i = 0; i < 6; i++) if (!kernel_read64(p + 0x10 + 8 * i, &name[i])) return 0;
    return 1;
}
/* The picker: ZL opens and closes it; up and down choose a ring or the spectators, A takes a spot there (or a place with them; again:
 * "play next" on and off), Y watches that ring's fights, X goes to the spectators, B closes. While it is open the
 * game sees no button and no stick, so its own hand stays where it is; nor those still held as it closes. */
static volatile int pick_open, pick_at;
/* With the slots up (gpu_arena_board.c) there is no list: the game's own hand picks the chip up and carries it. A over a slot asks for
 * its ring as well; A where the chip can't go is kept from the game, so it stays in the hand; B, which the game leaves without
 * a meaning there, brings the hand back to where the chip was and puts it down with the game's own A. */
/* (hle_hid.c, a controller's buttons and sticks on their way to the game) */
void arena_rule_pad(u32 id, u64 *buttons, i32 stick[4]) {
    enum { A = 1, B = 2, X = 4, Y = 8, ZL = 1 << 8, ZR = 1 << 9, PLUS = 1 << 10, LEFT = 1 << 12, UP = 1 << 13, RIGHT = 1 << 14, DOWN = 1 << 15 };
    static u64 looked, held[33], hide[33], was[6];
    static int up_was[33];
    u64 now = now_ms(), name[6] = { 0 }, down = *buttons;
    if (!rule_ready || id > 32) return;
    if (now - looked >= 50) {
        looked = now;
        int up = scene_is(name) && !memcmp(name, RULE_SCENE, sizeof RULE_SCENE - 1);
        if (getenv("SSBU_ARENA_GROUPS") && memcmp(name, was, 40)) { memcpy(was, name, 40); fprintf(stderr, "[arena] scene %.40s\n", (const char *)name); }
        row_up = up;
    }
    int way = stick[1] > 16384 ? 1 : stick[1] < -16384 ? -1 : 0;
    if (way != up_was[id]) { up_was[id] = way; down |= way > 0 ? UP : way < 0 ? DOWN : 0; }
    u64 press = down & ~held[id];
    held[id] = *buttons;
    const Panel *now_up = &panel[__atomic_load_n(&panel_at, __ATOMIC_ACQUIRE)];
    u32 rings = spots && rings_on ? now_up->on : 0, rows = rings + (watching ? 1 : 0);   /* (the last row: the spectators) */
    if (row_up) {
        if (press & ZL) { rule_pick = rule_pick % RINGS + 1; fprintf(stderr, "[arena] rule: max fights at once set to %u\n", rule_pick); }
        *buttons &= ~(u64)ZL;
    }
    int was_open = pick_open;
    static u64 pushed[33];   /* (since when the stick is pushed) */
    static u64 kept_from[33];   /* (buttons the game does not see until they are let go) */
    if (rings && slots_up(now_up)) {
        pick_open = 0;
        kept_from[id] &= *buttons;
        if (now - hand.seen > 500) hand.went = 0;   /* (the game rests its hand on a slot of ring 4: an A there before it was ever moved is no choice) */
        else if (stick[0] > 8000 || stick[0] < -8000 || stick[1] > 8000 || stick[1] < -8000) hand.went = 1;
        if (hand.held && !hand.back) {
            if (press & B) hand.back = now;
            else if (press & A && !chip_down(now_up, hand.x, hand.y)) kept_from[id] |= A;
        } else if (hand.still && press & (A | B)) hand.still = 0;   /* (answered) */
        else if (press & A && hand.on && hand.went && slot_empty(now_up, hand.x, hand.y)) { chip_down(now_up, hand.x, hand.y); kept_from[id] |= A; }   /* (without the chip in the hand: it goes there by itself) */
        else if (!hand.on || now_up->over) hand.still = 0;   /* (a menu or a fight's results: no hand to rest) */
        else if (press & A && hand.y < 95) hand.still = 1;   /* (the bar's buttons ask something) */
        else if ((stick[0] > 16384 || stick[0] < -16384 || stick[1] > 16384 || stick[1] < -16384) && now - hand.moved > 300 && now - pushed[id] > 300 &&
                 hand.x > 60 && hand.x < 1860 && hand.y > 60 && hand.y < 1020) hand.still = 1;   /* (the stick moves something else) */
        if (stick[0] <= 16384 && stick[0] >= -16384 && stick[1] <= 16384 && stick[1] >= -16384) pushed[id] = now;
        *buttons &= ~(kept_from[id] | ZL);
        if (hand.held && hand.back) {   /* (the hand is there after a frame or two) */
            stick[0] = stick[1] = 0;
            *buttons &= ~(u64)(A | B);
            if (now - hand.back > 100 && (now - hand.back) % 400 < 250) *buttons |= A;
        }
        return;
    }
    kept_from[id] = 0; hand.went = 0;
    if (!rings) pick_open = 0;
    else if (press & ZL) {   /* (it opens at the own ring) */
        pick_open = !pick_open;
        pick_at = 0;
        for (u32 k = 0; k < rings; k++) if (now_up->of[k].own) pick_at = (int)k;
    }
    else if (pick_open) {
        u32 what = 0, at = (u32)pick_at;
        if (press & UP) pick_at = (pick_at + (int)rows - 1) % (int)rows;
        if (press & DOWN) pick_at = (pick_at + 1) % (int)rows;
        if (press & A) what = at < rings ? ASK_RING + at : now_up->own ? ASK_NEXT : ASK_SECTION;
        else if (press & Y && watching && at < rings) what = ASK_WATCH + at;
        else if (press & X && watching) what = ASK_SECTION;
        if (what) __atomic_store_n(&my.want, what, __ATOMIC_RELEASE);
        if (what || press & B) pick_open = 0;
    }
    *buttons = arena_pad_seen(&hide[id], was_open, pick_open, rings ? ZL : 0, *buttons);
    if (pick_open) { stick[0] = stick[1] = stick[2] = stick[3] = 0; }
}
static int board_draw(const ArenaBoard *b, float w, float h, float x, float y, float bw, float bh) {   /* (that part of it, at its place on the screen) */
    unsigned v;
    float u = w / 1920 < h / 1080 ? w / 1920 : h / 1080, ox = (w - 1920 * u) / 2, oy = (h - 1080 * u) / 2;
    arena_board_show(b);
    const unsigned char *px = arena_board_picture(&v);
    if (!px) return 0;
    ovl_image(px, ARENA_BOARD_W, ARENA_BOARD_H, v, x - ARENA_BOARD_X, y - ARENA_BOARD_Y, bw, bh, ox + x * u, oy + y * u, bw * u, bh * u);
    return 1;
}
static int slots_draw(const Panel *p, float w, float h) {
    static ArenaBoard b;
    static u64 over_at;
    u32 moving = __atomic_load_n(&way_mask, __ATOMIC_RELAXED);
    if (p->over) over_at = now_ms();
    if (now_ms() - over_at > 600 && (!hand.on || hand.still || now_ms() - hand.seen > 500)) return 1;   /* (a menu, a question or the results are up: nothing over them) */
    memset(&b, 0, sizeof b);
    b.rings = p->on;
    b.art = (u32)arena_art_shown == p->on;
    b.holding = hand.held && !hand.back;
    if (!p->over) { b.hand_x = (int)hand.x & ~3; b.hand_y = (int)hand.y & ~3; }
    b.moving = moving != 0;
    b.over = b.holding ? arena_slot_at(p->on, hand.x, hand.y) : 0;
    for (u32 k = 0; k < p->on; k++) {
        b.ring[k].state = p->of[k].state; b.ring[k].own = p->of[k].own;
        for (u32 n = 0; n < 2; n++) b.ring[k].taken[n] = b.moving || (p->seat[k][n] && !(b.holding && p->mine == k * 2 + n + 1));
    }
    for (u32 i = 0; i < 8; i++) {   /* (each chip's wins, where chips_place has it; the one in the hand is on the move) */
        u32 at = 0;
        float x, y;
        for (u32 k = 0; k < p->on * 2 && !at; k++) if (p->seat[k >> 1][k & 1] == i + 1) at = k + 1;
        if (at) arena_slot_place(p->on, (at - 1) >> 1, (at - 1) & 1, &x, &y);
        else {
            u32 k = 0;
            while (k < p->seen && k < 6 && p->wait[k] != i + 1) k++;
            if (k >= p->seen || k >= 6) continue;
            arena_wait_place(p->seen, k, &x, &y);
        }
        if ((b.holding && i == chip_self) || moving >> i & 1) continue;
        b.chip[i].won = p->won >> i & 1;
        b.chip[i].x = (int)x; b.chip[i].y = (int)y; b.chip[i].wins = p->wins[i]; b.chip[i].streak = p->streak[i]; b.chip[i].side = at && !((at - 1) & 1) ? -1 : 1; b.chip[i].low = !at;
    }
    return board_draw(&b, w, h, ARENA_BOARD_X, ARENA_BOARD_Y, ARENA_BOARD_W, ARENA_BOARD_H);
}
static void rule_row_draw(float w, float h) {
    if (arena_board_ready()) {
        static ArenaBoard b;
        memset(&b, 0, sizeof b);
        b.rule = rule_pick;
        if (board_draw(&b, w, h, ARENA_ROW_X, ARENA_ROW_Y, ARENA_ROW_W, ARENA_ROW_H)) return;
    }
    float u = w / 1920 < h / 1080 ? w / 1920 : h / 1080, x = 790 * u, y = 6 * u, bw = 660 * u, bh = 82 * u, size = 32 * u, note = 20 * u;
    char t[64];
    ovl_rect(x, y, bw, bh, OVL_RGBA(8, 14, 34, 240));
    ovl_rect(x, y, 6 * u, bh, OVL_RGBA(255, 150, 40, 255));
    ovl_text(x + 20 * u, y + 8 * u, size, OVL_RGBA(255, 255, 255, 255), "Max fights at once");
    snprintf(t, sizeof t, "%u   ZL: change", rule_pick);
    ovl_text(x + 430 * u, y + 8 * u, size, OVL_RGBA(255, 200, 60, 255), t);
    ovl_text(x + 20 * u, y + 52 * u, note, OVL_RGBA(190, 202, 225, 255), rule_pick > 1 ? "For 1-on-1. Everyone needs an OpenSmash with this rule." : "One ring, the normal arena. More: 1-on-1 only.");
}
int arena_art_rings(void) {
    if (!rings_on || !spots) return 0;
    u32 on = panel[__atomic_load_n(&panel_at, __ATOMIC_ACQUIRE)].on;
    return on > 1 && on <= 4 && arena_board_ready() ? (int)on : 0;
}
int arena_panel_wanted(void) { return row_up || (rings_on && panel[__atomic_load_n(&panel_at, __ATOMIC_ACQUIRE)].on); }
static float panel_text(float x, float y, float room, float size, unsigned colour, const char *t) {   /* (smaller when it is too long) */
    u32 columns = 0;
    for (const char *q = t; *q; ) columns += (u32)ui_columns(ui_utf8_next(&q));
    float fit = columns ? 2 * room / columns : size;
    return ovl_text(x, y + (fit < size ? (size - fit) / 2 : 0), fit < size ? fit : size, colour, t);
}
/* Top left, between the bar and the Spectator Stands: nobody's token, no prompt and no button is ever there; four rings and the
 * open picker reach over the stands. */
void arena_panel_draw(float w, float h) {
    Panel p = panel[__atomic_load_n(&panel_at, __ATOMIC_ACQUIRE)];
    if (row_up) { rule_row_draw(w, h); return; }
    if (p.busy && arena_board_ready()) return;   /* (the game's own fighter panels are up) */
    if (slots_up(&p) && slots_draw(&p, w, h)) return;
    float u = w / 1920 < h / 1080 ? w / 1920 : h / 1080, size = 26 * u > 13 ? 26 * u : 13, pad = 6 * u, bw = 18.7f * size, y = 98 * u, x = 15 * u, row = size * 1.12f, room = bw - 2 * pad - 6 * u;
    int open = pick_open;
    unsigned dark = OVL_RGBA(8, 14, 34, 232), white = OVL_RGBA(255, 255, 255, 255), grey = OVL_RGBA(170, 185, 215, 255), gold = OVL_RGBA(255, 205, 60, 255);
    static const unsigned MARK[] = { OVL_RGBA(150, 165, 195, 255), OVL_RGBA(255, 205, 60, 255), OVL_RGBA(120, 220, 130, 255), OVL_RGBA(120, 220, 130, 255), OVL_RGBA(255, 120, 60, 255), OVL_RGBA(120, 190, 255, 255) };
    if (spots) {
        ovl_rect(x, y, bw, row + 2 * pad, dark);
        panel_text(x + pad + 6 * u, y + pad, room, size, open ? gold : white, open ? "PICK A SPOT" : !watching ? "ZL: spots" : p.own && !p.next ? "ZL: play or change fight" : "ZL: spots and spectators");
        y += row + 2 * pad + 4 * u;
    }
    for (u32 k = 0; k < p.on; k++) {
        float bh = 2 * row + 2 * pad, tx = x + pad + 6 * u;
        int at = open && pick_at == (int)k;
        char t[140], ring[16];
        if (at) ovl_rect(x - 4 * u, y - 4 * u, bw + 8 * u, bh + 8 * u, gold);
        ovl_rect(x, y, bw, bh, at ? OVL_RGBA(34, 48, 92, 255) : dark);
        ovl_rect(x, y, 6 * u, bh, MARK[p.of[k].state]);
        snprintf(ring, sizeof ring, "RING %u", k + 1);
        panel_text(tx, y + pad, size * 3.4f, size, p.of[k].own ? gold : grey, ring);
        panel_text(tx + size * 3.8f, y + pad, room - size * 3.8f, size, MARK[p.of[k].state], RING_WORD[p.of[k].state]);
        if (p.of[k].state == RING_EMPTY) snprintf(t, sizeof t, "2 free spots");
        else snprintf(t, sizeof t, "%s vs %s", p.of[k].spot[0], p.of[k].spot[1][0] ? p.of[k].spot[1] : "(free spot)");
        panel_text(tx, y + pad + row, room, size, white, t);
        y += bh + 4 * u;
    }
    if (p.line[0]) { ovl_rect(x, y, bw, row + 2 * pad, dark); panel_text(x + pad + 6 * u, y + pad, room, size, white, p.line); y += row + 2 * pad + 4 * u; }
    if (spots && (watching || p.seen)) {   /* the spectators, or who waits */
        u32 n = p.seen < 8 ? p.seen : 8;
        int at = open && pick_at == (int)p.on;
        float bh = (1 + (n ? n : 1)) * row + 2 * pad, tx = x + pad + 6 * u;
        if (at) ovl_rect(x - 4 * u, y - 4 * u, bw + 8 * u, bh + 8 * u, gold);
        ovl_rect(x, y, bw, bh, at ? OVL_RGBA(34, 48, 92, 255) : dark);
        ovl_rect(x, y, 6 * u, bh, OVL_RGBA(120, 190, 255, 255));
        panel_text(tx, y + pad, room, size, p.own ? gold : grey, watching ? "SPECTATORS" : "PLAYS NEXT");
        if (!n) panel_text(tx, y + pad + row, room, size, grey, "Nobody");
        for (u32 k = 0; k < n; k++) panel_text(tx, y + pad + (float)(k + 1) * row, room, size, p.watch[k].own ? gold : white, p.watch[k].name);
        y += bh + 4 * u;
    }
    if (open) {
        ovl_rect(x, y, bw, (watching ? 2 : 1) * row + 2 * pad, dark);
        panel_text(x + pad + 6 * u, y + pad, room, size, grey, !watching ? "A: take a spot  B: close" : pick_at < (int)p.on ? "A: take a spot  Y: watch this ring" : !p.own ? "A: join the spectators" : p.next ? "A: do not play next" : "A: play next");
        if (watching) panel_text(x + pad + 6 * u, y + pad + row, room, size, grey, "X: to the spectators  B: close");
    }
}
static void end_hook(Cpu *c) {
    u64 s = arena_now();
    u8 on = s ? ld8(s + S_MATCH_ON) : 0;
    u32 ready = s ? ld32(s + S_READY) : 0;
    end_orig(c);
    if (s && (on || ready)) fprintf(stderr, "[arena] end of a match or a start (ready %#x, match on %u -> %u)\n", ready, on, ld8(s + S_MATCH_ON));
}

static GuestFn *arena_hook(u64 at, GuestFn *hook, const char *name) {
    u64 o = rt_hook_function(at, rt_native(hook, name));
    return o ? rt_lookup(o) : NULL;
}

/* The rings' own hooks, at the first arena with more than one. 1: all in. */
static int rings_install(void) {
    static int all = -1;
    static const struct { u64 at; GuestFn *hook, **orig; const char *name; } hooks[] = {
        { ARENA_LINE, line_hook, &line_orig, "arena groups: a group's line" },
        { ARENA_REGISTER, register_hook, &register_orig, "arena groups: the host's place for a station" },
        { ARENA_IN_RING, in_ring_hook, &in_ring_orig, "arena groups: in the ring" },
        { ARENA_COUNT, count_hook, &count_orig, "arena groups: how many are ready to play" },
        { ARENA_TAKES, takes_hook, &takes_orig, "arena groups: takes part" },
        { ARENA_SEND_ALL, send_all_hook, &send_all_orig, "arena groups: a message to all" },
        { ARENA_SEND_ONE, send_one_hook, &send_one_orig, "arena groups: a message to one" },
        { ARENA_READY, ready_hook, &ready_orig, "arena groups: Start" },
        { ARENA_READY_MSG, ready_msg_hook, &ready_msg_orig, "arena groups: the ready message" },
        { ARENA_START, start_hook, &start_orig, "arena groups: the start step" },
        { ARENA_START_2, start2_hook, &start2_orig, "arena groups: the start step's follow-up" },
        { ARENA_MESSAGE, message_hook, &message_orig, "arena groups: a session message" },
        { ARENA_FIGHT_MSG, fight_msg_hook, &fight_msg_orig, "arena groups: a fight message" },
        { ARENA_SCENE_MSG, scene_msg_hook, &scene_msg_orig, "arena groups: a scene message" },
        { ARENA_ROOM_MSG, room_msg_hook, &room_msg_orig, "arena groups: a screen message" },
        { ARENA_PICK, pick_hook, &pick_orig, "arena groups: the ring's seats" },
        { ARENA_SETTINGS, settings_hook, &settings_orig, "arena groups: the match's settings" },
        { ARENA_LEADER, leader_hook, &leader_orig, "arena groups: who leads" },
        { ARENA_SEAT, seat_hook, &seat_orig, "arena groups: a seat" },
        { ARENA_WHO, who_hook, &who_orig, "arena groups: who takes part" },
        { ARENA_NEXT_TOKEN, next_hook, &next_orig, "arena groups: the next token to move" },
        { ARENA_PUT_TOKEN, put_token_hook, &put_token_orig, "arena groups: a token put down" },
        { ARENA_SCREEN_UP, screen_up_hook, &screen_up_orig, "arena groups: the arena's screen comes up" },
        { ARENA_AWAITED, awaited_hook, &awaited_orig, "arena groups: whom the results wait for" },
        { ARENA_TOKEN, token_hook, &token_orig, "arena groups: a token on the screen" },
        { ARENA_CHIP, chip_hook, &chip_orig, "arena groups: a chip's place" },
        { ARENA_CHANGED, changed_hook, &changed_orig, "arena groups: a station changed" },
        { ARENA_WAITING, waiting_hook, &waiting_orig, "arena groups: a waiting ring" },
        { 0x71016f6810ull, back_hook, &back_orig, "arena groups: to the back of the line" },
        { ARENA_END, end_hook, &end_orig, "arena groups: a match's end" },
    };
    if (all >= 0) return all;
    all = 1;
    for (u32 i = 0; i < (log_only ? 3u : (u32)(sizeof hooks / sizeof hooks[0])); i++) all &= (*hooks[i].orig = arena_hook(hooks[i].at, hooks[i].hook, hooks[i].name)) != NULL;
    return all;
}
static int came;   /* this player has had a place in this arena (spots_step) */
static void rings_forget(void) {
    set_down.at = 0; set_down.until = 0;
    came = 0;   /* (the arena is left: the next one starts afresh) */
    memset(turn, 0, sizeof turn); memset(left, 0, sizeof left); left_turn = 0;
    memset(ready_at, 0, sizeof ready_at); memset(ring_busy_at, 0, sizeof ring_busy_at); memset(settled_at, 0, sizeof settled_at);
    memset(arena_ring, NO_GROUP, sizeof arena_ring);
    whos_take(); memset(whos, 0, sizeof whos); whos_give();
    own_moved_at = own_pressed_at = 0;
    memset(tally, 0, sizeof tally); memset(shown, 0, sizeof shown);
    memset(&my, 0, sizeof my); memset(asked, 0, sizeof asked); memset(kept, 0, sizeof kept);
    room_screen = 0;
    panel_look(0);
}

/* (hle_fs.c, when the game mounts its data) */
void arena_groups_install(void) {
    static int done;
    const char *e = getenv("SSBU_ARENA_GROUPS");
    if (done || (e && !strcmp(e, "0"))) return;
    done = 1;
    log_only = e && !strcmp(e, "log");
    if (e && e[0] >= '1' && e[0] <= '4' && !e[1]) rule_pick = (u32)(e[0] - '0');
    const char *t = getenv("SSBU_ARENA_TEST_CROSS");
    if (t && *t) { cross.ms = (u32)atoi(t); cross.keep = strstr(t, "keep") != NULL; cross.in = strstr(t, ",in") != NULL; cross.fight = strstr(t, "fight") != NULL; cross.lost = strstr(t, "lost") != NULL; }
    const char *w = getenv("SSBU_ARENA_WATCH"), *sl = getenv("SSBU_ARENA_GROUPS_SEATS");
    seats_log = sl && *sl == '1';
    const char *st = getenv("SSBU_ARENA_TEST_STALE"), *fs = getenv("SSBU_ARENA_TEST_FEW_SEATS");
    stale = st ? atoi(st) : 0; few_seats = fs && *fs == '1';
    const char *nr = getenv("SSBU_ARENA_TEST_NO_RESULT");
    lose_result = nr ? atoi(nr) : 0;
    const char *lt = getenv("SSBU_ARENA_TEST_LOSE_THERE");
    lose_there = lt && *lt == '1';
    watching = w && *w == '1';
    const char *sp = getenv("SSBU_ARENA_SPOTS");
    spots = !(sp && *sp == '0');
    /* (these three only read, and mark a record's unused bytes, until an arena has more than one ring) */
    step_orig = arena_hook(ARENA_STEP, step_hook, "arena groups: the session's step");
    record_orig = arena_hook(ARENA_RECORD, record_hook, "arena groups: a record");
    send_record_orig = arena_hook(ARENA_SEND_RECORD, send_record_hook, "arena groups: a record on its way");
    int all = step_orig && record_orig && send_record_orig;
    if (log_only) all &= rings_on = rings_install();
    rule_ready = all && !log_only;
    if (rule_ready) net_rb_first(arena_rb_take);
    if (e) fprintf(stderr, "[arena] SSBU_ARENA_GROUPS=%s: %s, max fights at once %u%s%s\n", e, log_only ? "log only" : "the arena rule", rule_pick, cross.ms ? ", TEST: a late host" : "",
                   all ? "" : " - NOT ALL HOOKED: this run says nothing");
}
