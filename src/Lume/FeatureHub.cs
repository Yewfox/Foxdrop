using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Input;
using System.Text.Json;
using System.Diagnostics;
using Lume.Services;
namespace Lume;
public partial class SettingsWindow
{
    internal static readonly (string Key,string Name,string Note)[] HubItems=[
        ("CoverLight","封面流光","从封面左右两侧取色，播放时轻缓移动。"),
        ("Swipe","拨动换歌","从唱片水平拖出 32 像素后松手，左划下一首，右划上一首。"),
        ("Mark","时间书签","保存当前播放位置，重听时从书签跳转。"),
        ("Loop","AB 循环","依次标记起点与终点，切歌自动结束。需播放器支持跳转。"),
        ("Wheel","全区滚轮音量","仅调整当前播放器的音频会话，每格 2%。原唱片滚轮开关仍单独可用。"),
        ("Flip","歌曲信息翻面","双击歌名查看专辑、时长、来源及可用年份。"),
        ("Favorite","歌词收藏","按歌曲保存原句与时间，记录只留在本机。"),
        ("Card","歌词分享卡","使用当前歌曲封面与歌词，另存为 PNG。"),
        ("Gap","间奏倒计时","在长间奏结束前提示离下一句还有几秒。"),
        ("Language","歌词语言优先级","按偏好选择可用译文或罗马音，缺少时回退到原文。"),
        ("Review","滚轮回看","滚动歌词回看，4 秒后自动返回。开启后任务栏歌词区域接收鼠标，桌面歌词需先解锁。"),
        ("Dodge","歌词避让鼠标","指针靠近时淡化附近的文字，离开后恢复。"),
        ("Avoid","避让窗口按钮","自动让开前台窗口右上角的系统按钮。"),
        ("Snap","磁性对齐","拖动播放器或桌面歌词时，靠近工作区边缘或中线自动吸附。"),
        ("Spaces","虚拟桌面布局","按前台窗口识别桌面。跨桌面使用时，请在任务视图将 Foxdrop 设为所有桌面显示。"),
        ("Meeting","会议静默","指定软件位于前台时，隐藏播放器与歌词，不会暂停音乐。"),
        ("Phones","耳机联动","默认耳机输出断开后暂停，切回同一设备时可恢复。"),
        ("Timer","渐弱定时器","到点前 20 秒逐步降低当前播放器音量，暂停后恢复音量。"),
        ("Diary","听歌日历","仅在本机按天累计播放时长和曲目。"),
        ("Year","年度报告","本机统计年度歌手、歌曲和深夜播放时长，可单独开启。"),
        ("Schedule","定时主题","按本地时间切换日间、夜间快照。优先于自动场景。"),
        ("Designer","可视化布局","拖动唱片、标题、歌手、进度条和控制键。主题可导入或导出。"),
        ("Extensions","本地扩展接口","读取本机扩展提供的曲目、LRC 及视觉参数，不执行脚本。"),
        ("Ribbon","顶部音乐条","顶部常驻一条进度线，悬停展开播放控制。"),
        ("Morph","任务栏胶囊","拖到底部变成胶囊。主屏任务栏有空位且启用置顶时停靠其中，否则贴靠上沿。"),
        ("Remember","歌曲记忆","本机保存歌曲进度、音量、偏移和歌词版本，支持单独恢复。"),
    ];
    internal readonly Dictionary<string,CheckBox> HubSwitches=new();
    readonly Dictionary<string,StackPanel> hubRows=new();
    readonly TextBlock hubStatus=new(){TextWrapping=TextWrapping.Wrap};
    readonly StackPanel hubList=new();
    
    bool hubSync;
    Button HubButton(string name,Action click){
        var b=new Button{Content=name,Style=(Style)FindResource("GhostButton"),Margin=new Thickness(0,2,3,2)};
        b.Click+=(_,_)=>{try{click();}catch(Exception ex){HubMessage(Ui.T("未完成操作 · ")+Ui.Error(ex));}};return b;
    }
    TextBlock HubText(string text,bool title=false){
        var t=new TextBlock{Text=text,TextWrapping=TextWrapping.Wrap,FontSize=title?14:12,LineHeight=20,FontWeight=title?FontWeights.SemiBold:FontWeights.Normal};
        t.SetResourceReference(ForegroundProperty,title?"Ink":"Muted");return t;
    }
    TextBox HubInput(string value,int width,Action<string> change,string name){
        var t=new TextBox{Text=value,Width=width,Padding=new Thickness(8,5,8,5),BorderThickness=new Thickness(0),Margin=new Thickness(0,4,6,4),MaxLength=180};
        t.SetResourceReference(BackgroundProperty,"TrackInk");t.SetResourceReference(ForegroundProperty,"Ink");t.SetResourceReference(TextBox.CaretBrushProperty,"Ink");
        System.Windows.Automation.AutomationProperties.SetName(t,name);
        t.TextChanged+=(_,_)=>{if(!hubSync)change(t.Text.Trim());};return t;
    }
    readonly List<Action> syncHubInputs=new();
    void HubMessage(string message){
        hubStatus.Text=message;
        if(hubStatus.IsVisible)hubStatus.BringIntoView();
    }
    void BuildHub(){
        var links=new System.Windows.Controls.Primitives.UniformGrid{Rows=1};
        Page14.Children.Add(new Border{Style=(Style)FindResource("SegmentHost"),Margin=new Thickness(0,0,0,14),Child=links});
        RadioButton? current=null;
        hubStatus.SetResourceReference(ForegroundProperty,"Accent");Page14.Children.Add(hubStatus);
        Page14.Children.Add(hubList);
        int i=0;
        foreach(var (key,name,note) in HubItems){
            string section=(++i) switch{1=>Ui.T("播放"),7=>Ui.T("歌词"),13=>Ui.T("桌面"),19=>Ui.T("记录"),21=>Ui.T("主题"),25=>Ui.T("联动"),_=>""};
            if(section.Length!=0){
                current=new RadioButton{Content=section,GroupName="HubFilter",Style=(Style)FindResource("SegmentRadio"),FontSize=13};
                current.Checked+=(_,_)=>SheetScroll.ScrollToTop();
                links.Children.Add(current);
                if(i==1)current.IsChecked=true;
            }
            var root=new StackPanel();
            var card=new Border{Style=(Style)FindResource("Card"),Margin=new Thickness(0,0,0,6),Child=root};
            hubCategories[card]=current!;
            card.SetBinding(VisibilityProperty,new System.Windows.Data.Binding("IsChecked"){Source=current,Converter=new BooleanToVisibilityConverter()});
            hubList.Children.Add(card);
            var line=new DockPanel();root.Children.Add(line);
            var toggle=new CheckBox{Style=(Style)FindResource("SheetSwitch"),VerticalAlignment=VerticalAlignment.Center,Margin=new Thickness(12,0,0,0)};
            System.Windows.Automation.AutomationProperties.SetName(toggle,name);
            DockPanel.SetDock(toggle,Dock.Right);line.Children.Add(toggle);HubSwitches[key]=toggle;
            var text=new StackPanel();text.Children.Add(HubText(Ui.T(name),true));text.Children.Add(HubText(Ui.T(note)));line.Children.Add(text);
            var more=new StackPanel();root.Children.Add(more);hubRows[key]=more;
            toggle.Click+=(_,_)=>{
                if(hubSync)return;
                typeof(WidgetSettings).GetProperty("Studio"+key)!.SetValue(_settings,toggle.IsChecked==true);
                more.Visibility=toggle.IsChecked==true?Visibility.Visible:Visibility.Collapsed;
                if(toggle.IsChecked==true&&more.Children.Count>0&&SystemParameters.ClientAreaAnimation&&!_settings.PowerLimited){
                    more.BeginAnimation(OpacityProperty,new System.Windows.Media.Animation.DoubleAnimation(.15,1,TimeSpan.FromMilliseconds(210)){FillBehavior=System.Windows.Media.Animation.FillBehavior.Stop});
                }
                if(toggle.IsChecked!=true)foreach(var report in more.Children.OfType<StackPanel>().Where(p=>Equals(p.Tag,"report")).ToArray())more.Children.Remove(report);
                Notify();
                if(Owner is MainWindow player)player.HubChanged(key);
                if(key=="Designer")PaintEditor();
                if(key=="Remember")SyncHub();
            };
            ConfigureHubRow(key,more);
        }
        SyncHub();
    }
    internal void SyncHub(){
        if(hubSync||HubSwitches.Count!=27)return;
        hubSync=true;
        try{
            foreach(var (key,toggle) in HubSwitches){
                bool enabled=(bool)typeof(WidgetSettings).GetProperty("Studio"+key)!.GetValue(_settings)!;
                toggle.IsChecked=enabled;hubRows[key].Visibility=enabled?Visibility.Visible:Visibility.Collapsed;
            }
            foreach(var action in syncHubInputs)action();
            if(_settings.StudioDesigner)PaintEditor();
        }finally{hubSync=false;}
    }
    void ConfigureHubRow(string key,StackPanel row){
        var buttons=new WrapPanel();row.Children.Add(buttons);
        void Act(string title,string code)=>buttons.Children.Add(HubButton(title,()=>{
            if(Owner is MainWindow player)ShowHubResult(player,code,row);
        }));
        void Input(string label,int width,Func<string> get,Action<string> set){
            var t=HubInput(get(),width,v=>{set(v);if(Owner is MainWindow p)p.HubSave();},label);
            t.ToolTip=label;t.LostKeyboardFocus+=(_,_)=>t.Text=get();buttons.Children.Add(t);syncHubInputs.Add(()=>{if(!t.IsKeyboardFocused)t.Text=get();});
        }
        switch(key){
            case "Mark":Act(Ui.T("记下此刻"),"mark");Act(Ui.T("本曲书签"),"marks");break;
            case "Loop":Act(Ui.T("设起点 A"),"a");Act(Ui.T("设终点 B"),"b");Act(Ui.T("取消循环"),"end");break;
            case "Favorite":Act(Ui.T("收藏当前句"),"star");Act(Ui.T("我的收藏"),"stars");break;
            case "Card":Act(Ui.T("保存当前句为图片"),"card");break;
            case "Language":
                var combo=new ComboBox{Width=245,ItemsSource=new[]{Ui.T("原文 + 翻译"),Ui.T("原文 + 罗马音"),Ui.T("翻译优先"),Ui.T("罗马音优先"),Ui.T("原文 + 翻译 + 罗马音")}};
                combo.SelectionChanged+=(_,_)=>{if(!hubSync&&combo.SelectedIndex>=0){_settings.Priority=combo.SelectedIndex;Notify();(Owner as MainWindow)?.HubChanged("Language");}};
                buttons.Children.Add(combo);syncHubInputs.Add(()=>combo.SelectedIndex=_settings.Priority);break;
            case "Review":Act(Ui.T("上一句"),"back");Act(Ui.T("下一句"),"forward");Act(Ui.T("回到当前"),"live");break;
            case "Meeting":Input(Ui.T("进程名，用逗号分隔"),360,()=>_settings.MeetingApps,v=>_settings.MeetingApps=v);break;
            case "Phones":
                var resume=new CheckBox{Content=Ui.T("重新连接后自动继续"),Margin=new Thickness(2,8,0,2)};
                resume.SetResourceReference(ForegroundProperty,"Ink");
                resume.Click+=(_,_)=>{_settings.ResumePhones=resume.IsChecked==true;Notify();};
                buttons.Children.Add(resume);syncHubInputs.Add(()=>resume.IsChecked=_settings.ResumePhones);break;
            case "Timer":Input(Ui.T("分钟（1–720）"),70,()=>_settings.SleepMinutes.ToString(),v=>_settings.SleepMinutes=int.TryParse(v,out int n)?Math.Clamp(n,1,720):30);
                Act(Ui.T("分钟后暂停"),"timer");Act(Ui.T("查看剩余"),"remaining");Act(Ui.T("取消"),"cancel");break;
            case "Diary":Act(Ui.T("查看听歌日历"),"diary");Act(Ui.T("清空日历"),"clearDiary");break;
            case "Year":Act(Ui.T("生成今年报告"),"year");Act(Ui.T("上一年"),"lastYear");Act(Ui.T("清空报告"),"clearYear");break;
            case "Schedule":
                Input(Ui.T("白天 HH:mm"),62,()=>_settings.LightAt,v=>_settings.LightAt=v);Act(Ui.T("保存日间外观"),"day");
                Input(Ui.T("夜晚 HH:mm"),62,()=>_settings.DarkAt,v=>_settings.DarkAt=v);Act(Ui.T("保存夜间外观"),"night");break;
            case "Designer":BuildEditor(row);break;
            case "Extensions":Act(Ui.T("打开扩展示例目录"),"sdk");Act(Ui.T("重新读取"),"reload");break;
            case "Remember":Act(Ui.T("保存当前歌曲"),"remember");Act(Ui.T("恢复本曲"),"restore");Act(Ui.T("忘记本曲"),"forget");break;
        }
    }
    internal void ShowHubResult(MainWindow player,string code,StackPanel row){
        foreach(var old in row.Children.OfType<StackPanel>().Where(p=>Equals(p.Tag,"report")).ToArray())row.Children.Remove(old);
        var report=new StackPanel{Tag="report"};row.Children.Add(report);
        void Line(string text)=>report.Children.Add(HubText(text));
        try{player.HubAction(code,Line,(name,act)=>report.Children.Add(HubButton(name,act)),()=>{report.Children.Clear();report.BringIntoView();});}
        catch(Exception ex){Line(Ui.T("未完成 · ")+Ui.Error(ex));}
    }
}

