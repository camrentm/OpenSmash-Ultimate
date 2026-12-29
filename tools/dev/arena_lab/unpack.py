"""unpack.py <part> <parts>: the player's own portraits (chara_7, all colours), menu fonts and backgrounds into dump/arena_ui (ignored by git)"""
import sys,os,struct,re,numpy as np; sys.path[:0]=['tools','../arena-groups-lab']
from arc import Arc,hash40,unzstd; from bntx import textures,rgba
P,N=int(sys.argv[1]),int(sys.argv[2]); O='dump/arena_ui'; os.makedirs(O,exist_ok=True)
A=Arc('dump/modules/romfs.cfg'); F=A.files_by_path()
from fighter_kinds import *
import fighter_kinds as fk
names=set()
for v in vars(fk).values():
    if isinstance(v,(list,tuple,set)): names|={x for x in v if isinstance(x,str)}
    if isinstance(v,dict): names|={x for x in list(v)+list(v.values()) if isinstance(x,str)}
from nso import Module
b=bytes(Module('dump/exefs/main').image); names|={m.group(1).decode() for m in re.finditer(rb'(?:ui_chara_|fighter_kind_|\x00)([a-z][a-z0-9_]{2,20})(?=\x00)',b)}
names|={'eflame_first','elight_first','eflame_only','elight_only','ptrainer','ice_climber','popo','nana','random'}
names=sorted(n for n in names if (hash40(f'ui/replace/chara/chara_7/chara_7_{n}_00.bntx'),0) in F or (hash40(f'ui/replace_patch/chara/chara_7/chara_7_{n}_00.bntx'),0) in F)
if P==0: print(len(names),' '.join(names))
for i,n in enumerate(names):
    if i%N!=P: continue
    for c in range(8):
        for r in ('replace','replace_patch'):
            p=f'ui/{r}/chara/chara_7/chara_7_{n}_{c:02d}.bntx'
            if (hash40(p),0) not in F: continue
            try: rgba(next(textures(A.get(p)))).save(f'{O}/{n}_{c:02d}.png',compress_level=1); break
            except Exception as e: print(p,repr(e)[:80])
if P==0:
    for h,o in ((0x2d24073d3a,'eb.otf'),(0x2d58bc0c11,'ub.otf')):
        off,comp,dec,fl=F[(h,0)]; d=unzstd(A.read(off,comp),'font',dec); k=0x49621806
        open(f'{O}/{o}','wb').write((np.frombuffer(d[8:8+(len(d)-8)//4*4],'>u4')^np.uint32(k)).astype('>u4').tobytes())
    d=A.get('ui/layout/menu/chara_select/chara_select/layout.arc')
    for m in re.finditer(b'BNTX',d):
        for t in textures(d[m.start():]):
            if t[0].startswith(('com_mode_bg00','com_charaselect_bg','chara_select_bg_3','chara_select_bg_1','chara_select_base')):
                im=rgba(t); print(t[0],im.size)
                if t[0].startswith('com_mode_bg00_') and im.size[1]>=400: im.save(f"{O}/bg_{t[0][14:].split('^')[0]}.png",compress_level=1)
