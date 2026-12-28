"""Two groups in one Battle Arena (runtime/hle_arena_groups.c, SSBU_ARENA_GROUPS): the rule, the line as the game's sort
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
%s
/* An arena as the host sees it, played by the rule alone. Every turn something happens: a fight starts in a ring that is
 * full and free (all of that ring's line look on, so they are busy), or ends, or both end, or a player leaves or comes. */
#define MUST(x) do { if (!(x)) { printf("turn %%d, %%d players: %%s\n", now, players, #x); show(&l); exit(1); } } while (0)
static unsigned seed;
static int chance(int n) { seed = seed * 1103515245u + 12345u; return (int)(seed >> 16 & 0x7fff) %% n; }
static void show(const ArenaLine *l) {
    for (u32 g = 0; g < 2; g++) { printf("  ring %%u:", g); for (u32 k = 0; k < arena_size(l, g); k++) { u32 i = arena_nth(l, g, k); printf(" %%u%%s", i, l->busy[i] ? "*" : ""); } printf("\n"); }
}
static int play(int players, int turns, int changes, unsigned with) {
    ArenaLine l; int fighting[2] = {0, 0}, idle[STATIONS] = {0}, now = 0, fights = 0, together = 0, repeats = 0, last[STATIONS], worst = 0, both = 0;
    memset(&l, 0, sizeof l); memset(l.beaten_by, 0xff, sizeof l.beaten_by); memset(l.group, 0xff, sizeof l.group);
    seed = with;
    for (int i = 0; i < STATIONS; i++) last[i] = -1;
    for (int i = 0; i < players; i++) { arena_to_back(&l, (u32)i, arena_join(&l, 2)); arena_rotate(&l, 2, NO_GROUP, 0); }
    for (now = 0; now < turns; now++) {
        int there = 0;
        for (u32 g = 0; g < 2; g++) {   /* start */
            u32 a = arena_nth(&l, g, 0), b = arena_nth(&l, g, 1);
            if (fighting[g] || a == NO_GROUP || b == NO_GROUP || l.busy[a] || l.busy[b] || chance(3) == 0) continue;
            fighting[g] = 1; fights++;
            repeats += last[a] == (int)b && last[b] == (int)a;
            last[a] = (int)b; last[b] = (int)a;
            for (u32 i = 0; i < STATIONS; i++) if (l.in[i] && l.group[i] == g) { l.busy[i] = 1; l.beaten_by[i] = NO_GROUP; }
            for (u32 i = 0; i < STATIONS; i++) if (l.in[i]) { if (i == a || i == b) idle[i] = 0; else if (++idle[i] > worst) worst = idle[i]; }
        }
        both += fighting[0] && fighting[1];
        int ends = chance(4), over[2] = {(ends == 0 || ends == 2) && fighting[0], (ends == 1 || ends == 2) && fighting[1]};
        together += over[0] && over[1];
        u32 lost[2] = {NO_GROUP, NO_GROUP};
        for (u32 g = 0; g < 2; g++) if (over[g]) {   /* (both have ended before either loser is moved) */
            fighting[g] = 0; lost[g] = arena_nth(&l, g, (u32)chance(2));
            for (u32 i = 0; i < STATIONS; i++) if (l.group[i] == g) l.busy[i] = 0;
        }
        for (u32 g = 0; g < 2; g++) if (over[g]) arena_rotate(&l, 2, lost[g], fighting[!g] || (g == 0 && over[1]));
        if (changes && chance(6) == 0) {
            u32 who = (u32)chance(players);
            if (l.in[who]) {
                u32 g = l.group[who];
                if (fighting[g] && arena_rank(&l, who) < 2) { fighting[g] = 0; for (u32 i = 0; i < STATIONS; i++) if (l.group[i] == g) l.busy[i] = 0; }   /* (left in the fight: it is called off) */
                l.in[who] = l.busy[who] = 0; l.group[who] = NO_GROUP; l.beaten_by[who] = NO_GROUP; idle[who] = 0; last[who] = -1;
            } else { arena_to_back(&l, who, arena_join(&l, 2)); }
        }
        arena_rotate(&l, 2, NO_GROUP, fighting[0] || fighting[1]);
        ArenaLine again = l; arena_rotate(&again, 2, NO_GROUP, fighting[0] || fighting[1]);
        MUST(!memcmp(&again, &l, sizeof l));   /* (it comes to rest: nobody is moved for ever) */
        for (u32 i = 0; i < STATIONS; i++) {
            there += l.in[i];
            MUST(!l.in[i] || (l.group[i] < 2 && l.ticket[i] >= 0));
            for (u32 j = 0; j < i; j++) MUST(!l.in[i] || !l.in[j] || l.group[i] != l.group[j] || l.ticket[i] != l.ticket[j]);
            MUST(idle[i] <= 4 * players);   /* (nobody is left out for good) */
        }
        if (!changes) MUST(there == players);
        for (u32 g = 0; g < 2; g++) if (fighting[g]) MUST(l.busy[arena_nth(&l, g, 0)] && l.busy[arena_nth(&l, g, 1)]);   /* (the fighters stay) */
        if (!fighting[0] && !fighting[1]) MUST(there < 2 || arena_size(&l, 0) >= 2 || arena_size(&l, 1) >= 2);
        if (!fighting[0] && !fighting[1]) MUST(there < 4 || (arena_size(&l, 0) >= 2 && arena_size(&l, 1) >= 2));
    }
    printf("%%d %%d %%d %%d %%d\n", fights, both, together, repeats, worst);
    return 0;
}
/* "0:abc 1:de" and who lost -> the same after the rule; a capital is busy; hold: the other fight goes on */
static int one(const char *a, const char *b, const char *loser, int hold) {
    ArenaLine l; const char *in[2] = {a, b};
    memset(&l, 0, sizeof l); memset(l.beaten_by, 0xff, sizeof l.beaten_by); memset(l.group, 0xff, sizeof l.group);
    for (u32 g = 0; g < 2; g++) for (const char *p = in[g]; *p; p++) if (*p != '-') { u32 i = (u32)((*p | 32) - 'a'); arena_to_back(&l, i, g); l.busy[i] = !(*p & 32); }
    for (; *loser; loser++) arena_rotate(&l, 2, *loser == '-' ? NO_GROUP : (u32)(*loser - 'a'), hold);
    for (u32 g = 0; g < 2; g++) { for (u32 k = 0; k < arena_size(&l, g); k++) { u32 i = arena_nth(&l, g, k); putchar((l.busy[i] ? 'A' : 'a') + (int)i); } putchar(g ? '\n' : ' '); }
    return 0;
}
int main(int argc, char **argv) {
    if (!strcmp(argv[1], "play")) return play(atoi(argv[2]), atoi(argv[3]), atoi(argv[4]), (unsigned)atoi(argv[5]));
    if (!strcmp(argv[1], "one")) return one(argv[2], argv[3], argv[4], atoi(argv[5]));
    if (!strcmp(argv[1], "stale")) {   /* now, moved, pressed, state */
        printf("%%d\n", arena_start_is_stale((u64)atoi(argv[2]), (u64)atoi(argv[3]), (u64)atoi(argv[4]), (u32)atoi(argv[5])));
        return 0;
    }
    if (!strcmp(argv[1], "join")) { ArenaLine l; memset(&l, 0, sizeof l); for (u32 g = 0, i = 0; g < 2; g++) for (int k = atoi(argv[2 + g]); k--; ) arena_to_back(&l, i++, g); printf("%%u\n", arena_join(&l, 2)); return 0; }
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

    def test_who_goes_where_after_a_fight(self):   # (ring and line 0, 1; who lost; is the other fight still on) capitals: busy
        for given, after in (
            (("ab", "CD", "b", 1), "a CDb"),        # four: the loser waits at the other ring, and is not sent straight back
            (("a", "cdb", "d", 0), "ad cb"),        # ... whose loser takes the free place: opponents have changed
            (("ab", "cd", "bd", 1), "ad cb"),       # both end together
            (("abe", "CD", "b", 1), "ae CDb"),      # five: the shorter line
            (("ABe", "cd", "d", 1), "ABd ce"),      # nobody waits at the own ring: not the same fight again
            (("abe", "CDf", "b", 1), "ae CDfb"),    # as long: the other's
            (("abeg", "CDf", "a", 1), "beg CDfa"),
            (("abe", "CDfg", "b", 1), "aeb CDfg"),  # the own line is the shorter one
            (("abc", "-", "b", 0), "acb -"),        # three: one ring, one waiting
            (("ab", "-", "b", 0), "ab -"),          # two: again
            (("a", "CDe", "-", 0), "ae CD"),        # someone left: a waiting player comes over
            (("a", "CDE", "-", 0), "a CDE"),        # ... once done looking on
            (("a", "cd", "-", 0), "- cda"),         # nobody waits: the one left alone joins the line
            (("abcd", "-", "-", 0), "ab cd"),       # a fourth came: a second ring
        ):
            self.assertEqual(self.run_it("one", *given).split(), after.replace("-", "").split(), given)

    def test_nobody_is_lost_or_left_out(self):   # (random fights; the harness checks every turn)
        for players in range(2, 9):
            for changes in (0, 1):
                for seed in range(1, 26):
                    fights, both, together, repeats, worst = map(int, self.run_it("play", players, 1500, changes, seed).split())
                    self.assertGreater(fights, 100, (players, changes, seed))
                    if players >= 4 and not changes:
                        self.assertGreater(both, 100); self.assertGreater(together, 10)
                        self.assertLess(repeats, fights * 0.35, (players, seed))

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

    def test_a_newcomers_ring(self):
        for have, ring in (((0, 0), 0), ((1, 0), 0), ((2, 0), 0), ((2, 1), 1), ((1, 3), 0), ((2, 2), 0), ((3, 2), 1), ((0, 2), 1)):
            self.assertEqual(self.run_it("join", *have), str(ring), have)

    def test_only_the_host_gives_places(self):
        turn = between(SOURCE, "static void step_hook(Cpu *c) {", "\n}\n")
        self.assertIn("if (arena_is_host(s)) {", turn)
        self.assertEqual(SOURCE.count("arena_host_turn(c, s)"), 1)
        self.assertIn("now - ring_busy_at[0] < HOLD_MS || now - ring_busy_at[1] < HOLD_MS", SOURCE)   # (either fight still on: no rematch)
        line = between(SOURCE, "static void arena_line_read(u64 s, ArenaLine *l) {", "\n}\n")   # (nobody is moved out of a ring that gets ready)
        self.assertIn("now - ready_at[l->group[i]] < READY_MS", line)
        record = between(SOURCE, "static void record_hook(Cpu *c) {", "\n}\n")   # (a player's own record does not undo the host's word)
        self.assertIn("st8(at + 0x64, group); st32(at + 0x6c, ticket);", record)
        overlay = (ROOT / "runtime/gpu_overlay.c").read_text(encoding="utf-8")
        self.assertEqual(overlay.count("if (arena) arena_panel_draw("), 2)
        self.assertIn("return split && panel[", between(SOURCE, "int arena_panel_wanted(void) {", "\n"))   # (nothing with the switch off)

    def test_a_fights_messages(self):   # (places and records, 0xa3-0xbd, must go on reaching both groups)
        self.assertEqual(self.run_it(0, "types"), "be bf c0 c1 c2 c3 c4 cc")

    def test_off_unless_asked_for(self):
        install = between(SOURCE, "void arena_groups_install(void) {", "\n}\n")
        guard = install.index('if (done || !e || (strcmp(e, "1") && strcmp(e, "log"))) return;')
        self.assertLess(guard, install.index("arena_hook("))
        self.assertNotIn("HLE_WRAP(", SOURCE)   # (a wrap would be in the build with the switch off too)
        self.assertEqual(SOURCE.count("rt_hook_function("), 1)
        self.assertLess(install.index("if (split) {"), install.index("ARENA_START,"))   # (the log changes no start)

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
