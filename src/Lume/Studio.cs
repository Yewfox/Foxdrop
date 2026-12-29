using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Threading;
using Lume.Interop;
using Lume.Services;

namespace Lume;

public partial class MainWindow
{
    [DllImport("LumeAcrylic.dll",CallingConvention=CallingConvention.Cdecl)]
    private static extern int LumeMonitorRate(IntPtr hwnd);
    [DllImport("LumeAcrylic.dll",CallingConvention=CallingConvention.Cdecl)]
    private static extern int LumeGpuSample(int dwm,out double total,out double app,out double compositor);
    private readonly DispatcherTimer _watch=new(DispatcherPriority.Background){Interval=TimeSpan.FromSeconds(2)};
    private readonly DispatcherTimer _recover=new(){Interval=TimeSpan.FromMilliseconds(650)};
    private readonly DispatcherTimer _passTimer=new(){Interval=TimeSpan.FromSeconds(8)};
    private bool _passBound,_passing,_sampling,_queryOpen,_coasting;
    private double _glideTime;
    private long _glideStamp;
    private Vector _velocity,_travel;
    private Point _glideOrigin;
    internal double SystemGpu=-1,AppGpu=-1,DesktopGpu=-1;
    internal bool ShowMetrics;
    internal string PassInfo=>!_settings.PassKey?Ui.T("开启后按快捷键穿透 8 秒，再按一次立即恢复。"):!_passBound?Ui.T("快捷键已被占用，未启用。"):_passing?Ui.T("穿透中 · 再按一次恢复"):Ui.T("已就绪 · 8 秒后自动恢复");
    private void StartStudio()
    {
        _passTimer.Tick+=(_,_)=>EndPass();
        RenderCapability.TierChanged+=OnTierChanged;
        _recover.Tick+=(_,_)=>RecoverGraphics();
        _watch.Tick+=(_,_)=>SampleBudget();
        ConfigureStudio();
    }
    private void OnTierChanged(object? sender,EventArgs args)=>RequestRecovery();
    private void StopStudio()
    {
        RenderCapability.TierChanged-=OnTierChanged;
        _watch.Stop();_recover.Stop();EndPass();CancelGlide();
        if(_passBound)UnregisterHotKey(_hwnd,KeyBase+4);
        _passBound=false;
        if(_queryOpen)CloseGpu();
    }
    private void ConfigureStudio()
    {
        if(_hwnd==IntPtr.Zero)return;
        if(_settings.PassKey&&!_passBound)_passBound=RegisterHotKey(_hwnd,KeyBase+4,0x4003,0x20);
        if(!_settings.PassKey&&_passBound){EndPass();UnregisterHotKey(_hwnd,KeyBase+4);_passBound=false;}
        if(!_settings.GlideDrag)CancelGlide();
        _watch.IsEnabled=ShowMetrics;
        if(!_watch.IsEnabled&&_queryOpen)CloseGpu();
        _settings.DisplayHz=LumeMonitorRate(_hwnd);
        ProtectTitle();
    }
    internal void ObserveGpu(bool active)
    {
        ShowMetrics=active;
        _watch.IsEnabled=active;
        if(active)SampleBudget();
        else if(!_watch.IsEnabled&&_queryOpen)CloseGpu();
    }
    private void CloseGpu()
    {
        _queryOpen=false;
        _=Task.Run(()=>LumeGpuSample(0,out _,out _,out _));
    }
    private async void SampleBudget()
    {
        if(_sampling||_exiting)return;
        if(!ShowMetrics&&(_resting||_settings.PowerLimited||_songHidden||_covered||_fold>.99||_hiddenToTray||!IsVisible)){
            if(_queryOpen)CloseGpu();
            return;
        }
        _sampling=_queryOpen=true;
        try
        {
            var result=await Task.Run(()=>{
                int id=0;using var proc=Process.GetCurrentProcess();
                foreach(var item in Process.GetProcessesByName("dwm"))using(item){
                    try{if(item.SessionId==proc.SessionId)id=item.Id;}catch{}
                }
                int status=LumeGpuSample(id,out double total,out double own,out double dwm);
                return (status,total,own,dwm);
            });
            if(_exiting||!_queryOpen)return;
            if(result.status==0){SystemGpu=AppGpu=DesktopGpu=-1;SetBusy(false);return;}
            SystemGpu=result.total;AppGpu=result.own;DesktopGpu=result.dwm;

        }
        catch(Exception ex){AppLog.Info("GPU monitor: "+ex.GetType().Name);SetBusy(false);}
        finally{_sampling=false;}
    }
    private void SetBusy(bool busy)
    {
        if(_settings.GpuBusy==busy)return;
        _settings.GpuBusy=busy;
        UpdateAcrylicHost();RefreshTitle();UpdateSpin(IsVisible&&_playback.IsPlaying);
    }
    private void RequestRecovery()
    {
        if(!_settings.RecoverGraphics||!_initialized||_exiting)return;
        _recover.Stop();_recover.Start();
    }
    private void RecoverGraphics()
    {
        _recover.Stop();
        if(_exiting||!_settings.RecoverGraphics)return;
        _settings.DisplayHz=LumeMonitorRate(_hwnd);
        var fresh=new NativeAcrylicBackdrop{DesktopLayer=!_settings.Topmost};
        if(fresh.ReadyForTest){_acrylicBackdrop?.Dispose();_acrylicBackdrop=fresh;}
        else fresh.Dispose();
        _backgroundInk.Invalidate();UpdateAcrylicTint();UpdateAcrylicHost();
        _dockLyrics?.NotifyShellChanged();_floating?.Configure();_resumeLyrics=true;
        TickLyricsClock();RefreshTitle();UpdateSpin(IsVisible&&_playback.IsPlaying);
    }
    private void FlipPass()
    {
        if(_passing){EndPass();return;}
        if(_dragging||_dragPending||NativeMethods.IsClickThrough(_hwnd))return;
        NativeMethods.PassPointer(_hwnd,true);
        _passing=true;_passTimer.Start();
    }
    private void EndPass(){
        _passTimer.Stop();if(!_passing)return;
        NativeMethods.PassPointer(_hwnd,false);_passing=false;
    }
    private void ProtectTitle()
    {
        bool protect=_settings.ShieldText&&_backgroundInk.Textured&&!_settings.PowerLimited;
        var color=_resolvedLightInk?Colors.White:Colors.Black;
        foreach(var label in new FrameworkElement[]{TitleText,ArtistText,TitleViewport}){
            if(!protect){label.Effect=null;continue;}
            if(label.Effect is System.Windows.Media.Effects.DropShadowEffect old&&old.Color==color)continue;
            label.Effect=new System.Windows.Media.Effects.DropShadowEffect{Color=color,BlurRadius=5,ShadowDepth=0,Opacity=.88};
        }
    }
    private void TrackVelocity(double x,double y){
        long now=Environment.TickCount64;
        double dt=Math.Clamp(now-_glideStamp,5,100);_glideStamp=now;
        _velocity=_velocity*.55+new Vector(x,y)*(.45/dt);
    }
    private bool StartGlide(){
        if(!_settings.GlideDrag||!_motionEnabled||_settings.PowerLimited||_velocity.Length<.12||Environment.TickCount64-_glideStamp>75)return false;
        _travel=_velocity*Math.Min(69,90/_velocity.Length);
        _glideOrigin=new Point(Left,Top);_glideTime=0;_coasting=true;
        FrameClock.Add(Coast);return true;
    }
    private void CancelGlide(){
        if(!_coasting)return;
        FrameClock.Remove(Coast);_coasting=false;_acrylicDrag=false;
    }
    private void Coast(double now){
        if(_glideTime==0)_glideTime=now;
        double t=Math.Clamp((now-_glideTime)/245,0,1);
        var p=_glideOrigin+_travel*(1-Math.Pow(1-t,3));
        _acrylicDrag=true;
        MoveDragProxy(p.X,p.Y,VisualTreeHelper.GetDpi(this));
        _acrylicDrag=false;
        ProbeTravel();
        if(t<1)return;
        CancelGlide();ProbeTravel(true);SaveScreen();OrientForMonitor();ArmTuck();UpdateAcrylicHost();ScheduleSave();
        _settings.DisplayHz=LumeMonitorRate(_hwnd);
    }
    internal static string OffsetKey(TrackInfo track,bool scoped){
        if(!scoped)return track.Identity;
        var source=track.SourceApp.ToLowerInvariant();
        string player=source.Contains("cloudmusic")||source.Contains("netease")?"netease":source.Contains("qqmusic")?"qq":source;
        return player+"|"+track.Title.Trim().ToLowerInvariant()+"|"+track.Artist.Trim().ToLowerInvariant()+"|"+track.Album.Trim().ToLowerInvariant();
    }
    private string? SongKey(){
        if(_track==null)return null;
        var key=OffsetKey(_track,_settings.PlayerOffsets);
        if(key!=_track.Identity&&!_settings.SongOffsets.ContainsKey(key)&&_settings.SongOffsets.TryGetValue(_track.Identity,out int old))
            _settings.SongOffsets[key]=old;
        return key;
    }
    private int SongOffset()=>_settings.SongSync&&_track!=null?_settings.SongOffsets.GetValueOrDefault(OffsetKey(_track,_settings.PlayerOffsets)):0;
    internal string LyricInfo(){
        if(_track==null)return Ui.T("等待播放");
        var doc=_lyricsDocument;
        if(doc==null)return Ui.T("暂无歌词");
        int i=doc.SnapshotAt(PositionForLyrics()).Index;
        string accuracy=doc.Instrumental?Ui.T("纯音乐"):doc.TimingPending?Ui.T("正在匹配逐字时间"):!doc.IsSynced?Ui.T("无时间轴"):
             i>=0&&i<doc.Lines.Count&&doc.Lines[i].Words is {Length:>0}?Ui.T("当前行有逐字时间"):Ui.T("行级时间 · 逐字估算");
        return (Ui.IsEnglish?$"{Ui.Provider(doc.Provider)} · {accuracy} · Offset {SongOffset():+0;-0;0} ms":$"{Ui.Provider(doc.Provider)}  ·  {accuracy}  ·  校准 {SongOffset():+0;-0;0} ms");
    }
}