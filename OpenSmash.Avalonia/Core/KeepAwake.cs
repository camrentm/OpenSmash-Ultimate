using System.Diagnostics;
using System.Runtime.InteropServices;

namespace OpenSmash.Core;

/// <summary>The PC does not go to sleep by itself while the game is built or its shaders are made: that takes up to hours, mostly
/// with nobody at the PC. The screen may still turn off. Ends with Dispose, and with the launcher. Windows ties it to the thread
/// that asked, so both ends belong on the window's thread. Where the system has no such means, nothing happens.</summary>
public sealed class KeepAwake : IDisposable
{
    const uint Continuous = 0x80000000, SystemRequired = 0x00000001;   // (ES_CONTINUOUS, ES_SYSTEM_REQUIRED)
    readonly Process? _holder;

    public KeepAwake()
    {
        if (OperatingSystem.IsWindows()) { SetThreadExecutionState(Continuous | SystemRequired); return; }
        // (each holds the system awake for as long as the launcher's process lives)
        string id = Environment.ProcessId.ToString(System.Globalization.CultureInfo.InvariantCulture);
        _holder = OperatingSystem.IsMacOS() ? Start("caffeinate", "-i", "-w", id)
            : Start("systemd-inhibit", "--what=idle:sleep", "--who=OpenSmash", "--why=Building the game", "tail", "--pid=" + id, "-f", "/dev/null");
    }

    static Process? Start(string program, params string[] arguments)
    {
        var info = new ProcessStartInfo(program) { UseShellExecute = false, RedirectStandardOutput = true, RedirectStandardError = true };
        foreach (string argument in arguments) info.ArgumentList.Add(argument);
        try { return Process.Start(info); }
        catch (Exception e) when (e is System.ComponentModel.Win32Exception or InvalidOperationException) { Trace.WriteLine(e); return null; }   // (not on this system)
    }

    public void Dispose()
    {
        if (OperatingSystem.IsWindows()) SetThreadExecutionState(Continuous);
        if (_holder == null) return;
        try { if (!_holder.HasExited) _holder.Kill(entireProcessTree: true); }
        catch (Exception e) when (e is InvalidOperationException or System.ComponentModel.Win32Exception or AggregateException) { Trace.WriteLine(e); }
        _holder.Dispose();
    }

    [DllImport("kernel32.dll")] static extern uint SetThreadExecutionState(uint flags);
}
