using System.Reflection;
using Avalonia.Headless;
using Avalonia.Input;
using OpenSmash;
using OpenSmash.Core;
using OpenSmash.Visuals;

// One sound for each press, the right one, at the moment of the press, and no jumps on the way (Visuals/MenuSounds.cs, NewsArtwork.cs, PlayArtwork.cs).
static class MenuFeelChecks
{
    const BindingFlags Any = BindingFlags.Instance | BindingFlags.NonPublic;
    static void Check(bool ok, string what) { if (!ok) throw new Exception("FAIL " + what); Console.WriteLine("PASS " + what); }

    public static void Run(string temporary)
    {
        string root = Path.Combine(temporary, "menu-feel-checks");
        foreach (string d in new[] { "tools", "runtime", "build" }) Directory.CreateDirectory(Path.Combine(root, d));
        File.WriteAllText(Path.Combine(root, "tools", "os_mods.py"), "");
        string game = new Project(root, Project.CurrentPlatform).GameExecutable; Directory.CreateDirectory(Path.GetDirectoryName(game)!); File.WriteAllText(game, "");
        var window = new MainWindow([], root, enableBackgroundActions: false) { Width = 1280, Height = 720 };
        window.Show();
        var s = window.Surface; var heard = new List<MenuSound>();
        s.FrozenTime = 50; s.WipeWhenFrozen = true; MenuSounds.Heard = heard.Add;
        object? Get(string field) => typeof(ClassicSurface).GetField(field, Any)!.GetValue(s);
        void Frame(double later = 1 / 60.0) { s.FrozenTime += later; s.InvalidateVisual(); using (window.CaptureRenderedFrame()) { } }
        void Settle() { for (int i = 0; i < 4; i++) Frame(.5); }
        // what is heard from a press until everything stands still again
        void Heard(string what, Action press, params MenuSound[] want)
        {
            Settle(); heard.Clear(); press(); for (int i = 0; i < 8; i++) Frame(); Settle();
            Check(heard.SequenceEqual(want), $"{what}: {(want.Length == 0 ? "nothing" : string.Join(", ", want))} is heard" + (heard.SequenceEqual(want) ? "" : " (" + string.Join(", ", heard) + ")"));
        }
        void Press(Key key) => s.RaiseEvent(new KeyEventArgs { RoutedEvent = InputElement.KeyDownEvent, Key = key, Source = s });
        byte[] Look()
        {
            using var spots = ((WindowFrame)Get("_frame")!).Pixels.Lock();
            var all = new byte[spots.RowBytes * spots.Size.Height]; System.Runtime.InteropServices.Marshal.Copy(spots.Address, all, 0, all.Length); return all;
        }
        static double Apart(byte[] a, byte[] b) { long n = 0; for (int i = 0; i < a.Length; i += 4) n += Math.Abs(a[i] - b[i]) + Math.Abs(a[i + 1] - b[i + 1]) + Math.Abs(a[i + 2] - b[i + 2]); return n / (a.Length * .75); }
        double[] Steps(Action press, int frames)
        {
            Settle(); var before = Look(); press(); var steps = new double[frames];
            for (int i = 0; i < frames; i++) { Frame(); var now = Look(); steps[i] = Apart(before, now); before = now; }
            return steps;
        }
        try
        {
            s.Navigate("play");
            Heard("the page that is open already", () => s.Activate("nav:play"));
            Heard("another page", () => s.Activate("nav:mods"), MenuSound.Page);
            s.Confirm("A question", "With two answers.", () => { });
            Heard("beside a question's answers", () => Press(Key.PageUp));
            Heard("the first arrow, which shows what is selected", () => Press(Key.Up), MenuSound.Move);
            Heard("no answer above", () => Press(Key.Up), MenuSound.Edge);
            Heard("no answer above, again", () => { for (int i = 0; i < 5; i++) { Press(Key.Up); Frame(.3); } });
            Heard("to the other answer and its end", () => { foreach (var key in new[] { Key.Right, Key.Left, Key.Up }) { Press(key); Frame(); Frame(.3); } }, MenuSound.Move, MenuSound.Move, MenuSound.Edge);
            Heard("a question left with Escape", () => Press(Key.Escape), MenuSound.Back);
            s.Confirm("A question", "With two answers.", () => { });
            Heard("No", () => s.Activate("modal:no"), MenuSound.Back);
            s.Confirm("A question", "With two answers.", () => { });
            Heard("Yes", () => s.Activate("modal:yes"), MenuSound.Choose);
            Heard("Join without a whole code", () => typeof(ClassicSurface).GetMethod("RoomGo", Any)!.Invoke(s, null), MenuSound.Bump);

            s.Navigate("settings"); Settle(); var tabs = (Array)Get("_settingsTabs")!; var open = typeof(ClassicSurface).GetMethods(Any).First(m => m.Name == "OpenSettingsPage" && m.GetParameters().Length == 1);
            Check(tabs.Length > 7, "Settings has its pages of buttons");
            foreach (int page in new[] { 5, 6, 7 })   // Update, DLC, Storage
            {
                open.Invoke(s, [page]); Settle(); Press(Key.Right); Settle();   // (from the categories to the page)
                Heard("Settings page " + page + ", back to the categories", () => Press(Key.Left), MenuSound.Move);
                Heard("Settings page " + page + ", its first button", () => Press(Key.Right), MenuSound.Move);
            }

            open.Invoke(s, [6]); Settle(); Press(Key.Right); Settle(); var lit = Look(); Frame(3); var later = Look();
            Check(Apart(lit, later) < 1, "a chosen button does not light up again when the page is painted after a rest");

            s.SetNews(Enumerable.Range(0, 3).Select(i => new Notice { Id = "feel-" + i, Title = "Post " + i, Text = "Some text." }).ToList());
            s.Navigate("news"); Settle();
            Heard("a post opened with Enter", () => Press(Key.Enter), MenuSound.Choose);
            Heard("a post left with Escape", () => Press(Key.Escape), MenuSound.Back);
            s.Activate("news:0"); Settle(); var way = Steps(() => Press(Key.Escape), 30);
            Check(way.Skip(12).Max() < 1.5 && way.Take(6).All(d => d > .5), "a closing post moves at once and comes to rest without a jump (" + string.Join(" ", way.Select(d => d.ToString("0.0"))) + ")");

            s.Navigate("play"); Settle(); s.OpenPlayMenu("mods"); Settle(); int black = 0;
            Settle(); s.Activate("nav:play"); for (int i = 0; i < 30; i++) { Frame(); var look = Look(); long sum = 0; for (int k = 0; k < look.Length; k += 4) sum += look[k] + look[k + 1] + look[k + 2]; if (sum / (look.Length * .75) < 40) black++; }
            Settle(); Check((string)Get("_playOpen")! == "" && black == 0, "Play pressed in one of its menus flies back out, without a black frame");
            Check(Steps(() => s.Activate("nav:play"), 20).Max() < 6, "Play pressed on Play leaves the panels where they are");
        }
        finally { MenuSounds.Heard = null; window.Close(); }
    }
}
