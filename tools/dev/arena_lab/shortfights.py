"""shortfights.py <games> <seconds>: the arena's time rule, in every copy in every one of MY games"""
import sys,struct,mem
G,T=int(sys.argv[1]),int(sys.argv[2]); n=0
for g in range(1,G+1):
    m=mem.Mem(g,True); a=m.q(0x71052c4c58); s=m.q(m.q(a+8)+0x88)
    for st in range(16):
        p=s+0xa798+0x1350*st+0xf08
        if struct.unpack('<H',m.rd(p,2))[0]==(int(sys.argv[3]) if len(sys.argv)>3 else 150): m.wr(p,struct.pack('<H',T)); n+=1
print(n,'copies set to',T)
