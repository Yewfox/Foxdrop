using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Controls;
using System.Windows.Input;
using System.Globalization;
using System.Text.Json;
using Lume.Services;
using Lume.Controls;
namespace Lume;
internal record CuePoint(string Song,string Title,double At,string? Line);
internal record SongMemo(double At,float Gain,int Offset,int Language,string? Lyrics);
internal sealed class MinutesLog{
    public string Song {get;set;}="";
    public string Artist {get;set;}="";
    public int Seconds {get;set;}
    public int Night {get;set;}
}
internal sealed class Notebook{
    public List<CuePoint> Points {get;set;}=new();
    public Dictionary<string,SongMemo> Songs {get;set;}=new();
    public Dictionary<string,Dictionary<string,MinutesLog>> Days {get;set;}=new();
    public Dictionary<string,Dictionary<string,MinutesLog>> Years {get;set;}=new();
    public Dictionary<string,DeskSpot> Desks {get;set;}=new();
    static string PathName=>Path.Combine(AppPaths.StateDirectory,"listening-local.json");
    internal static Notebook Load(){
        try{if(File.Exists(PathName)&&new FileInfo(PathName).Length<33554432)return JsonSerializer.Deserialize<Notebook>(File.ReadAllText(PathName))??new();}catch(Exception ex){AppLog.Info("Listening log "+ex.GetType().Name);}return new();
    }
    internal bool Dirty;
    internal void Flush(){
        if(!Dirty)return;
        try{
            string path=PathName;
            File.WriteAllText(path+".tmp",JsonSerializer.Serialize(this));File.Move(path+".tmp",path,true);Dirty=false;
        }catch(Exception ex){AppLog.Info("Listening save "+ex.GetType().Name);}
    }
    internal void Count(WidgetSettings s,TrackInfo track,DateTime date,int seconds){
        void Add(Dictionary<string,Dictionary<string,MinutesLog>> log,string bucket){
            if(!log.TryGetValue(bucket,out var group))log[bucket]=group=new();
            string id=track.Title+" · "+track.Artist;
            if(!group.TryGetValue(id,out var total))group[id]=total=new(){Song=track.Title,Artist=track.Artist};
            total.Seconds+=seconds;if(date.Hour<5||date.Hour>=23)total.Night+=seconds;
            Dirty=true;
        }
        if(s.StudioDiary)Add(Days,date.ToString("yyyy-MM-dd",CultureInfo.InvariantCulture));
        if(s.StudioYear)Add(Years,date.Year.ToString());
    }
}
public partial class MainWindow{
    Notebook? store;
    Notebook LogBook=>store??=Notebook.Load();
    double loopA=-1,loopB=-1;
    long nextLoop,bookTime,nextLogSave,nextMemo,reviewUntil;
    int reviewIndex=-1;
    string? memoSong,forgotten;
    long recoverAfter;
    bool restorePending;
    string CurrentSong=>_track?.Identity??"";
    internal void HubSave()=>ScheduleSave();
    static string DurationLabel(int seconds)=>seconds>=3600?(Ui.IsEnglish?$"{seconds/3600} h {seconds%3600/60} min":$"{seconds/3600} 小时 {seconds%3600/60} 分"):seconds>=60?$"{seconds/60}{Ui.T(" 分 ")}{seconds%60}{Ui.T(" 秒")}":$"{seconds}{Ui.T(" 秒")}";
    internal void HubAction(string action,Action<string> line,Action<string,Action> button,Action? reset=null){
        void Paged<T>(T[] items,Action<T> render,int page=0){
            reset?.Invoke();
            int pages=Math.Max(1,(items.Length+9)/10);
            page=Math.Clamp(page,0,pages-1);
            if(pages>1)line($"{Ui.T("第 ")}{page+1} / {pages}{Ui.T(" 页   ·   共 ")}{items.Length}{Ui.T(" 条")}");
            foreach(var item in items.Skip(page*10).Take(10))render(item);
            if(page>0)button(Ui.T("上一页"),()=>Paged(items,render,page-1));
            if(page+1<pages)button(Ui.T("下一页"),()=>Paged(items,render,page+1));
        }
        double pos=ProgressBar.PositionSeconds;
        string id=CurrentSong;
        var s=_settings;
        void Jump(CuePoint p){
            if(CurrentSong==p.Song&&_playback.CanSeek&&ProgressBar.DurationSeconds>0)SeekAt(p.At);
            else MessageBox.Show(Ui.T("请先播放对应的歌曲，并确认播放器支持跳转。"),"Foxdrop");
        }
        switch(action){
            case "diary":
                if(LogBook.Days.Count==0)line(Ui.T("暂无记录。播放音乐后会从今天开始统计。"));
                if(LogBook.Days.Count>0)Paged(LogBook.Days.OrderByDescending(x=>x.Key)
                    .SelectMany(day=>{var total=DurationLabel(day.Value.Values.Sum(x=>x.Seconds));return day.Value.Values.OrderByDescending(x=>x.Seconds)
                    .Select(entry=>$"{day.Key}  ·  {total}\n{entry.Song} / {entry.Artist}    {DurationLabel(entry.Seconds)}");}).ToArray(),line);
                return;
            case "year":case "lastYear":
                var year=(DateTime.Now.Year-(action=="year"?0:1)).ToString();
                if(!LogBook.Years.TryGetValue(year,out var rows)||rows.Count==0){line(year+Ui.T(" 年暂无已记录的播放。"));return;}
                var data=rows.Values;
                line((Ui.IsEnglish?$"{year} · {rows.Count} tracks · {DurationLabel(data.Sum(x=>x.Seconds))}":$"{year} 年  ·  {rows.Count} 首歌  ·  {DurationLabel(data.Sum(x=>x.Seconds))}"));
                line(Ui.T("深夜 23:00 – 05:00    ")+DurationLabel(data.Sum(x=>x.Night)));
                line(Ui.T("最常听的歌手   ")+string.Join(" / ",data.GroupBy(x=>x.Artist).OrderByDescending(x=>x.Sum(y=>y.Seconds)).Take(3).Select(x=>x.Key)));
                foreach(var entry in data.OrderByDescending(x=>x.Seconds).Take(10))line($"{entry.Song} · {entry.Artist}    {DurationLabel(entry.Seconds)}");
                return;
            case "clearDiary":case "clearYear":
                if(MessageBox.Show(Ui.T("删除这项功能的全部本机记录？"),"Foxdrop",MessageBoxButton.OKCancel)!=MessageBoxResult.OK)return;
                (action=="clearDiary"?LogBook.Days:LogBook.Years).Clear();LogBook.Dirty=true;LogBook.Flush();line(Ui.T("已清空。"));return;
            case "sdk":case "reload":ExtensionAction(action,line);return;
            case "day":case "night":
                if(!ClockTime(action=="day"?s.LightAt:s.DarkAt,out _)){line(Ui.T("请按 HH:mm 输入时间。"));return;}
                s.PresetSlots["clock/"+action]=JsonSerializer.Serialize(Skin.Read(s));clockMode=null;ScheduleSave();line(Ui.T("已保存当前外观。"));return;
            case "stars":case "marks":
                var points=LogBook.Points.Where(x=>action=="stars"?x.Line!=null:x.Line==null&&x.Song==id).Reverse().ToArray();
                if(points.Length==0)line(Ui.T("还没有记录。"));
                if(points.Length>0)Paged(points,p=>{
                    if(p.Line!=null)line(p.Line);
                    button(PlaybackTime.FormatTime(p.At)+"   "+p.Title,()=>Jump(p));
                    button(Ui.T("移除"),()=>{LogBook.Points.Remove(p);LogBook.Dirty=true;LogBook.Flush();reset?.Invoke();HubAction(action,line,button,reset);});
                });return;
            case "timer":case "cancel":case "remaining":SleepCommand(action,line);return;
            case "end":loopA=loopB=-1;RunHubTimer();line(Ui.T("已结束循环。"));return;
        }
        if(_track==null||!_playback.HasSession){line(Ui.T("请先播放一首歌。"));return;}
        switch(action){
            case "a":case "b":
                if(!_playback.CanSeek||ProgressBar.DurationSeconds<=0){line(Ui.T("当前播放器不支持跳转。"));return;}
                if(action=="a"){loopA=pos;loopB=-1;RunHubTimer();line("A   "+PlaybackTime.FormatTime(pos));}
                else if(loopA<0||pos-loopA<1)line(Ui.T("请先设置起点，间隔至少 1 秒。"));
                else {loopB=pos;RunHubTimer();line((Ui.IsEnglish?$"Looping {PlaybackTime.FormatTime(loopA)} – {PlaybackTime.FormatTime(pos)}":$"正在循环  {PlaybackTime.FormatTime(loopA)} – {PlaybackTime.FormatTime(pos)}"));SeekAt(loopA);}
                return;
            case "forget":forgotten=id;LogBook.Songs.Remove(id);LogBook.Dirty=true;LogBook.Flush();line(Ui.T("已忘记本曲，重新切入后继续记录。"));return;
            case "remember":forgotten=null;SaveMemo(true);LogBook.Flush();line(Ui.T("已保存本曲进度、可用音量和歌词偏好。"));return;
            case "restore":if(LogBook.Songs.TryGetValue(id,out var value)){RestoreMemo(value,true);line(Ui.T("已应用可用项目。"));}else line(Ui.T("还没有本曲记忆。"));return;
            case "back":case "forward":case "live":Review(action=="back"?-1:action=="forward"?1:0);line(reviewIndex>=0?_lyricsDocument!.Lines[reviewIndex].Text:Ui.T("已回到当前句。"));return;
        }
        string? text=null;
        if(action!="mark"){
            var snap=_lyricsDocument?.SnapshotAt(PositionForLyrics());
            if(snap==null||snap.Value.Index<0||string.IsNullOrEmpty(snap.Value.Current)){line(Ui.T("暂无可收藏的歌词。"));return;}
            text=snap.Value.Current;pos=_lyricsDocument!.Lines[snap.Value.Index].Time.TotalSeconds;
            if(action=="card"){ShareVerse(text);return;}
        }
        var point=new CuePoint(id,_track.Title+" · "+_track.Artist,Math.Round(pos,2),text);
        if(!LogBook.Points.Contains(point)){LogBook.Points.Add(point);LogBook.Dirty=true;LogBook.Flush();}
        line(Ui.T("已保存  ")+PlaybackTime.FormatTime(pos)+"  "+(text??point.Title));
    }
    void SeekAt(double sec){
        if(_playback.CanSeek&&ProgressBar.DurationSeconds>0)ProgressBar_SeekRequested(null,Math.Clamp(sec/ProgressBar.DurationSeconds,0,1));
    }
    void Review(int delta){
        if(!_settings.StudioReview||delta==0||_lyricsDocument is not {Lines.Count:>0} doc){reviewUntil=0;reviewIndex=-1;return;}
        long now=Environment.TickCount64;
        int i=now<reviewUntil?reviewIndex:doc.SnapshotAt(PositionForLyrics()).Index;
        reviewIndex=Math.Clamp(i+delta,0,doc.Lines.Count-1);reviewUntil=now+4000;
        TickLyricsClock();
    }
    internal void ReviewWheel(object sender,MouseWheelEventArgs e){
        if(!_settings.StudioReview)return;
        Review(e.Delta>0?-1:1);e.Handled=true;
    }
    void ShareVerse(string text){
        if(_track==null)return;
        var dialog=new Microsoft.Win32.SaveFileDialog{Filter=Ui.T("PNG 图片|*.png"),FileName=Ui.T("Foxdrop-歌词.png")};
        if(dialog.ShowDialog(_settingsWindow)!=true)return;
        var image=VerseCard(_track,text);
        using var file=File.Create(dialog.FileName);
        var png=new PngBitmapEncoder();png.Frames.Add(BitmapFrame.Create(image));png.Save(file);
    }
    internal static BitmapSource VerseCard(TrackInfo track,string text){
        var visual=new DrawingVisual();
        using(var dc=visual.RenderOpen()){
            dc.DrawRectangle(new LinearGradientBrush(Color.FromRgb(16,32,36),track.Palette.Accent,45),null,new Rect(0,0,1200,1200));
            dc.DrawRectangle(new SolidColorBrush(Color.FromArgb(128,8,18,23)),null,new Rect(0,0,1200,1200));
            if(track.Art!=null)dc.DrawImage(track.Art,new Rect(94,86,286,286));
            else {dc.DrawEllipse(Brushes.Black,null,new Point(237,229),143,143);dc.DrawEllipse(Brushes.White,null,new Point(237,229),20,20);}
            void Draw(string label,double font,double x,double y,double w,double h){
                var t=new FormattedText(label,CultureInfo.CurrentCulture,FlowDirection.LeftToRight,new Typeface("Microsoft YaHei UI"),font,Brushes.White,1){MaxTextWidth=w,MaxTextHeight=h,Trimming=TextTrimming.CharacterEllipsis};
                dc.DrawText(t,new Point(x,y));
            }
            Draw(track.Title,48,430,141,675,122);Draw(track.Artist,32,430,273,675,60);
            Draw(text,62,94,487,1012,478);Draw("Foxdrop",30,94,1050,950,68);
        }
        var bmp=new RenderTargetBitmap(1200,1200,96,96,PixelFormats.Pbgra32);bmp.Render(visual);bmp.Freeze();return bmp;
    }

    float lastGain=-1;
    string gainSource="";
    void SaveMemo(bool force){
        if(!_settings.StudioRemember||_track==null||forgotten==CurrentSong||!_playback.HasSession||restorePending&&!force)return;
        var old=LogBook.Songs.GetValueOrDefault(CurrentSong);
        double at=ProgressBar.PositionSeconds;
        if(at>ProgressBar.DurationSeconds-6)at=0;
        int lang=_settings.StudioLanguage?_settings.Priority:-1;
        string? raw=force && _lyricsDocument is {IsSynced:true,Raw.Length:>0 and <60000} lyrics?lyrics.Raw:old?.Lyrics;
        LogBook.Songs[CurrentSong]=new(at,gainSource==_playback.SourceApp&&lastGain>=0?lastGain:old?.Gain??-1,SongOffset(),lang,raw);
        if(LogBook.Songs.Count>1000)LogBook.Songs.Remove(LogBook.Songs.Keys.First());
        LogBook.Dirty=true;
    }
    void RestoreMemo(SongMemo m,bool manual){
        if(m.At>4&&m.At<ProgressBar.DurationSeconds-5&&(manual||ProgressBar.PositionSeconds<4))SeekAt(m.At);
        if(m.Gain is >=0 and <=1 && sleepEnd==0)_=SessionGain(m.Gain);
        if(manual)ReloadLyricsForTest();
    }
    SongMemo? Preference=>_settings.StudioRemember&&_track!=null&&forgotten!=CurrentSong?LogBook.Songs.GetValueOrDefault(CurrentSong):null;
    void ChangeNotebook(TrackInfo track){
        if(track.Identity==memoSong)return;
        SaveMemo(false);
        memoSong=track.Identity;reviewIndex=-1;reviewUntil=0;
        loopA=loopB=-1;if(hubReady)RunHubTimer();forgotten=null;lastGain=-1;
        restorePending=_settings.StudioRemember&&LogBook.Songs.ContainsKey(track.Identity);
        recoverAfter=Environment.TickCount64+1300;
        nextMemo=recoverAfter+3500;
    }
    void BookPulse(long now){
        if(store?.Dirty==true&&now>=nextLogSave){nextLogSave=now+60000;store.Flush();}
        if(!_playback.IsPlaying||_track==null){bookTime=0;return;}
        if(_settings.StudioDiary||_settings.StudioYear){
            if(bookTime>0&&now-bookTime<4500){
                int sec=(int)((now-bookTime)/1000);
                if(sec>0){LogBook.Count(_settings,_track,DateTime.Now,sec);bookTime+=sec*1000;}
            }else bookTime=now;
        }else bookTime=0;
        if(_settings.StudioRemember&&now>=recoverAfter){
            if(restorePending&&ProgressBar.DurationSeconds>0){
                restorePending=false;
                if(Preference is {} m)RestoreMemo(m,false);
            }
            if(now>nextMemo){nextMemo=now+8000;SaveMemo(false);if(sleepEnd==0)_=SessionGain(null);}
        }
    }
    LyricsDocument? PreferredLyrics(){
        if(Preference?.Lyrics is not string text)return null;
        var doc=WordLyrics.Parse(text,Ui.T("本机记忆"))??LrcParser.Parse(text);
        return doc.IsSynced&&doc.HasContent?doc:null;
    }
    (bool original,bool translation,bool roman) Languages(){
        int choice=_settings.StudioLanguage?_settings.Priority:Preference?.Language??-1;
        return choice switch{0=>(true,true,false),1=>(true,false,true),2=>(false,true,false),3=>(false,false,true),4=>(true,true,true),_=>(_settings.LyricOriginal,_settings.LyricTranslation,_settings.LyricRoman)};
    }
}
