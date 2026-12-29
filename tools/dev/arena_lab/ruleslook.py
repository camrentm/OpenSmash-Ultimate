"""ruleslook.py <run-games>: the rules' bytes of each station's block, in MY games: where 2:30 (150 s, or 2 and 30) stands"""
import sys,struct,mem
G=int(sys.argv[1])
for g in range(1,G+1):
    m=mem.Mem(g); a=m.q(0x71052c4c58); s=m.q(m.q(a+8)+0x88)
    for st in range(G):
        r=m.rd(s+0xa798+0x1350*st+0xf00,0x450)
        hits=[(hex(0xf00+i),n) for i in range(0,0x44e) for n,p in(('u32 150',struct.pack('<I',150)),('u16 150',struct.pack('<H',150)),('u32 9000',struct.pack('<I',9000))) if r[i:i+len(p)]==p]
        if g==1 or st==g-1: print(g,st,r[:48].hex(' '),hits)
