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
    // ─────────────────────────────────────────────── test + preview hooks

    internal bool IsClickThroughConfigured => _clickThroughApplied;
    internal bool IsFullscreenHiddenForTest => _fullscreenBlocked;
    internal bool IsTaskbarAvailableForTest => _taskbarAvailable;
    internal TaskbarMetrics TaskbarMetricsForTest => _metrics;
    internal int WindowLeftPxForTest => _windowLeftPx;
    internal int WindowTopPxForTest => _windowTopPx;
    internal int WindowWidthPxForTest => _windowWidthPx;
    internal int WindowHeightPxForTest => _windowHeightPx;
    internal double BarWidthForTest => _barWidth;
    internal double BarHeightForTest => _barHeight;
    internal double LeftForTest => Left;
    internal double TopForTest => Top;
    internal double WidthForTest => Width;
    internal double HeightForTest => Height;
    internal string CurrentTextForTest => _currentLine;
    internal string NextTextForTest => _nextLine;
    internal bool IsGlassActiveForTest => false;
    internal bool HasGlassFrameForTest => false;

    internal void TriggerGuardForTest() => TickGuard();
    internal void RefreshTaskbarLayoutForTest(bool refreshCluster = true)
    {
        _placementDirty = true;
        RefreshTaskbarLayout(refreshCluster);
        ApplyTextLayout();
        UpdateVisibility();
    }
    internal void SetFullscreenBlockedForTest(bool blocked)
    {
        _fullscreenBlocked = blocked;
        UpdateVisibility();
    }

    internal void RenderTransparentDock(string path, double scale = 2.0)
    {
        DockRoot.Measure(new Size(Width, Height));
        DockRoot.Arrange(new Rect(0, 0, Width, Height));
        DockRoot.UpdateLayout();
        int w = Math.Max(1, (int)Math.Round(Width * scale));
        int h = Math.Max(1, (int)Math.Round(Height * scale));
        var bitmap = new System.Windows.Media.Imaging.RenderTargetBitmap(w, h, 96 * scale, 96 * scale, PixelFormats.Pbgra32);
        bitmap.Render(DockRoot);
        string? dir = Path.GetDirectoryName(path);
        if (!string.IsNullOrEmpty(dir)) Directory.CreateDirectory(dir);
        var encoder = new System.Windows.Media.Imaging.PngBitmapEncoder();
        encoder.Frames.Add(System.Windows.Media.Imaging.BitmapFrame.Create(bitmap));
        using var stream = File.Create(path);
        encoder.Save(stream);
    }
}
