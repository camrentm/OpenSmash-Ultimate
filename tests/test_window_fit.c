/* (tests/test_window_fit.py) runtime/linux/window_fit.h from a command line. With -DWITH_SDL also a window made as
 * runtime/linux/window.c makes it, on the screen there is. */
#include "../runtime/linux/window_fit.h"
#include <stdio.h>
#include <stdlib.h>
#include <string.h>
#ifdef WITH_SDL
#include <SDL.h>
#endif

int main(int argc, char **argv) {
    if (argc == 7 && !strcmp(argv[1], "fit")) {   /* <width> <height> <usable width> <usable height> <title bar> */
        int w = atoi(argv[2]), h = atoi(argv[3]);
        int smaller = window_fit(&w, &h, atoi(argv[4]), atoi(argv[5]), atoi(argv[6]));
        printf("%d %d %d\n", smaller, w, h);
        return 0;
    }
#ifdef WITH_SDL
    if (argc == 5 && !strcmp(argv[1], "window")) {   /* <width> <height> <fit it: 1> -> its place, size and frame */
        int w = atoi(argv[2]), h = atoi(argv[3]), x, y, top = 0, left = 0, bottom = 0, right = 0;
        SDL_Rect a;
        if (SDL_Init(SDL_INIT_VIDEO) || SDL_GetDisplayUsableBounds(0, &a)) { fprintf(stderr, "%s\n", SDL_GetError()); return 1; }
        if (atoi(argv[4])) window_fit(&w, &h, a.w, a.h, WINDOW_FIT_TITLE);
        SDL_Window *window = SDL_CreateWindow("window_fit", SDL_WINDOWPOS_CENTERED, SDL_WINDOWPOS_CENTERED, w, h,
                                              SDL_WINDOW_RESIZABLE | SDL_WINDOW_ALLOW_HIGHDPI);
        if (!window) { fprintf(stderr, "%s\n", SDL_GetError()); return 1; }
        for (Uint32 until = SDL_GetTicks() + 1000; SDL_GetTicks() < until; SDL_Delay(10)) SDL_PumpEvents();
        SDL_GetWindowPosition(window, &x, &y);
        SDL_GetWindowSize(window, &w, &h);
        SDL_GetWindowBordersSize(window, &top, &left, &bottom, &right);
        printf("screen %dx%d window %d,%d %dx%d title %d top %d\n", a.w, a.h, x, y, w, h, top, y - top);
        SDL_Quit();
        return 0;
    }
#endif
    fprintf(stderr, "usage: test_window_fit fit|window ...\n");
    return 2;
}
