using System.Text.Json;
using System.Text.Json.Serialization;

namespace Lume.Services;

public enum LyricMotion { Gentle, Wave, Light, Smart, Dock }
public enum LyricColorMode { Solid, Gradient, Album, Moon, Mist, Gold }
public enum WidgetLayout { Glass, Borderless, Capsule }

public enum GlassAppearance
{
    Auto,
    Clear,
    Smoke,
    Transparent
}

public enum LyricsSourceMode
{
    Auto,
    Local,
    QqMusic,
    Lrclib
}

public enum DockLyricsLines
{
    Single,
    Double
}

/// <summary>Ink for the transparent lyric layer drawn inside the real taskbar.</summary>
public enum TaskbarInkMode
{
    Auto,
    LightText,
    DarkText
}

public sealed record ScreenState(double X,double Y,int Scale,int Rate);
public sealed partial class WidgetSettings
{
    public bool RoomLight {get;set;}=true;
    public bool ContinuousCorners {get;set;}=true;
    public bool AutoFrost {get;set;}
    public bool HandSpin {get;set;}
    public bool NowToast {get;set;}
    public bool FourWays {get;set;}
    public bool Minimal {get;set;}
    public bool DiscMenu {get;set;}
    public bool EditLines {get;set;}
    public bool TaskAvoid {get;set;}=true;
    public bool LightFlow {get;set;}=true;
    public bool FocusDepth {get;set;}
    public bool RankLyrics {get;set;}=true;
    public bool StillFrame {get;set;}=true;
    public bool ScreenProfiles {get;set;}
    public bool AutoScenes {get;set;}
    public bool SearchTools {get;set;}=true;
    public bool Snapshots {get;set;}=true;
    public bool PreviousRelease {get;set;}
    public bool TrayPanel {get;set;}
    public bool Welcome {get;set;}=true;
    public bool GuideSeen {get;set;}
    public int TintColor {get;set;}=0x79bddb;
    public bool FollowDiscTint {get;set;}
    public int TintAmount {get;set;}
    public int TitleScale {get;set;}=100;
    public int MotionSpeed {get;set;}=100;
    public double RingWidth {get;set;}=2.6;
    public Dictionary<string,Dictionary<string,int>> CueEdits {get;set;}=new();
    public Dictionary<string,string> PresetSlots {get;set;}=new();
    public Dictionary<string,ScreenState> Screens {get;set;}=new();
    public bool StagedReveal { get; set; } = true;
    public bool AvoidPlayer { get; set; } = true;
    public bool IdleFocus { get; set; } = true;
    public bool DiscHint { get; set; } = false;
    public bool PreferOss {get;set;}=true;
    public bool ResumePackages {get;set;}=true;
    public bool FitMetadata {get;set;}=true;
    public bool BlendChanges {get;set;}=true;
    public bool AdaptiveClock {get;set;}=true;
    public bool ReuseGraphics {get;set;}=true;
    public bool FoldDependencies {get;set;}=true;
    public bool CustomLanguages {get;set;}
    public string TranslationFace {get;set;}="Microsoft YaHei UI";
    public string RomanFace {get;set;}="Segoe UI";
    public string TranslationInk {get;set;}="#83E6D2";
    public string RomanInk {get;set;}="#AED2FF";
    public double TranslationScale {get;set;}=95;
    public double RomanScale {get;set;}=90;
    public bool SongSync { get; set; } = true;
    public bool RollingLines { get; set; } = false;
    public bool TimingConfidence { get; set; } = true;
    public bool CountIn { get; set; } = true;
    public bool SourceLock { get; set; } = false;
    public bool HideUntitled { get; set; } = true;
    public bool RevealOnSong { get; set; } = true;
    public bool RetractOnEmpty { get; set; } = true;
    public string CloudMusicPath { get; set; } = "";
    public int RevealDurationMs { get; set; } = 570;
    public int DesktopRevealDurationMs { get; set; } = 570;
    public int DockRevealDurationMs { get; set; } = 570;
    public int RetractDurationMs { get; set; } = 480;
    public int DesktopRetractDurationMs { get; set; } = 480;
    public int DockRetractDurationMs { get; set; } = 480;
    public int[] TransportKeys { get; set; } = { 0x677,0x676,0x678 };
    public bool FullRest { get; set; } = false;
    public int PlayerChoice { get; set; }
    public int VisibleRows { get; set; } = 5;
    public Dictionary<string,int> SongOffsets { get; set; } = new();
    public bool BassBreath { get; set; }
    public int ReflectionStyle {get;set;}=1;
    public int ReflectionSensitivity {get;set;}=105;
    public int ReflectionGate {get;set;}=14;
    public int ReflectionWidth {get;set;}=110;
    public int ReflectionInertia {get;set;}=145;
    public int ReflectionDecay {get;set;}=220;
    public int ReflectionTint {get;set;}=32;
    public bool ReflectionGrooves {get;set;}=true;
    public bool ReflectionTwin {get;set;}=true;
    public bool ReflectionAttacks {get;set;}=true;
    public bool ReflectionSpread {get;set;}=true;
    public bool ReflectionPointer {get;set;}=true;
    public bool ReflectionExposure {get;set;}=true;
    public bool TrebleGlint { get; set; }
    public double BassDepth { get; set; } = 7.5;
    public double GlintStrength { get; set; } = 75;
    public bool BeatRing { get; set; } = false;
    [JsonPropertyName("ScreenPulse")] // Preserve the existing animation preference.
    public bool GlassSheen { get; set; } = true;
    public int SheenStrength { get; set; } = 100;
    public int SheenDurationMs { get; set; } = 740;
    public bool EdgeLight { get; set; } = true;
    public bool TuckDisc { get; set; } = false;
    public bool LyricTranslation { get; set; } = false;
    public bool LyricRoman { get; set; } = false;
    public bool SimplifyLyrics { get; set; } = true;
    public bool LyricOriginal { get; set; } = true;
    public bool MemoryLyrics { get; set; } = true;
    public bool MemoryCovers { get; set; } = true;
    public double BeatGain { get; set; } = 130;
    public bool LyricShade { get; set; } = true;
    public double ShadeLevel { get; set; } = 72;
    public int BeatStyle { get; set; }
    public int BeatColorMode { get; set; }
    public int BeatColor { get; set; } = 0xF4B679;
    // Window state
    public bool DiscOnRight { get; set; }
    public double? Left { get; set; }
    public double? Top { get; set; }
    public bool Topmost { get; set; } = true;
    public bool Locked { get; set; }
    public bool RunAtStartup { get; set; }

    public WidgetLayout Layout { get; set; } = WidgetLayout.Glass;
    public int WidgetScale { get; set; } = 100;
    public int WidgetWidth { get; set; } = 400;

    // Glass material
    public double CornerRadius { get; set; } = 30;
    /// <summary>0.35 = dense frosted tint, 0.95 = nearly clear glass.</summary>
    public double GlassClarity { get; set; } = 0.72;
    public double BlurRadius { get; set; } = 16;
    /// <summary>0 = crisp sampled desktop, 1 = fully frosted blurred desktop.</summary>
    public double FrostStrength { get; set; } = 1.0;
    /// <summary>0..1 fine deterministic frosted-glass grain.</summary>
    public double FrostGrain { get; set; } = 0.0;
    /// <summary>GPU colour saturation: 0 = greyscale, 1 = original, 2 = doubled.</summary>
    public double Saturation { get; set; } = 1.0;
    /// <summary>Real-time optical refresh target: 30, 60, 120, 180 or 220 Hz.</summary>
    public int LyricAdvanceMs { get; set; } = 150;
    public int RefreshRate { get; set; } = 60;
    /// <summary>0 = no bevel bending, 1 = default lens, 1.5 = exaggerated liquid refraction.</summary>
    public GlassAppearance Appearance { get; set; } = GlassAppearance.Transparent;
    public TaskbarInkMode TransparentInk { get; set; } = TaskbarInkMode.Auto;
    public bool WidePointerLight { get; set; } = true;
    public bool CacheDiscLight { get; set; }
    public bool CacheKeyLight { get; set; }
    public int PointerStrength { get; set; } = 100;
    public int PointerWidth { get; set; } = 100;
    public int PointerHeight { get; set; } = 100;
    public bool PointerGlow { get; set; } = true;
    /// <summary>0 disables specular/body highlights, 1 = adaptive default, 1.5 = stronger reflections.</summary>
    public double HighlightStrength { get; set; } = 1.0;

    // Lyrics and dock bar
    public bool LyricsEnabled { get; set; } = true;
    public bool OnlineArtwork { get; set; }
    public bool LyricsOnline { get; set; }
    public LyricsSourceMode LyricsSource { get; set; } = LyricsSourceMode.Auto;
    public bool CustomLyricColor { get; set; } = false;
    public bool InterludeDots { get; set; } = true;
    public bool VinylDetail { get; set; } = true;
    public bool ScrollTitle { get; set; } = true;
    public bool LeanRendering { get; set; } = true;
    public LyricColorMode SweepMode { get; set; } = LyricColorMode.Gradient;
    public int SweepStart { get; set; } = 0x69DBFF;
    public int SweepEnd { get; set; } = 0xB69BFF;
    [JsonIgnore] internal AccentPair SongColors { get; set; } = AccentPair.Default;
    public bool WordSweep { get; set; } = true;
    public bool RecordMaterial {get;set;}=true;
    public bool SeekLyrics {get;set;}=true;
    public bool GlideDrag {get;set;}
    public bool PassKey {get;set;}
    public bool TempoEase {get;set;}=true;
    public bool PlayerOffsets {get;set;}=true;
    public bool ShowProvider {get;set;}=true;
    public bool ShieldText {get;set;}=true;
    public bool GameLyrics {get;set;}
    public bool RecoverGraphics {get;set;}=true;
    public bool MonitorPace {get;set;}=true;
    [JsonIgnore] internal int DisplayHz { get; set; }
    [JsonIgnore] internal bool GpuBusy { get; set; }
    public bool Island {get;set;}=true;
    public bool IslandTrack {get;set;}=true;
    public bool IslandPause {get;set;}=true;
    public bool IslandTail {get;set;}=true;
    public bool IslandPark {get;set;}
    public bool BetaChannel {get;set;}
    public bool CrashReports {get;set;}
    public bool ContrastAssist {get;set;}=true;
    public bool InstrumentBars {get;set;}=true;
    public bool PeriodicUpdates {get;set;}=true;
    public bool ReconnectUpdates {get;set;}=true;
    public bool UpdateGlow {get;set;}=true;
    public bool BackgroundDownloads {get;set;}=false;
    public bool InstallAtExit {get;set;}=false;
    public bool UpdateHistory {get;set;}=true;
    public int UpdateHours {get;set;}=4;
    public bool DailyUpdates {get;set;}=true;
    public bool DeltaDownloads {get;set;}=true;
    public bool AnonymousStats {get;set;}
    public bool LocalLyricInk { get; set; } = true;
    public bool LyricHalo { get; set; } = true;
    public bool LongBreath { get; set; } = true;
    public bool LineDepth { get; set; } = true;
    public bool AlbumAccent { get; set; } = true;
    public bool VinylLight { get; set; } = true;
    public bool PlayGlow { get; set; } = true;
    public bool DiscGlowBass { get; set; } = false;
    public int DiscGlowStrength { get; set; } = 100;
    public int DiscGlowRange { get; set; } = 100;
    public int DiscGlowDepth { get; set; } = 100;
    public int DiscGlowColor { get; set; } = -1;
    public bool KeyGlowBass { get; set; } = false;
    public int KeyGlowStrength { get; set; } = 100;
    public int KeyGlowRange { get; set; } = 100;
    public int KeyGlowDepth { get; set; } = 100;
    public int KeyGlowColor { get; set; } = -1;
    public bool AmbientLight { get; set; } = true;
    public bool MorphIcon { get; set; } = true;
    public bool DirectionSlide { get; set; } = true;
    public bool SwapDisc { get; set; } = true;
    public bool LiquidDrag { get; set; } = true;
    public bool VolumeWheel { get; set; } = true;
    public bool FollowText { get; set; } = true;
    public bool OcclusionSaver { get; set; } = true;
    public string DockFamily { get; set; } = "系统默认";
    public string DesktopFamily { get; set; } = "系统默认";
    public LyricMotion MotionStyle { get; set; } = LyricMotion.Gentle;
    public bool RhythmAssist { get; set; } = true;
    public double GentleZoom { get; set; } = 10;
    public double WaveZoom { get; set; } = 14;
    public double SmartZoom { get; set; } = 12;
    public double ZoomAmount { get; set; } = 12;
    internal double StyleZoom
    {
        get=>MotionStyle switch { LyricMotion.Gentle=>GentleZoom,LyricMotion.Wave=>WaveZoom,
            LyricMotion.Smart=>SmartZoom,LyricMotion.Dock=>ZoomAmount,_=>0 };
        set
        {
            switch(MotionStyle)
            {
                case LyricMotion.Gentle: GentleZoom=value;break;
                case LyricMotion.Wave: WaveZoom=value;break;
                case LyricMotion.Smart: SmartZoom=value;break;
                case LyricMotion.Dock: ZoomAmount=value;break;
            }
        }
    }
    public int LyricRate { get; set; } = 0;
    internal int LyricFps => PowerLimited ? 30 : LyricRate==0 ? MotionRate : LyricRate;
    public double DockSpacing { get; set; }
    public bool DiscInertia { get; set; } = true;
    public bool FocusLyrics { get; set; } = true;
    public bool DiscProgress { get; set; } = true;
    public bool SmartAvoid { get; set; } = true;
    public bool PauseSleep { get; set; } = true;
    public int SleepDelay { get; set; } = 30;
    public bool Magnetic { get; set; } = true;
    public bool AutoFold { get; set; } = false;
    public bool EdgeSnap { get; set; } = true;
    public bool TrackMotion { get; set; } = true;
    public bool HideProgressBar { get; set; }
    public bool HoverProgressBar { get; set; }
    public bool KeepProgressTime { get; set; }
    public bool SeekPreview { get; set; } = true;
    public bool IdleSaver { get; set; } = true;
    public bool AdaptiveRate { get; set; } = true;
    public bool FullscreenSaver { get; set; } = true;
    public int AutoFoldSeconds { get; set; } = 15;
    [JsonIgnore] internal bool DiscMoving { get; set; }
    [JsonIgnore] internal bool PowerLimited { get; set; }
    internal int MotionRate => PowerLimited ? 30 : GpuBusy ? Math.Min(60,RefreshRate) : AdaptiveRate && MonitorPace && DisplayHz>0 ? Math.Min(RefreshRate,DisplayHz) : RefreshRate;
    public int LyricEdgeStrength { get; set; } = 35;
    public bool WordGlow { get; set; } = true;
    public bool HoverLyrics { get; set; } = true;
    public bool DesktopLyrics { get; set; }
    public bool DesktopLocked { get; set; }
    public bool DesktopDouble { get; set; } = true;
    public bool DesktopHideFullscreen { get; set; }
    public bool DesktopTop { get; set; } = true;
    public double DesktopFont { get; set; } = 30;
    public double DesktopGap { get; set; } = 6;
    public double DesktopSpacing { get; set; } = 1;
    public double DesktopWidth { get; set; } = 780;
    public double DesktopAlpha { get; set; } = 96;
    public int DesktopPlacement { get; set; } = -1;
    public double? DesktopX { get; set; }
    public double? DesktopY { get; set; }
    public TaskbarInkMode DesktopInk { get; set; }
    public bool DockLyricsEnabled { get; set; } = true;
    public DockLyricsLines DockLyricsLines { get; set; } = DockLyricsLines.Double;
    public double DockLyricsWidth { get; set; } = 680;
    public double DockLyricsFontSize { get; set; } = 15.5;
    public double DockLyricsOpacity { get; set; } = 0.96;
    public TaskbarInkMode TaskbarLyricsInk { get; set; } = TaskbarInkMode.Auto;
    public bool DockLyricsHideFullscreen { get; set; }

    // Preserve physical placement, startup registration and personal data on a UI reset.
    // Hotkeys have to be unregistered before registering their defaults.
    private static readonly System.Reflection.PropertyInfo[] Resettable=typeof(WidgetSettings)
        .GetProperties(System.Reflection.BindingFlags.Instance|System.Reflection.BindingFlags.Public)
        .Where(p=>p.CanWrite && p.Name is not (nameof(DiscOnRight) or nameof(CueEdits) or nameof(RunAtStartup)
            or nameof(Top) or nameof(TintColor) or nameof(Topmost) or nameof(Screens) or nameof(Left)
            or nameof(GuideSeen) or nameof(PresetSlots) or nameof(TransportKeys) or nameof(Locked) or nameof(SongOffsets)))
        .ToArray();
    internal void ResetPreferences(WidgetSettings defaults)
    {
        foreach(var p in Resettable)p.SetValue(this,p.GetValue(defaults));
        SongOffsets.Clear();
    }

    public WidgetSettings Clone() => (WidgetSettings)MemberwiseClone();

    public void Normalize()
    {
        NormalizeStudio();
        TranslationScale=double.IsFinite(TranslationScale)?Math.Clamp(TranslationScale,60,100):95;
        RomanScale=double.IsFinite(RomanScale)?Math.Clamp(RomanScale,60,100):90;
        TintColor&=0xffffff;TintAmount=Math.Clamp(TintAmount,0,30);
        RingWidth=double.IsFinite(RingWidth)?Math.Clamp(RingWidth,1,4):2.6;
        MotionSpeed=Math.Clamp(MotionSpeed,60,150);TitleScale=Math.Clamp(TitleScale,85,115);
        CueEdits??=new();PresetSlots??=new();Screens??=new();
        CornerRadius = double.IsFinite(CornerRadius) ? Math.Clamp(CornerRadius, 0, 52) : 30;
        GlassClarity = double.IsFinite(GlassClarity) ? Math.Clamp(GlassClarity, 0.35, 0.95) : 0.72;
        BlurRadius = double.IsFinite(BlurRadius) ? Math.Clamp(BlurRadius, 0, 120) : 16;
        FrostStrength = double.IsFinite(FrostStrength) ? Math.Clamp(FrostStrength, 0, 1) : 1.0;
        FrostGrain = double.IsFinite(FrostGrain) ? Math.Clamp(FrostGrain, 0, 1) : 0.0;
        Saturation = double.IsFinite(Saturation) ? Math.Clamp(Saturation, 0.0, 2.0) : 1.0;
        PointerStrength=Math.Clamp(PointerStrength,0,300);
        PointerWidth=Math.Clamp(PointerWidth,25,200);
        PointerHeight=Math.Clamp(PointerHeight,25,200);
        DiscGlowStrength=Math.Clamp(DiscGlowStrength,0,200);
        DiscGlowRange=Math.Clamp(DiscGlowRange,60,160);
        DiscGlowDepth=Math.Clamp(DiscGlowDepth,0,200);
        DiscGlowColor=Math.Clamp(DiscGlowColor,-1,16777215);
        KeyGlowStrength=Math.Clamp(KeyGlowStrength,0,200);
        KeyGlowRange=Math.Clamp(KeyGlowRange,60,160);
        KeyGlowDepth=Math.Clamp(KeyGlowDepth,0,200);
        KeyGlowColor=Math.Clamp(KeyGlowColor,-1,16777215);
        UpdateHours=Math.Clamp(UpdateHours,1,72);
        BassDepth=Math.Clamp(BassDepth,0,15);
        if(TransportKeys is not {Length:3})TransportKeys=new int[]{0x677,0x676,0x678};
        SheenStrength=Math.Clamp(SheenStrength,0,200);
        RevealDurationMs=Math.Clamp(RevealDurationMs,150,3000);
        DesktopRevealDurationMs=Math.Clamp(DesktopRevealDurationMs,0,3000);
        DockRevealDurationMs=Math.Clamp(DockRevealDurationMs,0,3000);
        RetractDurationMs=Math.Clamp(RetractDurationMs,150,3000);
        DesktopRetractDurationMs=Math.Clamp(DesktopRetractDurationMs,0,3000);
        DockRetractDurationMs=Math.Clamp(DockRetractDurationMs,0,3000);
        SheenDurationMs=Math.Clamp(SheenDurationMs,200,3000);
        ReflectionStyle=Math.Clamp(ReflectionStyle,0,3);
        ReflectionSensitivity=Math.Clamp(ReflectionSensitivity,15,200);
        ReflectionGate=Math.Clamp(ReflectionGate,0,80);
        ReflectionWidth=Math.Clamp(ReflectionWidth,55,165);
        ReflectionInertia=Math.Clamp(ReflectionInertia,0,400);
        ReflectionDecay=Math.Clamp(ReflectionDecay,60,650);
        ReflectionTint=Math.Clamp(ReflectionTint,0,100);
        GlintStrength=Math.Clamp(GlintStrength,0,100);
        BeatGain=Math.Clamp(BeatGain,0,250);
        ShadeLevel=Math.Clamp(ShadeLevel,0,100);
        BeatStyle=Math.Clamp(BeatStyle,0,2);
        BeatColorMode=Math.Clamp(BeatColorMode,0,2);
        BeatColor=Math.Clamp(BeatColor,0,0xffffff);
        if(!LyricTranslation && !LyricRoman)LyricOriginal=true;
        PlayerChoice=Math.Clamp(PlayerChoice,0,2);
        VisibleRows=Math.Clamp(VisibleRows,1,7);
        SongOffsets??=new();
        LyricAdvanceMs = Math.Clamp(LyricAdvanceMs, -3000, 3000);
        RefreshRate = RefreshRate is 30 or 60 or 120 or 180 or 220 ? RefreshRate : 60;
        HighlightStrength = double.IsFinite(HighlightStrength) ? Math.Clamp(HighlightStrength, 0.0, 1.5) : 1.0;
        DesktopFont = Math.Clamp(DesktopFont,16,64);
        DesktopGap = Math.Clamp(DesktopGap,0,32);
        if(!Enum.IsDefined(MotionStyle))MotionStyle=LyricMotion.Gentle;
        GentleZoom=Math.Clamp(GentleZoom,0,30);
        WaveZoom=Math.Clamp(WaveZoom,0,30);
        SmartZoom=Math.Clamp(SmartZoom,0,30);
        ZoomAmount=Math.Clamp(ZoomAmount,0,30);
        LyricRate=LyricRate is 30 or 60 or 90 or 120 or 144 or 165 or 180 or 220 or 240 ? LyricRate : 0;
        DockSpacing = double.IsFinite(DockSpacing) ? Math.Clamp(DockSpacing,0,8) : 0;
        DesktopSpacing = Math.Clamp(DesktopSpacing,0,8);
        DesktopWidth = Math.Clamp(DesktopWidth,300,1600);
        if (!Enum.IsDefined(SweepMode)) SweepMode=LyricColorMode.Gradient;
        SweepStart &= 0xffffff;
        SweepEnd &= 0xffffff;
        SleepDelay = Math.Clamp(SleepDelay,5,300);
        AutoFoldSeconds = Math.Clamp(AutoFoldSeconds,3,120);
        LyricEdgeStrength = Math.Clamp(LyricEdgeStrength, 0, 100);
        DesktopAlpha = Math.Clamp(DesktopAlpha,30,100);
        if (!Enum.IsDefined(DesktopInk)) DesktopInk = TaskbarInkMode.Auto;
        if (!Enum.IsDefined(Layout)) Layout = WidgetLayout.Glass;
        WidgetScale = Math.Clamp(WidgetScale,60,200);
        WidgetWidth = Math.Clamp(WidgetWidth, 320, 800);
        if (!Enum.IsDefined(Appearance)) Appearance = GlassAppearance.Transparent;
        if (!Enum.IsDefined(TransparentInk)) TransparentInk = TaskbarInkMode.Auto;
        if (!Enum.IsDefined(LyricsSource)) LyricsSource = LyricsSourceMode.Auto;
        if (!Enum.IsDefined(DockLyricsLines)) DockLyricsLines = DockLyricsLines.Double;
        if (!Enum.IsDefined(TaskbarLyricsInk)) TaskbarLyricsInk = TaskbarInkMode.Auto;
        DockLyricsWidth = double.IsFinite(DockLyricsWidth) ? Math.Clamp(DockLyricsWidth, 360, 1200) : 680;
        DockLyricsFontSize = double.IsFinite(DockLyricsFontSize) ? Math.Clamp(DockLyricsFontSize, 11, 26) : 15.5;
        DockLyricsOpacity = double.IsFinite(DockLyricsOpacity) ? Math.Clamp(DockLyricsOpacity, 0.5, 1.0) : 0.96;
    }
}

