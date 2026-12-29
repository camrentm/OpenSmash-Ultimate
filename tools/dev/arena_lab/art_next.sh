#!/bin/bash
# art_next.sh: after D10: close its games, new pictures in, build, the 13 test files side by side
cd /c/OpenSmash/arena-groups-lab
for i in $(seq 60); do tasklist | grep -qi ssbu.exe || break; sleep 1; done; tasklist | grep -i ssbu.exe && { echo "a game still runs"; exit 1; }
ls /d/OpenSmash/menu-sounds-test/LAUNCHER-* /d/OpenSmash/two-queues-lobby/trial/runs/GAME-RUNNING 2>/dev/null && { echo "the other project is busy"; exit 1; }
cd ../arena-groups
deps/venv/Scripts/python.exe tools/recomp.py all dump/exefs --out build --jobs 12 --game-dll 2>&1 | grep -iE "error|linked" | cut -c1-300
for t in arena_groups arena_replay hook_list hookable lobby_menu copied_hooks frame_hooks inline_hook_table match_end_game_netcode nex_arena_id rollback_netcode net_ping runtime_compile_check; do
 ( deps/venv/Scripts/python.exe -m unittest tests.test_$t > ../arena-groups-lab/t/test_$t.txt 2>&1; echo "$t: $(tail -1 ../arena-groups-lab/t/test_$t.txt)" ) & done; wait
