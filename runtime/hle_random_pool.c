/* Which fighters Random can be (random_pool.h; the settings' "Random fighter menu" off, or SSBU_RANDOM_MENU=0: none of this, the game's own Random).
 *
 * In the game (13.0.5, read off the binary). A list of fighters is a vector of their ids (begin, end, room; the id's low 40 bits name
 * the fighter). Random is ui_chara_random.
 *   BUILD    (list)          every fighter that is there and unlocked, in an order drawn with the game's own random numbers
 *   RESOLVE  (panel, costume, list, how)   the fighter select's: a panel (+ 0x10 the tile) that has Random gets a fighter: the list is
 *                            mixed again, its last one is taken out (BUILD when it is empty). So nobody comes twice until all have been
 *   PICK     ()              the other menus' (the preferred fighter online): the same from DECK, until one comes that is no Mii
 * Before either draws, the list is left with those that are switched on; what was taken out is put back after it. Nobody left: a new
 * list, as the game does.
 *
 * The Miis: BUILD has the three, but they are not to be had with Random. RESOLVE takes them out when the player has made none
 * of the kind drawn, PICK goes on to the next. So the page does not show them, and with anything changed they are left out as well.
 *
 * "True Random": a new whole list before every draw, so each has the same chance each time, whoever came before.
 *
 * Smashdown (the scene's kind 5) has only those that have not been played yet in its list: there it is never made anew.
 *
 * In a Battle Arena everybody's list can be looked at (the minus button): each game tells the others its own ("arena" below).
 *
 * With every fighter on and True Random off nothing of the game's is changed. */
#define _CRT_SECURE_NO_WARNINGS
#include <stdio.h>
#include <stdlib.h>
#include <string.h>

#include "config_folder.h"
#include "gpu_random.h"
#include "net.h"
#include "net_discord_core.h"
#include "random_pool.h"
#include "set_menu_sound.h"
#include "settings.h"

#define BUILD         0x71017aacc0ull
#define RESOLVE       0x7101a0d540ull
#define PICK          0x710179f700ull
#define DECK          0x710530e308ull
#define SELECT_UPDATE 0x7101831c30ull
#define MATCH_PANELS  0x7105308760ull    /* who plays in the match to come: + 0x38 the first of 8, 0x1c8 each, laid out as a panel's + 0x1f0 */
#define FILES         0x710532f8c8ull
#define FILES_ASK     0x7103311740ull    /* ([FILES + 8], place, a panel's + 0x1f0): read that fighter's files ahead */
#define ROLL          0x7101a1cb30ull    /* (view, its entry of a panel): who a panel with Random will be; the game does it as Random is chosen */
#define LOW40         0xFFFFFFFFFFull
#define RANDOM_ID     0xfd5f7fa78ull    /* hash40("ui_chara_random") */
enum { FIGHTERS = SET_RANDOM_MAX, KIND_SMASHDOWN = 5, LIST_MAX = 256, PADS = 9 };
enum { MII_FIRST = 71, MII_LAST = 73 };
enum { SWAP_FIRST = 64 };
static const u8 SWAP[5] = {65, 66, 68, 64, 67};   /* (the fighter select has Inkling, Ridley, Simon, Richter, King K. Rool) */
enum { A = 1 << 0, B = 1 << 1, X = 1 << 2, MINUS = 1 << 11, LEFT = 1 << 12, UP = 1 << 13, RIGHT = 1 << 14, DOWN = 1 << 15 };
enum { GONE_MS = 1500 };                       /* the select has had no frame for this long: it is gone, not just stuck (a slow disk) */
enum { UP_MS = 250, DEAF_MS = 120, HOLD_MS = 320, AGAIN_MS = 70 };
enum { VIEW_COMES = 3, VIEW_GOES = 5 };


static SRWLOCK lock = SRWLOCK_INIT;
typedef struct { u8 off[FIGHTERS]; int others_off, sure; } Pool;
static Pool pool;   /* others: fighters of mods, which have no place in the page */
static struct {
    ULONGLONG up_at, since, step_at, seen[PADS];
    int listed, can, open, owner, cursor, column, way, dirty;
    int has[PADS], mute[PADS];                 /* has: this player's panel shows Random */
    unsigned held[PADS];
    SetRandom page;
} at;
static int kind_now = -1;                      /* the fighter select's, while one is up (the game's thread) */
static u64 orig_resolve, orig_pick, orig_update;
static volatile LONG menu_off;                 /* (the settings) everything here as if it were not there, from the next frame on */
int random_menu_on(void) { return !menu_off; }

static int mii(int n) { return n >= MII_FIRST && n <= MII_LAST; }

/* ---- what is kept ---------------------------------------------------------------------------- */
/* (SSBU_RANDOM_INI, for tests: two games of one folder, each with its own list) */
static const char *list_file(void) {
    const char *e = getenv("SSBU_RANDOM_INI");
    return e && *e ? e : config_path(CONFIG_RANDOM);
}
static void pool_read(void) {
    char v[1024];
    const char *path = list_file();
    if (settings_ini_get(path, "random", "menu", v, sizeof v)) menu_off = !strcmp(v, "off");
    if (settings_ini_get(path, "random", "true_random", v, sizeof v)) pool.sure = !strcmp(v, "on");
    if (!settings_ini_get(path, "random", "off", v, sizeof v)) return;
    for (char *t = strtok(v, " ,"); t; t = strtok(NULL, " ,")) {
        if (!strcmp(t, "others")) pool.others_off = 1;
        for (int i = 0; i < FIGHTERS && discord_fighter_key(i); i++) if (!strcmp(t, discord_fighter_key(i))) pool.off[i] = 1;
    }
}
static void pool_write(const u8 *off, int others_off, int sure) {
    char v[1024];
    size_t n = 0;
    v[0] = 0;
    for (int i = 0; i < FIGHTERS && discord_fighter_key(i); i++)
        if (off[i] && !mii(i)) n += (size_t)snprintf(v + n, sizeof v - n, "%s%s", n ? " " : "", discord_fighter_key(i));
    if (others_off) snprintf(v + n, sizeof v - n, "%sothers", n ? " " : "");
    const char *path = list_file();
    settings_ini_set(path, "random", "true_random", sure ? "on" : "off");
    settings_ini_set(path, "random", "off", v);
}

void random_menu_set(int on) {
    InterlockedExchange(&menu_off, !on);
    settings_ini_set(list_file(), "random", "menu", on ? "on" : "off");
}

/* ---- online: each game says who its player's Random could be ------------------------------------ */
/* The list as it was when the fighter was drawn, not as it is now: it may have been changed since */
static struct { u64 id; Pool of; } drawn[8];   /* (the game's thread) */
static int ndrawn;
static void drawn_keep(u64 id, const Pool *of) { drawn[ndrawn % 8].id = id & LOW40; drawn[ndrawn++ % 8].of = *of; }
int random_pool_mine(u64 tile, u64 chara, int *random, int *sure, u8 on[16]) {
    memset(on, 0, 16);
    *random = *sure = 0;
    if (!orig_update || menu_off) return 0;
    *random = (tile & LOW40) == RANDOM_ID;
    AcquireSRWLockShared(&lock);
    Pool w = pool;
    SetRandom page = at.page;
    ReleaseSRWLockShared(&lock);
    for (int i = ndrawn - 1; i >= 0 && i >= ndrawn - 8; i--) if (drawn[i % 8].id == (chara & LOW40)) { w = drawn[i % 8].of; break; }
    int any = 0, n = 0;
    for (int i = 0; i < page.count; i++) any |= !w.off[page.number[i]];
    for (int i = 0; i < page.count; i++) if (!any || !w.off[page.number[i]]) { on[page.number[i] / 8] |= (u8)(1 << page.number[i] % 8); n++; }   /* (nobody on: anyone) */
    *sure = w.sure;
    fprintf(stderr, "[random] online: this player's fighter %s Random (tile %010llx), %d of %d on%s: said to the other game\n", *random ? "came from" : "is not from",
            (unsigned long long)(tile & LOW40), n, page.count, w.sure ? ", true random" : "");
    return page.count > 0;
}
static int number_of(u64 id);
static SetRandomTheirs theirs;                 /* (the game's thread) */
void random_theirs(int player, int random, int sure, u64 chara, const u8 on[16]) {
    SetRandomTheirs t = theirs;
    if (!orig_update || menu_off) return;
    t.player = player; t.there = random; t.sure = sure; t.count = t.ons = 0; t.rolled = -1;
    AcquireSRWLockShared(&lock);
    SetRandom page = at.page;
    ReleaseSRWLockShared(&lock);
    int n = number_of(chara);
    t.odd = n >= 0 && !(on[n / 8] >> n % 8 & 1);
    for (int i = 0; i < page.count; i++) {
        int k = page.number[i];
        t.number[i] = (u8)k; t.on[i] = on[k / 8] >> k % 8 & 1;
        t.ons += t.on[i]; t.count++;
        if (k == n) t.rolled = i;
    }
    snprintf(t.who, sizeof t.who, "%s", n >= 0 && discord_fighter_name(n) ? discord_fighter_name(n) : "");
    if (!memcmp(&t, &theirs, sizeof t)) return;
    theirs = t;
    fprintf(stderr, "[random] online: player %d says: %s Random, %d of %d on%s, %s%s\n", player + 1, random ? "from" : "not from", t.ons, t.count, sure ? ", true random" : "", t.who,
            random && t.odd ? ", who is NOT one of them" : "");
    set_random_theirs(&theirs);
}
void random_theirs_name(const char *name) {
    if (!orig_update) return;
    snprintf(theirs.name, sizeof theirs.name, "%s", name);
    set_random_theirs(&theirs);
}
void random_theirs_when(int when) {
    if (!orig_update || (!when && !theirs.when && !theirs.there)) return;
    if (!when) memset(&theirs, 0, sizeof theirs);
    theirs.when = when;
    set_random_theirs(&theirs);
}

/* ---- an arena: everybody's list, to look at ------------------------------------------------------ */
/* While this player is in an arena, wherever in it, its game says its list as it is now to those it talks to, once a second: an id of the
 * game's own says whose it is, the arena's list of players has the same. An older game does not know the message and leaves it.
 * The arena (read off the binary): session [[SESSION_ROOT] + 8] + 0x88; its stations + 0xa010, 0x78 each: + 8 the id, + 0x38 the name */
#define SESSION_ROOT  0x71052c4c58ull
#define SCENE_ROOT    0x710523cd78ull
enum { S_SELF = 0x9ff8, S_PRESENT = 0xa000, S_LIST = 0xa010, S_KIND = 0x269c0, STATIONS = 16, STATION = 0x78, S_NAME = 0x38 };
enum { LIST_BYTES = 32, LIST_TYPE = 13, TELL_MS = 1000, LOOK_MS = 50 };   /* 13 | "RLS" | 1 | true random | 0 0 | the id | a bit a fighter */
typedef struct { u64 id; u32 src; int sure; u8 on[16]; } Told;
static Told told[STATIONS];
static SRWLOCK told_lock = SRWLOCK_INIT;
static struct {                                /* (lock) */
    int up, open, owner, way, players;
    u64 id[SET_RANDOM_PLAYERS], who;           /* who: whose list is looked at */
    ULONGLONG since, look_at, tell_at;
} arena;
static void list_write(u8 b[LIST_BYTES], u64 id, int sure, const u8 on[16]) {
    memset(b, 0, LIST_BYTES);
    b[0] = LIST_TYPE; b[1] = 'R'; b[2] = 'L'; b[3] = 'S'; b[4] = 1; b[5] = (u8)!!sure;
    for (int i = 0; i < 8; i++) b[8 + i] = (u8)(id >> 8 * i);
    memcpy(b + 16, on, 16);
}
static int list_read(const u8 *b, u32 len, Told *t) {
    if (len != LIST_BYTES || b[0] != LIST_TYPE || b[1] != 'R' || b[2] != 'L' || b[3] != 'S' || b[4] != 1) return 0;
    t->id = 0; t->sure = b[5] & 1;
    for (int i = 0; i < 8; i++) t->id |= (u64)b[8 + i] << 8 * i;
    memcpy(t->on, b + 16, 16);
    return t->id != 0;
}
static int list_take(u32 src, const void *data, u32 len) {   /* (the netplay client's thread) */
    Told t;
    if (!list_read(data, len, &t)) return 0;
    t.src = src;
    AcquireSRWLockExclusive(&told_lock);
    int at = -1;
    for (int i = 0; i < STATIONS; i++) {
        if (told[i].id == t.id) { at = told[i].src == src ? i : -2; break; }   /* (nobody speaks for another) */
        if (!told[i].id && at == -1) at = i;
    }
    if (at >= 0) told[at] = t;
    ReleaseSRWLockExclusive(&told_lock);
    return 1;
}
static u64 arena_session(void) {               /* 0: this player is in no arena */
    u64 a, b, s, kind;
    return kernel_read64(SESSION_ROOT, &a) && a && kernel_read64(a + 8, &b) && b && kernel_read64(b + 0x88, &s) && s && kernel_read64(s + S_KIND, &kind) &&
           ((u32)kind == 7 || (u32)kind == 8) ? s : 0;
}
static int arena_room_up(void) {               /* the arena's own screen: "OnlineMeleeRoomS..." */
    u64 q, x, p, a, b;
    return kernel_read64(SCENE_ROOT, &q) && q && kernel_read64(q + 0x20, &x) && x && kernel_read64(x + 0x60, &p) && p &&
           kernel_read64(p + 0x10, &a) && kernel_read64(p + 0x18, &b) && a == 0x654d656e696c6e4full && b == 0x536d6f6f5265656cull;
}
static void station_name(u64 at, char out[32]) {
    size_t k = 0;
    for (u32 i = 0; i < 10; i++) {
        u64 v;
        u32 ch = kernel_read64(at + 2 * i, &v) ? (u32)v & 0xffff : 0;
        if (!ch) break;
        if (ch >= 0xd800 && ch < 0xe000) ch = '?';
        if (ch < 0x80) out[k++] = (char)ch;
        else if (ch < 0x800) { out[k++] = (char)(0xc0 | ch >> 6); out[k++] = (char)(0x80 | (ch & 63)); }
        else { out[k++] = (char)(0xe0 | ch >> 12); out[k++] = (char)(0x80 | (ch >> 6 & 63)); out[k++] = (char)(0x80 | (ch & 63)); }
    }
    out[k] = 0;
}
static void list_all(SetRandom *page) {        /* (locked) the fighters of the page; before any fighter select: all there are */
    *page = at.page;
    if (page->count) return;
    for (int i = 0; i < FIGHTERS && discord_fighter_key(i); i++) {
        int n = i < SWAP_FIRST || i >= SWAP_FIRST + 5 ? i : SWAP[i - SWAP_FIRST];
        if (!mii(n)) page->number[page->count++] = (u8)n;
    }
}
static void arena_step(void) {                 /* (with the controllers) */
    ULONGLONG now = GetTickCount64();
    AcquireSRWLockExclusive(&lock);
    if (menu_off) arena.up = arena.open = at.open = 0;
    int due = !menu_off && now >= arena.look_at, choosing = at.open || (at.up_at && now - at.up_at < GONE_MS);   /* (the arena's own fighter select is up, with its page) */
    if (due) arena.look_at = now + LOOK_MS;
    ReleaseSRWLockExclusive(&lock);
    if (!due) return;
    u64 s = arena_session(), self = 0, here = 0, id;
    if (s && (!kernel_read64(s + S_SELF, &self) || !kernel_read64(s + S_PRESENT, &here))) s = 0;
    int up = s && self && !choosing && arena_room_up();
    SetRandom page;
    SetRandomNow shown;
    Told of[SET_RANDOM_PLAYERS], mine = {0};
    memset(of, 0, sizeof of); memset(&shown, 0, sizeof shown);
    AcquireSRWLockExclusive(&lock);
    list_all(&page);
    int any = 0, tell = s && self && now >= arena.tell_at;
    for (int i = 0; i < page.count; i++) any |= !pool.off[page.number[i]];
    for (int i = 0; i < page.count; i++) if (!any || !pool.off[page.number[i]]) mine.on[page.number[i] / 8] |= (u8)(1 << page.number[i] % 8);   /* (nobody on: anyone) */
    mine.sure = pool.sure; mine.id = self;
    if (tell) arena.tell_at = now + TELL_MS;
    ReleaseSRWLockExclusive(&lock);
    u64 ids[STATIONS] = {0};
    for (int i = 0; s && i < STATIONS; i++) if (here >> i & 1 && kernel_read64(s + S_LIST + (u64)i * STATION + 8, &id)) ids[i] = id;
    AcquireSRWLockExclusive(&told_lock);
    for (int i = 0; i < STATIONS; i++) {       /* (who has gone is forgotten) */
        int there = 0;
        for (int j = 0; j < STATIONS; j++) there |= told[i].id == ids[j];
        if (told[i].id && !there) memset(&told[i], 0, sizeof told[i]);
    }
    for (int i = 0; i < STATIONS && up; i++) if (ids[i] && page.players < SET_RANDOM_PLAYERS) {
        int k = page.players++;
        of[k].id = ids[i];
        if (ids[i] == self) { of[k] = mine; page.player[k].known = page.player[k].own = 1; }
        else for (int j = 0; j < STATIONS; j++) if (told[j].id == ids[i]) { of[k] = told[j]; page.player[k].known = 1; }
        page.player[k].sure = of[k].sure;
        station_name(s + S_LIST + (u64)i * STATION + S_NAME, page.player[k].name);
    }
    ReleaseSRWLockExclusive(&told_lock);
    if (tell) {
        u32 ips[8];
        u8 b[LIST_BYTES];
        static int was = -1;
        int n = net_recent_peers(ips, 8, 15000);
        list_write(b, self, mine.sure, mine.on);
        for (int i = 0; i < n; i++) net_rb_send(ips[i], b, LIST_BYTES);
        if (n != was) fprintf(stderr, "[random] arena: this player's list goes to %d other game%s\n", n, n == 1 ? "" : "s");
        was = n;
    }
    up = up && page.players;
    AcquireSRWLockExclusive(&lock);
    int at_ = -1, first = 0;
    arena.up = up; arena.players = page.players;
    for (int i = 0; i < page.players; i++) { arena.id[i] = of[i].id; if (of[i].id == arena.who) at_ = i; if (!first && of[i].id != self) first = i + 1; }
    if (at_ < 0 && up) { at_ = first ? first - 1 : 0; arena.who = of[at_].id; }   /* (the one looked at has gone, or nobody was yet: another player) */
    if (!up) arena.open = 0;
    int open = arena.open;
    ReleaseSRWLockExclusive(&lock);
    if (up) {
        static int known = -1;
        int k = 0;
        for (int i = 0; i < page.players; i++) k += page.player[i].known;
        if (k != known) fprintf(stderr, "[random] arena: %d of the %d players' lists are known\n", k, page.players);
        known = k;
        shown.player = at_; shown.cursor = 0; shown.sure = of[at_].sure;
        for (int i = 0; i < page.count; i++) shown.on[i] = of[at_].on[page.number[i] / 8] >> page.number[i] % 8 & 1;
        set_random_show(&page, &shown, 1, open);
    }
}
/* (locked) The minus button opens it and closes it, as B does; left and right go from player to player. -1, or the sound it makes */
static int arena_pad(int pad, unsigned b, unsigned pressed, ULONGLONG now) {
    if (!arena.open) {
        if (!(pressed & MINUS) || at.mute[pad] || !set_random_there()) return -1;
        arena.open = 1; arena.owner = pad; arena.since = now; arena.way = (b & RIGHT ? 1 : 0) - (b & LEFT ? 1 : 0); arena.look_at = 0;
        for (int i = 0; i < PADS; i++) at.mute[i] = 1;
        fprintf(stderr, "[random] arena: player %d looks at the lists\n", pad + 1);
        return MENU_SOUND_OPEN;
    }
    if (pad != arena.owner || now - arena.since < DEAF_MS) return -1;
    if (pressed & (B | MINUS)) { arena.open = 0; arena.look_at = 0; return MENU_SOUND_BACK; }
    int way = !!(b & RIGHT) - !!(b & LEFT), step = way && way != arena.way, i = 0;
    arena.way = way;
    if (!step || arena.players < 2) return -1;
    while (i < arena.players - 1 && arena.id[i] != arena.who) i++;
    arena.who = arena.id[(i + way + arena.players) % arena.players];
    arena.look_at = 0;
    return MENU_SOUND_MOVE;
}

/* ---- the draw --------------------------------------------------------------------------------- */
static int number_of(u64 id) {                 /* -1: not one of the game's own */
    static struct { u64 id; int number; } known[LIST_MAX];
    static int n;
    id &= LOW40;
    for (int i = 0; i < n; i++) if (known[i].id == id) return known[i].number;
    int number = set_fighter_number_of(0xC1ull << 56 | id);
    if (number >= FIGHTERS) number = -1;
    if (n < LIST_MAX) { known[n].id = id; known[n++].number = number; }
    return number;
}
static int changed(const Pool *w) {            /* Random is not just the game's own */
    if (menu_off) return 0;
    int off = w->others_off, on = 0;
    for (int i = 0; i < FIGHTERS && discord_fighter_key(i); i++) if (mii(i)) continue; else if (w->off[i]) off = 1; else on = 1;
    return w->sure || (off && on);
}
/* Those that can't come go out of the list; how many are left. gone: they, in their order */
static int sieve(const Pool *w, u64 list, u64 *gone, int *ngone) {
    u64 from = ld64(list), end = ld64(list + 8), to = from;
    u8 seen[FIGHTERS] = {0};
    *ngone = 0;
    if (!from || end < from || (end - from) / 8 > LIST_MAX) return 0;
    int left = 0;
    for (u64 p = from; p < end; p += 8) {
        u64 id = ld64(p);
        int n = number_of(id), is = n < 0 ? !w->others_off : !w->off[n] && !mii(n);
        if (n >= 0 && w->sure && seen[n]) is = 0;   /* (one chance each) */
        if (is && n >= 0) seen[n] = 1;
        if (!is) { gone[(*ngone)++] = id; continue; }
        st64(to, id); to += 8;
        left++;
    }
    st64(list + 8, to);
    return left;
}
static void put_back(u64 list, const u64 *gone, int n) {   /* (into the room they had) */
    u64 end = ld64(list + 8);
    if (end + 8 * (u64)n > ld64(list + 16)) return;
    for (int i = 0; i < n; i++, end += 8) st64(end, gone[i]);
    st64(list + 8, end);
}
static void build(Cpu *c, u64 list) {
    Cpu keep = *c;
    c->x[0] = list;
    rt_call(c, BUILD);
    *c = keep;
}
typedef struct { u64 list, gone[LIST_MAX], end; int n; Pool of; } Sieved;
static void before_draw(Cpu *c, u64 list, int fixed, Sieved *s) {   /* fixed: the list is never made anew */
    s->list = list; s->n = 0;
    AcquireSRWLockShared(&lock);
    Pool w = s->of = pool;
    ReleaseSRWLockShared(&lock);
    if (changed(&w)) {
        int whole = w.sure && !fixed;
        if (whole) build(c, list);
        int left = sieve(&w, list, s->gone, &s->n);
        if (!left && !fixed && !whole) {       /* (all of them have been: from the start) */
            build(c, list);
            left = sieve(&w, list, s->gone, &s->n);
        }
        if (!left) { put_back(list, s->gone, s->n); s->n = 0; }   /* (nobody can come: as if all were on) */
        static int said;
        if (said < 60) { said++; fprintf(stderr, "[random] drawn from %d fighters, %d left out%s (select kind %d)\n", (int)((ld64(list + 8) - ld64(list)) / 8), s->n, w.sure ? ", true random" : "", kind_now); }
    }
    s->end = ld64(list + 8);
}
static void after_draw(const Sieved *s) {
    if (s->n && ld64(s->list + 8) <= s->end) put_back(s->list, s->gone, s->n);   /* (longer: the game made a new one) */
}
static void resolve(Cpu *c) {
    u64 panel = c->x[0], list = c->x[2];
    if (!list || (ld64(panel + 0x10) & LOW40) != RANDOM_ID) { rt_call(c, orig_resolve); return; }
    Sieved s;
    before_draw(c, list, kind_now == KIND_SMASHDOWN, &s);
    rt_call(c, orig_resolve);
    after_draw(&s);
    drawn_keep(ld64(panel + 0x18), &s.of);
    static int said;
    if (said < 60) { said++; fprintf(stderr, "[random] Random is %s\n", discord_fighter_name(number_of(ld64(panel + 0x18))) ? discord_fighter_name(number_of(ld64(panel + 0x18))) : "a fighter of a mod"); }
}
static void pick(Cpu *c) {
    Sieved s;
    before_draw(c, DECK, 0, &s);
    rt_call(c, orig_pick);
    after_draw(&s);
    drawn_keep(c->x[0], &s.of);
}

/* ---- the page over the fighter select --------------------------------------------------------- */
/* By a read that fails, not faults. Not VirtualQuery: in the game's memory, one region of gigabytes, each call takes milliseconds */
static int readable(u64 a, u64 n) {
#ifdef _WIN32
    u8 b;
    SIZE_T got;
    return a >= 0x10000 && ReadProcessMemory(GetCurrentProcess(), G2H(a), &b, 1, &got) && ReadProcessMemory(GetCurrentProcess(), G2H(a + n - 1), &b, 1, &got);   /* (less than a page: its two ends) */
#else
    u64 v;
    return a >= 0x10000 && kernel_read64(a & ~7ull, &v) && kernel_read64((a + n - 1) & ~7ull, &v);
#endif
}
static u64 through(u64 a, u64 by) { return readable(a + by, 8) ? ld64(a + by) : 0; }
/* The view: its hands + 0x238, its panels + 0x250, 16 bytes each, + 8 the thing itself */
static u64 view_in(u64 scene, int *other) {
    *other = (ld8(scene + 0x128) | ld8(scene + 0x129)) != 0;
    u64 view = through(through(scene, *other ? 0xf8 : 0xe8), 0x80);
    return view && readable(view, 0x260) ? view : 0;
}
static u64 panel_fighter(u64 view, int i) {     /* its fighter's id; 0: there is no such panel */
    u64 first = ld64(view + 0x250), end = ld64(view + 0x258);
    if (i < 0 || !first || end < first || end - first > 16 * 16 || first + 16 * (u64)i >= end) return 0;
    u64 panel = through(first + 16 * (u64)i, 8);
    return panel && readable(panel + 0x200, 8) ? ld64(panel + 0x200) & LOW40 : 0;
}
static int panel_random(u64 view, int i) { return panel_fighter(view, i) == RANDOM_ID; }
static int a_fighter(u64 id) {
    for (int i = 0; i < FIGHTERS && discord_fighter_key(i); i++) if ((set_fighter_id(i) & LOW40) == id) return 1;
    return 0;
}
/* Is the hand over the select's tile for Random, or over a panel that has it? As the game looks for the tile under it (main+0x1a130a8): the hand's place is
 * [[+ 0x20] + 0x100] + 0x60, and it is there when that is nowhere less than + 0x70; the tiles are [view + 0xdd0], 0xb0 bytes each: the
 * fighter's id, + 0x48 left, right, bottom, top. A panel's root pane is [[[[panel + 0x5e8] + 0x10] + 8] + 0x18], its place + 0x30; those that
 * are there stand in a row, each as far from the next, the others somewhere. x -960 to 960, y 540 to -540 */
enum { PANELS_TOP = -150 };
static int panel_place(u64 view, int i, float *x) {
    u64 first = ld64(view + 0x250), end = ld64(view + 0x258);
    if (!first || end < first || end - first > 16 * 16 || first + 16 * (u64)i >= end) return 0;
    u64 pane = through(through(through(through(through(first + 16 * (u64)i, 8), 0x5e8), 0x10), 8), 0x18);
    if (!pane || !readable(pane, 0xc8) || strncmp((const char *)G2H(pane + 0xb0), "set_panel_", 10)) return 0;
    *x = *(const float *)G2H(pane + 0x30);
    return 1;
}
static int on_random_panel(u64 view, float x, float y) {
    float a, b, c;
    if (y > PANELS_TOP || !panel_place(view, 0, &a) || !panel_place(view, 1, &b) || b - a < 50) return 0;
    int i = (int)((x - a) / (b - a) + 0.5f);
    return i >= 0 && i < 8 && panel_random(view, i) && panel_place(view, i, &c) && c - a - (b - a) * (float)i < 4 && c - a - (b - a) * (float)i > -4;
}
static int on_random(u64 view, int other, u64 hand) {
    u64 place = through(through(hand, 0x20), 0x100), tiles = through(view, other ? 0x1f0 : 0xdd0);
    if (!place || !readable(place + 0x60, 0x20) || !tiles || !readable(tiles, 16)) return 0;
    const float *at_hand = (const float *)G2H(place + 0x60);
    for (int i = 0; i < 4; i++) if (!(at_hand[i] >= at_hand[4 + i])) return 0;
    if (!other && on_random_panel(view, at_hand[0], at_hand[1])) return 1;
    u64 first = ld64(tiles), end = ld64(tiles + 8);
    if (!first || end <= first || end - first > 0xb0 * 256 || (end - first) % 0xb0) return 0;
    for (u64 t = first; t < end; t += 0xb0) {
        if (!readable(t, 0x58)) return 0;
        if ((ld64(t) & LOW40) != RANDOM_ID) continue;
        const float *edge = (const float *)G2H(t + 0x48);
        if (at_hand[0] >= edge[0] && at_hand[0] <= edge[1] && at_hand[1] >= edge[2] && at_hand[1] <= edge[3]) return 1;
    }
    return 0;
}
/* Who may open the page. Hand i is player i's: its own panel has Random, or the one whose coin it holds; or another has it (a computer
 * player's, say) and this one's has no fighter: with one, X is the game's, for its costume, but over the tile for Random or a panel with it */
static void whose(u64 view, int other, int has[PADS]) {
    int any = 0;
    u64 list = view + (other ? 0x198 : 0x238), first = ld64(list), end = ld64(list + 8);   /* (Squad Strike's view has other places: its tiles are [[view + 0x1f0]]) */
    memset(has, 0, PADS * sizeof *has);
    if (!first || end < first || end - first > 16 * 16) return;
    for (int i = 0; i < 8 && !other; i++) any |= panel_random(view, i);
    for (int i = 0; i < 8 && first + 16 * (u64)i < end; i++) {
        u64 hand = through(first + 16 * (u64)i, 8);
        if (!hand || !readable(hand + 0x28, 12)) continue;
        if (other) { has[i] = on_random(view, 1, hand); continue; }
        int own = (int)ld32(hand + 0x28);
        has[i] = panel_random(view, own) || panel_random(view, (int)ld32(hand + 0x30)) || (any && !a_fighter(panel_fighter(view, own))) || on_random(view, 0, hand);
    }
    has[8] = has[0];                           /* (handheld) */
}
static int random_menu_frame(int can, const int has[PADS]) {   /* (the game's thread, each frame of a fighter select) 1: closed, with something changed */
    SetRandomNow now;
    u8 off[FIGHTERS];
    can = can && !menu_off;
    int others = 0, sure = 0, write = 0, tag = 0;
    memset(&now, 0, sizeof now);
    AcquireSRWLockExclusive(&lock);
    at.up_at = GetTickCount64();
    at.can = can;
    memcpy(at.has, has, sizeof at.has);
    for (int i = 0; i < PADS; i++) tag |= has[i] && at.seen[i] && at.up_at - at.seen[i] < UP_MS;   /* (with a controller: a computer player has a hand too) */
    if (!can && at.open) at.open = 0;
    if (!at.open && at.dirty) { write = 1; at.dirty = 0; memcpy(off, pool.off, sizeof off); others = pool.others_off; sure = pool.sure; }
    now.cursor = at.cursor; now.sure = pool.sure;
    for (int i = 0; i < at.page.count; i++) now.on[i] = !pool.off[at.page.number[i]];
    int open = at.open;
    SetRandom page = at.page;
    ReleaseSRWLockExclusive(&lock);
    set_random_show(&page, &now, can && tag, open);
    if (write) pool_write(off, others, sure);
    return write;
}
static void roll_again(Cpu *c, u64 view) {     /* (the panels on Random have theirs from before the change) */
    Cpu saved = *c;
    for (int i = 0; i < 8; i++) if (panel_random(view, i)) {
        c->x[0] = view; c->x[1] = ld64(view + 0x250) + 16 * (u64)i;
        u64 panel = through(c->x[1], 8);
        rt_call(c, ROLL);
        *c = saved;
        /* (the match has had its fighter since Random was chosen: + 0x10 the tile, + 0x18 who plays, + 0x20 the costume) */
        u32 place = readable(panel + 0x150, 4) ? ld32(panel + 0x150) : 8;
        u64 match = MATCH_PANELS + 0x38 + 0x1c8ull * place, files = through(FILES, 0);
        if (place >= 8 || !readable(match, 0x28) || (ld64(match + 0x10) & LOW40) != RANDOM_ID) continue;
        st64(match + 0x18, ld64(panel + 0x208));
        st8(match + 0x20, ld8(panel + 0x210));
        if (!files || !(files = through(files, 8)) || place > 4) continue;
        c->x[0] = files; c->x[1] = place; c->x[2] = panel + 0x1f0;
        rt_call(c, FILES_ASK);
        *c = saved;
    }
}
static void update(Cpu *c) {
    u64 scene = c->x[0];
    int other = 0, has[PADS];
    u64 view = view_in(scene, &other);
    kind_now = (int)ld32(scene + 0xd8);
    AcquireSRWLockExclusive(&lock);
    if (GetTickCount64() - at.up_at >= GONE_MS) { at.listed = at.open = 0; at.cursor = 0; }   /* (just come up) */
    int listed = at.listed;
    ReleaseSRWLockExclusive(&lock);
    if (!listed) {
        SetRandom page;
        memset(&page, 0, sizeof page);
        for (int i = 0; i < FIGHTERS && discord_fighter_key(i); i++) {
            int n = i < SWAP_FIRST || i >= SWAP_FIRST + 5 ? i : SWAP[i - SWAP_FIRST];
            if (!mii(n) && set_fighter_can_pick(c, set_fighter_id(n))) page.number[page.count++] = (u8)n;
        }
        AcquireSRWLockExclusive(&lock);
        at.page = page; at.listed = 1;
        ReleaseSRWLockExclusive(&lock);
        static int said;
        if (said++ < 10) fprintf(stderr, "[random] fighter select: kind %d%s, %d fighters\n", kind_now, other ? ", with a view of its own" : "", page.count);
    }
    if (view) {
        u32 state = ld32(view + 0x138);
        whose(view, other, has);
        if (random_menu_frame(other || (state > VIEW_COMES && state != VIEW_GOES), has) && !other && kind_now != KIND_SMASHDOWN) roll_again(c, view);
    }
    rt_call(c, orig_update);
}

/* The places of the cursor: the fighters from 0 on, in the fighter select's rows; under them on one line the kind of random, -1, and the
 * buttons for everyone on and off, -2 and -3: up or down goes to what is nearest, and back to the column it came from */
static int moved(int from, int dx, int dy, int count, int *column) {
    enum { ROW = SET_RANDOM_COLUMNS, LINE = 3 };
    static const int OVER[LINE] = {3, 9, 11};
    int rows = (count + ROW - 1) / ROW, row = from < 0 ? rows : from / ROW;
    if (from >= 0) *column = from % ROW;
    if (dx) {
        int last = row == rows - 1 ? count - 1 - row * ROW : ROW - 1;
        if (from >= 0) return row * ROW + (*column + dx + last + 1) % (last + 1);
        int to = (-1 - from + dx + LINE) % LINE;
        *column = OVER[to];
        return -1 - to;
    }
    row = (row + dy + rows + 1) % (rows + 1);
    if (row == rows) return *column < 6 ? -1 : *column < 10 ? -2 : -3;
    return row * ROW + *column < count ? row * ROW + *column : count - 1;
}
/* A */
static void change(void) {                     /* (locked) */
    if (at.cursor >= at.page.count) return;
    if (at.cursor >= 0) pool.off[at.page.number[at.cursor]] ^= 1;
    else if (at.cursor == -1) pool.sure = !pool.sure;
    else { memset(pool.off, at.cursor == -3, sizeof pool.off); pool.others_off = at.cursor == -3; }
    at.dirty = 1;
}
void random_menu_pad(u32 id, u64 *buttons, i32 *lx, i32 *ly) {
    int pad = id & 0x20 ? 8 : (int)(id & 7), sound = -1;
    ULONGLONG now = GetTickCount64();
    if (!orig_update) return;
    arena_step();
    AcquireSRWLockExclusive(&lock);
    unsigned b = (unsigned)*buttons & (A | B | X | MINUS | LEFT | UP | RIGHT | DOWN);
    int still = *lx > -16384 && *lx < 16384 && *ly > -16384 && *ly < 16384;
    if (*lx > 16384) b |= RIGHT;
    if (*lx < -16384) b |= LEFT;
    if (*ly > 16384) b |= UP;
    if (*ly < -16384) b |= DOWN;
    unsigned pressed = b & ~at.held[pad];
    at.seen[pad] = now;
    int up = at.up_at && now - at.up_at < UP_MS;
    at.held[pad] = b;
    if (at.open && now - at.up_at >= GONE_MS) at.open = 0;
    if (arena.up) sound = arena_pad(pad, b, pressed, now);
    else if (up && at.can && !at.open && at.has[pad] && pressed & X && !at.mute[pad] && set_random_there()) {
        at.open = 1; at.owner = pad; at.since = now; at.way = 0;
        for (int i = 0; i < PADS; i++) at.mute[i] = 1;   /* (nobody's buttons are the game's) */
        sound = MENU_SOUND_OPEN;
        fprintf(stderr, "[random] player %d opens the page\n", pad + 1);
    } else if (at.open && pad == at.owner && now - at.since >= DEAF_MS) {
        int dx = !!(b & RIGHT) - !!(b & LEFT), dy = dx ? 0 : !!(b & DOWN) - !!(b & UP), way = dx + 2 * dy, step = way && way != at.way;
        if (step) at.step_at = now + HOLD_MS;
        else if (way && now >= at.step_at) { step = 1; at.step_at = now + AGAIN_MS; }
        at.way = way;
        if (pressed & (B | X)) { at.open = 0; sound = MENU_SOUND_BACK; fprintf(stderr, "[random] the page is closed\n"); }
        else if (pressed & A) { change(); sound = MENU_SOUND_PICK; }
        else if (step) { at.cursor = moved(at.cursor, dx, dy, at.page.count, &at.column); sound = MENU_SOUND_MOVE; }
    }
    if (at.mute[pad]) {
        if (!at.open && !arena.open && !*buttons && still) at.mute[pad] = 0;
        *buttons = 0; *lx = *ly = 0;
    }
    ReleaseSRWLockExclusive(&lock);
    if (sound >= 0) set_menu_sound_play(sound);
}

void random_pool_start(void) {
    const char *e = getenv("SSBU_RANDOM_MENU");
    if (e && *e == '0') { menu_off = 1; return; }
    if (!rt_module_main.build_id || strcmp(rt_module_main.build_id, "21450C647B8C5940ED5B68218EA128FD3C5D597D")) return;
    pool_read();
    set_menu_sounds_want();
    orig_resolve = rt_hook_function(RESOLVE, rt_native(resolve, "random: the fighter select's draw"));
    orig_pick = rt_hook_function(PICK, rt_native(pick, "random: the menus' draw"));
    if (orig_resolve && orig_pick) orig_update = rt_hook_function(SELECT_UPDATE, rt_native(update, "random: the fighter select"));
    if (orig_update) net_rb_first(list_take);
    else fprintf(stderr, "[random] a hook missed: Random stays the game's own\n");
}
