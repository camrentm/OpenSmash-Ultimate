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
int main(int argc, char **argv) {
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
