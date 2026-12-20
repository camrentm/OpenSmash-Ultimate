// Settings > Controls > Sticks > Calibrate (main's StickPage.cs, drawn on the surface): pick a connected pad, press
// CALIBRATE, let go of the sticks, roll them round the edge, SAVE (the Dead zone slider sets the dead zone by hand; a
// calibration moves it to what it measured). The dead zone and outer zone that fit
// (StickCalibration.cs, shared with main) go in the pad's [device <GUID>] section of config/controllers.ini, as the
// remap page's buttons do. SDL is open only while the page is shown, so the game finds the pads free.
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
    public int Deadzone { get; private set; }   // (the slider: 0-50)
    public bool DeadzoneChanged => Selected != null && Deadzone != StickCalibration.SliderValue(SavedValues().Deadzone, Selected.Type);
    public bool CanSave => Ready && !Measuring && (Cal.Now == StickCalibration.Step.Done || DeadzoneChanged);

    public void SetDeadzone(int value) { if (Ready && !Measuring) Deadzone = Math.Clamp(value, 0, StickCalibration.MaxDeadzone); }
    void SyncDeadzone() => Deadzone = Selected == null ? 0 : StickCalibration.SliderValue(SavedValues().Deadzone, Selected.Type);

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
        if (Selected == null && Pads.Count > 0) { Selected = Pads[0]; SyncDeadzone(); }
        if (source.Problem == "" && Pads.Count == 0) SetStatus(NoPads, false);
        else if (source.Problem == "" && Status == NoPads) SetStatus("", false);
    }

    public void Choose(int index)
    {
        if (index < 0 || index >= Pads.Count) return;
        Selected = Pads[index]; Cal.Cancel(); SyncDeadzone(); SetStatus("", false);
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
            if (Cal.Now == StickCalibration.Step.Done) Deadzone = Cal.Result(Selected.Type).Deadzone ?? StickCalibration.DefaultDeadzone(Selected.Type);   // (what it measured)
            SetStatus("", false);
        }
    }

    public void Calibrate()
    {
        if (!Ready) return;
        Cal.Start(clock());
        SetStatus("", false);
    }

    public bool Cancel()
    {
        if (!Measuring) return false;
        Cal.Cancel(); SetStatus("Cancelled.", false);
        return true;
    }

    // A finished calibration saves its outer zone and the slider's dead zone; otherwise the slider's dead zone alone.
    public void Save()
    {
        if (Selected == null || !CanSave) return;
        bool measured = Cal.Now == StickCalibration.Step.Done;
        int? dz = StickCalibration.DeadzoneToWrite(Deadzone, Selected.Type), outer = measured ? Cal.Result(Selected.Type).OuterZone : null;
        if (!Write(dz, outer, measured)) return;
        Cal.Cancel();
        var saved = SavedValues();
        SetStatus(measured ? StickCalibration.Saved(dz, outer) : UiLocale.Format("Saved: dead zone {0}, outer zone {1}.", UiLocale.Text(saved.Deadzone), UiLocale.Text(saved.Outer)), false);
        SyncDeadzone();
    }

    public void Reset()
    {
        if (Selected == null) return;
        Cal.Cancel();
        if (Write(null, null)) { SetStatus("Sticks reset.", false); SyncDeadzone(); }
    }

    bool Write(int? deadzone, int? outer, bool outerToo = true)
    {
        try
        {
            string section = PadProfile.SectionFor(Selected!.Guid), comment = Selected.Name + " (" + Selected.Type + ")";
            string text = PadProfile.Set(IniText(), section, "deadzone", deadzone?.ToString(), comment);
            if (outerToo) text = PadProfile.Set(text, section, "outer_zone", outer?.ToString(), comment);
            Directory.CreateDirectory(Path.GetDirectoryName(iniPath)!);
            File.WriteAllText(iniPath, text, new UTF8Encoding(false));
            return true;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { SetStatus("controllers.ini could not be written: " + e.Message, true); return false; }
    }

    // The pad's saved dead zone and outer zone, as the game takes them (a key no section sets: the game's default).
    public (string Deadzone, string Outer) SavedValues()
    {
        if (Selected == null) return ("", "");
        string ini = IniText();
        string Of(string key)
        {
            var (v, from) = PadProfile.Effective(ini, Selected.Guid, Selected.Name, Selected.Type, key);
            return from == "" || v == "" ? "default" : v + "%";
        }
        return (Of("deadzone"), Of("outer_zone"));
    }

    void SetStatus(string text, bool bad) { Status = text; StatusBad = bad; }
}

public sealed partial class ClassicSurface
{
    StickState? _sticks;
    DispatcherTimer? _sticksTimer;
    float _dzTrackX, _dzTrackW;   // (the Dead zone slider's track, for a drag: ClassicSurface's pointer handlers)
    internal StickState? Sticks => _sticks;

    void EnterSticks()
    {
        _remapFocus = "";
        if (Project == null) return;
        string root = Project.Root;
        _sticks = new StickState(Project.ConfigFile("controllers.ini"), PadSourceFactory ?? (() => PadSources.ForProject(root)));
        _sticks.Start();
        _sticksTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(16) };
        _sticksTimer.Tick += (_, _) => { _sticks?.Poll(); InvalidateVisual(); };
        _sticksTimer.Start();
    }

    void LeaveSticks()
    {
        _sticksTimer?.Stop(); _sticksTimer = null;
        _sticks?.Stop(); _sticks = null;
    }

    bool ActivateSticks(string id)
    {
        var r = _sticks;
        if (id == "nav:back") { Navigate("settings"); return true; }
        if (r == null) return false;
        if (id.StartsWith("sticks:pad:") && int.TryParse(id[11..], out int pad)) r.Choose(pad);
        else if (id == "sticks:calibrate") r.Calibrate();
        else if (id == "sticks:save") r.Save();
        else if (id == "sticks:reset") r.Reset();
        else if (id == "sticks:dz") { }   // (the slider: a press sets it, DragDeadzone)
        else return false;
        return true;
    }

    // Esc stops a calibration first, then goes back; the arrows and Enter work the buttons as on the remap page, and
    // Left / Right change the Dead zone slider when it has the focus.
    bool HandleSticksKey(Key key)
    {
        if (key == Key.Escape)
        {
            if (_sticks?.Cancel() != true) Navigate("settings");
            return true;
        }
        if (_keys && _remapFocus == "sticks:dz" && key is Key.Left or Key.Right && _sticks is { } r)
        {
            r.SetDeadzone(r.Deadzone + (key == Key.Right ? 1 : -1));
            return true;
        }
        return HandleRemapKey(key);
    }

    // A press or drag on the Dead zone slider (the pointer's x in the surface's pixels).
    internal bool DragDeadzone(string pressed, float px)
    {
        if (pressed != "sticks:dz" || _sticks == null || _dzTrackW <= 0) return false;
        _sticks.SetDeadzone((int)Math.Round((px - _dzTrackX) / _dzTrackW * StickCalibration.MaxDeadzone));
        return true;
    }

    void PaintSticks(Graphics g, int W, int H)
    {
        float s = _s, x = Gutter * s, cw = W - 2 * x, colW = (cw - 24 * s) / 2;
        PaintSectionHead(g, "04 / SETTINGS", "CALIBRATE STICKS");
        var r = _sticks;
        var st = PushFade(g, Up((float)(Now - _viewAt), 0.2f), 16 * s);
        float top = ContentTop * s - 4 * s;
        void Btn(string id, string label, float bx, float by, float bw, float bh, bool primary, bool enabled, bool selected = false)
        {
            ArtworkTheme.ButtonAnimated(g, label, bx, by, bw, bh, s, primary || selected, Hov(id, enabled && _hover == id), enabled, 12 * s, _alpha, press: Press(id));
            if (enabled && _keys && _remapFocus == id)
            {   // (the arrows' button: an accent edge, as on the remap page)
                using var path = ArtworkTheme.Para(bx, by, bw, bh, Math.Min(12 * s, bh * 0.24f));
                var clip = g.Save();
                g.SetClip(path, CombineMode.Intersect);
                using (var pen = new Pen(A(ArtworkTheme.Accent), 4 * s)) g.DrawPath(pen, path);
                g.Restore(clip);
            }
            if (enabled) AddHit(id, bx, by, bw, bh);
        }
        var pads = r?.Pads ?? Array.Empty<PadDevice>();
        var sel = r?.Selected;
        if (pads.Count == 0)
            ArtworkTheme.Label(g, "NO CONTROLLER CONNECTED", FM(12 * s), A(ArtworkTheme.Muted), x, top, 38 * s, 12 * s * 0.16f);
        float pw = (cw - 3 * 10 * s) / 4;
        using (var padFont = ArtworkTheme.Body(12 * s, true))
            for (int i = 0; i < Math.Min(4, pads.Count); i++)
                Btn("sticks:pad:" + i, ArtworkTheme.FitText(g, pads[i].Name.ToUpperInvariant(), padFont, padFont.Size * 0.1f, pw - 32 * s),
                    x + i * (pw + 10 * s), top, pw, 38 * s, false, true, pads[i] == sel);

        var cal = r?.Cal;
        bool measured = cal?.Now is StickCalibration.Step.Roll or StickCalibration.Step.Done;
        var saved = r?.SavedValues() ?? ("", "");
        int slider = r?.Deadzone ?? 0;
        float rad = 96 * s, circlesTop = top + 58 * s;
        for (int k = 0; k < 2; k++)
        {
            float px = x + k * (colW + 24 * s), cx = px + colW / 2, cy = circlesTop + 26 * s + rad;
            ArtworkTheme.DrawText(g, k == 0 ? "LEFT STICK" : "RIGHT STICK", FM(12 * s, true), A(ArtworkTheme.Muted), px, circlesTop, colW, 20 * s, StringAlignment.Center);
            using (var fill = new SolidBrush(A(White(10)))) g.FillEllipse(fill, cx - rad, cy - rad, 2 * rad, 2 * rad);
            using (var pen = new Pen(A(ArtworkTheme.Muted), 1.5f * s)) g.DrawEllipse(pen, cx - rad, cy - rad, 2 * rad, 2 * rad);
            int dz = cal?.Now == StickCalibration.Step.Roll ? cal.DriftPercent(k) : slider;   // (rolling: the drift it saw; else the slider's)
            if (dz > 0)
                using (var fill = new SolidBrush(A(White(28)))) g.FillEllipse(fill, cx - rad * dz / 100f, cy - rad * dz / 100f, 2 * rad * dz / 100f, 2 * rad * dz / 100f);
            if (measured)
            {   // (the reach so far: each direction's farthest, joined to its neighbours reached too)
                var reach = cal!.ReachOf(k);
                PointF At(int i)
                {
                    double a = (i + 0.5) / reach.Length * 2 * Math.PI - Math.PI, len = Math.Min(1, reach[i]) * rad;
                    return new PointF((float)(cx + Math.Cos(a) * len), (float)(cy - Math.Sin(a) * len));
                }
                using var pen = new Pen(A(ArtworkTheme.Accent), 2 * s);
                for (int i = 0; i < reach.Length; i++)
                {
                    int j = (i + 1) % reach.Length;
                    if (reach[i] > 0 && reach[j] > 0) { var (p, q) = (At(i), At(j)); g.DrawLine(pen, p.X, p.Y, q.X, q.Y); }
                }
            }
            var (sx, sy) = r == null ? (0, 0) : k == 0 ? r.Left : r.Right;
            float dx = (float)Math.Clamp(sx / 32767.0, -1, 1) * rad, dy = (float)Math.Clamp(sy / 32767.0, -1, 1) * rad, dot = 9 * s;
            using (var fill = new SolidBrush(A(sel == null ? ArtworkTheme.Muted : ArtworkTheme.Accent))) g.FillEllipse(fill, cx + dx - dot, cy + dy - dot, 2 * dot, 2 * dot);
            if (measured)
                ArtworkTheme.DrawText(g, UiLocale.Format("Drift {0}%   Reach {1}%", cal!.DriftPercent(k), cal.ReachPercent(k)), FB(13 * s), A(ArtworkTheme.Text),
                    px, cy + rad + 8 * s, colW, 22 * s, StringAlignment.Center, localize: false);
        }

        float dzY = circlesTop + 26 * s + 2 * rad + 40 * s, bh = 38 * s, bw = 200 * s, by = dzY + bh + 12 * s;
        bool ready = r?.Ready == true;
        {   // (the Dead zone slider, as the Volume row's)
            bool on = ready && r?.Measuring != true;
            float sw = 3 * bw + 24 * s, labelW = 150 * s, valueW = 60 * s, tx = x + labelW, tw = sw - labelW - valueW, mid = dzY + bh / 2, th = 4 * s;
            _dzTrackX = tx; _dzTrackW = tw;
            ArtworkTheme.DrawText(g, UiLocale.Text("Dead zone").ToUpperInvariant(), FM(12 * s, true), A(ArtworkTheme.Muted), x, dzY + (bh - 20 * s) / 2, labelW - 12 * s, 20 * s, localize: false);
            using (var b = new SolidBrush(A(White(40)))) g.FillRectangle(b, tx, mid - th / 2, tw, th);
            using (var b = new SolidBrush(A(on ? ArtworkTheme.Accent : ArtworkTheme.Muted))) g.FillRectangle(b, tx, mid - th / 2, tw * slider / StickCalibration.MaxDeadzone, th);
            float kr = 7 * s, kx = tx + tw * slider / StickCalibration.MaxDeadzone;
            using (var b = new SolidBrush(A(on ? ArtworkTheme.Text : ArtworkTheme.Muted))) g.FillEllipse(b, kx - kr, mid - kr, 2 * kr, 2 * kr);
            if (on && _keys && _remapFocus == "sticks:dz")
                using (var pen = new Pen(A(ArtworkTheme.Accent), 2 * s)) g.DrawEllipse(pen, kx - kr - 3 * s, mid - kr - 3 * s, 2 * (kr + 3 * s), 2 * (kr + 3 * s));
            ArtworkTheme.DrawText(g, slider + "%", FB(13 * s, true), A(on ? ArtworkTheme.Text : ArtworkTheme.Muted), tx + tw, dzY + (bh - 22 * s) / 2, valueW, 22 * s, StringAlignment.Far, localize: false);
            if (on) AddHit("sticks:dz", tx - kr, dzY, tw + 2 * kr, bh);
        }
        Btn("sticks:calibrate", r?.Measuring == true ? "START OVER" : "CALIBRATE", x, by, bw, bh, true, ready);
        Btn("sticks:save", "SAVE", x + bw + 12 * s, by, bw, bh, false, r?.CanSave == true);
        Btn("sticks:reset", "RESET STICKS", x + 2 * (bw + 12 * s), by, bw, bh, false, ready);
        var step = cal?.Now ?? StickCalibration.Step.Idle;
        string prompt = r?.Status is { Length: > 0 } text ? text
            : step == StickCalibration.Step.Idle && sel != null ? UiLocale.Format("Saved: dead zone {0}, outer zone {1}.", UiLocale.Text(saved.Item1), UiLocale.Text(saved.Item2))
            : StickCalibration.Prompt(step);
        ArtworkTheme.DrawText(g, prompt, FB(14 * s, step != StickCalibration.Step.Idle), A(r?.StatusBad == true ? ArtworkTheme.Bad : step == StickCalibration.Step.Idle ? ArtworkTheme.Muted : ArtworkTheme.Text),
            x, by + bh + 12 * s, cw, 24 * s);
        ArtworkTheme.DrawText(g, "Changes apply the next time the game starts.", FB(13 * s), A(ArtworkTheme.Muted), x, by + bh + 38 * s, cw, 22 * s);
        PopFade(g, st);
    }
}
