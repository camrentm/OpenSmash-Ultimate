# cmpmet.py <run>: each fight of met.txt, its two (and its onlookers') hash logs compared frame by frame, without H (a running sum)
import sys,re,glob,os
D='runs/'+sys.argv[1]
def fights(g):
    L=[(int(m[1]),l) for l in open(f'{D}/hash{g}.txt',errors='replace').read().split('\n')[:-1] if (m:=re.match(r'F (\d+) ',l))]
    out=[]; prev=10**9
    for i,(f,l) in enumerate(L):   # (a helper that comes in a fight counts its own frames: a new fight is only where the count stays low)
        if f<prev-5 and (not out or all(n<prev-5 for n,_ in L[i:i+12])): out.append([]); prev=f
        elif f>prev or f>=prev-5: prev=f
        out[-1].append(re.sub(r' H \w+','',l))
    return out
games=sorted(int(re.search(r'hash(\d)',f)[1]) for f in glob.glob(D+'/hash?.txt')); F={g:fights(g) for g in games}; at={g:0 for g in games}
pose=lambda l:' st 107 ' in l
for l in open(D+'/met.txt'):
    m=re.search(r'ring (\d) fight (\d+): (\d) v (\d).*lines (\[\[.*\]\]); looking on \[(.*)\]',l)
    if not m: continue
    who=[int(m[3]),int(m[4])]+[int(x) for x in m[6].split(',') if x.strip() and int(x) in eval(m[5])[int(m[1])]]; logs=[]
    for g in who: logs.append(F[g][at[g]] if at[g]<len(F[g]) else []); at[g]+=1
    a=logs[0]; said=[]
    for g,b in zip(who[1:],logs[1:]):
        n=min(len(a),len(b))-1
        end=1+max((i for i in range(n) if not (pose(a[i]) and pose(b[i]))),default=-1); d=next((i for i in range(n) if a[i]!=b[i]),None)
        said.append(f'game {g}: {len(a)}/{len(b)} lines, fight {end}: '+('all same' if d is None else f'first {d} same, then '+('DIFFERENT IN THE FIGHT' if d<end else 'different after its end')))
    print(f'ring {m[1]} fight {m[2]}: {m[3]} v {m[4]}: '+'; '.join(said))
for g in games:
    t=open(f'{D}/game{g}.log','rb').read().decode('utf-8','replace')
    print(f'game {g}: fights {t.count("first battle frame")}, logged {len(F[g])}, stopped {t.count("*** stopped")}, no-frame {t.count("no frame presented")}, desync {len(re.findall("(?i)desync",t))}, panel lines {t.count("[arena] panel: ")}')
