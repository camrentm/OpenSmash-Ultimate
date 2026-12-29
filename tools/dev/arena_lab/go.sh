#!/bin/bash
# go.sh <run> <games> <max> <script and what follows the run's name>: a stand, then the script
cd /c/OpenSmash/arena-groups-lab; r=$1; n=$2; k=$3; shift 3; f=$1; shift
if tasklist | grep -qi ssbu.exe; then echo "a game runs: not started"; exit 1; fi
STANDONLY=1 bash fullN.sh $r $n $k 1 > $r.out 2>&1; [ -e runs/$r/STOOD ] || { echo "did not stand"; tail $r.out; [ -d runs/$r ] && touch runs/$r/STOP; exit 1; }
bash $f $r "$@" > $r-s.out 2>&1; tail -60 $r-s.out | cut -c1-230
