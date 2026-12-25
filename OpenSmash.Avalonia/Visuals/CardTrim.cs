// Windows: what the graphics driver keeps for the launcher beside what Skia holds. Once a game has the PC the pictures are gone from the
// card, but the driver keeps the room they had, in case more come: on a PC whose graphics chip shares the memory that is the
// PC's own memory. Direct3D has a call for a program that goes out of sight (IDXGIDevice3.Trim), made here on the thread that
// draws, with the device ANGLE draws on. While the window is in sight it brought nothing (Memory.cs).
using System.Runtime.InteropServices;
namespace OpenSmash.Visuals;

static class CardTrim
{
    internal static bool On = Environment.GetEnvironmentVariable("OPENSMASH_TRIM") != "0";   // (tests/desktop --memory notrim)
    const string Angle = "av_libglesv2";
    [DllImport(Angle)] static extern nint eglGetCurrentDisplay();
    [DllImport(Angle)] static extern int eglQueryDisplayAttribEXT(nint display, int attribute, out nint value);
    [DllImport(Angle)] static extern int eglQueryDeviceAttribEXT(nint device, int attribute, out nint value);
    [UnmanagedFunctionPointer(CallingConvention.StdCall)] delegate void Trim(nint self);

    /// <summary>on the render thread, with the card's context current. Does nothing where there is no Direct3D under it</summary>
    public static void Now()
    {
        if (!On || !OperatingSystem.IsWindows()) return;
        try
        {
            nint display = eglGetCurrentDisplay();
            if (display == 0 || eglQueryDisplayAttribEXT(display, 0x322C, out nint device) == 0 || device == 0) return;   // (EGL_DEVICE_EXT)
            if (eglQueryDeviceAttribEXT(device, 0x33A1, out nint direct3D) == 0 || direct3D == 0) return;   // (EGL_D3D11_DEVICE_ANGLE: not ours to release)
            var third = new Guid("6007896c-3244-4afd-bf18-a6d3beda5023");   // (IDXGIDevice3)
            if (Marshal.QueryInterface(direct3D, ref third, out nint dxgi) != 0) return;
            try { Marshal.GetDelegateForFunctionPointer<Trim>(Marshal.ReadIntPtr(Marshal.ReadIntPtr(dxgi), 17 * nint.Size))(dxgi); }
            finally { Marshal.Release(dxgi); }
        }
        catch (Exception e) when (e is DllNotFoundException or EntryPointNotFoundException or BadImageFormatException) { }   // (drawn another way)
    }
}
