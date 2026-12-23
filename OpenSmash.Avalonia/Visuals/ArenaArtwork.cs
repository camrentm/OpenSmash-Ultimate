// The Play page's Ranked card: SSBU Arena, the ranked 1v1 game of the same account, installed, updated and started from here
// (MainWindow.Arena.cs runs it through OpenSmash.Core.Arena.ArenaHandoff). One line says where it stands; the buttons are the
// state's (ArenaText.Buttons, the same as the Windows launcher's). Windows only: SSBU Arena has no Linux or macOS build.
using System.Drawing;
using System.Globalization;
using OpenSmash.Core;
using OpenSmash.Core.Arena;
using OpenSmash.Launcher;

namespace OpenSmash.Visuals;

/// <summary>what the pages show of SSBU Arena, as MainWindow.Arena.cs fills it in</summary>
public sealed class ArenaView
{
    public ArenaState State = new();
    /// <summary>what the last action did or why it did not start, in place of the state's line (already translated)</summary>
    public string Note = "";
    /// <summary>a play of SSBU Arena runs, from Starting until its process ended</summary>
    public bool PlayBusy;
}

public sealed partial class ClassicSurface
{
    internal bool ArenaSupported = OperatingSystem.IsWindows();
    public ArenaView Arena { get; } = new();

    /// <summary>the Ranked card is on the Play page</summary>
    bool RankedShown => CompetitiveOn && ArenaSupported;

    /// <summary>why SSBU Arena cannot start now ("": it can)</summary>
    internal string ArenaBlocked => GameRunning ? "Close OpenSmash's game to play SSBU Arena." : Busy ? "OpenSmash is busy: wait for it to finish." : "";

    // The state's buttons as this launcher shows them. The main one is "play:arena" whatever it does, so the keyboard keeps
    // its place on the card when the state changes.
    const string RankedMain = "play:arena";
    List<(string Id, string Label, bool Primary, bool On)> RankedButtons()
    {
        var buttons = ArenaText.Buttons(Arena.State, new ArenaButtonInputs
        {
            CanPlay = ArenaBlocked == "", CanInstall = !_updateApplying, CanVerify = !Busy, PlayBusy = Arena.PlayBusy,
            AccountMode = Community.AccountMode, SignedIn = Community.SignedIn, SignInBusy = Community.Busy,
        });
        for (int i = 0; i < buttons.Count; i++)   // (this launcher checks OpenSmash's files on its setup page)
            if (buttons[i].Id == "arena:verify") buttons[i] = buttons[i] with { Label = "Open setup" };
        return buttons;
    }

    /// <summary>the card's entries of PlayChoices: its buttons as last drawn, the main one last as on the other cards</summary>
    string[] RankedChoices => !RankedShown ? [] : _rankedDrawn.Count > 0 ? _rankedDrawn.ToArray() : [RankedMain];
    readonly List<string> _rankedDrawn = [];
    internal bool RankedLineCut;   // (for the tests: the line did not fit the card)

    bool ActivateRanked(string id)
    {
        if (id != RankedMain && !id.StartsWith("arena:")) return false;
        if (!RankedShown) return true;
        var buttons = RankedButtons();
        var pressed = id == RankedMain ? buttons.FirstOrDefault() : buttons.FirstOrDefault(b => b.Id == id);
        if (pressed.Id != null && pressed.On) ActionRequested?.Invoke(pressed.Id);
        return true;
    }

    /// <summary>the line under the card's name, translated</summary>
    string RankedLine()
    {
        var s = Arena.State;
        if (Arena.Note != "") return Arena.Note;
        switch (s.Kind)
        {
            case ArenaStateKind.Checking: return UiLocale.Text("Looking for SSBU Arena on this PC\u2026");
            case ArenaStateKind.NotSupported: return UiLocale.Text("SSBU Arena runs on Windows only.");
            case ArenaStateKind.NotInstalled:
                return s.HintDrive != null && s.HintFreeGb is double free && free < ArenaState.NeedGbNew
                    ? UiLocale.Format("Needs {0} GB free on {1} ({2} GB free)", ArenaState.NeedGbNew, s.HintDrive.TrimEnd('\\'), Math.Floor(free))
                    : UiLocale.Text("Ranked 1v1 in SSBU Arena. It takes about 4 GB and 20 to 40 minutes to install, and you can keep playing meanwhile.");
            case ArenaStateKind.Incomplete:
                return UiLocale.Text(s.Cancelled ? "The install was cancelled. It goes on where it stopped." : "The install of SSBU Arena did not finish. It goes on where it stopped.");
            case ArenaStateKind.UpdateAvailable:
                return UiLocale.Text(s.UpdateRequired ? "This version can no longer play online. Update it to play ranked." : "A new version of SSBU Arena: a few minutes.");
            case ArenaStateKind.Playing:
                return UiLocale.Text("OpenSmash stays hidden and keeps you online. It comes back when the game closes.");
            case ArenaStateKind.Error:
                return s.Offer == ArenaOffer.SignIn ? UiLocale.Text("Sign in to OpenSmash to play SSBU Arena online. Offline works without an account.")
                    : s.ErrorName == "disk_space" && s.NeedGb is double need && s.Drive != null ? UiLocale.Format("Not enough free space: SSBU Arena needs {0} GB free on {1}.", Math.Ceiling(need), s.Drive.TrimEnd('\\'))
                    : s.ErrorName == "opensmash_data_damaged" ? UiLocale.Text("OpenSmash's game data is damaged. Check it in setup, then retry.")   // (the shared sentence is too long here)
                    : UiLocale.Text(ArenaText.Error(s.ErrorName));
            case ArenaStateKind.Ready:
                if (GameRunning) return UiLocale.Text(ArenaBlocked);
                if (Community.Busy) return UiLocale.Text("Finish in the browser.");
                if (s.Play?.Hint == "smart_app_control") return UiLocale.Text("Windows blocked SSBU Arena's game. Turn off Smart App Control in Windows Security.");   // (the shared sentence is too long here)
                if (ArenaText.LastPlay(s) is { Length: > 0 } last) return UiLocale.Text(last);
                if (Arena.PlayBusy) return UiLocale.Text("SSBU Arena's window is open");
                if (Community.AccountMode && !Community.SignedIn) return UiLocale.Text("Sign in to play online. Offline works without an account.");
                return UiLocale.Text("Ranked 1v1 in SSBU Arena");
        }
        return "";
    }

    // In a wide window the buttons are at the right, in the middle of the card, and the text left of them; in a narrow one they
    // are beside the name and the text has the card's width under them.
    void PaintRankedCard(Graphics g, float x, float y, float w, float h, string keyHot)
    {
        float s = _s, pad = 28 * s, gap = 12 * s, left = x + pad, right = x + w - pad;
        var state = Arena.State;
        bool narrow = w < 760 * s;
        var st = PushReveal(g, HdrSupported ? 3 : 2);
        ArtworkTheme.Card(g, x, y, w, h, s, _alpha);

        // the buttons, the main one last; the least important are left out where they, or the text beside them, do not fit
        float bh = (narrow ? 40 : 48) * s, by = narrow ? y + 14 * s : y + (h - bh) / 2, bx = right;
        string name = UiLocale.Text("Ranked").ToUpperInvariant();
        float room = narrow ? w - 2 * pad - ArtworkTheme.TextWidth(g, name, FD(38 * s), 0, false) - 24 * s : (w - 2 * pad) * 0.62f;
        _rankedDrawn.Clear();
        var buttons = RankedButtons();
        float LabelPx(bool primary) => (primary ? 17 : 14.5f) * s;
        float ButtonWidth(int i) => Math.Min(room, Math.Max((narrow ? 110 : 150) * s, ArtworkTheme.TextWidth(g, buttons[i].Label, FB(LabelPx(buttons[i].Primary), true)) + 40 * s));
        float AllWidth() => Enumerable.Range(0, buttons.Count).Sum(i => ButtonWidth(i) + (i > 0 ? gap : 0));
        bool progress = state.Kind is ArenaStateKind.Installing or ArenaStateKind.Starting && state.Progress != null;
        string line = progress ? "" : RankedLine();
        float ty = y + 66 * s, th = y + h - 8 * s - ty;
        bool Fits(float px, float width) => g.MeasureString(line, FB(px), (int)Math.Max(1, width)).Height <= th;
        while (buttons.Count > 1 && (AllWidth() > room || !narrow && !Fits(14 * s, right - AllWidth() - 28 * s - left))) buttons.RemoveAt(buttons.Count - 1);
        for (int i = 0; i < buttons.Count; i++)
        {
            var (id, label, primary, on) = buttons[i];
            float px = LabelPx(primary), bw = ButtonWidth(i);
            if (i == 0) id = RankedMain;
            bx -= bw + (i > 0 ? gap : 0);
            ArtworkTheme.ButtonAnimated(g, label, bx, by, bw, bh, s, primary, Hov(id, on && _hover == id), on, px, _alpha, press: Press(id));
            _rankedDrawn.Insert(0, id);
            if (keyHot == id) FocusRing(g, bx, by, bw, bh);
            if (on) AddHit(id, bx, by, bw, bh);
        }

        float textRight = bx - (buttons.Count > 0 ? 28 * s : 0);
        // the player's own tier and rating once they are on the board
        if (state.Kind is ArenaStateKind.Ready or ArenaStateKind.UpdateAvailable && MyRankedRow() is { } mine)
        {
            string rating = RankedBoard.RatingShown(mine);
            float rw = ArtworkTheme.TextWidth(g, rating, FB(24 * s, true), 0, false);
            string tier = mine.Tier != "" ? mine.Tier : UiLocale.Text("Unranked");
            float all = rw + 16 * s + ArtworkTheme.TextWidth(g, tier, FB(14 * s, true), 0, false) + 24 * s;
            float from = narrow ? left + ArtworkTheme.TextWidth(g, name, FD(38 * s), 0, false) + 24 * s : left + 300 * s;
            if (textRight - all >= from)
            {
                ArtworkTheme.Label(g, rating, FB(24 * s, true), A(ArtworkTheme.Text), 0, by, bh, 0, StringAlignment.Far, textRight);
                PaintTier(g, mine, textRight - rw - 16 * s, by, bh, 14 * s, true);
                textRight -= all + 28 * s;
            }
        }
        if (narrow) textRight = right;

        PaintCardTitle(g, "Ranked", left, y + (narrow ? 17 : 22) * s, (narrow ? bx - 16 * s : textRight) - left);
        float tw = textRight - left;
        RankedLineCut = false;
        if (progress) PaintRankedProgress(g, state.Progress!, state.Kind == ArenaStateKind.Starting, left, ty, tw);
        else if (line != "")
        {   // (at most two lines: smaller when it is longer)
            bool error = state.Kind == ArenaStateKind.Error && Arena.Note == "";
            float px = 15.5f * s;
            while (px > 11.5f * s && !Fits(px, tw)) px -= 0.5f * s;
            RankedLineCut = !Fits(px, tw);
            ArtworkTheme.DrawWrapped(g, line, FB(px), A(error ? ArtworkTheme.Bad : ArtworkTheme.Muted), left - 2 * s, ty, tw + 4 * s, th + 2 * s);
        }
        PopFade(g, st);
    }

    // What a setup or a start is doing, how far it is and, when it is known, how long it still takes; its bar under them.
    void PaintRankedProgress(Graphics g, ArenaProgress p, bool play, float x, float y, float w)
    {
        float s = _s, barY = y + 27 * s, barH = 4 * s;
        string what = UiLocale.Text(ArenaText.Phase(p.Phase, play));
        if (!p.Indeterminate) what += "  " + Math.Floor(p.Percent).ToString("0", CultureInfo.InvariantCulture) + "%";
        string left = p.EtaSeconds is double eta && eta > 0
            ? eta < 90 ? UiLocale.Text("less than 2 min left") : UiLocale.Format("about {0} min left", Math.Round(eta / 60)) : "";
        float lw = left == "" ? 0 : ArtworkTheme.TextWidth(g, left, FB(14 * s), 0, false);
        if (lw > 0) ArtworkTheme.DrawText(g, left, FB(14 * s), A(ArtworkTheme.Muted), x + w - lw - 8 * s, y, lw + 10 * s, 22 * s, StringAlignment.Far, localize: false);
        ArtworkTheme.DrawText(g, what, FB(15.5f * s), A(ArtworkTheme.Text), x - 2 * s, y, w - lw - 16 * s, 22 * s, localize: false);
        using (var track = ArtworkTheme.RoundRect(x, barY, w, barH, barH / 2))
        using (var b = new SolidBrush(A(ArtworkTheme.Fade(ArtworkTheme.Text, 0.14f)))) g.FillPath(b, track);
        float from = 0, to = w * (float)Math.Clamp(p.Percent / 100, 0, 1);
        if (p.Indeterminate)
        {
            float span = w * 0.25f, at = (float)(Now % 1.6 / 1.6) * (w + span);
            from = Math.Max(0, at - span); to = Math.Min(w, at);
        }
        if (to - from < 1) return;
        using (var b = new SolidBrush(A(ArtworkTheme.Accent))) g.FillRectangle(b, x + from, barY, to - from, barH);
    }
}
