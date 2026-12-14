using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Interop;

namespace Brauzer;

/// <summary>
/// Uzdevumjosla: pēc noklusējuma visi Brauzer logi ir zem vienas ikonas (kā citiem pārlūkiem);
/// ar iestatījumu "Katram logam sava ikona" katram logam ir savs AppUserModelID, tāpēc Windows tos negrupē.
/// </summary>
public static class TaskbarId
{
    static int next;
    static readonly System.Runtime.CompilerServices.ConditionalWeakTable<Window, string> ids = new();

    public static void Apply(Window w)
    {
        var hwnd = new WindowInteropHelper(w).Handle;
        if (hwnd == IntPtr.Zero) return;
        string? id = null;
        if (App.S.TaskbarSeparate)
        {
            if (!ids.TryGetValue(w, out id)) { id = "JKapps.Brauzer.Window" + (++next); ids.Add(w, id); }
        }
        Set(hwnd, id);
    }

    public static void ApplyAll() { foreach (var w in App.Windows) Apply(w); }

    static void Set(IntPtr hwnd, string? id)
    {
        var iid = typeof(IPropertyStore).GUID;
        if (SHGetPropertyStoreForWindow(hwnd, ref iid, out var store) != 0 || store == null) return;
        try
        {
            var key = new PropertyKey { fmtid = new Guid("9F4C2855-9F79-4B39-A8D0-E1D42DE1D5F3"), pid = 5 };
            var pv = new PropVariant();
            if (id != null) { pv.vt = 31; pv.p = Marshal.StringToCoTaskMemUni(id); } // VT_LPWSTR; VT_EMPTY = noņemt (atpakaļ kopējā grupā)
            try { store.SetValue(ref key, ref pv); store.Commit(); }
            finally { if (pv.p != IntPtr.Zero) Marshal.FreeCoTaskMem(pv.p); }
        }
        catch { }
        finally { Marshal.ReleaseComObject(store); }
    }

    [StructLayout(LayoutKind.Sequential, Pack = 4)]
    struct PropertyKey { public Guid fmtid; public uint pid; }

    [StructLayout(LayoutKind.Sequential)]
    struct PropVariant { public ushort vt; ushort r1, r2, r3; public IntPtr p; IntPtr p2; }

    [ComImport, Guid("886D8EEB-8CF2-4446-8D02-CDBA1DBDCF99"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface IPropertyStore
    {
        [PreserveSig] int GetCount(out uint c);
        [PreserveSig] int GetAt(uint i, out PropertyKey k);
        [PreserveSig] int GetValue(ref PropertyKey k, out PropVariant v);
        [PreserveSig] int SetValue(ref PropertyKey k, ref PropVariant v);
        [PreserveSig] int Commit();
    }

    [DllImport("shell32.dll")]
    static extern int SHGetPropertyStoreForWindow(IntPtr hwnd, ref Guid iid, [MarshalAs(UnmanagedType.Interface)] out IPropertyStore store);
}
