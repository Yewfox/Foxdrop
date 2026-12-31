using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using Lume.Services;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Interop;
using System.Windows.Data;
using Lume.Interop;
using Lume.Controls;

namespace Lume;

public partial class SettingsWindow
{
    private void LoadFromSettings()
    {
        _loading = true;
        _sheenDelay.Stop();
        InkAuto.IsChecked = _settings.TransparentInk == TaskbarInkMode.Auto;
        InkLight.IsChecked = _settings.TransparentInk == TaskbarInkMode.LightText;
        InkDark.IsChecked = _settings.TransparentInk == TaskbarInkMode.DarkText;
        ClaritySlider.Value = Math.Round(_settings.GlassClarity * 100);
        GlassLayoutRadio.IsChecked = _settings.Layout == WidgetLayout.Glass;
        BareLayoutRadio.IsChecked = _settings.Layout == WidgetLayout.Borderless;
        PillLayoutRadio.IsChecked = _settings.Layout == WidgetLayout.Capsule;
        PlayerScaleSlider.Value=_settings.WidgetScale;
        WidgetWidthSlider.Value = _settings.WidgetWidth;
        WidgetWidthValue.Text = $"{_settings.WidgetWidth} px";
        RadiusSlider.Value = _settings.CornerRadius;
        BlurSlider.Value = _settings.BlurRadius;
        RefractionSlider.Value = Math.Round(_settings.FrostStrength * 100);
        HighlightSlider.Value = Math.Round(_settings.FrostGrain * 100);
        SaturationSlider.Value = Math.Round(_settings.Saturation * 100);
        ClarityValue.Text = $"{_settings.GlassClarity * 100:0}%";
        RadiusValue.Text = $"{_settings.CornerRadius:0.#} px";
        BlurValue.Text = $"{_settings.BlurRadius:0.#} px";
        RefractionValue.Text = $"{_settings.FrostStrength * 100:0}%";
        HighlightValue.Text = $"{_settings.FrostGrain * 100:0}%";
        SaturationValue.Text = $"{_settings.Saturation * 100:0}%";
        LyricOffsetSlider.Value = _settings.LyricAdvanceMs;
        UpdateOffsetLabel(_settings.LyricAdvanceMs);
        Rate30Radio.IsChecked = _settings.RefreshRate == 30;
        Rate60Radio.IsChecked = _settings.RefreshRate == 60;
        Rate120Radio.IsChecked = _settings.RefreshRate == 120;
        Rate180Radio.IsChecked = _settings.RefreshRate == 180;
        Rate220Radio.IsChecked = _settings.RefreshRate == 220;

        AppearanceAutoRadio.IsChecked = _settings.Appearance == GlassAppearance.Auto;
        AppearanceClearRadio.IsChecked = _settings.Appearance == GlassAppearance.Clear;
        AppearanceSmokeRadio.IsChecked = _settings.Appearance == GlassAppearance.Smoke;
        AppearanceTransparentRadio.IsChecked = _settings.Appearance == GlassAppearance.Transparent;
        PointerGlowSwitch.IsChecked = _settings.PointerGlow;

        CustomLyricColorSwitch.IsChecked = _settings.CustomLyricColor;
        StagedRevealSwitch.IsChecked=_settings.StagedReveal;
        AvoidPlayerSwitch.IsChecked=_settings.AvoidPlayer;
        IdleFocusSwitch.IsChecked=_settings.IdleFocus;
        DiscHintSwitch.IsChecked=_settings.DiscHint;
        ShadeSwitch.IsChecked=_settings.LyricShade;
        BassSwitch.IsChecked=_settings.BassBreath;
        GlintSwitch.IsChecked=_settings.TrebleGlint;
        LoadReflection();
        BassSlider.Value=_settings.BassDepth;
        GlintSlider.Value=_settings.GlintStrength;
        ContrastAssistToggle.IsChecked=_settings.ContrastAssist;
        InstrumentBarsToggle.IsChecked=_settings.InstrumentBars;
        RecordMaterialToggle.IsChecked=_settings.RecordMaterial;
        SeekLyricsToggle.IsChecked=_settings.SeekLyrics;
        GlideDragBox.IsChecked=_settings.GlideDrag;
        PassKeyBox.IsChecked=_settings.PassKey;
        TempoEaseBox.IsChecked=_settings.TempoEase;
        PlayerOffsetsBox.IsChecked=_settings.PlayerOffsets;
        ShowProviderBox.IsChecked=_settings.ShowProvider;
        ShieldTextBox.IsChecked=_settings.ShieldText;
        GameLyricsBox.IsChecked=_settings.GameLyrics;
        RecoverGraphicsBox.IsChecked=_settings.RecoverGraphics;
        MonitorPaceBox.IsChecked=_settings.MonitorPace;
        IslandToggle.IsChecked=_settings.Island;
        IslandTrackToggle.IsChecked=_settings.IslandTrack;
        IslandPauseToggle.IsChecked=_settings.IslandPause;
        IslandTailToggle.IsChecked=_settings.IslandTail;
        IslandParkToggle.IsChecked=_settings.IslandPark;
        GainSlider.Value=_settings.BeatGain;
        ShadeSlider.Value=_settings.ShadeLevel;
        UpdateLevels();
        BeatRingSwitch.IsChecked=_settings.BeatRing;
        EdgeLightSwitch.IsChecked=_settings.EdgeLight;
        HideUntitledSwitch.IsChecked=_settings.HideUntitled;
        RevealOnSongSwitch.IsChecked=_settings.RevealOnSong;
        RetractOnEmptySwitch.IsChecked=_settings.RetractOnEmpty;
        RevealDurationSlider.Value=_settings.RevealDurationMs;
        DesktopRevealDurationSlider.Value=_settings.DesktopRevealDurationMs;
        DockRevealDurationSlider.Value=_settings.DockRevealDurationMs;
        RetractDurationSlider.Value=_settings.RetractDurationMs;
        DesktopRetractDurationSlider.Value=_settings.DesktopRetractDurationMs;
        DockRetractDurationSlider.Value=_settings.DockRetractDurationMs;
        GlassSheenSwitch.IsChecked=_settings.GlassSheen;
        SheenStrengthSlider.Value=_settings.SheenStrength;
        SheenDurationSlider.Value=_settings.SheenDurationMs;
        TuckDiscSwitch.IsChecked=_settings.TuckDisc;
        LyricTranslationSwitch.IsChecked=_settings.LyricTranslation;
        LyricRomanSwitch.IsChecked=_settings.LyricRoman;
        SimplifyLyricsSwitch.IsChecked=_settings.SimplifyLyrics;
        LyricOriginalSwitch.IsChecked=_settings.LyricOriginal;
        MemoryLyricsSwitch.IsChecked=_settings.MemoryLyrics;
        MemoryCoversSwitch.IsChecked=_settings.MemoryCovers;
        BeatBox.SelectedIndex=_settings.BeatStyle;
        BeatColorBox.SelectedIndex=_settings.BeatColorMode;
        ShowBeatColor();
        SongSyncSwitch.IsChecked=_settings.SongSync;
        RollingLinesSwitch.IsChecked=_settings.RollingLines;
        TimingConfidenceSwitch.IsChecked=_settings.TimingConfidence;
        CountInSwitch.IsChecked=_settings.CountIn;
        SourceLockSwitch.IsChecked=_settings.SourceLock;
        FullRestSwitch.IsChecked=_settings.FullRest;
        PlayerBox.SelectedIndex=_settings.PlayerChoice;
        RowsBox.SelectedIndex=_settings.VisibleRows-1;
        UpdateExtras();
        InterludeDotsSwitch.IsChecked = _settings.InterludeDots;
        VinylDetailSwitch.IsChecked = _settings.VinylDetail;
        ScrollTitleSwitch.IsChecked = _settings.ScrollTitle;
        LeanRenderingSwitch.IsChecked = _settings.LeanRendering;
        MoonSweep.IsChecked=_settings.SweepMode==LyricColorMode.Moon;
        MistSweep.IsChecked=_settings.SweepMode==LyricColorMode.Mist;
        GoldSweep.IsChecked=_settings.SweepMode==LyricColorMode.Gold;
        SolidSweep.IsChecked=_settings.SweepMode==LyricColorMode.Solid;
        GradientSweep.IsChecked=_settings.SweepMode==LyricColorMode.Gradient;
        AlbumSweep.IsChecked=_settings.SweepMode==LyricColorMode.Album;
        UpdateColors();
        WordSweepSwitch.IsChecked = _settings.WordSweep;
        LocalInkSwitch.IsChecked = _settings.LocalLyricInk;
        LyricHaloSwitch.IsChecked = _settings.LyricHalo;
        LongBreathSwitch.IsChecked = _settings.LongBreath;
        LineDepthSwitch.IsChecked = _settings.LineDepth;
        AlbumAccentSwitch.IsChecked = _settings.AlbumAccent;
        VinylLightSwitch.IsChecked = _settings.VinylLight;
        LoadGlowOptions();
        MorphIconSwitch.IsChecked = _settings.MorphIcon;
        DirectionSlideSwitch.IsChecked = _settings.DirectionSlide;
        SwapDiscSwitch.IsChecked = _settings.SwapDisc;
        LiquidDragSwitch.IsChecked = _settings.LiquidDrag;
        VolumeWheelSwitch.IsChecked = _settings.VolumeWheel;
        FollowTextSwitch.IsChecked = _settings.FollowText;
        OcclusionSaverSwitch.IsChecked = _settings.OcclusionSaver;
        DiscInertiaSwitch.IsChecked = _settings.DiscInertia;
        FocusLyricsSwitch.IsChecked = _settings.FocusLyrics;
        DiscProgressSwitch.IsChecked = _settings.DiscProgress;
        SmartAvoidSwitch.IsChecked = _settings.SmartAvoid;
        PauseSleepSwitch.IsChecked = _settings.PauseSleep;
        SleepSlider.Value=_settings.SleepDelay;
        MagneticSwitch.IsChecked = _settings.Magnetic;
        AutoFoldSwitch.IsChecked = _settings.AutoFold;
        EdgeSnapSwitch.IsChecked = _settings.EdgeSnap;
        TrackMotionSwitch.IsChecked = _settings.TrackMotion;
        HideProgressBarSwitch.IsChecked = _settings.HideProgressBar;
        HoverProgressBarSwitch.IsChecked = _settings.HoverProgressBar;
        KeepProgressTimeSwitch.IsChecked = _settings.KeepProgressTime;
        SeekPreviewSwitch.IsChecked = _settings.SeekPreview;
        IdleSaverSwitch.IsChecked = _settings.IdleSaver;
        AdaptiveRateSwitch.IsChecked = _settings.AdaptiveRate;
        FullscreenSaverSwitch.IsChecked = _settings.FullscreenSaver;
        DelaySlider.Value = _settings.AutoFoldSeconds;
        UpdateDelay();
        LyricEdgeSlider.Value=_settings.LyricEdgeStrength;
        UpdateEdgeLabel();
        WordGlowSwitch.IsChecked=_settings.WordGlow;
        HoverLyricsSwitch.IsChecked=_settings.HoverLyrics;
        DesktopLyricsSwitch.IsChecked=_settings.DesktopLyrics;
        DesktopDoubleSwitch.IsChecked=_settings.DesktopDouble;
        DesktopTopSwitch.IsChecked=_settings.DesktopTop;
        DesktopFullscreenSwitch.IsChecked=_settings.DesktopHideFullscreen;
        DesktopLockedSwitch.IsChecked=_settings.DesktopLocked;
        DockFamilyBox.ItemsSource=DesktopFamilyBox.ItemsSource=Families.Value;
        DockFamilyBox.SelectedItem=Families.Value.Contains(_settings.DockFamily)?_settings.DockFamily:Ui.T("系统默认");
        DesktopFamilyBox.SelectedItem=Families.Value.Contains(_settings.DesktopFamily)?_settings.DesktopFamily:Ui.T("系统默认");
        LyricRateBox.ItemsSource=LyricRates.Select(r=>r==0?Ui.T("跟随播放器"):$"{r} FPS").ToArray();
        LyricRateBox.SelectedIndex=Array.IndexOf(LyricRates,_settings.LyricRate);
        var selected=_settings.MotionStyle switch
        {
            LyricMotion.Wave=>WaveMotion,LyricMotion.Light=>LightMotion,
            LyricMotion.Smart=>SmartMotion,LyricMotion.Dock=>DockMotion,_=>GentleMotion
        };
        selected.IsChecked=true;
        RhythmSwitch.IsChecked=_settings.RhythmAssist;
        UpdateMotionControls();
        DockSpacingSlider.Value=_settings.DockSpacing;
        DesktopFontSlider.Value=_settings.DesktopFont;
        DesktopWidthSlider.Value=_settings.DesktopWidth;
        DesktopSpacingSlider.Value=_settings.DesktopSpacing;
        DesktopGapSlider.Value=_settings.DesktopGap;
        DesktopAlphaSlider.Value=_settings.DesktopAlpha;
        FloatAuto.IsChecked=_settings.DesktopInk==TaskbarInkMode.Auto;
        FloatWhite.IsChecked=_settings.DesktopInk==TaskbarInkMode.LightText;
        FloatDark.IsChecked=_settings.DesktopInk==TaskbarInkMode.DarkText;
        ExtraLabels();
        LyricsEnabledSwitch.IsChecked = _settings.LyricsEnabled;
        ArtworkSwitch.IsChecked = _settings.OnlineArtwork;
        LyricsOnlineSwitch.IsChecked = _settings.LyricsOnline;
        LyricsSourceAutoRadio.IsChecked = _settings.LyricsSource == LyricsSourceMode.Auto;
        LyricsSourceLocalRadio.IsChecked = _settings.LyricsSource == LyricsSourceMode.Local;
        LyricsSourceQqRadio.IsChecked = _settings.LyricsSource == LyricsSourceMode.QqMusic;
        LyricsSourceLrclibRadio.IsChecked = _settings.LyricsSource == LyricsSourceMode.Lrclib;

        DockLyricsEnabledSwitch.IsChecked = _settings.DockLyricsEnabled;
        DockSingleRadio.IsChecked = _settings.DockLyricsLines == DockLyricsLines.Single;
        DockDoubleRadio.IsChecked = _settings.DockLyricsLines == DockLyricsLines.Double;
        DockWidthSlider.Value = Math.Round(_settings.DockLyricsWidth);
        DockWidthValue.Text = $"{Math.Round(_settings.DockLyricsWidth):0} px";
        DockFontSlider.Value = Math.Round(_settings.DockLyricsFontSize * 2) / 2.0;
        DockFontValue.Text = $"{_settings.DockLyricsFontSize:0.#} px";
        DockOpacitySlider.Value = Math.Round(_settings.DockLyricsOpacity * 100);
        DockOpacityValue.Text = $"{Math.Round(_settings.DockLyricsOpacity * 100):0}%";
        DockInkAutoRadio.IsChecked = _settings.TaskbarLyricsInk == TaskbarInkMode.Auto;
        DockInkLightRadio.IsChecked = _settings.TaskbarLyricsInk == TaskbarInkMode.LightText;
        DockInkDarkRadio.IsChecked = _settings.TaskbarLyricsInk == TaskbarInkMode.DarkText;
        DockFullscreenSwitch.IsChecked = _settings.DockLyricsHideFullscreen;

        UpdateDependentOptionStates();
        _loading = false;
    }

    private void UpdateDependentOptionStates()
    {
        if (LyricsOptionsPanel is null || DockOptionsPanel is null) return;
        UpdatePlayerSize();
        bool bare = _settings.Layout == WidgetLayout.Borderless;
        MaterialHeading.Text = bare ? Ui.T("文字") : Ui.T("玻璃");
        MaterialControls.Visibility = ((Grid)PointerGlowSwitch.Parent).Visibility = bare ? Visibility.Collapsed : Visibility.Visible;
        RadiusSlider.Visibility = ((Grid)RadiusValue.Parent).Visibility = _settings.Layout == WidgetLayout.Glass ? Visibility.Visible : Visibility.Collapsed;
        LayoutHint.Text = _settings.Layout switch
        {
            WidgetLayout.Borderless => Ui.T("直接融入桌面，底部显示通栏进度。"),
            WidgetLayout.Capsule => Ui.T("圆形封面与横排控制键，缩放时保持比例。"),
            _ => Ui.T("大封面与居中控制键，圆角和模糊可调。")
        };
        bool pure = bare || _settings.Appearance == GlassAppearance.Transparent;
        InkOptions.Visibility = pure ? Visibility.Visible : Visibility.Collapsed;
        ClaritySlider.Visibility = ((Grid)ClarityValue.Parent).Visibility = pure ? Visibility.Collapsed : Visibility.Visible;
        HighlightSlider.Visibility = ((Grid)HighlightValue.Parent).Visibility = pure ? Visibility.Collapsed : Visibility.Visible;
        LyricsOptionsPanel.IsEnabled = true;
        LyricsOptionsPanel.Opacity = 1;
        LyricsOnlineSwitch.IsEnabled = _settings.LyricsSource != LyricsSourceMode.Local;
        DockOptionsPanel.IsEnabled = true;
        DockOptionsPanel.Opacity = 1;
        FloatOptions.Visibility=_settings.DesktopLyrics ? Visibility.Visible : Visibility.Collapsed;
    }
}
