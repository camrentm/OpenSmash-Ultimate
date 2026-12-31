/* The slots for every ring's fight, painted into one picture (gpu_arena_board.c). Places are in the screen's 1920 x 1080. */
#pragma once
#define ARENA_BOARD_X 340   /* (the picture's place on the screen: the rings, and above them the rule's row) */
#define ARENA_BOARD_Y 0
#define ARENA_BOARD_W 1580   /* (to the screen's edge: who waits stands there) */
#define ARENA_BOARD_H 720
/* ---- every size of the arena, for its picture (gpu_arena_room.c), for what is painted on it and for the chips.
 * With several fights at once there is one big ring, its mat cut into a section for each: one above the other; one across and two below;
 * two and two. The mat is seen as the game's is, wider to the front: half as wide as ARENA_BIG_HALF at its back, and a little more with every
 * pixel down. A section: the middle of its two chips' line, its upper edge, half its width at that line, its height to the front ropes, and how
 * far below the upper edge the chips are. With one fight everything is the game's own: nothing of this is used. */
#define ARENA_BIG_X 902
#define ARENA_BIG_TOP 190
#define ARENA_BIG_CUT 430
#define ARENA_BIG_LOW 706
#define ARENA_BIG_HALF 372
#define ARENA_ROPES 664      /* (the front ropes, the highest of them) */
static inline float arena_mat_half(float y) { return ARENA_BIG_HALF + 0.1357f * (y - ARENA_BIG_TOP); }
typedef struct { short x, top, half, h, down; } ArenaMat;
static const ArenaMat ARENA_MAT[5][4] = {
    {{0}}, {{0}},
    {{902, 190, 391, 240, 142}, {902, 430, 424, 234, 142}},
    {{902, 190, 391, 240, 142}, {690, 430, 212, 234, 142}, {1114, 430, 212, 234, 142}},
    {{713, 190, 196, 240, 142}, {1091, 190, 196, 240, 142}, {690, 430, 212, 234, 142}, {1114, 430, 212, 234, 142}}};
/* A section's corners, from the upper left one clockwise. */
static inline void arena_section(unsigned rings, unsigned k, float x[4], float y[4]) {
    int low = rings == 4 ? k > 1 : k > 0, all = rings == 2 || (rings == 3 && !k), right = !all && (rings == 3 ? k == 2 : k & 1);
    y[0] = y[1] = low ? ARENA_BIG_CUT : ARENA_BIG_TOP; y[2] = y[3] = low ? ARENA_BIG_LOW : ARENA_BIG_CUT;
    for (int i = 0; i < 4; i++) x[i] = i == 0 || i == 3 ? ARENA_BIG_X - (right ? 0 : arena_mat_half(y[i])) : ARENA_BIG_X + (right || all ? arena_mat_half(y[i]) : 0);
}
#define ARENA_HEAD_H 34      /* (a section's number and what goes on in it: along its upper edge) */
#define ARENA_SLOT_OUT 95    /* (a chip's middle from the mat's: each in the middle of its half) */
#define ARENA_CHIP_R 53      /* (a chip; its name reaches further down, its wins further up, and its flame further out) */
#define ARENA_NAME_DOWN 56
#define ARENA_WINS_UP 65
#define ARENA_FLAME_OUT 85
#define ARENA_BAND_Y 792     /* (the game's own band, "Smash!": on the big ring's front, below its mat) */
static inline int arena_band_y(unsigned rings) { return rings > 1 && rings < 5 ? ARENA_BAND_Y : 657; }
#define ARENA_WAIT_X 1504    /* (who waits, on the game's walkway: up to six, three in a row) */
#define ARENA_WAIT_STEP 156
#define ARENA_WAIT_Y 515
#define ARENA_WAIT_Y2 325
#define ARENA_ROW_X 790
#define ARENA_ROW_Y 6
#define ARENA_ROW_W 690
#define ARENA_ROW_H 80
#define ARENA_TURN_X 470   /* (the rotation's row, below it, beside the game's password button) */
#define ARENA_TURN_Y 98
#define ARENA_TURN_W 594
#define ARENA_TURN_H 60
#define ARENA_SLOT_NEAR 100   /* (a chip let go this near to a slot's middle is meant for it) */
enum { HOLDS_FIGHTS = 1, HOLDS_READY, HOLDS_OWN, HOLDS_ROUND, HOLDS_OVER, HOLDS_NEW };
enum { TAG_NONE, TAG_UP, TAG_DOWN, TAG_TOP, TAG_STAYS, TAG_LINE, TAG_NEXT, TAG_NEW, TAG_WAITS, TAG_STANDS };   /* (between two rounds, above a chip: why it moves. gpu_arena_scene.h) */
typedef struct ArenaBoard {   /* (memset it first: two are compared byte by byte) */
    unsigned rings, rule, hill, scene;   /* (rule: the rule's row alone, and its number; hill: its rotation is King of the hill) */
    int art, sprites;   /* (art: the room with its rings is up; sprites: arena_sprite has them) */
    struct { unsigned state, own, both, holds, left_; } ring[4];   /* (both: its fight starts; holds: HOLDS_*, what a round waits for; left_: the seconds until its two have to be ready) */
    struct { int on, side, low, won; unsigned wins, streak, tag, num; } chip[8];   /* (won: the fight just over; side: where its flame goes, -1 left, 1 right; low: the wins go below the name, for the game's "Next" is above) */
} ArenaBoard;
/* Below the board the same picture holds the parts that come and go with the chips: each is laid on the screen by itself, as
 * strong as it is to be there (hle_arena_groups.c slots_draw), so nothing is painted again while a chip or the hand moves. */
#define ARENA_PIC_H 1304
#define ARENA_TURN_R 62       /* (the ring around a chip whose player gets ready, its middle line; open at the bottom, where the name is: that much of the round to each side) */
#define ARENA_TURN_OPEN 0.18f
#define ARENA_READY_DOWN 75   /* (the word READY, below the name) */
enum { PART_FREE, PART_SHUT, PART_OPEN, PART_OVER, PART_HINT, PART_CHIP, PART_READY = PART_CHIP + 8, PART_WAIT = PART_READY + 2, PART_DONE, PART_TAG = PART_DONE + 2, PART_BAND = PART_TAG + 8, PART_DOT, ARENA_PARTS };   /* (a slot: free, of a ring that is busy, open to the chip in the hand, that one over it; the hint; each chip's wins; READY on the left and on the right; the thin empty ring around a chip whose player is not ready yet, and the full ones; the tags; the band's words between two rounds; a dot of a winner's trail) */
/* Where a part is in the picture, its middle (the chip's or the slot's) and its size. */
static inline void arena_part(int k, int *x, int *y, int *w, int *h, int *mx, int *my) {
    if (k < PART_HINT) { *x = 128 * k; *y = 720; *w = *h = 128; *mx = *my = 64; }
    else if (k == PART_HINT) { *x = 520; *y = 720; *w = 460; *h = 64; *mx = 0; *my = 32; }
    else if (k == PART_DOT) { *x = 960; *y = 1230; *w = *h = 40; *mx = *my = 20; }
    else if (k == PART_BAND) { *x = 0; *y = 1228; *w = 952; *h = 72; *mx = 476; *my = 36; }
    else if (k >= PART_TAG) { *x = 196 * (k - PART_TAG); *y = 1182; *w = 194; *h = 42; *mx = 97; *my = 21; }
    else if (k >= PART_WAIT) { *x = 144 * (k - PART_WAIT); *y = 1038; *w = *h = 140; *mx = *my = 70; }
    else if (k >= PART_READY) { *x = 440 + 124 * (k - PART_READY); *y = 1038; *w = 120; *h = 40; *mx = 60; *my = 20; }
    else { k -= PART_CHIP; *x = k < 7 ? 200 * k : 1000; *y = k < 7 ? 880 : 720; *w = 200; *h = 156; *mx = 100; *my = 66; }
}
/* The arena's room with a ring for every fight, two to four, made out of the game's own picture of it (gpu_arena_room.c): the renderer
 * shows it in that picture's place. With one ring that stays as it is. */
enum { ARENA_ART_NONE, ARENA_ART_ROOM, ARENA_ART_POST };   /* (the room, and the piece of its one ring the game lays over it) */
extern volatile int arena_art_shown;   /* the rings on the one last drawn; 0: the game's own */
int arena_art_rings(void);   /* (hle_arena_groups.c) how many it should have now, 0: the game's own picture */
/* That picture, 1920 x 1080 BGRA; NULL: not read yet (gpu_arena_faces.c's thread is at it) or not to be had. *count goes up with every
 * new one; what goes on in the sections is painted on a thread of its own, and between two of the same rings only ARENA_MAT_BOX differs.
 * For one thread only, and good until it asks again. */
const unsigned char *arena_art_pixels(int rings, unsigned *count);
void arena_art_state(const unsigned char state[4], int own);   /* what goes on in each section (as ArenaBoard's), and which one is the player's, or -1 */
/* Who is ready, on the mat and so below the chips and their names. Of a section: how far each half is filled with its colour and how strong
 * that is, 0 .. 15, and where the light is that runs across it as both are, 1 .. 15, 0: none. */
typedef struct { unsigned char side[2], much, light; } ArenaReady;
void arena_art_ready(const ArenaReady ready[4]);
void arena_art_open(int much);   /* 0 .. 15: how far the sections are gone, for one open mat between two rounds */
enum { ARENA_MAT_X0 = 440, ARENA_MAT_Y0 = 180, ARENA_MAT_X1 = 1364, ARENA_MAT_Y1 = 716 };   /* (ARENA_MAT_BOX) */
/* The game's own small pictures there (RGBA); NULL: as above. */
enum { SPRITE_RIM, SPRITE_OWN, SPRITE_MEDAL, SPRITE_FLAME, SPRITES };
typedef struct { int w, h; const unsigned char *px; } ArenaSprite;
const ArenaSprite *arena_sprite(int which);
/* That room painted anew: 1920 x 1080 BGRA. own: the player's section or -1. 0: it could not be. */
int arena_room_paint(unsigned char *to, int rings, const unsigned char state[4], int own, const ArenaReady ready[4], int open);   /* (ready: may be NULL) */
const char *arena_room_read(const unsigned char *layout, unsigned long long size);
/* Which of the game's two pictures this is, by its size and a sum over its first 128 KB as they lie in memory. */
static inline int arena_art_which(unsigned w, unsigned h, unsigned long long sum) {
    return w == 1920 && h == 1080 && sum == 0xdd404a5c717a6cf3ull ? ARENA_ART_ROOM : w == 258 && h == 760 && sum == 0xe0bc10b51b4b4a25ull ? ARENA_ART_POST : ARENA_ART_NONE;
}
static inline int arena_art_size(unsigned w, unsigned h) { return (w == 1920 && h == 1080) || (w == 258 && h == 760); }
/* A slot's middle. */
static inline void arena_slot_place(unsigned rings, unsigned ring, unsigned seat, float *x, float *y) {
    const ArenaMat *m = &ARENA_MAT[rings < 5 ? rings : 4][ring & 3];
    *x = (float)(m->x + (seat ? ARENA_SLOT_OUT : -ARENA_SLOT_OUT));
    *y = (float)(m->top + m->down);
}
/* Where the k-th of n who wait stands: the first three on the walkway, the others behind it. */
static inline void arena_wait_place(unsigned n, unsigned k, float *x, float *y) {
    *x = (float)(ARENA_WAIT_X + ARENA_WAIT_STEP * (int)(n > 3 ? k % 3 : k));
    *y = k < 3 ? (float)ARENA_WAIT_Y : (float)ARENA_WAIT_Y2;
}
/* Where the k-th on the Spectator Stands sits: two on each bench, from the top. */
static inline void arena_stand_place(unsigned k, float *x, float *y) {
    unsigned row = k / 2 % 4;
    *y = 300.f + 125.f * (float)row;
    *x = 330.f - 36.f * (float)row + (k & 1 ? 70.f : -70.f);
}
/* The slot at a place, 1 + ring * 2 + seat; 0: none. */
static inline int arena_slot_at(unsigned rings, float x, float y) {
    int at = 0;
    float best = (float)ARENA_SLOT_NEAR * ARENA_SLOT_NEAR;
    for (unsigned i = 0; i < 2 * rings && i < 8; i++) {
        float sx, sy;
        arena_slot_place(rings, i >> 1, i & 1, &sx, &sy);
        float d = (sx - x) * (sx - x) + (sy - y) * (sy - y);
        if (d < best) { best = d; at = (int)i + 1; }
    }
    return at;
}
/* (gpu_arena_clash.c) The game's own animation of a fight, in every ring: its two chips run at each other, press together in sparks and
 * burst apart, over and over. `frame` is of the game's 60 a second, 0 .. ARENA_CLASH_LOOP. */
#define ARENA_CLASH_LOOP 150
#define ARENA_CLASH_FROM 50     /* (the frames with something of the sparks in them) */
#define ARENA_CLASH_FRAMES 64
#define ARENA_CLASH_ACROSS 8    /* (the sheet: a picture a frame, each with its middle between the two chips) */
#define ARENA_CLASH_W 232
#define ARENA_CLASH_H 172
#define ARENA_CLASH_SHEET_W (ARENA_CLASH_ACROSS * ARENA_CLASH_W)
#define ARENA_CLASH_SHEET_H (ARENA_CLASH_FRAMES / ARENA_CLASH_ACROSS * ARENA_CLASH_H)
#define ARENA_CLASH_SCALE 0.5f  /* (our pixels for one of the game's ring) */
#define ARENA_CLASH_REACH 0.48f /* (the way a chip runs: our chips are as big as in the game's one ring and their slots nearer together, so at the end of it they have a little less between them, as the sparks have) */
const unsigned char *arena_clash_sheet(void);   /* RGBA, what is added and in the alpha what is taken away first (ovl_glow); NULL: not read yet, or not to be had */
float arena_clash_run(float frame);             /* how far each chip is from its slot towards the other then, in the game's measure */
const char *arena_clash_read(const unsigned char *layout, unsigned long long size);
#define ARENA_LAYOUT 0x334bc51f0aull            /* (the arena's layout.arc: its path's hash40) */
void arena_clash_want(void);                    /* (gpu_arena_faces.c: read it, on its thread) */
/* 1 when there is something to paint it with (the player's own font). */
int arena_board_ready(void);
/* What it has to show now: painted by its own thread if that is something new. */
void arena_board_show(const ArenaBoard *b);
/* The newest picture finished (RGBA), or NULL; version changes with it. */
const unsigned char *arena_board_picture(unsigned *version);
