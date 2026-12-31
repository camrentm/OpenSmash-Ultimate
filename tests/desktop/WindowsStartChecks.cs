// The start on Windows (OpenSmash.Avalonia/WindowsStart.cs) and what the first start downloads there. The parts that need a
// real Windows desktop are in tests/test_avalonia_windows.py.
using OpenSmash;
using OpenSmash.Core;

static class WindowsStartChecks
{
    public static void Run(string temporary, Action<bool, string> check)
    {
        string root = Path.Combine(temporary, "windows-start"), install = Path.Combine(root, "install"), downloads = Path.Combine(root, "Downloads");
        Directory.CreateDirectory(Path.Combine(install, "runtime")); Directory.CreateDirectory(Path.Combine(install, "tools")); Directory.CreateDirectory(downloads);
        File.WriteAllText(Path.Combine(install, "tools", "os_mods.py"), "");
        string? before = Environment.GetEnvironmentVariable("OPENSMASH_SETTINGS_DIR");
        Environment.SetEnvironmentVariable("OPENSMASH_SETTINGS_DIR", Path.Combine(root, "settings"));
        try
        {
            check(WindowsStart.WithInstall([], downloads).Length == 0, "a start with no install on this PC goes to the first-run screen");
            InstallFolder.Remember(install);
            check(WindowsStart.WithInstall([], downloads).SequenceEqual(["--project", install]), "a launcher in Downloads opens the install OpenSmash.exe set up");
            check(WindowsStart.WithInstall(["--installer"], downloads).SequenceEqual(["--installer", "--project", install]), "the other arguments are kept");
            check(WindowsStart.WithInstall(["--first-run"], downloads).SequenceEqual(["--first-run"]), "--first-run ignores the remembered install");
            check(WindowsStart.WithInstall(["--project", "elsewhere"], downloads).SequenceEqual(["--project", "elsewhere"]), "a folder that is given wins");
            string own = Path.Combine(root, "own");
            Directory.CreateDirectory(Path.Combine(own, "runtime")); Directory.CreateDirectory(Path.Combine(own, "tools")); File.WriteAllText(Path.Combine(own, "tools", "os_mods.py"), "");
            check(WindowsStart.FindInstall(own) == Path.GetFullPath(own), "the folder the launcher is in comes before the remembered one");
            InstallFolder.Remember(Path.Combine(root, "gone"));
            check(WindowsStart.FindInstall(downloads) == null, "a remembered folder that is gone is not opened");
        }
        finally { Environment.SetEnvironmentVariable("OPENSMASH_SETTINGS_DIR", before); }

        SecondStart(check, root);

        // OpenSmash.exe is this launcher: what it says to the installer, and an installer too old to update the copy
        var project = new Project(install, DesktopPlatform.Windows);
        check(Commands.IsInstallsLauncher(project, Path.Combine(install, "OpenSmash.exe")) && !Commands.IsInstallsLauncher(project, Path.Combine(downloads, "OpenSmash.exe"))
            && !Commands.IsInstallsLauncher(new Project(install, DesktopPlatform.Linux), Path.Combine(install, "OpenSmash.exe")), "the install's OpenSmash.exe is known from one that lies elsewhere");
        check(!Commands.GuiEnvironment(project).ContainsKey("OPENSMASH_LAUNCHER_REBUILDS"), "a launcher from elsewhere lets the installer bring OpenSmash.exe up to date");
        string here = AppContext.BaseDirectory; while (!File.Exists(Path.Combine(here, "tools", "install_opensmash.ps1"))) here = Path.GetDirectoryName(here)!;
        byte[] today = File.ReadAllBytes(Path.Combine(here, "tools", "install_opensmash.ps1"));
        check(!OldInstaller.Outdated(System.Text.Encoding.UTF8.GetString(today)), "today's installer is new enough for an update");
        void Refresh(byte[] sent) => Task.Run(() => OldInstaller.Refresh(project, () => Task.FromResult(sent))).GetAwaiter().GetResult();
        string script = project.Installer, unpacks = "param([switch]$UpdateOnly)\nfunction Expand-ZipShort {}\n";
        foreach (var (old, what) in new[] { ("param([switch]$DryRun)", "from before the rename"), ("param([switch]$UpdateOnly)", "of 0.5.7"), (unpacks, "of 0.5.9") })
        {
            File.WriteAllText(script, old); Refresh(today);
            check(File.ReadAllBytes(script).SequenceEqual(today), "an installer " + what + " is replaced before the update");
        }
        File.WriteAllText(script, unpacks); Refresh([1, 2, 3]);
        check(File.ReadAllText(script) == unpacks, "one that can update stays when GitHub sends something else");
        File.WriteAllText(script, "param([switch]$DryRun)"); bool stopped = false;
        try { Refresh([1, 2, 3]); } catch (InvalidOperationException) { stopped = true; }
        check(stopped && File.ReadAllText(script) == "param([switch]$DryRun)", "one that cannot stops the update, and nothing is changed");

        // --play (the desktop shortcut) after HDR: not from here; the window opens, presses Play and leaves HDR first
        string plays = Path.Combine(root, "plays");
        void Put(string name, string text) { string to = Path.Combine(plays, name.Replace('/', Path.DirectorySeparatorChar)); Directory.CreateDirectory(Path.GetDirectoryName(to)!); File.WriteAllText(to, text); }
        Directory.CreateDirectory(Path.Combine(plays, "runtime")); Put("tools/os_mods.py", "");
        var built = new Project(plays, DesktopPlatform.Windows); Put(Path.GetRelativePath(plays, built.GameExecutable), "not a program");
        string[] play = ["--play", "--project", plays];
        Put("mods/mods.json", """{"mods": {}, "hdr_only": {"workspace": ""}}""");
        check(!WindowsStart.Play(play), "--play opens the window while HDR's workspace is the active one");
        Put("mods/mods.json", """{"mods": {}}"""); Put("dump/hdr/protocol.json", "{}");
        check(!WindowsStart.Play(play), "--play opens the window when HDR's leaving was stopped half way");
        File.Delete(Path.Combine(plays, "dump", "hdr", "protocol.json"));
        check(WindowsStart.Play(play), "--play starts by itself when HDR wasn't played last");

        string commit = new('b', 40);
        string at = "https://github.com/OpenSmash-Ultimate/OpenSmash-Ultimate/releases/download/v9.0.0/", sum = new('c', 64);
        Release Listed(string of, string? sha) => Releases.ParseManifest("{\"schema\":1,\"version\":\"9.0.0\",\"commit\":\"" + of + "\"" + (sha == null ? "" : ",\"source\":{\"file\":\"opensmash-source.zip\",\"sha256\":\"" + sha + "\"}") + "}", name => at + name);
        var source = BootstrapSource.Of(Listed(commit, sum));
        check(source.Revision == commit && source.ArchiveUrl == at + "opensmash-source.zip" && source.Sha256 == sum, "the first start downloads the files the release lists, with their checksum");
        bool Refused(Release release) { try { BootstrapSource.Of(release); return false; } catch (InvalidDataException) { return true; } }
        check(Refused(new Release { Commit = "main", Source = new ReleaseFile { File = "x.zip", Sha256 = sum, Url = at + "x.zip" } }), "a release that names no commit is not downloaded");
        check(Refused(Listed(commit, null)) && Refused(Listed(commit, "")) && Refused(Listed(commit, "12ab")), "nor one that gives no checksum for its files, or a broken one");
        check(GameExitReport.Describe(unchecked((int)0xC0E90002), "", false, true)?.Body == SmartAppControl.Advice, "a game Smart App Control blocked says how to turn it off");
    }

    // A start while another launcher is open. (What asks Windows itself, the lock and the windows, is made up here.)
    static void SecondStart(Action<bool, string> check, string root)
    {
        // (the answer, what came to the front, what was said, and how long that took)
        (bool GoesOn, List<IntPtr> Front, string Said, int Waited) Try(Func<int, WindowsStart.Open> at, Func<int, bool>? free = null, bool comes = true)
        {
            int waited = 0; string said = ""; var front = new List<IntPtr>();
            bool on = WindowsStart.GoesOn(() => free?.Invoke(waited) ?? false, () => at(waited), window => { front.Add(window); return comes; }, text => said += string.Join("|", text), () => waited += WindowsStart.Pause);
            return (on, front, said, waited);
        }
        const string open = WindowsStart.OpenAlready, both = WindowsStart.OpenAlready + "|" + WindowsStart.BehindGame;
        IntPtr launcher = 7, game = 8;
        var first = Try(_ => default, _ => true);
        check(first is { GoesOn: true, Said: "", Waited: 0, Front.Count: 0 }, "the only launcher starts at once");
        var seen = Try(_ => new(false, launcher));
        check(seen is { GoesOn: false, Said: "", Waited: 0 } && seen.Front.SequenceEqual([launcher]), "a second start brings the open launcher to the front and says nothing");
        var behind = Try(_ => new(true, game));
        check(behind is { GoesOn: false, Said: "", Waited: 0 } && behind.Front.SequenceEqual([game]), "with the launcher behind a game, the game comes to the front");
        var hidden = Try(_ => new(true, IntPtr.Zero));
        check(hidden is { GoesOn: false, Said: both, Waited: WindowsStart.PatienceBehind, Front.Count: 0 }, "behind a game that can't be seen, it says that OpenSmash is open and how to get it back");
        var nothing = Try(_ => default);
        check(nothing is { GoesOn: false, Said: open, Waited: WindowsStart.Patience }, "with no window at all it says that OpenSmash is open, and no more than that");
        check(Try(_ => new(false, launcher), comes: false) is { GoesOn: false, Said: open, Waited: 0 } && Try(_ => new(true, game), comes: false) is { GoesOn: false, Said: both }, "a window that does not come to the front is no silent end either");
        var opening = Try(waited => waited < 2000 ? default : new(false, launcher));
        check(opening is { GoesOn: false, Said: "", Waited: 2000 } && opening.Front.SequenceEqual([launcher]), "OpenSmash opened twice in a row: the second waits for the first one's window");
        check(Try(_ => new(true, IntPtr.Zero), waited => waited >= 1000) is { GoesOn: true, Said: "", Waited: 1000 }, "a launcher that closes in that time makes room for the new one");

        check(WindowsStart.Boxes(null, true) && WindowsStart.Boxes("1", true) && !WindowsStart.Boxes("0", true) && !WindowsStart.Boxes(null, false), "a test's start, which says OPENSMASH_START_BOX=0, never waits for somebody to close a box; a player's starter gets one");
        string one = Path.Combine(root, "settings"), usual = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "OpenSmash");
        check(WindowsStart.OwnName(null) == "" && WindowsStart.OwnName("") == "" && WindowsStart.OwnName(usual) == "", "the player's launcher keeps the lock's name, which OpenSmash.Launcher and the game know");
        check(WindowsStart.OwnName(one).Length == 17 && WindowsStart.OwnName(one) == WindowsStart.OwnName(one + Path.DirectorySeparatorChar) && WindowsStart.OwnName(one) != WindowsStart.OwnName(one + "2"), "a launcher with a settings folder of its own is one of its own");
        string was = OpenSmash.Launcher.UiLocale.Preference;
        try
        {
            foreach (string code in new[] { "de", "es", "fr", "ja", "ko", "zh-CN" })
            {
                OpenSmash.Launcher.UiLocale.Select(code);
                check(OpenSmash.Launcher.UiLocale.Text(open) != open && OpenSmash.Launcher.UiLocale.Text(WindowsStart.BehindGame) != WindowsStart.BehindGame, "said in the launcher's language: " + code);
            }
        }
        finally { OpenSmash.Launcher.UiLocale.Select(was); }
    }
}
