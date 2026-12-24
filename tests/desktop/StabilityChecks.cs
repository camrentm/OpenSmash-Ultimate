using System.Diagnostics;
using System.Reflection;
using Avalonia.Headless;
using Avalonia.Input;
using OpenSmash;
using OpenSmash.Core;
using OpenSmash.Launcher;
using OpenSmash.Visuals;

// What once ended the launcher or held it, one check for each. StressChecks.cs found them, and looks for more.
static class StabilityChecks
{
    const BindingFlags Any = BindingFlags.Instance | BindingFlags.NonPublic;
    static void Check(bool condition, string message) { if (!condition) throw new Exception("FAIL " + message); Console.WriteLine("PASS " + message); }

    public static void Run(string temporary)
    {
        string root = Path.Combine(temporary, "stability-checks");
        foreach (string d in new[] { "tools", "runtime", "build", "config" }) Directory.CreateDirectory(Path.Combine(root, d));
        File.WriteAllText(Path.Combine(root, "tools", "os_mods.py"), ""); File.WriteAllText(Path.Combine(root, "config", "version.ini"), "1");
        var project = new Project(root, Project.CurrentPlatform); Directory.CreateDirectory(Path.GetDirectoryName(project.GameExecutable)!); File.WriteAllText(project.GameExecutable, "");
        Presets(); Keyboard(Path.Combine(root, "keys.ini"));
        var window = new MainWindow([], root, enableBackgroundActions: false) { Width = 960, Height = 540 }; window.Show();
        var s = window.Surface; s.FrozenTime = 50; s.HdrSupported = s.ArenaSupported = true;
        void Frame() { s.FrozenTime += .6; s.InvalidateVisual(); using (window.CaptureRenderedFrame()) { } }
        try
        {
            // a screen turned upright, and one narrower still: every page is drawn
            s.SetNews([new Notice { Id = "a", Title = "Post", Text = "Text", Button = "Open the page", Url = "https://ssbuarena.com/" }, new Notice { Id = "b", Title = "Post", Text = "Text" }]);
            foreach (var (w, h) in new[] { (1080, 1920), (640, 1440), (400, 1500), (640, 360), (3000, 400) })
            {
                (window.Width, window.Height) = (w, h);
                foreach (string page in new[] { "play", "mods", "news", "settings", "remap", "profile", "presets", "rooms", "setup_modding", "setup" }) { s.Navigate(page); Frame(); Frame(); if (page == "news") { s.Activate("news:0"); Frame(); Frame(); } }
                Check(true, $"every page is drawn at {w}x{h}");
            }
            (window.Width, window.Height) = (960, 540);

            // a post without a space, as in Japanese
            var clock = Stopwatch.StartNew(); s.Navigate("news"); s.SetNews([new Notice { Id = "c", Title = "Post", Text = new string('漢', Notices.MaxText) }]); Frame(); s.Activate("news:0"); Frame(); Frame();
            Check(clock.Elapsed.TotalSeconds < 5, $"a long post without spaces is laid out at once ({clock.ElapsedMilliseconds} ms)");

            // a build's tool that writes something else than it should
            s.Navigate("setup"); s.BeginInstall();
            foreach (string line in new[] { "##ssbu []", "##ssbu 5", "##ssbu null", "##ssbu {\"ev\":\"plan\",\"steps\":[null,3,[],{\"id\":\"a\"}]}", "##ssbu {\"ev\":\"progress\",\"id\":\"a\",\"done\":\"x\",\"total\":0}" }) { s.ReceiveInstallLine(line); Frame(); }
            s.EndInstall(1); Check(true, "odd lines from a build are passed over"); s.SetProject(project);

            // a list whose choices have become fewer since one was pointed at
            s.Navigate("settings"); Frame(); s.ChangeSetting("window", "windowed");
            typeof(ClassicSurface).GetField("_openDropdownKey", Any)!.SetValue(s, "window"); typeof(ClassicSurface).GetField("_dropdownHoverIndex", Any)!.SetValue(s, 99); typeof(ClassicSurface).GetField("_sideColumn", Any)!.SetValue(s, false);
            s.RaiseEvent(new KeyEventArgs { RoutedEvent = InputElement.KeyDownEvent, Key = Key.Enter, Source = s });
            Check(s.GetSetting("window") == "windowed", "a choice that a list no longer has chooses nothing");
        }
        finally { window.Close(); }
    }

    static void Presets()
    {
        var task = Task.Run(() => { var p = new LaunchPresets(); for (int i = 0; i < 11; i++) p.Add(new string('w', LaunchPresets.MaxName), [], null); return p.Presets.Select(q => q.Name).ToArray(); });
        Check(task.Wait(5000) && task.Result.Distinct().Count() == 11 && task.Result.All(n => n.Length <= LaunchPresets.MaxName) && task.Result[10].EndsWith("w 11"), "a preset named like another, in the longest name there is, gets a number");
    }

    static void Keyboard(string ini)
    {
        File.WriteAllText(ini, "[keyboard]\nA = 0xffffffffff, , num\nB = f, 0x, f99\n");
        var map = new KeyMap(ini); Check(map.Keys("A").Length == 0 && map.Keys("B").SequenceEqual([(int)'F']), "keyboard settings with nothing between two commas are read");
    }
}
