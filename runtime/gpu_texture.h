/* Maxwell texture headers and image layouts (see gpu_texture.c). */
#pragma once
#include "host.h"
#include <dxgiformat.h>

#ifdef __APPLE__
/* (macOS) ASTC, which Direct3D has no format for and Apple's GPUs read as it is: this stands for
 * it in TextureDesc.dxgi - blocks of w x h texels, linear or sRGB (macos/gpu_metal.m). */
#define DXGI_ASTC(w, h, srgb) ((DXGI_FORMAT)(0x4000 | (w) << 8 | (h) << 4 | (srgb)))
#define DXGI_IS_ASTC(f) (((u32)(f) & 0xF000) == 0x4000)
#endif

typedef struct TextureDesc {
    u64 address;                  /* GPU virtual address */
    u32 format, type, header_version, swizzle, srgb;
    u32 width, height, depth, levels, pitch;
    u32 block_height, block_depth;
    u32 bytes, bw, bh;            /* bytes per block, block width/height in texels */
    DXGI_FORMAT dxgi;
    u32 astc;                     /* (not macOS) ASTC: the NVN format tex_decode_rgba8 decodes it as (0x79 + block size, 0x87 + for sRGB), else 0;
                                     dxgi is then the RGBA8 the CPU decode produces, bytes/bw/bh still those of the blocks */
} TextureDesc;

/* Texture types in a header. */
enum { TIC_1D, TIC_2D, TIC_3D, TIC_CUBE, TIC_1D_ARRAY, TIC_2D_ARRAY, TIC_1D_BUFFER, TIC_2D_NO_MIPMAP, TIC_CUBE_ARRAY };

int tic_decode(const u32 *tic, TextureDesc *d);           /* 0 when the format is not supported */
/* A B5G6R5 render target (format 0xE8) read through a B5G6R5 header (0x15): the game's selectors
 * (stadium screens: out = B,G,R) assume the hardware's bit order for that pair, which the host
 * surfaces do not have, so red and blue swap. Exchange the R and B sources (2 <-> 4). */
static inline int rt565_read_swaps(u32 rt_format, u32 tic_format) { return rt_format == 0xE8 && tic_format == 0x15; }
static inline u32 swz_swap_rb(u32 sw) {
    u32 out = sw & ~0xFFFu;
    for (int i = 0; i < 4; i++) { u32 c = (sw >> (3 * i)) & 7; out |= (c == 2 ? 4u : c == 4 ? 2u : c) << (3 * i); }
    return out;
}
u64 texture_layer_size(const TextureDesc *d);
void texture_read(const TextureDesc *d, u64 guest, u32 layer, u32 level, u8 *out);
/* SSBU_SHOP_MENU's preview picture (tools/menu_button.py writes door_sign as its first block): texture_read knows it
 * as a renderer reads it and keeps where it lies in guest memory, and each renderer says when a draw uses the picture
 * there (texture_door_used, at its texture lookup), so hle_door.h knows that the main menu's OpenSmash button is the
 * picked one whichever renderer draws.
 * SSBU_MENU_LEVEL: the pictures of the Games & More level have the same sign with a number, 1 to 9, in its byte 9
 * (menu_button.py put_signs), those of OpenSmash's own row 10 to 14 (tools/menu_level.py), 17 to 24 those of
 * its places in the game's other screens (hle_door.h door_places), 25 to 28 those of its row in Options > Smash (door_row), 29 the six tiles of Options (door_wait), 30 the red mark (below); the button's own is number 0. Each number is
 * kept by itself: two are drawn at once while one picture fades into the next. gfx_door_signs is 1 or less until a numbered one was read, so that a draw compares
 * one address as before. */
#define DOOR_SIGNS 31                       /* (hle_door.h DOOR_COUNT) */
#define DOOR_NUMBER 9                       /* (the byte of the sign that holds its number) */
extern const unsigned char door_sign[16];   /* hle_door.h, in hle_hid.c */
extern u64 gfx_door_guest[DOOR_SIGNS];      /* where each sign's picture lies; 0 not read yet */
extern u64 gfx_door_seen[DOOR_SIGNS];       /* frames shown + 1 at its last use for a draw; 0 never */
extern u32 gfx_door_signs;                  /* the highest number read so far, + 1 */
extern u64 gfx_stat_presented;              /* (the renderer's: frames shown) */
/* The red mark on the side bar's letter (tools/menu_level.py add_unread) is a picture that is always drawn, so that it lies and moves as the game's
 * layout has it. Whether it is seen is ours (gfx_door_dot, from gpu_menu.c): texture_read gives it clear while every post is read. The game's
 * memory stays as it is, so a renderer keeps with each texture the look it was read for and reads it again when texture_dot says another. */
#define DOOR_DOT 30
extern volatile u32 gfx_door_dot;           /* 1: a post is not read yet */
static inline u32 texture_dot(u64 guest) {  /* 0: not that picture; else 1 clear, 2 red */
    return gfx_door_signs > DOOR_DOT && guest == gfx_door_guest[DOOR_DOT] ? 1 + gfx_door_dot : 0;
}
static inline void texture_door_used(u64 guest) {
    for (u32 i = 0; i < gfx_door_signs; i++)
        if (guest == gfx_door_guest[i] && guest) gfx_door_seen[i] = gfx_stat_presented + 1;
}
/* The number of the sign a picture's first block is; -1: none. */
static inline int door_sign_number(const u8 *block) {
    int n = block[DOOR_NUMBER];
    return n < DOOR_SIGNS && !memcmp(block, door_sign, DOOR_NUMBER) &&
           !memcmp(block + DOOR_NUMBER + 1, door_sign + DOOR_NUMBER + 1, 15 - DOOR_NUMBER) ? n : -1;
}
/* A picture was read from `guest`: which sign lies there now, if any. */
static inline void texture_door_read(u64 guest, int number) {
    for (u32 i = 0; i < gfx_door_signs; i++)
        if (gfx_door_guest[i] == guest && (int)i != number) gfx_door_guest[i] = 0;
    if (number < 0) return;
    gfx_door_guest[number] = guest;
    if (gfx_door_signs < (u32)number + 1) gfx_door_signs = (u32)number + 1;
}
u64 texture_3d_size(const TextureDesc *d);                /* level 0 of a 3D texture, every slice */
void texture_read_3d(const TextureDesc *d, u64 guest, u8 *out);   /* level 0, slice after slice */
