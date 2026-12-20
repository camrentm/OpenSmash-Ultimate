using System.Drawing;
using System.Drawing.Drawing2D;
using System.Text;
using System.Windows.Forms;

namespace OpenSmash.Launcher;

// Settings > Controls > Sticks > Calibrate: pick a connected pad, press CALIBRATE, let go of the sticks, roll them round
// the edge: what fits is saved straight away. The Dead zone and Range sliders set the two by hand (a calibration moves
// them to what it measured) and save as they change. The dead zone and outer zone that fit (StickCalibration.cs) go in the pad's [device <GUID>] section of
// config\controllers.ini, as the remap page's buttons do (PadProfile.cs). The Esc menu's Controllers > Sticks page is the
// in-game side: its Recalibrate is for the GameCube adapter the game reads itself, for that run only.
internal sealed class StickPage : UserControl
{
    readonly string repo;
    readonly Func<IPadSource> makeSource;
    readonly Func<DateTime> clock;
    IPadSource? source;
    IReadOnlyList<PadDevice> pads = Array.Empty<PadDevice>();
    PadDevice? pad;
    readonly StickCalibration cal = new();
    (int X, int Y) left, right;
    string status = "";
    bool statusBad;
    float scale = 1;
    readonly System.Windows.Forms.Timer timer = new() { Interval = 16 };
    readonly RoomButton padPick = new("", "pads") { FitLabel = true, Chevron = true };   // (the connected pads, as a dropdown)
    readonly RoomButton calibrate = new("CALIBRATE", "calibrate", primary: true), reset = new("RESET STICKS", "reset");
    readonly StickSlider slider = new("deadzone", "Dead zone", 0, StickCalibration.MaxDeadzone), range = new("range", "Range", StickCalibration.MinOuter, 100);
    bool syncing;   // (the sliders set from the file: not a change to save)
    DateTime nextScan;
    const string NoPads = "Connect a controller.";
    public event Action? BackRequested;

    public string StatusText => status;
    public PadDevice? Selected => pad;
    public StickCalibration.Step Step => cal.Now;
    public int Deadzone { get => slider.Value; set => slider.Value = value; }
    public int Range { get => range.Value; set => range.Value = value; }

    public StickPage(string repo, Func<IPadSource> makeSource, Func<DateTime>? clock = null)
    {
        this.repo = repo;
        this.makeSource = makeSource;
        this.clock = clock ?? (() => DateTime.UtcNow);
        Name = "stick-page";
        SetStyle(ControlStyles.OptimizedDoubleBuffer | ControlStyles.AllPaintingInWmPaint | ControlStyles.UserPaint | ControlStyles.ResizeRedraw, true);
        BackColor = Theme.Bg;
        ForeColor = Theme.Text;
        AutoScaleMode = AutoScaleMode.None;
        Size = new Size(1088, 440);
        int tab = 10;
        padPick.TabIndex = tab++; padPick.Visible = false; Controls.Add(padPick);
        padPick.Click += (_, _) => OpenPadList();
        foreach (var sl in new[] { slider, range }) { sl.TabIndex = tab++; Controls.Add(sl); sl.Changed += SliderMoved; }
        foreach (var b in new[] { calibrate, reset }) { b.TabIndex = tab++; Controls.Add(b); }
        calibrate.Click += (_, _) => Calibrate();
        reset.Click += (_, _) => Reset();
        timer.Tick += (_, _) => Poll();
    }

    string IniPath => GameFolder.ConfigFile(repo, "controllers.ini");
    string IniText() { try { return File.Exists(IniPath) ? File.ReadAllText(IniPath) : ""; } catch (IOException) { return ""; } }

    // Shown: SDL opened (the game's own SDL3.dll) and the pads listed; hidden: closed again, so the game gets them.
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
        UpdateButtons();
        timer.Start();
    }

    public void Stop()
    {
        timer.Stop();
        cal.Cancel();
        source?.Dispose();
        source = null;
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing) { Stop(); timer.Dispose(); }
        base.Dispose(disposing);
    }

    protected override bool ProcessCmdKey(ref Message msg, Keys keyData)
    {
        if (keyData == Keys.Escape) { if (!CancelCalibration()) BackRequested?.Invoke(); return true; }
        if (keyData is Keys.Left or Keys.Right && ActiveControl is StickSlider { Focused: true, Enabled: true } sl) { sl.Value += keyData == Keys.Right ? 1 : -1; return true; }
        if (keyData is Keys.Up or Keys.Down or Keys.Left or Keys.Right) { MoveFocus(keyData); return true; }
        return base.ProcessCmdKey(ref msg, keyData);
    }

    public bool CancelCalibration()
    {
        if (cal.Now is not (StickCalibration.Step.LetGo or StickCalibration.Step.Roll)) return false;
        cal.Cancel(); SetStatus("Cancelled.", false); UpdateButtons();
        return true;
    }

    // Arrows move between the buttons (and the slider: Left / Right change it) by position, Enter presses one (as the
    // remap page).
    public void MoveFocus(Keys key)
    {
        var items = Controls.Cast<Control>().Where(b => b is RoomButton or StickSlider && b.Visible && b.Enabled).ToList();
        if (items.Count == 0) return;
        if (ActiveControl is not { } cur || !cur.Focused || !items.Contains(cur)) { items.OrderBy(b => b.TabIndex).First().Focus(); return; }
        var c = cur.Bounds;
        float cx = c.X + c.Width / 2f, cy = c.Y + c.Height / 2f;
        bool sideways = key is Keys.Left or Keys.Right;
        var next = new List<(Control B, float Along, float Off)>();
        foreach (var b in items)
        {
            var r = b.Bounds;
            float dx = r.X + r.Width / 2f - cx, dy = r.Y + r.Height / 2f - cy;
            float along = key switch { Keys.Up => -dy, Keys.Down => dy, Keys.Left => -dx, _ => dx };
            if (along <= 1 || sideways && (r.Bottom <= c.Top || r.Top >= c.Bottom)) continue;
            next.Add((b, along, Math.Abs(sideways ? dy : dx)));
        }
        if (next.Count == 0) return;
        float near = next.Min(n => n.Along), band = sideways ? 1 : c.Height / 2f;
        next.Where(n => n.Along <= near + band).MinBy(n => n.Off).B.Focus();
    }

    void Scan()
    {
        nextScan = clock().AddSeconds(1);
        if (source == null)
        {
            bool had = pads.Count > 0;
            pads = Array.Empty<PadDevice>(); pad = null; cal.Cancel();
            if (had) UpdatePadPick();
            UpdateButtons(); return;
        }
        var now = source.Pads();
        bool changed = now.Count != pads.Count || now.Where((p, i) => p != pads[i]).Any();
        pads = now;
        if (pad != null && !pads.Contains(pad)) { pad = null; cal.Cancel(); }
        if (pad == null && pads.Count > 0) { pad = pads[0]; SyncSliders(); UpdatePadPick(); }
        if (changed) { UpdatePadPick(); UpdateButtons(); }
        if (source.Problem == "" && pads.Count == 0) SetStatus(NoPads, false);
        else if (source.Problem == "" && status == NoPads) SetStatus("", false);
    }

    void UpdatePadPick()
    {
        padPick.Text = pad?.Name ?? "";
        padPick.AccessibleName = pad?.Name ?? "";
        padPick.Visible = pads.Count > 0;
        padPick.Invalidate();
    }

    // The dropdown: every connected pad, the chosen one ticked.
    void OpenPadList()
    {
        if (pads.Count == 0) return;
        var menu = new ContextMenuStrip { ShowImageMargin = false, ShowCheckMargin = true, BackColor = Theme.Bg2, ForeColor = Theme.Text, Font = Theme.Body(12 * scale, true) };
        for (int i = 0; i < pads.Count; i++)
        {
            int at = i;
            var item = new ToolStripMenuItem(pads[i].Name) { Checked = pads[i] == pad, ForeColor = Theme.Text };
            item.Click += (_, _) => ChoosePad(at);
            menu.Items.Add(item);
        }
        menu.Closed += (_, _) => BeginInvoke(menu.Dispose);
        menu.Show(padPick, new Point(0, padPick.Height));
    }

    // Another pad from the dropdown (its own dead zone and range: the sliders show its section's).
    public void ChoosePad(int index)
    {
        if (index < 0 || index >= pads.Count) return;
        pad = pads[index]; cal.Cancel(); SyncSliders(); SetStatus("", false); UpdatePadPick(); UpdateButtons();
    }

    // One reading of the sticks (the timer's tick; the tests call it with their own pad and clock).
    public void Poll()
    {
        bool measuring = cal.Now is StickCalibration.Step.LetGo or StickCalibration.Step.Roll;
        if (clock() >= nextScan && !measuring) Scan();
        if (pad == null || source == null) { left = right = (0, 0); return; }
        source.Pressed(pad.Id);   // (SDL's update)
        left = source.Stick(pad.Id, false);
        right = source.Stick(pad.Id, true);
        var was = cal.Now;
        cal.Feed(clock(), left, right);
        if (cal.Now != was)
        {
            SetStatus("", false);
            if (cal.Now == StickCalibration.Step.Done) SaveMeasured();
            UpdateButtons();
        }
        Invalidate();
    }

    public void Calibrate()
    {
        if (pad == null || source == null) return;
        cal.Start(clock());
        SetStatus("", false);
        UpdateButtons();
    }

    // A finished calibration: the sliders moved to what it measured, and saved.
    void SaveMeasured()
    {
        var (dz, outer) = cal.Result(pad!.Type);
        Sync(dz ?? StickCalibration.DefaultDeadzone(pad.Type), outer ?? StickCalibration.DefaultOuter(pad.Type));
        if (Write(dz, outer)) SetStatus("Saved.", false);
        cal.Cancel();
    }

    // A slider moved by hand: both saved straight away.
    void SliderMoved()
    {
        if (syncing || pad == null) return;
        if (Write(StickCalibration.DeadzoneToWrite(slider.Value, pad.Type), StickCalibration.OuterToWrite(range.Value, pad.Type))) SetStatus("Saved.", false);
        Invalidate();
    }

    public void Reset()
    {
        if (pad == null) return;
        cal.Cancel();
        if (Write(null, null)) { SetStatus("Sticks reset.", false); SyncSliders(); }
        UpdateButtons();
    }

    // The sliders back on the pad's saved dead zone and outer zone (or its defaults).
    void SyncSliders()
    {
        if (pad == null) { Sync(0, 100); return; }
        var saved = SavedValues();
        Sync(StickCalibration.SliderValue(saved.Deadzone, pad.Type), StickCalibration.RangeValue(saved.Outer, pad.Type));
    }

    void Sync(int dz, int outer) { syncing = true; slider.Value = dz; range.Value = outer; syncing = false; }

    bool Write(int? deadzone, int? outer)
    {
        try
        {
            string section = PadProfile.SectionFor(pad!.Guid), comment = pad.Name + " (" + pad.Type + ")";
            string text = PadProfile.Set(IniText(), section, "deadzone", deadzone?.ToString(), comment);
            text = PadProfile.Set(text, section, "outer_zone", outer?.ToString(), comment);
            Directory.CreateDirectory(Path.GetDirectoryName(IniPath)!);
            File.WriteAllText(IniPath, text, new UTF8Encoding(false));
            return true;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { SetStatus("controllers.ini could not be written: " + e.Message, true); return false; }
    }

    void SetStatus(string text, bool bad) { status = text; statusBad = bad; Invalidate(); }

    void UpdateButtons()
    {
        bool ready = pad != null && source != null;
        calibrate.Enabled = ready;
        calibrate.Text = cal.Now is StickCalibration.Step.LetGo or StickCalibration.Step.Roll ? "START OVER" : "CALIBRATE";
        bool measuring = cal.Now is StickCalibration.Step.LetGo or StickCalibration.Step.Roll;
        reset.Enabled = ready;
        slider.Enabled = range.Enabled = ready && !measuring;
        padPick.Enabled = ready && !measuring;
        Invalidate();
    }

    // The pad's saved dead zone and outer zone, as the game takes them (a key no section sets: the game's default).
    (string Deadzone, string Outer) SavedValues()
    {
        if (pad == null) return ("", "");
        string ini = IniText();
        string Of(string key)
        {
            var (v, from) = PadProfile.Effective(ini, pad.Guid, pad.Name, pad.Type, key);
            return from == "" || v == "" ? "default" : v + "%";
        }
        return (Of("deadzone"), Of("outer_zone"));
    }

    public void LayoutPage(float s)
    {
        scale = s;
        int X(float v) => (int)Math.Round(v * s);
        float W = Width / s;
        padPick.SetBounds(X(0), X(28), X(Math.Min(420, W / 2)), X(40));
        float by = 400, bw = 200, colW = (W - 24) / 2;
        slider.SetBounds(X(0), X(350), X(colW), X(38));
        range.SetBounds(X(colW + 24), X(350), X(colW), X(38));
        slider.UiScale = range.UiScale = s;
        calibrate.SetBounds(X(0), X(by), X(bw), X(38));
        reset.SetBounds(X(bw + 12), X(by), X(bw), X(38));
        foreach (RoomButton b in Controls.OfType<RoomButton>()) b.UiScale = s;
        Invalidate();
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        base.OnPaint(e);
        var g = e.Graphics; float s = scale, W = Width / s, colW = (W - 24) / 2;
        g.SmoothingMode = SmoothingMode.AntiAlias;
        void Text(string text, float x, float y, float width, float height, float size, Color color, bool bold = false, bool center = false)
        {
            using var font = Theme.Body(size * s, bold);
            using var brush = new SolidBrush(color);
            using var fmt = new StringFormat { Alignment = center ? StringAlignment.Center : StringAlignment.Near };
            g.DrawString(UiLocale.Text(text), font, brush, new RectangleF(x * s, y * s, width * s, height * s), fmt);
        }
        Text(pads.Count == 0 ? "NO CONTROLLER CONNECTED" : "CONTROLLER", 0, 0, W, 24, 13, Theme.Muted, true);
        bool measured = cal.Now is StickCalibration.Step.Roll or StickCalibration.Step.Done;
        for (int k = 0; k < 2; k++)
        {
            float px = k * (colW + 24), r = 100, cx = px + colW / 2, cy = 100 + 14 + r;
            Text(k == 0 ? "LEFT STICK" : "RIGHT STICK", px, 88, colW, 22, 12, Theme.Muted, true, center: true);
            using (var fill = new SolidBrush(Theme.Bg2)) g.FillEllipse(fill, (cx - r) * s, (cy - r) * s, 2 * r * s, 2 * r * s);
            using (var pen = new Pen(Theme.Muted, 1.5f * s)) g.DrawEllipse(pen, (cx - r) * s, (cy - r) * s, 2 * r * s, 2 * r * s);
            int dz = cal.Now == StickCalibration.Step.Roll ? Math.Max(cal.DriftPercent(k), 0) : slider.Value;   // (rolling: the drift it saw; else the slider's)
            if (dz > 0)
                using (var fill = new SolidBrush(Color.FromArgb(60, Theme.Muted))) g.FillEllipse(fill, (cx - r * dz / 100f) * s, (cy - r * dz / 100f) * s, 2 * r * dz / 100f * s, 2 * r * dz / 100f * s);
            if (!measured && range.Value < 100)
            {   // (the Range: past this ring counts as pushed all the way)
                float rr = r * range.Value / 100f;
                using var pen = new Pen(Color.FromArgb(160, Theme.Accent), 1.5f * s) { DashStyle = DashStyle.Dash };
                g.DrawEllipse(pen, (cx - rr) * s, (cy - rr) * s, 2 * rr * s, 2 * rr * s);
            }
            if (measured)
            {   // (the reach so far: each direction's farthest, joined to its neighbours reached too)
                var reach = cal.ReachOf(k);
                PointF At(int i)
                {
                    double a = (i + 0.5) / reach.Length * 2 * Math.PI - Math.PI, len = Math.Min(1, reach[i]) * r;
                    return new PointF((float)(cx + Math.Cos(a) * len) * s, (float)(cy - Math.Sin(a) * len) * s);
                }
                using var pen = new Pen(Theme.Accent, 2 * s);
                for (int i = 0; i < reach.Length; i++)
                {
                    int j = (i + 1) % reach.Length;
                    if (reach[i] > 0 && reach[j] > 0) { var (p, q) = (At(i), At(j)); g.DrawLine(pen, p.X, p.Y, q.X, q.Y); }
                }
            }
            var (sx, sy) = k == 0 ? left : right;
            float dx = (float)Math.Clamp(sx / 32767.0, -1, 1) * r, dy = (float)Math.Clamp(sy / 32767.0, -1, 1) * r;
            {   // (where the stick is: a fine crosshair and a 2 px dot, to read against the dead zone and the Range ring)
                float px0 = (cx + dx) * s, py0 = (cy + dy) * s, arm = 10 * s, gap = 3 * s;
                var c = pad == null ? Theme.Muted : Theme.Accent;
                using (var pen = new Pen(c, Math.Max(1, 1.2f * s)))
                {
                    g.DrawLine(pen, px0 - arm, py0, px0 - gap, py0); g.DrawLine(pen, px0 + gap, py0, px0 + arm, py0);
                    g.DrawLine(pen, px0, py0 - arm, px0, py0 - gap); g.DrawLine(pen, px0, py0 + gap, px0, py0 + arm);
                }
                using (var fill = new SolidBrush(c)) g.FillEllipse(fill, px0 - 2 * s, py0 - 2 * s, 4 * s, 4 * s);
            }
            // (under the stick: the measurement while calibrating; else how far it is pushed now, dim inside the dead zone
            // and in the accent once it counts as all the way)
            int now = StickCalibration.Percent(sx, sy);
            if (measured) Text(UiLocale.Format("Drift {0}%   Reach {1}%", cal.DriftPercent(k), cal.ReachPercent(k)), px, cy + r + 8, colW, 22, 12, Theme.Text, center: true);
            else if (pad != null) Text(now + "%", px, cy + r + 8, colW, 22, 13, now <= slider.Value ? Theme.Muted : now >= range.Value ? Theme.Accent : Theme.Text, true, center: true);
        }
        string prompt = status != "" ? status
            : cal.Now == StickCalibration.Step.Idle && pad != null ? ""   // (the sliders show what is saved)
            : StickCalibration.Prompt(cal.Now);
        Text(prompt, 0, 450, W, 24, 13, statusBad ? Theme.Bad : cal.Now == StickCalibration.Step.Idle ? Theme.Muted : Theme.Text, cal.Now != StickCalibration.Step.Idle);
        Text("Changes apply the next time the game starts.", 0, 474, W, 22, 12, Theme.Muted);
    }
}

// One of the page's sliders (Dead zone 0-50%, Range 50-100%): dragged, clicked, or Left / Right while it has the
// focus (StickPage.ProcessCmdKey).
internal sealed class StickSlider : Control
{
    readonly string label;
    readonly int min, max;
    int value;
    public float UiScale { get; set; } = 1;
    public event Action? Changed;

    public int Value
    {
        get => value;
        set { int v = Math.Clamp(value, min, max); if (v == this.value) return; this.value = v; Invalidate(); Changed?.Invoke(); }
    }

    public StickSlider(string name, string label, int min, int max)
    {
        Name = name;
        this.label = label;
        this.min = min; this.max = max; value = min;
        TabStop = true;
        AccessibleRole = AccessibleRole.Slider;
        AccessibleName = label;
        SetStyle(ControlStyles.OptimizedDoubleBuffer | ControlStyles.AllPaintingInWmPaint | ControlStyles.UserPaint | ControlStyles.ResizeRedraw | ControlStyles.Selectable, true);
        BackColor = Theme.Bg;
    }

    RectangleF Track { get { float l = 120 * UiScale, v = 56 * UiScale; return new RectangleF(l, Height / 2f - 2 * UiScale, Math.Max(20, Width - l - v), 4 * UiScale); } }
    float At => (value - min) / (float)(max - min);

    void SetFromX(float x) { var t = Track; Value = min + (int)Math.Round((x - t.X) / t.Width * (max - min)); }
    protected override void OnMouseDown(MouseEventArgs e) { base.OnMouseDown(e); if (e.Button != MouseButtons.Left || !Enabled) return; Focus(); SetFromX(e.X); }
    protected override void OnMouseMove(MouseEventArgs e) { base.OnMouseMove(e); if (e.Button == MouseButtons.Left && Enabled) SetFromX(e.X); }
    protected override void OnGotFocus(EventArgs e) { base.OnGotFocus(e); Invalidate(); }
    protected override void OnLostFocus(EventArgs e) { base.OnLostFocus(e); Invalidate(); }
    protected override void OnEnabledChanged(EventArgs e) { base.OnEnabledChanged(e); Invalidate(); }

    protected override void OnPaint(PaintEventArgs e)
    {
        base.OnPaint(e);
        var g = e.Graphics; float s = UiScale;
        g.SmoothingMode = SmoothingMode.AntiAlias;
        var t = Track;
        Color text = Enabled ? Theme.Text : Theme.Muted;
        using (var font = Theme.Body(12 * s, true))
        using (var brush = new SolidBrush(Theme.Muted))
        using (var fmt = new StringFormat { LineAlignment = StringAlignment.Center })
            g.DrawString(UiLocale.Text(label).ToUpperInvariant(), font, brush, new RectangleF(0, 0, t.X - 12 * s, Height), fmt);
        using (var b = new SolidBrush(Color.FromArgb(40, 255, 255, 255))) g.FillRectangle(b, t);
        using (var b = new SolidBrush(Enabled ? Theme.Accent : Theme.Muted)) g.FillRectangle(b, t.X, t.Y, t.Width * At, t.Height);
        float r = 7 * s, kx = t.X + t.Width * At, ky = t.Y + t.Height / 2;
        using (var b = new SolidBrush(text)) g.FillEllipse(b, kx - r, ky - r, 2 * r, 2 * r);
        if (Focused) using (var pen = new Pen(Theme.Accent, 2 * s)) g.DrawEllipse(pen, kx - r - 3 * s, ky - r - 3 * s, 2 * (r + 3 * s), 2 * (r + 3 * s));
        using (var font = Theme.Body(13 * s, true))
        using (var brush = new SolidBrush(text))
        using (var fmt = new StringFormat { Alignment = StringAlignment.Far, LineAlignment = StringAlignment.Center })
            g.DrawString(value + "%", font, brush, new RectangleF(t.Right, 0, Width - t.Right, Height), fmt);
    }
}
