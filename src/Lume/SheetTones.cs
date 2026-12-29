using System.Windows;
using System.Windows.Media.Animation;
using System.Windows.Media;
using Color = System.Windows.Media.Color;
using Colors = System.Windows.Media.Colors;

namespace Lume;

internal static class SheetTones
{
    internal static void Apply(ResourceDictionary resources,bool dark,Color? primary,Color? companion,bool animate)
    {
        static Color Mix(Color a,Color b,double t)=>Color.FromRgb((byte)Math.Round(a.R+(b.R-a.R)*t),(byte)Math.Round(a.G+(b.G-a.G)*t),(byte)Math.Round(a.B+(b.B-a.B)*t));
        static double Luma(Color c)=>c.ScR*.2126+c.ScG*.7152+c.ScB*.0722;
        void Tone(string name,Color color){
            var from=(resources[name] as SolidColorBrush)?.Color??color;
            var brush=new SolidColorBrush(color);
            if(animate&&color!=from)
                brush.BeginAnimation(SolidColorBrush.ColorProperty,new ColorAnimation(from,color,TimeSpan.FromMilliseconds(460)){EasingFunction=new SineEase(),FillBehavior=FillBehavior.Stop});
            resources[name]=brush;
        }
        Color raw=primary??(dark?Color.FromRgb(164,178,255):Color.FromRgb(72,83,193));
        Color accent=raw;
        for(int i=0;i<25 && (dark?Luma(accent)<.41:Luma(accent)>.121);i++)
            accent=Mix(accent,dark?Colors.White:Colors.Black,.08);
        Tone("Accent",accent);
        Tone("OnAccent",dark?Color.FromRgb(18,21,28):Colors.White);
        var plate=dark?Color.FromRgb(26,28,36):Colors.White;
        var secondary=companion??accent;
        Tone("Side",Mix(plate,accent,dark?.056:.036));
        Tone("Hero",Mix(plate,Mix(accent,secondary,.24),dark?.18:.125));
        Tone("SelectInk",Mix(plate,accent,dark?.175:.115));
        Tone("HoverInk",Mix(plate,accent,dark?.12:.065));
    }
}
