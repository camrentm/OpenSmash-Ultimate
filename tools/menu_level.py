#!/usr/bin/env python3
"""A second level of the game's main menu behind OpenSmash's button: our own few lines joined to the menu's script.

Usage:
  menu_level.py join <main_menu_layer_top.lc> <out.lc> [--control]      what tools/mods.py does under SSBU_MENU_LEVEL

An experiment (SSBU_MENU_LEVEL=1, only with SSBU_SHOP_MENU=1). The menu's top row is a compiled Lua 5.3 script that
returns a table; its function `initialize` lists the row's buttons in self.button_table: five of them open a level of the
menu (`state`), the shop's calls a function (`func_decide`). This makes a script that does the same and then gives the
shop's button, OpenSmash's here, the state of Games & More, so that A on it opens that level. As Lua it would be:

    local layer = (function(...) <the player's script, as it is> end)(...)
    local initialize = layer.initialize
    layer.initialize = function(self, ...)
      local result = initialize(self, ...)
      local buttons = self.button_table
      local other = buttons[button.OTHER]
      if other and other.state then buttons[button.ESHOP] = {parts = "set_parts_btn_eshop", state = other.state} end
      return result
    end
    return layer

The state is taken from the Games & More entry as the game runs, so no number of the game's is written here. With
--control (SSBU_MENU_LEVEL=control) the same script without the three lines in the middle: whether the game takes a
joined script at all can then be told from whether the change is right.

The player's PC has no Lua compiler, so the two functions are put together here, instruction by instruction, and the
player's script goes in between byte for byte: a function in our main function, the way luac's joined scripts hold theirs.
One byte of it changes. A main function finds the globals in the loader's hand (its one upvalue is marked "of the caller's
registers"); inside ours it takes them from ours ("of the caller's upvalues"). The header is the player's own, so the sizes
of its numbers are too; a script of another form is refused, and the button then stays as it is without this.

Nothing of the game is in this file, only the names our function has to use. How the script is put together was read from
one player's files (tools/dev/main_menu_probe.py). That button_table is a table by button.<NAME> is inferred from the order
its names have there: when it isn't, nothing is changed and the button goes on asking for the shop.

Formats: Lua 5.3's, from its published source (ldump.c, lundump.c, lopcodes.h), checked against luac5.3 and lua5.3."""
import argparse
import os
import struct
import sys

sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
from css_layout import Error  # noqa: E402

SCRIPT = "ui/script/menu/main/main_menu_layer_top.lc"
NAMES = ("initialize", "button_table", "button", "OTHER", "ESHOP", "parts", "state", "set_parts_btn_eshop")


# ---- reading a compiled script (the probe uses this too) ---------------------------------------------------------
LUA_DATA = b"\x19\x93\r\n\x1a\n"
MAX_DEPTH = 200                                 # (Lua's own limit on functions in functions)
(MOVE, LOADK, LOADKX, LOADBOOL, LOADNIL, GETUPVAL, GETTABUP, GETTABLE, SETTABUP, SETUPVAL, SETTABLE, NEWTABLE,
 SELF) = range(13)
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


def write_function(code, constants, upvalues, functions, params, stack, int_size, source=b"\0"):
    """A function as Lua 5.3 dumps it, stripped (no lines, no names); `functions`: dumped ones. It takes `...`."""
    def count(n):
        return n.to_bytes(int_size, "little")
    out = [source, count(0), count(0), bytes((params, 1, stack)), count(len(code)), struct.pack(f"<{len(code)}I", *code)]
    out.append(count(len(constants)))
    for text in constants:   # (names only, all of them short: a byte of length, its own end included)
        raw = text.encode()
        out += [b"\x04", bytes((len(raw) + 1,)), raw]
    out += [count(len(upvalues))] + [bytes(u) for u in upvalues]
    out += [count(len(functions))] + list(functions) + [count(0)] * 3
    return b"".join(out)


def our_initialize(change, int_size):
    """The function put in the place of the layer's `initialize`. Upvalues: that one (register 1 of our main), globals."""
    names = ["button_table", "button", "OTHER", "state", "parts", "set_parts_btn_eshop", "ESHOP"]
    k = {n: K | i for i, n in enumerate(names)}
    code = [ins(GETUPVAL, 1, 0), ins(MOVE, 2, 0), ins(VARARG, 3, MULTI), ins(CALL, 1, MULTI, 2)]
    if change:
        code += [
            ins(GETTABLE, 2, 0, k["button_table"]),
            ins(GETTABUP, 3, 1, k["button"]),
            ins(GETTABLE, 4, 3, k["OTHER"]), ins(GETTABLE, 4, 2, 4),
            ins(TEST, 4, 0, 0), jump(8),                       # (no such entry: nothing is changed)
            ins(GETTABLE, 4, 4, k["state"]),
            ins(TEST, 4, 0, 0), jump(5),
            ins(NEWTABLE, 5, 0, 2),
            ins(SETTABLE, 5, k["parts"], k["set_parts_btn_eshop"]), ins(SETTABLE, 5, k["state"], 4),
            ins(GETTABLE, 3, 3, k["ESHOP"]), ins(SETTABLE, 2, 3, 5)]
    code += [ins(RETURN, 1, 2), ins(RETURN, 0, 1)]
    return write_function(code, names if change else [], [(1, 1), (0, 0)], [], 1, 6, int_size)


def every_name(f):
    names = {str(c) for c in f.constants if isinstance(c, Str)}
    return names.union(*map(every_name, f.functions))


def join(data, change=True):
    """The compiled script `data` with ours around it; change=False: ours changes nothing. Error: not one this knows."""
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
    missing = [n for n in NAMES if n not in every_name(main)]
    if missing:
        raise Error("it does not name " + ", ".join(missing))
    theirs = bytearray(data[main.at:])
    theirs[main.upvalues_at - main.at] = 0   # (its globals: our main's upvalue 0, no longer the loader's)
    code = [wide(CLOSURE, 0, 0), ins(VARARG, 1, MULTI), ins(CALL, 0, MULTI, 2),
            ins(GETTABLE, 1, 0, K | 0), wide(CLOSURE, 2, 1), ins(SETTABLE, 0, K | 0, 2),
            ins(RETURN, 0, 2), ins(RETURN, 0, 1)]
    # (the source's name is theirs, so an error in the game's log names the same script as ever)
    return header + b"\x01" + write_function(code, ["initialize"], [(1, 0)], [bytes(theirs), our_initialize(change, b.int_size)],
                                             0, 4, b.int_size, data[main.at:main.source_end])


def main(argv=None):
    ap = argparse.ArgumentParser(description=__doc__.split("\n\n")[0])
    sub = ap.add_subparsers(dest="cmd", required=True)
    j = sub.add_parser("join")
    j.add_argument("script")
    j.add_argument("out")
    j.add_argument("--control", action="store_true", help="joined, but nothing changed")
    args = ap.parse_args(argv)
    with open(args.script, "rb") as f:
        data = f.read()
    joined = join(data, not args.control)
    with open(args.out, "wb") as f:
        f.write(joined)


if __name__ == "__main__":
    try:
        main()
    except (Error, OSError) as e:
        sys.exit(f"menu_level: {e}")
