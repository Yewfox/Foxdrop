using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Input;
using System.Text.Json;
using System.Net.Http;
using Lume.Services;
namespace Lume;
public partial class SettingsWindow{
    readonly Canvas layoutBoard=new(){Background=Brushes.Transparent,ClipToBounds=true};
    readonly TextBlock designStatus=new(){TextWrapping=TextWrapping.Wrap};
    readonly Stack<string> designUndo=new();
    void BuildEditor(StackPanel row){
        var styles=new WrapPanel();
        foreach(var kind in Enum.GetValues<WidgetLayout>()){
            var label=kind==WidgetLayout.Glass?Ui.T("玻璃卡片"):kind==WidgetLayout.Capsule?Ui.T("轻量胶囊"):Ui.T("无边界");
            styles.Children.Add(HubButton(label,()=>{SaveLayout();_settings.Layout=kind;LoadFromSettings();PaintEditor();Notify();}));
        }
        row.Children.Add(styles);
        var holder=new Border{Height=151,CornerRadius=new CornerRadius(12),Margin=new Thickness(0,10,0,6),Padding=new Thickness(9)};
        holder.SetResourceReference(BackgroundProperty,"TrackInk");
        holder.Child=new Viewbox{Child=layoutBoard,Stretch=Stretch.Uniform};row.Children.Add(holder);
        var bar=new WrapPanel();row.Children.Add(bar);
        void Do(string label,Action action)=>bar.Children.Add(HubButton(label,action));
        void FileAction(string tag)=>ThemeAction(new Button{Tag=tag},new RoutedEventArgs());
        Do(Ui.T("撤销"),()=>{if(designUndo.TryPop(out var json)){JsonSerializer.Deserialize<Skin>(json)!.Apply(_settings);LoadFromSettings();PaintEditor();Notify();}});
        Do(Ui.T("复位"),()=>{SaveLayout();foreach(var p in WidgetSettings.Parts)_settings.SetShift(p,0,0);PaintEditor();Notify();});
        Do(Ui.T("导入"),()=>{SaveLayout();FileAction("open");SyncHub();designStatus.Text=ThemeState.Text;});
        Do(Ui.T("导出"),()=>FileAction("save"));
        designStatus.SetResourceReference(ForegroundProperty,"Muted");row.Children.Add(designStatus);
    }
    void SaveLayout(){if(designUndo.Count>39)designUndo.Clear();designUndo.Push(JsonSerializer.Serialize(Skin.Read(_settings)));}
    internal void PaintEditor(){
        var s=_settings;double w=s.WidgetWidth,h=s.Layout==WidgetLayout.Capsule?68:s.Layout==WidgetLayout.Glass?104:90;
        layoutBoard.Width=w;layoutBoard.Height=h;layoutBoard.Children.Clear();
        bool card=h==104,pill=h==68;
        bool reverse=s.DiscOnRight;
        double start=card?92:pill?68:76;
        double tw=w-start-(card?24:124);
        if(reverse)start=card?20:pill?28:16;
        void Piece(string key,string title,double x,double y,double width,double height){
            var b=new Border{Width=width,Height=height,CornerRadius=new CornerRadius(key=="Disc"?height/2:6),Cursor=Cursors.SizeAll,ToolTip=title};
            b.SetResourceReference(BackgroundProperty,key=="Disc"?"Accent":"SelectInk");
            var t=HubText(title);t.LineHeight=height<15?12:15;t.FontSize=height<15?10:12;t.TextWrapping=TextWrapping.NoWrap;t.TextTrimming=TextTrimming.CharacterEllipsis;t.TextAlignment=TextAlignment.Center;t.VerticalAlignment=VerticalAlignment.Center;
            t.SetResourceReference(ForegroundProperty,key=="Disc"?"OnAccent":"Ink");b.Child=t;
            layoutBoard.Children.Add(b);
            void Move(double dx,double dy){
                Canvas.SetLeft(b,Math.Clamp(x+dx,0,w-width));Canvas.SetTop(b,Math.Clamp(y+dy,0,h-height));
            }
            Move(s.Shift(key,"X"),s.Shift(key,"Y"));
            Point p=default;double ox=0,oy=0;
            b.MouseLeftButtonDown+=(_,e)=>{SaveLayout();p=e.GetPosition(layoutBoard);ox=Canvas.GetLeft(b);oy=Canvas.GetTop(b);b.CaptureMouse();e.Handled=true;};
            b.MouseMove+=(_,e)=>{
                if(!b.IsMouseCaptured)return;
                var v=e.GetPosition(layoutBoard)-p;
                Move(ox+v.X-x,oy+v.Y-y);
                s.SetShift(key,(int)Math.Round(Canvas.GetLeft(b)-x),(int)Math.Round(Canvas.GetTop(b)-y));
                designStatus.Text=$"{title}   X {Canvas.GetLeft(b):0}   Y {Canvas.GetTop(b):0}";
                (Owner as MainWindow)?.ApplyPositions();
            };
            b.MouseLeftButtonUp+=(_,_)=>b.ReleaseMouseCapture();
            b.LostMouseCapture+=(_,_)=>Notify();
        }
        double tile=card?66:pill?48:54;
        Piece("Disc",Ui.T("唱片"),reverse?w-tile-(card?14:10):card?14:10,card?19:pill?10:7,tile,tile);
        Piece("Title",Ui.T("歌名"),start,card?11:8,tw,19);
        Piece("Artist",Ui.T("歌手"),start,card?34:28,tw,16);
        Piece("Seek",Ui.T("进度"),h==90?10:start,(card?58:pill?51:74)-6,h==90?w-20:tw,13);
        Piece("Keys","◀    Ⅱ    ▶",card?start+tw/2-47:reverse?w-177:w-111,card?69:20,94,26);
    }
}
public partial class MainWindow{
    internal void ApplyPositions()=>PresentShape();
    void ShiftItems(string id,double x,double y,double width,double height,params FrameworkElement[] items){
        var dx=Math.Clamp(_settings.Shift(id,"X"),-x,Math.Max(-x,GlassWidth-x-width));
        var dy=Math.Clamp(_settings.Shift(id,"Y"),-y,Math.Max(-y,GlassHeight-y-height));
        foreach(var item in items){Canvas.SetLeft(item,Canvas.GetLeft(item)+dx);Canvas.SetTop(item,Canvas.GetTop(item)+dy);}
    }
}
