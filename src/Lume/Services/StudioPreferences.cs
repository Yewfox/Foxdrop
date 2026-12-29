namespace Lume.Services;
public sealed partial class WidgetSettings
{
    public bool StudioCoverLight {get;set;}
    public bool StudioSwipe {get;set;}
    public bool StudioMark {get;set;}
    public bool StudioLoop {get;set;}
    public bool StudioWheel {get;set;}
    public bool StudioFlip {get;set;}
    public bool StudioFavorite {get;set;}
    public bool StudioCard {get;set;}
    public bool StudioGap {get;set;}
    public bool StudioLanguage {get;set;}
    public bool StudioReview {get;set;}
    public bool StudioDodge {get;set;}
    public bool StudioAvoid {get;set;}
    public bool StudioSnap {get;set;}
    public bool StudioSpaces {get;set;}
    public bool StudioMeeting {get;set;}
    public bool StudioPhones {get;set;}
    public bool StudioTimer {get;set;}
    public bool StudioDiary {get;set;}
    public bool StudioYear {get;set;}
    public bool StudioStars {get;set;}
    public bool StudioSchedule {get;set;}
    public bool StudioDesigner {get;set;}
    public bool StudioExtensions {get;set;}
    public bool StudioRibbon {get;set;}
    public bool StudioMorph {get;set;}
    public bool StudioRemember {get;set;}
    public int PlaceDiscX {get;set;}
    public int PlaceDiscY {get;set;}
    public int PlaceTitleX {get;set;}
    public int PlaceTitleY {get;set;}
    public int PlaceArtistX {get;set;}
    public int PlaceArtistY {get;set;}
    public int PlaceSeekX {get;set;}
    public int PlaceSeekY {get;set;}
    public int PlaceKeysX {get;set;}
    public int PlaceKeysY {get;set;}
    public string MeetingApps {get;set;}="TencentMeeting, wemeetapp, Zoom, ms-teams";
    public string LightAt {get;set;}="07:00";
    public string DarkAt {get;set;}="19:00";
    public int Priority {get;set;}
    public bool ResumePhones {get;set;}
    public int SleepMinutes {get;set;}=30;
    internal static readonly string[] Parts=["Disc","Title","Artist","Seek","Keys"];
    internal int Shift(string part,string axis)=>(int)GetType().GetProperty("Place"+part+axis)!.GetValue(this)!;
    internal void SetShift(string part,int x,int y){
        GetType().GetProperty("Place"+part+"X")!.SetValue(this,Math.Clamp(x,-800,800));
        GetType().GetProperty("Place"+part+"Y")!.SetValue(this,Math.Clamp(y,-104,104));
    }
    internal void NormalizeStudio(){
        MeetingApps??="";LightAt??="07:00";DarkAt??="19:00";
        SleepMinutes=Math.Clamp(SleepMinutes,1,720);Priority=Math.Clamp(Priority,0,4);
    }
    internal void ResetStudio(){
        foreach(var p in GetType().GetProperties().Where(p=>p.Name.StartsWith("Studio")&&p.PropertyType==typeof(bool)))p.SetValue(this,false);
        foreach(var part in Parts)SetShift(part,0,0);
        Priority=0;ResumePhones=false;SleepMinutes=30;LightAt="07:00";DarkAt="19:00";MeetingApps=new WidgetSettings().MeetingApps;
    }
}