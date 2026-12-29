using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Threading;
using Lume.Services;
namespace Lume;

public partial class MainWindow
{
    internal string ConnectionSummary()
    {
        string source=_playback.SourceApp??"";
        if(!_playback.HasSession)return Ui.T("等待音源连接  ·  请打开播放器并播放一首歌");
        bool cloud=MediaService.IsCloudMusic(source);
        bool precise=cloud&&NetEaseCdpBridge.Shared.Ready&&NetEaseCdpBridge.Shared.HasRecentPosition;
        var time=(_timeline?.DurationSeconds??0)>0?
            (precise?Ui.T("网易云精确同步可用"):cloud?Ui.T("网易云常规进度 · 未连精确同步"):source=="Foxdrop.Local"?Ui.T("本地接口"):Ui.T("系统媒体会话"))+"  ·  "+ElapsedText.Text+" / "+DurationText.Text:
            Ui.T("未收到时长，请检查播放器的 SMTC 开关");
        var seek=_playback.CanSeek?Ui.T("可跳转"):InteractiveTimeline?Ui.T("可尝试跳转"):Ui.T("仅显示进度");
        var lyric=_lyricsDocument is {} d?$"{Ui.Provider(d.Provider)} · "+(d.Instrumental?Ui.T("纯音乐"):!d.IsSynced?Ui.T("无时间轴"):d.Lines.Any(l=>l.Words is {Length:>0})?Ui.T("逐字"):Ui.T("逐行")):$"{Ui.T("未获取 · ")}{(_settings.LyricsEnabled?Ui.T("检查歌词来源"):Ui.T("歌词已关闭"))}";
        return $"{source}   ·   {(_playback.IsPlaying?Ui.T("播放中"):Ui.T("未播放"))}   ·   {seek}\n{time}{Ui.T("\n歌词   ")}{lyric}{Ui.T("   ·   偏移 ")}{SongOffset()} ms";
    }
}
public partial class SettingsWindow
{
    Action? RefreshV2;
    void BuildV2(){
        var s=_settings;
        StackPanel Card(StackPanel page,string title){
            var panel=new StackPanel();
            page.Children.Add(new TextBlock{Text=title,Style=(Style)FindResource("SectionLabel")});
            page.Children.Add(new Border{Style=(Style)FindResource("Card"),Child=panel});
            return panel;
        }
        TextBlock Label(string name)=>new(){Text=name,TextWrapping=TextWrapping.Wrap,VerticalAlignment=VerticalAlignment.Center,Style=(Style)FindResource("RowLabel")};
        CheckBox Toggle(StackPanel panel,string name,Func<bool> get,Action<bool> set){
            var g=new Grid{MinHeight=39};
            var label=Label(name);label.Margin=new Thickness(0,0,62,0);g.Children.Add(label);
            var b=new CheckBox{Style=(Style)FindResource("SheetSwitch"),IsChecked=get(),HorizontalAlignment=HorizontalAlignment.Right};
            System.Windows.Automation.AutomationProperties.SetName(b,name);
            RefreshV2+=()=>b.IsChecked=get();
            b.Click+=(_,_)=>{set(b.IsChecked==true);Notify();};
            g.Children.Add(b);panel.Children.Add(g);return b;
        }
        var layout=Card(Page0,Ui.T("内容自适应"));
        Toggle(layout,Ui.T("按标题长度与剩余宽度优化排版"),()=>s.FitMetadata,v=>s.FitMetadata=v);
        Toggle(layout,Ui.T("换歌时同步过渡文字与唱片色彩"),()=>s.BlendChanges,v=>s.BlendChanges=v);
        var perf=Card(Page6,Ui.T("渲染资源"));
        Toggle(perf,Ui.T("复用指针光纹理与进度条画笔"),()=>s.ReuseGraphics,v=>s.ReuseGraphics=v);
        var sound=Card(Page8,Ui.T("播放器连接诊断"));
        var info=Label("");info.Margin=new Thickness(0,8,0,8);sound.Children.Add(info);
        var timer=new DispatcherTimer(DispatcherPriority.Background){Interval=TimeSpan.FromSeconds(1)};
        void Read(){if(Owner is MainWindow player)info.Text=player.ConnectionSummary();}
        timer.Tick+=(_,_)=>Read();
        info.IsVisibleChanged+=(_,_)=>{if(info.IsVisible){Read();timer.Start();}else timer.Stop();};
        Closed+=(_,_)=>timer.Stop();
        var lang=Card(Page2,Ui.T("歌词节奏与副行"));
        Toggle(lang,Ui.T("根据进度漂移自动调整校准速度"),()=>s.AdaptiveClock,v=>s.AdaptiveClock=v);
        var custom=Toggle(lang,Ui.T("分别设置翻译与音译样式"),()=>s.CustomLanguages,v=>s.CustomLanguages=v);
        var more=new StackPanel();lang.Children.Add(more);
        more.Children.Add(Label(Ui.T("用于双行歌词的副行。原文沿用桌面或任务栏设置。")));
        void Language(bool roman){
            var row=new WrapPanel{Margin=new Thickness(0,6,0,6)};more.Children.Add(row);
            row.Children.Add(Label(roman?Ui.T("音译  "):Ui.T("翻译  ")));
            var font=new ComboBox{Width=154,ItemsSource=Families.Value,SelectedItem=Ui.T(roman?s.RomanFace:s.TranslationFace),MaxDropDownHeight=230};
            var color=new TextBox{Width=88,MaxLength=7,Margin=new Thickness(6,0,6,0),Text=roman?s.RomanInk:s.TranslationInk,ToolTip=Ui.T("颜色 #RRGGBB")};
            var size=new Slider{Minimum=60,Maximum=100,Width=90,Value=roman?s.RomanScale:s.TranslationScale,AutoToolTipPlacement=System.Windows.Controls.Primitives.AutoToolTipPlacement.TopLeft,ToolTip=Ui.T("副行字号比例 %")};
            row.Children.Add(font);row.Children.Add(color);row.Children.Add(size);
            void Sync(){
                if(_loading)return;
                if(font.SelectedItem is string face){if(face==Ui.T("系统默认"))face="系统默认";if(roman)s.RomanFace=face;else s.TranslationFace=face;}
                if(roman)s.RomanScale=size.Value;else s.TranslationScale=size.Value;
                if(System.Text.RegularExpressions.Regex.IsMatch(color.Text,"^#[0-9a-fA-F]{6}$")){
                    if(roman)s.RomanInk=color.Text;else s.TranslationInk=color.Text;
                }else color.Text=roman?s.RomanInk:s.TranslationInk;
                Notify();
            }
            RefreshV2+=()=>{font.SelectedItem=Ui.T(roman?s.RomanFace:s.TranslationFace);color.Text=roman?s.RomanInk:s.TranslationInk;size.Value=roman?s.RomanScale:s.TranslationScale;};
            font.SelectionChanged+=(_,_)=>Sync();color.LostKeyboardFocus+=(_,_)=>Sync();size.ValueChanged+=(_,_)=>Sync();
        }
        Language(false);Language(true);
        var deps=new List<(FrameworkElement row,CheckBox parent)>{(more,custom),((FrameworkElement)KeepProgressTimeSwitch.Parent,HideProgressBarSwitch)};
        foreach(var page in new[]{Page1,Page8,Page7,Page0}){
            foreach(var item in Descendants(page).OfType<FrameworkElement>()){
                var name=System.Windows.Data.BindingOperations.GetBinding(item,IsEnabledProperty)?.ElementName;
                if(name=="GlintSwitch"||name=="PointerGlowSwitch"||name=="AmbientLightSwitch"||name=="PlayGlowSwitch"||name=="HideProgressBarSwitch")
                    deps.Add((item,(CheckBox)FindName(name)));
            }
        }
        void Fold(){foreach(var (row,parent) in deps){
            row.Visibility=s.FoldDependencies&&parent.IsChecked!=true?Visibility.Collapsed:Visibility.Visible;
        }more.IsEnabled=custom.IsChecked==true;}
        foreach(var b in deps.Select(x=>x.parent).Distinct()){b.Checked+=(_,_)=>Fold();b.Unchecked+=(_,_)=>Fold();}
        Toggle(Card(Page6,Ui.T("设置显示")),Ui.T("自动折叠关闭功能的关联选项"),()=>s.FoldDependencies,v=>{s.FoldDependencies=v;Fold();});
        Loaded+=(_,_)=>Fold();
    }
}
