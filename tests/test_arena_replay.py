"""tools/arena_replay.py: what it adds to SSBU Arena's replay tool, on a stand-in for that tool. No game files and no SSBU Arena needed."""
from pathlib import Path
import importlib.util
import os
import struct
import sys
import tempfile
import types
import unittest

ROOT = Path(__file__).resolve().parent.parent
sys.path.insert(0, str(ROOT / 'tools'))


def material(shader, *states):
    return dict(label=shader, shader_label=shader, attributes=[dict(param_id=i, param=p) for i, p in enumerate(states)])


def blend(behind, coverage=0):
    return 0x11, struct.pack('<12I', 1, 0, behind, 1, 0, 0, coverage, 0, 0, 0, 0, 0)


def raster(cull):
    return 0x12, struct.pack('<8I', 1, cull, 0, 0, 0, 0, 0, 0)


@unittest.skipUnless(importlib.util.find_spec('numpy'), "SSBU Arena's Python has numpy, this one does not")
class ArenaReplayTests(unittest.TestCase):
    def setUp(self):
        self.arena = arena = types.ModuleType('replay_assets')
        arena.VM, arena.MM, arena.LIST = '_v5', '_m5', 'replays5'
        arena.mesh_data = lambda files: [dict(material='SFX_PBS_010002000804826b_opaque'), dict(material='SFX_PBS_010002000804826b_opaque', layer=True)]
        arena.texture_png = lambda data, path, shader='': shader
        arena.write_model = lambda path, bones, meshes, names: Path(path).write_text('model')
        arena.decode_track = lambda data, flags, frames: 'its own'
        brawl, ssbh = types.ModuleType('brawl'), types.ModuleType('ssbh')
        brawl.ssbh = ssbh
        ssbh.parse = lambda data: (1, 6, dict(entries=[material('SFX_PBS_010002000804826b_opaque', blend(0), raster(0))]))
        self.modules = dict(replay_assets=arena, brawl=brawl)
        sys.modules.update(self.modules)
        os.environ['OPENSMASH_ARENA_TOOLS'] = tempfile.gettempdir()
        sys.modules.pop('arena_replay', None)
        self.tool = importlib.import_module('arena_replay')

    def tearDown(self):
        for name in [*self.modules, 'arena_replay']:
            sys.modules.pop(name, None)
        sys.path.remove(os.environ.pop('OPENSMASH_ARENA_TOOLS'))

    def test_how_a_material_is_seen_through(self):
        look = self.tool.look_of
        self.assertEqual(look(material('SFX_PBS_010002000800824f_opaque', blend(0), raster(0))), 'solid front')
        self.assertEqual(look(material('SFX_PBS_010002000804826b_opaque', blend(0), raster(2))), 'cut both')
        self.assertEqual(look(material('SFX_PBS_010002000800824f_sort', blend(6), raster(0))), 'blend front')
        self.assertEqual(look(material('SFX_PBS_010002000800824f_opaque', blend(0, 1))), 'cut both')
        self.assertEqual(look(material('unnamed')), 'solid both')

    def test_what_is_written(self):
        meshes = self.arena.mesh_data({})
        self.assertEqual([m['look'] for m in meshes], ['cut front', 'blend front'])
        with tempfile.TemporaryDirectory() as d:
            self.arena.write_model(os.path.join(d, 'model.rvm'), [], meshes, [])
            self.assertEqual(Path(d, 'looks.txt').read_text(), 'cut front\nblend front\n')
            self.assertEqual(Path(d, 'model.rvm').read_text(), 'model')
        self.assertIn('alpha', self.arena.texture_png(b'', '', 'SFX_opaque'))
        self.assertNotEqual((self.arena.VM, self.arena.MM, self.arena.LIST), ('_v5', '_m5', 'replays5'))

    def test_tracks_without_compression(self):
        data = struct.pack('<22f', *range(22))
        track = self.arena.decode_track(data, 0x101, 2)
        self.assertEqual(track.shape, (2, 10))
        self.assertEqual(track[1][0], 11)
        self.assertEqual(self.arena.decode_track(data, 0x501, 9).shape, (1, 10))
        self.assertEqual(self.arena.decode_track(data, 0x401, 2), 'its own')


if __name__ == '__main__':
    unittest.main()
