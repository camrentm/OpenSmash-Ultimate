"""The game's language choice (runtime/language.h, used by hle_env.c's nn::oe::GetDesiredLanguage
and the settings menu), through tools/dev/langtest.c: system language names and hand-typed codes
mapped to the codes the game knows. No game files; built with clang-cl on Windows, clang elsewhere,
and skipped where there is neither. Then a language picked in the game's own Options > Language
(runtime/game_language.h, tools/dev/langsavetest.c)."""
from pathlib import Path
import os
import shutil
import subprocess
import sys
import tempfile
import unittest

ROOT = Path(__file__).resolve().parent.parent
sys.path.insert(0, str(ROOT / 'tools'))
sys.path.insert(0, str(ROOT / 'tests'))
import cc  # noqa: E402
from test_fs_journal import HAVE_CLANG, MAC_TYPES  # noqa: E402

if os.name == 'nt':
    COMPILER = cc.CLANG if (os.path.exists(cc.CLANG) or shutil.which(cc.CLANG)) else None
else:
    COMPILER = shutil.which('clang') or shutil.which('cc')


@unittest.skipUnless(COMPILER, 'needs a C compiler (clang-cl on Windows, clang or cc elsewhere)')
class LanguageTests(unittest.TestCase):
    def test_language_pick(self):
        with tempfile.TemporaryDirectory(prefix='langtest ') as d:
            src = str(ROOT / 'tools' / 'dev' / 'langtest.c')
            if os.name == 'nt':
                exe = os.path.join(d, 'langtest.exe')
                cmd = [COMPILER, '/nologo', *cc.LINK_FLAGS, *cc.BASE_CFLAGS, src, '/Fe' + exe, '/Fo' + os.path.join(d, 'langtest.obj'),
                       '/link', *cc.LINK_OPTIONS]
            else:
                exe = os.path.join(d, 'langtest')
                cmd = [COMPILER, '-O1', '-w', src, '-o', exe]
            r = subprocess.run(cmd, capture_output=True, text=True)
            self.assertEqual(r.returncode, 0, r.stdout + r.stderr)
            r = subprocess.run([exe], capture_output=True, text=True, timeout=60)
            self.assertEqual(r.returncode, 0, r.stdout + r.stderr)
            self.assertRegex(r.stdout, r'\d+ checks, 0 failed\n$')


@unittest.skipUnless(HAVE_CLANG, 'needs clang on x86-64 Linux or an Apple silicon Mac, or clang-cl on Windows')
class PickedInTheGame(unittest.TestCase):
    """A language picked in the game's own Options > Language (runtime/game_language.h, tools/dev/langsavetest.c): the newest
    choice counts, so a language fixed in display.ini becomes that one. (That the save says it: tests/test_fs_journal.py.)"""
    @classmethod
    def setUpClass(cls):
        cls.dir = tempfile.mkdtemp(prefix='langsavetest ')
        src = ['tools/dev/langsavetest.c', 'runtime/hle_settings.c']
        if os.name == 'nt':
            cls.exe = os.path.join(cls.dir, 'langsavetest.exe')
            cmd = [cc.CLANG, '/nologo', '/O1', *cc.LINK_FLAGS, *cc.CFLAGS, *src, '/Fe' + cls.exe, '/Fo' + cls.dir + os.sep, '/link', *cc.LINK_OPTIONS]
        else:
            cls.exe = os.path.join(cls.dir, 'langsavetest')
            layer = ['runtime/linux/win32.c']
            layer += ['runtime/macos/memory.c', 'runtime/macos/platform.c'] if sys.platform == 'darwin' else ['-lpthread']
            cmd = ['clang', '-O1', '-w', *MAC_TYPES, '-I', 'runtime/linux/include', '-I', 'runtime', *src, *layer, '-o', cls.exe]
        r = subprocess.run(cmd, cwd=ROOT, capture_output=True, text=True)
        if r.returncode:
            raise AssertionError('langsavetest.c did not build:\n' + r.stdout + r.stderr)

    @classmethod
    def tearDownClass(cls):
        shutil.rmtree(cls.dir, ignore_errors=True)

    def pick(self, ini, *args, **env):
        """(the save read with, before and after the pick; display.ini then; the log)"""
        folder = Path(tempfile.mkdtemp(dir=self.dir))
        if ini is not None:
            (folder / 'display.ini').write_text(ini, encoding='utf-8')
        base = {k: v for k, v in os.environ.items() if k not in ('SSBU_LANGUAGE', 'LC_ALL')}
        r = subprocess.run([self.exe, *map(str, args)], cwd=folder, capture_output=True, text=True, timeout=60, env={**base, 'LANG': 'en_US.UTF-8', **env})
        self.assertEqual(r.returncode, 0, r.stdout + r.stderr)
        file = folder / 'display.ini'
        return r.stdout.splitlines(), file.read_text(encoding='utf-8') if file.exists() else None, r.stderr

    def test_a_fixed_language_becomes_the_picked_one(self):
        for value, code in ((6, 'nl'), (2, 'fr'), (3, 'es'), (0, 'ja'), (9, 'zh-Hant'), (10, 'ko')):
            with self.subTest(code):
                said, ini, log = self.pick('; mine\nwindow = borderless\nlanguage = en-US   ; the game\nvolume = 80\n', value)
                self.assertEqual(said, ['1 en-US', f'{value} {code}'])
                self.assertEqual(ini, f'; mine\nwindow = borderless\nlanguage = {code}   ; the game\nvolume = 80\n')
                self.assertIn(f"[env] {code} was picked in the game's Options > Language: display.ini's language is {code} now (it was en-US)", log)
                self.assertEqual(log.count("Options > Language"), 1)

    def test_auto_stays(self):
        for ini in ('language = auto\n', 'volume = 80\n', None, 'language = klingon\n'):
            with self.subTest(ini):
                said, after, log = self.pick(ini, 6)
                self.assertEqual((said, after), (['-1 -', '-1 -'], ini))
                self.assertIn("nl was picked in the game's Options > Language (display.ini names no language", log)

    def test_the_launcher_changed_it_beside_the_game(self):
        """display.ini as it is at the pick counts, not as it was at the start."""
        for was, then, value, after, wanted in (('en-US', 'de', 6, 'nl', '6 nl'), ('auto', 'de', 6, 'nl', '-1 -'), ('en-US', 'auto', 6, 'auto', '-1 -'),
                                                ('de', 'en-GB', 1, 'en-GB', '1 en-US')):
            with self.subTest(was=was, then=then):
                said, ini, _ = self.pick(f'language = {was}\n', value, then)
                self.assertEqual((said[1], ini), (wanted, f'language = {after}\n'))

    def test_nothing_written(self):
        said, ini, log = self.pick('language = en-US\n', 99)
        self.assertEqual((said, ini), (['1 en-US', '1 en-US'], 'language = en-US\n'))
        self.assertIn('which this port does not know', log)
        said, ini, log = self.pick('language = en-US\n', 6, SSBU_LANGUAGE='fr')
        self.assertEqual((said, ini), (['2 fr', '2 fr'], 'language = en-US\n'))
        self.assertIn('SSBU_LANGUAGE=fr is set and wins at every start', log)


if __name__ == '__main__':
    unittest.main()
