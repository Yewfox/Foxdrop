using System.Windows;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media.Animation;
using System.Runtime.InteropServices;
using System.Windows.Media;
using Color = System.Windows.Media.Color;

namespace Lume;
public partial class UpdateCard : Window
{
    [DllImport("user32.dll")] static extern bool SetForegroundWindow(IntPtr handle);
    internal Action? Proceed;
    internal bool Working;
    public UpdateCard()
    {
        InitializeComponent();
        Ui.Apply(this);
        Palette(false);
        Closing+=(_,e)=>e.Cancel=Working;
        PreviewKeyDown+=(_,e)=>{if(e.Key==Key.Escape&&!Working){e.Handled=true;Close();}};
        ContentRendered+=Appear;
        Deactivated+=(_,_)=>{if(IsLoaded)Topmost=false;};
    }
    internal void InstallerPalette(bool dark,string? first,string? second)
    {
        static Color? Parse(string? value) =>
            value is {Length:9} && value[0]=='#' &&
            uint.TryParse(value.AsSpan(1),System.Globalization.NumberStyles.HexNumber,null,out var rgb)
                ? Color.FromRgb((byte)(rgb>>16),(byte)(rgb>>8),(byte)rgb) : null;
        Palette(dark,Parse(first),Parse(second));
    }

    internal void Palette(bool dark,Color? primary=null,Color? secondary=null,bool animate=false)
    {
        void Set(string key,string light,string night)
        {
            var brush=new SolidColorBrush((Color)System.Windows.Media.ColorConverter.ConvertFromString(dark?night:light));
            brush.Freeze();Resources[key]=brush;
        }
        Set("TrackInk","#38232B4A","#43FFFFFF");
        Set("Ink","#1E2230","#F3F4FA"); Set("Muted","#60677B","#BBC0D2");
        Set("Panel","#FFFFFF","#1A1C24"); Set("Line","#19232B4A","#16FFFFFF");
        SheetTones.Apply(Resources,dark,primary,secondary,animate && IsLoaded);
    }
    void Appear(object? sender,EventArgs e)
    {
        ContentRendered-=Appear;
        Topmost=true;
        if(ShowActivated)
        {
            Activate();
            SetForegroundWindow(new WindowInteropHelper(this).Handle);
            Next.Focus();
        }
        if(SystemParameters.ClientAreaAnimation)
            BeginAnimation(OpacityProperty,new DoubleAnimation(.72,1,TimeSpan.FromMilliseconds(145)){FillBehavior=FillBehavior.Stop});
    }
    void DragHeader(object sender,MouseButtonEventArgs e)
    {
        if(e.LeftButton==MouseButtonState.Pressed&&!Dismiss.IsMouseOver)DragMove();
    }
    void Cancel(object sender,RoutedEventArgs e){if(!Working)Close();}
    void Accept(object sender,RoutedEventArgs e)
    {
        if(Working)return;
        if(Proceed!=null)Proceed();else DialogResult=true;
    }
}
