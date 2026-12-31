using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Threading;

namespace Lume;

public partial class MainWindow
{
    private readonly DispatcherTimer _idleTimer=new(){Interval=TimeSpan.FromSeconds(5)};
    private readonly SolidColorBrush _artistMask=new(Colors.White);
    private bool _quiet,_resting;
    private ToolTip? _hint;
    private static readonly DependencyProperty QuietMixProperty=DependencyProperty.Register(
        "QuietMix",typeof(double),typeof(MainWindow),new PropertyMetadata(0d,(owner,_)=>((MainWindow)owner).ArrangeMusic()));

    private static readonly DependencyProperty SeekRevealProperty=DependencyProperty.Register(
        "SeekReveal",typeof(double),typeof(MainWindow),new PropertyMetadata(1d,(owner,_)=>((MainWindow)owner).ArrangeMusic()));
    private bool? seekShown;

    private void SyncSeekHover()
    {
        bool hover=_settings.HideProgressBar && _settings.HoverProgressBar;
        SetSeekReveal(!_settings.HideProgressBar || hover && (GlassHost.IsMouseOver || ProgressBar.IsMouseCaptured),hover);
    }

    internal void SetSeekReveal(bool show,bool animate)
    {
        if(seekShown==show && animate)return;
        bool initial=seekShown==null;
        seekShown=show;
        double from=(double)GetValue(SeekRevealProperty),to=show?1:0;
        if(initial || !animate || !_motionEnabled || !IsVisible || Math.Abs(from-to)<.001){
            BeginAnimation(SeekRevealProperty,null);
            SetValue(SeekRevealProperty,to);
            return;
        }
        // Reverse from the current phase. The lettering and rail use staggered easing in ArrangeMusic.
        var transition=new DoubleAnimation(from,to,TimeSpan.FromMilliseconds((show?360:470)*Math.Abs(to-from))){
            FillBehavior=FillBehavior.Stop,
            BeginTime=TimeSpan.FromMilliseconds(!show && from>.999?90:0)
        };
        Timeline.SetDesiredFrameRate(transition,_settings.MotionRate);
        BeginAnimation(SeekRevealProperty,transition);
        SetValue(SeekRevealProperty,to);
    }

    private void InitImmersion()
    {
        _idleTimer.Tick+=(_,_)=>{
            _idleTimer.Stop();
            if(CanQuiet() && !_dragging && !_dragPending && !_isScrubbing && _contextMenu?.IsOpen!=true)
                Quiet(true);
        };
        GlassHost.MouseEnter+=(_,_)=>{ArmQuiet();SyncSeekHover();};
        ProgressBar.LostMouseCapture+=(_,_)=>SyncSeekHover();
        GlassHost.MouseLeave+=(_,_)=>{CloseHint();ArmQuiet();SyncSeekHover();};
        TrackPanel.GotKeyboardFocus+=(_,_)=>Quiet(false);
        TrackPanel.LostKeyboardFocus+=(_,_)=>ArmQuiet();
        IsVisibleChanged+=(_,_)=>ArmQuiet();
    }
    private bool CanQuiet()=>(_settings.IdleFocus||_settings.Minimal) && !_discMode && !_resting && IsVisible &&
        !_exiting && !GlassHost.IsMouseOver && !TrackPanel.IsKeyboardFocusWithin;
    private void ArmQuiet()
    {
        _idleTimer.Stop();
        if(!CanQuiet())Quiet(false);
        else if(_settings.Minimal)Quiet(true);
        else if(!_quiet)_idleTimer.Start();
    }
    private void Quiet(bool value)
    {
        if(value==_quiet)return;
        _quiet=value;
        double to=value?1:0;
        if(!_motionEnabled || _resting)
        {
            BeginAnimation(QuietMixProperty,null);
            SetValue(QuietMixProperty,to);
            RefreshTitle();
            return;
        }
        // Each layer eases its own interval. Keep the shared phase linear on reversal.
        double from=(double)GetValue(QuietMixProperty);
        double duration=(value?1080:650)*Math.Abs(to-from);
        var animation=new DoubleAnimation(from,to,TimeSpan.FromMilliseconds(Math.Max(1,duration)));
        Timeline.SetDesiredFrameRate(animation,_settings.MotionRate);
        animation.Completed+=(_,_)=>RefreshTitle();
        BeginAnimation(QuietMixProperty,animation);
    }
    private double _progressAlpha=1,_timeAlpha=.82;
    private void StageContent(double idle)
    {
        double x=1-_fold;
        bool stage=_settings.StagedReveal;
        TrackPanel.Opacity=stage?SmoothStep(.24,.59,x):1-SmoothStep(0,.78,_fold);
        double artist=stage?SmoothStep(.35,.70,x):1;
        if(_settings.Minimal)artist*=1-SmoothStep(0,.75,idle);
        if(artist<1)
        {
            _artistMask.Opacity=artist;
            ArtistText.OpacityMask=_artistMask;
        }
        else if(ArtistText.OpacityMask!=null)ArtistText.OpacityMask=null;
        double progress=stage?SmoothStep(.47,.82,x):1;
        ProgressBar.Opacity=_progressAlpha*progress;
        ElapsedText.Opacity=DurationText.Opacity=_timeAlpha*progress*(_settings.Minimal?1-idle:1);
        if(_settings.Minimal)Beat.Opacity=1-idle;else Beat.Opacity=1;
        double buttons=(stage?SmoothStep(.59,.94,x):1)*(1-SmoothStep(0,.83,idle));
        PrevButton.Opacity=PlayButton.Opacity=NextButton.Opacity=buttons;
        PrevButton.IsHitTestVisible=PlayButton.IsHitTestVisible=NextButton.IsHitTestVisible=buttons>.35;
    }
    private void CloseHint()
    {
        if(_hint!=null)_hint.IsOpen=false;
        _hint=null;
    }
    private void ShowHint()
    {
        CloseHint();
        _hint=new ToolTip{
            PlacementTarget=CoverGroup,Placement=PlacementMode.Top,VerticalOffset=-6,
            IsHitTestVisible=false,StaysOpen=true,BorderThickness=new Thickness(0),
            Background=Brushes.Transparent,Padding=new Thickness(0),
            Content=new Border{CornerRadius=new CornerRadius(14),Padding=new Thickness(13,6,13,6),
                Background=new SolidColorBrush(Color.FromArgb(228,32,36,43)),
                Child=new TextBlock{Text=TitleText.Text,Foreground=Brushes.White,FontSize=12,
                    MaxWidth=250,TextTrimming=TextTrimming.CharacterEllipsis}}
        };
        _hint.IsOpen=true;
        if(_motionEnabled)_hint.BeginAnimation(OpacityProperty,new DoubleAnimation(0,1,TimeSpan.FromMilliseconds(160)));
    }
    private void SetRest(bool rest)
    {
        if(rest==_resting)return;
        _resting=rest;
        _dockLyrics?.SetHostAvailable(_stage==null && !_songHidden && !rest && IsVisible && !_hiddenToTray);
        if(rest)
        {
            CloseHint();
            ReleasePreview();
            _floating?.Hide();
            UseLyricFrames(false);
            _lyricsClockTimer.Stop();
            Root.Visibility=Visibility.Hidden;
            _acrylicBackdrop?.Hide();
        }
        else
        {
            Root.Visibility=_songHidden?Visibility.Hidden:Visibility.Visible;
            if(_motionEnabled)Root.BeginAnimation(OpacityProperty,new DoubleAnimation(0,1,TimeSpan.FromMilliseconds(260)));
            UpdateAcrylicHost();
            _clockSong=null;
            if(IsLoaded && !_exiting)_lyricsClockTimer.Start();
        }
        ArmFold();
        SyncMonitoring();
        ArmQuiet();
    }
}
