using System.Windows;
using System.Windows.Media;
using System.Windows.Controls;
using System.Globalization;
namespace Lume;

public partial class SettingsWindow
{
    int? ChooseTone(int initial)
    {
        initial &= 0xffffff;
        var panel=new StackPanel{Margin=new Thickness(24)};
        var dialog=new Window{Owner=this,Title=Ui.T("选择颜色"),WindowStartupLocation=WindowStartupLocation.CenterOwner,
            ResizeMode=ResizeMode.NoResize,Width=396,SizeToContent=SizeToContent.Height,ShowInTaskbar=false,
            Background=(Brush)FindResource("DropPanel"),Foreground=(Brush)FindResource("Ink"),Content=panel};
        dialog.Resources=Resources;
        var sample=new Border{Height=82,CornerRadius=new CornerRadius(13),BorderBrush=(Brush)FindResource("LineInk"),BorderThickness=new Thickness(1)};
        panel.Children.Add(sample);
        var input=new TextBox{Text=$"#{initial:X6}",FontSize=18,Padding=new Thickness(10,6,10,6),MaxLength=7,
            Margin=new Thickness(0,12,0,8),HorizontalContentAlignment=HorizontalAlignment.Center};
        var field=new Border{CornerRadius=new CornerRadius(10),Background=(Brush)FindResource("TrackInk"),Margin=input.Margin,Child=input};
        input.Margin=new Thickness(0);input.Background=Brushes.Transparent;input.BorderThickness=new Thickness(0);
        input.Foreground=dialog.Foreground;input.CaretBrush=dialog.Foreground;panel.Children.Add(field);
        var sliders=new Slider[3];
        var numbers=new TextBlock[3];
        var save=new Button{Content=Ui.T("确定"),IsDefault=true};
        int? result=null;
        bool busy=false;
        int value=initial;
        void Sync(int rgb,bool edit=false)
        {
            busy=true;value=rgb;
            try{
                sample.Background=new SolidColorBrush(Color.FromRgb((byte)(rgb>>16),(byte)(rgb>>8),(byte)rgb));
                if(!edit)input.Text=$"#{rgb:X6}";
                for(int i=0;i<3;i++){
                    int v=rgb>>(16-i*8)&255;
                    sliders[i].Value=v;numbers[i].Text=v.ToString();
                }
                save.IsEnabled=true;
            }finally{busy=false;}
        }
        for(int i=0;i<3;i++){
            var row=new DockPanel{Margin=new Thickness(0,6,0,6)};
            panel.Children.Add(row);
            row.Children.Add(new TextBlock{Text="RGB"[i].ToString(),Width=28});
            var number=numbers[i]=new TextBlock{Width=36,TextAlignment=TextAlignment.Right};
            DockPanel.SetDock(number,Dock.Right);row.Children.Add(number);
            var slider=sliders[i]=new Slider{Maximum=255,TickFrequency=1,IsSnapToTickEnabled=true,Style=(Style)FindResource("LumeSlider")};
            System.Windows.Automation.AutomationProperties.SetName(slider,"RGB"[i].ToString());
            row.Children.Add(slider);
            slider.ValueChanged+=(_,_)=>{if(!busy)Sync(((int)sliders[0].Value<<16)|((int)sliders[1].Value<<8)|(int)sliders[2].Value);};
        }
        input.TextChanged+=(_,_)=>{
            if(busy)return;
            var hex=input.Text.Trim();
            if(hex.StartsWith('#'))hex=hex[1..];
            if(hex.Length==6&&int.TryParse(hex,NumberStyles.AllowHexSpecifier,null,out int rgb))Sync(rgb,true);
            else save.IsEnabled=false;
        };
        var swatches=new WrapPanel{Margin=new Thickness(0,10,0,16)};
        panel.Children.Add(swatches);
        foreach(int rgb in new[]{initial,(Owner as MainWindow)?.DiscTone??initial,0xEF895E,0xD993B3,0xA395E8,0x79BDDB,0x49AE98,0x232321,0xFFFFFF}){
            var chip=new Button{Width=31,Height=33,Margin=new Thickness(2),Padding=new Thickness(0),BorderThickness=new Thickness(0),
                Background=Brushes.Transparent,ToolTip=$"#{rgb:X6}",Content=new System.Windows.Shapes.Ellipse{Width=27,Height=27,
                Fill=new SolidColorBrush(Color.FromRgb((byte)(rgb>>16),(byte)(rgb>>8),(byte)rgb))}};
            System.Windows.Automation.AutomationProperties.SetName(chip,$"#{rgb:X6}");
            chip.Click+=(_,_)=>Sync(rgb);swatches.Children.Add(chip);
        }
        var actions=new StackPanel{Orientation=Orientation.Horizontal,HorizontalAlignment=HorizontalAlignment.Right};
        panel.Children.Add(actions);
        foreach(var b in new[]{new Button{Content=Ui.T("取消"),IsCancel=true},save}){
            b.Style=(Style)FindResource("GhostButton");b.MinWidth=90;b.Height=36;
            if(b==save){b.Background=(Brush)FindResource("Accent");b.Foreground=(Brush)FindResource("OnAccent");}actions.Children.Add(b);
        }
        save.Click+=(_,_)=>{result=value;dialog.DialogResult=true;};
        Sync(initial);dialog.ShowDialog();return result;
    }
    internal void UpdateToneField()
    {
        if(TintHex==null)return;
        bool auto=_settings.FollowDiscTint;
        int rgb=auto?(Owner as MainWindow)?.DiscTone??_settings.TintColor:_settings.TintColor;
        if(auto||!TintHex.IsKeyboardFocused)TintHex.Text=$"#{rgb:X6}";
        TintHex.IsReadOnly=auto;ApplyManualTint.IsEnabled=!auto;
        TintChip.Background=new SolidColorBrush(Color.FromRgb((byte)(rgb>>16),(byte)(rgb>>8),(byte)rgb));
    }
}
public partial class MainWindow
{
    internal int? DiscTone=>CoverImage.Source!=null?(_coverPalette.Accent.R<<16)|(_coverPalette.Accent.G<<8)|_coverPalette.Accent.B:null;
    private int lastWash=-1;
    void RefreshTone()
    {
        int c=_settings.FollowDiscTint?DiscTone??_settings.TintColor:_settings.TintColor;
        int key=c|(_settings.TintAmount<<24);
        if(lastWash==key)return;
        lastWash=key;
        var next=Color.FromArgb((byte)(_settings.TintAmount*2.55),(byte)(c>>16),(byte)(c>>8),(byte)c);
        var brush=new SolidColorBrush(next);
        if(_settings.TintAmount>0&&_motionEnabled&&!_settings.PowerLimited&&ColorWash.Background is SolidColorBrush old)
            brush.BeginAnimation(SolidColorBrush.ColorProperty,new System.Windows.Media.Animation.ColorAnimation(old.Color,next,TimeSpan.FromMilliseconds(340)));
        ColorWash.Background=brush;
        if(_settings.FollowDiscTint)_settingsWindow?.UpdateToneField();
    }
}
