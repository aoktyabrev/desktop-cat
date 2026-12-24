using System;
using System.Runtime.InteropServices;

namespace DesktopCat;

/// <summary>COM access to the desktop view of Explorer. Use from one STA thread only.
/// Unused methods are declared just to keep the vtable order.</summary>
sealed class ShellDesktop
{
    [Flags] public enum FolderFlags : uint { AutoArrange = 1, SnapToGrid = 4, NoIcons = 0x1000 }

    readonly IFolderView2 _view;
    readonly IntPtr _list;

    ShellDesktop(IFolderView2 view, IntPtr list) { _view = view; _list = list; }

    public static ShellDesktop? Connect()
    {
        var windows = (IShellWindows)Activator.CreateInstance(Type.GetTypeFromCLSID(new Guid("9BA05972-F6A8-11CF-A442-00A0C90A8F39"))!)!;
        object loc = 0, root = null!;       // CSIDL_DESKTOP
        if (windows.FindWindowSW(ref loc, ref root, 8 /*SWC_DESKTOP*/, out _, 1 /*NEEDDISPATCH*/, out object disp) != 0 || disp is null) return null;
        Guid sid = new("4C96BE40-915C-11CF-99D3-00AA004AE837"), iid = typeof(IShellBrowser).GUID;
        if (((IServiceProvider)disp).QueryService(ref sid, ref iid, out object browser) != 0) return null;
        if (((IShellBrowser)browser).QueryActiveShellView(out object view) != 0) return null;
        if (((IShellView)view).GetWindow(out IntPtr h) != 0) return null;
        IntPtr list = FindWindowEx(h, IntPtr.Zero, "SysListView32", null);
        return list == IntPtr.Zero ? null : new ShellDesktop((IFolderView2)view, list);
    }

    public bool IconsVisible => IsWindowVisible(_list);
    public int Count { get { Check(_view.ItemCount(2 /*SVGIO_ALLVIEW*/, out int n)); return n; } }
    public FolderFlags Flags { get { Check(_view.GetCurrentFolderFlags(out uint f)); return (FolderFlags)f; } }
    public int IconSize { get { Check(_view.GetViewModeAndIconSize(out _, out int s)); return s; } }
    public Native.POINT Spacing { get { Check(_view.GetSpacing(out var p)); return p; } }

    /// <summary>Screen position of the view's origin.</summary>
    public Native.POINT Origin { get { var p = new Native.POINT(); ClientToScreen(_list, ref p); return p; } }

    public (string Name, Native.POINT Position) Item(int index)
    {
        Check(_view.Item(index, out IntPtr pidl));
        try
        {
            Check(_view.GetItemPosition(pidl, out var pos));
            Guid iid = typeof(IShellItem).GUID;
            Check(_view.GetItem(index, ref iid, out object o));
            Check(((IShellItem)o).GetDisplayName(0x80028000 /*DESKTOPABSOLUTEPARSING*/, out string name));
            Marshal.ReleaseComObject(o);
            return (name, pos);
        }
        finally { Marshal.FreeCoTaskMem(pidl); }
    }

    public void Move(int[] indexes, Native.POINT[] positions)
    {
        var pidls = new IntPtr[indexes.Length];
        try
        {
            for (int i = 0; i < pidls.Length; i++) Check(_view.Item(indexes[i], out pidls[i]));
            Check(_view.SelectAndPositionItems((uint)pidls.Length, pidls, positions, 0x80 /*SVSI_POSITIONITEM*/));
        }
        finally { foreach (var p in pidls) Marshal.FreeCoTaskMem(p); }
    }

    public double DpiScale => GetDpiForWindow(_list) / 96.0;

    static void Check(int hr) => Marshal.ThrowExceptionForHR(hr);

    [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern IntPtr FindWindowEx(IntPtr parent, IntPtr after, string cls, string? title);
    [DllImport("user32.dll")] static extern bool ClientToScreen(IntPtr h, ref Native.POINT p);
    [DllImport("user32.dll")] static extern bool IsWindowVisible(IntPtr h);
    [DllImport("user32.dll")] static extern uint GetDpiForWindow(IntPtr h);

    [ComImport, Guid("85CB6900-4D95-11CF-960C-0080C7F4EE85"), InterfaceType(ComInterfaceType.InterfaceIsDual)]
    interface IShellWindows
    {
        void Count(); void Item(); void NewEnum(); void Register(); void RegisterPending(); void Revoke(); void OnNavigate(); void OnActivated();
        [PreserveSig] int FindWindowSW(ref object loc, ref object root, int cls, out int hwnd, int options, [MarshalAs(UnmanagedType.IDispatch)] out object disp);
    }

    [ComImport, Guid("6D5140C1-7436-11CE-8034-00AA006009FA"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface IServiceProvider
    {
        [PreserveSig] int QueryService(ref Guid service, ref Guid iid, [MarshalAs(UnmanagedType.IUnknown)] out object o);
    }

    [ComImport, Guid("000214E3-0000-0000-C000-000000000046"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface IShellView
    {
        [PreserveSig] int GetWindow(out IntPtr h);
    }

    [ComImport, Guid("000214E2-0000-0000-C000-000000000046"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface IShellBrowser
    {
        void GetWindow(); void ContextSensitiveHelp(); void InsertMenus(); void SetMenu(); void RemoveMenus(); void SetStatusText();
        void EnableModeless(); void TranslateAccelerator(); void BrowseObject(); void GetViewStateStream(); void GetControlWindow(); void SendControlMsg();
        [PreserveSig] int QueryActiveShellView([MarshalAs(UnmanagedType.IUnknown)] out object view);
    }

    [ComImport, Guid("43826D1E-E718-42EE-BC55-A1E261C37BFE"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface IShellItem
    {
        void BindToHandler(); void GetParent();
        [PreserveSig] int GetDisplayName(uint kind, [MarshalAs(UnmanagedType.LPWStr)] out string name);
    }

    [ComImport, Guid("1AF3A467-214F-4298-908E-06B03E0B39F9"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface IFolderView2
    {
        void GetCurrentViewMode(); void SetCurrentViewMode(); void GetFolder();
        [PreserveSig] int Item(int index, out IntPtr pidl);
        [PreserveSig] int ItemCount(uint flags, out int count);
        void Items(); void GetSelectionMarkedItem(); void GetFocusedItem();
        [PreserveSig] int GetItemPosition(IntPtr pidl, out Native.POINT p);
        [PreserveSig] int GetSpacing(out Native.POINT p);
        void GetDefaultSpacing(); void GetAutoArrange(); void SelectItem();
        [PreserveSig] int SelectAndPositionItems(uint count, [MarshalAs(UnmanagedType.LPArray)] IntPtr[] pidls,
            [MarshalAs(UnmanagedType.LPArray)] Native.POINT[] points, uint flags);
        void SetGroupBy(); void GetGroupBy(); void SetViewProperty(); void GetViewProperty(); void SetTileViewProperties();
        void SetExtendedTileViewProperties(); void SetText(); void SetCurrentFolderFlags();
        [PreserveSig] int GetCurrentFolderFlags(out uint flags);
        void GetSortColumnCount(); void SetSortColumns(); void GetSortColumns();
        [PreserveSig] int GetItem(int index, ref Guid iid, [MarshalAs(UnmanagedType.IUnknown)] out object o);
        void GetVisibleItem(); void GetSelectedItem(); void GetSelection(); void GetSelectionState(); void InvokeVerbOnSelection(); void SetViewModeAndIconSize();
        [PreserveSig] int GetViewModeAndIconSize(out int mode, out int size);
    }
}
