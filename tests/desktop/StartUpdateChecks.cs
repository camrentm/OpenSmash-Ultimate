// The forced update's start screen (StartUpdate.cs, Visuals/StartScreenArtwork.cs) on a made-up release copy: GitHub's answers
// and the installer are stand-ins, nothing is downloaded. The runs that start the installer need bash (Linux and macOS).
using System.Diagnostics;
using System.Drawing;
using System.Reflection;
using System.Text.Json;
using Avalonia.Headless;
using Avalonia.Threading;
using OpenSmash;
using OpenSmash.Core;
using OpenSmash.Launcher;
using OpenSmash.Visuals;

static class StartUpdateChecks
{
    const BindingFlags Hidden = BindingFlags.Instance | BindingFlags.NonPublic;
    static readonly string Old = new('a', 40), New = new('b', 40);
    static void Check(bool ok, string message) { if (!ok) throw new Exception(message); Console.WriteLine("PASS " + message); }
    static void Until(Func<bool> condition, string message)
    {
        var until = DateTime.UtcNow.AddSeconds(30);
        while (!condition() && DateTime.UtcNow < until) { Dispatcher.UIThread.RunJobs(); Thread.Sleep(5); }
        Check(condition(), message);
    }

    static Project Copy(string temporary, string name)
    {
        string root = Path.Combine(temporary, name);
        foreach (string folder in new[] { "runtime", "config", "tools/linux", "tools/mac", "build" }) Directory.CreateDirectory(Path.Combine(root, folder));
        var p = new Project(Touch(root), Project.CurrentPlatform);
        Directory.CreateDirectory(Path.GetDirectoryName(p.GameExecutable)!); File.WriteAllText(p.GameExecutable, "synthetic fixture");
        File.WriteAllText(p.PathIn("tools", "source_version.txt"), Old + " 2026-12-01\n");
        // (what the update step and the rebuild do here is told by files beside the installer)
        string script = "#!/bin/bash\ncd \"$(dirname \"$0\")/../..\"\necho \"$*\" >> runs.txt\n" +
            "if [ \"$1\" = --update-only ]; then\n  if [ -f fail ]; then echo 'error: no space left on this disk'; echo bye; exit 1; fi\n  while [ -f hold ]; do sleep 0.05; done\n" +
            "  echo \"$OPENSMASH_UPDATE_COMMIT 2026-12-20\" > tools/source_version.txt; exit 0\nfi\n" +
            "if [ -f askkeys ] && [[ \"$*\" != *--keys* ]]; then echo '__OPENSMASH_NEED_FOLDER__ keys'; exit 1; fi\n" +
            "echo '[######----]  27%  about 22 min left  (writing the C code: main, 1 of 106 modules)'\nwhile [ -f holdbuild ]; do sleep 0.05; done\n";
        foreach (string system in new[] { "linux", "mac" }) File.WriteAllText(p.PathIn("tools", system, "install.sh"), script);
        foreach (string module in new[] { "linux/install_linux.py", "mac/install_mac.py" }) File.WriteAllText(p.PathIn("tools", module), "def step_python(a): pass\n");
        File.WriteAllText(p.PathIn("tools", "install_opensmash.ps1"), "");
        return p;
    }
    static string Touch(string root) { File.WriteAllText(Path.Combine(root, "tools", "os_mods.py"), ""); return root; }

    static JsonDocument Answer(string path)
    {
        if (path == "/releases/latest") return JsonDocument.Parse("{\"tag_name\":\"v9.1.0\"}");
        if (path.StartsWith("/commits/")) return JsonDocument.Parse("{\"sha\":\"" + New + "\"}");
        return JsonDocument.Parse("{\"status\":\"ahead\",\"ahead_by\":3}");
    }

    static MainWindow Open(Project p, params string[] args)
    {
        var window = new MainWindow(["--project", p.Root, .. args], p.Root, enableBackgroundActions: false) { GitHubAnswers = Answer, StartScreenPace = .02 };
        window.Show(); window.Width = 1440; window.Height = 810;
        return window;
    }
    static T Field<T>(object of, string name) => (T)of.GetType().GetField(name, Hidden)!.GetValue(of)!;

    public static void Run(string temporary, string? pictures)
    {
        string? release = Environment.GetEnvironmentVariable("OPENSMASH_RELEASE_DIR");
        string manifest = Path.Combine(temporary, "start-update-release"); Directory.CreateDirectory(manifest);
        File.WriteAllText(Path.Combine(manifest, Releases.ManifestName), "{\"schema\":1,\"version\":\"9.1.0\",\"commit\":\"" + New + "\",\"game_build\":\"recompile\",\"game_build_minutes\":12}");
        File.WriteAllText(Path.Combine(manifest, "release-notes.md"), Notes);
        Environment.SetEnvironmentVariable("OPENSMASH_RELEASE_DIR", manifest);
        SetupReport.UseLimiter(new SetupReport.Limiter(null, 100));
        try
        {
            Where(temporary);
            Restart(); NoteText();
            Offline(temporary);
            if (!OperatingSystem.IsWindows())
            {
                Updates(temporary); Failure(temporary); NewLauncher(temporary); KeysMoved(temporary); ClosedMeanwhile(temporary);
            }
            Pictures(temporary, pictures);
        }
        finally { Environment.SetEnvironmentVariable("OPENSMASH_RELEASE_DIR", release); }
    }

    static void Where(string temporary)
    {
        var p = Copy(temporary, "start-where");
        Check(MainWindow.ForcedUpdateHere(p, null) && MainWindow.ForcedUpdateHere(p, "1") && !MainWindow.ForcedUpdateHere(p, " 0 "), "start screen: a release copy has it, OPENSMASH_FORCED_UPDATE=0 turns it off");
        string channel = p.PathIn("config", "update_channel.txt");
        File.WriteAllText(channel, "main\n"); Check(!MainWindow.ForcedUpdateHere(p, null), "start screen: not on the main channel"); File.Delete(channel);
        Directory.CreateDirectory(p.PathIn(".git")); Check(!MainWindow.ForcedUpdateHere(p, null), "start screen: not in a git checkout"); Directory.Delete(p.PathIn(".git"));
        File.Delete(p.GameExecutable); Check(!MainWindow.ForcedUpdateHere(p, null), "start screen: not before the game is built"); File.WriteAllText(p.GameExecutable, "synthetic fixture");
        var window = new MainWindow(["--project", p.Root, "--play"], p.Root, enableBackgroundActions: false);   // (not shown: that would start the game)
        Check(window.StartUpdate() is { IsCompleted: true, Result: false } && !window.Surface.StartScreenOn, "start screen: --play starts the game without it");
        window.Close();
    }

    static void Restart()
    {
        var linux = MainWindow.RestartCommand("/games/os/OpenSmash-Launcher", "/games/os", DesktopPlatform.Linux);
        Check(linux.FileName == "/games/os/OpenSmash-Launcher" && linux.ArgumentList.SequenceEqual(["--project", "/games/os", "--updated"]), "start screen: the new launcher opens the same folder");
        var mac = MainWindow.RestartCommand("/games/os/OpenSmash.Avalonia.app/Contents/MacOS/OpenSmash.Avalonia", "/games/os", DesktopPlatform.MacOS);
        Check(mac.FileName == "/usr/bin/open" && mac.ArgumentList.SequenceEqual(["-n", "/games/os/OpenSmash.Avalonia.app", "--args", "--project", "/games/os", "--updated"]), "start screen: on macOS the new app is opened");
    }

    static void Offline(string temporary)
    {
        var window = Open(Copy(temporary, "start-offline")); var surface = window.Surface;
        window.StartScreenPace = 1000; window.GitHubAnswers = _ => throw new InvalidOperationException("no network");
        var start = window.StartUpdate();
        Check(surface.StartScreenState == "nocheck" && surface.HasPrompt, "start screen: GitHub not answering is said");
        surface.Activate("nav:mods"); surface.Activate("play:mods");
        Check(surface.CurrentView == "play" && surface.StartScreenOn, "start screen: nothing under it can be reached");
        surface.Activate("start:continue"); Until(() => start.IsCompleted, "start screen: Continue does not wait for the rest of the 4 seconds");
        Check(start.Result && !surface.StartScreenOn, "start screen: offline, the launcher opens as it is");
        window.Close();
    }

    static void Updates(string temporary)
    {
        var p = Copy(temporary, "start-update"); File.WriteAllText(p.PathIn("holdbuild"), "");
        var window = Open(p); var surface = window.Surface; var start = window.StartUpdate();
        Until(() => surface.StartScreenState == "work" && Field<float>(surface, "_loadProgress") > .26f, "start screen: the update starts by itself and shows the build's percent");
        Check(Field<string>(surface, "_startTitle") == "Updating to 9.1.0" && Field<string>(surface, "_startNote").StartsWith("Keep OpenSmash open."), "start screen: the version, and that it goes on if it is closed");
        Check(Field<string>(surface, "_loadLabel") == "Recompiling the game" && Field<string>(surface, "_loadLeft") == "about 22 min left", "start screen: what is built and the time left");
        Check(Field<string>(surface, "_startNewTitle") == "What's new in 9.1.0" && Field<List<(bool, string)>>(surface, "_startNew").Count == 13, "start screen: the release's notes to read meanwhile");
        File.Delete(p.PathIn("holdbuild")); Until(() => start.IsCompleted, "start screen: the update ends");
        Check(!surface.StartScreenOn && !surface.HasPrompt && surface.CurrentView == "play", "start screen: the launcher opens after the update, with no message to close");
        Check(File.ReadAllText(p.PathIn("tools", "source_version.txt")).StartsWith(New) && !File.Exists(UpdateState.GameMarker(p)), "start screen: the copy is the release's, its game rebuilt");
        int runs = File.ReadAllLines(p.PathIn("runs.txt")).Length;
        start = window.StartUpdate(); Until(() => start.IsCompleted, "start screen: up to date ends by itself");
        Check(File.ReadAllLines(p.PathIn("runs.txt")).Length == runs, "start screen: up to date runs nothing");
        UpdateState.Mark(UpdateState.GameMarker(p), New);
        start = window.StartUpdate(); Until(() => start.IsCompleted, "start screen: a rebuild cut short ends");
        Check(File.ReadAllLines(p.PathIn("runs.txt")).Length > runs && !File.Exists(UpdateState.GameMarker(p)), "start screen: a rebuild cut short is finished at the next start");
        window.Close();
    }

    static void Failure(string temporary)
    {
        var p = Copy(temporary, "start-failure"); File.WriteAllText(p.PathIn("fail"), "");
        var window = Open(p); var surface = window.Surface; var start = window.StartUpdate();
        Until(() => surface.StartScreenState == "failed", "start screen: a failed update is said");
        Check(Field<string>(surface, "_startText") == "No space left on this disk" && !Field<object?>(surface, "_modal").IsSet(), "start screen: with the line that says why, and no second message");
        Until(() => Field<string>(surface, "_startNote").Contains("test mode"), "start screen: what became of the report is shown");
        File.Delete(p.PathIn("fail")); surface.Activate("start:retry");
        Until(() => start.IsCompleted, "start screen: Try again runs it again");
        Check(File.ReadAllText(p.PathIn("tools", "source_version.txt")).StartsWith(New), "start screen: and it finishes");
        File.WriteAllText(p.PathIn("tools", "source_version.txt"), Old + "\n"); File.WriteAllText(p.PathIn("fail"), "");
        start = window.StartUpdate(); Until(() => surface.StartScreenState == "failed", "start screen: failed again");
        surface.Activate("start:continue"); Until(() => start.IsCompleted, "start screen: Continue opens the launcher with the version it had");
        Check(!surface.StartScreenOn && Field<string>(surface, "_updateState") == "failed", "start screen: Settings > Update still says it");
        window.Close();
    }
    static bool IsSet(this object? value) => value != null;

    static void NewLauncher(string temporary)
    {
        // (the update step "replaces" this program: its stamp is read from the running test, so the file is touched)
        var p = Copy(temporary, "start-swap");
        string program = Environment.ProcessPath!; var was = File.GetLastWriteTimeUtc(program);
        foreach (string system in new[] { "linux", "mac" })
        {
            string script = p.PathIn("tools", system, "install.sh");
            File.WriteAllText(script, File.ReadAllText(script).Replace("  echo \"$OPENSMASH", "  touch \"" + program + "\"\n  echo \"$OPENSMASH"));
        }
        try
        {
            var window = Open(p); ProcessStartInfo? started = null; bool closed = false;
            window.StartProgram = info => { started = info; return true; }; window.Closed += (_, _) => closed = true;
            _ = window.StartUpdate();
            Until(() => closed, "start screen: a new launcher is started and this one closes");
            Check(started!.ArgumentList.Contains("--updated") && started.ArgumentList.Contains(p.Root), "start screen: it is told where it goes on");
            Check(File.Exists(UpdateState.GameMarker(p)) && File.ReadAllLines(p.PathIn("runs.txt")).Length == 1, "start screen: the game's rebuild is left to the new launcher");
        }
        finally { File.SetLastWriteTimeUtc(program, was); }
    }

    static void KeysMoved(string temporary)
    {
        var p = Copy(temporary, "start-keys"); File.WriteAllText(p.PathIn("askkeys"), "");
        string keys = p.PathIn("my keys"); Directory.CreateDirectory(keys); File.WriteAllText(Path.Combine(keys, "prod.keys"), "synthetic");
        var window = Open(p); var surface = window.Surface; window.ChooseFolder = _ => Task.FromResult<string?>(keys);
        var start = window.StartUpdate();
        Until(() => Field<object?>(surface, "_modal") != null, "update: a build that lost the keys' folder asks for it");
        window.Close(); Check(window.IsVisible, "update: the question stays when the window is closed over it");
        surface.Activate("modal:yes"); Until(() => start.IsCompleted, "update: and goes on");
        Check(File.ReadAllLines(p.PathIn("runs.txt"))[^1].Contains("--keys " + keys) && !File.Exists(UpdateState.GameMarker(p)), "update: with the folder chosen");
        window.Close();
    }

    static void ClosedMeanwhile(string temporary)
    {
        var p = Copy(temporary, "start-close"); File.WriteAllText(p.PathIn("hold"), "");
        var window = Open(p); var surface = window.Surface; bool closed = false; window.Closed += (_, _) => closed = true;
        _ = window.StartUpdate(); Until(() => File.Exists(p.PathIn("runs.txt")), "start screen: the update runs");
        window.Close(); Dispatcher.UIThread.RunJobs();
        Check(!closed && Field<object?>(surface, "_modal") != null, "start screen: closing during the update is asked first");
        surface.Activate("modal:no"); Check(surface.StartScreenState == "work", "start screen: Cancel goes on updating");
        window.Close(); surface.Activate("modal:yes"); Until(() => closed, "start screen: Yes stops the update and closes");
        Check(File.ReadAllText(p.PathIn("tools", "source_version.txt")).StartsWith(Old), "start screen: the next start does the update again");
        File.Delete(p.PathIn("hold"));
    }

    const string Notes = """
        <!-- made by hand -->
        # OpenSmash

        Windows: download OpenSmash.exe only.

        ## Online
        - **Better direct connections** for routers that change ports ([#412](https://example.com/412))
        - The Lobby page shows every room again (#418, #420)
        - Quickplay finds a match faster when few players are searching,
          and says how many there are

        ## Play
        - Experimental run-ahead for one frame less input delay
        - `Low latency` is on by default
        - The character select screen fits any number of fighters

        ## Launcher
        1. Check your mods for problems before you start
        2. Share a mod list with a code
        3. The installer says which folder it needs
        4. Shaders are prepared at the start, so the first match does not stutter

        ## Empty

        **Full Changelog**: https://example.com/compare
        """;
    static void NoteText()
    {
        var lines = UpdateText.NoteLines(Notes);
        Check(lines.Count(l => l.Heading) == 3 && lines.Count == 13 && lines[1].Text == "Better direct connections for routers that change ports" && lines[2].Text == "The Lobby page shows every room again"
            && lines[3].Text.EndsWith("searching, and says how many there are") && lines[6].Text == "Low latency is on by default", "release notes: the list, in plain words");
        Check(UpdateText.NoteLines("OpenSmash 0.6.4. Windows: download OpenSmash.exe only.").Count == 0 && UpdateText.NoteLines(null).Count == 0, "release notes: no list, nothing shown");
        Check(UpdateText.NoteLines("## What's Changed\n* Fix rooms by @someone in https://example.com/pull/1").SequenceEqual([(false, "Fix rooms")]), "release notes: GitHub's own list");
    }

    internal static void Pictures(string temporary, string? folder)
    {
        var window = Open(Copy(temporary, "start-pictures")); var surface = window.Surface; surface.FrozenTime = 40;
        string note = UiLocale.Format(UpdateText.RecompileNote, 12);
        void Show(string state)
        {
            bool notes = state.StartsWith("notes");
            surface.SetStartNotes("0.6.4", !notes ? [] : UpdateText.NoteLines(state == "notes" ? Notes : "- A new Play page with presets.\n- HDR from the launcher, with its own Quickplay queue.\n- A complete save.\n- Online needs this version: update before you play."));
            if (notes) state = "work";
            surface.OperationRunning = state == "work"; surface.SetOperationLabel("Rebuilding the game");
            switch (state)
            {
                case "check": surface.ShowStartScreen(state, "Checking for updates", "OpenSmash 0.6.3"); break;
                case "work": surface.ShowStartScreen(state, UiLocale.Format("Updating to {0}", "0.6.4"), "", UiLocale.Format(UpdateText.RecompileNote, 12)); surface.GameBuildProgress(27, "about 22 min left", true, ""); break;
                case "wait": surface.ShowStartScreen(state, "Close the game to update", MainWindow.WaitText); break;
                case "nocheck": surface.ShowStartScreen(state, "Could not check for updates", MainWindow.NoCheckText, MainWindow.NoCheckNote); break;
                case "failed": surface.ShowStartScreen(state, "Update did not finish", "No space left on this disk", UiLocale.Text(MainWindow.FailedNote)); break;
            }
            surface.FrozenTime += 2;
        }
        void Draw(string name, int w, int h)
        {
            window.Width = w; window.Height = h; surface.InvalidateVisual();
            using var frame = window.CaptureRenderedFrame();
            if (folder != null) frame!.Save(Path.Combine(folder, name + ".png"));
            var hits = Field<List<(string Id, RectangleF R)>>(surface, "_hits");
            if (!hits.All(a => a.R.Left >= 0 && a.R.Right <= w && a.R.Bottom <= h && hits.All(b => a.Id == b.Id || !RectangleF.Inflate(a.R, -1, -1).IntersectsWith(b.R)))) throw new Exception(name + ": a button is cut off or under another");
        }
        foreach (string state in new[] { "check", "work", "wait", "nocheck", "failed", "notes", "notes-short" })
        {
            Show(state);
            foreach (var (w, h) in new[] { (1440, 810), (1280, 720), (960, 540), (960, 1040), (800, 1000) }) Draw($"start-{state}-{w}x{h}", w, h);
        }
        Check(true, "start screen: every button in the window at every size");
        Show("notes"); Draw("start-notes-1440x810", 1440, 810);
        for (int i = 0; i < 20; i++) typeof(OpenSmash.Visuals.ClassicSurface).GetMethod("StartScreenKey", Hidden)!.Invoke(surface, [Avalonia.Input.Key.Down]);
        Draw("start-notes-end", 1440, 810);
        Check(Field<float>(surface, "_startScroll") > 0 && Field<float>(surface, "_startScroll") == Field<float>(surface, "_startMaxScroll"), "start screen: long release notes scroll to their end");
        // the questions over it, and Settings > Update afterwards
        Show("work"); surface.Confirm("Close OpenSmash?", MainWindow.CloseQuestion, () => { });
        surface.FrozenTime += 2; Draw("start-close", 1440, 810); Draw("start-close-narrow", 800, 1000); surface.Activate("modal:no");
        _ = surface.Ask("Where are your keys?", MainWindow.KeysQuestion, "Choose the folder", "Cancel");
        surface.FrozenTime += 2; Draw("start-keys", 1440, 810); surface.Activate("modal:no");
        string was = UiLocale.Preference;
        foreach (string code in UiLocale.Codes.Skip(1))
        {
            UiLocale.Select(code);
            foreach (string state in new[] { "work", "nocheck", "failed", "notes" }) { Show(state); Draw($"start-{state}-{code}", 800, 1000); }
        }
        UiLocale.Select(was); surface.OperationRunning = false; surface.EndStartScreen();
        surface.Navigate("settings"); surface.Activate("tab:" + Array.FindIndex(Field<object[]>(surface, "_settingsTabs"), tab => (string)tab.GetType().GetField("Name")!.GetValue(tab)! == "Update"));
        surface.SetUpdateResult("failed", "No space left on this disk"); surface.FrozenTime += 5; Draw("settings-update-failed", 1440, 810);
        Check(true, "start screen: every button in the window in every language");
        window.Close();
    }
}
