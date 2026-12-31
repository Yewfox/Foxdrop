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

public partial class MainWindow
{
    private void InitializeMaterialVisuals()
    {
        _veilBrush = new LinearGradientBrush { StartPoint = new Point(0, 0), EndPoint = new Point(1, 1) };
        _veilStops = new[]
        {
            new GradientStop(Colors.Transparent, 0),
            new GradientStop(Colors.Transparent, 0.52),
            new GradientStop(Colors.Transparent, 1)
        };
        foreach (GradientStop stop in _veilStops) _veilBrush.GradientStops.Add(stop);
        BaseVeil.Background = _veilBrush;
        BaseVeil.Visibility = Visibility.Collapsed;

        TitleText.Foreground = _inkBrush;
        ArtistText.Foreground = _inkSecondaryBrush;
        ElapsedText.Foreground = _inkSecondaryBrush;
        DurationText.Foreground = _inkSecondaryBrush;
        DurationText.Opacity = 0.76;
        StageButton.Foreground = SettingsButton.Foreground = FoldButton.Foreground = _inkSecondaryBrush;
        PrevButton.Foreground = _inkSecondaryBrush;
        NextButton.Foreground = _inkSecondaryBrush;
        PlayButton.Foreground = _inkBrush;
        CoverRim.BorderBrush = _coverRimBrush;
        ProgressBar.InkBrush = _inkBrush;
        ProgressBar.AccentBrush = _inkBrush;
    }


    private void ApplyBackdropAppearance(bool immediate = false)
    {
        bool targetLight = DetermineTargetLightInk();
        _resolvedLightInk = targetLight;
        _targetLightMix = targetLight ? 1.0 : 0.0;
        _targetVeilAlpha = ComputeVeilAlpha(targetLight);
        _targetDetailMix = _backdropDetail;
        AccentPair targetAccent = _coverPalette;
        _accent = targetAccent;
        _accentPrimaryTarget = targetAccent.Accent;
        _accentSecondaryTarget = targetAccent.Secondary;
        RefreshTone();
        _settingsWindow?.ApplyAlbumTheme(true);
        _lastAppliedLuma = _backdropLuma;
        _lastAppliedDetail = _backdropDetail;
        BeginVisualTransition(immediate);
    }

    private readonly BackgroundInk _backgroundInk = new();
    private readonly DispatcherTimer _inkTimer = new(DispatcherPriority.Background) { Interval = TimeSpan.FromMilliseconds(85) };
    private void OnThemeChanged(object? sender, System.ComponentModel.PropertyChangedEventArgs e) => _backgroundInk.Invalidate();

    internal bool InTransit => _dragging || _coasting;
    private long _lastTravelProbe;
    private void ProbeTravel(bool force=false)
    {
        long now=Environment.TickCount64;
        if(!_inkTimer.IsEnabled || _fold>.01 || (!force && now-_lastTravelProbe<86))return;
        if(force)_backgroundInk.Invalidate();
        _lastTravelProbe=now;
        // Window messages and direct drag calls may not have a WPF synchronization context.
        if(System.Threading.SynchronizationContext.Current is DispatcherSynchronizationContext)CheckBackground();
        else Dispatcher.InvokeAsync(CheckBackground,DispatcherPriority.Input);
    }

    private void CheckBackground()
    {
        if (!_initialized || _exiting || _hiddenToTray || !IsVisible || WindowState == WindowState.Minimized ||
            _settings.DiscMoving || _fold>.01 || (_covered && !InTransit) || (InTransit && Environment.TickCount64-_lastInkProbe<80) || !_backgroundInk.Due(true)) return;
        _lastInkProbe=Environment.TickCount64;
        Point origin=GlassHost.PointToScreen(new Point());
        DpiScale dpi=PlayerDpi();
        int X(double v)=>(int)Math.Round(v*dpi.DpiScaleX);
        int Y(double v)=>(int)Math.Round(v*dpi.DpiScaleY);
        double start=Canvas.GetLeft(TitleText);
        double end=start+TitleText.Width;
        if(!double.IsFinite(start+end))return;
        int interval=_settings.PowerLimited?2700:FrozenPlayer?2100:_sleeping?1500:_settings.IdleSaver?1050:720;
        _backgroundInk.ReadPlayer((int)origin.X,(int)origin.Y,X(GlassWidth),Y(GlassHeight),
            X(start),X(end),interval,ApplyBackgroundInk,InTransit);
    }

    private bool _sampledPlayer;
    private void ApplyBackgroundInk()
    {
        if (_exiting || !IsVisible || !_inkTimer.IsEnabled || _backgroundInk.DarkText==null || _fold>.01)return;
        _backdropLuma=_backgroundInk.Luma;
        LightRoom();
        bool detailChanged=(_backdropDetail>0)!=_backgroundInk.Textured;
        _backdropDetail=_backgroundInk.Textured ? .45 : 0;
        if(!_sampledPlayer)AppLog.Info($"Player ink: luma={_backdropLuma:F2}, darkText={_backgroundInk.DarkText}");
        if(DetermineTargetLightInk()!=_resolvedLightInk)
        {
            ApplyBackdropAppearance();
            if(_sampledPlayer && _entrance>=1 && !InTransit)PulseGlass();
        }
        ProtectTitle();
        if(detailChanged && _settings.AutoFrost)UpdateAcrylicTint();
        if(detailChanged && (_settings.ShieldText||_settings.AutoFrost)) UpdateAcrylicHost();
        UpdateLocalControls(AutoInkEnabled);
        _sampledPlayer=true;
    }

    private static bool SystemLight()
    {
        try { return Microsoft.Win32.Registry.GetValue(@"HKEY_CURRENT_USER\Software\Microsoft\Windows\CurrentVersion\Themes\Personalize", "AppsUseLightTheme", 1) is 1; }
        catch { return true; }
    }

    private bool DetermineTargetLightInk()
    {
        return (Bare ? GlassAppearance.Transparent : _settings.Appearance) switch
        {
            GlassAppearance.Clear => true,
            GlassAppearance.Smoke => false,
            GlassAppearance.Transparent => _settings.TransparentInk switch
            {
                TaskbarInkMode.LightText => false,
                TaskbarInkMode.DarkText => true,
                _ => _backgroundInk.DarkText ?? SystemLight()
            },
            _ => _backgroundInk.DarkText ?? SystemLight()
        };
    }

    private double ComputeVeilAlpha(bool lightInk)
    {
        double clarity = Math.Clamp(_settings.GlassClarity, 0.35, 0.95);
        // Lower veil than v3 so the sampled desktop colour and lensed edges carry the material.
        double baseAlpha = (1 - clarity) * (lightInk ? 0.54 : 0.62);
        double alpha = lightInk
            ? baseAlpha + Math.Max(0, 0.62 - _backdropLuma) * 0.90
            : baseAlpha + Math.Max(0, _backdropLuma - 0.36) * 0.62;
        // Busy backdrops earn a little more tint; calm scenes stay clearer and show more colour.
        // Heterogeneous scenes (for example light document + dark terminal) earn a
        // substantially stronger milky/smoked scrim so foreground ink stays legible
        // and sharp ribbons/icons do not dominate the frosted surface.
        alpha += _backdropDetail * (lightInk ? 0.38 : 0.24);
        return Math.Clamp(alpha, 0.05, 0.86);
    }

    private void UpdateResolvedAccent() => ApplyBackdropAppearance();

    private void BeginVisualTransition(bool immediate)
    {
        if (immediate || !_initialized || !_motionEnabled || !_hasBackdropFrame)
        {
            SnapVisualTransition();
            return;
        }
        if (TransitionAtTarget())
        {
            ApplyVisualFrame();
            return;
        }
        if (!_visualActive)
        {
            _lastVisualTick = FrameClock.Now;
            VisualClock(true);
        }
    }

    private void SnapVisualTransition()
    {
        VisualClock(false);
        _lightMix = _targetLightMix;
        _veilAlpha = _targetVeilAlpha;
        _detailMix = _targetDetailMix;
        _accentPrimaryCurrent = _accentPrimaryTarget;
        _accentSecondaryCurrent = _accentSecondaryTarget;
        ApplyVisualFrame();
    }

    private bool TransitionAtTarget()
    {
        return Math.Abs(_lightMix - _targetLightMix) < 0.002
            && Math.Abs(_veilAlpha - _targetVeilAlpha) < 0.0015
            && Math.Abs(_detailMix - _targetDetailMix) < 0.002
            && ColorDistance(_accentPrimaryCurrent, _accentPrimaryTarget) < 1.5
            && ColorDistance(_accentSecondaryCurrent, _accentSecondaryTarget) < 1.5;
    }

    private void TickVisualTransition(double now)
    {
        // A delayed dispatcher turn must not skip the entire visible transition.
        double dt = Math.Clamp((now - _lastVisualTick)*.001, .001, .040);
        _lastVisualTick = now;
        // Exponential smoothing toward targets: interruptible, no fixed animation queue.
        _lightMix = Approach(_lightMix, _targetLightMix, dt, 0.054);
        _veilAlpha = Approach(_veilAlpha, _targetVeilAlpha, dt, 0.098);
        _detailMix = Approach(_detailMix, _targetDetailMix, dt, 0.110);
        _accentPrimaryCurrent = ApproachColor(_accentPrimaryCurrent, _accentPrimaryTarget, dt, 0.075);
        _accentSecondaryCurrent = ApproachColor(_accentSecondaryCurrent, _accentSecondaryTarget, dt, 0.075);
        if (TransitionAtTarget())
        {
            SnapVisualTransition();
            return;
        }
        ApplyVisualFrame();
    }

    /// <summary>Writes the interpolated material state into persistent mutable brushes/visuals.</summary>
    private void ApplyVisualFrame()
    {
        UpdateAcrylicTint();
        double mix = Math.Clamp(_lightMix, 0.0, 1.0);
        double alpha = Math.Clamp(_veilAlpha, 0.04, 0.90);
        if (_veilStops is null || _veilBrush is null)
        {
            return;
        }

        Color veilColor = LerpColor(DarkVeilColor, LightVeilColor, mix);
        double[] factors =
        {
            Lerp(0.92, 1.00, mix),
            Lerp(0.76, 0.82, mix),
            Lerp(0.98, 0.94, mix)
        };
        double[] floors = { 0.05, 0.04, 0.05 };
        for (int i = 0; i < 3; i++)
        {
            _veilStops[i].Color = WithAlphaF(veilColor, Math.Max(floors[i] * (1.0 - mix * 0.35), alpha * factors[i]));
        }

        // Cross-fade ink through the middle of the material change so it never sits unreadable for long.
        double textMix = SmoothStep(0.04, 0.96, mix);
        Color ink = LerpColor(DarkGlassInk, LightGlassInk, textMix);
        Color secondary = LerpColor(DarkGlassInkSecondary, LightGlassInkSecondary, textMix);
        SetBrushColor(_inkBrush, ink);
        SetBrushColor(_inkSecondaryBrush, secondary);
        _coverRimBrush.Color = Color.FromArgb((byte)Math.Round(Lerp(0x5A, 0x78, mix)), 255, 255, 255);

        _accent = new AccentPair(_accentPrimaryCurrent, _accentSecondaryCurrent);

        bool uiLight = mix >= 0.50;
        if (uiLight != _visualLightInkActive)
        {
            _visualLightInkActive = uiLight;
            if(!_localControls)PlayButton.IsLightInk = uiLight;
            if(!_localControls)PrevButton.IsLightInk = uiLight;
            if(!_localControls)NextButton.IsLightInk = uiLight;

        }
        UpdateAlbumInk();
        ProgressBar.InvalidateVisual();
    }

    private void UpdateAcrylicTint()
    {
        if (_acrylicBackdrop is null) return;
        DpiScale dpi = PlayerDpi();
        _acrylicBackdrop.SetMaterial(EffectiveBlur * Density, _settings.FrostStrength, _settings.FrostGrain * Density,
            _lightMix >= 0.5, dpi.DpiScaleX, _settings.Appearance == GlassAppearance.Transparent, Lerp(1, _settings.Saturation, Density), Lerp(1, _settings.GlassClarity, Density));
    }

    private void UpdateAcrylicHost()
    {
        if (!IsVisible || _songHidden || _resting || _fold >= .999 || Density <= .001 || (_settings.Appearance == GlassAppearance.Transparent && (_settings.BlurRadius <= 0 || _settings.FrostStrength <= 0)) || _acrylicBackdrop is null || !_initialized || _hiddenToTray || WindowState == WindowState.Minimized || Opacity < 0.1)
        {
            _acrylicBackdrop?.Hide();
            return;
        }
        DpiScale dpi = PlayerDpi();
        // TranslatePoint may still reflect the preceding layout pass. Use the exact margin
        // assigned to the overlay this frame, relative to the actual physical window origin.
        if (!NativeMethods.GetWindowRect(_hwnd, out var bounds)) return;
        var visible=GlassClipGeometry.Rect;
        visible.Width*=_entrance;
        if(visible.Width<2){_acrylicBackdrop.Hide();return;}
        // Keep the native backdrop region stable while the WPF surface stretches.
        var clip=InTransit?_spring.TransformBounds(visible):_hostTransforms.TransformBounds(visible);
        int x = bounds.Left + (int)Math.Round((GlassHost.Margin.Left+clip.Left) * dpi.DpiScaleX);
        int y = bounds.Top + (int)Math.Round((GlassHost.Margin.Top+clip.Top) * dpi.DpiScaleY);
        int w = (int)Math.Round(clip.Width * dpi.DpiScaleX);
        int h = (int)Math.Round(clip.Height * dpi.DpiScaleY);
        _acrylicBackdrop.Place(x, y, w, h, GlassClipGeometry.RadiusX * _spring.ScaleX, dpi.DpiScaleX,UseCurve);
        _acrylicBackdrop.PlaceBelow(_hwnd);

    }

    private static void SetBrushColor(SolidColorBrush brush, Color color)
    {
        if (brush.Color != color) brush.Color = color;
    }

    protected override void OnLocationChanged(EventArgs e)
    {
        base.OnLocationChanged(e);
        if(_acrylicDrag)return;
        _backgroundInk?.Invalidate();
        UpdateAcrylicHost();
    }

    private static double Approach(double current, double target, double dt, double tau)
        => current + (target - current) * (1.0 - Math.Exp(-dt / tau));

    internal static Color ApproachColor(Color current, Color target, double dt, double tau)
    {
        double k=1-Math.Exp(-dt/tau);
        // At high refresh rates a rounded channel can stall several steps short of
        // its target and leave the compositor callback active indefinitely.
        byte Advance(byte from,byte to)
        {
            int diff=to-from;
            return diff==0?from:(byte)(from+Math.Sign(diff)*Math.Max(1,(int)Math.Round(Math.Abs(diff)*k)));
        }
        return Color.FromArgb(Advance(current.A,target.A),Advance(current.R,target.R),
            Advance(current.G,target.G),Advance(current.B,target.B));
    }

    private static Color LerpColor(Color a, Color b, double t)
    {
        t = Math.Clamp(t, 0.0, 1.0);
        return Color.FromArgb(
            (byte)Math.Round(a.A + (b.A - a.A) * t),
            (byte)Math.Round(a.R + (b.R - a.R) * t),
            (byte)Math.Round(a.G + (b.G - a.G) * t),
            (byte)Math.Round(a.B + (b.B - a.B) * t));
    }

    private static double Lerp(double a, double b, double t) => a + (b - a) * Math.Clamp(t, 0.0, 1.0);

    private static double SmoothStep(double edge0, double edge1, double x)
    {
        double t = Math.Clamp((x - edge0) / (edge1 - edge0), 0.0, 1.0);
        return t * t * (3.0 - 2.0 * t);
    }

    private static int ColorDistance(Color a, Color b)
        => Math.Max(Math.Max(Math.Abs(a.A - b.A), Math.Abs(a.R - b.R)), Math.Max(Math.Abs(a.G - b.G), Math.Abs(a.B - b.B)));


    /// <summary>Optics for the next frame: material settings + moving virtual key light for interaction.</summary>
    private GlassOptics BuildOptics()
    {
        double lx = -0.55, ly = -0.835;
        if (_dragPending || _dragging)
        {
            lx = _lightX;
            ly = _lightY;
        }
        else if (_hasPointerGlass && _settings.PointerGlow)
        {
            // Cursor slightly shifts the virtual key light so the lit Fresnel side follows interaction.
            double px = (_pointerGlassX - GlassWidth / 2) / (GlassWidth / 2);
            double py = (_pointerGlassY - GlassHeight / 2) / (GlassHeight / 2);
            double len = Math.Sqrt(px * px + py * py + .22);
            const double k = .22;
            lx += px / len * k;
            ly += py / len * k;
        }
        double energy = _dragging ? 1.0 : (_dragPending ? 0.35 : 0.0);
        // Environment-aware highlight: Apple's highlights belong to the lighting environment;
        // they are not a fixed white outline. On calm bright glass reflections recede; in darker
        // glass they carry slightly more light. HighlightStrength is the user's multiplier (0 = off).
        double highlightScale = GlassLens.AdaptiveHighlightScale(_resolvedLightInk, _backdropLuma, _settings.HighlightStrength);
        return new GlassOptics
        {
            BlurDip = _settings.BlurRadius,
            RadiusDip = _settings.CornerRadius,
            LightX = lx,
            LightY = ly,
            InteractionEnergy = energy,
            SpecularStrength = highlightScale,
            FrostStrength = _settings.FrostStrength,
            FrostGrain = _settings.FrostGrain
        };
    }
}
