"""mem.py: reads and (for a trial) writes the memory of MY test games only (arena-groups\\build\\ssbu.exe), by game number"""
import ctypes,ctypes.wintypes as W,struct,subprocess
k=ctypes.WinDLL('kernel32',use_last_error=True)
k.OpenProcess.restype=W.HANDLE; k.OpenProcess.argtypes=[W.DWORD,W.BOOL,W.DWORD]
for f in (k.ReadProcessMemory,k.WriteProcessMemory): f.argtypes=[W.HANDLE,ctypes.c_void_p,ctypes.c_void_p,ctypes.c_size_t,ctypes.c_void_p]
def pids():
    o=subprocess.run(['powershell','-NoProfile','-Command',"Get-CimInstance Win32_Process -Filter \"name='ssbu.exe'\" | sort CreationDate | %{ \"$($_.ProcessId) $($_.ExecutablePath)\" }"],capture_output=True,text=True).stdout.split('\n')
    return [int(l.split(' ')[0]) for l in o if 'arena-groups\\build\\ssbu.exe' in l]
class Mem:
    def __init__(s,game,write=False,p=None): s.h=k.OpenProcess(0x410|(0x28 if write else 0),False,(p or pids())[game-1]); assert s.h
    def rd(s,a,n):
        b=ctypes.create_string_buffer(n)
        if not k.ReadProcessMemory(s.h,a&0xffffffffffff,b,n,None): raise OSError(hex(a))
        return b.raw
    def q(s,a): return struct.unpack('<Q',s.rd(a,8))[0]
    def f(s,a,n=2): return struct.unpack(f'<{n}f',s.rd(a,4*n))
    def wr(s,a,b):
        assert k.WriteProcessMemory(s.h,a&0xffffffffffff,b,len(b),None)
class MBI(ctypes.Structure): _fields_=[('b',ctypes.c_uint64),('ab',ctypes.c_uint64),('ap',W.DWORD),('pi',W.DWORD),('sz',ctypes.c_uint64),('st',W.DWORD),('pr',W.DWORD),('ty',W.DWORD),('z',W.DWORD)]
k.VirtualQueryEx.argtypes=[W.HANDLE,ctypes.c_void_p,ctypes.c_void_p,ctypes.c_size_t]
def find_view(m,vals):   # {station: fighter value}
    (s0,v0),*rest=vals.items(); pat=struct.pack('<Q',v0); a=0; I=MBI(); out=[]
    while k.VirtualQueryEx(m.h,a,ctypes.byref(I),ctypes.sizeof(I)):
        if I.st==0x1000 and I.pr in(4,0x40) and I.sz<1<<33:
            for o in range(0,I.sz,1<<26):
                try: d=m.rd(I.b+o,min((1<<26)+0x2000,I.sz-o))
                except OSError: continue
                i=d.find(pat)
                while i>=0:
                    if all(d[i+(s-s0)*0x1e8:i+(s-s0)*0x1e8+8]==struct.pack('<Q',v) for s,v in rest): out.append(I.b+o+i-0x968-s0*0x1e8)
                    i=d.find(pat,i+1)
        a=I.b+I.sz
        if a>=1<<47: break
    return sorted(set(out))
