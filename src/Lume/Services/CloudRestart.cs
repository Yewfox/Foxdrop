using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Text;

namespace Lume.Services;

internal static class CloudRestart
{
    internal const string Flags="--remote-debugging-port=9223 --remote-debugging-address=127.0.0.1";
    static int busy;
    [StructLayout(LayoutKind.Sequential)]
    struct Target { public uint Id,Low,High; }
    [DllImport("rstrtmgr.dll",CharSet=CharSet.Unicode)]
    static extern int RmStartSession(out uint session,uint flags,StringBuilder key);
    [DllImport("rstrtmgr.dll")]
    static extern int RmRegisterResources(uint session,uint files,IntPtr paths,uint count,ref Target app,uint services,IntPtr names);
    [DllImport("rstrtmgr.dll")]
    static extern int RmShutdown(uint session,uint flags,IntPtr callback);
    [DllImport("rstrtmgr.dll")]
    static extern int RmEndSession(uint session);

    internal static Process? Find(string exe)
    {
        using var self=Process.GetCurrentProcess();
        for(IntPtr h=IntPtr.Zero;(h=Interop.NativeMethods.FindWindowExW(IntPtr.Zero,h,"OrpheusBrowserHost",null))!=IntPtr.Zero;)
        {
            Interop.NativeMethods.GetWindowThreadProcessId(h,out uint pid);
            try
            {
                var p=Process.GetProcessById((int)pid);
                if(p.SessionId==self.SessionId && string.Equals(exe,p.MainModule?.FileName,StringComparison.OrdinalIgnoreCase))return p;
                p.Dispose();
            }
            catch(ArgumentException){}
        }
        return null;
    }

    // Register only this process instance, never a filename or a shared resource. No forced shutdown.
    static int RequestExit(Process p)
    {
        long start=p.StartTime.ToFileTimeUtc();
        var target=new Target{Id=(uint)p.Id,Low=(uint)start,High=(uint)(start>>32)};
        int result=RmStartSession(out uint session,0,new StringBuilder(33));
        if(result!=0)return result;
        try
        {
            result=RmRegisterResources(session,0,IntPtr.Zero,1,ref target,0,IntPtr.Zero);
            return result==0?RmShutdown(session,0,IntPtr.Zero):result;
        }
        finally{RmEndSession(session);}
    }

    internal record Result(string Message,bool Connected=false,bool Live=false);
    internal static async Task<Result> Run(string exe,Action<string> status,Func<Process,bool>? autoGate=null)
    {
        if(Interlocked.Exchange(ref busy,1)!=0)return new(Ui.T("已有启动任务，请稍候。"));
        try
        {
            if(!Path.IsPathFullyQualified(exe)||exe.StartsWith(@"\\")||!MediaService.IsCloudMusic(exe)||!File.Exists(exe))
                return new(Ui.T("未找到本机的网易云音乐，请重新选择安装路径。"));
            if(!File.Exists(Path.Combine(AppContext.BaseDirectory,"client_runtime.js")))
                return new(Ui.T("Foxdrop 缺少同步组件，请重新安装 Foxdrop。"));
            using var old=Find(exe);
            if(autoGate!=null && old==null)return new(Ui.T("启动会话已变化，已跳过。"));
            if(old!=null)
            {
                status(Ui.T("正在请求网易云正常退出…"));
                var error=await Task.Run(()=>autoGate==null || autoGate(old)?RequestExit(old):-1);
                if(error==-1)return new(Ui.T("状态已变化或近期已尝试重启，保留当前会话。"));
                if(!old.HasExited && !await Task.Run(()=>old.WaitForExit(4500)))
                    return new((Ui.IsEnglish?$"Exit NetEase from the tray first. Process was not terminated ({error}).":$"网易云仍在运行，请从托盘完全退出，再点击启动。未强制结束进程（{error}）。"));
                await Task.Delay(650);
            }
            using var other=Find(exe);
            if(other!=null)return new(Ui.T("网易云已经重新打开，请检查同步状态。"));
            status(Ui.T("正在启动网易云音乐…"));
            var bridge=NetEaseCdpBridge.Shared;
            long since=Environment.TickCount64;
            using var started=Process.Start(new ProcessStartInfo(exe,Flags){WorkingDirectory=Path.GetDirectoryName(exe)!,UseShellExecute=false});
            if(started==null)return new(Ui.T("网易云启动失败，请检查安装路径。"));
            bridge.Start();
            status(Ui.T("正在等待网易云返回当前歌曲和进度…"));
            double? first=null;
            string identity="";
            long sinceFirst=0;
            for(int i=0;i<80;i++)
            {
                await Task.Delay(400);
                if(!bridge.Ready || bridge.LastRead<=since || !bridge.HasRecentPosition ||
                    string.IsNullOrWhiteSpace(bridge.Title) || bridge.DurationSeconds<=0 ||
                    bridge.PositionSeconds<0 || bridge.PositionSeconds>bridge.DurationSeconds+1)continue;
                using var current=Find(exe);
                if(current==null || current.Id==old?.Id)continue;
                var key=bridge.TrackId+"|"+bridge.Title;
                if(first==null || identity!=key)
                {
                    first=bridge.PositionSeconds;identity=key;sinceFirst=bridge.LastRead;
                    continue;
                }
                if(bridge.LastRead<=sinceFirst+550)continue;
                if(!bridge.Playing)return new(Ui.T("已读到当前曲目和暂停位置。恢复播放后将继续检测进度。"),true);
                if(bridge.PositionSeconds>first+.25)return new(Ui.T("已读到当前歌曲，播放位置正在前进。"),true,true);
            }
            return bridge.Ready?new(Ui.T("同步通道已连接，尚未确认进度。请播放一首歌后再检测。")):
                new(Ui.T("未能连接网易云，请检查是否还有旧进程，或本机 9223 端口被其他程序占用。"));
        }
        catch(Exception ex){AppLog.Info($"Cloud restart {ex.GetType().Name} {ex.HResult:X}");return new(Ui.T("未能完成启动，请检查网易云路径和两个程序的运行权限。"));}
        finally{Interlocked.Exchange(ref busy,0);}
    }
}
