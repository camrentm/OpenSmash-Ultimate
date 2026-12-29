#!/bin/bash
# final.sh: once RT6 is over: build and every test file, side by side
bash /c/OpenSmash/arena-groups-lab/art_next.sh
cd /c/OpenSmash/arena-groups
ls tests/test_rb_*.py tests/test_quit_notice.py tests/test_mastery_*.py | xargs -P 8 -I{} sh -c 'n=$(basename {} .py); deps/venv/Scripts/python.exe -m unittest tests.$n > ../arena-groups-lab/t/$n.txt 2>&1; echo "$n: $(tail -1 ../arena-groups-lab/t/$n.txt)"'
