// Settings > Controls > Sticks > Calibrate (main's StickPage.cs, drawn on the surface): pick a connected pad, press a
// stick's CALIBRATE, let go of it, roll it round the edge: what fits that stick is saved straight away (the other is
// left as it is). Under each
// stick its Dead zone and Range sliders set the two by hand (a calibration moves them to what it measured) and save as
// they change, in the pad's [device <GUID>] section of config/controllers.ini (StickZones, StickCalibration.cs, shared
// with main), as the remap page's buttons do. SDL is open only while the page is shown, so the game finds the pads free.
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Text;
using Avalonia.Input;
using Avalonia.Threading;
using OpenSmash.Launcher;

namespace OpenSmash.Visuals;

// The page's state, apart from its drawing (the desktop tests drive it with simulated pads and a clock).
internal sealed class StickState
{
    readonly string iniPath;
    readonly Func<IPadSource> makeSource;
    readonly Func<DateTime> clock;
    IPadSource? source;
    DateTime nextScan;
    internal const string NoPads = "Connect a controller.";

    public StickCalibration Cal { get; } = new();
    public IReadOnlyList<PadDevice> Pads { get; private set; } = Array.Empty<PadDevice>();
    public PadDevice? Selected { get; private set; }
    public (int X, int Y) Left { get; private set; }
    public (int X, int Y) Right { get; private set; }
    public string Status { get; private set; } = "";
    public bool StatusBad { get; private set; }
    public bool Ready => Selected != null && source != null;
    public bool Measuring => Cal.Now is StickCalibration.Step.LetGo or StickCalibration.Step.Roll;
    public int[] Deadzone { get; } = { 0, 0 };      // (each stick's sliders, 0 left 1 right: 0-50, 50-100)
    public int[] Range { get; } = { 100, 100 };

    // A slider moved by hand: the pad's four keys saved straight away (StickZones, StickCalibration.cs).
    public void SetDeadzone(int stick, int value) => SetSlider(Deadzone, stick, Math.Clamp(value, 0, StickCalibration.MaxDeadzone));
    public void SetRange(int stick, int value) => SetSlider(Range, stick, Math.Clamp(value, StickCalibration.MinOuter, 100));
    void SetSlider(int[] slider, int stick, int value)
    {
        if (!Ready || Measuring || slider[stick] == value) return;
        slider[stick] = value;
        if (WriteText(StickZones.Write(IniText(), Selected!, Deadzone, Range))) SetStatus("Saved.", false);
    }

    // The sliders back on what the pad's section holds (or its defaults).
    void SyncSliders()
    {
        if (Selected == null) { Deadzone[0] = Deadzone[1] = 0; Range[0] = Range[1] = 100; return; }
        var (dz, range) = StickZones.Read(IniText(), Selected);
        for (int k = 0; k < 2; k++) { Deadzone[k] = dz[k]; Range[k] = range[k]; }
    }

    public StickState(string iniPath, Func<IPadSource> makeSource, Func<DateTime>? clock = null)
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
        Cal.Cancel();
        source?.Dispose();
        source = null;
    }

    void Scan()
    {
        nextScan = clock().AddSeconds(1);
        if (source == null) { Pads = Array.Empty<PadDevice>(); Selected = null; return; }
        Pads = source.Pads();
        if (Selected != null && !Pads.Contains(Selected)) { Selected = null; Cal.Cancel(); }
        if (Selected == null && Pads.Count > 0) { Selected = Pads[0]; SyncSliders(); }
        if (source.Problem == "" && Pads.Count == 0) SetStatus(NoPads, false);
        else if (source.Problem == "" && Status == NoPads) SetStatus("", false);
    }

    public void Choose(int index)
    {
        if (index < 0 || index >= Pads.Count) return;
        Selected = Pads[index]; Cal.Cancel(); SyncSliders(); SetStatus("", false);
    }

    // One reading of the sticks (the surface's timer; the tests call it with their own pad and clock).
    public void Poll()
    {
        if (clock() >= nextScan && !Measuring) Scan();
        if (Selected == null || source == null) { Left = Right = (0, 0); return; }
        source.Pressed(Selected.Id);   // (SDL's update)
        Left = source.Stick(Selected.Id, false);
        Right = source.Stick(Selected.Id, true);
        var was = Cal.Now;
        Cal.Feed(clock(), Left, Right);
        if (Cal.Now != was)
        {
            SetStatus("", false);
            if (Cal.Now == StickCalibration.Step.Done) SaveMeasured();
        }
    }

    // One stick measured (0 left, 1 right); the other keeps its values.
    public void Calibrate(int stick)
    {
        if (!Ready) return;
        Cal.Start(clock(), stick);
        SetStatus("", false);
    }

    public bool Cancel()
    {
        if (!Measuring) return false;
        Cal.Cancel(); SetStatus("Cancelled.", false);
        return true;
    }

    // A finished calibration: the measured stick's sliders moved to what it measured, and saved. A stick not measured,
    // or never moved, keeps what it had.
    void SaveMeasured()
    {
        for (int k = 0; k < 2; k++)
        {
            if (!Cal.Measures(k) || !Cal.Moved(k)) continue;
            var (dz, outer) = Cal.Result(Selected!.Type, k);
            Deadzone[k] = dz ?? StickCalibration.DefaultDeadzone(Selected.Type);
            Range[k] = outer ?? StickCalibration.DefaultOuter(Selected.Type);
        }
        if (WriteText(StickZones.Write(IniText(), Selected!, Deadzone, Range))) SetStatus("Saved.", false);
        Cal.Cancel();
    }

    public void Reset()
    {
        if (Selected == null) return;
        Cal.Cancel();
        if (WriteText(StickZones.Clear(IniText(), Selected))) { SetStatus("Sticks reset.", false); SyncSliders(); }
    }

    bool WriteText(string text)
    {
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(iniPath)!);
            File.WriteAllText(iniPath, text, new UTF8Encoding(false));
            return true;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { SetStatus("controllers.ini could not be written: " + e.Message, true); return false; }
    }

    void SetStatus(string text, bool bad) { Status = text; StatusBad = bad; }
}

public sealed partial class ClassicSurface
{
    StickState? _sticks;
    DispatcherTimer? _sticksTimer;
    readonly float[] _dzTrackX = new float[2], _dzTrackW = new float[2], _rangeTrackX = new float[2], _rangeTrackW = new float[2];   // (the sliders' tracks, for a drag: ClassicSurface's pointer handlers)
    bool _stickPadsOpen;   // (the controller dropdown)
    internal StickState? Sticks => _sticks;

    void EnterSticks()
    {
        _remapFocus = "";
        if (Project == null) return;
        string root = Project.Root;
        _sticks = new StickState(Project.ConfigFile("controllers.ini"), PadSourceFactory ?? (() => PadSources.ForProject(root)));
        _sticks.Start();
        _sticksTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(16) };
        _sticksTimer.Tick += (_, _) => { _sticks?.Poll(); if (FrozenTime == null) InvalidateVisual(); };
        _sticksTimer.Start();
    }

    void LeaveSticks()
    {
        _sticksTimer?.Stop(); _sticksTimer = null;
        _sticks?.Stop(); _sticks = null;
        _stickPadsOpen = false;
    }

    // A slider's id: "sticks:dz:0" (the left stick's Dead zone), "sticks:range:1" (the right stick's Range).
    static (bool Dz, int Stick)? StickSliderOf(string id) =>
        id.StartsWith("sticks:dz:") && int.TryParse(id[10..], out int a) && a is 0 or 1 ? (true, a)
        : id.StartsWith("sticks:range:") && int.TryParse(id[13..], out int b) && b is 0 or 1 ? (false, b) : null;

    bool ActivateSticks(string id)
    {
        var r = _sticks;
        if (id == "nav:back") { Navigate("settings"); return true; }
        if (r == null) return false;
        bool wasOpen = _stickPadsOpen;
        _stickPadsOpen = false;
        if (id == "sticks:pads") _stickPadsOpen = !wasOpen && !r.Measuring;
        else if (id.StartsWith("sticks:pad:") && int.TryParse(id[11..], out int pad)) { r.Choose(pad); _remapFocus = _keys ? "sticks:pads" : ""; }
        else if (id is "sticks:calibrate:0" or "sticks:calibrate:1") r.Calibrate(id[^1] - '0');
        else if (id == "sticks:reset") r.Reset();
        else if (StickSliderOf(id) != null) { }   // (the sliders: a press sets them, DragStickSlider)
        else return false;
        return true;
    }

    // Esc closes the list, then stops a calibration, then goes back; the arrows and Enter work the controls as on the
    // remap page, and Left / Right change the slider that has the focus.
    bool HandleSticksKey(Key key)
    {
        if (key == Key.Escape)
        {
            if (_stickPadsOpen) { _stickPadsOpen = false; _remapFocus = _keys ? "sticks:pads" : ""; }
            else if (_sticks?.Cancel() != true) Navigate("settings");
            return true;
        }
        if (_keys && key is Key.Left or Key.Right && _sticks is { } r && StickSliderOf(_remapFocus) is { } sl)
        {
            int step = key == Key.Right ? 1 : -1;
            if (sl.Dz) r.SetDeadzone(sl.Stick, r.Deadzone[sl.Stick] + step);
            else r.SetRange(sl.Stick, r.Range[sl.Stick] + step);
            return true;
        }
        return HandleRemapKey(key);
    }

    // A press or drag on one of the sliders (the pointer's x in the surface's pixels).
    internal bool DragStickSlider(string pressed, float px)
    {
        if (_sticks == null || StickSliderOf(pressed) is not { } sl) return false;
        int k = sl.Stick;
        if (sl.Dz && _dzTrackW[k] > 0) _sticks.SetDeadzone(k, (int)Math.Round((px - _dzTrackX[k]) / _dzTrackW[k] * StickCalibration.MaxDeadzone));
        else if (!sl.Dz && _rangeTrackW[k] > 0) _sticks.SetRange(k, StickCalibration.MinOuter + (int)Math.Round((px - _rangeTrackX[k]) / _rangeTrackW[k] * (100 - StickCalibration.MinOuter)));
        else return false;
        return true;
    }

    void PaintSticks(Graphics g, int W, int H)
    {
        float s = _s, margin = Math.Min(Gutter, 40) * s, cw = Math.Min(1120 * s, W - 2 * margin), x = (W - cw) / 2, between = 30 * s, colW = (cw - between) / 2;
        PaintSectionHead(g, "Calibrate sticks", sub: true);
        var r = _sticks; var cal = r?.Cal;
        var pads = r?.Pads ?? Array.Empty<PadDevice>();
        var sel = r?.Selected;
        bool ready = r?.Ready == true, on = ready && r?.Measuring != true, tight = colW < 380 * s;
        bool Focus(string id) => _keys && _remapFocus == id && (_hover == "" || _hover == id);
        var step = cal?.Now ?? StickCalibration.Step.Idle;

        // which controller, and back to its defaults
        float top = 148 * s, fieldH = 40 * s, resetW = Math.Min(230 * s, cw * .36f), pw = Math.Min(420 * s, cw - resetW - 26 * s), x0 = (W - pw - resetW - 26 * s) / 2;
        if (pads.Count == 0 || sel == null) OptPill(g, "No controller connected", x0, top, pw, fieldH, false, false);
        else
        {
            if (_stickPadsOpen || Focus("sticks:pads")) OptFrame(g, x0, top, pw, fieldH, 1);
            OptPill(g, sel.Name, x0, top, pw, fieldH, true, on, arrow: true, Hov("sticks:pads", on && _hover == "sticks:pads"));
            if (on) AddHit("sticks:pads", x0, top, pw, fieldH);
        }
        OptButton(g, "sticks:reset", "Reset sticks", "retry", x0 + pw + 26 * s, top, resetW, fieldH, ready, Focus("sticks:reset"));

        string prompt = r?.Status is { Length: > 0 } text ? text
            : step == StickCalibration.Step.Idle && sel != null ? ""   // (the sliders show what is saved)
            : StickCalibration.Prompt(step);
        float cardY = top + fieldH + 28 * s, head = 50 * s, cardH = 444 * s;
        for (int k = 0; k < 2; k++)
        {
            float px = x + k * (colW + between), pad = (tight ? 14 : 24) * s, inner = colW - 2 * pad, rad = (tight ? 68 : 80) * s;
            int slider = r?.Deadzone[k] ?? 0, range = r?.Range[k] ?? 100;
            bool turn = r?.Measuring == true && cal!.Stick == k, measured = cal?.Now is StickCalibration.Step.Roll or StickCalibration.Step.Done && cal.Measures(k);
            OptCard(g, px, cardY, colW, cardH, "opt:stick", k == 0 ? "Left stick" : "Right stick", ready || sel == null ? null : OptSlate);
            float cx = tight ? px + colW / 2 : px + pad + rad + 4 * s, cy = cardY + head + 22 * s + rad;
            using (var fill = new SolidBrush(A(OptPale))) g.FillEllipse(fill, cx - rad, cy - rad, 2 * rad, 2 * rad);
            int dz = cal?.Now == StickCalibration.Step.Roll && cal.Measures(k) ? cal.DriftPercent(k) : slider;   // (rolling: the drift it saw; else the slider's)
            if (dz > 0)
                using (var fill = new SolidBrush(A(Color.FromArgb(255, 176, 189, 199)))) g.FillEllipse(fill, cx - rad * dz / 100f, cy - rad * dz / 100f, 2 * rad * dz / 100f, 2 * rad * dz / 100f);
            using (var pen = new Pen(A(ArtworkTheme.Fade(OptInk, .16f)), Math.Max(1, 1.2f * s))) { g.DrawLine(pen, cx - rad, cy, cx + rad, cy); g.DrawLine(pen, cx, cy - rad, cx, cy + rad); }
            if (!measured && range < 100)
            {   // (the Range: past this ring counts as pushed all the way)
                float rr = rad * range / 100f;
                using var pen = new Pen(A(Vivid(PageColor())), 2 * s);
                g.DrawEllipse(pen, cx - rr, cy - rr, 2 * rr, 2 * rr);
            }
            using (var pen = new Pen(A(OptInk), 4 * s)) g.DrawEllipse(pen, cx - rad, cy - rad, 2 * rad, 2 * rad);
            if (measured)
            {   // (the reach so far: each direction's farthest, joined to its neighbours reached too)
                var reach = cal!.ReachOf(k);
                PointF At(int i)
                {
                    double a = (i + 0.5) / reach.Length * 2 * Math.PI - Math.PI, len = Math.Min(1, reach[i]) * rad;
                    return new PointF((float)(cx + Math.Cos(a) * len), (float)(cy - Math.Sin(a) * len));
                }
                using var pen = new Pen(A(Color.FromArgb(255, 240, 150, 24)), 4 * s);
                for (int i = 0; i < reach.Length; i++)
                {
                    int j = (i + 1) % reach.Length;
                    if (reach[i] > 0 && reach[j] > 0) { var (p, q) = (At(i), At(j)); g.DrawLine(pen, p.X, p.Y, q.X, q.Y); }
                }
            }
            var (sx, sy) = r == null ? (0, 0) : k == 0 ? r.Left : r.Right;
            float dx = (float)Math.Clamp(sx / 32767.0, -1, 1) * rad, dy = (float)Math.Clamp(sy / 32767.0, -1, 1) * rad;
            {   // (where the stick is: a fine crosshair and a small dot, to read against the dead zone and the Range ring)
                float px0 = cx + dx, py0 = cy + dy, arm = 11 * s, gap = 3.5f * s;
                var c = A(sel == null ? ArtworkTheme.Muted : Vivid(PageColor()));
                using (var pen = new Pen(c, Math.Max(1, 1.6f * s)))
                {
                    g.DrawLine(pen, px0 - arm, py0, px0 - gap, py0); g.DrawLine(pen, px0 + gap, py0, px0 + arm, py0);
                    g.DrawLine(pen, px0, py0 - arm, px0, py0 - gap); g.DrawLine(pen, px0, py0 + gap, px0, py0 + arm);
                }
                using (var fill = new SolidBrush(c)) g.FillEllipse(fill, px0 - 2.4f * s, py0 - 2.4f * s, 4.8f * s, 4.8f * s);
            }
            // beside it: how far it is pushed now, in the page's colour once it counts as all the way; what it measured or asks for
            int now = StickCalibration.Percent(sx, sy);
            string line = turn ? prompt : measured ? UiLocale.Format("Drift {0}%   Reach {1}%", cal!.DriftPercent(k), cal.ReachPercent(k)) : "";
            if (!tight)
            {
                float tx = cx + rad + 30 * s, tw = px + colW - pad - tx;
                if (sel != null) { string pc = now + "%"; float big = 54 * s; PaintName(g, pc, tx + NameWidth(pc, big) / 2, cy - (line == "" ? 0 : 40 * s), big, now <= slider ? ArtworkTheme.Mix(OptInk, OptPale, .55f) : now >= range ? Vivid(PageColor()) : OptInk, 0, Color.Transparent); }
                if (line != "") ArtworkTheme.DrawWrapped(g, line, FB(18 * s, true), A(OptInk), tx - 2 * s, cy + 2 * s, tw, 92 * s);
            }
            // the stick's own Dead zone, then its Range, stacked under it
            float sh = (tight ? 54 : 44) * s, dzY = cy + rad + 24 * s, rangeY = dzY + sh + 14 * s;
            void Slider(string id, string label, int value, int min, int max, float y0, out float trackX, out float trackW)
            {
                bool here = Focus(id) || _hover == id && on;
                string number = value + "%"; float vpx = 17 * s;
                if (tight)
                {   // (a narrow window: the name and the number over the slider)
                    var (one, opx, ow) = OptName(label, 17 * s, inner - 70 * s);
                    Color ink = here ? Vivid(PageColor()) : OptInk;
                    PaintWord(g, one[0], px + pad + ow / 2, y0 + 7 * s, opx, ink); PaintWord(g, number, px + pad + inner - WordWidth(number, vpx) / 2, y0 + 7 * s, vpx, ink);
                    (trackX, trackW) = (px + pad + 5 * s, inner - 10 * s);
                    OptSlider(g, trackX, y0 + 28 * s, trackW, 24 * s, (value - min) / (float)(max - min), here, on);
                    if (on) AddHit(id, trackX - 5 * s, y0, trackW + 10 * s, sh);
                    return;
                }
                float split = px + pad + inner * (tight ? .42f : .34f), end = 70 * s, cut = sh * .42f;
                var (names, npx, _) = OptName(label, (tight ? 15 : 19) * s, split - px - pad - sh * .3f - 14 * s);
                OptRow(g, px + pad, y0, inner, sh, split, "", names, npx, here, here ? OptSince(id) : 1, sel != null);
                Poly(g, here ? Color.Black : OptBlock, (px + pad + inner - end + cut / 2, y0), (px + pad + inner, y0), (px + pad + inner, y0 + sh), (px + pad + inner - end - cut / 2, y0 + sh));
                PaintName(g, number, px + pad + inner - 10 * s - NameWidth(number, vpx) / 2, y0 + sh / 2, vpx, here ? Color.White : OptInk, 0, Color.Transparent);
                trackX = split + 24 * s; trackW = px + pad + inner - end - 26 * s - trackX;
                OptSlider(g, trackX, y0, trackW, sh, (value - min) / (float)(max - min), here, on);
                if (on) AddHit(id, trackX - 8 * s, y0, trackW + 16 * s, sh);
            }
            Slider("sticks:dz:" + k, "Dead zone", slider, 0, StickCalibration.MaxDeadzone, dzY, out _dzTrackX[k], out _dzTrackW[k]);
            Slider("sticks:range:" + k, "Range", range, StickCalibration.MinOuter, 100, rangeY, out _rangeTrackX[k], out _rangeTrackW[k]);
            float bw = Math.Min(260 * s, inner);
            OptButton(g, "sticks:calibrate:" + k, turn ? "Start over" : "Calibrate", "opt:stick", px + colW / 2 - bw / 2, cardY + cardH - 62 * s, bw, 44 * s, ready, Focus("sticks:calibrate:" + k));
        }
        _help = prompt != "" ? UiLocaleText(prompt) : UiLocaleText("Changes apply the next time the game starts.");
        if (_stickPadsOpen && sel != null)
        {   // (the dropdown's list, over the page, as a Settings row's (DetailsArtwork.cs PaintDropdown))
            float itemH = 40 * s, ly = top + fieldH + 9 * s, listH = pads.Count * itemH + 8 * s;
            ListBox(g, x0, ly, pw, listH);
            for (int i = 0; i < pads.Count; i++)
            {
                string id = "sticks:pad:" + i;
                float iy = ly + 4 * s + i * itemH, px = 18 * s;
                bool hot = _hover == id || Focus(id), chosen = pads[i] == sel;
                ListLine(g, x0, iy, pw, itemH, chosen, hot);
                px *= Math.Min(1, (pw - 60 * s) / WordWidth(pads[i].Name, px));
                PaintWord(g, pads[i].Name, x0 + 18 * s + WordWidth(pads[i].Name, px) / 2, iy + itemH / 2, px, OptInk);
                AddHit(id, x0, iy, pw, itemH);
            }
        }
    }
}
