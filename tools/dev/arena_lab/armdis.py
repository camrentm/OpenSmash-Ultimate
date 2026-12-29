"""dis.py w <from> <to> <off,off>: stores to [xN, #off] in that stretch; dis.py <at> <count>: the code there (addresses from main's start)"""
import capstone,sys
d=open('C:/OpenSmash/arena-groups/build/image-21450C647B8C5940.img','rb').read(); md=capstone.Cs(capstone.CS_ARCH_ARM64,capstone.CS_MODE_ARM); md.skipdata=True
if sys.argv[1]=='w':
    a,b=int(sys.argv[2],16),int(sys.argv[3],16); o=[f'#{x}]' for x in sys.argv[4].split(',')]
    for i in md.disasm(d[a:b],a):
        if i.mnemonic.startswith('st') and any(x in i.op_str for x in o) and '[sp' not in i.op_str: print(hex(i.address),i.mnemonic,i.op_str)
elif sys.argv[1]=='c':
    a,b,t=(int(x,16) for x in sys.argv[2:5])
    for i in md.disasm(d[a:b],a):
        if i.mnemonic in('bl','b') and i.op_str==f'#{hex(t)}': print(hex(i.address),i.mnemonic,i.op_str)
else:
    a=int(sys.argv[1],16)
    for i in md.disasm(d[a:a+4*int(sys.argv[2])],a): print(hex(i.address),i.mnemonic,i.op_str)
