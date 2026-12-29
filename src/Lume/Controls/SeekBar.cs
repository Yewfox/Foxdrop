using System.Windows;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;
using System.Windows.Media.Animation;

namespace Lume.Controls;

/// <summary>A compact, keyboard-accessible timeline with a luminous bead and pointer scrubbing.</summary>
public sealed class SeekBar : FrameworkElement
{
    public static readonly DependencyProperty PositionSecondsProperty =
        DependencyProperty.Register(nameof(PositionSeconds), typeof(double), typeof(SeekBar),
            new FrameworkPropertyMetadata(0.0, FrameworkPropertyMetadataOptions.None, OnPositionChanged));

    public static readonly DependencyProperty DurationSecondsProperty =
        DependencyProperty.Register(nameof(DurationSeconds), typeof(double), typeof(SeekBar),
            new FrameworkPropertyMetadata(0.0, FrameworkPropertyMetadataOptions.AffectsRender));

    public static readonly DependencyProperty AccentBrushProperty =
        DependencyProperty.Register(nameof(AccentBrush), typeof(Brush), typeof(SeekBar),
            new FrameworkPropertyMetadata(null, FrameworkPropertyMetadataOptions.AffectsRender));

    public static readonly DependencyProperty InkBrushProperty =
        DependencyProperty.Register(nameof(InkBrush), typeof(Brush), typeof(SeekBar),
            new FrameworkPropertyMetadata(null, FrameworkPropertyMetadataOptions.AffectsRender));

    private static readonly DependencyProperty EmphasisProperty = DependencyProperty.Register(
        "Emphasis",typeof(double),typeof(SeekBar),new FrameworkPropertyMetadata(0d,FrameworkPropertyMetadataOptions.AffectsRender));
    private bool _preview, _animate;
    internal event Action<double?>? PreviewChanged;
    internal void ConfigurePreview(bool enabled,bool motion)
    {
        _preview=enabled;
        _animate=motion;
        UpdateHover();
    }
    private void UpdateHover()
    {
        bool show=_preview && (_hover || _dragging) && DurationSeconds>0;
        double value=show?(_dragging?1.43:1):0;
        BeginAnimation(EmphasisProperty,_animate ? new DoubleAnimation(value,TimeSpan.FromMilliseconds(_dragging?125:285))
            { EasingFunction=_dragging ? new CubicEase {EasingMode=EasingMode.EaseOut} :
                new BackEase {Amplitude=.43,EasingMode=EasingMode.EaseOut} } : null);
        if(!_animate) SetValue(EmphasisProperty,value);
        if(!show) PreviewChanged?.Invoke(null);
    }

    private bool _hover;
    private bool _dragging;
    private double? _pendingFraction;
    private double _dragFraction;
    private readonly DispatcherTimer _pendingTimer;
    private static readonly Color DefaultAccent = Color.FromRgb(0x7F, 0xE8, 0xFF);

    public SeekBar()
    {
        IsVisibleChanged += (_,_) => { if(IsVisible) InvalidateVisual(); };
        Focusable = true;
        KeyboardNavigation.SetIsTabStop(this, true);
        Cursor = Cursors.Hand;
        SnapsToDevicePixels = false;
        _pendingTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(1300) };
        _pendingTimer.Tick += (_, _) => { _pendingTimer.Stop(); _pendingFraction = null; InvalidateVisual(); };
        IsKeyboardFocusedChanged += (_, _) => InvalidateVisual();
    }

    public double PositionSeconds
    {
        get => (double)GetValue(PositionSecondsProperty);
        set => SetValue(PositionSecondsProperty, value);
    }

    public double DurationSeconds
    {
        get => (double)GetValue(DurationSecondsProperty);
        set => SetValue(DurationSecondsProperty, value);
    }

    public Brush? AccentBrush
    {
        get => (Brush?)GetValue(AccentBrushProperty);
        set => SetValue(AccentBrushProperty, value);
    }

    public Brush? InkBrush
    {
        get => (Brush?)GetValue(InkBrushProperty);
        set => SetValue(InkBrushProperty, value);
    }

    /// <summary>Raised on release or keyboard seek, with a fraction in [0, 1].</summary>
    public event EventHandler<double>? SeekRequested;

    /// <summary>Raised while scrubbing, with seconds from the start of the track.</summary>
    public event EventHandler<double>? ScrubSecondsChanged;

    /// <summary>Drop any optimistic seek position and snap back to the real playback position.</summary>
    public void CancelPendingSeek()
    {
        _pendingTimer.Stop();
        _pendingFraction = null;
        _dragging = false;
        UpdateHover();
        if (IsMouseCaptured) ReleaseMouseCapture();
        InvalidateVisual();
    }

    private double RealFraction => DurationSeconds > 0 ? Math.Clamp(PositionSeconds / DurationSeconds, 0.0, 1.0) : 0.0;
    private double DisplayFraction => _dragging ? _dragFraction : (_pendingFraction ?? RealFraction);

    double _paintedFraction=double.NaN;
    private static void OnPositionChanged(DependencyObject d, DependencyPropertyChangedEventArgs e)
    {
        var bar = (SeekBar)d;
        if (bar._pendingFraction is { } pending && bar.DurationSeconds > 0)
        {
            double tol = Math.Max(0.012, 1.8 / bar.DurationSeconds);
            if (Math.Abs(bar.RealFraction - pending) <= tol)
            {
                bar._pendingTimer.Stop();
                bar._pendingFraction = null;
            }
        }
        if (!bar._dragging && bar.IsVisible && (double.IsNaN(bar._paintedFraction) ||
            Math.Abs(bar.DisplayFraction-bar._paintedFraction)*bar.ActualWidth >= .10 ||
            (bar.DisplayFraction is 0 or 1 && bar.DisplayFraction!=bar._paintedFraction)))
            bar.InvalidateVisual();
    }

    protected override Size MeasureOverride(Size availableSize)
    {
        double w = double.IsInfinity(availableSize.Width) ? 170 : availableSize.Width;
        double h = double.IsInfinity(availableSize.Height) ? 20 : availableSize.Height;
        return new Size(w, h);
    }

    private uint? _contrast;
    internal bool? DarkAt(int i)=>_contrast.HasValue?(_contrast.Value&(1u<<i))!=0:null;
    internal void SetContrast(uint? mask)
    {
        if(_contrast==mask)return;
        _contrast=mask;
        InvalidateVisual();
    }

    private Brush TrackInk(Brush fallback,Color ink,double start,double end,byte alpha)
    {
        if(_contrast is not uint bits || bits==(ink.R<128?uint.MaxValue:0u))return fallback;
        Color At(int i)=>DarkAt(i)==true?Color.FromArgb(alpha,24,38,57):Color.FromArgb(alpha,249,251,255);
        var ramp=new LinearGradientBrush{MappingMode=BrushMappingMode.Absolute,
            StartPoint=new Point(start,0),EndPoint=new Point(end,0)};
        ramp.GradientStops.Add(new GradientStop(At(0),0));
        for(int i=1;i<32;i++)
        {
            if(DarkAt(i)==DarkAt(i-1))continue;
            ramp.GradientStops.Add(new GradientStop(At(i-1),(i-.45)/32));
            ramp.GradientStops.Add(new GradientStop(At(i),(i+.45)/32));
        }
        ramp.GradientStops.Add(new GradientStop(At(31),1));
        ramp.Freeze();
        return ramp;
    }

    internal bool ReuseInk=true;
    (Color accent,Color ink,bool active) inkKey;
    LinearGradientBrush? cachedFill;
    RadialGradientBrush? cachedHalo;
    Pen? cachedRing;
    SolidColorBrush? cachedTrack;
    static readonly SolidColorBrush glint=Frozen(Color.FromArgb(24,255,255,255)),navy=Frozen(Color.FromRgb(24,38,57));
    static SolidColorBrush Frozen(Color c){var b=new SolidColorBrush(c);b.Freeze();return b;}
    protected override void OnRender(DrawingContext dc)
    {
        double w = ActualWidth;
        double h = ActualHeight;
        if (w <= 0 || h <= 0) return;
        dc.DrawRectangle(Brushes.Transparent, null, new Rect(0, 0, w, h));

        double pad = 5.0;
        double x0 = pad;
        double x1 = Math.Max(x0 + 1, w - pad);
        double cy = h / 2.0;
        bool active = _hover || _dragging;
        double emphasis=(double)GetValue(EmphasisProperty);
        double trackH = _preview ? 1.85+2.55*emphasis : 2.4;
        Color accent = (AccentBrush as SolidColorBrush)?.Color ?? DefaultAccent;
        Color ink = (InkBrush as SolidColorBrush)?.Color ?? Colors.White;
        double frac = _paintedFraction = DisplayFraction;

        if (IsKeyboardFocused)
        {
            var focusBrush = new SolidColorBrush(Color.FromArgb(228, ink.R, ink.G, ink.B));
            dc.DrawRoundedRectangle(null, new Pen(focusBrush, 1.3), new Rect(1, 1, w - 2, h - 2), 9, 9);
        }

        // A fine ink-tinted groove works on both bright clear glass and smoked glass.
        if(!ReuseInk||inkKey!=(accent,ink,active)){
            inkKey=(accent,ink,active);cachedFill=null;cachedHalo=null;cachedRing=null;cachedTrack=null;
        }
        var trackBrush = cachedTrack??=Frozen(Color.FromArgb(active ? (byte)74 : (byte)52, ink.R, ink.G, ink.B));
        dc.DrawRoundedRectangle(TrackInk(trackBrush,ink,x0,x1,active?(byte)95:(byte)74), null, new Rect(x0, cy - trackH / 2, x1 - x0, trackH), trackH / 2, trackH / 2);
        var trackGlint = glint;
        dc.DrawRoundedRectangle(trackGlint, null, new Rect(x0 + 2, cy + trackH / 2 - 0.4, x1 - x0 - 4, 0.8), 0.4, 0.4);

        double kx = x0 + (x1 - x0) * frac;
        if (DurationSeconds > 0 && frac > 0.0001)
        {
            double fillW = Math.Max(trackH, kx - x0);
            var fillBrush=cachedFill;
            if(fillBrush==null){
            fillBrush = new LinearGradientBrush
            {
                StartPoint = new Point(0, 0),
                EndPoint = new Point(1, 0),
                MappingMode = BrushMappingMode.RelativeToBoundingBox
            };
            fillBrush.GradientStops.Add(new GradientStop(Color.FromArgb(235, accent.R, accent.G, accent.B), 0));
            fillBrush.GradientStops.Add(new GradientStop(Color.FromArgb(255, (byte)Math.Min(255, accent.R + 38), (byte)Math.Min(255, accent.G + 22), (byte)Math.Min(255, accent.B + 12)), 1));
            fillBrush.Freeze();cachedFill=fillBrush;
            }
            dc.DrawRoundedRectangle(TrackInk(fillBrush,ink,x0,x1,247), null, new Rect(x0, cy - trackH / 2, Math.Min(fillW, x1 - x0), trackH), trackH / 2, trackH / 2);
        }

        if (DurationSeconds > 0)
        {
            double knobR = 2.6+1.6*emphasis;
            double haloR = 7.4+3.5*emphasis;
            var halo=cachedHalo;
            if(halo==null){
            halo = new RadialGradientBrush
            {
                MappingMode = BrushMappingMode.RelativeToBoundingBox,
                Center = new Point(0.5, 0.5),
                GradientOrigin = new Point(0.5, 0.5),
                RadiusX = 0.5,
                RadiusY = 0.5
            };
            halo.GradientStops.Add(new GradientStop(Color.FromArgb(active ? (byte)124 : (byte)68, accent.R, accent.G, accent.B), 0.0));
            halo.GradientStops.Add(new GradientStop(Color.FromArgb(active ? (byte)44 : (byte)22, accent.R, accent.G, accent.B), 0.52));
            halo.GradientStops.Add(new GradientStop(Color.FromArgb(0, accent.R, accent.G, accent.B), 1.0));
            halo.Freeze();cachedHalo=halo;
            }
            dc.DrawEllipse(halo, null, new Point(kx, cy), haloR, haloR);

            var ring = cachedRing??=new Pen(new SolidColorBrush(Color.FromArgb(active ? (byte)238 : (byte)176, accent.R, accent.G, accent.B)), 1.15);
            if (active) dc.DrawEllipse(null, ring, new Point(kx, cy), knobR + 1.45, knobR + 1.45);
            var knob=DarkAt(Math.Clamp((int)(frac*32),0,31)) switch
            {
                true=>navy,
                false=>Brushes.White,
                _=>active ? Brushes.White : InkBrush
            };
            dc.DrawEllipse(knob, null, new Point(kx, cy), knobR, knobR);
        }
    }

    private double FractionFromX(double x)
    {
        double w = ActualWidth;
        double x0 = 5.0, x1 = Math.Max(x0 + 1, w - 5.0);
        return Math.Clamp((x - x0) / (x1 - x0), 0.0, 1.0);
    }

    private void SetPending(double f)
    {
        _pendingFraction = f;
        _pendingTimer.Stop();
        _pendingTimer.Start();
        InvalidateVisual();
    }

    protected override void OnMouseEnter(MouseEventArgs e)
    {
        base.OnMouseEnter(e);
        _hover = true;
        UpdateHover();
        InvalidateVisual();
    }

    protected override void OnMouseLeave(MouseEventArgs e)
    {
        base.OnMouseLeave(e);
        _hover = false;
        UpdateHover();
        if (!_dragging) InvalidateVisual();
    }

    protected override void OnMouseLeftButtonDown(MouseButtonEventArgs e)
    {
        base.OnMouseLeftButtonDown(e);
        Focus();
        if (DurationSeconds <= 0) return;
        _dragging = true;
        _dragFraction = FractionFromX(e.GetPosition(this).X);
        CaptureMouse();
        UpdateHover();
        PreviewAt(e.GetPosition(this).X);
        ScrubSecondsChanged?.Invoke(this, _dragFraction * DurationSeconds);
        InvalidateVisual();
        e.Handled = true;
    }

    internal void PreviewAt(double x)
    {
        if(_preview && DurationSeconds>0) PreviewChanged?.Invoke(FractionFromX(x));
    }

    protected override void OnMouseMove(MouseEventArgs e)
    {
        base.OnMouseMove(e);
        PreviewAt(e.GetPosition(this).X);
        if (!_dragging) return;
        double next = FractionFromX(e.GetPosition(this).X);
        if (Math.Abs(next - _dragFraction) > 0.0005)
        {
            _dragFraction = next;
            ScrubSecondsChanged?.Invoke(this, _dragFraction * DurationSeconds);
            InvalidateVisual();
        }
    }

    protected override void OnMouseLeftButtonUp(MouseButtonEventArgs e)
    {
        base.OnMouseLeftButtonUp(e);
        if (!_dragging) return;
        _dragFraction = FractionFromX(e.GetPosition(this).X);
        CompleteScrub();
        e.Handled = true;
    }

    protected override void OnLostMouseCapture(MouseEventArgs e)
    {
        base.OnLostMouseCapture(e);
        if (_dragging) CompleteScrub();
    }

    private void CompleteScrub()
    {
        _dragging = false;
        UpdateHover();
        if (IsMouseCaptured) ReleaseMouseCapture();
        double f = _dragFraction;
        SetPending(f);
        SeekRequested?.Invoke(this, f);
    }

    protected override void OnKeyDown(KeyEventArgs e)
    {
        base.OnKeyDown(e);
        if (DurationSeconds <= 0) return;
        double current = DisplayFraction;
        double? target = e.Key switch
        {
            Key.Left => Math.Clamp(current - Math.Min(0.25, 5.0 / DurationSeconds), 0.0, 1.0),
            Key.Right => Math.Clamp(current + Math.Min(0.25, 5.0 / DurationSeconds), 0.0, 1.0),
            Key.Home => 0.0,
            Key.End => 1.0,
            _ => null
        };
        if (target is null) return;
        SetPending(target.Value);
        ScrubSecondsChanged?.Invoke(this, target.Value * DurationSeconds);
        SeekRequested?.Invoke(this, target.Value);
        e.Handled = true;
    }
}
