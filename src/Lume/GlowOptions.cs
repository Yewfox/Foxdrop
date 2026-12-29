using System.Windows;
using System.Windows.Media;
using System.Windows.Interop;
using System.Windows.Controls;

namespace Lume;

public partial class MainWindow
{
    readonly ScaleTransform _discGlowScale=new(),_keyGlowScale=new();
    Lume.Services.AccentPair _glowTone;
    static Lume.Services.AccentPair HaloColors(int custom,Lume.Services.AccentPair palette)
    {
        Color main=GlowTint(custom,palette.Accent);
        return new(main,custom<0?LerpColor(main,palette.Secondary,.62):main);
    }
    internal Border? _keyPulse;
    double _glowBass,_glowBase;
    static Color GlowTint(int rgb,Color original)=>rgb<0?original:Color.FromRgb((byte)(rgb>>16),(byte)(rgb>>8),(byte)rgb);
    bool WantsGlowBass=>
        (_settings.DiscGlowBass && _settings.AmbientLight && _settings.DiscGlowDepth>0 && _settings.DiscGlowStrength>0 && CoverImage.Source!=null) ||
        (_settings.KeyGlowBass && _settings.PlayGlow && _settings.KeyGlowDepth>0 && _settings.KeyGlowStrength>0);

    internal void FollowGlowBass(double lift,double dt)
    {
        bool active=WantsGlowBass;
        if(!active && _glowBass==0)return;
        double target=active?Math.Clamp(lift,0,1):0;
        double next=_glowBass+(target-_glowBass)*(1-Math.Exp(-dt/(target>_glowBass?34:165)));
        if(next<.001)next=0;
        if(Math.Abs(_glowBass-next)<.0008 && next!=0)return;
        if(next==_glowBass)return;
        _glowBass=next;
        ApplyGlowMotion();
    }

    void ApplyLightStyles()
    {
        static void Cache(FrameworkElement? surface,bool enable)
        {
            if(surface!=null && (surface.CacheMode!=null)!=enable)
                surface.CacheMode=enable ? new BitmapCache() : null;
        }
        Cache(PointerGlow,_settings.ReuseGraphics);
        ProgressBar.ReuseInk=_settings.ReuseGraphics;
        Cache(AmbientGlow,_settings.CacheDiscLight);
        Cache(_keyPulse,_settings.CacheKeyLight);
        ApplyPointerStyle();
    }

    internal void ApplyPointerStyle()
    {
        // A single broad horizontal falloff overlaps the album and transport lights.
        // Preserve a constant peak across the title, artist and timeline.
        double width=(_settings.WidePointerLight?Math.Max(440,GlassWidth*1.65):208)*(_settings.PointerWidth*.01);
        double height=208*(_settings.PointerHeight*.01);
        if(PointerGlow.Height!=height){
            PointerGlow.Height=height;
            Canvas.SetTop(PointerGlow,-height*.5);
        }
        double alpha=_settings.PointerStrength/300d;
        if(PointerField.Opacity!=alpha)PointerField.Opacity=alpha;
        if(PointerGlow.Width!=width){
            PointerGlow.Width=width;
            Canvas.SetLeft(PointerGlow,-width*.5);
        }
    }

    void ApplyGlowMotion()
    {
        static void Scale(ScaleTransform transform,double scale)
        {
            if(Math.Abs(transform.ScaleX-scale)>.0005)transform.ScaleX=transform.ScaleY=scale;
        }
        double disc=_settings.DiscGlowBass?_settings.DiscGlowDepth*.01*_glowBass:0;
        double key=_settings.KeyGlowBass?_settings.KeyGlowDepth*.01*_glowBass:0;
        Scale(_discGlowScale,_settings.DiscGlowRange*.01*(1+.25*disc));
        Scale(_keyGlowScale,_settings.KeyGlowRange*.01*(1+.24*key));
        double opacity=_settings.AmbientLight && CoverImage.Source!=null
            ?Math.Clamp((1-_fold)*Density*_settings.DiscGlowStrength*.005*(1+disc),0,1):0;
        if(Math.Abs(AmbientGlow.Opacity-opacity)>.0005 || (opacity==0 && AmbientGlow.Opacity!=0))AmbientGlow.Opacity=opacity;
        // Only composite the cached surface during bass pulses.
        double light=_settings.PlayGlow?Math.Min(245,_glowBase*_settings.KeyGlowStrength*.01*(1+.85*key))/255:0;
        if(!_settings.CacheKeyLight && !_settings.BlendChanges){
            _playSurface.Set(_glowTone,light*255);
            light=1;
        }
        if(_keyPulse!=null && (Math.Abs(_keyPulse.Opacity-light)>.0005 || light==0 && _keyPulse.Opacity!=0))
            _keyPulse.Opacity=light;
    }
}

public partial class SettingsWindow
{
    internal event Action? GlowPreview;
    void LoadGlowOptions()
    {
        WidePointerLightSwitch.IsChecked=_settings.WidePointerLight;
        CacheDiscLightSwitch.IsChecked=_settings.CacheDiscLight;
        CacheKeyLightSwitch.IsChecked=_settings.CacheKeyLight;
        AmbientLightSwitch.IsChecked=_settings.AmbientLight;
        PlayGlowSwitch.IsChecked=_settings.PlayGlow;
        DiscGlowBassSwitch.IsChecked=_settings.DiscGlowBass;
        KeyGlowBassSwitch.IsChecked=_settings.KeyGlowBass;
        PointerStrengthBar.Value=_settings.PointerStrength;
        PointerWidthBar.Value=_settings.PointerWidth;
        PointerHeightBar.Value=_settings.PointerHeight;
        DiscGlowStrengthBar.Value=_settings.DiscGlowStrength;
        DiscGlowRangeBar.Value=_settings.DiscGlowRange;
        DiscGlowDepthBar.Value=_settings.DiscGlowDepth;
        KeyGlowStrengthBar.Value=_settings.KeyGlowStrength;
        KeyGlowRangeBar.Value=_settings.KeyGlowRange;
        KeyGlowDepthBar.Value=_settings.KeyGlowDepth;
        ShowGlowOptions();
    }
    void ShowGlowOptions()
    {
        static string Label(int rgb)=>rgb<0?Ui.T("自动配色"):$"#{rgb:X6}";
        DiscGlowPicker.Content=Label(_settings.DiscGlowColor);
        KeyGlowPicker.Content=Label(_settings.KeyGlowColor);
        PointerStrengthText.Text=$"{_settings.PointerStrength}%";
        PointerWidthText.Text=$"{_settings.PointerWidth}%";
        PointerHeightText.Text=$"{_settings.PointerHeight}%";
        DiscGlowStrengthText.Text=$"{_settings.DiscGlowStrength}%";
        KeyGlowStrengthText.Text=$"{_settings.KeyGlowStrength}%";
        DiscGlowRangeText.Text=$"{_settings.DiscGlowRange}%";
        KeyGlowRangeText.Text=$"{_settings.KeyGlowRange}%";
        DiscGlowDepthText.Text=$"{_settings.DiscGlowDepth}%";
        KeyGlowDepthText.Text=$"{_settings.KeyGlowDepth}%";
        DiscBassOptions.Visibility=_settings.DiscGlowBass?Visibility.Visible:Visibility.Collapsed;
        KeyBassOptions.Visibility=_settings.KeyGlowBass?Visibility.Visible:Visibility.Collapsed;
    }
    void GlowOptionChanged(object sender,RoutedEventArgs args)
    {
        if(_loading)return;
        _settings.WidePointerLight=WidePointerLightSwitch.IsChecked==true;
        _settings.CacheDiscLight=CacheDiscLightSwitch.IsChecked==true;
        _settings.CacheKeyLight=CacheKeyLightSwitch.IsChecked==true;
        _settings.AmbientLight=AmbientLightSwitch.IsChecked==true;
        _settings.PlayGlow=PlayGlowSwitch.IsChecked==true;
        _settings.DiscGlowBass=DiscGlowBassSwitch.IsChecked==true;
        _settings.KeyGlowBass=KeyGlowBassSwitch.IsChecked==true;
        _settings.PointerStrength=(int)PointerStrengthBar.Value;
        _settings.PointerWidth=(int)PointerWidthBar.Value;
        _settings.PointerHeight=(int)PointerHeightBar.Value;
        _settings.DiscGlowStrength=(int)DiscGlowStrengthBar.Value;
        _settings.KeyGlowStrength=(int)KeyGlowStrengthBar.Value;
        _settings.DiscGlowRange=(int)DiscGlowRangeBar.Value;
        _settings.KeyGlowRange=(int)KeyGlowRangeBar.Value;
        _settings.DiscGlowDepth=(int)DiscGlowDepthBar.Value;
        _settings.KeyGlowDepth=(int)KeyGlowDepthBar.Value;
        ShowGlowOptions();
        GlowPreview?.Invoke();
    }
    void SetGlowTint(object sender,int color)
    {
        if(((Button)sender).Tag as string=="Disc")_settings.DiscGlowColor=color;
        else _settings.KeyGlowColor=color;
        ShowGlowOptions();
        GlowPreview?.Invoke();
    }
    void ResetGlowTint(object sender,RoutedEventArgs e)=>SetGlowTint(sender,-1);
    void PickGlowTint(object sender,RoutedEventArgs e)
    {
        int rgb=sender==DiscGlowPicker?_settings.DiscGlowColor:_settings.KeyGlowColor;
        using var picker=new System.Windows.Forms.ColorDialog{FullOpen=true,Color=System.Drawing.Color.FromArgb(unchecked((int)0xff000000)|rgb)};
        if(picker.ShowDialog(new PickerOwner(new WindowInteropHelper(this).Handle))==System.Windows.Forms.DialogResult.OK)
            SetGlowTint(sender,picker.Color.ToArgb()&0xffffff);
    }
}
