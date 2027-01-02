/* The fighters Random can be, over a fighter select (hle_random_pool.c; gpu_random.h SetRandom), a part of gpu_random.c: the tag that
 * says which button opens it, and the page, laid out as the fighter select itself: the same tiles in the same places, and under them, where the players' panels are,
 * how it is drawn and who is on. All it can ever look like is in one
 * picture, drawn once: each fighter on and off, the cursor's frame, the two rows of settings in each of their states, the digits. A press only puts other parts of it on the
 * screen, so it shows at once. The pictures and letters are the player's own game's. */
/* One black slab, as the stage select's, carries the tiles and, in its red foot, two settings beside each other; the count is a tab on its top edge */
enum { RAND_W = 1920, RAND_PAGE_H = 1080, RAND_CELL_W = 146, RAND_CELL_H = 83, RAND_GRID_Y = 191, RAND_GRID_H = 7 * RAND_CELL_H + 3,
       RAND_FRAME = 8,             /* (the cursor's frame is so much wider on each side) */
       RAND_ROW_W = 880, RAND_ROW_H = 60, RAND_ROW_X = 962 - RAND_ROW_W, RAND_ROW_Y = 822, RAND_ROW_STEP = RAND_ROW_W - 4,   /* (beside each other) */
       RAND_LEAN = 24, RAND_ROW_LOOKS = 13,   /* what they can look like (random_row), two beside each other in the picture */
       RAND_PLATE_X = 55, RAND_PLATE_W = 1920 - 2 * RAND_PLATE_X, RAND_PLATE_Y = 162, RAND_PLATE_H = 748, RAND_FOOT_Y = 799, RAND_RIM = 5, RAND_CUT = 24,
       RAND_TAB_X = 1416, RAND_TAB_W = 416, RAND_TAB_H = 48, RAND_COUNT_Y = RAND_PLATE_Y - RAND_TAB_H - 4, RAND_COUNT_H = 56, RAND_COUNT_RIGHT = 1792,
       RAND_BAR_Y = 1000, RAND_SAY_AT_Y = 1010, RAND_SAY_AT_X = 460,
       RAND_OFF_Y = RAND_PAGE_H + 2, RAND_ROWS_Y = RAND_OFF_Y + RAND_GRID_H + 2, RAND_ROWS_STEP = RAND_ROW_H + 2 * RAND_FRAME + 2,   /* what the page needs, in the picture under it */
       RAND_FRAME_Y = RAND_ROWS_Y + RAND_ROWS_STEP * ((RAND_ROW_LOOKS + 1) / 2), RAND_TAG_X = 450, RAND_TAG_ROOM_Y = 104, RAND_TAG_W = 372, RAND_BLACK_X = 940, RAND_DIGIT_X = 1000, RAND_DIGIT_W = 25, RAND_DIGIT_H = 50,
       RAND_SAY_Y = RAND_FRAME_Y + RAND_CELL_H + 2 * RAND_FRAME + 4, RAND_SAYS = 7, RAND_SAY_W = 1000, RAND_SAY_H = 60,
       RAND_H = RAND_SAY_Y + RAND_SAY_H * RAND_SAYS,
       RAND_IN_MS = 130, RAND_OUT_MS = 100 };
#define RANDOM_VERSION 0x5ED00000u
static struct {                     /* (page_lock) */
    SetRandom want, has[2];
    SetRandomNow now, next;         /* next: what now is to be once the picture of `want` is drawn */
    float want_k, k[2];
    u8 *px[2];
    int w[2], h[2], front, used, bad, tag, open;
    unsigned version, made[2];
    ULONGLONG seen, open_at;
    float from;                     /* how far it was open (0 to 1) at open_at, when it last began to open or close */
} random_page = {.front = -1, .used = -1};

static void random_free(void) {     /* (page_lock held) */
    free(random_page.px[0]); free(random_page.px[1]);
    random_page.px[0] = random_page.px[1] = NULL;
    random_page.front = random_page.used = -1;
}
/* A piece of the picture, drawn on a canvas of its own: a shape looks at every dot of its canvas */
typedef struct { GuiCanvas c; GuiAt at; int x, y; } RandomPiece;
static int random_begin(RandomPiece *p, float k, float x, float y, float w, float h) {
    p->x = (int)floorf(x * k); p->y = (int)floorf(y * k);
    p->c = (GuiCanvas){NULL, (int)ceilf(w * k), (int)ceilf(h * k)};
    p->c.px = calloc((size_t)p->c.w * (size_t)p->c.h, 8);
    p->at = (GuiAt){k, 0, 0, k, 0, 0};
    return p->c.px != NULL;
}
static void random_end(RandomPiece *p, u8 *px, int w, int h) {
    for (int y = 0; y < p->c.h && p->y + y < h; y++) for (int x = 0; x < p->c.w && p->x + x < w; x++) {
        const u16 *from = p->c.px + ((size_t)y * (size_t)p->c.w + (size_t)x) * 4;
        u8 *to = px + ((size_t)(p->y + y) * (size_t)w + (size_t)(p->x + x)) * 4;
        for (int j = 0; j < 3; j++) to[j] = gui_shown[from[j] >> 4];
        to[3] = (u8)(from[3] >> 8);
    }
    free(p->c.px);
}
static void random_box(const GuiCanvas *c, GuiAt at, unsigned rgb, float x, float y, float w, float h, float r) {   /* with round corners */
    float xy[2 * 4 * 7];
    int n = 0;
    for (int corner = 0; corner < 4; corner++) for (int i = 0; i < 7; i++) {
        float a = 1.5707963f * ((float)corner + (float)i / 6), cx = corner == 0 || corner == 3 ? x + w - r : x + r, cy = corner < 2 ? y + h - r : y + r;
        xy[n++] = cx + r * cosf(a); xy[n++] = cy + r * sinf(a);
    }
    shape(c, at, xy, n / 2, rgb);
}
/* The fighter select's tile, its ground as pale as there (tint: 0 in the middle, 1 in the corners); off: without its colours, and dark */
static void random_cell(const GuiCanvas *c, GuiAt at, const GuiTex *t, const char *name, int on, float tint) {
    at = gui_in(at, RAND_CELL_W / 2.0f, RAND_CELL_H / 2.0f, 0, RAND_CELL_W / 144.0f, -RAND_CELL_H / 82.0f);
    gui_flat(c, at, -72, -41, 72, 41, 0, 0, 0, 1);
    gui_flat(c, at, -71, -40, 71, 40, 0.76f - 0.33f * tint, 0.52f + 0.24f * tint, 0.04f + 0.56f * tint, 1);
    if (t) gui_fill(c, t, at, 142, 80, 1.64f, 0, 1, 1);
    char up[64], *cut = NULL;
    size_t n = 0;
    for (const char *p = page_named(name ? name : ""); *p && n < sizeof up - 1; p++) up[n++] = (char)((*p >= 'a' && *p <= 'z') || *p == '\xA9' ? *p - 32 : *p);
    up[n] = 0;
    if (!on) for (size_t i = 0; i < (size_t)c->w * (size_t)c->h; i++) {
        u16 *p = c->px + i * 4;
        unsigned grey = (p[0] * 3u + p[1] * 6u + p[2]) / 10;
        for (int j = 0; j < 3; j++) p[j] = (u16)((grey * 7 + p[j]) / 8 * 12 / 100);
    }
    if (gui_text_wide(up, 18, 0) > 151)
        for (char *p = up; *p; p++) if (*p == ' ' && (!cut || abs((int)(p - up) - (int)n / 2) < abs((int)(cut - up) - (int)n / 2))) cut = p;
    unsigned ink = on ? 0xFFFFFF : 0x808080;
    if (cut) { *cut = 0; gui_text(c, at, 0, -12, 18, 134, TEXT_MIDDLE | TEXT_EDGE, ink, 1, up); }
    gui_text(c, at, 0, -30, 18, 134, TEXT_MIDDLE | TEXT_EDGE, ink, 1, cut ? cut + 1 : up);
}
static void random_ring(const GuiCanvas *c, GuiAt at, unsigned rgb, float d, float e, float w, float h) {   /* a frame e thick, d in from w x h */
    #define SIDE(...) SHAPE(c, at, rgb, __VA_ARGS__)
    SIDE(d, d, w - d, d, w - d, d + e, d, d + e); SIDE(d, h - d - e, w - d, h - d - e, w - d, h - d, d, h - d);
    SIDE(d, d + e, d + e, d + e, d + e, h - d - e, d, h - d - e); SIDE(w - d - e, d + e, w - d, d + e, w - d, h - d - e, w - d - e, h - d - e);
    #undef SIDE
}
static void random_frame(const GuiCanvas *c, GuiAt at, float w, float h) {   /* the cursor, as the stage select's: a red frame with a pale inner line, clear inside */
    random_ring(c, at, 0xFF3040, 0, 8, w, h);
    random_ring(c, at, 0xFFE2E2, 8, 2, w, h);
}
/* A stripe from the top y0 to y1, lean further left there, drawn as far as it lies between l and r and above the cut corner x + y = corner */
static void random_stripe(const GuiCanvas *c, GuiAt at, unsigned rgb, float x, float wide, float lean, float y0, float y1, float l, float r, float corner) {
    const float cuts[3][3] = {{-1, 0, -l}, {1, 0, r}, {1, 1, corner}};
    float xy[24] = {x + lean, y0, x + lean + wide, y0, x + wide, y1, x, y1}, out[24];
    int n = 4;
    for (int j = 0; j < 3; j++) {
        int m = 0;
        for (int i = 0; i < n; i++) {
            const float *p = xy + 2 * i, *q = xy + 2 * ((i + 1) % n);
            float dp = cuts[j][0] * p[0] + cuts[j][1] * p[1] - cuts[j][2], dq = cuts[j][0] * q[0] + cuts[j][1] * q[1] - cuts[j][2];
            if (dp <= 0) { out[2 * m] = p[0]; out[2 * m++ + 1] = p[1]; }
            if ((dp < 0 && dq > 0) || (dp > 0 && dq < 0)) { float t = dp / (dp - dq); out[2 * m] = p[0] + (q[0] - p[0]) * t; out[2 * m++ + 1] = p[1] + (q[1] - p[1]) * t; }
        }
        n = m;                      /* (each cut adds one corner at most: 7 of the 12 there is room for) */
        memcpy(xy, out, sizeof *xy * 2 * (size_t)n);
    }
    if (n >= 3) shape(c, at, xy, n, rgb);
}
/* What the tiles and the rows lie on: the stage select's black slab on its red shadow, two corners cut, the foot red, with stripes; on its top edge the tab of the count */
static void random_plate(const GuiCanvas *c, GuiAt at, float x, float y, float w, float h) {
    for (int i = 0; i < 2; i++) {
        float d = i ? 0 : 12, e = RAND_CUT, l = x + d, t = y + d, r = x + w + d, b = y + h + d;
        SHAPE(c, at, i ? 0x000000 : 0x8E000B, l + e, t, r, t, r, b - e, r - e, b, l, b, l, t + e);
    }
    float l = x + RAND_RIM, r = x + w - RAND_RIM, b = y + h - RAND_RIM, e = RAND_CUT - RAND_RIM * 0.59f;
    const float lean = 0.4f * (b - RAND_FOOT_Y);
    SHAPE(c, at, 0x8E000B, l, RAND_FOOT_Y, r, RAND_FOOT_Y, r, b - e, r - e, b, l, b);
    for (float s = l - lean; s < r; s += 30) random_stripe(c, at, 0x9C0A14, s, 11, lean, RAND_FOOT_Y, b, l, r, r + b - e);
    SHAPE(c, at, 0xD0101C, l, RAND_FOOT_Y, r, RAND_FOOT_Y, r, RAND_FOOT_Y + 2, l, RAND_FOOT_Y + 2);
    SHAPE(c, at, 0x000000, RAND_TAB_X, y + 1, RAND_TAB_X + 26, y - RAND_TAB_H, RAND_TAB_X + RAND_TAB_W - 26, y - RAND_TAB_H, RAND_TAB_X + RAND_TAB_W, y + 1);
}
/* The two settings, shaped as the game's own have them (Rules, Options) in this page's red, black and yellow: what it is on a ground of
 * stripes, then what it says, or its two buttons. Every piece leans as those rows' label ends do, RAND_LEAN across the height, the top
 * further right. The cursor is only ever a frame of gold, and white letters with an edge; how it is now is a button's ground and its lamp.
 * (The frame lies outside RAND_ROW_W x RAND_ROW_H, which begins at 0, 0.) */
static void random_quad(const GuiCanvas *c, GuiAt at, unsigned rgb, float l, float r, float y0, float y1) {   /* l, r: where it is at half the height */
    const float a = RAND_LEAN * (0.5f - y0 / RAND_ROW_H), b = RAND_LEAN * (0.5f - y1 / RAND_ROW_H);
    SHAPE(c, at, rgb, l + a, y0, r + a, y0, r + b, y1, l + b, y1);
}
#define SLANT 1.08f                 /* how much wider an edge is across than it is thick */
static void random_gold(const GuiCanvas *c, GuiAt at, float l, float r) {   /* the settings' cursor round l to r, darker to the left, and its black edge */
    const float f = RAND_FRAME, h = RAND_ROW_H, from = l - f * SLANT, to = r + f * SLANT;
    for (int i = 0; i < 16; i++)
        random_quad(c, at, (unsigned)(0xC8 + 0x37 * i / 15) << 16 | (unsigned)(0x78 + 0x68 * i / 15) << 8 | 0x08, from + (to - from) * (float)i / 16, to, -f, h + f);
    random_quad(c, at, 0x000000, l - 3 * SLANT, r + 3 * SLANT, -3, h + 3);
}
/* look 0 to 3: the kind of random, + 1 chosen, + 2 true random; from 4 on all fighters with its two buttons, + 1 or 2: the cursor is on the
 * first or the second, + 3 or 6: that is how it is */
static void random_row(const GuiCanvas *c, GuiAt at, int look) {
    const int buttons = look >= 4, chosen = !buttons && look & 1, cursor = buttons ? (look - 4) % 3 - 1 : -1, lit = buttons ? (look - 4) / 3 - 1 : -1;
    const float h = RAND_ROW_H, left = 16, right = RAND_ROW_W - 16, cut = left + (right - left) * (buttons ? 0.42f : 0.36f), gap = 20;
    const float e = chosen ? 0 : 2, l = left + e * SLANT, r = buttons ? cut - gap - e * SLANT : cut;
    if (chosen) random_gold(c, at, left, right);
    else random_quad(c, at, 0x000000, left, buttons ? cut - gap : right, 0, h);
    random_quad(c, at, 0x141414, l, r, e, h - e);
    for (float x = l + 7; x + 10 <= r; x += 12) random_quad(c, at, 0x242424, x, x + 5, e, h - e);
    gui_text(c, at, left + 36, h / 2 + 1, 34, cut - left - 70, TEXT_LEFT | (chosen ? TEXT_EDGE : 0), 0xFFFFFF, 1, buttons ? "All Fighters" : "Random Type");
    if (!buttons) {
        const float half = (cut + right) / 2;                  /* a toggle: both kinds in one piece, the side it is on yellow with its lamp */
        for (int i = 0; i < 2; i++) {
            const int is = !!(look & 2) == i;
            const float x0 = i ? half + 1.5f : cut + 2 * SLANT, x1 = i ? right - e * SLANT : half - 1.5f;
            random_quad(c, at, is ? 0xFFD21F : chosen ? 0xFFFFFF : 0xF4F1EC, x0, x1, e, h - e);
            random_quad(c, at, is ? 0xE0101C : 0xCDC8C0, x0 + 18, x0 + 27, 15, h - 15);
            gui_text(c, at, (x0 + x1) / 2 + 12, h / 2 + 1, 30, x1 - x0 - 66, TEXT_MIDDLE | (chosen && is ? TEXT_EDGE : 0), chosen && is ? 0xFFFFFF : is ? 0x1A1A1A : 0x3C3C3C, 1, i ? "True Random" : "Standard");
        }
        return;
    }
    for (int i = 0; i < 2; i++) {
        const float wide = (right - cut - gap) / 2, x0 = cut + (wide + gap) * (float)i, x1 = x0 + wide, b = cursor == i ? 0 : 2;
        if (cursor == i) random_gold(c, at, x0, x1);
        else random_quad(c, at, 0x000000, x0, x1, 0, h);
        random_quad(c, at, lit == i ? 0xFFD21F : cursor == i ? 0xFFFFFF : 0xF4F1EC, x0 + b * SLANT, x1 - b * SLANT, b, h - b);
        random_quad(c, at, lit == i ? 0xE0101C : 0xCDC8C0, x0 + 20, x0 + 29, 15, h - 15);      /* its lamp */
        gui_text(c, at, (x0 + x1) / 2 + 8, h / 2 + 1, 34, wide - 90, TEXT_MIDDLE | (cursor == i ? TEXT_EDGE : 0), cursor == i ? 0xFFFFFF : lit == i ? 0x1A1A1A : 0x3C3C3C, 1, i ? "Off" : "On");
    }
}
/* In an arena: a player, in the same pieces, as wide as there is room for so many. The one whose list is shown is yellow, in the cursor's gold */
static float random_tab_wide(int players) { float w = (RAND_PLATE_W - 2 * 27.0f) / (float)(players < 1 ? 1 : players); return w > 440 ? 440 : w; }
static void random_tab(const GuiCanvas *c, GuiAt at, const SetRandom *n, int i, int chosen) {
    const float wide = random_tab_wide(n->players), h = RAND_ROW_H, l = 16, r = wide - 16, e = chosen ? 0 : 2, mid = (l + r) / 2 + 6, room = r - l - 52;
    const int known = n->player[i].known;
    if (chosen) random_gold(c, at, l, r);
    else random_quad(c, at, 0x000000, l, r, 0, h);
    random_quad(c, at, chosen ? 0xFFD21F : known ? 0xF4F1EC : 0x8C8884, l + e * SLANT, r - e * SLANT, e, h - e);
    random_quad(c, at, chosen ? 0xE0101C : 0xCDC8C0, l + 16, l + 23, 13, h - 13);
    gui_text(c, at, mid, 22, 28, room, TEXT_MIDDLE | TEXT_BOLD, 0x1A1A1A, 1, n->player[i].name);
    gui_text(c, at, mid, 46, 19, room, TEXT_MIDDLE, 0x303030, 1, !known ? "Not shared" : n->player[i].sure ? "True Random" : "Standard");
}
#undef SLANT
static void random_hint(const GuiCanvas *c, GuiAt at, float *x, u32 key, const char *say) {
    gui_key(c, at, *x + 20, 26, 42, 1, key);
    gui_text(c, at, *x + 50, 27, 28, 0, TEXT_LEFT | TEXT_BOLD, 0xFFFFFF, 1, say);
    *x += 50 + gui_text_wide(say, 28, TEXT_BOLD) + 44;
}
/* As the fighter select has them, with its tile for Random after the last (left, top) */
static float random_grid_x(int i, int count) { float x, y; page_fighter_at(i, count + 1, &x, &y); return 960 + x / 144 * RAND_CELL_W - RAND_CELL_W / 2.0f; }
static float random_grid_y(int i, int count) { (void)count; return (float)(RAND_GRID_Y + RAND_CELL_H * (i / SET_RANDOM_COLUMNS)); }
static int random_picture(const SetRandom *n, float k, u8 *px, int w, int h) {
    static const char *const SAYS[RAND_SAYS] = {"Choose who Random can pick", "No repeats until everyone has been picked", "Equal chance for everyone, every time", "Turn every fighter on", "Turn every fighter off", "No one is on: anyone can be picked", "This player's game does not share a list"};
    RandomPiece p;
    #define PIECE(x, y, wide, high) if (!random_begin(&p, k, x, y, wide, high)) return 0; else
    #define END random_end(&p, px, w, h)
    /* the page: the fighter select's own ground and title, its tile for Random, the way back, the two panels */
    PIECE(0, 0, RAND_W, RAND_PAGE_H) {
        GuiAt up = {k, 0, 0, -k, 960 * k, 540 * k};
        SHAPE(&p.c, p.at, 0x000000, 0, 0, 1920, 0, 1920, 1080, 0, 1080);
        if (page_lay(LAY_BACK)) gui_draw(&p.c, LAY(LAY_BACK), NULL, up, 1);
        static const char *const PART[] = {"bg_mode_base", "bg_mask01"};
        if (page_lay(LAY_FIGHTERS)) for (int i = 0; i < 2; i++) gui_draw(&p.c, LAY(LAY_FIGHTERS), PART[i], up, 1);
        if (page_lay(LAY_TITLE)) {
            GuiAt at = gui_in(up, -303, 496, 0, 1, 1);
            gui_pose(LAY(LAY_TITLE), "chara_select_base_btn3_02_BlinkOff", 0);
            gui_pane(LAY(LAY_TITLE), "pic_arrow")->shown = 0;
            gui_draw(&p.c, LAY(LAY_TITLE), NULL, at, 1);
            gui_text(&p.c, at, 0, -1, 41, 560, TEXT_MIDDLE, 0x202020, 1, n->players ? "Random Lists" : "Random Fighters");
        }
        SHAPE(&p.c, p.at, 0xB1000E, 0, 0, 236, 0, 202, 70, 0, 70);
        gui_key(&p.c, p.at, 46, 35, 44, 1, 0xE0E1);
        gui_text(&p.c, p.at, 78, 36, 34, 120, TEXT_LEFT, 0xFFFFFF, 1, "Back");
        random_plate(&p.c, p.at, RAND_PLATE_X, RAND_PLATE_Y, RAND_PLATE_W, RAND_PLATE_H);
        SHAPE(&p.c, p.at, 0x0A0A0C, 0, RAND_BAR_Y, 1920, RAND_BAR_Y, 1920, 1080, 0, 1080);   /* (the menus' bar for the help line) */
        gui_text(&p.c, p.at, RAND_TAB_X + 46, RAND_PLATE_Y - RAND_TAB_H / 2 + 1, 26, 190, TEXT_LEFT, 0xFFFFFF, 1, "Fighters On");
        if (n->players) {                           /* (left and right) */
            const float y = RAND_SAY_AT_Y + RAND_SAY_H / 2;
            SHAPE(&p.c, p.at, 0xFFFFFF, 1698, y, 1714, y - 13, 1714, y + 13);
            SHAPE(&p.c, p.at, 0xFFFFFF, 1740, y, 1724, y + 13, 1724, y - 13);
        } else gui_key(&p.c, p.at, 1722, RAND_SAY_AT_Y + RAND_SAY_H / 2, 38, 1, 0xE0E0);
        gui_text(&p.c, p.at, 1752, RAND_SAY_AT_Y + RAND_SAY_H / 2 + 1, 30, 150, TEXT_LEFT, 0xFFFFFF, 1, n->players ? "Player" : "Select");
    }
    END;
    for (int i = 0; i <= n->count; i++) {
        const char *key = i < n->count ? discord_fighter_key(n->number[i]) : "random";
        GuiTex t = {0};
        u64 size = 0;
        u8 *b = key ? page_file(&size, "chara/chara_7/chara_7_%s_00", strcmp(key, "element") ? key : "eflame_first") : NULL;
        page_picture(&t, b, size);
        float tint = fabsf((float)(i % SET_RANDOM_COLUMNS) / 11 + (float)(i / SET_RANDOM_COLUMNS) / 6 - 1) * 1.5f - 0.5f;
        tint = tint < 0 ? 0 : tint;
        for (int on = i == n->count; on < 2; on++) {
            float y = random_grid_y(i, n->count);
            PIECE(random_grid_x(i, n->count), on ? y : y - RAND_GRID_Y + RAND_OFF_Y, RAND_CELL_W, RAND_CELL_H) random_cell(&p.c, p.at, t.px ? &t : NULL, i < n->count ? discord_fighter_name(n->number[i]) : "", on, tint);
            END;
        }
        free(t.px);
    }
    for (int i = 0; i < 2 * n->players; i++) {      /* (the first row: as they are, the second: chosen) */
        const float wide = random_tab_wide(n->players);
        PIECE((wide + 2 * RAND_FRAME + 4) * (float)(i % n->players), (float)(RAND_ROWS_Y + RAND_ROWS_STEP * (i / n->players)), wide + 2 * RAND_FRAME, RAND_ROW_H + 2 * RAND_FRAME)
            random_tab(&p.c, gui_in(p.at, RAND_FRAME, RAND_FRAME, 0, 1, 1), n, i % n->players, i >= n->players);
        END;
    }
    for (int i = 0; i < RAND_ROW_LOOKS && !n->players; i++) {
        PIECE((float)((RAND_ROW_W + 2 * RAND_FRAME + 4) * (i % 2)), (float)(RAND_ROWS_Y + RAND_ROWS_STEP * (i / 2)), RAND_ROW_W + 2 * RAND_FRAME, RAND_ROW_H + 2 * RAND_FRAME)
            random_row(&p.c, gui_in(p.at, RAND_FRAME, RAND_FRAME, 0, 1, 1), i);
        END;
    }
    PIECE(0, RAND_FRAME_Y, RAND_CELL_W + 2 * RAND_FRAME, RAND_CELL_H + 2 * RAND_FRAME) random_frame(&p.c, p.at, RAND_CELL_W + 2 * RAND_FRAME, RAND_CELL_H + 2 * RAND_FRAME);
    END;
    PIECE(RAND_TAG_X, RAND_FRAME_Y, RAND_TAG_W, 54) {
        if (n->players) SHAPE(&p.c, p.at, 0x0D0D0D, 0, 0, RAND_TAG_W - 24 - 60, 0, RAND_TAG_W - 60, 54, 0, 54);   /* (at the left edge) */
        else SHAPE(&p.c, p.at, 0x0D0D0D, 0, 0, RAND_TAG_W, 0, RAND_TAG_W, 54, 24, 54);
        gui_key(&p.c, p.at, n->players ? 40 : 58, 27, 42, 1, n->players ? 0xE0F0 : 0xE0E2);
        gui_text(&p.c, p.at, n->players ? 74 : 90, 28, 30, RAND_TAG_W - 104, TEXT_LEFT | TEXT_BOLD, 0xFFFFFF, 1, n->players ? "Random Lists" : "Random Fighters");
    }
    END;
    for (int i = 0; i < 12; i++) {
        const char t[2] = {"0123456789/-"[i], 0};
        PIECE((float)(RAND_DIGIT_X + (RAND_DIGIT_W + 2) * i), RAND_FRAME_Y, RAND_DIGIT_W, RAND_DIGIT_H) gui_text(&p.c, p.at, RAND_DIGIT_W / 2.0f, RAND_DIGIT_H / 2, 32, RAND_DIGIT_W, TEXT_MIDDLE, 0x00D5FF, 1, t);
        END;
    }
    PIECE(RAND_BLACK_X, RAND_FRAME_Y, 12, 12) SHAPE(&p.c, p.at, 0x000000, 0, 0, 12, 0, 12, 12, 0, 12);
    END;
    for (int i = 0; i < RAND_SAYS; i++) {
        PIECE(0, (float)(RAND_SAY_Y + RAND_SAY_H * i), RAND_SAY_W, RAND_SAY_H) gui_text(&p.c, p.at, RAND_SAY_W / 2, RAND_SAY_H / 2 + 1, 32, RAND_SAY_W - 12, TEXT_MIDDLE, 0xFFFFFF, 1, SAYS[i]);
        END;
    }
    #undef PIECE
    #undef END
    return 1;
}
static void random_step(void) {     /* (its thread) */
    AcquireSRWLockExclusive(&page_lock);
    SetRandom n = random_page.want;
    float k = random_page.want_k;
    int at = random_page.front, to = at == 0;
    int due = k > 0 && n.count && !random_page.bad && random_page.used == at && !(at >= 0 && random_page.k[at] == k && !memcmp(&n, &random_page.has[at], sizeof n));
    ReleaseSRWLockExclusive(&page_lock);
    if (!due) return;
    ULONGLONG start = GetTickCount64();
    int w = (int)ceilf(RAND_W * k), h = (int)ceilf(RAND_H * k);
    u8 *px = calloc((size_t)w * (size_t)h, 4);
    int ok = px && random_picture(&n, k, px, w, h);
    fprintf(stderr, "[random] the page of %d fighters is %s, %d x %d, in %.2f s\n", n.count, ok ? "drawn" : "NOT drawn (no memory)", w, h, (double)(GetTickCount64() - start) / 1000.0);
    AcquireSRWLockExclusive(&page_lock);
    if (!ok) { free(px); random_page.bad = 1; }
    else {
        free(random_page.px[to]);   /* (not the one in use) */
        random_page.px[to] = px; random_page.w[to] = w; random_page.h[to] = h; random_page.k[to] = k; random_page.has[to] = n;
        random_page.now = random_page.next;
        random_page.front = to; random_page.made[to] = ++random_page.version;
    }
    ReleaseSRWLockExclusive(&page_lock);
}
static float random_far(void) {     /* how far it is open (page_lock held) */
    float ms = (float)(GetTickCount64() - random_page.open_at), p = random_page.from + (random_page.open ? ms / RAND_IN_MS : -ms / RAND_OUT_MS);
    return p < 0 ? 0 : p > 1 ? 1 : p;
}
static int random_live(void) { return GetTickCount64() - random_page.seen < 250; }   /* (page_lock held) */

void set_random_show(const SetRandom *n, const SetRandomNow *now, int tag, int open) {
    AcquireSRWLockExclusive(&page_lock);
    random_page.want = *n; random_page.next = *now;
    int at = random_page.front;     /* (an arena's players have changed: until their names are drawn, those before with their lists) */
    if (!n->players || at < 0 || !memcmp(n, &random_page.has[at], sizeof *n)) random_page.now = *now;
    int gone = !random_live();
    random_page.seen = GetTickCount64();
    if (gone) { random_page.from = 0; random_page.open = 0; random_page.open_at = random_page.seen; }
    if (!open != !random_page.open) { random_page.from = random_far(); random_page.open_at = random_page.seen; }
    random_page.open = open; random_page.tag = tag;
    if (!(random_page.want_k > 0)) random_page.want_k = 1;   /* (made ready before Random is taken: the size is known once the tag is drawn) */
    page_wake();
    ReleaseSRWLockExclusive(&page_lock);
}
int set_random_there(void) {
    AcquireSRWLockShared(&page_lock);
    int at = random_page.front, there = at >= 0 && random_live() && !memcmp(&random_page.want, &random_page.has[at], sizeof random_page.want);
    ReleaseSRWLockShared(&page_lock);
    return there;
}
/* (page_lock held) What is drawn is the other kind of page: an arena's, or a fighter select's */
static int random_other(void) { return !random_page.has[random_page.front].players != !random_page.want.players; }
int set_random_up(void) {
    AcquireSRWLockShared(&page_lock);
    int up = !random_live() || random_page.front < 0 || random_other() ? 0 : random_page.open || random_far() > 0 ? 2 : random_page.tag ? 1 : 0;
    ReleaseSRWLockShared(&page_lock);
    return up;
}
int set_random_draw(float w, float h) {
    float s = h / 1080 < w / 1920 ? h / 1080 : w / 1920, x0 = floorf((w - 1920 * s) / 2), y0 = floorf((h - 1080 * s) / 2);
    if (s < 0.1f) return 0;
    AcquireSRWLockExclusive(&page_lock);
    random_page.want_k = s < 1.5f ? s : 1.5f;
    int at = random_page.used = random_page.front, live = random_live(), tag = random_page.tag;
    SetRandomNow now = random_page.now;
    float part = random_far();
    int open = random_page.open || part > 0;
    if (at >= 0 && random_other()) live = 0;
    ReleaseSRWLockExclusive(&page_lock);
    if (at < 0 || !live || !(open || tag)) return 0;   /* (from here on: the picture in use changes on this thread alone) */
    const float k = random_page.k[at], a = 1 - (1 - part) * (1 - part);   /* (quick at first) */
    const SetRandom *n = &random_page.has[at];
    unsigned colour = OVL_RGBA(255, 255, 255, (unsigned)(255 * a));
    /* It comes growing from a little smaller and fading in over the dimmed game, the bar with the help up from the edge; and goes the same way */
    const float grow = open ? 0.96f + 0.04f * a : 1, slide = open ? (1 - a) * (RAND_PAGE_H - RAND_BAR_Y) : 0;
    #define AT_X(x, y) (open && (y) < RAND_BAR_Y ? 960 + ((x) - 960) * grow : (x))
    #define AT_Y(y) (open ? (y) < RAND_BAR_Y ? 540 + ((y) - 540) * grow : (y) + slide : (y))
    #define SIZE(y) (open && (y) < RAND_BAR_Y ? grow : 1)
    /* sx, sy: where it is in the picture; x, y: where it goes on the page */
    #define PUT(sx, sy, wide, high, x, y, rgba) ovl_image_tint(random_page.px[at], (unsigned)random_page.w[at], (unsigned)random_page.h[at], RANDOM_VERSION + (random_page.made[at] & 0xFFFFF), \
        floorf((sx) * k), floorf((sy) * k), floorf((wide) * k), floorf((high) * k), x0 + AT_X(x, y) * s, y0 + AT_Y(y) * s, floorf((wide) * k) / k * s * SIZE(y), floorf((high) * k) / k * s * SIZE(y), rgba, 1)
    if (!open) { PUT(RAND_TAG_X, RAND_FRAME_Y, RAND_TAG_W, 54, n->players ? 0 : 1920 - RAND_TAG_W, n->players ? RAND_TAG_ROOM_Y : 0, 0xFFFFFFFFu); return 1; }
    ovl_image_tint(random_page.px[at], (unsigned)random_page.w[at], (unsigned)random_page.h[at], RANDOM_VERSION + (random_page.made[at] & 0xFFFFF), floorf((RAND_BLACK_X + 5) * k), floorf((RAND_FRAME_Y + 5) * k), 1, 1, 0, 0, w, h,
                   OVL_RGBA(255, 255, 255, (unsigned)(255 * a)), 1);
    if (grow < 1) {   /* (round the smaller page its own edges, or it would have a hard rim) */
        const float side = 960 * (1 - grow), top = 540 * (1 - grow), low = AT_Y(RAND_BAR_Y - 0.01f), rim[4][4] = {{0, 0, RAND_W, top}, {0, low, RAND_W, RAND_BAR_Y - low}, {0, top, side, low - top}, {RAND_W - side, top, side, low - top}};
        for (int i = 0; i < 4; i++) ovl_image_tint(random_page.px[at], (unsigned)random_page.w[at], (unsigned)random_page.h[at], RANDOM_VERSION + (random_page.made[at] & 0xFFFFF), rim[i][0] * k, rim[i][1] * k, rim[i][2] * k, rim[i][3] * k,
                                                   x0 + rim[i][0] * s, y0 + rim[i][1] * s, rim[i][2] * s, rim[i][3] * s, colour, 1);
    }
    PUT(0, 0, RAND_W, RAND_BAR_Y, 0, 0, colour);
    PUT(0, RAND_BAR_Y, RAND_W, RAND_PAGE_H - RAND_BAR_Y, 0, RAND_BAR_Y, 0xFFFFFFFFu);
    int on = 0, count = n->count;
    for (int i = 0; i < count; i++) on += now.on[i];
    for (int i = 0; i < count; i++) {      /* (those that are off lie over it, as many beside each other as there are at once) */
        if (now.on[i]) continue;
        int from = i;
        while (i + 1 < count && !now.on[i + 1] && (i + 1) % SET_RANDOM_COLUMNS) i++;
        float x = random_grid_x(from, count), y = random_grid_y(from, count);
        /* (rounded up to whole pixels, or a hair of the row under it, which is on, would show between two) */
        PUT(x, y - RAND_GRID_Y + RAND_OFF_Y, ceilf(RAND_CELL_W * (i - from + 1) * k) / k + 0.01f, ceilf(RAND_CELL_H * k) / k + 0.01f, x, y, colour);
    }
    int cursor = now.cursor < count ? now.cursor : count - 1, row = -1 - cursor;
    if (n->players) {
        const float wide = random_tab_wide(n->players), left = 960 - wide * (float)n->players / 2;
        for (int i = 0; i < n->players; i++) PUT((wide + 2 * RAND_FRAME + 4) * (float)i, RAND_ROWS_Y + RAND_ROWS_STEP * (i == now.player), wide + 2 * RAND_FRAME, RAND_ROW_H + 2 * RAND_FRAME, left + wide * (float)i - RAND_FRAME, RAND_ROW_Y - RAND_FRAME, colour);
    }
    const int known = !n->players || (now.player >= 0 && now.player < n->players && n->player[now.player].known);
    if (cursor >= 0 && !n->players) PUT(0, RAND_FRAME_Y, RAND_CELL_W + 2 * RAND_FRAME, RAND_CELL_H + 2 * RAND_FRAME, random_grid_x(cursor, count) - RAND_FRAME, random_grid_y(cursor, count) - RAND_FRAME, colour);
    const int look[SET_RANDOM_ROWS] = {2 * !!now.sure + (row == 0), 4 + 3 * (on == count ? 1 : on ? 0 : 2) + (row > 0 ? row : 0)};
    for (int i = 0; i < SET_RANDOM_ROWS && !n->players; i++) PUT((RAND_ROW_W + 2 * RAND_FRAME + 4) * (look[i] % 2), RAND_ROWS_Y + RAND_ROWS_STEP * (look[i] / 2), RAND_ROW_W + 2 * RAND_FRAME, RAND_ROW_H + 2 * RAND_FRAME,
                                                  RAND_ROW_X + RAND_ROW_STEP * i - RAND_FRAME, RAND_ROW_Y - RAND_FRAME, colour);
    PUT(0, RAND_SAY_Y + RAND_SAY_H * (!known ? 6 : n->players && !on ? 5 : n->players || row == 0 ? 1 + !!now.sure : !on ? 5 : row > 0 ? 2 + row : 0), RAND_SAY_W, RAND_SAY_H, RAND_SAY_AT_X, RAND_SAY_AT_Y, 0xFFFFFFFFu);
    char t[12];
    if (known) snprintf(t, sizeof t, "%d/%d", on, count); else snprintf(t, sizeof t, "-/%d", count);
    for (int i = 0; t[i]; i++) PUT(RAND_DIGIT_X + (RAND_DIGIT_W + 2) * (t[i] == '-' ? 11 : t[i] == '/' ? 10 : t[i] - '0'), RAND_FRAME_Y, RAND_DIGIT_W, RAND_DIGIT_H, RAND_COUNT_RIGHT - (RAND_DIGIT_W - 3) * ((float)strlen(t) - (float)i), RAND_COUNT_Y + (RAND_COUNT_H - RAND_DIGIT_H) / 2, colour);
    #undef PUT
    #undef AT_X
    #undef AT_Y
    #undef SIZE
    return 1;
}

/* ---- online: who the other player's Random could be ---------------------------------------------- */
/* The same slab, small: their name and the kind of random, the faces as on the page, with a frame round who came. Everyone on: its head alone.
 * Who came and is not on the list: said in red under it. */
enum { CARD_TILE_W = 74, CARD_TILE_H = 42, CARD_PAD = 14, CARD_HEAD = 62, CARD_ODD = 50, CARD_D = 8,
       CARD_W = 12 * CARD_TILE_W + 2 * CARD_PAD + CARD_D };
#define RANDOM_CARD_VERSION 0x5EE00000u
static struct {                     /* (page_lock) */
    SetRandomTheirs want, has[2];
    float want_k, k[2];
    u8 *px[2];
    int w[2], h[2], front, used, bad;
    unsigned version, made[2];
    ULONGLONG up_at;
} random_card = {.front = -1, .used = -1};
static void random_card_free(void) {   /* (page_lock held) */
    free(random_card.px[0]); free(random_card.px[1]);
    random_card.px[0] = random_card.px[1] = NULL;
    random_card.front = random_card.used = -1;
}
static int random_card_whole(const SetRandomTheirs *n) { return n->ons == n->count && !n->odd; }
static int random_card_high(const SetRandomTheirs *n) {
    return CARD_HEAD + CARD_D + (random_card_whole(n) ? 0 : (n->count + SET_RANDOM_COLUMNS - 1) / SET_RANDOM_COLUMNS * CARD_TILE_H + CARD_PAD) + (n->odd ? CARD_ODD : 0);
}
static int random_card_picture(const SetRandomTheirs *n, float k, u8 *px, int w, int h) {
    const float wide = CARD_W - CARD_D, high = (float)(random_card_high(n) - CARD_D), e = 16;
    char t[96];
    RandomPiece p;
    if (!random_begin(&p, k, 0, 0, CARD_W, high + CARD_D)) return 0;
    for (int i = 0; i < 2; i++) {
        const float d = i ? 0 : CARD_D;
        SHAPE(&p.c, p.at, i ? 0x000000 : 0xB1000E, e + d, d, wide + d, d, wide + d, high - e + d, wide - e + d, high + d, d, high + d, d, e + d);
    }
    snprintf(t, sizeof t, "%s's Random", n->name[0] ? n->name : "Opponent");
    gui_text(&p.c, p.at, 30, CARD_HEAD / 2 + 1, 32, 440, TEXT_LEFT | TEXT_BOLD, 0xFFFFFF, 1, t);
    gui_text(&p.c, p.at, wide - 24 - 200, CARD_HEAD / 2 + 1, 28, 200, TEXT_LEFT, 0xFFFFFF, 1, n->sure ? "True Random" : "Standard");
    snprintf(t, sizeof t, random_card_whole(n) ? "All %d on" : "%d/%d on", n->ons, n->count);
    gui_text(&p.c, p.at, wide - 24 - 200 - 24 - 160, CARD_HEAD / 2 + 1, 28, 160, TEXT_LEFT, 0x00D5FF, 1, t);
    if (n->odd) {
        const float y = high - CARD_ODD;
        SHAPE(&p.c, p.at, 0xE0101C, 4, y, wide - 4, y, wide - 4, high - e, wide - e, high - 4, 4, high - 4);
        snprintf(t, sizeof t, "%s is not on this list!", n->who[0] ? n->who : "Their fighter");
        gui_text(&p.c, p.at, wide / 2, y + CARD_ODD / 2 - 1, 30, wide - 60, TEXT_MIDDLE | TEXT_BOLD, 0xFFFFFF, 1, t);
    }
    random_end(&p, px, w, h);
    if (random_card_whole(n)) return 1;
    for (int pass = 0; pass < 2; pass++) for (int i = 0; i < n->count; i++) {   /* (the frame over all of them) */
        const int ring = pass == 1;
        if (ring && i != n->rolled) continue;
        const float x = (float)(CARD_PAD + CARD_TILE_W * (i % SET_RANDOM_COLUMNS)), y = (float)(CARD_HEAD + CARD_TILE_H * (i / SET_RANDOM_COLUMNS)), d = ring ? 4 : 0;
        const char *key = discord_fighter_key(n->number[i]);
        GuiTex tex = {0};
        u64 size = 0;
        u8 *b = key ? page_file(&size, "chara/chara_7/chara_7_%s_00", strcmp(key, "element") ? key : "eflame_first") : NULL;
        page_picture(&tex, b, size);
        if (!random_begin(&p, k, x - d, y - d, CARD_TILE_W + 2 * d, CARD_TILE_H + 2 * d)) { free(tex.px); return 0; }
        if (ring) SHAPE(&p.c, p.at, 0xFFD21F, 0, 0, CARD_TILE_W + 2 * d, 0, CARD_TILE_W + 2 * d, CARD_TILE_H + 2 * d, 0, CARD_TILE_H + 2 * d);
        RandomPiece in = p;
        if (ring && !random_begin(&in, k, x, y, CARD_TILE_W, CARD_TILE_H)) { free(tex.px); free(p.c.px); return 0; }
        random_cell(&in.c, gui_in(in.at, 0, 0, 0, (float)CARD_TILE_W / RAND_CELL_W, (float)CARD_TILE_H / RAND_CELL_H), tex.px ? &tex : NULL, "", n->on[i], 0.3f);
        if (ring) random_end(&p, px, w, h);
        random_end(&in, px, w, h);
        free(tex.px);
    }
    return 1;
}
static void random_card_step(void) {   /* (its thread) */
    AcquireSRWLockExclusive(&page_lock);
    SetRandomTheirs n = random_card.want;
    float k = random_card.want_k;
    int at = random_card.front, to = at == 0;
    n.when = 0;
    int due = k > 0 && n.there && n.count && !random_card.bad && random_card.used == at && !(at >= 0 && random_card.k[at] == k && !memcmp(&n, &random_card.has[at], sizeof n));
    ReleaseSRWLockExclusive(&page_lock);
    if (!due) return;
    ULONGLONG start = GetTickCount64();
    int w = (int)ceilf(CARD_W * k), h = (int)ceilf((float)random_card_high(&n) * k);
    u8 *px = calloc((size_t)w * (size_t)h, 4);
    int ok = px && random_card_picture(&n, k, px, w, h);
    fprintf(stderr, "[random] the other player's list is %s, %d x %d, in %.2f s\n", ok ? "drawn" : "NOT drawn (no memory)", w, h, (double)(GetTickCount64() - start) / 1000.0);
    AcquireSRWLockExclusive(&page_lock);
    if (!ok) { free(px); random_card.bad = 1; }
    else {
        free(random_card.px[to]);
        random_card.px[to] = px; random_card.w[to] = w; random_card.h[to] = h; random_card.k[to] = k; random_card.has[to] = n;
        random_card.front = to; random_card.made[to] = ++random_card.version;
    }
    ReleaseSRWLockExclusive(&page_lock);
}
void set_random_theirs(const SetRandomTheirs *n) {
    AcquireSRWLockExclusive(&page_lock);
    if (n->when != random_card.want.when) random_card.up_at = 0;
    random_card.want = *n;
    if (!(random_card.want_k > 0)) random_card.want_k = 1;
    if (n->there) page_wake();
    ReleaseSRWLockExclusive(&page_lock);
}
int set_random_card_up(void) {
    AcquireSRWLockExclusive(&page_lock);
    int up = random_card.want.there && random_card.want.count && (random_card.want.when == 1 || random_card.want.when == 3);
    if (up) page_wake();            /* (its thread goes when nobody asks) */
    ReleaseSRWLockExclusive(&page_lock);
    return up;
}
int set_random_card_draw(float w, float h) {
    if (!set_random_card_up()) return 0;
    float s = h / 1080 < w / 1920 ? h / 1080 : w / 1920;
    if (s < 0.1f) return 0;
    AcquireSRWLockExclusive(&page_lock);
    random_card.want_k = s < 1.5f ? s : 1.5f;
    int at = random_card.used = random_card.front, when = random_card.want.when;
    SetRandomTheirs n = random_card.want;
    n.when = 0;
    int there = at >= 0 && !memcmp(&n, &random_card.has[at], sizeof n);   /* (never an earlier player's) */
    ULONGLONG t = GetTickCount64();
    if (there && !random_card.up_at) { random_card.up_at = t; fprintf(stderr, "[random] the other player's list is up, %s the fight\n", when == 1 ? "before" : "after"); }
    ULONGLONG since = t - random_card.up_at;
    ReleaseSRWLockExclusive(&page_lock);
    if (!there) return 0;
    const float k = random_card.k[at], a = since >= RAND_IN_MS ? 1 : (float)since / RAND_IN_MS, wide = (float)random_card.w[at] / k * s, high = (float)random_card.h[at] / k * s;
    ovl_image_tint(random_card.px[at], (unsigned)random_card.w[at], (unsigned)random_card.h[at], RANDOM_CARD_VERSION + (random_card.made[at] & 0xFFFFF), 0, 0, (float)random_card.w[at], (float)random_card.h[at],
                   floorf(w / 2 + (n.player || when == 3 ? 480 : -480) * s - wide / 2), floorf(h - high - 24 * s), wide, high, OVL_RGBA(255, 255, 255, (unsigned)(255 * a)), 1);
    return 1;
}
