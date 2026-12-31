#!/usr/bin/env python3
"""How the game's main menu is put together: names, places and sizes from the player's own files, nothing else.

Usage:
  main_menu_probe.py [--romfs-cfg <romfs.cfg>] [--full]      the main menu's own files, out of the game's data
  main_menu_probe.py <layout.arc | file.lc>... [--full]      extracted files (a mod's too)
  main_menu_probe.py [--romfs-cfg <romfs.cfg>] --scenes      which other menu screens and scripts there are, and their sizes
  main_menu_probe.py [--romfs-cfg <romfs.cfg>] --scene <name>... [--full]      the same told of other screens
  main_menu_probe.py [--romfs-cfg <romfs.cfg>] --find <word>... [--program <main>]      who names a thing of the menus

For planning changes to the main menu (tools/menu_button.py makes its shop button OpenSmash's own). Prints:
  - the layout: each screen's size and its panes (kind, place, size, the layout a part uses) under the menu's
    selector, the animations and the panes each one moves, the pictures' names and sizes;
  - each compiled Lua 5.3 script: its functions, how many instructions each has, the strings it names (panes, labels,
    animations, sequences), what it calls and which globals it sets.
A few hundred lines; --full prints every pane, animation, picture and function, and what planning a level of the menu needs
(tools/menu_level.py):
  - the menu's other scripts too (MORE_SCRIPTS); for each function its calls with their arguments and the tables it builds,
    key by key (tN: the table made at instruction N);
  - the label of each text pane (never the text), what a screen sets in the parts it uses, the panes of each group;
  - layout.info's names, in their order;
  - the pictures each select_ animation shows, and the keys (frame:value) of the ones that open and close the first levels,
    of the one the menu comes in with, of a button's show and hide, and of what its text looks like picked and not (BlinkOn,
    BlinkOff; of another screen, --scene, all that is seen of a button only while it is picked);
  - for the backgrounds, the menu, its middle and the event's button in Online > Smash (ours is a copy of it): the colours of each
    picture's corners and of its material, as the file has them (light, not the screen's values: menu_level.py light()), and those
    of the pictures the menu gives its parts;
  - which panes are turned or lie at another depth, and how each text pane is drawn (its flags, 1: with a shadow; its shadow's
    place and colours; its material's flags; its letters' size).

The menus behind the main menu are screens (scenes) of their own, each a layout archive and, for some, a script. --scenes lists
them: the scripts of the menus' folders, all of them (a file whose name is not known here by its hash40), and the layout
archives (the names known here, the others by hash). --scene tells of some as of the main menu, which is then left out: a
group (GROUPS: replays, option, online, sidebar, news, games; all: every group) or one screen or script by its name
(option_top). A script's string that is not a plain name is told there by its length alone.

--find looks for a word (pallet, say: the side bar) in the names of every compiled script the data has, whatever its folder, and
tells which functions have it, with those names and what they call; and in the names the game's program has (dump/exefs/main),
with the places in its code that ask for each and the functions of the program's own given beside the name (a script's call is given
to the scripts that way: a name and a function, in code or in a table). So it shows whether a screen is run by a script or by the program itself.

It only reads. No picture, text or instruction is printed: names, counts, places and sizes. The scripts have no debug
names, so a call's name is followed through the registers: argN is a function's Nth argument, upN a local of an outer
function whose name is not known, ? what could not be followed (a value that differs by the way taken, say).

Formats: SARC, FLYT, FLAN and BNTX as tools/css_layout.py and tools/menu_button.py read them (the parts', pictures' and
materials' fields: public layout editors' documentation, checked on made-up files only); Lua 5.3's from its published
source (ldump.c, lopcodes.h), checked against luac5.3. Numbers may be of either size: the file's header says."""
import argparse
import os
import re
import struct
import sys

sys.path.insert(0, os.path.join(os.path.dirname(os.path.abspath(__file__)), ".."))   # tools/, which this builds on
from css_layout import Error, pane_name, sarc_read, sections  # noqa: E402
from menu_button import LAYOUT, TEXTURES, textures  # noqa: E402
from menu_level import (coloured_by, material_colours,  # noqa: E402
                        CALL, CLOSURE, EQ, EXTRAARG, FORLOOP, FORPREP, GETTABLE, GETTABUP, GETUPVAL, JMP, LE, LOADBOOL,  # noqa: E402,F401
                        LOADK, LOADKX, LOADNIL, LT, LUA_DATA, MOVE, NEWTABLE, RETURN, SELF, SETLIST, SETTABLE, SETTABUP,
                        SETUPVAL, TAILCALL, TEST, TESTSET, TFORCALL, TFORLOOP, VARARG, Str, read_script)

SCRIPTS = tuple(f"ui/script/menu/main/{n}.lc" for n in ("main_menu", "main_menu_layer_top", "main_menu_layer_online"))
# (--full: `common` first, which every level hands its work to; the names are the ones main_menu.lc asks for)
MORE_SCRIPTS = tuple(f"ui/script/menu/main/main_menu_{n}.lc" for n in (
    "common", "button", "footer", "layer_other", "layer_collection", "layer_record", "layer_special", "layer_replay",
    "layer_kumite", "layer_homerun", "layer_dlc", "layer_online_melee")) + ("ui/script/common/state_function.lc",)
KEYS_OF = re.compile(r"^((dis)?appear_(\w+_top|osmash)|in|show|hide)$")   # the animations whose keys are told (--full)
COLOURED = re.compile(r"_bg$|^main_menu(_lct_center_00)?$|^(p4_online_top_btn3_06|online_top_btn3_0[345]|osmash_btn_online|online_melee_preview)$")   # (the layouts whose colours are told)
SCENE_KEYS = re.compile(r"^((dis)?appear\w*|in|out|show|hide|lay_\w+)$")   # (the same for another screen: --scene)
LOOKS = re.compile(r"^Blink(On|Off)$")                            # (and of these a text's: the pane's and its material's; all of a COLOURED one)
MOVED_IS = {"material": "m:", "data": "d:"}                        # (what an animation moves, where it is no pane)
SELECTOR = re.compile(r"selector", re.I)                          # the pane whose tree is printed
MENU = re.compile(r"selector|set_parts_btn|eshop", re.I)          # a layout with such a pane (or name) is one of the menu's
TOLD = re.compile(r"eshop|selector|btn|button|sequence|help|tip|decide|select|anim|layer", re.I)   # scripts: told in full
NAME = re.compile(r"[A-Za-z_][\w./:-]*", re.A)                    # (what may be told of a string in a layout: names, no text)
WIDTH = 170

# The menus' other screens. data.arc keeps its paths as hashes, so a name must be known to be asked for: these are of the public
# list of them (github.com/ultimate-research/archive-hashes), and main_menu.lc names its own scripts. ui/layout/patch: what
# later versions of the game brought.
SCENE_PATHS = ("ui/layout/menu/{0}/{0}/layout.arc", "ui/layout/patch/{0}/{0}/layout.arc")
SCENES = ("main_menu main_menu_footer pallet_menu other_popup com_frame com_bg_black com_bg_collection com_bg_help com_bg_local "
          "com_bg_melee com_bg_online com_bg_option com_bg_other com_bg_spirits title local_top local_top_subwindow "
          "local_mode_select help_top help_technique help_skill_list how_to_play option_top option_melee_top option_button_top "
          "option_button_top_subwindow option_button_select option_button_controller option_button_subwindow option_sound_top "
          "option_video option_language option_online option_online_other option_online_colorpop option_online_fightericnpop "
          "option_online_oppo_tag option_online_shortmsg option_online_shortmsg_popup colle_popup colle_replay "
          "colle_replay_detail colle_replay_filter colle_replay_subwindow colle_replay_edit colle_video colle_video_detail "
          "colle_card colle_count colle_fighter_top colle_fighter_list colle_getter colle_movie colle_playing "
          "colle_playing_report colle_present colle_shop_top colle_sound_test_top colle_tips_top colle_tips_list "
          "online_any online_buddy online_parallel online_priority online_room_top online_room_make online_room_search "
          "online_room_search_list online_room_detail online_room_subwindow online_watch online_competition_top "
          "online_tournament online_share_base online_share_top_a online_share_top_b online_share_top_c").split()
SCRIPT_FOLDERS = {
    "ui/script/menu/main": "main_menu main_menu_banner main_menu_bg_anim main_menu_button main_menu_common main_menu_footer "
                           "main_menu_information main_menu_layer_top main_menu_layer_melee main_menu_layer_spirits "
                           "main_menu_layer_other main_menu_layer_collection main_menu_layer_online main_menu_layer_special "
                           "main_menu_layer_kumite main_menu_layer_replay main_menu_layer_record main_menu_layer_online_melee "
                           "main_menu_layer_dlc main_menu_layer_homerun",
    "ui/script/menu/option": "option_top option_melee_top option_button_top option_button_select option_button_controller "
                             "option_sound_top option_language",
    "ui/script/menu/online": "online_any online_onmelee online_parallel online_priority online_room online_room_top online_watch",
    "ui/script/menu/collection": "collection_shop_top collection_tips_list collection_tips_top",
    "ui/script/menu/local": "local_top local_mode_select",
    "ui/script/menu/common": "com_bg_actor com_bg_anim com_bg_anim_collection com_bg_anim_eshop com_bg_anim_help com_bg_anim_local "
                             "com_bg_anim_melee com_bg_anim_online com_bg_anim_option com_bg_anim_other com_bg_anim_spirits "
                             "prize_list stage_select_actor stage_select_bgm",
    "ui/script/common": "state_function ui_camera_utility ui_common",
}
# What is asked for together: a place where an entry of OpenSmash's could go. (The scripts by name, SCRIPT_FOLDERS says where.)
GROUPS = {
    "replays": "colle_popup main_menu_layer_replay",                      # (Vault > Replays: a small window over the row)
    "option": "option_top option_button_top option_sound_top ui_common com_frame",   # (what option_top.lc asks for; the frame around it)
    "online": "online_room_top online_watch main_menu_layer_online_melee",
    "sidebar": "pallet_menu",
    "news": "main_menu_footer main_menu_information main_menu_banner",
    "games": "other_popup main_menu_layer_kumite main_menu_layer_homerun",
}


def ascii_only(text):
    """`text` with nothing a Windows console or a file it is sent to could refuse."""
    return text.encode("ascii", "backslashreplace").decode()


class Out:
    """Lines, by section; past a section's `most` only their number is said (never with --full)."""

    def __init__(self, full, write=print):
        self.full, self.write, self.most, self.left_out = full, write, 0, 0

    def section(self, title, most=40):
        self.end()
        self.most = most
        self.write("")
        self.write(ascii_only("== " + title))

    def line(self, text):
        if self.full or self.most > 0:
            self.write(ascii_only(text))
            self.most -= 1
        else:
            self.left_out += 1

    def packed(self, words, indent="    ", most=None):
        """`words` in lines of WIDTH; at most `most` lines of them (not with --full)."""
        lines, cur = [], ""
        for w in words:
            if cur and len(indent) + len(cur) + 2 + len(w) > WIDTH:
                lines.append(cur + ",")
                cur = w
            else:
                cur = cur + ", " + w if cur else w
        if cur:
            lines.append(cur)
        if most is not None and len(lines) > most and not self.full:
            lines = lines[:most]
            lines[-1] += " ... (more: --full)"
        for text in lines:
            self.line(indent + text)

    def end(self):
        if self.left_out:
            self.write(f"  ... {self.left_out} more lines (--full)")
        self.left_out = 0


# ---- the layout -----------------------------------------------------------------------------------------------
def cstr(data, at):
    end = data.find(b"\0", at)
    return bytes(data[at:end if end >= 0 else len(data)]).decode("utf-8", "replace")


def material_pictures(secs, version):
    """For each material of a layout: the pictures it uses, by name."""
    names, out = [], []
    for s in secs:
        if s[:4] == b"txl1":
            count = struct.unpack_from("<H", s, 8)[0]
            names = [cstr(s, 12 + o) for o in struct.unpack_from(f"<{count}I", s, 12)]
        elif s[:4] == b"mat1":
            count = struct.unpack_from("<H", s, 8)[0]
            for at in struct.unpack_from(f"<{count}I", s, 12):
                # (name, 28 bytes; from version 8 on: flags, then colours: their kind, how many, a byte each for
                #  where, the colours; before: two colours, flags)
                flags = struct.unpack_from("<I", s, at + (28 if version >= 8 else 36))[0]
                maps = at + 40
                if version >= 8:
                    kind, colours = s[at + 32], s[at + 33]
                    maps = at + 32 + (2 + colours + 3) // 4 * 4 + colours * (16 if kind == 1 else 4)
                used = []
                for k in range(flags & 3):
                    i = struct.unpack_from("<H", s, maps + 4 * k)[0] if maps + 4 * k + 2 <= len(s) else -1
                    used.append(names[i] if 0 <= i < len(names) else "?")
                out.append(used)
    return out


def label_of(s):
    """A text pane's label: its box's name in the file (the offset is at 0x80 of the pane). '?': not a name there."""
    if len(s) < 0x84:
        return "?"
    at = struct.unpack_from("<I", s, 0x80)[0]
    name = cstr(s, at) if 0x54 <= at < len(s) else ""
    return name if NAME.fullmatch(name) else "?" if at else "-"


def drawn(s, materials, version):
    """How a text pane is drawn: its flags, its shadow's place and colours (in bytes), its material's name and flags, and how
    large its letters are."""
    if len(s) < 0x9C:
        return "?"
    m = struct.unpack_from("<H", s, 0x58)[0]
    of = materials[m] if m < len(materials) else None
    (x, y), (wide, high) = struct.unpack_from("<2f", s, 0x84), struct.unpack_from("<2f", s, 0x70)
    return f"flags {s[0x5E]:#x}, shadow ({x:.5g}, {y:.5g}) {bytes(s[0x94:0x98]).hex()} {bytes(s[0x98:0x9C]).hex()}, material " + (
        f"{cstr(of[:28], 0)} {struct.unpack_from('<I', of, 28 if version >= 8 else 36)[0]:#x}" if of else "?") + f", letters {wide:.5g}x{high:.5g}"


def material_bodies(secs):
    for s in secs:
        if s[:4] == b"mat1":
            count = struct.unpack_from("<H", s, 8)[0]
            return [bytes(s[at:]) for at in struct.unpack_from(f"<{count}I", s, 12)]
    return []


def colours(lyt):
    """What the pictures, texts and windows of a .bflyt are coloured by, lines of [who: the corners (a text: its top and its foot), the
    material's colours (a window: its middle's, then its frame's)], panes that are alike in one; a part's pictures as part/pane."""
    head, secs = sections(lyt)
    version, bodies, told = struct.unpack_from("<I", head, 8)[0] >> 24, material_bodies(secs), {}

    def own(m):
        if m >= len(bodies):
            return "?"
        places, size = material_colours(bodies[m], version)
        many = f"{bodies[m][33]} colours " if version >= 8 else ""
        return many + " ".join(",".join(f"{v:.4g}" for v in struct.unpack_from("<4f", bodies[m], p)) if size == 16
                               else bodies[m][p:p + 4].hex() for p in places)
    for s in secs:
        found = [(pane_name(s), 0)] if s[:4] in (b"pic1", b"txt1", b"wnd1") else []
        if s[:4] == b"prt1":
            for k in range(struct.unpack_from("<I", s, 0x54)[0]):
                e = 0x60 + 0x28 * k
                at = struct.unpack_from("<I", s, e + 28)[0]
                if at and s[at:at + 4] == b"pic1":
                    found.append((f"{pane_name(s)}/{cstr(s[e:e + 24], 0)} ({bytes(s[e + 24:e + 28]).hex()})", at))   # (which of its fields count)
        for name, at in found:
            try:
                places, numbers = coloured_by(s, at)
            except (Error, struct.error, IndexError) as e:
                told.setdefault(f"not read ({e})", []).append(name)
                continue
            corners = " ".join(bytes(s[p:p + 4]).hex() for p in places)
            each = ", ".join(dict.fromkeys(own(struct.unpack_from("<H", s, p)[0]) for p in numbers))
            told.setdefault(f"corners {corners}, material {each}", []).append(name)
    return [f"coloured {' '.join(names)}: {what}" for what, names in told.items()]


def user_data(s):
    """[name=value] of a pane's own data (usd1); a value that is not a name or a number is not told, only its length."""
    out = []
    for k in range(struct.unpack_from("<H", s, 8)[0]):
        e = 12 + 12 * k
        name_at, at, count, kind = struct.unpack_from("<IIHB", s, e)
        value = f"({count})"
        if kind == 0 and NAME.fullmatch(bytes(s[e + at:e + at + count]).rstrip(b"\0").decode("latin-1")):
            value = cstr(s, e + at)
        elif kind in (1, 2) and count <= 4:
            value = " ".join(f"{v:.5g}" for v in struct.unpack_from(f"<{count}{'if'[kind - 1]}", s, e + at))
        out.append(f"{cstr(s, e + name_at)}={value}")
    return out


def part_sets(s, pictures):
    """What a part (prt1) sets inside the layout it uses: [its pane: the label of its text or its pictures]."""
    out = []
    for k in range(struct.unpack_from("<I", s, 0x54)[0]):
        e = 0x60 + 0x28 * k
        at = struct.unpack_from("<I", s, e + 28)[0]
        own, what = s[at:], "own data" if struct.unpack_from("<I", s, e + 32)[0] else "place"
        if at and own[:4] == b"txt1":
            what = "text " + label_of(own[:struct.unpack_from("<I", own, 4)[0]])
        elif at and own[:4] == b"pic1":
            m = struct.unpack_from("<H", own, 0x54 + 16)[0]
            what = "= " + (" ".join(pictures[m]) if m < len(pictures) else "?")
        elif at:
            what = cstr(own[:4], 0)
        out.append(f"{cstr(s[e:e + 24], 0)}: {what}")
    return out


def group_panes(s, version):
    """(name, [panes]) of a group (grp1)."""
    room = 34 if version >= 8 else 24
    count = struct.unpack_from("<H", s, 8 + room)[0]
    at = 8 + (room + 5) // 4 * 4
    if at + 24 * count > len(s):
        raise Error("a group that is not as this knows them")
    return cstr(s[8:8 + room], 0), [cstr(s[at + 24 * k:at + 24 * k + 24], 0) for k in range(count)]


def read_layout(lyt, more=False):
    """{'size': (w, h), 'panes': [(depth, kind, name, x, y, w, h, scale x, scale y, shown, note)]} of a .bflyt.
    more: 'told', lines of what its texts, parts and groups are set to."""
    head, secs = sections(lyt)
    version = struct.unpack_from("<I", head, 8)[0] >> 24
    pictures = material_pictures(secs, version)
    materials = material_bodies(secs) if more else []
    size, panes, depth, told = None, [], 0, []
    for s in secs:
        kind = bytes(s[:4])
        if more:
            try:
                if kind == b"txt1":
                    told.append(f"{pane_name(s)} text {label_of(s)}")
                    told.append(f"{pane_name(s)} drawn: {drawn(s, materials, version)}")
                elif kind == b"prt1":
                    told += [f"{pane_name(s)} sets {what}" for what in part_sets(s, pictures)]
                elif kind == b"usd1" and panes:
                    told.append(f"{panes[-1][2]} data " + " ".join(user_data(s)))
                elif kind == b"grp1":
                    name, inside = group_panes(s, version)
                    if inside:
                        told.append(f"group {name}: " + " ".join(inside))
            except (Error, struct.error, IndexError) as e:
                told.append(f"{kind.decode()}: not read ({e})")
        if kind == b"lyt1":
            size = struct.unpack_from("<2f", s, 12)
        elif kind == b"pas1":
            depth += 1
        elif kind == b"pae1":
            depth -= 1
        name = pane_name(s)
        if name is None:
            continue
        x, y = struct.unpack_from("<2f", s, 44)
        z, *turns = struct.unpack_from("<4f", s, 52)
        if more and (z or any(turns)):
            told.append(f"{name} turned ({', '.join(f'{v:.5g}' for v in turns)}), depth {z:.5g}")
        sx, sy, w, h = struct.unpack_from("<4f", s, 68)
        note = ""
        if kind == b"prt1":
            count = struct.unpack_from("<I", s, 0x54)[0]
            note = "-> " + cstr(s, 0x60 + 0x28 * count)
            own = [cstr(s[0x60 + 0x28 * k:0x78 + 0x28 * k], 0) for k in range(count)]
            if own:
                note += " (sets its " + " ".join(own) + ")"
        elif kind == b"pic1":
            m = struct.unpack_from("<H", s, 0x54 + 16)[0]
            if m < len(pictures) and pictures[m]:
                note = "= " + " ".join(pictures[m])
        panes.append((depth, kind.decode(), name, x, y, w, h, sx, sy, bool(s[8] & 1), note))
    return {"size": size, "panes": panes, "told": told}


def under(panes, pattern):
    """The panes whose name matches, what they lie in (so their places can be added up), and all inside them."""
    keep, path, inside = set(), [], None
    for i, p in enumerate(panes):
        del path[p[0]:]
        path += [None] * (p[0] - len(path))
        path.append(i)
        if inside is not None and p[0] <= inside:
            inside = None
        if inside is None and pattern.search(p[2]):
            inside = p[0]
            keep.update(k for k in path if k is not None)
        if inside is not None:
            keep.add(i)
    return [p for i, p in enumerate(panes) if i in keep]


def pane_line(p):
    depth, kind, name, x, y, w, h, sx, sy, shown, note = p
    scale = "" if (round(sx, 3), round(sy, 3)) == (1, 1) else f" x{sx:.3g},{sy:.3g}"
    return f"  {'  ' * depth}{name} {kind} ({x:.5g}, {y:.5g}) {w:.5g}x{h:.5g}{scale}{'' if shown else ' hidden'} {note}".rstrip()


def anim_tags(anim, c):
    """Where the tags (FLPA, FLVC, ...) of what an animation does to one thing begin; `c`: where that begins. It is a pane, a
    material or (kind 2) a pane's own data (usd1), and there each tag comes 4 bytes after its place, a number before it whose
    meaning is not known: as public layout editors read it. Read without that, a button's BlinkOn and BlinkOff gave a tag with
    no name and 70 keys' places, 70 being the F of the tag's own FL.. ."""
    late = 4 if anim[c + 29] == 2 else 0
    return [c + t + late for t in struct.unpack_from(f"<{anim[c + 28]}I", anim, c + 32)]


def read_animation(anim):
    """(frames, loops, [(name, 'pane', 'material' or 'data', [the kinds of change])]) of a .bflan."""
    if anim[:4] != b"FLAN":
        raise Error("not an animation (FLAN)")
    o, n = struct.unpack_from("<H", anim, 6)[0], struct.unpack_from("<H", anim, 0x10)[0]
    frames, loops, moved = 0, False, []
    for _ in range(n):
        size = struct.unpack_from("<I", anim, o + 4)[0]
        if size < 8:
            raise Error("a section with no length")
        if anim[o:o + 4] == b"pai1":
            frames, loops = struct.unpack_from("<HB", anim, o + 8)
            count, table = struct.unpack_from("<HI", anim, o + 0x0E)
            for co in struct.unpack_from(f"<{count}I", anim, o + table):
                c = o + co
                moved.append((cstr(anim[c:c + 28], 0), {1: "material", 2: "data"}.get(anim[c + 29], "pane"),
                              [cstr(anim[t:t + 4], 0)[2:] for t in anim_tags(anim, c)]))
        o += size
    return frames, bool(loops), moved


def animation_keys(anim):
    """([(name, tag, target, [(frame, value)])], the groups it is for, its pictures) of a .bflan. A value that picks a
    picture (tag TP) is the picture's name."""
    o, n = struct.unpack_from("<H", anim, 6)[0], struct.unpack_from("<H", anim, 0x10)[0]
    keys, groups, pictures = [], [], []
    for _ in range(n):
        size = struct.unpack_from("<I", anim, o + 4)[0]
        if size < 8:
            raise Error("a section with no length")
        if anim[o:o + 4] == b"pat1" and struct.unpack_from("<H", anim, o + 10)[0]:
            # (the groups' names, 28 bytes each: one that fills them has no closing zero)
            many, at = struct.unpack_from("<H", anim, o + 10)[0], struct.unpack_from("<I", anim, o + 16)[0]
            groups = [g for g in (cstr(anim[o + at + 28 * k:min(o + size, o + at + 28 * k + 28)], 0) for k in range(many)) if g and at]
        elif anim[o:o + 4] == b"pai1":
            count, conts, table = struct.unpack_from("<HHI", anim, o + 0x0C)
            pictures = [cstr(anim, o + 0x14 + p) for p in struct.unpack_from(f"<{count}I", anim, o + 0x14)]
            for co in struct.unpack_from(f"<{conts}I", anim, o + table):
                c = o + co
                for t in anim_tags(anim, c):
                    tag = cstr(anim[t:t + 4], 0)[2:]
                    for k in struct.unpack_from(f"<{anim[t + 4]}I", anim, t + 8):
                        k += t
                        target, kind, many, at = anim[k + 1], anim[k + 2], *struct.unpack_from("<HxxI", anim, k + 4)
                        # (steps: a frame and a whole number; else a frame, a value and its slope)
                        found = [struct.unpack_from("<fH" if kind == 1 else "<ff", anim, k + at + j * (8 if kind == 1 else 12))
                                 for j in range(many)]
                        if tag == "TP":
                            found = [(f, pictures[int(v)] if 0 <= v < len(pictures) else "?") for f, v in found]
                        keys.append((cstr(anim[c:c + 28], 0), tag, target, found))
        o += size
    return keys, groups, pictures


def stem(path):
    return os.path.splitext(path.rsplit("/", 1)[-1])[0]


def tell_layout(arc, out, keys_of=KEYS_OF):
    files = {name: body for name, body, _a in sarc_read(arc)}
    layouts, bad = {}, []
    for name in sorted(files):
        if name.endswith(".bflyt"):
            try:
                layouts[stem(name)] = read_layout(files[name], out.full)
                if out.full and COLOURED.search(stem(name)):
                    layouts[stem(name)]["told"] += colours(files[name])
            except (Error, struct.error, IndexError) as e:
                bad.append(f"{name}: {e}")
    anims = {n: [] for n in layouts}
    for path in sorted(files):
        if path.endswith(".bflan"):
            # (an animation is named after its layout: the longest layout name its own begins with)
            owner = max((n for n in layouts if stem(path).startswith(n + "_")), key=len, default="")
            anims.setdefault(owner, []).append((stem(path)[len(owner) + 1:] if owner else stem(path), files[path]))
    menus = [n for n, l in layouts.items() if MENU.search(n) or any(MENU.search(p[2]) for p in l["panes"])]
    parts = {p[10][3:].split(" ")[0] for n in menus for p in layouts[n]["panes"] if p[1] == "prt1"}

    out.section(f"layout archive: {len(files)} files, {len(layouts)} layouts, {sum(map(len, anims.values()))} animations", 30)
    out.line("(* one of the menu's: told below. panes / animations)")
    out.packed([f"{'*' if n in menus else ''}{n} {len(l['panes'])}/{len(anims[n])}" for n, l in layouts.items()], "  ")
    for text in bad:
        out.line("  not read: " + text)

    out.section("panes: name, kind, (place in its parent), size, -> the layout a part uses, = the pictures shown", 100)
    # (the screen with the selector first: the small part layouts could use the room up)
    for n in sorted(layouts if out.full else menus, key=lambda n: (not any(SELECTOR.search(p[2]) for p in layouts[n]["panes"]), n)):
        size, panes = layouts[n]["size"], layouts[n]["panes"]
        some = panes if out.full else under(panes, SELECTOR) or under(panes, MENU) or panes
        out.line(f"{n}: {f'{size[0]:.5g}x{size[1]:.5g}, ' if size else ''}{len(some)} of {len(panes)} panes")
        for p in some:
            out.line(pane_line(p))
        for text in layouts[n]["told"]:
            out.line("    . " + text)

    out.section("animations: name, frames, the panes moved (PA place/size, VI shown, VC colour; m: a material's, d: a pane's own data)", 60)
    for n in sorted(anims, key=lambda n: (n not in menus, n)):
        if not out.full and n not in menus and n not in parts:
            continue
        for name, body in anims[n]:
            try:
                frames, loops, moved = read_animation(body)
            except (Error, struct.error, IndexError) as e:
                out.line(f"  {n} {name}: not read ({e})")
                continue
            out.packed([f"{n} {name} {frames}{' loop' if loops else ''}: " + (" ".join(
                f"{MOVED_IS.get(kind, '')}{who}[{'+'.join(tags)}]" for who, kind, tags in (moved if out.full else moved[:12])))
                + ("" if out.full or len(moved) <= 12 else f" +{len(moved) - 12}")], "  ")
            if not out.full or not (keys_of.match(name) or LOOKS.match(name) or any("TP" in tags for *_w, tags in moved)):
                continue
            try:
                keys, groups, _p = animation_keys(body)
            except (Error, struct.error, IndexError) as e:
                out.line(f"    . keys not read ({e})")
                continue
            if groups:
                out.packed(["groups: " + " ".join(groups)], "    . ")
            for who, tag, target, found in keys:
                if tag == "TP":
                    out.line(f"    . {who} shows " + " ".join(dict.fromkeys(str(v) for _f, v in found)))
                elif keys_of.match(name) or LOOKS.match(name) and (keys_of is SCENE_KEYS or who.startswith("txt") or COLOURED.search(n)):
                    out.line(f"    . {who} {tag}{target} " + " ".join(f"{f:.5g}:{v:.5g}" for f, v in found))

    if out.full and "info/layout.info" in files:   # (names alone: which layouts and animations the game is told of; | an empty one)
        names = files["info/layout.info"].split(b"\0")
        out.section(f"info/layout.info: {len(names)} names, in their order")
        out.packed([n.decode("latin-1") if NAME.fullmatch(n.decode("latin-1")) else f"({len(n)} bytes)" if n else "|" for n in names], "  ")

    if TEXTURES in files:
        found = textures(files[TEXTURES])
        out.section(f"pictures: {len(found)}, name width x height format", 40)
        out.packed([f"{n} {w}x{h} {fmt:#x}" for n, (fmt, w, h, *_r) in sorted(found.items())], "  ")


# ---- the scripts (Lua 5.3's compiled form) -------------------------------------------------------------------------


class Lit(Str):
    """true, false or nil."""
    __repr__ = str.__str__


class New(str):
    """A table made at instruction `pc` of the function: told as {}, known apart from others."""
    def __new__(cls, pc):
        self = super().__new__(cls, "{}")
        self.pc = pc
        return self

    def __eq__(self, other):
        return isinstance(other, New) and self.pc == other.pc

    __hash__ = str.__hash__


def value_name(v):
    if v is None:
        return "?"
    if isinstance(v, New):
        return f"t{v.pc}"
    if isinstance(v, bool):
        return str(v).lower()
    return "function" if isinstance(v, tuple) else repr(v) if isinstance(v, (Str, int, float)) else v


def index_name(table, key):
    if isinstance(key, Str) and re.fullmatch(r"[A-Za-z_]\w*", key):
        name = str(key) if table == "_ENV" else f"{table}.{key}"
    else:
        name = f"{table}[{key!r}]" if isinstance(key, (Str, int, float)) else f"{table}[{key or '?'}]"
    return name if len(name) <= 100 else "?"


def follow(f, upvalues):
    """What function `f` does with names, its registers followed along every way through it (a register that differs
    by the way taken is no longer known). `upvalues`: the names of its upvalues. Sets f.calls, f.sets (globals),
    f.returns, f.full_calls (with their arguments), f.tables (what is put into which), and for each function in it (CLOSURE) its name and its upvalues' names."""
    code, last = f.code, len(f.code)
    def constant(i):
        return f.constants[i] if i < len(f.constants) else None
    def rk(regs, x):
        return constant(x & 0xFF) if x & 0x100 else regs.get(x)
    def shown(v):
        return v if isinstance(v, str) else "?"
    begin = {k: f"arg{k + 1}" for k in range(f.params)}
    states, todo = {0: begin}, [0]
    calls, sets, returns, inner = {}, {}, {}, {}
    full_calls, puts = {}, {}
    while todo:
        pc = todo.pop()
        regs = dict(states[pc])
        ins = code[pc]
        op, a, c, b = ins & 63, ins >> 6 & 255, ins >> 14 & 511, ins >> 23
        bx = ins >> 14
        nexts = [pc + 1]
        value, clear = None, None   # (what register a gets, else which registers are no longer known)
        if op == MOVE:
            value = regs.get(b)
        elif op == LOADK:
            value = constant(bx)
        elif op == LOADKX:
            value = constant(code[pc + 1] >> 6) if pc + 1 < last else None
            nexts = [pc + 2]
        elif op == LOADBOOL:
            value = Lit("true" if b else "false")
            nexts = [pc + 2 if c else pc + 1]
        elif op == SETUPVAL:
            clear = ()
        elif op == LOADNIL:
            for r in range(a, a + b + 1):
                regs[r] = Lit("nil")
            clear = ()
        elif op == GETUPVAL:
            value = upvalues[b] if b < len(upvalues) else None
        elif op == GETTABUP:
            value = index_name(upvalues[b] if b < len(upvalues) else "?", rk(regs, c))
        elif op == GETTABLE:
            value = index_name(shown(regs.get(b)), rk(regs, c))
        elif op == SELF:
            obj, key = regs.get(b), rk(regs, c)
            value = f"{shown(obj)}:{key if isinstance(key, Str) else '?'}"
            regs.pop(a + 1, None)
            if obj is not None:
                regs[a + 1] = obj
        elif op in (SETTABUP, SETTABLE):
            table = (upvalues[a] if a < len(upvalues) else None) if op == SETTABUP else regs.get(a)
            name = index_name(shown(table), rk(regs, b))
            if table == "_ENV":
                sets[pc] = name
            what = rk(regs, c)
            puts[pc] = (table, [(value_name(rk(regs, b)), value_name(what))], name)
            if isinstance(what, tuple):   # (a function put somewhere is named after the place)
                inner[what[0]]["name"] = name
            clear = ()
        elif op == NEWTABLE:
            value = New(pc)
        elif op == CLOSURE:
            if bx < len(f.functions):
                held = [(regs.get(i) if on_stack else upvalues[i] if i < len(upvalues) else None)
                        for on_stack, i in f.functions[bx].upvalues]
                held = [v if isinstance(v, str) and not isinstance(v, Str) else None for v in held]
                inner.setdefault(bx, {"name": None})["upvalues"] = held
                value = (bx,)
        elif op in (CALL, TAILCALL):
            what = regs.get(a)
            name = what if isinstance(what, str) and not isinstance(what, Str) else "?"
            calls[pc] = name
            given = [value_name(regs.get(r)) for r in range(a + 1, a + b)] if b else [
                value_name(regs[r]) if r in regs else "?" for r in range(a + 1, max((r for r in regs if r > a), default=a) + 1)] + ["..."]
            if ":" in name and given:   # (a method's first argument is what it is called on)
                del given[0]
            full_calls[pc] = f"{name}({', '.join(given)})"
            if op == CALL and c != 1:   # (some results are used)
                value = f"{name}()"
                if name == "require" and isinstance(regs.get(a + 1), Str):
                    value = f"require({regs[a + 1]!r})"
            for r in [r for r in regs if r >= a]:
                del regs[r]
            if value is None:
                clear = ()
        elif op == RETURN:
            if b > 1:
                returns[pc] = shown(regs.get(a))
            nexts, clear = [], ()
        elif op == JMP:
            nexts, clear = [pc + 1 + bx - 131071], ()
        elif op in (EQ, LT, LE, TEST, TESTSET):
            nexts, clear = [pc + 1, pc + 2], (a,) if op == TESTSET else ()
        elif op in (FORLOOP, TFORLOOP, FORPREP):
            nexts = [pc + 1 + bx - 131071] + ([] if op == FORPREP else [pc + 1])
            clear = range(a, a + 4)
        elif op == TFORCALL:
            clear = [r for r in regs if r >= a + 3]
        elif op == SETLIST:
            first = (c - 1) * 50 + 1 if c else 0
            puts[pc] = (regs.get(a), [(str(first + i) if c else "?", value_name(regs.get(a + 1 + i))) for i in range(b)]
                        if b else [("...", "...")], "?")
            clear = [r for r in regs if r > a]
            if c == 0:   # (the next word is a number, not an instruction)
                nexts = [pc + 2]
        elif op == VARARG:
            clear = [r for r in regs if r >= a]
        for r in (a,) if clear is None else clear:
            regs.pop(r, None)
        if value is not None:
            regs[a] = value
        for n in nexts:
            if not 0 <= n < last:
                continue
            old = states.get(n)
            new = regs if old is None else {r: v for r, v in old.items() if r in regs and regs[r] == v and type(regs[r]) is type(v)}
            if old is None or len(new) != len(old):
                states[n] = dict(new)
                todo.append(n)
    def once(found):
        names = {}
        for pc in sorted(found):
            v = found[pc]
            v = "?" if isinstance(v, tuple) else repr(v) if isinstance(v, Str) else str(v)
            names[v] = names.get(v, 0) + 1
        return names
    f.calls, f.sets, f.returns = once(calls), once(sets), once(returns)
    f.full_calls = [full_calls[pc] for pc in sorted(full_calls)]
    # (a table made here with all that is put into it, then what goes into tables from elsewhere)
    made, f.tables = {}, []
    for pc in sorted(puts):
        table, entries, name = puts[pc]
        if isinstance(table, New):
            made.setdefault(table.pc, []).extend(f"{k}: {v}" for k, v in entries)
        else:
            f.tables.append(f"{name} = {entries[0][1]}")
    f.tables = [f"t{pc} {{{', '.join(held)}}}" for pc, held in sorted(made.items())] + f.tables
    return inner


def functions(main):
    """[(number, the number of the function it is in or None, name, function)], each followed (follow); numbered as
    `luac -l` lists them: a function, then those in it."""
    out = []

    def walk(f, parent, name, upvalues):
        me = len(out)
        out.append((me, parent, name, f))
        upvalues = [n or f.upvalue_names[i] if i < len(f.upvalue_names) else n for i, n in enumerate(upvalues)]
        inner = follow(f, [n or f"up{i}" for i, n in enumerate(upvalues)])
        for k, g in enumerate(f.functions):
            known = inner.get(k, {})
            walk(g, me, known.get("name"), known.get("upvalues") or [None] * len(g.upvalues))

    # (a script's main function has one upvalue, the table of globals; `luac`'s joined scripts too)
    walk(main, None, "(main)", ["_ENV"] + [None] * (len(main.upvalues) - 1))
    return out


def times(names):
    return [n if k == 1 else f"{n} x{k}" for n, k in names.items()]


def names_alone(f):
    """The function's strings that are not plain names (a text, say) made into their length, and those of the ones in it."""
    f.constants = [Str(f"({len(c)} characters)") if isinstance(c, Str) and not NAME.fullmatch(c) else c for c in f.constants]
    for g in f.functions:
        names_alone(g)


def tell_script(name, data, out, plain=False):
    """plain: only names of its strings (--scene: the main menu's scripts were looked at and have no texts, others not)."""
    if data[:4] != b"\x1bLua":
        kind = "Lua source, not compiled" if b"\0" not in data else "not a Lua script"
        out.section(f"{name}: {len(data)} bytes, {kind}: open it in a text editor")
        return
    main = read_script(data)
    if plain:
        names_alone(main)
    found = functions(main)
    numbers = data[15:17]
    out.section(f"{name}: {len(found)} functions, {sum(len(f.code) for *_n, f in found)} instructions, "
                f"numbers of {numbers[1]} bytes (whole ones {numbers[0]})", 80)
    rest = []
    for n, parent, title, f in found:
        strings = list(dict.fromkeys(repr(c) for c in f.constants if isinstance(c, Str)))
        others = sum(isinstance(c, (int, float)) and not isinstance(c, bool) for c in f.constants)
        head = f"f{n}{'' if parent is None else f' in f{parent}'} {title or '(no name)'}({f.params}{', ...' if f.vararg else ''}) " \
               f"{len(f.code)} instructions"
        if not (out.full or n == 0 or any(TOLD.search(s) for s in strings) or TOLD.search(title or "")):
            rest.append(f"f{n} {title or '?'} {len(f.code)}")
            continue
        out.line(f"  {head}{f', {others} numbers' if others else ''}")
        for label, words, most in (("strings: ", strings, 3), ("calls: ", times(f.calls), 2),
                                   ("sets globals: ", list(f.sets), 1), ("returns: ", list(f.returns), 1)):
            if words:
                out.packed([label + words[0]] + words[1:], "      ", most)
        if out.full:
            for label, words in (("each call: ", f.full_calls), ("tables: ", f.tables)):
                if words:
                    out.packed([label + words[0]] + words[1:], "      ")
    if rest:
        out.packed(["the others (number, name, instructions): " + rest[0]] + rest[1:], "  ", 6)


# ---- the files -------------------------------------------------------------------------------------------------
def with_arc(romfs_cfg, use):
    """use(the game's data.arc), which is closed again after."""
    import arc as arcmod
    from nca import RomfsImage, romfs_entries
    image = RomfsImage(romfs_cfg)
    try:
        at = next((o for p, o, s in romfs_entries(image) if p == "data.arc"), None)
        if at is None:
            raise Error(f"{romfs_cfg}: no data.arc")
        return use(arcmod.Arc(lambda off, n: image.read(at + off, n)))
    finally:
        getattr(image, "close", lambda: None)()


def game_files(romfs_cfg, paths):
    """[(path, bytes, or None when the game's data has no such file)]"""
    return with_arc(romfs_cfg, lambda arc: [(p, arc.get(p)) for p in paths])


def scene_files(name):
    """[the paths `name` (a group, a screen or a script) may have]: those that are not there are left out by the caller."""
    out = []
    for one in GROUPS.get(name, name).split():
        out += [p.format(one) for p in SCENE_PATHS]
        folders = [d for d, names in SCRIPT_FOLDERS.items() if one in names.split()] or list(SCRIPT_FOLDERS)
        out += [f"{d}/{one}.lc" for d in folders]
    return out


def scenes_asked(romfs_cfg, names):
    """[(path, bytes)] of the screens `names`, each once; one that is nowhere: (its name, None)."""
    if "all" in names:
        names = [n for n in names if n != "all"] + list(GROUPS)
    names = [one for n in names for one in GROUPS.get(n, n).split()]

    def use(arc):
        out = {}
        for name in dict.fromkeys(names):
            found = [(p, data) for p in scene_files(name) for data in (arc.get(p),) if data is not None]
            out.update(found or [(name, None)])
        return list(out.items())
    return with_arc(romfs_cfg, use)


def tell_scenes(arc, out):
    """Which screens and scripts of the menus the game's data has, and their sizes (--scenes)."""
    from arc import LOW40, hash40

    def size(h):
        where = arc.locate(h)
        return f"{where[2]}" if where else "?"
    at, each, count = arc.tab["paths"]
    # (a path's own hash, its extension's, its folder's with the "/" after it, its name's: tools/mods.py path_parts)
    paths = [tuple(v & LOW40 for v in e) for e in struct.iter_unpack("<4Q", arc.t[at:at + each * count])]
    scripts, layouts = hash40("lc"), hash40("layout.arc")
    told = set()
    for folder, names in SCRIPT_FOLDERS.items():
        known = {hash40(f"{folder}/{n}.lc"): f"{n}.lc" for n in names.split()}
        inside = sorted({h for h, _ext, parent, _leaf in paths if parent == hash40(folder + "/")}, key=lambda h: (h not in known, known.get(h, ""), h))
        told.update(inside)
        out.section(f"{folder}: {len(inside)} files (name or hash, bytes)", 200)
        out.packed([f"{known.get(h, f'{h:#012x}')} {size(h)}" for h in inside], "  ")
        missing = [n for h, n in known.items() if h not in inside]
        if missing:
            out.packed(["not there: " + missing[0]] + missing[1:], "  ")
    rest = sorted({h for h, ext, _parent, _leaf in paths if ext == scripts} - told)
    out.section(f"compiled scripts in other folders: {len(rest)} (hash, bytes)", 200)
    out.packed([f"{h:#012x} {size(h)}" for h in rest], "  ")

    here = {h for h, _ext, _parent, leaf in paths if leaf == layouts}
    known = {hash40(p.format(n)): n + (" (patch)" if p is SCENE_PATHS[1] else "") for n in SCENES for p in SCENE_PATHS}
    out.section(f"layout archives: {len(here)}, of them named here {len(here & set(known))} (name, bytes)", 200)
    out.packed([f"{n} {size(h)}" for h, n in known.items() if h in here], "  ")
    missing = [n for n in SCENES if not any(hash40(p.format(n)) in here for p in SCENE_PATHS)]
    if missing:
        out.packed(["not there: " + missing[0]] + missing[1:], "  ")
    rest = sorted(here - set(known))
    out.section(f"the other layout archives: {len(rest)} (hash, bytes)", 200)
    out.packed([f"{h:#012x} {size(h)}" for h in rest], "  ")


def tell_found(arc, words, out):
    """Every compiled script with one of `words` in a name of its (--find). -> how many could not be read"""
    from arc import LOW40, hash40
    known = {hash40(f"{d}/{n}.lc"): f"{d}/{n}.lc" for d, names in SCRIPT_FOLDERS.items() for n in names.split()}
    known.update({hash40(p): p for p in SCRIPTS + MORE_SCRIPTS})
    at, each, count = arc.tab["paths"]
    scripts = sorted({e[0] & LOW40 for e in struct.iter_unpack("<4Q", arc.t[at:at + each * count]) if e[1] & LOW40 == hash40("lc")})
    unread = hits = 0
    for h in scripts:
        try:
            data = arc.get(known.get(h, h))
            if data is None or data[:4] != b"\x1bLua":
                raise Error("no compiled script")
            main = read_script(data)
            found = [(n, title, f, [c for c in dict.fromkeys(f.constants) if isinstance(c, Str) and NAME.fullmatch(c) and any(w in c.lower() for w in words)])
                     for n, _parent, title, f in functions(main)]
        except (Error, struct.error, ValueError, IndexError):
            unread += 1
            continue
        found = [t for t in found if t[3]]
        if not found:
            continue
        hits += 1
        names_alone(main)
        out.section(f"{known.get(h, f'{h:#012x}')}: {len(found)} functions name it", 200)
        for n, title, f, names in found:
            out.packed([f"f{n} {title or '(no name)'}: {names[0]}"] + names[1:], "  ")
            if f.calls:
                out.packed(["calls: " + times(f.calls)[0]] + times(f.calls)[1:], "      ")
    out.section(f"{', '.join(words)}: in {hits} of {len(scripts)} compiled scripts, {unread} of them not read")
    return unread


def code_address(code, start, i):
    """The address the word `i` of the code and an add up to 8 words on make (adrp and add). -> (address, the add's word) or None"""
    w = code[i]
    if w & 0x9F000000 != 0x90000000:
        return None
    by = (w >> 5 & 0x7FFFF) << 2 | w >> 29 & 3
    page = (start + 4 * i >> 12) + by - (by >> 20 << 21)
    for k in range(i + 1, min(i + 9, len(code))):   # (add xd, xn, #low, of the register the page went to)
        if code[k] & 0xFFC00000 == 0x91000000 and code[k] >> 5 & 31 == w & 31:
            return (page << 12) + (code[k] >> 10 & 0xFFF), k
    return None


NEAR = 12                                       # (instructions before and after the one that has a name: where its function may be given too)


def tell_program(path, words, out):
    """The names in the game's program with one of `words`, where its code makes the address of each (adrp and add, close together), and
    the functions named beside it: those the same few instructions make the address of, and the one that follows the name in a table."""
    from array import array
    from nso import Module
    m, names = Module(path), {}
    text = bytes(m.image[m.rodata.mem:m.data.end])
    for found in re.finditer(rb"[A-Za-z_][\w./:%-]{3,99}(?=\0)", text):
        if any(w.encode() in found[0].lower() for w in words):
            names[m.rodata.mem + found.start()] = (found[0].decode(), [], [], [])   # (name, code, functions made near it, table places)
    code = array("I", bytes(m.image[m.text.mem:m.text.mem + m.text.size // 4 * 4]))
    if sys.byteorder == "big":
        code.byteswap()
    pages = {a >> 12 for a in names}
    for i, w in enumerate(code):
        if w & 0x9F000000 != 0x90000000:
            continue
        by = (w >> 5 & 0x7FFFF) << 2 | w >> 29 & 3
        if (m.text.mem + 4 * i >> 12) + by - (by >> 20 << 21) not in pages:
            continue
        made = code_address(code, m.text.mem, i)
        if made and made[0] in names:
            names[made[0]][1].append(m.text.mem + 4 * made[1])
            for k in range(max(0, i - NEAR), min(len(code), made[1] + NEAR)):
                near = code_address(code, m.text.mem, k)
                if near and near[0] in m.text and near[0] % 4 == 0 and near[0] not in names[made[0]][2]:
                    names[made[0]][2].append(near[0])
    pointers = {off: addend for off, kind, _sym, addend in m.relocs if kind == 1027}   # (RELATIVE: a table's addresses)
    for off, addend in pointers.items():
        if addend in names:
            beside = pointers.get(off + 8)
            names[addend][3].append((off, beside if beside is not None and beside in m.text else None))
    out.section(f"the game's program: {len(names)} names with {', '.join(words)} (address, name: the code that asks for it; near: functions given "
                "in the same few instructions; table: its place in one, and the function after it)", 400)
    for at, (name, users, near, tables) in sorted(names.items()):
        first = f"{users[0]:#x}" if users else "" if tables else "nowhere by itself (part of a longer name, say)"
        out.packed([f"{at:#x} {name}: {first}".rstrip()] + [f"{u:#x}" for u in users[1:12]], "  ")
        if near:
            out.packed([f"near: {near[0]:#x}"] + [f"{a:#x}" for a in near[1:12]], "      ")
        if tables:
            told = [f"{off:#x}" + (f" -> {fn:#x}" if fn is not None else "") for off, fn in tables[:12]]
            out.packed([f"table: {told[0]}"] + told[1:], "      ")


def main(argv=None):
    ap = argparse.ArgumentParser(description=__doc__.split("\n\n")[0])
    ap.add_argument("files", nargs="*", help="layout.arc and .lc files; none: the game's own, out of its data")
    ap.add_argument("--romfs-cfg", help="the game's data (default: dump/modules/romfs.cfg, when no files are named)")
    ap.add_argument("--full", action="store_true", help="every pane, animation, picture and function")
    ap.add_argument("--scenes", action="store_true", help="which menu screens and scripts there are, with their sizes")
    ap.add_argument("--scene", action="append", default=[], metavar="NAME",
                    help=f"tell of this screen in the main menu's place: {', '.join(GROUPS)}, all, or a screen's own name; more than one can be given")
    ap.add_argument("--find", action="append", default=[], metavar="WORD", help="which scripts of the game's, and where in its program, name this; more than one can be given")
    ap.add_argument("--program", help="the game's program for --find (default: dump/exefs/main, when there is one)")
    args = ap.parse_args(argv)
    todo = []
    for path in args.files:
        with open(path, "rb") as f:
            todo.append((os.path.basename(path), f.read()))   # (no folder of the player's in the output)
    out, failed = Out(args.full), 0
    root = os.path.dirname(os.path.dirname(os.path.dirname(os.path.abspath(__file__))))
    romfs_cfg = args.romfs_cfg or os.path.join(root, "dump", "modules", "romfs.cfg")
    others = len(todo)   # (from here on in `todo`: other screens)
    if args.find:
        words = [w.lower() for w in args.find]
        with_arc(romfs_cfg, lambda arc: tell_found(arc, words, out))
        program = args.program or os.path.join(root, "dump", "exefs", "main")
        if args.program or os.path.isfile(program):
            tell_program(program, words, out)
        else:
            out.section("the game's program: no dump/exefs/main here (--program <file>)")
    if args.scenes or args.scene:
        if args.scenes:
            with_arc(romfs_cfg, lambda arc: tell_scenes(arc, out))
        if args.scene:
            todo += scenes_asked(romfs_cfg, args.scene)
    elif not args.find and (args.romfs_cfg or not args.files):
        todo += game_files(romfs_cfg, (LAYOUT,) + SCRIPTS + (MORE_SCRIPTS if args.full else ()))
        others = len(todo)
    for i, (name, data) in enumerate(todo):
        try:
            if data is None:
                raise Error("the game's data has no such file")
            if data[:4] == b"SARC":
                if i >= others:   # (the archive's own title has no name in it)
                    out.section(f"screen {name}: {len(data)} bytes")
                tell_layout(data, out, SCENE_KEYS if i >= others else KEYS_OF)
            else:
                tell_script(name, data, out, i >= others)
        except (Error, struct.error, ValueError, IndexError) as e:
            out.section(f"{name}: not read: {e}")
            failed = 1
    out.end()
    return failed


if __name__ == "__main__":
    try:
        sys.exit(main())
    except (Error, OSError) as e:
        sys.exit(f"main_menu_probe: {e}")
