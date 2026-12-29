# idle.py [need] : waits (up to 9 minutes) until nobody has touched the PC for <need> seconds; says how long it has been
import ctypes, sys, time
class L(ctypes.Structure): _fields_ = [('n', ctypes.c_uint), ('t', ctypes.c_uint)]
def idle():
    l = L(8, 0); ctypes.windll.user32.GetLastInputInfo(ctypes.byref(l)); return ((ctypes.windll.kernel32.GetTickCount() - l.t) & 0xffffffff) / 1000
need = float(sys.argv[1]) if len(sys.argv) > 1 else 180
end = time.time() + 540
while idle() < need and time.time() < end: time.sleep(5)
i = idle(); print(f'idle {i:.0f} s', 'free' if i >= need else 'IN USE'); sys.exit(i < need)
