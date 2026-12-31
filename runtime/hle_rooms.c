/* From Host or Join straight to the game's room screen (Local Wireless, "Rooms" in our side bar).
 *
 * The launcher's Host and Join start the game with SSBU_PRIVATE_PLAY (net_relay.c), from their page inside a running
 * game too: that one is closed and started again. The player then had to find the way through the side bar. So once in such a
 * start, when the main menu has been up for a second and nothing of ours lies over it, the game is asked to change the scene to
 * Local Wireless. It opens there on its first screen, where Create a Room and Rooms List are: the number its sequence
 * gives that screen is only -1, 1 or 2 (13.0.5 main+0x232d290), so neither can be asked for from outside.
 *
 * How the game is asked: by its own message for it, made by its own code. 13.0.5, all seen in the binary:
 *   main+0x17f4bb0  makes a "scenechange" message: x0 where (0xa0 bytes), x1 the sequence's name, x2 the name of the scene in
 *                   it, w3 a flag. The two names lie in it at + 8 and + 0x50, each a hash, a length and the letters; it reads
 *                   only the letters of those it is given and works out the rest.
 *   main+0x2363dc0  MenuSequenceScene's update (x0 the scene), run once a frame while the main menu is up.
 *   scene + 0x78    the controller of its child scene, that + 0x60 the child, that + 0x10 the child's name (as gpu_news.c reads it).
 *   scene + 0xe0    a byte: 1 once the sequence is to end.
 *   main+0x523cd78  the list of the places scenes run in, one in the other (+ 8 the next; the place begins 8 before its entry): + 0x38 what takes
 *                   messages there, + 0x8c a byte that is not 0 where nothing is to be sent. LocalSequenceScene hands a message on as
 *                   here (main+0x232ceb8): to the function at + 0x40 of each one's table, with it, the pair of 0x71_0523cd18 and the
 *                   place, and the message.
 *   main+0x22df1b0  what every sequence does with it: puts the asked one next and itself, with the scene it is in, behind that, and
 *                   ends once its child has. So B leads back to the main menu. The child ends by the same message: not seen
 *                   in its own code, inferred from the sequence, which only sees to a child that can't take messages yet.
 *   main+0x23309d0  makes LocalSequenceScene.
 * That the side bar sends this very message is not seen, only inferred: so each one the game makes is told to the log, and
 * a press on the side bar's Local Wireless shows its names and its flag.
 *
 * Nothing waits for it: where a check fails or the game does not go, the player is in the main menu as before, and the log says why.
 * Only with SSBU_MENU_LEVEL=1; SSBU_ROOMS_GO=0 leaves it out. Not tried in the real game yet. */
#ifdef _WIN32
#define _CRT_SECURE_NO_WARNINGS
#endif
#include <stdio.h>
#include <stdlib.h>
#include <string.h>
#include "host.h"
#include "module.h"
#include "frame_hooks.h"
#include "gpu_menu.h"
#include "net.h"

int rt_is_function(u64 addr);   /* (host.c) */

#define SCENE_CHANGE 0x71017f4bb0ull
#define SCENE_CHANGE_TABLE 0x71050a1100ull   /* (what the message begins with) */
#define MENU_UPDATE 0x7102363dc0ull
#define LOCAL_MAKE 0x71023309d0ull
#define PLACES 0x710523cd78ull
#define PLACES_TABLE 0x710523cd18ull
#define LOCAL_TOP_HASH 0xce73e50du           /* (LocalTopScene, as the game's code has it) */
enum { MENU_UP = 60, PLACES_MOST = 32, ROOMS_MOST_MS = 5000 };

static u64 change_original, update_original, make_original;
static int asked;               /* net_private_play: 1 Host, 2 Join; 0 once it is done or given up (the game's thread) */
static volatile LONG going;     /* 1: the game was asked and has not made the room screen yet */
static volatile u64 went_at;

static void given_up(const char *why) {
    asked = 0;
    fprintf(stderr, "[rooms] not opened by itself: %s. Local Wireless in the side bar opens it\n", why);
}

/* The letters of a name of the game's (a hash, a length, up to 0x3f letters); "" where there are none to read. */
static void name_read(u64 at, char out[0x40]) {
    u64 part[8] = {0};
    for (int i = 0; i < 8 && kernel_read64(at + 8ull * i, &part[i]); i++)
        if (memchr(&part[i], 0, 8)) break;
    memcpy(out, part, 0x40);
    out[0x3f] = 0;
}
static void name_write(u64 at, const char *letters) {
    st64(at, 0);
    u32 i = 0;
    do st8(at + 8 + i, (u8)letters[i]); while (letters[i++]);
}

static int menu_shown(u64 scene) {
    u64 control, child;
    char name[0x40];
    if (!kernel_read64(scene + 0x78, &control) || !control || !kernel_read64(control + 0x60, &child) || !child) return 0;
    name_read(child + 0x10, name);
    return !strcmp(name, "MainMenuScene");
}

static void ask(Cpu *c, u64 scene) {
    Cpu saved = *c;
    const u64 message = (c->sp - 0x200) & ~15ull, sequence = message + 0xa0, first = sequence + 0x48, pair = first + 0x48;   /* (below the caller's frame) */
    name_write(sequence, "LocalSequenceScene");
    name_write(first, "LocalTopScene");
    c->sp = message;
    c->x[0] = message; c->x[1] = sequence; c->x[2] = first; c->x[3] = 1;   /* (1 is what the game sends for the side bar's entry: read from its own message in the real game) */
    rt_call(c, change_original);
    if (ld64(message) != SCENE_CHANGE_TABLE || ld32(message + 0x50) != LOCAL_TOP_HASH) given_up("the game's scene change is not as this knows it");
    else {
        const char *which = asked == 1 ? "hosting" : "joining";
        asked = 0;
        went_at = rt_now_ns();
        InterlockedExchange(&going, 1);
        int told = 0;
        for (u64 at = ld64(PLACES + 8); at && at != PLACES && told < PLACES_MOST; at = ld64(at + 8)) {
            const u64 place = at - 8, takes = ld64(place + 0x38);
            if (!takes || ld8(place + 0x8c)) continue;
            st64(pair, PLACES_TABLE);
            st64(pair + 8, place);
            c->x[0] = takes; c->x[1] = pair; c->x[2] = message;
            rt_call(c, ld64(ld64(takes) + 0x40));
            told++;
        }
        if (ld8(scene + 0xe0)) fprintf(stderr, "[rooms] %s: the main menu makes way for the room screen (%d told)\n", which, told);
        else { InterlockedExchange(&going, 0); given_up("the main menu did not take the scene change"); }
    }
    *c = saved;
}

/* MenuSequenceScene's update: the game's, then ours for as long as something is asked. */
static void menu_update(Cpu *c) {
    static u64 of;
    static int up;
    const u64 scene = c->x[0];
    rt_call(c, update_original);
    if (!asked) return;
    if (!menu_shown(scene) || ld8(scene + 0xe0)) {
        if (up) given_up("the player went on to another screen");
        return;
    }
    if (up && of != scene) { given_up("the player went on to another screen"); return; }
    of = scene;
    if (++up < MENU_UP || menu_blocks_input()) return;   /* (the news of the start, or a page: once it is closed) */
    ask(c, scene);
}

/* Every scene change the game itself asks for (a few in a session): where to. */
static void change_told(Cpu *c) {
    char sequence[0x40], first[0x40];
    name_read(c->x[1] + 8, sequence);
    name_read(c->x[2] + 8, first);
    fprintf(stderr, "[rooms] the game changes the scene to %s / %s, flag %u\n", sequence, first, (u32)c->x[3] & 1);
    rt_call(c, change_original);
}

static void local_made(Cpu *c) {
    if (InterlockedExchange(&going, 0)) fprintf(stderr, "[rooms] the room screen opens, %u ms after\n", (unsigned)((rt_now_ns() - went_at) / 1000000));
    else fprintf(stderr, "[rooms] the room screen opens, as the player asked\n");
    rt_call(c, make_original);
}

static void frame_end(Cpu *c, const u64 args[8], void *ctx) {
    (void)c; (void)args; (void)ctx;
    if (going && rt_now_ns() - went_at > ROOMS_MOST_MS * 1000000ull && InterlockedExchange(&going, 0))
        given_up("the game is still in the main menu after 5 s");
}

/* (hle_fs.c, when the game mounts its data) */
void rooms_go_install(void) {
    static int done;
    const char *level = getenv("SSBU_MENU_LEVEL"), *off = getenv("SSBU_ROOMS_GO");
    if (done || !level || strcmp(level, "1") || (off && *off == '0')) return;
    done = 1;
    asked = net_private_play();
    if (!rt_module_main.build_id || strcmp(rt_module_main.build_id, "21450C647B8C5940ED5B68218EA128FD3C5D597D")) {
        if (asked) given_up("this version of the game is not known here");
        return;
    }
    if (!rt_is_function(SCENE_CHANGE) || !rt_is_function(MENU_UPDATE) || !rt_is_function(LOCAL_MAKE)) {
        if (asked) given_up("the game's functions for it are not where this knows them");
        return;
    }
    change_original = rt_hook_function(SCENE_CHANGE, rt_native(change_told, "a scene change of the game's"));
    make_original = rt_hook_function(LOCAL_MAKE, rt_native(local_made, "the room screen's sequence"));
    if (!asked) return;
    if (!change_original || !make_original || !frame_hook_add(FRAME_HOOK_END, 300, NULL, frame_end, NULL)) {
        given_up("a hook missed");
        return;
    }
    update_original = rt_hook_function(MENU_UPDATE, rt_native(menu_update, "the main menu's sequence"));
    if (!update_original) { given_up("a hook missed"); return; }
    fprintf(stderr, "[rooms] %s: the room screen opens once the main menu is up\n", asked == 1 ? "hosting" : "joining");
}
