"""clipsheet.py <run> <game> <out.jpg> <mark> <from s> <to s> <step s> [cols]: the game's own pictures after a mark"""
import sys,glob,cv2,numpy as np
R,g,o,m=sys.argv[1:5]; a,b,s=map(float,sys.argv[5:8]); N=int(sys.argv[8]) if len(sys.argv)>8 else 4; D='C:/OpenSmash/arena-groups-lab/runs/'+R
M={l.split()[1]:int(l.split()[0]) for l in open(D+'/marks.txt')}[m]
P=sorted((int(f.split('_')[-1][:-4])-M,f) for f in glob.glob(f'{D}/clip/{g}_*.jpg')); Q=[p for p in P if a*1000<=p[0]<=b*1000]; print(len(Q),'pictures there;',len(P)); T=[]; t=a
while t<=b and P:
    p=min(P,key=lambda p:abs(p[0]-t*1000)); i=cv2.resize(cv2.imread(p[1]),(1920//N,1080//N),interpolation=cv2.INTER_AREA); cv2.putText(i,f'{p[0]/1000:.2f}',(6,18),0,.55,(0,255,255),2); T.append(i); t+=s
while len(T)%N: T.append(np.zeros_like(T[0]))
cv2.imwrite(o,np.vstack([np.hstack(T[k:k+N]) for k in range(0,len(T),N)]))
