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
        Project = null; IsInstaller = true; _view = "bootstrap"; OpenSmash.Launcher.UiLocale.Select("auto");   // (no settings yet: the system's language)
        SetBootstrapParent(parent); UpdateNativeControls(); InvalidateVisual();
    }
    public void SetBootstrapParent(string parent)
    {
        _bootstrapParent = Path.GetFullPath(parent); _bootstrapError = "";
        _status = "Choose where OpenSmash will live, then download and continue.";
        InvalidateVisual();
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
        InvalidateVisual();
    }

    void PaintBootstrap(Graphics g, int W, int H)
    {
        float s = _s, foot = H - StatusH * s; var (x, w) = SetupColumn(W);
        if (_bootstrapBusy) { PaintDownload(g, W, x, w, foot); return; }
        PaintSetupHead(g, W, "Choose a folder", null, [], 0);
        w = Math.Min(w, 900 * s); x = (W - w) / 2;
        bool failed = _bootstrapError.Length > 0; float y = 168 * s, by = foot - 100 * s;
        var st = PushIn(g, 0);
        if (failed)
        {
            y = PaintSetupStop(g, x, y, w, by - 60 * s - 68 * s - y, _bootstrapError, "") + 32 * s;
            PaintPathRow(g, "", "folder", "Folder", BootstrapTarget, "OpenSmash is kept here", null, "OpenSmash makes its own folder in the one you choose.", x, y, w, 68 * s, "bootstrap:browse");
        }
        else PaintInstallCard(g, x, y, w, "folder", "Install location", [("Folder", BootstrapTarget)], failed ? "" : "OpenSmash and the game you build are kept here. Next, you choose your own game files.");
        PopFade(g, st); st = PushIn(g, 1);
        float bx = x + 4 * s; if (!failed) bx = SetupButton(g, "bootstrap:browse", "Change folder", "folder", bx, by, "OpenSmash makes its own folder in the one you choose.");
        SetupButton(g, "project:choose", "Use existing copy", "check", bx, by, "Choose the folder of an OpenSmash you already have.");
        PopFade(g, st);
        _corner = ("bootstrap:download", failed ? "Retry" : "Download", failed ? "retry" : "get", true);
        if (Sel("bootstrap:download")) _help = OpenSmash.Launcher.UiLocale.Text("Downloads OpenSmash from GitHub into this folder.");
    }

    void PaintDownload(Graphics g, int W, float x, float w, float foot)
    {
        float s = _s, top = 158 * s, by = foot - 84 * s;
        PaintSetupHead(g, W, "Getting OpenSmash", null, [], 0);
        double fraction = _bootstrapTotal > 0 ? Math.Clamp(_bootstrapDone / (double)_bootstrapTotal, 0, 1) : 0;
        double shown = _bootstrapPhase switch { "extract" => .8 + .18 * fraction, "launcher" or "complete" => .99, "verify" => .8, _ => .8 * fraction };
        bool unknown = _bootstrapPhase == "download" && _bootstrapTotal <= 0;
        int at = _bootstrapPhase switch { "download" => 0, "verify" => 1, "extract" => 2, _ => 3 };
        string amount = at == 0 ? _bootstrapTotal > 0 ? $"{_bootstrapDone / 1048576d:N1} / {_bootstrapTotal / 1048576d:N1} MB" : $"{_bootstrapDone / 1048576d:N1} MB" : at == 2 && _bootstrapTotal > 0 ? $"{_bootstrapDone:N0} / {_bootstrapTotal:N0}" : "";
        var steps = new[] { "Download", "Check the download", "Unpack", "Open setup" }.Select((name, i) => new SetupStep(name, i < at ? "done" : i == at ? "run" : "wait", i == at ? amount : "", i == at && _bootstrapTotal > 0 ? (float)fraction : -1)).ToList();
        PaintSetupWork(g, x, top, w, by - 30 * s - top, unknown ? -1 : (float)shown, null, unknown ? $"{_bootstrapDone / 1048576d:N1} MB" : $"{shown * 100:0}%", "", "", (rx, rw, room) =>
        {
            float high = Math.Min(room, 4 * 66 * s); PaintSetupSteps(g, steps, rx, top + Math.Clamp((room - high) * .4f, 0, 60 * s), rw, high, 66);
        });
        var st = PushIn(g, 5); SetupButton(g, "bootstrap:cancel", "Cancel", "cancel", x + 4 * s, by, "Stops the download."); PopFade(g, st);
        _help = OpenSmash.Launcher.UiLocale.Text(_status);
    }
}
