"""runtime/linux/window_fit.h: a windowed window that is larger than the screen it opens on is made smaller in the same
shape, title bar and all; one that fits keeps its size to the pixel."""
from pathlib import Path
import os
import shutil
import subprocess
import tempfile
import unittest

ROOT = Path(__file__).resolve().parent.parent
TITLE = 48


def compiler():
    own = os.environ.get("SSBU_LLVM_BIN")
    for name in ([os.path.join(own, "clang")] if own else []) + ["clang", "gcc", "cc"]:
        found = shutil.which(name)
        if found:
            return found
    return None


@unittest.skipUnless(compiler(), "no C compiler (clang, gcc or cc) on PATH, nor in SSBU_LLVM_BIN")
class WindowFit(unittest.TestCase):
    @classmethod
    def setUpClass(cls):
        cls.tmp = tempfile.TemporaryDirectory()
        cls.addClassCleanup(cls.tmp.cleanup)
        cls.exe = os.path.join(cls.tmp.name, "t.exe")
        subprocess.run([compiler(), "-O1", "-Wall", "-Werror", "-Wno-deprecated-declarations",
                        str(ROOT / "tests" / "test_window_fit.c"), "-o", cls.exe]
                       + (["-fuse-ld=lld"] if os.name == "nt" and "clang" in compiler() else []), check=True)

    def fit(self, w, h, screen_w, screen_h, title=TITLE):
        r = subprocess.run([self.exe, "fit", *map(str, (w, h, screen_w, screen_h, title))], capture_output=True, text=True,
                           timeout=60, check=True)
        smaller, w, h = map(int, r.stdout.split())
        return bool(smaller), w, h

    def test_too_large_is_made_smaller(self):
        for screen, want in (((1280, 800), (1280, 720)), ((1366, 768), (1280, 720)), ((1920, 1080), (1835, 1032)),
                             ((800, 1280), (800, 450))):
            self.assertEqual(self.fit(1920, 1080, *screen), (True, *want), screen)

    def test_what_fits_keeps_its_size(self):
        for w, h, screen in ((1280, 720, (1280, 800)), (1280, 720, (1366, 768)), (1600, 900, (1920, 1080)),
                             (1920, 1032, (1920, 1080)), (1920, 1080, (2560, 1440)), (641, 361, (1280, 800))):
            self.assertEqual(self.fit(w, h, *screen), (False, w, h))

    def test_the_shape_stays_and_nothing_sticks_out(self):
        for shape in (16 / 9, 16 / 10, 21 / 9, 32 / 9, 4 / 3):
            for height in (720, 900, 1080, 1440, 2160):
                for screen_w, screen_h in ((1280, 800), (1366, 768), (1920, 1080), (1920, 1200), (800, 1280)):
                    asked = round(height * shape)
                    smaller, w, h = self.fit(asked, height, screen_w, screen_h)
                    self.assertLessEqual(w, screen_w)
                    self.assertLessEqual(h + TITLE, screen_h)
                    self.assertAlmostEqual(w, h * asked / height, delta=2.5)
                    self.assertEqual(smaller, (w, h) != (asked, height))

    def test_no_title_bar(self):
        # (gamescope: a window as large as the screen is right there)
        self.assertEqual(self.fit(1920, 1080, 1920, 1080, 0), (False, 1920, 1080))
        self.assertEqual(self.fit(1920, 1080, 1280, 800, 0), (True, 1280, 720))

    def test_an_area_that_makes_no_sense_changes_nothing(self):
        for screen in ((0, 0), (-1, 800), (1280, 48), (1280, 20)):
            self.assertEqual(self.fit(1920, 1080, *screen), (False, 1920, 1080))

    def test_the_window_asks_for_it_only_when_windowed(self):
        source = (ROOT / "runtime" / "linux" / "window.c").read_text(encoding="utf-8")
        start = source[source.index("int rt_window_init"):]
        before = start[:start.index("SDL_CreateWindow(")]
        self.assertIn("mode == DISPLAY_WINDOWED && !SDL_GetDisplayUsableBounds(0", before)
        self.assertIn("window_fit(&width, &height", before)


if __name__ == "__main__":
    unittest.main()
