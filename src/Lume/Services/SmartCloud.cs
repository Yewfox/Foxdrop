using System.Diagnostics;
using System.Net.NetworkInformation;
using Windows.Media.Control;
using Status=Windows.Media.Control.GlobalSystemMediaTransportControlsSessionPlaybackStatus;

namespace Lume.Services;

// This opt-in is intentionally separate from WidgetSettings, imports and shared presets.
internal static class SmartCloud
{
    static string Consent=>Path.Combine(AppPaths.StateDirectory,"cloud-consent-v1.txt");
    static string Stamp=>Path.Combine(AppPaths.StateDirectory,"cloud-restart.utc");
    internal static string Read()
    {
        try{return File.Exists(Consent)?File.ReadAllText(Consent):"";}
        catch{return "";}
    }
    internal static void Save(string path)
    {
        if(path==""){File.Delete(Consent);return;}
        if(!Path.IsPathFullyQualified(path)||path.StartsWith(@"\\")||!MediaService.IsCloudMusic(path)||!File.Exists(path))
            throw new IOException(Ui.T("请选择本机的 cloudmusic.exe。"));
        File.WriteAllText(Consent,path);
    }
    internal static bool Reserve(DateTime now)
    {
        try
        {
            using var f=new FileStream(Stamp,FileMode.OpenOrCreate,FileAccess.ReadWrite,FileShare.None);
            if(f.Length>=8 && now.Ticks-new BinaryReader(f).ReadInt64()<TimeSpan.TicksPerSecond*90)return false;
            f.Position=0;new BinaryWriter(f).Write(now.Ticks);f.Flush(true);return true;
        }
        catch{return false;}
    }
    internal static async Task<bool> ConfirmIdle(Func<bool> check,CancellationToken stop)
    {
        await Task.Delay(3200,stop);
        if(!await Task.Run(check,stop))return false;
        await Task.Delay(950,stop);
        return await Task.Run(check,stop);
    }
    internal static bool MayRestart(Status state,bool validClock,bool connected,bool portBusy,double age)
        =>(state is Status.Paused or Status.Stopped) && !validClock && !connected && !portBusy && age is >=3 and <=30;
}

public sealed partial class MediaService
{
    internal string SmartPath {get;private set;}=SmartCloud.Read();
    internal string SmartNote {get;private set;}="";
    internal event Action? SmartChanged;
    private long smartSeen,smartPlaying,smartAttempt;
    private bool smartChecking,repairPending;
    private long nextRepair;
    private uint repairPid;
    internal string RepairNote {get;private set;}="";
    private async void InspectLinks(uint pid)
    {
        long tick=Environment.TickCount64;
        if(repairPending || (pid==repairPid && tick<nextRepair))return;
        repairPid=pid;nextRepair=tick+180000;
        var token=smartStop.Token;
        var path=SmartPath;
        repairPending=true;
        try
        {
            var plan=await Task.Run(()=>File.Exists(path)?SettingsWindow.ScanLinks(path):null,token);
            if(token.IsCancellationRequested || _stopped || SmartPath!=path || !AllowCloud)return;
            if(plan==null){RepairNote=Ui.T("授权的程序已移动，请重新选择网易云。");SmartChanged?.Invoke();return;}
            if(plan.Edits.Count==0)return;
            int count=SettingsWindow.RepairLinks(plan,path);
            if(count>0)
            {
                RepairNote=(Ui.IsEnglish?$"Repaired {count} shortcuts for next launch.":$"已自动修复 {count} 个启动入口，下次启动生效。");
                SmartChanged?.Invoke();
            }
        }
        catch(OperationCanceledException){}
        catch(Exception ex)
        {
            if(token.IsCancellationRequested)return;
            RepairNote=Ui.T("启动入口检查未完成，请检查快捷方式权限。");
            AppLog.Info("Smart links "+ex.GetType().Name);
            SmartChanged?.Invoke();
        }
        finally{repairPending=false;}
    }
    private CancellationTokenSource smartStop=new();
    private void Note(string text)
    {
        if(SmartNote==text)return;
        SmartNote=text;SmartChanged?.Invoke();
    }
    internal void SetSmart(string path)
    {
        SmartCloud.Save(path);
        smartStop.Cancel();
        smartStop=new();
        SmartPath=path;nextRepair=0;RepairNote="";
        smartSeen=0;
        SmartNote=path==""?"":Ui.T("已授权，将在网易云下次启动时自动检查。");
        SmartChanged?.Invoke();
        if(path!="" && AllowCloud && _initialized)ProbeCloud();
    }
    private void HeardPlaying()
    {
        if(SmartPath!="")Interlocked.Exchange(ref smartPlaying,DateTime.UtcNow.Ticks);
    }
    private bool SilentStart(Process process,long stamp,CancellationToken stop)
    {
        if(stop.IsCancellationRequested || process.HasExited || process.StartTime.ToUniversalTime().Ticks!=stamp ||
            Interlocked.Read(ref smartPlaying)>=stamp || _manager==null)return false;
        var sessions=_manager.GetSessions().Where(s=>IsCloudMusic(s.SourceAppUserModelId)).ToArray();
        if(sessions.Length!=1)return false;
        var state=ReadStatus(sessions[0]);
        if(state==Status.Playing)HeardPlaying();
        var t=sessions[0].GetTimelineProperties();
        bool valid=CloudFallbackClock.ValidPosition(t.Position,t.StartTime,t.LastUpdatedTime,DateTimeOffset.UtcNow);
        if(!SmartCloud.MayRestart(state,valid,NetEaseCdpBridge.Shared.Ready,false,
            TimeSpan.FromTicks(DateTime.UtcNow.Ticks-stamp).TotalSeconds))return false;
        return !IPGlobalProperties.GetIPGlobalProperties().GetActiveTcpListeners().Any(ep=>ep.Port==9223)
            && !stop.IsCancellationRequested && Interlocked.Read(ref smartPlaying)<stamp &&
            ReadStatus(sessions[0])==state && !NetEaseCdpBridge.Shared.Ready;
    }

    // Triggered by SMTC changes and the existing diagnostics pass. No permanent watcher or new timer.
    private async void CheckSmart(uint pid,string? path,bool playing,bool available,bool clock)
    {
        if(playing && SmartPath!="")HeardPlaying();
        if(_stopped || !AllowCloud || !NetEaseFallbackEnabled || SmartPath=="" || smartChecking ||
            Environment.GetEnvironmentVariable("LUME_USE_EXISTING_CDP")=="0")return;
        InspectLinks(pid);
        if(pid==0){smartSeen=0;Note(Ui.T("等待网易云启动。"));return;}
        if(!string.Equals(SmartPath,path,StringComparison.OrdinalIgnoreCase))
        {Note(Ui.T("运行路径与授权不符。请关闭后重新授权。"));return;}
        if(NetEaseCdpBridge.Shared.Ready){Note(Ui.T("精确同步通道已连接。"));return;}
        if(playing){Note(Ui.T("正在播放，保留本次播放，下次启动再检查。"));return;}
        if(clock){Note(Ui.T("系统已提供进度，无需重启。"));return;}
        if(!available){Note(Ui.T("等待系统确认播放状态，不自动重启。"));return;}
        if(smartSeen==pid)return;
        smartChecking=true;
        var token=smartStop.Token;
        try
        {
            string exe=SmartPath;
            using var proc=CloudRestart.Find(exe);
            if(proc==null || proc.Id!=pid)return;
            smartSeen=pid;
            long stamp=proc.StartTime.ToUniversalTime().Ticks;
            if(stamp==smartAttempt || Interlocked.Read(ref smartPlaying)>=stamp ||
                (DateTime.UtcNow.Ticks-stamp)>TimeSpan.TicksPerSecond*30)
            {Note(Ui.T("保留现有会话，下次启动再检查。"));return;}
            Note(Ui.T("正在确认网易云是否空闲…"));
            if(!await SmartCloud.ConfirmIdle(()=>SilentStart(proc,stamp,token),token))
            {if(!token.IsCancellationRequested)Note(Ui.T("未满足安全重启条件，保留本次会话。"));return;}
            if(_stopped || !AllowCloud || token.IsCancellationRequested)return;
            smartAttempt=stamp;
            var result=await CloudRestart.Run(exe,text=>{if(!token.IsCancellationRequested)Note(text);},
                target=>target.Id==pid && SilentStart(target,stamp,token) && SmartCloud.Reserve(DateTime.UtcNow) &&
                    !token.IsCancellationRequested && Interlocked.Read(ref smartPlaying)<stamp);
            if(!token.IsCancellationRequested)Note(result.Message);
        }
        catch(OperationCanceledException){}
        catch(Exception ex){AppLog.Info("Smart sync "+ex.GetType().Name);if(!token.IsCancellationRequested)Note(Ui.T("无法安全确认网易云状态，已跳过。"));}
        finally{smartChecking=false;}
    }
}
