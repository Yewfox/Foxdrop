using System.Windows.Automation;
using Lume.Interop;

namespace Lume.Services;

/// <summary>
/// Physical-pixel snapshot of the real primary Windows taskbar plus the free horizontal
/// regions between the centered app cluster and the system tray.
/// </summary>
internal readonly record struct TaskbarMetrics(
    bool Usable,
    int Left,
    int Top,
    int Right,
    int Bottom,
    int ClusterLeft,
    int ClusterRight,
    int TrayLeft,
    double DpiScale,
    long Key)
{
    public static TaskbarMetrics Unavailable => new(false, 0, 0, 0, 0, 0, 0, 0, 1.0, 0);
}

/// <summary>
/// Reads the real taskbar geometry. Shell_TrayWnd gives exact screen bounds; UI Automation
/// contributes the bounds of the centered app buttons and tray icons so lyrics can occupy
/// the blank taskbar area without covering pinned or running apps.
/// </summary>
internal static class TaskbarLayout
{
    private static readonly object Gate = new();
    private static bool _hasCluster;
    private static long _clusterKey;
    private static int _clusterLeft;
    private static int _clusterRight;
    private static int _trayLeft;
    private static bool _centered;
    private static int _startLeftOffset;
    private static int _clusterRightOffset;

    internal static TaskbarMetrics Probe(bool refreshCluster = false)
    {
        lock (Gate)
        {
            IntPtr taskbar = NativeMethods.FindWindowW("Shell_TrayWnd", null);
            if (taskbar == IntPtr.Zero || !NativeMethods.IsWindowVisible(taskbar)) return TaskbarMetrics.Unavailable;
            if (!NativeMethods.GetWindowRect(taskbar, out NativeMethods.RECT rect)) return TaskbarMetrics.Unavailable;
            int w = rect.Right - rect.Left;
            int h = rect.Bottom - rect.Top;
            int screenH = NativeMethods.GetSystemMetrics(1);
            // Auto-hidden taskbars slide off screen; do not float a replacement above the desktop.
            if (WindowsEdition.Is10 && (h >= w || rect.Top <= 0)) return TaskbarMetrics.Unavailable;
            if (w < 200 || h < 20 || rect.Bottom <= 0 || rect.Top >= screenH - 2) return TaskbarMetrics.Unavailable;

            uint dpi = NativeMethods.GetDpiForWindow(taskbar);
            double scale = dpi is >= 72 and <= 480 ? dpi / 96.0 : 1.0;
            long key = ((long)rect.Left << 40) ^ ((long)rect.Top << 24) ^ ((long)rect.Right << 8) ^ rect.Bottom ^ ((long)dpi << 56);
            if (refreshCluster || !_hasCluster || key != _clusterKey) RefreshCluster(taskbar, rect, scale, key);
            else if (_centered) RefreshCenteredCluster(taskbar, rect, scale);

            int cLeft = Math.Clamp(_clusterLeft, rect.Left, rect.Right);
            int cRight = Math.Clamp(_clusterRight, cLeft, rect.Right);
            int tray = Math.Clamp(_trayLeft, cLeft, rect.Right);
            return new TaskbarMetrics(true, rect.Left, rect.Top, rect.Right, rect.Bottom, cLeft, cRight, tray, scale, key);
        }
    }

    internal static bool CenteredCached { get { lock (Gate) return _hasCluster && _centered; } }

    /// <summary>
    /// On the default centered Windows 11 taskbar the Start button rect is a cheap native
    /// child window and the app cluster shifts with it. Tracking Start avoids enumerating the
    /// whole XAML accessibility tree on every placement check.
    /// </summary>
    private static void RefreshCenteredCluster(IntPtr taskbar, NativeMethods.RECT rect, double scale)
    {
        IntPtr start = NativeMethods.FindWindowExW(taskbar, IntPtr.Zero, "Start", null);
        if (start == IntPtr.Zero || !NativeMethods.GetWindowRect(start, out NativeMethods.RECT sr)) return;
        int newLeft = Math.Clamp(sr.Left + _startLeftOffset, rect.Left, rect.Right);
        int newRight = Math.Clamp(sr.Right + _clusterRightOffset, newLeft, rect.Right);
        _clusterLeft = newLeft;
        _clusterRight = newRight;
        IntPtr tray = NativeMethods.FindWindowExW(taskbar, IntPtr.Zero, "TrayNotifyWnd", null);
        if (tray != IntPtr.Zero && NativeMethods.GetWindowRect(tray, out NativeMethods.RECT tr) && tr.Right > tr.Left)
            _trayLeft = Math.Clamp(tr.Left, Math.Min(rect.Right, newLeft + 80), rect.Right);
    }

    private static void RefreshCluster(IntPtr taskbar, NativeMethods.RECT rect, double scale, long key)
    {
        int trayLeft = rect.Right - (int)Math.Round(257 * scale);
        IntPtr tray = NativeMethods.FindWindowExW(taskbar, IntPtr.Zero, "TrayNotifyWnd", null);
        if (tray != IntPtr.Zero && NativeMethods.GetWindowRect(tray, out NativeMethods.RECT tr) && tr.Right > tr.Left)
            trayLeft = tr.Left;

        int left = int.MaxValue, right = int.MinValue;
        int startRectLeft = 0, startRectRight = 0;
        IntPtr startWindow = NativeMethods.FindWindowExW(taskbar, IntPtr.Zero, "Start", null);
        bool hasStartRect = false;
        if (startWindow != IntPtr.Zero && NativeMethods.GetWindowRect(startWindow, out NativeMethods.RECT startR) && startR.Right > startR.Left)
        {
            hasStartRect = true;
            startRectLeft = startR.Left;
            startRectRight = startR.Right;
        }
        try
        {
            AutomationElement root = AutomationElement.FromHandle(taskbar);
            AutomationElementCollection buttons = root.FindAll(TreeScope.Descendants,
                new PropertyCondition(AutomationElement.ControlTypeProperty, ControlType.Button));
            for (int i = 0; i < buttons.Count; i++)
            {
                AutomationElement button = buttons[i];
                System.Windows.Rect r;
                string id;
                try
                {
                    r = button.Current.BoundingRectangle;
                    id = button.Current.AutomationId ?? "";
                }
                catch (ElementNotAvailableException) { continue; }
                if (r.IsEmpty || r.Width < 8 || r.Height < 12 || double.IsInfinity(r.Left) || double.IsNaN(r.Left)) continue;
                int l = (int)Math.Round(r.Left), rt = (int)Math.Round(r.Right);
                int cy = (int)Math.Round(r.Top + r.Height / 2.0);
                if (cy < rect.Top - 2 || cy > rect.Bottom + 2 || l < rect.Left - 2 || rt > rect.Right + 2) continue;
                if (WindowsEdition.Is10 && (l >= trayLeft || rt > trayLeft + 2)) continue;
                if (id == "SystemTrayIcon")
                {
                    trayLeft = Math.Min(trayLeft, l);
                    continue;
                }
                left = Math.Min(left, l);
                right = Math.Max(right, rt);
            }
        }
        catch
        {
            // Explorer busy or UIA unavailable: use deterministic shell-child fallbacks below.
        }

        if (left == int.MaxValue)
        {
            IntPtr start = NativeMethods.FindWindowExW(taskbar, IntPtr.Zero, "Start", null);
            if (start != IntPtr.Zero && NativeMethods.GetWindowRect(start, out NativeMethods.RECT sr))
            {
                left = sr.Left;
                right = sr.Right + (int)Math.Round(440 * scale);
            }
            else
            {
                left = rect.Left + (int)Math.Round((rect.Right - rect.Left) * 0.30);
                right = rect.Left + (int)Math.Round((rect.Right - rect.Left) * 0.64);
            }
        }
        // Classic Explorer reserves search, Start and pinned apps at the left.
        if (WindowsEdition.Is10)
        {
            left = rect.Left;
            right = Math.Max(right,rect.Left + (int)(360 * scale));
        }
        left = Math.Clamp(left, rect.Left, rect.Right);
        right = Math.Clamp(right, left, Math.Max(left, trayLeft));
        trayLeft = Math.Clamp(trayLeft, Math.Min(rect.Right, left + 80), rect.Right);
        if (trayLeft <= left) trayLeft = rect.Right;
        _clusterLeft = left;
        _clusterRight = right;
        _trayLeft = trayLeft;
        _clusterKey = key;
        _hasCluster = true;
        _centered = !WindowsEdition.Is10 && hasStartRect && startRectLeft > rect.Left + (rect.Right - rect.Left) * 0.20;
        _startLeftOffset = _centered ? left - startRectLeft : 0;
        _clusterRightOffset = _centered ? right - startRectRight : 0;
    }

    internal static void InvalidateCacheForTest()
    {
        lock (Gate) _hasCluster = false;
    }
}

internal readonly record struct TaskbarPlacement(bool Visible, int X, int Y, int Width, int Height)
{
    public static TaskbarPlacement Hidden => new(false, 0, 0, 0, 0);
}

/// <summary>Pure placement solver for the transparent taskbar text layer.</summary>
internal static class TaskbarPlacementSolver
{
    internal const double SideMarginDip = 8;
    internal const double MinimumWidthDip = 136;

    internal static TaskbarPlacement Compute(TaskbarMetrics m, double desiredWidthDip)
    {
        if (!m.Usable) return TaskbarPlacement.Hidden;
        double scale = m.DpiScale > 0.1 ? m.DpiScale : 1.0;
        int margin = (int)Math.Round(SideMarginDip * scale);
        int desired = (int)Math.Round(Math.Clamp(double.IsFinite(desiredWidthDip) ? desiredWidthDip : 680, 360, 1200) * scale);
        int leftSpace = Math.Max(0, m.ClusterLeft - m.Left - 2 * margin);
        int rightSpace = Math.Max(0, m.TrayLeft - m.ClusterRight - 2 * margin);
        bool useLeft = leftSpace >= desired || (rightSpace < desired && leftSpace >= rightSpace);
        int space = useLeft ? leftSpace : rightSpace;
        int width = Math.Min(desired, space);
        if (width < (int)Math.Round(MinimumWidthDip * scale)) return TaskbarPlacement.Hidden;
        int segmentStart = (useLeft ? m.Left : m.ClusterRight) + margin;
        int x = segmentStart + (space - width) / 2;
        int height = Math.Max(24, m.Bottom - m.Top);
        return new TaskbarPlacement(true, x, m.Top, width, height);
    }
}
