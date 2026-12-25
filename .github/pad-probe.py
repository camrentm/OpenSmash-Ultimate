import ctypes, os, subprocess, time, traceback
def ps(c): print(subprocess.run(["pwsh", "-NoProfile", "-c", c], capture_output=True, text=True).stdout, flush=True)
import vgamepad as v
pads = []
for kind in ("VX360Gamepad", "VDS4Gamepad"):
    t = time.time()
    try: pads.append(getattr(v, kind)()); print(kind, "made in", round(time.time() - t, 1))
    except Exception as e: print(kind, "failed after", round(time.time() - t, 1), repr(e))
    time.sleep(4)
    ps("Get-PnpDevice -PresentOnly | Where-Object { $_.InstanceId -match 'VID_045E|VID_054C|ViGEm' -or $_.FriendlyName -match 'Virtual Gamepad|Xbox|XINPUT' } | Select-Object Status, Problem, Class, FriendlyName, InstanceId | Format-Table -AutoSize | Out-String -Width 220")
ps("Get-Content C:\\Windows\\INF\\setupapi.dev.log -Tail 45")
class S(ctypes.Structure): _fields_ = [("p", ctypes.c_uint32), ("b", ctypes.c_uint16), ("r", ctypes.c_ubyte * 10)]
try:
    x = ctypes.WinDLL("xinput1_4.dll")
    if pads and isinstance(pads[0], v.VX360Gamepad): pads[0].press_button(v.XUSB_BUTTON.XUSB_GAMEPAD_A); pads[0].update(); time.sleep(.3)
    for i in range(4): s = S(); print("XInput", i, x.XInputGetState(i, ctypes.byref(s)), hex(s.b))
except Exception: traceback.print_exc()
sdl = ctypes.CDLL(os.environ["SDL"]); print("SDL", sdl.SDL_Init(0x2000)); time.sleep(1)
sdl.SDL_UpdateGamepads(); n = ctypes.c_int(); sdl.SDL_GetGamepads.restype = ctypes.POINTER(ctypes.c_uint32); ids = sdl.SDL_GetGamepads(ctypes.byref(n))
sdl.SDL_GetGamepadNameForID.restype = ctypes.c_char_p; sdl.SDL_OpenGamepad.restype = ctypes.c_void_p; sdl.SDL_GetGamepadButton.argtypes = [ctypes.c_void_p, ctypes.c_int]
for i in range(n.value):
    g = sdl.SDL_OpenGamepad(ids[i]); sdl.SDL_UpdateGamepads(); print("SDL pad", ids[i], sdl.SDL_GetGamepadNameForID(ids[i]), "type", sdl.SDL_GetGamepadTypeForID(ids[i]), "A held", sdl.SDL_GetGamepadButton(g, 0) & 1)
print("SDL count", n.value)
