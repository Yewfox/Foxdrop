using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;

using System.Windows.Media.Effects;
using System.Windows.Threading;
using Lume.Interop;
using Lume.Controls;
using Lume.Services;
using Microsoft.Win32;

namespace Lume;

public partial class DockLyricsWindow
{
    // ─────────────────────────────────────────────── taskbar placement

    private void RefreshTaskbarLayout(bool forceProbe)
    {
        bool full=NativeMethods.IsApplicationFullscreenOnPrimary(Environment.ProcessId);
        if(full && (_settings.DockLyricsHideFullscreen && !_settings.GameLyrics))return;
        // Avoid synchronous Explorer UI Automation while a game owns the screen.
        TaskbarMetrics m = full ? _metrics : TaskbarLayout.Probe(forceProbe);
        if(full && (!m.Usable || m.Bottom>NativeMethods.GetSystemMetrics(1) ||
            !TaskbarPlacementSolver.Compute(m,_settings.DockLyricsWidth).Visible))
        {
            // A fullscreen application may push Shell_TrayWnd off the monitor.
            int w=NativeMethods.GetSystemMetrics(0), h=NativeMethods.GetSystemMetrics(1);
            double scale=VisualTreeHelper.GetDpi(this).DpiScaleX;
            int top=h-(int)Math.Round(48*scale);
            if(w>0 && top>=0)m=new TaskbarMetrics(true,0,top,w,h,w,w,w,scale,
                long.MinValue ^ ((long)w<<32) ^ (uint)top);
        }
        _metrics = m;
        if (!m.Usable)
        {
            _taskbarAvailable = false;
            _metricsAppliedKey = 0;
            return;
        }
        bool layoutChanged = m.ClusterLeft != _appliedClusterLeft || m.ClusterRight != _appliedClusterRight || m.TrayLeft != _appliedTrayLeft;
        if (!_taskbarAvailable || forceProbe || _placementDirty || m.Key != _metricsAppliedKey || layoutChanged) PlaceOnTaskbar(m);

    }

    private void PlaceOnTaskbar(TaskbarMetrics m)
    {
        double scale = m.DpiScale > 0.1 ? m.DpiScale : 1.0;
        TaskbarPlacement placement = TaskbarPlacementSolver.Compute(m, _settings.DockLyricsWidth);
        _appliedClusterLeft = m.ClusterLeft;
        _appliedClusterRight = m.ClusterRight;
        _appliedTrayLeft = m.TrayLeft;
        if (!placement.Visible)
        {
            // Both blank taskbar regions are occupied. Withdraw rather than cover app icons.
            _taskbarAvailable = false;
            return;
        }
        int xPx = placement.X;
        int widthPx = placement.Width;
        int heightPx = placement.Height;
        bool sameBounds = _taskbarAvailable && _metricsAppliedKey == m.Key
            && _windowLeftPx == xPx && _windowTopPx == placement.Y && _windowWidthPx == widthPx && _windowHeightPx == heightPx
            && Math.Abs(_barWidth - widthPx / scale) < 0.001 && Math.Abs(_barHeight - heightPx / scale) < 0.001;
        _backgroundInk.Invalidate();
        _windowLeftPx = xPx;
        _windowTopPx = placement.Y;
        _windowWidthPx = widthPx;
        _windowHeightPx = heightPx;
        _barWidth = widthPx / scale;
        _barHeight = heightPx / scale;
        _metricsAppliedKey = m.Key;
        _placementDirty = false;
        if (sameBounds)
        {
            _taskbarAvailable = true;
            return;
        }
        Width = _barWidth;
        Height = _barHeight;
        Left = xPx / scale;
        Top = placement.Y / scale;
        DockRoot.Width = _barWidth;
        DockRoot.Height = _barHeight;
        _taskbarAvailable = true;
        if (_hwnd != IntPtr.Zero)
        {
            NativeMethods.SetWindowPos(_hwnd, NativeMethods.HwndTopmost, xPx, placement.Y, widthPx, heightPx,
                NativeMethods.SwpNoActivate | NativeMethods.SwpNoOwnerZOrder);
        }
        ApplyTextLayout();
    }

    private void RaiseAboveTaskbar()
    {
        if (_hwnd == IntPtr.Zero || !IsVisible) return;
        NativeMethods.SetWindowPos(_hwnd, NativeMethods.HwndTopmost, 0, 0, 0, 0,
            NativeMethods.SwpNoMove | NativeMethods.SwpNoSize | NativeMethods.SwpNoActivate | NativeMethods.SwpNoOwnerZOrder);
    }

    internal void NotifyShellChanged()
    {
        if (_disposed) return;
        RefreshTaskbarLayout(forceProbe: false);
        RefreshInkIfDue(force: true);
        if (IsVisible) RaiseAboveTaskbar();
        UpdateVisibility();
    }
}
