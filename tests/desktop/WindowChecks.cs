using System.Reflection;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Input;
using OpenSmash;
using OpenSmash.Core;
using OpenSmash.Visuals;

// The window itself: it opens as large as it was closed, the mouse's back button goes back, and the wheel leaves the
// page under a question box alone.
static class WindowChecks
{
    static void Check(bool ok, string message) { if (!ok) throw new Exception("FAIL " + message); Console.WriteLine("PASS " + message); }

    public static void Run(string temporary)
    {
        string root = Path.Combine(temporary, "window-checks");
        foreach (string d in new[] { "tools", "runtime", "build", "mods", "config" }) Directory.CreateDirectory(Path.Combine(root, d));
        File.WriteAllText(Path.Combine(root, "tools", "os_mods.py"), "");
        var project = new Project(root, Project.CurrentPlatform); string ini = project.ConfigFile("launcher.ini");
        Directory.CreateDirectory(Path.GetDirectoryName(project.GameExecutable)!); File.WriteAllText(project.GameExecutable, "");
        static void Jobs() => Avalonia.Threading.Dispatcher.UIThread.RunJobs();
        MainWindow Open() { var w = new MainWindow([], root, enableBackgroundActions: false); w.Show(); Jobs(); return w; }

        var window = Open(); double usual = window.Width; window.Close();
        Check(!File.Exists(ini) || !File.ReadAllText(ini).Contains("window_"), "window: a size nobody chose is not kept");
        window = Open(); window.Width = 960; window.Height = 540; Jobs(); window.Close();
        window = Open(); Check(usual != 960 && window.Width == 960 && window.Height == 540, $"window: it opens as large as it was closed: {window.Width} x {window.Height}");
        window.WindowState = WindowState.Maximized; Jobs(); window.Close();
        window = Open(); Check(window.WindowState == WindowState.Maximized && IniFile.Value(ini, "opensmash", "window_width") == "960", "window: closed maximized, it opens maximized and still knows its size: " + window.WindowState + " " + IniFile.Value(ini, "opensmash", "window_width"));
        window.WindowState = WindowState.Normal; Jobs(); window.Close();
        IniFile.Set(ini, "opensmash", "window_width", "99999");
        window = Open(); var area = window.Screens.Primary!.WorkingArea;
        Check(window.WindowState == WindowState.Normal && window.Width <= area.Width && window.Height <= area.Height, $"window: a size from a larger screen is fitted to this one: {window.Width} x {window.Height}");
        window.Width = 1280; window.Height = 720; Jobs();

        var s = window.Surface; s.FrozenTime = 50;
        void Frame() { s.FrozenTime += 5; s.InvalidateVisual(); Jobs(); using (window.CaptureRenderedFrame()) { } }
        void Back() { window.MouseDown(new Point(640, 400), MouseButton.XButton1); window.MouseUp(new Point(640, 400), MouseButton.XButton1); Frame(); }
        float Value(string field) => (float)typeof(ClassicSurface).GetField(field, BindingFlags.Instance | BindingFlags.NonPublic)!.GetValue(s)!;
        float Scrolled() => Value("_settingsScroll");
        s.Navigate("settings"); Frame();
        s.Confirm("Question", "Text", () => { }); Frame(); Back();
        Check(!s.HasPrompt && s.CurrentView == "settings", "window: the mouse's back button closes the question first");
        Back(); Check(s.CurrentView == "play", "window: then it leaves the page: " + s.CurrentView);
        s.Navigate("settings"); for (int tab = 0; tab < 8; tab++) { s.Activate("tab:" + tab); Frame(); if (Value("_settingsMaxScroll") > 0) break; }
        window.MouseWheel(new Point(900, 400), new Vector(0, -2)); Frame(); float at = Scrolled();
        Check(at > 0, "window: the wheel scrolls Settings");
        s.Confirm("Question", "Text", () => { }); Frame(); window.MouseWheel(new Point(900, 400), new Vector(0, -2)); Frame();
        Check(Scrolled() == at, "window: under a question the page stays where it is"); window.Close();
    }
}
