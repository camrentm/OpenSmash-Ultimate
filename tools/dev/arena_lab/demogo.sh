#!/bin/bash
# demogo.sh <run>: waits for my last run to close its games, builds, stands four games, films
cd /c/OpenSmash/arena-groups-lab; r=$1
for i in $(seq 60); do tasklist | grep -qi ssbu.exe || break; sleep 2; done; tasklist | grep -qi ssbu.exe && { echo "a game still runs"; exit 1; }
ls /d/OpenSmash/menu-sounds-test/LAUNCHER-* /d/OpenSmash/two-queues-lobby/trial/runs/GAME-RUNNING 2>/dev/null && { echo "the other project is busy"; exit 1; }
if [ -z "$NOBUILD" ]; then (cd ../arena-groups && deps/venv/Scripts/python.exe tools/recomp.py all dump/exefs --out build --jobs 12 --game-dll 2>&1 | grep -iE "error|linked" | cut -c1-200); fi
python clipkeep.py $r ${N:-4} & 
CLIP=1 ZLMS=1100 EXTRA="SSBU_ARENA_UI=C:/OpenSmash/arena-groups/dump/arena_ui SSBU_CAPTURE_CLIP=0.0625 1:SSBU_HEADLESS_SIZE=1920x1080 4:SSBU_HEADLESS_SIZE=1920x1080 $MORE" bash go.sh $r ${N:-4} ${MAX:-3} ${SCRIPT:-demo.sh}
mkdir -p runs/$r; touch runs/$r/CLIPSTOP; wait
