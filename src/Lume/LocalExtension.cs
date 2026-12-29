using System.Text.Json;
using Lume.Services;
namespace Lume;
internal sealed record MusicPacket(string Title="",string Artist="",string Album="",double Position=0,double Duration=0,bool Playing=false,string? Lyrics=null,int? Tint=null,bool ProvideTrack=false,int? Year=null){
    public bool Valid=>Title is {Length:<=180} && Artist is {Length:<=180} && Album is {Length:<=180} && Position is >=0 and <=86400 && Duration is >=0 and <=86400 && (Tint==null||Tint is >=0 and <=16777215) && Lyrics?.Length is null or <=64000;
    public bool Matches(TrackInfo song)=>song.Title==Title&&(Artist==""||Artist==song.Artist);
}
public partial class MainWindow{
    MusicPacket? plugin;
    DateTime pluginStamp;
    bool readingPacket;
    static string ApiFolder=>Path.Combine(AppPaths.StateDirectory,"Extensions");
    void ExtensionAction(string action,Action<string> line){
        Directory.CreateDirectory(ApiFolder);
        if(action=="sdk"){
            var sample=new MusicPacket(Ui.T("示例曲目"),Ui.T("音乐人"),Ui.T("专辑"),0,200,true,Ui.T("[00:00.00]第一句\n[00:06.00]第二句"),3698486,true,2026);
            File.WriteAllText(Path.Combine(ApiFolder,"foxdrop-example.json"),JsonSerializer.Serialize(sample,new JsonSerializerOptions{WriteIndented=true}));
            File.WriteAllText(Path.Combine(ApiFolder,"Foxdrop-API.txt"),Ui.T("把示例另存为 current.json。使用 UTF-8，最多 256 KiB，建议原子替换。Position 和 Duration 为秒，播放时每 1–5 秒刷新，超过 15 秒回退到系统播放器。ProvideTrack 为 true 时优先使用此只读音源（无远程控制）。为 false 时匹配 Title 和 Artist 并补充 Lyrics 内嵌 LRC 或逐字 YRC。Tint 为 0 至 16777215 的 RGB 整数，启用封面流光时优先取封面。Year 可选。删除 current.json 后自动恢复。"));
            System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(ApiFolder){UseShellExecute=true});
        }
        pluginStamp=default;CheckExtension();line(Ui.T("已启用本机 current.json · 示例不会自动生效。"));
    }
    async void CheckExtension(){
        if(readingPacket)return;
        readingPacket=true;
        try{
            var file=new FileInfo(Path.Combine(ApiFolder,"current.json"));
            if(!file.Exists||file.Length>262144||plugin is {ProvideTrack:true}&&DateTime.UtcNow-file.LastWriteTimeUtc>TimeSpan.FromSeconds(15)){UseExtension(null);return;}
            if(file.LastWriteTimeUtc==pluginStamp)return;
            var packet=JsonSerializer.Deserialize<MusicPacket>(await File.ReadAllTextAsync(file.FullName));
            if(_exiting||!_settings.StudioExtensions)return;
            if(packet is not {Valid:true}||packet.ProvideTrack&&(packet.Title.Length==0||DateTime.UtcNow-file.LastWriteTimeUtc>TimeSpan.FromSeconds(15))){UseExtension(null);return;}
            pluginStamp=file.LastWriteTimeUtc;UseExtension(packet);
        }catch(Exception){UseExtension(null);}finally{readingPacket=false;}
    }
    void UseExtension(MusicPacket? packet){
        if(plugin==packet&&packet?.ProvideTrack!=true)return;
        bool reload=plugin?.Lyrics!=packet?.Lyrics;
        plugin=packet;if(packet==null)pluginStamp=default;
        _media.SetLocalPacket(packet?.ProvideTrack==true?packet:null);
        lastAura=null;RefreshAura();if(reload)ReloadLyricsForTest();
    }
    LyricsDocument? ExtensionLyrics(TrackInfo track){
        if(!_settings.StudioExtensions||plugin?.Lyrics is not string lrc||!plugin.Matches(track))return null;
        var doc=WordLyrics.Parse(lrc,"本机扩展")??LrcParser.Parse(lrc);
        return doc.HasContent?doc:null;
    }
}
