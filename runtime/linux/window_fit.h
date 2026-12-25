/* The windowed window made to fit the screen it opens on, before SDL makes it (window.c).
 *
 * SDL centres a window larger than the screen all the same: 1920x1080 on a 1280x800 screen went to -319,-120, its
 * title bar out of reach (measured under openbox). Windows (gpu_display.c) and macOS (macos/window.m) fit it too.
 *
 * Plain C without SDL: tests/test_window_fit.py builds it anywhere. */
#pragma once

/* Room for the title bar, which SDL's usable area does not leave out and no window has before it is shown: the
 * macOS window's number. None in gamescope (a Steam Deck's Gaming Mode), which draws no title bars. */
#define WINDOW_FIT_TITLE 48

/* *w x *h in the same shape, no larger than the usable area less `title` lines. 1: it was made smaller; 0: it fits,
 * or the area makes no sense, and nothing is changed. */
static int window_fit(int *w, int *h, int usable_w, int usable_h, int title) {
    int room_w = usable_w, room_h = usable_h - title;
    if (*w <= 0 || *h <= 0 || room_w <= 0 || room_h <= 0 || (*w <= room_w && *h <= room_h)) return 0;
    double by_w = (double)room_w / *w, by_h = (double)room_h / *h;
    if (by_w < by_h) { *h = (int)(*h * by_w + 0.5); *w = room_w; }
    else { *w = (int)(*w * by_h + 0.5); *h = room_h; }
    if (*w < 1) *w = 1;
    if (*h < 1) *h = 1;
    return 1;
}
