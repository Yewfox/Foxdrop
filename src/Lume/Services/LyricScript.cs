using System.Runtime.InteropServices;

namespace Lume.Services;

internal static class LyricScript
{
    [DllImport("kernel32.dll",CharSet=CharSet.Unicode,ExactSpelling=true)]
    private static extern int LCMapStringEx(string locale,uint flags,string source,int count,
        [Out] char[] output,int capacity,nint version,nint reserved,nint handle);

    private static string ConvertLine(string text)
    {
        if(string.IsNullOrEmpty(text))return text;
        if(text.Contains("  ·  ",StringComparison.Ordinal))
            return string.Join("  ·  ",text.Split("  ·  ").Select(ConvertLine));
        bool han=false;
        foreach(char c in text){
            if(c is >= '\u3040' and <= '\u30ff' or >= '\uac00' and <= '\ud7af')return text;
            han|=c is >= '\u3400' and <= '\u9fff';
        }
        if(!han)return text;
        var result=new char[text.Length];
        // Never invalidate UTF-16 offsets supplied by a timed lyric provider.
        if(LCMapStringEx("zh-CN",0x02000000,text,text.Length,result,result.Length,0,0,0)!=text.Length)return text;
        return text.AsSpan().SequenceEqual(result)?text:new string(result);
    }

    private static readonly System.Runtime.CompilerServices.ConditionalWeakTable<LyricsDocument,LyricsDocument> Converted=new();
    internal static LyricsDocument? Display(LyricsDocument? doc,bool enabled)
    {
        if(!enabled || doc==null || doc.Instrumental)return doc;
        return Converted.GetValue(doc,ConvertDocument);
    }

    static LyricsDocument ConvertDocument(LyricsDocument doc)
    {
        var lines=doc.Lines.Select(l=>l with {Text=ConvertLine(l.Text)}).ToArray();
        return new LyricsDocument(lines,doc.IsSynced,doc.Instrumental,doc.Provider,doc.Raw){
            TimingPending=doc.TimingPending,RomanRows=doc.RomanRows?.Select(x=>ConvertLine(x??"")).ToArray(),ExtraLines=doc.ExtraLines?.Select(ConvertLine).ToArray(),
            InlineVersion=Display(doc.InlineVersion,true)
        };
    }
}
