using Lume.Services;
namespace Lume;
public partial class MainWindow
{
    LyricsDocument? _originalCues;
    string? _cueIdentity;
    internal LyricsDocument? CueSource=>_cueIdentity==_track?.Identity && _lyricsDocument?.IsSynced==true?_originalCues:null;
    string EditKey=>_track?.Identity??"";
    string RowKey(int i)=>_originalCues is {} d && i>=0&&i<d.Lines.Count ? $"{d.Lines[i].Time.Ticks}|{d.Lines[i].Text}" : "";
    internal int CueDelta(int i)=>_settings.CueEdits.GetValueOrDefault(EditKey)?.GetValueOrDefault(RowKey(i))??0;
    internal static LyricsDocument Shift(LyricsDocument doc,Func<int,int> offset){
        var lines=new LyricLine[doc.Lines.Count];
        for(int i=0;i<lines.Length;i++){
            var l=doc.Lines[i];int ms=Math.Clamp(offset(i),-5000,5000);
            var t=l.Time+TimeSpan.FromMilliseconds(ms);
            if(t<TimeSpan.Zero || (i>0&&t<lines[i-1].Time))return doc;
            lines[i]=l with{Time=t,Words=ms==0?l.Words:l.Words?.Select(w=>w with{StartMs=Math.Max(0,w.StartMs+ms)}).ToArray()};
        }
        return new LyricsDocument(lines,doc.IsSynced,doc.Instrumental,doc.Provider,doc.Raw){
            RomanRows=doc.RomanRows,ExtraLines=doc.ExtraLines,TimingPending=doc.TimingPending,
            InlineVersion=doc.InlineVersion is {} inline ? Shift(inline,offset):null};
    }
    LyricsDocument? Edited(LyricsDocument? doc){
        _cueIdentity=_track?.Identity;_originalCues=doc;
        var timed=doc!=null && _settings.EditLines && _settings.CueEdits.ContainsKey(EditKey)?Shift(doc,CueDelta):doc;
        return LyricScript.Display(timed,_settings.SimplifyLyrics);
    }
    internal bool SetCue(LyricsDocument? source,int i,int ms){
        if(!_settings.EditLines||source is not {IsSynced:true}||source!=CueSource||i<0||i>=source.Lines.Count||ms is < -5000 or >5000)return false;
        var t=source.Lines[i].Time.TotalMilliseconds+ms;
        if(t<0 || i>0 && t<=source.Lines[i-1].Time.TotalMilliseconds+CueDelta(i-1) ||
           i+1<source.Lines.Count && t>=source.Lines[i+1].Time.TotalMilliseconds+CueDelta(i+1))return false;
        if(!_settings.CueEdits.TryGetValue(EditKey,out var edits))_settings.CueEdits[EditKey]=edits=new();
        if(ms==0)edits.Remove(RowKey(i));else edits[RowKey(i)]=ms;
        if(edits.Count==0)_settings.CueEdits.Remove(EditKey);
        ApplyEdits();ScheduleSave();return true;
    }
    internal void ApplyEdits(){
        if(CueSource is not {} doc)return;
        _lyricsDocument=Edited(doc);_dockLyrics?.SetLyrics(_lyricsDocument!,CurrentTrackDuration());TickLyricsClock();
    }
}
