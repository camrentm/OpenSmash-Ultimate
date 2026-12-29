#!/bin/bash
# fight6.sh <run> <rounds> <game:column.row> ...: once six stand: their fighters, their chips into the slots, the rounds
cd /c/OpenSmash/arena-groups-lab; R=$1; N=$2; shift 2
until [ -e runs/$R/STANDS ]; do sleep 2; tasklist | grep -qi ssbu.exe || exit 1; done; sleep 6
for try in 1 2; do miss=(); [ $try = 1 ] && todo=("$@") || todo=("${again[@]}"); [ ${#todo[@]} = 0 ] && break; bash fighters.sh $R "${todo[@]}"; again=(); for s in "${todo[@]}"; do g=${s%%:*}; grep -q "to go" t/fighters$g.txt && ! grep -q "not reached\|no chip" t/fighters$g.txt || again+=($s); done; done
sleep 4; slots=(1.1 1.2 2.1 2.2 3.1 3.2)
for g in 1 2 3 4 5 6; do for t in 1 2 3; do python hand.py $R $g 1200,800 ${slots[$((g-1))]} A =1500 > /dev/null 2>&1; sleep 1; r=${slots[$((g-1))]%%.*}
 grep -a "panel: ring $r" runs/$R/game$g.log | tail -1 | grep -q "(own)" && break; done; done
grep -a "panel: ring" runs/$R/game1.log | tail -3
SPECIALS=1 RINGS=3 python ring_many.py $R 6 $N > runs/$R/ring_many.txt 2>&1; cut -c1-130 runs/$R/ring_many.txt
