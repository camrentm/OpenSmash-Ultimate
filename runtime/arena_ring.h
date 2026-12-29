/* A Battle Arena with several rings and rollback (hle_arena_groups.c -> hle_rb_core.c online_setup_try). */
#ifndef ARENA_RING_H
#define ARENA_RING_H
/* why: 0 rollback may play it, else hle_rb_match.h's reason (somebody looks on, the other fighter's address not known both
 * ways); ip: the other fighter's; salt: the same number on both sides, another for each pair of players; at: the two's places in
 * the match (their stations), own: which of them is this game's. */
typedef struct ArenaFight { int why, own, at[2]; unsigned ip, salt; } ArenaFight;
int arena_ring_mate_left(void);   /* 1: the other fighter of that fight is no longer in the arena (half a second and more) */
int arena_ring_fight(ArenaFight *f);   /* 0: not in an arena of several rings (or not known): as any other arena */
#endif
