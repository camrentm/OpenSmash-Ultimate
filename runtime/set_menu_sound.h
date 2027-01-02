/* The menus' sounds for Random's page (hle_random_pool.c): read out of the player's own files, and mixed into what the output device plays,
 * after everything the game itself has done. The game is not asked to play them: nothing of its state changes. */
#pragma once
#include <stdint.h>
enum { MENU_SOUND_OPEN, MENU_SOUND_MOVE, MENU_SOUND_PICK, MENU_SOUND_BACK, MENU_SOUND_NO, MENU_SOUNDS };   /* NO: a row that can't be picked */
void set_menu_sounds_want(void);        /* they are read, with the page */
int set_menu_sounds_wanted(void);
void set_menu_sound_play(int which);    /* (any thread) */
int set_menu_sounds_read(const uint8_t *audio, uint64_t n, const uint8_t *bank, uint64_t bank_n);   /* (once) se_common.nus3audio and .nus3bank; how many of them are there */
void set_menu_sound_mix(int16_t *out, unsigned frames, float volume);   /* (the output's thread) onto 48 kHz stereo */
