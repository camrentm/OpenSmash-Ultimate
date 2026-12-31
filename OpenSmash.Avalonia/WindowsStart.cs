// What a start on Windows does before there is a window, as OpenSmash.exe (OpenSmash.Launcher/Program.cs) does it: one
// launcher at a time, the install that is already on this PC, and --play (the OpenSmash-Ultimate shortcut) without a window.
using System.Diagnostics;
using System.IO.MemoryMappedFiles;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text;
using OpenSmash.Core;

namespace OpenSmash;

static class WindowsStart
{
    // (OpenSmash.exe's own name: the two launchers write the same settings and start the same installer)
    const string InstanceName = "OpenSmashLauncher";
    static Mutex? s_instance;

    /// <summary>What sets a launcher with a settings folder of its own (OPENSMASH_SETTINGS_DIR, as the tests have it) apart from the player's:
    /// both can be open, and neither finds the other. In one project folder they still keep out of each other's way: setup.lock (OneSetup.cs)
    /// and the installer's update.lock lie there. tests/test_avalonia_windows.py works the same name out.</summary>
    internal static string OwnName(string? settings)
    {
        if (string.IsNullOrEmpty(settings)) return "";
        static string Plain(string folder) => Path.TrimEndingDirectorySeparator(Path.GetFullPath(folder)).ToLowerInvariant();
        string folder = Plain(settings), usual = Plain(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "OpenSmash"));
        return folder == usual ? "" : "-" + Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(folder)))[..16];
    }
    static readonly string s_own = OwnName(Environment.GetEnvironmentVariable("OPENSMASH_SETTINGS_DIR"));

    // What the launcher that is open says to a second start: its process, whether it is hidden behind a game, and that game's process.
    // Gone with it. (Local: a launcher in another user's session has no window that could be shown here.)
    static readonly string s_wordName = "Local\\" + InstanceName + "-open" + s_own;
    const int WordSize = 12;
    static MemoryMappedFile? s_wordFile; static MemoryMappedViewAccessor? s_word;
    static void SayOpen()
    {
        if (!OperatingSystem.IsWindows()) return;
        try
        {
            s_wordFile = MemoryMappedFile.CreateOrOpen(s_wordName, WordSize); s_word = s_wordFile.CreateViewAccessor(0, WordSize);
            s_word.Write(4, 0); s_word.Write(8, 0); s_word.Write(0, Environment.ProcessId);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { s_word = null; }   // (a second start then looks for the window by the program's name)
    }
    /// <summary>this launcher's window went behind a game, or came back</summary>
    internal static void SayBehind(bool behind) => s_word?.Write(4, behind ? 1 : 0);
    /// <summary>the game it started</summary>
    internal static void SayGame(int process) => s_word?.Write(8, process);
    static (int Process, bool Behind, int Game)? OpenSays()
    {
        if (!OperatingSystem.IsWindows()) return null;
        try
        {
            using var file = MemoryMappedFile.OpenExisting(s_wordName, MemoryMappedFileRights.Read); using var word = file.CreateViewAccessor(0, WordSize, MemoryMappedFileAccess.Read);
            return word.ReadInt32(0) is > 0 and int process ? (process, word.ReadInt32(4) != 0, word.ReadInt32(8)) : null;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { return null; }
    }

    /// <summary>the arguments with the folder to open, or null when this start ends here (another launcher is open)</summary>
    public static string[]? Begin(string[] args)
    {
        bool follows = args.Contains("--updated") || args.Contains("--handoff");
        if (!GoesOn(() => { bool wait = follows; follows = false; return TakeInstance(wait); }, LookAtOpen, ToFront, text => Say(text, args), () => Thread.Sleep(Pause))) return null;
        SayOpen();
        return TakeOver(args, AppContext.BaseDirectory) is { } go ? WithInstall(go, AppContext.BaseDirectory) : null;
    }

    /// <summary>(0.6.4) a test version started from Downloads: asked whether the install on this PC becomes the test version - its
    /// launcher too - or a new one is made (Updater.TakesOver). A git checkout: opened as before. null: this start ends here.</summary>
    static string[]? TakeOver(string[] args, string launcherDirectory)
    {
        if (args.Contains("--project") || args.Contains("--first-run") || Project.AtLauncherLocation(launcherDirectory) != null) return args;
        if (FindInstall(launcherDirectory) is not { } found || Directory.Exists(Path.Combine(found, ".git"))
            || !Updater.TakesOver(Updater.Current, Updater.LauncherVersion(found))) return args;
        OpenSmash.Launcher.UiLocale.Initialize(found);
        int answer = MessageBox(IntPtr.Zero, OpenSmash.Launcher.UiLocale.Format("This is OpenSmash {0}, a test version. OpenSmash is already in {1}.\n\nYes: update that OpenSmash to the test version. Its save, settings and mods stay.\nNo: leave it as it is and make a new install in another folder.", Updater.Current, found),
            "OpenSmash", 0x3 | 0x20 | 0x10000);   // (Yes, No, Cancel; a question; in front)
        if (answer == 7) return [.. args, "--first-run"];
        if (answer != 6) return null;
        bool put = false;
        try
        {
            Updater.PutLauncher(found, Environment.ProcessPath!);
            put = true;
            s_word?.Dispose(); s_wordFile?.Dispose(); s_word = null;
            s_instance?.ReleaseMutex(); s_instance?.Dispose(); s_instance = null;
            using var next = Process.Start(new ProcessStartInfo(Path.Combine(found, "OpenSmash.exe")) { WorkingDirectory = found, UseShellExecute = true });
        }
        catch (Exception error)
        {
            if (put) Updater.RestoreOld(Path.Combine(found, "OpenSmash.exe"));   // (Windows did not let the new one start)
            MessageBox(IntPtr.Zero, OpenSmash.Launcher.UiLocale.Format("The test version could not be put in {0}: {1}\n\nClose OpenSmash there and try again. Nothing was changed.", found, error.Message), "OpenSmash", 0x30 | 0x10000);
        }
        return null;
    }

    /// <summary>no folder given and none around the program: the one a launcher on this PC set up before</summary>
    internal static string[] WithInstall(string[] args, string launcherDirectory) =>
        !args.Contains("--project") && !args.Contains("--first-run") && FindInstall(launcherDirectory) is { } root
            ? [.. args, "--project", root] : args;

    internal static string? FindInstall(string launcherDirectory)
    {
        if (Project.AtLauncherLocation(launcherDirectory) is { } here) return here;
        string remembered = InstallFolder.Remembered();
        return remembered.Length > 0 && Project.IsProject(remembered) ? remembered : null;
    }

    static bool TakeInstance(bool wait)
    {
        try
        {
            s_instance = new Mutex(true, "Global\\" + InstanceName + s_own, out bool first);
            if (first) return true;
            // (it can be there and nobody's: another start has just looked at it. After --updated or --handoff the launcher it takes over from is still closing)
            try { if (s_instance.WaitOne(TimeSpan.FromSeconds(wait ? 20 : 0))) return true; } catch (AbandonedMutexException) { return true; }
            s_instance.Dispose(); s_instance = null;
            return false;
        }
        catch (UnauthorizedAccessException) { return false; }   // (one run as administrator holds it)
    }

    // ---- a second start

    /// <summary>the launcher that is open, as a second start finds it: hidden behind a game or not, and the window that can be shown (its own, or that game's)</summary>
    internal readonly record struct Open(bool Behind, IntPtr Window);
    internal const string OpenAlready = "OpenSmash is already open.", BehindGame = "It is running behind the game. Close the game, then open OpenSmash again.";
    // How long nothing is said, in milliseconds. One that was just started has no window yet, and one that closes soon makes room. Behind a
    // game there is only the second to wait for: closing that game may close the launcher too.
    internal const int Pause = 100, Patience = 8000, PatienceBehind = 3000;

    /// <summary>What a second start does: brings the open launcher's window to the front, or the game's it is hidden behind, and says it in
    /// words where there is neither. true: the other one has closed meanwhile, this start goes on.</summary>
    internal static bool GoesOn(Func<bool> take, Func<Open> look, Func<IntPtr, bool> toFront, Action<string[]> say, Action pause)
    {
        for (int waited = 0; ; waited += Pause)
        {
            if (take()) return true;
            var open = look();
            if (open.Window != IntPtr.Zero) { if (toFront(open.Window)) return false; }
            else if (waited < (open.Behind ? PatienceBehind : Patience)) { pause(); continue; }
            say(open.Behind ? [OpenAlready, BehindGame] : [OpenAlready]); return false;
        }
    }

    static Open LookAtOpen()
    {
        if (OpenSays() is { } said) return new(said.Behind, InReach(said.Behind ? GameLaunch.GameWindow(said.Game) : WindowOf(said.Process)));
        if (s_own != "") return default;   // (the player's own launcher is not the one that is meant)
        // (one from before it said anything, or OpenSmash.Launcher)
        foreach (string name in new[] { "OpenSmash.Avalonia", "OpenSmash" })
            foreach (var process in Process.GetProcessesByName(name))
                using (process)
                    if (process.Id != Environment.ProcessId && InReach(WindowOf(process.Id)) is var window && window != IntPtr.Zero) return new(false, window);
        return default;
    }
    static IntPtr WindowOf(int id)
    {
        try { using var process = Process.GetProcessById(id); return process.MainWindowHandle; }
        catch (Exception e) when (e is ArgumentException or InvalidOperationException) { return IntPtr.Zero; }   // (it has just ended)
    }
    // (a test puts a window where no screen is: in front there it would still not be seen)
    static IntPtr InReach(IntPtr window) => window != IntPtr.Zero && (IsIconic(window) || MonitorFromWindow(window, 0) != IntPtr.Zero) ? window : IntPtr.Zero;
    static bool ToFront(IntPtr window)
    {
        if (IsIconic(window)) ShowWindow(window, 9);
        return SetForegroundWindow(window);
    }

    /// <summary>no box where nobody is there to close it: without a desktop, or in a test's start, which says so with
    /// OPENSMASH_START_BOX=0. A settings folder of its own or switched-off reports do not say that: a player's starter has them too.</summary>
    internal static bool Boxes(string? asked, bool desktop) => asked?.Trim() != "0" && desktop;
    static void Say(string[] text, string[] args)
    {
        if (!Boxes(Environment.GetEnvironmentVariable("OPENSMASH_START_BOX"), Environment.UserInteractive)) { Console.Error.WriteLine(string.Join(" ", text)); return; }
        int at = Array.IndexOf(args, "--project");
        if ((at >= 0 && at + 1 < args.Length ? args[at + 1] : FindInstall(AppContext.BaseDirectory)) is { } root) OpenSmash.Launcher.UiLocale.Initialize(root);
        else OpenSmash.Launcher.UiLocale.Select(null);
        MessageBox(IntPtr.Zero, string.Join("\n\n", text.Select(OpenSmash.Launcher.UiLocale.Text)), "OpenSmash", 0x40 | 0x10000);   // (OK; for information; in front)
    }

    /// <summary>--play: the game straight away, no window, until it ends. false: not built here, or HDR is to be left first, so the window opens.</summary>
    public static bool Play(string[] args)
    {
        if (!args.Contains("--play")) return false;
        int at = Array.IndexOf(args, "--project");
        string? root = at >= 0 && at + 1 < args.Length ? args[at + 1] : FindInstall(AppContext.BaseDirectory);
        if (root == null || !Project.IsProject(root)) return false;
        var project = new Project(root, DesktopPlatform.Windows);
        if (!project.IsBuilt) return false;
        if (new HdrInstall(root).MustLeave) return false;   // (HDR played last: the window opens and presses Play itself, which leaves HDR first or says why it can't: MainWindow.Hdr.cs)
        try { if (GameSource.Missing(root).Any(file => !File.Exists(file))) return false; }   // (the window asks where the game's file is now: MainWindow.GameSource.cs)
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { }
        PlayAsync(project).GetAwaiter().GetResult();
        return true;
    }

    static async Task PlayAsync(Project project)
    {
        OnlineSettings.EnsureLine(project.ConfigFile("online_server.txt"));
        OnlinePass? pass = null;
        IReadOnlyDictionary<string, string>? ticket = null;
        try
        {
            var account = new Account(project.Root);
            if (account.Service.Configured && await account.ResumeAsync())
            {
                pass = new OnlinePass(account, project.Root);
                if (await pass.WriteAsync()) { ticket = new Dictionary<string, string> { ["SSBU_ONLINE_TICKET_FILE"] = pass.File }; pass.KeepFresh(); }
            }
        }
        catch (Exception error) { Updater.Log(project.Root, "--play: no lobby ticket: " + error.Message); }   // (it plays offline)
        if (BetaReport.GameEnvironment(project.Root) is { } beta)
        {   // (a pre-release: fight by fight; MainWindow.BetaData.cs)
            if (ticket != null) foreach (var entry in ticket) beta[entry.Key] = entry.Value;
            ticket = beta;
        }
        try { await GameLaunch.Monitor(Commands.Play(project, true) with { Environment = ticket }, MainWindow.GameLog(project), () => { }); }
        catch (Exception error) { Updater.Log(project.Root, "--play: " + error.Message); }
        finally { pass?.Dispose(); }
    }

    [DllImport("user32.dll", EntryPoint = "MessageBoxW", CharSet = CharSet.Unicode)] static extern int MessageBox(IntPtr window, string text, string title, uint kind);
    [DllImport("user32.dll")] static extern IntPtr MonitorFromWindow(IntPtr window, uint otherwise);
    [DllImport("user32.dll")] [return: MarshalAs(UnmanagedType.Bool)] static extern bool IsIconic(IntPtr window);
    [DllImport("user32.dll")] [return: MarshalAs(UnmanagedType.Bool)] static extern bool ShowWindow(IntPtr window, int command);
    [DllImport("user32.dll")] [return: MarshalAs(UnmanagedType.Bool)] static extern bool SetForegroundWindow(IntPtr window);
}
