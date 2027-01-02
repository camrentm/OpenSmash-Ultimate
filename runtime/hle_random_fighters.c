/* The game's fighters by net_discord_core.h's numbers, for Random's page (hle_random_pool.c). */
#include <string.h>

#include "host.h"
#include "net_discord_core.h"
#include "net_results.h"
#include "random_pool.h"

unsigned long long set_fighter_id(int number) {   /* its ui_chara id: 0xC1 over the hash40 of "ui_chara_" and its key */
    const char *key = discord_fighter_key(number), *part[2] = {"ui_chara_", key};
    u32 c = ~0u;
    u64 n = 0;
    if (!key) return 0;
    for (int j = 0; j < 2; j++) for (const char *s = part[j]; *s; s++, n++) {
        c ^= (u8)*s;
        for (int k = 0; k < 8; k++) c = c >> 1 ^ (c & 1 ? 0xEDB88320u : 0);
    }
    return 0xC1ull << 56 | n << 32 | (u32)~c;
}
int set_fighter_number_of(u64 chara) {
    char key[24];
    return results_fighter_key(chara, key, sizeof key) ? discord_fighter_of_key(key) : -1;
}
/* The fighters this player may take: those the game itself draws a random one from (main+0x2311200, read in its code:
 * not hidden, and main+0x1797560 (id, 0, 0), there and unlocked). Asked on the game's thread. */
int set_fighter_can_pick(Cpu *c, u64 chara) {
    u64 a = ld64(0x710532f730ull), b = a ? ld64(a + 8) : 0, db = b ? ld64(b + 0x168) : 0;
    if (!db) return 0;
    Cpu keep = *c;
    c->x[0] = db; c->x[1] = chara;
    rt_call(c, 0x71032638e0ull);
    int hidden = (int)(c->x[0] & 1), there = 0;
    *c = keep;
    if (!hidden) {
        c->x[0] = chara; c->x[1] = 0; c->x[2] = 0;
        rt_call(c, 0x7101797560ull);
        there = (int)(c->x[0] & 1);
        *c = keep;
    }
    return there;
}
