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
    private string? _song;
    private bool _bindingSong;
    internal void BindSong(string? key)
    {
        if(_song!=key && SongSlider.IsMouseCaptureWithin)Mouse.Capture(null);
        _song=key;
        _bindingSong=true;
        SongPanel.IsEnabled=key!=null;
        SongSlider.Value=key==null?0:_settings.SongOffsets.GetValueOrDefault(key);
        SongValue.Text=key==null?Ui.T("等待播放"):$"{SongSlider.Value:+0;-0;0} ms";
        _bindingSong=false;
    }
    internal event Action? ListeningPreview;
    private void UpdateLevels()
    {
        RevealDurationValue.Text=$"{_settings.RevealDurationMs/1000d:0.00}{Ui.T(" 秒")}";
        DesktopRevealDurationValue.Text=$"{_settings.DesktopRevealDurationMs/1000d:0.00}{Ui.T(" 秒")}";
        DockRevealDurationValue.Text=$"{_settings.DockRevealDurationMs/1000d:0.00}{Ui.T(" 秒")}";
        RetractDurationValue.Text=$"{_settings.RetractDurationMs/1000d:0.00}{Ui.T(" 秒")}";
        DesktopRetractDurationValue.Text=$"{_settings.DesktopRetractDurationMs/1000d:0.00}{Ui.T(" 秒")}";
        DockRetractDurationValue.Text=$"{_settings.DockRetractDurationMs/1000d:0.00}{Ui.T(" 秒")}";
        RevealDurationSlider.IsEnabled=_settings.RevealOnSong;
        RetractDurationSlider.IsEnabled=_settings.RetractOnEmpty;
        SheenStrengthSlider.IsEnabled=SheenDurationSlider.IsEnabled=_settings.GlassSheen;
        SheenStrengthValue.Text=$"{_settings.SheenStrength}%";
        SheenDurationValue.Text=$"{_settings.SheenDurationMs/1000d:0.00}{Ui.T(" 秒")}";
        BassSlider.IsEnabled=_settings.BassBreath;
        GlintSlider.IsEnabled=_settings.TrebleGlint;
        ReflectionPanel.Visibility=_settings.FoldDependencies && !_settings.TrebleGlint?Visibility.Collapsed:Visibility.Visible;
        BassValue.Text=$"{_settings.BassDepth:0.0}%";
        GlintValue.Text=$"{_settings.GlintStrength:0}%";
        GainSlider.IsEnabled=_settings.BeatRing;
        ShadeSlider.IsEnabled=_settings.LyricShade;
        GainValue.Text=$"{_settings.BeatGain:0}%";
        ShadeValue.Text=$"{_settings.ShadeLevel:0}%";
    }
    private void ListeningChanged(object sender,RoutedPropertyChangedEventArgs<double> e)
    {
        if(_loading)return;
        _settings.BassDepth=BassSlider.Value;
        _settings.GlintStrength=GlintSlider.Value;
        _settings.BeatGain=GainSlider.Value;
        _settings.ShadeLevel=ShadeSlider.Value;
        UpdateLevels();
        ListeningPreview?.Invoke();
    }
    private void UpdateExtras()
    {
        UpdateLevels();
        BeatBox.IsEnabled=_settings.BeatRing;
        LyricOriginalSwitch.IsEnabled=_settings.LyricTranslation || _settings.LyricRoman;
        if(!LyricOriginalSwitch.IsEnabled && !_settings.LyricOriginal)
        {
            _settings.LyricOriginal=true;
            LyricOriginalSwitch.IsChecked=true;
        }
        PlayerBox.IsEnabled=_settings.SourceLock;
        ((Grid)DesktopDoubleSwitch.Parent).Visibility=_settings.RollingLines?Visibility.Collapsed:Visibility.Visible;
        RowsPanel.Visibility=_settings.RollingLines?Visibility.Visible:Visibility.Collapsed;
        SongPanel.Visibility=_settings.SongSync?Visibility.Visible:Visibility.Collapsed;
        BindSong(_song);
    }
    private void ShowBeatColor()
    {
        BeatPicker.Visibility=_settings.BeatColorMode==2?Visibility.Visible:Visibility.Collapsed;
        int rgb=_settings.BeatColor;
        BeatHex.Text=$"#{rgb:X6}";
        BeatChip.Background=new SolidColorBrush(Color.FromRgb((byte)(rgb>>16),(byte)(rgb>>8),(byte)rgb));
    }
    private void PickBeatColor(object sender,RoutedEventArgs e)
    {
        if(ChooseTone(_settings.BeatColor) is not int chosen)return;
        _settings.BeatColor=chosen;
        ShowBeatColor();
        Notify();
    }
    private void ChoiceChanged(object sender,SelectionChangedEventArgs e)
    {
        if(_loading || sender is not ComboBox box || box.SelectedIndex<0)return;
        if(box==BeatBox)_settings.BeatStyle=box.SelectedIndex;
        else if(box==BeatColorBox){_settings.BeatColorMode=box.SelectedIndex;ShowBeatColor();}
        else if(box==PlayerBox)_settings.PlayerChoice=box.SelectedIndex;
        else _settings.VisibleRows=box.SelectedIndex+1;
        Notify();
    }
    private void ClearSong(object sender,RoutedEventArgs e)=>SongSlider.Value=0;
    private void SongChanged(object sender,RoutedPropertyChangedEventArgs<double> e)
    {
        if(_loading || _bindingSong || _song==null)return;
        int ms=(int)Math.Round(e.NewValue);
        if(ms==0&&!_settings.PlayerOffsets)_settings.SongOffsets.Remove(_song);
        else _settings.SongOffsets[_song]=ms;
        SongValue.Text=$"{ms:+0;-0;0} ms";
        ZoomPreview?.Invoke();
    }

    private void EffectChanged(object sender, RoutedEventArgs e)
    {
        if (_loading) return;
        _settings.CustomLyricColor = CustomLyricColorSwitch.IsChecked==true;
        _settings.StagedReveal=StagedRevealSwitch.IsChecked==true;
        _settings.AvoidPlayer=AvoidPlayerSwitch.IsChecked==true;
        _settings.IdleFocus=IdleFocusSwitch.IsChecked==true;
        _settings.DiscHint=DiscHintSwitch.IsChecked==true;
        _settings.LyricShade=ShadeSwitch.IsChecked==true;
        _settings.BassBreath=BassSwitch.IsChecked==true;
        _settings.TrebleGlint=GlintSwitch.IsChecked==true;
        _settings.BeatRing=BeatRingSwitch.IsChecked==true;
        _settings.EdgeLight=EdgeLightSwitch.IsChecked==true;
        _settings.HideUntitled=HideUntitledSwitch.IsChecked==true;
        _settings.RevealOnSong=RevealOnSongSwitch.IsChecked==true;
        _settings.RetractOnEmpty=RetractOnEmptySwitch.IsChecked==true;
        _settings.GlassSheen=GlassSheenSwitch.IsChecked==true;
        _settings.TuckDisc=TuckDiscSwitch.IsChecked==true;
        _settings.LyricTranslation=LyricTranslationSwitch.IsChecked==true;
        _settings.LyricRoman=LyricRomanSwitch.IsChecked==true;
        _settings.SimplifyLyrics=SimplifyLyricsSwitch.IsChecked==true;
        _settings.LyricOriginal=LyricOriginalSwitch.IsChecked==true;
        _settings.MemoryLyrics=MemoryLyricsSwitch.IsChecked==true;
        _settings.MemoryCovers=MemoryCoversSwitch.IsChecked==true;
        _settings.SongSync=SongSyncSwitch.IsChecked==true;
        _settings.RollingLines=RollingLinesSwitch.IsChecked==true;
        _settings.TimingConfidence=TimingConfidenceSwitch.IsChecked==true;
        _settings.CountIn=CountInSwitch.IsChecked==true;
        _settings.SourceLock=SourceLockSwitch.IsChecked==true;
        _settings.FullRest=FullRestSwitch.IsChecked==true;
        UpdateExtras();
        _settings.InterludeDots = InterludeDotsSwitch.IsChecked==true;
        _settings.VinylDetail = VinylDetailSwitch.IsChecked==true;
        _settings.ScrollTitle = ScrollTitleSwitch.IsChecked==true;
        _settings.LeanRendering = LeanRenderingSwitch.IsChecked==true;
        if(sender==CustomLyricColorSwitch && _settings.CustomLyricColor) WordSweepSwitch.IsChecked=true;
        if(sender==WordSweepSwitch && WordSweepSwitch.IsChecked!=true) CustomLyricColorSwitch.IsChecked=false;
        UpdateColors();
        _settings.WordSweep = WordSweepSwitch.IsChecked == true;
        _settings.LocalLyricInk = LocalInkSwitch.IsChecked == true;
        _settings.LyricHalo = LyricHaloSwitch.IsChecked == true;
        _settings.LongBreath = LongBreathSwitch.IsChecked == true;
        _settings.LineDepth = LineDepthSwitch.IsChecked == true;
        _settings.AlbumAccent = AlbumAccentSwitch.IsChecked == true;
        _settings.VinylLight = VinylLightSwitch.IsChecked == true;
        _settings.AmbientLight = AmbientLightSwitch.IsChecked==true;
        _settings.MorphIcon = MorphIconSwitch.IsChecked==true;
        _settings.DirectionSlide = DirectionSlideSwitch.IsChecked==true;
        _settings.SwapDisc = SwapDiscSwitch.IsChecked==true;
        _settings.LiquidDrag = LiquidDragSwitch.IsChecked==true;
        _settings.VolumeWheel = VolumeWheelSwitch.IsChecked==true;
        _settings.FollowText = FollowTextSwitch.IsChecked==true;
        _settings.OcclusionSaver = OcclusionSaverSwitch.IsChecked==true;
        _settings.DiscInertia = DiscInertiaSwitch.IsChecked==true;
        _settings.FocusLyrics = FocusLyricsSwitch.IsChecked==true;
        _settings.DiscProgress = DiscProgressSwitch.IsChecked==true;
        _settings.SmartAvoid = SmartAvoidSwitch.IsChecked==true;
        _settings.PauseSleep = PauseSleepSwitch.IsChecked==true;
        _settings.Magnetic = MagneticSwitch.IsChecked == true;
        _settings.AutoFold = AutoFoldSwitch.IsChecked == true;
        _settings.EdgeSnap = EdgeSnapSwitch.IsChecked == true;
        _settings.TrackMotion = TrackMotionSwitch.IsChecked == true;
        _settings.HideProgressBar = HideProgressBarSwitch.IsChecked == true;
        _settings.HoverProgressBar = HoverProgressBarSwitch.IsChecked == true;
        _settings.KeepProgressTime = KeepProgressTimeSwitch.IsChecked == true;
        _settings.SeekPreview = SeekPreviewSwitch.IsChecked == true;
        _settings.IdleSaver = IdleSaverSwitch.IsChecked == true;
        _settings.AdaptiveRate = AdaptiveRateSwitch.IsChecked == true;
        _settings.FullscreenSaver = FullscreenSaverSwitch.IsChecked == true;
        UpdateDelay();
        Notify();
    }

    internal event Action? GlassSheenPreview;
    internal event Action<bool>? LyricPreview;
    private void LyricPreview_Click(object sender,RoutedEventArgs e)=>LyricPreview?.Invoke((sender as FrameworkElement)?.Tag as string=="Dock");
    internal event Action? PresenceEdited,PresencePreview;
    private void PreviewPresence_Click(object sender,RoutedEventArgs e)=>PresencePreview?.Invoke();
    private void PresenceDurationChanged(object sender,RoutedPropertyChangedEventArgs<double> e)
    {
        if(_loading)return;
        _settings.RevealDurationMs=(int)Math.Round(RevealDurationSlider.Value);
        _settings.DesktopRevealDurationMs=(int)Math.Round(DesktopRevealDurationSlider.Value);
        _settings.DockRevealDurationMs=(int)Math.Round(DockRevealDurationSlider.Value);
        _settings.RetractDurationMs=(int)Math.Round(RetractDurationSlider.Value);
        _settings.DesktopRetractDurationMs=(int)Math.Round(DesktopRetractDurationSlider.Value);
        _settings.DockRetractDurationMs=(int)Math.Round(DockRetractDurationSlider.Value);
        UpdateLevels();
        PresenceEdited?.Invoke();
    }
    internal event Action? SheenEdited;
    private readonly System.Windows.Threading.DispatcherTimer _sheenDelay=new(){Interval=TimeSpan.FromMilliseconds(200)};
    private void SheenChanged(object sender,RoutedPropertyChangedEventArgs<double> e)
    {
        if(_loading)return;
        _settings.SheenStrength=(int)Math.Round(SheenStrengthSlider.Value);
        _settings.SheenDurationMs=(int)Math.Round(SheenDurationSlider.Value);
        UpdateLevels();
        SheenEdited?.Invoke();
        _sheenDelay.Stop();
        if(_settings.GlassSheen && _settings.SheenStrength>0)_sheenDelay.Start();
    }
    private void GlassSheenPreview_Click(object sender,RoutedEventArgs e)
    {
        _sheenDelay.Stop();
        GlassSheenPreview?.Invoke();
    }
    internal event Action? EdgePreview;
    private void UpdateEdgeLabel() => LyricEdgeValue.Text =
        _settings.LyricEdgeStrength == 0 ? Ui.T("关闭") : $"{_settings.LyricEdgeStrength}%";

    private void LyricEdgeChanged(object sender, RoutedPropertyChangedEventArgs<double> e)
    {
        if (_loading) return;
        _settings.LyricEdgeStrength = (int)Math.Round(e.NewValue);
        UpdateEdgeLabel();
        UpdateLyricSample();
        if (EdgePreview is null) Notify();
        else EdgePreview();
    }

    private void ExtraLabels()
    {
        DesktopFontValue.Text=$"{_settings.DesktopFont:0} px";
        DesktopWidthValue.Text=$"{_settings.DesktopWidth:0} px";
        DockSpacingValue.Text=$"{_settings.DockSpacing:0.#} px";
        DesktopSpacingValue.Text=$"{_settings.DesktopSpacing:0.#} px";
        DesktopGapValue.Text=$"{_settings.DesktopGap:0} px";
        DesktopAlphaValue.Text=$"{_settings.DesktopAlpha:0} %";
    }
    private void ExtraSlider(object sender,RoutedPropertyChangedEventArgs<double> e) => ExtraChanged(sender,e);
    private void ExtraChanged(object sender,RoutedEventArgs e)
    {
        if(_loading)return;
        _settings.WordGlow=WordGlowSwitch.IsChecked==true;
        _settings.HoverLyrics=HoverLyricsSwitch.IsChecked==true;
        _settings.DesktopLyrics=DesktopLyricsSwitch.IsChecked==true;
        _settings.DesktopDouble=DesktopDoubleSwitch.IsChecked==true;
        _settings.DesktopTop=DesktopTopSwitch.IsChecked==true;
        _settings.DesktopHideFullscreen=DesktopFullscreenSwitch.IsChecked==true;
        _settings.DesktopLocked=DesktopLockedSwitch.IsChecked==true;
        _settings.DesktopFont=DesktopFontSlider.Value;
        _settings.DesktopWidth=DesktopWidthSlider.Value;
        _settings.DockSpacing=DockSpacingSlider.Value;
        _settings.DesktopSpacing=DesktopSpacingSlider.Value;
        _settings.DesktopGap=DesktopGapSlider.Value;
        _settings.DesktopAlpha=DesktopAlphaSlider.Value;
        _settings.DesktopInk=FloatWhite.IsChecked==true?TaskbarInkMode.LightText:FloatDark.IsChecked==true?TaskbarInkMode.DarkText:TaskbarInkMode.Auto;
        if(sender==DesktopLyricsSwitch && _settings.DesktopLyrics) LyricsEnabledSwitch.IsChecked=true;
        ExtraLabels();
        UpdateDependentOptionStates();
        Notify();
    }
    internal event Action<int>? PositionRequested;
    private static readonly int[] LyricRates={0,30,60,90,120,144,165,180,220,240};
}
