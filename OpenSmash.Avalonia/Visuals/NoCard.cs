// A Windows PC without a usable graphics card (no driver, a virtual machine) still offers one: "Microsoft Basic Render Driver", where the
// processor does a card's work. The pages painted straight into the window by the processor come out faster than through that.
using System.Runtime.InteropServices;
namespace OpenSmash.Visuals;

static class NoCard
{
    [DllImport("dxgi.dll")] static extern int CreateDXGIFactory1(in Guid id, out IntPtr factory);
    delegate int EnumAdapters1(IntPtr factory, uint at, out IntPtr adapter);
    delegate int GetDesc1(IntPtr adapter, [Out] byte[] description);
    // (a method of a COM object by its place in dxgi.h: the trimmed launcher has no other way to call one)
    static T Method<T>(IntPtr of, int place) where T : Delegate => Marshal.GetDelegateForFunctionPointer<T>(Marshal.ReadIntPtr(Marshal.ReadIntPtr(of), place * IntPtr.Size));

    /// <summary>true when the first graphics card that Windows lists is that stand-in: it comes after every real one</summary>
    public static bool OnWindows()
    {
        if (!OperatingSystem.IsWindows()) return false;
        IntPtr factory = 0, adapter = 0;
        try
        {
            if (CreateDXGIFactory1(new("770aae78-f26f-4dba-a829-253c83d1b387"), out factory) < 0) return false;
            if (Method<EnumAdapters1>(factory, 12)(factory, 0, out adapter) < 0) return true;   // (none at all)
            var about = new byte[312]; if (Method<GetDesc1>(adapter, 10)(adapter, about) < 0) return false;
            return Software(about);
        }
        catch (Exception e) when (e is DllNotFoundException or EntryPointNotFoundException) { return false; }
        finally { if (adapter != 0) Marshal.Release(adapter); if (factory != 0) Marshal.Release(factory); }
    }
    /// <summary>DXGI_ADAPTER_DESC1: a name of 128 letters, then the maker and the model, and at its end the flags (2: software)</summary>
    internal static bool Software(byte[] about) => BitConverter.ToUInt32(about, 256) == 0x1414 && BitConverter.ToUInt32(about, 260) == 0x8c || (BitConverter.ToUInt32(about, IntPtr.Size == 8 ? 304 : 292) & 2) != 0;
}
