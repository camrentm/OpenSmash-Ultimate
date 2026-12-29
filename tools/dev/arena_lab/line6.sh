#!/bin/bash
# line.sh <run> <game> [no drop]: picks the game's own token up (hand at its start place) and drops it on the ring
cd /c/OpenSmash/arena-groups-lab
case $2 in 1) p="SRIGHT/350 SUP/330"; b="SLEFT/350 SDOWN/250";; 2) p="SRIGHT/450 SUP/240"; b="SLEFT/450 SDOWN/160";; 3) p="SRIGHT/560 SUP/330"; b="SLEFT/560 SDOWN/250";; 4) p="SRIGHT/660 SUP/240"; b="SLEFT/660 SDOWN/160";; 5) p="SRIGHT/395 SDOWN/270"; b="SLEFT/395 SUP/270";; 6) p="SRIGHT/490 SDOWN/170"; b="SLEFT/490 SUP/170";; 7) p="SRIGHT/600 SDOWN/270"; b="SLEFT/600 SUP/270";; 8) p="SRIGHT/700 SDOWN/170"; b="SLEFT/700 SUP/170";; esac
python pad.py $1 $2 $p A~1200 $b A~2500
