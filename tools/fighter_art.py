#!/usr/bin/env python3
"""Fighter pictures for the launcher's menus, out of the player's own game.

    fighter_art.py --out <dir> [--romfs-cfg <romfs.cfg>] <type>:<fighter>[:<colour>] ...

The game keeps a finished picture of every fighter for its own menus, one file a costume colour:
ui/replace/chara/chara_<type>/chara_<type>_<fighter>_<colour>.bntx, or the same under ui/replace_patch
for the later ones (runtime/hle_fighter_registry.c asks for them by the same names). Each one asked for
is written into <dir> as chara_<type>_<fighter>_<colour>.bntx, unchanged; the launcher turns it into a
picture there and deletes it (OpenSmash.Avalonia/Core/FighterArt.cs). Nothing is sent anywhere, and
nothing is written outside <dir>.

One line for each: "ok <name>" or "none <name>" (not in this game). Exit code 2 when the game's files
are not there or cannot be read.
"""
import argparse
import os
import re
import sys

sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
import arc  # noqa: E402

FOLDERS = ("ui/replace/chara", "ui/replace_patch/chara")
SPEC = re.compile(r"(\d(?:_\d)?):([a-z0-9_]+)(?::(\d\d))?")


def picture(spec):
    """(name, paths to try) of a "<type>:<fighter>[:<colour>]"."""
    m = SPEC.fullmatch(spec)
    if not m:
        raise SystemExit(f"not a <type>:<fighter>[:<colour>]: {spec}")
    folder = f"chara_{m[1]}"
    name = f"{folder}_{m[2]}_{m[3] or '00'}"
    return name, [f"{root}/{folder}/{name}.bntx" for root in FOLDERS]


def extract(game, specs, out, log=print):
    """Write every picture asked for into `out`; returns how many were there."""
    os.makedirs(out, exist_ok=True)
    n = 0
    for spec in specs:
        name, paths = picture(spec)
        data = next((d for d in map(game.get, paths) if d), None)
        if data is None:
            log(f"none {name}")
            continue
        target = os.path.join(out, name + ".bntx")
        with open(target + ".tmp", "wb") as f:
            f.write(data)
        os.replace(target + ".tmp", target)   # (never half a file under the name the launcher reads)
        log(f"ok {name}")
        n += 1
    return n


def game_cfg(modules):
    """The game as it is (tools/mods.py keeps it aside when mods are built into romfs.cfg), else what there is."""
    vanilla = os.path.join(modules, "romfs_vanilla.cfg")
    return vanilla if os.path.isfile(vanilla) else os.path.join(modules, "romfs.cfg")


def main(argv=None):
    ap = argparse.ArgumentParser(description="Fighter pictures out of the player's own game.")
    ap.add_argument("pictures", nargs="+", help="<type>:<fighter>[:<colour>]")
    ap.add_argument("--out", required=True)
    ap.add_argument("--romfs-cfg", default=game_cfg(os.path.join(arc.ROOT, "dump", "modules")))
    a = ap.parse_args(argv)
    for spec in a.pictures:
        picture(spec)
    if not os.path.isfile(a.romfs_cfg):
        print("the game's files are not set up", file=sys.stderr)
        return 2
    try:
        extract(arc.Arc(a.romfs_cfg), a.pictures, a.out)
    except (OSError, SystemExit) as e:   # (arc.py says a damaged or other game with SystemExit)
        print(f"the game's files could not be read: {e}", file=sys.stderr)
        return 2
    return 0


if __name__ == "__main__":
    sys.exit(main())
