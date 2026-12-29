/* The slots for every ring's fight, painted into one picture (gpu_arena_board.c). Places are in the screen's 1920 x 1080. */
#pragma once
#define ARENA_BOARD_X 500   /* (the picture's place on the screen: the game's own ring, and above it the rule's row) */
#define ARENA_BOARD_Y 0
#define ARENA_BOARD_W 1420   /* (to the screen's edge: who waits stands there) */
#define ARENA_BOARD_H 700
#define ARENA_ROW_X 790
#define ARENA_ROW_Y 6
#define ARENA_ROW_W 690
#define ARENA_ROW_H 80
#define ARENA_SLOT_NEAR 72   /* (a chip let go this near to a slot's middle is meant for it) */
typedef struct ArenaBoard {   /* (memset it first: two are compared byte by byte) */
    unsigned rings, rule;   /* (rule: the rule's row alone, and its number) */
    int art;   /* our own background is up: its painted rings are the frames */
    int moving;   /* chips are on their way: nothing is drawn where they pass */
    int holding, over;   /* this player's chip is in the hand; over: the slot it is at, 1 + ring * 2 + seat, or 0 */
    int hand_x, hand_y;   /* where the game shows its hand, 0: nowhere: the slots are cut out there, for they are drawn over it */
    struct { unsigned state, own, taken[2]; } ring[4];   /* (state: RING_EMPTY .. RING_OVER) */
    struct { int x, y, side, low, won; unsigned wins, streak; } chip[8];   /* (won: the fight just over; a chip's middle, x 0: none; side: where its flame goes, -1 left, 1 right; low: the wins go below the name, for the game's "Next" is above) */
} ArenaBoard;
/* The arena's background with a ring for every fight (media/arena_rings2.jpg to 4, drawn for OpenSmash by tools/arena_art.html):
 * the renderer shows it in the place of the game's own picture while the arena has more than one ring. */
enum { ARENA_ART_NONE, ARENA_ART_ROOM, ARENA_ART_POST };   /* (the room, and the piece of its one ring the game lays over it) */
extern volatile int arena_art_shown;   /* the rings on the one last drawn; 0: the game's own */
int arena_art_rings(void);   /* (hle_arena_groups.c) how many it should have now, 0: the game's own picture */
/* That picture, 1920 x 1080 BGRA; NULL: not read yet (a thread of its own is at it) or not there. */
const unsigned char *arena_art_pixels(int rings);
/* Which of the game's two pictures this is, by its size and a sum over its first 128 KB as they lie in memory. */
static inline int arena_art_which(unsigned w, unsigned h, unsigned long long sum) {
    return w == 1920 && h == 1080 && sum == 0xdd404a5c717a6cf3ull ? ARENA_ART_ROOM : w == 258 && h == 760 && sum == 0xe0bc10b51b4b4a25ull ? ARENA_ART_POST : ARENA_ART_NONE;
}
static inline int arena_art_size(unsigned w, unsigned h) { return (w == 1920 && h == 1080) || (w == 258 && h == 760); }
/* A slot's middle: two rings beside each other, three and four in two rows. */
static inline void arena_slot_place(unsigned rings, unsigned ring, unsigned seat, float *x, float *y) {
    if (arena_art_shown > 1 && (unsigned)arena_art_shown == rings) {   /* (on the painted rings: the back row is a little nearer together) */
        float side = ring & 1 ? 1.f : -1.f, out = rings == 2 ? 201.5f : ring >> 1 ? 212.5f : 192.5f;
        *x = 885.f + (rings == 3 && ring == 2 ? 0 : side * out) + (seat ? 78.f : -78.f);
        *y = rings == 2 ? 430.f : ring >> 1 ? 532.f : 342.f;
        return;
    }
    *x = 740.f + 330.f * (float)(ring & 1) + (seat ? 68.f : -68.f);
    *y = rings > 2 ? 350.f + 176.f * (float)(ring >> 1) : 430.f;
}
/* Where the k-th of n who wait stands: on the walkway, from four on in two rows. */
static inline void arena_wait_place(unsigned n, unsigned k, float *x, float *y) {
    *x = 1430.f + 180.f * (float)(n > 3 ? k % 3 : k);
    *y = n > 3 ? (k < 3 ? 440.f : 572.f) : 505.f;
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
/* 1 when there is something to paint it with (the player's own font). */
int arena_board_ready(void);
/* What it has to show now: painted by its own thread if that is something new. */
void arena_board_show(const ArenaBoard *b);
/* The newest picture finished (RGBA), or NULL; version changes with it. */
const unsigned char *arena_board_picture(unsigned *version);
