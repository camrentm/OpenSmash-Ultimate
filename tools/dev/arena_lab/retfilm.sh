#!/bin/bash
# retfilm.sh <run> <players> <most fights> <rounds>: quick fights (LOSE: who walks off), player 1's screen filmed from each fight's end for 22 s
cd /c/OpenSmash/arena-groups-lab; r=$1; n=$2; mx=$3; k=$4
[ -e runs/$r ] && { echo "$r is there already"; exit 1; }
ls /d/OpenSmash/menu-sounds-test/LAUNCHER-* /d/OpenSmash/two-queues-lobby/trial/runs/GAME-RUNNING 2>/dev/null && exit 1
mark(){ python -c "import time;print(int(time.time()*1000),'$1')" >> runs/$r/marks.txt; }
c(){ grep -ac "$1" runs/$r/game1.log; }
sed "s/SSBU_CAPTURE_CLIP=0.0625/SSBU_CAPTURE_CLIP=${STEP:-0.033}/" demogo.sh > demogo_fine.sh
NOBUILD=1 N=$n MAX=$mx SCRIPT=stay.sh bash demogo_fine.sh $r > t/$r.txt 2>&1 < /dev/null &
for i in $(seq 1200); do [ -e runs/$r/STANDS ] && break; grep -q "did not stand" t/$r.txt 2>/dev/null && break; sleep 1; done; [ -e runs/$r/STANDS ] || { tail -8 t/$r.txt | cut -c1-200; exit 1; }; sleep 10
( for q in $(seq $k); do w=$(c 'match on 1 -> 0'); until [ $(c 'match on 1 -> 0') -gt $w ]; do [ -e runs/$r/DONE ] && exit; sleep .2; done
  touch runs/$r/cap1/REC ${ALSO:+runs/$r/cap$ALSO/REC}; mark a$q; sleep ${FILMSECS:-40}; mark b$q; rm -f runs/$r/cap?/REC; done ) &
RINGS=$mx LOSE=${LOSE:-3,4} python ring_many.py $r $n $k > runs/$r/ring_many.txt 2>&1
sleep 3; touch runs/$r/DONE; wait; grep -v "not started" runs/$r/ring_many.txt | cut -c1-170; grep -c '\*\*\* stopped' runs/$r/game?.log; cat runs/$r/marks.txt; ls runs/$r/clip | wc -l
