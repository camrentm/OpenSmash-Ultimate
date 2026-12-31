/* What the game calls the place where its rooms are, in the texts that send a player there: the side bar's Local Wireless is
 * named Rooms where the mods' step has renamed it (tools/menu_level.py add_rooms), and keeps the game's name everywhere else.
 * A header of its own so that a test can have the same code. Only gpu_menu.c needs it; ui_locale.h comes before it.
 *
 * The step says what it made in dump/mods/menu_button/made.txt (tools/mods.py menu_button): a line for each file, and "#$ " and
 * why where Local Wireless had to stay. It is written again before a start that changes anything, on both routes the files take. A step that
 * stopped after that file (a full drive) leaves the game's own menu beside it: then this says Rooms and the side bar does not. */
#pragma once
#define ROOMS_BAR "ui/layout/menu/pallet_menu/pallet_menu/layout.arc"   /* (tools/menu_level.py BAR_LAYOUT) */

/* Whether made.txt at `path` says that the side bar was made with Rooms in it. */
static int rooms_made(const char *path) {
    FILE *f = fopen(path, "r");
    if (!f) return 0;
    char line[600];
    int bar = 0, kept = 0, whole = 1;   /* (whole: `line` begins a line, and is not more of a long one) */
    while (fgets(line, sizeof line, f)) {
        const int begins = whole;
        whole = strchr(line, '\n') != NULL;
        line[strcspn(line, "\r\n")] = 0;
        if (!begins) continue;
        bar |= !strcmp(line, ROOMS_BAR);
        kept |= !strncmp(line, "#$ ", 3);
    }
    fclose(f);
    return bar && !kept;
}

/* The place's name in the menu's language. The switches are the ones that rename it (tools/mods.py menu_level_wanted). */
static const char *rooms_name(void) {
    static volatile int renamed = -1;   /* (asked from the game's thread too: both would find the same) */
    if (renamed < 0) {
        const char *shop = getenv("SSBU_SHOP_MENU"), *level = getenv("SSBU_MENU_LEVEL");
        char path[600];
        snprintf(path, sizeof path, "%s/../mods/menu_button/made.txt", rt_data_dir ? rt_data_dir : ".");
        renamed = shop && *shop == '1' && level && (*level == '1' || !strcmp(level, "plate")) && rooms_made(path);
        fprintf(stderr, "[menu] the messages call the side bar's rooms %s\n", renamed ? "Rooms" : "Local Wireless");
    }
    return ui_text(renamed ? "Rooms" : "Local Wireless");
}

/* `source` in the menu's language with the place's name for each {0}. A text with printf's marks keeps them: the name has none. */
static const char *rooms_text(char *out, size_t size, const char *source) {
    const char *s = ui_text(source), *name = NULL;
    size_t n = 0;
    while (*s && n + 1 < size) {
        if (strncmp(s, "{0}", 3)) { out[n++] = *s++; continue; }
        if (!name) name = rooms_name();
        for (const char *c = name; *c && n + 1 < size; c++) out[n++] = *c;
        s += 3;
    }
    out[n] = 0;
    return out;
}
