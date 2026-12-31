using System.ComponentModel;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Text.Json;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using Lume.Controls;
using Lume.Interop;
using Lume.Services;
using Drawing = System.Drawing;
using Imaging = System.Drawing.Imaging;
using Status = Windows.Media.Control.GlobalSystemMediaTransportControlsSessionPlaybackStatus;

namespace Lume;

public partial class MainWindow : Window
{
    // Keep the overlay HWND stationary. All surfaces use the same pixel-snapped bounds.
    private double _pillMix, _bareMix;
    private double Blend(double card, double bare, double pill) =>
        card + (bare - card) * _bareMix + (pill - card) * _pillMix;
    private double GlassHeight => Blend(104, 90, 68);
    private double Density => 1 - SmoothStep(0, 1, _bareMix);
    internal readonly Lume.Controls.HaloBrush _playSurface=new();
    private readonly Lume.Controls.HaloBrush _discSurface=new();
    private bool Bare => !taskCapsule && _settings.Layout == WidgetLayout.Borderless;
    private bool Pill => taskCapsule || _settings.Layout == WidgetLayout.Capsule;
    private double GlassRadius => Math.Min(GlassHeight / 2, Blend(_settings.CornerRadius, 30, 34));
    private WidgetLayout _appliedLayout;
    private int _appliedWidth;
    private double Zoom=>transitionZoom??(taskCapsule?capsuleScale:_settings.WidgetScale/100d);
    private DpiScale PlayerDpi()
    {
        var dpi=VisualTreeHelper.GetDpi(this);
        return new DpiScale(dpi.DpiScaleX*Zoom,dpi.DpiScaleY*Zoom);
    }
    private const double GlassPadding = 26;
    private const int TimelineIntervalMs = 1000;
    private const int BackdropRefreshMs = 15000;

    private readonly MediaService _media;
    private readonly MediaUpdates mediaUpdates;
    internal MediaService SmartMedia=>_media;
    internal CloudReport CheckCloud(){_media.ProbeCloud();return _media.CloudHealth;}
    private readonly DispatcherTimer _timelineTimer;
    private readonly DispatcherTimer _saveTimer;
    private readonly DispatcherTimer _dpiTimer;
    private bool _visualActive;
    private void VisualFrame(double now)
    {
        if(_visualActive && now-_lastVisualTick>=1000d/_settings.MotionRate-.8) TickVisualTransition(now);
    }
    private void VisualClock(bool active)
    {
        if(active==_visualActive)return;
        _visualActive=active;
        if(active)FrameClock.Add(VisualFrame);else FrameClock.Remove(VisualFrame);
    }
    private readonly DispatcherTimer _settingsConcealTimer;
    private readonly DispatcherTimer _discHover = new() { Interval = TimeSpan.FromMilliseconds(130) };
    private readonly DispatcherTimer _discLeave = new() { Interval = TimeSpan.FromMilliseconds(330) };
    private bool _discMode, _discPreview, _waitForDiscExit, _spinning;
    private double _fold;
    private bool _opensLeft;
    private readonly ScaleTransform _contentScale = new();
    private readonly ScaleTransform _spring = new();
    private MenuItem? _discMenu;
    internal bool DiscPreview => _discPreview;
    internal bool DiscMode => _discMode;
    internal double FoldAmount => _fold;
    private readonly DispatcherTimer _lyricsClockTimer;
    private readonly LyricsService _lyricsService = new();
    private readonly WidgetSettings _settings;
    private readonly Geometry _iconPlay;
    private readonly Geometry _iconPause;

    private TrayService? _tray;
    private ContextMenu? _contextMenu;
    private SettingsWindow? _settingsWindow;
    private MenuItem? _menuTopmost;
    private MenuItem? _menuDesktopLayer;
    private MenuItem? _menuLocked;
    private MenuItem? _menuStartup;
    private MenuItem? _menuHide;
    private MenuItem? _menuDockLyrics;
    private MenuItem? _menuRefreshLyrics;
    private DockLyricsWindow? _dockLyrics;
    private DesktopLyricWindow? _floating;
    private bool _appliedDesktop;
    private bool WantsLyrics => _stage != null || _settings.LyricsEnabled && (_settings.DockLyricsEnabled || _settings.DesktopLyrics);
    private int _lyricsGeneration;
    private string _lyricsKey = "";
    private int _lyricRetries;
    private long _retryLyricsAt,_retryMetadataAt;
    private bool _recoveringMetadata;
    private bool _resumeLyrics;
    private double _lookupDuration=-1;
    private long _lookupCloudId;
    private static bool IsQq(TrackInfo track)=>track.SourceApp.Equals("QQMusic.exe",StringComparison.OrdinalIgnoreCase);
    private LyricsDocument? _lyricsDocument;
    private bool _lyricsLoading;
    private bool _suspendDockClockForTest;
    private (bool,bool,bool,bool) _appliedLanguages=(true,false,false,true);
    private bool _appliedLyricsEnabled = true;
    private bool _appliedDockLyricsEnabled = true;
    private bool _appliedLyricsOnline = true;
    private LyricsSourceMode _appliedLyricsSource = LyricsSourceMode.Auto;

    private IntPtr _hwnd;
    private bool _restoringPosition;
    private bool _initialized;
    private bool _exiting;
    private bool _hiddenToTray;
    private bool _motionEnabled;
    private NativeAcrylicBackdrop? _acrylicBackdrop;
    private bool _acrylicDrag;
    private bool _dragging, _dragPending, _endingPointerSession, _simulatedPointerSession;
    private double _liveLeftDip, _liveTopDip, _dragStartLeft, _dragStartTop;
    private Point _dragStartCursorPx, _lastDragCursorPx;
    private int _dragSessionGeneration;
    private double _backdropDetail;
    private double _lightX = -0.55;
    private double _lightY = -0.835;

    // Media
    private PlaybackState _playback = new(false, Status.Closed, false, false, false, false, 1.0, "");
    private TimelineInfo? _timeline;
    private TrackInfo? _track;
    private AccentPair _coverPalette = AccentPair.Default;
    private int _sessionGeneration;
    private bool _isScrubbing;
    private double? _scrubSeconds;
    private DateTimeOffset _seekCommittedAt;


    // Material
    private double _backdropLuma = 0.15;
    private double _lastAppliedLuma = -1;
    private bool _hasBackdropFrame;
    private bool _resolvedLightInk = true;
    private bool _pointerInside;
    private double _pointerGlassX;
    private double _pointerGlassY;
    private bool _hasPointerGlass;
    private double _lastAppliedDetail = -1;
    private double _appliedRadius;
    private bool _settingsAffordanceShown;
    private bool _visualLightInkActive;
    private bool _pointerFrame, _pendingDragFrame, _followingLight;
    private Point _lightTarget, _lightPosition;
    private double _lightStamp;
    private long _lastInkProbe;
    private double _appliedBlurRadius;
    private DateTimeOffset _lastSceneSignal = DateTimeOffset.MinValue;
    private DateTimeOffset _lastSceneLogAt = DateTimeOffset.MinValue;
    private double GlassWidth => _settings.WidgetWidth;
    private double _appliedHighlight = 1.0;

    private SolidColorBrush _inkBrush = new(Colors.White);
    private SolidColorBrush _inkSecondaryBrush = new(Color.FromRgb(0xD5, 0xE0, 0xEB));
    private AccentPair _accent = AccentPair.Default;
    private SolidColorBrush _coverRimBrush = new(Color.FromArgb(0x5A, 255, 255, 255));
    private LinearGradientBrush? _veilBrush;
    private GradientStop[]? _veilStops;

    // Continuous visual state: tint, ink, accent and shadow are interpolated over ~300 ms.
    private double _lightMix = 1.0;
    private double _veilAlpha = 0.20;
    private double _detailMix = 0.0;
    private double _targetLightMix = 1.0;
    private double _targetVeilAlpha = 0.20;
    private double _targetDetailMix = 0.0;
    private Color _accentPrimaryCurrent = AccentPair.Default.Accent;
    private Color _accentSecondaryCurrent = AccentPair.Default.Secondary;
    private Color _accentPrimaryTarget = AccentPair.Default.Accent;
    private Color _accentSecondaryTarget = AccentPair.Default.Secondary;
    private double _lastVisualTick;

    private static readonly Color LightGlassInk = Color.FromRgb(0x30, 0x40, 0x55);
    private static readonly Color LightGlassInkSecondary = Color.FromRgb(0x43, 0x54, 0x69);
    private static readonly Color DarkGlassInk = Color.FromRgb(0xF7, 0xFA, 0xFF);
    private static readonly Color DarkGlassInkSecondary = Color.FromRgb(0xD5, 0xE0, 0xEB);
    private static readonly Color LightVeilColor = Color.FromRgb(0xF8, 0xFA, 0xFF);
    private static readonly Color DarkVeilColor = Color.FromRgb(0x0D, 0x15, 0x20);

    // Explicit CLI diagnostics only
    private string? _capturePath;
    private int _captureDelayMs = 4200;
    private string? _dumpPath;
    private int _dumpDelayMs = 3800;
    private string? _renderPath;
    private double _renderScale = 2.0;
    private string? _settingsShotPath;
    private int _settingsShotDelayMs = 4200;
    private string? _dragTestPrefix;
    private int _dragTestDelayMs = 2400;
    private int _dragTestSteps = 18;
    private int _dragTestStepMs = 36;
    private string? _dockPreviewPrefix;
    private int _dockPreviewDelayMs = 2600;
    private bool _diagnosticsScheduled;

    internal AccentPair CurrentAccent => _accent;
    internal WidgetSettings CurrentSettings => _settings;
    internal bool IsLightInk => _resolvedLightInk;
    internal bool HasBackdropFrame => _hasBackdropFrame;
    internal double BackdropLuminanceForTest => _backdropLuma;
    internal SettingsWindow? SettingsWindowForTest => _settingsWindow;
    internal ContextMenu? WidgetMenuForTest => GlassHost.ContextMenu;
    internal int ExternalSceneRefreshesForTest => 0;
    internal double LightMixForTest => _lightMix;
    internal bool IsVisualTransitionActiveForTest => _visualActive;
    internal double RootOpacityForTest => Root.Opacity;
    internal double WindowOpacityForTest => Opacity;
    internal GlassOptics CurrentOpticsForTest => BuildOptics();
    internal void BeginPointerDragForTest(double x, double y)
    {
        _simulatedPointerSession = true;
        BeginPointerSession(new Point(x, y));
    }
    internal void UpdatePointerDragForTest(double x, double y) => UpdatePointerSession(new Point(x, y));
    internal void EndPointerDragForTest()
    {
        EndPointerSession();
        _simulatedPointerSession = false;
    }
    internal void OpenSettingsForTest() => OpenSettings();
    internal void ShowSettingsAffordanceForTest() => RevealSettingsAffordance();
    internal void HideSettingsAffordanceForTest() => ConcealSettingsAffordance();
    public MainWindow()
    {
        InitializeComponent();
        TitleText.Text=Ui.T(TitleText.Text);
        ArtistText.Text=Ui.T(ArtistText.Text);
        Ui.Apply(this);
        _hostTransforms.Children.Add(_spring);
        _hostTransforms.Children.Add(_stretch);
        GlassHost.RenderTransform = _hostTransforms;
        TrackPanel.RenderTransform = _contentScale;
        GlassHost.MouseEnter += (_,_) => QueueDiscPreview();

        CoverGroup.MouseEnter += (_,_) => QueueDiscPreview();
        InitIsland();
        _discHover.Tick += (_,_) =>
        {
            CloseHint();
            _discHover.Stop();
            if ((GlassHost.IsMouseOver || EdgeCatch.IsMouseOver) && !_dragging && !_dragPending) PreviewDisc();
        };
        _discLeave.Tick += (_,_) =>
        {
            _discLeave.Stop();
            if (GlassHost.IsMouseOver || EdgeCatch.IsMouseOver || _dragging || _dragPending || _contextMenu?.IsOpen==true) return;
            ReleasePreview();
        };
        IsVisibleChanged += (_,_) => UpdateSpin(IsVisible && _playback.IsPlaying);
        _settingsConcealTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(260) };
        _settingsConcealTimer.Tick += (_, _) =>
        {
            _settingsConcealTimer.Stop();
            if (!Toolbar.IsMouseOver && !GlassHost.IsMouseOver) ConcealSettingsAffordance();
        };
        Toolbar.MouseEnter += (_, _) =>
        {
            _settingsConcealTimer.Stop();
            RevealSettingsAffordance();
        };
        Toolbar.MouseLeave += (_, _) => _settingsConcealTimer.Start();
        _settings = SettingsStore.Load();
        _opensLeft = _settings.DiscOnRight;
        _pillMix = Pill ? 1 : 0;
        _bareMix = Bare ? 1 : 0;
        _settings.Normalize();
        _appliedBlurRadius = _settings.BlurRadius;
        _appliedRadius = _settings.CornerRadius;

        _iconPlay = (Geometry)FindResource("IconPlay");
        _iconPause = (Geometry)FindResource("IconPause");
        InitializeMaterialVisuals();
        if(_settings.PointerGlow)PointerField.ImageSource=PointerTexture.Shared;

        Topmost = _settings.Topmost;
        _motionEnabled = SystemParameters.ClientAreaAnimation
            && Environment.GetEnvironmentVariable("LUME_DISABLE_MOTION") != "1";
        _media = new MediaService(Dispatcher);
        mediaUpdates=new MediaUpdates(Dispatcher,ProcessMediaUpdates);
        _media.CloudWarning+=WarnCloud;
        _media.SmartChanged+=()=>_settingsWindow?.RefreshSmart();
        _media.CloudChanged+=report=>{
            _settingsWindow?.ShowCloudReport(report);
            if(report.Issue==CloudIssue.None && _syncPrompt?.Next.Tag is true)_syncPrompt.Close();
        };
        _media.ConfigureFilter(_settings);

        _timelineTimer = new DispatcherTimer(DispatcherPriority.Render)
        {
            Interval = TimeSpan.FromMilliseconds(TimelineIntervalMs)
        };
        _timelineTimer.Tick += (_, _) => TickTimeline();

        _saveTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(420) };
        _saveTimer.Tick += (_, _) =>
        {
            _saveTimer.Stop();
            PersistSettings();
        };

        _dpiTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(260) };
        _dpiTimer.Tick += (_, _) =>
        {
            _dpiTimer.Stop();
            PresentShape();
        };



        TitleShift.Changed+=(_,_)=>UpdateTitleInk(true);
        _inkTimer.Tick += (_, _) => CheckBackground();
        GlassHost.MouseLeave += (_, _) => { _hasPointerGlass=false;_backgroundInk.Invalidate(); };


        _lyricsClockTimer = new DispatcherTimer(DispatcherPriority.Background) { Interval = TimeSpan.FromMilliseconds(120) };
        _lyricsClockTimer.Tick += (_, _) => TickLyricsClock();

        SourceInitialized += OnSourceInitialized;
        Loaded += OnLoaded;
        Closing += OnClosing;
        StageButton.ToolTip=StageLabel;
        System.Windows.Automation.AutomationProperties.SetName(StageButton,StageLabel);
        PreviewKeyDown+=(_,e)=>{if(e.Key==Key.F11){e.Handled=true;OpenStage();}};
        Closed += OnClosed;
        LocationChanged += (_, _) => { if (_initialized && !_acrylicDrag && dockMotion==null && !taskCapsule) ScheduleSave(); };
        DpiChanged += (_, _) => { _dpiTimer.Stop(); _dpiTimer.Start(); };
        GlassHost.MouseLeftButtonUp += Glass_MouseLeftButtonUp;
        GlassHost.LostMouseCapture += GlassHost_LostMouseCapture;

        InitListening();
        InitInteractions();
        ParseArguments(Environment.GetCommandLineArgs().Skip(1).ToArray());

        // Keep the overlay hidden until layout is ready.
        Opacity = 0;
        _resolvedLightInk = false;
        ResetToEmptyVisuals(animate: false);
        ApplyGlassGeometry();
        ApplyWidgetLayout();
        ApplyBackdropAppearance();
    }

    // ──────────────────────────────────────────────────────────────── window lifecycle

    private void OnSourceInitialized(object? sender, EventArgs e)
    {
        _hwnd = new WindowInteropHelper(this).Handle;
        InstallTransportKeys();
        IsVisibleChanged+=(_,_)=>{if(!IsVisible)_acrylicBackdrop?.Hide();else UpdateAcrylicHost();};
        StateChanged+=(_,_)=>UpdateAcrylicHost();
        Deactivated+=(_,_)=>Dispatcher.InvokeAsync(RepairLayer);
        StartStudio();StartWorkspace();
        _acrylicBackdrop = new NativeAcrylicBackdrop();
        _acrylicBackdrop.DesktopLayer = !_settings.Topmost;
        NativeMethods.SetWindowPos(_hwnd, _settings.Topmost ? new IntPtr(-1) : new IntPtr(1), 0, 0, 0, 0, 0x10 | 0x1 | 0x2);
        AppLog.Info("Glass engine: DWM / Windows.UI.Composition GPU Gaussian acrylic");
    }


    private async void OnLoaded(object sender, RoutedEventArgs e)
    {
        if (_initialized) return;
        _initialized = true;
        SystemParameters.StaticPropertyChanged += OnThemeChanged;
        _hasBackdropFrame = true;

        ApplyWidgetLayout();
        RestorePosition();
        Opacity = 1;
        // The native DWM acrylic host supplies the live frosted material. The WPF window is
        // only a transparent controls/ink overlay; none of the old captured bitmap is shown.
        BaseVeil.Visibility = Visibility.Collapsed;
        ApplyGlassGeometry();
        UpdateAcrylicTint();
        UpdateAcrylicHost();
        ApplyBackdropAppearance();
        BuildContextMenu();
        BuildTray();
        if (WantsLyrics) EnsureDockWindow();
        _appliedDesktop = _settings.DesktopLyrics;
        if(!_lyricFrames && !_resting)_lyricsClockTimer.Start();
        if(!_songHidden)PlayIntro();
        
        _settings.RunAtStartup = StartupService.IsEnabled();

        UpdateChromeState();

        bool mediaEnabled = Environment.GetEnvironmentVariable("LUME_DISABLE_MEDIA") != "1";
        if (mediaEnabled)
        {
            _media.SessionChanged += OnMediaSessionChanged;
            _media.MetadataChanged += OnMediaMetadataChanged;
            _media.PlaybackChanged += OnMediaPlaybackChanged;
            _media.TimelineChanged += OnMediaTimelineChanged;
        }

        SyncMonitoring();
        _timelineTimer.Start();
        ArmTuck();
        // Native acrylic is updated continuously by DWM; no background screenshot polling.
        ScheduleDiagnostics();

        AppLog.Info($"Window: left={Left:0.0}, top={Top:0.0}, w={ActualWidth:0}, h={ActualHeight:0}, glass={GlassWidth:0}x{GlassHeight:0}, r={_settings.CornerRadius:0}, topmost={Topmost}");
        if (mediaEnabled) await InitializeMediaAsync();
    }

    private void RestorePosition()
    {
        _restoringPosition = true;
        try
        {
            Rect area = SystemParameters.WorkArea;
            double windowW = (GlassWidth + GlassPadding * 2)*Zoom;
            double vl = SystemParameters.VirtualScreenLeft;
            double vt = SystemParameters.VirtualScreenTop;
            double vw = SystemParameters.VirtualScreenWidth;
            double vh = SystemParameters.VirtualScreenHeight;
            bool savedValid = _settings.Left is double l && _settings.Top is double t
                && double.IsFinite(l) && double.IsFinite(t)
                && l + GlassWidth*Zoom > vl + 80 && l < vl + vw - 80
                && t + GlassHeight*Zoom > vt + 50 && t < vt + vh - 60;
            if (savedValid)
            {
                Left = _settings.Left!.Value;
                Top = _settings.Top!.Value;
            }
            else
            {
                // Float near the top-right, with the same breathing room as Apple's clear desktop widgets.
                Left = Math.Max(area.Left + 24, area.Right - windowW - 22);
                Top = area.Top + 14;
            }
        }
        finally
        {
            _restoringPosition = false;
        }
    }

    private void OnClosing(object? sender, CancelEventArgs e)
    {
        if (_exiting) return;
        e.Cancel = true;
        HideToTray();
    }

    private void OnClosed(object? sender, EventArgs e)
    {
        _stage?.Close();
        _syncPrompt?.Close();
        SystemParameters.StaticPropertyChanged -= OnThemeChanged;
        if (GlassHost.Tag is CancellationTokenSource morph) morph.Cancel();
        GlassHost.Tag = null;
        _discHover.Stop();
        _discLeave.Stop();
        _islandTimer.Stop();
        StopFoldClock();
        StopWorkspace();StopStudio();
        ReleaseTransportKeys();
        CancelPresence();
        _emptyDelay.Stop();
        StopDecorations();
        ReleaseMoveHook();
        _sleepTimer.Stop();
        UpdateSpin(false);
        StopGlassSheen();
        _inkTimer.Stop();
        _timelineTimer.Stop();
        _saveTimer.Stop();
        _autoFold.Stop();
        _tuckTimer.Stop();
        SyncBeat(false);
        _idleTimer.Stop();
        CloseHint();
        StopTitle();
        _dpiTimer.Stop();
        VisualClock(false);
        _lyricsClockTimer.Stop();
        _lyricsService.Dispose();
        _floating?.Close();
        _floating=null;
        if (_dockLyrics is not null)
        {
            try { _dockLyrics.Close(); } catch { }
            _dockLyrics = null;
        }
        _acrylicBackdrop?.Dispose();
        _acrylicBackdrop = null;
        _sessionGeneration++;
        _media.SessionChanged-=OnMediaSessionChanged;
        _media.MetadataChanged-=OnMediaMetadataChanged;
        _media.PlaybackChanged-=OnMediaPlaybackChanged;
        _media.TimelineChanged-=OnMediaTimelineChanged;
        _media.StopPolling();
        _tray?.Dispose();
        _tray = null;
        if (_settingsWindow is not null)
        {
            try { _settingsWindow.Close(); } catch { }
            _settingsWindow = null;
        }
    }

    // ──────────────────────────────────────────────────────────────── persistence

    private void ScheduleSave()
    {
        if (_restoringPosition || !_initialized) return;
        _saveTimer.Stop();
        _saveTimer.Start();
    }

    private void PersistSettings()
    {
        if (!_initialized) return;
        _settings.DiscOnRight = _opensLeft;
        if(!taskCapsule&&dockMotion==null){_settings.Left = Left;_settings.Top = homeAt?.Y??Top;}
        _settings.Topmost = Topmost;
        var persistent=_settings;
        if(_settings.AutoScenes && manual!=null){
            persistent=_settings.Clone();
            manual.Apply(persistent);
        }
        SettingsStore.Save(persistent);
    }

    // ──────────────────────────────────────────────────────────────── themed helpers

    private static SolidColorBrush Frozen(Color color)
    {
        var brush = new SolidColorBrush(color);
        brush.Freeze();
        return brush;
    }

    private static Color WithAlpha(Color c, byte alpha) => Color.FromArgb(alpha, c.R, c.G, c.B);

    private static Color WithAlphaF(Color c, double alpha)
        => Color.FromArgb((byte)Math.Clamp(Math.Round(alpha * 255.0), 0, 255), c.R, c.G, c.B);

    private static Color ScaleRgb(Color c, double factor) => Color.FromRgb(
        (byte)Math.Clamp(Math.Round(c.R * factor), 0, 255),
        (byte)Math.Clamp(Math.Round(c.G * factor), 0, 255),
        (byte)Math.Clamp(Math.Round(c.B * factor), 0, 255));

}
