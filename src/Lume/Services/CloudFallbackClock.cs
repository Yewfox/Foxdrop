using System.Runtime.InteropServices;
using System.Text.Json;

namespace Lume.Services;

// Used only when the system supplies playback state without a timeline.
internal sealed class CloudFallbackClock
{
    private string _key="";
    private double _seconds,_duration;
    private DateTimeOffset _stamp;
    private bool _playing;
    private bool _estimated;

    internal void Freeze()
    {
        if(_playing)_seconds+=Math.Max(0,(DateTimeOffset.UtcNow-_stamp).TotalSeconds);
        _playing=false;
    }

    internal void Select(string key,string title,string artist)
    {
        if(_key==key)return;
        _key=key;
        _seconds=_duration=0;
        _playing=_estimated=false;
        _stamp=DateTimeOffset.UtcNow;
        _=LoadDuration(key,title,artist);
    }

    private async Task LoadDuration(string key,string title,string artist)
    {
        var duration=await Task.Run(()=>Lookup(title,artist));
        if(key==_key && duration>0 && _duration==0)_duration=duration;
    }

    internal static bool ValidPosition(TimeSpan pos,TimeSpan start,DateTimeOffset stamp,DateTimeOffset now)=>
        pos>=start && pos-start<TimeSpan.FromDays(1) && stamp<=now.AddSeconds(3) &&
        stamp>=now.AddHours(-24) && (pos>start || stamp>=now.AddSeconds(-2));

    internal TimelineInfo? SystemPosition(TimelineInfo? system,DateTimeOffset now)
    {
        if(system is not {} t)return null;
        double length=t.DurationSeconds;
        if(length<=0)length=(t.MaxSeekTime-t.StartTime).TotalSeconds;
        if(length is >0 and <86400)_duration=length;
        if(!ValidPosition(t.Position,t.StartTime,t.LastUpdatedTime,now) ||
            (_duration>0 && (t.Position-t.StartTime).TotalSeconds>_duration+1))return null;
        return t with {EndTime=t.StartTime+TimeSpan.FromSeconds(_duration)};
    }

    internal TimelineInfo? Read(string key,bool playing,TimelineInfo? actual)
    {
        if(_key!=key)return actual;
        var now=DateTimeOffset.UtcNow;
        if(actual is {} t)
        {
            if(_estimated)AppLog.Info("NetEase timeline restored from player");
            _estimated=false;
            _seconds=(t.Position-t.StartTime).TotalSeconds;
            _duration=t.DurationSeconds;
            _stamp=t.LastUpdatedTime;
            _playing=playing;
            return t;
        }
        if(!_estimated)AppLog.Info("NetEase timeline unavailable, using estimated SMTC playback clock");
        _estimated=true;
        if(playing!=_playing)
        {
            Freeze();
            _stamp=now;
            _playing=playing;
        }
        return new TimelineInfo(TimeSpan.Zero,TimeSpan.FromSeconds(_duration),
            TimeSpan.FromSeconds(_seconds),_stamp,TimeSpan.Zero,TimeSpan.Zero);
    }

    [DllImport("winsqlite3.dll",CallingConvention=CallingConvention.Cdecl)]
    private static extern int sqlite3_open_v2([MarshalAs(UnmanagedType.LPUTF8Str)]string path,out IntPtr db,int flags,IntPtr vfs);
    [DllImport("winsqlite3.dll",CallingConvention=CallingConvention.Cdecl)]
    private static extern int sqlite3_prepare_v2(IntPtr db,[MarshalAs(UnmanagedType.LPUTF8Str)]string sql,int bytes,out IntPtr stmt,IntPtr tail);
    [DllImport("winsqlite3.dll",CallingConvention=CallingConvention.Cdecl)]
    private static extern int sqlite3_step(IntPtr stmt);
    [DllImport("winsqlite3.dll",CallingConvention=CallingConvention.Cdecl)]
    private static extern IntPtr sqlite3_column_text(IntPtr stmt,int column);
    [DllImport("winsqlite3.dll",CallingConvention=CallingConvention.Cdecl)]
    private static extern int sqlite3_finalize(IntPtr stmt);
    [DllImport("winsqlite3.dll",CallingConvention=CallingConvention.Cdecl)]
    private static extern int sqlite3_close(IntPtr db);

    private static double Lookup(string title,string artist)
    {
        IntPtr db=IntPtr.Zero,stmt=IntPtr.Zero;
        try
        {
            var path=Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
                "NetEase","CloudMusic","Library","webdb.dat");
            if(!File.Exists(path) || sqlite3_open_v2(path,out db,1,IntPtr.Zero)!=0)return 0;
            if(sqlite3_prepare_v2(db,"SELECT jsonStr FROM historyTracks ORDER BY playtime DESC LIMIT 8",
                -1,out stmt,IntPtr.Zero)!=0)return 0;
            while(sqlite3_step(stmt)==100)
            {
                var raw=Marshal.PtrToStringUTF8(sqlite3_column_text(stmt,0));
                if(string.IsNullOrEmpty(raw))continue;
                using var doc=JsonDocument.Parse(raw);
                var row=doc.RootElement;
                if(!row.TryGetProperty("name",out var name) || name.GetString()!=title ||
                    !row.TryGetProperty("artists",out var artists) ||
                    !artists.EnumerateArray().Any(a=>a.TryGetProperty("name",out var n) &&
                        n.GetString() is {Length:>0} v && artist.Contains(v,StringComparison.OrdinalIgnoreCase)))continue;
                if(row.TryGetProperty("duration",out var d) && d.TryGetDouble(out double ms) && ms is >0 and <86400000)
                    return ms/1000;
            }
        }
        catch(Exception ex){AppLog.Info($"Cloud duration unavailable: {ex.GetType().Name}");}
        finally
        {
            if(stmt!=IntPtr.Zero)sqlite3_finalize(stmt);
            if(db!=IntPtr.Zero)sqlite3_close(db);
        }
        return 0;
    }
}
