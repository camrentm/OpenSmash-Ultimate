"""hand.py <run> <game> <step>...: x,y (on the 1920x1080 screen; or 'ring.slot') moves my test player's hand there; a word is a button; =ms waits"""
import sys,time,subprocess,mem
R,g=sys.argv[1],int(sys.argv[2]); m=mem.Mem(g); import re; A=int(re.findall(rb'hand: place at ([0-9a-f]+)',open(f'runs/{R}/game{g}.log','rb').read())[-1],16); RINGS=int(__import__("os").environ.get("RINGS","3"))
def pad(s): subprocess.run(['python','pad.py',R,str(g),s],capture_output=True)
def slot(t):   # (as arena_slot_place, on the painted rings)
    r,n=map(int,t.split('.')); r-=1; n-=1; out=201.5 if RINGS==2 else 212.5 if r>>1 else 192.5
    return 885+(0 if RINGS==3 and r==2 else out if r&1 else -out)+(78 if n else -78),430 if RINGS==2 else 532 if r>>1 else 342
for s in sys.argv[3:]:
    if s[0]=='=': time.sleep(int(s[1:])/1000); continue
    if s[0].isalpha(): pad(s+'~120'); time.sleep(.35); continue
    x,y=map(float,s.split(',')) if ',' in s else slot(s); tx,ty=x-960,540-y
    for k in range(12):
        p,q=m.f(A); dx,dy=tx-p,ty-q
        if abs(dx)<16 and abs(dy)<16: break
        d,w=(dx,'RIGHT' if dx>0 else 'LEFT') if abs(dx)>=abs(dy) else (dy,'UP' if dy>0 else 'DOWN')
        ms=int(max(35,abs(d)/1.25+20)); pad(f'S{w}/{ms}~20'); time.sleep(ms/1000+.16)
    p,q=m.f(A); print(s,'->',round(p+960),round(540-q),'after',k)
