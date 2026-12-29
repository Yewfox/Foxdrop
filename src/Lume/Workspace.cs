using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Threading;
using System.Windows.Interop;
using System.Windows.Input;
using System.Text.Json;
using Lume.Services;
using Lume.Interop;
using Screen=System.Windows.Forms.Screen;
namespace Lume;
public partial class MainWindow
{
    bool FrozenPlayer=>_settings.StillFrame && _playback.IsPaused && !GlassHost.IsMouseOver && !_dragging && !_settings.DiscMoving;
    bool _wasFrozen;
    double EffectiveBlur=>_settings.AutoFrost && !_settings.PowerLimited?
        Math.Clamp(_settings.BlurRadius*(_backgroundInk.Textured?1.22:.78)+(_backgroundInk.Textured?4:0),0,120):_settings.BlurRadius;
    double _lastRim=-1;
    void LightRoom(){
        double a=_settings.RoomLight?Math.Round(.045+.18*(1-Math.Clamp(_backdropLuma,0,1)),2):0;
        if(Math.Abs(a-_lastRim)<.019)return;
        _lastRim=a;
        if(_motionEnabled&&!_settings.PowerLimited&&!FrozenPlayer)RoomRim.BeginAnimation(OpacityProperty,Tween(a,320));
        else{RoomRim.BeginAnimation(OpacityProperty,null);RoomRim.Opacity=a;}
    }
    string? lastScreen,scene;
    long workspaceAt,repairAt;
    bool restoring;
    Skin? manual;
    internal void ResetScene(){scene=null;}
    internal static string AutoScene(bool full,bool playing,int hour)=>full?"游戏":hour>=22||hour<7?"夜间":playing?"听歌":"办公";
    void RunWorkspace(bool full){
        if(!_initialized||_exiting)return;
        if(FrozenPlayer!=_wasFrozen){_wasFrozen=FrozenPlayer;RefreshTitle();}
        long now=Environment.TickCount64;
        if(now<workspaceAt||_dragging||_settings.DiscMoving||_coasting)return;
        workspaceAt=now+1400;
        if(_settings.RecoverGraphics && now>repairAt && IsVisible && !_songHidden && !_resting && !_covered &&
            (_acrylicBackdrop is not {ReadyForTest:true} || FrameClock.Stalled)){
            repairAt=now+30000;RequestRecovery();
        }
        if(_settings.ScreenProfiles)SaveScreen();
        string next="scene"+AutoScene(full,_playback.IsPlaying,DateTime.Now.Hour);
        if(_settings.AutoScenes && !_settings.StudioSchedule && next!=scene && _settingsWindow?.IsVisible!=true){
            scene=next;
            try{
                Skin? apply=null;
                if(_settings.PresetSlots.TryGetValue(next,out string? data)){
                    apply=JsonSerializer.Deserialize<Skin>(data);
                    manual??=Skin.Read(_settings);
                }else if(manual!=null){apply=manual;manual=null;}
                if(apply!=null){apply.Apply(_settings);OnSettingsEdited(_settings);}
            }catch(Exception ex){AppLog.Info("Scene "+ex.GetType().Name);}
        }
    }
    void SaveScreen(){
        if(!_initialized||_hwnd==IntPtr.Zero||!_settings.ScreenProfiles||restoring||!IsVisible||_discMode||_edgeFold||_tucked)return;
        var screen=Screen.FromHandle(_hwnd);
        var name=screen.DeviceName;
        bool moved=lastScreen!=null&&name!=lastScreen;
        lastScreen=name;
        if(moved && _settings.Screens.TryGetValue(name,out var pos)&&pos!=null&&double.IsFinite(pos.X+pos.Y)){
            restoring=true;
            try{
                _settings.WidgetScale=pos.Scale;_settings.RefreshRate=pos.Rate;_settings.Normalize();
                OnSettingsEdited(_settings);
                var area=screen.WorkingArea;
                var dpi=VisualTreeHelper.GetDpi(this);
                Left=Math.Clamp(pos.X,area.Left/dpi.DpiScaleX,Math.Max(area.Left/dpi.DpiScaleX,area.Right/dpi.DpiScaleX-Width));
                Top=Math.Clamp(pos.Y,area.Top/dpi.DpiScaleY,Math.Max(area.Top/dpi.DpiScaleY,area.Bottom/dpi.DpiScaleY-Height));
                _settingsWindow?.ReloadScene();ScheduleSave();
            }finally{restoring=false;}
        }else if(double.IsFinite(Left+Top)){
            var state=new ScreenState(Left,Top,_settings.WidgetScale,_settings.RefreshRate);
            if(_settings.Screens.GetValueOrDefault(name)!=state){_settings.Screens[name]=state;ScheduleSave();}
        }
    }
    void ConfigureWorkspace(){
        int c=_settings.TintColor;
        ColorWash.Background=new SolidColorBrush(Color.FromArgb((byte)(_settings.TintAmount*2.55),(byte)(c>>16),(byte)(c>>8),(byte)c));
        LightRoom();ArmQuiet();UpdateRing();
        if(!_settings.ScreenProfiles)lastScreen=null;
        if(!_settings.AutoScenes)scene=null;
        if(!_settings.AutoScenes && manual!=null){
            var restore=manual;manual=null;ResetScene();
            restore.Apply(_settings);_settingsWindow?.ReloadScene();OnSettingsEdited(_settings);
        }
        if(!_settings.NowToast)Notice.Visibility=Visibility.Collapsed;
    }
    void StartWorkspace(){
        ConfigureWorkspace();StartHub();
        _hold.Tick+=OnHold;
        CoverGroup.PreviewMouseLeftButtonDown+=ArmDisc;
        PreviewMouseMove+=DiscGesture;
        PreviewMouseLeftButtonUp+=FinishGesture;
        LostMouseCapture+=(_,_)=>{if(Mouse.LeftButton==MouseButtonState.Released)EndScratching();};
        if(!_settings.GuideSeen && _settings.Welcome && Environment.GetEnvironmentVariable("LUME_STATE_DIR")==null){
            _settings.GuideSeen=true;ScheduleSave();
            Dispatcher.InvokeAsync(()=>{if(!_exiting){OpenSettings();_settingsWindow?.ShowGuide();}},DispatcherPriority.ApplicationIdle);
        }
    }
    void StopWorkspace(){
        StopHub();_hold.Stop();quick?.Close();
        if(Notice.Tag is CancellationTokenSource c)c.Cancel();
    }
    void Toast(string value){
        if(!_settings.NowToast||_settings.PowerLimited||_resting||_songHidden||_fold>.3||!IsVisible||_exiting)return;
        if(Notice.Tag is CancellationTokenSource old)old.Cancel();
        NoticeLabel.Text=value;NoticeLabel.MaxWidth=GlassWidth*.72;
        Notice.Visibility=Visibility.Visible;
        var c=new CancellationTokenSource();Notice.Tag=c;
        void Paint(double time){
            double t=SmoothStep(0,240,time)*(1-SmoothStep(1000,1340,time));
            Notice.Opacity=_motionEnabled?t:1;
            NoticeScale.ScaleX=_motionEnabled?.55+.45*t:1;
            NoticeScale.ScaleY=_motionEnabled?.8+.2*t:1;
            if(time>=1340)Notice.Visibility=Visibility.Collapsed;
        }
        Paint(0);_=FrameClock.RunAsync(Notice,c,1340,Math.Min(60,_settings.MotionRate),Paint);
    }
    readonly DispatcherTimer _hold=new(){Interval=TimeSpan.FromMilliseconds(510)};
    Point? pressed;
    bool scratch;
    double lastAngle;
    Vector RadiusAt(Point p)=>p-new Point(CoverGroup.ActualWidth/2,CoverGroup.ActualHeight/2);
    void ArmDisc(object sender,MouseButtonEventArgs e){
        if(!_settings.HandSpin&&!_settings.DiscMenu&&!_settings.StudioSwipe)return;
        pressed=e.GetPosition(CoverGroup);_hold.Stop();
        if(_settings.DiscMenu)_hold.Start();
    }
    void DiscGesture(object sender,MouseEventArgs e){
        if(pressed is not Point start)return;
        if(e.LeftButton!=MouseButtonState.Pressed){EndScratching();return;}
        Point p=e.GetPosition(CoverGroup);
        if(TrySwipe(start,p)){e.Handled=true;return;}
        Vector a=RadiusAt(start),b=RadiusAt(p);
        if(!scratch){
            if(_dragging){pressed=null;_hold.Stop();return;}
            if((p-start).Length<3)return;
            _hold.Stop();
            if(!_settings.HandSpin||a.Length<7||Math.Abs(Vector.CrossProduct(a,p-start))<Math.Abs(Vector.Multiply(a,p-start))*1.18){pressed=null;return;}
            scratch=true;EndPointerSession();Mouse.Capture(CoverGroup);
            lastAngle=Math.Atan2(a.Y,a.X);
            double angle=DiscRotation.Angle;DiscRotation.BeginAnimation(RotateTransform.AngleProperty,null);DiscRotation.Angle=angle;
        }
        double theta=Math.Atan2(b.Y,b.X);
        DiscRotation.Angle+=Math.IEEERemainder(theta-lastAngle,Math.Tau)*180/Math.PI;
        lastAngle=theta;e.Handled=true;
    }
    void FinishGesture(object sender,MouseButtonEventArgs e){
        if(swiping){EndSwipe(true);e.Handled=true;return;}
        if(scratch)e.Handled=true;EndScratching();
    }
    void EndScratching(){
        EndSwipe(false);pressed=null;_hold.Stop();if(!scratch)return;
        scratch=false;if(Mouse.Captured==CoverGroup)Mouse.Capture(null);
        _spinRate=-1;_spinning=false;UpdateSpin(_playback.IsPlaying);
    }
    void OnHold(object? sender,EventArgs args){
        _hold.Stop();
        if(pressed==null||scratch||_dragging||!CoverGroup.IsMouseOver||Mouse.LeftButton!=MouseButtonState.Pressed||!_settings.DiscMenu)return;
        pressed=null;EndPointerSession();QuickPanel(true,false);
    }
}
