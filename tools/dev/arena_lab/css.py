"""css.py <run> <game> <column> <row>: on the arena's fighter screen: the P1 chip, looked for in the picture, to that fighter; A, and Plus with OK=1"""
import sys,subprocess,cv2,numpy as np,time
R,g,c,r=sys.argv[1],sys.argv[2],int(sys.argv[3]),int(sys.argv[4]); tx,ty=168+144*c,125+82*r
T=cv2.imread('t/chip.png'); ms=lambda d: max(35,round(d/.587 if d<180 else d/1.08+135))
def pad(*s): subprocess.run([sys.executable,'pad.py',R,g,*s])
def snap(f):
    import glob,os,shutil
    q=f'runs/{R}/clip/{g}_*'; n=len(glob.glob(q)); rec=f'runs/{R}/cap{g}/REC'; open(rec,'w').close(); t0=time.time()
    while len(glob.glob(q))<n+4 and time.time()-t0<8: time.sleep(.2)
    os.path.exists(rec) and os.remove(rec); time.sleep(.25); shutil.copy(max(glob.glob(q),key=lambda p:int(p.split('_')[-1][:-4])),f)
def see():
    f=f't/css{g}.jpg'; snap(f); im=cv2.resize(cv2.imread(f),(960,540)); m=cv2.matchTemplate(im,T,cv2.TM_CCOEFF_NORMED); _,v,_,p=cv2.minMaxLoc(m)
    return v,2*(p[0]+16),2*(p[1]+15.5)
for k in range(9):
    v,x,y=see(); dx,dy=tx-x,ty-y; print(g,f'{v:.2f} chip at {x:.0f},{y:.0f}, to go {dx:.0f},{dy:.0f}',flush=True)
    if v<.6: print('no chip seen'); sys.exit(1)
    if abs(dx)<45 and abs(dy)<26: break
    s=[]
    if abs(dy)>=26: s.append(f"{'SDOWN' if dy>0 else 'SUP'}/{ms(abs(dy))}~250")
    if abs(dx)>=45: s.append(f"{'SRIGHT' if dx>0 else 'SLEFT'}/{ms(abs(dx))}~250")
    pad(*s); time.sleep(sum(int(q.split('/')[1].split('~')[0])+250 for q in s)/1000+.2)
else: print('not reached'); sys.exit(1)
pad('A~1500'); time.sleep(2.2); snap(f't/css{g}.jpg')
