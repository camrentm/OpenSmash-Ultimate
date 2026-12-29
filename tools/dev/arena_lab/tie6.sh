#!/bin/bash
# tie6.sh <run> <rounds>: once six stand: everybody waits for the time to run out, then fights the sudden death
cd /c/OpenSmash/arena-groups-lab; until [ -e runs/$1/STANDS ]; do sleep 2; done; sleep 5
TIE=${TIE:-178} RINGS=3 python ring_many.py $1 6 $2 > runs/$1/ring_many.txt 2>&1; cut -c1-130 runs/$1/ring_many.txt; grep -a "ring's results\|places not two" runs/$1/game?.log | sed 's/.*fight: //' | sort | uniq -c | cut -c1-150
