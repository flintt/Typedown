using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;

/// <summary>
/// The icons on the desktop of this session, as Explorer shows them: where each one is, putting one at a place, and the
/// view read again. Through the desktop's folder view (IShellWindows.FindWindowSW(CSIDL_DESKTOP) -> its browser -> the
/// view -> IFolderView), the way Explorer's own scripting reaches it. Positions are the view's own coordinates.
/// </summary>
internal static class DesktopIcons
{
    [StructLayout(LayoutKind.Sequential)]
    public struct Point { public int X, Y; public override string ToString() => $"{X},{Y}"; }

    [ComImport, Guid("85CB6900-4D95-11CF-960C-0080C7F4EE85"), InterfaceType(ComInterfaceType.InterfaceIsDual)]
    private interface IShellWindows
    {
        // Count, Item, _NewEnum, Register, RegisterPending, Revoke, OnNavigate, OnActivated: not called.
        [PreserveSig] int M0(); [PreserveSig] int M1(); [PreserveSig] int M2(); [PreserveSig] int M3();
        [PreserveSig] int M4(); [PreserveSig] int M5(); [PreserveSig] int M6(); [PreserveSig] int M7();
        [return: MarshalAs(UnmanagedType.IDispatch)]
        object FindWindowSW([In, MarshalAs(UnmanagedType.Struct)] ref object location, [In, MarshalAs(UnmanagedType.Struct)] ref object root, int windowClass, out int window, int options);
    }

    [ComImport, Guid("6d5140c1-7436-11ce-8034-00aa006009fa"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IServiceProvider
    {
        [PreserveSig] int QueryService(ref Guid service, ref Guid iid, [MarshalAs(UnmanagedType.IUnknown)] out object result);
    }

    [ComImport, Guid("000214E2-0000-0000-C000-000000000046"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IShellBrowser
    {
        // IOleWindow's two, then InsertMenusSB to SendControlMsg: not called.
        [PreserveSig] int M0(); [PreserveSig] int M1(); [PreserveSig] int M2(); [PreserveSig] int M3();
        [PreserveSig] int M4(); [PreserveSig] int M5(); [PreserveSig] int M6(); [PreserveSig] int M7();
        [PreserveSig] int M8(); [PreserveSig] int M9(); [PreserveSig] int M10(); [PreserveSig] int M11();
        [PreserveSig] int QueryActiveShellView([MarshalAs(UnmanagedType.IUnknown)] out object view);
    }

    [ComImport, Guid("000214E3-0000-0000-C000-000000000046"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IShellView
    {
        [PreserveSig] int GetWindow(out IntPtr window);
        [PreserveSig] int ContextSensitiveHelp(int enter);
        [PreserveSig] int TranslateAccelerator(IntPtr message);
        [PreserveSig] int EnableModeless(int enable);
        [PreserveSig] int UIActivate(uint state);
        [PreserveSig] int Refresh();
    }

    [ComImport, Guid("cde725b0-ccc9-4519-917e-325d72fab4ce"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IFolderView
    {
        [PreserveSig] int GetCurrentViewMode(out uint mode);
        [PreserveSig] int SetCurrentViewMode(uint mode);
        [PreserveSig] int GetFolder(ref Guid iid, [MarshalAs(UnmanagedType.IUnknown)] out object folder);
        [PreserveSig] int Item(int index, out IntPtr pidl);
        [PreserveSig] int ItemCount(uint flags, out int count);
        [PreserveSig] int Items(uint flags, ref Guid iid, [MarshalAs(UnmanagedType.IUnknown)] out object items);
        [PreserveSig] int GetSelectionMarkedItem(out int index);
        [PreserveSig] int GetFocusedItem(out int index);
        [PreserveSig] int GetItemPosition(IntPtr pidl, out Point point);
        [PreserveSig] int GetSpacing(ref Point point);
        [PreserveSig] int GetDefaultSpacing(out Point point);
        [PreserveSig] int GetAutoArrange();
        [PreserveSig] int SelectItem(int index, uint flags);
        // The arrays as C arrays: a COM method's array is a SAFEARRAY by default, and the proxy then read past it
        // (an access violation in OneCoreUAPCommonProxyStub.dll that ended the process).
        [PreserveSig] int SelectAndPositionItems(uint count, [In, MarshalAs(UnmanagedType.LPArray)] IntPtr[] pidls, [In, MarshalAs(UnmanagedType.LPArray)] Point[] points, uint flags);
    }

    [DllImport("shell32.dll")] private static extern int SHGetNameFromIDList(IntPtr pidl, uint kind, out IntPtr name);
    [DllImport("shell32.dll", CharSet = CharSet.Unicode)] private static extern void SHChangeNotify(int eventId, uint flags, string item1, IntPtr item2);

    private static IFolderView View()
    {
        var windows = (IShellWindows)Activator.CreateInstance(Type.GetTypeFromCLSID(new Guid("9BA05972-F6A8-11CF-A442-00A0C90A8F39"))!)!;
        object location = 0 /* CSIDL_DESKTOP */, root = null!;
        var desktop = windows.FindWindowSW(ref location, ref root, 8 /* SWC_DESKTOP */, out _, 1 /* SWFO_NEEDDISPATCH */)
            ?? throw new InvalidOperationException("the desktop's window was not found (no Explorer in this session?)");
        Guid service = new("4C96BE40-915C-11CF-99D3-00AA004AE837") /* SID_STopLevelBrowser */, iid = typeof(IShellBrowser).GUID;
        Marshal.ThrowExceptionForHR(((IServiceProvider)desktop).QueryService(ref service, ref iid, out var browser));
        Marshal.ThrowExceptionForHR(((IShellBrowser)browser).QueryActiveShellView(out var view));
        return (IFolderView)view;
    }

    private static string? NameOf(IntPtr pidl)
    {
        if (SHGetNameFromIDList(pidl, 0x80028000 /* SIGDN_DESKTOPABSOLUTEPARSING */, out var name) != 0) return null;
        try { return Marshal.PtrToStringUni(name); } finally { Marshal.FreeCoTaskMem(name); }
    }

    /// <summary>Every icon on the desktop: its full path (or shell name) and where it is.</summary>
    public static List<(string Name, Point At)> All()
    {
        var view = View();
        var all = new List<(string, Point)>();
        view.ItemCount(2 /* SVGIO_ALLVIEW */, out var count);
        for (var i = 0; i < count; i++)
        {
            if (view.Item(i, out var pidl) != 0) continue;
            try { view.GetItemPosition(pidl, out var at); all.Add((NameOf(pidl) ?? "?", at)); }
            finally { Marshal.FreeCoTaskMem(pidl); }
        }
        return all;
    }

    private static IntPtr Find(IFolderView view, string path)
    {
        view.ItemCount(2, out var count);
        for (var i = 0; i < count; i++)
        {
            if (view.Item(i, out var pidl) != 0) continue;
            if (string.Equals(NameOf(pidl), path, StringComparison.OrdinalIgnoreCase)) return pidl;
            Marshal.FreeCoTaskMem(pidl);
        }
        return IntPtr.Zero;
    }

    /// <summary>Where the icon of <paramref name="path"/> is, or null when the desktop does not show it.</summary>
    public static Point? PositionOf(string path)
    {
        var view = View();
        var pidl = Find(view, path);
        if (pidl == IntPtr.Zero) return null;
        try { view.GetItemPosition(pidl, out var at); return at; }
        finally { Marshal.FreeCoTaskMem(pidl); }
    }

    /// <summary>The icon of <paramref name="path"/> put at <paramref name="at"/>, as dragging it there does; false when it is not shown.</summary>
    public static bool Place(string path, Point at)
    {
        var view = View();
        var pidl = Find(view, path);
        if (pidl == IntPtr.Zero) return false;
        try { return view.SelectAndPositionItems(1, new[] { pidl }, new[] { at }, 0x80 /* SVSI_POSITIONITEM */) == 0; }
        finally { Marshal.FreeCoTaskMem(pidl); }
    }

    /// <summary>Whether the desktop arranges its icons itself (View > Auto arrange icons): then no icon stays where it is put.</summary>
    public static bool AutoArrange => View().GetAutoArrange() == 0;

    /// <summary>The space between icons on the desktop's grid.</summary>
    public static Point Spacing { get { var s = new Point(); View().GetSpacing(ref s); return s; } }

    /// <summary>The desktop read again, as F5 on it does, and the folder announced as changed (SHCNE_UPDATEDIR).</summary>
    public static void Refresh(string folder)
    {
        SHChangeNotify(0x1000 /* SHCNE_UPDATEDIR */, 0x5 /* SHCNF_PATHW */, folder, IntPtr.Zero);
        ((IShellView)View()).Refresh();
    }
}
