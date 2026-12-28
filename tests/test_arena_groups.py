"""Up to four rings in one Battle Arena (runtime/hle_arena_groups.c, SSBU_ARENA_GROUPS): the rule, the line as the game's sort
sees it, and that nothing is hooked without the switch. No game files needed: the pieces are compiled from the
runtime's source with a made-up station list."""
from pathlib import Path
import os
import shutil
import subprocess
import sys
import tempfile
import unittest

ROOT = Path(__file__).resolve().parents[1]
SOURCE = (ROOT / "runtime/hle_arena_groups.c").read_text(encoding="utf-8")

HARNESS = r'''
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
/* ---- spots ---- Players do what they like: take a spot, hop, step off, leave, come back; rings that are full fight or not. */
static void spots_right(const ArenaLine *at, const u8 *kept, u32 rings, int now, int players, u32 loser) {
    ArenaLine l = *at;
    for (u32 g = 0; g < RINGS; g++) {
        u32 h = arena_holders(&l, g);
        MUST(h + arena_kept(&l, kept, g) <= 2);
        for (u32 i = 0; i < STATIONS; i++) if (l.in[i] && l.group[i] == g && !arena_group_busy(&l, g) && !(h < 2 && !arena_holds(&l, i))) MUST((arena_rank(&l, i) < 2) == arena_holds(&l, i));   /* (the game's own ring: the same two) */
        if (g < rings && h + arena_kept(&l, kept, g) < 2 && !arena_group_busy(&l, g)) { u32 i = arena_line_nth(&l, 0, 1); MUST(i == NO_GROUP || i == loser); }   /* (no free spot while somebody could take it) */
    }
    for (u32 i = 0; i < STATIONS; i++) for (u32 k = 0; k < i; k++) if (l.in[i] && l.in[k]) MUST(l.ticket[i] != l.ticket[k]);   /* (the game would send one of the two to the end) */
}
static int spots_play(int players, u32 rings, int turns, unsigned from) {
    ArenaLine l; u8 kept[STATIONS] = {0}; int fighting[RINGS] = {0}, now = 0; u32 most = 0, hops = 0, lined = 0, lost = NO_GROUP;
    seed = from; memset(&l, 0, sizeof l); memset(l.group, 0xff, sizeof l.group); memset(l.beaten_by, 0xff, sizeof l.beaten_by);
    for (now = 0; now < turns; now++) {
        u32 i = (u32)chance(players), g = (u32)chance((int)RINGS + 1), loser = NO_GROUP, on = 0;
        ArenaLine was = l;
        switch (chance(6)) {
        case 0: case 1: {   /* the picker */
            int free = g < rings && arena_holders(&l, g) + arena_kept(&l, kept, g) < 2, had = arena_holds(&l, i), first = arena_line_nth(&l, 0, 0) == NO_GROUP, got = arena_ask(&l, kept, 2, rings, i, g);
            if (got == SPOT_YOURS && !l.in[i]) { MUST(kept[i] == g + 1); if (chance(4)) { kept[i] = 0; arena_put(&l, i, g); l.busy[i] = 0; } else kept[i] = 0; }
            else if (got == SPOT_YOURS) { MUST(arena_holds(&l, i) && l.group[i] == g); hops += had && was.group[i] != g; }
            else { MUST(!memcmp(&was, &l, sizeof l)); MUST(got == SPOT_NONE ? g >= rings : 1); MUST(got != SPOT_TAKEN || !free || !first); }   /* (refused: stays where it was) */
            break; }
        case 2: if (!l.in[i]) {   /* the game's own ring */
                u32 to = arena_spot_for(&l, kept, 2, rings, 0);
                l.busy[i] = 0;
                if (to != NO_GROUP) arena_put(&l, i, to); else { l.group[i] = (u8)arena_watch(&l, rings); arena_line_end(&l, i); }
            } break;
        case 3: if (l.in[i] && !l.busy[i]) { l.in[i] = 0; l.group[i] = 0xff; } break;   /* off, or gone */
        case 4: if (g < rings && !fighting[g] && arena_holders(&l, g) == 2 && !arena_group_busy(&l, g)) {
                fighting[g] = 1;
                for (u32 k = 0; k < STATIONS; k++) if (l.in[k] && l.group[k] == g) l.busy[k] = 1;
            } break;
        case 5: if (g < rings && fighting[g]) {
                fighting[g] = 0;
                for (u32 k = 0; k < STATIONS; k++) if (l.in[k] && l.group[k] == g) l.busy[k] = 0;
                loser = arena_nth(&l, g, (u32)chance(2));
            } break;
        }
        if (loser != NO_GROUP) lost = loser;
        ArenaLine before = l;
        u32 next = arena_line_nth(&l, 0, 1);
        arena_settle(&l, kept, 2, rings, loser);
        for (u32 k = 0; k < STATIONS; k++) {
            if (arena_holds(&before, k) && !arena_holds(&l, k)) MUST(k == loser && next != NO_GROUP);   /* (nobody else loses a spot) */
            if (arena_holds(&before, k) && arena_holds(&l, k) && k != loser) MUST(before.group[k] == l.group[k]);
            if (before.in[k] && before.busy[k]) MUST(before.group[k] == l.group[k] && before.ticket[k] == l.ticket[k]);
            if (before.in[k]) MUST(l.in[k]);
        }
        if (loser != NO_GROUP && arena_line_nth(&before, 0, 0) == NO_GROUP) MUST(!memcmp(&before, &l, sizeof l));   /* (nobody waits: both stay) */
        if (loser != NO_GROUP && next != NO_GROUP) MUST(arena_holds(&l, next) && (arena_holds(&l, loser) ? l.group[loser] == before.group[loser] : l.ticket[loser] >= LINE_FIRST));
        spots_right(&l, kept, rings, now, players, lost);
        for (u32 k = 0; k < rings; k++) on += (u32)fighting[k];
        if (on > most) most = on;
        lined += arena_line_nth(&l, 0, 0) != NO_GROUP;
    }
    printf("%%u at once%%s%%s\n", most, hops ? ", hops" : "", lined ? ", line" : "");
    return 0;
}
/* what happens, a word each, and who stands where after it: a letter is a player, a ring's holders, then the line */
static int spots_tell(u32 rings, int n, char **w) {
    ArenaLine l; u8 kept[STATIONS] = {0};
    memset(&l, 0, sizeof l); memset(l.group, 0xff, sizeof l.group);
    for (int k = 0; k < n; k++) {
        u32 i = (u32)((w[k][0] | 32) - 'a'), loser = NO_GROUP; char what = w[k][1];
        if (what >= '1' && what <= '9') {
            static const char *const SAY[] = {"?", "yes", "taken", "busy", "none"};
            int got = arena_ask(&l, kept, 2, rings, i, (u32)(what - '1'));
            printf("%%s ", SAY[got]);
            if (got == SPOT_YOURS && !l.in[i] && !w[k][2]) { kept[i] = 0; arena_put(&l, i, (u32)(what - '1')); }   /* (a third letter: it does not join yet) */
        } else if (what == '+') { u32 to = arena_spot_for(&l, kept, 2, rings, 0); if (to != NO_GROUP) arena_put(&l, i, to); else { l.group[i] = (u8)arena_watch(&l, rings); arena_line_end(&l, i); } }
        else if (what == '-') { l.in[i] = 0; l.group[i] = 0xff; }
        else if (what == '*') { for (u32 j = 0; j < STATIONS; j++) if (l.in[j] && l.group[j] == l.group[i]) l.busy[j] = 1; }
        else if (what == '!') { for (u32 j = 0; j < STATIONS; j++) if (l.in[j] && l.group[j] == l.group[i]) l.busy[j] = 0; loser = i; }
        arena_settle(&l, kept, 2, rings, loser);
    }
    putchar('|');
    for (u32 g = 0; g < rings; g++) { putchar(' '); for (u32 k = 0; k < 2; k++) { u32 i = arena_nth(&l, g, k); if (i != NO_GROUP && arena_holds(&l, i)) putchar('a' + (int)i); } if (!arena_holders(&l, g)) putchar('-'); }
    printf(" |");
    for (u32 k = 0, i; (i = arena_line_nth(&l, k, 0)) != NO_GROUP; k++) printf(" %%c", 'a' + (int)i);
    printf("\n"); return 0;
}
int main(int argc, char **argv) {
    if (!strcmp(argv[1], "spots")) return spots_play(atoi(argv[2]), (u32)atoi(argv[3]), atoi(argv[4]), (unsigned)atoi(argv[5]));
    if (!strcmp(argv[1], "tell")) return spots_tell((u32)atoi(argv[2]), argc - 3, argv + 3);
    if (!strcmp(argv[1], "play")) return play(atoi(argv[2]), (u32)atoi(argv[3]), atoi(argv[4]), atoi(argv[5]), (unsigned)atoi(argv[6]));
    if (!strcmp(argv[1], "one")) return one(argc - 4, argv + 2, argv[argc - 2], atoi(argv[argc - 1]));
    if (!strcmp(argv[1], "mark")) {   /* a maximum as it goes out and comes in; every wrong byte is seen */
        u8 m[RULE_BYTES]; u32 max = (u32)atoi(argv[2]), wrong = 0;
        ArenaMark a = { max, 7, 3 }, b;
        arena_mark(m, a);
        for (u32 i = 0; i < RULE_BYTES; i++) for (u32 v = 1; v < 256; v++) { u8 x[RULE_BYTES]; memcpy(x, m, sizeof x); x[i] ^= (u8)v; wrong += arena_mark_read(x, &b) != 0; }
        u32 max_read = arena_mark_read(m, &b); printf("%%u %%u%%s\n", max_read, wrong, max_read && (b.turn != 7 || b.what != 3) ? " LOST" : ""); return 0;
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
    if (!strcmp(argv[1], "stale")) {   /* now, moved, pressed, state */
        printf("%%d\n", arena_start_is_stale((u64)atoi(argv[2]), (u64)atoi(argv[3]), (u64)atoi(argv[4]), (u32)atoi(argv[5])));
        return 0;
    }
    if (!strcmp(argv[1], "join")) { ArenaLine l; memset(&l, 0, sizeof l); for (int g = 0, i = 0; g < argc - 2; g++) for (int k = atoi(argv[2 + g]); k--; ) arena_to_back(&l, (u32)i++, (u32)g); printf("%%u\n", arena_join(&l, 2, (u32)argc - 2)); return 0; }
    if (!strcmp(argv[1], "ranks")) {   /* each player's ring; the viewer's: everybody's place on that screen */
        u8 group[STATIONS]; i32 ticket[STATIONS]; u32 own = (u32)atoi(argv[3]), n = 0, mine = 0;
        memset(group, 0xff, sizeof group);
        for (; argv[2][n]; n++) { group[n] = argv[2][n] == '-' ? NO_GROUP : (u8)(argv[2][n] - '0'); ticket[n] = (i32)n; mine += group[n] == own; }
        for (u32 i = 0; i < n; i++) { u32 slot, to; if (group[i] == NO_GROUP) continue; to = arena_token_place(group[i] != own, arena_rank_of(group, ticket, i, own), mine, 2, &slot); printf("%%u/%%u ", to, slot); }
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
    arena_line_view(list, asked);
    for (u32 i = 0; i < STATIONS; i++) printf("%%u ", list[i * STATION + 0x64]);
    u32 other = 0;
    for (u32 k = 0; k < sizeof list; k++) other += k %% STATION != 0x64 && list[k] != 0xAA;
    printf("changed %%u\n", other);
    return 0;
}
'''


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
            for rings in range(1, 5):
                said = [self.run_it("spots", players, rings, 4000, seed) for seed in range(6)]
                self.assertTrue(all("at once" in t for t in said), said)
                self.assertIn(f"{min(rings, players // 2)} at once", said[0])
                self.assertEqual(any("line" in t for t in said), players > 2 * rings, (players, rings))
                if rings > 1 and players <= 2 * rings:   # (else the line has every free spot at once)
                    self.assertTrue(all("hops" in t for t in said))

    def test_spots(self):   # (a2: a asks for ring 2; a+ joins on the game's own ring; a* its ring fights; a! that is over and a lost; a- off)
        for rings, what, after in (
                (4, "a1 b3 c2 d2", "yes yes yes yes | a cd b - |"),             # (as many fights as full rings)
                (4, "a1 b1 c1", "yes yes taken | ab - - - |"),                  # two after one spot: the first gets it, the other stays out
                (4, "a1 b1 c2 c1", "yes yes yes taken | ab c - - |"),           # ... or where it was
                (4, "a1x b1 c1", "yes yes taken | b - - - |"),                  # (kept for one still on its way)
                (4, "a1 a3 a3", "yes yes yes | - - a - |"),                     # hopping
                (2, "a5", "none | - - |"),
                (2, "a1 b1 c2 d2 e1 e+", "yes yes yes yes taken | ab cd | e"),
                (2, "a1 b1 c2 a* a2 c1", "yes yes yes busy taken | ab c |"),    # nobody out of or into a fight
                (2, "a1 b1 a* a! b2", "yes yes yes | a b |"),                   # nobody waits: both stay, and may go
                (2, "a1 b1 a* a!", "yes yes | ab - |"),
                (1, "a1 b1 c+ d+ a* a!", "yes yes | bc | d a"),                 # the winner stays, the loser goes to the back
                (1, "a1 b1 c+ d+ a* b! c* a!", "yes yes | cd | b a"),
                (2, "a+ b+ c+ d+ e+ f+ d-", "| ab ce | f"),                     # a spot comes free: the first in line, wherever it stood
                (2, "a+ b+ c+ d+ e+ f+ a* d-", "| ab cf | e"),                  # ... who is not looking on at a fight
                (2, "a+ b+ c+ d+ e+ f+ a* c* b! d!", "| ae cf | b d"),
                (3, "a2 b+ c+", "yes | bc a - |"),                              # the game's ring: the one it shows, while it has a spot
                (3, "a1 b1 c3 d+", "yes yes yes | ab - cd |"),                  # ... else with one who is alone
                (2, "a1 b1 c2 d2 e+ d2 e2", "yes yes yes yes yes taken | ab cd | e")):
            self.assertEqual(self.run_it("tell", rings, *what.split()), after, what)

    def test_the_picker_and_the_games_own_ring_agree(self):
        self.assertIn("rt_call(c, ARENA_JOIN)", between(SOURCE, "static void spots_step(", "\n}\n"))   # (it joins and leaves as the game does)
        self.assertIn("rt_call(c, ARENA_LEAVE)", between(SOURCE, "static void spots_step(", "\n}\n"))
        self.assertIn("group = kept[station] ? kept[station] - 1u : arena_spot_for(", between(SOURCE, "static void register_hook(", "\n}\n"))
        pad = between(SOURCE, "void arena_rule_pad(", "\n}\n")
        self.assertIn("if (pick_open) { stick[0] = stick[1] = stick[2] = stick[3] = 0; }", pad)
        self.assertNotIn("ZR", pad)   # (the game's side menu)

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

    def test_an_old_game_in_the_arena_means_one_ring(self):   # (maximum, what the other says, ms here): what it is, the rings
        for given, after in (((4, 0, 1000), "1 4"), ((4, 4, 1000), "0 4"), ((4, 4, 90000), "0 4"), ((4, 0, 6000), "2 1"), ((4, 1, 90000), "2 1"), ((2, 0, 90000), "2 1")):
            self.assertEqual(self.run_it("mate", *given), after, given)
        self.assertIn("return ld8(s + S_RING) != 2 ? 1 :", SOURCE)   # (one-on-one only)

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

    def test_only_arenas(self):
        session = between(SOURCE, "static u64 arena_session(u64 list) {", "\n}\n")
        self.assertIn("ld32(s + S_KIND) - 7u < 2u", session)
        for hook in ("line_hook", "register_hook", "in_ring_hook"):
            self.assertIn("arena_session(", between(SOURCE, f"static void {hook}(Cpu *c) {{", "\n}\n"))


if __name__ == "__main__":
    unittest.main()
