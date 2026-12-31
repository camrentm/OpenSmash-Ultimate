#!/usr/bin/env python3
"""OpenSmash's own row in the game's main menu, behind its button there: our few lines joined to the menu's scripts, and
the row itself in the menu's layout.

Usage:
  menu_level.py join <main_menu_layer_top.lc | main_menu_layer_other.lc> <out.lc> [--control | --row]
  menu_level.py join <main_menu_layer_online_melee.lc> <out.lc> [--event]
  menu_level.py row <layout.arc> <out.arc> [--no-pictures]           what tools/mods.py does under SSBU_MENU_LEVEL
  menu_level.py online <layout.arc> <out.arc> [--event]
  menu_level.py join <main_menu_layer_replay.lc> <out.lc>
  menu_level.py vault <the replay window's layout.arc> <out.arc>
  menu_level.py options <the Options screen's layout.arc> <out.arc> [--plate]
  menu_level.py bar <the side bar's layout.arc> <out.arc>
  menu_level.py join <option_melee_top.lc> <out.lc> [--start 0|1|2]
  menu_level.py fps <the Options > Smash screen's layout.arc> <out.arc>
  menu_level.py join <main_menu_information.lc> <out.lc> [--line <text>]...
  menu_level.py join <option_sound_top.lc | option_language.lc> <out.lc> [--missing 0,8,9,10]
  menu_level.py sound <the Options > Sound screen's layout.arc> <out.arc>
  menu_level.py language <the Options > Language screen's layout.arc> <out.arc> [--missing 0,8,9,10]

An experiment, only with SSBU_SHOP_MENU=1. SSBU_MENU_LEVEL is
  control   the menu's top script joined to ours, which changes nothing: whether the game takes a joined script at all;
  row       A on the OpenSmash button opens the game's own Games & More row, nothing in it changed;
  text      it opens OpenSmash's row, with the game's own pictures in it (no picture is added to the layout);
  1         OpenSmash's row, with its own pictures, and a button of ours in the game's Online > Smash and one in its
            Vault > Replays, three of the game's tiles in its Options, the letter and the rooms in its side bar and its running text (below);
  plate     as 1, but with a shortcut, X, in Options, whose six tiles stay the game's;
  alone     the row as with 1, without those.

The scripts. The menu's top row is a compiled Lua 5.3 script that returns a table; its function `initialize` lists the
row's buttons in self.button_table: five of them open a level of the menu (`state`), the shop's calls a function
(`func_decide`). This makes a script that does the same and then gives the shop's button, OpenSmash's here, the state of
Games & More. As Lua it would be:

    local layer = (function(...) <the player's script, as it is> end)(...)
    local initialize = layer.initialize
    layer.initialize = function(self, ...)
      local result = initialize(self, ...)
      local buttons = self.button_table
      local other = buttons[button.OTHER]
      if other and other.state then buttons[button.ESHOP] = {parts = "set_parts_btn_eshop", state = other.state} end
      return result
    end
    local update_state_main = layer.update_state_main                    -- (text and 1 only)
    layer.update_state_main = function(self, ...)
      local result = update_state_main(self, ...)
      button.osmash = self.selector_id == button.ESHOP                   -- (who opens the level, if one is opened now)
      return result
    end
    return layer

The state is taken from the Games & More entry as the game runs, so no number of the game's is written here.
main_menu_layer_other.lc, the Games & More level, says all it is by fields of `self`: the names of its panes and
animations, and tables by button. Ours keeps those and makes a second set (our_row), and puts one or the other in
place each time the level is about to open:

    layer.update_state_in = function(self, ...)
      local set = button.osmash and self.osmash_ours or self.osmash_theirs
      self.in_anim = set.in_anim  self.out_anim = set.out_anim  ...      -- (SWAPPED)
      return update_state_in(self, ...)
    end

So the shared code of the menu (main_menu_common.lc) opens, moves in and closes our row as any other, and the game's own
row is what it was, but for its fields being set to the values they have. A button of ours calls a function that asks for
the shop, as the game's own one did: the runtime takes A before it comes to that (runtime/hle_door.h), and where it does
not, the pages open by that call.

The layout (add_row). OpenSmash's row is not the game's with other texts: it is copies of its parts under other names
(osmash_...), beside the untouched originals, with our labels, icons and pictures. It has five tiles (ENTRIES): the large one of the
game's row over four of its smaller ones, which are larger and lie two in a line (five_places). Mob Smash's, amiibo's, the VR and the
challenger's buttons and the captions are left out of the copy, so the cursor has nowhere else to go. Everything is made from the player's own
layout (a mod's too), and one that is not put together as this knows it is refused, and why is said: the button then opens
the pages as without this.

Opening a level of the menu is a zoom: the animation moves the whole menu (menu_anim) until the small row that lies in the
button's tile fills the screen. Ours lies in our button's own tile, so the zoom goes there (own_place); where the tile's place
can't be worked out it lies beside Games & More's and opens without a zoom.

What is behind a row is its tile's background, a layout as large as the screen: Online's, for the shop's tile too. Ours is a
copy of it in a colour of our own (own_colour), and so are the tile's icon, its glow, its cursor, its name in the bubble and its thin
frame, a picture that is orange in itself: ours is that picture in our hue. So the tile, the zoom and the row are one colour, and
Online keeps its orange. Where that can't be made the shop's orange stays, and why is said.

Online > Smash has our button "Private room" in the place of the game's Background Matchmaking; it opens the launcher's Online page
(ONLINE_ENTRY). It is a copy of that button's own layout (add_online), so it has its look and what it does when it is picked. The game has that
button lower than the two at its left and its letters much smaller: ours is as high as they are and has their letters (as_beside).
The game's pane stays, not seen. In the script (join_online) ours takes the game's entry itself, its number too:

    layer.initialize = function(self, ...)
      local result = initialize(self, ...)
      local screen = self.layout_view:get_parts(self.selector_parts)
      if screen and screen:get_parts("set_parts_btn_osmash") then
        local id = button.ONLINE_MELEE_PARALLEL
        self.button_table[id] = {parts = "set_parts_btn_osmash", func_decide = ...}   -- (as the row's)
        ...                                                              -- (footer_table, preview_table)
        self.howto_table[id] = nil                                       -- (the game's page there is on background matchmaking)
      end
      return result
    end

So the selector is never told of the game's button, which can then be neither picked nor decided, and the sequence that starts its
search is in no table any more. Hiding it by calls, as the script does with its event button, would leave both: that needs an animation
`hide`, which only the event's layout is known to have. The order of the buttons, the one the screen opens on and the event's button
are the game's.

Where that can't be made, our button lies in the place of the screen's fourth, for the game's official events, which its script hides
while none is on; ours shows only then. It is a copy of the event's button, in the brown of the screen's other buttons and not the
event's red, and one more entry in the tables:

    layer.initialize = function(self, ...)
      local result = initialize(self, ...)
      local screen = self.layout_view:get_parts(self.selector_parts)
      if screen and screen:get_parts("set_parts_btn_osmash") then
        button:add_id("ONLINE_MELEE", "OSMASH", 5)
        self.button_table[button.ONLINE_MELEE_OSMASH] = {parts = "set_parts_btn_osmash", func_decide = ...}   -- (as the row's)
        ...                                                              -- (footer_table, preview_table)
      end
      return result
    end
    layer.setup_selector = function(self, ...)                           -- (the event's button is shown and hidden there)
      local result = setup_selector(self, ...)
      local ours = self.button_table[button.ONLINE_MELEE_OSMASH]
      if ours then
        local free = not prg_func.is_enable_online_convention()
        common.play_animation(self.layout_view:get_parts(self.selector_parts):get_parts(ours.parts), free and "show" or "hide")
        self.selector:get_button(button.ONLINE_MELEE_OSMASH):set_selectable(free)     -- (and set_decidable)
      end
      return result
    end

Vault > Replays is a small window of three entries, a layout archive of its own (VAULT_LAYOUT), with a script of the same kind as the
rows'. Ours is a fourth entry, "OpenSmash replays", under the game's Replay Data (add_vault, join_vault): one more part that uses a
copy of the window's button, and a preview picture beside the game's three, whose first block is the sign, as in Online > Smash. The
window has no place left: an animation without movement (lay_01) says where the three lie. Ours (lay_os) is made of its numbers:
all four in the height the three have now, from the upper edge of the first one's cursor to the lower edge of the last one's, so
smaller and closer (vault_places): 0.81 of the size, reckoned with one player's files. The game's three keep their panes; only the
script asks for our animation in the place of theirs, and where our button is not in the layout it asks for theirs:

    layer.setup_selector = function(self, ...)
      local ours = self.button_table[button.COLLECTION_REPLAY_OSMASH]
      if ours then common.play_animation(self.layout_view, "lay_os") else return setup_selector(self, ...) end
    end

So a setup_selector that does anything else than play lay_01 is refused (join_vault).

Each of these, and what is in Options (below), is made by itself: what stops one does not stop the row or another, nor the
other way round (tools/mods.py menu_button).

What does nothing here is left out of two places of the menu (less_online, less_other; SSBU_MENU_KEEP=1 keeps it): Spectate, Shared Content and
Tourney in Online, VR in Games & More. A button's pane is hidden in the player's own layout, where no animation touches it, and after the
level's own setup_selector it can be neither picked nor taken (join_less), by the calls the game has for its challenger's button. It stays
in the script's tables. The script goes round what is joined already, so neither needs the row. The replay window keeps all it has.

Two screens of Options lose something under the same switch, each by itself, its layout and its script both or neither.
Sound (less_sound, join_sound) has three tabs, for the television, the handheld and headphones. The console is always docked here, so the
handheld's is grey, and the screen opens on the television's. The three and the signs L and R beside them are hidden in the layout. The script
changes the tab in one place, where it asks its keys for L and R by is_pressed, which it uses for nothing else. It gets its keys from the global
LayoutRootList, a name that is changed for one of ours as long. Ours gives it the game's own keys with one answer changed: is_pressed is
always no. So the script goes the way it goes in each frame without a key, and its own part for the tabs stays as it is.
Its Reset asks "Return TV Mode sound options to default?". Without tabs the message has no mode in it (reset_labels, in tools/mods.py).
Language (less_language, join_language) has eleven buttons in the order of the save's numbers (runtime/language.h). Japanese, the two Chinese and
Korean have no letters in the open fonts that stand in for the console's (third_party/fonts_open), so without a firmware's fonts
their texts can't be read. In a picture of the screen these four are blank (that the fonts are why is a guess: a letter that is missing
should be drawn as a stand-in, and none is seen). Those whose font is not there (tools/mods.py unreadable_languages) are left out, and the others close up. The
script shows each button itself, so hiding them in the layout alone would not last. Ours stands in the place of its selector, as in Options >
Smash, and once all buttons are set up, before the first is picked:

    clear_selection         none of ours to leave out is current_language, or all stays as it is;
                            real:get_button(id):set_selectable(false), :set_decidable(false), view:get_parts(pane):set_visible(false);
                            view:play_animation("os", 1.0)               -- (where the others lie)

Options (option_top) keeps the game's six tiles where they are, with the game's names and icons. Three of them open a page of ours
(add_option_tiles): Controls, Online, and Brightness, which is named Display. Each uses a copy of the button's layout under a name of ours, with one
picture more, clear but for its sign, which the button's two looks (BlinkOn, BlinkOff) show and hide. A picked button of the screen shows no other
picture the others do not. While the sign is drawn the runtime takes A and opens the page (runtime/hle_door.h). The tile itself stays the game's in all
else: the same pane, the same place in the selector's group, the same number in the screen's script, which is not touched.
That is also the way to the game's own screen behind such a tile. A row of our page asks for it, the page goes, and the runtime presses A for the
player while the tile is still the picked one (door_give). To the game that is a press like any other, so its sound, its movement and the
way back with B are its own, and nothing has to know what the script gives the program for a tile.
No sign, no page: a layout this does not know, or a start without the launcher behind the game, leaves A on all six to the game. What is drawn is known two or three
frames late, so the runtime holds back an A that comes with a step of the cursor until it knows whose tile is picked (door_wait). It has to know that the
tiles are up, also while one of the game's is picked: for that the screen has one more clear picture, the sign 29, among the buttons and in no
group, as the plate below is. What remains: where the cursor takes longer after the arrow than door_wait waits (0.11 s), A opens the tile it came from.
Display's name is a message of ours, as the game's may be used in other places too. The help lines of the three are given by the script, by the
game's labels, so there it is the game's messages that say something else (OPTION_TEXTS). No other script that was read asks for them.
All of this goes into the files before a start. A start by hand with those files and without the launcher still has our words, though A opens the
game's screens then.

Where that can't be made (a layout this does not know), or under `plate`, the screen gets a shortcut instead: a
small plate over the right column of its buttons, with the X button's picture and "OpenSmash settings" (add_options).
The plate is a copy of the layout of the game's small help sign ("Y Help") that the screen's archive has, wider, and slides in and out with
the buttons. The X on it is a picture of ours with the sign 20: while it is drawn the runtime takes X, not A, and opens the page of our
Settings entry, whose list has Controls too, so one shortcut does for both. The screen's script asks for picking, A, B and its help button
alone, and its sub-screens are scenes with layouts of their own, so the plate goes with this one. The game's own Sound screen has an X
sign in the same corner, which is where this one's place is from. The X is drawn, not a letter of the game's font: which of its letters
is that button is not known, only the names of the texts that have one.

The side bar (pallet_menu) is no script's: the menu's scripts only ask the game's program to open it. So the program goes on picking and
deciding its six buttons, and none is taken out: the cursor would still stop where it was. The one with the letter, the game's inbox, gets a
copy of the bar's button (add_bar) with our name and a clear picture that is seen while the button is picked, the sign 22. Whether the
bar forgets what was picked as it closes is not known, so a second clear picture is seen while the bar is open, the sign 23: the runtime takes A
for the letter only while both are drawn, and opens the page of our News entry. While the second is drawn A is not taken for anything else of
ours either: the picture of a button of our row may still be there beside the open bar. The two pictures come one frame after the
animation that shows them has begun, so played backwards it ends without them.
The button of Local Wireless says Rooms and has a picture of ours (add_rooms): on a PC it lists the rooms of the lobby, and no console is near.
Nothing else of it changes. It has no sign, so A is the game's there and opens the screens it always did. The title over those says Rooms too:
of the game's titles (TITLES) the ones that have the bar's own words for Local Wireless get ours (rooms_titles). They are found by their words in the
player's own texts, as the program gives the first screen its title and no script tells its label. The rest of their texts stays.

The running text over the main menu goes through a list of labels that the script main_menu_information.lc keeps in self.data: what the
program gives it, or three texts of the game's own, one of which says to connect for the latest news. Ours (join_line) puts another list there
once it is made: the game's blank text and the names of our newest posts, as messages of our own; without a post the blank one alone.
The blank one alone too where the runtime shows its NEWS tab, which lies on that line (tools/mods.py news_tab_comes).

A setting of ours as a row of the game's (SSBU_MENU_ROWS=1, a trial, off by default, beside the places of SSBU_MENU_LEVEL=1): "Show FPS" with
Off, FPS and Details, the sixth row of Options > Smash (option_melee_top), a copy of its Radar row (add_fps_row, join_fps_row). A row with
choices is two parts there, the bar and a small screen of up to three buttons with a selector of its own. Ours are copies of both, so the look, the
cursor and the sounds are the game's. The six have the game's size and lie closer, by an animation of ours ("os"): the picked one's frame, which the
game does not make smaller with a row, still ends where the next bar begins. The screen's script is not a layer with tables, but has one function, main(), for all the time the screen
is open, and its selectors are locals of its own. So two names in it are changed for ones as long: of the class its selectors are made of
(LayoutButtonSelector) and of what writes the help line (ComFrameActor). Ours are found under them, hand every call on to the game's own, and nothing else in
the game sees them. What ours do before the game's part goes through pcall, so an error there leaves the game's. As Lua, for the first selector it makes:

    setup_button            before the last one, the foot's: real:setup_button(71, "set_parts_btn_osm"), and it may not be decided
    set_focus               first, once: the row's three choices, made as the script makes Radar's (fps_choices)
    is_cancelled            which the script asks first in each frame: left and right on our row (fps_step)

The game's program takes the three settings of its own by name as the script ends. It is never told of ours. What the player sets is seen by the
runtime instead: each of the three buttons is a copy of its own, with a clear picture that is there only while the button has its yellow look, the
signs 25, 26 and 27. One button always has that look, so one of the three is drawn whenever the screen is. When it changes the runtime sets the
overlay and writes display.ini (runtime/hle_door.h door_row).
The other way round there is no call for a script to ask the runtime. The row starts at the value of the last start, which is in the joined script as a
number, and is then put right by the runtime: for the first FPS_ASKS frames the script shows one more clear picture, the sign 28, and takes left and
right for our row wherever the cursor is. While that is drawn and the row says something else than what is true, the runtime presses left or right on
the pad. Those presses can reach nothing else: until FPS_QUIET frames the script's own look at the keys (virtual_input) says that none is pressed, so no
row of the game's moves by them, nor by the player's own left and right in that second. Up, down, A and B are the player's all the time.

The player's PC has no Lua compiler, so our functions are put together here, instruction by instruction, and the
player's script goes in between byte for byte: a function in our main function, the way luac's joined scripts hold theirs.
One byte of it changes (in Options > Smash two names too, above). A main function finds the globals in the loader's hand (its one upvalue is marked "of the caller's
registers"); inside ours it takes them from ours ("of the caller's upvalues"). The header is the player's own, so the sizes
of its numbers are too; a script of another form is refused.

Nothing of the game is in this file, only the names our functions have to use. How the scripts and the layout are put
together was read from one player's files (tools/dev/main_menu_probe.py --full).

Formats: Lua 5.3's, from its published source (ldump.c, lundump.c, lopcodes.h), checked against luac5.3 and lua5.3; the
layout's (FLYT, FLAN) as tools/css_layout.py and the probe read them."""
import argparse
import cmath
import math
import os
import re
import struct
import sys

sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
import menu_button as mb  # noqa: E402
from css_layout import PANES, Error, pane_name, sarc_read, sarc_write, sections  # noqa: E402

SCRIPT = "ui/script/menu/main/main_menu_layer_top.lc"
OTHER_SCRIPT = "ui/script/menu/main/main_menu_layer_other.lc"
ONLINE_SCRIPT = "ui/script/menu/main/main_menu_layer_online_melee.lc"
VAULT_SCRIPT = "ui/script/menu/main/main_menu_layer_replay.lc"
VAULT_LAYOUT = "ui/layout/menu/colle_popup/colle_popup/layout.arc"
LEVELS = ("control", "row", "text", "alone", "plate", "1")   # (SSBU_MENU_LEVEL: runtime/hle_door.h knows the same)
ROWS = LEVELS[2:]                               # (those with a row of our own)
VERSION = 21                                    # (tools/mods.py makes the files again when this changes)
NAMES = ("initialize", "button_table", "button", "OTHER", "ESHOP", "parts", "state", "set_parts_btn_eshop")

# OpenSmash's five tiles in the row, in their order: the button's name in the game's script (which slot it is), its pane there, the layout that
# pane uses, the game's preview for that slot (put_signs' names), our label, text and help line, and the entry: which of the launcher's pages A
# opens (runtime/gpu_pages.h PAGES_AT_ENTRY). A tile's sign says its place in this order, mb.ROW_SIGN + 1 to 5, and the runtime has the same
# order (runtime/hle_door.h row_entries). The first lies in the slot the game's own row opens on, so the cursor begins there.
ENTRIES = (
    ("OTHER_STANDARD", "set_parts_btn_00", "other_top_btn3_00", "standard", "mods", "Mods", "Turn mods on and off, or find new ones.", 2),
    ("OTHER_TRAINING", "set_parts_btn_01", "other_top_btn3_01", "training", "way", "Way to\nplay", "Choose Vanilla, Modded or HDR.", 6),
    ("OTHER_HOMERUN", "set_parts_btn_08", "p5_other_top_btn3_07", "homerun", "profile", "Profile", "See your profile and sign in.", 11),
    ("OTHER_CHARAMAKE", "set_parts_btn_03", "other_top_btn3_03", "make_miifighter", "manage", "Manage\nInstall", "Update or repair OpenSmash.", 12),
    ("OTHER_STAGEMAKE", "set_parts_btn_06", "other_top_btn3_05", "edit_stage", "news", "News", "See what is new in OpenSmash.", 7),
)
# (Mob Smash, amiibo, the challenger's button, VR)
NOT_OURS = ("set_parts_btn_02", "set_parts_btn_04", "set_parts_btn_05", "set_parts_btn_07")
# Where the four smaller tiles lie and how large they are, as (x, y, scale) in the row's points (1920 x 1080, from the middle): in the game's row, and
# in ours, which has two in each line where the game has three. The large one stays. They end above the help line, which begins at -379, and are
# laid out so that each lies within 30 degrees of straight on from its neighbours: the cursor goes to nothing else (less_online). Only Profile and
# Mods do not see each other that way: from one to the other it goes over Way to play.
PLACES = {"set_parts_btn_01": ((-304, 6, 1), (-181, -20, 1.22)), "set_parts_btn_08": ((453, 6, 1), (354, -20, 1.22)),
          "set_parts_btn_03": ((-332, -196, 1), (-121, -256, 1.16)), "set_parts_btn_06": ((386, -197, 1), (299, -256, 1.16))}
TITLE = "mnu_osm_title"
TEXTS = ((TITLE, "OpenSmash"),) + tuple(t for e in ENTRIES for t in ((f"mnu_osm_{e[4]}", e[5]), (f"mnu_osm_help_{e[4]}", e[6])))
SWAPPED = ("in_anim", "out_anim", "header", "selector_parts", "button_table", "footer_table", "preview_table", "howto_table",
           "setup_selector")
OTHER_NAMES = ("initialize", "update_state_in", "button", "layout_view", "get_parts", "parts", "label", "tag", "common") \
    + SWAPPED + tuple(e[0] for e in ENTRIES)

# Our button in Online > Smash. Its name is that of the page behind it (OpenSmash.Avalonia/Visuals/PlayRoom.cs), its help line the
# Online page's own. The sign is the runtime's too (runtime/hle_door.h door_places), which knows the entry by it. ONLINE_PLACES: whose place
# it takes, the first that can be made (Background Matchmaking's, or the event button's).
ONLINE_SIGN, ONLINE_ENTRY = 18, 5
ONLINE_NAME, ONLINE_HELP = "mnu_osm_private_room", "mnu_osm_help_online"
ONLINE_TEXTS = ((ONLINE_NAME, "Private\nroom"), (ONLINE_HELP, "Host or join a private room."))
ONLINE_PANE, ONLINE_TAG, ONLINE_BUTTON_ID = "set_parts_btn_osmash", "select_osmash", "ONLINE_MELEE_OSMASH"
ONLINE_PLACES = ("background", "event")
BACKGROUND_PANE, BACKGROUND_ID = "set_parts_btn_02", "ONLINE_MELEE_PARALLEL"
ONLINE_ID = 5                                   # (the button's number in the event's place: the game's own are 1 to 4)
ONLINE_TABLES = ("initialize", "button", "button_table", "footer_table", "preview_table", "label", "tag", "parts", "layout_view", "get_parts",
                 "selector_parts")
ONLINE_NAMES = {"background": ONLINE_TABLES + (BACKGROUND_ID, BACKGROUND_PANE, "howto_table"),
                "event": ONLINE_TABLES + ("setup_selector", "add_id", "ONLINE_MELEE", "ONLINE_MELEE_CONVENTION", "selector", "get_button",
                                          "set_selectable", "set_decidable", "prg_func", "is_enable_online_convention", "common",
                                          "play_animation", "show", "hide")}

# Our button in Vault > Replays: "Replays" alone would be one more of the game's own there (Replay Data, Videos, Edit Video), so it says
# whose they are. The label's name goes into the place of mnu_replay_movie_edit, no longer.
VAULT_SIGN, VAULT_ENTRY = 17, 1
VAULT_NAME, VAULT_HELP = "mnu_osm_vault_replays", "mnu_osm_help_replays"
VAULT_TEXTS = ((VAULT_NAME, "OpenSmash replays"), (VAULT_HELP, "Watch your matches again."))
VAULT_PANE, VAULT_TAG, VAULT_BUTTON_ID, VAULT_ID = "set_parts_btn_osmash", "preview_os", "COLLECTION_REPLAY_OSMASH", 4
VAULT_LAY, VAULT_OUR_LAY = "lay_01", "lay_os"   # (the window's arrangement of three, ours of four)
VAULT_NAMES = ("initialize", "setup_selector", "button", "add_id", "COLLECTION_REPLAY", "button_table", "footer_table", "preview_table",
               "label", "tag", "parts", "layout_view", "common", "play_animation", VAULT_LAY)


# The three of the game's tiles in Options that open a page of ours: the sign (runtime/hle_door.h door_places), the entry (of the launcher's
# pages: runtime/gpu_pages.h PAGES_AT_ENTRY), the tile's pane, the layout of ours it uses, the game's name there, by which the
# tile is known, and ours in its place, no longer (None: the game's stays). The runtime finds the way to the game's own screen by the sign.
OPTIONS_LAYOUT = "ui/layout/menu/option_top/option_top/layout.arc"
OPTION_NAME, OPTION_HELP = "mnu_osm_opt_video", "mnu_opt_top_help_video"   # (the second is the game's own: its script asks for it)
OPTION_TILES = ((19, 9, "set_btn_03", "osmash_btn_opt0", "mnu_opt_top_button", None),
                (21, 8, "set_btn_04", "osmash_btn_opt1", "mnu_opt_top_video", OPTION_NAME),
                (24, 10, "set_btn_02", "osmash_btn_opt2", "mnu_opt_top_online", None))
OPTION_TEXTS = ((OPTION_NAME, "Display"), (OPTION_HELP, "Change the window, picture and frame rate."),
                ("mnu_opt_top_help_button", "Set up controllers, keys and button actions."),
                ("mnu_opt_top_help_online", "Set your name, online profile and connection."))

# The clear picture that is there as long as the six tiles are (runtime/hle_door.h DOOR_TILES): its sign and its pane in the screen.
TILES_SIGN, TILES_PANE = 29, "osmash_tiles"

# Our row in Options > Smash: the signs of its three choices, in their order (display.ini's overlay = 0, 1, 2), and the one that is there while the
# runtime may put the row right (runtime/hle_door.h DOOR_FPS, DOOR_FPS_ASKS); the bar's number for the screen's selector; the labels (the
# name's in the place of mnu_opt_melee_radar, no longer), their texts; for how many frames the row can be put right, and for how many more nobody
# hears left and right (the runtime sees a sign gone some frames late).
FPS_LAYOUT = "ui/layout/menu/option_melee_top/option_melee_top/layout.arc"
FPS_SCRIPT = "ui/script/menu/option/option_melee_top.lc"
FPS_SIGNS, FPS_ASK_SIGN, FPS_ID = (25, 26, 27), 28, 71
FPS_NAME, FPS_HELP, FPS_LABELS = "mnu_osm_row_fps", "mnu_osm_help_fps", tuple(f"mnu_osm_row_fps_{k}" for k in range(3))
FPS_TEXTS = ((FPS_NAME, "Show FPS"), (FPS_HELP, "Show the frame rate while playing."), *zip(FPS_LABELS, ("Off", "FPS", "Details")))
FPS_ASKS, FPS_QUIET = 40, 60
FPS_BAR, FPS_CHOICES, FPS_ASK = "set_parts_btn_osm", "set_parts_sub_btns_osm", "osmash_ask"   # (its panes: in the screen the first two, in its first button the last)
FPS_FOOT = "set_footer_area"                    # (the last the script gives its selector)
FPS_IDS = ("BUTTON_ID_RULE", "BUTTON_ID_HANDICAP", "BUTTON_ID_DASH_FIGHTER", "BUTTON_ID_RADAR", "BUTTON_ID_INVISIBLE", "BUTTON_ID_SAVE", "BUTTON_ID_NONE")
FPS_LAY = "os"                                  # (our arrangement; made from the screen's "in", so no longer than that)
SELECTOR_CLASS, FPS_SELECTOR = "LayoutButtonSelector", "OpenSmashRowSelector"   # (two names of the script's changed for ours, as long)
FOOTER_CLASS, FPS_FOOTER = "ComFrameActor", "OpenSmashLine"
FPS_CALLS = ("setup", "setup_button", "get_button", "set_decidable", "select_button", "set_focus", "set_enable", "get_selected_button_id", "get_decided_button_id",
             "is_cancelled", "check", "set_text_message", "get_pane", "stop_animation_at_end", "is_repeated", "terminate_repeat", "play_se_label")
FPS_NAMES = FPS_IDS + FPS_CALLS + (SELECTOR_CLASS, FOOTER_CLASS, "set_footer_message", "main", "layout_root", "get_root_view", "get_parts", "play_animation", "new",
                                   "virtual_input", "BUTTON_EX_LEFT", "BUTTON_EX_RIGHT", "UiSoundManager", "se_system_cursor", "view_01", FPS_FOOT)

# Options > Sound without its tabs, and Options > Language without the languages that have no letters here. The buttons of Language by the number
# the save has for each (runtime/language.h), which is also the number in the pane's name: seen in a picture of the screen, 1 to 7 by their names.
SOUND_LAYOUT = "ui/layout/menu/option_sound_top/option_sound_top/layout.arc"
SOUND_SCRIPT = "ui/script/menu/option/option_sound_top.lc"
SOUND_ROOT = "option_sound_top"                 # (the screen's name in the script's list of them)
ROOTS, SOUND_ROOTS = "LayoutRootList", "OpenSmashSound"   # (a name of the script's changed for ours, as long)
SOUND_TAB_CODE = ("is_selectable", "MODE_NUM", "last_selected_mode_")   # (what the function that changes the tab names)
# What its Reset asks, "Return TV Mode sound options to default?": the script gives a box's message the name of the tab, and changes that message
# while the box is open. The name of the message is seen there, that of the file it is in is not: the menu's own is looked in first, then these guesses.
SOUND_ASKS = "pop_opt_sound_change"
SOUND_ASKED = re.compile(r"return.{0,24}soundoptionstodefault\?")   # (the English text as bare_words gives it, with or without a tab's name)
ASK_FILES = tuple(f"ui/message/msg_{name}.xmsbt" for name in ("menu", "popup", "common", "option", "system"))
SOUND_NAMES = (ROOTS, SOUND_ROOT, "get_root_view", "get_virtual_input", "is_pressed", *SOUND_TAB_CODE)
LANGUAGE_LAYOUT = "ui/layout/menu/option_language/option_language/layout.arc"
LANGUAGE_SCRIPT = "ui/script/menu/option/option_language.lc"
LANGUAGE_SELECTOR, LANGUAGE_LAY = "OpenSmashLanguageSet", "os"   # (the first as long as SELECTOR_CLASS, the second no longer than "in")
LANGUAGE_CLASS_CALLS = ("setup", "setup_button", "get_button", "clear_selection", "select_button")
LANGUAGE_NAMES = (SELECTOR_CLASS, "new", "current_language", "LANGUAGE_NUM", "get_parts", "set_visible", "play_animation", *LANGUAGE_CLASS_CALLS)
LANGUAGE_PANES = tuple(f"set_btn_{k:02d}" for k in range(11))
LANGUAGE_FONTS = {0: ("Japanese", "nintendo_udsg-r_std_003"), 8: ("Simplified Chinese", "nintendo_udsg-r_org_zh-cn_003"),
                  9: ("Traditional Chinese", "nintendo_udjxh-db_zh-tw_003"), 10: ("Korean", "nintendo_udsg-r_ko_003")}   # (the console's font: runtime/hle_pl.c)

# Where Options' tiles can't be ours, our shortcut there: the runtime takes X while its sign is drawn. The label's name goes into the place of
# mnu_top_howto_play, no longer.
OPTIONS_SIGN, OPTIONS_NAME = 20, "mnu_osm_option_key"
OPTIONS_TEXTS = ((OPTIONS_NAME, "OpenSmash settings"),)

# The letter in the side bar: the sign while it is picked, the one while the bar is open, the News entry. Its name is that of the row's News, in the
# place of mnu_pallet_inbox, no longer.
BAR_LAYOUT = "ui/layout/menu/pallet_menu/pallet_menu/layout.arc"
BAR_SIGN, BAR_OPEN_SIGN, BAR_ENTRY = 22, 23, 7
UNREAD_SIGN = 30                                # (the red mark on its letter: runtime/gpu_texture.h DOOR_DOT)
BAR_NAME = "mnu_osm_news"
BAR_TEXTS = ((BAR_NAME, "News"),)
# (the name of Local Wireless there, in the place of mnu_pallet_local, no longer)
ROOMS_NAME = "mnu_osm_rooms"
ROOMS_TEXTS = ((ROOMS_NAME, "Rooms"),)
TITLES, ROOMS_THEIRS = "mnu_header_", "Local Wireless"   # (how the labels of the screens' titles begin; what a picture of the room screen has there in English)

# The running text: how many posts, and how long a name may be there (the game's own text to be shown there without news has about as many
# letters; whether the pane has room for more is not known).
LINE_SCRIPT = "ui/script/menu/main/main_menu_information.lc"
LINE_POSTS, LINE_LETTERS = 3, 60
# The News tile's help line is the newest post's name, in one line. How wide the game's help line is nobody has measured: a name may be as wide as
# the widest line in Latin letters this row has there already (Mods in French: 55.5 by letter_width, tests/test_menu_row.py).
NEWS_HELP, HELP_WIDE = "mnu_osm_help_news", 55.5
LINE_BLANK, LINE_THEIRS = "mnu_top_notices_space", "mnu_top_notices_connect_net_latest_info"
LINE_NAMES = ("initialize", "update", "data", "ipairs", "set_text_message", LINE_BLANK, LINE_THEIRS)

# What of the game's own is left out, as nothing answers it here: (the button's name in its script, its pane). Online: watching others,
# Shared Content and the online tourneys all lie on Nintendo's servers, and ours (runtime/net_nex_core.c) has no such call. Games & More:
# VR, which the console's mode is never on for (runtime/hle_pl.c).
ONLINE_TOP_SCRIPT = "ui/script/menu/main/main_menu_layer_online.lc"
ONLINE_GONE = (("ONLINE_WATCH", "set_parts_btn_01"), ("ONLINE_SHARE", "set_parts_btn_03"), ("ONLINE_TOURNAMENT", "set_parts_btn_04"))
OTHER_GONE = (("OTHER_VR", "set_parts_btn_07"),)


# ---- reading a compiled script (the probe uses this too) ---------------------------------------------------------
LUA_DATA = b"\x19\x93\r\n\x1a\n"
MAX_DEPTH = 200                                 # (Lua's own limit on functions in functions)
(MOVE, LOADK, LOADKX, LOADBOOL, LOADNIL, GETUPVAL, GETTABUP, GETTABLE, SETTABUP, SETUPVAL, SETTABLE, NEWTABLE,
 SELF, ADD, SUB) = range(15)
NOT = 27
JMP, EQ, LT, LE, TEST, TESTSET, CALL, TAILCALL, RETURN, FORLOOP, FORPREP, TFORCALL, TFORLOOP, SETLIST, CLOSURE, VARARG, \
    EXTRAARG = range(30, 47)


class Str(str):
    """A string constant (a value's name, followed below, is a plain str)."""


class Function:
    pass


class Bytecode:
    def __init__(self, data):
        self.data, self.at = data, 0

    def take(self, n):
        if n < 0 or self.at + n > len(self.data):
            raise Error(f"the script ends early (at {self.at:#x}, {n} bytes wanted)")
        self.at += n
        return self.data[self.at - n:self.at]

    def byte(self):
        return self.take(1)[0]

    def integer(self, size):
        return int.from_bytes(self.take(size), "little", signed=True)

    def count(self, least):
        """A list's length; each of its entries takes `least` bytes or more, so a damaged one is seen here."""
        n = self.integer(self.int_size)
        if n < 0 or n * least > len(self.data) - self.at:
            raise Error(f"a list of {n} at {self.at:#x}: damaged, or not as Lua 5.3 writes it")
        return n

    def number(self):
        return struct.unpack({4: "<f", 8: "<d"}[self.number_size], self.take(self.number_size))[0]

    def string(self):
        size = self.byte()
        if size == 0xFF:
            size = int.from_bytes(self.take(self.size_size), "little")
        if not size:
            return None
        return Str(self.take(size - 1).decode("utf-8", "backslashreplace"))

    def header(self):
        if self.take(4) != b"\x1bLua":
            raise Error("not a compiled Lua script")
        version, form = self.byte(), self.byte()
        if version != 0x53 or form != 0:
            raise Error(f"compiled for Lua {version >> 4}.{version & 15} form {form}, not 5.3's own")
        if self.take(6) != LUA_DATA:
            raise Error("the script's header is damaged")
        self.int_size, self.size_size, code, self.integer_size, self.number_size = self.take(5)
        if self.int_size not in (4, 8) or self.size_size not in (4, 8) or code != 4 or self.integer_size not in (4, 8) \
                or self.number_size not in (4, 8):
            raise Error(f"sizes this does not know: {self.int_size} {self.size_size} {code} {self.integer_size} {self.number_size}")
        if self.integer(self.integer_size) != 0x5678 or self.number() != 370.5:
            raise Error("the script's test numbers are not read as they should be (another byte order?)")

    def function(self, depth=0):
        if depth > MAX_DEPTH:
            raise Error("functions too deep in functions")
        f = Function()
        f.at = self.at
        self.string()   # (the source's name: a path on the builder's PC, not told)
        f.source_end = self.at
        f.line, _last = self.integer(self.int_size), self.integer(self.int_size)
        f.params, f.vararg, f.stack = self.byte(), self.byte(), self.byte()
        n = self.count(4)
        f.code = struct.unpack(f"<{n}I", self.take(4 * n))
        f.constants = [self.constant() for _ in range(self.count(1))]
        f.upvalues_at = self.at + self.int_size
        f.upvalues = [(self.byte(), self.byte()) for _ in range(self.count(2))]
        f.functions = [self.function(depth + 1) for _ in range(self.count(1))]
        self.take(self.int_size * self.count(self.int_size))   # (lines)
        for _ in range(self.count(1)):   # (locals)
            self.string()
            self.take(2 * self.int_size)
        f.upvalue_names = [self.string() for _ in range(self.count(1))]
        f.end = self.at
        return f

    def constant(self):
        kind = self.byte()
        if kind == 0:
            return None
        if kind == 1:
            return bool(self.byte())
        if kind == 3:
            return self.number()
        if kind == 19:
            return self.integer(self.integer_size)
        if kind in (4, 20):
            return self.string() or Str()
        raise Error(f"a constant of kind {kind} at {self.at - 1:#x}")


def read_script(data):
    """The main function of a compiled script: code, constants, upvalues, functions (and so on inside those)."""
    b = Bytecode(data)
    b.header()
    b.byte()   # (the main function's number of upvalues)
    main = b.function()
    if b.at != len(data):
        raise Error(f"{len(data) - b.at} bytes after the script's end")
    return main


# ---- our two functions ---------------------------------------------------------------------------------------------
K = 0x100                                       # (an operand that is a constant, not a register)
MULTI = 0                                       # (as many values as there are)


def ins(op, a=0, b=0, c=0):
    return op | a << 6 | c << 14 | b << 23


def wide(op, a, bx):
    return op | a << 6 | bx << 14


def jump(by):
    return wide(JMP, 0, by + 131071)


def write_function(code, constants, upvalues, functions, params, stack, sizes, source=b"\0"):
    """A function as Lua 5.3 dumps it, stripped (no lines, no names); `functions`: dumped ones. It takes `...`. sizes: the
    bytes of the player's script's counts, whole numbers and others."""
    int_size, integer_size, number_size = sizes

    def count(n):
        return n.to_bytes(int_size, "little")
    out = [source, count(0), count(0), bytes((params, 1, stack)), count(len(code)), struct.pack(f"<{len(code)}I", *code)]
    out.append(count(len(constants)))
    for value in constants:   # (names, all of them short: a byte of length, its own end included; and numbers)
        if isinstance(value, float):
            out += [b"\x03", struct.pack({4: "<f", 8: "<d"}[number_size], value)]
        elif isinstance(value, int):
            out += [b"\x13", value.to_bytes(integer_size, "little")]
        else:
            raw = value.encode()
            out += [b"\x04", bytes((len(raw) + 1,)), raw]
    out += [count(len(upvalues))] + [bytes(u) for u in upvalues]
    out += [count(len(functions))] + list(functions) + [count(0)] * 3
    return b"".join(out)


class Writer:
    """The instructions of a function of ours, and the constants they name."""

    def __init__(self):
        self.code, self.constants = [], []

    def k(self, value):
        if value not in self.constants:
            self.constants.append(value)
        return K | self.constants.index(value)

    def __call__(self, op, a=0, b=0, c=0):
        self.code.append(ins(op, a, b, c))

    def dump(self, params, stack, sizes, upvalues, functions=()):
        if len(self.constants) > 256:
            raise Error("too many constants")
        return write_function(self.code, self.constants, upvalues, list(functions), params, stack, sizes)

    def call_theirs(self, at=1):
        """The function ours stands in the place of (upvalue 0) called with what ours was given; its result in `at`."""
        self(GETUPVAL, at, 0)
        self(MOVE, at + 1, 0)
        self(VARARG, at + 2, MULTI)
        self(CALL, at, MULTI, 2)

    def give(self, at=1):
        self(RETURN, at, 2)
        self(RETURN, 0, 1)


# Each of these is put in the place of a function of the layer's, which our main function has in register `original`.
def theirs_and_globals(original):
    return [(1, original), (0, 0)]


def our_initialize(change, original, sizes):
    """The top layer's `initialize`."""
    w = Writer()
    w.call_theirs()
    if change:
        w(GETTABLE, 2, 0, w.k("button_table"))
        w(GETTABUP, 3, 1, w.k("button"))
        w(GETTABLE, 4, 3, w.k("OTHER"))
        w(GETTABLE, 4, 2, 4)
        w(TEST, 4, 0, 0)                       # (no such entry: nothing is changed)
        w.code.append(jump(8))
        w(GETTABLE, 4, 4, w.k("state"))
        w(TEST, 4, 0, 0)
        w.code.append(jump(5))
        w(NEWTABLE, 5, 0, 2)
        w(SETTABLE, 5, w.k("parts"), w.k("set_parts_btn_eshop"))
        w(SETTABLE, 5, w.k("state"), 4)
        w(GETTABLE, 3, 3, w.k("ESHOP"))
        w(SETTABLE, 2, 3, 5)
    w.give()
    return w.dump(1, 6, sizes, theirs_and_globals(original))


def tell_who_opens(original, sizes):
    """The top layer's `update_state_main`: button.osmash is whether OpenSmash's button is the picked one. The menu
    changes levels between two calls of it, so what the last call left is who opened the level."""
    w = Writer()
    w.call_theirs()
    w(GETTABUP, 2, 1, w.k("button"))
    w(GETTABLE, 3, 0, w.k("selector_id"))
    w(GETTABLE, 4, 2, w.k("ESHOP"))
    w(EQ, 1, 3, 4)
    w.code.append(jump(1))
    w(LOADBOOL, 3, 0, 1)
    w(LOADBOOL, 3, 1, 0)
    w(SETTABLE, 2, w.k("osmash"), 3)
    w.give()
    return w.dump(1, 5, sizes, theirs_and_globals(original))


def ask_for_the_shop(sizes):
    """function() common.wait(1) common.show_eshop() end: what the shop's button had, for a button of ours."""
    ask = Writer()
    ask(GETTABUP, 0, 0, ask.k("common"))
    ask(GETTABLE, 1, 0, ask.k("wait"))
    ask.code.append(wide(LOADK, 2, ask.k(1) & ~K))
    ask(CALL, 1, 2, 1)
    ask(GETTABLE, 1, 0, ask.k("show_eshop"))
    ask(CALL, 1, 1, 1)
    ask(RETURN, 0, 1)
    return ask.dump(0, 3, sizes, [(0, 1)])


def our_row(original, sizes):
    """The Games & More layer's `initialize`: its fields kept in self.osmash_theirs, ours made in osmash_ours. Without
    our header or preview in the layout there is no osmash_ours, and the level stays the game's."""
    nothing = Writer()
    nothing(RETURN, 0, 1)

    w = Writer()
    w.call_theirs()
    w(NEWTABLE, 2)
    for name in SWAPPED:
        w(GETTABLE, 3, 0, w.k(name))
        w(SETTABLE, 2, w.k(name), 3)
    w(SETTABLE, 0, w.k("osmash_theirs"), 2)
    skips = []
    for at, part in ((2, "set_header_osmash"), (3, "set_menu_preview_osmash")):
        w(GETTABLE, 4, 0, w.k("layout_view"))
        w(SELF, 4, 4, w.k("get_parts"))
        w.code.append(wide(LOADK, 6, w.k(part) & ~K))
        w(CALL, 4, 3, 2)
        w(MOVE, at, 4)
        w(TEST, at, 0, 0)
        skips.append(len(w.code))
        w.code.append(0)
    w(NEWTABLE, 4)                              # (4: ours; 5: button; 6: a table of it; 7: the button's number; 8: its entry)
    for name, value in (("in_anim", "appear_osmash"), ("out_anim", "disappear_osmash"), ("selector_parts", "set_menu_osmash")):
        w(SETTABLE, 4, w.k(name), w.k(value))
    w(NEWTABLE, 6)
    w(SETTABLE, 6, w.k("layout_view"), 2)
    w(SETTABLE, 4, w.k("header"), 6)
    w(NEWTABLE, 6)                              # (no help pages: Training has none either)
    w(SETTABLE, 4, w.k("howto_table"), 6)
    w.code.append(wide(CLOSURE, 6, 1))
    w(SETTABLE, 4, w.k("setup_selector"), 6)
    w(GETTABUP, 5, 1, w.k("button"))
    w.code.append(wide(CLOSURE, 9, 0))
    for table in ("button_table", "footer_table", "preview_table"):
        w(NEWTABLE, 6)
        if table == "preview_table":
            w(SETTABLE, 6, w.k("layout_view"), 3)
        for n, (slot, pane, _part, _preview, label, *_more) in enumerate(ENTRIES, 1):
            w(GETTABLE, 7, 5, w.k(slot))
            w(NEWTABLE, 8)
            if table == "button_table":
                w(SETTABLE, 8, w.k("parts"), w.k(pane))
                w(SETTABLE, 8, w.k("func_decide"), 9)
            elif table == "footer_table":
                w(SETTABLE, 8, w.k("label"), w.k(f"mnu_osm_help_{label}"))
            else:
                w(SETTABLE, 8, w.k("tag"), w.k(f"select_{n}"))
            w(SETTABLE, 6, 7, 8)
        w(SETTABLE, 4, w.k(table), 6)
    w(SETTABLE, 0, w.k("osmash_ours"), 4)
    for at in skips:
        w.code[at] = jump(len(w.code) - at - 1)
    w.give()
    return w.dump(1, 10, sizes, theirs_and_globals(original), [ask_for_the_shop(sizes), nothing.dump(0, 2, sizes, [])])


def pick_the_row(original, sizes):
    """The Games & More layer's `update_state_in`: ours or theirs into self."""
    w = Writer()
    w(GETTABUP, 1, 1, w.k("button"))
    w(GETTABLE, 1, 1, w.k("osmash"))
    w(TEST, 1, 0, 0)
    w.code.append(jump(3))
    w(GETTABLE, 1, 0, w.k("osmash_ours"))
    w(TEST, 1, 0, 1)
    w.code.append(jump(1))
    w(GETTABLE, 1, 0, w.k("osmash_theirs"))
    for name in SWAPPED:
        w(GETTABLE, 2, 1, w.k(name))
        w(SETTABLE, 0, w.k(name), 2)
    w.call_theirs()
    w.give()
    return w.dump(1, 4, sizes, theirs_and_globals(original))


def one_more_button(through, parent, number, button_id, entries, original, sizes):
    """The `initialize` of a layer of the game's: our button in its tables, when the layout has it. through: how its pane is reached from
    self.layout_view, by name (None: by self.selector_parts); parent, number, button_id: the button's name and number there; number None:
    ours takes the entry the game has for button_id, and its help page goes; entries: (table, field, value). The other buttons ours are
    made after have no help pages, or are not asked for them (howto_table)."""
    w = Writer()
    w.call_theirs()
    skips = []
    w(GETTABLE, 2, 0, w.k("layout_view"))
    for name in through:
        w(SELF, 2, 2, w.k("get_parts"))
        if name:
            w.code.append(wide(LOADK, 4, w.k(name) & ~K))
        else:
            w(GETTABLE, 4, 0, w.k("selector_parts"))
        w(CALL, 2, 3, 2)
        w(TEST, 2, 0, 0)
        skips.append(len(w.code))
        w.code.append(0)
    w(GETTABUP, 2, 1, w.k("button"))
    if number is not None:
        w(SELF, 3, 2, w.k("add_id"))
        for at, value in ((5, parent), (6, "OSMASH"), (7, number)):
            w.code.append(wide(LOADK, at, w.k(value) & ~K))
        w(CALL, 3, 5, 1)
    w(GETTABLE, 2, 2, w.k(button_id))           # (2: our button's number; 3: a table of the screen's; 4: our entry in it)
    for table, field, value in entries:
        w(GETTABLE, 3, 0, w.k(table))
        w(NEWTABLE, 4)
        w(SETTABLE, 4, w.k(field), w.k(value))
        if table == "button_table":
            w.code.append(wide(CLOSURE, 5, 0))
            w(SETTABLE, 4, w.k("func_decide"), 5)
        w(SETTABLE, 3, 2, 4)
    if number is None:
        w(GETTABLE, 3, 0, w.k("howto_table"))
        w(LOADNIL, 4)
        w(SETTABLE, 3, 2, 4)
    for at in skips:
        w.code[at] = jump(len(w.code) - at - 1)
    w.give()
    return w.dump(1, 8, sizes, theirs_and_globals(original), [ask_for_the_shop(sizes)])


def online_initialize(place, original, sizes):
    """The Online > Smash layer's `initialize`, for our button in `place` (ONLINE_PLACES)."""
    number, button_id = (None, BACKGROUND_ID) if place == "background" else (ONLINE_ID, ONLINE_BUTTON_ID)
    return one_more_button((None, ONLINE_PANE), "ONLINE_MELEE", number, button_id, (
        ("button_table", "parts", ONLINE_PANE), ("footer_table", "label", ONLINE_HELP), ("preview_table", "tag", ONLINE_TAG)), original, sizes)


def vault_initialize(original, sizes):
    """The replay window's `initialize`."""
    return one_more_button((VAULT_PANE,), "COLLECTION_REPLAY", VAULT_ID, VAULT_BUTTON_ID, (
        ("button_table", "parts", VAULT_PANE), ("footer_table", "label", VAULT_HELP), ("preview_table", "tag", VAULT_TAG)), original, sizes)


def vault_setup(original, sizes):
    """The replay window's `setup_selector`: the four in their places, or, without our button, what the game's own does. Not both: two
    animations that move the same panes in one moment, and which of them stays is not known."""
    w = Writer()
    w(GETTABUP, 1, 1, w.k("button"))
    w(GETTABLE, 1, 1, w.k(VAULT_BUTTON_ID))
    skips = []
    w(TEST, 1, 0, 0)
    skips.append(len(w.code))
    w.code.append(0)
    w(GETTABLE, 2, 0, w.k("button_table"))
    w(GETTABLE, 2, 2, 1)
    w(TEST, 2, 0, 0)
    skips.append(len(w.code))
    w.code.append(0)
    w(GETTABUP, 1, 1, w.k("common"))
    w(GETTABLE, 1, 1, w.k("play_animation"))
    w(GETTABLE, 2, 0, w.k("layout_view"))
    w.code.append(wide(LOADK, 3, w.k(VAULT_OUR_LAY) & ~K))
    w(CALL, 1, 3, 1)
    w(RETURN, 0, 1)
    for at in skips:
        w.code[at] = jump(len(w.code) - at - 1)
    w.call_theirs()
    w.give()
    return w.dump(1, 5, sizes, theirs_and_globals(original))


def online_setup(original, sizes):
    """The Online > Smash layer's `setup_selector`, with ours in the event's place: the two lie in one place, so while the game has an
    event ours is hidden and can't be picked, by the calls the game has for its own."""
    w = Writer()
    w.call_theirs()
    w(GETTABUP, 2, 1, w.k("button"))
    w(GETTABLE, 2, 2, w.k(ONLINE_BUTTON_ID))
    skips = []
    w(TEST, 2, 0, 0)
    skips.append(len(w.code))
    w.code.append(0)
    w(GETTABLE, 3, 0, w.k("button_table"))
    w(GETTABLE, 3, 3, 2)
    w(TEST, 3, 0, 0)
    skips.append(len(w.code))
    w.code.append(0)
    w(GETTABUP, 4, 1, w.k("prg_func"))          # (2: our button's number; 3: its entry; 4: whether the place is free)
    w(GETTABLE, 4, 4, w.k("is_enable_online_convention"))
    w(CALL, 4, 1, 2)
    w(NOT, 4, 4)
    w(GETTABUP, 5, 1, w.k("common"))
    w(GETTABLE, 5, 5, w.k("play_animation"))
    w(GETTABLE, 6, 0, w.k("layout_view"))
    w(SELF, 6, 6, w.k("get_parts"))
    w(GETTABLE, 8, 0, w.k("selector_parts"))
    w(CALL, 6, 3, 2)
    w(SELF, 6, 6, w.k("get_parts"))
    w(GETTABLE, 8, 3, w.k("parts"))
    w(CALL, 6, 3, 2)
    w.code.append(wide(LOADK, 7, w.k("hide") & ~K))
    w(TEST, 4, 0, 0)
    w.code.append(jump(1))
    w.code.append(wide(LOADK, 7, w.k("show") & ~K))
    w(CALL, 5, 3, 1)
    for name in ("set_selectable", "set_decidable"):
        w(GETTABLE, 5, 0, w.k("selector"))
        w(SELF, 5, 5, w.k("get_button"))
        w(MOVE, 7, 2)
        w(CALL, 5, 3, 2)
        w(SELF, 5, 5, w.k(name))
        w(MOVE, 7, 4)
        w(CALL, 5, 3, 1)
    for at in skips:
        w.code[at] = jump(len(w.code) - at - 1)
    w.give()
    return w.dump(1, 9, sizes, theirs_and_globals(original))


def not_picked(gone, original, sizes):
    """A layer's `setup_selector`: after the game's own the buttons `gone` can be neither picked nor taken, by the calls the game has for
    its challenger's and its event's button. They stay in the layer's tables, which the game's own function looks into."""
    w = Writer()

    def skip_unless(at):
        w(TEST, at, 0, 0)
        w.code.append(0)
        return len(w.code) - 1

    def number_of(name):
        """The button's number in register 2; where the jumps for one that is not there have to be filled in."""
        w(GETTABUP, 2, 1, w.k("button"))
        w(GETTABLE, 2, 2, w.k(name))
        first = skip_unless(2)
        w(GETTABLE, 3, 0, w.k("button_table"))
        w(GETTABLE, 3, 3, 2)
        return [first, skip_unless(3)]
    w.call_theirs()
    for name in gone:
        missing = number_of(name)
        for call in ("set_selectable", "set_decidable"):
            w(GETTABLE, 3, 0, w.k("selector"))
            w(SELF, 3, 3, w.k("get_button"))
            w(MOVE, 5, 2)
            w(CALL, 3, 3, 2)
            w(SELF, 3, 3, w.k(call))
            w(LOADBOOL, 5, 0, 0)
            w(CALL, 3, 3, 1)
        for at in missing:
            w.code[at] = jump(len(w.code) - at - 1)
    w.give()
    return w.dump(1, 6, sizes, theirs_and_globals(original))


# ---- our row in Options > Smash ------------------------------------------------------------------------------------------
def call_safely(w, at, function, *args):
    """pcall(our function number `function`, the registers `args`), the globals being upvalue 0: what goes wrong in it stops there and
    the screen goes on. pcall is of the same library as setmetatable, which the game's ui_common.lc uses; without it, a plain call."""
    w(GETTABUP, at, 0, w.k("pcall"))
    w.code.append(wide(CLOSURE, at + 1, function))
    for k, arg in enumerate(args):
        w(MOVE, at + 2 + k, arg)
    w(TEST, at, 0, 0)
    w.code.append(jump(2))
    w(CALL, at, len(args) + 2, 1)
    w.code.append(jump(1))
    w(CALL, at + 1, len(args) + 1, 1)


def ask(w, at, of, name, *args, gives=1):
    """of:name(args) in the registers from `at` on, its answer in `at`. of: a register; args: names, numbers, True and False, or [a register]."""
    w(SELF, at, of, w.k(name))
    for k, arg in enumerate(args, at + 2):
        if isinstance(arg, list):
            w(MOVE, k, arg[0])
        elif isinstance(arg, bool):
            w(LOADBOOL, k, arg, 0)
        else:
            w.code.append(wide(LOADK, k, w.k(arg) & ~K))
    w(CALL, at, len(args) + 2, gives + 1)


def leap(w, op, *operands):
    """A test and a jump to where land() says: TEST at, 0, 0: taken when `at` is false or nil, TEST at, 0, 1: when it is not; EQ, LT 1, b, c: when
    b == c, b < c; EQ, LT 0, b, c: when not; JMP: always."""
    if op != JMP:
        w(op, *operands)
    w.code.append(0)
    return len(w.code) - 1


def land(w, *leaps):
    for at in leaps:
        w.code[at] = jump(len(w.code) - at - 1)


def fps_prepare(sizes):
    """Before the screen's main() is run: whether our row takes part (FPS_FOOTER.on), which is when the layout has it and no number of the game's is
    ours; then the six are put in their places."""
    w, skips = Writer(), []
    w(GETTABUP, 0, 0, w.k(FPS_FOOTER))
    w(LOADBOOL, 1, 0, 0)
    for name in ("on", "made", "picked", "quiet"):
        w(SETTABLE, 0, w.k(name), 1)
    w(GETTABUP, 1, 0, w.k("layout_root"))
    ask(w, 1, 1, "get_root_view")
    for pane in (FPS_BAR, FPS_CHOICES):
        ask(w, 2, 1, "get_parts", pane)
        skips.append(leap(w, TEST, 2, 0, 0))
    for name in FPS_IDS:
        w(GETTABUP, 2, 0, w.k(name))
        skips.append(leap(w, EQ, 1, 2, w.k(FPS_ID)))
    ask(w, 1, 1, "play_animation", FPS_LAY, 1.0, gives=0)
    w(LOADBOOL, 1, 1, 0)
    w(SETTABLE, 0, w.k("on"), 1)
    land(w, *skips)
    w(RETURN, 0, 1)
    return w.dump(0, 6, sizes, [(0, 0)])


def fps_main(original, sizes):
    """The screen's `main`: fps_prepare, then the game's."""
    w = Writer()
    call_safely(w, 0, 0)
    w(GETUPVAL, 0, 1)
    w(VARARG, 1, MULTI)
    w(CALL, 0, MULTI, MULTI)
    w(RETURN, 0, MULTI)
    return w.dump(0, 3, sizes, [(0, 0), (1, original)], [fps_prepare(sizes)])


def fps_footer(sizes):
    """FPS_FOOTER.set_footer_message: the game's, with the help line of our row, while that is picked, in the place of what it is given
    (the script has no line for a number it does not know, and gives an empty one)."""
    w = Writer()
    w(GETTABUP, 1, 0, w.k(FPS_FOOTER))
    w(GETTABLE, 2, 1, w.k("picked"))
    w(GETTABLE, 1, 1, 2)
    w(TEST, 1, 0, 0)
    w.code.append(jump(1))
    w(MOVE, 0, 1)
    w(GETTABUP, 1, 0, w.k(FOOTER_CLASS))
    w(GETTABLE, 1, 1, w.k("set_footer_message"))
    w(MOVE, 2, 0)
    w(VARARG, 3, MULTI)
    w(CALL, 1, MULTI, MULTI)
    w(RETURN, 1, MULTI)
    return w.dump(1, 4, sizes, [(0, 0)])


def fps_add(sizes):
    """function(ours): our bar into the game's selector. set_decidable(false), as the script has it for Radar's: A does nothing on it."""
    w = Writer()
    w(GETTABLE, 1, 0, w.k("osmash_real"))
    ask(w, 2, 1, "setup_button", FPS_ID, FPS_BAR, gives=0)
    ask(w, 2, 1, "get_button", FPS_ID)
    ask(w, 2, 2, "set_decidable", False, gives=0)
    w(RETURN, 0, 1)
    return w.dump(1, 6, sizes, [])


def fps_look(w, at, selector, value):
    """The three buttons of `selector` (a register) told whether they are the one `value` (a register) names: as the script does it for Radar's."""
    for k in range(3):
        ask(w, at, selector, "get_button", k)
        w(SELF, at, at, w.k("check"))
        w(EQ, 1, value, w.k(k))
        w.code.append(jump(1))
        w(LOADBOOL, at + 2, 0, 1)
        w(LOADBOOL, at + 2, 1, 0)
        w(CALL, at, 3, 1)


def fps_choices(start, calls, sizes):
    """function(ours): the row's three choices, by the calls the script has for Radar's, with the configuration it has for them all, `start` the
    set one. Then what the script asks for keys (virtual_input) is given one in its place, which hears no left and right while the row is put right.
    osmash_choices is kept last, so a row that was not made whole is not stepped."""
    w = Writer()
    w(GETTABLE, 1, 0, w.k("osmash_view"))
    ask(w, 1, 1, "get_parts", FPS_CHOICES)      # (1: the small screen with the choices, 2: their selector)
    ask(w, 3, 1, "stop_animation_at_end", "view_01", gives=0)
    for k, label in enumerate(FPS_LABELS):
        ask(w, 3, 1, "get_parts", f"set_parts_sub_btn_0{k}")
        ask(w, 3, 3, "get_pane", "set_txt_00")
        ask(w, 3, 3, "set_text_message", label, gives=0)
    w(GETTABUP, 2, 0, w.k(SELECTOR_CLASS))
    ask(w, 2, 2, "new")
    w(GETTABLE, 3, 0, w.k("osmash_config"))
    ask(w, 4, 2, "setup", [1], "selector_0", [3], gives=0)
    for k in range(3):
        ask(w, 4, 2, "setup_button", k, f"set_parts_sub_btn_0{k}", gives=0)
    for k in range(3):
        ask(w, 4, 2, "get_button", k)
        ask(w, 4, 4, "set_decidable", False, gives=0)
    w.code.append(wide(LOADK, 3, w.k(start) & ~K))
    ask(w, 4, 2, "select_button", [3], gives=0)
    ask(w, 4, 2, "set_focus", True, gives=0)
    ask(w, 4, 2, "set_enable", True, gives=0)
    fps_look(w, 4, 2, 3)
    w(SETTABLE, 0, w.k("osmash_value"), 3)
    w(SETTABLE, 0, w.k("osmash_frames"), w.k(0))
    ask(w, 4, 1, "get_parts", "set_parts_sub_btn_00")
    ask(w, 4, 4, "get_pane", FPS_ASK)
    w(SETTABLE, 0, w.k("osmash_ask"), 4)
    w(GETTABUP, 4, 0, w.k("virtual_input"))
    w(SETTABLE, 0, w.k("osmash_keys"), 4)
    w(NEWTABLE, 5)
    w(SETTABLE, 5, w.k("osmash_real"), 4)
    for i, name in enumerate(calls):
        w.code.append(wide(CLOSURE, 6, i))
        w(SETTABLE, 5, w.k(name), 6)
    w(SETTABUP, 0, w.k("virtual_input"), 5)
    w(SETTABLE, 0, w.k("osmash_choices"), 2)
    w(RETURN, 0, 1)
    return w.dump(1, 9, sizes, [(0, 0)], [fps_key(name, sizes) for name in calls])


def fps_step(sizes):
    """function(ours): a frame of our row. As Lua:

        local set = ours.osmash_choices                                  if not set then return end
        local picked, lines = ours.osmash_real:get_selected_button_id(), OpenSmashLine
        local n, opening = ours.osmash_frames, false                     -- (opening: FPS_QUIET frames)
        if n < FPS_QUIET then
          opening, n = true, n + 1                                       ours.osmash_frames = n
          if n == 1 then lines.quiet = true ours.osmash_ask:set_visible(true) end
          if n == FPS_ASKS then ours.osmash_ask:set_visible(false) end
          if n == FPS_QUIET then lines.quiet = false end
        end
        local now = set:get_selected_button_id()
        if opening and n < FPS_ASKS or not opening and picked == FPS_ID then
          if keys:is_repeated(BUTTON_EX_LEFT) then <the one before, round to the last> elseif keys:is_repeated(BUTTON_EX_RIGHT) then <the next> end
        end
        if now ~= ours.osmash_value then                                 -- (by a key, or by touch, which is the selector's own)
          ours.osmash_value = now                                        <the looks of the three>
          if not opening then <our row is the picked one> UiSoundManager:play_se_label("se_system_cursor") end
        end

    Round the end the key's repeating stops, so a held one does not go round and round. That the game does it there too is a guess: its own step
    has a call for it (terminate_repeat)."""
    w = Writer()
    w(GETTABLE, 1, 0, w.k("osmash_choices"))
    out = [leap(w, TEST, 1, 0, 0)]
    w(GETTABLE, 2, 0, w.k("osmash_real"))
    ask(w, 2, 2, "get_selected_button_id")
    w(GETTABUP, 3, 0, w.k(FPS_FOOTER))
    w(GETTABLE, 4, 0, w.k("osmash_frames"))
    w(LOADBOOL, 5, 0, 0)
    open_ = leap(w, LT, 0, 4, w.k(FPS_QUIET))
    w(LOADBOOL, 5, 1, 0)
    w(ADD, 4, 4, w.k(1))
    w(SETTABLE, 0, w.k("osmash_frames"), 4)
    first = leap(w, EQ, 0, 4, w.k(1))
    w(SETTABLE, 3, w.k("quiet"), 5)
    w(GETTABLE, 7, 0, w.k("osmash_ask"))
    ask(w, 7, 7, "set_visible", True, gives=0)
    land(w, first)
    last = leap(w, EQ, 0, 4, w.k(FPS_ASKS))
    w(GETTABLE, 7, 0, w.k("osmash_ask"))
    ask(w, 7, 7, "set_visible", False, gives=0)
    land(w, last)
    quiet = leap(w, EQ, 0, 4, w.k(FPS_QUIET))
    w(LOADBOOL, 7, 0, 0)
    w(SETTABLE, 3, w.k("quiet"), 7)
    land(w, open_, quiet)
    ask(w, 6, 1, "get_selected_button_id")
    opened = leap(w, TEST, 5, 0, 0)
    deaf = [leap(w, LT, 0, 4, w.k(FPS_ASKS))]
    hears = leap(w, JMP)
    land(w, opened)
    deaf.append(leap(w, EQ, 0, 2, w.k(FPS_ID)))
    land(w, hears)
    w(GETTABLE, 7, 0, w.k("osmash_keys"))
    done = []
    for key, op, at_end, other in (("BUTTON_EX_LEFT", SUB, (6, w.k(0)), 2), ("BUTTON_EX_RIGHT", ADD, (w.k(2), 6), 0)):
        w(GETTABUP, 8, 0, w.k(key))
        ask(w, 9, 7, "is_repeated", [8])
        no = leap(w, TEST, 9, 0, 0)
        w(op, 6, 6, w.k(1))
        inside = leap(w, LT, 0, *at_end)
        w.code.append(wide(LOADK, 6, w.k(other) & ~K))
        ask(w, 9, 7, "terminate_repeat", gives=0)
        land(w, inside)
        ask(w, 9, 1, "select_button", [6], gives=0)
        done.append(leap(w, JMP))
        land(w, no)
    land(w, *done, *deaf)
    w(GETTABLE, 7, 0, w.k("osmash_value"))
    out.append(leap(w, EQ, 1, 6, 7))
    w(SETTABLE, 0, w.k("osmash_value"), 6)
    fps_look(w, 7, 1, 6)
    out.append(leap(w, TEST, 5, 0, 1))
    there = leap(w, EQ, 1, 2, w.k(FPS_ID))
    w(GETTABLE, 7, 0, w.k("osmash_real"))
    ask(w, 7, 7, "select_button", FPS_ID, gives=0)
    land(w, there)
    w(GETTABUP, 7, 0, w.k("UiSoundManager"))
    ask(w, 7, 7, "play_se_label", "se_system_cursor", gives=0)
    land(w, *out)
    w(RETURN, 0, 1)
    return w.dump(1, 12, sizes, [(0, 0)])


def fps_key(name, sizes):
    """A function of what our script has in the place of virtual_input: the game's, but none is pressed while the row is put right."""
    w = Writer()
    if name == "is_repeated":
        w(GETTABUP, 1, 0, w.k(FPS_FOOTER))
        w(GETTABLE, 1, 1, w.k("quiet"))
        no = leap(w, TEST, 1, 0, 0)
        w(LOADBOOL, 1, 0, 0)
        w(RETURN, 1, 2)
        land(w, no)
    w(GETTABLE, 1, 0, w.k("osmash_real"))
    w(SELF, 1, 1, w.k(name))
    w(VARARG, 3, MULTI)
    w(CALL, 1, MULTI, MULTI)
    w(RETURN, 1, MULTI)
    return w.dump(1, 4, sizes, [(0, 0)])


def fps_call(name, start, calls, sizes):
    """A function of the selector the screen's script is given for its rows: the same of the game's own (osmash_real), and
      setup                   the screen and the configuration kept, for our choices;
      setup_button            our bar before the foot;
      set_focus               our choices first, once: by then the script has made its own and the configuration is as theirs;
      is_cancelled            our step first: the script asks it once a frame, before anything else;
      get_selected_button_id  its answer kept for the help line;
      get_decided_button_id   our number is told as none."""
    w, functions = Writer(), []
    if name == "setup":                         # (1: the screen, 2: the group, 3: the configuration)
        w(SETTABLE, 0, w.k("osmash_view"), 1)
        w(SETTABLE, 0, w.k("osmash_config"), 3)
    if name == "setup_button":                  # (1: the button's number, 2: its pane)
        other = leap(w, EQ, 0, 2, w.k(FPS_FOOT))
        call_safely(w, 4, 0, 0)
        land(w, other)
        functions.append(fps_add(sizes))
    if name in ("setup", "setup_button"):
        w(GETTABLE, 4, 0, w.k("osmash_real"))
        w(SELF, 4, 4, w.k(name))
        for k in range(1, 4 if name == "setup" else 3):
            w(MOVE, 5 + k, k)
        at = 9 if name == "setup" else 8
        w(VARARG, at, MULTI)
        w(CALL, 4, MULTI, MULTI)
        w(RETURN, 4, MULTI)
        return w.dump(at - 5, 10, sizes, [(0, 0)], functions)
    if name == "set_focus":
        w(GETTABLE, 1, 0, w.k("osmash_added"))
        again = leap(w, TEST, 1, 0, 1)
        w(LOADBOOL, 1, 1, 0)
        w(SETTABLE, 0, w.k("osmash_added"), 1)
        call_safely(w, 1, 0, 0)
        land(w, again)
        functions.append(fps_choices(start, calls, sizes))
    if name == "is_cancelled":
        call_safely(w, 1, 0, 0)
        functions.append(fps_step(sizes))
    w(GETTABLE, 1, 0, w.k("osmash_real"))
    w(SELF, 1, 1, w.k(name))
    w(VARARG, 3, MULTI)
    if name == "get_selected_button_id":
        w(CALL, 1, MULTI, 2)
        w(GETTABUP, 2, 0, w.k(FPS_FOOTER))
        w(SETTABLE, 2, w.k("picked"), 1)
        w(RETURN, 1, 2)
    elif name == "get_decided_button_id":
        w(CALL, 1, MULTI, 2)
        w(EQ, 0, 1, w.k(FPS_ID))
        w.code.append(jump(1))
        w(GETTABUP, 1, 0, w.k("BUTTON_ID_NONE"))
        w(RETURN, 1, 2)
    else:
        w(CALL, 1, MULTI, MULTI)
        w(RETURN, 1, MULTI)
    return w.dump(1, 5, sizes, [(0, 0)], functions)


def fps_selector(start, calls, sizes):
    """FPS_SELECTOR.new: a selector of the game's, or, for the first of a screen with our row, a table in its place that has its `calls`."""
    w = Writer()
    w(GETTABUP, 1, 0, w.k(SELECTOR_CLASS))
    w(SELF, 1, 1, w.k("new"))
    w(VARARG, 3, MULTI)
    w(CALL, 1, MULTI, 2)
    w(GETTABUP, 2, 0, w.k(FPS_FOOTER))
    w(GETTABLE, 3, 2, w.k("on"))
    skips = [leap(w, TEST, 3, 0, 0)]
    w(GETTABLE, 3, 2, w.k("made"))
    skips.append(leap(w, TEST, 3, 0, 1))
    w(LOADBOOL, 3, 1, 0)
    w(SETTABLE, 2, w.k("made"), 3)
    w(NEWTABLE, 2)
    w(SETTABLE, 2, w.k("osmash_real"), 1)
    for i, name in enumerate(calls):
        w.code.append(wide(CLOSURE, 3, i))
        w(SETTABLE, 2, w.k(name), 3)
    w(RETURN, 2, 2)
    land(w, *skips)
    w(RETURN, 1, 2)
    return w.dump(1, 4, sizes, [(0, 0)], [fps_call(name, start, calls, sizes) for name in calls])


def line_initialize(labels, original, sizes):
    """The running text's `initialize`: the game's, then `labels` in the place of what it is to show."""
    w = Writer()
    w.call_theirs()
    w(NEWTABLE, 2, len(labels))
    for i, label in enumerate(labels, 1):
        w(SETTABLE, 2, w.k(i), w.k(label))
    w(SETTABLE, 0, w.k("data"), 2)
    w.give()
    return w.dump(1, 4, sizes, theirs_and_globals(original))


def every_name(f):
    names = {str(c) for c in f.constants if isinstance(c, Str)}
    return names.union(*map(every_name, f.functions))


def functions_of(f):
    """A script's function and all that are in it."""
    return [f] + [g for h in f.functions for g in functions_of(h)]


def taken_in(data, names):
    """(the header of the compiled script `data`, its main function, that again as it goes into ours, the sizes of its numbers). Error: not a
    script this knows, or one without `names`."""
    b = Bytecode(data)
    b.header()
    header = data[:b.at]
    if b.byte() != 1:
        raise Error("its main function does not have the globals alone")
    main = b.function()
    if b.at != len(data):
        raise Error(f"{len(data) - b.at} bytes after the script's end")
    if main.upvalues != [(1, 0)]:
        raise Error("its main function does not have the globals alone")
    missing = [n for n in names if n not in every_name(main)]
    if missing:
        raise Error("it does not name " + ", ".join(missing))
    theirs = bytearray(data[main.at:])
    theirs[main.upvalues_at - main.at] = 0   # (its globals: our main's upvalue 0, no longer the loader's)
    return header, main, theirs, (b.int_size, b.integer_size, b.number_size)


def join_with(data, names, ours):
    """The compiled script `data` with ours around it. ours: [(the function of its table, what makes ours in its place)].
    Error: not a script this knows, or one without `names`."""
    header, main, theirs, sizes = taken_in(data, names)
    w = Writer()
    functions, end = [bytes(theirs)], len(ours) + 1
    w.code.append(wide(CLOSURE, 0, 0))
    w(VARARG, 1, MULTI)
    w(CALL, 0, MULTI, 2)
    for i, (name, make) in enumerate(ours, 1):   # (each original stays in a register of its own, where ours finds it)
        functions.append(make(i, sizes))
        w(GETTABLE, i, 0, w.k(name))
        w.code.append(wide(CLOSURE, end, i))
        w(SETTABLE, 0, w.k(name), end)
    w.give(0)
    # (the source's name is theirs, so an error in the game's log names the same script as ever)
    return header + b"\x01" + write_function(w.code, w.constants, [(1, 0)], functions, 0, max(4, end + 1), sizes, data[main.at:main.source_end])


def join(data, level="row"):
    """The top layer's script under `level` (LEVELS)."""
    ours = [("initialize", lambda *a: our_initialize(level != "control", *a))]
    if level not in ("control", "row"):
        ours.append(("update_state_main", tell_who_opens))
    return join_with(data, NAMES + (("update_state_main", "update_state_in") if len(ours) > 1 else ()), ours)


def join_other(data):
    """The Games & More layer's script, with OpenSmash's row in it (ROWS)."""
    return join_with(data, OTHER_NAMES, [("initialize", our_row), ("update_state_in", pick_the_row)])


def join_online(data, place=ONLINE_PLACES[0]):
    """The Online > Smash layer's script, with OpenSmash's button in `place` (1). It goes with add_online's layout for the same place."""
    ours = [("initialize", lambda *a: online_initialize(place, *a))]
    return join_with(data, ONLINE_NAMES[place], ours + [("setup_selector", online_setup)] * (place == "event"))


def join_vault(data):
    """The replay window's script, with OpenSmash's button in it (1)."""
    joined = join_with(data, VAULT_NAMES, [("initialize", vault_initialize), ("setup_selector", vault_setup)])
    plays = [f for f in functions_of(read_script(data)) if VAULT_LAY in f.constants]
    if len(plays) != 1 or plays[0].functions or sorted(map(str, plays[0].constants)) != sorted(("common", "play_animation", "layout_view", VAULT_LAY)):
        raise Error(f"its arrangement {VAULT_LAY} is not played as this knows it")
    return joined


def join_less(data, gone):
    """The script of one of the menu's levels, the game's own or one of ours already joined, without the buttons `gone` (ONLINE_GONE, ...)."""
    names = [name for name, _pane in gone]
    return join_with(data, ["setup_selector", "selector", "button", "button_table", *names], [("setup_selector", lambda *a: not_picked(names, *a))])


def clean_name(title):
    """A post's name as a text of the game's: no control characters (one of them begins a command there) and none of the letters past U+FFFF, emoji
    most of all."""
    return " ".join("".join(c if " " <= c <= "\uffff" and not "\x7f" <= c < "\xa0" and not "\ud800" <= c <= "\uf8ff" else " " for c in title).split())


def letter_width(text):
    """About how wide a text is, in letters of a common width."""
    return sum(2 if ord(c) > 0x2E80 else 0.5 if c in "il'jft" else 1 for c in text)


def news_help(titles):
    """The News tile's help line, ((label, text),): the newest post's name (titles: the newest first), cut to the line's room. (): no post has one,
    and the line stays the one in TEXTS."""
    name = next(filter(None, map(clean_name, titles)), "")
    if not name:
        return ()
    if letter_width(name) > HELP_WIDE:
        while letter_width(name + "...") > HELP_WIDE:
            name = name[:-1].rstrip()
        name += "..."
    return ((NEWS_HELP, name),)


def line_texts(titles):
    """Our posts' names (the newest first) as the messages of the running text: ((label, text), ...)."""
    out = []
    for title in map(clean_name, titles):
        if title:
            out.append(title if len(title) <= LINE_LETTERS else title[:LINE_LETTERS - 3].rstrip() + "...")
    return tuple((f"mnu_osm_line_{n}", text) for n, text in enumerate(out[:LINE_POSTS], 1))


def join_line(data, texts=()):
    """The running text's script with ours in it (1). texts: line_texts'; none: nothing is shown."""
    joined = join_with(data, LINE_NAMES, [("initialize", lambda *a: line_initialize((LINE_BLANK, *(label for label, _t in texts)), *a))])
    every = functions_of(read_script(data))
    if [("data" in f.constants) for f in every if LINE_THEIRS in f.constants] != [True] \
            or not any({"ipairs", "data", "set_text_message"} <= {c for c in f.constants if isinstance(c, Str)} for f in every):
        raise Error("its texts are not kept as this knows it")
    return joined


def two_names(data, main, theirs, selector, footer):
    """In `theirs`, the main function as it goes into ours (taken_in), the class the screen's selectors are made of and what writes its help line
    are changed for `selector` and `footer`, names as long: each in the one function that uses it so."""
    every = functions_of(main)
    for old, new, beside in ((SELECTOR_CLASS, selector, "setup_button"), (FOOTER_CLASS, footer, "set_footer_message")):
        users = [f for f in every if beside in f.constants]
        place = bytes((len(old) + 1,)) + old.encode()
        if len(users) != 1 or users[0].functions or data.count(place, users[0].at, users[0].end) != 1 \
                or old == SELECTOR_CLASS and sum(old in f.constants for f in every) != 1:
            raise Error(f"its {old} is not used as this knows it")
        at = data.index(place, users[0].at) + 1 - main.at
        theirs[at:at + len(old)] = new.encode()


def join_fps_row(data, start=1):
    """The Options > Smash screen's script with our row in it, set to `start` (0 Off, 1 FPS, 2 Details) until the runtime has put it right."""
    header, main, theirs, sizes = taken_in(data, FPS_NAMES)
    if start not in (0, 1, 2):
        raise Error(f"no such choice: {start}")
    if not any(i & 63 == SETTABUP and i >> 23 & K and main.constants[i >> 23 & 0xFF] == "main" for i in main.code) \
            or any(i & 63 == RETURN and i >> 23 != 1 for i in main.code):
        raise Error("it does not leave its main() as this knows it")
    every = functions_of(main)
    two_names(data, main, theirs, FPS_SELECTOR, FPS_FOOTER)
    calls = sorted({str(f.constants[i >> 14 & 0xFF]) for f in every for i in f.code if i & 63 == SELF and i >> 14 & K})
    if not {"setup", "setup_button", "set_focus", "is_cancelled", "get_selected_button_id", "get_decided_button_id", "is_repeated", "terminate_repeat"} <= set(calls):
        raise Error("its selectors and keys are not used as this knows it")
    w = Writer()
    w.code.append(wide(CLOSURE, 0, 0))
    w(VARARG, 1, MULTI)
    w(CALL, 0, MULTI, 1)
    w(GETTABUP, 1, 0, w.k("main"))
    w.code.append(wide(CLOSURE, 2, 1))
    w(SETTABUP, 0, w.k("main"), 2)
    for number, name, field in ((2, FPS_SELECTOR, "new"), (3, FPS_FOOTER, "set_footer_message")):
        w(NEWTABLE, 2)
        w.code.append(wide(CLOSURE, 3, number))
        w(SETTABLE, 2, w.k(field), 3)
        if name == FPS_FOOTER:
            w(SETTABLE, 2, w.k(FPS_ID), w.k(FPS_HELP))
        w(SETTABUP, 0, w.k(name), 2)
    w(RETURN, 0, 1)
    functions = [bytes(theirs), fps_main(1, sizes), fps_selector(start, calls, sizes), fps_footer(sizes)]
    return header + b"\x01" + write_function(w.code, w.constants, [(1, 0)], functions, 0, 4, sizes, data[main.at:main.source_end])


# ---- Options > Sound and Options > Language, less ----------------------------------------------------------------------------
def renamed(data, main, theirs, old, new, beside):
    """In `theirs` (taken_in) the global `old` is changed for `new`, a name as long, in the one function that uses it, which names `beside` too."""
    users = [f for f in functions_of(main) if old in f.constants]
    place = bytes((len(old) + 1,)) + old.encode()
    if len(old) != len(new) or len(users) != 1 or users[0].functions or not set(beside) <= {c for c in users[0].constants if isinstance(c, Str)} \
            or data.count(place, users[0].at, users[0].end) != 1:
        raise Error(f"its {old} is not used as this knows it")
    at = data.index(place, users[0].at) + 1 - main.at
    theirs[at:at + len(old)] = new.encode()


def asked_for(main):
    """The names of all functions the script calls as of:name(...)."""
    asks = [(f, i >> 14 & 0x1FF) for f in functions_of(main) for i in f.code if i & 63 == SELF]
    if any(not c & K for _f, c in asks):
        raise Error("a call in it is not as this knows it")
    return sorted({str(f.constants[c & 0xFF]) for f, c in asks})


def hand_on(w, name):
    """The end of a function that stands in the place of `name`: the same of the game's own (osmash_real), with all that was given."""
    w(GETTABLE, 1, 0, w.k("osmash_real"))
    w(SELF, 1, 1, w.k(name))
    w(VARARG, 3, MULTI)
    w(CALL, 1, MULTI, MULTI)
    w(RETURN, 1, MULTI)


def stand_in(w, calls):
    """Register 1, an object of the game's, given back as a table in its place whose functions are the `calls` (our functions, in their order)."""
    w(NEWTABLE, 2)
    w(SETTABLE, 2, w.k("osmash_real"), 1)
    for i, name in enumerate(calls):
        w.code.append(wide(CLOSURE, 3, i))
        w(SETTABLE, 2, w.k(name), 3)
    w(RETURN, 2, 2)


def with_global(name, make, header, main, theirs, sizes, functions, source):
    """The script whole: a global `name` of ours made by `make` (a writer, into register 0) from our `functions`, then the player's script."""
    w = Writer()
    make(w)
    w(SETTABUP, 0, w.k(name), 0)
    w.code.append(wide(CLOSURE, 0, len(functions)))
    w(VARARG, 1, MULTI)
    w(CALL, 0, MULTI, MULTI)
    w(RETURN, 0, MULTI)
    return header + b"\x01" + write_function(w.code, w.constants, [(1, 0)], [*functions, bytes(theirs)], 0, 4, sizes, source)


def sound_key(name, sizes):
    """A function of the keys the Sound screen's script is given: the game's, but is_pressed, asked for L and R alone, says no."""
    w = Writer()
    if name == "is_pressed":
        w(LOADBOOL, 1, 0, 0)
        w(RETURN, 1, 2)
    else:
        hand_on(w, name)
    return w.dump(1, 4, sizes, [(0, 0)])


def sound_root(name, calls, sizes):
    """SOUND_ROOTS.option_sound_top's get_root_view, which is the game's, and get_virtual_input, the game's keys with ours in their place."""
    w = Writer()
    w(GETTABUP, 1, 0, w.k(ROOTS))
    w(GETTABLE, 1, 1, w.k(SOUND_ROOT))
    w(SELF, 1, 1, w.k(name))
    w(VARARG, 3, MULTI)
    keys = name == "get_virtual_input"
    w(CALL, 1, MULTI, 2 if keys else MULTI)
    if keys:
        stand_in(w, calls)
    else:
        w(RETURN, 1, MULTI)
    return w.dump(1, 4, sizes, [(0, 0)], [sound_key(n, sizes) for n in calls] if keys else [])


def join_sound(data):
    """The Options > Sound screen's script, in which nothing changes the tab any more. It goes with less_sound's layout."""
    header, main, theirs, sizes = taken_in(data, SOUND_NAMES)
    asks = [f for f in functions_of(main) if "is_pressed" in f.constants]
    if len(asks) != 1 or not set(SOUND_TAB_CODE) <= {c for c in asks[0].constants if isinstance(c, Str)}:
        raise Error("its tabs are not changed as this knows it")
    roots = ("get_root_view", "get_virtual_input")
    renamed(data, main, theirs, ROOTS, SOUND_ROOTS, (SOUND_ROOT, *roots))
    calls = asked_for(main)

    def make(w):
        w(NEWTABLE, 0)
        w(NEWTABLE, 1)
        for i, name in enumerate(roots):
            w.code.append(wide(CLOSURE, 2, i))
            w(SETTABLE, 1, w.k(name), 2)
        w(SETTABLE, 0, w.k(SOUND_ROOT), 1)
    return with_global(SOUND_ROOTS, make, header, main, theirs, sizes, [sound_root(n, calls, sizes) for n in roots], data[main.at:main.source_end])


def language_leave_out(panes, sizes):
    """function(ours): the buttons `panes` can be neither picked nor taken and are not seen, and the others close up. Nothing of it when the game's
    language is one of them: the screen opens on that one."""
    w = Writer()
    w(GETTABUP, 1, 0, w.k("current_language"))
    out = []
    for pane in panes:
        w(GETTABLE, 2, 0, w.k(pane))            # (its number, kept by setup_button)
        out.append(leap(w, EQ, 1, 1, 2))
    w(GETTABLE, 3, 0, w.k("osmash_real"))
    for pane in panes:
        w(GETTABLE, 2, 0, w.k(pane))
        none = leap(w, TEST, 2, 0, 0)           # (the game has fewer languages: the script hides that one itself)
        for call in ("set_selectable", "set_decidable"):
            ask(w, 4, 3, "get_button", [2])
            ask(w, 4, 4, call, False, gives=0)
        land(w, none)
    w(GETTABLE, 3, 0, w.k("osmash_view"))
    for pane in panes:
        ask(w, 4, 3, "get_parts", pane)
        ask(w, 4, 4, "set_visible", False, gives=0)
    ask(w, 4, 3, "play_animation", LANGUAGE_LAY, 1.0, gives=0)
    land(w, *out)
    w(RETURN, 0, 1)
    return w.dump(1, 8, sizes, [(0, 0)])


def language_call(name, panes, sizes):
    """A function of the selector the Language screen's script is given: the game's, and first
      setup            the screen kept;
      setup_button     the button's number kept by its pane's name;
      clear_selection  language_leave_out: the script calls it once, after it has set up and shown all its buttons."""
    w, functions = Writer(), []
    if name == "setup":
        w(VARARG, 1, 2)
        w(SETTABLE, 0, w.k("osmash_view"), 1)
    elif name == "setup_button":
        w(VARARG, 1, 3)
        w(SETTABLE, 0, 2, 1)
    elif name == "clear_selection":
        call_safely(w, 1, 0, 0)
        functions.append(language_leave_out(panes, sizes))
    hand_on(w, name)
    return w.dump(1, 5, sizes, [(0, 0)], functions)


def language_panes(missing):
    if not missing or not set(missing) <= set(LANGUAGE_FONTS):
        raise Error(f"no such languages to leave out: {missing}")
    return [LANGUAGE_PANES[k] for k in sorted(missing)]


def join_language(data, missing):
    """The Options > Language screen's script without the languages `missing` (numbers of LANGUAGE_FONTS). It goes with less_language's layout."""
    header, main, theirs, sizes = taken_in(data, LANGUAGE_NAMES)
    panes, calls = language_panes(missing), asked_for(main)
    renamed(data, main, theirs, SELECTOR_CLASS, LANGUAGE_SELECTOR, ("new", "LANGUAGE_NUM", "setup", "setup_button", "clear_selection", "set_visible"))
    if not set(LANGUAGE_CLASS_CALLS) <= set(calls) or sum("clear_selection" in f.constants for f in functions_of(main)) != 1:
        raise Error("its selector is not used as this knows it")
    new = Writer()
    new(GETTABUP, 1, 0, new.k(SELECTOR_CLASS))
    new(SELF, 1, 1, new.k("new"))
    new(VARARG, 3, MULTI)
    new(CALL, 1, MULTI, 2)
    stand_in(new, calls)

    def make(w):
        w(NEWTABLE, 0)
        w.code.append(wide(CLOSURE, 1, 0))
        w(SETTABLE, 0, w.k("new"), 1)
    ours = new.dump(1, 4, sizes, [(0, 0)], [language_call(n, panes, sizes) for n in calls])
    return with_global(LANGUAGE_SELECTOR, make, header, main, theirs, sizes, [ours], data[main.at:main.source_end])


# ---- the row in the layout ----------------------------------------------------------------------------------------------
MENU, ROW, PREVIEW, HEADER = "main_menu", "other_top", "other_top_preview", "main_menu_lct_header_title"
OUR_ROW, OUR_PREVIEW, OUR_HEADER, OUR_BUTTON = "osm_row", "osmash_preview", "osmash_header", "osmash_btn_{}"
INFO = "info/layout.info"
HEADER_ICON, GROUND = "icon_main_menu_02_s^s", "osmash_preview_0^u"


def cstr(data, at):
    end = data.find(b"\0", at)
    return bytes(data[at:end if end >= 0 else len(data)]).decode("utf-8", "replace")


def padded(text):
    raw = text.encode() + b"\0"
    return raw + bytes(-len(raw) % 4)


def sized(sec):
    struct.pack_into("<I", sec, 4, len(sec))
    return sec


def put_name(data, at, new, room=None):
    """The name at `at` replaced where it lies: only by one no longer (what follows it stays where it is)."""
    room = len(cstr(data, at).encode()) if room is None else room
    raw = new.encode()
    if len(raw) > room:
        raise Error(f"no room for the name {new}")
    data[at:at + room] = raw + bytes(room - len(raw))


def put_fixed(data, at, name, width, what):
    """The name in a place of `width` bytes. One that fills it has no closing zero (the game's own group of the menu's panes
    names set_menu_preview_spirits, 24 letters in 24 bytes), so every reader of such a place takes its bytes, not up to a zero."""
    raw = name.encode()
    if len(raw) > width:
        raise Error(f"name too long for {what} ({width} bytes): {name}")
    data[at:at + width] = raw.ljust(width, b"\0")


def put_label(data, pane, name, label):
    """The text pane that begins at `pane` (0, or where a part keeps it: given_to()) shows the message `label`."""
    at = struct.unpack_from("<I", data, pane + 0x80)[0] if data[pane:pane + 4] == b"txt1" and len(data) >= pane + 0x84 else 0
    if not 0x84 <= at < len(data) - pane or not cstr(data, pane + at):
        raise Error(f"the text {name} has no label")
    put_name(data, pane + at, label)


def given_to(part):
    """What a part is given by the layout it lies in: {the pane in it: where in the part's section that begins}, None for one that
    is only placed."""
    if part[:4] != b"prt1":
        raise Error(f"the pane {pane_name(part)} is not a part")
    return {cstr(part[e:e + 24], 0): struct.unpack_from("<I", part, e + 28)[0] or None
            for e in range(0x60, 0x60 + 0x28 * struct.unpack_from("<I", part, 0x54)[0], 0x28)}


class Layout:
    """A .bflyt as its sections, to be changed and written again."""

    def __init__(self, data):
        self.head, self.secs = sections(data)
        self.version = struct.unpack_from("<I", self.head, 8)[0] >> 24

    def write(self):
        body = b"".join(map(bytes, self.secs))
        head = bytearray(self.head)
        struct.pack_into("<I", head, 0x0C, len(head) + len(body))
        struct.pack_into("<H", head, 0x10, len(self.secs))
        return bytes(head) + body

    def one(self, kind):
        found = [i for i, s in enumerate(self.secs) if s[:4] == kind]
        if len(found) != 1:
            raise Error(f"the layout has {len(found)} sections {kind.decode()}")
        return found[0]

    def pane(self, name):
        """(the pane's first section, the one after all that is its own: data and the panes in it)."""
        for i, s in enumerate(self.secs):
            if pane_name(s) == name:
                end, deep = i + 1, 0
                while end < len(self.secs):
                    kind = bytes(self.secs[end][:4])
                    if not deep and (kind == b"pae1" or kind == b"grp1" or kind in PANES):
                        break
                    if kind == b"cnt1" and not deep:
                        break
                    deep += (kind == b"pas1") - (kind == b"pae1")
                    end += 1
                return i, end
        raise Error(f"the layout has no pane {name}")

    def names(self, kind):
        """The names of a list of pictures (txl1) or fonts (fnl1)."""
        s = self.secs[self.one(kind)]
        n = struct.unpack_from("<H", s, 8)[0]
        return [cstr(s, 12 + o) for o in struct.unpack_from(f"<{n}I", s, 12)]

    def set_names(self, kind, names):
        table, text = [], b""
        for n in names:
            table.append(4 * len(names) + len(text))
            text += padded(n)
        head = bytearray(kind + bytes(4)) + struct.pack("<HH", len(names), 0)
        self.secs[self.one(kind)] = sized(head + struct.pack(f"<{len(names)}I", *table) + text)

    def materials(self):
        s = self.secs[self.one(b"mat1")]
        n = struct.unpack_from("<H", s, 8)[0]
        ends = list(struct.unpack_from(f"<{n}I", s, 12)) + [len(s)]
        if ends != sorted(ends):
            raise Error("the layout's materials are not in their order")
        return [bytearray(s[a:b]) for a, b in zip(ends, ends[1:])]

    def set_materials(self, bodies):
        table, at = [], 12 + 4 * len(bodies)
        for b in bodies:
            table.append(at)
            at += len(b)
        head = bytearray(b"mat1" + bytes(4)) + struct.pack("<HH", len(bodies), 0)
        self.secs[self.one(b"mat1")] = sized(head + struct.pack(f"<{len(bodies)}I", *table) + b"".join(bodies))

    def group(self, sec):
        """(where the group's count is, where its panes' names begin, those names)."""
        room = 34 if self.version >= 8 else 24
        count, at = struct.unpack_from("<H", sec, 8 + room)[0], 8 + (room + 5) // 4 * 4
        if at + 24 * count > len(sec):
            raise Error("a group that is not as this knows them")
        return 8 + room, at, [cstr(sec[at + 24 * k:at + 24 * k + 24], 0) for k in range(count)]

    def regroup(self, change):
        """Every group's panes through `change` (a list to a list)."""
        for i, s in enumerate(self.secs):
            if s[:4] != b"grp1":
                continue
            count_at, at, names = self.group(s)
            new = change(names)
            if new == names:
                continue
            body = bytearray(24 * len(new))
            for k, n in enumerate(new):
                put_fixed(body, 24 * k, n, 24, "a group")
            struct.pack_into("<H", s, count_at, len(new))
            self.secs[i] = sized(s[:at] + body + s[at + 24 * len(names):])

    def drop(self, name):
        a, b = self.pane(name)
        del self.secs[a:b]
        self.regroup(lambda names: [n for n in names if n != name])

    def hide(self, name):
        self.secs[self.pane(name)[0]][8] &= 0xFE

    def rename(self, old, new):
        """The layout's own name (lyt1), where it has one."""
        i = self.one(b"lyt1")
        if len(self.secs[i]) > 0x1C and cstr(self.secs[i], 0x1C) == old:
            self.secs[i] = sized(self.secs[i][:0x1C] + padded(new))

    def set_part(self, name, old, new):
        """The part `name` uses the layout `new` in the place of `old`."""
        s = self.secs[self.pane(name)[0]]
        at = 0x60 + 0x28 * struct.unpack_from("<I", s, 0x54)[0] if s[:4] == b"prt1" else len(s)
        if cstr(s, at) != old:
            raise Error(f"the pane {name} does not use the layout {old}")
        put_name(s, at, new)

    def set_label(self, name, label):
        """The text pane shows the message `label`."""
        put_label(self.secs[self.pane(name)[0]], 0, name, label)

    def copy_part(self, old, new, old_layout, new_layout, into=None, seen=False):
        """A part beside `old` with the same place, or last in the pane `into`; in every group `old` is in, not seen until an
        animation shows it, or (seen) as `old` is."""
        a, b = self.pane(old)
        if any(s[:4] == b"pas1" for s in self.secs[a:b]):
            raise Error(f"the part {old} has panes in it")
        more = [bytearray(s) for s in self.secs[a:b]]
        put_fixed(more[0], 12, new, 24, "a pane")
        if not seen:
            more[0][10] = 0                     # (its alpha: the game's own is 0 too while its row is closed)
        at = self.pane(into)[1] - 1 if into else b
        self.secs[at:at] = more
        self.set_part(new, old_layout, new_layout)
        self.group_with(old, new)

    def group_with(self, old, new):
        """`new` after `old` in every group that has it."""
        self.regroup(lambda names: [x for n in names for x in ((n, new) if n == old else (n,))])

    def path(self, name):
        """The panes `name` lies in, from the outermost, and itself."""
        path, last = [], None
        for s in self.secs[:self.pane(name)[0]]:
            if s[:4] == b"pas1":
                path.append(last)
            elif s[:4] == b"pae1":
                path.pop()
            last = pane_name(s) or last
        return path + [name]


def picture_place(material, version):
    """Where a material names its first picture (its number in the layout's list), or None: it has none."""
    flags = struct.unpack_from("<I", material, 28 if version >= 8 else 36)[0]
    if not flags & 3:
        return None
    if version < 8:
        return 40
    kind, colours = material[32], material[33]
    return 32 + (2 + colours + 3) // 4 * 4 + colours * (16 if kind == 1 else 4)


def anim_parts(anim):
    """(the animation as a bytearray, where its pai1 begins)."""
    a = bytearray(anim)
    if a[:4] != b"FLAN":
        raise Error("not an animation (FLAN)")
    o = struct.unpack_from("<H", a, 6)[0]
    for _ in range(struct.unpack_from("<H", a, 0x10)[0]):
        if a[o:o + 4] == b"pai1":
            return a, o
        o += max(8, struct.unpack_from("<I", a, o + 4)[0])
    raise Error("an animation without its keys")


def anim_named(anim, old, new, panes=None):
    """The animation `old` as `new`, moving other panes: {name: name}."""
    a, o = anim_parts(anim)
    raw = old.encode() + b"\0"
    head = struct.unpack_from("<H", a, 6)[0]
    at = a.find(raw, head, o)
    if at < 0:
        raise Error(f"the animation {old} does not say its name")
    put_name(a, at, new)
    count, table = struct.unpack_from("<HI", a, o + 0x0E)
    left = dict(panes or {})
    for c in struct.unpack_from(f"<{count}I", a, o + table):
        was = cstr(a[o + c:o + c + 28], 0)
        if was in left:
            put_fixed(a, o + c, left.pop(was), 28, "an animation")
    if left:
        raise Error(f"the animation {old} does not move " + ", ".join(left))
    return bytes(a)


def anim_picture(anim, names):
    """The animation with other pictures: {name: name}."""
    a, o = anim_parts(anim)
    left = dict(names)
    for p in struct.unpack_from(f"<{struct.unpack_from('<H', a, o + 0x0C)[0]}I", a, o + 0x14):
        was = cstr(a, o + 0x14 + p)
        if was in left:
            put_name(a, o + 0x14 + p, left.pop(was))
    if left:
        raise Error("an animation does not show " + ", ".join(left))
    return bytes(a)


def anim_contents(anim, name, new=None):
    """What the animation does to `name`, pane or material, as it is written there: [bytes], for the name `new`."""
    b, p = anim_parts(anim)
    size, (count, table) = struct.unpack_from("<I", b, p + 4)[0], struct.unpack_from("<HI", b, p + 0x0E)
    offsets = struct.unpack_from(f"<{count}I", b, p + table)
    out = []
    for c in offsets:
        if cstr(b[p + c:p + c + 28], 0) == name:
            out.append(b[p + c:p + min([x for x in offsets if x > c], default=size)])
            put_fixed(out[-1], 0, new or name, 28, "an animation")
    return out


def anim_every(anim):
    """All an animation does, in its order: [(the pane or material, as it is written there)]."""
    b, p = anim_parts(anim)
    size, (count, table) = struct.unpack_from("<I", b, p + 4)[0], struct.unpack_from("<HI", b, p + 0x0E)
    offsets = struct.unpack_from(f"<{count}I", b, p + table)
    return [(cstr(b[p + c:p + c + 28], 0), b[p + c:p + min([x for x in offsets if x > c], default=size)]) for c in offsets]


def shown_as(name, alpha):
    """What an animation does to the pane `name` to have its alpha at `alpha` (one key at frame 0)."""
    key = struct.pack("<BBBBHHI", 0, 16, 2, 0, 1, 0, 12) + struct.pack("<3f", 0.0, alpha, 0.0)
    return bytearray(name.encode().ljust(28, b"\0") + struct.pack("<BBxxI", 1, 0, 36) + b"FLVC" + struct.pack("<B3xI", 1, 12) + key)


def seen_as(name, seen):
    """What an animation does to the pane `name` to have it seen or not (one step at frame 0). One that is not seen is not drawn at all."""
    key = struct.pack("<BBBBHHI", 0, 0, 1, 0, 1, 0, 12) + struct.pack("<fHH", 0.0, seen, 0)
    return bytearray(name.encode().ljust(28, b"\0") + struct.pack("<BBxxI", 1, 0, 36) + b"FLVI" + struct.pack("<B3xI", 1, 12) + key)


def seen_once_begun(name):
    """What an animation does to the pane `name` to have it seen from its second frame on: played backwards it ends with the pane not seen."""
    key = struct.pack("<BBBBHHI", 0, 0, 1, 0, 2, 0, 12) + struct.pack("<fHHfHH", 0.0, 0, 0, 1.0, 1, 0)
    return bytearray(name.encode().ljust(28, b"\0") + struct.pack("<BBxxI", 1, 0, 36) + b"FLVI" + struct.pack("<B3xI", 1, 12) + key)


def anim_with(anim, more):
    """The animation with `more` (anim_contents, shown_as) too."""
    if not more:
        return anim
    a, o = anim_parts(anim)
    size, (pictures, count, table) = struct.unpack_from("<I", a, o + 4)[0], struct.unpack_from("<HHI", a, o + 0x0C)
    own = list(struct.unpack_from(f"<{count}I", a, o + table))
    if own and min(own) < table + 4 * count or size % 4:
        raise Error("an animation that is not as this knows it")
    pai, grow = bytearray(a[o:o + size]), 4 * len(more)
    for k in range(pictures):
        at = struct.unpack_from("<I", pai, 0x14 + 4 * k)[0]
        struct.pack_into("<I", pai, 0x14 + 4 * k, at + (grow if 0x14 + at >= table else 0))
    own = [c + grow for c in own]
    tail = b""
    for m in more:
        own.append(size + grow + len(tail))
        tail += m
    pai = pai[:table] + struct.pack(f"<{len(own)}I", *own) + pai[table + 4 * count:] + tail
    struct.pack_into("<H", pai, 0x0E, len(own))
    a[o:o + size] = sized(pai)
    struct.pack_into("<I", a, 0x0C, len(a))
    return bytes(a)


def anim_of(anim, contents):
    """The animation doing `contents` (anim_contents, laid) and nothing of what it did."""
    a, o = anim_parts(anim)
    size, (pictures, count, table) = struct.unpack_from("<I", a, o + 4)[0], struct.unpack_from("<HHI", a, o + 0x0C)
    if pictures or not count or min(struct.unpack_from(f"<{count}I", a, o + table)) < table + 4 * count:
        raise Error("an animation that is not as this knows it")
    pai, at, places = bytearray(a[o:o + table]), table + 4 * len(contents), []
    for c in contents:
        places.append(at)
        at += len(c)
    struct.pack_into("<H", pai, 0x0E, len(contents))
    a[o:o + size] = sized(pai + struct.pack(f"<{len(places)}I", *places) + b"".join(contents))
    struct.pack_into("<I", a, 0x0C, len(a))
    return bytes(a)


def anim_for(anim, old, new, group):
    """The animation `old` as `new` for the panes of `group`, its name and its keys alone: whatever else the file has goes."""
    a = bytearray(anim_named(anim, old, new))
    at, parts = struct.unpack_from("<H", a, 6)[0], []
    for _ in range(struct.unpack_from("<H", a, 0x10)[0]):
        size = max(8, struct.unpack_from("<I", a, at + 4)[0])
        if a[at:at + 4] in (b"pat1", b"pai1"):
            parts.append(a[at:at + size])
        at += size
    if [bytes(p[:4]) for p in parts] != [b"pat1", b"pai1"]:
        raise Error(f"the animation {old} is not as this knows it")
    many, groups = struct.unpack_from("<H", parts[0], 10)[0], struct.unpack_from("<I", parts[0], 16)[0]
    if not many or not groups or groups + 28 * many > len(parts[0]):
        raise Error(f"the animation {old} is for no group")
    put_fixed(parts[0], groups, group, 24, "an animation's group")
    out = a[:struct.unpack_from("<H", a, 6)[0]] + parts[0] + parts[1]
    struct.pack_into("<I", out, 0x0C, len(out))
    struct.pack_into("<H", out, 0x10, 2)
    return bytes(out)


def placed(name, x, y, scale, shown=False):
    """What an arrangement does to the pane `name`: where it lies, how large it is, and (shown) that it is seen."""
    keys = [struct.pack("<BBBBHHI3f", 0, target, 2, 0, 1, 0, 12, 0.0, value, 0.0) for target, value in ((0, x), (1, y), (6, scale), (7, scale))]
    place = b"FLPA" + struct.pack("<B3x4I", 4, *(24 + 24 * k for k in range(4))) + b"".join(keys)
    more = bytes(seen_as(name, True)[36:]) if shown else b""
    head = struct.pack("<BBxx", 1 + shown, 0) + struct.pack(f"<{1 + shown}I", *((36 + 4 * shown, 40 + len(place)) if shown else (36,)))
    return name.encode().ljust(28, b"\0") + head + place + more


def laid(content, name, y, scale):
    """What an arrangement does to a pane (`content`: anim_contents'), for the pane `name`, lying at the height `y` and `scale` as large;
    all else it does stays."""
    tags = sorted(struct.unpack_from(f"<{content[28]}I", content, 32))
    parts = [bytes(content[a:b]) for a, b in zip(tags, tags[1:] + [len(content)])]
    keys = b"".join(struct.pack("<BBBBHHI3f", 0, target, 2, 0, 1, 0, 12, 0.0, value, 0.0) for target, value in ((1, y), (6, scale), (7, scale)))
    place = b"FLPA" + struct.pack("<B3x3I", 3, 20, 44, 68) + keys
    parts = [place if p[:4] == b"FLPA" else p for p in parts]
    out, at = bytearray(content[:32]), 32 + 4 * len(parts)
    put_fixed(out, 0, name, 28, "an animation")
    for p in parts:
        out += struct.pack("<I", at)
        at += len(p)
    return bytes(out) + b"".join(parts)


def place_keys(anim):
    """(the animation as a bytearray, where it puts panes (FLPA): {(pane, target): [where each key's (frame, value, slope)
    lies], none for one that goes in steps}). The targets: 0 to 2 the place, 3 to 5 the turns, 6 and 7 the scale, 8 and 9 the size."""
    a, o = anim_parts(anim)
    count, table = struct.unpack_from("<HI", a, o + 0x0E)
    out = {}
    for c in struct.unpack_from(f"<{count}I", a, o + table):
        c += o
        for t in struct.unpack_from(f"<{a[c + 28]}I", a, c + 32):
            t += c
            if a[t:t + 4] != b"FLPA":
                continue
            for k in struct.unpack_from(f"<{a[t + 4]}I", a, t + 8):
                k += t
                many, at = struct.unpack_from("<HxxI", a, k + 4)
                out[cstr(a[c:c + 28], 0), a[k + 1]] = [k + at + 12 * j for j in range(many)] if a[k + 2] == 2 else []
    return a, out


def anim_moved(anim, change):
    """The animation with the menu itself (menu_anim) moved otherwise. change: {target: what each value is multiplied by},
    None: no movement, all is from the first frame where it is at the last."""
    a, keys = place_keys(anim)
    for (pane, target), places in keys.items():
        if pane != MOVED or not places:
            continue
        last = struct.unpack_from("<f", a, places[-1] + 4)[0]
        for at in places:
            _frame, value, slope = struct.unpack_from("<3f", a, at)
            by = 0.0 if change is None else change.get(target, 1.0)
            struct.pack_into("<2f", a, at + 4, last if change is None else value * by, slope * by)
    return bytes(a)


# ---- the row's colour ---------------------------------------------------------------------------------------------------------
# The hue of the launcher's dark plates (OpenSmash.Avalonia/Visuals/SmashLook.cs Slate: 46, 58, 66), 1.8 times as light at the
# top of the screen and 2.1 times at the bottom. As dark as it is there, the menu's buttons were lost on it (1.3 to 1.5 : 1, as
# WCAG counts it, by their colours in a picture of the row). On these each stands out by 3 : 1 where it lies (Replays 3.0, the
# middle row 3.2, the lowest 3.1), a white letter by 4.5 or more, the yellow cursor by about 4.2 or more.
ROW_TOP, ROW_BOTTOM = (83, 104, 119), (97, 122, 139)
SHOP_GROUND, OUR_GROUND = "online_bg", "osmash_bg"
TILE_GROUND, TILE_BUTTON = "set_parts_bg_eshop", "set_parts_btn_eshop"
CENTER, TILE_CURSOR = "main_menu_lct_center_00", ("eshop_crs", "eshop_glow")
CORNERS, MATERIAL = 0x54, 0x64                  # (in a picture's pane: its corners' colours, its material)
TILE_FRAME, OUR_FRAME = "frame", "osmash_tile_frame{}"
# The picked tile's rim is three windows: one in the tile's colour and two lights that run over it. Games & More's has the same three.
TILE_RIM, THEIR_RIM = "echop_crs_square_01", "other_crs_square_01"
# The name in the bubble: the plates' hue as dark as they are. On the bubble (231, 231, 231 in a picture of the menu) it stands out by
# 9.4 : 1, as WCAG counts it; the shop's brown (122, 60, 8) by 6.9.
TILE_NAME, NAME_COLOUR = "txt_eshop", (46, 58, 66)
NOT_KNOWN = (Error, struct.error, IndexError, ValueError)


def light(value):
    """A colour's channel (0 to 255, as on the screen) as the layouts keep it: the light it gives, 0.0 to 1.0. Found by the
    animations' keys for a button's text that is not picked: Mods' is 141, 156, 255 there and 196, 205, 255 on the screen."""
    v = value / 255
    return v / 12.92 if v <= 0.04045 else ((v + 0.055) / 1.055) ** 2.4


HUE = tuple(light(v) / light(max(ROW_BOTTOM)) for v in ROW_BOTTOM)


def in_our_hue(colour):
    """A colour (r, g, b) in the row's hue, as bright and as pale as it was: white stays white, orange is a bright slate."""
    most = max(colour)
    pale = min(colour) / most if most > 0 else 1.0
    return [most * (pale + (1 - pale) * h) for h in HUE]


BRIGHT = (0.2126, 0.7152, 0.0722)               # (how much of a white's brightness is each channel's)


def as_light(colour):
    """A colour in the row's hue (in_our_hue) that is as bright to the eye as it was, not only as strong in its strongest channel:
    orange becomes a middle slate, not a pale blue. A white and a grey stay."""
    got = in_our_hue(colour)
    was, now = (sum(k * v for k, v in zip(BRIGHT, c)) for c in (colour, got))
    return [min(1.0, v * was / now) for v in got] if now > 0 else got


def pixel_as_light(colour):
    """as_light for a picture's pixel (0 to 255 a channel, as on the screen)."""
    return [min(255, round(255 * (v * 12.92 if v <= 0.0031308 else 1.055 * v ** (1 / 2.4) - 0.055))) for v in as_light([light(c) for c in colour])]


def material_colours(material, version):
    """(where a material's first two colours lie, bytes each): what its picture's black and white are drawn as, in the order the
    layouts before version 8 have them. One of a later version may have fewer."""
    if version < 8:
        return (28, 32), 4
    kind, colours = material[32], material[33]
    size, at = 16 if kind == 1 else 4, 32 + (2 + colours + 3) // 4 * 4
    if kind > 1 or at + colours * size > len(material):
        raise Error("a material whose colours are not as this knows them")
    return tuple(at + size * k for k in range(min(colours, 2))), size


def colours_scale(bodies, version):
    """What a full channel is in materials that keep their colours as fractions: 1, or 255 where any goes past 1."""
    most = 0.0
    for m in bodies:
        places, size = material_colours(m, version)
        if size == 16:
            most = max([most] + [v for at in places for v in struct.unpack_from("<4f", m, at)])
    return 255.0 if most > 1.5 else 1.0


def paint(data, at, change, scale=None):
    """The colour at `at` through `change` ((r, g, b) of 0.0 to 1.0 to the same), its alpha as it is. scale: it is kept as
    fractions (floats), a full channel being that; None: as bytes."""
    if scale:
        got = change([v / scale for v in struct.unpack_from("<3f", data, at)])
        struct.pack_into("<3f", data, at, *(v * scale for v in got))
    else:
        data[at:at + 3] = bytes(min(255, max(0, round(255 * v))) for v in change([v / 255 for v in data[at:at + 3]]))


def coloured_by(sec, at=0):
    """(where the colours of the corners lie, where the numbers of the materials) of the pane that begins at `at` in the section: a
    picture, a text (a colour for its top and one for its foot) or a window (its middle's four corners; the middle's material, then
    the frame's). A window: public layout editors' documentation, as the parts'."""
    kind = bytes(sec[at:at + 4])
    if kind == b"pic1":
        corners, numbers = [at + CORNERS + 4 * k for k in range(4)], [at + MATERIAL]
    elif kind == b"txt1":
        corners, numbers = [at + 0x68, at + 0x6C], [at + 0x58]
    elif kind == b"wnd1" and len(sec) >= at + 0x70:
        middle, frames = struct.unpack_from("<2I", sec, at + 0x68)
        corners = [at + middle + 4 * k for k in range(4)]
        numbers = [at + middle + 16] + [at + o for o in struct.unpack_from(f"<{sec[at + 0x64]}I", sec, at + frames)]
    else:
        raise Error(f"the pane {pane_name(sec)} has no colours this knows")
    if min(corners + numbers) < at + 0x54 or max(corners) + 4 > len(sec) or max(numbers) + 2 > len(sec):
        raise Error(f"the pane {pane_name(sec)} is not as this knows it")
    return corners, numbers


def materials_of(layout, sec, at=0):
    """The materials (their bytes) of a pane coloured_by() knows."""
    bodies, numbers = layout.materials(), [struct.unpack_from("<H", sec, p)[0] for p in coloured_by(sec, at)[1]]
    if max(numbers) >= len(bodies):
        raise Error("a picture without its material")
    return [bodies[n] for n in numbers]


def painted(layout, panes, corners, change):
    """Pictures, texts and windows of the layout in other colours: each gets materials of its own, copies of those it had under the
    same names (an animation finds it by that), as others may use those too. panes: [(section, where in it the pane begins)];
    corners(k), change: what paint() does to corner k and to the two colours of a material."""
    bodies, version, made, plan = layout.materials(), layout.version, [], []
    scale = colours_scale(bodies, version)
    for sec, at in panes:
        places, numbers = coloured_by(sec, at)
        own = {}
        for place, body in zip(numbers, materials_of(layout, sec, at)):
            number = struct.unpack_from("<H", sec, place)[0]
            if number not in own:
                own[number] = len(bodies) + len(made)
                made.append(bytearray(body))
                where, size = material_colours(made[-1], version)
                for p in where:
                    paint(made[-1], p, change, scale if size == 16 else None)
            plan.append((sec, place, own[number]))
        plan += [(sec, place, corners(k)) for k, place in enumerate(places)]
    for sec, place, what in plan:               # (from here on nothing is refused: a layout is done whole or not at all)
        if callable(what):
            paint(sec, place, what)
        else:
            struct.pack_into("<H", sec, place, what)
    layout.set_materials(bodies + made)


def one_colour(layout, sec, colour):
    """A text or a window all in `colour` (0 to 255, as on the screen), whichever of its colours made it what it was: the materials have
    it, for black and white alike, and the corners are white (own_ground does the same)."""
    full, white = [light(v) for v in colour], [1.0] * 3
    if any(len(material_colours(m, layout.version)[0]) < 2 for m in materials_of(layout, sec)):
        full, white = white, full               # (a material without both colours can't say which it has)
    painted(layout, [(sec, 0)], lambda _k: lambda _was: white, lambda _was: full)


def own_ground(data):
    """The shop's background (SHOP_GROUND) in our colour. It is white sheets under a pattern: a sheet is all ours, from ROW_TOP at
    the screen's upper edge to ROW_BOTTOM at its lower one, whichever of its colours made it orange; the pattern keeps its
    strength in our hue. The colour is the material's, for black and white alike (the sheet's picture is white), and the corners
    only darken it: that the corners too are kept as light is taken from how the materials are, not seen."""
    b = Layout(data)
    b.rename(SHOP_GROUND, OUR_GROUND)
    names, bodies = b.names(b"txl1"), b.materials()
    sheets, pattern = [], []
    for s in b.secs:
        if s[:4] != b"pic1":
            continue
        number = struct.unpack_from("<H", s, MATERIAL)[0]
        place = picture_place(bodies[number], b.version) if number < len(bodies) else None
        shown = names[struct.unpack_from("<H", bodies[number], place)[0]] if place is not None else ""
        (sheets if not shown or shown.startswith("com_white") else pattern).append((s, 0))
    if not sheets:
        raise Error(f"the background {SHOP_GROUND} has no plain sheet")
    full = [light(v) for v in ROW_BOTTOM]
    dark = sum(light(t) / light(v) for t, v in zip(ROW_TOP, ROW_BOTTOM)) / 3
    for s, at in sheets:
        y, half = struct.unpack_from("<f", s, 48)[0], struct.unpack_from("<f", s, 80)[0] / 2 * abs(struct.unpack_from("<f", s, 72)[0])

        # (a material without both colours can't say which it has: the corners then have all of it)
        whole = len(material_colours(bodies[struct.unpack_from("<H", s, MATERIAL)[0]], b.version)[0]) == 2
        inside, corner_full = (full, [1.0] * 3) if whole else ([1.0] * 3, full)

        def corner(k):                          # (the upper two first; sheets above and below the screen go on in its edge's colour)
            down = min(1.0, max(0.0, 0.5 - (y + (half if k < 2 else -half)) / 1080))
            return lambda _was: [v * (dark + (1 - dark) * down) for v in corner_full]
        painted(b, [(s, at)], corner, lambda _was: inside)
    painted(b, pattern, lambda _k: in_our_hue, in_our_hue)
    return b.write()


def part_pictures(menu, name):
    """The pictures the part `name` is given by the layout it lies in, as painted() takes them."""
    s = menu.secs[menu.pane(name)[0]]
    if s[:4] != b"prt1":
        raise Error(f"the pane {name} is not a part")
    given = [struct.unpack_from("<I", s, 0x60 + 0x28 * k + 28)[0] for k in range(struct.unpack_from("<I", s, 0x54)[0])]
    return [(s, at) for at in given if at and s[at:at + 4] == b"pic1"]


def own_frame(menu, textures, add):
    """Our tile's thin frame in our hue. Its picture is orange in itself, so no colour of a pane or a material reaches it: ours is a
    copy of the picture, made anew."""
    sec = menu.secs[menu.pane(TILE_BUTTON)[0]]
    at = given_to(sec).get(TILE_FRAME)
    bodies, names = menu.materials(), menu.names(b"txl1")
    number = struct.unpack_from("<H", sec, at + MATERIAL)[0] if at and sec[at:at + 4] == b"pic1" else len(bodies)
    place = picture_place(bodies[number], menu.version) if number < len(bodies) else None
    if place is None:
        raise Error(f"the pane {TILE_BUTTON} is not given a picture {TILE_FRAME}")
    was = names[struct.unpack_from("<H", bodies[number], place)[0]]
    ours = OUR_FRAME.format(was[was.rfind("^"):] if "^" in was else "")
    add(ours, was, mb.recoloured(textures, was, pixel_as_light))
    body = bytearray(bodies[number])
    struct.pack_into("<H", body, place, len(names))
    struct.pack_into("<H", sec, at + MATERIAL, len(bodies))
    menu.set_materials(bodies + [body])
    menu.set_names(b"txl1", names + [ours])


def own_rim(center):
    """The rim around our picked tile in the row's colour. The lights that run over it are the same in every tile where they are as
    Games & More's: those stay, and one of another colour follows in our hue."""
    ours, theirs = ([s for s in center.secs[slice(*center.pane(name))] if s[:4] == b"wnd1"] if any(pane_name(s) == name for s in center.secs) else []
                    for name in (TILE_RIM, THEIR_RIM))
    if not ours:
        raise Error(f"the pane {TILE_RIM} has no windows")

    def look(sec):
        bodies = materials_of(center, sec)
        places = [material_colours(m, center.version) for m in bodies]
        return [bytes(sec[p:p + 3]) for p in coloured_by(sec)[0]], [bytes(m[p:p + size // 4 * 3]) for m, (where, size) in zip(bodies, places) for p in where]
    lights = [s for k, s in enumerate(ours) if k and (len(theirs) != len(ours) or look(s) != look(theirs[k]))]
    one_colour(center, ours[0], ROW_BOTTOM)
    painted(center, [(s, 0) for s in lights], lambda _k: as_light, as_light)


def own_colour(f, menu, tell, textures=None, add=None):
    """Our tile and what is behind our row in the row's colour; as they were, and said why, where that can't be done. The tile's
    icon, its glow, its frame and its cursor are the shop's orange, and the zoom goes right through them: they follow. textures, add:
    the layout's pictures and what takes a new one (name, the one it is made after, its bytes); without them the frame stays."""
    try:
        menu.set_part(TILE_GROUND, SHOP_GROUND, SHOP_GROUND)   # (only asks: it uses the one this copies)
        body = own_ground(f.get(f"blyt/{SHOP_GROUND}.bflyt"))
        anims = f.anims(SHOP_GROUND)
        f.list_copy(SHOP_GROUND, OUR_GROUND, anims)
        f.put(f"blyt/{OUR_GROUND}.bflyt", body)
        for anim in anims:
            f.put(f"anim/{OUR_GROUND}_{anim}.bflan", f.anim(SHOP_GROUND, anim))
        menu.set_part(TILE_GROUND, SHOP_GROUND, OUR_GROUND)
    except NOT_KNOWN as e:
        tell(f"its tile's background stays the shop's ({e})")
        return
    tell("its tile's background has a colour of its own (%02x%02x%02x to %02x%02x%02x)" % (*ROW_TOP, *ROW_BOTTOM))
    try:
        painted(menu, part_pictures(menu, TILE_BUTTON), lambda _k: in_our_hue, in_our_hue)
    except NOT_KNOWN as e:
        tell(f"its tile's icon keeps the shop's tint ({e})")
    if add:
        try:
            own_frame(menu, textures, add)
        except NOT_KNOWN as e:
            tell(f"its tile's frame keeps the shop's orange ({e})")
    try:
        center = f.layout(CENTER)
        painted(center, [(center.secs[center.pane(name)[0]], 0) for name in TILE_CURSOR], lambda _k: in_our_hue, in_our_hue)
    except NOT_KNOWN as e:
        tell(f"its tile's cursor keeps the shop's tint ({e})")
        return
    for what, paint_it in (("the rim of its tile's cursor", own_rim), ("its name", lambda c: one_colour(c, c.secs[c.pane(TILE_NAME)[0]], NAME_COLOUR))):
        try:
            paint_it(center)
        except NOT_KNOWN as e:
            tell(f"{what} keeps the shop's orange ({e})")
    f.put(f"blyt/{CENTER}.bflyt", center.write())


class Files:
    """The layout archive's files: layouts, their animations (named after them) and layout.info, which lists both: names
    with a zero after each, a layout's own first, then its animations', then an empty one."""

    def __init__(self, arc):
        self.files = sarc_read(arc)
        self.at = {name: i for i, (name, _b, _a) in enumerate(self.files)}
        self.layouts = {n[5:-6] for n in self.at if n.startswith("blyt/") and n.endswith(".bflyt")}
        if INFO not in self.at:
            raise Error(f"the layout archive has no {INFO}")

    def get(self, path):
        if path not in self.at:
            raise Error(f"the layout archive has no {path}")
        return self.files[self.at[path]][1]

    def put(self, path, body):
        if path in self.at:
            self.files[self.at[path]] = (path, body, self.files[self.at[path]][2])
        else:
            self.at[path] = len(self.files)
            self.files.append((path, body, 16))

    def layout(self, name):
        return Layout(self.get(f"blyt/{name}.bflyt"))

    def anims(self, layout):
        """The names of a layout's animations (a file is the longest layout's name its own begins with)."""
        out = []
        for path in self.at:
            stem = path[5:-6]
            if path.startswith("anim/") and path.endswith(".bflan") and stem.startswith(layout + "_") \
                    and max((n for n in self.layouts if stem.startswith(n + "_")), key=len) == layout:
                out.append(stem[len(layout) + 1:])
        return sorted(out)

    def anim(self, layout, name):
        return self.get(f"anim/{layout}_{name}.bflan")

    def listed(self, layout):
        """(layout.info's names, where `layout`'s animations begin and end there; None: it is not listed)."""
        names = self.get(INFO).split(b"\0")
        for i, n in enumerate(names):
            if n in (layout.encode(), layout.encode() + b".bflyt"):
                end = names.index(b"", i) if b"" in names[i:] else len(names)
                anims = {a.encode() for a in self.anims(layout)}
                if not set(names[i + 1:end]) <= anims or anims and end == i + 1:
                    raise Error(f"{INFO} does not list {layout}'s animations after its name")
                return names, i + 1, end
        return names, None, None

    def list_copy(self, old, new, anims):
        """`new` listed after `old`, with its animations; not when `old` is not listed and has none."""
        names, start, end = self.listed(old)
        if start is None:
            if anims:
                raise Error(f"{INFO} does not list {old}")
            return
        name = names[start - 1].replace(old.encode(), new.encode())
        names[end + 1:end + 1] = [name, *(a.encode() for a in anims), b""]
        self.put(INFO, b"\0".join(names))

    def list_alone(self, after, new):
        """`new`, a layout without animations, listed after `after` and what is listed with that (it may be more than there are files:
        the game lists an animation of com_btn_keyhelp_04 that its archives do not have)."""
        names = self.get(INFO).split(b"\0")
        if after.encode() not in names or b"" not in names[names.index(after.encode()):]:
            raise Error(f"{INFO} does not list {after}")
        end = names.index(b"", names.index(after.encode()))
        names[end + 1:end + 1] = [new.encode(), b""]
        self.put(INFO, b"\0".join(names))

    def list_new_anim(self, layout, new):
        """`new` listed as the last of `layout`'s animations."""
        names, _start, end = self.listed(layout)
        if end is None:
            raise Error(f"{INFO} does not list {layout}")
        names.insert(end, new.encode())
        self.put(INFO, b"\0".join(names))

    def list_anim(self, old, new):
        names = self.get(INFO).split(b"\0")
        if old.encode() not in names:
            raise Error(f"{INFO} does not list {old}")
        names.insert(names.index(old.encode()) + 1, new.encode())
        self.put(INFO, b"\0".join(names))


MOVED, THEIR_PLACE, OUR_PLACE = "menu_anim", "null_menu_other", "null_menu_osmash"
THEIR_BUTTON, OUR_TILE, OUR_TILE_BUTTON = "null_btn_other", "mask_eshop", "null_btn_eshop"
OPEN, CLOSE = ("appear_other_top", "appear_osmash"), ("disappear_other_top", "disappear_osmash")


def own_place(menu, opening, closing, coming):
    """The row's own place in the menu, in the middle of our button's tile, and the zoom that goes there:
    (its pane's (x, y, z, turn, scale) beside the tile's button, {target: factor} for anim_moved, the tile's middle).

    At the zoom's end the game has turned and moved the menu so that the pane its row lies in is upright in the middle of the
    screen. As a point of the plane (a complex number) that pane is at b with the size and turn a, and the menu's movement takes
    any p to t + r p. Ours is at another place c, so it needs t + r b - c to come to the same place on the screen, at the
    same depth, which is all of the size. Without r: the game turns this tile as it comes near, but ours is
    the smallest and a turned screen could look past its edges. The pane has the turn a r instead, which is none.
    coming: the animation the menu comes in with, which leaves the tiles where they are to be."""
    arrives, came = place_keys(coming) if coming else (b"", {})

    def last(data, places, first=False):
        if not places:
            raise Error("a pane of the menu moves in steps")
        return struct.unpack_from("<f", data, places[0 if first else -1] + 4)[0]

    def own(name):
        v = list(struct.unpack_from("<8f", menu.secs[menu.pane(name)[0]], 44))
        for k in range(8):
            if (name, k) in came:
                v[k] = last(arrives, came[name, k])
        if max(abs(v[3]), abs(v[4])) > 0.01 or abs(v[6] - v[7]) > 0.001 or v[6] <= 0:
            raise Error(f"the pane {name} is turned or stretched in a way this does not know")
        return complex(v[0], v[1]), v[2], cmath.rect(v[6], math.radians(v[5]))

    def within(name):
        path = menu.path(name)
        if MOVED not in path:
            raise Error(f"the pane {name} does not lie in {MOVED}")
        b, z, a = 0j, 0.0, 1 + 0j
        for pane in path[path.index(MOVED) + 1:]:
            place, deep, turn = own(pane)
            b, z, a = b + a * place, z + deep, a * turn
        return b, z, a

    (opened, open_keys), (closed, close_keys) = place_keys(opening), place_keys(closing)
    end = [last(opened, open_keys[MOVED, k]) if (MOVED, k) in open_keys else 0.0 for k in range(6)]
    begin = [last(closed, close_keys[MOVED, k], True) if (MOVED, k) in close_keys else 0.0 for k in range(6)]
    if max(abs(x - y) for x, y in zip(end, begin)) > 0.5 or max(abs(end[3]), abs(end[4])) > 0.01 or min(abs(end[0]), abs(end[1])) < 1 \
            or any((MOVED, k) in keys for k in (6, 7) for keys in (open_keys, close_keys)):
        raise Error("the zoom to Games & More is not as this knows it")
    if not (anim_contents(opening, THEIR_BUTTON) and anim_contents(closing, THEIR_BUTTON)):
        raise Error("the zoom to Games & More leaves its button as it is")
    r = cmath.rect(1, math.radians(end[5]))
    b, z, a = within(THEIR_PLACE)
    c, _z, _a2 = within(OUR_TILE)
    tile = menu.path(OUR_TILE)[-2]
    if menu.path(OUR_TILE_BUTTON)[-2] != tile:
        raise Error(f"{OUR_TILE_BUTTON} does not lie beside {OUR_TILE}")
    tile_b, tile_z, tile_a = within(tile)
    to = complex(end[0], end[1]) + r * b - c
    place, turned = (c - tile_b) / tile_a, a * r / tile_a
    return (place.real, place.imag, z - tile_z, math.degrees(cmath.phase(turned)), abs(turned)), {0: to.real / end[0], 1: to.imag / end[1], 5: 0.0}, c


def five_places(f, row, tell):
    """The row's four smaller tiles where PLACES says, larger than the game's, as two of its buttons are gone from between them. Where the
    game's are not as this knows them (a mod's layout) they stay where they are, with gaps, and why is told."""
    try:
        still_panes(f, ROW, PLACES)
        secs = {pane: row.secs[row.pane(pane)[0]] for pane in PLACES}
        for pane, ((x, y, scale), _ours) in PLACES.items():
            was = struct.unpack_from("<2f", secs[pane], 44) + struct.unpack_from("<2f", secs[pane], 68)
            if max(abs(a - b) for a, b in zip(was, (x, y))) > 1 or max(abs(v - scale) for v in was[2:]) > 0.01:
                raise Error(f"the pane {pane} lies at ({was[0]:.0f}, {was[1]:.0f}) with the size {was[2]:.2f}, not at ({x}, {y})")
    except NOT_KNOWN as e:
        tell(f"its tiles stay in the places of the game's own, with gaps ({e})")
        return
    for pane, (_theirs, (x, y, scale)) in PLACES.items():
        struct.pack_into("<2f", secs[pane], 44, x, y)
        struct.pack_into("<2f", secs[pane], 68, scale, scale)


def add_row(arc, pictures=True, tell=lambda text: None):
    """The main menu's layout archive with OpenSmash's row beside Games & More's. pictures: with ours, else the game's; tell:
    takes a line for the log on what differs from one layout to another."""
    f = Files(arc)
    new = []                                    # (mb.add_pictures': name, the one it is made after, its bytes)
    textures = bytearray(f.get(mb.TEXTURES)) if pictures else None

    def picture(name, like, number, large=False, place=0):
        if pictures:
            new.append((name, like, mb.picture_like(textures, like, number, large, place=place)))
        return name if pictures else like

    # the buttons
    row = f.layout(ROW)
    row.rename(ROW, OUR_ROW)
    for pane in NOT_OURS:
        row.drop(pane)
    for pane in ("txt_play", "txt_edit"):
        row.hide(pane)
    five_places(f, row, tell)
    for n, (_slot, pane, part, _preview, label, _text, _help, entry) in enumerate(ENTRIES, 1):
        ours = OUR_BUTTON.format(n)
        row.set_part(pane, part, ours)
        b = f.layout(part)
        b.rename(part, ours)
        icons, names = {}, b.names(b"txl1")
        for name in names:
            if "_icon_o" in name:               # (.._icon_off^s and .._icon_on^u, whatever the layout's own number)
                icons[name] = picture(f"osmash_icon_{n}_{name.partition('_icon_')[2]}", name, entry)
        if len(icons) != 2:
            raise Error(f"the layout {part} does not have two icons")
        b.set_names(b"txl1", [icons.get(name, name) for name in names])
        panes = {pane_name(s) for s in b.secs}
        shown = [p for p in ("txt", "txt_other") if p in panes]
        if len(shown) != 1:
            raise Error(f"the layout {part} does not have one text")
        b.set_label(shown[0], f"mnu_osm_{label}")
        if "nul_txt_jp" in panes:               # (the text for Japan and the one for elsewhere: ours has the second alone)
            b.hide("nul_txt_jp")
            other = b.secs[b.pane("nul_txt_other")[0]]
            other[8] |= 1
            other[10] = 255
        if "set_pats_btn_key_help" in panes:    # ("Y Help": there is none)
            b.hide("set_pats_btn_key_help")
        f.put(f"blyt/{ours}.bflyt", b.write())
        for anim in f.anims(part):
            f.put(f"anim/{ours}_{anim}.bflan", f.anim(part, anim))
        f.list_copy(part, ours, f.anims(part))
    f.put(f"blyt/{OUR_ROW}.bflyt", row.write())
    f.list_copy(ROW, OUR_ROW, f.anims(ROW))

    # the large picture at the left
    game = "other_top_preview_{}^u"
    p = f.layout(PREVIEW)
    p.rename(PREVIEW, OUR_PREVIEW)
    names, bodies = p.names(b"txl1"), p.materials()
    ground, shown = (struct.unpack_from("<H", p.secs[p.pane(n)[0]], 0x54 + 16)[0] for n in ("bg_00", "preview"))
    if ground == shown or max(ground, shown) >= len(bodies) or None in (picture_place(bodies[ground], p.version), picture_place(bodies[shown], p.version)):
        raise Error("the preview's two pictures are not two")
    first = picture("osmash_preview_1^u", game.format(ENTRIES[0][3]), ENTRIES[0][7], True, 1)
    for material, name in ((ground, picture(GROUND, game.format(ENTRIES[0][3]), 0, True)), (shown, first)):
        if name not in names:
            names.append(name)
        struct.pack_into("<H", bodies[material], picture_place(bodies[material], p.version), names.index(name))
    p.set_names(b"txl1", names)
    p.set_materials(bodies)
    f.put(f"blyt/{OUR_PREVIEW}.bflyt", p.write())
    f.put(f"anim/{OUR_PREVIEW}_anim_in.bflan", f.anim(PREVIEW, "anim_in"))
    for n, (_slot, _pane, _part, preview, _label, _text, _help, entry) in enumerate(ENTRIES, 1):
        like = game.format(preview)
        name = first if n == 1 else picture(f"osmash_preview_{n}^u", like, entry, True, n)
        anim = anim_named(f.anim(PREVIEW, f"select_{preview}"), f"select_{preview}", f"select_{n}")
        f.put(f"anim/{OUR_PREVIEW}_select_{n}.bflan", anim_picture(anim, {like: name}) if name != like else anim)
    f.list_copy(PREVIEW, OUR_PREVIEW, ["anim_in"] + [f"select_{n}" for n in range(1, len(ENTRIES) + 1)])

    # the header
    h = f.layout(HEADER)
    h.rename(HEADER, OUR_HEADER)
    if HEADER_ICON not in h.names(b"txl1"):
        raise Error(f"the header has no picture {HEADER_ICON}")
    icon = picture("osmash_icon_0^s", HEADER_ICON, 0)
    h.set_names(b"txl1", [icon if name == HEADER_ICON else name for name in h.names(b"txl1")])
    h.set_label("txt", TITLE)
    f.put(f"blyt/{OUR_HEADER}.bflyt", h.write())
    for anim in f.anims(HEADER):
        f.put(f"anim/{OUR_HEADER}_{anim}.bflan", f.anim(HEADER, anim))
    f.list_copy(HEADER, OUR_HEADER, f.anims(HEADER))

    # all three beside the game's in the menu, and the two animations that open and close them
    menu = f.layout(MENU)
    ours = {"set_menu_other": "set_menu_osmash", "set_header_other": "set_header_osmash",
            "set_menu_preview_other": "set_menu_preview_osmash"}
    moved, into = dict(ours), None
    try:
        place, zoom, where = own_place(menu, f.anim(MENU, OPEN[0]), f.anim(MENU, CLOSE[0]), f.anim(MENU, "in") if "in" in f.anims(MENU) else None)
        pane = bytearray(menu.secs[menu.pane(THEIR_PLACE)[0]])
        into = OUR_PLACE
        put_fixed(pane, 12, into, 24, "a pane")
        struct.pack_into("<8f", pane, 44, *place[:3], 0.0, 0.0, place[3], place[4], place[4])
        at = menu.pane(OUR_TILE_BUTTON)[1]
        menu.secs[at:at] = [pane, bytearray(b"pas1" + struct.pack("<I", 8)), bytearray(b"pae1" + struct.pack("<I", 8))]
        # (the tile's button fades as its level opens, as Games & More's does: no animation of the game's does it to this one, so
        # it is in no group for them)
        moved[THEIR_BUTTON] = OUR_TILE_BUTTON
        menu.group_with(THEIR_BUTTON, OUR_TILE_BUTTON)
        tell(f"it opens with a zoom to its own button's place ({where.real:.0f}, {where.imag:.0f})")
    except Error as e:
        zoom = None
        tell(f"it opens with no zoom ({e})")
    for (old, name), before, after in zip(ours.items(), (ROW, HEADER, PREVIEW), (OUR_ROW, OUR_HEADER, OUR_PREVIEW)):
        menu.copy_part(old, name, before, after, into if before != PREVIEW else None)
    own_colour(f, menu, tell, textures, (lambda *made: new.append(made)) if pictures else None)
    f.put(f"blyt/{MENU}.bflyt", menu.write())
    for old, name in (OPEN, CLOSE):
        f.put(f"anim/{MENU}_{name}.bflan", anim_moved(anim_named(f.anim(MENU, old), old, name, moved), zoom))
        f.list_anim(old, name)
    if pictures:
        f.put(mb.TEXTURES, mb.add_pictures(textures, new))
    return sarc_write(f.files)


# ---- the button in Online > Smash ------------------------------------------------------------------------------------------------
ONLINE_SCREEN, ONLINE_PREVIEW, EVENT_PANE, EVENT_BUTTON = "online_melee", "online_melee_preview", "set_parts_btn_03", "p4_online_top_btn3_06"
EVENT_TAG, EVENT_PICTURE = "select_convention", "online_top_preview_convention^u"
ONLINE_BUTTON, ONLINE_PICTURE = "osmash_btn_online", "osmash_preview_online^u"
ONLINE_LIKE = "online_top_btn3_04"              # (Battle Arenas: of the screen's buttons the one put together as the event's is)
ONLINE_ICON = 0.95                              # (two people are wide and low: at mb.ICON_PART half as high as the others' icons)
ONLINE_MOST = 1.1                               # (how much larger ours may get than the game's own: beyond it is the side bar)
# (the previews whose slanted edge was seen in the real game: the screen's first, and the Vault window's below)
ONLINE_SEEN, VAULT_SEEN = "online_top_preview_anyone^u", "colle_popup_image_00^u"


def shaped_preview(textures, like, seen, number, plain, tell):
    """Our preview made after the picture `like`, in the shape the game's `seen` is cut to, with the sign `number`; the drawing `plain`,
    whose edges are straight, where that can't be read."""
    draw = plain
    try:
        w, h, alpha = mb.outline(textures, seen)
        if (w, h) != mb.textures(textures).get(like, (0,) * 3)[1:3]:
            raise Error(f"{seen} is not as large as {like}")

        def draw(w, h):
            return mb.cut(w, h, alpha)
    except NOT_KNOWN as e:
        tell(f"its preview has straight edges ({e})")
    return mb.picture_like(textures, like, number, draw=draw)


def in_the_look_of(f, like, own, b):
    """The button layout `b` (`own` before it was ours) in the colours of the screen's button `like`: (the layout, {animation: its bytes}
    for the two that change its look). The event's button is red while the others are brown, by the colours its ground has in itself and
    those the animations BlinkOff and BlinkOn give it, which count in the end. The two are put together alike (a window `base`, its
    materials, icons and texts by the same names), so all of that is taken from the other."""
    b, theirs = Layout(b.write()), f.layout(like)
    bases = [lay.secs[lay.pane("base")[0]] for lay in (b, theirs)]
    if any(s[:4] != b"wnd1" for s in bases):
        raise Error("a button's ground is not a window")
    grounds = [{cstr(m[:28], 0) for m in materials_of(lay, s)} for lay, s in zip((b, theirs), bases)]
    for name in ("base", "icon_off", "txt_off"):
        ours, other = (lay.secs[lay.pane(name)[0]] for lay in (b, theirs))
        if ours[:4] != other[:4]:
            raise Error(f"the pane {name} is not the same in {like}")
        their_corners = [bytes(other[p:p + 3]) for p in coloured_by(other)[0]]
        full, colours = colours_scale(theirs.materials(), theirs.version), []
        for m in materials_of(theirs, other):
            places, size = material_colours(m, theirs.version)
            colours.append([[v / (full if size == 16 else 255) for v in struct.unpack_from("<3f" if size == 16 else "3B", m, p)] for p in places])
        painted(b, [(ours, 0)], lambda _k: lambda was: was, lambda was: was)   # (materials of its own, nothing changed yet)
        for place, was in zip(coloured_by(ours)[0], their_corners):
            ours[place:place + 3] = was
        bodies = b.materials()
        full = colours_scale(bodies, b.version)
        for k, place in enumerate(coloured_by(ours)[1]):
            body = bodies[struct.unpack_from("<H", ours, place)[0]]
            places, size = material_colours(body, b.version)
            for p, colour in zip(places, colours[min(k, len(colours) - 1)]):
                paint(body, p, lambda _was, c=colour: c, full if size == 16 else None)
        b.set_materials(bodies)
    looks, panes = {}, {"base", "icon_off", "icon_on", "txt_off", "txt_on"}
    for anim in ("BlinkOff", "BlinkOn"):
        does, wanted = anim_every(f.anim(own, anim)), anim_every(f.anim(like, anim))
        names = {n for n, _c in wanted}
        if "base" not in names or not names & grounds[1] <= grounds[0]:
            raise Error(f"{like}'s {anim} does not colour its ground as this knows it")
        taken = panes & names & {n for n, _c in does} | grounds[0] | grounds[1] | {"base"}
        looks[anim] = anim_of(f.anim(own, anim), [c for n, c in does if n not in taken] + [c for n, c in wanted if n in taken])
    return b, looks


def part_uses(part):
    return cstr(part, 0x60 + 0x28 * struct.unpack_from("<I", part, 0x54)[0])


def background_button(f, screen):
    """The layout Background Matchmaking's button uses. Error: something of the screen's would show that button again, move it without
    ours, or give ours the game's name or icon."""
    part = screen.secs[screen.pane(BACKGROUND_PANE)[0]]
    if {name for name, at in given_to(part).items() if at} & {"txt_on", "txt_off", "icon_on", "icon_off"}:
        raise Error(f"the screen gives {BACKGROUND_PANE} its name or icon")
    for anim in f.anims(ONLINE_SCREEN):
        if anim_contents(f.anim(ONLINE_SCREEN, anim), BACKGROUND_PANE):
            raise Error(f"the animation {anim} moves {BACKGROUND_PANE}")
    return part_uses(part)


def background_alone(b):
    """The copy `b` of Background Matchmaking's button without what is that button's alone. What it is put together of is not known in full
    (no file read so far tells it), so what may be there is looked for, and a name or an icon that is not as in the screen's other buttons
    stops it (add_online)."""
    names, bodies = b.names(b"txl1"), b.materials()
    for s in b.secs:
        name, kind = pane_name(s), bytes(s[:4])
        if kind == b"prt1":
            # (The Elite Smash sign: the script shows it on this button too, by this name, so it stays and is not seen. "Y Help": there is none.)
            gone = name == "set_parts_vip" or part_uses(s).startswith("com_btn_keyhelp")
        elif kind == b"pic1":                   # (a piece of the game's icon beside the two that are ours)
            body = bodies[struct.unpack_from("<H", s, MATERIAL)[0]]
            place = picture_place(body, b.version)
            shown = names[struct.unpack_from("<H", body, place)[0]] if place is not None else ""
            gone = "_icon" in shown and "_icon_o" not in shown
        else:
            gone = kind == b"txt1" and name not in ("txt_on", "txt_off")
        if gone:
            b.hide(name)


def as_beside(f, screen, b, tell):
    """Our button in Background Matchmaking's place, `b` the layout it uses, as high as the screen's Battle Arenas and with that one's
    letters. The game has it lower than the two at its left (250 to 271 and more, in a picture of the screen), its letters 0.6 of theirs. It
    gets no wider than its shape makes it: between those two and the side bar there is no more room, and none for the name on one line in
    their letters. Its lower edge stays, as the preview lies right under it. Where something is not as this knows it the button stays as the
    game's own is, and why is told."""
    try:
        like, beside = f.layout(ONLINE_LIKE), next((s for s in screen.secs if s[:4] == b"prt1" and part_uses(s) == ONLINE_LIKE), None)
        if beside is None:
            raise Error(f"no button of the screen uses {ONLINE_LIKE}")
        sec = screen.secs[screen.pane(ONLINE_PANE)[0]]
        highs = [struct.unpack_from("<f", lay.secs[lay.pane("base")[0]], 80)[0] * struct.unpack_from("<f", s, 72)[0] for lay, s in ((b, sec), (like, beside))]
        if min(highs) <= 0:
            raise Error("a button without a height")
        grow = min(max(highs[1] / highs[0], 1.0), ONLINE_MOST)
        x, y = struct.unpack_from("<2f", sec, 68)
        by = struct.unpack_from("<f", beside, 72)[0] / (y * grow)
        texts, theirs = [], like.secs[like.pane("txt_off")[0]]
        letters = struct.unpack_from("<4f", theirs, 0x70)   # (their two sizes, the room between them and between lines)
        if theirs[:4] != b"txt1" or min(letters[:2]) <= 0:
            raise Error(f"the text of {ONLINE_LIKE} is not as this knows it")
        for name in ("txt_on", "txt_off"):
            ours = b.secs[b.pane(name)[0]]
            room = [max(a, c * by) for a, c in zip(struct.unpack_from("<2f", ours, 76), struct.unpack_from("<2f", theirs, 76))]
            texts.append((ours, room, [v * by for v in letters]))
    except NOT_KNOWN as e:
        tell(f"it is as large as the game's own there, smaller than the others ({e})")
        return
    for ours, room, letters in texts:
        struct.pack_into("<2f", ours, 76, *room)
        struct.pack_into("<4f", ours, 0x70, *letters)
    struct.pack_into("<2f", sec, 68, x * grow, y * grow)
    struct.pack_into("<f", sec, 48, struct.unpack_from("<f", sec, 48)[0] + highs[0] * (grow - 1) / 2)


def add_online(arc, tell=lambda text: None, place=ONLINE_PLACES[0]):
    """The main menu's layout archive with our button in Online > Smash, in `place` (ONLINE_PLACES): Background Matchmaking's, whose pane
    is then not seen, or the event's (join_online shows one of the two). Every picture and animation of the game's stays as it is, and
    every other pane: ours are copies beside them. tell: takes a line for the log on what of ours is less than it should be. Error: what
    is not as this knows it."""
    f, new, looks = Files(arc), [], {}
    textures, screen = bytearray(f.get(mb.TEXTURES)), f.layout(ONLINE_SCREEN)
    pane, like = (BACKGROUND_PANE, background_button(f, screen)) if place == "background" else (EVENT_PANE, EVENT_BUTTON)
    b, anims = f.layout(like), f.anims(like)
    if place == "event" and not {"show", "hide"} <= set(anims):
        raise Error(f"the layout {like} does not have the animations show and hide")
    b.rename(like, ONLINE_BUTTON)
    icons, names = {}, b.names(b"txl1")
    for name in names:
        if "_icon_o" in name:                   # (.._icon_off^s and .._icon_on^t, as in the row's buttons)
            icons[name] = f"osmash_icon_online_{name.partition('_icon_')[2]}"
            new.append((icons[name], name, mb.picture_like(textures, name, ONLINE_ENTRY, part=ONLINE_ICON)))
    if len(icons) != 2:
        raise Error(f"the layout {like} does not have two icons")
    if place == "background":
        background_alone(b)
    b.set_names(b"txl1", [icons.get(name, name) for name in names])
    for text in ("txt_on", "txt_off"):
        b.set_label(text, ONLINE_NAME)
    if place == "event":
        b.hide("event")                         # (the small sign that an event is on now)
        # (A picture a little larger than the event's icon, right under it. That it is made for that icon's shape is a guess, by the
        # sizes; the screen's other buttons have none, so ours is without it: a wrong shape would show, a missing one does not.)
        b.hide("base_icon")
        try:
            b, looks = in_the_look_of(f, ONLINE_LIKE, like, b)
        except NOT_KNOWN as e:
            tell(f"it keeps the event's red ({e})")
    screen.copy_part(pane, ONLINE_PANE, like, ONLINE_BUTTON, seen=True)
    if place == "background":
        screen.hide(pane)
        as_beside(f, screen, b, tell)
    f.put(f"blyt/{ONLINE_BUTTON}.bflyt", b.write())
    for anim in anims:
        f.put(f"anim/{ONLINE_BUTTON}_{anim}.bflan", looks.get(anim) or f.anim(like, anim))
    f.list_copy(like, ONLINE_BUTTON, anims)

    if not any(ONLINE_PANE in screen.group(s)[2] for s in screen.secs if s[:4] == b"grp1"):
        raise Error(f"the pane {pane} is in no group of buttons")
    f.put(f"blyt/{ONLINE_SCREEN}.bflyt", screen.write())

    # (the preview is made after the event's in both places: that one was seen to be right in the real game)
    new.append((ONLINE_PICTURE, EVENT_PICTURE, shaped_preview(textures, EVENT_PICTURE, ONLINE_SEEN, ONLINE_SIGN, mb.strip, tell)))
    shows = anim_named(f.anim(ONLINE_PREVIEW, EVENT_TAG), EVENT_TAG, ONLINE_TAG)
    f.list_new_anim(ONLINE_PREVIEW, ONLINE_TAG)
    f.put(f"anim/{ONLINE_PREVIEW}_{ONLINE_TAG}.bflan", anim_picture(shows, {EVENT_PICTURE: ONLINE_PICTURE}))
    f.put(mb.TEXTURES, mb.add_pictures(textures, new))
    return sarc_write(f.files)


# ---- the button in Vault > Replays -----------------------------------------------------------------------------------------------
VAULT_SCREEN, VAULT_LIKE = "colle_popup", "set_parts_btn_02"   # (of the three, the one ours is a copy of)
VAULT_ROWS = ("set_parts_btn_00", "set_parts_btn_01", VAULT_LIKE)
VAULT_PART, VAULT_BUTTON = "colle_popup_btn0_00", "osmash_btn_replays"
VAULT_SHOWS, VAULT_LIKE_PICTURE, VAULT_PICTURE = "preview_02", "colle_popup_image_02^u", "osmash_replays_image^u"
VAULT_ICONS = {"set_icon_off_disable": "off", "set_icon_on_disable": "on", "set_icon_off": "off", "set_icon_on": "on"}
VAULT_WORDS = ("set_txt", "set_txt_disable")
# As large as the game's letters are there our longest name (17 of them) would just fill the text's width, a Latin letter being about
# half as wide as its size says; at 0.8 of that there is room at both sides. (Reckoned, then seen in the real game: 195 of 209 wide.)
VAULT_LETTERS = 0.8
VAULT_ICON = 0.99                               # (the game's three reach their pictures' edges; at 0.9 ours was the smallest of the four in a picture of the window)


def vault_places(heights, cursor, hit):
    """Where four buttons lie in the height three have now: (their heights from the top one down, their scale). heights: the three's;
    cursor: how high the picked one's frame is, hit: what of a button is picked by. So close that the frame of one just does not reach
    the next one, as now."""
    top, bottom = max(heights) + cursor / 2, min(heights) - cursor / 2
    scale = min(1.0, (top - bottom) / (3 * (cursor + hit) / 2 + cursor))
    if not 0 < hit <= cursor or scale < 0.7:    # (0.75 is what is left where the three touch each other)
        raise Error(f"there is no room for a fourth button (from {top:.0f} to {bottom:.0f}, {cursor:.0f} each)")
    step = (top - bottom - cursor * scale) / 3
    return [round(top - cursor * scale / 2 - k * step, 1) for k in range(4)], round(scale, 4)


def smaller_letters(data, pane):
    wide_, high = struct.unpack_from("<2f", data, pane + 0x70)
    struct.pack_into("<2f", data, pane + 0x70, wide_ * VAULT_LETTERS, high * VAULT_LETTERS)


def add_vault(arc, tell=lambda text: None):
    """The replay window's layout archive with our button as its second entry (join_vault puts the four in their places). Every pane,
    picture and animation of the game's stays as it is. Error: what is not as this knows it."""
    f, new = Files(arc), []
    textures = bytearray(f.get(mb.TEXTURES))
    b, anims = f.layout(VAULT_PART), f.anims(VAULT_PART)
    b.rename(VAULT_PART, VAULT_BUTTON)
    for name in VAULT_WORDS:                    # (both here and in what the screen gives the part: which of the two counts is not known)
        sec = b.secs[b.pane(name)[0]]
        if sec[:4] != b"txt1" or len(sec) < 0x84:
            raise Error(f"the text {name} is not as this knows it")
        smaller_letters(sec, 0)
    b.hide("set_pats_btn_key_help")             # ("Y Help": there is none)
    hit = struct.unpack_from("<f", b.secs[b.pane("hit")[0]], 80)[0]
    f.put(f"blyt/{VAULT_BUTTON}.bflyt", b.write())
    for anim in anims:
        f.put(f"anim/{VAULT_BUTTON}_{anim}.bflan", f.anim(VAULT_PART, anim))
    f.list_copy(VAULT_PART, VAULT_BUTTON, anims)

    # the button in the window: hidden, as the one it is a copy of is, until our arrangement shows it
    screen = f.layout(VAULT_SCREEN)
    screen.copy_part(VAULT_LIKE, VAULT_PANE, VAULT_PART, VAULT_BUTTON, seen=True)
    ours = screen.secs[screen.pane(VAULT_PANE)[0]]
    given, names, bodies, made = given_to(ours), screen.names(b"txl1"), screen.materials(), {}
    for name, look in VAULT_ICONS.items():
        at = given.get(name)
        number = struct.unpack_from("<H", ours, at + MATERIAL)[0] if at and ours[at:at + 4] == b"pic1" else len(bodies)
        place = picture_place(bodies[number], screen.version) if number < len(bodies) else None
        if place is None:
            raise Error(f"the button {VAULT_LIKE} is not given the picture {name}")
        was = names[struct.unpack_from("<H", bodies[number], place)[0]]
        if was not in made:
            made[was] = f"osmash_icon_replays_{look}{was[was.rfind('^'):]}"
            names.append(made[was])
            new.append((made[was], was, mb.picture_like(textures, was, VAULT_ENTRY, rim=look == "on", part=VAULT_ICON)))
        body = bytearray(bodies[number])        # (a material of its own under the same name, as an animation finds it by that)
        struct.pack_into("<H", body, place, names.index(made[was]))
        struct.pack_into("<H", ours, at + MATERIAL, len(bodies))
        bodies.append(body)
    for name in VAULT_WORDS:
        if not given.get(name):
            raise Error(f"the button {VAULT_LIKE} is not given the text {name}")
        put_label(ours, given[name], name, VAULT_NAME)
        smaller_letters(ours, given[name])
    screen.set_names(b"txl1", names)
    screen.set_materials(bodies)
    groups = {cstr(s[8:8 + (34 if screen.version >= 8 else 24)], 0) for s in screen.secs if s[:4] == b"grp1" and VAULT_PANE in screen.group(s)[2]}
    if not {"selector_0", "btn_grp"} <= groups:
        raise Error(f"the pane {VAULT_LIKE} is not in the groups selector_0 and btn_grp")
    f.put(f"blyt/{VAULT_SCREEN}.bflyt", screen.write())

    # where the four lie
    lay = f.anim(VAULT_SCREEN, VAULT_LAY)
    a, keys = place_keys(lay)
    moves = {name: anim_contents(lay, name) for name in VAULT_ROWS}
    if set(keys) != {(name, 1) for name in VAULT_ROWS} or any(len(p) != 1 for p in keys.values()) or any(len(m) != 1 for m in moves.values()):
        raise Error(f"the arrangement {VAULT_LAY} does not give each of the three buttons one height")
    heights = {name: struct.unpack_from("<f", a, keys[name, 1][0] + 4)[0] for name in VAULT_ROWS}
    cursors = {struct.unpack_from("<f", screen.secs[screen.pane(name)[0]], 80)[0] for name in VAULT_ROWS}
    if len(cursors) != 1:
        raise Error("the three buttons are not of one height")
    first, *rest = sorted(VAULT_ROWS, key=heights.get, reverse=True)
    places, scale = vault_places(list(heights.values()), cursors.pop(), hit)
    four = [laid(moves[VAULT_LIKE if name == VAULT_PANE else name][0], name, y, scale) for name, y in zip((first, VAULT_PANE, *rest), places)]
    f.list_new_anim(VAULT_SCREEN, VAULT_OUR_LAY)
    f.put(f"anim/{VAULT_SCREEN}_{VAULT_OUR_LAY}.bflan", anim_of(anim_named(lay, VAULT_LAY, VAULT_OUR_LAY), four))
    tell(f"four buttons in the height of three, {scale:.2f} of their size, at {', '.join(f'{y:.0f}' for y in places)}")

    new.append((VAULT_PICTURE, VAULT_LIKE_PICTURE, shaped_preview(textures, VAULT_LIKE_PICTURE, VAULT_SEEN, VAULT_SIGN, mb.card, tell)))
    shows = anim_named(f.anim(VAULT_SCREEN, VAULT_SHOWS), VAULT_SHOWS, VAULT_TAG)
    f.list_new_anim(VAULT_SCREEN, VAULT_TAG)
    f.put(f"anim/{VAULT_SCREEN}_{VAULT_TAG}.bflan", anim_picture(shows, {VAULT_LIKE_PICTURE: VAULT_PICTURE}))
    f.put(mb.TEXTURES, mb.add_pictures(textures, new))
    return sarc_write(f.files)


# ---- what is left out ---------------------------------------------------------------------------------------------------
ONLINE_TOP, OTHER_TOP = "online_top", "other_top"
ONLINE_KEPT = ("set_parts_btn_00", "set_parts_btn_02")   # (Smash, Options)


def still_panes(f, screen, names):
    """Error: an animation of the screen's moves or shows one of these, so what the layout says of it would not last."""
    for anim in f.anims(screen):
        moved = {n for n, _body in anim_every(f.anim(screen, anim))} & set(names)
        if moved:
            raise Error(f"the animation {anim} of {screen} moves {', '.join(sorted(moved))}")


def less_other(arc):
    """The main menu's layout archive without VR in Games & More: it lies alone at the top, so its place is only empty."""
    f, panes = Files(arc), [pane for _name, pane in OTHER_GONE]
    screen = f.layout(OTHER_TOP)
    still_panes(f, OTHER_TOP, panes)
    for pane in panes:
        screen.hide(pane)
    f.put(f"blyt/{OTHER_TOP}.bflyt", screen.write())
    return sarc_write(f.files)


def less_online(arc, tell=lambda text: None):
    """The same without what is left out of Online. Smash goes to the middle of the width that it and the buttons at its right had,
    and Options under its middle."""
    f, panes = Files(arc), [pane for _name, pane in ONLINE_GONE]
    screen = f.layout(ONLINE_TOP)
    still_panes(f, ONLINE_TOP, (*panes, *ONLINE_KEPT))
    sides = []
    for pane in (ONLINE_KEPT[0], panes[0]):
        sec = screen.secs[screen.pane(pane)[0]]
        x, scale, width = (struct.unpack_from("<f", sec, at)[0] for at in (44, 68, 76))
        sides.append((x, x - width * scale / 2, x + width * scale / 2))
    (x, left, right), (_x, begins, ends) = sides
    if not x < begins or not right < ends:
        raise Error("its buttons do not lie as this knows them")
    by = round((left + ends) / 2 - x, 1)
    # (Options goes right under Smash's middle. Left where it lay beside it, flush at Smash's left edge, it could not be picked: the
    # cursor goes to what lies within 30 degrees of the pressed direction, and the way down to it led over a button that is gone. Seen
    # in the real game.)
    for pane in ONLINE_KEPT:
        struct.pack_into("<f", screen.secs[screen.pane(pane)[0]], 44, x + by)
    for pane in panes:
        screen.hide(pane)
    f.put(f"blyt/{ONLINE_TOP}.bflyt", screen.write())
    tell(f"Smash {by:.0f} to the right, Options under its middle")
    return sarc_write(f.files)


# Options > Sound: its three tabs with the layout they use, and what the signs L and R beside them lie in, alone.
SOUND_SCREEN, SOUND_TAB = "option_sound_top", "option_com_btn_tab_00"
SOUND_TABS, SOUND_KEYS = tuple(f"set_parts_btn_tab_0_0{k}" for k in range(3)), ("l_r_btn", ("sound_top_l_btn", "sound_top_r_btn"))
LANGUAGE_SCREEN, LANGUAGE_BUTTON, LANGUAGE_GROUP = "option_language", "option_language_btn0_00", "osmash_languages"


def less_sound(arc):
    """The Options > Sound screen's layout archive without its tabs and the signs of their keys. All else lies where it did."""
    f = Files(arc)
    screen = f.layout(SOUND_SCREEN)
    around, signs = SOUND_KEYS
    for name in SOUND_TABS:
        sec = screen.secs[screen.pane(name)[0]]
        if sec[:4] != b"prt1" or part_uses(sec) != SOUND_TAB:
            raise Error(f"the pane {name} is not a tab")
    begins, ends = screen.pane(around)
    if [n for n in map(pane_name, screen.secs[begins + 1:ends]) if n] != list(signs):
        raise Error(f"in {around} are not the signs of two keys alone")
    still_panes(f, SOUND_SCREEN, (*SOUND_TABS, around, *signs))
    for name in (*SOUND_TABS, around):
        screen.hide(name)
    f.put(f"blyt/{SOUND_SCREEN}.bflyt", screen.write())
    return sarc_write(f.files)


def less_language(arc, missing):
    """The Options > Language screen's layout archive with an arrangement more (LANGUAGE_LAY), which join_language's script plays: the buttons that
    stay take the upper places of their column. In the game's own arrangement nothing is changed."""
    f, gone = Files(arc), language_panes(missing)
    screen, columns = f.layout(LANGUAGE_SCREEN), {}
    for name in LANGUAGE_PANES:
        sec = screen.secs[screen.pane(name)[0]]
        if sec[:4] != b"prt1" or part_uses(sec) != LANGUAGE_BUTTON:
            raise Error(f"the pane {name} is not a language's button")
        x, y = struct.unpack_from("<2f", sec, 44)
        if struct.unpack_from("<2f", sec, 68) != (1.0, 1.0):
            raise Error(f"the button {name} is not as large as this knows it")
        columns.setdefault(x, []).append((name, y))
    if [len(c) for c in columns.values()] != [6, 5] or any(a[1] <= b[1] for c in columns.values() for a, b in zip(c, c[1:])):
        raise Error("its buttons do not lie in two columns as this knows them")
    still_panes(f, LANGUAGE_SCREEN, LANGUAGE_PANES)
    moves = [placed(name, x, y, 1.0) for x, c in columns.items() for name, (_n, y) in zip([n for n, _y in c if n not in gone], c)]
    beside = next((i for i, s in enumerate(screen.secs) if s[:4] == b"grp1" and LANGUAGE_PANES[0] in screen.group(s)[2]), None)
    if beside is None:
        raise Error("its buttons are in no group")
    ours = [n for n in LANGUAGE_PANES if n not in gone]
    count_at, first, _names = screen.group(screen.secs[beside])
    grp = bytearray(screen.secs[beside][:first] + bytes(24 * len(ours)))
    put_fixed(grp, 8, LANGUAGE_GROUP, count_at - 8, "a group")
    struct.pack_into("<H", grp, count_at, len(ours))
    for k, name in enumerate(ours):
        put_fixed(grp, first + 24 * k, name, 24, "a group")
    screen.secs[beside:beside] = [sized(grp)]
    f.put(f"blyt/{LANGUAGE_SCREEN}.bflyt", screen.write())
    coming = f.anim(LANGUAGE_SCREEN, "in")
    f.list_new_anim(LANGUAGE_SCREEN, LANGUAGE_LAY)
    f.put(f"anim/{LANGUAGE_SCREEN}_{LANGUAGE_LAY}.bflan", anim_of(anim_for(coming, "in", LANGUAGE_LAY, LANGUAGE_GROUP), moves))
    return sarc_write(f.files)


# ---- Options ---------------------------------------------------------------------------------------------------------
OPTIONS_SCREEN, OPTIONS_BUTTON, OPTIONS_SELECTOR = "option_top", "option_top_btn0_00", "selector"
OPTIONS_HELP, OPTIONS_PLATE, OPTIONS_PANE = "com_btn_keyhelp_04", "osmash_btn_options", "set_key_osmash"
OPTIONS_ICON, OPTIONS_LIKE, OPTIONS_PICTURE = "icon_off_melee", "option_top_btn0_bg^t", "osmash_key_x^t"
# The plate, in the screen's points (1920 x 1080, from the middle): as wide as the longest text needs (German: 23 letters, each about half
# as wide as its size says, 331) with the button's picture at its left; how far over the frame of the picked upper button; and how high
# it may reach, which is where the tabs of the game's Sound screen end, so the common frame's title does not lie there.
PLATE_WIDTH, KEY_SIZE, KEY_IN, TEXT_WIDTH = 460.0, 40.0, 34.0, 380.0
PLATE_GAP, PLATE_TOP, PICKED = 14.0, 488.0, 1.05   # (PICKED: how much larger a picked button is)
TEXT_BYTES = 128                                # (the room a text pane keeps for its letters: the sign's own "Help" is short)


def groups_of(layout):
    """[(a group's name, its panes)]"""
    return [(cstr(s[8:8 + (34 if layout.version >= 8 else 24)], 0), layout.group(s)[2]) for s in layout.secs if s[:4] == b"grp1"]


def option_buttons(screen):
    """[(name, section)] of the Options screen's six buttons, all in one pane."""
    names = next((names for name, names in groups_of(screen) if name == OPTIONS_SELECTOR), ())
    parts = [(name, screen.secs[screen.pane(name)[0]]) for name in names]
    parts = [(name, s) for name, s in parts if s[:4] == b"prt1" and cstr(s, 0x60 + 0x28 * struct.unpack_from("<I", s, 0x54)[0]) == OPTIONS_BUTTON]
    if len(parts) != 6 or len({screen.path(name)[-2] for name, _s in parts}) != 1:
        raise Error(f"the screen does not have six buttons {OPTIONS_BUTTON} in one place")
    return parts


def plain_picture(button, name, picture, like=OPTIONS_ICON):
    """(a picture like `like`, the Options button's icon, named `name`, seen and in the colours it is drawn in; its material, for the picture number
    `picture` of the layout it goes in)."""
    icon, bodies = bytearray(button.secs[button.pane(like)[0]]), button.materials()
    number = struct.unpack_from("<H", icon, MATERIAL)[0] if icon[:4] == b"pic1" else len(bodies)
    body = bytearray(bodies[number]) if number < len(bodies) else None
    place = picture_place(body, button.version) if body else None
    if place is None:
        raise Error(f"the picture {like} is not as this knows it")
    scale = colours_scale(bodies, button.version)
    places, size = material_colours(body, button.version)
    for at, full in zip(places, (0, 1)):        # (the picture's black stays black and its white white, clear where it is clear)
        struct.pack_into("<4f" if size == 16 else "<4B", body, at, *[full * scale if size == 16 else 255 * full] * 4)
    put_fixed(body, 0, name, 28, "a material")
    struct.pack_into("<H", body, place, picture)
    put_fixed(icon, 12, name, 24, "a pane")
    icon[8], icon[10], icon[CORNERS:CORNERS + 16] = icon[8] | 1, 255, b"\xff" * 16
    return icon, body


# How large an icon of ours is drawn in its picture on a dark bar: about as wide or as high as the game's six tiles have theirs, which in a picture
# of the screen are 97 to 118 of 136 (at mb.ICON_PART ours were 84).
OPTION_ICON = 0.86
OPTIONS_TEXT, OPTIONS_OUR_SIGN = "set_txt_off_melee", "osmash_sign"
OPTION_LOOKS = "btn_blink"                      # (the group of what a button's two looks change)


def option_text(data, pane, label=None):
    """The text pane at `pane` with room for enough letters, and all else of it the game's; label: the message it shows."""
    if data[pane:pane + 4] != b"txt1" or len(data) < pane + 0x84:
        raise Error(f"the text {OPTIONS_TEXT} is not as this knows it")
    struct.pack_into("<H", data, pane + 0x54, max(TEXT_BYTES, struct.unpack_from("<H", data, pane + 0x54)[0]))
    if label:
        put_label(data, pane, OPTIONS_TEXT, label)


def add_option_tiles(arc):
    """The Options screen's layout archive with our signs on three of its six tiles (OPTION_TILES), one more that is there as long as the six are
    (TILES_SIGN), and Brightness named Display. Every picture and animation of the game's stays as it is, and of its panes these three alone
    change: which button's layout they use, and the one's name.
    Error: what is not as this knows it."""
    f, new = Files(arc), []
    textures = bytearray(f.get(mb.TEXTURES))
    screen, button = f.layout(OPTIONS_SCREEN), f.layout(OPTIONS_BUTTON)
    if screen.version != button.version:
        raise Error("the screen's layouts are not of one version")
    parts, anims = dict(option_buttons(screen)), f.anims(OPTIONS_BUTTON)
    if not {"BlinkOn", "BlinkOff"} <= set(anims):
        raise Error(f"the layout {OPTIONS_BUTTON} does not have the two looks of a button")
    for sign, _entry, pane, layout, theirs, name in OPTION_TILES:
        sec = parts.get(pane)
        at = given_to(sec).get(OPTIONS_TEXT) if sec else None
        if not at or cstr(sec, at + struct.unpack_from("<I", sec, at + 0x80)[0]) != theirs:
            raise Error(f"the button {pane} is not the one named {theirs}")

        # the button's layout: the game's, and over its icon a clear picture with our sign, seen only while the button is picked
        b, sign_name = f.layout(OPTIONS_BUTTON), f"osmash_sign_{sign}^t"
        b.rename(OPTIONS_BUTTON, layout)
        names, more = b.names(b"txl1"), b.materials()
        mark, body = plain_picture(b, OPTIONS_OUR_SIGN, len(names))
        mark[8] &= 0xFE
        struct.pack_into("<H", mark, MATERIAL, len(more))
        b.set_materials(more + [body])
        b.set_names(b"txl1", names + [sign_name])
        end = b.pane(OPTIONS_ICON)[1]
        b.secs[end:end] = [mark]
        b.group_with(OPTIONS_ICON, OPTIONS_OUR_SIGN)
        if OPTIONS_OUR_SIGN not in dict(groups_of(b)).get(OPTION_LOOKS, ()):
            raise Error(f"the picture {OPTIONS_ICON} is not in the group {OPTION_LOOKS}")
        if name:                                # (both here and in what the screen gives the part: which of the two counts is not known)
            option_text(b.secs[b.pane(OPTIONS_TEXT)[0]], 0)
            option_text(sec, at, name)
        new.append((sign_name, OPTIONS_LIKE, mb.picture_like(textures, OPTIONS_LIKE, sign, clear=True)))
        f.put(f"blyt/{layout}.bflyt", b.write())
        for anim in anims:
            looks = [seen_as(OPTIONS_OUR_SIGN, anim == "BlinkOn")] if anim.startswith("Blink") else []
            f.put(f"anim/{layout}_{anim}.bflan", anim_with(f.anim(OPTIONS_BUTTON, anim), looks))
        f.list_copy(OPTIONS_BUTTON, layout, anims)
        screen.set_part(pane, OPTIONS_BUTTON, layout)

    # the screen's own sign: among the buttons, so that it comes and goes with them, but in none of their groups, so nothing hides it alone
    names, more, sign_name = screen.names(b"txl1"), screen.materials(), f"osmash_sign_{TILES_SIGN}^t"
    mark, body = plain_picture(button, TILES_PANE, len(names))
    struct.pack_into("<6f", mark, 44, *[0.0] * 6)   # (in the middle, as what is off the screen may not be drawn)
    struct.pack_into("<4f", mark, 68, 1.0, 1.0, 16.0, 16.0)
    struct.pack_into("<H", mark, MATERIAL, len(more))
    screen.set_materials(more + [body])
    screen.set_names(b"txl1", names + [sign_name])
    at = screen.pane(screen.path(OPTION_TILES[0][2])[-2])[1] - 1
    screen.secs[at:at] = [mark]
    new.append((sign_name, OPTIONS_LIKE, mb.picture_like(textures, OPTIONS_LIKE, TILES_SIGN, clear=True)))
    f.put(f"blyt/{OPTIONS_SCREEN}.bflyt", screen.write())
    f.put(mb.TEXTURES, mb.add_pictures(textures, new))
    return sarc_write(f.files)


def add_options(arc, tell=lambda text: None):
    """The Options screen's layout archive with our shortcut over the right column of its buttons. Every pane, picture and animation of the
    game's stays as it is, and the plate is in no group, so the screen's script does not know of it. Error: what is not as this knows it."""
    f = Files(arc)
    textures = bytearray(f.get(mb.TEXTURES))
    screen, button, plate = f.layout(OPTIONS_SCREEN), f.layout(OPTIONS_BUTTON), f.layout(OPTIONS_HELP)
    if not screen.version == button.version == plate.version:
        raise Error("the screen's layouts are not of one version")

    # where it lies: its right end that of the buttons, its foot over the frame of the picked one
    parts = option_buttons(screen)
    frame = struct.unpack_from("<f", button.secs[button.pane("cur_rect")[0]], 80)[0] * PICKED
    ground = plate.secs[plate.pane("bg")[0]]
    high = struct.unpack_from("<f", ground, 80)[0]
    right = max(struct.unpack_from("<f", s, 44)[0] + struct.unpack_from("<f", s, 76)[0] / 2 for _n, s in parts)
    top = max(struct.unpack_from("<f", s, 48)[0] for _n, s in parts) + frame / 2
    x, y = right - PLATE_WIDTH / 2, round(top + PLATE_GAP + high / 2)
    if not 0 < high < 100 or y + high / 2 > PLATE_TOP:
        raise Error(f"there is no room for a shortcut over the buttons (they reach up to {top:.0f})")

    # the plate: the help sign wider and at its full size, its button's letter hidden and ours in its place
    plate.rename(OPTIONS_HELP, OPTIONS_PLATE)
    struct.pack_into("<f", ground, 44, 0.0)
    struct.pack_into("<3f", ground, 68, 1.0, 1.0, PLATE_WIDTH)
    letter, text = (plate.secs[plate.pane(name)[0]] for name in ("set_txt_icon", "set_txt_help"))
    if letter[:4] != b"txt1" or len(letter) < 0x84:
        raise Error("the text set_txt_icon is not as this knows it")
    plate.set_label("set_txt_help", OPTIONS_NAME)
    text[0x70:0x78] = letter[0x70:0x78]         # (letters as large as the button's were: a little larger than "Help")
    struct.pack_into("<f", text, 44, KEY_IN + KEY_SIZE / 2 + 10 + TEXT_WIDTH / 2 - PLATE_WIDTH / 2)
    struct.pack_into("<f", text, 76, TEXT_WIDTH)
    struct.pack_into("<H", text, 0x54, max(TEXT_BYTES, struct.unpack_from("<H", text, 0x54)[0]))
    plate.hide("set_txt_icon")
    names = plate.names(b"txl1")
    icon, body = plain_picture(button, "osmash_key", len(names))
    struct.pack_into("<3f", icon, 44, KEY_IN - PLATE_WIDTH / 2, 0.0, 0.0)
    struct.pack_into("<4f", icon, 68, 1.0, 1.0, KEY_SIZE, KEY_SIZE)
    more = plate.materials()
    struct.pack_into("<H", icon, MATERIAL, len(more))
    plate.set_materials(more + [body])
    plate.set_names(b"txl1", names + [OPTIONS_PICTURE])
    at = plate.pane("set_txt_icon")[1]
    plate.secs[at:at] = [icon]
    f.put(f"blyt/{OPTIONS_PLATE}.bflyt", plate.write())
    f.list_alone(OPTIONS_HELP, OPTIONS_PLATE)

    # in the screen: among the buttons, so that it comes and goes with them, but in none of their groups
    ours = bytearray(parts[0][1][:0x54])
    ours[8], ours[10] = ours[8] | 1, 255
    put_fixed(ours, 12, OPTIONS_PANE, 24, "a pane")
    struct.pack_into("<10f", ours, 44, x, y, 0.0, 0.0, 0.0, 0.0, 1.0, 1.0, PLATE_WIDTH, high)
    at = screen.pane(screen.path(parts[0][0])[-2])[1] - 1
    screen.secs[at:at] = [sized(ours + struct.pack("<I2f", 0, 1.0, 1.0) + padded(OPTIONS_PLATE))]
    f.put(f"blyt/{OPTIONS_SCREEN}.bflyt", screen.write())
    f.put(mb.TEXTURES, mb.add_pictures(textures, [(OPTIONS_PICTURE, OPTIONS_LIKE, mb.picture_like(textures, OPTIONS_LIKE, OPTIONS_SIGN, key=True))]))
    tell(f"over the right column, at {x:.0f}, {y:.0f} ({PLATE_WIDTH:.0f} x {high:.0f})")
    return sarc_write(f.files)


# ---- our row in Options > Smash ------------------------------------------------------------------------------------------
FPS_SCREEN, FPS_ROWS, FPS_LIKE, FPS_LIKE_LABEL = "option_melee_top", tuple(f"set_parts_btn_0{k}" for k in range(5)), "set_parts_btn_03", "mnu_opt_melee_radar"
FPS_LIKE_CHOICES, FPS_THEIR_CHOICES = "set_parts_sub_btns_03", {"set_parts_sub_btns_02": 2, "set_parts_sub_btns_03": 3, "set_parts_sub_btns_04": 4}   # (each and its row)
FPS_BAR_LAYOUT, FPS_LCT, FPS_BUTTON, FPS_OUR_LCT, FPS_OUR_BUTTON = "option_melee_top_btn0_00", "option_melee_top_lct_btns", "com_btn1_02", "osmash_lct_fps", "osmash_fps{}"
FPS_TITLE, FPS_ICON, FPS_ENTRY, FPS_PICTURE = "set_txt_title", "set_pic_icn", 8, "osmash_icon_fps^t"   # (the icon: that of our Display)
FPS_CLEAR, FPS_MARK, FPS_GROUP, FPS_LOOKS = "com_black16^t", "osmash_sign", "osmash_rows", "btn_blink_grp"
# Where the six lie, in the screen's points: the first row FPS_UP higher than now, each FPS_STEP under the one before (the game's 138). In a picture
# of the screen the picked one's frame is 136 high and a bar 108, so a frame needs (136 + 108) / 2 = 122 to its neighbour; and from the title's foot
# to the OK button at the right there are 796, of which the six with a frame take 756. The game's rows in FPS_KNOWN, or nothing is moved.
FPS_UP, FPS_STEP, FPS_KNOWN = 28.0, 124.0, (308.0, 170.0, 32.0, -106.0, -244.0)
FPS_FRAME_HIDDEN = 34.0                         # (how much of what the frame is laid on is not seen of it: 162 * 1.05 - 136)


def fps_places(rows, frame, hit):
    """The heights of six rows. rows: those of the game's five from the top; frame: how high the picked one's is laid out, hit: a bar."""
    if len(rows) != len(FPS_KNOWN) or any(abs(a - b) > 6 for a, b in zip(rows, FPS_KNOWN)):
        raise Error("the screen's five rows do not lie where this knows them")
    if not 0 < hit <= 112 or (frame - FPS_FRAME_HIDDEN + hit) / 2 > FPS_STEP:
        raise Error(f"there is no room for a sixth row (a frame of {frame:.0f}, a bar of {hit:.0f})")
    return [rows[0] + FPS_UP - FPS_STEP * k for k in range(6)]


def clear_mark(f, layout, name, picture):
    """A small clear pane `name` with the picture `picture` in `layout`, one of the row's buttons, after its text; not seen."""
    names, bodies = layout.names(b"txl1"), layout.materials()
    pane, body = plain_picture(f.layout(FPS_BAR_LAYOUT), name, len(names), FPS_ICON)   # (a button has no picture of its own to make one after)
    pane[8] &= 0xFE
    struct.pack_into("<6f", pane, 44, 0.0, 0.0, 0.0, 0.0, 0.0, 0.0)
    struct.pack_into("<4f", pane, 68, 1.0, 1.0, 16.0, 16.0)
    struct.pack_into("<H", pane, MATERIAL, len(bodies))
    layout.set_materials(bodies + [body])
    layout.set_names(b"txl1", names + [picture])
    at = layout.pane("set_txt_00")[1]
    layout.secs[at:at] = [pane]


def add_fps_row(arc, tell=lambda text: None):
    """The Options > Smash screen's layout archive with our row in it (join_fps_row plays the arrangement that shows it). Every pane, picture and
    animation of the game's stays as it is. Error: what is not as this knows it."""
    f, new = Files(arc), []
    textures = bytearray(f.get(mb.TEXTURES))
    screen, bar, few = f.layout(FPS_SCREEN), f.layout(FPS_BAR_LAYOUT), f.layout(FPS_LCT)
    if not screen.version == bar.version == few.version == f.layout(FPS_BUTTON).version:
        raise Error("the screen's layouts are not of one version")
    for names, uses in ((FPS_ROWS, FPS_BAR_LAYOUT), (FPS_THEIR_CHOICES, FPS_LCT)):
        for name in names:
            sec = screen.secs[screen.pane(name)[0]]
            if sec[:4] != b"prt1" or part_uses(sec) != uses:
                raise Error(f"the pane {name} does not use the layout {uses}")
    at = {name: struct.unpack_from("<2f", screen.secs[screen.pane(name)[0]], 44) for name in (*FPS_ROWS, *FPS_THEIR_CHOICES)}
    frame, hit = (struct.unpack_from("<f", bar.secs[bar.pane(name)[0]], 80)[0] for name in ("cur_rect", "hit"))
    heights = fps_places([at[name][1] for name in FPS_ROWS], frame * PICKED, hit)

    # the three buttons, each with its sign, there while it has the look of the set one; the first with the sign that asks, too
    anims = f.anims(FPS_BUTTON)
    if not {"BlinkOn", "BlinkOff"} <= set(anims):
        raise Error(f"the layout {FPS_BUTTON} does not have the two looks of a button")
    for k, sign in enumerate(FPS_SIGNS):
        b, own, picture = f.layout(FPS_BUTTON), FPS_OUR_BUTTON.format(k), f"osmash_sign_{sign}^t"
        b.rename(FPS_BUTTON, own)
        text = b.secs[b.pane("set_txt_00")[0]]
        if text[:4] != b"txt1" or len(text) < 0x84:
            raise Error("the text set_txt_00 is not as this knows it")
        struct.pack_into("<H", text, 0x54, max(TEXT_BYTES, struct.unpack_from("<H", text, 0x54)[0]))
        clear_mark(f, b, FPS_MARK, picture)
        b.group_with("set_txt_00", FPS_MARK)
        if FPS_MARK not in dict(groups_of(b)).get(FPS_LOOKS, ()):
            raise Error(f"the text set_txt_00 is not in the group {FPS_LOOKS}")
        new.append((picture, FPS_CLEAR, mb.picture_like(textures, FPS_CLEAR, sign, clear=True)))
        if not k:
            picture = f"osmash_sign_{FPS_ASK_SIGN}^t"
            clear_mark(f, b, FPS_ASK, picture)
            new.append((picture, FPS_CLEAR, mb.picture_like(textures, FPS_CLEAR, FPS_ASK_SIGN, clear=True)))
        f.put(f"blyt/{own}.bflyt", b.write())
        for anim in anims:
            looks = [seen_as(FPS_MARK, anim == "BlinkOn")] if anim.startswith("Blink") else []
            f.put(f"anim/{own}_{anim}.bflan", anim_with(f.anim(FPS_BUTTON, anim), looks))
        f.list_copy(FPS_BUTTON, own, anims)
        few.set_part(f"set_parts_sub_btn_0{k}", FPS_BUTTON, own)
    few.rename(FPS_LCT, FPS_OUR_LCT)
    f.put(f"blyt/{FPS_OUR_LCT}.bflyt", few.write())
    anims = f.anims(FPS_LCT)
    if "view_01" not in anims:
        raise Error(f"the layout {FPS_LCT} does not have the arrangement view_01")
    for anim in anims:
        f.put(f"anim/{FPS_OUR_LCT}_{anim}.bflan", f.anim(FPS_LCT, anim))
    f.list_copy(FPS_LCT, FPS_OUR_LCT, anims)

    # in the screen: both parts hidden until our arrangement shows them
    screen.copy_part(FPS_LIKE, FPS_BAR, FPS_BAR_LAYOUT, FPS_BAR_LAYOUT, seen=True)
    screen.copy_part(FPS_LIKE_CHOICES, FPS_CHOICES, FPS_LCT, FPS_OUR_LCT, seen=True)
    screen.hide(FPS_BAR)
    screen.hide(FPS_CHOICES)
    sec, names, bodies = screen.secs[screen.pane(FPS_BAR)[0]], screen.names(b"txl1"), screen.materials()
    title, icon = (given_to(sec).get(name) for name in (FPS_TITLE, FPS_ICON))
    if not title or sec[title:title + 4] != b"txt1" or cstr(sec, title + struct.unpack_from("<I", sec, title + 0x80)[0]) != FPS_LIKE_LABEL:
        raise Error(f"the row {FPS_LIKE} is not Radar")
    struct.pack_into("<H", sec, title + 0x54, max(TEXT_BYTES, struct.unpack_from("<H", sec, title + 0x54)[0]))
    put_label(sec, title, FPS_TITLE, FPS_NAME)
    number = struct.unpack_from("<H", sec, icon + MATERIAL)[0] if icon and sec[icon:icon + 4] == b"pic1" else len(bodies)
    place = picture_place(bodies[number], screen.version) if number < len(bodies) else None
    if place is None:
        raise Error(f"the row {FPS_LIKE} is not given the picture {FPS_ICON}")
    was = names[struct.unpack_from("<H", bodies[number], place)[0]]
    new.append((FPS_PICTURE, was, mb.picture_like(textures, was, FPS_ENTRY, part=OPTION_ICON)))
    body = bytearray(bodies[number])            # (a material of its own under the same name, as an animation finds it by that)
    struct.pack_into("<H", body, place, len(names))
    struct.pack_into("<H", sec, icon + MATERIAL, len(bodies))
    screen.set_names(b"txl1", names + [FPS_PICTURE])
    screen.set_materials(bodies + [body])

    # where the six lie: an arrangement for a group of its own, as the parts with the choices are in none of the game's
    selector = next((i for i, s in enumerate(screen.secs) if s[:4] == b"grp1" and FPS_BAR in screen.group(s)[2]
                     and cstr(s[8:8 + (34 if screen.version >= 8 else 24)], 0) == "selector_0"), None)
    if selector is None:
        raise Error(f"the row {FPS_LIKE} is not in the group selector_0")
    ours = [*FPS_ROWS, FPS_BAR, *FPS_THEIR_CHOICES, FPS_CHOICES]
    count_at, first, _names = screen.group(screen.secs[selector])
    grp = bytearray(screen.secs[selector][:first] + bytes(24 * len(ours)))
    put_fixed(grp, 8, FPS_GROUP, count_at - 8, "a group")
    struct.pack_into("<H", grp, count_at, len(ours))
    for k, name in enumerate(ours):
        put_fixed(grp, first + 24 * k, name, 24, "a group")
    screen.secs[selector:selector] = [sized(grp)]
    f.put(f"blyt/{FPS_SCREEN}.bflyt", screen.write())
    moves = [placed(name, at[name][0], y, 1.0) for name, y in zip(FPS_ROWS, heights)] + [placed(FPS_BAR, at[FPS_LIKE][0], heights[5], 1.0, True)]
    moves += [placed(name, at[name][0], heights[k] + at[name][1] - at[FPS_ROWS[k]][1], 1.0) for name, k in FPS_THEIR_CHOICES.items()]
    moves.append(placed(FPS_CHOICES, at[FPS_LIKE_CHOICES][0], heights[5] + at[FPS_LIKE_CHOICES][1] - at[FPS_LIKE][1], 1.0, True))
    coming = f.anim(FPS_SCREEN, "in")
    f.list_new_anim(FPS_SCREEN, FPS_LAY)
    f.put(f"anim/{FPS_SCREEN}_{FPS_LAY}.bflan", anim_of(anim_for(coming, "in", FPS_LAY, FPS_GROUP), moves))
    f.put(mb.TEXTURES, mb.add_pictures(textures, new))
    tell(f"six rows as large as the game's five, {FPS_STEP:.0f} apart, at {', '.join(f'{y:.0f}' for y in heights)}")
    return sarc_write(f.files)


# ---- the side bar ----------------------------------------------------------------------------------------------------------
BAR_SCREEN, BAR_BUTTON, BAR_PANE, BAR_INBOX = "pallet_menu", "pallet_menu_btn0_00", "set_parts_03", "mnu_pallet_inbox"
BAR_OURS, BAR_PLAIN, BAR_MARK, BAR_OPEN = "osmash_btn_letter", "com_white16^s", "osmash_sign", "osmash_open"
BAR_TITLE, BAR_ICON = "set_txt_title_00", "set_icn_00"
ROOMS_PANE, ROOMS_WAS, ROOMS_PICTURE = "set_parts_02", "mnu_pallet_local", "osmash_icon_rooms^s"
ROOMS_ICON = 0.8                                # (as large in its picture as the console is there, by a picture of the bar)


def moves_for(anim, layout, pane):
    """Error: the animation `anim` of `layout` is for groups `pane` is in none of, or has no second frame."""
    a, o = anim_parts(anim)
    at = struct.unpack_from("<H", a, 6)[0]
    if a[at:at + 4] != b"pat1" or struct.unpack_from("<H", a, o + 8)[0] < 2:
        raise Error("an animation of the side bar's is not as this knows it")
    many, groups = struct.unpack_from("<H", a, at + 10)[0], struct.unpack_from("<I", a, at + 16)[0]
    named = [cstr(a[at + groups + 28 * k:at + groups + 28 * k + 28], 0) for k in range(many)]
    if many and not any(pane in names for name, names in groups_of(layout) if name in named):
        raise Error(f"the pane {pane} is not in the groups {' '.join(named)}")


def mark(f, layout, like, name, sign_name, shows, hides, own, before=None):
    """A clear picture `name` in the layout, after the picture `like` or before the pane `before`, that the animation `shows` has seen and
    `hides` not: {the two: their bytes}. own: the layout's name, whose animations they are."""
    names, bodies = layout.names(b"txl1"), layout.materials()
    pane, body = plain_picture(layout, name, len(names), like)
    pane[8] &= 0xFE                             # (not seen until the bar's own animation says so)
    struct.pack_into("<3f", pane, 44, 0.0, 0.0, 0.0)
    struct.pack_into("<4f", pane, 68, 1.0, 1.0, 16.0, 16.0)
    struct.pack_into("<H", pane, MATERIAL, len(bodies))
    layout.set_materials(bodies + [body])
    layout.set_names(b"txl1", names + [sign_name])
    at = layout.pane(before)[0] if before else layout.pane(like)[1]
    layout.secs[at:at] = [pane]
    layout.group_with(like, name)
    out = {}
    for anim, does in ((shows, seen_once_begun(name)), (hides, seen_as(name, False))):
        was = f.anim(own, anim)
        moves_for(was, layout, name)
        out[anim] = anim_with(was, [does])
    return out


def bar_title(part, pane, label, what):
    """Where the button `pane` of the bar is given its name. Error: that is not `label`."""
    title = given_to(part).get(BAR_TITLE)
    if not title or not struct.unpack_from("<I", part, title + 0x80)[0] or cstr(part, title + struct.unpack_from("<I", part, title + 0x80)[0]) != label:
        raise Error(f"the pane {pane} is not {what}")
    return title


def bare_words(text):
    """A text of the game's without its marks (0xE: two numbers, a size in bytes and as much more; 0xF: two numbers), spaces and lines: the
    reading over Japanese words is such a mark, and one of two equal names may have it or be on two lines."""
    units, out, at = [ord(c) for c in text], [], 0
    while at < len(units):
        if units[at] == 0xE:
            at += 4 + (units[at + 3] + 1) // 2 if at + 3 < len(units) else 4
        elif units[at] == 0xF:
            at += 3
        else:
            out.append(chr(units[at]))
            at += 1
    return "".join("".join(out).split()).casefold()


def rooms_titles(texts):
    """((label, "Rooms") of each title that says Local Wireless). texts: [{label: text}] of the game's msg_menu, one for each region. A label
    found in one language is that title in all. Error: there is none."""
    found, theirs = set(), bare_words(ROOMS_THEIRS)
    for by in texts:
        same = {theirs, bare_words(by.get(ROOMS_WAS, ""))} - {""}
        found |= {label for label, text in by.items() if bare_words(text) in same}
    titles = sorted(label for label in found if label.startswith(TITLES))
    if not titles:
        raise Error(f"no title {TITLES}... has the words of {ROOMS_WAS} (with them: {' '.join(sorted(found)) or 'none'})")
    return tuple((label, ROOMS_TEXTS[0][1]) for label in titles)


def reset_labels(texts):
    """The labels under which Options > Sound asks whether to go back to the default. texts: [{label: text}] of one of the game's text files, one
    for each region. They are known by the English text, as rooms_titles' are, or else by the name the script has. (): not in this file.
    The text may hold the tab's name itself or a mark in its place: ours takes the place of all of it, so either is right."""
    found = {label for by in texts for label, text in by.items() if SOUND_ASKED.fullmatch(bare_words(text))}
    return tuple(sorted(found or {label for by in texts for label in by if label == SOUND_ASKS}))


def add_rooms(arc):
    """The side bar's layout archive with Local Wireless as Rooms: its name, and its picture in a material of its own. All else stays as it is,
    the game's picture too. Error: what is not as this knows it."""
    f = Files(arc)
    textures, screen = bytearray(f.get(mb.TEXTURES)), f.layout(BAR_SCREEN)
    ours = screen.secs[screen.pane(ROOMS_PANE)[0]]
    put_label(ours, bar_title(ours, ROOMS_PANE, ROOMS_WAS, "Local Wireless"), BAR_TITLE, ROOMS_NAME)
    at, names, bodies = given_to(ours).get(BAR_ICON), screen.names(b"txl1"), screen.materials()
    number = struct.unpack_from("<H", ours, at + MATERIAL)[0] if at and ours[at:at + 4] == b"pic1" else len(bodies)
    place = picture_place(bodies[number], screen.version) if number < len(bodies) else None
    if place is None:
        raise Error(f"the pane {ROOMS_PANE} is not given the picture {BAR_ICON}")
    was = names[struct.unpack_from("<H", bodies[number], place)[0]]
    body = bytearray(bodies[number])            # (under the same name, as an animation finds it by that)
    struct.pack_into("<H", body, place, len(names))
    struct.pack_into("<H", ours, at + MATERIAL, len(bodies))
    screen.set_names(b"txl1", names + [ROOMS_PICTURE])
    screen.set_materials(bodies + [body])
    f.put(f"blyt/{BAR_SCREEN}.bflyt", screen.write())
    f.put(mb.TEXTURES, mb.add_pictures(textures, [(ROOMS_PICTURE, was, mb.picture_like(textures, was, mb.ROOMS, part=ROOMS_ICON))]))
    return sarc_write(f.files)


def add_bar(arc):
    """The side bar's layout archive with our News in the place of the game's inbox, and our two signs. Every picture of the game's stays as it
    is, and of its panes the letter's alone changes: which button's layout it uses, and its name. Error: what is not as this knows it."""
    f = Files(arc)
    textures = bytearray(f.get(mb.TEXTURES))
    b, screen, anims = f.layout(BAR_BUTTON), f.layout(BAR_SCREEN), f.anims(BAR_BUTTON)
    if not {"SelectOn", "SelectOff"} <= set(anims) or not {"plt_on", "plt_off"} <= set(f.anims(BAR_SCREEN)):
        raise Error("the side bar does not have the animations that open it and pick a button")
    signs = {number: f"osmash_sign_{number}^u" for number in (BAR_SIGN, BAR_OPEN_SIGN)}
    b.rename(BAR_BUTTON, BAR_OURS)
    b.hide("unread")                            # (how many letters of the game's are not read: this one no longer opens them)
    looks = mark(f, b, "set_icn_00", BAR_MARK, signs[BAR_SIGN], "SelectOn", "SelectOff", BAR_BUTTON)
    f.put(f"blyt/{BAR_OURS}.bflyt", b.write())
    for anim in anims:
        f.put(f"anim/{BAR_OURS}_{anim}.bflan", looks.get(anim) or f.anim(BAR_BUTTON, anim))
    f.list_copy(BAR_BUTTON, BAR_OURS, anims)

    ours = screen.secs[screen.pane(BAR_PANE)[0]]
    put_label(ours, bar_title(ours, BAR_PANE, BAR_INBOX, "the inbox"), BAR_TITLE, BAR_NAME)
    screen.set_part(BAR_PANE, BAR_BUTTON, BAR_OURS)
    for anim, body in mark(f, screen, "pic_00", BAR_OPEN, signs[BAR_OPEN_SIGN], "plt_on", "plt_off", BAR_SCREEN, "all_anim").items():
        f.put(f"anim/{BAR_SCREEN}_{anim}.bflan", body)
    f.put(f"blyt/{BAR_SCREEN}.bflyt", screen.write())
    made = mb.add_pictures(textures, [(name, BAR_PLAIN, mb.clear_sign(textures, BAR_PLAIN, number)) for number, name in signs.items()])
    f.put(mb.TEXTURES, mb.in_colour(made, signs.values()))
    return sarc_write(f.files)


# The red mark on our letter. The game's own ("unread", with the number of its letters) is switched by its program, which counts the
# inbox, so that one stays hidden and ours is a picture of its own in the same place: as part of the button it goes where that goes, open
# or closed. It is drawn as long as the button is, and whether it is to be seen is the runtime's: it gives the renderers this picture clear
# while every post is read (gpu_texture.c texture_read, gpu_news.h news_unread).
BAR_UNREAD, BAR_LETTER_PICTURE = "osmash_unread", "mark_0_mail_box^s"
DOT_WIDE, DOT, DOT_EDGE = 48, 13, 3             # (the pane, the mark's radius and the dark ring round it, in the layout's units)
DOT_RED, DOT_DARK = (235, 30, 40), (26, 10, 14)


def unread_mark(w, h):
    """The mark, RGBA: a red disc in a dark ring, clear beside it. The picture may have other sides than the square it is drawn in."""
    out, fine = bytearray(), 4
    for y in range(h):
        for x in range(w):
            far = [math.hypot(((x + (i + 0.5) / fine) / w - 0.5) * DOT_WIDE, ((y + (j + 0.5) / fine) / h - 0.5) * DOT_WIDE) for i in range(fine) for j in range(fine)]
            solid, red = sum(d < DOT + DOT_EDGE for d in far), sum(d < DOT for d in far)
            part = red / solid if solid else 0
            out += bytes(round(a * part + b * (1 - part)) for a, b in zip(DOT_RED, DOT_DARK)) + bytes((255 * solid // len(far),))
    return bytes(out)


def add_unread(arc):
    """The side bar's layout archive, as add_bar made it, with our red mark on the letter. Error: what is not as this knows it."""
    f = Files(arc)
    b = f.layout(BAR_OURS)
    names, bodies = b.names(b"txl1"), b.materials()
    at = b.pane("unread")[0]
    pane, body = plain_picture(b, BAR_UNREAD, len(names), BAR_ICON)
    pane[9], pane[44:84] = b.secs[at][9], b.secs[at][44:84]   # (where the game's own is: its origin, place, turn, scale and size)
    struct.pack_into("<H", pane, MATERIAL, len(bodies))
    b.set_materials(bodies + [body])
    b.set_names(b"txl1", names + [f"osmash_sign_{UNREAD_SIGN}^u"])
    b.secs[at:at] = [pane]
    f.put(f"blyt/{BAR_OURS}.bflyt", b.write())
    f.put(mb.TEXTURES, mb.coloured_after(bytearray(f.get(mb.TEXTURES)), BAR_LETTER_PICTURE, f"osmash_sign_{UNREAD_SIGN}^u", UNREAD_SIGN, unread_mark))
    return sarc_write(f.files)


def main(argv=None):
    ap = argparse.ArgumentParser(description=__doc__.split("\n\n")[0])
    sub = ap.add_subparsers(dest="cmd", required=True)
    j = sub.add_parser("join")
    j.add_argument("script")
    j.add_argument("out")
    j.add_argument("--control", action="store_true", help="joined, but nothing changed")
    j.add_argument("--row", action="store_true", help="the button opens the game's own row")
    j.add_argument("--event", action="store_true", help="Online > Smash: our button in the event button's place")
    j.add_argument("--line", action="append", default=[], metavar="TEXT", help="main_menu_information.lc: a post's name for the running text")
    r = sub.add_parser("row")
    r.add_argument("script", metavar="layout")
    r.add_argument("out")
    r.add_argument("--no-pictures", action="store_true", help="with the game's own pictures")
    o = sub.add_parser("online", help="our button in Online > Smash")
    o.add_argument("script", metavar="layout")
    o.add_argument("out")
    o.add_argument("--event", action="store_true", help="in the event button's place, not Background Matchmaking's")
    v = sub.add_parser("vault", help="our button in Vault > Replays")
    v.add_argument("script", metavar="layout")
    v.add_argument("out")
    p = sub.add_parser("options", help="our signs on three of the game's tiles in Options")
    p.add_argument("script", metavar="layout")
    p.add_argument("out")
    p.add_argument("--plate", action="store_true", help="the shortcut there instead")
    j.add_argument("--start", type=int, default=1, choices=(0, 1, 2), help="option_melee_top.lc: what our row says at first")
    w = sub.add_parser("fps", help="our row in Options > Smash")
    w.add_argument("script", metavar="layout")
    w.add_argument("out")
    s = sub.add_parser("bar", help="our News and Rooms in the side bar")
    s.add_argument("script", metavar="layout")
    s.add_argument("out")
    u = sub.add_parser("sound", help="Options > Sound without its tabs")
    u.add_argument("script", metavar="layout")
    u.add_argument("out")
    g = sub.add_parser("language", help="Options > Language without the languages that have no letters here")
    g.add_argument("script", metavar="layout")
    g.add_argument("out")
    for one in (j, g):
        one.add_argument("--missing", type=lambda t: tuple(map(int, t.split(","))), default=tuple(LANGUAGE_FONTS), help="Options > Language: the save's numbers of what is left out")
    args = ap.parse_args(argv)
    with open(args.script, "rb") as f:
        data = f.read()
    if args.cmd == "row":
        made = add_row(data, not args.no_pictures)
    elif args.cmd == "online":
        made = add_online(data, place=ONLINE_PLACES[args.event])
    elif args.cmd == "vault":
        made = add_vault(data)
    elif args.cmd == "options":
        made = (add_options if args.plate else add_option_tiles)(data)
    elif args.cmd == "bar":
        made = add_unread(add_bar(add_rooms(data)))
    elif args.cmd == "fps":
        made = add_fps_row(data)
    elif args.cmd == "sound":
        made = less_sound(data)
    elif args.cmd == "language":
        made = less_language(data, args.missing)
    elif os.path.basename(args.script) == os.path.basename(SOUND_SCRIPT):
        made = join_sound(data)
    elif os.path.basename(args.script) == os.path.basename(LANGUAGE_SCRIPT):
        made = join_language(data, args.missing)
    elif os.path.basename(args.script) == os.path.basename(LINE_SCRIPT):
        made = join_line(data, line_texts(args.line))
    elif os.path.basename(args.script) == os.path.basename(FPS_SCRIPT):
        made = join_fps_row(data, args.start)
    elif os.path.basename(args.script) == os.path.basename(VAULT_SCRIPT):
        made = join_vault(data)
    elif os.path.basename(args.script) == os.path.basename(ONLINE_SCRIPT):
        made = join_online(data, ONLINE_PLACES[args.event])
    elif os.path.basename(args.script) == os.path.basename(OTHER_SCRIPT):
        made = join_other(data)
    else:
        made = join(data, "control" if args.control else "row" if args.row else "1")
    with open(args.out, "wb") as f:
        f.write(made)


if __name__ == "__main__":
    try:
        main()
    except (Error, OSError) as e:
        sys.exit(f"menu_level: {e}")
