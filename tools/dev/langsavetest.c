/* Offline checks of runtime/game_language.h: a language picked in the game's own Options > Language, and display.ini. Built with
 * runtime/hle_settings.c and run by tests/test_language.py, in a folder of its own with a display.ini or without.
 *
 *   langsavetest [VALUE] [INI]   the start (what the save is read with), then VALUE picked, with INI put into display.ini's language
 *                                before it, as the launcher does beside the game: "WANTED CODE" before and after it, a line each */
#define _CRT_SECURE_NO_WARNINGS
#include "../../runtime/game_language.h"

const char *display_ini_path(void) { return "display.ini"; }
/* (what hle_settings.c reaches outside itself, for parts not used here) */
const char *rt_exe_path(void) { return ""; }
void perf_session_clean_exit(void) {}

static void say(void) {
    const char *code = NULL;
    int want = save_language_wanted(&code);
    printf("%d %s\n", want, code ? code : "-");
}
int main(int argc, char **argv) {
    say();
    if (argc > 2) settings_ini_set(display_ini_path(), NULL, "language", argv[2]);
    if (argc > 1) save_language_picked(atoi(argv[1]));
    say();
    return 0;
}
