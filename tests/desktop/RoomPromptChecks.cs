using System.Net;
using System.Net.Sockets;
using System.Reflection;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Input;
using Avalonia.Threading;
using OpenSmash;
using OpenSmash.Core;
using OpenSmash.Visuals;

// The private room's box (Visuals/RoomPrompt.cs, MainWindow.HostJoin.cs), by mouse and by keys, up to the start of the game.
static class RoomPromptChecks
{
    const BindingFlags Any = BindingFlags.Instance | BindingFlags.NonPublic;
    static void Check(bool ok, string what) { if (!ok) throw new Exception("FAIL " + what); Console.WriteLine("PASS " + what); }

    // (runtime/room_code.h: the address and the port as ten digits of five bits)
    static string Code(int port)
    {
        ulong v = 127UL << 40 | 1UL << 16 | (uint)port; string code = "";
        for (int i = 9; i >= 0; i--) code += "0123456789ABCDEFGHJKMNPQRSTVWXYZ"[(int)(v >> (5 * i) & 31)];
        return code[..5] + "-" + code[5..];
    }

    public static void Run(string root, string? screenshotDir)
    {
        string home = Path.Combine(root, "roomprompt");
        foreach (string folder in new[] { "runtime", "tools", "mods", "config" }) Directory.CreateDirectory(Path.Combine(home, folder));
        File.WriteAllText(Path.Combine(home, "tools", "os_mods.py"), "");
        var project = new Project(home, Project.CurrentPlatform);
        Directory.CreateDirectory(Path.GetDirectoryName(project.GameExecutable)!); File.WriteAllText(project.GameExecutable, "synthetic fixture");
        string language = OpenSmash.Launcher.UiLocale.Language;
        var window = new MainWindow([], home, enableBackgroundActions: false);
        window.Show(); window.Width = 1280; window.Height = 720;
        var surface = window.Surface; surface.FrozenTime = 10;
        T Get<T>(string field) => (T)typeof(ClassicSurface).GetField(field, Any)!.GetValue(surface)!;
        var hits = Get<List<(string Id, System.Drawing.RectangleF R)>>("_hits");
        void Frame(string? name = null)
        {
            for (int i = 0; i < 2; i++) { Dispatcher.UIThread.RunJobs(); surface.FrozenTime += 5; surface.InvalidateVisual(); window.CaptureRenderedFrame()?.Dispose(); }
            using var frame = window.CaptureRenderedFrame();
            if (screenshotDir != null && name != null) frame!.Save(Path.Combine(screenshotDir, name + ".png"));
        }
        void Until(Func<bool> done, string what)
        {
            var end = DateTime.UtcNow.AddSeconds(20);
            while (!done()) { Dispatcher.UIThread.RunJobs(); if (DateTime.UtcNow > end) throw new TimeoutException(what); Thread.Sleep(5); }
            Frame();
        }
        void Key(PhysicalKey key) { window.KeyPressQwerty(key, RawInputModifiers.None); window.KeyReleaseQwerty(key, RawInputModifiers.None); Frame(); }
        void Click(string id)
        {
            var r = hits.Last(h => h.Id == id).R; var at = new Avalonia.Point(r.X + r.Width / 2, r.Y + r.Height / 2);
            window.MouseMove(at); window.MouseDown(at, MouseButton.Left); window.MouseUp(at, MouseButton.Left); Frame();
        }
        TextBox Field() => Get<TextBox>("_roomCode");
        Task Open(bool mods) { var t = (Task)typeof(MainWindow).GetMethod("HostJoin", Any)!.Invoke(window, [mods, false])!; Frame(); return t; }

        Frame();
        var asked = Open(false); Frame("room-box");
        Check(surface.HasPrompt && Field().IsVisible && hits.Exists(h => h.Id == "proom:host"), "room box: it opens in the launcher, with a field for the code");
        Click("proom:join");
        Check(Get<bool>("_roomAskWrong") && surface.RoomAsking, "room box: Join a room without a code says what a code looks like"); Frame("room-box-wrong");
        Click("proom:code"); window.KeyTextInput("a"); Frame();
        Check(Field().IsFocused && Field().Text == "a" && !Get<bool>("_roomAskWrong"), "room box: typing takes the complaint away");
        Key(PhysicalKey.ArrowUp);
        Check(Get<string>("_hover") == "proom:host" && !Field().IsFocused, "room box: Up goes from the field to Host a room"); Frame("room-box-keys");
        Key(PhysicalKey.ArrowDown);
        while (Get<string>("_hover") is "proom:paste" or "proom:join") Key(PhysicalKey.ArrowLeft);
        Check(Field().IsFocused, "room box: and the arrows go back to it");
        Key(PhysicalKey.Escape); Until(() => asked.IsCompleted, "closing");
        Check(!surface.HasPrompt && !Field().IsVisible && surface.PrivatePlay == null, "room box: Escape closes it and starts nothing");

        // a host that does not answer: a question, and Back leads to the box again
        using var host = new UdpClient(new IPEndPoint(IPAddress.Loopback, 0));
        string code = Code(((IPEndPoint)host.Client.LocalEndPoint!).Port);
        Check(OnlineSettings.IsRoomCode(code), "room box: the made-up code is one");
        asked = Open(true); Field().Text = code.ToLowerInvariant(); Field().Focus(); Frame("room-box-mods");
        Key(PhysicalKey.Enter);
        Check(Get<bool>("_roomAskBusy") && !hits.Exists(h => h.Id == "proom:join"), "room box: nothing can be pressed twice while the host is asked"); Frame("room-box-asking");
        Until(() => typeof(ClassicSurface).GetField("_modal", Any)!.GetValue(surface) != null, "the host's silence");
        Check(!Field().IsVisible && !hits.Exists(h => h.Id.StartsWith("proom:")), "room box: it steps aside for the question"); Frame("room-box-silent");
        Click("modal:no"); Until(() => !Get<bool>("_roomAskBusy"), "the box again");
        Check(surface.RoomAsking && Field().IsVisible && Field().Text == code.ToLowerInvariant(), "room box: Back leads to it, with the code");
        Click("proom:cancel"); Until(() => asked.IsCompleted, "Cancel");
        asked = Open(true);
        Check(Field().Text == code, "room box: the last code is there the next time");
        Key(PhysicalKey.Enter); Key(PhysicalKey.Escape); Until(() => asked.IsCompleted, "closing while asking");
        Check(!surface.HasPrompt && surface.PrivatePlay == null, "room box: closed while the host is asked, nothing starts");

        surface.RoomAskOpen("", false); var choice = surface.RoomChoice(); Frame(); Click("proom:host");
        Check(choice.IsCompleted && choice.Result is { Host: true }, "room box: Host a room"); surface.RoomAskClose();
        window.Close();
    }
}
