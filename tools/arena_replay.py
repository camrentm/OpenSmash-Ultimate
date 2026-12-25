#!/usr/bin/env python3
# SPDX-License-Identifier: GPL-3.0-or-later
"""The models of a match SSBU Arena recorded, for the launcher's replay viewer (OpenSmash.Core/Arena/ReplayModels.cs).

SSBU Arena's own tool, tools/replay/replay_assets.py of the player's install, does the work: it reads the player's game files
and writes models, motions and the match's list, with the same arguments as this script. Started here, it also keeps what its
own viewer does not use:
  - every picture's alpha, and looks.txt beside each model: one line per mesh, "<look> <sides>", look: solid, cut (seen through
    along its edges), blend (mixed with what is behind), sides: front or both
  - motions whose tracks are written frame by frame, without compression
The files get names and a folder of their own, SSBU Arena's are left as they are. Nothing made here is ever uploaded.

    OPENSMASH_ARENA_TOOLS=<SSBU Arena>/tools/replay python arena_replay.py --arc <data.arc> --out <folder> --replay <file.ssbv>
"""
import os
import re
import struct
import sys

sys.path.insert(0, os.environ['OPENSMASH_ARENA_TOOLS'])
import numpy as np
import replay_assets as arena

arena.VM, arena.MM, arena.LIST = '_o1', '_om1', 'replays1'

BLEND, RASTER = 0x11, 0x12                     # the kinds of a material's parameters that say how it is mixed, and which sides it has
CUT_BIT = 0x40000                              # in the shader's number: it leaves out what the picture's alpha says


def look_of(material):
    state = {p['param'][0]: p['param'][1] for p in reversed(material['attributes']) if p['param'][0] in (BLEND, RASTER)}
    label, look, sides = material['shader_label'], 'solid', 'both'
    blend, raster = state.get(BLEND), state.get(RASTER)
    number = re.search('_([0-9a-f]{8,})(_|$)', label.lower())
    if blend and struct.unpack_from('<I', blend, 8)[0]:            # (what is behind counts)
        look = 'blend'
    elif blend and struct.unpack_from('<I', blend, 24)[0]:         # (alpha to coverage)
        look = 'cut'
    elif not blend and label.endswith(('_sort', '_far', '_near')):
        look = 'blend'
    elif number and int(number[1], 16) & CUT_BIT:
        look = 'cut'
    if raster and struct.unpack_from('<I', raster, 4)[0] == 0:     # (back sides left out)
        sides = 'front'
    return look + ' ' + sides


mesh_data, texture_png, write_model, decode_track = arena.mesh_data, arena.texture_png, arena.write_model, arena.decode_track


def mesh_data_and_looks(files, *a, **k):
    from brawl import ssbh
    looks = {e['label']: look_of(e) for e in ssbh.parse(files.get('model.numatb'))[2]['entries']}
    meshes = mesh_data(files, *a, **k)
    for m in meshes:
        m['look'] = 'blend front' if m.get('layer') else looks.get(m['material'], 'solid both')
    return meshes


def texture_with_alpha(data, path, shader=''):
    return texture_png(data, path, 'kept_alpha')


def write_model_and_looks(path, bones, meshes, tex_names):
    with open(os.path.join(os.path.dirname(path), 'looks.txt'), 'w') as f:
        f.write(''.join(m.get('look', 'solid both') + '\n' for m in meshes))
    write_model(path, bones, meshes, tex_names)


def decode_any_track(data, flags, frame_count):
    if flags >> 8 in (1, 5):          # 11 numbers a frame (scale, quaternion, translation, one more), or once for all of them
        n = frame_count if flags >> 8 == 1 else 1
        if len(data) >= n * 44:
            return np.frombuffer(data, '<f4', n * 11).reshape(n, 11)[:, :10].copy()
    return decode_track(data, flags, frame_count)


arena.mesh_data, arena.texture_png, arena.write_model, arena.decode_track = mesh_data_and_looks, texture_with_alpha, write_model_and_looks, decode_any_track

if __name__ == '__main__':
    arena.main()
