using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Animation;
using Lume.Services;
namespace Lume;
public partial class MainWindow
{
    internal AccentPair? CurrentSheetColors=>_settings.AlbumAccent && CoverImage.Source!=null?_coverPalette:null;
}
public partial class SettingsWindow
{
    (AccentPair? pair,bool dark)? appliedSheet;
    internal void ApplyAlbumTheme(bool animate){
        var pair=(Owner as MainWindow)?.CurrentSheetColors;
        if(animate && appliedSheet==(pair,_darkSheet))return;
        appliedSheet=(pair,_darkSheet);
        ApplySheetColors(pair,animate);
    }
    internal void ApplySheetColors(AccentPair? pair,bool animate){
        SheetTones.Apply(Resources,_darkSheet,pair?.Accent,pair?.Secondary,animate && AnimateSheet);
        ThemeChanged?.Invoke(pair,animate && AnimateSheet);
    }

    private event Action<AccentPair?,bool>? ThemeChanged;
    internal void BindCard(UpdateCard card)
    {
        void Refresh(AccentPair? pair,bool animate) =>
            card.Palette(_darkSheet,pair?.Accent,pair?.Secondary,animate);
        Refresh(appliedSheet?.pair,false);
        ThemeChanged+=Refresh;
        card.Closed+=(_,_)=>ThemeChanged-=Refresh;
    }
}
