using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using OpenSmash.Launcher;

namespace OpenSmash;

// macOS: the bar at the top of the screen. Hide, Quit and their keys come from Avalonia, which without a menu of the program's own puts
// "About Avalonia" above them. Settings (Command+,) stands there, and the window has its Minimize (Command+M) and Close (Command+W).
public sealed partial class MainWindow
{
    void InitializeMacMenu()
    {
        if (!OperatingSystem.IsMacOS() || Application.Current is not { } app) return;
        List<(NativeMenuItem Item, string Text)> named = [];
        NativeMenuItem Item(string text, Key key, Action act)
        {
            var item = new NativeMenuItem { Gesture = new KeyGesture(key, KeyModifiers.Meta) }; item.Click += (_, _) => act();
            named.Add((item, text)); return item;
        }
        var window = new NativeMenuItem { Menu = [Item("Minimize", Key.M, MinimizeWindow), Item("Close", Key.W, Close)] };
        named.Add((window, "Window"));
        NativeMenu.SetMenu(app, [Item("Settings", Key.OemComma, () => { if (!Surface.IsInstaller && !Surface.HasPrompt && !Surface.StartingGame && !Surface.GameRunning) Surface.Navigate("settings"); })]);
        NativeMenu.SetMenu(this, [window]);
        void Name() { foreach (var (item, text) in named) item.Header = UiLocale.Text(text); }
        Name(); UiLocale.Changed += Name; Closed += (_, _) => UiLocale.Changed -= Name;
    }
}
