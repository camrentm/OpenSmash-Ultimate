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
    // The room on the drive of a folder in GB, looked up beside the window (a sleeping drive takes seconds) and again every few seconds.
    (string At, double When, double? Free) _space = ("", -100, null);
    internal Func<string, double?>? SpaceForTest;
    double? FreeSpace(string at)
    {
        if (SpaceForTest != null) return SpaceForTest(at);
        if (_space.At != at || Math.Abs(Now - _space.When) > 5)
        {
            _space = (at, Now, _space.At == at ? _space.Free : null);
            Task.Run(() =>
            {
                double? free = null;
                try
                {
                    string? there = Path.GetFullPath(at); while (there != null && !Directory.Exists(there)) there = Path.GetDirectoryName(there);
                    if (there != null) free = new DriveInfo(OperatingSystem.IsWindows() ? Path.GetPathRoot(there)! : there).AvailableFreeSpace / 1073741824.0;
                }
                catch (Exception e) when (e is IOException or UnauthorizedAccessException or ArgumentException) { }   // (a network folder: not known)
                Avalonia.Threading.Dispatcher.UIThread.Post(() => { if (_space.At == at && _space.Free != free) { _space = (at, _space.When, free); InvalidateVisual(); } });
            });
        }
        return _space.Free;
    }
    /// <summary>about what a build takes, in GB (docs/INSTALL.md, LINUX.md, MACOS.md)</summary>
    static int BuildSpace(OpenSmash.Core.Project? project) => (project?.Platform ?? OpenSmash.Core.Project.CurrentPlatform) switch { OpenSmash.Core.DesktopPlatform.Windows => 60, OpenSmash.Core.DesktopPlatform.MacOS => 40, _ => 30 };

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
        float s = _s; var (down, foot) = SetupSpan(H); var (x, w) = SetupColumn(W);
        if (_bootstrapBusy) { PaintDownload(g, W, x, w, down, foot); return; }
        PaintSetupHead(g, W, "Choose a folder", null, [], 0);
        w = Math.Min(w, 900 * s); x = (W - w) / 2;
        bool failed = _bootstrapError.Length > 0; float y = 168 * s + down, by = foot - 100 * s;
        var st = PushIn(g, 0);
        if (failed)
        {
            y = PaintSetupStop(g, x, y, w, by - 60 * s - 68 * s - y, _bootstrapError, "") + 32 * s;
            PaintPathRow(g, "", "folder", "Folder", BootstrapTarget, "OpenSmash is kept here", null, "OpenSmash makes its own folder in the one you choose.", x, y, w, 68 * s, "bootstrap:browse");
        }
        else
        {
            double? free = FreeSpace(_bootstrapParent); bool tight = free < BuildSpace(null);
            float end = PaintInstallCard(g, x, y, w, "folder", "Install location", free is { } gb ? [("Folder", BootstrapTarget), ("Free space", OpenSmash.Launcher.UiLocale.Format("{0} GB", $"{Math.Floor(gb):N0}"))] : [("Folder", BootstrapTarget)],
                tight ? OpenSmash.Launcher.UiLocale.Format("The game needs about {0} GB while it is built. Choose a folder on a drive with more room.", BuildSpace(null)) : "OpenSmash and the game you build are kept here. Next, you choose your own game files.", bad: tight ? "Free space" : "");
            PopFade(g, st); st = PushIn(g, 1); PaintNeeds(g, x, end, w, by - end);
        }
        PopFade(g, st); st = PushIn(g, 2);
        float bx = x + 4 * s; if (!failed) bx = SetupButton(g, "bootstrap:browse", "Change folder", "folder", bx, by, "OpenSmash makes its own folder in the one you choose.");
        SetupButton(g, "project:choose", "Use existing copy", "check", bx, by, "Choose the folder of an OpenSmash you already have.");
        PopFade(g, st);
        _corner = ("bootstrap:download", failed ? "Retry" : "Download", failed ? "retry" : "get", true);
        if (Sel("bootstrap:download")) _help = OpenSmash.Launcher.UiLocale.Text("Downloads OpenSmash from GitHub into this folder.");
    }

    static readonly (string Mark, string Name, string Text)[] HaveReady =
    [
        ("opt:card", "Game files", "Your own dump, 13.0.5"), ("opt:key", "Keys", "prod.keys from your console"), ("opt:watch", "Time", "30 minutes to a few hours"),
    ];

    // What the next steps ask for, said before anything is downloaded. Flat on the page: nothing here is pressed.
    void PaintNeeds(Graphics g, float x, float top, float w, float room)
    {
        float s = _s, disc = 48 * s, off = disc + 14 * s, name = 21 * s, text = 16.5f * s; if (room < disc + 40 * s) return;
        float Wide((string Mark, string Name, string Text) n) => Math.Max(NameWidth(n.Name, name), ArtworkTheme.TextWidth(g, n.Text, FB(text)) + 2 * s);
        float words = HaveReady.Sum(Wide), fit = Math.Min(1, (w - 8 * s - 3 * off - 2 * 26 * s) / words);
        if (fit < 1) { name *= fit; text *= fit; words = HaveReady.Sum(Wide); }
        float gap = Math.Min(70 * s, (w - 8 * s - 3 * off - words) / 2), y = top + (room - disc) / 2 + 4 * s, at = x + 4 * s;
        foreach (var n in HaveReady)
        {
            using (var b = new SolidBrush(A(OptSlate))) g.FillEllipse(b, at, y, disc, disc);
            DrawMarkIn(g, n.Mark, at + disc / 2 - 13 * s, y + disc / 2 - 13 * s, 26 * s, A(Color.White));
            PaintName(g, n.Name, at + off + NameWidth(n.Name, name) / 2, y + 12 * s, name, BareInk, 0, Color.Transparent);
            ArtworkTheme.Label(g, n.Text, FB(text), A(ArtworkTheme.Muted), at + off - 1 * s, y + 25 * s, 24 * s);
            at += off + Wide(n) + gap;
        }
    }

    void PaintDownload(Graphics g, int W, float x, float w, float down, float foot)
    {
        float s = _s, top = 158 * s + down, by = foot - 84 * s;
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
