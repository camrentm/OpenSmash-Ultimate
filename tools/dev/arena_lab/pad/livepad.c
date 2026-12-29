/* A test pad (xinput1_4.dll beside a test exe, never a player's): pad 1 plays the lines of the file LIVEPAD names, as they
 * are added. A line: <buttons, hex> <left stick x> <y> <hold ms> <wait ms after>. */
#define _CRT_SECURE_NO_WARNINGS
#include <windows.h>
#include <stdio.h>
#include <stdlib.h>
#include <string.h>
typedef struct { WORD buttons; BYTE lt, rt; SHORT lx, ly, rx, ry; } Pad;
typedef struct { DWORD packet; Pad pad; } State;
static SRWLOCK lock = SRWLOCK_INIT;
static long at; static ULONGLONG until, idle, looked; static Pad now;
static void step(void) {
    ULONGLONG t = GetTickCount64();
    if (t < until) return;
    ZeroMemory(&now, sizeof now);
    if (t < idle || t - looked < 15) return;
    looked = t;
    const char *p = getenv("LIVEPAD"); FILE *f = p ? fopen(p, "rb") : NULL;
    if (!f) return;
    char line[128]; fseek(f, at, SEEK_SET);
    if (fgets(line, sizeof line, f) && strchr(line, '\n')) {
        unsigned b = 0; int x = 0, y = 0, hold = 80, gap = 120;
        at = ftell(f);
        if (sscanf(line, "%x %d %d %d %d", &b, &x, &y, &hold, &gap) >= 1) {
            now.buttons = (WORD)b; now.lx = (SHORT)x; now.ly = (SHORT)y;
            if (b & 0x10000) now.lt = 255;
            if (b & 0x20000) now.rt = 255;
            until = t + hold; idle = until + gap;
        }
    }
    fclose(f);
}
__declspec(dllexport) DWORD WINAPI XInputGetState(DWORD user, State *s) {
    if (user != 0) return ERROR_DEVICE_NOT_CONNECTED;
    AcquireSRWLockExclusive(&lock); step();
    s->pad = now; s->packet = (DWORD)(GetTickCount64() / 8);
    ReleaseSRWLockExclusive(&lock);
    return ERROR_SUCCESS;
}
__declspec(dllexport) DWORD WINAPI XInputSetState(DWORD user, void *v) { (void)v; return user == 0 ? ERROR_SUCCESS : ERROR_DEVICE_NOT_CONNECTED; }
