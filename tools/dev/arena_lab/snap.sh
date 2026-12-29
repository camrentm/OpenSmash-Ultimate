#!/bin/bash
# snap.sh <run> <game> <out.jpg>: a full picture of that game's window now
cd /c/OpenSmash/arena-groups-lab; n=$(ls runs/$1/clip/$2_* 2>/dev/null | wc -l); touch runs/$1/cap$2/REC; for i in $(seq 20); do sleep .4; [ $(ls runs/$1/clip/$2_* 2>/dev/null | wc -l) -gt $((n+3)) ] && break; done; rm -f runs/$1/cap$2/REC; sleep .3; cp $(ls runs/$1/clip/$2_* | tail -1) $3
