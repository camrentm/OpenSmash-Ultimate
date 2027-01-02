/* What Random's page and the online lists (hle_random_pool.c) ask of the thread that draws them (gpu_random.c). */
#pragma once
/* The fighters Random can be, over any fighter select (hle_random_pool.c, gpu_random_page.h) */
enum { SET_RANDOM_MAX = 86, SET_RANDOM_COLUMNS = 12, SET_RANDOM_ROWS = 2 };
enum { SET_RANDOM_PLAYERS = 8 };
typedef struct {                                          /* number: net_discord_core.h's. Zeroed first, compared by its bytes */
    int count; unsigned char number[SET_RANDOM_MAX];
    int players;                                          /* 0: the page of a fighter select. Else an arena's, to look at only: whose lists there are */
    struct { char name[32]; int known, sure, own; } player[SET_RANDOM_PLAYERS];   /* known: their game has told its list */
} SetRandom;
typedef struct { int player, cursor, sure; unsigned char on[SET_RANDOM_MAX]; } SetRandomNow;   /* player: whose list is shown (an arena's). cursor: a fighter's place, or -1 the row for the kind of random, -2 the button for all fighters on, -3 all off */
/* (the game's thread) every frame of a fighter select; tag: say which button opens it */
void set_random_show(const SetRandom *n, const SetRandomNow *now, int tag, int open);
int set_random_there(void);                               /* it is drawn: it can be opened */
int set_random_up(void);                                  /* 0 no, 1 its tag, 2 the page */
int set_random_draw(float w, float h);
/* Online: who the other player's Random could be, as their game says it, over the loading and the results. Zeroed first, compared by its bytes */
typedef struct {
    int when, player;                                       /* 0 nobody, 1 before the fight, 2 in it (not shown), 3 after it */
    int there, sure, odd;                                 /* there: their fighter came from Random; odd: who they have is not on their list */
    int count, ons, rolled;                               /* rolled: their fighter's place, -1 none */
    unsigned char number[SET_RANDOM_MAX], on[SET_RANDOM_MAX];
    char name[44], who[36];
} SetRandomTheirs;
void set_random_theirs(const SetRandomTheirs *n);
int set_random_card_up(void);
int set_random_card_draw(float w, float h);
/* (gpu_menu.c, the thread that presents, with the settings closed) */
int random_overlay_shown(void);
void random_overlay_draw(float w, float h);
