using System.Windows;
using System.Windows.Input;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using System.Runtime.InteropServices;
using System.Text.Json;
using System.Globalization;
using System.Diagnostics;
using Lume.Services;
using Lume.Interop;
using Screen=System.Windows.Forms.Screen;
using Windows.Media.Devices;
using Windows.Devices.Enumeration;
namespace Lume;
internal record DeskSpot(double X,double Y,double? LyricsX,double? LyricsY,int Scale,WidgetLayout Layout,int Width);
public partial class MainWindow{
    readonly DispatcherTimer hubTicker=new(DispatcherPriority.Background);
    long envAt;
    bool hubReady,meetingHidden;
    string? clockMode;
    internal void HubChanged(string key){
        if(key is "Language" or "Remember" or "Extensions")ReloadLyricsForTest();
        if(key=="Schedule")clockMode=null;
        if(key=="Remember"&&_settings.StudioRemember){forgotten=null;_=SessionGain(null);}
        if(key=="Review")Review(0);
        if(key=="Loop")loopA=loopB=-1;
        if(key=="Dodge")ClearDodge();
        if(key=="Designer")ApplyPositions();
        ConfigureHub();
    }
    void StartHub(){
        hubReady=true;dodgeWake.Tick+=(_,_)=>StepDodge(0);hubTicker.Tick+=(_,_)=>PulseHub();
        GlassHost.PreviewMouseLeftButtonDown+=FlipMetadata;
        ConfigureHub();
    }
    void ConfigureHub(){
        if(!hubReady||_exiting)return;
        var s=_settings;
        if(!s.StudioTimer)CancelFade(true);
        if(!s.StudioFlip)CloseMetadata();
        if(!s.StudioLoop)loopA=loopB=-1;
        if(!s.StudioSnap)guide?.Hide();
        if(!s.StudioMeeting)SetQuiet(false);
        if(!s.StudioAvoid)ReturnFromButtons();
        if(!s.StudioMorph)RestoreCapsule();
        if(!s.StudioSpaces)deskKey=null;
        if(!s.StudioDodge)ClearDodge();
        else if(!dodgeFrames&&!dodgeWake.IsEnabled)StepDodge(0);
        if(!s.StudioExtensions&&plugin!=null)UseExtension(null);
        if(!s.StudioPhones){phoneId=null;pausedDevice=null;}
        if(!s.StudioDesigner&&hasDesign){hasDesign=false;PresentShape();}
        hasDesign=s.StudioDesigner;
        if(hasDesign)ApplyPositions();
        RefreshAura();UpdateRibbon();
        RunHubTimer();
    }
    bool hasDesign;
    void RunHubTimer(){
        var s=_settings;
        bool need=s.StudioLoop&&loopB>loopA||s.StudioYear||s.StudioDiary||s.StudioRemember||s.StudioRibbon||s.StudioAvoid||s.StudioMeeting||s.StudioSpaces||s.StudioPhones||s.StudioSchedule||s.StudioExtensions||sleepEnd!=0;
        hubTicker.Interval=TimeSpan.FromMilliseconds(s.StudioLoop&&loopB>loopA?80:s.PowerLimited?900:s.StudioRibbon||sleepEnd!=0?220:900);
        hubTicker.IsEnabled=need;
        if(!need)store?.Flush();
    }
    void StopHub(){
        hubReady=false;ClearDodge();hubTicker.Stop();if(_settings.StudioRemember&&_track!=null)SaveMemo(false);store?.Flush();CancelFade(true);
        ribbon?.Close();ribbon=null;guide?.Close();guide=null;
        GlowFlow.BeginAnimation(OpacityProperty,null);
    }
    void PulseHub(){
        if(_exiting)return;
        try{
            long now=Environment.TickCount64;
            if(_settings.StudioLoop&&loopB>loopA&&_playback.IsPlaying&&_timeline is {} playing&&_scrubSeconds==null&&now>=nextLoop&&MediaService.EffectiveSeconds(playing,_playback,DateTimeOffset.UtcNow)>=loopB){nextLoop=now+900;SeekAt(loopA);}
            if(sleepEnd!=0)FadeStep(now);
            if(_settings.StudioRibbon)UpdateRibbon();
            if(now<envAt)return;
            envAt=now+850;
            BookPulse(now);
            if(_settings.StudioPhones)CheckPhones();
            if(_settings.StudioExtensions)CheckExtension();
            if(_settings.StudioSchedule)ScheduleTheme();
            if(_settings.StudioMeeting||_settings.StudioAvoid||_settings.StudioSpaces)CheckDesktop();
        }catch(Exception ex){AppLog.Info("Hub "+ex.GetType().Name);}
    }
    internal static bool ClockTime(string raw,out TimeSpan when)=>TimeSpan.TryParseExact(raw,@"hh\:mm",CultureInfo.InvariantCulture,out when);
    internal static bool IsDay(TimeSpan now,TimeSpan start,TimeSpan end)=>start<end?now>=start&&now<end:now>=start||now<end;
    void ScheduleTheme(){
        if(_dragging||_settings.DiscMoving||_settingsWindow?.IsVisible==true||!ClockTime(_settings.LightAt,out var a)||!ClockTime(_settings.DarkAt,out var b)||a==b)return;
        string slot="clock/"+(IsDay(DateTime.Now.TimeOfDay,a,b)?"day":"night");
        if(clockMode==slot||!_settings.PresetSlots.TryGetValue(slot,out var json))return;
        clockMode=slot;JsonSerializer.Deserialize<Skin>(json)?.Apply(_settings);OnSettingsEdited(_settings);
    }
    long sleepEnd;
    float beforeFade=-1;
    string? sleepSource;
    bool changingGain,endingFade;
    static string Exe(string source)=>Path.GetFileName(source).ToLowerInvariant() switch{
        "chrome" or "google chrome"=>"chrome.exe","msedge" or "microsoft.microsoftedge.stable"=>"msedge.exe",
        "cloudmusic" or "netease.cloudmusic"=>"cloudmusic.exe","qqmusic"=>"qqmusic.exe",var name=>name};
    async Task<float> SessionGain(float? value,string? source=null){
        string app=source??_playback.SourceApp??"",exe=Exe(app);
        if(changingGain||!exe.EndsWith(".exe",StringComparison.OrdinalIgnoreCase))return -1;
        changingGain=true;
        try{
            float level=await Task.Run(()=>{
                var start=LumeAdjustAppVolume(exe,0);
                return start>=0&&value.HasValue?LumeAdjustAppVolume(exe,value.Value-start):start;
            });
            if(app==_playback.SourceApp&&sleepEnd==0&&level>=0){gainSource=app;lastGain=level;}
            return level;
        }catch{return -1;}finally{changingGain=false;}
    }
    void SleepCommand(string op,Action<string> line){
        if(op=="cancel"){CancelFade(true);line(Ui.T("已取消。"));return;}
        if(op=="timer"){
            if(!_playback.HasSession){line(Ui.T("请先播放音乐。"));return;}
            CancelFade(true);sleepSource=_playback.SourceApp;sleepEnd=Environment.TickCount64+60000L*_settings.SleepMinutes;RunHubTimer();
        }
        line(sleepEnd==0?Ui.T("未计时。"):Ui.T("剩余 ")+DurationLabel((int)Math.Max(0,(sleepEnd-Environment.TickCount64)/1000))+Ui.T("，切换播放器会自动取消。"));
    }
    void CancelFade(bool restore){
        if(sleepEnd==0)return;
        var gain=beforeFade;var source=sleepSource;beforeFade=-1;sleepEnd=0;sleepSource=null;
        if(restore&&gain>=0&&source!=null){
            try{string exe=Exe(source);var now=LumeAdjustAppVolume(exe,0);if(now>=0)LumeAdjustAppVolume(exe,gain-now);}catch{}
        }
        if(hubReady)RunHubTimer();
    }
    async void FadeStep(long now){
        if(endingFade||changingGain)return;
        if(sleepSource!=_playback.SourceApp||!_playback.HasSession){CancelFade(true);return;}
        double remain=(sleepEnd-now)/20000d;
        if(remain>1)return;
        endingFade=true;
        try{
            if(remain<=0){
                if(_playback.IsPlaying&&_playback.CanPlayPause&&_media.GetPlaybackState().IsPlaying)await _media.TogglePlayPauseAsync();
                CancelFade(true);return;
            }
            if(beforeFade<0)beforeFade=await SessionGain(null);
            if(sleepEnd!=0&&beforeFade>=0&&_playback.IsPlaying){
                float original=beforeFade;var owner=sleepSource;
                await SessionGain(original*(float)remain);
                if(sleepEnd==0&&owner!=null)await SessionGain(original,owner);
            }
        }catch{CancelFade(true);}finally{endingFade=false;}
    }
    string? phoneId,pausedDevice,pausedApp,pausedTrack;
    bool isPhone,checkingDevice;
    async void CheckPhones(){
        if(checkingDevice)return;
        checkingDevice=true;
        try{
            var id=MediaDevice.GetDefaultAudioRenderId(AudioDeviceRole.Default)??"";
            if(id==phoneId)return;
            string label=id.Length>0?(await DeviceInformation.CreateFromIdAsync(id)).Name:"";
            if(!_settings.StudioPhones||_exiting)return;
            var previous=phoneId;bool wasPhone=isPhone;
            phoneId=id;isPhone=label.Contains("耳机")||label.Contains("耳麦")||label.Contains("耳塞")||label.Contains("head",StringComparison.OrdinalIgnoreCase)||label.Contains("buds",StringComparison.OrdinalIgnoreCase)||label.Contains("AirPods",StringComparison.OrdinalIgnoreCase);
            if(wasPhone&&!isPhone&&_playback.IsPlaying&&_playback.CanPlayPause&&_media.GetPlaybackState().IsPlaying){
                pausedTrack=CurrentSong;pausedApp=_playback.SourceApp;
                pausedDevice=await _media.TogglePlayPauseAsync()?previous:null;
            }else if(isPhone&&pausedDevice!=null){
                bool resume=_settings.ResumePhones&&id==pausedDevice&&pausedApp==_playback.SourceApp&&pausedTrack==CurrentSong&&_playback.IsPaused;
                pausedDevice=null;if(resume&&_media.GetPlaybackState().IsPaused)await _media.TogglePlayPauseAsync();
            }
        }catch{}finally{checkingDevice=false;}
    }
    void SetQuiet(bool hidden){
        if(meetingHidden==hidden)return;
        meetingHidden=hidden;
        if(hidden){
            if(!_hiddenToTray&&IsVisible){meetingWasVisible=true;HideToTray();}
            _floating?.Hide();_dockLyrics?.Hide();ribbon?.Hide();
        }else if(meetingWasVisible){meetingWasVisible=false;_hiddenToTray=false;ShowActivated=false;if(!IsVisible&&!_songHidden)Show();SyncMonitoring();UpdateAcrylicHost();UpdateChromeState();_dockLyrics?.SetHostAvailable(_stage==null && !_songHidden&&!_resting);TickLyricsClock();}
    }
    bool meetingWasVisible;
    string? deskKey;
    Point? homeAt;
    [ComImport,Guid("A5CD92FF-29BE-454C-8D04-D82879FB3F1B"),InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface IDesktops{
        [PreserveSig]int IsWindowOnCurrentVirtualDesktop(IntPtr h,out int result);
        [PreserveSig]int GetWindowDesktopId(IntPtr h,out Guid id);
        [PreserveSig]int MoveWindowToDesktop(IntPtr h,ref Guid id);
    }
    IDesktops? desktops;
    void CheckDesktop(){
        var h=NativeMethods.GetForegroundWindow();
        if(h==IntPtr.Zero)return;
        NativeMethods.GetWindowThreadProcessId(h,out var pid);
        bool own=pid==Environment.ProcessId;
        if(_settings.StudioMeeting){
            string name="";
            try{using var proc=Process.GetProcessById((int)pid);name=proc.ProcessName;}catch{}
            SetQuiet(_settings.MeetingApps.Split([',','，',';',' '],StringSplitOptions.RemoveEmptyEntries).Any(x=>string.Equals(Path.GetFileNameWithoutExtension(x),name,StringComparison.OrdinalIgnoreCase)));
        }
        if(taskCapsule||dockMotion!=null||own||meetingHidden||_dragging||_coasting||_settings.DiscMoving||_tucked||_discMode||!IsVisible)return;
        if(_settings.StudioSpaces){
            try{
                desktops??=(IDesktops)Activator.CreateInstance(Type.GetTypeFromCLSID(new Guid("AA509086-5CA9-4C25-8F95-589D3C07B48A"))!)!;
                if(desktops.GetWindowDesktopId(h,out var id)==0&&id!=Guid.Empty)RememberDesk(id.ToString());
            }catch(COMException){}
        }
        if(!_settings.StudioAvoid||!NativeMethods.GetWindowRect(h,out var r))return;
        var dpi=VisualTreeHelper.GetDpi(this);
        var zone=new Rect((r.Right-152*dpi.DpiScaleX)/dpi.DpiScaleX,r.Top/dpi.DpiScaleY,152,42);
        Point pos=homeAt??new Point(Left,Top);
        var body=new Rect(pos.X+26*Zoom,pos.Y+GlassHost.Margin.Top*Zoom,GlassWidth*Zoom,GlassHeight*Zoom);
        if(body.IntersectsWith(zone)){
            homeAt=pos;
            double y=zone.Bottom+6-GlassHost.Margin.Top*Zoom;
            if(Math.Abs(Top-y)>1)MoveOver(y);
        }else ReturnFromButtons();
    }
    void MoveOver(double y){
        var old=Top;Top=y;
        if(!_settings.PowerLimited&&_motionEnabled&&double.IsFinite(old))BeginAnimation(TopProperty,new DoubleAnimation(old,y,TimeSpan.FromMilliseconds(290)){EasingFunction=new CubicEase{EasingMode=EasingMode.EaseOut},FillBehavior=FillBehavior.Stop});
    }
    void ReturnFromButtons(){if(homeAt is Point p){homeAt=null;MoveOver(p.Y);}}
    void RememberDesk(string key){
        if(key!=deskKey){
            deskKey=key;homeAt=null;
            if(LogBook.Desks.TryGetValue(key,out var d)){
                _settings.WidgetScale=d.Scale;_settings.WidgetWidth=d.Width;_settings.Layout=d.Layout;_settings.DesktopX=d.LyricsX;_settings.DesktopY=d.LyricsY;
                OnSettingsEdited(_settings);_floating?.Configure();Left=d.X;Top=d.Y;_settingsWindow?.ReloadScene();
            }
        }
        if(!double.IsFinite(Left+Top))return;
        var spot=new DeskSpot(Left,homeAt?.Y??Top,_settings.DesktopX,_settings.DesktopY,_settings.WidgetScale,_settings.Layout,_settings.WidgetWidth);
        if(LogBook.Desks.GetValueOrDefault(key)!=spot){LogBook.Desks[key]=spot;LogBook.Dirty=true;}
    }

    Window? guide;
    internal static double Magnet(double value,double size,double low,double high,out double? line){
        line=null;
        double center=(low+high)/2;
        if(Math.Abs(value-low)<10){line=low;return low;}
        if(Math.Abs(value+size-high)<10){line=high-1;return high-size;}
        if(Math.Abs(value+size/2-center)<10){line=center;return center-size/2;}
        return value;
    }
    void SnapPlayer(ref double x,ref double y,DpiScale dpi){
        var work=Screen.FromHandle(_hwnd).WorkingArea;
        double dx=dpi.DpiScaleX,dy=dpi.DpiScaleY;
        double px=GlassHost.Margin.Left*Zoom,py=GlassHost.Margin.Top*Zoom;
        x=Magnet(x+px,GlassWidth*Zoom,work.Left/dx,work.Right/dx,out var vx)-px;
        y=Magnet(y+py,GlassHeight*Zoom,work.Top/dy,work.Bottom/dy,out var vy)-py;
        _liveLeftDip=x;_liveTopDip=y;
        if(_settings.PowerLimited||vx==null&&vy==null){guide?.Hide();return;}
        guide??=new Window{Topmost=true,WindowStyle=WindowStyle.None,ShowActivated=false,ShowInTaskbar=false,ResizeMode=ResizeMode.NoResize,AllowsTransparency=true,Background=Brushes.MediumTurquoise,Opacity=.75,IsHitTestVisible=false};
        guide.Left=vx??work.Left/dx;guide.Top=vx!=null?work.Top/dy:vy!.Value;
        guide.Width=vx!=null?1:work.Width/dx;guide.Height=vx!=null?work.Height/dy:1;
        if(!guide.IsVisible){guide.Show();NativeMethods.MakeClickThrough(new System.Windows.Interop.WindowInteropHelper(guide).Handle,true);}
    }
    bool taskCapsule;
    double capsuleScale=1;
    double? transitionZoom;
    System.Threading.CancellationTokenSource? dockMotion;
    void StopDockMotion(){
        if(dockMotion!=null){Root.Tag=null;dockMotion.Cancel();dockMotion=null;}
    }
    void MoveDockWindow(double x,double y,DpiScale dpi){
        int px=(int)Math.Round(x*dpi.DpiScaleX),py=(int)Math.Round(y*dpi.DpiScaleY);
        if(_hwnd==IntPtr.Zero||!NativeMethods.SetWindowPos(_hwnd,IntPtr.Zero,px,py,0,0,
            NativeMethods.SwpNoSize|NativeMethods.SwpNoZOrder|NativeMethods.SwpNoActivate|NativeMethods.SwpNoOwnerZOrder)){
            Left=x;Top=y;
        }
    }
    void GlideCapsule(bool dock,double x,double y,double scale){
        StopDockMotion();
        _tuckTimer.Stop();
        var dpi=VisualTreeHelper.GetDpi(this);
        double from=WidgetZoom.ScaleX, ox=Left, oy=Top;
        if(NativeMethods.GetWindowRect(_hwnd,out var start)){
            ox=start.Left/dpi.DpiScaleX;oy=start.Top/dpi.DpiScaleY;
        }
        bool animate=IsVisible&&_motionEnabled&&!_settings.PowerLimited&&double.IsFinite(ox+oy);
        taskCapsule=dock;
        transitionZoom=from;
        MorphLayout(animate);
        // Position and zoom share one monotonic curve. A resize here would queue
        // a second HWND move and can overwrite the position from the next frame.
        void Present(double t){
            double p=t*t*(3-2*t);
            double z=Lerp(from,scale,p);
            transitionZoom=t<1?z:null;
            WidgetZoom.ScaleX=WidgetZoom.ScaleY=z;
            MoveDockWindow(Lerp(ox,x,p),Lerp(oy,y,p),dpi);
            UpdateAcrylicHost();
            if(t>=1){
                dockMotion=null;_backgroundInk.Invalidate();
                if(!dock){SaveScreen();ScheduleSave();ArmTuck();}
                else if(Topmost)NativeMethods.KeepLyricsAboveForeground(_hwnd,checkTaskbars:true);
            }
        }
        if(!animate){Present(1);return;}
        var token=dockMotion=new System.Threading.CancellationTokenSource();
        int duration=(dock?400:340)*100/_settings.MotionSpeed;
        Root.Tag=token;
        _=FrameClock.RunAsync(Root,token,duration,Math.Min(120,_settings.MotionRate),ms=>{
            if(dockMotion==token)Present(Math.Clamp(ms/(double)duration,0,1));
        });
    }
    void RestoreCapsule(){
        if(!taskCapsule&&(transitionZoom==null||dockMotion!=null))return;
        double z=_settings.WidgetScale/100d;
        var work=Screen.FromHandle(_hwnd).WorkingArea;
        var dpi=VisualTreeHelper.GetDpi(this);
        double x=Left+Root.Width*(Zoom-z)/2, y=Top+Root.Height*(Zoom-z)/2;
        var left=work.Left/dpi.DpiScaleX-GlassPadding*z;
        var top=work.Top/dpi.DpiScaleY-GlassPadding*z;
        x=Math.Clamp(x,left,Math.Max(left,work.Right/dpi.DpiScaleX-(Root.Width-GlassPadding)*z));
        y=Math.Clamp(y,top,Math.Max(top,work.Bottom/dpi.DpiScaleY-(Root.Height-GlassPadding)*z));
        GlideCapsule(false,x,y,z);
    }
    void FinishMagnet(){
        guide?.Hide();homeAt=null;
        if(!_settings.StudioMorph||_discMode){RestoreCapsule();return;}
        var scr=Screen.FromHandle(_hwnd);
        var dpi=VisualTreeHelper.GetDpi(this);
        double bottom=scr.WorkingArea.Bottom/dpi.DpiScaleY;
        double edge=_liveTopDip+(GlassHost.Margin.Top+GlassHost.Height)*Zoom;
        if(edge<bottom-(taskCapsule?6:18)&&_lastDragCursorPx.Y<scr.WorkingArea.Bottom-2*dpi.DpiScaleY){RestoreCapsule();return;}
        var bar=TaskbarLayout.Probe();
        double z=Math.Min(_settings.WidgetScale/100d,Math.Min(.72,(bar.Bottom-bar.Top-4)/(68*dpi.DpiScaleY)));
        var taken=TaskbarPlacementSolver.Compute(bar,_settings.DockLyricsWidth);
        var gap=GlassWidth*z*dpi.DpiScaleX;
        if(!scr.Primary||!Topmost||!bar.Usable||z<(WindowsEdition.Is10?.38:.52)){RestoreCapsule();return;}
        // Use the nearest free span, subtracting the lyrics instead of rejecting
        // an entire side if the middle happens to be occupied.
        double desired=(_liveLeftDip+Root.Width*Zoom*.5)*dpi.DpiScaleX;
        double targetX=0,best=double.PositiveInfinity;
        void Consider(double left,double right){
            if(right-left<gap)return;
            var candidate=Math.Clamp(desired,left+gap/2,right-gap/2);
            var distance=Math.Abs(candidate-desired);
            if(distance>=best)return;
            best=distance;
            targetX=(candidate-gap/2)/dpi.DpiScaleX-GlassPadding*z;
        }
        foreach(var (start,end) in new[]{(bar.ClusterRight+10,bar.TrayLeft-10),(bar.Left+20,bar.ClusterLeft-10)}){
            if(_dockLyrics?.IsVisible==true&&taken.Visible){
                Consider(start,Math.Min(end,taken.X-10));
                Consider(Math.Max(start,taken.X+taken.Width+10),end);
            }else Consider(start,end);
        }
        if(!double.IsFinite(best)){RestoreCapsule();return;}
        capsuleScale=z;
        GlideCapsule(true,targetX,(bar.Top+bar.Bottom)/2d/dpi.DpiScaleY-78*z,z);
    }
    // Independently composite the pointer mask outside each lyric reveal layer.
    sealed class DodgeLayer {
        readonly TranslateTransform offset=new();
        readonly RadialGradientBrush mask;
        FrameworkElement? owner;
        double strength;
        internal bool Active=>owner!=null;
        internal DodgeLayer(){
            mask=new RadialGradientBrush(Colors.White,Colors.White){
                MappingMode=BrushMappingMode.Absolute,Center=new Point(),GradientOrigin=new Point(),
                RadiusX=108,RadiusY=67,Transform=offset
            };
        }
        internal void Reset(){
            if(owner!=null && owner.OpacityMask==mask)owner.OpacityMask=null;
            owner=null;strength=0;
        }
        internal bool Move(Window? win,Point cursor,double dt,bool animate){
            if(win is not {IsVisible:true,Content:FrameworkElement el} || !el.IsVisible ||
                el.ActualWidth<1 || el.ActualHeight<1 || PresentationSource.FromVisual(el)==null){
                Reset();return false;
            }
            if(owner!=el)Reset();
            var p=el.PointFromScreen(cursor);
            double outside=Math.Max(Math.Max(-p.X,p.X-el.ActualWidth)/35,
                                    Math.Max(-p.Y,p.Y-el.ActualHeight)/16);
            double target=1-SmoothStep(0,1,outside);
            if(target<=0 && owner==null)return false;
            if(owner==null){
                offset.X=p.X;offset.Y=p.Y;
                mask.GradientStops[0].Color=Colors.White;
                owner=el;el.OpacityMask=mask;
            }
            bool moving=false;
            if(target>0){
                double dx=p.X-offset.X,dy=p.Y-offset.Y;
                // Keep up with fast sweeps; never trail more than a small fraction of the mask.
                double residual=animate?Math.Min(Math.Exp(-dt/15),12/Math.Max(12,Math.Sqrt(dx*dx+dy*dy))):0;
                moving=(dx*dx+dy*dy)*residual*residual>.04;
                offset.X=moving?p.X-dx*residual:p.X;
                offset.Y=moving?p.Y-dy*residual:p.Y;
            }
            if(strength!=target){
                strength=animate?target+(strength-target)*Math.Exp(-dt/(target>strength?35:60)):target;
                if(Math.Abs(strength-target)<.003)strength=target;
                mask.GradientStops[0].Color=Color.FromArgb((byte)Math.Round(255-227*strength),255,255,255);
            }
            if(strength==0&&target==0)Reset();
            return moving||strength!=target;
        }
    }
    readonly DodgeLayer desktopDodge=new(),dockDodge=new();
    readonly DispatcherTimer dodgeWake=new(DispatcherPriority.Input);
    bool dodgeFrames;
    double dodgeStamp;
    void ClearDodge(){
        dodgeWake.Stop();
        if(dodgeFrames)FrameClock.Remove(StepDodge);
        dodgeFrames=false;dodgeStamp=0;
        desktopDodge.Reset();dockDodge.Reset();
    }
    void StepDodge(double now){
        if(_exiting||!hubReady||!_settings.StudioDodge){ClearDodge();return;}
        bool visible=!meetingHidden&&(_floating?.IsVisible==true||_dockLyrics?.IsVisible==true);
        bool moving=false;
        if(visible&&NativeMethods.GetCursorPos(out var cursor)){
            if(now==0)now=Stopwatch.GetTimestamp()*1000d/Stopwatch.Frequency;
            double dt=dodgeStamp==0?8:Math.Clamp(now-dodgeStamp,0,40);
            if(dodgeFrames&&dt<(_settings.PowerLimited?30:3))return;
            dodgeStamp=now;
            var point=new Point(cursor.X,cursor.Y);
            moving=desktopDodge.Move(_floating,point,dt,_motionEnabled);
            moving|=dockDodge.Move(_dockLyrics,point,dt,_motionEnabled);
        }else{desktopDodge.Reset();dockDodge.Reset();}
        if(moving){
            dodgeWake.Stop();
            if(!dodgeFrames){dodgeFrames=true;FrameClock.Add(StepDodge);}
        }else{
            if(dodgeFrames){FrameClock.Remove(StepDodge);dodgeFrames=false;}
            int delay=!visible?300:desktopDodge.Active||dockDodge.Active?16:_settings.PowerLimited?80:32;
            if(dodgeWake.Interval.TotalMilliseconds!=delay)dodgeWake.Interval=TimeSpan.FromMilliseconds(delay);
            dodgeWake.Start();
        }
    }
}
