// The start screen of the forced update (StartUpdate.cs): the brand where the header has it, the window's buttons, and one
// column with what happens now, a bar and, when there is a choice, its buttons. No page can be reached under it.
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Text.RegularExpressions;
using Avalonia.Input;
using OpenSmash.Launcher;
namespace OpenSmash.Visuals;
public sealed partial class ClassicSurface
{
    // "check", "work", "wait" (the game is open), "done", "nocheck" (GitHub did not answer), "failed"; null: not on screen
    string? _start;
    string _startTitle = "", _startText = "", _startNote = "", _loadLeft = "";
    double _startAt;
    const string KeepOpen = "Keep OpenSmash open. If you close it, the update carries on at the next start.";
    TaskCompletionSource<bool>? _startChoice;

    // what the new version brings, under the update's progress; what does not fit scrolls
    List<(bool Heading, string Text)> _startNew = [];
    string _startNewTitle = "";
    float _startScroll, _startMaxScroll;
    double _startNewAt;

    public void SetStartNotes(string version, List<(bool Heading, string Text)> lines)
    {
        _startNew = lines; _startScroll = 0; _startNewAt = Now;
        _startNewTitle = version.Length > 0 ? UiLocale.Format("What's new in {0}", version) : UiLocale.Text("What's new");
    }
    void ScrollStartNotes(float by) { _startScroll = Math.Clamp(_startScroll + by, 0, _startMaxScroll); InvalidateVisual(); }

    public bool StartScreenOn => _start != null;
    public string StartScreenState => _start ?? "";
    public string UpdateMessage => _updateMessage;
    public string UpdateLocal => _updateLocal;

    public void ShowStartScreen(string state, string title, string text, string note = "")
    {
        if (_start == null) _startAt = Now;
        _start = state; _startTitle = title; _startText = text; _startNote = note; _startChoice = null;
        UpdateNativeControls(); InvalidateVisual();
    }
    public void EndStartScreen()
    {
        if (_start == null) return;
        _start = null; _startChoice = null; _startNew = []; _viewAt = Now;   // (the page comes in as after a navigation)
        UpdateNativeControls(); InvalidateVisual();
    }
    /// <summary>the player's choice on this screen: true = Try again, false = Continue</summary>
    public Task<bool> StartChoice() => (_startChoice ??= new(TaskCreationOptions.RunContinuationsAsynchronously)).Task;
    public void StartChoose(bool again) => _startChoice?.TrySetResult(again);

    /// <summary>a line of the game's rebuild with a percent: the bar, the words and the time left</summary>
    public void GameBuildProgress(int percent, string left, bool recompiles, string recompileNote)
    {
        if (!OperationRunning) return;
        _operationLabel = _loadLabel = recompiles ? "Recompiling the game" : "Building the game";
        _loadProgress = Math.Max(_loadProgress, percent / 100f);
        var time = Regex.Match(left, @"about (?:(\d+) h )?(\d+) min left");
        _loadLeft = !time.Success ? "" : time.Groups[1].Success ? UiLocale.Format("about {0} h {1} min left", time.Groups[1].Value, time.Groups[2].Value)
            : UiLocale.Format("about {0} min left", time.Groups[2].Value);
        // (one length of time on screen: the build's own, once it has one)
        if (_start == "work" && _loadLeft.Length > 0) _startNote = KeepOpen;
        else if (_start == "work" && recompiles && _startNote.Length == 0) _startNote = recompileNote;
        InvalidateVisual();
    }

    /// <summary>a question with an answer to wait for (no: "" = one button)</summary>
    public Task<bool> Ask(string title, string message, string yes, string no)
    {
        var answer = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
        _modal = new Prompt { Title = title, Body = message, Yes = yes, No = no, OnYes = () => answer.TrySetResult(true), OnNo = () => answer.TrySetResult(false) };
        UpdateNativeControls(); InvalidateVisual();
        return answer.Task;
    }

    bool ActivateStartScreen(string id)
    {
        if (!StartScreenOn) return false;
        if (id == "start:retry") StartChoose(true);
        else if (id == "start:continue") StartChoose(false);
        else if (id == "start:logs") ActionRequested?.Invoke("act:logs");
        else if (id is "close" or "min" or "max") ActionRequested?.Invoke(id);
        InvalidateVisual();
        return true;
    }

    void StartScreenKey(Key key)
    {
        if (key is Key.Down or Key.Up) ScrollStartNotes((key == Key.Down ? 48 : -48) * _s);
        if (_start is not ("failed" or "nocheck")) return;
        if (key == Key.Enter) StartChoose(_start == "failed");
        else if (key == Key.Escape) StartChoose(false);
    }

    void PaintStartScreen(Graphics g, int W, int H)
    {
        float s = _s;
        PaintWindowButtons(g, W);
        float mark = 32 * s, head = HeaderH * s, bx = 40 * s, wx = bx + mark + 10 * s;
        if (_logo != null) g.DrawImage(_logo, new RectangleF((int)bx, (int)((head - mark) / 2), (int)mark, (int)mark), 1);
        var brand = Fnt(5, 22 * s);
        ArtworkTheme.Label(g, "OPENSMASH", brand, A(ArtworkTheme.Text), wx, 0, head);
        ArtworkTheme.Label(g, "-ULTIMATE", brand, A(ArtworkTheme.Dim), wx + ArtworkTheme.TextWidth(g, "OPENSMASH", brand), 0, head);

        var st = PushFade(g, Up((float)(Now - _startAt), 0, 0.35f), 0);
        float w = Math.Min(640 * s, W - 2 * bx), x = (W - w) / 2, y;
        bool notes = _startNew.Count > 0 && _start is ("work" or "done");
        y = notes ? Math.Max(head + 40 * s, H * 0.17f) : H * 0.36f;
        bool work = _start == "work", choice = _start is "failed" or "nocheck", bar = !choice && _start != "wait";
        float progress = _start == "done" ? 1 : work ? _loadProgress : -1;

        var tf = FB(28 * s, true);
        string percent = work && progress >= 0 ? (int)(progress * 100) + "%" : "";
        float pw = percent.Length > 0 ? ArtworkTheme.TextWidth(g, percent, tf) + 20 * s : 0;
        ArtworkTheme.Label(g, ArtworkTheme.FitText(g, _startTitle, tf, 0, w - pw), tf, A(ArtworkTheme.Text), x, y, 36 * s);
        if (percent.Length > 0) ArtworkTheme.Label(g, percent, tf, A(ArtworkTheme.Muted), x, y, 36 * s, 0, StringAlignment.Far, w);
        y += 54 * s;

        if (bar)
        {
            float bh = 6 * s, from = 0, to = progress;
            if (progress < 0) { float t = (float)(Now % 1.3 / 1.3) * 1.28f; from = Math.Max(0, t - 0.28f); to = Math.Min(1, t); }   // (how long is not known)
            using (var p = ArtworkTheme.RoundRect(x, y, w, bh, bh / 2))
            using (var b = new SolidBrush(A(ArtworkTheme.Fade(ArtworkTheme.Text, 0.14f)))) g.FillPath(b, p);
            float fill = (to - from) * w;
            if (fill > 0)
                using (var p = ArtworkTheme.RoundRect(Math.Min(x + from * w, x + w - bh), y, Math.Max(bh, fill), bh, bh / 2))
                using (var b = new SolidBrush(A(ArtworkTheme.Accent))) g.FillPath(b, p);
            y += bh + 18 * s;
        }

        // while it works: the step on the left, the time left under the percent
        float lw = 0;
        if (work && _loadLeft.Length > 0)
        {
            lw = ArtworkTheme.TextWidth(g, _loadLeft, FB(16 * s)) + 20 * s;
            ArtworkTheme.Label(g, _loadLeft, FB(16 * s), A(ArtworkTheme.Muted), x, y - s, 22 * s, 0, StringAlignment.Far, w);
        }
        string text = work ? StartStep(_loadLabel) : _startText;
        y = StartText(g, text, FB(16 * s), bar && !work ? ArtworkTheme.Muted : ArtworkTheme.Text, x, y, w - lw);
        if (_startNote.Length > 0) y = StartText(g, _startNote, FB(14 * s), ArtworkTheme.Muted, x, y + 10 * s, w);

        if (choice)
        {
            float bh = 44 * s, right = x + w;
            y += 28 * s;
            void Button(string id, string label, bool primary)
            {
                float bw = Math.Max(120 * s, ArtworkTheme.TextWidth(g, label, FB(14 * s, true)) + 40 * s);
                right -= bw;
                ArtworkTheme.ButtonAnimated(g, label, right, y, bw, bh, s, primary, Hov(id, _hover == id), true, 14 * s, _alpha, press: Press(id));
                AddHit(id, right, y, bw, bh);
                right -= 12 * s;
            }
            if (_start == "failed") { Button("start:retry", "Try again", true); Button("start:continue", "Continue", false); Button("start:logs", "Open logs", false); }
            else Button("start:continue", "Continue", true);
        }
        PopFade(g, st);
        if (notes) PaintStartNotes(g, x, y + 32 * s, w, H - 40 * s);
    }

    // (the release's own words, drawn as they are, never looked up for a translation)
    void PaintStartNotes(Graphics g, float x, float y, float w, float bottom)
    {
        float s = _s, dot = 5 * s, indent = 18 * s;
        var st = PushFade(g, Up((float)(Now - _startNewAt), 0.15f, 0.5f), 0);
        using (var pen = new Pen(A(ArtworkTheme.Fade(ArtworkTheme.Text, 0.16f)), Math.Max(1, s))) g.DrawLine(pen, x, y, x + w, y);
        y += 24 * s;
        ArtworkTheme.Label(g, ArtworkTheme.FitText(g, _startNewTitle, FB(18 * s, true), 0, w), FB(18 * s, true), A(ArtworkTheme.Text), x, y, 24 * s);
        y += 38 * s;
        var body = FB(15 * s); var head = FB(15 * s, true);
        float tw = w - indent - 16 * s, all = 0;
        var heights = new float[_startNew.Count];
        for (int i = 0; i < heights.Length; i++)
        {
            var (heading, text) = _startNew[i];
            heights[i] = g.MeasureString(text, heading ? head : body, (int)(heading ? w - 16 * s : tw)).Height + (heading ? 6 : 8) * s + (heading && i > 0 ? 10 * s : 0);
            all += heights[i];
        }
        float room = bottom - y;
        _startMaxScroll = Math.Max(0, all - room); _startScroll = Math.Clamp(_startScroll, 0, _startMaxScroll);
        if (room < 40 * s) { PopFade(g, st); return; }
        using var format = new StringFormat();
        var saved = g.Save();
        using (var clip = ArtworkTheme.RoundRect(x - 4 * s, y, w + 8 * s, room, 1)) g.SetClip(clip, CombineMode.Intersect);
        float ty = y - _startScroll, line = g.MeasureString("Ag", body, 1000).Height;
        // (where more follows, above or below, the line at that edge fades out rather than being cut)
        float Edge(float inside, float more) => 1 - (1 - Math.Clamp((inside - 0.4f * line) / (1.6f * line), 0, 1)) * Math.Min(1, more / (24 * s));
        for (int i = 0; i < heights.Length; ty += heights[i++])
        {
            if (ty + heights[i] < y || ty > bottom) continue;
            var (heading, text) = _startNew[i];
            float seen = Edge(bottom - ty, _startMaxScroll - _startScroll) * Edge(ty + heights[i] - y, _startScroll);
            using var ink = new SolidBrush(A(ArtworkTheme.Fade(heading ? ArtworkTheme.Text : ArtworkTheme.Muted, seen)));
            if (heading) { g.DrawString(text, head, ink, new RectangleF(x - 2 * s, ty + (i > 0 ? 10 * s : 0), w - 16 * s, heights[i]), format); continue; }
            using (var mark = new SolidBrush(A(ArtworkTheme.Fade(ArtworkTheme.Dim, seen)))) g.FillEllipse(mark, x, ty + (line - dot) / 2, dot, dot);
            g.DrawString(text, body, ink, new RectangleF(x + indent - 2 * s, ty, tw, heights[i]), format);
        }
        g.Restore(saved);
        if (_startMaxScroll > 0)
        {
            float bar = Math.Max(28 * s, room * room / all), by = y + (room - bar) * (_startScroll / _startMaxScroll);
            using var p = ArtworkTheme.RoundRect(x + w - 4 * s, by, 4 * s, bar, 2 * s);
            using var b = new SolidBrush(A(ArtworkTheme.Fade(ArtworkTheme.Text, 0.3f)));
            g.FillPath(b, p);
        }
        PopFade(g, st);
    }

    /// <summary>the update's step in the player's words, from the operation's label (Updates.cs, UpdateRebuilds.cs)</summary>
    static string StartStep(string label) => label switch
    {
        "Updating OpenSmash" => "Step 1 of 3: downloading the new version",
        "Updating Python packages" => "Step 2 of 3: updating the build tools",
        "Rebuilding the game" or "Recompiling the game" or "Building the game" => "Step 3 of 3: rebuilding the game",
        _ => label,
    };

    // Text as tall as it needs, where the next thing goes.
    float StartText(Graphics g, string text, Font font, Color color, float x, float y, float w)
    {
        if (text.Length == 0) return y;
        text = UiLocale.Text(text);
        float h = g.MeasureString(text, font, (int)w).Height + 4 * _s;
        ArtworkTheme.DrawWrapped(g, text, font, A(color), x - 2 * _s, y, w + 4 * _s, h);
        return y + h;
    }
}
