using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Diagnostics;
using System.Text.Json;
using Lume.Services;
namespace Lume;

public partial class SettingsWindow
{
    bool syncingTools;
    static readonly string[] Switches="FollowDiscTint RoomLight ContinuousCorners AutoFrost HandSpin NowToast FourWays Minimal DiscMenu EditLines TaskAvoid LightFlow FocusDepth RankLyrics StillFrame ScreenProfiles AutoScenes SearchTools Snapshots TrayPanel Welcome".Split();
    private void SyncTools(){
        if(FindHost==null||syncingTools)return;
        syncingTools=true;
        try{
            foreach(var key in Switches)
                ((CheckBox)FindName(key+"Opt")).IsChecked=(bool)typeof(WidgetSettings).GetProperty(key)!.GetValue(_settings)!;
            FindHost.Visibility=_settings.SearchTools?Visibility.Visible:Visibility.Collapsed;
            if(!_settings.SearchTools)FindText.Clear();
            CueHost.Visibility=_settings.EditLines?Visibility.Visible:Visibility.Collapsed;
            UpdateToneField();ShowPreviousBuild();
            foreach(var bar in new[]{TitleScaleBar,TintAmountBar,RingWidthBar,MotionSpeedBar}){
                string key=(string)bar.Tag;
                bar.Value=Convert.ToDouble(typeof(WidgetSettings).GetProperty(key)!.GetValue(_settings));
                ((TextBlock)FindName(key+"Display")).Text=bar.Value.ToString("0.#")+(key=="RingWidth"?" px":"%");
            }
        }finally{syncingTools=false;}
    }
    void NewOption(object sender,RoutedEventArgs args){
        if(_loading||syncingTools||sender is not CheckBox {Tag:string name} box)return;
        typeof(WidgetSettings).GetProperty(name)!.SetValue(_settings,box.IsChecked==true);
        if(name=="FollowDiscTint")UpdateToneField();
        if(name=="PreviousRelease")ShowPreviousBuild();
        Notify();
        if(Owner is MainWindow player){
            if(name=="EditLines"){player.ApplyEdits();if(_settings.EditLines)Nav2.IsChecked=true;}
            if(name=="RankLyrics")player.ReloadLyricsForTest();
        }
    }
    void ThemeNumber(object sender,RoutedPropertyChangedEventArgs<double> e){
        if(_loading||syncingTools||!IsInitialized||sender is not Slider {Tag:string key})return;
        var property=typeof(WidgetSettings).GetProperty(key)!;
        property.SetValue(_settings,Convert.ChangeType(e.NewValue,property.PropertyType));Notify();
    }
    static IEnumerable<FrameworkElement> Descendants(FrameworkElement root){
        foreach(var node in LogicalTreeHelper.GetChildren(root).OfType<FrameworkElement>()){
            yield return node;
            foreach(var child in Descendants(node))yield return child;
        }
    }
    static readonly Dictionary<string,string> Terms=new(){
        ["SmartCloudSwitch"]="智能精确同步 网易云同步 网易云音乐 进度不动 进度不准 精确同步 SMTC cloudmusic",
        ["PointerGlowSwitch"]="指针泛光 鼠标泛光 光晕 指针高光 悬停 鼠标发光",
        ["DiscGlowStrengthBar"]="唱片泛光强度 封面光晕 专辑柔光",
        ["KeyGlowStrengthBar"]="播放键泛光强度 暂停键发光",
        ["KeyPlay"]="快捷键 热键 播放暂停 键盘",
        ["DesktopFamilyBox"]="桌面歌词字体 字体 字型",
        ["DockFamilyBox"]="任务栏歌词字体 状态栏 底部歌词",
        ["HideProgressBarSwitch"]="隐藏进度条 时间轴 拖动进度",
        ["ConfigInput"]="配置码 分享 导入 导出 复制配置 参数",
        ["QuickTop"]="始终置顶 顶层 悬浮",
        ["QuickStart"]="开机启动 自启动",
        ["QuickLock"]="锁定位置 固定位置"
    };
    static string Compact(string text)=>string.Concat(text.Where(c=>!char.IsWhiteSpace(c)&&!"·、／与和".Contains(c))).ToLowerInvariant();
    void JumpHome(object sender,RoutedEventArgs e){
        if(sender is Button {Tag:string key} && FindName(key) is FrameworkElement item)
            for(int i=0;i<Pages.Children.Count;i++)
                if(Descendants((FrameworkElement)Pages.Children[i]).Contains(item)){Locate(i,item);return;}
    }
    void Locate(int index,FrameworkElement item){
        FindText.Clear();
        ((RadioButton)FindName("Nav"+index)).IsChecked=true;
        RevealSetting(item);
        Dispatcher.InvokeAsync(()=>{
            UpdateLayout();
            var target=item;
            while(!target.IsVisible && target.Parent is FrameworkElement parent){
                var owner=System.Windows.Data.BindingOperations.GetBinding(target,IsEnabledProperty)?.ElementName;
                if(owner!=null && FindName(owner) is FrameworkElement feature){target=feature;break;}
                target=parent;
            }
            if(!target.IsVisible)return;
            target.BringIntoView();
            if(target is TextBox input)input.Focus();
            else if(target.Focusable)target.Focus();
            if(SystemParameters.ClientAreaAnimation && !_settings.PowerLimited)
                target.BeginAnimation(OpacityProperty,new DoubleAnimation(.32,1,TimeSpan.FromMilliseconds(520)){FillBehavior=FillBehavior.Stop});
        },System.Windows.Threading.DispatcherPriority.Loaded);
    }
    void ClearResults(object sender,RoutedEventArgs e)=>FindText.Clear();
    void SearchChanged(object sender,TextChangedEventArgs args){
        if(Found==null)return;
        Found.Children.Clear();
        string q=Compact(FindText.Text);
        FindHint.Visibility=q.Length==0?Visibility.Visible:Visibility.Collapsed;
        Matches.Visibility=q.Length==0?Visibility.Collapsed:Visibility.Visible;
        SectionContent.Visibility=q.Length==0?Visibility.Visible:Visibility.Collapsed;
        PageTitle.Text=q.Length==0?SideMenu.Children.OfType<RadioButton>().FirstOrDefault(x=>x.IsChecked==true)?.Content?.ToString()??Ui.T("概览"):Ui.T("搜索结果");
        if(q.Length==0)return;
        Matches.ScrollToTop();
        var hits=new List<(int rank,int page,string label,string path,FrameworkElement target)>();
        foreach(var nav in Navigation.Children.OfType<RadioButton>()){
            int index=int.Parse(nav.Name[3..]);
            var page=(FrameworkElement)Pages.Children[index];
            var section=SideMenu.Children.OfType<RadioButton>().ElementAt(Array.FindIndex(groups,g=>g.Contains(index)));
            string path=section.Content+(Equals(section.Content,nav.Content)?"":"  ›  "+nav.Content);
            foreach(var item in Descendants(page).Prepend(nav)){
                if(item is Button {Tag:string key} && Terms.ContainsKey(key))continue;
                if(item is TextBlock && item.Parent is Grid row && row.Children.OfType<CheckBox>().Any(c=>Terms.ContainsKey(c.Name)))continue;
                string alias=Terms.GetValueOrDefault(item.Name,"");
                string label=!Ui.IsEnglish && alias.Length>0?alias.Split(' ')[0]:item switch{
                    TextBlock txt=>txt.Text,ContentControl {Content:string text}=>text,
                    _=>System.Windows.Automation.AutomationProperties.GetName(item)};
                if(string.IsNullOrWhiteSpace(label)||label.Length>65||label.Contains("FD3."))continue;
                if(label.StartsWith("泛光") || label is "跟随低音律动" or "律动幅度"){
                    for(FrameworkElement? p=item;p!=null;p=p.Parent as FrameworkElement){
                        var option=System.Windows.Data.BindingOperations.GetBinding(p,IsEnabledProperty)?.ElementName;
                        if(option=="AmbientLightSwitch"){label="唱片"+label;break;}
                        if(option=="PlayGlowSwitch"){label="播放键"+label;break;}
                    }
                }
                label=Ui.T(label);
                string name=Compact(label),tags=Compact(alias+" "+Ui.T(alias));
                int rank=name==q?0:name.StartsWith(q)?1:name.Contains(q)?2:tags.Contains(q)?3:
                    q.Length>=3 && Compact(path+label).Contains(q)?4:9;
                if(rank==9)continue;
                var target=item==nav?page:item;
                hits.Add((rank,index,label,path,target));
            }
        }
        var sorted=hits.OrderBy(h=>h.rank).ThenBy(h=>h.label.Length).DistinctBy(h=>(h.page,Compact(h.label))).ToArray();
        FoundCount.Text=(Ui.IsEnglish?$"“{FindText.Text.Trim()}” · {sorted.Length} results":$"“{FindText.Text.Trim()}”    ·    找到 {sorted.Length} 项");
        FoundCount.TextTrimming=TextTrimming.CharacterEllipsis;
        foreach(var group in sorted.GroupBy(h=>h.page)){
            var side=SideMenu.Children.OfType<RadioButton>().ElementAt(Array.FindIndex(groups,g=>g.Contains(group.Key)));
            bool first=true;
            foreach(var h in group){
                var content=new Grid();
                content.ColumnDefinitions.Add(new ColumnDefinition{Width=new GridLength(44)});
                content.ColumnDefinitions.Add(new ColumnDefinition());
                content.ColumnDefinitions.Add(new ColumnDefinition{Width=new GridLength(26)});
                var icon=new TextBlock{Text=(string)side.Tag,FontFamily=new FontFamily("Segoe Fluent Icons, Segoe MDL2 Assets"),FontSize=17,VerticalAlignment=VerticalAlignment.Center,HorizontalAlignment=HorizontalAlignment.Center};
                icon.SetResourceReference(ForegroundProperty,"Accent");
                var tile=new Border{CornerRadius=new CornerRadius(10),Width=35,Height=35,HorizontalAlignment=HorizontalAlignment.Left,Child=icon};
                tile.SetResourceReference(BackgroundProperty,"SelectInk");content.Children.Add(tile);
                var labels=new StackPanel{VerticalAlignment=VerticalAlignment.Center,Margin=new Thickness(6,0,12,0)};
                var main=new TextBlock{Text=h.label,FontSize=14,FontWeight=FontWeights.SemiBold,TextTrimming=TextTrimming.CharacterEllipsis};
                var sub=new TextBlock{Text=h.path,Margin=new Thickness(0,3,0,0),FontSize=12};
                main.SetResourceReference(ForegroundProperty,"Ink");sub.SetResourceReference(ForegroundProperty,"Muted");
                labels.Children.Add(main);labels.Children.Add(sub);Grid.SetColumn(labels,1);content.Children.Add(labels);
                var tip=new TextBlock{Text="\uE76C",FontSize=12,FontFamily=icon.FontFamily,VerticalAlignment=VerticalAlignment.Center};
                Grid.SetColumn(tip,2);content.Children.Add(tip);
                var hit=new Button{Style=(Style)FindResource("GhostButton"),Content=content,Height=68,Padding=new Thickness(18,0,6,0),Margin=new Thickness(0,first?6:0,0,4),HorizontalContentAlignment=HorizontalAlignment.Stretch};
                hit.SetResourceReference(BackgroundProperty,"Plate");first=false;
                System.Windows.Automation.AutomationProperties.SetName(hit,h.label+" "+h.path);
                hit.Click+=(_,_)=>Locate(h.page,h.target);
                Found.Children.Add(hit);
            }
        }
        if(Found.Children.Count==0)Found.Children.Add(new TextBlock{Text=Ui.T("没有匹配的功能，试试「泛光」「快捷键」或「网易云」。"),Foreground=(Brush)FindResource("Muted"),Margin=new Thickness(12)});
    }
    void RefreshSlots(){
        SlotList.Children.Clear();
        foreach(string key in _settings.PresetSlots.Keys.Where(k=>k.StartsWith("user/"))){
            var btn=new Button{Content=key[5..],Style=(Style)FindResource("GhostButton")};
            btn.Click+=(_,_)=>SlotName.Text=key[5..];SlotList.Children.Add(btn);
        }
        SlotNote.Text=Ui.T("已设置场景  ")+string.Join(" · ",_settings.PresetSlots.Keys.Where(k=>k.StartsWith("scene")).Select(k=>Ui.T(k[5..])));
    }
    internal void ShowGuide(){
        Nav12.IsChecked=true;RevealSetting(GuideNote);
        static bool Alive(string name){
            var list=Process.GetProcessesByName(name);
            foreach(var p in list)p.Dispose();return list.Length!=0;
        }
        GuideNote.Text=$"{Ui.T("网易云 ")}{(Alive("cloudmusic")?Ui.T("运行中"):Ui.T("未运行"))}{Ui.T("　QQ 音乐 ")}{(Alive("QQMusic")?Ui.T("运行中"):Ui.T("未运行"))}\n"+
        (Owner is MainWindow player?player.LyricInfo():Ui.T("未连接播放器"))+
        $"{Ui.T("\n联网歌词")}{(_settings.LyricsOnline?Ui.T("已开启"):Ui.T("已关闭"))}{Ui.T("。在播放器中打开 SMTC，播放一首歌后可在「歌词与同步」查看时间精度。")}";
    }
    internal void ReloadScene(){LoadFromSettings();SyncTools();RefreshStudio();}
    async void ToolAction(object sender,RoutedEventArgs args){
        if(sender is not Button {Tag:string tag} button)return;
        try{
            switch(tag){
                case "guide":ShowGuide();return;
                case "rollback":await RevertOnce();return;
                case "pickTint":
                    if(ChooseTone(_settings.FollowDiscTint?(Owner as MainWindow)?.DiscTone??_settings.TintColor:_settings.TintColor) is int chosen){
                        _settings.TintColor=chosen;FollowDiscTintOpt.IsChecked=false;UpdateToneField();Notify();
                    }
                    return;
                case "clearTint":_settings.TintAmount=0;Notify();return;
                case "tint":
                    string val=TintHex.Text.Trim().TrimStart('#');
                    if(val.Length!=6||!int.TryParse(val,System.Globalization.NumberStyles.HexNumber,null,out int tint)){TintHex.Text=$"#{_settings.TintColor:X6}";return;}
                    if(!_settings.FollowDiscTint){_settings.TintColor=tint;UpdateToneField();Notify();}return;
                case "cue":case "focus":LoadCues();return;
                case "early":CueBar.Value-=50;return;
                case "late":CueBar.Value+=50;return;
                case "resetCue":case "applyCue":
                    if(Owner is MainWindow p && CueList.SelectedIndex>=0){
                        int i=CueList.SelectedIndex;
                        if(!p.SetCue(_cueDoc,i,tag=="resetCue"?0:(int)CueBar.Value)){CueNote.Text=Ui.T("曲目有变化或时间与相邻行冲突，请重新选择。");return;}
                        LoadCues(i);CueNote.Text=Ui.T("已保存到本机。");
                    }
                    return;
            }
            if(tag.StartsWith("scene")){
                if(_settings.PresetSlots.ContainsKey(tag) && MessageBox.Show(this,Ui.T("覆盖「")+Ui.T(tag[5..])+Ui.T("」的主题？"),Ui.T("场景"),MessageBoxButton.OKCancel)!=MessageBoxResult.OK)return;
                _settings.PresetSlots[tag]=JsonSerializer.Serialize(Skin.Read(_settings));
                if(Owner is MainWindow owner)owner.ResetScene();
                RefreshSlots();Notify();return;
            }
            if(!_settings.Snapshots){SlotNote.Text=Ui.T("本地快照已关闭。");return;}
            string key="user/"+SlotName.Text.Trim();
            if(key.Length<=5){SlotNote.Text=Ui.T("请先输入快照名称。");return;}
            var slots=_settings.PresetSlots;
            if(tag=="save"){
                if(!slots.ContainsKey(key)&&slots.Count>=24){SlotNote.Text=Ui.T("最多保存 20 个快照。");return;}
                if(slots.ContainsKey(key)&&MessageBox.Show(this,Ui.T("覆盖已有快照？"),"Foxdrop",MessageBoxButton.OKCancel)!=MessageBoxResult.OK)return;
                slots[key]=SettingsStore.Export(_settings);
            }else if(tag=="load"&&slots.TryGetValue(key,out var json)){
                var src=SettingsStore.Parse(json);
                foreach(var field in typeof(WidgetSettings).GetProperties()){
                    if(!field.CanWrite || field.Name is "CloudMusicPath" or "LyricsOnline" or "OnlineArtwork" or "CrashReports" or "BetaChannel" or "AnonymousStats" or "RunAtStartup" or "GuideSeen" or "Topmost" or "Left" or "Top" or "TransportKeys" or "PreviousRelease" or "PassKey" || field.PropertyType.IsClass&&field.PropertyType!=typeof(string))continue;
                    field.SetValue(_settings,field.GetValue(src));
                }
                LoadFromSettings();
            }else if(tag=="delete"&&slots.ContainsKey(key)){
                if(MessageBox.Show(this,Ui.T("移除所选快照？"),"Foxdrop",MessageBoxButton.OKCancel)!=MessageBoxResult.OK)return;
                slots.Remove(key);
            }else{SlotNote.Text=Ui.T("找不到此快照。");return;}
            RefreshSlots();Notify();
            SlotNote.Text=(tag=="save"?Ui.T("已保存"):tag=="load"?Ui.T("已恢复"):Ui.T("已移除"))+"「"+key[5..]+"」";
        }catch(Exception ex){MessageBox.Show(this,Ui.Error(ex),Ui.T("操作未完成"));}
    }
    LyricsDocument? _cueDoc;
    void LoadCues(int selected=-1){
        if(Owner is not MainWindow p || !_settings.EditLines)return;
        _cueDoc=p.CueSource;
        CueList.ItemsSource=_cueDoc?.Lines.Select((l,i)=>new{Label=$"{l.Time:mm\\:ss\\.fff}    {l.Text}"}).ToArray();
        if(_cueDoc==null||!_cueDoc.IsSynced||CueList.Items.Count==0){CueNote.Text=Ui.T("等待带时间的歌词");return;}
        CueList.SelectedIndex=Math.Clamp(selected>=0?selected:_cueDoc.SnapshotAt(p.LyricsPositionForTest).Index,0,CueList.Items.Count-1);
        CueList.ScrollIntoView(CueList.SelectedItem);
    }
    void CueSelect(object sender,SelectionChangedEventArgs e){
        if(CueList.SelectedIndex<0||Owner is not MainWindow p||CueBar==null)return;
        CueBar.Value=p.CueDelta(CueList.SelectedIndex);CueLabel();
    }
    void CueLabel(){if(CueNote!=null)CueNote.Text=$"{Ui.T("相对原始时间    ")}{CueBar.Value:+0;-0;0} ms";}
    void CueValue(object sender,RoutedPropertyChangedEventArgs<double> e)=>CueLabel();
}
