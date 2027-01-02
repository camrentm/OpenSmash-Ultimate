"""The sounds of Random's page (runtime/hle_set_menu_sound.c, built alone with clang) from a made-up sound bank: which are found, how they
are decoded and how they are laid over what plays. How they sound in the game only the game shows."""
from pathlib import Path
import os
import struct
import subprocess
import sys
import tempfile
import unittest

ROOT = Path(__file__).resolve().parent.parent
sys.path.insert(0, str(ROOT / 'tools'))
sys.path.insert(0, str(ROOT / 'tests'))
import cc  # noqa: E402
from test_net_client_v3 import HAVE_CLANG  # noqa: E402

NAMES = ['se_system_pause', 'se_system_cursor', 'se_system_fixed', 'se_system_cancel', 'se_system_beep']
HARNESS = r'''
#define _CRT_SECURE_NO_WARNINGS
#include <windows.h>
#include <stdint.h>
#include <stdlib.h>
typedef uint8_t u8; typedef uint16_t u16; typedef uint32_t u32; typedef uint64_t u64; typedef int16_t i16; typedef int32_t i32;
%s
static u8 *all(const char *name, u64 *n) {
    FILE *f = fopen(name, "rb");
    if (!f) return NULL;
    fseek(f, 0, SEEK_END); *n = (u64)ftell(f); fseek(f, 0, SEEK_SET);
    u8 *b = malloc((size_t)*n + 1);
    fread(b, 1, (size_t)*n, f); fclose(f);
    return b;
}
/* audio bank, then: "play i", "mix frames level volume" (prints the left samples, or their sum if there are many) */
int main(int argc, char **argv) {
    u64 n = 0, m = 0;
    u8 *a = all(argv[1], &n), *b = all(argv[2], &m);
    printf("%%d\n", set_menu_sounds_read(a, n, b, m));
    free(a); free(b);
    for (int i = 3; i < argc; i++) {
        int x, y; float v;
        if (sscanf(argv[i], "play %%d", &x) == 1) set_menu_sound_play(x);
        else if (sscanf(argv[i], "mix %%d %%d %%f", &x, &y, &v) == 3) {
            i16 *o = malloc((size_t)x * 4);
            for (int j = 0; j < x * 2; j++) o[j] = (i16)y;
            set_menu_sound_mix(o, (unsigned)x, v);
            for (int j = 0; j < x; j++) { if (o[j * 2] != o[j * 2 + 1]) return 3; printf("%%d ", o[j * 2]); }
            printf("\n");
            free(o);
        }
    }
    return 0;
}
'''


def idsp(steps, channels=1, scale=8):   # its coefficients 0: each sample is its step times the scale
    data = b''
    for i in range(0, len(steps), 14):
        part = [s & 15 for s in steps[i:i + 14]] + [0] * 14
        data += bytes([scale]) + bytes(part[j] << 4 | part[j + 1] for j in range(0, 14, 2))
    return struct.pack('>4s4I', b'IDSP', 0, channels, 48000, len(steps)).ljust(0x28, b'\0') + struct.pack('>I', 0xA0).ljust(0x78, b'\0') + data


def bank(sounds):
    names, where, data = b'', [], b''
    at = 12 + 3 * 8 + 12 * len(sounds)
    offsets = []
    for name, _ in sounds:
        offsets.append(at + len(names)); names += name.encode() + b'\0'
    for _, s in sounds:
        where.append((at + len(names) + len(data), len(s))); data += s
    chunk = lambda k, b: k + struct.pack('<I', len(b)) + b
    return (b'NUS3' + bytes(8) + chunk(b'ADOF', b''.join(struct.pack('<2I', *w) for w in where)) + chunk(b'NMOF', struct.pack(f'<{len(sounds)}I', *offsets))
            + chunk(b'PACK', names + data))


def levels(db):
    out = bytes(5)
    for name, v in db.items():
        out += name.encode() + b'\0'
        out += bytes(-len(out) % 4) + bytes(16) + struct.pack('<f', v)
    return out + bytes(32)


@unittest.skipUnless(HAVE_CLANG and os.name == 'nt', 'needs clang-cl')
class MenuSound(unittest.TestCase):
    @classmethod
    def setUpClass(cls):
        cls.dir = tempfile.TemporaryDirectory()
        cls.addClassCleanup(cls.dir.cleanup)
        code = (ROOT / 'runtime/hle_set_menu_sound.c').read_text(encoding='utf-8').replace('#include "host.h"\n', '')
        source = Path(cls.dir.name, 'sound.c')
        source.write_text(HARNESS % code, encoding='utf-8')
        cls.exe = str(Path(cls.dir.name, 'sound.exe'))
        r = subprocess.run([cc.CLANG, *cc.CFLAGS, '/std:c11', '/W3', '/I' + str(ROOT / 'runtime'), str(source), '/Fe' + cls.exe, '/Fo' + cls.dir.name + '\\'],
                           capture_output=True, text=True)
        assert not r.returncode, r.stdout + r.stderr

    def run_it(self, audio, db, *script):
        a, b = Path(self.dir.name, 'a'), Path(self.dir.name, 'b')
        a.write_bytes(audio); b.write_bytes(db)
        return [s.split() for s in subprocess.run([self.exe, str(a), str(b), *script], check=True, capture_output=True, text=True).stdout.splitlines()]

    ALL = [('se_other', idsp([1] * 20))] + [(n, idsp([i + 1, -i - 1, 7, -8] * 5)) for i, n in enumerate(NAMES)]

    def test_plays(self):
        """level: the bank's and the game's own; from its start, once, then as it was; the volume; the sums stop at the ends"""
        db = levels({n: 18.3 - 11 - 12 if n == NAMES[1] else 0 for n in NAMES})   # (the second: -12 dB with the game's -18.3 and the menu's own 11)
        got = self.run_it(bank(self.ALL), db, 'mix 4 5 1', 'play 1', 'mix 22 100 1', 'mix 4 0 1', 'play 1', 'mix 4 0 0.5', 'play 1', 'mix 2 32700 1')
        k = 10 ** (-12 / 20) * 256
        self.assertEqual(got[0], ['5'])
        self.assertEqual(got[1], ['5'] * 4)
        for a, b in zip(map(int, got[2]), [100 + v * k for v in [2, -2, 7, -8] * 5] + [100, 100]):
            self.assertAlmostEqual(a, b, delta=1.1)
        self.assertEqual(got[3], ['0'] * 4)
        for a, b in zip(map(int, got[4]), [v * k / 2 for v in (2, -2, 7, -8)]):
            self.assertAlmostEqual(a, b, delta=1.1)
        self.assertEqual(got[5][0], '32767')

    def test_broken(self):
        """a file cut short, stereo, one that says it is longer than it is: left out, no crash"""
        whole = bank(self.ALL)
        for n in (0, 3, 11, 12, 19, 40, 90, 130, 300, len(whole) - 1):
            self.assertIn(int(self.run_it(whole[:n], b'', 'play 0', 'play 4', 'mix 3 9 1')[0][0]), range(5), n)
        long = bytearray(idsp([1] * 20)); long[16:20] = struct.pack('>I', 48000)
        self.assertEqual(self.run_it(bank([(NAMES[0], idsp([1] * 20, 2)), (NAMES[1], bytes(long)), (NAMES[2], idsp([1] * 20))]), b'', 'play 0', 'mix 3 9 1'), [['1'], ['9'] * 3])


if __name__ == '__main__':
    unittest.main()
