"""finduse.py <lo> <hi> <imm hex>...: where the code between two addresses uses these movw immediates (addresses only)"""
import sys,subprocess,re
lo,hi=int(sys.argv[1],16),int(sys.argv[2],16); want=['#0x%x'%int(x,16) for x in sys.argv[3:]]
o=subprocess.run([sys.executable,'../arena-groups-lab/armdis.py',sys.argv[1],str((hi-lo)//4)],capture_output=True,text=True).stdout.splitlines()
for i,l in enumerate(o):
    if any(re.search(re.escape(w)+r'\b',l) for w in want): print(l[:70])
