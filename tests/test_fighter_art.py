"""fighter_art.py: which files of the game it asks for, what it writes, and what it says without the game. Archives made
up here (test_arc_table.py's); no game files."""
from pathlib import Path
import contextlib
import io
import os
import struct
import sys
import tempfile
import unittest

ROOT = Path(__file__).resolve().parent.parent
sys.path.insert(0, str(ROOT / 'tools'))
sys.path.insert(0, str(ROOT / 'tests'))
import arc  # noqa: E402
import fighter_art  # noqa: E402
import test_arc_table as table  # noqa: E402

PICTURE = b'BNTX a made-up picture ' * 40


class Game:
    """arc.Arc's get over a few made-up files."""
    def __init__(self, files):
        self.files = files

    def get(self, path):
        return self.files.get(path)


class FighterArt(unittest.TestCase):
    def setUp(self):
        self.dir = tempfile.TemporaryDirectory()
        self.addCleanup(self.dir.cleanup)
        self.out = os.path.join(self.dir.name, 'out')

    def run_main(self, *argv):
        with contextlib.redirect_stdout(io.StringIO()) as out, contextlib.redirect_stderr(io.StringIO()) as err:
            code = fighter_art.main([*argv, '--out', self.out])
        return code, out.getvalue(), err.getvalue()

    def test_names(self):
        self.assertEqual(fighter_art.picture('3:mario'), ('chara_3_mario_00', [
            'ui/replace/chara/chara_3/chara_3_mario_00.bntx', 'ui/replace_patch/chara/chara_3/chara_3_mario_00.bntx']))
        self.assertEqual(fighter_art.picture('1:ice_climber:07')[0], 'chara_1_ice_climber_07')
        for bad in ('mario', '3:../mario', '3:mario:7', '3:Mario', '33:mario', '3:mario:00/x'):
            with self.assertRaises(SystemExit):
                fighter_art.picture(bad)

    def test_extract(self):
        log = []
        game = Game({'ui/replace/chara/chara_3/chara_3_mario_00.bntx': b'one',
                     'ui/replace_patch/chara/chara_3/chara_3_jack_00.bntx': b'two'})
        self.assertEqual(fighter_art.extract(game, ['3:mario', '3:jack', '3:nobody'], self.out, log.append), 2)
        self.assertEqual(log, ['ok chara_3_mario_00', 'ok chara_3_jack_00', 'none chara_3_nobody_00'])
        self.assertEqual({p.name: p.read_bytes() for p in Path(self.out).iterdir()},
                         {'chara_3_mario_00.bntx': b'one', 'chara_3_jack_00.bntx': b'two'})

    def test_from_an_archive(self):
        path = 'ui/replace/chara/chara_3/chara_3_mario_00.bntx'
        packed = table.compress(PICTURE)
        fs = table.table_v3(path, len(packed), len(PICTURE), 3)
        fs_packed = table.compress(fs)
        parts = table.pieces(struct.pack('<4I', 0x10, len(fs), len(fs_packed), len(fs_packed) + 0x10), fs_packed, files=packed)
        with contextlib.redirect_stdout(io.StringIO()):
            self.assertEqual(fighter_art.extract(arc.Arc(table.reader(parts)), ['3:mario'], self.out), 1)
        self.assertEqual((Path(self.out) / 'chara_3_mario_00.bntx').read_bytes(), PICTURE)

    def test_without_the_game(self):
        code, _, err = self.run_main('3:mario', '--romfs-cfg', os.path.join(self.dir.name, 'romfs.cfg'))
        self.assertEqual((code, os.path.exists(self.out)), (2, False))
        self.assertIn('not set up', err)

    def test_the_game_without_mods_is_read(self):
        self.assertTrue(fighter_art.game_cfg(self.dir.name).endswith('romfs.cfg'))
        Path(self.dir.name, 'romfs_vanilla.cfg').write_text('')
        self.assertTrue(fighter_art.game_cfg(self.dir.name).endswith('romfs_vanilla.cfg'))


if __name__ == '__main__':
    unittest.main()
