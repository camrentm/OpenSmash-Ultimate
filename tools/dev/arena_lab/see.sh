#!/bin/bash
# see.sh <run> <games> <seconds> [steps]: presses, waits, and puts the newest pictures side by side in look.png
cd /c/OpenSmash/arena-groups-lab; r=$1; g=$2; s=$3; shift 3
[ $# -gt 0 ] && python pad.py $r $g "$@"; sleep $s
python - $r <<'P'
import sys,glob
from PIL import Image
f=sorted(glob.glob(f'runs/{sys.argv[1]}/now?.png')); ims=[Image.open(x) for x in f]
w=2 if len(ims)>1 else 1; o=Image.new('RGB',(640*w,360*((len(ims)+w-1)//w)))
for i,m in enumerate(ims): o.paste(m,(640*(i%w),360*(i//w)))
o.save(f'runs/{sys.argv[1]}/look.png')
P
