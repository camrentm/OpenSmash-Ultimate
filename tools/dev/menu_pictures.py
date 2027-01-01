#!/usr/bin/env python3
"""The settings menu (runtime/gpu_menu.c) painted to PNG files with no game: its pages as
tools/dev/lobbymenutest.c draws them ("picture": every rectangle, four-cornered shape and line of
text the menu asks the overlay for), painted here as runtime/gpu_overlay.c would, with the glyph
atlas of a Linux build (tools/linux/make_overlay_font.py: the system's bold monospace font, so the
letters are not Consolas as on Windows; their places and sizes are the same). Behind the menu is a
made-up backdrop, not the game.

For looking at a change of the menu's drawing in seconds, in every language and at any size; it
checks nothing by itself. Linux and macOS (clang, Pillow, numpy).

Usage: menu_pictures.py OUT_FOLDER [--language CODE[,CODE...]] [--size WxH[,WxH...]] [--scene NAME[,NAME...]]
                        [--pad N] [--look plain] [--list]
       menu_pictures.py --check [--language ...] [--size ...] [--pad N] [--look plain]
  --language  the menu's language (SSBU_UI_LANGUAGE; default en; "all": every one in locales/)
  --size      the picture's size (default 1920x1080)
  --scene     only these scenes (--list names them)
  --pad N     LOBBYMENUTEST_PCPAD (a made-up GameCube adapter as player 1)
  --look      plain: the menu as SSBU_MENU_LOOK=plain draws it (its keys are others, so some scenes show another page)
  --check     no pictures: every page walked row by row, and each text that runs past the picture's edge or over
              another text named (exit status 1 if any)
A file per scene, language and size: OUT_FOLDER/<scene>-<language>-<W>x<H>.png."""
import argparse
import os
import subprocess
import sys
import tempfile
from pathlib import Path

ROOT = Path(__file__).resolve().parents[2]
sys.path.insert(0, str(ROOT / 'tools'))
sys.path.insert(0, str(ROOT / 'tools' / 'linux'))

D3D11_STAND_IN = ('typedef struct ID3D11Device ID3D11Device;\ntypedef struct ID3D11DeviceContext ID3D11DeviceContext;\n'
                  'typedef struct ID3D11RenderTargetView ID3D11RenderTargetView;\n')   # (as tests/test_lobby_menu.py)

LOOK = {}   # (--look, for the menu's environment)

# A scene: its name and lobbymenutest's commands before the picture (the menu starts closed).
PAGES = ['display', 'controllers', 'online', 'game', 'lobby', 'mods', 'experimental']
SCENES = [(name, ['key ESC'] + (['key TAB %d' % i] if i else [])) for i, name in enumerate(PAGES)]
SCENES += [
    ('pages-cursor', ['key ESC', 'key LEFT']),
    ('adjusting', ['key ESC', 'key DOWN 2', 'key ENTER', 'key RIGHT']),
    ('display-lower', ['key ESC', 'key DOWN 9']),
    ('foot', ['key ESC', 'key UP']),
    ('quit', ['key ESC', 'key UP', 'key RIGHT', 'key ENTER']),
    ('typing', ['key ESC', 'key TAB 2', 'key DOWN', 'key ENTER']),
    ('mods-list', ['key ESC', 'key TAB 5', 'key DOWN 6']),
    ('pad-controllers', ['key ESC', 'key TAB']),
    ('pad-controls', ['key ESC', 'key TAB', 'key ENTER']),
    ('pad-customize', ['key ESC', 'key TAB', 'key ENTER', 'key ENTER']),
    ('pad-buttons', ['key ESC', 'key TAB', 'key ENTER', 'key ENTER', 'key DOWN 2', 'key ENTER', 'key DOWN 2']),
    ('pad-keys', ['key ESC', 'key TAB', 'key DOWN 3', 'key ENTER', 'key DOWN 3']),
    ('pad-sticks', ['key ESC', 'key TAB', 'key ENTER', 'key ENTER', 'key DOWN 3', 'key ENTER']),
    ('pad-rumble', ['key ESC', 'key TAB', 'key ENTER', 'key ENTER', 'key DOWN 4', 'key ENTER']),
    ('picks', ['livepicks', 'key DOWN', 'key RIGHT', 'key DOWN']),
    ('pad-calibrate', ['key ESC', 'key TAB', 'key ENTER', 'key ENTER', 'key DOWN 3', 'key ENTER', 'key DOWN 2', 'key ENTER', 'cal ffff 0f0f']),
    ('pad-inputs', ['key ESC', 'key TAB', 'key ENTER', 'key ENTER', 'key DOWN 5', 'key ENTER']),
]


def build(folder):
    exe = os.path.join(folder, 'lobbymenutest')
    Path(folder, 'd3d11.h').write_text(D3D11_STAND_IN)
    layer = ['runtime/linux/win32.c']
    layer += ['runtime/macos/memory.c', 'runtime/macos/platform.c'] if sys.platform == 'darwin' else ['-lpthread', '-lm']
    cmd = ['clang', '-O1', '-w', '-I', folder, '-I', 'runtime/macos/include', '-I', 'runtime/linux/include', '-I', 'runtime',
           'tools/dev/lobbymenutest.c', 'runtime/gpu_pages.c', 'runtime/net_relay.c', 'runtime/net_region.c', 'runtime/hle_settings.c', *layer, '-o', exe]
    r = subprocess.run(cmd, cwd=ROOT, capture_output=True, text=True)
    if r.returncode:
        sys.exit('lobbymenutest.c did not build:\n' + r.stdout + r.stderr)
    return exe


def draw_lists(exe, folder, commands, language, w, h, pad, mods=0):
    """The menu's shapes at each "picture" among the commands (one is added at their end if there is none): a list
    each, of (kind, numbers, colour, text)."""
    env = {k: v for k, v in os.environ.items() if not k.upper().startswith('SSBU_')}
    env.update(SSBU_NET_UPNP='0', SSBU_UI_LANGUAGE=language, **LOOK)
    if pad:
        env['LOBBYMENUTEST_PCPAD'] = pad
    if mods:
        env['LOBBYMENUTEST_MODS'] = str(mods)
    run = tempfile.mkdtemp(dir=folder)
    if 'picture' not in commands:
        commands = commands + ['picture']
    files, script = [], []
    for c in commands:
        if c == 'picture':
            files.append('picture%d.txt' % len(files))
            c = 'picture %s %d %d' % (files[-1], w, h)
        script.append(c)
    r = subprocess.run([exe], input='\n'.join(script + ['quit']) + '\n', capture_output=True, text=True, encoding='utf-8', env=env,
                       cwd=run, timeout=120)
    if 'error' in r.stdout.split('\n'):
        print('  (a command answered "error": %s)' % ' | '.join(commands))
    return [read_shapes(os.path.join(run, f)) for f in files]


def read_shapes(file):
    shapes = []
    for line in Path(file).read_text(encoding='utf-8').split('\n'):
        if not line:
            continue
        kind = line[0]
        if kind in 'TF':
            _, x, y, size, color, text = line.split(' ', 5)
            shapes.append((kind, [float(x), float(y), float(size)], int(color, 16), text.replace('\\n', '\n').replace('\\\\', '\\')))
        else:
            f = line.split(' ')
            shapes.append((kind, [float(v) for v in f[1:-1]], int(f[-1], 16), None))
    return shapes


class Painter:
    """gpu_overlay.c's drawing: straight alpha over the picture, letters from the atlas's cells."""

    def __init__(self):
        import numpy as np
        from PIL import Image, ImageFont
        import make_overlay_font as mof
        from localization import font_layout
        self.np, self.Image = np, Image
        self.cell_w, self.cell_h, self.cols, _rows, glyphs = font_layout()
        font = mof.find_font()
        self.atlas = Image.frombytes('L', (mof.ATLAS_W, mof.ATLAS_H), mof.atlas(ImageFont.truetype(font, mof.SIZE)))
        self.glyphs = {cp: 96 + i * 2 for i, cp in enumerate(glyphs)}
        self.cache = {}

    @staticmethod
    def columns(c):   # (ui_utf8.h: ui_columns)
        if c in (10, 13) or 0x300 <= c <= 0x36f:
            return 0
        wide = c >= 0x1100 and (c <= 0x115f or c in (0x2329, 0x232a) or 0x2e80 <= c <= 0xa4cf or 0xac00 <= c <= 0xd7a3
                                or 0xf900 <= c <= 0xfaff or 0xfe10 <= c <= 0xfe6f or 0xff01 <= c <= 0xff60
                                or 0xffe0 <= c <= 0xffe6 or c >= 0x1f000)
        return 2 if wide else 1

    def backdrop(self, w, h):
        np = self.np
        y = np.linspace(0, 1, h)[:, None]
        x = np.linspace(0, 1, w)[None, :]
        img = np.zeros((h, w, 3), np.float32)
        img[..., 0] = 60 + 70 * y + 30 * x
        img[..., 1] = 120 + 60 * (1 - y) + 0 * x
        img[..., 2] = 190 - 90 * y + 0 * x
        ground = (y > 0.72) * np.ones_like(x)
        img[ground > 0] = img[ground > 0] * 0.35 + np.array([40, 90, 50], np.float32) * 0.65
        return img

    def blend(self, img, x0, y0, mask, color):
        """mask (0..255 coverage) at x0, y0 in the colour (0xAABBGGRR)."""
        np = self.np
        h, w = img.shape[:2]
        mh, mw = mask.shape
        ax, ay, bx, by = max(x0, 0), max(y0, 0), min(x0 + mw, w), min(y0 + mh, h)
        if ax >= bx or ay >= by:
            return
        m = mask[ay - y0:by - y0, ax - x0:bx - x0].astype(np.float32) * ((color >> 24) / 255.0 / 255.0)
        rgb = np.array([color & 255, color >> 8 & 255, color >> 16 & 255], np.float32)
        part = img[ay:by, ax:bx]
        part += (rgb - part) * m[..., None]

    def quad(self, img, p, color, soft):
        from PIL import ImageDraw
        np = self.np
        xs, ys = p[0::2], p[1::2]
        x0, y0 = int(min(xs)) - 2, int(min(ys)) - 2
        w, h = int(max(xs)) + 3 - x0, int(max(ys)) + 3 - y0
        if w <= 0 or h <= 0 or w > 8192 or h > 8192:
            return
        k = 4 if soft else 1   # (the feather outside a slanted edge: painted finer and averaged)
        mask = self.Image.new('L', (w * k, h * k), 0)
        pts = [((p[i] - x0) * k - (0.5 if k == 1 else 0), (p[i + 1] - y0) * k - (0.5 if k == 1 else 0)) for i in range(0, 8, 2)]
        ImageDraw.Draw(mask).polygon(pts, fill=255)
        if k > 1:
            mask = mask.resize((w, h), self.Image.BOX)
        self.blend(img, x0, y0, np.asarray(mask), color)

    def letter(self, cell, span, gw, gh):
        key = (cell, gw, gh)
        if key not in self.cache:
            cx, cy = cell % self.cols * self.cell_w, cell // self.cols * self.cell_h
            box = (cx + 0.5, cy + 0.5, cx + self.cell_w * span - 0.5, cy + self.cell_h - 0.5)   # (half a texel in, as quad())
            self.cache[key] = self.np.asarray(self.atlas.resize((gw, gh), self.Image.BILINEAR, box=box))
        return self.cache[key]

    def text(self, img, x, y, size, color, s, shaded):
        cx, w, shadow = x, size / 2, 2.0 if size >= 32 else 1.0
        for ch in s:
            c = ord(ch)
            if c == 10:
                cx, y = x, y + size
                continue
            cols = self.columns(c)
            cell = c - 32 if 32 <= c < 127 else self.glyphs.get(c, ord('?') - 32)
            if c > 32 and cols:
                gw, gh = max(1, round(w * cols)), max(1, round(size))
                m = self.letter(cell, cols if cell >= 96 else 1, gw, gh)
                if shaded:
                    self.blend(img, round(cx + shadow), round(y + shadow), m, 200 << 24)
                self.blend(img, round(cx), round(y), m, color)
            cx += w * cols
        return

    def paint(self, shapes, w, h):
        np = self.np
        img = self.backdrop(w, h)
        for kind, n, color, text in shapes:
            if kind == 'R':
                x, y, rw, rh = n
                self.quad(img, [x, y, x + rw, y, x + rw, y + rh, x, y + rh], color, False)
            elif kind in 'QS':
                self.quad(img, n, color, kind == 'S')
            elif kind in 'TF':
                self.text(img, n[0], n[1], n[2], color, text, kind == 'T')
        return self.Image.fromarray(np.clip(img + 0.5, 0, 255).astype(np.uint8), 'RGB')


def text_boxes(shapes):
    """Each line of text drawn: (x0, y0, x1, y1, text)."""
    boxes = []
    for kind, n, _color, text in shapes:
        if kind in 'TF':
            for i, line in enumerate(text.split('\n')):
                cols = sum(Painter.columns(ord(c)) for c in line)
                if cols:
                    boxes.append((n[0], n[1] + i * n[2], n[0] + cols * n[2] / 2, n[1] + (i + 1) * n[2], line))
    return boxes


def misfits(shapes, w, h):
    """What does not fit: a line of text past the picture's edge, two lines of text over each other, or a name
    running out of its slanted bar (a row's, a page's)."""
    boxes, out = text_boxes(shapes), []
    for kind, n, _color, _text in shapes:
        if kind == 'S' and n[5] - n[1] < h / 8:   # (a bar: top left n[0], n[1]; its bottom edge ends at n[4], n[5])
            for b in boxes:
                if n[0] <= b[0] < n[4] and n[1] <= b[1] and b[3] <= n[5] + 1 and b[2] > n[4]:
                    out.append('out of its bar: %r' % b[4])
    for i, a in enumerate(boxes):
        if a[2] > w + 0.5 or a[3] > h + 0.5:
            out.append('past the edge: %r' % a[4])
        for b in boxes[i + 1:]:
            if a[0] < b[2] - 1 and b[0] < a[2] - 1 and a[1] < b[3] - 1 and b[1] < a[3] - 1:
                out.append('%r over %r' % (a[4], b[4]))
    return out


def check(exe, folder, languages, sizes, pad):
    """Every page walked down row by row in every language and size (the pages' names, each row under the cursor
    with its help, Restart and Quit), no picture painted: prints what does not fit, returns how many."""
    bad = 0
    for language in languages:
        for w, h in sizes:
            seen = set()
            custom = ['key ESC', 'key TAB', 'key ENTER', 'key ENTER']   # (a made-up controller's pages, and the keyboard's)
            walks = [(name, ['key ESC'] + (['key TAB %d' % i] if i else []), pad) for i, name in enumerate(PAGES)]
            walks += [('controllers (pad)', ['key ESC', 'key TAB'], '1'), ('customize', custom, '1'),
                      ('keys', ['key ESC', 'key TAB', 'key DOWN 3', 'key ENTER'], '1')]
            walks += [(name, custom + ['key DOWN %d' % (i + 2), 'key ENTER'], '1')
                      for i, name in enumerate(('buttons', 'sticks', 'rumble', 'inputs'))]
            for name, start, with_pad in walks:
                walk = start + ['picture', 'key LEFT', 'picture', 'key RIGHT'] + ['key DOWN', 'picture'] * 45
                for shapes in draw_lists(exe, folder, walk, language, w, h, with_pad, 14):
                    for m in misfits(shapes, w, h):
                        if (name, m) not in seen:
                            seen.add((name, m))
                            print('%s %dx%d %s: %s' % (language, w, h, name, m))
            bad += len(seen)
    print('%d texts do not fit' % bad if bad else 'every text fits (%s; %s)' % (', '.join(languages), ', '.join('%dx%d' % s for s in sizes)))
    return bad


def main():
    ap = argparse.ArgumentParser(description=__doc__.split('\n\n')[0])
    ap.add_argument('out', nargs='?')
    ap.add_argument('--language', default='en')
    ap.add_argument('--size', default='1920x1080')
    ap.add_argument('--scene', default='')
    ap.add_argument('--pad', default='')
    ap.add_argument('--look', default='')
    ap.add_argument('--list', action='store_true')
    ap.add_argument('--check', action='store_true')
    a = ap.parse_args()
    LOOK.update({'SSBU_MENU_LOOK': a.look} if a.look else {})
    if a.list or not (a.out or a.check):
        for name, commands in SCENES:
            print('%-18s %s' % (name, ' | '.join(commands)))
        return 0
    languages = sorted(p.stem for p in (ROOT / 'locales').glob('*.json')) if a.language == 'all' else a.language.split(',')
    sizes = [tuple(int(v) for v in s.split('x')) for s in a.size.split(',')]
    want = set(a.scene.split(',')) if a.scene else None
    if a.check:
        with tempfile.TemporaryDirectory() as folder:
            return 1 if check(build(folder), folder, languages, sizes, a.pad) else 0
    os.makedirs(a.out, exist_ok=True)
    painter = Painter()
    with tempfile.TemporaryDirectory() as folder:
        exe = build(folder)
        for name, commands in SCENES:
            if want and name not in want:
                continue
            for language in languages:
                for w, h in sizes:
                    mods = 14 if name.startswith('mods') else 0   # (the Mods page: made-up mods)
                    pad = a.pad or ('1' if name.startswith('pad') else '')   # (the controller's pages: a made-up one)
                    shapes = draw_lists(exe, folder, commands, language, w, h, pad, mods)[-1]
                    file = os.path.join(a.out, '%s-%s-%dx%d.png' % (name, language, w, h))
                    painter.paint(shapes, w, h).save(file)
                    print('%s: %d shapes' % (file, len(shapes)))
    return 0


if __name__ == '__main__':
    sys.exit(main())
