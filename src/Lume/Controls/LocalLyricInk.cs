using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Animation;
using Lume.Interop;

namespace Lume.Controls;

internal sealed partial class LyricFlow
{
    private readonly Dictionary<Brush,bool> _localColors=new();
    private readonly Dictionary<TextBlock,List<InkTarget>> _inkRows=new();
    private sealed record InkTarget(TextEffect Effect,double Center,double Fraction);
    private Dictionary<int,double[]> _margins=new();
    private int _stripX,_stripWidth;
    private long _readDue;
    private long _inkDue;
    private bool _sampling;
    private int _inkReports;
    private bool _reportedMixed,_autoInk;
    private void ResetLocalInk()
    {

        _localColors.Clear();
        _inkRows.Clear();
        _inkDue=0;
    }

    // Cache the untransformed sampling positions per row.
    private List<InkTarget> InkRow(TextBlock row)
    {
        if(_inkRows.TryGetValue(row,out var cached))return cached;
        var list=_inkRows[row]=new();
        var text=row.Text;
        if(text.Length==0 || text.Length>512)return list;
        var offsets=StringInfo.ParseCombiningCharacters(text);
        var effects=row.TextEffects;
        if(effects==null || effects.Count==0)
        {
            if(row==_label)return list;
            effects=new TextEffectCollection();
            for(int i=0;i<offsets.Length;i++)
                effects.Add(new TextEffect(null,null,null,offsets[i],(i+1<offsets.Length?offsets[i+1]:text.Length)-offsets[i]));
            row.TextEffects=effects;
        }
        if(effects.Count!=offsets.Length)return list;
        var face=new Typeface(row.FontFamily,row.FontStyle,row.FontWeight,row.FontStretch);
        double dpi=VisualTreeHelper.GetDpi(row).PixelsPerDip;
        FormattedText Format(string value)=>new(value,CultureInfo.CurrentUICulture,FlowDirection.LeftToRight,
            face,row.FontSize,Brushes.White,dpi);
        var measure=Format(text);
        var centers=GlyphCenters(text,measure,face,offsets,row.FontSize,dpi);
        double start=(row.Width-measure.WidthIncludingTrailingWhitespace)*.5;

        for(int i=0;i<offsets.Length;i++)
        {
            if(char.IsWhiteSpace(text,offsets[i]))continue;
            var effect=effects[i];
            if(effect.Foreground==null)effect.Foreground=new SolidColorBrush(((SolidColorBrush)row.Foreground).Color);
            list.Add(new(effect,start+centers[i],i/(double)Math.Max(1,offsets.Length-1)));
        }
        return list;
    }

    internal async void SampleInk(bool auto,TextBlock preview,List<TextBlock>? neighbors=null)
    {
        _autoInk=auto;
        if(_label==null || _options==null || _dots)return;
        if(!auto || !_options.LocalLyricInk)
        {
            if(_inkRows.Count>0)
            {
                foreach(var (row,targets) in _inkRows)
                    foreach(var t in targets) Paint(t,((SolidColorBrush)row.Foreground).Color,false);
                ResetLocalInk();
            }
            return;
        }
        long now=Environment.TickCount64;
        if(now<_inkDue || !_label.IsVisible || _label.Parent is not Canvas host || host.ActualWidth<8)return;
        _inkDue=now+(Following?55:200);
        var origin=host.PointToScreen(new Point());
        var dpi=VisualTreeHelper.GetDpi(host);
        int left=(int)Math.Round(origin.X),width=(int)Math.Round(host.ActualWidth*dpi.DpiScaleX);
        var rows=new List<(TextBlock row,int top,int bottom)>();
        void Add(TextBlock row)
        {
            if(!row.IsVisible || string.IsNullOrEmpty(row.Text) || !double.IsFinite(row.Height))return;
            double y=Canvas.GetTop(row);
            if(!double.IsFinite(y) || y<0 || y>=host.ActualHeight)return;
            rows.Add((row,(int)Math.Round(origin.Y+y*dpi.DpiScaleY),
                (int)Math.Round(origin.Y+(y+row.Height)*dpi.DpiScaleY)-1));
        }
        Add(_label);if(!_options.CustomLanguages || preview.Tag is not LanguageRow)Add(preview);
        if(neighbors!=null)foreach(var row in neighbors)Add(row);
        if(rows.Count==0)return;
        bool same=left==_stripX && width==_stripWidth;
        bool ready=same && rows.All(r=>_margins.ContainsKey(r.top)&&_margins.ContainsKey(r.bottom));
        if(same) ApplyMargins(rows,dpi.DpiScaleX);
        if(BackgroundInk.LyricProbesDeferred || _sampling || (ready && now<_readDue))return;
        _sampling=true;
        try
        {
            var lines=rows.SelectMany(r=>new[]{r.top,r.bottom}).Distinct().ToArray();
            var map=await Task.Run(()=>BackgroundInk.ReadMargins(left,width,lines));
            if(map==null || !_autoInk || _dots || !_label.IsVisible || !_options.LocalLyricInk || host.PointToScreen(new Point())!=origin)return;
            _stripX=left;_stripWidth=width;_margins=map;
            _readDue=Environment.TickCount64+(_options.PowerLimited?2400:950);
            _inkDue=0;
            ApplyMargins(rows,dpi.DpiScaleX);
            if(_inkReports++<2)Services.AppLog.Info($"Lyric margins {(_label.Name.Length>0?"dock":"desktop")}: rows={rows.Count}, elapsed={Environment.TickCount64-now}ms");
        }
        catch(System.ComponentModel.Win32Exception){_inkDue=now+1500;}
        catch(InvalidOperationException){_inkDue=now+500;}
        finally{_sampling=false;}
    }

    private void ApplyMargins(List<(TextBlock row,int top,int bottom)> rows,double scale)
    {
        foreach(var (row,top,bottom) in rows)
        {
            if(!_margins.TryGetValue(top,out var a)||!_margins.TryGetValue(bottom,out var b))continue;
            if(!row.IsVisible)continue;
            int lightCount=0,darkCount=0;
            double left=Canvas.GetLeft(row);
            if(!double.IsFinite(left))continue;
            foreach(var t in InkRow(row))
            {
                var point=new Point(t.Center,0);
                double x=(t.Effect.Transform?.Transform(point)??point).X;
                if(row!=_label && row.RenderTransform is MatrixTransform matrix)
                    x=row.Width*.5+(x-row.Width*.5)*matrix.Matrix.M11;
                int col=(int)Math.Floor((left+x)*scale/4);
                if(col<0 || col>=a.Length)continue;
                int lo=Math.Max(0,col-1),hi=Math.Min(a.Length-1,col+1);
                double value=(a[lo]+a[col]+a[hi]+b[lo]+b[col]+b[hi])/6;
                var brush=t.Effect.Foreground;
                bool known=_localColors.TryGetValue(brush,out bool previous);
                bool dark=value>(known?(previous ? .43 : .57):.50);
                bool busy=false;
                if(_options?.ContrastAssist==true)
                {
                    double min=1,max=0,sum=0;
                    int start=Math.Max(0,col-2),end=Math.Min(a.Length-1,col+2);
                    for(int k=start;k<=end;k++)
                    {
                        min=Math.Min(min,Math.Min(a[k],b[k]));
                        max=Math.Max(max,Math.Max(a[k],b[k]));
                        sum+=Math.Clamp(a[k],.15,.85)+Math.Clamp(b[k],.15,.85);
                    }
                    busy=max-min>.30 || Math.Abs(value-.5)<.115;
                    if(busy)dark=sum/(2*(end-start+1))>(known?(previous?.44:.54):.49);
                }
                _localColors[brush]=dark;
                Paint(t,busy?(dark?Color.FromRgb(7,16,31):Colors.White):dark?Color.FromRgb(24,39,60):Color.FromRgb(249,251,255),
                    known && _lastMotion && _options?.PowerLimited==false,busy);
                if(!_reportedMixed && row==_label)
                {
                    var ink=brush is LinearGradientBrush g?g.GradientStops[1].Color:((SolidColorBrush)brush).Color;
                    if(ink.R>128)lightCount++;else darkCount++;
                }
            }
            if(lightCount>0 && darkCount>0)
            {
                _reportedMixed=true;
                Services.AppLog.Info($"Mixed lyric brushes {(row.Name.Length>0?"dock":"desktop")}: light={lightCount}, dark={darkCount}");
            }
        }
    }

    private void Paint(InkTarget t,Color color,bool animate,bool busy=false)
    {
        void Change(Animatable target,DependencyProperty property,Color next)
        {
            var old=(Color)target.GetValue(property);
            if(old==next)return;
            target.SetValue(property,next);
            target.BeginAnimation(property,animate?new ColorAnimation(old,next,TimeSpan.FromMilliseconds(125))
                {FillBehavior=FillBehavior.Stop}:null);
        }
        if(t.Effect.Foreground is LinearGradientBrush sweep)
        {
            Change(sweep.GradientStops[0],GradientStop.ColorProperty,busy?(color.R>128?Color.FromRgb(165,238,255):Color.FromRgb(0,54,97)):SweepColor(_options,color,t.Fraction));
            Change(sweep.GradientStops[1],GradientStop.ColorProperty,color);
        }
        else if(t.Effect.Foreground is SolidColorBrush solid)Change(solid,SolidColorBrush.ColorProperty,color);
    }
}
