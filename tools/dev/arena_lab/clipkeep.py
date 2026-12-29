"""clipkeep.py <run> <games>: turns clip_N.bmp of each game into runs/<run>/clip/<game>_<ms>.jpg as they come, until runs/<run>/CLIPSTOP"""
import sys,os,glob,time,cv2
from concurrent.futures import ThreadPoolExecutor
D=os.path.join(os.path.dirname(os.path.abspath(__file__)),'runs',sys.argv[1]); N=int(sys.argv[2])
while not os.path.isdir(f'{D}/cap{N}'): time.sleep(.5)
os.makedirs(D+'/clip',exist_ok=True)
def one(a):
    g,f=a
    try:
        t=os.path.getmtime(f); im=cv2.imread(f)
        if im is not None: cv2.imwrite(f'{D}/clip/{g}_{int(t*1000)}.jpg',im,[1,92])
        os.remove(f)
    except OSError: pass
with ThreadPoolExecutor(4) as x:
    last=0
    while not last:
        last=os.path.exists(D+'/CLIPSTOP')
        list(x.map(one,[(g,f) for g in range(1,N+1) for f in sorted(glob.glob(f'{D}/cap{g}/clip_*.bmp'))[:None if last else -1]])); time.sleep(.2)
