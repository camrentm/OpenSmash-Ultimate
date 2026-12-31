/* What is shown between two rounds of an arena with several fights: how it went, why everybody moves, and the moves one after the other.
 * It knows the places before and after, and works out from them where every chip is at a time; the host's places are the end of it, whatever
 * happens in between. Only what follows from those places and results is said of anybody. (hle_arena_groups.c plays it, gpu_arena_board.c
 * paints its words; the tests and the preview use it as it is.) Places are in the screen's 1920 x 1080. */
#pragma once
#include <math.h>
#include <string.h>
#include "gpu_arena_board.h"
#include "gpu_arena_times.h"

enum { SCENE_RESULT, SCENE_WHY, SCENE_MOVE, SCENE_OUT, SCENE_IN, SCENE_NEW, SCENE_END, SCENE_STEPS };   /* (its steps, in order: how it went; the tags; who stays in the sections goes to the new one, over the open mat; who lost his place goes to the line; the next ones come in; the new pairs) */
/* A place: 1 + ring * 2 + seat; the k-th in the line; the k-th on the stands; 0: none. */
#define PLACE_LINE 16
#define PLACE_STANDS 32
#define SCENE_LINE_MOST 6   /* (that many are shown there) */
typedef struct { float x, y; } ScenePt;

typedef struct { ScenePt a, b; float bow, wave, late, span; } SceneWay;   /* (bow: how far it swings to its left; wave: the same, first to one side and then to the other; late: the part of the step it waits first; span: the part it takes, 0: all the rest) */
#define SCENE_KNOTS 48
typedef struct ArenaScene {
    unsigned rings, hill, won, loose;        /* (loose: a bit a player who is no longer in it: something else became of him) */
    unsigned char from[8], to[8], line;      /* (line: how many stood in it before) */
    unsigned char tag[8], num[8];            /* TAG_*, and the section it names */
    unsigned planned, start[SCENE_STEPS];    /* (ms from its beginning) */
    SceneWay way[3][8];                      /* (SCENE_MOVE, SCENE_OUT, SCENE_IN) */
    ScenePt path[8][SCENE_KNOTS + 1];        /* (SCENE_MOVE for `mat`, a bit a player: where each is at so many times of it) */
    unsigned mat, tries;                     /* (tries: how many beginnings have been looked at; least: how bad the best one is) */
    float turn[8], span, least;
} ArenaScene;

static inline int scene_slot(unsigned p) { return p >= 1 && p <= 8; }
static inline ScenePt scene_place(unsigned rings, unsigned p, unsigned line) {
    ScenePt at = { 0, 0 };
    if (scene_slot(p)) arena_slot_place(rings, (p - 1) >> 1, (p - 1) & 1, &at.x, &at.y);
    else if (p >= PLACE_STANDS) arena_stand_place(p - PLACE_STANDS, &at.x, &at.y);
    else if (p >= PLACE_LINE) arena_wait_place(line, p - PLACE_LINE, &at.x, &at.y);
    return at;
}
static inline float scene_ease(float t) { return t <= 0 ? 0 : t >= 1 ? 1 : t * t * (3 - 2 * t); }
static inline ScenePt scene_on(const SceneWay *w, float t) {   /* (t: of its step, 0 .. 1) */
    float dx = w->b.x - w->a.x, dy = w->b.y - w->a.y, l = sqrtf(dx * dx + dy * dy), e = scene_ease((t - w->late) / (w->span > 0 ? w->span : 1 - w->late));
    ScenePt p = { w->a.x + dx * e, w->a.y + dy * e };
    if (l > 1) { float s = w->bow * sinf(3.1415927f * e) + w->wave * sinf(6.2831853f * e); p.x += dy / l * s; p.y -= dx / l * s; }
    return p;
}
/* Over the open mat. Eight chips change places on it at once and have to pass each other, and nobody may run over another one or his name.
 * So each has a path of its own: first they all swing out to the same side and one new pair goes after the other; then, over and over,
 * who are too near at a time are moved apart there, and the way in between is drawn smooth again. A few beginnings are tried. */
#define SCENE_NAME_W 62.f     /* (half of a long name; its lines are from 30 to 58 below the chip's middle) */
#define SCENE_NAME_TOP 30.f
#define SCENE_NAME_LOW 58.f
#define SCENE_TRIES 60
static inline float scene_name_gap(ScenePt c, ScenePt n) {   /* from a chip's edge to another one's name; below 0: on it */
    float x = fmaxf(0, fabsf(c.x - n.x) - SCENE_NAME_W), top = n.y + SCENE_NAME_TOP - c.y, low = n.y + SCENE_NAME_LOW - c.y;
    return hypotf(x, top > 0 ? top : low < 0 ? -low : 0) - ARENA_CHIP_R;
}
static inline float scene_gap(ScenePt a, ScenePt b) { return fminf(hypotf(a.x - b.x, a.y - b.y) - 2 * ARENA_CHIP_R, fminf(scene_name_gap(a, b), scene_name_gap(b, a))); }
static inline ScenePt scene_along(const ScenePt *p, float t) {   /* (a smooth line through the path's points) */
    float at = (t <= 0 ? 0 : t >= 1 ? 1 : t) * SCENE_KNOTS;
    int k = at >= SCENE_KNOTS ? SCENE_KNOTS - 1 : (int)at;
    float z = at - (float)k, z2 = z * z, z3 = z2 * z, wa = -0.5f * z + z2 - 0.5f * z3, wb = 1 - 2.5f * z2 + 1.5f * z3, wc = 0.5f * z + 2 * z2 - 1.5f * z3, wd = 0.5f * (z3 - z2);
    ScenePt a = p[k ? k - 1 : 0], b = p[k], c = p[k + 1], d = p[k + 2 <= SCENE_KNOTS ? k + 2 : SCENE_KNOTS];
    return (ScenePt){ wa * a.x + wb * b.x + wc * c.x + wd * d.x, wa * a.y + wb * b.y + wc * c.y + wd * d.y };
}
static inline void scene_push(ScenePt *a, ScenePt *b) {   /* (apart, if they are too near: as if each were a box with round corners, larger than a chip and its name need) */
    float x = (a->x - b->x) / 127, y = (a->y - b->y) / 121, near_ = x * x * x * x + y * y * y * y;
    if (near_ >= 1) return;
    x = x * x * x / 127; y = y * y * y / 121;
    float l = hypotf(x, y), much = fminf(20, (1 - sqrtf(sqrtf(near_))) * 58);
    if (l < 1e-9f) { x = l = 1; y = 0; }
    x *= much / l; y *= much / l;
    a->x += x; a->y += y; b->x -= x; b->y -= y;
}
static inline float scene_paths_try(ScenePt path[8][SCENE_KNOTS + 1], const SceneWay *w, unsigned who, const float *turn, float span, float ms, int try_) {   /* (how bad it is) */
    ScenePt first[8][SCENE_KNOTS + 1];
    unsigned dice = (unsigned)try_ * 2654435761u;
    float swing = (try_ & 1 ? -1.f : 1.f) * (0.15f + 0.12f * (float)(try_ / 2 % 5)), apart = 1e9f, fast = 0, kink = 0;
    for (unsigned i = 0; i < 8; i++) {
        float dx = w[i].b.x - w[i].a.x, dy = w[i].b.y - w[i].a.y, late = turn[i], side = swing, over = span;
        dice = dice * 1103515245u + 12345u;
        if (try_ >= 4) { over = 0.7f; late = (float)(dice >> 16 & 255) / 255 * 0.3f; }
        if (try_ >= 10 && !(dice >> 24 & 3)) side = -side;
        for (int k = 0; k <= SCENE_KNOTS; k++) {
            float e = scene_ease(((float)k / SCENE_KNOTS - late) / over), out = side * sinf(3.1415927f * e);
            path[i][k] = first[i][k] = (ScenePt){ w[i].a.x + dx * e + dy * out, w[i].a.y + dy * e - dx * out };
        }
        path[i][SCENE_KNOTS] = first[i][SCENE_KNOTS] = w[i].b;
    }
    for (int round = 0; round < 300; round++) {
        float soft = round < 260 ? 0.5f : 0.1f;
        for (unsigned i = 0; i < 8; i++) if (who >> i & 1) {   /* (what was added to its first way is spread along it: the ends stay) */
            float x = 0, y = 0;
            for (int k = 1; k < SCENE_KNOTS; k++) {
                ScenePt *p = &path[i][k];
                const ScenePt *f = &first[i][k];
                float hx = p->x - f->x, hy = p->y - f->y;
                p->x += soft * ((x + p[1].x - f[1].x) / 2 - hx); p->y += soft * ((y + p[1].y - f[1].y) / 2 - hy);
                x = hx; y = hy;
            }
        }
        for (int k = 1; k < SCENE_KNOTS; k++) {
            for (int twice = 0; twice < 2; twice++) for (unsigned i = 0; i < 8; i++) for (unsigned j = i + 1; j < 8; j++) if (who >> i & who >> j & 1) scene_push(&path[i][k], &path[j][k]);
            for (unsigned i = 0; i < 8; i++) if (who >> i & 1) {   /* (on the mat, below its upper edge and above the front ropes) */
                ScenePt *p = &path[i][k];
                p->y = fminf(676, fmaxf(258, p->y));
                float half = arena_mat_half(p->y) - 10;
                p->x = fminf(ARENA_BIG_X + half, fmaxf(ARENA_BIG_X - half, p->x));
            }
        }
    }
    for (int k = 0; k < 3 * SCENE_KNOTS; k++) {
        ScenePt at[8];
        for (unsigned i = 0; i < 8; i++) if (who >> i & 1) {
            at[i] = scene_along(path[i], (float)k / (3 * SCENE_KNOTS));
            for (unsigned j = 0; j < i; j++) if (who >> j & 1) apart = fminf(apart, scene_gap(at[i], at[j]));
            const ScenePt *p = &path[i][k / 3];
            if (k % 3) continue;
            fast = fmaxf(fast, hypotf(p[1].x - p->x, p[1].y - p->y) * SCENE_KNOTS / ms);
            if (k) kink = fmaxf(kink, hypotf(p[-1].x - 2 * p->x + p[1].x, p[-1].y - 2 * p->y + p[1].y));
        }
    }
    return fmaxf(0, 1 - apart) * 40 + fmaxf(0, fast - 1) * 20 + fmaxf(0, kink - 8) * 2 + (fast + kink * 0.1f) * 0.01f;   /* (below 0.1: nothing is wrong with it) */
}
/* One more beginning, about 1.5 ms of work: between two rounds a frame has time for one. 0: there is no need for another. */
static inline int arena_scene_try(ArenaScene *s) {
    ScenePt path[8][SCENE_KNOTS + 1];
    if (s->tries >= SCENE_TRIES || (s->tries && s->least < 0.1f)) return 0;
    float bad = scene_paths_try(path, s->way[0], s->mat, s->turn, s->span, (float)(s->start[SCENE_OUT] - s->start[SCENE_MOVE]), (int)s->tries);
    if (!s->tries++ || bad < s->least) { s->least = bad; memcpy(s->path, path, sizeof path); }
    return 1;
}
/* Two chips with their names: how near they are, as if they were round. */
static inline float scene_apart(ScenePt a, ScenePt b) { float x = a.x - b.x, y = (a.y - b.y) * 0.86f; return sqrtf(x * x + y * y); }
#define SCENE_ROOM 118.f
/* The ways beside the mat, of one step: each swings out and waits as is best for all, so that they pass each other and nobody runs through another. */
typedef struct { ScenePt at[8][25]; } SceneSeen;   /* (where all are, at 25 times of the step) */
static inline float scene_cost(const SceneWay *w, const SceneSeen *all, unsigned who, unsigned i) {
    float sum = (fabsf(w->bow) + fabsf(w->wave)) * 0.05f + w->late * 12;
    ScenePt was = w->a;
    for (int s = 0; s <= 24; s++) {
        ScenePt p = scene_on(w, (float)s / 24);
        for (unsigned j = 0; j < 8; j++) {
            if (j == i || !(who >> j & 1)) continue;
            ScenePt q = all->at[j][s];
            float near_ = SCENE_ROOM - scene_apart(p, q);
            if (near_ > 0) sum += near_ * near_ * 0.2f;
            near_ = fminf(158 - fabsf(p.x - q.x), 164 - fabsf(p.y - q.y));   /* (and room for the tags, where there is some) */
            if (near_ > 0) sum += near_ * 0.2f;
        }
        float over = p.x < ARENA_BIG_X + 560 ? p.y - 688 : 0;   /* (not behind the band) */
        if (over > 0) sum += over * over * 0.5f;
        float fast = hypotf(p.x - was.x, p.y - was.y) - 95;   /* (no faster than the eye can follow) */
        if (fast > 0) sum += fast * fast * 0.5f;
        was = p;
    }
    return sum;
}
static inline void scene_ways(SceneWay *w, unsigned who, unsigned goes, const float *from) {   /* (from: nobody starts before his) */
    SceneSeen all;
    for (unsigned i = 0; i < 8; i++) for (int s = 0; s <= 24; s++) all.at[i][s] = scene_on(&w[i], (float)s / 24);
    for (int round = 0; round < 6; round++) {
        int better = 0;
        for (unsigned i = 0; i < 8; i++) {
            if (!(goes >> i & 1)) continue;
            SceneWay best = w[i], way = w[i];
            float least = scene_cost(&way, &all, who, i);
            for (int late = 0; late < 5; late++) if (from[i] + (float)late * 0.1f <= (w[i].span > 0 ? 1.001f - w[i].span : 0.45f)) for (int wave = -3; wave <= 3; wave++) for (int bow = -10; bow <= 10; bow++) {
                way.wave = (float)wave * 30; way.bow = (float)bow * 20; way.late = from[i] + (float)late * 0.1f;
                float c = scene_cost(&way, &all, who, i);
                if (c < least - 0.01f) { least = c; best = way; better = 1; }
            }
            w[i] = best;
            for (int s = 0; s <= 24; s++) all.at[i][s] = scene_on(&best, (float)s / 24);
        }
        if (!better) break;
    }
}
/* Why somebody moves, out of nothing but the places and who has won. */
static inline void scene_tag(ArenaScene *s, unsigned i) {
    unsigned a = s->from[i], b = s->to[i], ring = (b - 1) >> 1, was = (a - 1) >> 1;
    s->tag[i] = TAG_NONE; s->num[i] = 0;
    if (scene_slot(a) && !scene_slot(b)) { s->tag[i] = b >= PLACE_STANDS ? TAG_STANDS : b ? TAG_LINE : TAG_NONE; return; }
    if (!scene_slot(a)) { if (a && scene_slot(b)) s->tag[i] = TAG_NEXT; return; }
    if (s->hill) {
        s->tag[i] = ring < was ? TAG_UP : ring > was ? TAG_DOWN : !ring && s->won >> i & 1 ? TAG_TOP : TAG_STAYS;
        s->num[i] = (unsigned char)(ring + 1);
        return;
    }
    unsigned had = 8, has = 8;
    for (unsigned j = 0; j < 8; j++) {
        if (j == i) continue;
        if (scene_slot(s->from[j]) && (s->from[j] - 1) >> 1 == was) had = j;
        if (scene_slot(s->to[j]) && (s->to[j] - 1) >> 1 == ring) has = j;
    }
    s->tag[i] = has == 8 ? TAG_WAITS : has != had ? TAG_NEW : TAG_STAYS;
}
/* With the places after the round known (to): the steps there are, the tags and all the ways but the paths on the mat (arena_scene_try). */
static inline void arena_scene_begin(ArenaScene *s) {
    static const short FRONT[2][4] = { { ARENA_BIG_X + 248, ARENA_BIG_X - 248, ARENA_BIG_X + 388, ARENA_BIG_X - 388 }, { ARENA_BIG_X, ARENA_BIG_X + 418, ARENA_BIG_X - 418, 0 } };
    unsigned there = 0, stay = 0, out = 0, in = 0, used = 0, n = 0, line = 0, moves = 0, shifts = 0;
    ScenePt wait[8] = { { 0, 0 } };
    s->loose = 0;
    for (unsigned i = 0; i < 8; i++) {
        scene_tag(s, i);
        if (s->to[i] >= PLACE_LINE && s->to[i] < PLACE_STANDS) line++;
        if (!s->from[i] || !s->to[i]) { s->loose |= 1u << i; continue; }
        there |= 1u << i;
        if (scene_slot(s->from[i])) { if (scene_slot(s->to[i])) { stay |= 1u << i; if (s->from[i] != s->to[i]) moves |= 1u << i; } else out |= 1u << i; }
        else if (scene_slot(s->to[i])) in |= 1u << i;
        else if (s->from[i] != s->to[i]) shifts |= 1u << i;
    }
    for (unsigned i = 0; i < 8; i++) {   /* the three steps' ends */
        ScenePt a = scene_place(s->rings, s->from[i], s->line), b = scene_place(s->rings, s->to[i], line), front = a;
        if (!(there >> i & 1)) { for (int k = 0; k < 3; k++) s->way[k][i] = (SceneWay){ b, b, 0, 0, 0, 0 }; continue; }
        if (out >> i & 1) {   /* (to the mat's front edge, at the place that is nearest; from there behind the last one in the line) */
            unsigned best = 4;
            for (unsigned k = 0; k < 4; k++) if (!(used >> k & 1) && FRONT[s->rings > 2][k] && (best == 4 || fabsf((float)FRONT[s->rings > 2][k] - a.x) < fabsf((float)FRONT[s->rings > 2][best] - a.x))) best = k;
            if (best < 4) { used |= 1u << best; front = (ScenePt){ FRONT[s->rings > 2][best], 674 }; }
            if (s->to[i] >= PLACE_STANDS || !(in | shifts)) wait[i] = b;   /* (nobody moves after him: at once to where he stays) */
            else {
                unsigned k = s->line;
                for (unsigned j = 0; j < 8; j++) k += out >> j & 1 && s->to[j] < s->to[i];
                wait[i] = scene_place(s->rings, PLACE_LINE + k, s->line + (unsigned)__builtin_popcount(out));
            }
        } else wait[i] = stay >> i & 1 ? b : a;
        if (stay >> i & 1) front = b;
        s->way[0][i] = (SceneWay){ a, front, 0, 0, 0, 0 };
        s->way[1][i] = (SceneWay){ front, wait[i], 0, 0, 0, 0 };
        s->way[2][i] = (SceneWay){ wait[i], b, 0, 0, 0, 0 };
        n += out >> i & 1;
    }
    float turn[8] = { 0 }, zero[8] = { 0 };
    unsigned many = (unsigned)__builtin_popcount(moves | out) >= SCENE_MANY, k = 0;
    if (many) {   /* (one new pair after the other, and who has to leave with the first) */
        for (unsigned g = 0; g < s->rings; g++) {
            unsigned any_ = 0;
            for (unsigned i = 0; i < 8; i++) if (moves >> i & 1 && (s->to[i] - 1u) >> 1 == g) { turn[i] = (float)k * 0.1f; any_ = 1; }
            k += any_;
        }
    }
    s->mat = moves | out ? stay | out : 0; s->span = many ? 0.7f : 1; s->tries = moves | out ? 0 : SCENE_TRIES; memcpy(s->turn, turn, sizeof turn);
    memset(turn, 0, sizeof turn);
    if (n > 1) for (unsigned i = 0; i < 8; i++) if (out >> i & 1) {   /* (the one next to the line goes first) */
        for (unsigned j = 0; j < 8; j++) turn[i] += j != i && out >> j & 1 && s->way[1][j].a.x > s->way[1][i].a.x;
        turn[i] *= 0.4f / (float)(n - 1);
        s->way[1][i].span = 0.6f; s->way[1][i].late = turn[i];
    }
    scene_ways(s->way[1], there, out, turn);
    scene_ways(s->way[2], there, in | shifts | (in ? out : 0), zero);
    unsigned t = SCENE_RESULT_MS, any = moves | out | in;
    s->start[SCENE_RESULT] = 0;
    s->start[SCENE_WHY] = t; t += any ? SCENE_WHY_MS : 0;
    s->start[SCENE_MOVE] = t; t += scene_move_ms((unsigned)__builtin_popcount(moves), n);
    s->start[SCENE_OUT] = t; t += scene_out_ms(n);
    s->start[SCENE_IN] = t; t += in | shifts ? SCENE_IN_MS : 0;
    s->start[SCENE_NEW] = t; t += SCENE_NEW_MS;
    s->start[SCENE_END] = t;
    s->planned = 1;
}
static inline void arena_scene_plan(ArenaScene *s) { arena_scene_begin(s); while (arena_scene_try(s)) { } }
/* How much of something there is that comes at a, takes `in` ms, and is gone `out` ms after b. */
static inline float scene_there(float t, float a, float in, float b, float out) {
    float x = fminf((t - a) / in, 1 - (t - b) / out);
    return x < 0 ? 0 : x > 1 ? 1 : x;
}
static inline float scene_part(const ArenaScene *s, int step, float t) {   /* (how far that step is, 0 .. 1) */
    float a = (float)s->start[step], b = (float)s->start[step + 1];
    return t <= a ? 0 : t >= b ? 1 : (t - a) / (b - a);
}
/* A chip's place at t (ms). Not planned yet: where it was. */
static inline ScenePt arena_scene_chip(const ArenaScene *s, unsigned i, float t) {
    if (!s->planned || t < (float)s->start[SCENE_MOVE]) return scene_place(s->rings, s->from[i], s->line);
    int k = t < (float)s->start[SCENE_OUT] ? 0 : t < (float)s->start[SCENE_IN] ? 1 : 2;
    if (!k && s->mat >> i & 1) return scene_along(s->path[i], scene_part(s, SCENE_MOVE, t));
    return scene_on(&s->way[k][i], scene_part(s, SCENE_MOVE + k, t));
}
/* Who has won is a little larger, who has lost a little fainter: as long as they stand where they fought. */
static inline float arena_scene_look(const ArenaScene *s, unsigned i, float t, float *dim) {
    float end = (float)(s->planned ? s->start[SCENE_MOVE] : 0xffffff), much = scene_there(t, 100, 200, end, 250);
    int beaten = 0;
    for (unsigned j = 0; j < 8; j++) beaten |= j != i && s->won >> j & 1 && scene_slot(s->from[j]) && scene_slot(s->from[i]) && (s->from[j] - 1) >> 1 == (s->from[i] - 1) >> 1;
    much = scene_ease(much);
    *dim = beaten ? 1 - 0.38f * much : 1;
    return s->won >> i & 1 && scene_slot(s->from[i]) ? 1 + 0.12f * much : 1;
}
/* The rest of the picture: the strips with their words, how open the mat is, the tags. */
typedef struct { float heads, open, word, tags, band; int over; } SceneLook;   /* (word: "Winner!" and the wins; over: the strips say how it was, not how it will be) */
static inline SceneLook arena_scene_rest(const ArenaScene *s, float t) {
    float why = s->planned ? (float)s->start[SCENE_WHY] : 1e9f, move = s->planned ? (float)s->start[SCENE_MOVE] : 1e9f, out = s->planned ? (float)s->start[SCENE_OUT] : 1e9f, new_ = s->planned ? (float)s->start[SCENE_NEW] : 1e9f, end = s->planned ? (float)s->start[SCENE_END] : 1e9f;
    int moves = out > move;
    SceneLook l;
    l.open = moves ? scene_ease(scene_there(t, move - 120, 240, out - 220, 220)) : 0;
    l.over = t < (moves ? move + (out - move) / 2 : new_);
    l.heads = moves ? 1 - scene_there(t, move - 120, 200, new_ - 200, 200) : 1;
    l.word = t < why ? 1 : fmaxf(0, 1 - (t - why) / 140);
    l.tags = scene_there(t, why + 60, 180, end - 260, 200);
    l.band = scene_there(t, 0, 200, end - 200, 200);
    return l;
}
/* A tag above its chip: nothing of it may lie on another chip or its name, nor on the tag of one who goes before it. */
#define SCENE_TAG_UP 80
#define SCENE_TAG_W 186
#define SCENE_TAG_H 38
static inline float scene_tag_clear(const ArenaScene *s, const ScenePt at[8], unsigned who, unsigned i) {
    float x = at[i].x, y = at[i].y - SCENE_TAG_UP, least = 1;
    for (unsigned j = 0; j < 8; j++) {
        if (j == i || !(who >> j & 1)) continue;
        float dx = fmaxf(0, fabsf(at[j].x - x) - SCENE_TAG_W / 2.f), dy = fmaxf(0, fabsf(at[j].y - y) - SCENE_TAG_H / 2.f), gap = sqrtf(dx * dx + dy * dy) - 56;
        float nx = fabsf(at[j].x - x) - SCENE_TAG_W / 2.f - 56, ny = fabsf(at[j].y + ARENA_NAME_DOWN - y) - SCENE_TAG_H / 2.f - 16;
        gap = fminf(gap, fmaxf(nx, ny));
        if (s->tag[j] && (s->won >> j & 1) >= (s->won >> i & 1) && ((s->won >> j & 1) > (s->won >> i & 1) || j < i)) gap = fminf(gap, fmaxf(fabsf(at[j].x - x) - SCENE_TAG_W, fabsf(at[j].y - at[i].y) - SCENE_TAG_H) + 14);
        least = fminf(least, gap / 14);
    }
    return least < 0 ? 0 : least;
}
