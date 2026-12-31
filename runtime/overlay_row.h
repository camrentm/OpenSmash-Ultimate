/* The frame rate outside a match (gpu_overlay.c, macos/gpu_metal_overlay.m: included there after their text and rect):
 * one row along the picture's bottom edge, "60.0 FPS  16.7 ms" and the connection, and with the details on (F2) the pads
 * that were found, before it: who has a pad that does nothing never gets to a match. The panel of a match, at the top left,
 * would lie on the title of the game's screens and on the NEWS tab.
 *
 * Why there: in pictures of the main menu, of two of its rows and of Options > Smash the lowest letters of the help line
 * end at 1047 to 1049 of 1080, and the black band under them is empty down to the edge. The OK button begins 1255 from
 * the left, so the row ends before it. In a match the players' damage is down there, so there the panel stays where it
 * was. The select screens were not measured. */
#pragma once

#define ROW_RIGHT 280   /* how far right of the middle the row may go (1080p pixels: 1240 of 1920) */

int game_fight_on(void);      /* (hle_fight_test.c) */
int game_fight_stale(void);   /* (a match left from its pause menu: the flag is still set, the menus are up) */
void net_status(char *out, size_t n);
static int hud_in_match(void) { return game_fight_on() && !game_fight_stale(); }

/* The lines of a text as one, at most `columns` wide ("..." at the end when it is cut). */
static void row_join(char *out, size_t size, const char *lines, int columns) {
    size_t n = 0, cut = 0;
    int at = 0;
    out[0] = 0;
    if (columns < 4 || size < 8) return;
    while (*lines) {
        const char *from = lines;
        unsigned c = ui_utf8_next(&lines);
        size_t bytes = c == '\n' ? 3 : (size_t)(lines - from);
        int wide = c == '\n' ? 3 : ui_columns(c);
        if (at + wide > columns || n + bytes + 4 > size) { memcpy(out + cut, "...", 4); return; }
        memcpy(out + n, c == '\n' ? "   " : from, bytes);
        n += bytes;
        at += wide;
        if (at <= columns - 3) cut = n;
    }
    out[n] = 0;
}

/* detail: the renderer's, whose last line is the pads when the details are on. */
static void hud_row(const char *detail, double fps, double ms, unsigned fps_color, float w, float h) {
    static char net[512];
    static u64 next;
    u64 t = GetTickCount64();
    if (t >= next) { next = t + 500; net_status(net, sizeof net); }   /* (twice a second, as the renderers ask for the panel) */
    char line[64], more[512], said[800];
    const char *pads = detail ? strstr(detail, "\npads: ") : NULL;
    snprintf(said, sizeof said, "%s%s%s", pads ? pads + 1 : "", pads && net[0] ? "\n" : "", net);
    int first = snprintf(line, sizeof line, "%5.1f FPS  %5.1f ms", fps, ms);
    float right = w / 2 + ROW_RIGHT * h / 1080, y = h - TEXT_H;
    row_join(more, sizeof more, said, (int)((right - 16) / TEXT_W) - first - 3);
    int wide = first + (more[0] ? 3 + ui_text_columns(more) : 0);
    rect(0, y, (float)(wide * TEXT_W + 16), TEXT_H, OVL_RGBA(0, 0, 0, 150));
    text(8, y, fps_color, line);
    if (more[0]) text(8 + (float)((first + 3) * TEXT_W), y, OVL_RGBA(210, 225, 255, 255), more);
}
