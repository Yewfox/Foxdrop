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

/// <summary>
/// Transparent, click-through lyric text placed inside the real Windows taskbar rectangle.
/// Shell_TrayWnd supplies the exact taskbar bounds; the layer never draws its own capsule,
/// glass panel, shadow, or gap above the taskbar. Fullscreen can retain a bottom overlay.
/// </summary>
public partial class DockLyricsWindow : Window
{
    private const int GuardIntervalMs = 750;
    private const int LayoutRefreshMs = 4000;
    private const double HorizontalTextPadding = 10;

    private readonly WidgetSettings _settings;
    private readonly DispatcherTimer _guardTimer;
    private readonly DispatcherTimer _layoutTimer;
    private readonly SolidColorBrush _inkBrush = new(Color.FromRgb(0xFF, 0xFF, 0xFF));
    private readonly SolidColorBrush _secondaryBrush = new(Color.FromRgb(0xD6, 0xDD, 0xE6));
    private bool _textured;
    private readonly bool _motionEnabled;

    private IntPtr _hwnd;
    private bool _disposed;
    private bool _clickThroughApplied;
    private bool _hostAvailable = true;
    private bool _fullscreenBlocked;
    private long _guardSuppressUntil;
    public void SuppressFullscreenGuardFor(int milliseconds) => _guardSuppressUntil = Math.Max(_guardSuppressUntil, Environment.TickCount64 + milliseconds);
    private bool _taskbarAvailable;
    private bool _halo;
    private int _edgeStrength = -1;
    private bool _inkIsLight = true;
    private long _nextInkCheckTick;

    private TaskbarMetrics _metrics = TaskbarMetrics.Unavailable;
    private long _metricsAppliedKey;
    private int _appliedClusterLeft = -1, _appliedClusterRight = -1, _appliedTrayLeft = -1;
    private bool _placementDirty = true;
    private double _barWidth = 680;
    private double _barHeight = 48;
    private int _windowLeftPx, _windowTopPx, _windowWidthPx, _windowHeightPx;

    internal bool Following=>IsVisible && _flow.Following;
    private readonly LyricFlow _flow = new();
    private LyricFlyout? _flyout;
    private long _hoverSince,_nextHover;
    internal ImageSource? Artwork { get; set; }

    private void UpdateHover()
    {
        if (!_settings.HoverLyrics || !IsVisible || _document is null)
        {
            _hoverSince=0;
            _flyout?.Dismiss();
            return;
        }
        long now=Environment.TickCount64;
        if(now<_nextHover) return;
        _nextHover=now+80;
        if(!NativeMethods.GetCursorPos(out var p)) return;
        double extent=Math.Min(_windowWidthPx,Math.Max(96,(_currentLine.Length+2)*DockCurrentText.FontSize*_metrics.DpiScale));
        double center=_windowLeftPx+_windowWidthPx/2d;
        bool over=Math.Abs(p.X-center)<=extent/2 &&
            p.Y>=_windowTopPx && p.Y<_windowTopPx+_windowHeightPx;
        if(!over && !(_flyout?.ContainsPixel(p.X,p.Y)??false))
        {
            _hoverSince=0;
            _flyout?.Dismiss();
            return;
        }
        if(_hoverSince==0) _hoverSince=now;
        if(now-_hoverSince<280) return;
        _flyout??=new LyricFlyout();
        _flyout.Present(_document,_lastLineIndex,Artwork,_windowLeftPx+_windowWidthPx/2,_windowTopPx,_motionEnabled);
    }

    private int _lastLineIndex = -1;
    private LyricsDocument? _document;
    private string _message = "", _messageSecondary = "", _currentLine = "", _nextLine = "";
    private long _messageExpiresAtMs;
    private bool _hasContent, _hasSession, _isPlaying;
    private double _positionSeconds, _durationSeconds;

    internal LyricPresence Presence { get; }
    public DockLyricsWindow(WidgetSettings settings)
    {
        _settings = settings;
        _motionEnabled = SystemParameters.ClientAreaAnimation
            && Environment.GetEnvironmentVariable("LUME_DISABLE_MOTION") != "1";
        InitializeComponent();
        Ui.Apply(this);
        Presence=new LyricPresence(this,PresenceLayer,settings,_motionEnabled,isDock:true);
        DockCurrentText.Foreground = _inkBrush;
        DockNextText.Foreground = _secondaryBrush;
        _guardTimer = new DispatcherTimer(DispatcherPriority.Background) { Interval = TimeSpan.FromMilliseconds(GuardIntervalMs) };
        _guardTimer.Tick += (_, _) => TickGuard();
        _layoutTimer = new DispatcherTimer(DispatcherPriority.Background) { Interval = TimeSpan.FromMilliseconds(LayoutRefreshMs) };
        _layoutTimer.Tick += (_, _) =>
        {
            RefreshTaskbarLayout(forceProbe: _settings.TaskAvoid || !_taskbarAvailable || !TaskbarLayout.CenteredCached);
            UpdateVisibility();
        };
        SourceInitialized += OnSourceInitialized;
        Closed += OnClosed;
        Configure(settings, first: true);
    }

    public void Configure(WidgetSettings settings, bool first = false)
    {
        if (_disposed) return;
        ConfigureReview();
        _barWidth = Math.Clamp(settings.DockLyricsWidth, 360, 1200);
        _backgroundInk.Invalidate();
        DockRoot.Opacity = Math.Clamp(settings.DockLyricsOpacity, 0.5, 1.0);
        ApplyInk();
        _placementDirty = true;
        RefreshTaskbarLayout(forceProbe: first);
        ApplyTextLayout();
        if (!first && IsVisible)
        {
            RaiseAboveTaskbar();
            UpdateVisibility();
        }
    }

    // ─────────────────────────────────────────────── lifecycle / z-order

    void ConfigureReview()
    {
        bool on=_settings.StudioReview;
        IsHitTestVisible=on;
        Background=on?ReviewSurface:Brushes.Transparent;
        if(_hwnd!=IntPtr.Zero){NativeMethods.MakeClickThrough(_hwnd,!on);_clickThroughApplied=!on;}
    }
    static readonly Brush ReviewSurface=new SolidColorBrush(Color.FromArgb(1,0,0,0));
    private void OnSourceInitialized(object? sender, EventArgs e)
    {
        _hwnd = new WindowInteropHelper(this).Handle;
        ConfigureReview();

        if (IsVisible && _taskbarAvailable) RaiseAboveTaskbar();
    }

    private void OnClosed(object? sender, EventArgs e)
    {
        _disposed = true;
        _flyout?.Close();
        if (DockCurrentText.Tag is CancellationTokenSource transition) transition.Cancel();
        DockCurrentText.Tag = null;
        _guardTimer.Stop();
        _layoutTimer.Stop();
    }

    public void SetHostAvailable(bool available)
    {
        if (_hostAvailable == available) return;
        _hostAvailable = available;
        UpdateVisibility();
    }

    [System.Runtime.InteropServices.DllImport("user32.dll")]
    private static extern IntPtr GetWindow(IntPtr hwnd, uint command);

    private bool BehindTaskbar()
    {
        var taskbar = NativeMethods.FindWindowW("Shell_TrayWnd", null);
        if (_hwnd == IntPtr.Zero || taskbar == IntPtr.Zero) return false;
        var window = _hwnd;
        for (int i = 0; i < 128; i++)
        {
            window = GetWindow(window, 3); // GW_HWNDPREV, towards the top of the Z order
            if (window == IntPtr.Zero) break;
            if (window == taskbar) return true;
        }
        return false;
    }

    internal static bool ShouldMonitor(bool active, bool host, WidgetSettings settings) =>
        active && host && settings.LyricsEnabled && settings.DockLyricsEnabled;

    private void UpdateVisibility()
    {
        if (_disposed) return;
        RefreshInkIfDue();
        bool active = _hasContent && (_document is not null || _messageExpiresAtMs == 0 || Environment.TickCount64 < _messageExpiresAtMs);
        // Retry even before Show creates a HWND, and while the taskbar slot is unavailable.
        bool monitor = ShouldMonitor(active, _hostAvailable, _settings);
        _guardTimer.IsEnabled = monitor;
        _layoutTimer.IsEnabled = monitor;
        bool show = monitor && _taskbarAvailable
            && !((_settings.DockLyricsHideFullscreen && !_settings.GameLyrics) && _fullscreenBlocked);
        if (show)
        {
            bool wasVisible = IsVisible;
            if (!wasVisible)
            {
                if (_placementDirty || _metricsAppliedKey == 0) RefreshTaskbarLayout(forceProbe: false);
                if (!_taskbarAvailable) return;
                Show();
                _backgroundInk.Invalidate();
            }
            if (!wasVisible || !Topmost)
            {
                Topmost = true;
                RaiseAboveTaskbar();
            }
        }
        else
        {
            _flyout?.Dismiss();
            _hoverSince=0;
            if (IsVisible) Hide();
        }
    }

    private void TickGuard()
    {
        if (_disposed) return;
        if (Environment.TickCount64 < _guardSuppressUntil) return;
        if (_document is null && _message.Length > 0 && _messageExpiresAtMs > 0 && Environment.TickCount64 >= _messageExpiresAtMs)
        {
            ClearLyrics();
            return;
        }
        if ((_settings.DockLyricsHideFullscreen && !_settings.GameLyrics))
        {
            bool blocked = NativeMethods.IsApplicationFullscreenOnPrimary(Environment.ProcessId);
            if (blocked != _fullscreenBlocked) _fullscreenBlocked = blocked;
        }
        else
        {
            _fullscreenBlocked = false;
        }
        RefreshTaskbarLayout(forceProbe: false);
        UpdateVisibility();
        if (IsVisible && BehindTaskbar()) RaiseAboveTaskbar();
        else if(IsVisible)NativeMethods.KeepLyricsAboveForeground(_hwnd);
    }

}
