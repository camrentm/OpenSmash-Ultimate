/* Who Random can be (hle_random_pool.c): the fighters that are switched on in the page over the fighter select
 * (gpu_random_page.h), and whether each of them has the same chance every time. config/random.ini has both. */
#pragma once
#include "host.h"
void random_pool_start(void);                                    /* (host.c, once the modules are mapped) the hooks */
void random_menu_pad(u32 id, u64 *buttons, i32 *lx, i32 *ly);    /* (hle_hid.c) X opens the page for who has Random; it has the buttons while it is up */
/* Online (hle_rb_core.c, the game's thread). Who this player's Random could be when it was drawn: tile, chara: what the panel was given and
 * who plays; on: a bit a fighter, net_discord_core.h's numbers. 0: this game has no page for it, nothing is said */
int random_pool_mine(u64 tile, u64 chara, int *random, int *sure, u8 on[16]);
/* The same of the other player, as their game says it: shown until the fight, and again with the results */
void random_theirs(int player, int random, int sure, u64 chara, const u8 on[16]);
void random_theirs_name(const char *name);                       /* (UTF-8) */
void random_theirs_when(int when);                               /* 0 forget them, 1 before the fight, 2 in it, 3 after it */
/* The settings' switch (gpu_menu.c), at once: off, Random is the game's own, and nothing is told to other games or shown of them */
int random_menu_on(void);
void random_menu_set(int on);
/* (hle_random_fighters.c) net_discord_core.h's numbers and the game's ids; can_pick: it is there and unlocked (the game's thread) */
unsigned long long set_fighter_id(int number);                   /* 0: no such fighter */
int set_fighter_number_of(u64 chara);                            /* -1: not one of the game's own */
int set_fighter_can_pick(Cpu *c, u64 chara);
