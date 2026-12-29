"""film.py <run> <game> <out.mp4> <mark> <mark> [<mark> <mark> ...]: the game's own pictures between those marks, at 24 a second in real time"""
import sys,glob,os,cv2
R,g,out=sys.argv[1:4]; D='C:/OpenSmash/arena-groups-lab/runs/'+R
M={l.split()[1]:int(l.split()[0]) for l in open(D+'/marks.txt')}
P=sorted((int(f.split('_')[-1][:-4]),f) for f in glob.glob(f'{D}/clip/{g}_*.jpg')); w=cv2.VideoWriter(out,cv2.VideoWriter_fourcc(*'avc1'),24,(1280,720)); n=0
for a,b in zip(sys.argv[4::2],sys.argv[5::2]):
    q=[p for p in P if M[a]<=p[0]<=M[b]]; print(a,b,len(q),'pictures in',round((M[b]-M[a])/1000,1),'s'); i=0; t=M[a]; last=None
    while t<M[b] and q:
        while i+1<len(q) and q[i+1][0]<=t: i+=1
        if last!=i: im=cv2.resize(cv2.imread(q[i][1]),(1280,720),interpolation=cv2.INTER_AREA); last=i
        w.write(im); n+=1; t+=1000/24
w.release(); c=cv2.VideoCapture(out); print(n/24,'s; read back',int(c.get(7)),'frames',os.path.getsize(out)//1024,'KB')
