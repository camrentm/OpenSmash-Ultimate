"""pad.py <run> <games, e.g. 134> <steps...>: a step is KEY[+KEY][/hold ms][~wait ms after]; W~2000 waits."""
import sys, os
K = dict(A=0x2000, B=0x1000, X=0x8000, Y=0x4000, UP=1, DOWN=2, LEFT=4, RIGHT=8, PLUS=0x10, MINUS=0x20, L=0x100, R=0x200, ZL=0x10000, ZR=0x20000, W=0,
         SUP=0, SDOWN=0, SLEFT=0, SRIGHT=0)
S = dict(SUP=(0, 1), SDOWN=(0, -1), SLEFT=(-1, 0), SRIGHT=(1, 0))
out = ''
for s in sys.argv[3:]:
    s, _, gap = s.partition('~'); s, _, hold = s.partition('/')
    b = x = y = 0
    for k in s.split('+'):
        b |= K[k]; dx, dy = S.get(k, (0, 0)); x += dx * 32767; y += dy * 32767
    out += f'{b:x} {x} {y} {hold or 100} {gap or 500}\n'
for g in sys.argv[2]:
    with open(os.path.join(os.path.dirname(os.path.abspath(__file__)), 'runs', sys.argv[1], f'pad{g}.txt'), 'ab') as f: f.write(out.encode())
