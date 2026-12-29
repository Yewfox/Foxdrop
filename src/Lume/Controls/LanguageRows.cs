using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Media;
using Lume.Services;
namespace Lume.Controls;

internal sealed partial class LyricFlow
{
    sealed class LanguageRow {}
    internal static void StyleLanguage(TextBlock row,LyricsDocument? doc,int index,WidgetSettings s,double size)
    {
        if(row.Tag is LanguageRow){
            string text=row.Text;
            row.Inlines.Clear();row.Text=text;row.Tag=null;
        }
        if(!s.CustomLanguages || doc==null || row.Text.Length==0 || row.Text!=doc.Secondary(index,""))return;
        string all=row.Text;
        string roman=doc.RomanRows?.ElementAtOrDefault(index)??"";
        row.TextEffects=null;row.Inlines.Clear();row.Tag=new LanguageRow();
        void Add(string text,bool phonetic){
            var run=new Run(text);
            string hex=phonetic?s.RomanInk:s.TranslationInk;
            var face=phonetic?s.RomanFace:s.TranslationFace;
            if(!string.IsNullOrWhiteSpace(face)&&face.Length<=100 && face.IndexOfAny(['/',(char)92,':','#'])<0)
                run.FontFamily=Family(face);
            if(hex is {Length:7} && hex[0]=='#' && int.TryParse(hex.AsSpan(1),System.Globalization.NumberStyles.HexNumber,null,out int rgb)){
                var brush=new SolidColorBrush(Color.FromRgb((byte)(rgb>>16),(byte)(rgb>>8),(byte)rgb));brush.Freeze();run.Foreground=brush;
            }
            run.FontSize=size*Math.Clamp(phonetic?s.RomanScale:s.TranslationScale,60,100)/100;
            row.Inlines.Add(run);
        }
        if(roman.Length>0 && all.EndsWith(roman,StringComparison.Ordinal)){
            if(all.Length>roman.Length)Add(all[..^roman.Length],false);
            Add(roman,true);
        }else Add(all,false);
    }
}
