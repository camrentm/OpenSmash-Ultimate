"""ring_many.py <run> <games> <rounds per ring> [kill@<s>] (env RINGS, FIRST): plays an arena whose rings change. Reads who stands where from the host's log
(its own ring table and tickets), lets the two of each ring that are free and in the arena start, fights, and writes met.txt.
kill@<s>: closes one game that fights in the ring without the host, <s> seconds into the second fight there."""
import sys, os, time, threading, subprocess, re
H=os.path.dirname(os.path.abspath(__file__)); run=sys.argv[1]; G=int(sys.argv[2]); N=int(sys.argv[3]); plan=sys.argv[4] if len(sys.argv)>4 else ''
D=os.path.join(H,'runs',run); lock=threading.Lock(); dead=set(); K=int(os.environ.get('RINGS','2')); elsewhere=lambda r:[g for q,b in busy.items() if q!=r and b for g in b]; kill_at=float(plan.split('@')[1]) if plan and plan[0]=='k' else None; pause_at=[float(x) for x in plan.split('@')[1].split(',')] if plan and plan[0]=='p' else None   # pause@<s>,<seconds>
met=open(os.path.join(D,'met.txt'),'a')
def say(*a):
    with lock:
        t=time.strftime('%T ')+' '.join(map(str,a)); print(t,flush=True); met.write(t+'\n'); met.flush()
def pad(gs,*steps): subprocess.run([sys.executable,os.path.join(H,'pad.py'),run,''.join(map(str,gs)),*steps])
def log(g):
    with open(os.path.join(D,f'game{g}.log'),'rb') as f: return f.read()
ST=re.compile(rb'\[arena\] station (\d+): (?:group (\d+|none), ticket (-?\d+)|state \d+ -> (\d+)|(gone))')
RG=re.compile(rb'\[arena\] ring of station (\d+): -?\d+ -> (-?\d+)')
def look():   # station -> [group, ticket, state] as the host has them
    d={}; t=log(1)
    for m in ST.finditer(t):
        r=d.setdefault(int(m[1]),[None,-1,0])
        if m[5]: r[:]=[None,-1,0]
        elif m[4]: r[2]=int(m[4])
        else: r[0]=None if m[2]==b'none' else int(m[2]); r[1]=int(m[3])
    return d
def rings():
    d=look(); return [[i+1 for i in sorted((i for i in d if d[i][0]==g and d[i][2] and d[i][1]<100 and i+1 not in dead),key=lambda i:d[i][1])] for g in range(K)],d
def groups():   # (with those who look on)
    d=look(); return [[i+1 for i in sorted((i for i in d if d[i][0]==g and d[i][2] and i+1 not in dead),key=lambda i:d[i][1])] for g in range(K)],d
def began(g): return log(g).count(b'first battle frame')
def ended(g): return log(g).count(b'match on 1 -> 0')
def crashed(): return [g for g in range(1,G+1) if g not in dead and b'*** stopped' in log(g)]
READY=b'screen message 0x190 of station'; CALLED=b'(4 bytes, 0): step'
MOVES=[['SRIGHT/400~200','A~400','B~500','SUP/80~400','A~400'],['SLEFT/500~200','A~300','A~300','Y~500','B~500'],['SRIGHT/250~100','X~300','A~500','SDOWN/200~200','A~400'],['B~600','SLEFT/300~100','X~200','B~500','A~400']]
if os.environ.get('SPECIALS'):   # (both of B's sides, grabs and shields too: partners, Pikmin, blocks, copies, Pokemon)
    MOVES=[['SRIGHT/500~100','SDOWN+B/80~900','B~700','A~300'],['SLEFT/500~100','B/400~900','SUP+B/80~900'],['SRIGHT/300~100','SDOWN+B/300~900','ZR/80~400','SRIGHT/100~300'],['SLEFT/300~100','SUP/80~200','SDOWN+A/80~500','SDOWN+B/80~900'],
           ['SRIGHT+B/80~900','A~300','A~300'],['SLEFT+B/80~900','ZR/80~300','SUP/100~300'],['SRIGHT/250~100','B/900~600','Y~400'],['SLEFT/250~100','SDOWN+B/80~700','B~500']]
busy={k:None for k in range(K)}; LOSE=[int(x) for x in os.environ.get('LOSE','').split(',') if x]
def shots(tag):   # the finished windows, panel and all
    import shutil; os.makedirs(os.path.join(D,'shots'),exist_ok=True)
    for g in range(1,G+1):
        try: shutil.copy(os.path.join(D,f'big{g}.jpg'),os.path.join(D,'shots',f'{tag}-game{g}.jpg'))
        except OSError: pass
def kill(g):
    out=subprocess.run(['powershell','-NoProfile','-Command',"Get-CimInstance Win32_Process -Filter \"name='ssbu.exe'\" | %{ \"$($_.ProcessId) $($_.ExecutablePath) $($_.CreationDate.ToString('o'))\" }"],capture_output=True,text=True).stdout.split('\n')
    mine=sorted((l.split(' ')[-1].strip(),l.split(' ')[0]) for l in out if 'arena-groups\\build\\ssbu.exe' in l)
    if len(mine)!=G-len(dead): say('kill: not my number of games, left alone',mine); return
    dead.add(g); subprocess.run(['taskkill','/F','/PID',mine[g-1][1]],capture_output=True); say(f'KILLED game {g}; fighting: {busy}')
paused=[]
def pause(g,secs):
    """holds game g still for secs seconds (as a PC or link that hangs), then lets it go on"""
    import ctypes
    out=subprocess.run(['powershell','-NoProfile','-Command',"Get-CimInstance Win32_Process -Filter \"name='ssbu.exe'\" | %{ \"$($_.ProcessId) $($_.ExecutablePath) $($_.CreationDate.ToString('o'))\" }"],capture_output=True,text=True).stdout.splitlines()
    mine=sorted((l.split(' ')[-1].strip(),l.split(' ')[0]) for l in out if 'arena-groups\\build\\ssbu.exe' in l)
    if len(mine)!=G: say('pause: not my number of games, left alone',mine); return
    paused.append(g); k=ctypes.windll.kernel32; k.OpenProcess.restype=ctypes.c_void_p; h=ctypes.c_void_p(k.OpenProcess(0x0800,False,int(mine[g-1][1])))
    ctypes.windll.ntdll.NtSuspendProcess(h)
    try: say(f'PAUSED game {g} for {secs} s; fighting: {busy}'); time.sleep(secs)
    finally: ctypes.windll.ntdll.NtResumeProcess(h); say(f'game {g} goes on')
def ring(r):
    done=0; tries=0; t0=time.time(); free_since=None
    if r!=int(os.environ.get('FIRST','0')): time.sleep(6+6*r)
    while done<N and not crashed():
        if time.time()-t0>240: say(f'ring {r}: NOTHING STARTED for 4 minutes; {rings()}'); return
        R,d=rings(); p=R[r][:2]
        ok=len(p)==2 and all(d[g-1][2] in (6,7) for g in p) and not any(g in elsewhere(r) for g in p)
        if not ok: free_since=None; time.sleep(1); continue
        if free_since is None or free_since[1]!=p: free_since=(time.time(),p)
        if time.time()-free_since[0]<(30 if done else 3): time.sleep(1); continue   # (the results run out by themselves, and the rule has had its say)
        was={g:(began(g),ended(g)) for g in range(1,G+1) if g not in dead}
        before=[log(g).count(READY) for g in p]
        pad(p,'PLUS~2500'); tries+=1; time.sleep(3); now=[log(g) for g in p]
        if all(n.count(READY)>b and n.rfind(READY)>n.rfind(CALLED) for n,b in zip(now,before)): pad(p,'A~1500')
        else: time.sleep(4)
        go=False
        for _ in range(18):
            time.sleep(1)
            if all(began(g)>was[g][0] for g in p): go=True; break
        if not go: say(f'ring {r}: {p} not started (try {tries})'); continue
        busy[r]=p; done+=1; t0=time.time(); R,d=groups(); on=[g for g in range(1,G+1) if g not in dead and g not in p and began(g)>was[g][0] and g not in elsewhere(r)]
        say(f'ring {r} fight {done}: {p[0]} v {p[1]} (try {tries}), other rings: {[busy[q] for q in range(K) if q!=r and busy[q]] or "no fight"}; lines {R}; looking on {on}'); tries=0; i=0; shot=0
        while time.time()-t0<420 and not crashed() and not all(ended(g)>was[g][1] for g in p if g not in dead):
            for k,g in enumerate(p):
                if g not in dead and ended(g)==was[g][1]:
                    if os.environ.get('TIE') and time.time()-t0<float(os.environ['TIE']): time.sleep(1); continue   # (nobody hits anybody before time runs out: a sudden death every time)
                    if g in LOSE and time.time()-t0>14: pad([g],'SLEFT/3000~200')   # (walks off: loses on purpose)
                    elif any(q in LOSE for q in p) and g not in LOSE: pad([g],'B~900','A~600')   # (and the other one stays about where it is)
                    else: pad([g],*MOVES[(g*3+i)%len(MOVES)])
            i+=1
            if time.time()-t0>12 and not shot: shot=1; shots(f'ring{r}-fight{done}-on')
            if kill_at and (on if os.environ.get('KILLWATCH') else r!=0 and done==2) and time.time()-t0>kill_at and not dead: kill((([g for g in on if g!=1] or [g for g in p if g!=1]) if os.environ.get('KILLWATCH') else [g for g in p if g!=1])[0])
            if pause_at and r!=0 and done==2 and time.time()-t0>pause_at[0] and not paused: pause([g for g in p if g!=1][0],pause_at[1])
            time.sleep(3.3)
        busy[r]=None
        if crashed(): break
        say(f'ring {r} fight {done}: over after {time.time()-t0:.0f} s'); t0=time.time(); free_since=None; time.sleep(24); shots(f'ring{r}-fight{done}-after')
ts=[threading.Thread(target=ring,args=(r,)) for r in range(K)]
for t in ts: t.start()
for t in ts: t.join()
time.sleep(25); say('crashed',crashed(),'; at the end',rings()[0])
