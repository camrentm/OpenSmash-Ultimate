using System.Diagnostics;
using System.Reflection;
using Avalonia.Threading;
using OpenSmash;
using OpenSmash.Visuals;
using Place = OptionEdgeChecks.Place;

// --in-game-cost: what the page over a running match (entry 14) takes of the processor, beside the one over a pause (13), while
// a slider is held and while the cursor goes from row to row, with a game made up here that shows 60 frames a second (about 40 s).
// A measurement for a person to read, not a check: it has no limit to pass.
static class InGameCost
{
    public static void Run(string temporary)
    {
        using var p = new Place(temporary, "cost"); using var pages = GamePages.Create()!; using var memory = InGameChecks.Memory(pages, out var held); using var _ = held;
        memory.Write(GamePages.ValuesAt, 6); for (int i = 0; i < 6; i++) { memory.Write(GamePages.ValuesAt + 4 + 8 * i, 1); memory.Write(GamePages.ValuesAt + 8 + 8 * i, 1); }
        p.S.ActionRequested += a => { if (a.Split(':') is ["game", "value", var which, var to]) memory.Write(GamePages.ValuesAt + 4 + 8 * int.Parse(which), int.Parse(to) & 0xff); };
        p.S.GameRunning = true; p.S.GameBegins(); p.S.FrozenTime = null; p.S.WipeWhenFrozen = false; p.Window.Hide();   // (as beside a game: MainWindow.Play.cs)
        foreach (var (w, h) in new[] { (2560, 1440), (1920, 1080) }) foreach (int entry in new[] { 14, 13 })
        {
            p.S.TakeGameValues(pages); p.S.OpenInGame(w, h, 16 + entry, pages.PadSource);
            Scene("opened, untimed", 1, _ => { });
            var track = ((List<(string Id, System.Drawing.RectangleF R)>)p.Get("_hits")).Last(x => x.Id == "vol:game_music").R; int shown = memory.ReadInt32(8) & 3, high = memory.ReadInt32(20 + shown * 8); double wide = memory.ReadInt32(16 + shown * 8), y = (track.Y + track.Height / 2) / high;
            double X(int i) => (track.X + track.Width * (.5 + .4 * Math.Sin(i / 20.0))) / wide;
            p.S.MouseInGame(X(0), y, 0); p.S.MouseInGame(X(0), y, 1);
            Scene("a slider held and moved", 4, i => p.S.MouseInGame(X(i), y, 0)); p.S.MouseInGame(X(0), y, 2);
            Scene("the cursor from row to row", 4, i => { if (i % 12 == 0) { int key = i / 12 % 20 < 10 ? 0x28 : 0x26; p.S.KeyInGame(key, true, 0); p.S.KeyInGame(key, false, 0); } });
            Scene("5 s after the last key", 5, _ => { });
            p.S.CloseInGame();

            void Scene(string name, double seconds, Action<int> each)
            {
                var me = Process.GetCurrentProcess(); var took = new List<double>(); var clock = Stopwatch.StartNew(); var used = me.TotalProcessorTime;
                for (int i = 0; clock.Elapsed.TotalSeconds < seconds; i++)
                {
                    each(i); int painted = p.S.Painted; p.S.FrameInGame(w, h, pages); if (p.S.Painted != painted) took.Add(p.S.GamePaintTook); Dispatcher.UIThread.RunJobs();
                    double rest = (i + 1) / 60.0 - clock.Elapsed.TotalSeconds; if (rest > 0) Thread.Sleep(TimeSpan.FromSeconds(rest));
                }
                me.Refresh(); double whole = clock.Elapsed.TotalSeconds, part = (me.TotalProcessorTime - used).TotalSeconds / whole; took.Sort(); if (name.EndsWith("untimed")) return;
                int at = memory.ReadInt32(8) & 3;
                Console.WriteLine(FormattableString.Invariant($"window {w}x{h}, entry {entry}, picture {memory.ReadInt32(16 + at * 8)}x{memory.ReadInt32(20 + at * 8)}, {name,-27} {took.Count / whole,5:0.0} paints a second, middle {(took.Count == 0 ? 0 : took[took.Count / 2]),5:0.0} ms, slowest 5% {(took.Count == 0 ? 0 : took[took.Count * 95 / 100]),5:0.0} ms, {part * 100,4:0}% of a processor"));
            }
        }
        p.S.GameRunning = false; p.S.FrozenTime = 5;
    }
}
