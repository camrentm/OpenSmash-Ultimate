/* An experiment: two groups in one Battle Arena (SSBU_ARENA_GROUPS=1; off by default, and then nothing is hooked).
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
 * With the switch:
 *   - the host puts station i in group i & 1 (a rule every game works out alike);
 *   - the line is the asked group's own. Without this the split would mean nothing: a station of group 1 would be in
 *     no line and no ring.
 *   - each group starts its own fights (below, "a start for one group"). The results, the turns after a fight and the
 *     arena's screen are the game's own and know of one ring.
 * All games of an arena must run with the same setting.
 * SSBU_ARENA_GROUPS=log: the lines about each station only, the game's own groups (for comparing).
 * Log: "[arena] station i: group g, ticket t, in the ring yes/no", when one of them changes. */
#define _CRT_SECURE_NO_WARNINGS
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
#define ARENA_LEADER    0x71016e4b20ull   /* (L, group) -> the station that leads it: its block has the seats and rules */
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
static int split;   /* 1: two groups; 0: the log only */

/* ---- the rule and the line (tests/test_arena_groups.py runs these) ---- */
static u32 arena_group_of(u32 station) { return station & 1; }

/* Who starts a group's fights: the arena's host for its own group, else the group's lowest station that is here. */
static u32 arena_leader_of(u32 group, u32 host, u32 present) {
    if (host < STATIONS && arena_group_of(host) == group) return host;
    for (u32 i = 0; i < STATIONS; i++) if (present >> i & 1 && arena_group_of(i) == group) return i;
    return NO_GROUP;
}

/* The session messages that belong to one group's fight: ready (0xbe, 0xbf), the start (0xc0-0xc3), its end (0xc4) and
 * the count of fights (0xcc). The others (places, records, the clock) are the whole arena's. */
static int arena_fight_message(u32 type) { return (type >= 0xbe && type <= 0xc4) || type == 0xcc; }

/* Where a game's screen shows a player of the line: the own group's first ones in the ring (1), the rest of it in the
 * waiting line (2) and the other group behind them. rank: the player's place in the own group's line; own: how many
 * the viewer's group has. The screen offers Start only to those it shows in the ring. */
static u32 arena_token_place(int other, u32 rank, u32 own, u32 ring, u32 *slot) {
    u32 waiting = own > ring ? own - ring : 0;
    if (!other && rank < ring) { *slot = rank; return 1; }
    *slot = other ? waiting + rank : rank - ring;
    return 2;
}

/* A free spot of a place for a token that must move: the wanted one, else the first free one, else NO_GROUP.
 * (taken: two bytes a spot, the first set when a token has it.) */
static u32 arena_free_slot(const u8 *taken, u32 spots, u32 want) {
    if (want < spots && !taken[2 * want]) return want;
    for (u32 i = 0; i < spots; i++) if (!taken[2 * i]) return i;
    return NO_GROUP;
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

/* The stations of a mask that are of one group. */
static u32 arena_group_mask(u32 mask, u32 group) {
    for (u32 i = 0; i < 32; i++) if (arena_group_of(i) != group) mask &= ~(1u << i);
    return mask;
}

/* The station list as the game's sort may see it: the asked group's stations are group 0's, all others in none. */
static void arena_line_view(u8 *list, u32 group) {
    for (u32 i = 0; i < STATIONS; i++) {
        u8 *g = list + i * STATION + 0x64;
        *g = *g != NO_GROUP && *g == group ? 0 : NO_GROUP;
    }
}
/* ---- */

static u64 arena_session(u64 list) {   /* the session of a station list, or 0: not an arena's */
    u64 p = list ? ld64(list) : 0, s = p ? ld64(p) : 0;
    return s && s + S_LIST == list && ld32(s + S_KIND) - 7u < 2u ? s : 0;
}

/* One line for each station whose group, ticket or in-ring answer changed. ring: the game's own answer for station
 * `who`, or -1. (Several threads ask; one that finds another at it leaves the look to it.) */
static void arena_look(u64 s, u32 who, int ring) {
    static volatile char busy;
    static struct { u64 id; u32 group; i32 ticket; int ring; } seen[STATIONS];
    if (__atomic_test_and_set(&busy, __ATOMIC_ACQUIRE)) return;
    for (u32 i = 0; i < STATIONS; i++) {
        u64 at = s + S_LIST + i * STATION, id = ld64(at + 8);
        u32 group = id ? ld8(at + 0x64) : NO_GROUP;
        i32 ticket = id ? (i32)ld32(at + 0x6c) : -1;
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
static void arena_with_view(Cpu *c, GuestFn *f) {
    u64 list = c->x[0], sp = c->sp, view = (sp - LIST_BYTES - 0x20) & ~0xFull;
    u8 copy[LIST_BYTES];
    for (u32 i = 0; i < LIST_BYTES; i += 8) { u64 v = ld64(list + i); memcpy(copy + i, &v, 8); }
    arena_line_view(copy, (u32)c->x[1] & 0xff);
    for (u32 i = 0; i < LIST_BYTES; i += 8) { u64 v; memcpy(&v, copy + i, 8); st64(view + i, v); }
    c->x[0] = view; c->x[1] = 0; c->sp = view;
    f(c);
    c->sp = sp;
}

static void line_hook(Cpu *c) {
    if (!arena_session(c->x[0]) || !split || ((u32)c->x[1] & 0xff) == NO_GROUP) line_orig(c);
    else arena_with_view(c, line_orig);
}

static void register_hook(Cpu *c) {
    u64 s = arena_session(c->x[0]), request = c->x[2];
    u32 station = (u32)c->x[1] & 0xff;
    if (!s || !request || station >= STATIONS) { register_orig(c); return; }
    u32 asked = ld8(request + 1), group = split ? arena_group_of(station) : asked;
    if (split) st8(request + 1, (u8)group);
    register_orig(c);
    if (split) st8(request + 1, (u8)asked);
    fprintf(stderr, "[arena] host: a place for station %u: group %u (asked for %#x)\n", station, group, asked);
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
               *fight_msg_orig, *scene_msg_orig, *room_msg_orig, *pick_orig, *settings_orig, *end_orig, *token_orig, *put_token_orig, *awaited_orig, *next_orig, *changed_orig, *waiting_orig, *send_one_orig, *leader_orig, *seat_orig, *step_orig, *who_orig;
static __thread int within, only_own;   /* in the start code; only the own group's stations count */
static __thread u64 host_id, starter_id;

static u64 arena_now(void) {   /* the session, if it is an arena's */
    u64 a = ld64(SESSION_ROOT), b = a ? ld64(a + 8) : 0, s = b ? ld64(b + 0x88) : 0;
    return s && arena_session(s + S_LIST) == s ? s : 0;
}
static u32 station_of(u64 s, u64 id) {
    for (u32 i = 0; id && i < STATIONS; i++) if (ld64(s + S_LIST + i * STATION + 8) == id) return i;
    return NO_GROUP;
}
static u32 stations_here(u64 s) {
    u32 m = 0;
    for (u32 i = 0; i < STATIONS; i++) if (ld64(s + S_LIST + i * STATION + 8)) m |= 1u << i;
    return m & ld32(s + S_PRESENT);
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
static void start_hook(Cpu *c) { arena_within(c, start_orig, 1); }
static void start2_hook(Cpu *c) { arena_within(c, start2_orig, 0); }

/* The step's wait for "loaded" (message 0xc0) asks for the arena host's word alone (0x1689460), up to 30 s: in the fight
 * of a group without the host nobody gives it. For that part of the step, to its end, the group's starter leads. */
static __thread u64 step_s;
static void step_hook(Cpu *c) {
    u64 s = c->x[0];
    step_orig(c);
    if (!step_s) return;
    step_s = 0;
    within = 0;
    if (ld64(s + S_LEADER) == starter_id) st64(s + S_LEADER, host_id);
    starter_id = 0;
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
    u32 type = (u32)c->x[2] & 0xffff;
    if (type >= 0x190 && type <= 0x193 && dropped(c, "battle notice")) return;
    room_msg_look(c);
}
static void message_hook(Cpu *c) {
    u32 type = (u32)c->x[2] & 0xffff, from = (u32)c->x[1] & 0xff;
    u64 s = arena_now();
    if (!s || !arena_fight_message(type)) { message_orig(c); return; }
    if (dropped(c, "session")) return;
    u8 on = ld8(s + S_MATCH_ON);
    arena_within(c, message_orig, 0);   /* (the starter has just sent its seats and rules: the host's may be a round old) */
    fprintf(stderr, "[arena] message %#x of station %u: ready %#x, match on %u -> %u, taking part %#x, in the ring %#x, seats %#x\n", type, from,
            ld32(s + S_READY), on, ld8(s + S_MATCH_ON), ld32(s + S_MASKS), ld32(s + S_MASKS + 4), ld32(s + S_MASKS + 0xc));
}
static void send_all_hook(Cpu *c) {
    u64 s = arena_now();
    if (!within || !s || c->x[0] != s) { send_all_orig(c); return; }
    Cpu in = *c;
    u32 self = station_of(s, ld64(s + S_SELF)), here = stations_here(s);
    fprintf(stderr, "[arena] sending %#x to the own group's stations\n", (u32)in.x[1] & 0xffff);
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
    if (swapped) st64(s + S_LEADER, host_id);
    send_one_orig(c);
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
static void seat_hook(Cpu *c) {
    u64 lr = c->x[30], l = c->x[0], s = arena_now();
    int waits = (lr == 0x7101689384ull || lr == 0x71016893bcull) && s && l == s + S_LIST && ld8(s + S_MATCH_ON);
    in_fight(c, seat_orig);
    if (!waits || !arena_other(s, ld8(c->x[0]))) return;
    c->x[0] = l; c->x[1] = NO_GROUP; c->x[2] = NO_GROUP; c->x[30] = lr;   /* (the game's own empty seat) */
    seat_orig(c);
}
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
 * tokens a spot, and the last one counts as the fighter there. The other group's go into the line. */
static void put_token_hook(Cpu *c) {
    u64 s = arena_now();
    u32 station = (u32)c->x[1] & 0xff, spot;
    if (c->x[30] == 0x71018984c4ull && s && ((u32)c->x[2] & 0xff) == 1 && arena_other(s, station) && (spot = token_free(c->x[0], 2, 0)) != NO_GROUP) {
        fprintf(stderr, "[arena] screen set up: station %u is the other group's: from 1/%u to 2/%u\n", station, (u32)c->x[3] & 0xff, spot);
        c->x[2] = 2; c->x[3] = spot;
    }
    put_token_orig(c);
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
static void token_hook(Cpu *c) {
    u64 s = arena_now();
    u32 station = (u32)c->x[1] & 0xff, place = (u32)c->x[2] & 0xff;
    u32 self = s ? station_of(s, ld64(s + S_SELF)) : NO_GROUP;
    if (self != NO_GROUP && station < STATIONS && (place == 1 || place == 2)) {
        i32 mine = (i32)ld32(s + S_LIST + station * STATION + 0x6c);
        u32 rank = 0, own = 0, slot;
        for (u32 i = 0; i < STATIONS; i++) {
            u64 at = s + S_LIST + i * STATION;
            i32 ticket = (i32)ld32(at + 0x6c);
            if (!ld64(at + 8) || ld8(at + 0x64) == NO_GROUP || ticket < 0) continue;
            own += arena_group_of(i) == arena_group_of(self);
            rank += arena_group_of(i) == arena_group_of(station) && ticket < mine;
        }
        if (mine >= 0) {
            u32 to = arena_token_place(arena_other(s, station), rank, own, ld8(s + S_RING), &slot);
            fprintf(stderr, "[arena] screen: station %u at %u/%u -> %u/%u\n", station, place, (u32)c->x[3] & 0xff, to, slot);
            /* A taken spot moves nobody. After a battle the screen empties the winners' stand one token at a time until none
             * is left on it: only a free spot may be named there (else the game's own choice stands). And to swap two in the
             * ring the game first asks one back into the line: then it goes there, or the two would keep their spots and
             * the games of a pair, each with an order of its own, would call every start off. */
            int loop = c->x[30] - 0x710188c490ull < 0x4d0;
            u32 wanted = slot, at = to;
            if (loop || (to == 1 && place == 2)) {
                u32 had = station < TOKENS ? ld16(token_view(c->x[0]) + 0xaf8 + 0x1e8 * station) : 0;
                if (had != (to | slot << 8)) slot = token_free(token_view(c->x[0]), to, slot);
                if (!loop && slot != wanted) { to = 2; slot = token_free(token_view(c->x[0]), to, 0); }
                if (slot != wanted || to != at) fprintf(stderr, "[arena] screen: spot %u/%u is taken or missing; station %u gets %u/%u\n", at, wanted, station, to, slot);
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

/* (hle_fs.c, when the game mounts its data) */
void arena_groups_install(void) {
    static int done;
    const char *e = getenv("SSBU_ARENA_GROUPS");
    if (done || !e || (strcmp(e, "1") && strcmp(e, "log"))) return;
    done = 1;
    split = !strcmp(e, "1");
    line_orig = arena_hook(ARENA_LINE, line_hook, "arena groups: a group's line");
    register_orig = arena_hook(ARENA_REGISTER, register_hook, "arena groups: the host's place for a station");
    in_ring_orig = arena_hook(ARENA_IN_RING, in_ring_hook, "arena groups: in the ring");
    int all = line_orig && register_orig && in_ring_orig;
    if (split) {
        static const struct { u64 at; GuestFn *hook, **orig; const char *name; } starts[] = {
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
            { ARENA_STEP, step_hook, &step_orig, "arena groups: the session's step" },
            { ARENA_WHO, who_hook, &who_orig, "arena groups: who takes part" },
            { ARENA_NEXT_TOKEN, next_hook, &next_orig, "arena groups: the next token to move" },
            { ARENA_PUT_TOKEN, put_token_hook, &put_token_orig, "arena groups: a token put down" },
            { ARENA_AWAITED, awaited_hook, &awaited_orig, "arena groups: whom the results wait for" },
            { ARENA_TOKEN, token_hook, &token_orig, "arena groups: a token on the screen" },
            { ARENA_CHANGED, changed_hook, &changed_orig, "arena groups: a station changed" },
            { ARENA_WAITING, waiting_hook, &waiting_orig, "arena groups: a waiting ring" },
            { ARENA_END, end_hook, &end_orig, "arena groups: a match's end" },
        };
        for (u32 i = 0; i < sizeof starts / sizeof starts[0]; i++) all &= (*starts[i].orig = arena_hook(starts[i].at, starts[i].hook, starts[i].name)) != NULL;
    }
    fprintf(stderr, "[arena] SSBU_ARENA_GROUPS=%s: %s%s\n", e, split ? "stations are split into group 0 and group 1" : "log only",
            all ? "" : " - NOT ALL HOOKED: this run says nothing");
}
