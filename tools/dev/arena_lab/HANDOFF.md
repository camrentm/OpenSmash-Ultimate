# Arenas with several rings: handoff (31 December 2026)

Branch `claude/arena-groups-trial`. One Battle Arena with up to four rings (on the screen: sections of one big ring), a 1-on-1 in each at the same time, all on
rollback. It is a trial. It is in unless `SSBU_ARENA_GROUPS=0`: the rule is on the Create Arena screen, and an arena with "Max fights at
once" 1 is the game's own. `SSBU_ARENA_GROUPS=1` to `4` sets the rule beforehand and adds log lines;
with a `k` (`3k`) the rotation is King of the hill. `docs/MULTIPLAYER.md` says how it plays.

## What works (tried on one PC, over 127.0.0.1)

- The rule "Max fights at once" on the Create Arena screen (ZL), 1 to 4.
- The rule "Rotation" below it (L): Normal (new opponents every round) or King of the hill (a ladder, section 1 on top). Both go by
  rounds: + when ready, all sections start together, the next round begins when the last fight is over.
- Between two rounds a scene shows who won and why everybody moves (`runtime/gpu_arena_scene.h` the plan, `gpu_arena_times.h` its
  lengths, `hle_arena_groups.c` plays it). Filmed with eight games on one PC: King of the hill with three sections, Normal with four.
- Everybody keeps the game's own chip and sets it in a ring's slot; new opponents once everybody is back.
- Win counts on the chips, a flame with the number from three wins in a row.
- The chips glide to their new places, counted in the game's frames, with a soft start and stop (8 frames into the own slot, 14
  for a short way, 20 for a long one); after fights ring by ring. Empty slots stay drawn, the wins fade out and in. The return
  shows everybody, and no ring says "Not started". There is no list of rings on ZL any more: the hand moves the own chip. The
  list is only what a PC without the slots' font gets (`arena_board_ready`).
- Six games in three rings with Ice Climbers, Olimar, Steve, Pokemon Trainer, Kirby and Rosalina: 9 fights without lag, all
  in sync, all results and win counts right. 6 fights with 120 ms, 1 % loss and 5 ms jitter: all in sync, 5 with the right
  result, 1 stuck (below). About 37 more sudden deaths with that lag: none stuck, none out of sync.

## Open

0. **Five fixes to that scene have not been seen in the game** (the commit "five things seen on the film"). They build and their
   tests pass. To look at, in both rotations: chips that cross keep clear of each other and of the names; no "+ Smash!" but "Waiting
   for the other fights" while a fight of the round still runs; the clock begins at 30 as the scene ends; who waits in line is there
   at once for somebody back from a fight (found by reading the game's code only); the hand fades out for the scene and comes back.
1. **A sudden death can get stuck** (once in some 40, with lag). Both of the arena host's messages 0xc0 never reached the
   ring's other game; both stand for 30 s and the fight has no result. Why they get lost is not known. The code
   says the word again after a second (`waits_again`, `wait_repeat` in `runtime/hle_arena_groups.c`). It builds and the
   source tests pass, and normal fights have been played with it since, but **none with a lost message: the fix is unproven**. To try it: `SSBU_ARENA_TEST_LOSE_THERE=1` on two games of
   the stand loses the first messages on purpose; every sudden death must still go on. Then play the six fighters again
   with lag.
2. A ready ring that did not start, seen in two old runs only, cause not known. The log says what holds a start back.
3. One single black picture on a return, cause not known.
4. `tests/test_rb_shadow_drop.py` can fail on a busy PC: its second thread may not have started within 3 ms and then counts
   no writes. Rollback is not at fault. Waiting for the first write would cure it; the test is unchanged.
5. Spectating is for later (`SSBU_ARENA_WATCH=1`).
6. Never tried: the real internet, two PCs, Linux, a Mac, a renderer other than Direct3D 11.

## Build and tests

    python tools/recomp.py all dump/exefs --out build --jobs 12 --game-dll
    python -m unittest tests.test_arena_groups

`art_next.sh` builds and runs 13 test files; `final.sh` adds the rollback ones.

## What another PC needs

- Its own game files (13.0.5) in `dump/`, as for any build. Nothing of the game is on this branch.
- The pictures and fonts of the slots in `dump/arena_ui`, made there from the PC's own game files with `unpack.py` (it needs `bntx.py`, beside it).
- Python with Pillow and numpy; Git Bash for the `.sh` files.
- For the stand: `pad/livepad.c` built as `build/xinput1_4.dll` (a test pad; take it out again before playing), and a save.

## The stand: several games on one PC

The scripts were written for `C:/OpenSmash/arena-groups` (this repository) with this folder's files in
`C:/OpenSmash/arena-groups-lab` beside it. **Change these paths first**, and in `run.py` also `SAVE` (a save to copy from)
and the marker files of another project it waits for. They start a private lobby on 127.0.0.1 only.

    NOBUILD=1 N=6 MAX=3 SCRIPT=stay.sh MORE="SSBU_NET_SIM=120,1,5" bash demogo.sh <run>    # six games in an arena, ~6 minutes
    bash fight6.sh <run> <rounds> <game:column.row> ...   # picks fighters, then fights with specials
    TIE=178 bash tie6.sh <run> <rounds>                   # every fight ends in a sudden death
    python shortfights.py 6 45                            # fights of 45 s (then TIE=72)
    python rbcmp.py <run>                                 # were the pairs in sync?
    touch runs/<run>/DONE                                 # closes the games

Fighter places: Kirby 6.0, Ice Climbers 4.1, Pokemon Trainer 1.3, Olimar 6.3, Rosalina 2.4, Steve 6.6. `css.py` finds the
hand by a small picture `t/chip.png` (the "P1" chip), which has to be cut from a screenshot of the PC's own game.
A laptop that goes to sleep during a run disconnects everybody.

## What stays on the laptop

Films, pictures, logs, saves, the unpacked fonts and portraits, builds and game files.
