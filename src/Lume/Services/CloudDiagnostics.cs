using System.Diagnostics;
using System.IO;
using Windows.Media.Control;
using Status=Windows.Media.Control.GlobalSystemMediaTransportControlsSessionPlaybackStatus;

namespace Lume.Services;

internal enum CloudIssue { None, Upgrade, CheckSwitch, EmptyClock }
internal record CloudReport(string Caption,CloudIssue Issue=CloudIssue.None,string Path="")
{
    internal static CloudReport Evaluate(string version,bool? component,bool manager,bool session,
        bool song,bool playing,bool timeline,bool precise,string path)
    {
        var name=Ui.T("网易云音乐 ")+version+"  ·  ";
        var note=precise?Ui.T("\n本机精确同步正在提供进度。"):"";
        if(session)
        {
            if(timeline)return new(name+Ui.T("SMTC 已连接，收到播放位置。")+note,Path:path);
            if(!playing)return new(name+Ui.T("SMTC 已连接，等待播放时检测进度。")+note,Path:path);
            return new(name+Ui.T("SMTC 已连接，未提供有效进度。")+(precise?note:
                Ui.T("\n进度只能估算，可能跟不上拖动。可配置日常启动以启用精确同步。")),precise?CloudIssue.None:CloudIssue.EmptyClock,path);
        }
        if(component==false)return new(name+Ui.T("未检测到原生 SMTC 组件，请更新网易云音乐后重试。")+note,CloudIssue.Upgrade,path);
        if(!manager)return new(name+Ui.T("Windows 媒体服务不可用，暂时无法判断开关状态。")+note,Path:path);
        var support=component==true?Ui.T("支持 SMTC"):Ui.T("版本支持情况未知");
        return new(name+support+(song?Ui.T("，未收到媒体会话。请检查网易云设置中的「开启 SMTC」，找不到时请更新网易云。"):Ui.T("，待播放歌曲后确认连接。"))+note,
            song?CloudIssue.CheckSwitch:CloudIssue.None,path);
    }
}

public sealed partial class MediaService
{
    internal CloudReport CloudHealth {get;private set;}=new(Ui.T("正在检测网易云音乐…"));
    internal event Action<CloudReport>? CloudChanged;
    internal event Action<CloudReport>? CloudWarning;
    private int probeTicks;
    private bool probing;
    private uint cloudPid;
    private (string Version,bool? Supported,string Path) build;
    private long warningSince;
    private long zeroSince;
    private CloudIssue pending;
    private readonly HashSet<CloudIssue> sent=new();

    // Inspect the installed player's own SMTC component once per launch. Never load its DLL.
    internal static (string Version,bool? Supported,string Path) InspectCloud(uint pid)
    {
        try
        {
            using var p=Process.GetProcessById((int)pid);
            var exe=p.MainModule!.FileName;
            if(!IsCloudMusic(Path.GetFileName(exe)))return (Ui.T("未知"),null,"");
            var info=FileVersionInfo.GetVersionInfo(exe);
            var ver=Version.TryParse(info.FileVersion,out var parsed)?parsed:new Version(info.FileMajorPart,info.FileMinorPart,info.FileBuildPart,info.FilePrivatePart);
            string dir=Path.GetDirectoryName(exe)!;
            string dll=Path.Combine(dir,"winrt_utils.dll");
            if(File.Exists(dll) && new FileInfo(dll).Length<4_000_000 &&
                File.ReadAllBytes(dll).AsSpan().IndexOf("WinRTUtilsSMTCCreate"u8)>=0)
                return (ver.ToString(),true,exe);
            // 3.1.46 is a known working build, not a claimed minimum. New layouts are unknown.
            if(ver.Major is 2 or 3 && ver<new Version(3,1,46,205697) && File.Exists(Path.Combine(dir,"cloudmusic.dll")))
                return (ver.ToString(),false,exe);
            return (ver.ToString(),null,exe);
        }
        catch{return (Ui.T("未知"),null,"");}
    }

    internal async void ProbeCloud()
    {
        if(probing || _stopped)return;
        probing=true;
        try
        {
            var manager=_manager;
            var previous=cloudPid;
            var prior=build;
            var sample=await Task.Run(()=>
            {
                uint pid=0;
                bool song=false;
                var text=new System.Text.StringBuilder(512);
                for(IntPtr h=IntPtr.Zero;(h=Interop.NativeMethods.FindWindowExW(IntPtr.Zero,h,"OrpheusBrowserHost",null))!=IntPtr.Zero;)
                {
                    Interop.NativeMethods.GetWindowThreadProcessId(h,out pid);
                    if(GetWindowTextW(h,text,text.Capacity)>0 && text.ToString().Contains(" - ")){song=true;break;}
                }
                if(pid==0 && (previous!=0 || manager==null || probeTicks%20<=1))
                {
                    foreach(var proc in Process.GetProcessesByName("cloudmusic"))
                        using(proc){if(pid==0 || proc.Id==previous)pid=(uint)proc.Id;}
                }
                var current=pid==previous?prior:pid==0?default:InspectCloud(pid);
                bool connected=false,playing=false,valid=false,atStart=false,available=manager!=null;
                try
                {
                    if(manager!=null)
                    foreach(var item in manager.GetSessions())
                    {
                        if(!IsCloudMusic(item.SourceAppUserModelId) || ReadStatus(item)==Status.Closed)continue;
                        connected=true;
                        playing=ReadStatus(item)==Status.Playing;
                        var t=item.GetTimelineProperties();
                        atStart=t.Position==t.StartTime;
                        valid=CloudFallbackClock.ValidPosition(t.Position,t.StartTime,t.LastUpdatedTime,DateTimeOffset.UtcNow);
                        if(playing)break;
                    }
                }
                catch{available=false;}
                return (pid,current,available,connected,song,playing,valid,atStart);
            });
            if(_stopped)return;
            if(sample.pid!=cloudPid){sent.Clear();pending=CloudIssue.None;}
            if(!sample.playing || !sample.atStart || sample.pid!=cloudPid)zeroSince=0;
            if(sample.playing && sample.atStart)
            {
                if(zeroSince==0)zeroSince=Environment.TickCount64;
                if(Environment.TickCount64-zeroSince>=4000)sample.valid=false;
            }
            cloudPid=sample.pid;build=sample.current;
            var precise=IsCloudMusic(CurrentTrack?.SourceApp) && LocalCloudTimeline(_session!=null)!=null && NetEaseCdpBridge.Shared.Ready && NetEaseCdpBridge.Shared.HasRecentPosition && NetEaseCdpBridge.Shared.Position.Seconds>=0;
            var report=!AllowCloud?new CloudReport(Ui.T("当前音源已排除网易云音乐。")):
                cloudPid==0 && !sample.connected?new CloudReport(Ui.T("网易云音乐未运行。启动后会自动检测。")):
                CloudReport.Evaluate(build.Version??Ui.T("未知"),build.Supported,sample.available,sample.connected,sample.song,
                    sample.playing,sample.valid,precise,build.Path??"");
            if(cloudPid!=0 && AllowCloud && !precise)
            {
                var bridge=NetEaseCdpBridge.Shared;
                string reason=!bridge.EndpointAvailable?Ui.T("未检测到本机同步端口，请修复启动入口并从 Foxdrop 重启。"):
                    !bridge.Ready?Ui.T("端口已开启，正在等待网易云播放器页面。"):
                    !bridge.HasRecentPosition?Ui.T("已连接，尚未收到当前歌曲的位置。"):Ui.T("已收到位置，等待匹配当前曲目。");
                report=report with {Caption=report.Caption+"\n"+reason};
            }
            CheckSmart(cloudPid,build.Path,sample.playing,sample.available && sample.connected,sample.valid);
            if(report!=CloudHealth){CloudHealth=report;CloudChanged?.Invoke(report);}
            if(pending!=report.Issue){pending=report.Issue;warningSince=Environment.TickCount64;}
            if(pending!=CloudIssue.None && Environment.TickCount64-warningSince>=8000 && sent.Add(pending))
            {
                if(SmartPath=="" || pending==CloudIssue.Upgrade ||
                    !string.Equals(SmartPath,report.Path,StringComparison.OrdinalIgnoreCase))CloudWarning?.Invoke(report);
            }
        }
        catch(Exception ex){AppLog.Info("Cloud check "+ex.GetType().Name);}
        finally{probing=false;}
    }
}
