using Lume.Services;
using Microsoft.Win32;
using System.Text.Json;
using System.Windows;
using System.Windows.Controls;
namespace Lume;

internal sealed record Skin(int Format,int Layout,int Appearance,double Blur,double Radius,double Clarity,int Width,bool Lens,int Strength,bool Ambient,bool Vinyl,bool Pulse,int Color)
{
    public Dictionary<string,JsonElement>? Style {get;init;}
    internal static readonly Dictionary<string,(double Min,double Max)?> Rules=new(){
        ["StudioDesigner"]=null,["StudioCoverLight"]=null,
        ["PlaceDiscX"]=(-800,800),
        ["PlaceDiscY"]=(-104,104),
        ["PlaceTitleX"]=(-800,800),
        ["PlaceTitleY"]=(-104,104),
        ["PlaceArtistX"]=(-800,800),
        ["PlaceArtistY"]=(-104,104),
        ["PlaceSeekX"]=(-800,800),
        ["PlaceSeekY"]=(-104,104),
        ["PlaceKeysX"]=(-800,800),
        ["PlaceKeysY"]=(-104,104),
        ["ShieldText"]=null,
        ["RoomLight"]=null,
        ["ContinuousCorners"]=null,
        ["AutoFrost"]=null,
        ["GlassSheen"]=null,
        ["PointerGlow"]=null,
        ["EdgeLight"]=null,
        ["DiscProgress"]=null,
        ["DiscInertia"]=null,
        ["RecordMaterial"]=null,
        ["VinylLight"]=null,
        ["SwapDisc"]=null,
        ["Magnetic"]=null,
        ["DirectionSlide"]=null,
        ["MorphIcon"]=null,
        ["AlbumAccent"]=null,
        ["TrebleGlint"]=null,
        ["BeatRing"]=null,
        ["WordSweep"]=null,
        ["WordGlow"]=null,
        ["LyricHalo"]=null,
        ["LyricShade"]=null,
        ["FocusDepth"]=null,
        ["LightFlow"]=null,
        ["LongBreath"]=null,
        ["LineDepth"]=null,
        ["RhythmAssist"]=null,
        ["TempoEase"]=null,
        ["CustomLyricColor"]=null,
        ["LocalLyricInk"]=null,
        ["Minimal"]=null,
        ["ScrollTitle"]=null,
        ["TrackMotion"]=null,
        ["FrostStrength"]=(0,1),
        ["FrostGrain"]=(0,1),
        ["Saturation"]=(0,2),
        ["HighlightStrength"]=(0,1.5),
        ["SheenStrength"]=(0,200),
        ["SheenDurationMs"]=(200,3000),
        ["BassDepth"]=(0,15),
        ["GlintStrength"]=(0,100),
        ["MotionStyle"]=(0,4),
        ["GentleZoom"]=(0,30),
        ["SmartZoom"]=(0,30),
        ["WaveZoom"]=(0,30),
        ["ZoomAmount"]=(0,30),
        ["SweepStart"]=(0,16777215),
        ["SweepEnd"]=(0,16777215),
        ["LyricEdgeStrength"]=(0,100),
        ["ShadeLevel"]=(0,100),
        ["DockLyricsFontSize"]=(11,26),
        ["DockSpacing"]=(0,8),
        ["DesktopFont"]=(16,64),
        ["DesktopSpacing"]=(0,8),
        ["DesktopGap"]=(0,32),
        ["DesktopAlpha"]=(30,100),
        ["DockLyricsOpacity"]=(0.5,1),
        ["TintColor"]=(0,16777215),
        ["FollowDiscTint"]=null,
        ["TintAmount"]=(0,30),
        ["TitleScale"]=(85,115),
        ["RingWidth"]=(1,4),
        ["MotionSpeed"]=(60,150),
    };
    internal static Skin Read(WidgetSettings s)=>new(2,(int)s.Layout,(int)s.Appearance,s.BlurRadius,s.CornerRadius,s.GlassClarity,s.WidgetWidth,false,0,s.AmbientLight,s.VinylDetail,s.BassBreath,(int)s.SweepMode)
    { Style=Rules.Keys.ToDictionary(k=>k,k=>JsonSerializer.SerializeToElement(typeof(WidgetSettings).GetProperty(k)!.GetValue(s))) };
    internal void Apply(WidgetSettings s)
    {
        if(Format is not (1 or 2) || (Format==1 && Style!=null) || (Format==2 && Style==null) ||Layout is <0 or >2||Appearance is <0 or >3||Color is <0 or >5||Width is <320 or >800||
           Strength is <0 or >150||Blur is <0 or >120||Radius is <0 or >52||Clarity is <.35 or >.95)throw new InvalidDataException(Ui.T("主题格式或参数不受支持"));
        var edits=new List<(System.Reflection.PropertyInfo Field,object Value)>();
        if(Style!=null)foreach(var (key,value) in Style){
            // Version 2 themes from the store can include retired optics.
            if(key is "SceneLens" or "SceneFine" or "SceneDesktop" or "LiquidLens" or "SoftRim" or "FlexLens" or "SpectrumRim" or "AdaptiveLens" or "LensLag" or "GlassLens")continue;
            if(!Rules.TryGetValue(key,out var bounds))throw new InvalidDataException(Ui.T("不支持的主题字段"));
            var field=typeof(WidgetSettings).GetProperty(key)!;
            object item;
            if(bounds is {} range){
                double number=value.GetDouble();
                if(!(number>=range.Min && number<=range.Max))throw new InvalidDataException(Ui.T("主题数值超出范围"));
                if(field.PropertyType==typeof(double))item=number;
                else if(field.PropertyType.IsEnum)item=Enum.ToObject(field.PropertyType,value.GetInt32());
                else item=value.GetInt32();
            }else item=value.GetBoolean();
            edits.Add((field,item));
        }
        if(Style?.ContainsKey("StudioDesigner")!=true)s.StudioDesigner=false;
        foreach(var (field,item) in edits)field.SetValue(s,item);
        s.Layout=(WidgetLayout)Layout;s.Appearance=(GlassAppearance)Appearance;s.BlurRadius=Blur;
        s.CornerRadius=Radius;s.GlassClarity=Clarity;s.WidgetWidth=Width;
        s.AmbientLight=Ambient;s.VinylDetail=Vinyl;s.BassBreath=Pulse;s.SweepMode=(LyricColorMode)Color;
    }
}
public partial class SettingsWindow
{
    private Skin? _undo;
    private void ThemeAction(object sender,RoutedEventArgs e)
    {
        try
        {
            string action=(string)((Button)sender).Tag;
            var old=Skin.Read(_settings);
            Skin? skin;
            if(action=="save")
            {
                var save=new SaveFileDialog{Filter=Ui.T("Foxdrop 主题|*.foxdrop"),FileName="MyTheme.foxdrop"};
                if(save.ShowDialog(this)==true){File.WriteAllText(save.FileName,JsonSerializer.Serialize(old));ThemeState.Text=Ui.T("主题已导出，可分享给其他用户。");}
                return;
            }
            if(action=="open")
            {
                var pick=new OpenFileDialog{Filter=Ui.T("Foxdrop 主题|*.foxdrop")};
                if(pick.ShowDialog(this)!=true)return;
                if(new FileInfo(pick.FileName).Length>16384)throw new InvalidDataException();
                skin=JsonSerializer.Deserialize<Skin>(File.ReadAllText(pick.FileName),new JsonSerializerOptions{UnmappedMemberHandling=System.Text.Json.Serialization.JsonUnmappedMemberHandling.Disallow});
                if(skin==null)throw new InvalidDataException(Ui.T("空主题"));
                skin.Apply(new WidgetSettings());
                if(MessageBox.Show(this,$"{Ui.T("宽度 ")}{skin.Width}{Ui.T(" px　圆角 ")}{skin.Radius}{Ui.T(" px　模糊 ")}{skin.Blur}{Ui.T(" px\n扩展外观参数 ")}{skin.Style?.Count??0}{Ui.T(" 项。应用后可撤销。")}",Ui.T("导入主题"),MessageBoxButton.OKCancel)!=MessageBoxResult.OK)return;
            }
            else skin=action switch{
                "mono"=>new(1,2,3,10,32,.84,400,false,70,false,false,false,3),
                "clear"=>new(1,0,3,6,27,.91,400,false,80,false,true,false,4),
                "vinyl"=>new(1,2,2,24,45,.59,434,false,70,true,true,true,5),
                _=>_undo
            };
            if(skin==null){ThemeState.Text=Ui.T("没有可恢复的主题。");return;}
            skin.Apply(_settings);_undo=old;LoadFromSettings();SyncHub();Notify();
            ThemeState.Text=Ui.T("已应用 · 可点击撤销主题恢复上一次外观。");
        }
        catch(Exception ex){ThemeState.Text=Ui.T("主题操作未完成。")+Ui.Error(ex);}
    }
}
