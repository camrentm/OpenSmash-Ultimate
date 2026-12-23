// The forced update, as OpenSmash.exe does it since 0.6.0 (OpenSmash.Launcher/LauncherForm.ForcedUpdate.cs): at every start of
// a release copy a screen covers the launcher while the latest release is read, and a newer one is installed (ApplyUpdate, the
// same as Settings > Update) before any page or Play can be used. Visuals/StartScreenArtwork.cs draws it.
//   - GitHub does not answer: said for 4 s (or until Continue), then the launcher as it is.
//   - the game is open: "Close the game to update", looked at again every 3 s for a minute, then left to Settings > Update.
//   - the update fails: why, the report's code, Try again / Continue. The next start tries again.
//   - the update brought a new launcher: it is started (--updated) and does the rest.
// Not for a git checkout, the main channel, OPENSMASH_UPDATE=off, a game not built yet, --play, or OPENSMASH_FORCED_UPDATE=0:
// the update is then in Settings > Update only.
using System.Diagnostics;
using System.Text.RegularExpressions;
using Avalonia.Platform.Storage;
using Avalonia.Threading;
using OpenSmash.Core;
using OpenSmash.Launcher;

namespace OpenSmash;

public sealed partial class MainWindow
{
    bool _startsGame, _afterSwap;          // (--play; --updated: this launcher was started by the one it replaced)
    bool _leaveUpdate, _restarting;        // (closed while an update runs; a new launcher was started)
    CancellationTokenSource? _updateStop;
    string _updateFailure = "", _updateReport = "";
    bool _askingFolder;
    internal Func<ProcessStartInfo, bool> StartProgram = info => { using var started = Process.Start(info); return started != null; };
    internal const string NoCheckText = "GitHub did not answer. You may be offline.",
        NoCheckNote = "You can play the version you have. OpenSmash checks again at the next start.",
        WaitText = "The update starts by itself once the game is closed.",
        FailedNote = "Continue opens the version you had. OpenSmash tries again at the next start.";
    internal const string CloseQuestion = "OpenSmash is being updated. If you close it now, the update carries on at the next start.",
        KeysQuestion = "The update needs the folder with your prod.keys. It is no longer where it was.";
    internal double StartScreenPace = 1;   // (the tests': shorter waits)

    internal static bool ForcedUpdateHere(Project p, string? variable) =>
        UpdateText.ForcedUpdateSwitch(variable) && !Updater.Off && p.IsBuilt
        && !Directory.Exists(p.PathIn(".git")) && !File.Exists(p.PathIn(".git")) && !FollowsMain(p)
        && File.Exists(p.Platform == DesktopPlatform.Windows ? p.Installer : p.PathIn("tools", p.Platform == DesktopPlatform.MacOS ? "mac" : "linux", "install.sh"));

    /// <summary>the start screen, when this copy has one; true when it checked for updates</summary>
    internal async Task<bool> StartUpdate()
    {
        var p = RequireProject();
        if (_startsGame || _restarting || Surface.StartScreenOn || !ForcedUpdateHere(p, Environment.GetEnvironmentVariable("OPENSMASH_FORCED_UPDATE"))) return false;
        Updater.Log(p.Root, "start screen: launcher " + Updater.Current);
        try { await StartUpdateSteps(p); }
        catch (Exception error)   // (the launcher must open whatever happens here)
        {
            Updater.Log(p.Root, "start screen: " + error);
            if (!_closed) Surface.Alert("Update did not finish", error.Message);
        }
        finally { if (!_restarting) Surface.EndStartScreen(); }
        return true;
    }

    async Task StartUpdateSteps(Project p)
    {
        while (true)
        {
            Surface.ShowStartScreen("check", "Checking for updates", Updater.Current.ToString() == "0.0.0" ? "" : "OpenSmash " + Updater.Current);
            await CheckUpdates();
            if (_closed) return;
            if (_updateStatus == "error")
            {
                Updater.Log(p.Root, "start screen: no check (" + Surface.UpdateMessage + "): the launcher opens as it is");
                Surface.ShowStartScreen("nocheck", "Could not check for updates", NoCheckText, NoCheckNote);   // (why: Settings > Update and the log)
                await StartLinger(4000);
                return;
            }
            // (a rebuild cut short: the sources are the release's already, the game is not)
            bool available = _releaseCommit != null && (_updateStatus == "available" || _updateStatus == "uptodate" && File.Exists(UpdateState.GameMarker(p)));
            if (!available)
            {
                if (_updateStatus == "uptodate") { Surface.ShowStartScreen("done", "Up to date", ""); await StartLinger(500); }
                return;
            }
            for (int i = 0; i < 20 && GameOpen(p); i++)
            {
                Surface.ShowStartScreen("wait", "Close the game to update", WaitText);
                await Task.Delay((int)(3000 * StartScreenPace));
                if (_closed) return;
            }
            if (GameOpen(p))
            {
                Updater.Log(p.Root, "start screen: the game is open, the update is left to Settings > Update");
                Surface.SetUpdateResult("available", "Close the game, then press Update.", Surface.UpdateLocal, _releaseCommit!, 1);
                return;
            }

            var release = await ReleaseFound(p);
            if (_closed) return;
            string version = release?.Version.ToString() ?? "";
            Updater.Log(p.Root, "start screen: update to " + (version.Length > 0 ? version : _releaseCommit));
            Surface.SetStartNotes(version, await WhatsNew(release));
            if (_closed) return;
            Surface.ShowStartScreen("work", version.Length > 0 ? UiLocale.Format("Updating to {0}", version) : "Updating OpenSmash", "",
                release?.GameBuild == "recompile" ? RecompileNote(release.GameBuildMinutes) : UpdateText.GameBuildNote(release?.GameBuild, 0));
            await ApplyUpdate();
            if (_closed || _restarting) return;
            if (_updateFailure.Length == 0)
            {
                Surface.ShowStartScreen("done", version.Length > 0 ? UiLocale.Format("Updated to {0}", version) : "OpenSmash updated", "Opening OpenSmash");
                await StartLinger(700);
                return;
            }
            Surface.ShowStartScreen("failed", "Update did not finish", _updateFailure,
                (_updateReport.Length > 0 ? _updateReport + "\n" : "") + UiLocale.Text(FailedNote));
            if (!await Surface.StartChoice()) { Updater.Log(p.Root, "start screen: the update failed, Continue"); return; }
            Updater.Log(p.Root, "start screen: Try again");
        }
    }

    /// <summary>on screen long enough to be read, or until Continue</summary>
    async Task StartLinger(int ms) => await Task.WhenAny(Task.Delay((int)(ms * StartScreenPace)), Surface.StartChoice());

    /// <summary>the release the check found, for its version and how long its rebuild takes; null when GitHub does not say</summary>
    async Task<Release?> ReleaseFound(Project p)
    {
        try
        {
            using var limit = new CancellationTokenSource(TimeSpan.FromSeconds(15));
            return await Releases.LatestAsync(Updater.Channel(p.Root), limit.Token) is { } r && r.Commit == _releaseCommit ? r : null;
        }
        catch (Exception error) { Updater.Log(p.Root, "start screen: the release's details are not known: " + error.Message); return null; }
    }

    /// <summary>what the new version brings, to read while it installs: the list in the release's text, else the news post
    /// about it (notices/launcher.json, "opensmash-0.6.0"), else nothing</summary>
    async Task<List<(bool Heading, string Text)>> WhatsNew(Release? release)
    {
        if (release == null) return [];
        var lines = UpdateText.NoteLines(release.Notes);
        if (lines.Count > 0 || !_backgroundActions) return lines;
        using var limit = new CancellationTokenSource(TimeSpan.FromSeconds(5));
        try
        {
            string? json = await Notices.Fetch(Http, limit.Token);
            var post = json == null ? null : Notices.Current(Notices.Parse(json), DateTime.UtcNow).FirstOrDefault(n => n.Id == "opensmash-" + release.Version);
            return post == null ? [] : [.. post.Text.Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries).Select(l => (false, l))];
        }
        catch (Exception error) { Updater.Log(RequireProject().Root, "start screen: no news post: " + error.Message); return []; }
    }

    static string RecompileNote(int minutes) => UiLocale.Format(UpdateText.RecompileNote, minutes > 0 ? minutes : 10);

    static string ShortText(string text)
    {
        text = text.Replace("\r", " ").Replace("\n", " ").Trim();
        return text.Length <= 180 ? text : text[..177] + "…";
    }

    /// <summary>what the player reads of a failed update: the step's own error line rather than "Update step stopped (exit 1)"</summary>
    static string UpdateFailure(string message, Exception? error)
    {
        if (SmartAppControl.Mentions(message) || error != null && SmartAppControl.Blocked(error)) return SmartAppControl.Advice;
        string line = UpdateText.ErrorLine(message);
        line = Regex.Replace(line.Length > 0 ? line : message.Split('\n')[0], @"^\s*(?:fatal|error):\s*", "", RegexOptions.IgnoreCase);
        return ShortText(line.Length > 0 ? char.ToUpperInvariant(line[0]) + line[1..] : message);
    }

    /// <summary>this copy's game runs, started by another launcher or a shortcut</summary>
    static bool GameOpen(Project p)
    {
        string game = Path.GetFullPath(p.GameExecutable);
        foreach (var process in Process.GetProcessesByName(Path.GetFileNameWithoutExtension(game)))
            using (process)
                try { if (string.Equals(process.MainModule?.FileName, game, OperatingSystem.IsWindows() ? StringComparison.OrdinalIgnoreCase : StringComparison.Ordinal)) return true; }
                catch (Exception error) when (error is System.ComponentModel.Win32Exception or InvalidOperationException) { }   // (another user's, or just ended)
        return false;
    }

    /// <summary>the program that starts the launcher the update put in place of this one</summary>
    internal static ProcessStartInfo RestartCommand(string program, string root, DesktopPlatform platform)
    {
        int app = platform == DesktopPlatform.MacOS ? program.IndexOf(".app/", StringComparison.OrdinalIgnoreCase) : -1;
        var info = new ProcessStartInfo(app >= 0 ? "/usr/bin/open" : program) { WorkingDirectory = root, UseShellExecute = false };
        if (app >= 0) foreach (string arg in new[] { "-n", program[..(app + 4)], "--args" }) info.ArgumentList.Add(arg);
        foreach (string arg in new[] { "--project", root, "--updated" }) info.ArgumentList.Add(arg);
        return info;
    }

    /// <summary>the new launcher started and this one closing; false: it did not start, and this one goes on</summary>
    bool RestartLauncher(Project p)
    {
        try
        {
            if (Environment.ProcessPath is not { } program || !StartProgram(RestartCommand(program, p.Root, p.Platform))) return false;
        }
        catch (Exception error) { Updater.Log(p.Root, "the new launcher did not start: " + error.Message); return false; }
        Updater.Log(p.Root, "the launcher was updated: closing for the new one");
        _restarting = true;
        Dispatcher.UIThread.Post(Close);
        // (OpenSmash.exe's safeguard: a window that does not close keeps the new launcher waiting for its turn)
        if (_backgroundActions) _ = Task.Delay(3000).ContinueWith(_ => Environment.Exit(0));
        return true;
    }

    /// <summary>(Closing) the window stays: an update runs, and the player is asked first</summary>
    bool KeepOpenForUpdate()
    {
        if (_restarting) return false;
        if (_askingFolder) return true;   // (its question is on screen)
        if (_updateStop == null || !Surface.StartScreenOn) return false;
        if (!_leaveUpdate)
            Surface.Confirm("Close OpenSmash?", CloseQuestion, () =>
            {
                if (_updateStop == null) { Close(); return; }
                _leaveUpdate = true; Surface.SetOperationLabel("Closing OpenSmash"); _updateStop.Cancel();
            });
        return true;
    }

    /// <summary>the game's rebuild after an update. The folder it stops for (moved or deleted since the last build) is asked
    /// for, twice at most: the keys, then the game files.</summary>
    async Task RunGameRebuild(Command command)
    {
        var folders = new List<string>();
        for (int ask = 0; ; ask++)
        {
            string? need = null; bool recompiles = false;
            try
            {
                await RunUpdateStep(command with { Arguments = [.. command.Arguments, .. folders] }, "update_game_build.log", line =>
                {
                    need = UpdateText.NeededFolder(line) ?? need;
                    int percent = UpdateText.Percent(line); recompiles |= UpdateText.WritesC(line); bool all = recompiles;
                    if (percent >= 0) Dispatcher.UIThread.Post(() => { if (_updateStop is { IsCancellationRequested: false } || !Surface.StartScreenOn) Surface.GameBuildProgress(percent, UpdateText.TimeLeft(line), all, RecompileNote(0)); });
                });
                return;
            }
            catch (InvalidOperationException) when (need != null && ask < 2)
            {
                if (await AskBuildFolder(need) is not { } folder) throw;
                bool windows = RequireProject().Platform == DesktopPlatform.Windows;
                folders.Add(need == "keys" ? windows ? "-Keys" : "--keys" : windows ? "-Game" : "--game"); folders.Add(folder);
                Surface.SetOperationLabel("Rebuilding the game");
            }
        }
    }

    internal Func<string, Task<string?>>? ChooseFolder;   // (the tests': no folder dialog)
    async Task<string?> AskBuildFolder(string need)
    {
        _askingFolder = true;
        try
        {
            bool keys = need == "keys";
            if (!await Surface.Ask(keys ? "Where are your keys?" : "Where are your game files?", keys
                    ? KeysQuestion
                    : "The update needs the folder with your game and its 13.0.5 update. It is no longer where it was.", "Choose the folder", "Cancel")) return null;
            string title = keys ? "Choose the folder with your prod.keys" : "Choose the folder containing your own dumped game";
            string? folder;
            if (ChooseFolder != null) folder = await ChooseFolder(title);
            else folder = (await StorageProvider.OpenFolderPickerAsync(new FolderPickerOpenOptions { Title = UiLocale.Text(title), AllowMultiple = false })).FirstOrDefault()?.TryGetLocalPath();
            if (folder == null || !keys || File.Exists(Path.Combine(folder, "prod.keys"))) return folder;
            await Surface.Ask("Where are your keys?", "There is no prod.keys in that folder.", "OK", "");
            return null;
        }
        finally { _askingFolder = false; }
    }
}
