using System.Drawing;
using OpenSmash.Core;

namespace OpenSmash.Visuals;

public sealed partial class ClassicSurface
{
    string _bootstrapParent = "", _bootstrapPhase = "download", _bootstrapError = "";
    long _bootstrapDone, _bootstrapTotal = -1;
    bool _bootstrapBusy;
    public bool IsFirstRun => _view == "bootstrap";
    public string BootstrapParent => _bootstrapParent;
    public string BootstrapTarget => ProjectBootstrap.Destination(_bootstrapParent);

    public void ShowFirstRun(string parent)
    {
        Project = null; IsInstaller = true; _view = "bootstrap";
        SetBootstrapParent(parent); UpdateNativeControls(); InvalidateVisual();
    }
    public void SetBootstrapParent(string parent)
    {
        _bootstrapParent = Path.GetFullPath(parent); _bootstrapError = "";
        _status = "Choose where OpenSmash will live, then download and continue.";
        _statusColor = ArtworkTheme.Muted; InvalidateVisual();
    }
    public void StartBootstrap()
    {
        _bootstrapBusy = true; _bootstrapError = ""; _bootstrapPhase = "download";
        _bootstrapDone = 0; _bootstrapTotal = -1; _status = "Getting the project from GitHub...";
        InvalidateVisual();
    }
    public void BootstrapProgress(BootstrapProgress progress)
    {
        _bootstrapPhase = progress.Phase; _bootstrapDone = progress.Done; _bootstrapTotal = progress.Total;
        _status = progress.Phase switch { "extract" => "Unpacking the project...", "verify" => "Checking the download...", "launcher" => "Putting the launcher in your OpenSmash folder...", "complete" => "Ready. Opening setup...", _ => "Downloading from GitHub..." };
        InvalidateVisual();
    }
    public void FinishBootstrap(string error = "")
    {
        _bootstrapBusy = false; _bootstrapError = error;
        _status = error.Length > 0 ? "Download stopped. You can retry or choose another location." : "Ready to continue.";
        _statusColor = error.Length > 0 ? ArtworkTheme.Bad : ArtworkTheme.Muted;
        InvalidateVisual();
    }

    void PaintBootstrap(Graphics g, int W, int H)
    {
        float s = _s, x = 96 * s, width = W - 2 * x;
        PaintSetupHead(g, W, _bootstrapBusy ? "Getting OpenSmash" : "Choose your folder",
            _bootstrapBusy ? "Your folder is being set up. Setup opens when it is ready."
                : "Pick a location. OpenSmash will create its own folder there and take you to setup.");
        SectionLabel(g, "Install location", x, 152 * s);
        ArtworkTheme.Card(g, x, 176 * s, width, 116 * s, s);
        ArtworkTheme.DrawWrapped(g, BootstrapTarget, FB(18 * s, true), ArtworkTheme.Text, x + 24 * s, 196 * s, width - 210 * s, 56 * s);
        ArtworkTheme.DrawText(g, "Your OpenSmash project and game build will live here.", FB(14 * s), ArtworkTheme.Muted, x + 24 * s, 252 * s, width - 48 * s, 22 * s);
        Pill(g, "bootstrap:browse", "Browse", W - x - 136 * s, 214 * s, 112 * s, 40 * s, !_bootstrapBusy);

        if (_bootstrapBusy)
        {
            double fraction = _bootstrapTotal > 0 ? Math.Clamp(_bootstrapDone / (double)_bootstrapTotal, 0, 1) : 0;
            double shown = _bootstrapPhase switch { "extract" => .8 + .18 * fraction, "launcher" or "complete" => .99, "verify" => .8, _ => .8 * fraction };
            string amount = _bootstrapPhase == "download" && _bootstrapTotal <= 0 ? $"{_bootstrapDone / 1048576d:N1} MB" : $"{shown * 100:0}%";
            ArtworkTheme.DrawText(g, amount, FD(58 * s), ArtworkTheme.Text, x - 4 * s, 352 * s, 400 * s, 72 * s);
            float barY = 430 * s, barH = 10 * s;
            using (var track = ArtworkTheme.RoundRect(x, barY, width, barH, barH * .5f))
            using (var brush = new SolidBrush(ArtworkTheme.Fade(ArtworkTheme.Text, 0.12f))) g.FillPath(brush, track);
            float fill = _bootstrapPhase == "download" && _bootstrapTotal <= 0
                ? (float)(width * .8 * (1 - Math.Exp(-_bootstrapDone / 20e6))) : (float)(width * shown);
            if (fill >= barH)
                using (var bar = ArtworkTheme.RoundRect(x, barY, fill, barH, barH * .5f))
                using (var brush = new SolidBrush(ArtworkTheme.Accent)) g.FillPath(brush, bar);
            string detail = _bootstrapPhase == "extract" ? $"Unpacking {_bootstrapDone:N0} / {_bootstrapTotal:N0} files"
                : _bootstrapPhase == "download" ? _bootstrapTotal > 0 ? $"Downloading {_bootstrapDone / 1048576d:N1} / {_bootstrapTotal / 1048576d:N1} MB" : $"Downloading {_bootstrapDone / 1048576d:N1} MB"
                : _status;
            ArtworkTheme.DrawText(g, detail, FB(14 * s, true), ArtworkTheme.Text, x, 454 * s, width, 28 * s);
            ActionButton(g, "bootstrap:cancel", "Cancel", x, 588 * s, false);
        }
        else
        {
            if (_bootstrapError.Length > 0)
            {
                ArtworkTheme.Card(g, x, 352 * s, width, 126 * s, s);
                ArtworkTheme.Label(g, "What stopped it", FB(17 * s, true), ArtworkTheme.Bad, x + 24 * s, 369 * s, 28 * s);
                ArtworkTheme.DrawWrapped(g, _bootstrapError, FB(14 * s), ArtworkTheme.Text, x + 24 * s, 408 * s, width - 48 * s, 56 * s);
            }
            else ArtworkTheme.DrawWrapped(g, "The next screen installs the tools and builds the game from your own game files. You do not need to download the source or build the launcher yourself.",
                FB(16 * s), ArtworkTheme.Muted, x - 2 * s, 314 * s, Math.Min(width, 880 * s), 80 * s);
            float next = ActionButton(g, "bootstrap:download", _bootstrapError.Length > 0 ? "Retry" : "Download & continue", x, 588 * s, true);
            ArtworkTheme.Button(g, "Use existing copy", next, 588 * s, 210 * s, 44 * s, s, false, _hover == "project:choose", true, 14.5f * s);
            Hit("project:choose", next, 588 * s, 210 * s, 44 * s);
        }
    }
}
