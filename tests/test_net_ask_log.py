"""SSBU_NET_LOG=1 says what the game asks when it wants to go online (runtime/hle_net.c net_ask_log): a press on the main menu's Online can end without a
word, and the log has to tell what was asked and how the network stood. The runtime's own lines are built alone; nothing of the game's is in it."""
import os
from pathlib import Path
import shutil
import subprocess
import tempfile
import unittest

ROOT = Path(__file__).resolve().parent.parent

SOURCE = r"""
#include <stdint.h>
#include <stdio.h>
#include <stdlib.h>
#include <string.h>
typedef uint64_t u64; typedef uint32_t u32;
typedef struct Cpu { u64 x[31]; } Cpu;
typedef int SRWLOCK;
#define SRWLOCK_INIT 0
#define AcquireSRWLockExclusive(l) (void)(l)
#define ReleaseSRWLockExclusive(l) (void)(l)
#define HLE(name) static void name(Cpu *c)
#define R_UNAVAILABLE 0x2587Cu
static u64 clock_ms = 5000;
static int level, configured, ip, old, sign_in, silent;
static void Sleep(int ms) { clock_ms += (u64)ms; }
static u64 rt_now_ns(void) { return clock_ms * 1000000; }
static int net_log(void) { return level; }
static int net_configured(void) { return configured; }
static u32 net_local_ip(void) { return (u32)ip; }
static int net_unreachable(void) { return silent; }
static int net_too_old(char *why, size_t n) { (void)why; (void)n; return old; }
static int net_sign_in_first(char *why, size_t n) { snprintf(why, n, "a player's name"); return sign_in; }
@@NIFM@@
void menu_not_connected(void) { fprintf(stderr, "said\n"); }   /* (gpu_menu.c: the words on screen) */
int main(void) {
    char what[32];
    int n;
    Cpu c;
    while (scanf("%31s %d", what, &n) == 2) {
        memset(&c, 0, sizeof c);
        if (!strcmp(what, "level")) level = n;
        else if (!strcmp(what, "configured")) configured = n;
        else if (!strcmp(what, "ip")) ip = n;
        else if (!strcmp(what, "old")) old = n;
        else if (!strcmp(what, "sign_in")) sign_in = n;
        else if (!strcmp(what, "silent")) silent = n;
        else if (!strcmp(what, "pass")) clock_ms += (u64)n;
        else if (!strcmp(what, "submit")) _ZN2nn4nifm20SubmitNetworkRequestEv(&c);
        else if (!strcmp(what, "wait")) _ZN2nn4nifm27SubmitNetworkRequestAndWaitEv(&c);
        else if (!strcmp(what, "result")) {
            _ZN2nn4nifm31HandleNetworkRequestErrorResultEv(&c);
            fprintf(stderr, "result %d\n", c.x[0] != 0);
        }
    }
    return 0;
}
"""


@unittest.skipUnless(shutil.which("clang"), "no clang here")
class NetAskLog(unittest.TestCase):
    @classmethod
    def setUpClass(cls):
        net = (ROOT / "runtime/hle_net.c").read_text(encoding="utf-8")
        nifm = net[net.index("static int network_up(void)"):net.index("HLE(_ZN2nn4nifm22GetCurrentIpConfigInfo")]
        cls.dir = tempfile.TemporaryDirectory(prefix="net-ask-")
        cls.addClassCleanup(cls.dir.cleanup)
        c = Path(cls.dir.name) / "ask.c"
        cls.exe = Path(cls.dir.name) / ("ask.exe" if os.name == "nt" else "ask")
        c.write_text(SOURCE.replace("@@NIFM@@", nifm), encoding="utf-8")
        done = subprocess.run(["clang", "-std=gnu11", "-D_CRT_SECURE_NO_WARNINGS", "-Wno-unused-function", str(c), "-o", str(cls.exe)], capture_output=True, text=True)
        if done.returncode:
            raise AssertionError(done.stderr)

    def said(self, *steps):
        done = subprocess.run([str(self.exe)], input="\n".join(steps) + "\n", capture_output=True, text=True, timeout=30)
        self.assertEqual(done.returncode, 0)
        return done.stderr.splitlines()

    def test_how_the_network_stands(self):
        for steps, stands, fails in (((), "offline, no lobby is set", 1), (("configured 1", "sign_in 1"), "refused, not signed in", 1),
                                     (("configured 1", "old 1"), "refused, this game is too old", 1), (("configured 1", "silent 1"), "no answer", 1),
                                     (("configured 1",), "not connected yet", 1), (("configured 1", "ip 1"), "connected", 0)):
            with self.subTest(stands):
                self.assertEqual(self.said("level 1", *steps, "wait 0", "result 0"), [
                    f"[net] the game asks: nifm, a connection, and waited for it ({stands})",
                    f"[net] the game asks: nifm, how the connection went ({stands})", *["said"] * fails, f"result {fails}"])

    def test_only_with_the_switch(self):
        # (the log's switch, that is: what a console's system would show is said on screen in any case, or Online ends without a word)
        self.assertEqual(self.said("submit 0", "wait 0", "result 0"), ["said", "result 1"])

    def test_not_in_every_frame(self):
        line = "[net] the game asks: nifm, a connection (offline, no lobby is set)"
        self.assertEqual(self.said("level 1", "submit 0", "pass 16", "submit 0", "pass 16", "submit 0"), [line])
        self.assertEqual(self.said("level 1", "submit 0", "pass 1000", "submit 0"), [line, line])

    def test_the_account_is_told_too(self):
        env = (ROOT / "runtime/hle_env.c").read_text(encoding="utf-8")   # (not built here)
        for call, what in (("36EnsureNetworkServiceAccountAvailable", "account, a network account"),
                           ("44EnsureNetworkServiceAccountIdTokenCacheAsync", "account, a token to log in with")):
            line = next(t for t in env.splitlines() if t.startswith("HLE(_ZN2nn7account" + call))
            self.assertIn(f'{{ net_ask_log("{what}"); c->x[0] = net_configured() ? 0 : R_UNAVAILABLE; }}', line)


if __name__ == "__main__":
    unittest.main()
