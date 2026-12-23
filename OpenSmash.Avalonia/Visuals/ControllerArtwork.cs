// Settings > Controls > Button layout: everything about one controller on one page. The controller in the middle shows what
// is pressed as the game would take it; around it, the button for each of the console's buttons (press one, then the pad's
// button for it) and each stick's dead zone, range and calibration. What it changes: RemapState (RemapArtwork.cs) and
// StickState (StickArtwork.cs), both reading the one pad opened here while the page is shown.
using System.Drawing;
using Avalonia.Input;
using Avalonia.Threading;
using OpenSmash.Launcher;
namespace OpenSmash.Visuals;

// The pads, opened once for the page's two states and closed when both are done with them.
internal sealed class SharedPads(IPadSource pads, int users) : IPadSource
{
    int left = users;
    public string Problem => pads.Problem;
    public IReadOnlyList<PadDevice> Pads() => pads.Pads();
    public ISet<string> Pressed(uint id) => pads.Pressed(id);
    public (int X, int Y) Stick(uint id, bool right) => pads.Stick(id, right);
    public void Dispose() { if (--left == 0) pads.Dispose(); }
}

// controllers.ini as it is now, read again only when it has changed: the page asks for it many times a frame.
internal sealed class PadFile(string path)
{
    (DateTime At, long Size) read; string text = "";
    public string Text()
    {
        try
        {
            var file = new FileInfo(path);
            if (!file.Exists) { read = default; return text = ""; }
            var now = (file.LastWriteTimeUtc, file.Length);
            if (now != read) { text = File.ReadAllText(path); read = now; }
            return text;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { return ""; }
    }
    public void Forget() => read = default;
}

// What each of the console's buttons is on a pad, as the game works it out (runtime/hle_pad.c dev_configure).
internal sealed class PadLayout
{
    public readonly bool GameCube;   // (it plays as a GameCube controller: L and R are its triggers, Z the console's ZR)
    readonly bool gameCubePad; readonly string type;
    readonly Dictionary<string, (string[] Controls, string From, bool Own)> buttons = [];

    public PadLayout(string ini, PadDevice pad)
    {
        type = pad.Type.ToLowerInvariant();
        gameCubePad = type == "gamecube" || pad.Name.Contains("gamecube", StringComparison.OrdinalIgnoreCase);
        var layers = PadProfile.Layers(ini, pad.Guid, pad.Name, pad.Type);
        string Last(string key) => layers.Select(l => l.Keys.GetValueOrDefault(key)).LastOrDefault(v => v != null)?.ToLowerInvariant() ?? "";
        GameCube = Last("style") is var style && (style == "gamecube" || style != "pro" && gameCubePad);
        bool letters = gameCubePad || Last("layout") == "labels" && type.StartsWith("xbox");
        foreach (string b in PadProfile.Buttons)
        {
            string value = PadProfile.Positional[b], from = "";
            if (letters) value = (b, gameCubePad) switch { ("A", _) => "south", ("X", true) or ("B", false) => "east", ("B", true) or ("X", false) => "west", ("Y", _) => "north", _ => value };
            if (GameCube) value = b switch { "L" => "lefttrigger", "R" => "righttrigger", "ZR" => gameCubePad ? "rightshoulder" : "rightshoulder, leftshoulder", "ZL" => "none", _ => value };
            foreach (var (section, keys) in layers) if (keys.TryGetValue(b, out var v)) (value, from) = (v, section);
            buttons[b] = (value.Split(',', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries), from, from.Equals(PadProfile.SectionFor(pad.Guid), StringComparison.OrdinalIgnoreCase));
        }
    }

    public bool Changed(string button) => buttons[button].Own;
    public string From(string button) => buttons[button].From;
    public bool Pressed(string button, ISet<string> held) => buttons[button].Controls.Any(held.Contains);
    public string Shown(string button) => buttons[button].Controls is [var only] && only.StartsWith("dp") ? only : string.Join(" / ", buttons[button].Controls.Select(Name));   // ("dpup" alone: drawn, not written)

    // A control by what is printed on this kind of pad.
    public string Name(string control)
    {
        string? n = null;
        if (gameCubePad) n = control switch { "south" => "A", "east" => "X", "west" => "B", "north" => "Y", "lefttrigger" => "L", "righttrigger" => "R", "rightshoulder" => "Z", "start" => "Start", _ => null };
        else if (type.StartsWith("xbox")) n = control switch { "south" => "A", "east" => "B", "west" => "X", "north" => "Y", "leftshoulder" => "LB", "rightshoulder" => "RB", "lefttrigger" => "LT", "righttrigger" => "RT", "back" => "View", "start" => "Menu", "leftstick" => "LS", "rightstick" => "RS", _ => null };
        else if (type.StartsWith("ps")) n = control switch { "south" => "\u00d7", "east" => "\u25cb", "west" => "\u25a1", "north" => "\u25b3", "leftshoulder" => "L1", "rightshoulder" => "R1", "lefttrigger" => "L2", "righttrigger" => "R2", "back" => type == "ps5" ? "Create" : "Share", "start" => "Options", _ => null };
        else if (type.StartsWith("switch") || type.StartsWith("joycon")) n = control switch { "south" => "B", "east" => "A", "west" => "Y", "north" => "X", "leftshoulder" => "L", "rightshoulder" => "R", "lefttrigger" => "ZL", "righttrigger" => "ZR", "back" => "-", "start" => "+", _ => null };
        n ??= control switch { "leftstick" => "L3", "rightstick" => "R3", _ => null };
        return n ?? UiLocale.Text(PadProfile.SourceLabel(control));
    }
}

public sealed partial class ClassicSurface
{
    RemapState? _remap; StickState? _sticks;
    DispatcherTimer? _remapTimer;
    bool _padsOpen;            // (the list of controllers)
    string _padSays = "";      // (the last thing either of the two had to say)
    (string Ini, PadDevice Pad, string Language, PadLayout Layout)? _padLayout;
    internal Func<IPadSource>? PadSourceFactory { get; set; }   // (tests: simulated pads; null: the game's SDL)
    internal RemapState? Remap => _remap;
    internal StickState? Sticks => _sticks;

    void EnterRemap()
    {
        _remapFocus = _padSays = _heardButtons = _heardSticks = ""; _padsOpen = false; _padLayout = null;
        if (Project == null) return;
        string root = Project.Root, ini = Project.ConfigFile("controllers.ini");
        SharedPads? shared = null;
        IPadSource Open() => shared ??= new SharedPads(PadSourceFactory?.Invoke() ?? PadSources.ForProject(root), 2);
        _remap = new RemapState(ini, Open) { Printed = c => Layout()?.Name(c), Known = b => b is "ZR" or "PLUS" && Layout()?.GameCube == true ? ConsoleName(b, true) : null }; _sticks = new StickState(ini, Open);
        _remap.Start(); _sticks.Start();
        // (read once for every frame while the window draws; the timer is for when it does not)
        _remapTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(16) };
        _remapTimer.Tick += (_, _) => PollPads();
        _remapTimer.Start();
    }

    void LeaveRemap()
    {
        _remapTimer?.Stop(); _remapTimer = null;
        _sticks?.Drop();
        _remap?.Stop(); _remap = null; _sticks?.Stop(); _sticks = null;
        _padsOpen = false;
    }

    long _padsPolled;
    void PollPads()
    {
        if (_remap is not { } r || _sticks is not { } st) return;
        if (FrozenTime == null && System.Diagnostics.Stopwatch.GetElapsedTime(_padsPolled).TotalMilliseconds < 3) return;
        _padsPolled = System.Diagnostics.Stopwatch.GetTimestamp();
        Said(() => { r.Poll(); st.Poll(); });
        if (r.Selected != null && st.Selected != r.Selected) st.Choose(st.Pads.ToList().IndexOf(r.Selected));   // (one unplugged: both on the same next one)
    }
    // Does something with the pad and keeps what came of it for the help line.
    void Said(Action what) { what(); Heard(); }
    string _heardButtons = "", _heardSticks = "";
    void Heard()
    {
        if (_remap?.Status is { } a && a != _heardButtons) _padSays = _heardButtons = a;
        if (_sticks?.Status is { } b && b != _heardSticks) _padSays = _heardSticks = b;
    }

    PadLayout? Layout()
    {
        if (_remap?.Selected is not { } pad) return null;
        string ini = _remap.IniText();
        if (_padLayout is not { } l || l.Ini != ini || l.Pad != pad || l.Language != UiLocale.Language) _padLayout = l = (ini, pad, UiLocale.Language, new PadLayout(ini, pad));
        return l.Layout;
    }

    bool ActivateRemap(string id)
    {
        if (id == "nav:back") { Navigate("settings"); return true; }
        if (_remap is not { } r || _sticks is not { } st) return false;
        bool wasOpen = _padsOpen, known = true;
        _padsOpen = false;
        Said(() =>
        {
            if (id == "remap:pads") _padsOpen = !wasOpen && !st.Measuring && r.Pads.Count > 1;
            else if (id.StartsWith("remap:pad:") && int.TryParse(id[10..], out int pad)) { r.Choose(pad); st.Choose(pad); _padSays = ""; _remapFocus = _keys ? "remap:pads" : ""; }
            else if (id.StartsWith("remap:set:")) { st.Cancel(); r.BeginCapture(id[10..]); }
            else if (id.StartsWith("remap:clear:")) { r.Write(id[12..], null); _remapFocus = _keys ? "remap:set:" + id[12..] : ""; }
            else if (id is "remap:dpad_moves" or "remap:stick_taunts") r.Toggle(id[6..]);
            else if (id == "remap:reset") { st.Reset(); r.ResetPad(); }
            else if (id is "sticks:calibrate:0" or "sticks:calibrate:1") { r.CancelCapture(); st.Calibrate(id[^1] - '0'); _padSays = ""; }
            else known = StickSliderOf(id) != null;   // (a press sets a slider: DragStickSlider)
        });
        return known;
    }

    // Arrows move between the page's parts by position (none is focused until the first arrow), Enter presses one, Left and
    // Right move a slider. Esc closes the list, then stops waiting for a button or a calibration, then goes back.
    string _remapFocus = "";
    internal string RemapFocus => _remapFocus;
    static bool RemapFocusable(string id) => id.StartsWith("remap:") || id.StartsWith("sticks:") || id == "settings:pads";

    bool HandleRemapKey(Key key)
    {
        if (key == Key.Escape)
        {
            bool stopped = false;
            if (_padsOpen) { _padsOpen = false; _remapFocus = _keys ? "remap:pads" : ""; return true; }
            Said(() => stopped = _remap?.CancelCapture() == true || _sticks?.Cancel() == true);
            if (!stopped) Navigate("settings");
            return true;
        }
        if (_keys && key is Key.Left or Key.Right && _sticks is { } r && StickSliderOf(_remapFocus) is { } sl)
        {
            int step = key == Key.Right ? 1 : -1;
            Said(() => { if (sl.Dz) r.SetDeadzone(sl.Stick, r.Deadzone[sl.Stick] + step); else r.SetRange(sl.Stick, r.Range[sl.Stick] + step); });
            return true;
        }
        var items = _hits.Where(h => RemapFocusable(h.Id) && (!_padsOpen || h.Id.StartsWith("remap:pad"))).ToList();
        int at = items.FindIndex(h => h.Id == _remapFocus);
        if (key == Key.Enter)
        {
            if (_keys && at >= 0) Activate(_remapFocus);
            return true;
        }
        if (key is not (Key.Up or Key.Down or Key.Left or Key.Right)) return false;
        bool shown = _keys;
        _keys = true; _hover = "";
        if (items.Count == 0) return true;
        if (at < 0 || !shown) { _remapFocus = items[Math.Max(at, 0)].Id; return true; }
        var c = items[at].R;
        float cx = c.X + c.Width / 2, cy = c.Y + c.Height / 2;
        bool sideways = key is Key.Left or Key.Right;
        var next = new List<(string Id, float Along, float Off)>();
        foreach (var (id, r2) in items)
        {
            float dx = r2.X + r2.Width / 2 - cx, dy = r2.Y + r2.Height / 2 - cy;
            float along = key switch { Key.Up => -dy, Key.Down => dy, Key.Left => -dx, _ => dx };
            if (along <= 1 || sideways && (r2.Bottom <= c.Top || r2.Top >= c.Bottom)) continue;   // (Left / Right: the same row)
            if (!sideways && (r2.Right <= c.Left - 40 * _s || r2.Left >= c.Right + 40 * _s)) along += 2000 * _s;   // (Up / Down: the same column first)
            next.Add((id, along, Math.Abs(sideways ? dy : dx)));
        }
        if (next.Count == 0) return true;
        float near = next.Min(n => n.Along), band = sideways ? 1 : 10 * _s;
        _remapFocus = next.Where(n => n.Along <= near + band).MinBy(n => n.Off).Id;
        return true;
    }

    // ---- the page ----
    const float PadWide = 880;   // (a window narrower than this has no room for the controller between the two columns)

    void PaintRemap(Graphics g, int W, int H)
    {
        PaintSectionHead(g, "Button layout", sub: true); Heard();
        float s = _s, wide = W / s; bool roomy = wide >= PadWide;
        float margin = roomy ? Math.Min(40, (wide - PadWide) / 2 + 24) : 24, between = roomy ? 26 : 18, side = roomy ? Math.Clamp((wide - 2 * margin) * .245f, 236, 310) : (wide - 2 * margin - between) / 2;
        if (roomy && wide > 1360) margin = (wide - 1280) / 2;
        float left = margin, right = wide - margin - side, midX = left + side + between, midW = right - between - midX, top = 148, bottom = 720 - StatusH - 20;
        var r = _remap; var st = _sticks; var sel = r?.Selected; var pads = r?.Pads ?? []; var layout = Layout();
        bool ready = r?.Ready == true, measuring = st?.Measuring == true;
        bool At(string id) => _hover == id || _hover == "" && _keys && _remapFocus == id;
        var held = r?.Held ?? new HashSet<string>();
        bool Down(string b) => layout?.Pressed(b, held) == true;
        bool cube = layout?.GameCube ?? false;
        string focus = r?.Capturing ?? "";   // (the button the page is about: waited for, pointed at, or reached by the keys)
        foreach (string b in PadProfile.Buttons) if (focus == "" && (At("remap:set:" + b) || At("remap:clear:" + b))) focus = b;

        // which controller
        float pickH = 38, pickW = roomy ? Math.Min(midW, 400) : wide - 2 * margin - 196, pickX = roomy ? midX + (midW - pickW) / 2 : left;
        if (sel == null) OptPill(g, "No controller connected", pickX * s, top * s, pickW * s, pickH * s, false, false);
        else
        {
            bool many = pads.Count > 1 && !measuring;
            if (many && (_padsOpen || At("remap:pads"))) CellFrame(g, pickX * s, top * s, pickW * s, pickH * s);
            OptPill(g, sel.Name, pickX * s, top * s, pickW * s, pickH * s, true, true, arrow: many, Hov("remap:pads", many && _hover == "remap:pads"));
            if (many) AddHit("remap:pads", pickX * s, top * s, pickW * s, pickH * s);
        }

        // the console's buttons: a name over what presses it (beside it where there is less room), the one under the frame last
        var later = new List<Action>();
        void Cell(string b, string label, float x, float y, float w, float h, bool beside)
        {
            void Paint() => PadCell(g, b, label, x * s, y * s, w * s, h * s, beside, layout, ready && !measuring, focus == b, Down(b));
            if (focus == b) later.Add(Paint); else Paint();
        }
        const float name = 23;
        float cellH = roomy ? 33 : 30;
        // along the top of the controller: shoulders, minus and plus
        string[] row = cube ? ["L", "PLUS", "ZR", "R"] : ["ZL", "L", "MINUS", "PLUS", "R", "ZR"];
        float rowY = top + pickH + (roomy ? 14 : 12), rowX = roomy ? midX : left, rowW = roomy ? midW : wide - 2 * margin, gap = roomy ? 12 : 10;
        float each = Math.Min(104, (rowW - gap * (row.Length - 1)) / row.Length); rowX += (rowW - each * row.Length - gap * (row.Length - 1)) / 2;
        for (int i = 0; i < row.Length; i++) Cell(row[i], ConsoleName(row[i], cube), rowX + i * (each + gap), rowY, each, name + cellH, false);

        // the columns
        float colTop = roomy ? top : rowY + name + cellH + 14, title = roomy ? 30 : 26, inset = 14, slide = roomy ? 42 : 36, rad = roomy ? 52 : 43;
        float stickH = title + 12 + 2 * rad + 10 + 2 * slide + 6, four = (roomy ? name : 0) + cellH, foursH = title + 10 + 2 * four + 8 + 14, flipH = roomy ? 42 : 36;
        float space = Math.Min(30, (bottom - colTop - stickH - foursH - flipH) / 2);
        void Fours(string head, float x, float y, (string Button, string Label)[] four4)
        {
            PadGroup(g, head, x * s, y * s, side * s, foursH * s, title * s);
            float cw = (side - 2 * inset - 12) / 2;
            for (int i = 0; i < 4; i++) Cell(four4[i].Button, four4[i].Label, x + inset + i % 2 * (cw + 12), y + title + 10 + i / 2 * (four + 8), cw, four, !roomy);
        }
        void Flip(string key, string label, float x, float y)
        {
            string id = "remap:" + key; bool on = At(id), set = sel != null && r?.Effective(key).Equals("on", StringComparison.OrdinalIgnoreCase) == true;
            float pw = roomy ? 48 : 46, ctl = 2 * pw + 8, split = side - ctl - 30;
            var (names, npx, _) = OptName(label, 17 * s, (split - flipH * .3f - 14) * s);
            OptRow(g, x * s, y * s, side * s, flipH * s, (x + split) * s, "", names, npx, on, on ? OptSince(id) : 1, ready);
            OptChoices(g, key, id, ["Off", "On"], [0, 1], set ? 1 : 0, (x + side - 11 - ctl) * s, (y + 7) * s, pw * s, (flipH - 14) * s, 8 * s, ready, 15 * s);
            if (ready) AddHit(id, x * s, y * s, side * s, flipH * s);
        }
        PadStick(g, 0, "Left stick", left, colTop, side, stickH, title, inset, rad, slide, layout, ready, Cell);
        Fours("D-pad", left, colTop + stickH + space, [("LEFT", "<"), ("UP", "^"), ("DOWN", "v"), ("RIGHT", ">")]);
        Fours("Buttons", right, colTop, [("X", "X"), ("A", "A"), ("Y", "Y"), ("B", "B")]);
        PadStick(g, 1, cube ? "C-stick" : "Right stick", right, colTop + foursH + space, side, stickH, title, inset, rad, slide, layout, ready, Cell);
        float flipY = colTop + stickH + foursH + 2 * space;
        Flip("dpad_moves", "D-pad moves", left, flipY);
        Flip("stick_taunts", "Stick taunts", right, flipY);

        // the controller, and what is about all of it
        bool Focused(string id) => _keys && _hover == "" && _remapFocus == id;
        if (roomy)
        {
            float btn = flipY, from = rowY + name + cellH + 20, room = btn - 22 - from, w = Math.Min(midW, room * 300 / 236), x = midX + (midW - w) / 2;
            PaintController(g, x * s, (from + (room - w * 236 / 300) / 2 + w * 18 / 300) * s, w * s, cube, focus, r?.Capturing != null, Down, st?.Left ?? default, st?.Right ?? default);
            float bw = (midW - 16) / 2;
            OptButton(g, "remap:reset", "Reset controller", "retry", midX * s, btn * s, bw * s, flipH * s, ready, Focused("remap:reset"));
            OptButton(g, "settings:pads", midW < 440 ? "controllers.ini" : "Open controllers.ini", "opt:page", (midX + bw + 16) * s, btn * s, bw * s, flipH * s, Project != null, Focused("settings:pads"));
        }
        else OptButton(g, "remap:reset", "Reset controller", "retry", (wide - margin - 178) * s, top * s, 178 * s, pickH * s, ready, Focused("remap:reset"));
        foreach (var paint in later) paint();

        // the help line: what to do now, else what was just done
        string says = r?.Capturing != null ? r.Status : measuring ? StickCalibration.Prompt(st!.Cal.Now) : "";
        if (says != "") _help = UiLocaleText(says);
        else if (_help == "") _help = UiLocaleText(_padSays != "" ? _padSays : "Changes apply the next time the game starts.");

        if (_padsOpen && sel != null)
        {   // (the list, over the page, as a Settings row's: DetailsArtwork.cs PaintDropdown)
            float itemH = 40, ly = top + pickH + 9;
            ListBox(g, pickX * s, ly * s, pickW * s, (pads.Count * itemH + 8) * s);
            for (int i = 0; i < pads.Count; i++)
            {
                string id = "remap:pad:" + i; float iy = (ly + 4 + i * itemH) * s, px = 18 * s;
                ListLine(g, pickX * s, iy, pickW * s, itemH * s, pads[i] == sel, At(id));
                px *= Math.Min(1, (pickW - 60) * s / WordWidth(pads[i].Name, px));
                PaintWord(g, pads[i].Name, (pickX + 18) * s + WordWidth(pads[i].Name, px) / 2, iy + itemH * s / 2, px, OptInk);
                AddHit(id, pickX * s, iy, pickW * s, itemH * s);
            }
        }
    }

    // A console button's name on the page; as a GameCube controller, by its letters.
    static string ConsoleName(string b, bool cube) => (b, cube) switch { ("PLUS", true) => "Start", ("ZR", true) => "Z", ("PLUS", _) => "+", ("MINUS", _) => "-", _ => b };

    // The yellow frame round a small part.
    void CellFrame(Graphics g, float x, float y, float w, float h)
    {
        float s = _s;
        foreach (var (o, c) in new[] { (7f, Color.Black), (5.5f, Color.FromArgb(255, 255, 222, 66)), (2f, Color.Black) })
            using (var p = ArtworkTheme.RoundRect(x - o * s, y - o * s, w + 2 * o * s, h + 2 * o * s, (5 + o) * s)) using (var b = new SolidBrush(A(c))) g.FillPath(b, p);
    }

    // A group's card: a dark head with its name, pale under it.
    void PadGroup(Graphics g, string title, float x, float y, float w, float h, float head) =>
        Still(g, $"padgroup:{title}:{head}", x, y, w, h, 8 * _s, (d, l, t) =>
        {
            float s = _s;
            OptEdge(d, l, t, w, h);
            using (var b = new SolidBrush(OptPale)) d.FillRectangle(b, l, t, w, h);
            using (var b = new SolidBrush(OptSlate)) d.FillRectangle(b, l, t, w, head);
            Hatch(d, l, t, w, head, .055f, 7);
            var (names, px, tw) = OptName(title, 17 * s, w - 84 * s);
            PaintWord(d, names[0], l + 14 * s + tw / 2, t + head / 2, px, Color.White);
        });

    // One console button: its name, and the control that presses it. Lit while it is pressed.
    void PadCell(Graphics g, string b, string label, float x, float y, float w, float h, bool beside, PadLayout? layout, bool enabled, bool on, bool down)
    {
        float s = _s, name = beside ? 0 : 23 * s, bx = x, by = y + name, bw = w, bh = h - name;
        string id = "remap:set:" + b, undo = "remap:clear:" + b, text = layout?.Shown(b) ?? "";
        bool capturing = _remap?.Capturing == b, changed = layout?.Changed(b) == true, hot = _hover == undo || _hover == "" && _keys && _remapFocus == undo;
        if (on) CellFrame(g, bx, by, bw, bh);
        float lit = Glide("cell:" + b, down ? 1 : 0, 40), beat = capturing ? .5f + .5f * MathF.Sin((float)(Now % 100) * 6) : 0;
        lit = MathF.Round(lit * 4) / 4; beat = MathF.Round(beat * 6) / 6;
        bool undoable = changed && !capturing;
        Still(g, $"cell:{label}:{text}:{beside}:{layout != null}:{on}:{lit}:{capturing}:{beat}:{undoable}:{hot}", x, y, w, h, 6 * s, (d, l, t) =>
        {
            float top = t + name, k = 2 * s;
            Color fill = capturing ? ArtworkTheme.Mix(Color.FromArgb(255, 248, 202, 66), Color.White, .55f * beat) : ArtworkTheme.Mix(on || changed ? Color.White : Color.FromArgb(255, 199, 209, 216), Vivid(PageColor()), lit);
            Color ink = capturing ? OptInk : ArtworkTheme.Mix(changed ? OptMark : OptInk, Color.White, lit);
            using (var p = ArtworkTheme.RoundRect(l - k, top - k, w + 2 * k, bh + 2 * k, 6 * s)) using (var br = new SolidBrush(layout == null ? ArtworkTheme.Mix(OptSlate, OptPale, .6f) : OptSlate)) d.FillPath(br, p);
            using (var p = ArtworkTheme.RoundRect(l, top, w, bh, 4 * s)) using (var br = new SolidBrush(fill)) d.FillPath(br, p);
            float from = l + 6 * s, room = w - 12 * s;
            void Name(float cx, float cy, Color c)
            {
                float a = 5.2f * s;
                (float, float)[]? arrow = label switch { "<" => [(cx - a, cy), (cx + a * .7f, cy - a), (cx + a * .7f, cy + a)], ">" => [(cx + a, cy), (cx - a * .7f, cy - a), (cx - a * .7f, cy + a)], "^" => [(cx, cy - a), (cx + a, cy + a * .7f), (cx - a, cy + a * .7f)], "v" => [(cx, cy + a), (cx + a, cy - a * .7f), (cx - a, cy - a * .7f)], _ => null };
                if (arrow != null) { Poly(d, c, arrow); return; }
                float px = 15 * s; px *= Math.Min(1, (beside ? 30 * s : w - (undoable ? 44 : 4) * s) / WordWidth(label, px));
                PaintWord(d, label, cx, cy, px, c);
            }
            if (beside)
            {   // (the name on a dark end of the box)
                float end = 34 * s; var clip = d.Save(); d.SetClip(new RectangleF(l, top, end, bh));
                using (var p = ArtworkTheme.RoundRect(l, top, w, bh, 4 * s)) using (var br = new SolidBrush(OptSlate)) d.FillPath(br, p);
                d.Restore(clip); Name(l + end / 2, top + bh / 2, Color.White); from += end; room -= end + (undoable ? 18 * s : 0);
            }
            else Name(l + w / 2, t + 8 * s, OptInk);
            string value = capturing ? "Press..." : text; if (value == "") return;
            if (value is "dpup" or "dpdown" or "dpleft" or "dpright")
            {   // (a small cross with that arm filled)
                float cx = from + room / 2, cy = top + bh / 2, a = 11 * s, z = a / 3; var (dx, dy) = value switch { "dpup" => (0, -1), "dpdown" => (0, 1), "dpleft" => (-1, 0), _ => (1, 0) };
                using (var br = new SolidBrush(ArtworkTheme.Mix(fill, ink, .38f))) { d.FillRectangle(br, cx - a, cy - z, 2 * a, 2 * z); d.FillRectangle(br, cx - z, cy - a, 2 * z, a - z); d.FillRectangle(br, cx - z, cy + z, 2 * z, a - z); }
                using (var br = new SolidBrush(ink)) d.FillRectangle(br, cx - z + dx * 2 * z - .5f * s, cy - z + dy * 2 * z - .5f * s, 2 * z + s, 2 * z + s);
                return;
            }
            float vpx = 17 * s, vw = WordWidth(value, vpx); if (vw > room) vpx *= Math.Max(.5f, room / vw);
            string cut = UiLocaleText(value); while (cut.Length > 2 && WordWidth(cut, vpx) > room + 1) cut = cut.TrimEnd('\u2026')[..^1].TrimEnd() + "\u2026";
            PaintWord(d, cut, from + room / 2, top + bh / 2, vpx, ink);
            if (undoable)
            {   // (only a button that was changed has something to undo)
                float z = 16 * s, ux = l + w - z - (beside ? 4 : 0) * s, uy = beside ? top + (bh - z) / 2 : t;
                using (var p = ArtworkTheme.RoundRect(ux, uy, z, z, 4 * s)) using (var br = new SolidBrush(hot ? Color.FromArgb(255, 248, 202, 66) : OptMark)) d.FillPath(br, p);
                DrawMarkIn(d, "retry", ux + 3 * s, uy + 3 * s, z - 6 * s, hot ? OptInk : Color.White);
            }
        });
        if (!enabled) return;
        AddHit(id, x, y, w, h);
        if (undoable) AddHit(undo, x + w - 26 * s, y - 4 * s, 30 * s, beside ? h + 8 * s : name + 3 * s);
        if (hot) _help = UiLocaleText("Default");
    }

    // One stick: where it is now in its circle, the button in it, its calibration, dead zone and range.
    void PadStick(Graphics g, int k, string title, float x, float y, float w, float h, float head, float inset, float rad, float slide, PadLayout? layout, bool ready, Action<string, string, float, float, float, float, bool> cell)
    {
        float s = _s; var st = _sticks; var cal = st?.Cal; bool measuring = st?.Measuring == true, turn = measuring && cal!.Stick == k, rolling = turn && cal!.Now == StickCalibration.Step.Roll, on = ready && !measuring;
        bool Here(string id) => _hover == id || _hover == "" && _keys && _remapFocus == id;
        int dead = st?.Deadzone[k] ?? 0, range = st?.Range[k] ?? 100;
        var (sx, sy) = k == 0 ? st?.Left ?? default : st?.Right ?? default;
        int push = StickCalibration.Percent(sx, sy);
        PadGroup(g, title, x * s, y * s, w * s, h * s, head * s);
        if (layout != null) { string far = Math.Min(push, 100) + "%"; float px = 16 * s; PaintWord(g, far, (x + w - inset) * s - WordWidth(far, px) / 2, (y + head / 2) * s, px, push <= dead ? Color.FromArgb(255, 150, 164, 174) : push >= range ? Color.FromArgb(255, 255, 222, 66) : Color.White); }

        float R = rad * s, cx = (x + inset + rad) * s, cy = (y + head + 12 + rad) * s;
        Still(g, "padring", cx - R, cy - R, 2 * R, 2 * R, 4 * s, (d, l, t) =>
        {
            using (var b = new SolidBrush(Color.FromArgb(255, 240, 244, 248))) d.FillEllipse(b, l, t, 2 * R, 2 * R);
            using (var pen = new Pen(ArtworkTheme.Fade(OptInk, .16f), Math.Max(1, 1.2f * s))) { d.DrawLine(pen, l, t + R, l + 2 * R, t + R); d.DrawLine(pen, l + R, t, l + R, t + 2 * R); }
            using (var pen = new Pen(OptInk, 3 * s)) d.DrawEllipse(pen, l, t, 2 * R, 2 * R);
        });
        float dz = Glide("dead" + k, rolling ? cal!.DriftPercent(k) : dead, 40) / 100 * R, reach = Glide("range" + k, range, 40) / 100 * R;
        if (dz > .5f) using (var b = new SolidBrush(A(ArtworkTheme.Fade(OptInk, .24f)))) g.FillEllipse(b, cx - dz, cy - dz, 2 * dz, 2 * dz);
        if (rolling)
        {   // (the reach so far: each direction's farthest, joined to its neighbours reached too)
            var far = cal!.ReachOf(k);
            PointF To(int i) { double a = (i + .5) / far.Length * 2 * Math.PI - Math.PI, len = Math.Min(1, far[i]) * R; return new((float)(cx + Math.Cos(a) * len), (float)(cy - Math.Sin(a) * len)); }
            using var pen = new Pen(A(Color.FromArgb(255, 240, 150, 24)), 4 * s);
            for (int i = 0; i < far.Length; i++) { int j = (i + 1) % far.Length; if (far[i] > 0 && far[j] > 0) { var (p, q) = (To(i), To(j)); g.DrawLine(pen, p.X, p.Y, q.X, q.Y); } }
        }
        else if (range < 100) using (var pen = new Pen(A(ArtworkTheme.Fade(Vivid(PageColor()), .8f)), 1.6f * s)) g.DrawEllipse(pen, cx - reach, cy - reach, 2 * reach, 2 * reach);
        if (layout != null)
        {
            float dx = (float)Math.Clamp(sx / 32767.0, -1, 1) * R, dy = (float)Math.Clamp(sy / 32767.0, -1, 1) * R, dot = 6.5f * s;
            using (var b = new SolidBrush(A(Color.White))) g.FillEllipse(b, cx + dx - dot - 2 * s, cy + dy - dot - 2 * s, 2 * dot + 4 * s, 2 * dot + 4 * s);
            using (var b = new SolidBrush(A(push <= dead ? OptSlate : Vivid(PageColor())))) g.FillEllipse(b, cx + dx - dot, cy + dy - dot, 2 * dot, 2 * dot);
        }

        // beside the circle: its button (what to do now, while it is measured), and Calibrate
        float bx = x + inset + 2 * rad + 16, bw = x + w - inset - bx, by = y + head + 12, high = 2 * rad, btn = high > 100 ? 36 : 28;
        if (turn) ArtworkTheme.DrawWrapped(g, StickCalibration.Prompt(cal!.Now), FB((bw < 130 || high < 100 ? 11.5f : 13.5f) * s, true), A(OptInk), (bx - 4) * s, (by - 5) * s, (bw + 10) * s, (high - btn + 2) * s);
        else if (layout?.GameCube != true) cell(k == 0 ? "LSTICK" : "RSTICK", k == 0 ? "Left stick click" : "Right stick click", bx, by - 2, bw, Math.Min(56, high - btn - 8), false);
        string calibrate = "sticks:calibrate:" + k;
        PadButton(g, calibrate, turn ? "Start over" : "Calibrate", bx * s, (by + (layout?.GameCube == true && !turn ? (high - btn) / 2 : high - btn)) * s, bw * s, btn * s, ready, Here(calibrate));

        void Slider(string id, string label, int value, int min, int max, float top, out float trackX, out float trackW)
        {
            bool here = Here(id) && on; float px = 15.5f * s; string number = value + "%"; Color ink = here ? Vivid(PageColor()) : on ? OptInk : ArtworkTheme.Mix(OptInk, OptPale, .5f);
            var (names, npx, nw) = OptName(label, px, (w - 2 * inset - 60) * s);
            PaintWord(g, names[0], (x + inset) * s + nw / 2, (top + 7) * s, npx, ink);
            PaintWord(g, number, (x + w - inset) * s - WordWidth(number, px) / 2, (top + 7) * s, px, ink);
            (trackX, trackW) = ((x + inset + 4) * s, (w - 2 * inset - 8) * s);
            PadSlider(g, trackX, (top + 18) * s, trackW, (slide - 22) * s, Glide(id, (value - min) / (float)(max - min), 45, _pressed == id), here, on);
            if (on) AddHit(id, trackX - 6 * s, top * s, trackW + 12 * s, slide * s);
        }
        float sy0 = y + head + 12 + 2 * rad + 10;
        Slider("sticks:dz:" + k, "Dead zone", dead, 0, StickCalibration.MaxDeadzone, sy0, out _dzTrackX[k], out _dzTrackW[k]);
        Slider("sticks:range:" + k, "Range", range, StickCalibration.MinOuter, 100, sy0 + slide, out _rangeTrackX[k], out _rangeTrackW[k]);
    }

    // As a row's slider (SettingsMenu.cs OptSlider), slim: the words over it are close.
    void PadSlider(Graphics g, float x, float y, float w, float h, float at, bool on, bool enabled)
    {
        float s = _s, th = 8 * s, top = y + (h - th) / 2, to = Math.Clamp(at, 0, 1) * w, kw = 9 * s, kh = Math.Min(h, 19 * s), k = 2.5f * s;
        Still(g, "padtrack", x, top, w, th, 2 * s, (d, l, t) => { using var p = ArtworkTheme.RoundRect(l, t, w, th, 4 * s); using var b = new SolidBrush(Color.FromArgb(255, 178, 190, 197)); d.FillPath(b, p); });
        if (to > 1) using (var p = ArtworkTheme.RoundRect(x, top, Math.Max(th, to), th, 4 * s)) using (var b = new SolidBrush(A(enabled ? Vivid(PageColor()) : ArtworkTheme.Mix(Vivid(PageColor()), OptPale, .6f)))) g.FillPath(b, p);
        using (var p = ArtworkTheme.RoundRect(x + to - kw / 2 - k, y + (h - kh) / 2 - k, kw + 2 * k, kh + 2 * k, 4 * s)) using (var b = new SolidBrush(A(enabled ? OptInk : Color.FromArgb(255, 130, 140, 146)))) g.FillPath(b, p);
        using (var p = ArtworkTheme.RoundRect(x + to - kw / 2, y + (h - kh) / 2, kw, kh, 2 * s)) using (var b = new SolidBrush(A(on ? Color.FromArgb(255, 252, 206, 70) : Color.White))) g.FillPath(b, p);
    }

    // A small dark button of a group.
    void PadButton(Graphics g, string id, string label, float x, float y, float w, float h, bool enabled, bool on)
    {
        float s = _s; on &= enabled;
        if (on) CellFrame(g, x, y, w, h);
        Still(g, $"padbutton:{label}:{enabled}:{on}", x, y, w, h, 4 * s, (d, l, t) =>
        {
            using (var p = ArtworkTheme.RoundRect(l, t, w, h, 5 * s)) using (var b = new SolidBrush(on ? Vivid(PageColor()) : enabled ? OptSlate : ArtworkTheme.Mix(OptSlate, OptPale, .5f))) d.FillPath(b, p);
            var (names, px, _) = OptName(label, 17 * s, w - 16 * s);
            for (int i = 0; i < names.Length; i++) PaintWord(d, names[i], l + w / 2, t + h / 2 + (i - (names.Length - 1) / 2f) * px * 1.06f, px, Color.White);
        });
        if (enabled) AddHit(id, x, y, w, h);
    }

    // The controller seen from the front, 300 wide and 218 high, scaled to `w`: a GameCube one for a pad that plays as one.
    // What is pressed lights up in the page's colour, the button in question is yellow, and the sticks lean as they are pushed.
    void PaintController(Graphics g, float x, float y, float w, bool cube, string focus, bool beat, Func<string, bool> down, (int X, int Y) left, (int X, int Y) right)
    {
        float u = w / 300, glow = beat ? .5f + .5f * MathF.Sin((float)(Now % 100) * 6) : 1;
        Color white = Color.FromArgb(255, 236, 240, 245), part = Color.FromArgb(255, 186, 198, 207), dark = OptInk, lamp = Vivid(PageColor()), yellow = Color.FromArgb(255, 255, 214, 60);
        // (a button's colour now; in steps, so that the parts can be kept as pictures)
        (int Lit, int Asked) State(string b) => ((int)MathF.Round(Glide("pad:" + b, down(b) ? 1 : 0, 45) * 4), b == focus ? beat ? 1 + (int)MathF.Round(glow * 4) : 5 : 0);
        Color Tone(string b, Color off) { var (lit, asked) = State(b); return ArtworkTheme.Mix(asked > 0 ? ArtworkTheme.Mix(white, yellow, .3f + .14f * asked) : off, lamp, lit / 4f); }
        Color Ink(string b, Color off) => State(b).Lit > 2 ? Color.White : State(b).Asked > 0 ? OptInk : off;

        void Shape(Graphics d, float ox, float oy, Color c, float edge, (float X, float Y)[] points)
        {
            using var path = PolyPath(points.Select(p => (ox + p.X * u, oy + p.Y * u)).ToArray());
            using (var pen = new Pen(A(OptInk), edge * 2 * u) { LineJoin = LineJoin.Round }) d.DrawPath(pen, path);
            using (var b = new SolidBrush(A(c))) d.FillPath(b, path);
        }
        void Disc(Graphics d, float ox, float oy, float cx, float cy, float r, Color c, float edge = 2.5f)
        {
            if (edge > 0) using (var b = new SolidBrush(A(OptInk))) d.FillEllipse(b, ox + (cx - r - edge) * u, oy + (cy - r - edge) * u, 2 * (r + edge) * u, 2 * (r + edge) * u);
            using (var b = new SolidBrush(A(c))) d.FillEllipse(b, ox + (cx - r) * u, oy + (cy - r) * u, 2 * r * u, 2 * r * u);
        }
        void Say(Graphics d, float ox, float oy, string t, float cx, float cy, float px, Color c) => PaintName(d, t, ox + cx * u, oy + cy * u, px * u, c, 0, Color.Transparent);
        // (a smooth closed line through the points)
        static (float X, float Y)[] Smooth(params (float X, float Y)[] p)
        {
            var to = new List<(float, float)>(); int n = p.Length;
            for (int i = 0; i < n; i++)
            {
                var (a, b, c, d) = (p[(i + n - 1) % n], p[i], p[(i + 1) % n], p[(i + 2) % n]);
                for (int k = 0; k < 10; k++)
                {
                    float t = k / 10f, q = t * t, z = q * t;
                    float F(float a, float b, float c, float d) => .5f * (2 * b + (c - a) * t + (2 * a - 5 * b + 4 * c - d) * q + (3 * b - a - 3 * c + d) * z);
                    to.Add((F(a.X, b.X, c.X, d.X), F(a.Y, b.Y, c.Y, d.Y)));
                }
            }
            return [.. to];
        }
        static (float X, float Y)[] Flip((float X, float Y)[] p) => [.. p.Select(q => (300 - q.X, q.Y))];
        // (a bean: a thick arc with round ends)
        static (float X, float Y)[] Bean(float cx, float cy, float r, float w, float from, float sweep)
        {
            (float X, float Y) End(float a) => (cx + r * MathF.Cos(a * MathF.PI / 180), cy + r * MathF.Sin(a * MathF.PI / 180));
            var (p, q) = (End(from), End(from + sweep));
            return [.. ArcLine(cx, cy, r + w / 2, from, sweep, 16), .. ArcLine(q.X, q.Y, w / 2, from + sweep, 180, 10), .. ArcLine(cx, cy, r - w / 2, from + sweep, -sweep, 16), .. ArcLine(p.X, p.Y, w / 2, from + 180, 180, 10)];
        }

        // the body with what does not move, kept as a picture; the buttons behind it are part of it
        string[] behind = cube ? ["L", "R", "ZR"] : ["L", "R", "ZL", "ZR"];
        Still(g, $"padbody:{cube}:{string.Join(' ', behind.Select(State))}", x, y - 20 * u, w, 240 * u, 8 * u, (d, l, t) =>
        {
            t += 20 * u;
            if (!cube)
            {
                var trigger = Smooth((42, 14), (50, -8), (74, -17), (100, -11), (107, 10), (76, 18)); var bumper = Smooth((32, 44), (40, 20), (70, 9), (108, 9), (122, 20), (120, 42), (76, 48));
                Shape(d, l, t, Tone("ZL", part), 2.5f, trigger); Shape(d, l, t, Tone("ZR", part), 2.5f, Flip(trigger));
                Shape(d, l, t, Tone("L", white), 2.5f, bumper); Shape(d, l, t, Tone("R", white), 2.5f, Flip(bumper));
                Say(d, l, t, "ZL", 74, -4, 14, Ink("ZL", dark)); Say(d, l, t, "ZR", 226, -4, 14, Ink("ZR", dark));
                var half = new (float X, float Y)[] { (150, 38), (110, 38), (68, 38), (38, 52), (20, 88), (6, 140), (4, 186), (22, 208), (46, 200), (72, 168), (102, 152) };
                Shape(d, l, t, OptSlate, 3.5f, Smooth([.. half, .. half.Skip(1).Reverse().Select(p => (300 - p.X, p.Y))]));
                Say(d, l, t, "L", 80, 23, 14, Ink("L", dark)); Say(d, l, t, "R", 220, 23, 14, Ink("R", dark));
                foreach (var (cx, cy) in new[] { (78f, 82f), (192, 126) }) Disc(d, l, t, cx, cy, 24, Color.FromArgb(255, 30, 38, 44), 2);
                Shape(d, l, t, part, 2.5f, [(100, 104), (116, 104), (116, 118), (130, 118), (130, 134), (116, 134), (116, 148), (100, 148), (100, 134), (86, 134), (86, 118), (100, 118)]);
            }
            else
            {
                var trigger = Smooth((34, 36), (40, 10), (62, -4), (88, 0), (100, 18), (80, 34));
                Shape(d, l, t, Tone("L", part), 2.5f, trigger); Shape(d, l, t, Tone("R", part), 2.5f, Flip(trigger));
                Shape(d, l, t, Tone("ZR", Color.FromArgb(255, 120, 104, 214)), 2.5f, Smooth((196, 26), (206, 13), (236, 13), (262, 26), (262, 38), (228, 36)));
                Say(d, l, t, "L", 62, 9, 14, Ink("L", dark)); Say(d, l, t, "R", 238, 4, 13, Ink("R", dark));
                // (the round ends of the front, the handles hanging from them, the narrow middle)
                var half = new (float X, float Y)[] { (150, 24), (112, 24), (74, 26), (40, 36), (16, 62), (8, 104), (6, 150), (12, 194), (28, 212), (44, 198), (58, 160), (78, 172), (100, 172), (116, 152), (122, 124), (150, 112) };
                Shape(d, l, t, OptSlate, 3.5f, Smooth([.. half, .. half[1..^1].Reverse().Select(p => (300 - p.X, p.Y)).Prepend((150f, 112f)).Skip(1)]));
                Say(d, l, t, "Z", 230, 20, 12, Ink("ZR", Color.White));
                foreach (var (cx, cy, z) in new[] { (62f, 76f, 26f), (205, 138, 21) }) Shape(d, l, t, Color.FromArgb(255, 30, 38, 44), 1.5f, ArcLine(cx, cy, z, 22.5f, 360, 8));
                Shape(d, l, t, part, 2.5f, [(86, 119), (100, 119), (100, 131), (112, 131), (112, 145), (100, 145), (100, 157), (86, 157), (86, 145), (74, 145), (74, 131), (86, 131)]);
            }
        });

        // the sticks, leaning
        void Stick(string b, float cx, float cy, float r, (int X, int Y) at, Color cap, string letter)
        {
            float dx = (float)Math.Clamp(at.X / 32767.0, -1, 1), dy = (float)Math.Clamp(at.Y / 32767.0, -1, 1), far = MathF.Sqrt(dx * dx + dy * dy); if (far > 1) (dx, dy) = (dx / far, dy / far);
            cx += dx * r * .5f; cy += dy * r * .5f;
            Color c = cube ? cap : Tone(b, cap);
            Disc(g, x, y, cx, cy, r, ArtworkTheme.Mix(c, Color.Black, .18f)); Disc(g, x, y, cx + dx * 1.5f, cy + dy * 1.5f, r * .62f, ArtworkTheme.Mix(c, Color.White, .35f), 0);
            if (letter != "") Say(g, x, y, letter, cx + dx * 1.5f, cy + dy * 1.5f, r * .95f, dark);
        }
        void Button(string b, float cx, float cy, float r, Color off, Color ink, float px, string text) { Disc(g, x, y, cx, cy, r, Tone(b, off), 2.2f); if (text != "") Say(g, x, y, text, cx, cy, px, Ink(b, ink)); }
        void Cross(float cx, float cy, float arm)
        {
            foreach (var (b, dx, dy) in new[] { ("UP", 0f, -1f), ("DOWN", 0, 1), ("LEFT", -1, 0), ("RIGHT", 1, 0) })
            {
                float px = cx + dx * arm, py = cy + dy * arm, z = arm * .47f;
                if (State(b) is not (0, 0)) using (var br = new SolidBrush(A(Tone(b, part)))) g.FillRectangle(br, x + (px - z) * u, y + (py - z) * u, 2 * z * u, 2 * z * u);
                Poly(g, Ink(b, dark), new[] { (px + dx * 5, py + dy * 5), (px - dx * 3 - dy * 5, py - dy * 3 - dx * 5), (px - dx * 3 + dy * 5, py - dy * 3 + dx * 5) }.Select(p => (x + p.Item1 * u, y + p.Item2 * u)).ToArray());
            }
        }
        if (cube)
        {
            Stick("LSTICK", 62, 76, 16, left, part, ""); Stick("RSTICK", 205, 138, 12, right, Color.FromArgb(255, 246, 204, 60), "C");
            Cross(93, 138, 14);
            Button("PLUS", 150, 70, 7, part, dark, 0, "");
            Button("A", 238, 76, 17, Color.FromArgb(255, 62, 190, 164), Color.White, 19, "A"); Button("B", 208, 94, 10, Color.FromArgb(255, 226, 66, 74), Color.White, 13, "B");
            Shape(g, x, y, Tone("X", part), 2.2f, Bean(238, 76, 30, 14, -28, 56)); Say(g, x, y, "X", 268, 76, 12, Ink("X", dark));
            Shape(g, x, y, Tone("Y", part), 2.2f, Bean(238, 76, 30, 14, -132, 56)); Say(g, x, y, "Y", 230.7f, 46.9f, 12, Ink("Y", dark));
        }
        else
        {
            Stick("LSTICK", 78, 82, 17, left, part, ""); Stick("RSTICK", 192, 126, 17, right, part, "");
            Cross(108, 126, 15);
            foreach (var (b, px, py) in new[] { ("X", 222f, 60f), ("B", 222, 104), ("Y", 200, 82), ("A", 244, 82) }) Button(b, px, py, 12, white, dark, 15, b);
            Button("MINUS", 122, 66, 8, part, dark, 16, "-"); Button("PLUS", 178, 66, 8, part, dark, 14, "+");
        }
    }
}
