using System.Runtime.InteropServices;
using System.Text;

namespace Recast.Windows;

/// <summary>The Windows calls the app needs.</summary>
internal static partial class Native
{
    [StructLayout(LayoutKind.Sequential)] public struct POINT { public int X, Y; }
    [StructLayout(LayoutKind.Sequential)] public struct RECT { public int Left, Top, Right, Bottom; }
    [StructLayout(LayoutKind.Sequential)] public struct MONITORINFO { public int Size; public RECT Monitor, Work; public uint Flags; }

    public const int WM_NCCALCSIZE = 0x83, WM_NCHITTEST = 0x84, WM_HOTKEY = 0x312, WM_SETTINGCHANGE = 0x1A;
    public const int VK_LBUTTON = 1, VK_RBUTTON = 2, SM_SWAPBUTTON = 23, SM_CYSIZEFRAME = 33, SM_CXPADDEDBORDER = 92;
    public const uint SWP_NOSIZE = 1, SWP_NOMOVE = 2, SWP_NOZORDER = 4, SWP_NOACTIVATE = 0x10, SWP_FRAMECHANGED = 0x20;
    public const int GWL_EXSTYLE = -20, WS_EX_TOOLWINDOW = 0x80, WS_EX_NOACTIVATE = 0x08000000;
    public const uint MOD_CONTROL = 2, MOD_SHIFT = 4, MOD_NOREPEAT = 0x4000, VK_SPACE = 0x20;

    [LibraryImport("user32.dll")] public static partial short GetAsyncKeyState(int key);
    [LibraryImport("user32.dll")] public static partial int GetSystemMetrics(int index);
    [LibraryImport("user32.dll")] public static partial int GetSystemMetricsForDpi(int index, uint dpi);
    [LibraryImport("user32.dll")] public static partial uint GetDpiForWindow(nint hwnd);
    [LibraryImport("user32.dll")] [return: MarshalAs(UnmanagedType.Bool)] public static partial bool GetCursorPos(out POINT p);
    [LibraryImport("user32.dll")] public static partial nint WindowFromPoint(POINT p);
    [LibraryImport("user32.dll")] public static partial nint GetAncestor(nint hwnd, uint flags);
    [LibraryImport("user32.dll", EntryPoint = "FindWindowW", StringMarshalling = StringMarshalling.Utf16)] public static partial nint FindWindow(string className, string? title);
    [LibraryImport("user32.dll")] [return: MarshalAs(UnmanagedType.Bool)] public static partial bool IsWindowVisible(nint hwnd);
    [LibraryImport("user32.dll")] public static partial nint GetForegroundWindow();
    [LibraryImport("user32.dll")] [return: MarshalAs(UnmanagedType.Bool)] public static partial bool SetForegroundWindow(nint hwnd);
    [LibraryImport("user32.dll")] public static partial nint MonitorFromPoint(POINT p, uint flags);
    [LibraryImport("user32.dll", EntryPoint = "GetMonitorInfoW")] [return: MarshalAs(UnmanagedType.Bool)] public static partial bool GetMonitorInfo(nint monitor, ref MONITORINFO info);
    [LibraryImport("shcore.dll")] public static partial int GetDpiForMonitor(nint monitor, int type, out uint x, out uint y);
    [LibraryImport("user32.dll")] [return: MarshalAs(UnmanagedType.Bool)] public static partial bool SetWindowPos(nint hwnd, nint after, int x, int y, int w, int h, uint flags);
    [LibraryImport("user32.dll", EntryPoint = "GetWindowLongPtrW")] public static partial nint GetWindowLongPtr(nint hwnd, int index);
    [LibraryImport("user32.dll", EntryPoint = "SetWindowLongPtrW")] public static partial nint SetWindowLongPtr(nint hwnd, int index, nint value);
    [LibraryImport("user32.dll", EntryPoint = "DefWindowProcW")] public static partial nint DefWindowProc(nint hwnd, int msg, nint w, nint l);
    [LibraryImport("user32.dll")] [return: MarshalAs(UnmanagedType.Bool)] public static partial bool RegisterHotKey(nint hwnd, int id, uint modifiers, uint key);
    [LibraryImport("user32.dll")] [return: MarshalAs(UnmanagedType.Bool)] public static partial bool UnregisterHotKey(nint hwnd, int id);
    [LibraryImport("dwmapi.dll")] public static partial int DwmSetWindowAttribute(nint hwnd, int attribute, ref int value, int size);
    [LibraryImport("shell32.dll", StringMarshalling = StringMarshalling.Utf16)] private static partial int SHParseDisplayName(string name, nint ctx, out nint pidl, uint sfgaoIn, out uint sfgaoOut);
    [LibraryImport("shell32.dll")] private static partial int SHOpenFolderAndSelectItems(nint pidl, uint count, nint items, uint flags);
    [LibraryImport("shell32.dll")] private static partial void SHChangeNotify(int id, uint flags, nint a, nint b);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] private static extern int GetClassName(nint hwnd, StringBuilder name, int max);

    public static string ClassOf(nint hwnd) { var s = new StringBuilder(64); GetClassName(hwnd, s, 64); return s.ToString(); }

    /// <summary>Opens the folder with the file selected.</summary>
    public static bool ShowInExplorer(string path)
    {
        if (SHParseDisplayName(path, 0, out var pidl, 0, out _) != 0) return false;
        try { return SHOpenFolderAndSelectItems(pidl, 0, 0, 0) == 0; }
        finally { Marshal.FreeCoTaskMem(pidl); }
    }

    /// <summary>Tells Explorer that its menus changed.</summary>
    public static void AssociationsChanged() => SHChangeNotify(0x08000000, 0, 0, 0);

    /// <summary>The files selected in the Explorer window in front, if there is one.</summary>
    public static List<string> SelectedInExplorer()
    {
        var front = GetForegroundWindow();
        var files = new List<string>();
        if (ClassOf(front) is not "CabinetWClass") return files;
        try
        {
            dynamic shell = Activator.CreateInstance(Type.GetTypeFromProgID("Shell.Application")!)!;
            foreach (dynamic window in shell.Windows())
                if ((long)window.HWND == front)
                    foreach (dynamic item in window.Document.SelectedItems()) files.Add((string)item.Path);
        }
        catch (Exception e) when (e is COMException or Microsoft.CSharp.RuntimeBinder.RuntimeBinderException or InvalidCastException) { }
        return files.Where(f => File.Exists(f) || Directory.Exists(f)).Distinct().ToList();
    }
}
