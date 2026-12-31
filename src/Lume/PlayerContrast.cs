using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Animation;
using Lume.Controls;
using Lume.Interop;

namespace Lume;

public partial class MainWindow
{
    private bool _localControls;
    private readonly TitleContrast _titleMap=new(),_artistMap=new(),_firstMap=new(),_repeatMap=new();
    private void UpdateTitleInk(bool scrollOnly=false)
    {
        if(!_localControls)return;
        bool motion=_motionEnabled && !_settings.PowerLimited;
        double left=Canvas.GetLeft(TitleText);
        if(!scrollOnly)
        {
            _titleMap.Update(TitleText,null,_backgroundInk,left,GlassWidth,left,left+TitleText.Width,false,motion);
            double artist=Canvas.GetLeft(ArtistText);
            _artistMap.Update(ArtistText,null,_backgroundInk,artist,GlassWidth,artist,artist+ArtistText.Width,true,motion,false,_titleMap);
        }
        if(TitleViewport.Visibility!=Visibility.Visible)return;
        double origin=Canvas.GetLeft(TitleViewport),end=origin+TitleViewport.Width;
        double pos=origin+TitleShift.X;
        _firstMap.Update(TitleFirst,SoftFirst,_backgroundInk,pos,GlassWidth,origin,end,false,motion,scrollOnly,_titleMap);
        _repeatMap.Update(TitleRepeat,SoftRepeat,_backgroundInk,pos+Canvas.GetLeft(TitleRepeat),GlassWidth,origin,end,false,motion,scrollOnly,_titleMap);
    }
    private readonly Dictionary<Control,(SolidColorBrush brush,bool dark)> _buttonColors=new();
    private readonly Dictionary<TextBlock,(SolidColorBrush brush,bool dark)> _timeColors=new();

    private void UpdateLocalControls(bool auto)
    {
        if(!auto)
        {
            if(!_localControls)return;
            _localControls=false;
            _titleMap.Clear(TitleText);
            _artistMap.Clear(ArtistText);
            _firstMap.Clear(TitleFirst,SoftFirst);
            _repeatMap.Clear(TitleRepeat,SoftRepeat);
            foreach(var button in _buttonColors.Keys)
            {
                button.Foreground=button==PlayButton?_inkBrush:_inkSecondaryBrush;
                if(button is IconButton icon)icon.IsLightInk=_resolvedLightInk;
            }
            _buttonColors.Clear();
            _timeColors.Clear();
            DurationText.Foreground=ElapsedText.Foreground=_inkSecondaryBrush;
            ProgressBar.SetContrast(null);
            UpdateAlbumInk();
            return;
        }
        _localControls=true;
        UpdateTitleInk();
        bool DarkAt(double x,bool? previous)=>BackgroundInk.Choose(
            _backgroundInk.At(x/GlassWidth,6/GlassWidth),previous);
        void SetColor(SolidColorBrush brush,bool dark)
        {
            var color=dark?Color.FromRgb(24,38,57):Color.FromRgb(249,251,255);
            var from=brush.Color;
            brush.Color=color;
            brush.BeginAnimation(SolidColorBrush.ColorProperty,_motionEnabled && !_settings.PowerLimited && _sampledPlayer
                ?new ColorAnimation(from,color,TimeSpan.FromMilliseconds(110)){FillBehavior=FillBehavior.Stop}:null);
        }
        void ButtonInk(Control item,double x)
        {
            bool known=_buttonColors.TryGetValue(item,out var state);
            bool dark=DarkAt(x,known?state.dark:null);
            if(known && dark==state.dark)return;
            var brush=state.brush??new SolidColorBrush(((SolidColorBrush)item.Foreground).Color);
            SetColor(brush,dark);
            _buttonColors[item]=(brush,dark);
            item.Foreground=brush;
            if(item is IconButton icon)icon.IsLightInk=dark;
        }
        void TimeInk(TextBlock item,double x)
        {
            bool known=_timeColors.TryGetValue(item,out var state);
            bool dark=DarkAt(x,known?state.dark:null);
            if(known && dark==state.dark)return;
            var brush=state.brush??new SolidColorBrush(_inkSecondaryBrush.Color);
            SetColor(brush,dark);
            _timeColors[item]=(brush,dark);
            item.Foreground=brush;
        }
        bool old=PlayButton.IsLightInk;
        ButtonInk(PrevButton,Canvas.GetLeft(PrevButton)+13);
        ButtonInk(PlayButton,Canvas.GetLeft(PlayButton)+15);
        ButtonInk(NextButton,Canvas.GetLeft(NextButton)+13);
        ButtonInk(StageButton,Canvas.GetLeft(Toolbar)+12);
        ButtonInk(FoldButton,Canvas.GetLeft(Toolbar)+36);
        ButtonInk(SettingsButton,Canvas.GetLeft(Toolbar)+60);
        TimeInk(ElapsedText,Canvas.GetLeft(ElapsedText)+10);
        TimeInk(DurationText,Canvas.GetLeft(DurationText)+DurationText.Width-10);
        if(old!=PlayButton.IsLightInk)UpdateAlbumInk();

        double start=Canvas.GetLeft(ProgressBar)+5;
        double length=ProgressBar.Width-10;
        if(length<=0 || !double.IsFinite(start+length))return;
        const int count=32;
        uint mask=0;
        for(int i=0;i<count;i++)
        {
            double x=start+length*(i+.5)/count;
            if(DarkAt(x,ProgressBar.DarkAt(i)))mask|=1u<<i;
        }
        ProgressBar.SetContrast(mask);
    }
}
