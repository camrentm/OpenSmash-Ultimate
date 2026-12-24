// What the launcher lets go of while it is open. The pictures of a menu that was left stayed on the graphics card until the room there was
// full (about 150 MB after a walk through every page, in a window of 2560 x 1540), and .NET let up to 200 MB of what nobody needs any
// more lie before it cleared up. tests/desktop --memory lists what is held, page by page.
using System.Runtime.InteropServices;
using Avalonia.OpenGL.Egl;
using Avalonia.Skia;
namespace OpenSmash.Visuals;
public sealed partial class ClassicSurface
{
    const int Unseen = 4000;   // (ms a picture stays on the card after it was last shown)
    double _settledAt; long _clearedAt, _restedAt;

    /// <summary>once for every frame, or every few seconds at rest</summary>
    void LetGoOfUnseen()
    {
        WindowFrame.Unused = StartingGame ? 500 : 10_000;
        // (the game is about to need the card: once the window is hidden nothing is drawn any more, and what is there then stays there)
        if (WindowFrame.OnCard && StartingGame && Now - _settledAt > .3) { _settledAt = Now; _menuShown = []; _warm = ""; CardPictures.Settle(500, _ => false); WindowFrame.Trim = true; }
        else if (WindowFrame.OnCard && Now - _settledAt > 1)
        {
            _settledAt = Now;
            // (the way back to Play, and there the menu that Enter opens next, or the open one with the light of each choice)
            var keep = _scenes.Where(v => _view == "play" && _playOpen.Length > 0 && v.Key.Item1.StartsWith("page:" + _playOpen) || v.Key.Item1 == _playKept.Panels || v.Key.Item1.StartsWith(_playKept.Panels + "+") && (_view == "play" && _playOpen.Length == 0 || v.Key.Item1 == _playKept.Panels + "+play:open:" + _playKept.Alone.Split(':')[^1])).Select(v => v.Value.Image).ToHashSet();
            if (_view != "play" && _menuShown.Count > 0 && Now - _viewAt > Unseen / 1000.0) { _menuShown = []; _warm = ""; }   // (sent again when Play is come back to)
            CardPictures.Settle(Unseen, one => keep.Contains(one) || _view == "play" && _menuShown.Contains(one));
        }
        // (a clearing of the newest things takes well under a millisecond while there are few of them)
        long made = GC.GetTotalAllocatedBytes();
        if (made - _clearedAt > 8 << 20) { _clearedAt = made; GC.Collect(0, GCCollectionMode.Forced, true); }
        // (all of it once the page has come to rest, and what is free goes back to the system)
        if (made - _restedAt > 4 << 20 && Now - _wokenAt > Living + 1) { _restedAt = _clearedAt = made; GC.Collect(2, GCCollectionMode.Aggressive, true, true); WindowFrame.Trim = true; }
    }
}

// Windows: Direct3D keeps the memory of pictures that are gone, and of the copies they were sent to the card with, for those that come next.
// Trim gives it back to the system. (Avalonia draws through ANGLE there, and ANGLE names the Direct3D device under it.)
static class CardTrim
{
    [UnmanagedFunctionPointer(CallingConvention.StdCall)] delegate void TrimIt(IntPtr self);
    const int DeviceExt = 0x322C, D3D11Device = 0x33A1;   // (EGL_DEVICE_EXT, EGL_D3D11_DEVICE_ANGLE)
    static readonly Guid Dxgi3 = new("6007896c-3244-4afd-bf18-a6d3beda5023");   // (IDXGIDevice3)

    /// <summary>on the render thread. false where there is no Direct3D 11 under the window</summary>
    public static bool Run(ISkiaSharpApiLease lease)
    {
        if (!OperatingSystem.IsWindows()) return false;
        lease.GrContext?.Flush(true, false);
        using var api = lease.TryLeasePlatformGraphicsApi();
        if (api?.Context is not EglContext { EglInterface: { IsQueryDisplayAttribExtAvailable: true, IsQueryDeviceAttribExtAvailable: true } egl } context) return false;
        if (!egl.QueryDisplayAttribExt(context.Display.Handle, DeviceExt, out var device) || !egl.QueryDeviceAttribExt(device, D3D11Device, out var d3d) || d3d == 0) return false;
        var what = Dxgi3; if (Marshal.QueryInterface(d3d, ref what, out var dxgi) != 0) return false;
        try { Marshal.GetDelegateForFunctionPointer<TrimIt>(Marshal.ReadIntPtr(Marshal.ReadIntPtr(dxgi), 17 * IntPtr.Size))(dxgi); return true; }
        finally { Marshal.Release(dxgi); }
    }
}
