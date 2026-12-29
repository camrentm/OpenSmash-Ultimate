#!/bin/bash
# stay.sh <run>: my hands: nothing more until runs/<run>/DONE is there
cd /c/OpenSmash/arena-groups-lab; echo "$1 stands at $(date +%T)"; touch runs/$1/STANDS
until [ -e runs/$1/DONE ]; do sleep 1; done; touch runs/$1/CLIPSTOP runs/$1/STOP; sleep 8
