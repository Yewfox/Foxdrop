using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;
using System.Xml;
using System.Xml.Linq;
using System.Net;

namespace Lume.Services;

internal static partial class TimedSources
{
    internal static int Count(LyricsDocument? doc)=>doc?.Lines.Count(l=>l.Words is {Length:>1} w &&
        w.Any(x=>x.StartMs>w[0].StartMs) || l.Words is {Length:1} && l.Text.Trim().Length==1)??0;
    internal static bool Timed(LyricsDocument? doc)=>Count(doc)>0;
    private static int Ms(string? value)
    {
        if(string.IsNullOrEmpty(value))return -1;
        bool ms=value.EndsWith("ms");
        double time=0;
        foreach(string v in value.TrimEnd('s','m').Split(':'))
        {
            if(!double.TryParse(v,NumberStyles.AllowDecimalPoint,CultureInfo.InvariantCulture,out double n) || n<0)return -1;
            time=time*60+n;
        }
        time*=ms?1:1000;
        return time>=0 && time<86400000 ? (int)Math.Round(time) : -1;
    }
    internal static LyricsDocument? Ttml(string raw,string provider,double duration)
    {
        if(raw.Length>2000000 || !raw.Contains("<tt"))return null;
        using var reader=XmlReader.Create(new StringReader(raw),new XmlReaderSettings{
            DtdProcessing=DtdProcessing.Prohibit,XmlResolver=null,MaxCharactersInDocument=2000000 });
        var xml=XDocument.Load(reader,LoadOptions.PreserveWhitespace);
        var lines=new List<LyricLine>();
        foreach(var p in xml.Descendants().Where(x=>x.Name.LocalName=="p"))
        {
            var text=new StringBuilder();
            var words=new List<LyricWord>();
            int begin=Ms((string?)p.Attribute("begin"));
            foreach(var node in p.Nodes())
            {
                if(node is XText space)
                {
                    if(!space.Value.Contains('\n') && text.Length>0) text.Append(space.Value);
                    continue;
                }
                if(node is not XElement span || span.Name.LocalName!="span" ||
                   span.Attributes().Any(a=>a.Name.LocalName=="role" && a.Value.StartsWith("x-")))continue;
                int at=Ms((string?)span.Attribute("begin")),end=Ms((string?)span.Attribute("end"));
                string token=span.Value;
                if(token.Length==0)continue;
                if(at>=0 && end>at && !string.IsNullOrWhiteSpace(token))
                    words.Add(new(at,end-at,text.Length,token.Length));
                text.Append(token);
            }
            if(words.Count==0 && text.Length==0)text.Append(string.Concat(p.Nodes().OfType<XText>().Select(n=>n.Value)).Trim());
            if(begin<0 && words.Count>0)begin=words[0].StartMs;
            if(begin<0 || string.IsNullOrWhiteSpace(text.ToString()))continue;
            if(duration>0 && begin>duration*1000+3000)return null;
            bool real=words.Count>1 && words[^1].StartMs>words[0].StartMs || words.Count==1 && text.ToString().Trim().Length==1;
            lines.Add(new(TimeSpan.FromMilliseconds(begin),text.ToString(),real?words.ToArray():null));
        }
        return lines.Count==0?null:new LyricsDocument(lines.OrderBy(l=>l.Time).ToArray(),true,false,provider,raw);
    }

    [GeneratedRegex(@"<([0-9]{1,3}:[0-9]{1,2}(?:\.\d{1,3})?)>")]
    private static partial Regex Tag();
    internal static LyricsDocument? Parse(string raw,string provider,double duration)
    {
        if(string.IsNullOrWhiteSpace(raw))return null;
        if(provider.EndsWith("TTML") || raw.TrimStart().StartsWith("<tt"))return Ttml(raw,provider,duration);
        if(provider.EndsWith("YRC"))return WordLyrics.Parse(raw,provider);
        if(provider.EndsWith("QRC"))
        {
            var text=WebUtility.HtmlDecode(raw).Replace("&#10;","\n");
            int attr=text.IndexOf("LyricContent=\"",StringComparison.Ordinal);
            if(attr>=0)
            {
                int from=attr+"LyricContent=\"".Length;
                int end=text.IndexOf('"',from);
                if(end>from)text=text[from..end];
            }
            var yrc=Regex.Replace(text,@"([^\[\]\(\)\r\n]+)\((\d+),(\d+)\)","($2,$3,0)$1");
            var doc=WordLyrics.Parse(yrc,provider);
            return doc==null?null:new LyricsDocument(doc.Lines,true,false,provider,raw);
        }
        var parsed=LrcParser.Parse(raw,TimeSpan.FromSeconds(duration));
        if(!parsed.HasContent)return null;
        if(!raw.Contains('<') && !raw.Contains("&lt;"))return new(parsed.Lines,parsed.IsSynced,false,provider,raw);
        var lines=parsed.Lines.ToArray();
        var mapped=new Dictionary<string,List<(int at,string text)>>();
        foreach(var row in WebUtility.HtmlDecode(raw).Split('\n'))
        {
            var matches=Tag().Matches(row);
            if(matches.Count<2)continue;
            var tokens=new List<(int at,string text)>();
            for(int j=0;j<matches.Count;j++)
            {
                var m=matches[j];
                string token=row[(m.Index+m.Length)..(j+1<matches.Count?matches[j+1].Index:row.Length)].TrimEnd('\r');
                tokens.Add((Ms(m.Groups[1].Value),token));
            }
            mapped[string.Concat(tokens.Select(t=>t.text)).Trim()+"|"+tokens[0].at]=tokens;
        }
        for(int i=0;i<lines.Length;i++)
        {
            var line=lines[i];
            int at=(int)Math.Round(line.Time.TotalMilliseconds);
            if(!mapped.TryGetValue(line.Text+"|"+at,out var tokens))continue;
            int end=i+1<lines.Length?(int)lines[i+1].Time.TotalMilliseconds:(int)(duration*1000);
            var words=new List<LyricWord>();
            int offset=0;
            for(int j=0;j<tokens.Count;j++)
            {
                var t=tokens[j];
                int finish=j+1<tokens.Count?tokens[j+1].at:end;
                if(t.text.Length>0 && t.at>=0 && finish>t.at)words.Add(new(t.at,finish-t.at,offset,t.text.Length));
                offset+=t.text.Length;
            }
            if(words.Count>1 && offset==line.Text.Length)lines[i]=line with {Words=words.ToArray()};
        }
        return new(lines,parsed.IsSynced,false,provider,raw);
    }
}
