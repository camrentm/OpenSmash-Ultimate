#!/bin/bash
# fighters.sh <run> <game:column.row> ...: from the arena, each game to the fighter screen, its fighter, and back
cd /c/OpenSmash/arena-groups-lab; R=$1; shift
for s in "$@"; do ( g=${s%%:*}; f=${s#*:}; python hand.py $R $g 1790,985 A =4000; python pad.py $R $g SUP/300~600; sleep 1.2
 python css.py $R $g ${f%.*} ${f#*.} && { python pad.py $R $g PLUS~3000; sleep 1; } ) > t/fighters$(echo $s | cut -c1).txt 2>&1 & done; wait
for s in "$@"; do tail -1 t/fighters${s%%:*}.txt; done
