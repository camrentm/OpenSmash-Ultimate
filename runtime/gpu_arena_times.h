/* How long the steps are of what is shown between two rounds of an arena (gpu_arena_scene.h). The host counts on it too: everybody's
 * time to get ready begins as it ends (hle_arena_groups.c arena_round_step). */
#pragma once
#define SCENE_RESULT_MS 1100u
#define SCENE_WHY_MS 900u
#define SCENE_MOVE_MS 1750u
#define SCENE_MANY_MS 2400u   /* (six or more change places: the pairs start one after the other) */
#define SCENE_MANY 6
#define SCENE_OUT_MS 700u
#define SCENE_OUTS_MS 1000u   /* (more than one leaves: one after the other) */
#define SCENE_IN_MS 700u
#define SCENE_NEW_MS 550u
#define SCENE_ALL_MS (SCENE_RESULT_MS + SCENE_WHY_MS + SCENE_MANY_MS + SCENE_OUTS_MS + SCENE_IN_MS + SCENE_NEW_MS)
static inline unsigned scene_move_ms(unsigned moves, unsigned out) { return moves + out >= SCENE_MANY ? SCENE_MANY_MS : moves + out ? SCENE_MOVE_MS : 0; }
static inline unsigned scene_out_ms(unsigned out) { return out > 1 ? SCENE_OUTS_MS : out ? SCENE_OUT_MS : 0; }
/* All of it. moves: how many go to another section; out: how many lose their place; in: how many get one. */
static inline unsigned arena_scene_ms(unsigned moves, unsigned out, unsigned in) {
    return SCENE_RESULT_MS + (moves + out + in ? SCENE_WHY_MS : 0) + scene_move_ms(moves, out) + scene_out_ms(out) + (in ? SCENE_IN_MS : 0) + SCENE_NEW_MS;
}
