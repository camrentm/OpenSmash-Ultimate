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
 * Nothing else is changed: the start, its masks, the results and the arena's screen are the game's own and know of
 * one ring. All games of an arena must run with the same setting.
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

static void line_hook(Cpu *c) {
    u64 list = c->x[0], s = arena_session(list), sp = c->sp;
    u32 group = (u32)c->x[1] & 0xff;
    if (!s || !split || group == NO_GROUP) { line_orig(c); return; }
    /* (a copy on this thread's own stack: the list itself is read by other threads) */
    u64 view = (sp - LIST_BYTES - 0x20) & ~0xFull;
    u8 copy[LIST_BYTES];
    for (u32 i = 0; i < LIST_BYTES; i += 8) { u64 v = ld64(list + i); memcpy(copy + i, &v, 8); }
    arena_line_view(copy, group);
    for (u32 i = 0; i < LIST_BYTES; i += 8) { u64 v; memcpy(&v, copy + i, 8); st64(view + i, v); }
    c->x[0] = view; c->x[1] = 0; c->sp = view;
    line_orig(c);
    c->sp = sp;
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
    fprintf(stderr, "[arena] SSBU_ARENA_GROUPS=%s: %s%s\n", e, split ? "stations are split into group 0 and group 1" : "log only",
            line_orig && register_orig && in_ring_orig ? "" : " - NOT ALL HOOKED: this run says nothing");
}
