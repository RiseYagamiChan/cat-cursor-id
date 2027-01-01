using System;
using System.Runtime.InteropServices;
using System.Text;

static class Native
{
    [StructLayout(LayoutKind.Sequential)] public struct BITMAPINFO { public int size, w, h; public short planes, bpp; public int compression, image, xppm, yppm, used, important, color; }
    [StructLayout(LayoutKind.Sequential)] public struct POINT { public int x, y; }
    [StructLayout(LayoutKind.Sequential)] public struct SIZE { public int w, h; }
    [StructLayout(LayoutKind.Sequential)] public struct RECT { public int l, t, r, b; }
    [StructLayout(LayoutKind.Sequential, Pack = 1)] public struct BLEND { public byte op, flags, alpha, format; }
    [StructLayout(LayoutKind.Sequential)] public struct MSG { public IntPtr hwnd; public uint message; public IntPtr w, l; public uint time; public POINT p; public uint extra; }
    [StructLayout(LayoutKind.Sequential)] public struct CURSORINFO { public int size, flags; public IntPtr cursor; public POINT p; }
    [StructLayout(LayoutKind.Sequential)] public struct RAWDEVICE { public ushort page, usage; public int flags; public IntPtr target; }
    [StructLayout(LayoutKind.Sequential)] public struct LASTINPUT { public int size; public uint time; }
    [StructLayout(LayoutKind.Sequential)] public struct GUITHREAD { public int size, flags; public IntPtr active, focus, capture, menuOwner, moveSize, caret; public RECT rc; }
    [StructLayout(LayoutKind.Sequential)] public struct ICONINFO { public bool icon; public int x, y; public IntPtr mask, color; }
    [StructLayout(LayoutKind.Sequential)] public struct MOUSEINPUT { public IntPtr type; public int dx, dy, data, flags, time; public IntPtr extra; }
    [StructLayout(LayoutKind.Sequential)] public struct MONITORINFO { public int size; public RECT all, work; public int flags; }

    [DllImport("gdi32.dll")] public static extern IntPtr CreateCompatibleDC(IntPtr dc);
    [DllImport("gdi32.dll")] public static extern IntPtr CreateDIBSection(IntPtr dc, ref BITMAPINFO bi, uint usage, out IntPtr bits, IntPtr section, uint offset);
    [DllImport("gdi32.dll")] public static extern IntPtr SelectObject(IntPtr dc, IntPtr o);
    [DllImport("gdi32.dll")] public static extern bool DeleteObject(IntPtr o);
    [DllImport("gdi32.dll")] public static extern bool DeleteDC(IntPtr dc);
    [DllImport("gdi32.dll")] public static extern bool GdiFlush();
    [DllImport("gdi32.dll")] public static extern IntPtr CreateBitmap(int w, int h, uint planes, uint bpp, byte[] bits);

    [DllImport("user32.dll", SetLastError = true)] public static extern bool UpdateLayeredWindow(IntPtr h, IntPtr screen, ref POINT at, ref SIZE size, IntPtr src, ref POINT from, int key, ref BLEND b, int flags);
    [DllImport("user32.dll")] public static extern bool ShowWindow(IntPtr h, int how);
    [DllImport("user32.dll")] public static extern bool SetWindowPos(IntPtr h, IntPtr after, int x, int y, int w, int ht, int flags);
    [DllImport("user32.dll")] public static extern bool PeekMessage(out MSG m, IntPtr h, uint a, uint b, uint remove);
    [DllImport("user32.dll")] public static extern bool TranslateMessage(ref MSG m);
    [DllImport("user32.dll")] public static extern IntPtr DispatchMessage(ref MSG m);
    [DllImport("user32.dll")] public static extern bool GetCursorPos(out POINT p);
    [DllImport("user32.dll")] public static extern bool GetCursorInfo(ref CURSORINFO c);
    [DllImport("user32.dll")] public static extern IntPtr LoadCursor(IntPtr inst, IntPtr name);
    [DllImport("user32.dll", SetLastError = true)] public static extern bool SetSystemCursor(IntPtr cursor, uint id);
    [DllImport("user32.dll")] public static extern IntPtr CreateIconIndirect(ref ICONINFO i);
    [DllImport("user32.dll")] public static extern bool DestroyIcon(IntPtr i);
    [DllImport("user32.dll")] public static extern bool DrawIconEx(IntPtr dc, int x, int y, IntPtr icon, int w, int h, int step, IntPtr brush, int flags);
    [DllImport("user32.dll", SetLastError = true)] public static extern bool SystemParametersInfo(uint a, uint b, IntPtr c, uint d);
    [DllImport("user32.dll")] public static extern short GetAsyncKeyState(int k);
    [DllImport("user32.dll")] public static extern int GetSystemMetrics(int i);
    [DllImport("user32.dll", SetLastError = true)] public static extern bool RegisterRawInputDevices(RAWDEVICE[] d, int n, int size);
    [DllImport("user32.dll")] public static extern int GetRawInputData(IntPtr h, int cmd, byte[] data, ref int size, int header);
    [DllImport("user32.dll")] public static extern bool GetLastInputInfo(ref LASTINPUT l);
    [DllImport("user32.dll")] public static extern bool GetGUIThreadInfo(uint thread, ref GUITHREAD g);
    [DllImport("user32.dll")] public static extern IntPtr GetForegroundWindow();
    [DllImport("user32.dll")] public static extern IntPtr WindowFromPoint(POINT p);
    [DllImport("user32.dll")] public static extern bool GetWindowRect(IntPtr h, out RECT r);
    [DllImport("user32.dll")] public static extern uint GetWindowThreadProcessId(IntPtr h, out uint pid);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] public static extern int GetClassName(IntPtr h, StringBuilder name, int max);
    [DllImport("kernel32.dll", CharSet = CharSet.Unicode)] public static extern bool QueryFullProcessImageName(IntPtr process, int flags, StringBuilder name, ref int size);
    [DllImport("user32.dll")] public static extern IntPtr OpenInputDesktop(int flags, bool inherit, uint access);
    [DllImport("user32.dll")] public static extern bool CloseDesktop(IntPtr d);
    [DllImport("kernel32.dll")] public static extern IntPtr OpenProcess(uint access, bool inherit, uint pid);
    [DllImport("kernel32.dll")] public static extern IntPtr GetCurrentProcess();
    [DllImport("kernel32.dll")] public static extern bool CloseHandle(IntPtr h);
    [DllImport("advapi32.dll")] public static extern bool OpenProcessToken(IntPtr process, uint access, out IntPtr token);
    [DllImport("advapi32.dll")] public static extern bool GetTokenInformation(IntPtr token, int what, out int value, int size, out int used);
    [DllImport("user32.dll")] public static extern IntPtr MonitorFromPoint(POINT p, int flags);
    [DllImport("user32.dll")] public static extern bool GetMonitorInfo(IntPtr m, ref MONITORINFO i);
    [DllImport("user32.dll", SetLastError = true)] public static extern bool RegisterHotKey(IntPtr h, int id, int mods, int key);
    [DllImport("user32.dll")] public static extern bool UnregisterHotKey(IntPtr h, int id);
    [DllImport("user32.dll", SetLastError = true)] public static extern int SendInput(int n, MOUSEINPUT[] i, int size);
    [DllImport("shcore.dll")] public static extern int GetDpiForMonitor(IntPtr m, int type, out uint x, out uint y);
    [DllImport("dwmapi.dll")] public static extern int DwmFlush();
    [DllImport("shell32.dll")] public static extern int SHQueryUserNotificationState(out int state);
    [DllImport("winmm.dll")] public static extern uint timeBeginPeriod(uint ms);

    public static double Scale(POINT p) => GetDpiForMonitor(MonitorFromPoint(p, 2), 0, out var x, out _) == 0 && x > 0 ? x / 96.0 : 1;
}

/// How much of the mouse Windows lets us hear right now.
enum Hearing { all, administrator, elsewhere }     // elsewhere: the permission, lock or sign-in screen
static class Reach
{
    static readonly bool weAreAdministrator = Administrator(Native.GetCurrentProcess()); static uint lastPid; static bool lastAnswer;
    public static Hearing Now()
    {
        var d = Native.OpenInputDesktop(0, false, 1); if (d == IntPtr.Zero) return Hearing.elsewhere; Native.CloseDesktop(d);
        if (weAreAdministrator) return Hearing.all;
        Native.GetWindowThreadProcessId(Native.GetForegroundWindow(), out uint pid); if (pid == 0) return Hearing.all;
        if (pid != lastPid)
        {
            var p = Native.OpenProcess(0x1000, false, pid); lastAnswer = p == IntPtr.Zero || Administrator(p); lastPid = pid;
            if (p != IntPtr.Zero) Native.CloseHandle(p);
        }
        return lastAnswer ? Hearing.administrator : Hearing.all;
    }
    /// Being refused an answer also means the program stands above us.
    static bool Administrator(IntPtr process)
    {
        if (!Native.OpenProcessToken(process, 8, out var t)) return true;
        try { return !Native.GetTokenInformation(t, 20, out int on, 4, out _) || on != 0; } finally { Native.CloseHandle(t); }
    }
}

/// The Windows shell surfaces that draw above the animal (Start, Search,
/// taskbar flyouts, Task View): there the normal arrow must come back, or
/// there is nothing visible to click with.
static class ShellUi
{
    static readonly string[] Processes = { "StartMenuExperienceHost", "SearchHost", "SearchUI", "ShellExperienceHost", "TextInputHost" };
    static readonly string[] Classes = { "Shell_TrayWnd", "Shell_SecondaryTrayWnd", "NotifyIconOverflowWindow", "TopLevelWindowForOverflowXamlIsland", "MultitaskingViewFrame", "TaskSwitcherWnd", "XamlExplorerHostIslandWindow" };
    public static bool IsShellProcess(string name)
    {
        if (string.IsNullOrEmpty(name)) return false;
        if (name.EndsWith(".exe", StringComparison.OrdinalIgnoreCase)) name = name.Substring(0, name.Length - 4);
        foreach (var p in Processes) if (string.Equals(name, p, StringComparison.OrdinalIgnoreCase)) return true;
        return false;
    }
    public static bool IsShellClass(string name)
    {
        if (string.IsNullOrEmpty(name)) return false;
        foreach (var c in Classes) if (string.Equals(name, c, StringComparison.Ordinal)) return true;
        return false;
    }
    static IntPtr lastWindow; static uint lastPid; static bool lastShell;
    public static bool Foreground()
    {
        var h = Native.GetForegroundWindow(); if (h == IntPtr.Zero) return false;
        Native.GetWindowThreadProcessId(h, out uint pid);
        if (h == lastWindow && pid == lastPid) return lastShell;
        var cls = new StringBuilder(256);
        bool shell = Native.GetClassName(h, cls, cls.Capacity) > 0 && IsShellClass(cls.ToString());
        if (!shell && pid != 0)
        {
            var process = Native.OpenProcess(0x1000, false, pid);   // PROCESS_QUERY_LIMITED_INFORMATION
            if (process != IntPtr.Zero)
            {
                try
                {
                    var path = new StringBuilder(1024); int size = path.Capacity;
                    if (Native.QueryFullProcessImageName(process, 0, path, ref size))
                    {
                        string full = path.ToString(); int slash = full.LastIndexOf('\\');
                        shell = IsShellProcess(slash >= 0 ? full.Substring(slash + 1) : full);
                    }
                }
                finally { Native.CloseHandle(process); }
            }
        }
        lastWindow = h; lastPid = pid; lastShell = shell; return shell;
    }
}

/// Swaps Windows' arrow for a dot (or for nothing). By default text, hand and
/// resize pointers carry meaning and stay as they are; the optional full-pointer
/// setting replaces every system shape too, and the animal shows the meaning.
static class SystemPointer
{
    static readonly uint[] Ids = { 32512, 32650 };      // the arrow, and the arrow with a spinner
    // Every standard shape: arrow, I-beam, wait, cross, up, size variants,
    // no, hand, app-starting, help, pin, person.
    static readonly uint[] AllIds = { 32512, 32513, 32514, 32515, 32516, 32640, 32641, 32642, 32643, 32644, 32645, 32646, 32648, 32649, 32650, 32651, 32671, 32672 };
    public static readonly IntPtr Arrow = Native.LoadCursor(IntPtr.Zero, (IntPtr)32512), Starting = Native.LoadCursor(IntPtr.Zero, (IntPtr)32650), Wait = Native.LoadCursor(IntPtr.Zero, (IntPtr)32514);
    static readonly object gate = new object(); static bool changed;
    static readonly System.Collections.Generic.Dictionary<IntPtr, uint> kinds = new System.Collections.Generic.Dictionary<IntPtr, uint>();

    public static void Replace(bool dot, double scale) => Replace(dot, scale, false);
    public static void Replace(bool dot, double scale, bool full)
    {
        lock (gate)
        {
            foreach (var id in full ? AllIds : Ids) { var c = Make(dot, scale); if (c != IntPtr.Zero && !Native.SetSystemCursor(c, id)) Native.DestroyIcon(c); }    // Windows takes over the cursor it is given
            changed = true; RefreshKinds();
        }
    }
    /// Which standard shape Windows is showing, even after full replacement:
    /// each replaced resource keeps its own handle, distinct per shape, so the
    /// current handle still tells hand (32649) from I-beam (32513). Custom app
    /// cursors match nothing and return 0. Call after replace/restore.
    public static void RefreshKinds()
    {
        lock (gate) { kinds.Clear(); foreach (var id in AllIds) { var h = Native.LoadCursor(IntPtr.Zero, (IntPtr)id); if (h != IntPtr.Zero && !kinds.ContainsKey(h)) kinds[h] = id; } }
    }
    public static uint Kind(IntPtr cursor) { lock (gate) { if (kinds.Count == 0) RefreshKinds(); return kinds.TryGetValue(cursor, out var id) ? id : 0; } }
    public static bool IsReadyKind(uint id) => id == 32649 || id == 32513;   // hand over a link/button, I-beam over text
    public static bool IsBusyKind(uint id) => id == 32514 || id == 32650;    // wait, app-starting (existing loading cue)
    public static bool IsResizeKind(uint id) => id >= 32640 && id <= 32646 && id != 32641;   // size variants + size-all
    /// Outward direction from the window edge under the pointer, ground angle
    /// (y up): right edge 0, top pi/2, left pi, bottom -pi/2, corners diagonal.
    /// The animal grips that edge and leans/pulls outward, never stretching.
    public static double EdgePullAngle(Native.POINT at, uint kind)
    {
        var h = Native.WindowFromPoint(at); if (h == IntPtr.Zero || !Native.GetWindowRect(h, out var r)) return 0;
        double dl = at.x - r.l, dr = r.r - at.x, dt = at.y - r.t, db = r.b - at.y;
        double sx = dl < dr ? -1 : 1, sy = dt < db ? 1 : -1;   // nearest side; screen top = ground +y
        switch (kind)
        {
            case 32644: return sx > 0 ? 0 : Math.PI;                       // size WE
            case 32645: return sy > 0 ? Math.PI / 2 : -Math.PI / 2;        // size NS
            case 32642: return Math.Atan2(sy, sx);                          // size NWSE: nearest corner
            case 32643: return Math.Atan2(sy, sx);                          // size NESW: nearest corner
            default: return Math.Min(dl, dr) < Math.Min(dt, db) ? (sx > 0 ? 0 : Math.PI) : (sy > 0 ? Math.PI / 2 : -Math.PI / 2);
        }
    }
    public static void Restore(bool force = false) { lock (gate) { if (!changed && !force) return; Native.SystemParametersInfo(0x57, 0, IntPtr.Zero, 0); changed = false; RefreshKinds(); } }   // reload the user's own set

    static IntPtr Make(bool dot, double scale)
    {
        int n = Math.Max(32, Native.GetSystemMetrics(13));
        using (var s = new Surface(n, n))
        {
            s.Clear();
            if (dot) using (var g = System.Drawing.Graphics.FromImage(s.bmp))
                {
                    float r = 4.5f * (float)scale, m = n / 2f; g.SmoothingMode = System.Drawing.Drawing2D.SmoothingMode.AntiAlias;
                    g.FillEllipse(System.Drawing.Brushes.White, m - r, m - r, 2 * r, 2 * r); float q = r - 1.5f * (float)scale;
                    using (var b = new System.Drawing.SolidBrush(System.Drawing.Color.FromArgb(64, 64, 64))) g.FillEllipse(b, m - q, m - q, 2 * q, 2 * q);
                }
            var pixels = new byte[n * n * 4]; Marshal.Copy(s.bits, pixels, 0, pixels.Length);
            int row = (n + 15) / 16 * 2; var mask = new byte[row * n]; for (int i = 0; i < mask.Length; i++) mask[i] = 255;
            var info = new Native.ICONINFO { x = n / 2, y = n / 2, mask = Native.CreateBitmap(n, n, 1, 1, mask), color = Native.CreateBitmap(n, n, 1, 32, pixels) };
            var c = Native.CreateIconIndirect(ref info); Native.DeleteObject(info.mask); Native.DeleteObject(info.color); return c;
        }
    }
    /// What the arrow looks like right now, as a number. For the tests.
    public static unsafe long Fingerprint()
    {
        using (var s = new Surface(64, 64))
        {
            s.Clear(); Native.DrawIconEx(s.dc, 0, 0, Native.LoadCursor(IntPtr.Zero, (IntPtr)32512), 64, 64, 0, IntPtr.Zero, 3); Native.GdiFlush();
            long h = 17; var p = (uint*)s.bits; for (int i = 0; i < 64 * 64; i++) h = h * 31 + p[i]; return h;
        }
    }
}

static class SystemVolume
{
    [ComImport, Guid("BCDE0395-E52F-467C-8E3D-C4579291692E")] class Enumerator { }
    [ComImport, Guid("A95664D2-9614-4F35-A746-DE8DB63617E6"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface IEnumerator { [PreserveSig] int EnumAudioEndpoints(int flow, int mask, out IntPtr list); [PreserveSig] int GetDefaultAudioEndpoint(int flow, int role, out IDevice d); }
    [ComImport, Guid("D666063F-1587-4E43-81F1-B948E807363F"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface IDevice { [PreserveSig] int Activate(ref Guid iid, int ctx, IntPtr p, [MarshalAs(UnmanagedType.IUnknown)] out object o); }
    [ComImport, Guid("5CDF2C82-841E-4546-9722-0CF74078229A"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface IVolume
    {
        [PreserveSig] int RegisterControlChangeNotify(IntPtr n); [PreserveSig] int UnregisterControlChangeNotify(IntPtr n); [PreserveSig] int GetChannelCount(out int n);
        [PreserveSig] int SetMasterVolumeLevel(float db, IntPtr ctx); [PreserveSig] int SetMasterVolumeLevelScalar(float v, IntPtr ctx); [PreserveSig] int GetMasterVolumeLevel(out float db); [PreserveSig] int GetMasterVolumeLevelScalar(out float v);
        [PreserveSig] int SetChannelVolumeLevel(int c, float db, IntPtr ctx); [PreserveSig] int SetChannelVolumeLevelScalar(int c, float v, IntPtr ctx); [PreserveSig] int GetChannelVolumeLevel(int c, out float db); [PreserveSig] int GetChannelVolumeLevelScalar(int c, out float v);
        [PreserveSig] int SetMute(bool m, IntPtr ctx); [PreserveSig] int GetMute(out bool m);
    }
    static IEnumerator all;
    public static float? Read()
    {
        try
        {
            all = all ?? (IEnumerator)new Enumerator();
            if (all.GetDefaultAudioEndpoint(0, 1, out var d) != 0) return null;      // no speakers
            var iid = typeof(IVolume).GUID; int hr = d.Activate(ref iid, 23, IntPtr.Zero, out var o); Marshal.ReleaseComObject(d);
            if (hr != 0) return null;
            var v = (IVolume)o; v.GetMute(out var mute); v.GetMasterVolumeLevelScalar(out var x); Marshal.ReleaseComObject(o); return mute ? 0 : x;
        }
        catch (COMException) { all = null; return null; }
    }
}
