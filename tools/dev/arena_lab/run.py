"""run.py <name> <games> <seconds at most> [1:|2:|3:|4:]NAME=VALUE ...
Private lobby on 127.0.0.1 and up to four headless games of ../arena-groups, each with its own folder, save, identity and
file-driven pad (pad/livepad.c). Ends at the time, on runs/<name>/STOP, or when a game ends. Stops only what it started."""
import ctypes, glob, os, shutil, socket, subprocess, sys, time
from ctypes import wintypes
from PIL import Image
HERE = os.path.dirname(os.path.abspath(__file__))
GAME = os.path.join(os.path.dirname(HERE), 'arena-groups')
SAVE = r'D:\OpenSmash\menu-door\playtest\a1\data\save'
name, n, secs = sys.argv[1], int(sys.argv[2]), float(sys.argv[3])
extra = [{} for _ in range(8)]
for a in sys.argv[4:]:
    who = range(8)
    if a[1:2] == ':': who, a = (int(a[0]) - 1,), a[2:]
    k, v = a.split('=', 1)
    for g in who: extra[g][k] = v
t = subprocess.run(['tasklist', '/fo', 'csv', '/nh'], capture_output=True, text=True).stdout.lower()
busy = [l for l in t.splitlines() if l.startswith(('"ssbu', '"dolphin', '"clang', '"lld'))]
if busy: sys.exit('OPEN ALREADY, not starting: ' + ' / '.join(busy))
for m in (r'D:\OpenSmash\menu-sounds-test\LAUNCHER-WAITING', r'D:\OpenSmash\menu-sounds-test\LAUNCHER-RUNNING',
          r'D:\OpenSmash\two-queues-lobby\trial\runs\GAME-RUNNING'):
    if os.path.exists(m): sys.exit('the other project has the PC, not starting: ' + m)
class LII(ctypes.Structure): _fields_ = [('cbSize', wintypes.UINT), ('dwTime', wintypes.DWORD)]
def idle():
    l = LII(8, 0); ctypes.windll.user32.GetLastInputInfo(ctypes.byref(l))
    return ((ctypes.windll.kernel32.GetTickCount() - l.dwTime) & 0xffffffff) / 1000
if idle() < 180: sys.exit(f'PC IN USE (idle {idle():.0f} s), not starting')
run = os.path.join(HERE, 'runs', name); os.makedirs(os.path.join(run, 'state'))
for again in range(3000):   # (Windows keeps some ports from UDP that it gives out for TCP)
    try:
        with socket.socket() as c, socket.socket(socket.AF_INET, socket.SOCK_DGRAM) as d:
            d.bind(('127.0.0.1', 0)); port = d.getsockname()[1]; c.bind(('127.0.0.1', port))
        break
    except PermissionError: pass
else: sys.exit('no port')
base = {k: v for k, v in os.environ.items() if not k.startswith('SSBU_')}
procs, logs, games = [], [], []
def start(cmd, cwd, env, log):
    f = open(os.path.join(run, log), 'wb'); logs.append(f)
    p = subprocess.Popen(cmd, cwd=cwd, env=env, stdout=f, stderr=subprocess.STDOUT, stdin=subprocess.DEVNULL,
                         creationflags=subprocess.BELOW_NORMAL_PRIORITY_CLASS)
    procs.append(p); return p
def pictures():   # newest picture of each game as now<g>.png, one small one kept every 5 s; the big ones go
    for g in range(n):
        cap = os.path.join(run, f'cap{g + 1}')
        for f in glob.glob(os.path.join(cap, 'frame_*.bmp')):
            try: os.remove(f)
            except OSError: pass
        for f in sorted(glob.glob(os.path.join(cap, 'window_*.bmp')), key=os.path.getmtime)[:-1]:
            try:
                Image.open(f).convert('RGB').save(os.path.join(run, f'bigt{g + 1}.jpg'), quality=88); os.replace(os.path.join(run, f'bigt{g + 1}.jpg'), os.path.join(run, f'big{g + 1}.jpg'))
                if os.path.basename(f).startswith(('vk_windw', 'windw')) or 'win' in os.path.basename(f):
                    pass
                im = Image.open(f).convert('RGB').resize((640, 360)); im.save(os.path.join(run, f'tmp{g + 1}.png')); os.replace(os.path.join(run, f'tmp{g + 1}.png'), os.path.join(run, f'now{g + 1}.png'))
                stamp = int(time.time() - t0) // 5 * 5
                keep = os.path.join(run, f'pics{g + 1}', f'{stamp:05d}.jpg')
                if not os.path.exists(keep): im.save(keep, quality=70)
                os.remove(f)
            except OSError: pass
t0 = time.time()
try:
    lobby = start([sys.executable, '-u', os.path.join(HERE, 'tools', 'ssbu_online_lobby.py'), '--bind', '127.0.0.1', '--port', str(port),
                   '--nat-port', '0', '--verbose', '--state', os.path.join(run, 'state')], run, base, 'lobby.log')
    time.sleep(1.5)
    if lobby.poll() is not None: sys.exit('the lobby did not start')
    for g in range(n):
        data, cap = os.path.join(run, f'data{g + 1}'), os.path.join(run, f'cap{g + 1}')
        os.makedirs(cap); os.makedirs(data); os.makedirs(os.path.join(run, f'pics{g + 1}'))
        for src in [x for x in glob.glob(os.path.join(SAVE, '*')) if '.work.' not in x][:1]:
            shutil.copytree(src, os.path.join(data, 'save', os.path.basename(src)))
        open(os.path.join(run, f'pad{g + 1}.txt'), 'w').close()
        env = dict(base, SSBU_HEADLESS='1', SSBU_VOLUME='0', SSBU_ERROR_DIALOG='0', SSBU_DISCORD='0', SSBU_NEWS='0', SSBU_RESULTS_LOBBY='off',
                   SSBU_SKIP_MOVIES='120', SSBU_DATA_ROOT=data, SSBU_CAPTURE=cap, SSBU_CAPTURE_EVERY='2', SSBU_CAPTURE_WINDOW='2', SSBU_OVERLAY='0', SSBU_WINDOW_SIZE=('1280x720', '960x540', '1600x900', '1280x720')[g % 4], SSBU_CAPTURE_MAX='2000',
                   SSBU_NET_RELAY=f'127.0.0.1:{port}', SSBU_NET_PROTOCOL='3', SSBU_NET_ROOM='arenas', SSBU_RENDERER='direct3d11',
                   SSBU_NET_NAME=('Alpha', 'Bravo', 'Charlie', 'Delta', 'Echo', 'Foxtrot', 'Golf', 'Hotel')[g], SSBU_NET_UPNP='0', SSBU_RB_NET_BOT='calm', SSBU_NET_LOG='1',
                   SSBU_PAD_BACKEND='xinput', LIVEPAD=os.path.join(run, f'pad{g + 1}.txt'), SSBU_SWKBD='text:arena')
        env.update(extra[g])
        if os.environ.get('LAB_NOPICS'): [env.pop(k) for k in list(env) if k.startswith('SSBU_CAPTURE')]
        with open(os.path.join(run, f'env{g + 1}.txt'), 'w') as f:
            f.write('\n'.join(f'{k}={v}' for k, v in env.items() if k.startswith(('SSBU_', 'LIVEPAD'))))
        games.append(start([os.path.join(os.path.join(HERE, 'build-base') if str(g + 1) in (os.environ.get('OLD') or '') else os.environ.get('LAB_BUILD') or os.path.join(GAME, 'build'), 'ssbu.exe'), r'dump\modules'], GAME, env, f'game{g + 1}.log'))
        time.sleep(3)
    print('started, port', port, flush=True)
    while time.time() - t0 < secs and (any if os.environ.get("LAB_KEEP") else all)(p.poll() is None for p in games) and not os.path.exists(os.path.join(run, 'STOP')):
        pictures(); time.sleep(1)
    print('games:', [p.poll() for p in games], f'{time.time() - t0:.0f} s', flush=True)
finally:
    for p in reversed(procs):
        if p.poll() is None: p.kill()
        p.wait()
    for f in logs: f.close()
