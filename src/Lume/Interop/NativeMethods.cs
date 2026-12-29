using System.Runtime.InteropServices;

namespace Lume.Interop;

internal static class NativeMethods
{
    [StructLayout(LayoutKind.Sequential)]
    internal struct POINT
    {
        public int X;
        public int Y;
    }

    private const uint WdaNone = 0x00000000;
    private const uint WdaExcludeFromCapture = 0x00000011;

    [DllImport("user32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool SetWindowDisplayAffinity(IntPtr hwnd, uint affinity);

    [DllImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    internal static extern bool GetCursorPos(out POINT point);

    [DllImport("user32.dll")]
    internal static extern IntPtr GetForegroundWindow();

    [DllImport("dwmapi.dll")]
    internal static extern int DwmFlush();

    [StructLayout(LayoutKind.Sequential)]
    internal struct RECT
    {
        public int Left;
        public int Top;
        public int Right;
        public int Bottom;
    }

    [DllImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    internal static extern bool GetWindowRect(IntPtr hwnd, out RECT rect);

    [DllImport("user32.dll")]
    internal static extern uint GetWindowThreadProcessId(IntPtr hwnd, out uint processId);

    [DllImport("user32.dll", CharSet = CharSet.Unicode)]
    private static extern int GetClassName(IntPtr hwnd, System.Text.StringBuilder name, int maxCount);

    [DllImport("user32.dll")]
    internal static extern int GetSystemMetrics(int index);

    [DllImport("user32.dll", CharSet = CharSet.Unicode)]
    internal static extern IntPtr FindWindowW(string? className, string? windowName);

    [DllImport("user32.dll", CharSet = CharSet.Unicode)]
    internal static extern IntPtr FindWindowExW(IntPtr parent, IntPtr after, string? className, string? windowName);

    [DllImport("user32.dll")]
    internal static extern uint GetDpiForWindow(IntPtr hwnd);

    [DllImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    internal static extern bool IsWindowVisible(IntPtr hwnd);

    [DllImport("user32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    internal static extern bool SetWindowPos(IntPtr hwnd, IntPtr insertAfter, int x, int y, int cx, int cy, uint flags);

    internal static readonly IntPtr HwndTopmost = new(-1);
    internal const uint SwpNoActivate = 0x0010;
    internal const uint SwpNoOwnerZOrder = 0x0200;
    internal const uint SwpNoMove = 0x0002;
    internal const uint SwpNoSize = 0x0001;
    internal const uint SwpNoZOrder = 0x0004;
    internal const uint SwpNoRedraw = 0x0008;

    [DllImport("user32.dll", EntryPoint = "GetWindowLongPtrW", SetLastError = true)]
    private static extern IntPtr GetWindowLongPtr(IntPtr hwnd, int index);

    [DllImport("user32.dll", EntryPoint = "SetWindowLongPtrW", SetLastError = true)]
    private static extern IntPtr SetWindowLongPtr(IntPtr hwnd, int index, IntPtr value);

    /// <summary>Make an overlay click-through and non-activating (WS_EX_TRANSPARENT | TOOLWINDOW | NOACTIVATE).</summary>
    internal static void PassPointer(IntPtr hwnd,bool on)
    {
        var original=GetWindowLongPtr(hwnd,-20).ToInt64();
        SetWindowLongPtr(hwnd,-20,new IntPtr(on?original|32L:original&~32L));
    }
    internal static bool IsClickThrough(IntPtr hwnd) => (GetWindowLongPtr(hwnd,-20).ToInt64() & 0x20)!=0;
    internal static void MakeClickThrough(IntPtr hwnd, bool enabled = true)
    {
        if (hwnd == IntPtr.Zero) return;
        const int GwlExStyle = -20;
        const long WsExTransparent = 0x00000020L;
        const long WsExToolWindow = 0x00000080L;
        const long WsExNoActivate = 0x08000000L;
        long style = GetWindowLongPtr(hwnd, GwlExStyle).ToInt64();
        SetWindowLongPtr(hwnd, GwlExStyle, new IntPtr((enabled ? style | WsExTransparent : style & ~WsExTransparent) | WsExToolWindow | WsExNoActivate));
    }

    [DllImport("user32.dll",EntryPoint="GetWindow")]
    private static extern IntPtr WindowInOrder(IntPtr hwnd,uint command);

    // Repair only lost topmost status or a foreground window covering the lyrics.
    // Do not continuously reorder our own two overlay windows.
    private static bool TaskbarAbove(IntPtr hwnd)
    {
        if(!GetWindowRect(hwnd,out var box))return false;
        bool Covers(IntPtr bar)
        {
            if(bar==0 || !IsWindowVisible(bar) || !GetWindowRect(bar,out var r) ||
                r.Right<=box.Left || r.Left>=box.Right || r.Bottom<=box.Top || r.Top>=box.Bottom)return false;
            var p=hwnd;
            for(int i=0;i<128 && (p=WindowInOrder(p,3))!=0;i++)
                if(p==bar)return true;
            return false;
        }
        if(Covers(FindWindowW("Shell_TrayWnd",null)))return true;
        IntPtr secondary=0;
        for(int i=0;i<32;i++){
            secondary=FindWindowExW(0,secondary,"Shell_SecondaryTrayWnd",null);
            if(secondary==0)break;
            if(Covers(secondary))return true;
        }
        return false;
    }

    internal static void KeepLyricsAboveForeground(IntPtr hwnd,bool checkTaskbars=false)
    {
        if(hwnd==IntPtr.Zero || !IsWindowVisible(hwnd))return;
        const long TopmostStyle=0x8;
        if((GetWindowLongPtr(hwnd,-20).ToInt64()&TopmostStyle)!=0 && !(checkTaskbars && TaskbarAbove(hwnd)))
        {
            var fg=GetForegroundWindow();
            if(fg==IntPtr.Zero || fg==hwnd)return;
            GetWindowThreadProcessId(fg,out uint pid);
            if(pid==Environment.ProcessId || !GetWindowRect(fg,out var a) || !GetWindowRect(hwnd,out var b) ||
                a.Right<=b.Left || a.Left>=b.Right || a.Bottom<=b.Top || a.Top>=b.Bottom)return;
            var above=hwnd;
            for(int i=0;i<128 && above!=IntPtr.Zero && above!=fg;i++)
                above=WindowInOrder(above,3); // GW_HWNDPREV
            if(above!=fg)return;
        }
        SetWindowPos(hwnd,HwndTopmost,0,0,0,0,SwpNoMove|SwpNoSize|SwpNoActivate|SwpNoOwnerZOrder);
    }

    internal static bool IsApplicationFullscreenOnPrimary(int ownProcessId) =>
        IsApplicationFullscreen(ownProcessId, true);

    internal static bool IsApplicationFullscreen(int ownProcessId, bool primaryOnly=false)
    {
        IntPtr fg = GetForegroundWindow();
        if (fg == IntPtr.Zero) return false;
        try
        {
            GetWindowThreadProcessId(fg, out uint pid);
            if (pid == ownProcessId) return false;
            var cls = new System.Text.StringBuilder(96);
            GetClassName(fg, cls, cls.Capacity);
            string name = cls.ToString();
            if (name is "Progman" or "WorkerW" or "Shell_TrayWnd" or "Shell_SecondaryTrayWnd" or "Windows.UI.Core.CoreWindow" or "ApplicationManager_ImmersiveShellWindow") return false;
            if (!GetWindowRect(fg, out RECT rect)) return false;
            if (!primaryOnly)
            {
                var bounds=System.Windows.Forms.Screen.FromHandle(fg).Bounds;
                return rect.Left<=bounds.Left && rect.Top<=bounds.Top &&
                    rect.Right>=bounds.Right && rect.Bottom>=bounds.Bottom;
            }
            int sw = GetSystemMetrics(0); // SM_CXSCREEN primary
            int sh = GetSystemMetrics(1); // SM_CYSCREEN primary
            if (sw <= 0 || sh <= 0) return false;
            // Fullscreen games/videos cover the monitor bounds, including where the taskbar sleeps.
            return rect.Left <= 0 && rect.Top <= 0 && rect.Right >= sw && rect.Bottom >= sh;
        }
        catch
        {
            return false;
        }
    }

    [DllImport("winmm.dll")]
    internal static extern uint timeBeginPeriod(uint uMilliseconds);

    [DllImport("winmm.dll")]
    internal static extern uint timeEndPeriod(uint uMilliseconds);

    /// <summary>
    /// While true, screen-capture APIs (including our own CopyFromScreen backdrop sample) see straight
    /// through the layered window to the real desktop behind it. The window stays visible on the display.
    /// We only hold this for the few dozen milliseconds needed to sample, so the widget remains
    /// capturable by normal screenshot and recording tools the rest of the time.
    /// </summary>
    public static bool TrySetCaptureExclusion(IntPtr hwnd, bool excluded)
        => hwnd != IntPtr.Zero && SetWindowDisplayAffinity(hwnd, excluded ? WdaExcludeFromCapture : WdaNone);
}
