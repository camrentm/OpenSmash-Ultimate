// Setup's pages as menus: one thing is chosen at a time, by the pointer, the keys or a controller, and the pages slide in and out as
// those of Settings do. What the pages show is in InstallerArtwork.cs (files and options), SetupProgressArtwork.cs (the build) and
// BootstrapArtwork.cs (the first download).
using System.Drawing;
using Avalonia.Controls;
using Avalonia.Input;
namespace OpenSmash.Visuals;
public sealed partial class ClassicSurface
{
    string _setupSel = "", _setupShown = "", _setupWas = "";
    int _setupTab;             // (files, options)
    bool _logTab;            // (the build page's second tab)
    double _setupEndAt = -9;   // (when the work ended, well or not)
    readonly Dictionary<string, (string State, double At)> _stepSeen = [];   // (each step's state, and since when)
    // Seconds between two frames while something is downloaded or built (Pace.cs). A build takes up to hours and needs the processor
    // itself: once the page has been left alone it is drawn once a second, which is as often as the time on it changes.
    double SetupPace(double since, bool front) => since < Full ? front ? 0 : 1 / 30.0 : !front || _running && since > Living ? 1 : 1 / 30.0;
    /// <summary>a download or a build says how far it is: seen with the next frame, but it does not set a resting page moving again</summary>
    void SetupTold() { if (FrozenTime != null || !_resting) base.InvalidateVisual(); }

    // The window's name, which the taskbar shows, says how far the work is.
    bool _titled;
    void SetupTitle()
    {
        bool working = IsInstaller && (_running || _bootstrapBusy); if (!working && !_titled || TopLevel.GetTopLevel(this) is not Window window) return;
        string title = !working ? "OpenSmash" : $"{(int)Math.Round((_running ? Progress : DownloadShare) * 100)}% - OpenSmash"; _titled = working;
        if (window.Title != title) window.Title = title;
    }

    // (another tab of the same page: only the rows change, and what stands round them stays where it is)
    bool _setupTabbed; bool SetupTabbed => IsInstaller && _setupTabbed;
    GraphicsState PushRound(Graphics g, int i) { if (!SetupTabbed) return PushIn(g, i); _alpha = 1; return g.Save(); }

    /// <summary>the game files are being read (MainWindow.CheckFiles)</summary>
    public bool CheckingFiles { get => _checkingFiles; set { _checkingFiles = value; InvalidateVisual(); } }
    bool _checkingFiles;

    string SetupPage => _view == "setup" ? "setup" + _setupTab : _view == "build" ? _logTab ? "log" : "build" : _bootstrapBusy ? "download" : "bootstrap";
    static int SetupPlace(string page) => Array.IndexOf(["bootstrap", "download", "setup0", "setup1", "build", "log"], page);

    // Another page of setup: it slides in, and its first thing to do is chosen. (Before a frame, so that the last one can still be kept.)
    void SetupMoved()
    {
        if (!IsInstaller) { (_setupShown, _setupTab) = ("", 0); return; }
        if (_view != "setup") _setupTab = 0;
        if (_view != "build") _logTab = false;
        string page = SetupPage;
        if (page == _setupShown) return;
        bool first = _setupShown == "", back = !first && SetupPlace(page) < SetupPlace(_setupShown);
        if (Lively && !first) MoveSettings(back ? -1 : 1); else (_settingsPageAt, _settingsWay) = (Lively ? Now : -10, 1);
        _setupTabbed = (_setupShown, page) is ("setup0", "setup1") or ("setup1", "setup0") or ("build", "log") or ("log", "build");
        (_setupWas, _setupShown) = (_setupShown, page); (_logScroll, _optId) = (0, "");
        _setupSel = SetupFirst(page); _hover = "";
    }
    string SetupFirst(string page) => page switch
    {
        "setup0" => _setupWas == "setup1" || _gameOk != true ? "pick:game" : _keysOk != true ? "pick:keys" : _fwOk == false ? "pick:firmware" : Username == "" ? "setup:name" : "act:install",
        "setup1" => "opt:shortcuts",
        "build" => _running ? "act:stop" : _succeeded ? SetupDone : "act:resume",
        "log" => "log",
        "download" => "bootstrap:cancel",
        _ => "bootstrap:download",
    };
    string SetupDone => _jobKind == "install" && !_jobDry ? "act:continue" : "act:back";

    // What can be chosen: everything that can be clicked but the tabs, the way back and the window's buttons.
    static bool SetupItem(string id) => id.StartsWith("pick:") || id.StartsWith("clear:") || id.StartsWith("opt:") || id.StartsWith("act:") || id.StartsWith("bootstrap:") || id is "setup:name" or "setup:terms" or "project:choose" or "log";
    static string SetupOwner(string id) => id.StartsWith("jobs:") ? "opt:jobs" : id;
    bool Sel(string id) => _setupSel == id && _modal == null;
    /// <summary>the thing under the pointer is the chosen one, and stays it when the pointer moves off</summary>
    void SetupPoint() { if (!_keys && _hover != "" && SetupItem(SetupOwner(_hover)) && !HasPrompt) _setupSel = SetupOwner(_hover); }
    /// <summary>a choice that is gone (a button that is no longer there) goes to the page's first one</summary>
    void SetupKeep()
    {
        if (HasPrompt || _hits.Any(h => h.Id == _setupSel)) return;
        string to = SetupFirst(SetupPage); if (!_hits.Any(h => h.Id == to)) to = _hits.FirstOrDefault(h => SetupItem(h.Id)).Id ?? "";
        if (to != _setupSel) { _setupSel = to; Avalonia.Threading.Dispatcher.UIThread.Post(InvalidateVisual); }
    }

    string SetupBack => _view == "setup" ? Installed ? "act:home" : "" : _view == "build" ? _running ? "act:stop" : _jobKind == "bootstrap" ? "" : "act:back" : _bootstrapBusy ? "bootstrap:cancel" : "";
    void SetupTab(int way)
    {
        if (_view == "setup") { int to = _setupTab + way; if (to is < 0 or > 1) Bump(way < 0 ? Key.Left : Key.Right); else SwitchTo(() => _setupTab = to); }
        else if (_view == "build") { if (_logTab == way > 0) Bump(way < 0 ? Key.Left : Key.Right); else SwitchTo(() => _logTab = way > 0); }
        void SwitchTo(Action to) { to(); if (_keys) Sound(MenuSound.Page); }   // (a click has had its sound: MenuSounds.cs)
        UpdateNativeControls();
    }

    bool HandleSetupKey(Key key)
    {
        if (key is not (Key.Up or Key.Down or Key.Left or Key.Right or Key.Enter or Key.Space or Key.Escape or Key.PageUp or Key.PageDown)) return false;
        _keys = true; _hover = "";
        if (_editRow != null && _setupSel == _editRow)
        {   // (the compiler jobs, held: SettingsEdit.cs)
            if (key is Key.Left or Key.Right) StepJobs(key == Key.Left ? -1 : 1);
            else if (key is Key.Enter or Key.Space or Key.Escape) { if (key == Key.Escape) _jobs = int.Parse(_editValue); EndEdit(key != Key.Escape); }
            else if (key is Key.Up or Key.Down) Bump(key);
            return true;
        }
        _editRow = null;
        if (key == Key.Escape)
        {
            if (SetupBack != "") Activate(SetupBack);
            else if (IsFirstRun && !_padKey) ActionRequested?.Invoke("close");
            else Bump(Key.Left);
            return true;
        }
        if (key is Key.PageUp or Key.PageDown) { SetupTab(key == Key.PageUp ? -1 : 1); return true; }
        if (key is Key.Enter or Key.Space)
        {
            if (_setupSel == "opt:jobs") StartEdit(_setupSel, _jobs.ToString()); else if (_setupSel is not ("" or "log")) Activate(_setupSel);
            return true;
        }
        if (_setupSel == "log" && (key == Key.Up || key == Key.Down && _logScroll > 0)) { _logScroll = Math.Max(0, _logScroll + (key == Key.Up ? 3 : -3)); return true; }
        var items = _hits.Where(h => SetupItem(h.Id)).ToList(); int at = items.FindIndex(i => i.Id == _setupSel);
        if (at < 0) { _setupSel = SetupFirst(SetupPage); return true; }
        if (NextItem(items, at, key) is { } to) _setupSel = to; else Bump(key);
        return true;
    }
    void StepJobs(int way)
    {
        int to = _jobs + way;
        if (to is < 1 or > 64) { Bump(way < 0 ? Key.Left : Key.Right); return; }
        _jobs = to; Sound(MenuSound.Step);
    }
    bool SetupOption(string id) => id switch { "opt:shortcuts" => _optShortcuts, "opt:firewall" => _optFirewall, "opt:shaders" => _optShaders, "opt:updates" => _optUpdates, "opt:save_disk" => SaveDiskOn, _ => _optLicense };

    // Something the build needs is not there: that row is chosen, says so in red and in the help line, and nudges.
    string _setupNeed = ""; string _setupNeedText = "";
    bool SetupNeeds(bool build)
    {
        CheckFolders();
        (_setupNeed, _setupNeedText) = _gameOk != true ? ("pick:game", "Choose your game files first.") : _keysOk != true ? ("pick:keys", "Choose the folder with prod.keys first.") : _fwOk == false ? ("pick:firmware", "This folder is gone. Choose another or clear it.")
            : build && Username == "" ? ("setup:name", "Type your name first.") : build && Project?.Platform == OpenSmash.Core.DesktopPlatform.Windows && !_optLicense ? ("opt:license", "Building needs Microsoft's license terms accepted.") : ("", "");
        if (_setupNeed == "") return false;
        _view = "setup"; _setupTab = 0; UpdateNativeControls(); (_setupSel, _hover) = (_setupNeed, ""); Refuse(Key.Right); return true;
    }
    bool SetupMissing(string id) => _setupNeed == id && id switch { "pick:game" => _gameOk != true, "pick:keys" => _keysOk != true, "pick:firmware" => _fwOk == false, "setup:name" => Username == "", _ => !_optLicense };

    // Setup's own clicks.
    bool ActivateSetup(string id)
    {
        if (!IsInstaller) return false;
        if (id.StartsWith("setup:tab:")) { SetupTab(id[^1] - '0' - (_view == "setup" ? _setupTab : _logTab ? 1 : 0)); return true; }
        if (id == "nav:back") { if (SetupBack != "") Activate(SetupBack); return true; }
        if (id == "act:stop" && _stopping || id == "bootstrap:cancel" && _bootstrapCancelling) return true;   // (asked for already)
        if (id == "opt:save_disk") { ToggleSaveDisk(); return true; }
        if (id == "bootstrap:download" && _bootstrapPlace == FolderState.Taken) { _setupSel = "bootstrap:browse"; Refuse(Key.Down); return true; }
        if (id is "act:install" or "act:check" && _view == "setup" && SetupNeeds(id == "act:install")) return true;
        if (id == "setup:terms") { OpenOrSay("https://go.microsoft.com/fwlink/?LinkId=2327714"); return true; }
        if (id == "setup:guide") { OpenOrSay("https://github.com/OpenSmash-Ultimate/OpenSmash-Ultimate/blob/main/docs/" + (Project?.Platform switch { OpenSmash.Core.DesktopPlatform.MacOS => "MACOS.md", OpenSmash.Core.DesktopPlatform.Linux => "LINUX.md", _ => "INSTALL.md" })); return true; }
        if (id != "setup:name") return false;
        if (_used == UsedLast.Pad) OpenBoard("Your name", Username, _username.MaxLength, false, text => _username.Text = text.Trim());
        else { _username.Focus(); _username.SelectAll(); }
        return true;
    }
    void InitializeSetup()
    {
        _username.GotFocus += (_, _) => { _setupSel = "setup:name"; InvalidateVisual(); };
        _username.KeyDown += (_, e) =>
        {   // (Enter and the arrows leave the box, on to the next thing)
            if (e.Key is not (Key.Enter or Key.Escape or Key.Up or Key.Down)) return;
            Focus(); e.Handled = true; if (e.Key != Key.Escape) HandleSetupKey(e.Key == Key.Up ? Key.Up : Key.Down); InvalidateVisual();
        };
    }
}
