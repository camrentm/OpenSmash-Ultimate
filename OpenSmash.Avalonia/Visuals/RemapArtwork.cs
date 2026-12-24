// Settings > Controls > Button layout > Remap (main's RemapPage.cs, drawn on the surface): pick a connected pad,
// press SET beside a console button, then the pad's button for it. Written to config/controllers.ini as
// [device <GUID>] (PadProfile.cs), which the game takes for that model of pad on any port, over [device default]
// and the pad's type's and name's sections (runtime/hle_pad.c). SDL is open only while the page is shown, so the
// game finds the pads free.
using System.Drawing;
using System.Text;
using Avalonia.Input;
using Avalonia.Threading;
using OpenSmash.Launcher;

namespace OpenSmash.Visuals;

// The page's state, apart from its drawing (the desktop tests drive it with simulated pads).
internal sealed class RemapState
{
    readonly string iniPath;
    readonly Func<IPadSource> makeSource;
    readonly Func<DateTime> clock;
    IPadSource? source;
    ISet<string> before = new HashSet<string>();
    DateTime captureUntil, nextScan;
    internal const string NoPads = "Connect a controller.";

    public IReadOnlyList<PadDevice> Pads { get; private set; } = Array.Empty<PadDevice>();
    public PadDevice? Selected { get; private set; }
    public string? Capturing { get; private set; }   // the console button waiting for a press
    public string Status { get; private set; } = "";
    public bool StatusBad { get; private set; }
    public bool Ready => Selected != null && source != null;

    public RemapState(string iniPath, Func<IPadSource> makeSource, Func<DateTime>? clock = null)
    {
        this.iniPath = iniPath;
        this.makeSource = makeSource;
        this.clock = clock ?? (() => DateTime.UtcNow);
    }

    public string IniText() { try { return File.Exists(iniPath) ? File.ReadAllText(iniPath) : ""; } catch (IOException) { return ""; } }

    public void Start()
    {
        if (source == null)
        {
            try { source = makeSource(); }
            catch (Exception e) when (e is DllNotFoundException or BadImageFormatException or EntryPointNotFoundException or InvalidOperationException)
            {
                source = null; SetStatus("Controllers could not be read: " + e.Message, true);
            }
        }
        if (source != null && source.Problem != "") SetStatus(source.Problem, true);
        Scan();
    }

    public void Stop()
    {
        Capturing = null;
        source?.Dispose();
        source = null;
    }

    void Scan()
    {
        nextScan = clock().AddSeconds(1);
        if (source == null) { Pads = Array.Empty<PadDevice>(); Selected = null; return; }
        Pads = source.Pads();
        if (Selected != null && !Pads.Contains(Selected)) { Selected = null; Capturing = null; }
        if (Selected == null && Pads.Count > 0) Selected = Pads[0];
        if (source.Problem == "" && Pads.Count == 0) SetStatus(NoPads, false);
        else if (source.Problem == "" && Status == NoPads) SetStatus("", false);
    }

    public void Choose(int index)
    {
        if (index < 0 || index >= Pads.Count) return;
        Selected = Pads[index]; Capturing = null;
    }

    // One step of the capture (the surface's timer; the tests call it with their own pad).
    public void Poll()
    {
        if (clock() >= nextScan && Capturing == null) Scan();
        if (Capturing == null || Selected == null || source == null) return;
        var now = source.Pressed(Selected.Id);
        string? pressed = PadProfile.NewlyPressed(before, now);
        before = new HashSet<string>(before.Intersect(now));   // (released since: a second press of it counts)
        if (pressed != null)
        {
            string b = Capturing;
            Capturing = null;
            Write(b, pressed);
        }
        else if (clock() > captureUntil)
        {
            Capturing = null;
            SetStatus("No button pressed. Try again.", false);
        }
    }

    public void BeginCapture(string button)
    {
        if (Selected == null || source == null || !PadProfile.Buttons.Contains(button)) return;
        Capturing = button;
        before = source.Pressed(Selected.Id);
        captureUntil = clock().AddSeconds(8);
        SetStatus(UiLocale.Format("Press a button for {0}. Esc to cancel.", UiLocale.Text(PadProfile.ButtonLabel(button))), false);
    }

    public bool CancelCapture()
    {
        if (Capturing == null) return false;
        Capturing = null; SetStatus("Cancelled.", false);
        return true;
    }

    public void Write(string key, string? value)
    {
        if (Selected == null) return;
        try
        {
            string text = PadProfile.Set(IniText(), PadProfile.SectionFor(Selected.Guid), key, value, Selected.Name + " (" + Selected.Type + ")");
            Save(text);
            if (PadProfile.Buttons.Contains(key))
                SetStatus(value == null ? UiLocale.Format("{0} is back to default.", UiLocale.Text(PadProfile.ButtonLabel(key)))
                                        : UiLocale.Format("{0} is now {1}.", UiLocale.Text(PadProfile.ButtonLabel(key)), UiLocale.Text(PadProfile.SourceLabel(value))), false);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { SetStatus("controllers.ini could not be written: " + e.Message, true); }
    }

    public string Effective(string key) => Selected == null ? "" : PadProfile.Effective(IniText(), Selected.Guid, Selected.Name, Selected.Type, key).Value;

    public void Toggle(string key)
    {
        if (Selected == null) return;
        Write(key, Effective(key).Equals("on", StringComparison.OrdinalIgnoreCase) ? "off" : "on");
    }

    public void ResetPad()
    {
        if (Selected == null) return;
        string text = IniText();
        foreach (string k in PadProfile.Buttons.Concat(PadProfile.Switches)) text = PadProfile.Set(text, PadProfile.SectionFor(Selected.Guid), k, null);
        try { Save(text); SetStatus("Controller reset.", false); }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { SetStatus("controllers.ini could not be written: " + e.Message, true); }
    }

    void Save(string text)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(iniPath)!);
        File.WriteAllText(iniPath, text, new UTF8Encoding(false));
    }

    void SetStatus(string text, bool bad) { Status = text; StatusBad = bad; }
}

public sealed partial class ClassicSurface
{
    RemapState? _remap;
    DispatcherTimer? _remapTimer;
    internal Func<IPadSource>? PadSourceFactory { get; set; }   // (tests: simulated pads; null: the game's SDL)
    internal RemapState? Remap => _remap;

    void EnterRemap()
    {
        _remapFocus = "";
        if (Project == null) return;
        string root = Project.Root;
        _remap = new RemapState(Project.ConfigFile("controllers.ini"), PadSourceFactory ?? (() => PadSources.ForProject(root)));
        _remap.Start();
        _remapTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(16) };
        _remapTimer.Tick += (_, _) => { _remap?.Poll(); if (FrozenTime == null) InvalidateVisual(); };
        _remapTimer.Start();
    }

    void LeaveRemap()
    {
        _remapTimer?.Stop(); _remapTimer = null;
        _remap?.Stop(); _remap = null;
    }

    bool ActivateRemap(string id)
    {
        var r = _remap;
        if (id == "nav:back") { Navigate("settings"); return true; }
        if (r == null) return false;
        if (id.StartsWith("remap:pad:") && int.TryParse(id[10..], out int pad)) r.Choose(pad);
        else if (id.StartsWith("remap:set:")) r.BeginCapture(id[10..]);
        else if (id.StartsWith("remap:clear:")) r.Write(id[12..], null);
        else if (id is "remap:dpad_moves" or "remap:stick_taunts") r.Toggle(id[6..]);
        else if (id == "remap:reset") r.ResetPad();
        else return false;
        return true;
    }

    // Arrows move between the page's buttons by position (none is focused until the first arrow), Enter presses it.
    string _remapFocus = "";
    internal string RemapFocus => _remapFocus;
    static bool RemapFocusable(string id) => id.StartsWith("remap:") || id.StartsWith("sticks:") || id == "settings:pads";   // (the sticks page too: StickArtwork.cs)

    bool HandleRemapKey(Key key)
    {
        if (key == Key.Escape)
        {
            if (_remap?.CancelCapture() != true) Navigate("settings");
            return true;
        }
        var items = _hits.Where(h => RemapFocusable(h.Id)).ToList();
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
        foreach (var (id, r) in items)
        {
            float dx = r.X + r.Width / 2 - cx, dy = r.Y + r.Height / 2 - cy;
            float along = key switch { Key.Up => -dy, Key.Down => dy, Key.Left => -dx, _ => dx };
            if (along <= 1 || sideways && (r.Bottom <= c.Top || r.Top >= c.Bottom)) continue;   // (Left / Right: the same row)
            next.Add((id, along, Math.Abs(sideways ? dy : dx)));
        }
        if (next.Count == 0) return true;
        float near = next.Min(n => n.Along), band = sideways ? 1 : c.Height / 2;   // (Up / Down: the next row, then the closest in it)
        _remapFocus = next.Where(n => n.Along <= near + band).MinBy(n => n.Off).Id;
        return true;
    }

    // The console's buttons at the side of the controller where they are.
    static readonly string[] RemapLeft = ["L", "ZL", "MINUS", "LSTICK", "UP", "DOWN", "LEFT", "RIGHT"], RemapRight = ["R", "ZR", "PLUS", "A", "B", "X", "Y", "RSTICK"];

    void PaintRemap(Graphics g, int W, int H)
    {
        float s = _s, margin = Math.Min(Gutter, 40) * s, cw = Math.Min(1200 * s, W - 2 * margin), x = (W - cw) / 2;
        bool drawing = cw > 940 * s;   // (room for the controller between the columns)
        float mid = drawing ? 330 * s : 24 * s, colW = (cw - mid) / 2, right = x + colW + mid;
        PaintSectionHead(g, "Button layout", sub: true);
        var r = _remap;
        var pads = r?.Pads ?? Array.Empty<PadDevice>();
        var sel = r?.Selected;
        bool ready = r?.Ready == true;
        bool At(string id) => _hover == id || _hover == "" && _keys && _remapFocus == id;

        // the connected controllers, the chosen one yellow
        float top = 146 * s, padH = 38 * s, gap = 16 * s;
        int shown = Math.Min(4, pads.Count);
        if (shown > 0)
        {
            float pw = Math.Min(shown == 1 ? 420 * s : 300 * s, (cw - gap * (shown - 1)) / shown), px = (W - pw * shown - gap * (shown - 1)) / 2;
            for (int i = 0; i < shown; i++, px += pw + gap)
            {
                string id = "remap:pad:" + i;
                if (_keys && _remapFocus == id && _hover == "") OptFrame(g, px, top, pw, padH, 1);
                OptPill(g, pads[i].Name, px, top, pw, padH, pads[i] == sel, true, false, Hov(id, _hover == id));
                AddHit(id, px, top, pw, padH);
            }
        }

        float rowsTop = top + padH + 24 * s, rowH = (drawing ? 38 : 36) * s, step = (drawing ? 47 : 43) * s;
        string focus = r?.Capturing ?? "";   // (the button the page is about: waited for, pointed at, or reached by the keys)
        foreach (string b in PadProfile.Buttons) if (focus == "" && (At("remap:set:" + b) || At("remap:clear:" + b))) focus = b;
        string ini = r?.IniText() ?? "";
        void Row(string b, float rx, float ry)
        {
            string id = "remap:set:" + b, undo = "remap:clear:" + b;
            bool on = focus == b, capturing = r?.Capturing == b, own = false; string text = "";
            if (sel != null)
            {
                var (value, from) = PadProfile.Effective(ini, sel.Guid, sel.Name, sel.Type, b);
                own = from.Equals(PadProfile.SectionFor(sel.Guid), StringComparison.OrdinalIgnoreCase);
                text = string.Join(" + ", value.Split(',', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries).Select(v => UiLocaleText(PadProfile.SourceLabel(v)))) + (from == "" || own ? "" : "  (" + from + ")");
            }
            bool narrow = colW < 330 * s;
            float split = rx + colW * (narrow ? .42f : .44f), px = (narrow ? 15 : 18) * s, since = on ? OptSince(id) : 1;
            var (names, npx, _) = OptName(PadProfile.ButtonLabel(b), px, split - rx - rowH * .3f - 14 * s);
            OptRow(g, rx, ry, colW, rowH, split, "", names, npx, on, since, sel != null);
            float l = split + 16 * s, room = rx + colW - l - (own ? 44 : 12) * s;
            if (capturing)
            {
                KeepsMoving(); float beat = .5f + .5f * MathF.Sin((float)(Now % 100) * 6);
                OptPill(g, "Press...", l + 2 * s, ry + 5 * s, room, rowH - 10 * s, true, true, false, beat, 16 * s);
            }
            else if (text != "")
            {
                var (value, vpx, _) = OptName(text, (narrow ? 14 : 16) * s, room);
                for (int i = 0; i < value.Length; i++) PaintWord(g, value[i], l + WordWidth(value[i], vpx) / 2, ry + rowH / 2 + (i - (value.Length - 1) / 2f) * vpx * 1.08f, vpx, own ? OptMark : OptInk);
            }
            if (ready) AddHit(id, rx, ry, colW, rowH);
            if (own && !capturing)   // (only a button that was changed has something to undo)
            {
                float z = 26 * s, bx = rx + colW - z - 8 * s, by = ry + (rowH - z) / 2; bool hot = At(undo);
                using (var p = ArtworkTheme.RoundRect(bx, by, z, z, 5 * s)) using (var br = new SolidBrush(A(hot ? Color.FromArgb(255, 248, 202, 66) : OptSlate))) g.FillPath(br, p);
                DrawMarkIn(g, "retry", bx + 5 * s, by + 5 * s, z - 10 * s, hot ? OptInk : Color.White);
                if (ready) AddHit(undo, bx - 4 * s, ry, z + 12 * s, rowH);
                if (hot) _help = UiLocaleText("Default");
            }
        }
        // (the one under the frame last: its frame lies over its neighbours)
        var rows = RemapLeft.Select((b, i) => (b, x, i)).Concat(RemapRight.Select((b, i) => (b, right, i))).OrderBy(v => v.b == focus);
        foreach (var (b, rx, i) in rows) Row(b, rx, rowsTop + i * step);

        // under each column a switch: these two are on or off
        float by = rowsTop + 8 * step + (drawing ? 10 : 4) * s, bh = (drawing ? 42 : 40) * s;
        void Switch(string key, string label, float bx)
        {
            string id = "remap:" + key; bool on = At(id), set = sel != null && r?.Effective(key).Equals("on", StringComparison.OrdinalIgnoreCase) == true;
            float pw = Math.Min(74 * s, colW * (drawing ? .19f : .23f)), ctl = 2 * pw + 10 * s, split = bx + colW - ctl - 34 * s;
            var (names, npx, _) = OptName(label, 18 * s, split - bx - bh * .3f - 14 * s);
            OptRow(g, bx, by, colW, bh, split, "", names, npx, on, on ? OptSince(id) : 1, ready);
            for (int i = 0; i < 2; i++) OptPill(g, i == 0 ? "Off" : "On", bx + colW - 12 * s - ctl + i * (pw + 10 * s), by + 7 * s, pw, bh - 14 * s, set == (i == 1), ready, false, 0, 16 * s);
            if (ready) AddHit(id, bx, by, colW, bh);
        }
        Switch("dpad_moves", "D-pad moves", x);
        Switch("stick_taunts", "Stick taunts", right);

        // the controller, and what is about all of it
        bool Focused(string id) => _keys && _hover == "" && _remapFocus == id;
        if (drawing)
        {
            float w = mid - 44 * s, px = x + colW + 22 * s;
            PaintController(g, px, rowsTop + 32 * s, w, focus, r?.Capturing != null);
            float btn = rowsTop + 6 * step;   // (in line with the last two rows: the arrows go from row to row)
            if (pads.Count == 0) ArtworkTheme.DrawText(g, "No controller connected", FB(17 * s, true), A(ArtworkTheme.Muted), px - 10 * s, rowsTop + 236 * s, w + 20 * s, 24 * s, StringAlignment.Center);
            OptButton(g, "remap:reset", "Reset controller", "retry", px, btn, w, rowH, ready, Focused("remap:reset"));
            OptButton(g, "settings:pads", "Open controllers.ini", "opt:page", px, btn + step, w, rowH, Project != null, Focused("settings:pads"));
        }
        else
        {
            if (pads.Count == 0) ArtworkTheme.DrawText(g, "No controller connected", FB(17 * s, true), A(ArtworkTheme.Muted), x, top + 6 * s, cw, 26 * s, StringAlignment.Center);
            OptButton(g, "remap:reset", "Reset controller", "retry", x, by + bh + 16 * s, colW, 38 * s, ready, Focused("remap:reset"));
            OptButton(g, "settings:pads", "Open controllers.ini", "opt:page", right, by + bh + 16 * s, colW, 38 * s, Project != null, Focused("settings:pads"));
        }
        if (_help == "") _help = r?.Status is { Length: > 0 } status ? UiLocaleText(status) : UiLocaleText("Changes apply the next time the game starts.");
    }

    // A controller seen from the front, the button in question lit: 300 wide, 214 high, scaled to `w`.
    void PaintController(Graphics g, float x, float y, float w, string lit, bool beat)
    {
        if (beat) KeepsMoving();
        float u = w / 300, glow = beat ? .5f + .5f * MathF.Sin((float)(Now % 100) * 6) : 1;
        Color yellow = ArtworkTheme.Mix(Color.FromArgb(255, 255, 214, 60), Color.White, beat ? .6f * (1 - glow) : 0);
        (float, float) P(float px, float py) => (x + px * u, y + py * u);
        Color On(string b, Color off) => b == lit ? yellow : off;
        void Shape(Color c, float edge, (float X, float Y)[] points)
        {
            var at = points.Select(p => P(p.X, p.Y)).ToArray();
            using var path = PolyPath(at);
            using (var pen = new Pen(A(OptInk), edge * 2 * u) { LineJoin = LineJoin.Round }) g.DrawPath(pen, path);
            using (var b = new SolidBrush(A(c))) g.FillPath(b, path);
        }
        void Disc(float cx, float cy, float r, Color c, float edge = 2.5f)
        {
            using (var b = new SolidBrush(A(OptInk))) g.FillEllipse(b, x + (cx - r - edge) * u, y + (cy - r - edge) * u, 2 * (r + edge) * u, 2 * (r + edge) * u);
            using (var b = new SolidBrush(A(c))) g.FillEllipse(b, x + (cx - r) * u, y + (cy - r) * u, 2 * r * u, 2 * r * u);
        }
        void Say(string t, float cx, float cy, float px, Color c) => PaintName(g, t, x + cx * u, y + cy * u, px * u, c, 0, Color.Transparent);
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
        Color part = Color.FromArgb(255, 186, 198, 207), dark = OptInk, white = Color.FromArgb(255, 236, 240, 245);
        // the triggers behind, then the bumpers, then the body
        var trigger = Smooth((42, 14), (50, -8), (74, -17), (100, -11), (107, 10), (76, 18));
        var bumper = Smooth((32, 44), (40, 20), (70, 9), (108, 9), (122, 20), (120, 42), (76, 48));
        Shape(On("ZL", part), 2.5f, trigger); Shape(On("ZR", part), 2.5f, Flip(trigger));
        Shape(On("L", white), 2.5f, bumper); Shape(On("R", white), 2.5f, Flip(bumper));
        Say("ZL", 74, -4, 14, dark); Say("ZR", 226, -4, 14, dark);
        var half = new (float X, float Y)[] { (150, 38), (110, 38), (68, 38), (38, 52), (20, 88), (6, 140), (4, 186), (22, 208), (46, 200), (72, 168), (102, 152) };
        Shape(OptSlate, 3.5f, Smooth([.. half, .. half.Skip(1).Reverse().Select(p => (300 - p.X, p.Y))]));
        Say("L", 80, 23, 14, dark); Say("R", 220, 23, 14, dark);
        // the sticks
        void Stick(string b, float cx, float cy) { Disc(cx, cy, 24, Color.FromArgb(255, 30, 38, 44), 2); Disc(cx, cy, 17, On(b, part)); Disc(cx, cy, 10, b == lit ? ArtworkTheme.Mix(yellow, Color.White, .4f) : white, 0); }
        Stick("LSTICK", 78, 82); Stick("RSTICK", 192, 126);
        // the cross
        Shape(part, 2.5f, [(100, 104), (116, 104), (116, 118), (130, 118), (130, 134), (116, 134), (116, 148), (100, 148), (100, 134), (86, 134), (86, 118), (100, 118)]);
        foreach (var (b, px, py, dx, dy) in new[] { ("UP", 108f, 111f, 0f, -1f), ("DOWN", 108, 141, 0, 1), ("LEFT", 93, 126, -1, 0), ("RIGHT", 123, 126, 1, 0) })
        {
            if (b == lit) using (var br = new SolidBrush(A(yellow))) g.FillRectangle(br, x + (px - 7) * u, y + (py - 7) * u, 14 * u, 14 * u);
            Poly(g, dark, P(px + dx * 5, py + dy * 5), P(px - dx * 3 - dy * 5, py - dy * 3 - dx * 5), P(px - dx * 3 + dy * 5, py - dy * 3 + dx * 5));
        }
        // the four at the right, plus and minus
        foreach (var (b, px, py) in new[] { ("X", 222f, 60f), ("B", 222, 104), ("Y", 200, 82), ("A", 244, 82) }) { Disc(px, py, 12, On(b, white)); Say(b, px, py, 15, dark); }
        Disc(122, 66, 8, On("MINUS", part), 2); Say("-", 122, 66, 16, dark);
        Disc(178, 66, 8, On("PLUS", part), 2); Say("+", 178, 66, 14, dark);
    }
}
