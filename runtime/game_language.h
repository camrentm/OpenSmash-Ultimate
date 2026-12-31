/* The game's language as this start has it (hle_env.c, which includes this; tools/dev/langsavetest.c does too): the one the
 * game is given, the one its save is read with (hle_fs.c), and one picked in the game's own Options > Language. */
#pragma once
#include <stdio.h>
#include <stdlib.h>
#include <string.h>

#include "display.h"
#include "host.h"
#include "language.h"
#include "settings.h"

/* The game's language: SSBU_LANGUAGE, else display.ini's language (the settings menu writes it;
 * auto or missing: the system's), else the system's display language - Windows' user interface
 * language (not its regional format), or LANG / LC_ALL elsewhere. Asked once; logged once. */
static u64 desired_code;
static const char *desired_name;      /* desired_code, as the text it is */
static const char *volatile chosen_language;   /* the pick when SSBU_LANGUAGE or display.ini named a language the game has */
static BOOL CALLBACK find_language(PINIT_ONCE once, PVOID param, PVOID *ctx) {
    (void)once; (void)param; (void)ctx;
    char name[96] = "", from[32] = "SSBU_LANGUAGE";
    const char *env = getenv("SSBU_LANGUAGE");
    int chosen = 1;
    if (env && *env && _stricmp(env, "auto")) snprintf(name, sizeof name, "%s", env);
    else if (settings_ini_get(display_ini_path(), NULL, "language", name, sizeof name) && name[0] && _stricmp(name, "auto"))
        snprintf(from, sizeof from, "display.ini");
    else {
        chosen = 0;
        name[0] = 0;
        snprintf(from, sizeof from, "the system");
#ifdef _WIN32
        wchar_t list[256];
        ULONG count = 0, size = sizeof list / sizeof *list;
        if (GetUserPreferredUILanguages(MUI_LANGUAGE_NAME, &count, list, &size) && count > 0)
            WideCharToMultiByte(CP_UTF8, 0, list, -1, name, sizeof name, NULL, NULL);
#else
        const char *l = getenv("LC_ALL");
        if (!l || !*l) l = getenv("LANG");
        if (l) snprintf(name, sizeof name, "%s", l);
#endif
    }
    const char *pick = language_pick(name);
    u64 v = 0;
    memcpy(&v, pick, strlen(pick));
    fprintf(stderr, "[env] the game's language: %s (from %s, \"%s\")\n", pick, from, name);
    if (chosen && language_known(name)) chosen_language = pick;   /* (a typo is not a choice: the save keeps its own) */
    desired_code = v;
    desired_name = pick;
    return TRUE;
}
/* (asked by the game's thread and by the save's reader: worked out once, InitOnce) */
static u64 desired_language(void) {
    static INIT_ONCE once = INIT_ONCE_STATIC_INIT;
    InitOnceExecuteOnce(&once, find_language, NULL, NULL);
    return desired_code;
}
/* (hle_fs.c) The text language the game's system save should hold: the one the player chose
 * (SSBU_LANGUAGE, or display.ini's language when it is not auto), as the save keeps it
 * (language.h); -1 when none was chosen, and the save's own stays (as on the console). */
int save_language_wanted(const char **code) {
    desired_language();
    if (code) *code = chosen_language;
    return chosen_language ? language_save_value(chosen_language) : -1;
}
/* (hle_fs.c) The text language a save the game makes now will hold: that of the language the game is given. */
int save_language_new(const char **code) {
    desired_language();
    *code = desired_name;
    return language_save_value(desired_name);
}
/* (hle_fs.c, the save's commit) The game's save has another text language than the game had: Options > Language does that, then
 * asks to be started again. The newest choice counts, so a language fixed in display.ini becomes the picked one; before this the next
 * start read the save with the old one again and nothing had happened. display.ini is read anew here, as the launcher or the
 * settings menu may have changed it since the start. auto stays: with it the save's own language counts. So does another
 * region of the same language (en-GB): the save has no region. For the same reason a new language gets its plain code (es, not es-419). */
void save_language_picked(int value) {
    const char *env = getenv("SSBU_LANGUAGE"), *code = language_from_save(value);
    char was[96] = "";
    desired_language();
    if (!code) {
        fprintf(stderr, "[env] the save's text language is now %d, which this port does not know: display.ini stays as it is\n", value);
        return;
    }
    if (env && *env && _stricmp(env, "auto")) {
        fprintf(stderr, "[env] %s was picked in the game's Options > Language, but SSBU_LANGUAGE=%s is set and wins at every start\n", code, env);
        return;
    }
    int fixed = settings_ini_get(display_ini_path(), NULL, "language", was, sizeof was) && language_known(was);
    if (fixed && language_save_value(language_pick(was)) != value && !settings_ini_set(display_ini_path(), NULL, "language", code)) {
        fprintf(stderr, "[env] %s was picked in the game's Options > Language, but display.ini could not be written: it stays %s\n", code, was);
        return;
    }
    if (chosen_language) chosen_language = fixed ? code : NULL;   /* (the save may be read once more before the game is started again) */
    if (!fixed) fprintf(stderr, "[env] %s was picked in the game's Options > Language (display.ini names no language: the save's counts)\n", code);
    else fprintf(stderr, "[env] %s was picked in the game's Options > Language: display.ini's language is %s now (it was %s)\n", code,
                 language_save_value(language_pick(was)) != value ? code : was, was);
}
