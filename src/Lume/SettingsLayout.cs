using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;

namespace Lume;

public partial class SettingsWindow
{
    readonly int[][] groups = [[15],[0,1],[8],[7],[2,5,4,3],[10,17],[12,14],[6,11],[9]];
    readonly Dictionary<Border,RadioButton> hubCategories = new();

    void SelectSection(object sender,RoutedEventArgs e)
    {
        int index=Array.IndexOf(SideMenu.Children.OfType<RadioButton>().ToArray(),sender);
        if(!groups[index].Contains(_page))((RadioButton)FindName("Nav"+groups[index][0])).IsChecked=true;
    }

    void ShowSection(int page)
    {
        int index=Array.FindIndex(groups,g=>g.Contains(page));
        var section=SideMenu.Children.OfType<RadioButton>().ElementAt(index);
        section.IsChecked=true;
        PageTitle.Text=(string)section.Content;
        var group=groups[index];
        foreach(RadioButton tab in Navigation.Children)
            tab.Visibility=group.Contains(int.Parse(tab.Name[3..]))?Visibility.Visible:Visibility.Collapsed;
        TabStrip.Visibility=group.Length>1?Visibility.Visible:Visibility.Collapsed;
        section.BringIntoView();
        ResetButton.Visibility=page==9?Visibility.Visible:Visibility.Collapsed;
        AutoNote.Visibility=page is 9 or 11 or 13?Visibility.Collapsed:Visibility.Visible;
        SidebarSong.Visibility=page==15?Visibility.Collapsed:Visibility.Visible;
        if(page==15)SyncQuick();
    }

    void SyncQuick()
    {
        QuickTop.IsChecked=_settings.Topmost;
        QuickLock.IsChecked=_settings.Locked;
        QuickStart.IsChecked=_settings.RunAtStartup;
    }

    void QuickToggle(object sender,RoutedEventArgs e)
    {
        if(Owner is MainWindow player)
        {
            if(sender==QuickTop)player.ToggleTopmost();
            if(sender==QuickLock)player.ToggleLocked();
            if(sender==QuickStart)player.ToggleStartup();
        }
        SyncQuick();
    }

    void QuickLayout(object sender,RoutedEventArgs e)
        => ((RadioButton)FindName((string)((RadioButton)sender).Tag)).IsChecked=true;

    void QuickLink(object sender,RoutedEventArgs e)
        => ((RadioButton)FindName("Nav"+((Button)sender).Tag)).IsChecked=true;

    internal void RevealSetting(FrameworkElement item)
    {
        for(FrameworkElement? p=item;p!=null;p=LogicalTreeHelper.GetParent(p) as FrameworkElement)
        {
            if(p is Expander exp){exp.ApplyTemplate();exp.IsExpanded=true;SetDetail(exp,false);}
            if(p is Border b && hubCategories.TryGetValue(b,out var radio))radio.IsChecked=true;
        }
    }

    void OrganizeSections()
    {
        // Reuse the existing controls, bindings and validation when regrouping settings.
        void MovePair(StackPanel from,string title,StackPanel to,int at=-1,string? rename=null)
        {
            var label=from.Children.OfType<TextBlock>().First(t=>t.Text==title);
            var card=from.Children[from.Children.IndexOf(label)+1];
            from.Children.Remove(label);
            from.Children.Remove(card);
            if(rename!=null)label.Text=rename;
            if(at<0)at=to.Children.Count;
            to.Children.Insert(at,label);
            to.Children.Insert(at+1,card);
        }
        MovePair(Page12,"轮廓与模糊",Page0);
        MovePair(Page12,"唱片与交互",Page7);
        MovePair(Page12,"歌词",Page2,rename:"更多歌词选项");
        MovePair(Page12,"性能与分屏",Page6);
        MovePair(Page5,"显示与位置",Page5,0);
        MovePair(Page6,"流畅度",Page6,0);
        var motion=(StackPanel)((Border)Page3.Children[^1]).Child;
        void Split(CheckBox start,string title)
        {
            var panel=new StackPanel();
            int at=motion.Children.IndexOf((UIElement)start.Parent);
            if(at<0)return;
            while(at<motion.Children.Count)
            {
                var row=motion.Children[at];
                motion.Children.RemoveAt(at);
                panel.Children.Add(row);
            }
            Page3.Children.Add(new TextBlock{Text=title,Style=(Style)FindResource("SectionLabel")});
            Page3.Children.Add(new Border{Style=(Style)FindResource("Card"),Child=panel});
        }
        Split(WordSweepSwitch,Ui.T("逐字染色与光晕"));
        motion=(StackPanel)((Border)Page3.Children[^1]).Child;
        Split(TimingConfidenceSwitch,Ui.T("节奏提示与景深"));

        foreach(var page in new[]{Page0,Page1,Page2,Page3,Page4,Page5,Page6,Page7,Page8,Page10,Page12})
        {
            var labels=page.Children.OfType<TextBlock>().ToArray();
            foreach(var label in labels)
            {
                if(label==labels[0] && page!=Page7 && page!=Page8)continue;
                int at=page.Children.IndexOf(label);
                if(page.Children[at+1] is not Border card)continue;
                var hint=string.Join("  ·  ",Descendants(card).OfType<TextBlock>()
                    .Select(t=>t.Text).Where(t=>t.Length is >=2 and <=10 && t!=label.Text && t[0]>='\u4e00' && t[0]<='\u9fff').Distinct().Take(2));
                page.Children.RemoveRange(at,2);
                label.Margin=new Thickness(0);
                label.FontSize=14;
                label.SetResourceReference(ForegroundProperty,"Ink");
                if(at>0 && page.Children[at-1] is Border prior && prior.Margin.Bottom<6)prior.Margin=new Thickness(prior.Margin.Left,prior.Margin.Top,prior.Margin.Right,9);
                var detail=new Expander{Header=label,Content=card,Tag=hint,Style=(Style)FindResource("DetailGroup")};
                detail.Expanded+=AnimateDetail;
                detail.Collapsed+=AnimateDetail;
                detail.Loaded+=(_,_)=>SetDetail(detail,false);
                page.Children.Insert(at,detail);
            }
        }
        var editor=new Button{Content=Ui.T("可视化布局   ›"),Style=(Style)FindResource("GhostButton"),Margin=new Thickness(0,0,0,10)};
        editor.Click+=(_,_)=>{
            Nav14.IsChecked=true;
            var target=HubSwitches["Designer"];
            RevealSetting(target);
            Dispatcher.InvokeAsync(()=>target.BringIntoView(),System.Windows.Threading.DispatcherPriority.Loaded);
        };
        Page10.Children.Insert(0,editor);
    }
}
