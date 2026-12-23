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
        SetStatus(UiLocale.Format("Press a button for {0}. Esc to cancel.", PadProfile.ButtonLabel(button)), false);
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
                SetStatus(value == null ? UiLocale.Format("{0} is back to default.", PadProfile.ButtonLabel(key))
                                        : UiLocale.Format("{0} is now {1}.", PadProfile.ButtonLabel(key), PadProfile.SourceLabel(value)), false);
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
        _remapTimer.Tick += (_, _) => { _remap?.Poll(); InvalidateVisual(); };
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

    void PaintRemap(Graphics g, int W, int H)
    {
        float s = _s, x = Gutter * s, cw = W - 2 * x, colW = (cw - 24 * s) / 2;
        PaintSectionHead(g, "Button layout", sub: true);
        var r = _remap;
        var st = PushFade(g, Up((float)(Now - _viewAt), 0.2f), 16 * s);
        float top = ContentTop * s - 14 * s;
        void Btn(string id, string label, float bx, float by, float bw, float bh, bool primary, bool enabled, bool selected = false)
        {
            ArtworkTheme.ButtonAnimated(g, label, bx, by, bw, bh, s, primary || selected, Hov(id, enabled && _hover == id), enabled, 13.5f * s, _alpha, press: Press(id));
            if (enabled && _keys && _remapFocus == id)
                FocusRing(g, bx, by, bw, bh);
            if (enabled) AddHit(id, bx, by, bw, bh);
        }
        var pads = r?.Pads ?? Array.Empty<PadDevice>();
        var sel = r?.Selected;
        if (pads.Count == 0)
            ArtworkTheme.Label(g, "No controller connected", FB(15 * s), A(ArtworkTheme.Muted), x, top, 38 * s, 0);
        float pw = (cw - 3 * 10 * s) / 4;
        using (var padFont = ArtworkTheme.Body(13.5f * s, true))
            for (int i = 0; i < Math.Min(4, pads.Count); i++)   // (names cut to the button: a long one ran into the next)
                Btn("remap:pad:" + i, ArtworkTheme.FitText(g, pads[i].Name, padFont, 0, pw - 32 * s),
                    x + i * (pw + 10 * s), top, pw, 38 * s, false, true, pads[i] == sel);

        float rowsTop = top + 56 * s, rowH = 34 * s, step = 40 * s, nameW = 156 * s;
        if (sel != null && r != null)
        {
            string ini = r.IniText();
            for (int i = 0; i < PadProfile.Buttons.Length; i++)
            {
                string b = PadProfile.Buttons[i];
                float rx = x + (i < 8 ? 0 : colW + 24 * s), ry = rowsTop + (i % 8) * step;
                var (value, from) = PadProfile.Effective(ini, sel.Guid, sel.Name, sel.Type, b);
                bool here = _keys && _remapFocus is { } focus && (focus == "remap:set:" + b || focus == "remap:clear:" + b) || r.Capturing == b;
                RowBar(g, rx, ry, colW, rowH, here, colW - nameW);
                ArtworkTheme.DrawText(g, PadProfile.ButtonLabel(b), FB(14.5f * s, true), Color.White, rx + 12 * s, ry, nameW - 24 * s, rowH);
                string shown = string.Join(" + ", value.Split(',', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries).Select(PadProfile.SourceLabel));
                bool own = from.Equals(PadProfile.SectionFor(sel.Guid), StringComparison.OrdinalIgnoreCase);
                ArtworkTheme.DrawText(g, shown + (from == "" || own ? "" : "  (" + from + ")"), FB(13.5f * s), A(from == "" ? ArtworkTheme.Muted : ArtworkTheme.Accent),
                    rx + nameW + 14 * s, ry, colW - nameW - (own ? 214 : 108) * s, rowH, localize: false);
                bool capturing = r.Capturing == b;
                Btn("remap:set:" + b, capturing ? "Press..." : "Set", rx + colW - 90 * s, ry + 3 * s, 84 * s, 28 * s, false, r.Ready, capturing);
                if (own)   // (only a button that was changed has something to undo)
                    Btn("remap:clear:" + b, "Default", rx + colW - 202 * s, ry + 3 * s, 104 * s, 28 * s, false, r.Ready);
            }
        }
        float by = rowsTop + 8 * step + 10 * s, bh = 38 * s, half = (colW - 12 * s) / 2, right = x + colW + 24 * s;
        bool ready = r?.Ready == true;
        void Switch(string key, string label, float bx)   // (two under each column: these are on or off, so they are switches as in Settings)
        {
            string id = "remap:" + key;
            bool on = sel != null && r?.Effective(key).Equals("on", StringComparison.OrdinalIgnoreCase) == true;
            ArtworkTheme.Label(g, label, FB(14.5f * s, true), A(ready ? ArtworkTheme.Text : ArtworkTheme.Dim), bx, by, bh);
            SettingsSwitch(g, bx + half - 12 * s, by, bh, on, Hov(id, ready && _hover == id), ready);
            if (ready && _keys && _remapFocus == id) FocusRing(g, bx, by, half, bh);
            if (ready) AddHit(id, bx, by, half, bh);
        }
        Switch("dpad_moves", "D-pad moves", x);
        Switch("stick_taunts", "Stick taunts", x + half + 12 * s);
        Btn("remap:reset", "Reset controller", right, by, half, bh, false, ready);
        Btn("settings:pads", "Open controllers.ini", right + half + 12 * s, by, half, bh, false, Project != null);
        string status = r?.Status is { Length: > 0 } text ? text : "Changes apply the next time the game starts.";
        ArtworkTheme.DrawWrapped(g, status, FB(13 * s), A(r?.StatusBad == true ? ArtworkTheme.Bad : ArtworkTheme.Muted), x - 2 * s, by + bh + 14 * s, cw, 40 * s);
        PopFade(g, st);
    }
}
