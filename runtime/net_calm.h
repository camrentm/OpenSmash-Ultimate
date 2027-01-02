/* SSBU_NET_CALM=<bits> (off by default; Windows): fewer late messages in an online fight. A pad that comes late is a rollback,
 * and the spread of the trips, not only their length, is what an input delay has to cover.
 * 1: no search for other Wi-Fi networks while the match's messages flow. Many adapters leave their channel for it about once a
 *    minute, and every message waits meanwhile, often 50 to 100 ms. Windows has a setting for programs that stream
 *    (WlanSetInterface: the driver's streaming mode on, the background scan off). It needs no administrator, and it ends by
 *    itself with the handle it was set through: closed here 5 s after the last message, or by Windows if the game ends.
 *    Meanwhile the PC does not look for a better access point. Nothing happens on a cable.
 * 2: the match's messages are marked as video (Windows' qWAVE, DSCP 40): a Wi-Fi adapter sends them ahead of other programs'
 *    downloads and uploads, and a router may. Only what this PC sends.
 * 3: both. The work is a thread's own: these calls may take long, and the sender is the game.
 * All in this header, for the two files that send (hle_rb_link.c, net_relay.c, after their winsock2.h and windows.h), so the
 * tests that build either one need nothing more; only one of the two is the match's link. */
#ifndef NET_CALM_H
#define NET_CALM_H
#include <stdint.h>
#ifndef _WIN32
static inline void net_calm_note(uintptr_t sock, const void *to) { (void)sock; (void)to; }
#else
#include <wlanapi.h>
#include <stdio.h>
#include <stdlib.h>
#include <string.h>

enum { CALM_FLOWS = 8, CALM_IDLE_MS = 5000 };
static struct { uintptr_t sock; struct sockaddr_in to; } calm_flow[CALM_FLOWS];   /* (filled by the senders under the lock) */
static int calm_flows;
static SRWLOCK calm_lock = SRWLOCK_INIT;
static volatile LONG64 calm_last;
static volatile LONG calm_started;

static struct {
    DWORD (WINAPI *open)(DWORD, PVOID, PDWORD, PHANDLE);
    DWORD (WINAPI *close)(HANDLE, PVOID);
    DWORD (WINAPI *list)(HANDLE, PVOID, PWLAN_INTERFACE_INFO_LIST *);
    DWORD (WINAPI *set)(HANDLE, const GUID *, WLAN_INTF_OPCODE, DWORD, const PVOID, PVOID);
    void (WINAPI *free)(PVOID);
} calm_wl;
static struct {
    BOOL (WINAPI *create)(const void *, PHANDLE);
    BOOL (WINAPI *close)(HANDLE);
    BOOL (WINAPI *add)(HANDLE, SOCKET, struct sockaddr *, int, DWORD, UINT32 *);
} calm_qo;
#define CALM_GET(f, m, name) (*(FARPROC *)&(f) = GetProcAddress(m, name))

static HANDLE calm_wifi;      /* (the settings last as long as it is open) */
static void calm_wifi_on(int again) {
    static int lib;      /* 1: there; -1: not (no Wi-Fi service on this Windows) */
    if (!lib) {
        HMODULE m = LoadLibraryExW(L"wlanapi.dll", NULL, LOAD_LIBRARY_SEARCH_SYSTEM32);
        lib = m && CALM_GET(calm_wl.open, m, "WlanOpenHandle") && CALM_GET(calm_wl.close, m, "WlanCloseHandle") && CALM_GET(calm_wl.list, m, "WlanEnumInterfaces") &&
              CALM_GET(calm_wl.set, m, "WlanSetInterface") && CALM_GET(calm_wl.free, m, "WlanFreeMemory") ? 1 : -1;
    }
    if (lib < 0) return;
    DWORD ver = 0;
    if (!calm_wifi && calm_wl.open(2, NULL, &ver, &calm_wifi) != ERROR_SUCCESS) { calm_wifi = NULL; return; }
    PWLAN_INTERFACE_INFO_LIST l = NULL;
    if (calm_wl.list(calm_wifi, NULL, &l) != ERROR_SUCCESS || !l) return;
    for (DWORD i = 0; i < l->dwNumberOfItems; i++) {
        if (l->InterfaceInfo[i].isState != wlan_interface_state_connected) continue;
        BOOL on = TRUE, off = FALSE;
        DWORD s = calm_wl.set(calm_wifi, &l->InterfaceInfo[i].InterfaceGuid, wlan_intf_opcode_media_streaming_mode, sizeof on, &on, NULL);
        DWORD b = calm_wl.set(calm_wifi, &l->InterfaceInfo[i].InterfaceGuid, wlan_intf_opcode_background_scan_enabled, sizeof off, &off, NULL);
        if (!again) fprintf(stderr, "[net] calm: Wi-Fi adapter %lu: streaming mode %s (%lu), no background scan %s (%lu)\n", i + 1,
                            s ? "refused" : "on", s, b ? "refused" : "on", b);
    }
    calm_wl.free(l);
}
static void calm_wifi_off(void) { if (calm_wifi) { calm_wl.close(calm_wifi, NULL); calm_wifi = NULL; } }

static HANDLE calm_qos;       /* (its flows end with it) */
static int calm_marked;
static void calm_qos_more(void) {
    static int lib;
    if (!lib) {
        HMODULE m = LoadLibraryExW(L"qwave.dll", NULL, LOAD_LIBRARY_SEARCH_SYSTEM32);
        lib = m && CALM_GET(calm_qo.create, m, "QOSCreateHandle") && CALM_GET(calm_qo.close, m, "QOSCloseHandle") && CALM_GET(calm_qo.add, m, "QOSAddSocketToFlow") ? 1 : -1;
    }
    if (lib < 0) return;
    struct { USHORT major, minor; } v = {1, 0};
    if (!calm_qos && !calm_qo.create(&v, &calm_qos)) {
        calm_qos = NULL; lib = -1;
        fprintf(stderr, "[net] calm: no priority marks (error %lu)\n", GetLastError());
        return;
    }
    for (;;) {
        uintptr_t s = 0; struct sockaddr_in to = {0};
        AcquireSRWLockShared(&calm_lock);
        int more = calm_marked < calm_flows;
        if (more) { s = calm_flow[calm_marked].sock; to = calm_flow[calm_marked].to; }
        ReleaseSRWLockShared(&calm_lock);
        if (!more) return;
        calm_marked++;
        UINT32 id = 0;
        BOOL ok = calm_qo.add(calm_qos, (SOCKET)s, (struct sockaddr *)&to, 3, 2, &id);   /* (qos2.h: QOSTrafficTypeAudioVideo, QOS_NON_ADAPTIVE_FLOW) */
        fprintf(stderr, "[net] calm: messages to player or relay %d %s (%lu)\n", calm_marked, ok ? "marked as video" : "not marked", ok ? 0 : GetLastError());
    }
}

static int calm_bits(void) {
    static int v = -1;
    if (v < 0) { const char *e = getenv("SSBU_NET_CALM"); v = e && *e ? atoi(e) & 3 : 0; }
    return v;
}
static DWORD WINAPI calm_main(LPVOID unused) {
    (void)unused;
    int on = 0;
    for (unsigned t = 0;; t++, Sleep(500)) {
        int busy = (LONG64)GetTickCount64() - calm_last < CALM_IDLE_MS;
        if (busy) {
            if ((calm_bits() & 1) && (!on || t % 60 == 0)) calm_wifi_on(on);   /* (again every 30 s: an adapter that connected anew) */
            if (calm_bits() & 2) calm_qos_more();
        } else if (on) {
            calm_wifi_off();
            if (calm_qos) { calm_qo.close(calm_qos); calm_qos = NULL; }
            AcquireSRWLockExclusive(&calm_lock);
            calm_flows = 0;
            ReleaseSRWLockExclusive(&calm_lock);
            calm_marked = 0;
            fprintf(stderr, "[net] calm: off, no messages for %d s\n", CALM_IDLE_MS / 1000);
        }
        on = busy;
    }
}
/* A message of a match goes from this UDP socket to this struct sockaddr_in. Cheap; any thread. */
static void net_calm_note(uintptr_t sock, const void *to) {
    if (!calm_bits()) return;
    const struct sockaddr_in *a = to;
    InterlockedExchange64(&calm_last, (LONG64)GetTickCount64());
    AcquireSRWLockShared(&calm_lock);
    int known = calm_flows == CALM_FLOWS;
    for (int i = 0; i < calm_flows && !known; i++)
        known = calm_flow[i].sock == sock && calm_flow[i].to.sin_addr.s_addr == a->sin_addr.s_addr && calm_flow[i].to.sin_port == a->sin_port;
    ReleaseSRWLockShared(&calm_lock);
    if (!known) {
        AcquireSRWLockExclusive(&calm_lock);
        if (calm_flows < CALM_FLOWS) { calm_flow[calm_flows].sock = sock; calm_flow[calm_flows].to = *a; calm_flows++; }   /* (two threads at once: marked twice, harmless) */
        ReleaseSRWLockExclusive(&calm_lock);
    }
    if (!InterlockedExchange(&calm_started, 1)) {
        HANDLE h = CreateThread(NULL, 0, calm_main, NULL, 0, NULL);
        if (h) CloseHandle(h);
    }
}
#endif
#endif
