"""Does stopping Wi-Fi's background scans (SSBU_NET_CALM=1) help on this PC? Windows, no administrator, no game needed.
Pings the router 40 times a second with the setting off and on by turns and prints the spread of the answers.
    python tools/dev/wifi_calm_probe.py [seconds per part, default 75] [address, default the router]
The setting is the driver's own and ends with this program."""
import ctypes as C, re, subprocess, sys, time
from ctypes import wintypes as W

secs = float(sys.argv[1]) if len(sys.argv) > 1 else 75


def router():
    out = subprocess.run(['route', 'print', '-4', '0.0.0.0'], capture_output=True, text=True).stdout
    rows = re.findall(r'^\s*0\.0\.0\.0\s+0\.0\.0\.0\s+(\d+\.\d+\.\d+\.\d+)\s+\S+\s+(\d+)', out, re.M)
    return min(rows, key=lambda r: int(r[1]))[0]


class GUID(C.Structure):
    _fields_ = [('b', C.c_ubyte * 16)]


class Info(C.Structure):
    _fields_ = [('guid', GUID), ('name', C.c_wchar * 256), ('state', C.c_int)]


class Calm:
    def __enter__(self):
        w = self.w = C.WinDLL('wlanapi')
        w.WlanOpenHandle.argtypes = [W.DWORD, C.c_void_p, C.POINTER(W.DWORD), C.POINTER(W.HANDLE)]
        w.WlanCloseHandle.argtypes = [W.HANDLE, C.c_void_p]
        w.WlanEnumInterfaces.argtypes = [W.HANDLE, C.c_void_p, C.POINTER(C.c_void_p)]
        w.WlanSetInterface.argtypes = [W.HANDLE, C.POINTER(GUID), C.c_int, W.DWORD, C.c_void_p, C.c_void_p]
        w.WlanFreeMemory.argtypes = [C.c_void_p]
        self.h, ver, lst = W.HANDLE(), W.DWORD(), C.c_void_p()
        print('  open', w.WlanOpenHandle(2, None, C.byref(ver), C.byref(self.h)), end='')
        if w.WlanEnumInterfaces(self.h, None, C.byref(lst)) == 0:
            n = C.cast(lst, C.POINTER(W.DWORD))[0]
            for i in (Info * n).from_address(lst.value + 8):
                for op, v in ((3, 1), (2, 0)):   # media_streaming_mode on, background_scan_enabled off (wlanapi.h)
                    b = W.BOOL(v)
                    print(f'; {i.name} state {i.state} opcode {op}: {w.WlanSetInterface(self.h, C.byref(i.guid), op, 4, C.byref(b), None)}', end='')
            w.WlanFreeMemory(lst)
        print(' (0 = accepted)')

    def __exit__(self, *a):
        self.w.WlanCloseHandle(self.h, None)


def part(addr, t):
    ip = C.WinDLL('iphlpapi')
    ip.IcmpCreateFile.restype = W.HANDLE
    ip.IcmpSendEcho.argtypes = [W.HANDLE, W.DWORD, C.c_void_p, W.WORD, C.c_void_p, C.c_void_p, W.DWORD, W.DWORD]
    ip.IcmpCloseHandle.argtypes = [W.HANDLE]
    h, buf, data = ip.IcmpCreateFile(), C.create_string_buffer(256), C.create_string_buffer(64)
    dst = int.from_bytes(bytes(map(int, addr.split('.'))), 'little')
    ms, lost, end = [], 0, time.perf_counter() + t
    while time.perf_counter() < end:
        a = time.perf_counter()
        if ip.IcmpSendEcho(h, dst, data, 64, None, buf, 256, 1000):
            ms.append((time.perf_counter() - a) * 1000)
        else:
            lost += 1
        time.sleep(max(0, 0.025 - (time.perf_counter() - a)))
    ip.IcmpCloseHandle(h)
    ms.sort()
    if not ms:
        return print('  no answers')
    q = lambda p: ms[min(len(ms) - 1, int(p * len(ms)))]
    print(f'  {len(ms)} answers, {lost} lost; median {q(.5):.1f}  95% {q(.95):.1f}  99% {q(.99):.1f}  99.9% {q(.999):.1f}  '
          f'longest {ms[-1]:.1f} ms; over 20 ms: {sum(x > 20 for x in ms)}', flush=True)


if __name__ == '__main__':
    addr = sys.argv[2] if len(sys.argv) > 2 else router()
    print('pinging', 'the router' if len(sys.argv) < 3 else addr)
    for on in (0, 1, 1, 0):
        print('calm' if on else 'as it is', flush=True)
        if on:
            with Calm():
                part(addr, secs)
        else:
            part(addr, secs)
