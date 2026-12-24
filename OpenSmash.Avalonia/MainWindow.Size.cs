using System.Globalization;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Threading;
using OpenSmash.Core;

namespace OpenSmash;

// The window opens as it was closed: as large, and maximized or not (config/launcher.ini). Always in the middle of the
// main screen, and never larger than fits there: the screen may be another one than last time. On a small screen (a handheld,
// a small laptop) it opens maximized until the player chooses otherwise: every bit of the page's text counts there.
public sealed partial class MainWindow
{
    double _sizeToKeep, _openedSize;   // (the width when not maximized: the height follows, KeepAspect)
    WindowState _stateToKeep = WindowState.Normal;   // (the last one but minimized)
    bool _openedMaximized;

    void OpenAtSize()
    {
        var (width, maximized) = KeptSize();
        if (Screens.Primary is { } screen)
        {
            int h = Math.Min((int)(screen.WorkingArea.Height * .88), (int)(810 * screen.Scaling)), w = (int)(h * 16d / 9);
            if (width > 0) { w = (int)(width * screen.Scaling); h = (int)(w * 9d / 16); }
            if (h > screen.WorkingArea.Height) { h = screen.WorkingArea.Height; w = (int)(h * 16d / 9); }
            int widest = (int)(screen.WorkingArea.Width * (width > 0 ? 1 : .94));
            if (w > widest) { w = widest; h = (int)(w * 9d / 16); }
            Width = w / screen.Scaling; Height = h / screen.Scaling;
            Position = new PixelPoint(screen.WorkingArea.X + (screen.WorkingArea.Width - w) / 2, screen.WorkingArea.Y + (screen.WorkingArea.Height - h) / 2);
        }
        _sizeToKeep = _openedSize = Width;
        maximized ??= width <= 0 && Screens.Primary is { } main && Small(main.Bounds.Size, main.Scaling);
        _openedMaximized = maximized.Value;
        if (_openedMaximized) WindowState = _stateToKeep = WindowState.Maximized;
        // Looked at a moment later: while it is being maximized, the size may change before the state does.
        Resized += (_, _) => Dispatcher.UIThread.Post(NoteSize, DispatcherPriority.Background);
        PropertyChanged += (_, e) => { if (e.Property == WindowStateProperty) Dispatcher.UIThread.Post(NoteSize, DispatcherPriority.Background); };
    }

    /// <summary>800 lines or fewer, or so much scaling that no more than 640 are left: a window with a margin round it would be hard to read</summary>
    internal static bool Small(PixelSize screen, double scaling) => screen.Height <= 800 || screen.Height / scaling <= 640;

    void NoteSize()
    {
        if (_closed || !IsVisible || WindowState == WindowState.Minimized) return;
        _stateToKeep = WindowState;
        if (WindowState == WindowState.Normal) _sizeToKeep = ClientSize.Width;
    }

    // (Maximized: null as long as the player has not chosen)
    (double Width, bool? Maximized) KeptSize()
    {
        if (_project == null) return (0, null);
        string file = _project.ConfigFile("launcher.ini");
        try
        {
            double.TryParse(IniFile.Value(file, "opensmash", "window_width"), NumberStyles.Float, CultureInfo.InvariantCulture, out double width);
            return (width >= MinWidth && double.IsFinite(width) ? width : 0, IniFile.Value(file, "opensmash", "window_maximized") switch { "on" => true, "off" => false, _ => null });
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException) { return (0, null); }   // (another program holds it: neither opening nor closing waits for that)
    }

    void KeepSize()
    {
        if (_project == null || _sizeToKeep <= 0) return;
        bool maximized = _stateToKeep == WindowState.Maximized, resized = Math.Abs(_sizeToKeep - _openedSize) > 1;
        // Only what the player changed: a size nobody chose goes on following the screen.
        if (!resized && maximized == _openedMaximized) return;
        string file = _project.ConfigFile("launcher.ini");
        try
        {
            if (resized) IniFile.Set(file, "opensmash", "window_width", Math.Round(_sizeToKeep).ToString(CultureInfo.InvariantCulture));
            IniFile.Set(file, "opensmash", "window_maximized", maximized ? "on" : "off");
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException) { }   // (then it opens as it did before)
    }
}
