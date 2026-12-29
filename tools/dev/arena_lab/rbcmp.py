# rbcmp.py <run>: like cmpmet.py for rollback fights: a game that rolled back wrote the frames it ran again as new ones.
# Each frame's state (without number and running sum) is matched in order; what one side has more must be such a stretch, <= 12 frames
import sys,re,glob
D='runs/'+sys.argv[1]
def fights(g):
    out=[];last=0
    for l in open(f'{D}/hash{g}.txt',encoding='utf-8',errors='replace'):
        m=re.match(r'F (\d+) e (\d) (.*?) H \w+',l)
        if not m: continue
        f=int(m[1])
        if f==1 and last!=1: out.append([])
        if f!=last: out[-1].append([])
        out[-1][-1].append((m[2],m[3])); last=f
    return out
over={g:[int(x) for x in re.findall(r'\] mastery: (?:the fight|the sudden death) over at logic frame (\d+)',open(f'{D}/game{g}.log','rb').read().decode('utf8','replace'))] for g in map(int,re.findall(r'hash(\d)',' '.join(glob.glob(D+'/hash?.txt'))))}
F={g:fights(g) for g in over}; at={g:0 for g in F}
for l in open(D+'/met.txt'):
    m=re.search(r'ring (\d) fight (\d+): (\d) v (\d)',l)
    if not m: continue
    a,b=int(m[3]),int(m[4])
    if at[a]>=len(F[a]) or at[b]>=len(F[b]): print(f'{a} v {b}: no record'); continue
    x,y=F[a][at[a]],F[b][at[b]]; at[a]+=1; at[b]+=1
    i=j=same=0; extra=[0,0]; where=None
    while i<len(x) and j<len(y):
        if x[i]==y[j]: i+=1;j+=1;same+=1;continue
        for d in range(1,90):   # the shortest way back together: skip p of a and q of b, then 4 alike
            hit=next(((p,d-p) for p in range(d+1) if x[i+p:i+p+4]==y[j+d-p:j+d-p+4] and len(x[i+p:i+p+4])==4),None)
            if hit: break
        else: where=(i,j); break
        i+=hit[0];j+=hit[1];extra[0]+=hit[0];extra[1]+=hit[1]
    end=max(over[a][:1] or [0])
    print(f'ring {m[1]}: {a} v {b}: {len(x)}/{len(y)} frames, {same} alike, run again {extra[0]}/{extra[1]}; '+('together to the last frame' if not where else f'apart from frame {where[0]+1}/{where[1]+1} on'))
for g in over: print('game',g,'fights over at',over[g])
