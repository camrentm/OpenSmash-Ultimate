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
#include <math.h>
#include <stdio.h>
#include <stdlib.h>
#include <string.h>

#include "host.h"

#define ARENA_LINE      0x71016eade0ull   /* (L, group, out vector): a group's tickets, sorted */
#define ARENA_REGISTER  0x71016f75f0ull   /* (L, station, request): the host's place for a station */
#define ARENA_OWN_GROUP 0x7101686610ull  /* (S) -> the own group */
#define ARENA_ALL_AT    0x71016a2da0ull   /* (S, state, whatever is queued) -> 1: the ring's players are all that far */
#define ARENA_SAY_STATE 0x710168db60ull   /* (S, state): the own player is that far; told to everybody, with the seat */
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
static u32 hill_pick, hill_on;   /* the rotation King of the hill (else Normal): as this player sets it, and in this arena */
static u32 rule_pick = 1;    /* the rule as this player sets it, for the next arena made here */
static u32 arena_max = 1;    /* this arena's: its host's */
static int rings_on;         /* this arena has more than one: the hooks below do something */
static int rule_ready;       /* the feature is on and all of it hooked */

#include "gpu_arena_times.h"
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
    u8 last[STATIONS];   /* station + 1 of whom each just fought, until it fights again or chooses a spot by hand (0 nobody) */
    u8 locked[RINGS];   /* getting ready: nobody in or out, not even to look on */
    u8 hill;            /* the rule "King of the hill"; else the players go round */
    u8 tie;             /* (for arena_settle: the fight that is over has no loser) */
    u8 hot[STATIONS];   /* in a fight, at its results or at its start: not to be moved (busy: that, or choosing a fighter, or new here) */
    u64 now;            /* ms */
    u8 watch;           /* spectators are on (SSBU_ARENA_WATCH=1); else who has no spot only waits, and is in no ring's fight */
} ArenaLine;
#define LINE_FIRST 100   /* (spots, below) from this ticket on: no fighter's place, whoever else is there */
/* The arena's rounds (below), as the host has them. */
typedef struct ArenaRound {
    u8 up, phase, open, began;   /* (up: it goes by them; a bit a section: its fight of this round is not over yet, has begun) */
    u32 ready, missed;           /* a bit a station: said that it is ready; was not in time, and has said nothing since: the next time it goes to the stands */
    u8 result[STATIONS], was[STATIONS];                  /* of the round's fight; the section of the round before + 1 */
    u32 came[STATIONS], comes, no, bye[STATIONS], met[STATIONS][STATIONS];   /* who has been here longest; the round's number; and in which one each last sat out, and each two last fought (0 never) */
    u64 seated;                  /* ms: when somebody last came in */
    u64 out_at[STATIONS];        /* ms: since when he is not in the line (0: he is) */
    u8 at[STATIONS];             /* the section he has, or had when he went out of the line, + 1 */
#define ROUND_FORGET_MS 3000u
    u64 done, scene;             /* ms: since when all fights are over; until when the screens show the moves */
    u64 since, until;            /* ms: since when they get ready, and until when; for the phase ROUND_RUN: since when */
} ArenaRound;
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
enum { SPOT_YOURS = 1, SPOT_TAKEN, SPOT_BUSY, SPOT_NONE, SPOT_PAIRED, SPOT_ROUND };
enum { ASK_RING = 1, ASK_WATCH = 0x11, ASK_SECTION = 0x20, ASK_NEXT, ASK_COME, ASK_READY, ASK_NOT_READY, ASK_OVER, ASK_WON, ASK_LOST };   /* (+ the ring; next: on and off; come: a newcomer; ready: for the round, or to play again; over: back from its fight, the results are away) */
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
enum { WON = 1, LOST };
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
/* After every change. loser: of the fight that is over (or NO_GROUP; with none, l->tie: one of the two). Nobody who is busy is moved.
 * For one ring, and with spectators on: with two or more waiting both leave for them; with one, who has fought more in a row does, else the
 * loser; King of the hill: the loser alone. Several sections go by rounds (arena_round_step). */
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
    int over = loser < STATIONS && arena_holds(l, loser) && !l->busy[loser];
    u32 g = over ? l->group[loser] : 0, other = NO_GROUP;
    if (over) for (u32 i = 0; i < STATIONS; i++) if (i != loser && arena_holds(l, i) && l->group[i] == g) other = i;
    for (u32 i, g; (i = arena_first(l, 1, NO_GROUP)) != NO_GROUP && (g = arena_spot_for(l, kept, ring, rings)) != NO_GROUP; ) { arena_put(l, i, g); arena_clock(l, kept); }
    for (u32 i = 0; i < STATIONS; i++) {   /* (an opponent is there: back) */
        u32 g = arena_spot_of(l, i);
        if (g != NO_GROUP && !arena_holds(l, i) && !l->busy[i] && arena_used(l, kept, g) >= 2) arena_put(l, i, g);
    }
    if (over) {
        l->fights[loser]++;
        if (other != NO_GROUP) {
            l->fights[other]++;
            l->last[loser] = (u8)(other + 1); l->last[other] = (u8)(loser + 1);
        }
    }
    u32 first = over ? arena_first(l, 0, g) : NO_GROUP;
    if (first == NO_GROUP) return;
    u32 second = NO_GROUP, goes = !l->hill && other != NO_GROUP && l->fights[other] > l->fights[loser] ? other : loser;
    for (u32 i = 0; i < STATIONS; i++) if (i != first && l->in[i] && l->since[i] && !l->busy[i] && arena_spot_of(l, i) != g && (second == NO_GROUP || l->since[i] < l->since[second])) second = i;
    int both = !l->hill && other != NO_GROUP && second != NO_GROUP && !(l->last[first] == second + 1 && l->last[second] == first + 1);   /* (these two just fought each other: one at a time) */
    for (u32 k = both ? 0 : 1; k < 2; k++) {   /* (both: the winner stands before the loser) */
        u32 out = !both ? goes : k ? loser : other, in = both && k ? second : first, there = arena_spot_of(l, in);
        if (there == NO_GROUP) arena_sit(l, out, g, NEXT); else arena_put(l, out, there);
        arena_put(l, in, g);
        arena_clock(l, kept);
    }
}
/* What a player asks for (ASK_*). Somebody not in the arena's line yet has it kept (kept) and then joins. */
static int arena_ask(ArenaLine *l, u8 *kept, u32 ring, u32 rings, u32 station, u32 what) {
    u32 to = what >= ASK_WATCH && what < ASK_WATCH + RINGS ? what - ASK_WATCH : what - ASK_RING, has;
    if (!l->watch && what >= ASK_WATCH && what < ASK_COME) return SPOT_NONE;   /* (the game's own stands: out of the arena's line) */
    if (station >= STATIONS || (what < ASK_SECTION && to >= rings) || what > ASK_COME) return SPOT_NONE;
    kept[station] = 0;
    has = arena_spot_of(l, station);
    if (what == ASK_COME || !l->in[station]) {
        if (l->in[station]) return SPOT_YOURS;
        if (what == ASK_COME) { to = arena_spot_for(l, kept, ring, rings); kept[station] = to == NO_GROUP ? 0 : (u8)(to + 1); return SPOT_YOURS; }
        if (what >= ASK_WATCH) { kept[station] = KEPT_SECTION; return SPOT_YOURS; }
    }
    if (what < ASK_WATCH && arena_holds(l, station) && has == to) return SPOT_YOURS;
    if (l->in[station] && l->busy[station]) return SPOT_BUSY;
    if (what == ASK_NEXT) {
        if (has != NO_GROUP) return SPOT_YOURS;
        arena_sit(l, station, l->group[station], arena_next(l, station) ? LOOKS : NEXT);
    } else if (what == ASK_SECTION) {
        if (has == NO_GROUP) { if (arena_next(l, station)) arena_sit(l, station, l->group[station], LOOKS); return SPOT_YOURS; }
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
    if (to == KEPT_SECTION) { arena_sit(l, station, arena_watch(l, rings), LOOKS); return; }
    if (to && arena_used(l, kept, to - 1) < ring && to <= rings) { arena_put(l, station, to - 1); return; }
    to = arena_spot_for(l, kept, ring, rings);
    if (to != NO_GROUP) arena_put(l, station, to);
    else arena_sit(l, station, l->in[station] ? l->group[station] : arena_watch(l, rings), NEXT);
}

/* ---- rounds ---- With several sections both rotations go by rounds. All sections with two players start together, once everybody in
 * them has said that he is ready (+); none starts before. When the round's last fight is back in the arena, everybody moves at once:
 *   - King of the hill: the winners a section up, the losers one down; the first section's winner stays, the lowest section's
 *     loser goes to the back of the line for the first in it;
 *   - Normal: as many from the line as have a place come in, for those with the most fights in a row (the losers first), and all
 *     get new opponents: whom each has not met for longest (arena_pair).
 * Then they have READY_ALL_MS. Who is not ready by then goes to the back of the line, and the second time running to the stands; who
 * is below moves up, the line fills in at the bottom, and the new ones have READY_NEW_MS. Nobody is seated so late that it would take longer
 * than READY_MOST_MS in all. One who is left alone, at the bottom, sits the round out. A fight without a result: who stood higher in the
 * round before counts as its winner, else who has been here longer. Who leaves holds up nobody: the other one has won. */
#define READY_ALL_MS 30000u
#define READY_NEW_MS 15000u
#define READY_MOST_MS 90000u
#define SETTLES_MS 3000u  /* not a start sooner than this after somebody has come in: who presses + a moment later is in this round as well */
#define ROUND_TOLD_MS 700u   /* the last fight is over: so long everybody hears who has won, before anybody moves */
#define ROUND_SCENE_MS 6700u /* and so long at most the screens show how all move (gpu_arena_scene.h): the clock and a start wait for it */
#define ROUND_HEARD_MS 400u  /* (they begin a little later than the host) */
#define START_MS 30000u   /* a section that was told to start and has not begun by then: its two sit this one out */
enum { ROUND_IDLE, ROUND_READY, ROUND_RUN };
static u32 arena_round_line(const ArenaLine *l, const ArenaRound *r, u8 *who) {   /* the line, its first one first; not who was too late, nor who is not there to come */
    u32 n = 0;
    for (u32 i = 0; i < STATIONS; i++) {
        if (!l->in[i] || !arena_next(l, i) || l->busy[i]) continue;
        u32 k = n++;
        for (; k && l->since[who[k - 1]] > l->since[i]; k--) who[k] = who[k - 1];
        who[k] = (u8)i;
    }
    return n;
}
static void arena_round_out(ArenaLine *l, u32 i) { arena_sit(l, i, 0, NEXT); l->since[i] = ++l->clock; l->fights[i] = 0; }   /* to the back of the line */
static void arena_round_stands(ArenaLine *l, u32 i) { arena_sit(l, i, 0, LOOKS); l->since[i] = 0; l->fights[i] = 0; }   /* to the stands: out of the line, and nobody calls him in */
/* Everybody of `who` (NO_GROUP: nobody) into the sections, two each from the first on; whoever is there already stays as it is. */
static void arena_round_seat(ArenaLine *l, const u8 *who, u32 n) {
    u32 moves = 0;
    for (u32 k = 0; k < n; k++) if (who[k] != NO_GROUP && !(arena_holds(l, who[k]) && l->group[who[k]] == k / 2)) { moves |= 1u << k; l->in[who[k]] = 0; }
    for (u32 k = 0; k < n; k++) if (moves >> k & 1) { arena_put(l, who[k], k / 2); l->since[who[k]] = 0; }
}
/* Those in the sections from the top, the winner of a section before its loser as they would stand with nobody gone. */
static u32 arena_round_seated(const ArenaLine *l, const ArenaRound *r, u32 rings, u8 pair[RINGS][2]) {
    u32 n = 0;
    for (u32 g = 0; g < rings; g++) {
        u32 a = NO_GROUP, b = NO_GROUP;
        for (u32 i = 0; i < STATIONS; i++) if (arena_holds(l, i) && l->group[i] == g) { if (a == NO_GROUP) a = i; else b = i; }
        if (a == NO_GROUP) continue;
        if (b != NO_GROUP) {
            int first = r->result[a] == WON || r->result[b] == LOST ? 1 : r->result[b] == WON || r->result[a] == LOST ? 0
                : r->was[a] != r->was[b] ? r->was[a] && (!r->was[b] || r->was[a] < r->was[b]) : r->came[a] < r->came[b];
            if (!first) { u32 t = a; a = b; b = t; }
        }
        pair[n][0] = (u8)a; pair[n][1] = (u8)b; n++;
    }
    return n;
}
/* New opponents: m players (an odd one out with NO_GROUP, which stands for sitting out) in pairs so that nobody meets one he has just met:
 * of all ways the one whose latest meeting is longest ago, then the next one. While there are pairs that have never met, not a way after
 * which some of them could no longer be used up: so everybody meets everybody before anybody meets anybody again. Of equal ways
 * the one that moves the fewest chips. out: the pairs, section by section. */
typedef struct ArenaPair { const ArenaLine *l; const ArenaRound *r; u8 who[8], new_[8], at[8]; u32 m, best_moves; u64 best; int best_whole, any; u8 out[8]; } ArenaPair;
static u32 arena_met(const ArenaPair *p, u32 a, u32 b) {
    u32 x = p->who[a], y = p->who[b];
    return x == NO_GROUP ? p->r->bye[y] : y == NO_GROUP ? p->r->bye[x] : p->r->met[x][y];
}
static int arena_whole(const u8 *open, u32 m, u32 used, u32 day) {   /* can the pairs still open (a bit each) be used up in rounds in which everybody plays? used: who plays in this one */
    u8 left_[8];
    u32 a = 0;
    if (!open[0] && !used) return 1;
    if (!used) { for (u32 b = 1; b < m; b++) if (open[0] >> b & 1) { day = b; break; } }
    while (a < m && used >> a & 1) a++;
    if (a == m) return arena_whole(open, m, 0, 0);
    for (u32 b = a + 1; b < m; b++) {
        if (used >> b & 1 || !(open[a] >> b & 1) || (!a && b != day)) continue;
        memcpy(left_, open, m);
        left_[a] &= (u8)~(1u << b); left_[b] &= (u8)~(1u << a);
        if (arena_whole(left_, m, used | 1u << a | 1u << b, day)) return 1;
    }
    return 0;
}
static void arena_pair_look(ArenaPair *p) {   /* (new_: each pair's two, one after the other) */
    u32 n = p->m / 2, late[4] = {0}, bye = NO_GROUP;
    u64 cost = 0;
    for (u32 k = 0; k < n; k++) {
        u32 v = arena_met(p, p->new_[2 * k], p->new_[2 * k + 1]), j = k;
        for (; j && late[j - 1] < v; j--) late[j] = late[j - 1];
        late[j] = v;
        if (p->who[p->new_[2 * k]] == NO_GROUP || p->who[p->new_[2 * k + 1]] == NO_GROUP) bye = k;
    }
    for (u32 k = 0; k < 4; k++) cost = cost << 16 | (late[k] & 0xffff);
    if (p->any && cost > p->best) return;
    int whole = 1;
    if (!cost && p->m > 4) {
        u8 open[8] = {0};
        for (u32 a = 0; a < p->m; a++) for (u32 b = 0; b < p->m; b++) if (a != b && !arena_met(p, a, b)) open[a] |= (u8)(1u << b);
        for (u32 k = 0; k < n; k++) { u32 a = p->new_[2 * k], b = p->new_[2 * k + 1]; open[a] &= (u8)~(1u << b); open[b] &= (u8)~(1u << a); }
        for (u32 a = 1; a < p->m; a++) whole &= __builtin_popcount(open[a]) == __builtin_popcount(open[0]);
        if (whole) whole = arena_whole(open, p->m, 0, 0);
    }
    if (p->any && cost == p->best && whole < p->best_whole) return;
    u32 best = ~0u, order = 0;
    for (u32 way = 0; way < 256; way++) {   /* (which pair in which section: two bits each) */
        u32 seen = 0, moves = 0;
        for (u32 k = 0; k < n; k++) {
            u32 g = way >> 2 * k & 3;
            if (g >= n || (k == bye && g != n - 1)) { seen = 0; break; }
            seen |= 1u << g;
            for (u32 j = 0; j < 2; j++) moves += p->who[p->new_[2 * k + j]] != NO_GROUP && p->at[p->new_[2 * k + j]] != g;
        }
        if (way >> 2 * n || seen != (1u << n) - 1) continue;
        if (moves < best) { best = moves; order = way; }
    }
    if (p->any && cost == p->best && whole == p->best_whole && best >= p->best_moves) return;
    p->any = 1; p->best = cost; p->best_whole = whole; p->best_moves = best;
    for (u32 k = 0; k < n; k++) for (u32 j = 0; j < 2; j++) p->out[2 * (order >> 2 * k & 3) + j] = p->who[p->new_[2 * k + j]];
}
static void arena_pair_all(ArenaPair *p, u32 used, u32 n) {
    u32 a = 0;
    if (n == p->m) { arena_pair_look(p); return; }
    while (used >> a & 1) a++;
    for (u32 b = a + 1; b < p->m; b++) if (!(used >> b & 1)) { p->new_[n] = (u8)a; p->new_[n + 1] = (u8)b; arena_pair_all(p, used | 1u << a | 1u << b, n + 2); }
}
static u32 arena_pair(const ArenaLine *l, const ArenaRound *r, u8 *who, u32 n) {   /* who: in what order they are given it; back: section by section */
    ArenaPair p;
    memset(&p, 0, sizeof p);
    if (n < 2) return n;
    p.l = l; p.r = r;
    for (u32 k = 0; k < n; k++) { p.who[k] = who[k]; p.at[k] = arena_holds(l, who[k]) ? l->group[who[k]] : 0xff; }
    p.m = n;
    if (n & 1) { p.who[p.m] = NO_GROUP; p.at[p.m++] = 0xff; }
    arena_pair_all(&p, 0, 0);
    memcpy(who, p.out, p.m);
    if (n & 1 && who[n - 1] == NO_GROUP) { who[n - 1] = who[n]; who[n] = NO_GROUP; }
    return n;
}
/* So long the screens show how all come from their places (was: the section + 1, 0: none) to the new ones. */
static u32 arena_round_shows(const ArenaLine *l, const u8 was[STATIONS]) {
    u32 moves = 0, out = 0, in = 0;
    for (u32 i = 0; i < STATIONS; i++) {
        u32 is = arena_holds(l, i) ? l->group[i] + 1u : 0;
        if (was[i] && is) moves += was[i] != is; else { out += was[i] && l->in[i]; in += is != 0; }
    }
    return arena_scene_ms(moves, out, in);
}
/* The next round's places, all at once. */
static void arena_round_move(ArenaLine *l, ArenaRound *r, u32 rings) {
    u8 pair[RINGS][2], who[2 * STATIONS], line[STATIONS];
    u32 n = 0, seats = 2 * rings, k = arena_round_seated(l, r, rings, pair), waits = arena_round_line(l, r, line), at = 0;
    if (!k) return;
    if (l->hill) {
        who[n++] = pair[0][0];
        for (u32 g = 0; g < k; g++) {
            if (g + 1 < k) who[n++] = pair[g + 1][0];
            if (pair[g][1] != NO_GROUP) who[n++] = pair[g][1];
        }
        if (n + waits > seats && n == seats) arena_round_out(l, who[--n]);   /* (the lowest section's loser) */
        while (n < seats && at < waits) who[n++] = line[at++];
    } else {
        for (u32 j = 0; j < 2; j++) for (u32 g = 0; g < k; g++) if (pair[g][j] != NO_GROUP) who[n++] = pair[g][j];   /* (the winners first) */
        u32 out = waits > seats - n ? waits - (seats - n) : 0, goes = 0;
        if (out > n) out = n;
        for (; out; out--) {
            u32 best = NO_GROUP;
            for (u32 a = 0; a < n; a++) {
                if (goes >> a & 1) continue;
                if (best == NO_GROUP) { best = a; continue; }
                u32 x = who[a], y = who[best], fx = l->fights[x], fy = l->fights[y];
                if (fx > fy || (fx == fy && ((r->result[x] == LOST) > (r->result[y] == LOST) || ((r->result[x] == LOST) == (r->result[y] == LOST) && r->came[x] < r->came[y])))) best = a;
            }
            goes |= 1u << best;
        }
        u32 stays = 0;
        for (u32 a = 0; a < n; a++) if (goes >> a & 1) arena_round_out(l, who[a]); else who[stays++] = who[a];
        n = stays;
        while (n < seats && at < waits) who[n++] = line[at++];
        n = arena_pair(l, r, who, n);
    }
    arena_round_seat(l, who, n);
}
/* While they get ready: the free places are for the line, and gaps are closed from below. Before the first round everybody may sit where
 * he likes (arena_round_ask); then only two who are each alone are put together, once nobody else is about to start or their time is up. */
#define ALONE_MS 10000u
static int arena_round_fill(ArenaLine *l, const ArenaRound *r, u32 rings) {   /* (1: somebody new has a place) */
    u8 who[2 * STATIONS], line[STATIONS], alone[RINGS];
    u32 n = 0, waits = arena_round_line(l, r, line), gap = 0, late = r->since && l->now + READY_NEW_MS > r->since + READY_MOST_MS, lone = 0, m = 0, full = 0;
    int new_ = 0, first = r->no <= 1;
    for (u32 i = 0; i < STATIONS; i++) if (arena_holds(l, i) && l->hot[i]) return 0;
    for (u32 k = 0; first && k < waits; k++) {
        u32 to = NO_GROUP;
        if (late && !(r->ready >> line[k] & 1)) continue;
        for (u32 has = 2; has-- && to == NO_GROUP; ) for (u32 g = 0; g < rings && to == NO_GROUP; g++) if (arena_holders(l, g) == has) to = g;
        if (to == NO_GROUP) break;
        l->in[line[k]] = 0; arena_put(l, line[k], to); l->since[line[k]] = 0;
        new_ = 1;
    }
    for (u32 g = 0; g < rings; g++) {
        u32 has = arena_holders(l, g);
        if (has && lone) gap = 1;
        if (has < 2) lone = 1;
        m += has == 1; full += has == 2;
    }
    if (first && !(r->until && l->now >= r->until) && (m < 2 || full || l->now - r->seated < ALONE_MS)) return new_;
    m = 0;
    for (u32 g = 0; g < rings; g++) for (u32 k = 0; k < STATIONS; k++) {   /* (the ladder keeps its order; else who has an opponent keeps him) */
        u32 i = arena_nth(l, g, k);
        if (i == NO_GROUP || !arena_holds(l, i)) continue;
        if (arena_holders(l, g) == 1 && (first || !l->hill)) alone[m++] = (u8)i; else who[n++] = (u8)i;
    }
    for (u32 k = 0; k < m; k++) who[n++] = alone[k];
    for (u32 k = 0; !first && k < waits && n < 2 * rings; k++) if (!late || r->ready >> line[k] & 1) { who[n++] = line[k]; new_ = 1; }
    if (!gap && !new_) return 0;
    for (u32 k = 0; !l->hill && !first && k + 1 < n; k += 2) if (r->met[who[k]][who[k + 1]] == r->no - 1) { n = arena_pair(l, r, who, n); break; }   /* (these two have just met) */
    arena_round_seat(l, who, n);
    return new_;
}
/* The line's numbers in its order, then those of the stands: so every screen shows who is next. */
static void arena_round_number(ArenaLine *l) {
    for (u32 i = 0; i < STATIONS; i++) {
        if (!l->in[i] || arena_holds(l, i)) continue;
        u32 n = 0, next = arena_next(l, i);
        for (u32 k = 0; k < STATIONS; k++) if (k != i && l->in[k] && !arena_holds(l, k)) n += arena_next(l, k) != next ? !next : next ? l->since[k] < l->since[i] : k < i;
        l->ticket[i] = (i32)(LINE_FIRST + 8 * n + (next ? NEXT : LOOKS));
    }
}
/* A fight is over (l->tie: nobody has lost it). */
static void arena_round_over(ArenaLine *l, ArenaRound *r, u32 loser) {
    u32 g = l->group[loser], other = NO_GROUP;
    for (u32 i = 0; i < STATIONS; i++) if (i != loser && arena_holds(l, i) && l->group[i] == g) other = i;
    if (!(r->open >> g & 1)) return;
    r->open &= (u8)~(1u << g);
    l->fights[loser]++;
    r->result[loser] = l->tie ? 0 : LOST;
    if (other == NO_GROUP) return;
    l->fights[other]++;
    r->result[other] = l->tie ? 0 : WON;
}
/* What a player asks for. */
static int arena_round_ask(ArenaLine *l, ArenaRound *r, u8 *kept, u32 rings, u32 station, u32 what) {
    if (station >= STATIONS) return SPOT_NONE;
    if (!l->in[station]) {   /* (it joins, or his chip was in his hand: that takes him out of the line for a moment. arena_round_came) */
        kept[station] = what == ASK_SECTION ? KEPT_SECTION : what < ASK_WATCH && what - ASK_RING < rings ? (u8)(what - ASK_RING + 1) : 0;
        return SPOT_YOURS;
    }
    if (what == ASK_READY) {
        r->missed &= ~(1u << station);
        if (arena_is(l, station) == LOOKS) arena_round_out(l, station);
        if (r->phase != ROUND_RUN) r->ready |= 1u << station;
        return SPOT_YOURS;
    }
    if (what == ASK_NOT_READY) { if (r->phase == ROUND_RUN) return SPOT_BUSY; r->ready &= ~(1u << station); return SPOT_YOURS; }
    if (what == ASK_COME || (what < ASK_WATCH && arena_spot_of(l, station) == what - ASK_RING)) return SPOT_YOURS;
    if (what == ASK_SECTION || what == ASK_NEXT) {   /* (to the stands: he sits out, until he presses + or sets his chip elsewhere; to the waiting area: the back of the line) */
        if (l->hot[station] || (r->phase == ROUND_RUN && arena_holds(l, station) && r->open >> l->group[station] & 1)) return SPOT_BUSY;
        r->ready &= ~(1u << station); r->missed &= ~(1u << station);
        if (what == ASK_SECTION) arena_round_stands(l, station); else if (!arena_next(l, station)) arena_round_out(l, station);
        return SPOT_YOURS;
    }
    if (what >= ASK_WATCH) return SPOT_NONE;
    u32 to = what - ASK_RING, has = to < rings ? arena_holders(l, to) : 2;   /* (another section: the first round's places are free; later only one across from a player who is alone, which is the lowest section's) */
    if (to >= rings) return SPOT_NONE;
    if (r->phase == ROUND_RUN) return SPOT_BUSY;
    if (has >= 2) return SPOT_TAKEN;
    if (r->no > 1 && has != 1) return SPOT_ROUND;
    l->in[station] = 0; arena_put(l, station, to); l->since[station] = 0;
    r->ready &= ~(1u << station); r->missed &= ~(1u << station); r->seated = l->now;
    return SPOT_YOURS;
}
/* He is in the line, and had asked for a place before that: the section he has set his chip in, if that still goes, or the stands. */
static void arena_round_came(ArenaLine *l, ArenaRound *r, u8 *kept, u32 rings, u32 station) {
    u32 to = kept[station];
    kept[station] = 0;
    if (!to || l->hot[station]) return;
    if (to == KEPT_SECTION) { arena_round_stands(l, station); return; }
    to--;
    if (to >= rings || arena_spot_of(l, station) == to) return;
    u32 has = arena_holders(l, to);
    if (r->phase == ROUND_RUN || has >= 2 || (r->no > 1 && has != 1)) {   /* (not there: back to where he was) */
        to = r->out_at[station] ? r->at[station] - 1u : RINGS;
        if (to >= rings || arena_holders(l, to) >= 2) return;
    }
    l->in[station] = 0; arena_put(l, station, to); l->since[station] = 0;
    r->seated = l->now;
}
/* The host's look at it, often. on: a bit a section whose fight is on. */
static void arena_round_step(ArenaLine *l, ArenaRound *r, u32 rings, u32 on) {
    if (!r->up) {   /* (it begins here, or this game has just become the host: the fights that are on are a round) */
        memset(r, 0, sizeof *r);
        r->up = 1; r->no = 1; r->since = l->now;
        r->open = r->began = (u8)on; r->phase = on ? ROUND_RUN : ROUND_IDLE;
    }
    for (u32 i = 0; i < STATIONS; i++) {
        if (!l->in[i]) { r->ready &= ~(1u << i); r->missed &= ~(1u << i);
            if (!r->out_at[i]) r->out_at[i] = l->now ? l->now : 1;
            if (l->now < r->out_at[i] + ROUND_FORGET_MS) continue;   /* (his chip may be in his hand) */
            r->result[i] = r->was[i] = r->at[i] = 0; r->came[i] = 0; r->bye[i] = 0; for (u32 k = 0; k < STATIONS; k++) r->met[i][k] = r->met[k][i] = 0; continue; }
        r->out_at[i] = 0;
        r->at[i] = arena_holds(l, i) && l->group[i] < rings ? (u8)(l->group[i] + 1) : 0;
        if (!r->came[i]) r->came[i] = ++r->comes;
        if (l->busy[i]) r->ready &= ~(1u << i);   /* (off to choose another fighter) */
        if (!l->hot[i] && ((!arena_holds(l, i) && !arena_next(l, i) && arena_is(l, i) != LOOKS) || (arena_holds(l, i) && (l->group[i] >= rings || arena_rank(l, i) >= 2)))) arena_round_out(l, i);
        if (arena_next(l, i) && !l->since[i]) l->since[i] = ++l->clock;
    }
    for (u32 g = 0; g < RINGS; g++) {   /* (a number the game gave) */
        int wrong = 0, hot = 0;
        for (u32 i = 0; i < STATIONS; i++) if (arena_holds(l, i) && l->group[i] == g) { wrong |= (u32)l->ticket[i] / RING_TICKETS != g; hot |= l->hot[i]; }
        if (wrong && !hot) arena_number(l, g);
    }
    arena_round_number(l);
    if (r->phase == ROUND_RUN) {
        int hot = 0;
        r->began |= (u8)on;
        for (u32 g = 0; g < rings; g++) {
            u32 a = NO_GROUP, n = 0, holds = 0;
            for (u32 i = 0; i < STATIONS; i++) if (arena_holds(l, i) && l->group[i] == g) { a = i; n++; holds |= l->hot[i]; }
            hot |= holds != 0;
            if (!(r->open >> g & 1)) continue;
            if (n == 1 && !holds) { r->open &= (u8)~(1u << g); r->result[a] = WON; l->fights[a]++; }
            else if (!n || (!(r->began >> g & 1) && !holds && l->now - r->since >= START_MS)) r->open &= (u8)~(1u << g);
        }
        if (r->open || (hot && rings > 1)) { r->done = 0; return; }
        if (!r->done) r->done = l->now ? l->now : 1;
        if (l->now - r->done < ROUND_TOLD_MS) return;
        for (u32 i = 0; i < STATIONS; i++) if (arena_holds(l, i)) { u32 g = l->group[i]; if (arena_holders(l, g) < 2 && !r->result[i]) r->bye[i] = r->no; }
        u8 now_[STATIONS] = {0};
        for (u32 i = 0; i < STATIONS; i++) if (arena_holds(l, i)) now_[i] = (u8)(l->group[i] + 1);
        arena_round_move(l, r, rings);
        memcpy(r->was, now_, sizeof now_);
        memset(r->result, 0, sizeof r->result);
        r->no++; r->phase = ROUND_IDLE; r->ready = 0; r->done = 0; r->scene = 0;
        if (rings > 1) { u32 ms = arena_round_shows(l, now_) + ROUND_HEARD_MS; r->scene = l->now + (ms < ROUND_SCENE_MS ? ms : ROUND_SCENE_MS); }
    }
    if (r->phase == ROUND_READY && l->now >= r->until) {
        u32 late = 0;
        for (u32 i = 0; i < STATIONS; i++) if (arena_holds(l, i) && !l->hot[i] && arena_holders(l, l->group[i]) == 2 && !(r->ready >> i & 1)) late |= 1u << i;
        for (u32 i = 0; i < STATIONS; i++) if (late >> i & 1) { if (r->missed >> i & 1) arena_round_stands(l, i); else arena_round_out(l, i); r->missed ^= 1u << i; }
    }
    if (r->phase == ROUND_IDLE) r->since = 0;   /* (nobody is asked yet) */
    int new_ = arena_round_fill(l, r, rings);
    arena_round_number(l);
    if (new_ || r->phase == ROUND_IDLE) r->seated = l->now;
    u32 full = 0, wait = 0, all = 0;
    for (u32 g = 0; g < rings; g++) full |= (u32)(arena_holders(l, g) == 2) << g;
    for (u32 i = 0; i < STATIONS; i++) if (arena_holds(l, i) && full >> l->group[i] & 1) { all++; wait += !(r->ready >> i & 1); }
    if (!full) { r->phase = ROUND_IDLE; r->since = r->until = 0; return; }
    if (r->phase == ROUND_IDLE) { r->phase = ROUND_READY; r->since = r->scene > l->now ? r->scene : l->now; r->until = r->since + READY_ALL_MS; }
    else if (wait && (new_ || l->now >= r->until) && r->until < l->now + READY_NEW_MS) { r->until = l->now + READY_NEW_MS; if (r->until > r->since + READY_MOST_MS) r->until = r->since + READY_MOST_MS; }
    if (wait || !all || l->now - r->seated < SETTLES_MS || l->now < r->scene) return;
    r->phase = ROUND_RUN; r->since = l->now; r->until = 0; r->open = (u8)full; r->began = 0; r->ready = 0;
    memset(r->result, 0, sizeof r->result);
    for (u32 a = 0; a < STATIONS; a++) for (u32 b = 0; b < STATIONS; b++) if (a != b && arena_holds(l, a) && arena_holds(l, b) && l->group[a] == l->group[b]) r->met[a][b] = r->no;
}
/* What everybody's screen has to know, in 16 bits: the phase, a bit a player (ready; while the fights are on: has won), and how many seconds are left. */
static u32 arena_round_pack(const ArenaRound *r, u64 now) {
    u32 who = r->ready, left_ = r->phase == ROUND_READY && r->until > now ? (u32)((r->until - now + 999) / 1000) : 0;
    if (r->phase == ROUND_RUN) { who = 0; for (u32 i = 0; i < 8; i++) who |= (u32)(r->result[i] == WON) << i; }
    return r->phase | (who & 0xff) << 2 | (left_ > 63 ? 63 : left_) << 10;
}

/* The seconds on the screens. The clock of the first ones begins as the scene between two rounds ends, and is told a moment before: so it
 * stands at its most until then. */
static u32 arena_round_left(u64 until, u64 now) {
    u64 left_ = until > now ? (until - now + 999) / 1000 : 0;
    return left_ > READY_ALL_MS / 1000 ? READY_ALL_MS / 1000 : (u32)left_;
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
typedef struct ArenaMark { u32 max, turn, what, tally, one, hill; } ArenaMark;   /* (tally 2: the two are arena_round_pack's) */   /* hill: the host's rotation is King of the hill; (0x10, always: this game knows the two rotations. One without it counts as an old game: one ring); one: the host keeps one ring for now, an old game is here; turn, what: a player asks for a spot (the ring + 1), or the host's answer to that turn (SPOT_*); tally: the two are arena_tally_pack's */
static void arena_mark(u8 *m, ArenaMark a) {
    u32 h = 2166136261u;
    m[0] = 'O'; m[1] = 'R'; m[2] = (u8)((a.hill ? 0x80 : 0) | (a.tally == 2 ? 0x60 : a.tally ? 0x40 : 0x20) | 0x10 | (a.one ? 8 : 0) | a.max); m[3] = (u8)a.turn; m[4] = (u8)a.what;
    for (u32 i = 0; i < 5; i++) h = (h ^ m[i]) * 16777619u;
    m[5] = (u8)(h >> 8); m[6] = (u8)(h >> 20);
}
static u32 arena_mark_read(const u8 *m, ArenaMark *a) {
    u8 want[RULE_BYTES];
    a->max = m[2] & 7; a->turn = m[3]; a->what = m[4]; a->tally = !(m[2] >> 6 & 1) ? 0 : m[2] >> 5 & 1 ? 2 : 1; a->one = m[2] >> 3 & 1; a->hill = m[2] >> 7;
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

/* The screen is set up again after a fight, and a token is put on a spot there: which one of the line it gets instead, or NO_GROUP: that one
 * is right. Those of the other sections come with the spot of the ring they fought on (place 1); those who still fight, and those who
 * wait in the arena's own line, with one that there is none of (255 and 254), and then they are not to be seen at all. (taken: the line's.) */
static u32 arena_setup_spot(const u8 *taken, u32 spots, u32 place, u32 spot) {
    u32 to = arena_free_slot(taken, spots, place == 1 ? 0 : spot);
    return place == 2 && to == spot ? NO_GROUP : to;
}

/* Eight players fill all eight spots of the screen (two in the ring, six in the line): with none free nobody could move, and
 * after a swap every start was called off. Then the one who belongs on a spot may take it from one who does not: whose
 * spot that is (right: each token's own, place | spot << 8), or NO_GROUP: left as it is. The other one is moved at its turn. */
static u32 arena_spot_holder(const u8 *taken, u32 spots, u32 want, u32 place, const u32 *right) {
    if (want >= spots || !taken[2 * want]) return NO_GROUP;
    u32 who = taken[2 * want + 1];
    return who < STATIONS && right[who] != (place | want << 8) ? who : NO_GROUP;
}

/* A seat a start can go on with: its fighter is known (+ 0x30), and it is taken by a person's game (+ 2: 2). One the game has only
 * just handed out has 1 there and lacks the word at + 0x4c, and with that both can say "ready" and no start step ever begins. */
static int arena_seat_whole(const u8 *seat) { u64 f; memcpy(&f, seat + 0x30, 8); return seat[2] == 2 && f >> 56 == 0xc1 && f << 24; }
/* Is this one to be kept in place of the one kept so far (NULL: none)? A half one never in place of a whole one with the same fighter. */
static int arena_seat_better(const u8 *seat, const u8 *kept) {
    u64 f;
    memcpy(&f, seat + 0x30, 8);
    if (f >> 56 != 0xc1 || !(f << 24)) return 0;
    return !kept || arena_seat_whole(seat) || !arena_seat_whole(kept) || memcmp(seat + 0x30, kept + 0x30, 8);
}
/* What was lost of a seat out of the one kept: all but whose it is, its place (+ 4) and how far its player is (+ 0x48). */
static void arena_seat_mend(u8 *seat, const u8 *kept) {
    seat[2] = kept[2]; seat[3] = kept[3];
    memcpy(seat + 0x20, kept + 0x20, 0x28);
    memcpy(seat + 0x4c, kept + 0x4c, SEAT - 0x4c);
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

/* A chip's way to another place, counted in the game's own frames: straight, with a soft start and stop. One that gets a new
 * place on its way goes there from where it is, with the speed it has. (The game's own chips take 3/10 of what is left with every
 * frame: over the way between two rings that is a jump.) */
enum { GLIDE_OWN = 8, GLIDE_NEAR = 14, GLIDE_FAR = 20 };   /* (frames: the own chip into the slot it is set down at; up to 200 of the screen's 1920; further) */
static u32 arena_glide_frames(float dx, float dy, int own) {
    float d = dx * dx + dy * dy;
    return d < 0.25f ? 0 : d > 200.f * 200.f ? GLIDE_FAR : own ? GLIDE_OWN : GLIDE_NEAR;
}
static float arena_glide(float from, float speed, float to, u32 n, u32 frames, float *now) {   /* where it is after n frames; now: its speed there, a frame */
    if (n >= frames) { *now = 0; return to; }
    float t = (float)n / (float)frames, u = 1 - t;
    *now = 6 * t * u * (to - from) / (float)frames + speed * u * (1 - 3 * t);
    return from + (to - from) * t * t * (3 - 2 * t) + speed * (float)frames * t * u * u;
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
static int rounds_on(u64 s);
static int waits_rule(u64 s) { return spots && !watching && split && rings_on && arena_max > 1 && ld8(s + S_RING) == 2; }
static int waits_out(u64 s) { return waits_rule(s) && rings_now(s) > 1; }
static int rounds_on(u64 s) { return waits_out(s); }   /* (one ring for now, an old game is here: the game's own line, whose players look on) */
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
static struct { u32 state, reports; int fought, over; u64 back_at, lost_at, placed_at; u8 beaten_by; } turn[STATIONS];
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
static struct { u64 id, since; u32 says, one, hill; int fresh; } mate[STATIONS];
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
static const char *const SPOT_WORD[] = { "?", "yes", "taken", "busy", "no such ring", "has an opponent", "the next round decides" };
static struct { u32 turn, what, order, answer; u64 kept_at; } asked[STATIONS];
static u8 kept[STATIONS];
static u32 ask_order;
static u32 since[STATIONS], fights[STATIONS], line_clock;   /* (ArenaLine) */
static u8 last_foe[STATIONS];
static ArenaRound host_round;   /* (the host's) */
static u32 round_said;          /* (as it was told last) */
static u64 round_told, round_until;
static int round_say;           /* (the next own record carries it) */
static volatile struct { u32 on, phase, who, won, no; u64 until, run_at, phase_at; } round_now;   /* the round, as every game here knows it: arena_round_pack's; no: goes up as the fights are to start */
static void round_heard(u32 v, u64 now) {
    u32 phase = v & 3, left_ = v >> 10 & 63;
    u64 until = left_ ? now + 1000u * left_ : 0;
    if (phase == ROUND_RUN && round_now.phase != ROUND_RUN) { round_now.run_at = now; round_now.no++; round_now.won = 0; }
    if (phase == ROUND_RUN) round_now.won = v >> 2 & 0xff;
    if (phase != round_now.phase) round_now.phase_at = now;
    if (phase != round_now.phase) fprintf(stderr, "[arena] round: %s\n", phase == ROUND_RUN ? "all start" : phase == ROUND_READY ? "everybody gets ready" : "waits for players");
    if (!until || !round_now.until || until > round_now.until + 1200 || until + 1200 < round_now.until) round_now.until = until;
    round_now.who = v >> 2 & 0xff; round_now.phase = phase; round_now.on = 1;
}
static ArenaTally tally[TALLIES], shown[STATIONS];   /* (the host's; what is shown for each station, on every game) */
static u32 tally_say;   /* (the next own record carries this one's: station + 1) */
static ArenaTally shown_for(u64 s, u32 i) { u64 id = ld64(s + S_LIST + i * STATION + 8); return id && shown[i].id == id ? shown[i] : (ArenaTally){ id, 0, 0 }; }
static void tally_send(Cpu *c, u64 s);
static GuestFn *send_record_orig;
static void send_record_hook(Cpu *c) {   /* (its message is at sp - 0x90, on its own stack, not yet in use) */
    u8 mark[RULE_BYTES];
    u64 l = c->x[0], p = l ? ld64(l) : 0, s = p ? ld64(p) : 0;
    u32 to = (u32)c->x[2] & 0xff;
    ArenaMark a = { rings_on ? arena_max : 1, 0, 0, 0, rings_on && s && arena_is_host(s) && !mates_known(s), rings_on && hill_on };
    if (rings_on && s && ((u32)c->x[1] & 0xff) == station_of(s, ld64(s + S_SELF))) {
        if (round_say) { u32 v = arena_round_pack(&host_round, now_ms()); a.tally = 2; a.turn = v & 255; a.what = v >> 8; }
        else if (tally_say) {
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
    if (mate[from].id != id) { mate[from].id = id; mate[from].since = now_ms(); mate[from].fresh = 1; mate[from].says = mate[from].one = mate[from].hill = 0; }
    if (mate[from].says != says) fprintf(stderr, "[arena] rule: station %u%s says %u\n", from, id == ld64(s + S_LEADER) ? " (the host)" : "", says);
    mate[from].says = says; mate[from].one = a.one; mate[from].hill = a.hill;
    if (a.tally == 2) { if (id == ld64(s + S_LEADER) && !arena_is_host(s) && ld8(d + 0x78) == from) round_heard(a.turn | a.what << 8, now_ms()); return; }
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
        rings_on = !split && log_only; arena_max = 1; hill_on = 0; memset(&host_round, 0, sizeof host_round); memset((void *)&round_now, 0, sizeof round_now); round_said = 0; made = heard = one_ring = format_said = 0; said = times = 0;
        memset(mate, 0, sizeof mate);
        return;
    }
    u32 here = stations_here(s), host = station_of(s, ld64(s + S_LEADER)), max = arena_max;
    int is_host = arena_is_host(s);
    for (u32 i = 0; i < STATIONS; i++) {
        u64 id = ld64(s + S_LIST + i * STATION + 8);
        if (!(here >> i & 1)) mate[i].id = 0;
        else if (mate[i].id != id) { mate[i].id = id; mate[i].since = now; mate[i].says = mate[i].one = mate[i].hill = 0; mate[i].fresh = 1; }
    }
    if (is_host && !made && !(here & (here - 1)) && here) { max = rule_pick; hill_on = hill_pick; }   /* (made here: nobody else yet) */
    if (is_host || host < STATIONS) made = 1;
    if (!is_host && host < STATIONS) {   /* (a host that says nothing is an old game: its arena is the game's own) */
        if (mate[host].says) { max = mate[host].says; heard = 1; hill_on = mate[host].hill; }
        else if (!heard || now - mate[host].since > NEW_MS) max = 1;
    }
    if (max != arena_max) {
        if (max > 1 && !rings_install()) { fprintf(stderr, "[arena] rule: NOT ALL HOOKED: one ring\n"); return; }
        arena_max = max;
        if (max > 1) { split = 1; rings_on = 1; }
        fprintf(stderr, "[arena] rule: at most %u fights at once in this arena, %s (%s)\n", max, hill_on ? "King of the hill" : "normal rotation", is_host ? "made here" : "the host's");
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
        l->hot[i] = (u8)(l->busy[i] && ld32(at + 0x70) != 3 && !(arena_is_host(s) && mate_is(s, i, now) == MATE_NEW));
        l->beaten_by[i] = turn[i].fought ? NO_GROUP : turn[i].beaten_by;
    }
    memcpy(l->left, left, sizeof left);
    l->turn = left_turn;
    memcpy(l->since, since, sizeof since); memcpy(l->fights, fights, sizeof fights);
    memcpy(l->last, last_foe, sizeof last_foe);
    l->hill = (u8)hill_on; l->tie = 0; l->now = now;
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
static u32 arena_other_of(const ArenaLine *l, u32 station) {   /* (whom he fights in his section) */
    for (u32 i = 0; i < STATIONS; i++) if (i != station && arena_holds(l, i) && arena_holds(l, station) && l->group[i] == l->group[station]) return i;
    return NO_GROUP;
}
static void arena_host_turn(Cpu *c, u64 s) {
    u64 now = now_ms(), l = s + S_LIST;
    u32 ring = ld8(s + S_RING), rings = rings_now(s), loser = NO_GROUP, pending = 0, hold = 0, answer = 0, counted = 0, told = 0;
    if (ring < 2) return;
    for (u32 i = 0; i < STATIONS; i++) {
        u64 at = l + i * STATION;
        u32 state = ld64(at + 8) ? ld32(at + 0x70) : 0, was = turn[i].state;
        int in = (state | 4) == 12, was_in = (was | 4) == 12;
        if (!state) { memset(&turn[i], 0, sizeof turn[i]); memset(left[i], 0, sizeof left[i]); memset(&asked[i], 0, sizeof asked[i]); kept[i] = 0; since[i] = fights[i] = 0; last_foe[i] = 0; }
        if (in && !was_in) { last_foe[i] = 0; turn[i].fought = 1; turn[i].over = 0; turn[i].reports = 0; turn[i].lost_at = 0; turn[i].back_at = 0; turn[i].beaten_by = NO_GROUP; }
        if (was_in && state == 6) turn[i].back_at = now;
        turn[i].state = state;
    }
    ArenaLine line, before;
    arena_line_read(s, &line);
    for (u32 g = 0; g < RINGS; g++)
        for (u32 k = 0; k < ring; k++) { u32 i = arena_nth(&line, g, k); if (i != NO_GROUP && line.busy[i]) ring_busy_at[g] = now; }
    for (u32 i = 0; spots && ring == 2 && i < STATIONS; i++) {   /* (what the fighters' own games say of it) */
        if (!asked[i].what || asked[i].answer || asked[i].what < ASK_WON || !line.in[i] || !turn[i].fought || turn[i].over) continue;
        u32 other = arena_other_of(&line, i), lost = asked[i].what == ASK_LOST ? i : other;
        turn[i].over = 1;
        asked[i].answer = asked[i].turn << 8 | SPOT_YOURS;   /* (at once: the other one may still be on his way back) */
        asked[i].kept_at = now;
        if (i == station_of(s, ld64(s + S_SELF))) my.answered = SPOT_YOURS; else record_to(c, s, i);
        if (lost == NO_GROUP) continue;
        turn[lost].reports |= 1u << i;
        if (!turn[lost].lost_at) turn[lost].lost_at = now;
        fprintf(stderr, "[arena] host: station %u says: station %u has lost\n", i, lost);
    }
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
        if (!turn[a].back_at || !turn[b].back_at || (!(turn[a].over && turn[b].over) && (now - turn[a].back_at < RESULTS_MS || now - turn[b].back_at < RESULTS_MS))) continue;   /* (both games are through with it: at once) */
        loser = arena_longest(&line, a, b); line.tie = 1;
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
        if (other != NO_GROUP && turn[other].lost_at) line.tie = 1;   /* (both were named) */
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
        int rounds = rounds_on(s);
        if (rounds && host_round.up) for (u32 i = 0; i < STATIONS; i++) if (kept[i] && line.in[i]) arena_round_came(&line, &host_round, kept, rings, i);
        for (u32 i = 0; i < STATIONS; i++) if (kept[i] && (line.in[i] || !(stations_here(s) >> i & 1) || now - asked[i].kept_at > KEEP_MS)) kept[i] = 0;
        if (!rounds) { host_round.up = 0; arena_settle(&line, kept, ring, rings, loser); }
        else if (loser != NO_GROUP) arena_round_over(&line, &host_round, loser);
        for (;;) {   /* (what was asked, in the order it came) */
            u32 i = NO_GROUP;
            for (u32 k = 0; k < STATIONS; k++) if (asked[k].what && !asked[k].answer && (i == NO_GROUP || asked[k].order < asked[i].order)) i = k;
            if (i == NO_GROUP) break;
            int got = rounds ? asked[i].what >= ASK_OVER ? (turn[i].over = 1, SPOT_YOURS) : arena_round_ask(&line, &host_round, kept, rings, i, asked[i].what) : arena_ask(&line, kept, ring, rings, i, asked[i].what);
            asked[i].answer = asked[i].turn << 8 | (u32)got;
            asked[i].kept_at = now;
            answer |= 1u << i;
            fprintf(stderr, "[arena] host: station %u asks for %#x: %s\n", i, asked[i].what, SPOT_WORD[got]);
            if (!rounds) arena_settle(&line, kept, ring, rings, NO_GROUP);
        }
        if (rounds) {
            u32 on = 0, was = host_round.phase, no = host_round.no;
            for (u32 i = 0; i < STATIONS; i++) if (arena_holds(&line, i) && (turn[i].state | 4) == 12) on |= 1u << line.group[i];
            arena_round_step(&line, &host_round, rings, on);
            if (host_round.phase != was || host_round.no != no) fprintf(stderr, "[arena] host: round %u: %s, sections %#x\n", host_round.no, host_round.phase == ROUND_RUN ? "all start" : host_round.phase == ROUND_READY ? "they get ready" : "too few players", host_round.open);
            told = arena_round_pack(&host_round, now);
        }
        memcpy(since, line.since, sizeof since); memcpy(fights, line.fights, sizeof fights);
        memcpy(last_foe, line.last, sizeof last_foe);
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
    if (told && ((told ^ round_said) & 0x3ff || host_round.until != round_until || now - round_told > 3000)) {   /* (before the first one: 0, and nobody asks) */
        round_said = told; round_told = now; round_until = host_round.until;
        round_heard(told, now);
        round_say = 1; record_to(c, s, 0xff); round_say = 0;
    }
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
            if (!rounds_on(s)) arena_enter(&line, kept, ld8(s + S_RING), rings, station);
            else if (line.in[station]) kept[station] = 0;
            else { line.now = now_ms(); arena_round_out(&line, station); arena_round_came(&line, &host_round, kept, rings, station); }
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
static volatile u32 look_soon;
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
/* Each change of the fighter in a player's seat (c1ffff..: none): in the session's own seats, his own block and the host's. A start
 * waits for good for a player without one. */
static u8 own_seat[SEAT];   /* (fighter_keep: this player's seat as it last was with a fighter) */
static int own_seat_have;
static void fighters_look(u64 s, const char *what, u32 from) {
    static u64 was[3][8];
    if (!s) return;
    u32 self = station_of(s, ld64(s + S_SELF));
    for (u32 b = 0; self < 8 && b < 2; b++) {   /* (the session's seat, or his own block's: either may have it first) */
        u64 at = b ? s + S_BLOCKS + self * BLOCK + self * SEAT : s + 0x21098u + self * SEAT;
        u8 seat[SEAT];
        if (ld8(at) != self) continue;
        for (u32 i = 0; i < SEAT; i += 8) { u64 v = ld64(at + i); memcpy(seat + i, &v, 8); }
        if (!arena_seat_better(seat, own_seat_have ? own_seat : NULL)) continue;
        memcpy(own_seat, seat, SEAT);
        own_seat_have = 1;
        if (arena_seat_whole(seat)) break;
    }
    u32 h = station_of(s, starter_id ? host_id : ld64(s + S_LEADER));
    for (u32 b = 0; b < 3; b++) for (u32 i = 0; i < 8; i++) {
        u32 of = b == 1 ? i : h;
        if (b && of >= STATIONS) continue;
        u64 now = ld64((b ? s + S_BLOCKS + of * BLOCK : s + 0x21098u) + i * SEAT + 0x30);
        if (now == was[b][i]) continue;
        fprintf(stderr, "[arena] fighter of station %u, %s: %016llx -> %016llx (%s %d, %llu ms)\n", i, b == 0 ? "session" : b == 1 ? "his own" : "the host's",
                (unsigned long long)was[b][i], (unsigned long long)now, what, (int)from, (unsigned long long)(rt_now_ns() / 1000000u));
        was[b][i] = now;
    }
}
static void seats_look(u64 s, const char *what, u32 from) {
    fighters_look(s, what, from);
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
 * work still queued; S_SEATS: the seats, each with how far its player is, SEAT_STATE: 7 is wanted.) */
#define S_SEATS    0x21098u
#define SEAT_STATE 0x48u   /* (as the player's own game last said it with his seat; 11 as he sits down. + 0x30: an id) */
#define START_HELD_MS 1200u
static int seats_ask;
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
    u64 seats = 0;
    u32 ids = 0;
    for (u32 i = 0; i < 8; i++) { u64 at = s + S_SEATS + SEAT * i; seats |= (u64)(ld32(at + SEAT_STATE) & 0xf) << 4 * i | (u64)(ld8(at) & 0xf) << (32 + 4 * i); ids |= (u32)(ld64(at + 0x30) >> 56 == 0xc1) << i; }
    word ^= seats * 0x9e3779b97f4a7c15ull ^ ids ^ (u64)(ld64(s + 0x26918) != 0) << 60 ^ (u64)(ld64(s + 0x26948) != 0) << 61;
    if (word == told) return;
    if (!told) seats_ask = 1;
    told = word;
    fprintf(stderr, "[arena] the start is held: queued %d %d, the seats' states %08x (the first seat last), whose %08x, ids %#x\n", (int)ld64(s + 0x26918), (int)ld64(s + 0x26948), (u32)seats, (u32)(seats >> 32), ids);
    fprintf(stderr, "[arena] the start is held for %u ms: ready %#x, follow-up %s, request %d, others %u, %#x, %#x\n", (u32)(now - since), ready,
            ld64(s + 0x30) ? "under way" : "none", (i32)ld32(s + 0x70), busy, ld8(s + 0x26a60), ld8(s + 0x26aa0));
}
/* The start step counts a player as ready only if his seat says 7 and also which fighter he has (+ 0x30: 0xc1 above a 40-bit number;
 * 0x16a2da0). The same seat stands in several places: the session's own (S_SEATS), and in the block of each station. */
#define SEAT_FIGHTER 0x30u
static int seat_fighter(u64 at) { return ld64(at + SEAT_FIGHTER) >> 56 == 0xc1 && ld64(at + SEAT_FIGHTER) << 24; }
static u64 seat_in_block(u64 s, u32 of, u32 station) { return s + S_BLOCKS + of * BLOCK + station * SEAT; }
static void seats_fighters(u64 s, u32 ready) {
    u32 self = station_of(s, ld64(s + S_SELF)), h = station_of(s, starter_id ? host_id : ld64(s + S_LEADER));
    for (u32 i = 0; i < 8; i++) {
        if (!(ready >> i & 1)) continue;
        u64 at[4] = { s + S_SEATS + SEAT * i, seat_in_block(s, i, i), h < STATIONS ? seat_in_block(s, h, i) : 0, self < STATIONS ? seat_in_block(s, self, i) : 0 };
        static const char *const name[] = { "session", "his own", "the host's", "this game's" };
        fprintf(stderr, "[arena] the start is held: station %u's seat:", i);
        for (u32 k = 0; k < 4; k++) if (at[k]) fprintf(stderr, " %s %d.%u state %u fighter %016llx;", name[k], (int)(signed char)ld8(at[k]), ld8(at[k] + 2), ld32(at[k] + SEAT_STATE), (unsigned long long)ld64(at[k] + SEAT_FIGHTER));
        fprintf(stderr, "\n");
        if (seat_fighter(at[0])) continue;
        for (u32 k = 1; k < 4; k++) if (at[k] && ld8(at[k]) == i && seat_fighter(at[k])) {
            for (u32 b = 0x20; b < SEAT; b += 8) if (b != (SEAT_STATE & ~7u)) st64(at[0] + b, ld64(at[k] + b));
            fprintf(stderr, "[arena] the start is held: station %u's seat had no fighter: taken from %s copy\n", i, name[k]);
            break;
        }
    }
}
/* What holds a start back, asked as the start step asks it: how many it waits for, and which seats count as the ring's (their states are
 * in the line above). Said once for each start that is held. */
static void start_why(Cpu *c, u64 s) {
    u32 in = 0;
    Cpu after = *c;
    c->x[0] = s; rt_call(c, ARENA_OWN_GROUP); u32 group = (u32)c->x[0] & 0xff; *c = after;
    c->x[0] = s + S_LIST; c->x[1] = group; rt_call(c, ARENA_COUNT); u32 many = (u32)c->x[0]; *c = after;
    for (u32 i = 0; i < 8; i++) { c->x[0] = s; c->x[1] = group; c->x[2] = i; rt_call(c, ARENA_IN_RING); in |= ((u32)c->x[0] & 1) << i; *c = after; }
    seats_fighters(s, ld32(s + 0x26a34));
    c->x[0] = s; c->x[1] = 7; c->x[2] = 1; rt_call(c, ARENA_ALL_AT); u32 all = (u32)c->x[0] & 1; *c = after;
    fprintf(stderr, "[arena] the start is held: group %u, waits for %u, seats in the ring %#x, all at 7: %u, flags %u %u %u %u\n", group, many, in, all, ld8(s + 0x26a60), ld8(s + 0x26a61), ld8(s + 0x26a62), ld32(s + 0x26a38));
}
static void start_hook(Cpu *c) { arena_within(c, start_orig, 1); }
static void start_why_here(Cpu *c) { start_why(c, arena_now()); }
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
    if (s && s == arena_now()) { waits_look(s, "before the step", ~0u); fighters_look(s, "before the step", ~0u); }
    step_orig(c);
    if (s && s == arena_now()) { waits_look(s, "the step", ~0u); fighters_look(s, "the step", ~0u); }
    if (step_s) {
        step_s = 0;
        within = 0;
        if (ld64(s + S_LEADER) == starter_id) st64(s + S_LEADER, host_id);
        starter_id = 0;
    }
    if (split && s && s == arena_now() && !within) waits_again(c, s);
    if (++frame % 6) {
        if (look_soon && split && s && s == arena_now() && !within) { look_soon = 0; panel_look(s); }   /* (a chip has just got another spot) */
        return;
    }
    if (!within) rule_step(c, s);
    if (!split) return;
    if (!s || s != arena_now() || within) { if (!within) tokens_look(c, 0); panel_look(0); return; }
    start_held(s);
    if (seats_ask) { seats_ask = 0; Cpu after = *c; arena_within(c, start_why_here, 0); *c = after; }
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
/* Who is ready, in every ring: + there asks both players (0x190, from the one who pressed it), and each answers with 0x191: the top bit
 * says yes, without it the start is called off (B, or no answer in time). Their stations' state turns to 7 only once both have. */
#define ASKED_MS 20000u
static struct { u64 id, at; } sure[STATIONS];
static u64 asked_at[RINGS];
static void sure_none(u32 g) {
    asked_at[g] = 0;
    for (u32 i = 0; i < STATIONS; i++) if (arena_ring[i] == g) sure[i].at = 0;
}
static void sure_heard(u32 type, u32 from, u64 message) {
    u64 s = arena_now(), data = message ? ld64(message + 8) : 0, now = rt_now_ns() / 1000000u;
    if (!s || from >= STATIONS || arena_ring[from] >= RINGS || (type != 0x190 && type != 0x191)) return;
    u32 g = arena_ring[from];
    if (type == 0x190) { sure_none(g); asked_at[g] = now; }
    else if (!data || ld32(message) < 4 || !(ld32(data) >> 31)) sure_none(g);
    else { sure[from].id = ld64(s + S_LIST + from * STATION + 8); sure[from].at = now; }
}
static int is_sure(u64 s, u32 i) {
    u32 state = ld32(s + S_LIST + i * STATION + 0x70);
    return state == 7 || (state == 6 && sure[i].at && rt_now_ns() / 1000000u - sure[i].at < ASKED_MS && sure[i].id == ld64(s + S_LIST + i * STATION + 8));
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
    sure_heard(type, from, c->x[3]);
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
        snprintf(what, sizeof what, "%#x of", type); seats_look(s, what, from);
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
static u32 tokens_taken(u64 view, u32 place, u8 taken[32]) {   /* (the spots of the ring, 1, or the line, 2; how many) */
    u64 at = view + (place == 1 ? 0x4f8 : 0x548), first = ld64(at);
    u32 spots = first ? (u32)((ld64(at + 8) - first) >> 1) : 0;
    if (spots > 16) spots = 16;
    for (u32 i = 0; i < 2 * spots; i++) taken[i] = ld8(first + i);
    return spots;
}
static u32 token_free(u64 view, u32 place, u32 want) { u8 taken[32]; u32 spots = tokens_taken(view, place, taken); return arena_free_slot(taken, spots, want); }   /* a free spot there */
/* The screen, set up again after a battle, puts each fighter back on the ring spot it fought from: with two fights, two
 * tokens a spot, and the last one counts as the fighter there. The other group's go into the line. So do those of them who still
 * fight, and those who wait (arena_setup_spot): they were not to be seen until something became of them. */
static void put_token_hook(Cpu *c) {
    u64 s = arena_now();
    u32 station = (u32)c->x[1] & 0xff, place = (u32)c->x[2] & 0xff;
    if (c->x[30] == 0x71018984c4ull && s && (place == 1 || place == 2) && arena_other(s, station)) {
        u8 taken[32];
        u32 spots = tokens_taken(c->x[0], 2, taken), spot = arena_setup_spot(taken, spots, place, (u32)c->x[3] & 0xff);
        if (spot != NO_GROUP) {
            fprintf(stderr, "[arena] screen set up: station %u is the other group's: from %u/%u to 2/%u\n", station, place, (u32)c->x[3] & 0xff, spot);
            c->x[2] = 2; c->x[3] = spot;
        }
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
    static u64 given_up;   /* (the round's start that was given up) */
    u64 s = arena_now();
    int held = s && round_now.on && round_now.phase == ROUND_RUN && round_now.run_at && now - round_now.run_at >= START_MS - 4000u && given_up != round_now.run_at && state >= 2 && state <= 4 && !ld8(s + S_MATCH_ON);
    if (!held && (cross.keep || !arena_start_is_stale(now, own_moved_at, own_pressed_at, state))) return;
    if (held) given_up = round_now.run_at; else own_moved_at = 0;
    fprintf(stderr, "[arena] screen: %s (ring state %u): called off\n", held ? "this round's fight has not begun" : "the old ring's start is still up", state);
    Cpu after = *c;
    st8(screen + SCREEN_CALLED_OFF, 0);
    c->x[0] = screen; c->x[1] = 0; c->x[2] = 0;
    rt_call(c, ARENA_CALL_OFF);
    *c = after;
    if (held) {   /* (the session's part: the start step ends itself by its own way out, and the player is free again) */
        if (ld64(s + 0x60)) st32(s + 0x26a38, 1);
        c->x[0] = s; c->x[1] = 6;
        rt_call(c, ARENA_SAY_STATE);
        *c = after;
    }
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
static volatile int held_press;   /* (Start was pressed: with rounds it is not the game's, but says "ready") */
static volatile struct { u64 at; u32 plus, sure; } go;   /* the fights are to start: since when (0: no), and whether this game presses Start, or A in the game's window for it */
/* All start: the first of each section's two asks as if by Start, and both say yes in the game's own window, each game for its own
 * player: he has said it before. (One that asks and is not heard: the other one does, in turns.) */
#define GO_MS 24000u
static void go_step(u64 s, const ArenaLine *l, u32 self, u64 now) {
    static u32 no;
    u32 g = l->group[self], other = NO_GROUP;
    if (round_now.no != no) {
        no = round_now.no;
        for (u32 i = 0; i < STATIONS; i++) if (i != self && arena_holds(l, i) && l->group[i] == g) other = i;
        go.at = round_now.on && arena_holds(l, self) && other != NO_GROUP && now - round_now.run_at < 5000 ? now : 0;
        if (go.at) fprintf(stderr, "[arena] round: this player's fight is to start\n");
    }
    if (!go.at) return;
    if (ld8(s + S_MATCH_ON) || now - go.at > GO_MS || !arena_holds(l, self)) { go.at = 0; go.plus = go.sure = 0; return; }
    for (u32 i = 0; i < STATIONS; i++) if (i != self && arena_holds(l, i) && l->group[i] == g) other = i;
    u32 asks = (u32)screen_now(room_screen), asked_ = asked_at[g] && now - asked_at[g] < ASKED_MS;
    u64 turn_ = (now - go.at) % 5000;
    go.plus = !asked_ && (self < other ? turn_ >= 500 && turn_ < 640 : turn_ >= 3000 && turn_ < 3140);
    go.sure = asked_ && asks == 3 && !is_sure(s, self) && now % 500 < 140;
}
/* The fighter a player has chosen can get lost: his game has it in his seat, and the next look at the host's copy, which has not
 * heard of it yet, makes it none again (c1ffff0000000000), with nobody to say it once more. A start then waits for him for good. So
 * the seat is kept here as it was with a fighter, and put back and told again when that is gone while he is in the line. (He is
 * out of it while he chooses. One of whom nothing is known gets the game's own word for no choice: Random.) */
#define FIGHTER_NONE_MS 400u
#define FIGHTER_RANDOM 0xc1ffff0edaf3c863ull
static void fighter_keep(Cpu *c, u64 s, u32 self, int in) {
    static u64 none_at, out_at;
    int have = own_seat_have;
    u64 at = s + S_SEATS + self * SEAT, now = now_ms();
    if (self >= 8) return;
    if (!in) { if (!out_at) out_at = now; if (now - out_at > 1000) own_seat_have = 0; none_at = 0; return; }
    out_at = 0;
    if (ld8(at) != self || ld64(at + SEAT_FIGHTER) >> 56 != 0xc1) { none_at = 0; return; }
    u8 seat[SEAT];
    for (u32 i = 0; i < SEAT; i += 8) { u64 v = ld64(at + i); memcpy(seat + i, &v, 8); }
    if (arena_seat_whole(seat) || (seat_fighter(at) && !(have && arena_seat_whole(own_seat)))) {   /* (or his game has it, and the host has never heard of it: then nobody else has) */
        static u64 differs_at, told_of;
        static u32 tries;
        u32 host = station_of(s, ld64(s + S_LEADER));
        u64 mine = ld64(at + SEAT_FIGHTER), other = host < 8 && host != self ? seat_in_block(s, host, self) : at, there = ld64(other + SEAT_FIGHTER);
        int same = there == mine && ld8(other + 2) == ld8(at + 2);
        none_at = 0;
        if (told_of != mine) { told_of = mine; tries = 0; }
        if (same || tries >= 6 || ld32(s + S_LIST + self * STATION + 0x70) != 6 || ld8(s + S_MATCH_ON)) { differs_at = 0; return; }
        if (!differs_at) { differs_at = now; return; }
        if (now - differs_at < 700) return;
        differs_at = now; tries++;
        fprintf(stderr, "[arena] this player's fighter is %016llx, the host has %016llx (%u, %u): told again\n", (unsigned long long)mine, (unsigned long long)there, ld8(at + 2), ld8(other + 2));
        Cpu after = *c;
        if (tries < 3) { c->x[0] = s; c->x[1] = 6; rt_call(c, ARENA_SAY_STATE); }
        else {   /* (as the game says it, but to each one by itself) */
            u64 msg = (c->sp - SEAT_MESSAGE - 0x20) & ~0xFull;
            c->sp = msg;
            for (u32 i = 0; i < SEAT_MESSAGE; i += 8) st64(msg + i, 0);
            c->x[0] = msg; c->x[1] = at;
            rt_call(c, ARENA_SEAT_COPY);
            st8(msg + SEAT, (u8)self); st8(msg + SEAT + 1, (u8)self);
            for (u32 i = 0; i < STATIONS; i++) {
                if (i == self || !(stations_here(s) >> i & 1)) continue;
                c->x[0] = s; c->x[1] = i; c->x[2] = 0xb6; c->x[3] = msg; c->x[4] = SEAT_MESSAGE; c->x[5] = 0;
                rt_call(c, ARENA_SEND_ONE);
            }
        }
        *c = after;
        return;
    }
    if (ld32(s + S_LIST + self * STATION + 0x70) != 6 || ld8(s + S_MATCH_ON)) { none_at = 0; return; }
    if (!none_at) { none_at = now; return; }
    if (now - none_at < (have ? FIGHTER_NONE_MS : 1500u)) return;
    none_at = now;
    if (have) {
        u32 was = seat[2], state = 6;   /* (the line's word above: he is in the arena) */
        arena_seat_mend(seat, own_seat);
        memcpy(seat + SEAT_STATE, &state, 4);
        for (u32 i = 0; i < SEAT; i += 8) { u64 v; memcpy(&v, seat + i, 8); st64(at + i, v); }
        fprintf(stderr, "[arena] this player's seat was %u, is %u again\n", was, seat[2]);
    }
    if (!have) st64(at + SEAT_FIGHTER, FIGHTER_RANDOM);
    fprintf(stderr, "[arena] this player's fighter was lost: %016llx put back and told again%s\n", (unsigned long long)ld64(at + SEAT_FIGHTER), have ? "" : " (Random)");
    Cpu after = *c;
    c->x[0] = s; c->x[1] = 6;
    rt_call(c, ARENA_SAY_STATE);
    *c = after;
}
static void spots_step(Cpu *c, u64 s) {
    static u64 out_at;
    static u32 told;
    static int looked_on, waited, fought;
    static u64 up_at;
    int stands;
    u64 now = now_ms();
    u32 self = station_of(s, ld64(s + S_SELF)), want = __atomic_exchange_n(&my.want, 0, __ATOMIC_ACQ_REL);
    if (self >= STATIONS) return;
    ArenaLine l;
    arena_line_read(s, &l);
    fighter_keep(c, s, self, l.in[self]);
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
    if (ld8(s + S_MATCH_ON)) { out_at = 0; go.at = 0; fought = 1; up_at = 0; return; }
    if (!arena_screen_up()) up_at = 0; else if (!up_at) up_at = now;
    int rounds = rounds_on(s) && round_now.on, seated = arena_holds(&l, self), sure_ = self < 8 && round_now.who >> self & 1;
    go_step(s, &l, self, now);
    {
        static int was_seated;   /* (who goes to the line after a fight does so as they begin to get ready) */
        if (rounds && was_seated && !seated && l.in[self] && round_now.phase == ROUND_READY && now - round_now.phase_at > 5000) menu_toast(arena_is(&l, self) == LOOKS ? "Not ready twice in a row: you sit out. Press + to get back in line" : "You were not ready in time: you are at the back of the line");
        was_seated = seated;
    }
    if (__atomic_exchange_n(&held_press, 0, __ATOMIC_ACQ_REL) && rounds && !my.what && !want) {
        if (round_now.phase == ROUND_RUN && seated) menu_toast("The next round starts once all fights are over");
        else want = seated && sure_ ? ASK_NOT_READY : ASK_READY;
    }
    stands = arena_is(&l, self) == LOOKS;
    if (fought && !rounds) fought = 0;
    if (fought && up_at && now - up_at > 3000 && !want && !my.what) { want = !own_won ? ASK_OVER : own_won >> self & 1 ? ASK_WON : ASK_LOST; fought = 0; }   /* (the game's own word on who has lost comes some seconds later: waited for, a decided fight was a tie) */
    int in = l.in[self], free = ld32(s + S_LIST + self * STATION + 0x70) == 6 && !(in && (watching || arena_holds(&l, self)) && l.locked[l.group[self]]);
    if (in) came = 1;
    if (in || want || my.what || !arena_screen_up() || rings_now(s) < 2) out_at = 0;
    else if (!out_at) out_at = now;
    else if (now - out_at >= COME_MS && (watching || !came)) { want = came ? ASK_SECTION : ASK_COME; out_at = 0; }
    int sits = watching ? in && has == NO_GROUP && !arena_next(&l, self) && rings_now(s) > 1 : out_at && came && now - out_at >= COME_MS;
    if (sits && !looked_on) menu_toast(watching ? "You are with the spectators. To play: ZL, then a free spot or \"play next\"" : rounds ? "You are out of the line. Press + to get back in" : arena_board_ready() ? "Pick up your chip and set it in the arena" : "You are out of your spot. To play: ZL, then pick a ring");
    int next_up = !watching && !stands && in && has == NO_GROUP && rings_now(s) > 1;
    if (next_up && !waited && !(rounds && round_now.phase == ROUND_READY && now - round_now.phase_at > 5000)) menu_toast(rounds ? "You are in line: you come in after this round" : "Every spot is taken: you play next, after a fight");
    waited = next_up;
    looked_on = sits;
    if (want && in && !free && want < ASK_READY && !(rounds && (want == ASK_SECTION || want == ASK_NEXT))) { menu_toast("Your ring is getting ready: you can move after this fight"); return; }
    /* (The game takes the player out of the line as he sets his chip down, now a moment before that is asked for, now a moment after:
     * then he has the place and is not in the line. So the same is asked once more, and he joins with it.) */
    static struct { u32 what; u64 at; } moved;
    if (moved.what && now - moved.at > 1500) moved.what = 0;
    if (moved.what && rounds && !in && !want && !my.what) {
        want = moved.what; moved.what = 0;
        fprintf(stderr, "[arena] spot: out of the line since the chip was set down: once more\n");
    }
    if (want) {
        moved.what = 0;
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
    fprintf(stderr, "[arena] spot: the host says %s\n", got <= SPOT_ROUND ? SPOT_WORD[got] : "?");
    if (got != SPOT_YOURS) {
        char t[120];
        set_down.until = 0;   /* (the chip goes back) */
        if (got == SPOT_PAIRED) snprintf(t, sizeof t, "You have an opponent here: go to the spectators first (X)");
        else if (got == SPOT_ROUND) snprintf(t, sizeof t, hill_on ? "King of the hill: win to move up" : "The next round decides who plays whom");
        else if (what >= ASK_SECTION) snprintf(t, sizeof t, "You can move after this fight");
        else snprintf(t, sizeof t, got == SPOT_TAKEN ? "Ring %u: both spots are taken" : got == SPOT_BUSY ? "Ring %u is busy right now" : "Ring %u is not open", ring);
        menu_toast(t);
        return;
    }
    if (!my.join && (what < ASK_WATCH || what == ASK_SECTION || what == ASK_NEXT)) { moved.what = what; moved.at = now; }
    if (what == ASK_SECTION && rounds) menu_toast("You sit out. Press + to get back in line");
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
typedef struct Panel { u32 on, in, own, next, seen, busy, players, mine, over, won, ready, round, left_, stands; u8 seat[RINGS][2], wait[8]; u8 wins[8], streak[8];   /* (stands: who sits there, a bit each; round: 1 + its phase, left_: the seconds until everybody has to be ready; busy: this player is getting ready or fights; mine: the own slot, 1 + ring * 2 + seat; seat, wait: stations + 1) */
     struct { char spot[2][80]; u32 state, own; } of[RINGS]; char line[200]; struct { char name[80]; u32 own; } watch[8]; } Panel;   /* (over: back from a fight, its results are up: everybody where they were before it, won: who has won since; ready: who is ready to fight, a bit each; face: its fighter, 1 + a number for FACE, 0 not known; on: how many; in: this player has a spot or looks on; own: is with the spectators; next: and plays next; seen: how many are there) */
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
static struct { float x, y; volatile u32 ring; } chip_to[8];   /* (in the layout's own measure: from the middle, up) */
static volatile u32 chip_placed, chip_next;   /* (a bit for each station: it has a place of ours; it is the next to play) */
static volatile u32 chip_self = NO_GROUP;
static volatile u32 way_new;   /* (another player has this station now) */
static struct { volatile int held; volatile float x, y, from_x, from_y; volatile u64 back, moved, seen; volatile u32 on, still, went; volatile float much; } hand = { .much = 1 };   /* (x, y: on the screen; from: where the chip was; back: since when it is being put back; on: the game shows it, no menu is open; still: a question has the stick, until it moves again; much: how much of it there is, it goes for the scene between two rounds) */
static int slots_up(const Panel *p) { return p->on > 1 && spots && !watching && !p->busy && arena_board_ready(); }
static int out_place(const Panel *p, u32 i, float *x, float *y) {   /* where one without a seat stands; 0: no place of ours */
    u32 k = 0;
    if (p->stands >> i & 1) { arena_stand_place((unsigned)__builtin_popcount(p->stands & ((1u << i) - 1)), x, y); return 1; }
    while (k < p->seen && k < 6 && p->wait[k] != i + 1) k++;
    if (k >= p->seen || k >= 6) return 0;
    arena_wait_place(p->seen, k, x, y);
    return 1;
}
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
                chip_to[i].x = x - 960; chip_to[i].y = 540 - y; chip_to[i].ring = at >> 1;
                have |= 1u << i;
            }
        for (u32 i = 0; i < 8; i++) {   /* (who waits: on the walkway, the next one first; or on the stands) */
            float x, y;
            if (have >> i & 1 || !out_place(p, i, &x, &y)) continue;
            chip_to[i].x = x - 960; chip_to[i].y = 540 - y; chip_to[i].ring = p->on;
            have |= 1u << i;
            if (p->wait[0] == i + 1) next_up |= 1u << i;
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
    h.over = 1; h.busy = 0; h.ready = 0; h.mine = before.mine; h.seen = 0;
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
        h.of[g].state = before.of[g].own || won || (!fight && (fought >> g & 1 || (p->round && n == 2))) ? RING_OVER : fight ? RING_FIGHT : n;   /* (round: all began together, or not at all) */
    }
    for (u32 k = 0; k < before.seen && k < 8; k++) {
        u32 i = before.wait[k] - 1u;
        if (i < 8 && kept_id[i] == ld64(s + S_LIST + i * STATION + 8)) h.wait[h.seen++] = (u8)(i + 1);
    }
    for (u32 i = 0; i < 8; i++) if (before.stands >> i & 1 && kept_id[i] == ld64(s + S_LIST + i * STATION + 8)) h.stands |= 1u << i;
    *p = h;
}
/* ---- between two rounds (gpu_arena_scene.h): how it went, why everybody moves, and then the moves -----
 * Every game plays it by itself, from the places it knew while the fights were on to those it has now. */
#include "gpu_arena_scene.h"
static volatile u32 swap_due;
_Static_assert(SCENE_ALL_MS <= ROUND_SCENE_MS, "a start has to wait for it");
static ArenaScene scene[2];
static volatile u32 scene_front;   /* (the one to look at; the other one is written) */
static volatile u64 scene_at;      /* (when it began; 0: there is none) */
static int scene_now(ArenaScene *s, float *t) {
    u64 at = scene_at;
    if (!at) return 0;
    *s = scene[__atomic_load_n(&scene_front, __ATOMIC_ACQUIRE)];
    *t = (float)(rt_now_ns() / 1000u - at * 1000u) / 1000.f;
    return *t >= 0 && (!s->planned || *t < (float)s->start[SCENE_END]);
}
static void scene_places(const Panel *p, u8 to[8]) {
    memset(to, 0, 8);
    for (u32 g = 0; g < p->on; g++) for (u32 k = 0; k < 2; k++) if (p->seat[g][k] && p->seat[g][k] <= 8) to[p->seat[g][k] - 1] = (u8)(1 + g * 2 + k);
    for (u32 k = 0; k < p->seen && k < SCENE_LINE_MOST; k++) if (p->wait[k] && p->wait[k] <= 8) to[p->wait[k] - 1] = (u8)(PLACE_LINE + k);
    for (u32 i = 0, k = 0; i < 8; i++) if (p->stands >> i & 1) to[i] = (u8)(PLACE_STANDS + k++);
}
static void scene_look(u64 s, const Panel *p) {
    static u8 ran[8];   /* (the places while the fights are on) */
    static u64 whose[8];
    static u32 have, no, line, over_said;
    u8 to[8];
    u64 now = now_ms();
    if (!s || p->on < 2 || !p->round || !spots || watching) { if (s && p->on < 2 && !ld8(s + S_MATCH_ON) && arena_screen_up()) have = 0; if (scene_at) scene_at = 0; return; }   /* (its own fight is on, or over and the arena not yet up: that is kept) */
    scene_places(p, to);
    u32 run = p->round == 1 + ROUND_RUN, moved_ = 0;
    if (run && no != round_now.no) { have = p->on; no = round_now.no; line = p->seen; memcpy(ran, to, 8); for (u32 i = 0; i < 8; i++) whose[i] = ld64(s + S_LIST + i * STATION + 8); scene_at = 0; return; }
    if (have) {
        for (u32 i = 0; i < 8; i++) {
            if (whose[i] != ld64(s + S_LIST + i * STATION + 8)) ran[i] = 0;
            if (run) moved_ |= scene_slot(to[i]) && ran[i] && ran[i] != to[i];   /* (the places are here before the word of the round is; who goes to the stands is none of it) */
            else moved_ |= scene_slot(ran[i]) ? to[i] && (!scene_slot(to[i]) || (ran[i] - 1) >> 1 != (to[i] - 1) >> 1) : scene_slot(to[i]) && ran[i];
        }
        if (run && !moved_) { if (!p->over) { line = p->seen; for (u32 i = 0; i < 8; i++) if (!scene_slot(ran[i])) ran[i] = scene_slot(to[i]) ? 0 : to[i]; } return; }
        if (p->over && now - round_now.phase_at < 2500) return;   /* (the results of the own fight are still up) */
        u32 had = have;
        have = 0;
        if (had != p->on || p->over || (!run && now - round_now.phase_at > 2500)) return;
        ArenaScene *n = &scene[!scene_front];
        memset(n, 0, sizeof *n);
        n->rings = p->on; n->hill = (u32)(hill_on != 0); n->won = round_now.won; n->line = (u8)(line > SCENE_LINE_MOST ? SCENE_LINE_MOST : line);
        memcpy(n->from, ran, 8); memcpy(n->to, to, 8);
        __atomic_store_n(&scene_front, !scene_front, __ATOMIC_RELEASE);
        scene_at = now ? now : 1; over_said = 0;
        fprintf(stderr, "[arena] between two rounds: won %#x\n", n->won);
        return;
    }
    if (!scene_at) return;
    const ArenaScene *is = &scene[scene_front];
    if (is->rings != p->on) { scene_at = 0; return; }
    if (is->planned && now - scene_at >= is->start[SCENE_END]) { if (!over_said) fprintf(stderr, "[arena] between two rounds: over after %llu ms, left it early %#x\n", (unsigned long long)(now - scene_at), is->loose); over_said = 1; scene_at = 0; swap_due = 0; return; }
    ArenaScene *n = &scene[!scene_front];
    if (!is->planned) {
        static ArenaScene soon;   /* (worked out while the results are shown, a little each time) */
        static u64 of;
        u8 from[8];
        memcpy(from, is->from, 8);
        for (u32 i = 0; i < 8; i++) if (whose[i] != ld64(s + S_LIST + i * STATION + 8)) from[i] = 0;
        if (of != scene_at || memcmp(soon.from, from, 8) || memcmp(soon.to, to, 8)) {
            soon = *is; memcpy(soon.from, from, 8); memcpy(soon.to, to, 8); of = scene_at;
            arena_scene_begin(&soon);
        }
        arena_scene_try(&soon);
        if (now - scene_at < SCENE_RESULT_MS) return;
        while (soon.tries < 6 && arena_scene_try(&soon)) { }
        *n = soon; of = 0;
        if (hand.held && chip_self < 8) n->loose |= 1u << chip_self;
        for (u32 i = 0; i < 8; i++) if (n->from[i] | n->to[i]) fprintf(stderr, "[arena] between two rounds: station %u from %u to %u, tag %u %u%s\n", i, n->from[i], n->to[i], n->tag[i], n->num[i], n->loose >> i & 1 ? " (not in it)" : "");
    } else {   /* (somebody has left, or got another place: the scene goes on without him, and he goes there) */
        u32 loose = is->loose;
        for (u32 i = 0; i < 8; i++) if (to[i] != is->to[i] || whose[i] != ld64(s + S_LIST + i * STATION + 8)) loose |= 1u << i;
        if (hand.held && chip_self < 8) loose |= 1u << chip_self;
        if (loose == is->loose) return;
        *n = *is; n->loose = loose;
    }
    __atomic_store_n(&scene_front, !scene_front, __ATOMIC_RELEASE);
}
/* 1: this chip is in it, and where it is now. */
static int scene_chip(u32 i, float *x, float *y, float *size, float *dim) {
    ArenaScene s;
    float t;
    *size = *dim = 1;
    if (!scene_now(&s, &t) || !s.from[i] || s.loose >> i & 1 || (hand.held && i == chip_self)) return 0;
    ScenePt at = arena_scene_chip(&s, i, t);
    *size = arena_scene_look(&s, i, t, dim);
    *x = at.x - 960; *y = 540 - at.y;
    return 1;
}
static float ldf(u64 at) { u32 v = ld32(at); float f; memcpy(&f, &v, 4); return f; }
static void stf(u64 at, float f) { u32 v; memcpy(&v, &f, 4); st32(at, v); }
/* Where each chip is on its way (in the layout's measure). The game's own glide is over in a few frames, and a chip at rest jumps: so
 * each frame it is put where it should be by then. One player's chip goes at once. After fights all get new places, which come
 * in over some frames: these wait until nobody's has changed for a moment, then go ring by ring. */
static struct { int on, wait, held; float x, y, vx, vy, fx, fy, sx, sy, gx, gy, tx, ty; u32 n, frames, after; } way[8];
static struct { u32 frame, first, last, seen; int on, go; } swap;   /* (on: chips wait for each other since `first`; go: in this frame they start) */
static volatile u32 swap_held;   /* (panel_look: a ring has fought since the last such start; one still does, or its results are up) */
static volatile u32 way_mask;   /* (who is on the move) */
static volatile struct { float x, y; u64 at; } chip_is[8];   /* (on the screen, for the slots drawn around them) */
/* The game's own animation of a fight (gpu_arena_clash.c), in every ring that has one. Each ring has a clock of its own, in the game's
 * frames, which goes with the chips' and not with the time of day, so they run as evenly as the picture does. `much` ends it: a
 * fight that is over in the middle of it lets its chips glide home. */
static struct { volatile float frame, much; int on; } clash[RINGS];
static volatile u32 clash_of[8];   /* (1 + ring * 2 + seat a chip runs from; it stays that until it is home, wherever its slot is by then) */
#define CLASH_WAIT 16   /* (frames: the game's own start and end of it) */
static void clash_frame(void) {
    static u64 last;
    const Panel *p = &panel[__atomic_load_n(&panel_at, __ATOMIC_ACQUIRE)];
    u32 moving = __atomic_load_n(&way_mask, __ATOMIC_RELAXED), up = slots_up(p);
    u64 t = rt_now_ns();
    float step = (float)(t - last) / 16666667.f;
    int away = step > 15;   /* (the arena was not on the screen) */
    last = t;
    step = step < 1.6f ? 1 : step > 4 ? 4 : (float)(int)(step + 0.5f);
    for (u32 g = 0; g < RINGS; g++) {
        u32 one = p->seat[g][0] - 1u, two = p->seat[g][1] - 1u;
        int on = up && g < p->on && p->of[g].state == RING_FIGHT && one < 8 && two < 8;
        if (away) clash[g].much = 0;
        if (on && !clash[g].on && (clash[g].much > 0 || moving & (1u << one | 1u << two))) on = 0;   /* (not before both stand in their slots, home from the last one) */
        if (on && !clash[g].on) clash[g].frame = away ? 40.f * (float)g : -(float)CLASH_WAIT;   /* (it went on meanwhile: not all the rings in step) */
        else if ((clash[g].frame += step) >= ARENA_CLASH_LOOP) clash[g].frame -= ARENA_CLASH_LOOP;
        if (on) { clash[g].much = 1; clash_of[one] = 1 + g * 2; clash_of[two] = 2 + g * 2; }
        else clash[g].much = clash[g].much * CLASH_WAIT > step ? clash[g].much - step / CLASH_WAIT : 0;
        clash[g].on = on;
    }
    for (u32 i = 0; i < 8; i++) if (clash_of[i] && clash[(clash_of[i] - 1) >> 1].much <= 0) clash_of[i] = 0;
}
/* Somebody is ready: as the ring around the chip closes, the chip gives a small hop. */
#define HOP_AFTER 12
#define HOP_FRAMES 13
static u32 hop[8];   /* (the frames since then) */
static void hop_frame(const Panel *p, int up) {
    static u32 was;
    u32 is = up ? p->ready : 0;
    for (u32 i = 0; i < 8; i++) {
        if (is >> i & 1 && !(was >> i & 1)) hop[i] = 1;
        else if (hop[i] && ++hop[i] > HOP_AFTER + HOP_FRAMES) hop[i] = 0;
        if (!(is >> i & 1)) hop[i] = 0;
    }
    was = is;
}
static float hop_y(u32 i) { return hop[i] > HOP_AFTER ? 9 * sinf(3.1415927f * (float)(hop[i] - HOP_AFTER) / (HOP_FRAMES + 1)) : 0; }
static float clash_much(u32 g) { float m = clash[g].much; return m * m * (3 - 2 * m); }
static float clash_x(u32 i) {   /* (how far to the right of its place a chip is) */
    u32 at = clash_of[i] - 1u;
    return at >= RINGS * 2 ? 0 : arena_clash_run(clash[at >> 1].frame) * ARENA_CLASH_REACH * clash_much(at >> 1) * (at & 1 ? -1.f : 1.f);
}
static void chip_frame(u32 i) {   /* (chip_hook, for one after the other: is this a new frame?) */
    if (i > swap.seen) { swap.seen = i; return; }
    swap.seen = i; swap.frame++;
    clash_frame();
    hop_frame(&panel[__atomic_load_n(&panel_at, __ATOMIC_ACQUIRE)], !scene_at && slots_up(&panel[__atomic_load_n(&panel_at, __ATOMIC_ACQUIRE)]));
    swap.go = swap.on && (swap.frame - swap.last >= 8 || swap.frame - swap.first >= 20);
    if (swap.go) { swap.on = 0; swap_due = 0; }
}
static void chip_go(u32 i, int own, u32 after) {
    way[i].wait = way[i].held = 0; way[i].n = 0; way[i].after = way[i].vx || way[i].vy ? 0 : after;
    way[i].fx = way[i].x; way[i].fy = way[i].y; way[i].sx = way[i].vx; way[i].sy = way[i].vy; way[i].gx = way[i].tx; way[i].gy = way[i].ty;
    way[i].frames = arena_glide_frames(way[i].tx - way[i].x, way[i].ty - way[i].y, own);
    if (!way[i].frames) { way[i].x = way[i].tx; way[i].y = way[i].ty; way[i].vx = way[i].vy = 0; }
}
/* from: where a newcomer's chip is now, NULL: not shown yet. loose: this is the game's own spot for it. It gets one the moment a slot is
 * taken, some frames before panel_look knows the slot: so it waits for that, not to set out the wrong way. */
static void chip_way(u32 i, float tx, float ty, int own, int loose, const float *from) {
    if (__atomic_fetch_and(&way_new, ~(1u << i), __ATOMIC_RELAXED) >> i & 1) way[i].on = 0;
    if (!way[i].on) { memset(&way[i], 0, sizeof way[i]); way[i].on = 1; way[i].x = way[i].tx = from ? from[0] : tx; way[i].y = way[i].ty = from ? from[1] : ty; }
    if (way[i].tx != tx || way[i].ty != ty) {
        way[i].tx = tx; way[i].ty = ty;
        if (loose) { way[i].held = 10; way[i].wait = 0; }
        else if (!own && !swap.go && swap_due && !swap_held) {
            if (!swap.on) { swap.on = 1; swap.first = swap.frame; }
            swap.last = swap.frame; way[i].wait = 1; way[i].held = 0;
        } else chip_go(i, own, 0);
    }
    if (way[i].wait && (swap.go || !swap.on)) chip_go(i, 0, 2 * chip_to[i].ring);
    if (way[i].held) { look_soon = 1; if (!--way[i].held) chip_go(i, own, 0); }
    if (way[i].n < way[i].frames) {
        if (way[i].after) way[i].after--;
        else {
            way[i].n++;
            way[i].x = arena_glide(way[i].fx, way[i].sx, way[i].gx, way[i].n, way[i].frames, &way[i].vx);
            way[i].y = arena_glide(way[i].fy, way[i].sy, way[i].gy, way[i].n, way[i].frames, &way[i].vy);
        }
    }
    if (way[i].wait || way[i].held || way[i].n < way[i].frames) __atomic_fetch_or(&way_mask, 1u << i, __ATOMIC_RELAXED); else __atomic_fetch_and(&way_mask, ~(1u << i), __ATOMIC_RELAXED);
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
/* The panes of the game's own screen that belong to its one ring, while there are several: its band ("Smash!", "Battle in progress")
 * goes down to the front of the lowest ones, off their mats, and its label "The Ring" out of sight. (Of a pane: its parent + 0x18, a
 * list of those in it + 0x20, its place + 0x30, whether it has to be worked out anew + 0x58 bit 4, its name + 0xb0.) */
static int pane_is(u64 p, const char *name) {
    char has[24];
    for (u32 i = 0; i < 24; i += 8) { u64 v; if (!kernel_read64(p + 0xb0 + i, &v)) return 0; memcpy(has + i, &v, 8); }
    has[23] = 0;
    return !strcmp(has, name);
}
static u64 pane_in(u64 p, const char *name, u32 deep) {
    u64 node = 0, found = 0;
    if (deep > 8 || !kernel_read64(p + 0x28, &node)) return 0;
    for (u32 n = 0; node && node != p + 0x20 && n < 256; n++) {
        if (pane_is(node - 8, name)) return node - 8;
        if ((found = pane_in(node - 8, name, deep + 1)) != 0) return found;
        if (!kernel_read64(node + 8, &node)) return 0;
    }
    return 0;
}
/* While the round's fights go on, the game says "+ Smash!" to who has no fight (any more): it knows its one ring only. Then its band is out of
 * sight: 1; and OpenSmash's own is in its place, that the other fights are waited for: 2. 0: the game's own is right. */
static int band_waits(const Panel *p) {
    u32 on = 0;
    if (p->on < 2 || p->round != 1 + ROUND_RUN) return 0;
    for (u32 g = 0; g < p->on; g++) {
        int fights = p->of[g].state == RING_FIGHT || p->of[g].state == RING_READY;
        if (p->of[g].own && fights) return 0;   /* (its own is on, or about to start) */
        on |= (u32)fights;
    }
    return on && !p->over ? 2 : 1;
}
static void panes_place(u64 chip) {
    static u64 root, looked;
    static struct { u64 at; float was; } one[2];
    static const char *const NAME[2] = { "battle_help", "set_parts_00" };
    u32 on = arena_art_rings() && arena_art_shown > 1 ? (u32)arena_art_shown : 0;
    int away = scene_at || band_waits(&panel[__atomic_load_n(&panel_at, __ATOMIC_ACQUIRE)]);   /* (between two rounds there is one of our own as well) */
    u64 p = 0, up = 0;
    if (!kernel_read64(chip + 0x20, &p) || !p || !kernel_read64(p + 0x18, &p) || !p || !kernel_read64(p, &p) || !p) return;
    for (u32 n = 0; n < 24 && kernel_read64(p + 0x18, &up) && up; n++) p = up;
    if (p != root || ((!one[0].at || !one[1].at || !pane_is(one[0].at, NAME[0]) || !pane_is(one[1].at, NAME[1])) && now_ms() - looked > 1000)) {
        u64 bg = pane_in(p, "bg", 0), had[2] = { p == root ? one[0].at : 0, p == root ? one[1].at : 0 };
        root = p; looked = now_ms();
        one[0].at = pane_in(p, NAME[0], 0); one[1].at = bg ? pane_in(bg, NAME[1], 8) : 0;   /* (of bg itself: the label's own parts have one of that name, too) */
        for (u32 k = 0; k < 2; k++) if (one[k].at && one[k].at != had[k]) one[k].was = ldf(one[k].at + 0x34);
        fprintf(stderr, "[arena] screen: its band %s, its label %s\n", one[0].at ? "found" : "NOT FOUND", one[1].at ? "found" : "NOT FOUND");
    }
    for (u32 k = 0; k < 2; k++) {
        if (!one[k].at || !pane_is(one[k].at, NAME[k])) continue;
        float to = !on ? one[k].was : k || away ? one[k].was + 2000 : 540.f - (float)arena_band_y(on);
        if (ldf(one[k].at + 0x34) == to) continue;
        stf(one[k].at + 0x34, to);
        st8(one[k].at + 0x58, ld8(one[k].at + 0x58) | 0x10);
    }
}
/* A chip's size and how faint it is, on the game's own pane for it (its scale + 0x48, + 0x4c; how strong it is + 0x59). The size is a
 * part of the game's own one, which is not 1 (0.8 on the arena's screen). Only while it is as the game or this has left it. */
static void chip_look(u32 i, u64 pane, float size, float dim) {
    static struct { u64 at; float own, put; u32 strong; } was[8];   /* (own: the game's size; put: the one left here, 0: the pane is as the game has it) */
    static int said;
    u32 strong = (u32)(255 * dim + 0.5f), plain = size == 1 && strong == 255;
    if (was[i].at != pane) { was[i].at = pane; was[i].put = 0; }
    if (was[i].put == 0 && plain) return;
    float x = ldf(pane + 0x48), y = ldf(pane + 0x4c), to;
    u32 is = ld8(pane + 0x59);
    if (was[i].put != 0 && (x != was[i].put || y != was[i].put || is != was[i].strong)) {   /* (the game has written it: nothing of this stays in it) */
        if (x == was[i].put && y == was[i].put) { stf(pane + 0x48, was[i].own); stf(pane + 0x4c, was[i].own); }
        else if (is == was[i].strong) st8(pane + 0x59, 255);
        st8(pane + 0x58, ld8(pane + 0x58) | 0x10);
        was[i].put = 0;
        return;
    }
    if (was[i].put == 0) {
        if (said++ < 4) fprintf(stderr, "[arena] chip %u: its pane's size %.3f %.3f, strong %u\n", i, x, y, is);
        if (x != y || !(x > 0) || is != 255) return;
        was[i].own = x;
    }
    to = was[i].own * size;
    if (to == was[i].put && strong == is) return;
    stf(pane + 0x48, to); stf(pane + 0x4c, to); st8(pane + 0x59, strong); st8(pane + 0x58, ld8(pane + 0x58) | 0x10);
    was[i].put = plain ? 0 : to; was[i].strong = strong;
}
/* Between two rounds nobody carries his chip, and the hand would be in the way of those that move: it goes, and comes back after. Not while
 * it asks something, or still has the chip: that is put back first. */
static int hand_rests(int scene_, u32 on, u32 still, int held) { return scene_ && on && !still && !held; }
/* pane: the game's own for it, which it shows and hides by itself; its strength is all that is changed, and only while it is as it was left. */
static void hand_look(u64 pane, float much) {
    static struct { u64 at; u32 put; } was = { 0, 255 };   /* (put: the strength left here, 255: the game's own) */
    u32 to = (u32)(255 * much + 0.5f), is = ld8(pane + 0x59);
    if (was.at != pane) { was.at = pane; was.put = 255; }
    if (is != was.put) { was.put = 255; if (is != 255) return; }   /* (the game does something with it) */
    if (to == is) return;
    st8(pane + 0x59, to); st8(pane + 0x58, ld8(pane + 0x58) | 0x10);
    was.put = to;
}
static void chip_hook(Cpu *c) {
    static u32 moved;
    u64 chip = c->x[0], cursor = c->x[1], view = 0, chips = 0, spot = 0, at = 0;
    if (!chip_screen || !kernel_read64(chip_screen + 0x1e8, &view) || !view || !kernel_read64(view + 0x80, &view) || !view || !kernel_read64(view + 0x450, &chips) || chip < chips + 0x10 ||
        (chip - chips - 0x10) % 0x1e0 || (chip - chips - 0x10) / 0x1e0 >= 8) { chip_orig(c); return; }
    u32 i = (u32)((chip - chips - 0x10) / 0x1e0), room = ld32(view + 0x2c0);
    chip_frame(i);
    static u64 results, seen, seen_at;   /* (the return whose results have been up: on its first frame the arena says it is open, 1, and only then come 7 and 9 to 11) */
    if (seen != returned) { seen = returned; seen_at = now_ms(); }
    if (returned && room >= 7 && room <= 11) results = returned;
    u32 up = room >= 1 && room <= 4 && (!returned || results == returned || now_ms() - seen_at > 1000);
    u32 shown_over = panel[__atomic_load_n(&panel_at, __ATOMIC_ACQUIRE)].over, over = !up && returned && now_ms() - returned < 20000 && rings_on && spots && !watching && before.on > 1;   /* (a fight's results are up) */
    u64 s = arena_now();
    u32 leaves = up && s && ld8(s + S_MATCH_ON) != 0;   /* (the own fight starts, and the screen goes: they keep their slots, for the return too) */
    u32 stay = rings_on && spots && !watching && ((over && !shown_over) || leaves) && way[i].on && way[i].tx < 1e8f && !(way_new >> i & 1);   /* (and in the return's first frames: where they were) */
    u32 placed = stay || ((up || over) && __atomic_load_n(&chip_placed, __ATOMIC_ACQUIRE) >> i & 1);
    u32 loose = up && !placed && !leaves && panel[__atomic_load_n(&panel_at, __ATOMIC_ACQUIRE)].on > 1 && rings_on && spots && !watching && split && arena_board_ready();   /* (in none of our places: at the game's, but on our way) */
    static u64 last[8];
    if (now_ms() - last[i] > 250 && !over) way[i].on = 0;   /* (the screen was away: from where it is now) */
    last[i] = now_ms();
    if (up) ring_seen = now_ms();
    if (!i) { cards_place(view, (int)over); panes_place(chip); }
    if ((placed || loose) && kernel_read64(chip + 0x80, &spot) && spot && kernel_read64(spot, &spot) && spot) {
        static u32 in_hand;
        float run = clash_x(i), up_ = hop_y(i);
        float to[2] = { stay ? way[i].tx : loose ? ldf(spot + 0x30) : chip_to[i].x, stay ? way[i].ty : loose ? ldf(spot + 0x34) : chip_to[i].y };
        if (ld8(chip + 0x184)) { memset(&way[i], 0, sizeof way[i]); way[i].on = 1; way[i].x = ldf(chip + 0x140); way[i].y = ldf(chip + 0x144); way[i].tx = 1e9f; in_hand |= 1u << i; __atomic_fetch_and(&way_mask, ~(1u << i), __ATOMIC_RELAXED); }
        else {
            u64 pane = 0;
            float from[2] = { ldf(chip + 0x140), ldf(chip + 0x144) };
            int shown = kernel_read64(chip + 0x20, &pane) && pane && kernel_read64(pane + 0x18, &pane) && pane && kernel_read64(pane, &pane) && pane && ld8(pane + 0x58) & 1;
            if (!stay && i == chip_self && set_down.at && now_ms() < set_down.until) {   /* (just set down: panel_look says it some frames later) */
                arena_slot_place(panel[__atomic_load_n(&panel_at, __ATOMIC_ACQUIRE)].on, (set_down.at - 1) >> 1, (set_down.at - 1) & 1, &to[0], &to[1]);
                to[0] -= 960; to[1] = 540 - to[1];
            }
            float sx, sy, size, dim;
            if (!stay && !loose && way[i].on && scene_chip(i, &sx, &sy, &size, &dim)) {
                way[i].vx = sx - way[i].x; way[i].vy = sy - way[i].y; way[i].x = way[i].tx = sx; way[i].y = way[i].ty = sy;
                way[i].n = way[i].frames = way[i].after = 0; way[i].wait = way[i].held = 0;
                if (fabsf(way[i].vx) + fabsf(way[i].vy) > 60) way[i].vx = way[i].vy = 0;
                __atomic_fetch_or(&way_mask, 1u << i, __ATOMIC_RELAXED);
            } else { size = dim = 1; chip_way(i, to[0], to[1], in_hand >> i & 1, (int)loose, shown ? from : NULL); }
            if (pane) chip_look(i, pane, size, dim);
            if (way[i].n >= way[i].frames) in_hand &= ~(1u << i);
            stf(chip + 0x140, way[i].x + run); stf(chip + 0x144, way[i].y + up_);
        }
        float x = ld8(chip + 0x184) ? to[0] : way[i].x + run, y = ld8(chip + 0x184) ? to[1] : way[i].y + up_;
        chip_is[i].x = 960 + way[i].x + (ld8(chip + 0x184) ? 0 : run); chip_is[i].y = 540 - way[i].y - (ld8(chip + 0x184) ? 0 : up_); chip_is[i].at = now_ms();
        stf(chip + 0x160, x - ldf(spot + 0x30)); stf(chip + 0x164, y - ldf(spot + 0x34));
        moved |= 1u << i;
        u32 tag = chip_next >> i & 1 && !scene_at ? 1 : 2;   /* (between two rounds the scene says who is next: the one after him had it too soon) */
        u64 pane = ld64(chip + 0x20);
        if (loose) chip_tag[i] = 0;
        else if (chip_tag[i] != tag && pane) {   /* (the game gives it to the first on its own walkway, who may be in another ring) */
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
        static u64 hand_at;
        float step = now - hand_at < 34 ? (float)(now - hand_at) / 180 : 34 / 180.f, much = hand.much + (hand_rests(scene_at != 0, hand.on, hand.still, held) ? -step : step);
        u64 pane = 0;
        hand_at = now;
        hand.much = much < 0 ? 0 : much > 1 ? 1 : much;
        if (q && kernel_read64(q + 0xf8, &pane) && pane && kernel_read64(pane + 0x38, &pane) && pane) hand_look(pane, hand.much);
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
    else if (p->round && p->in && (x < 470 || (y > 200 && y < 800 && x > 1330))) {   /* (the stands: he sits out; the waiting area: the back of the line. The chip goes back, and there with the host's answer) */
        __atomic_store_n(&my.want, x < 470 ? ASK_SECTION : ASK_NEXT, __ATOMIC_RELEASE);
        hand.back = now_ms();
        return 0;
    } else if (y > 200 && y < 800 && x > 1330) return 1;   /* (the waiting area and the walkway: the game's own) */
    else why = x < 470 ? 3 : 2;
    menu_toast(NO[why]);
    return 0;
}
static int slot_empty(const Panel *p, float x, float y) {
    int at = arena_slot_at(p->on, x, y);
    return at && !p->seat[(u32)(at - 1) >> 1][(u32)(at - 1) & 1];
}
static volatile u32 art_wanted;   /* (the rings of the background, also while the arena is not on the screen) */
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
                } else { fight += (is | 4) == 12; if (is_sure(s, i)) { ready++; p.ready |= 1u << i; } }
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
            if (n < 2 || fight) p.ready &= ~((p.seat[g][0] ? 1u << (p.seat[g][0] - 1) : 0) | (p.seat[g][1] ? 1u << (p.seat[g][1] - 1) : 0));
            p.of[g].state = fight ? RING_FIGHT : n == 2 && (ready || (asked_at[g] && now_ms() - asked_at[g] < ASKED_MS)) ? RING_READY : n == 2 && away ? RING_AWAY : n;
        }
        if (now_ms() < set_down.until && set_down.at) sits[self] = (u8)set_down.at;   /* (on its way there) */
        memcpy(sat, sits, sizeof sat);
        u8 by[STATIONS];   /* (by their tickets: the line in its order) */
        for (u32 i = 0; i < STATIONS; i++) { u32 k = i; for (; k && l.ticket[by[k - 1]] > l.ticket[i]; k--) by[k] = by[k - 1]; by[k] = (u8)i; }
        for (u32 j = 0; p.on && spots && j < STATIONS; j++) {
            u32 i = by[j];
            if (!l.in[i] || arena_spot_of(&l, i) != NO_GROUP) continue;
            if (!watching && arena_is(&l, i) == LOOKS) { p.stands |= 1u << i; continue; }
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
    if (p.on && rounds_on(s) && round_now.on) {   /* (who is ready is what they said for the round; the game's own window comes as all start) */
        static u32 no, began;
        u64 now = now_ms();
        p.round = 1 + round_now.phase;
        if (no != round_now.no) { no = round_now.no; began = 0; }
        p.left_ = round_now.phase == ROUND_READY ? arena_round_left(round_now.until, now) : 0;
        p.ready = 0;
        for (u32 g = 0; g < p.on; g++) {
            u32 both = (p.seat[g][0] ? 1u << (p.seat[g][0] - 1) : 0) | (p.seat[g][1] ? 1u << (p.seat[g][1] - 1) : 0);
            if (p.of[g].state == RING_FIGHT) { began |= 1u << g; continue; }
            if (!p.seat[g][0] || !p.seat[g][1]) continue;
            if (round_now.phase == ROUND_RUN) {
                if (!(began >> g & 1) && now - round_now.run_at < START_MS) { p.of[g].state = RING_READY; p.ready |= both; }
                else { p.of[g].state = RING_OVER; p.won |= round_now.who & both; }
            } else { p.ready |= round_now.who & both; p.of[g].state = round_now.who & both ? RING_READY : RING_FULL; }
        }
    }
    if (s) panel_return(s, &p, sat);
    art_wanted = s && spots && !watching ? p.on ? p.on : rings : 0;   /* (before the screen is up, and while a fight is on: its background is there from the first picture) */
    if (art_wanted > 1) arena_clash_want();   /* (read once, before the screen is up) */
    {
        u32 on = p.over;
        for (u32 g = 0; g < p.on; g++) on |= p.of[g].state == RING_FIGHT;
        if (on) swap_due = 1;
        swap_held = on;
    }
    chips_place(&p, self);
    scene_look(s, &p);
    if (!memcmp(&p, &panel[panel_at], sizeof p)) return;
    Panel same = panel[panel_at];
    same.left_ = p.left_;
    if (!memcmp(&p, &same, sizeof p)) { panel[next] = p; __atomic_store_n(&panel_at, next, __ATOMIC_RELEASE); return; }   /* (another second) */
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
    enum { A = 1, B = 2, X = 4, Y = 8, L = 1 << 6, ZL = 1 << 8, ZR = 1 << 9, PLUS = 1 << 10, LEFT = 1 << 12, UP = 1 << 13, RIGHT = 1 << 14, DOWN = 1 << 15 };
    static u64 looked, held[33], hide[33], was[6], b_taken;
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
        if (press & L && rule_pick > 1) { hill_pick = !hill_pick; fprintf(stderr, "[arena] rule: rotation set to %s\n", hill_pick ? "King of the hill" : "normal"); }
        *buttons &= ~(u64)(rule_pick > 1 ? ZL | L : ZL);
    }
    if (go.at && rings) {   /* (go_step; what this player presses meanwhile would call it off) */
        *buttons &= ~(u64)(A | B | PLUS);
        pick_open = 0;
        if (hand.held) {   /* (the chip goes back first) */
            stick[0] = stick[1] = 0;
            if (!hand.back) hand.back = now;
            if (now - hand.back > 100 && (now - hand.back) % 400 < 250) *buttons |= A;
        } else if (go.plus) *buttons |= PLUS;
        else if (go.sure) *buttons |= A;
        return;
    }
    if (rings && now_up->round && !now_up->over && hand.on) {
        if (press & PLUS && !hand.held) __atomic_store_n(&held_press, 1, __ATOMIC_RELEASE);
        *buttons &= ~(u64)PLUS;
        u32 own_ = now_up->mine ? now_up->seat[(now_up->mine - 1) >> 1][(now_up->mine - 1) & 1] : 0;
        if (press & B && !hand.held && now_up->round == 1 + ROUND_READY && own_ && now_up->ready >> (own_ - 1) & 1) { b_taken |= 1ull << id; __atomic_store_n(&held_press, 1, __ATOMIC_RELEASE); }   /* (not ready after all) */
    }
    if (!(down & B)) b_taken &= ~(1ull << id);
    if (b_taken >> id & 1) *buttons &= ~(u64)B;
    int was_open = pick_open;
    static u64 pushed[33];   /* (since when the stick is pushed) */
    static u64 kept_from[33];   /* (buttons the game does not see until they are let go) */
    if (rings && slots_up(now_up)) {
        pick_open = 0;
        kept_from[id] &= *buttons;
        if (now - hand.seen > 500) hand.went = 0;   /* (the game rests its hand on a slot of ring 4: an A there before it was ever moved is no choice) */
        else if (stick[0] > 8000 || stick[0] < -8000 || stick[1] > 8000 || stick[1] < -8000) hand.went = 1;
        if (hand.held && !hand.back && scene_at) hand.back = now;   /* (it is put back) */
        if (press & A && hand_rests(scene_at != 0, hand.on, hand.still, hand.held)) kept_from[id] |= A;   /* (nothing is picked up, set down or pressed with a hand that is not to be seen) */
        else if (hand.held && !hand.back) {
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
static int row_draw(const ArenaBoard *b, float w, float h, float x, float y, float bw, float bh) {   /* (that part of it, at its place on the screen) */
    unsigned v;
    float u = w / 1920 < h / 1080 ? w / 1920 : h / 1080, ox = (w - 1920 * u) / 2, oy = (h - 1080 * u) / 2;
    arena_board_show(b);
    const unsigned char *px = arena_board_picture(&v);
    if (!px) return 0;
    ovl_image(px, ARENA_BOARD_W, ARENA_PIC_H, v, x - ARENA_BOARD_X, y - ARENA_BOARD_Y, bw, bh, ox + x * u, oy + y * u, bw * u, bh * u);
    return 1;
}
/* Everything over the chips, laid out of the board's picture part by part. The hand is the game's and below this layer: it is cut out
 * where that is, softly, in the parts' corners. */
typedef struct Lay { const unsigned char *px; int light; unsigned v; float u, ox, oy, hx, hy, much; int hand, chip; float cx, cy; } Lay;   /* (light: the fights' sparks, ovl_glow; chip: the hand carries one, which is above all the others: at cx, cy; much: of the hand) */
static float lay_clear(const Lay *l, float x, float y) {   /* (the hand is below and a little right of its finger's tip) */
    float dx = (x - l->hx - 18) / 62, dy = (y - l->hy - 40) / 72, d = dx * dx + dy * dy;
    if (l->chip) d = fminf(d, ((x - l->cx) * (x - l->cx) + (y - l->cy) * (y - l->cy)) / (66 * 66));
    return !l->hand || d >= 1 ? 1 : 1 - l->much * (d < 0.7f ? 1 : (1 - d) / 0.3f);
}
static void lay_piece(const Lay *l, float sx, float sy, float x, float y, float w, float h, float a, int soft) {
    unsigned char s[4];
    if (w <= 0 || h <= 0) return;
    for (int k = 0; k < 4; k++) s[k] = (unsigned char)(255 * a * (soft ? lay_clear(l, x + (k & 1 ? w : 0), y + (k & 2 ? h : 0)) : 1) + 0.5f);
    if (l->light) ovl_glow(l->px, ARENA_CLASH_SHEET_W, ARENA_CLASH_SHEET_H, 1, sx, sy, w, h, l->ox + x * l->u, l->oy + y * l->u, w * l->u, h * l->u, s);
    else ovl_image_soft(l->px, ARENA_BOARD_W, ARENA_PIC_H, l->v, sx, sy, w, h, l->ox + x * l->u, l->oy + y * l->u, w * l->u, h * l->u, s);
}
static void lay(const Lay *l, float sx, float sy, float x, float y, float w, float h, float a) {
    float x0 = l->hx - 44, x1 = l->hx + 80, y0 = l->hy - 32, y1 = l->hy + 112;
    if (a <= 0) return;
    if (l->chip) { x0 = fminf(x0, l->cx - 68); x1 = fmaxf(x1, l->cx + 68); y0 = fminf(y0, l->cy - 68); y1 = fmaxf(y1, l->cy + 68); }
    if (x0 < x) x0 = x;
    if (y0 < y) y0 = y;
    if (x1 > x + w) x1 = x + w;
    if (y1 > y + h) y1 = y + h;
    if (!l->hand || x0 >= x1 || y0 >= y1) { lay_piece(l, sx, sy, x, y, w, h, a, 0); return; }
    lay_piece(l, sx, sy, x, y, w, y0 - y, a, 0);
    lay_piece(l, sx, sy + y1 - y, x, y1, w, y + h - y1, a, 0);
    lay_piece(l, sx, sy + y0 - y, x, y0, x0 - x, y1 - y0, a, 0);
    lay_piece(l, sx + x1 - x, sy + y0 - y, x1, y0, x + w - x1, y1 - y0, a, 0);
    for (float j = y0; j < y1; j += 9)
        for (float i = x0; i < x1; i += 9) lay_piece(l, sx + i - x, sy + j - y, i, j, x1 - i < 9 ? x1 - i : 9, y1 - j < 9 ? y1 - j : 9, a, 1);
}
static void lay_part(const Lay *l, int part, float x, float y, float a) {
    int px, py, pw, ph, mx, my;
    arena_part(part, &px, &py, &pw, &ph, &mx, &my);
    lay(l, (float)px, (float)py, x - (float)mx, y - (float)my, (float)pw, (float)ph, a);
}
/* A full ring around a chip, that much of it, 0 .. 1, from the left of the name over the top to its right: in small pieces, so that its end is soft. */
static void lay_turn(const Lay *l, int part, float x, float y, float much, float a) {
    enum { CELL = 7 };
    int px, py, pw, ph, mx, my;
    if (much <= 0 || a <= 0) return;
    if (much >= 1) { lay_part(l, part, x, y, a); return; }
    arena_part(part, &px, &py, &pw, &ph, &mx, &my);
    for (int j = 0; j < ph; j += CELL)
        for (int i = 0; i < pw; i += CELL) {
            float dx = (float)i + CELL / 2.f - (float)mx, dy = (float)j + CELL / 2.f - (float)my, r = hypotf(dx, dy);
            unsigned char s[4];
            if (r < ARENA_TURN_R - 13 || r > ARENA_TURN_R + 13) continue;
            for (int k = 0; k < 4; k++) {
                float ex = (float)(i + (k & 1 ? CELL : 0) - mx), ey = (float)(j + (k & 2 ? CELL : 0) - my), t = atan2f(-ex, ey) / 6.2831853f;
                if (t < 0) t += 1;
                float c = (much * 1.06f - 0.03f - (t - ARENA_TURN_OPEN) / (1 - 2 * ARENA_TURN_OPEN)) / 0.03f + 0.5f;
                s[k] = (unsigned char)(255 * a * (c < 0 ? 0 : c > 1 ? 1 : c) * lay_clear(l, x + ex, y + ey) + 0.5f);
            }
            if (s[0] | s[1] | s[2] | s[3]) ovl_image_soft(l->px, ARENA_BOARD_W, ARENA_PIC_H, l->v, (float)(px + i), (float)(py + j), CELL, CELL, l->ox + (x + (float)(i - mx)) * l->u, l->oy + (y + (float)(j - my)) * l->u, CELL * l->u, CELL * l->u, s);
        }
}
static float ease(float t) { return t * t * t * (t * (6 * t - 15) + 10); }   /* (from rest to rest) */
static void fade(float *a, int there, float ms, float in, float out) {   /* (in, out: how long it takes, ms) */
    *a += there ? ms / in : -ms / out;
    *a = *a < 0 ? 0 : *a > 1 ? 1 : *a;
}
static float chips_clear(float x, float y, float over, float off, int but) {   /* (1: no chip on the screen is within `off` of what is drawn here, 0: one is within `over`, for the game draws the chips under all this) */
    float least = 1;
    for (int i = 0; i < 8; i++) {
        if (now_ms() - chip_is[i].at > 300 || i == but) continue;
        float a = (hypotf(chip_is[i].x - x, chip_is[i].y - y) - over) / (off - over);
        if (a < least) least = a;
    }
    return least > 0 ? least : 0;
}
#define READY_IN 300    /* (ms: the ring around a chip fills once round as its player is ready, and empties again) */
#define READY_OUT 220
static void slots_draw(const Panel *p, float w, float h) {
    static ArenaBoard b;
    static struct { float x, y, a; } tag[8];
    static struct { int on, x, y; } home[8];
    static struct { float open, lit[2], light; u32 both; } go[RINGS];   /* (its two get ready: how much of that is to be seen, how far each is, and the light as both are) */
    static float all, hint, band;
    static int dark;
    static u64 over_at, last;
    static u32 over;
    u64 t = rt_now_ns(), now = t / 1000000u;
    float ms = (float)(t - last) / 1e6f;
    if (ms > 250) { all = hint = 0; dark = 4; memset(go, 0, sizeof go); for (u32 i = 0; i < 8; i++) tag[i].a = 0; }   /* (the arena was not on the screen: it comes out of the black, and this not before it) */
    if (ms > 34) ms = 34;
    last = t;
    u32 moving = __atomic_load_n(&way_mask, __ATOMIC_RELAXED);
    int holding = hand.held && !hand.back;
    if (p->over) over_at = now;
    /* (a menu, a question, the fighters' panels or the results are up: nothing over them; it goes as it was) */
    int up = !p->busy && (now - over_at <= 600 || (hand.on && !hand.still && now - hand.seen <= 500));
    if (dark) dark--;
    fade(&all, up && !dark, ms, 133, 133);
    ArenaScene sc;
    SceneLook look = { 1, 0, 1, 0, 0, 0 };
    float st = 0;
    int playing = up && scene_now(&sc, &st) && sc.rings == p->on;
    Panel q;
    if (playing) {   /* (between two rounds: nothing of the next one yet) */
        q = *p; p = &q;
        look = arena_scene_rest(&sc, st);
        q.ready = 0; q.left_ = 0; q.round = 0; q.won = st < SCENE_RESULT_MS + 150 ? sc.won : 0;
        for (u32 k = 0; k < q.on; k++) {
            const u8 *at = look.over ? sc.from : sc.to;
            u32 n = 0;
            if (look.over || sc.planned) q.of[k].own = 0;
            for (u32 i = 0; i < 8; i++) if (scene_slot(at[i]) && (u32)(at[i] - 1) >> 1 == k) { n++; if (i == chip_self) q.of[k].own = 1; }
            q.of[k].state = !n ? RING_EMPTY : look.over ? RING_OVER : n > 1 ? RING_FULL : RING_ALONE;
        }
    }
    arena_art_open((int)(look.open * 15 + 0.5f));
    if (up) {
        memset(&b, 0, sizeof b);
        b.rings = p->on;
        b.art = (u32)arena_art_shown == p->on; b.sprites = arena_sprite(0) != NULL;
        for (u32 k = 0; k < p->on; k++) { b.ring[k].state = p->of[k].state; b.ring[k].own = p->of[k].own; u32 pair = (p->seat[k][0] ? 1u << (p->seat[k][0] - 1) : 0) | (p->seat[k][1] ? 1u << (p->seat[k][1] - 1) : 0); int all_ = p->seat[k][0] && p->seat[k][1] && (p->ready & pair) == pair;
            b.ring[k].both = all_ && p->round != 1 + ROUND_READY;
            b.ring[k].holds = !p->round ? 0 : p->of[k].state == RING_OVER ? HOLDS_FIGHTS : p->of[k].state == RING_READY && all_ && !b.ring[k].both ? HOLDS_READY : p->of[k].state == RING_ALONE && p->round == 1 + ROUND_RUN ? HOLDS_ROUND : p->of[k].own && p->mine && p->ready >> (p->seat[k][(p->mine - 1) & 1] - 1) & 1 && !b.ring[k].both ? HOLDS_OWN : 0;
            if (playing) b.ring[k].holds = p->of[k].state == RING_OVER ? HOLDS_OVER : p->of[k].state == RING_FULL ? HOLDS_NEW : 0;
            b.ring[k].left_ = playing ? 0 : (p->of[k].state == RING_FULL || p->of[k].state == RING_READY) && !all_ ? p->left_ : 0; }
        unsigned char goes[4] = { 0 };
        int mine = -1;
        for (u32 k = 0; k < p->on && k < 4; k++) { goes[k] = (unsigned char)p->of[k].state; if (p->of[k].own) mine = (int)k; }
        arena_art_state(goes, mine);
        for (u32 i = 0; i < 8; i++) {   /* (each chip's wins, where chips_place has it) */
            u32 at = 0;
            float x = 0, y = 0;
            for (u32 k = 0; k < p->on * 2 && !at; k++) if (p->seat[k >> 1][k & 1] == i + 1) at = k + 1;
            home[i].on = 1;
            if (at) arena_slot_place(p->on, (at - 1) >> 1, (at - 1) & 1, &x, &y);
            else {
                if (!out_place(p, i, &x, &y)) { home[i].on = 0; continue; }
            }
            home[i].x = (int)x; home[i].y = (int)y;
            b.chip[i].on = 1; b.chip[i].won = p->won >> i & 1; b.chip[i].wins = p->wins[i]; b.chip[i].streak = p->streak[i];
            b.chip[i].side = at && !((at - 1) & 1) ? -1 : 1; b.chip[i].low = !at;
            if (playing && st < SCENE_RESULT_MS + 150) { u32 f = sc.from[i]; b.chip[i].low = !scene_slot(f); b.chip[i].side = scene_slot(f) && !((f - 1) & 1) ? -1 : 1; }
        }
        if (playing) { b.scene = 1; b.hill = sc.hill; for (u32 i = 0; i < 8 && sc.planned; i++) { b.chip[i].tag = sc.tag[i]; b.chip[i].num = sc.num[i]; } }
        over = holding ? (u32)arena_slot_at(p->on, hand.x, hand.y) : 0;
    }
    if (!b.rings) return;
    Lay l = { 0 };
    arena_clash_want();
    arena_board_show(&b);
    if (!(l.px = arena_board_picture(&l.v))) { all = 0; return; }
    l.u = w / 1920 < h / 1080 ? w / 1920 : h / 1080; l.ox = (w - 1920 * l.u) / 2; l.oy = (h - 1080 * l.u) / 2;
    l.hx = hand.x; l.hy = hand.y; l.much = hand.much; l.hand = !p->over && hand.x != 0 && l.much > 0;
    l.chip = holding && chip_self < 8 && now - chip_is[chip_self].at < 300;
    if (l.chip) { l.cx = chip_is[chip_self].x; l.cy = chip_is[chip_self].y; }
    lay(&l, 0, 0, ARENA_BOARD_X, ARENA_BOARD_Y, ARENA_BOARD_W, ARENA_BOARD_H, all * look.heads);
    const unsigned char *sparks = arena_clash_sheet();
    for (u32 k = 0; k < b.rings * 2; k++) {   /* (an empty slot: it goes as a chip comes over it) */
        u32 seat = p->seat[k >> 1][k & 1], shut = b.ring[k >> 1].state >= RING_READY;
        float x, y;
        arena_slot_place(b.rings, k >> 1, k & 1, &x, &y);
        if (seat && now - chip_is[seat - 1].at > 300 && !(holding && seat - 1 == chip_self)) continue;   /* (its chip is not ours to place) */
        float a = chips_clear(x, y, 45, 105, holding ? (int)chip_self : -1);
        lay_part(&l, !holding || shut ? shut ? PART_SHUT : PART_FREE : over == k + 1 ? PART_OVER : PART_OPEN, x, y, all * a);
    }
    ArenaReady ready[4] = { 0 };
    for (u32 k = 0; k < b.rings && k < RINGS; k++) {   /* (its two get ready, on their chips: a thin ring around each, which fills as its player is ready, with the word below the name) */
        int there = b.ring[k].state == RING_READY && p->seat[k][0] && p->seat[k][1], fight = b.ring[k].state == RING_FIGHT;
        fade(&go[k].open, there || (!fight && (go[k].lit[0] > 0 || go[k].lit[1] > 0)), ms, 160, 260);
        if (go[k].open <= 0) go[k].lit[0] = go[k].lit[1] = 0;
        for (u32 n = 0; n < 2; n++) {
            u32 seat = p->seat[k][n];
            float x, y, lit, tag_on;
            if (!fight) fade(&go[k].lit[n], there && p->ready >> (seat - 1) & 1, ms, READY_IN, READY_OUT);   /* (called off: the same way back; into the fight it goes as it is) */
            lit = ease(go[k].lit[n]);
            ready[k].side[n] = (unsigned char)(lit * 15 + 0.5f);
            arena_slot_place(b.rings, k, n, &x, &y);
            tag_on = go[k].lit[n] * 2 - 1;
            if (tag_on > 0) lay_part(&l, PART_READY + (int)n, x, y + ARENA_READY_DOWN + 5 * (1 - tag_on), all * go[k].open * tag_on);
            if (seat && now - chip_is[seat - 1].at <= 300) { x = chip_is[seat - 1].x; y = chip_is[seat - 1].y; }   /* (it goes with its chip) */
            if (lit < 1) lay_part(&l, PART_WAIT, x, y, all * go[k].open * (0.72f + 0.28f * cosf((float)(now % 1400) / 1400 * 6.2831853f)));
            lay_turn(&l, PART_DONE + (int)n, x, y, lit, all * go[k].open);
        }
        ready[k].much = (unsigned char)(go[k].open * 15 + 0.5f);
        if (b.ring[k].both && !go[k].both) go[k].light = 1;
        go[k].both = b.ring[k].both;
        ready[k].light = go[k].light > 0 ? (unsigned char)(1 + (1 - go[k].light) * 14) : 0;
        fade(&go[k].light, 0, ms, 1, 380);
    }
    arena_art_ready(ready);
    if (playing) {   /* (a winner's trail; everybody's tag) */
        ScenePt at[8];
        u32 here = 0;
        for (u32 i = 0; i < 8; i++) { at[i] = (ScenePt){ chip_is[i].x, chip_is[i].y }; if (now - chip_is[i].at <= 300) here |= 1u << i; }
        lay_part(&l, PART_BAND, ARENA_BIG_X, ARENA_BAND_Y, all * look.band);
        for (u32 i = 0; i < 8; i++) {
            if (!(here >> i & 1) || !sc.from[i] || sc.loose >> i & 1) { tag[i].a = 0; continue; }
            if (sc.planned && sc.won >> i & 1 && scene_slot(sc.to[i]) && sc.to[i] != sc.from[i])
                for (int k = 0; k < 11; k++) {
                    ScenePt was = arena_scene_chip(&sc, i, st - 50 - 36 * (float)k);
                    lay_part(&l, PART_DOT, was.x, was.y, all * look.tags * (1 - (float)k / 12) * chips_clear(was.x, was.y, 64, 74, -1));
                }
            lay_part(&l, PART_CHIP + (int)i, at[i].x, at[i].y, all * look.word);
            if (sc.planned && sc.tag[i]) lay_part(&l, PART_TAG + (int)i, at[i].x, at[i].y - SCENE_TAG_UP, all * look.tags * scene_tag_clear(&sc, at, here, i));
            tag[i].a = 0;
        }
    }
    for (u32 i = 0; i < 8 && !playing; i++) {   /* (it stays where the chip was and goes, and comes where the chip is once that rests) */
        int rests = home[i].on && !(holding && i == chip_self) && !(moving >> i & 1);
        if (tag[i].a <= 0) { tag[i].x = (float)home[i].x; tag[i].y = (float)home[i].y; }
        fade(&tag[i].a, rests && tag[i].x == (float)home[i].x && tag[i].y == (float)home[i].y, ms, 133, 100);
        if (b.chip[i].on) lay_part(&l, PART_CHIP + (int)i, tag[i].x + clash_x(i), tag[i].y, all * tag[i].a);
    }
    for (u32 k = 0; k < b.rings && sparks; k++) {   /* (a fight's two chips press together, and burst apart) */
        int f = (int)clash[k].frame - ARENA_CLASH_FROM;
        float x, other, y;
        Lay s = l;
        if (f < 0 || f >= ARENA_CLASH_FRAMES || clash[k].much <= 0) continue;
        arena_slot_place(b.rings, k, 1, &other, &y);
        arena_slot_place(b.rings, k, 0, &x, &y);
        s.px = sparks; s.light = 1;
        lay(&s, (float)(f % ARENA_CLASH_ACROSS * ARENA_CLASH_W), (float)(f / ARENA_CLASH_ACROSS * ARENA_CLASH_H), (x + other) / 2 - ARENA_CLASH_W / 2.f, y - ARENA_CLASH_H / 2.f, ARENA_CLASH_W, ARENA_CLASH_H, all * clash_much(k));
    }
    if (playing) band = 0;   /* (it has the scene's words now) */
    fade(&band, up && !playing && !holding && band_waits(p) == 2, ms, 200, 160);
    lay_part(&l, PART_BAND, ARENA_BIG_X, ARENA_BAND_Y, all * band);
    fade(&hint, holding, ms, 100, 100);
    lay_part(&l, PART_HINT, 684, (float)arena_band_y(b.rings), all * hint);
}
static void rule_row_draw(float w, float h) {
    if (arena_board_ready()) {
        static ArenaBoard b;
        memset(&b, 0, sizeof b);
        b.rule = rule_pick; b.hill = hill_pick;
        if (row_draw(&b, w, h, ARENA_ROW_X, ARENA_ROW_Y, ARENA_ROW_W, ARENA_ROW_H)) {
            if (rule_pick > 1) row_draw(&b, w, h, ARENA_TURN_X, ARENA_TURN_Y, ARENA_TURN_W, ARENA_TURN_H);
            return;
        }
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
    u32 on = art_wanted;   /* (a normal arena, one ring: all of it is the game's own) */
    return rule_ready && spots && rings_on && on > 1 && on <= 4 && arena_board_ready() ? (int)on : 0;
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
    if (p.on > 1 && spots && !watching && arena_board_ready()) { slots_draw(&p, w, h); return; }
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
    memset(ready_at, 0, sizeof ready_at); memset(asked_at, 0, sizeof asked_at); memset(sure, 0, sizeof sure); memset(ring_busy_at, 0, sizeof ring_busy_at); memset(settled_at, 0, sizeof settled_at);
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
    if (e && e[0] >= '1' && e[0] <= '4' && (!e[1] || (e[1] == 'k' && !e[2]))) { rule_pick = (u32)(e[0] - '0'); hill_pick = e[1] == 'k'; }   /* (3k: King of the hill) */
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
