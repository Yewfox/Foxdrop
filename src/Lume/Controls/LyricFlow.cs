using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using Lume.Services;

namespace Lume.Controls;

internal sealed partial class LyricFlow
{
    private readonly List<(LyricWord word, Brush brush, double offset, double span, MatrixTransform transform, double cx)> _parts = new();
    internal static FontFamily Family(string name)=>new(string.IsNullOrWhiteSpace(name)||name=="系统默认"?
        "Segoe UI Variable Display, Segoe UI, Microsoft YaHei UI, Microsoft YaHei":name+", Microsoft YaHei UI, Segoe UI");
    // Keep the font's natural advances inside words, including contractions,
    // hyphenated names and numbers. Count a run of spaces as one word gap.
    private static double[] Tracking(string text,int[] offsets,double spacing,out double extra)
    {
        static bool EastAsian(int c)=>c is >=0x2E80 and <=0x9FFF or >=0xAC00 and <=0xD7AF
            or >=0xF900 and <=0xFAFF or >=0xFF01 and <=0xFF60 or >=0x20000 and <=0x323AF;
        var shifts=new double[offsets.Length];
        extra=0;
        if(spacing<=0)return shifts;
        bool gap=false,previousEast=false,started=false;
        for(int i=0;i<offsets.Length;i++)
        {
            int at=offsets[i];
            if(char.IsWhiteSpace(text,at))gap=true;
            else
            {
                int code=char.IsSurrogatePair(text,at)?char.ConvertToUtf32(text,at):text[at];
                bool east=EastAsian(code);
                if(started && (gap || previousEast || east))extra+=spacing;
                previousEast=east;
                gap=false;
                started=true;
            }
            shifts[i]=extra;
        }
        for(int i=0;i<shifts.Length;i++)shifts[i]-=extra*.5;
        return shifts;
    }
    private double[] _tracking=Array.Empty<double>();
    internal static void PreviewSpacing(TextBlock line,double spacing)
    {
        line.TextEffects=null;
        if(spacing<=0 || line.Text.Length==0)return;
        var offsets=StringInfo.ParseCombiningCharacters(line.Text);
        var tracking=Tracking(line.Text,offsets,spacing,out _);
        var effects=new TextEffectCollection();
        for(int i=0;i<offsets.Length;i++)
            effects.Add(new TextEffect(new TranslateTransform(tracking[i],0),null,null,offsets[i],
                (i+1<offsets.Length?offsets[i+1]:line.Text.Length)-offsets[i]));
        line.TextEffects=effects;
    }
    private double _spacing,_lastZoom=-1,_lastStrength=-1,_cy;
    private readonly Dictionary<(string,Typeface,double,double),double[]> _centers=new();
    private double[] GlyphCenters(string text,FormattedText measure,Typeface face,int[] glyphs,double size,double dpi)
    {
        var key=(text,face,size,dpi);
        if(_centers.TryGetValue(key,out var cached))return cached;
        var centers=new double[glyphs.Length];
        // Uniform CJK advance avoids rebuilding a highlight geometry per character.
        bool uniform=text.All(c=>c>='一' && c<='鿿') &&
            Math.Abs(measure.WidthIncludingTrailingWhitespace-size*glyphs.Length)<.5;
        for(int i=0;i<glyphs.Length;i++)
        {
            if(uniform){centers[i]=(i+.5)*size;continue;}
            int n=(i+1<glyphs.Length?glyphs[i+1]:text.Length)-glyphs[i];
            var box=measure.BuildHighlightGeometry(new Point(),glyphs[i],n)?.Bounds??Rect.Empty;
            if(!box.IsEmpty)centers[i]=box.Left+box.Width*.5;
        }
        if(_centers.Count>=64)_centers.Clear();
        return _centers[key]=centers;
    }
    private TranslateTransform? _scroll;
    private readonly List<(double at,double radius,double weight)> _boundaries=new();
    private static double Smooth(double t)
    {
        t=Math.Clamp(t,0,1);
        return t*t*t*(10+t*(-15+6*t));
    }
    private double _lastFocus=double.NaN;
    internal static double LineDuration(LyricsDocument? doc,int index)=>
        doc!=null && index>=0 && index+1<doc.Lines.Count ?
            (doc.Lines[index+1].Time-doc.Lines[index].Time).TotalMilliseconds : double.PositiveInfinity;
    internal bool Following=>_overflow>0;
    private double _overflow, _left, _start, _end;
    private Color _color;
    private TextBlock? _label;
    private bool _breathe, _lift, _timedWords;
    private LyricMotion _style;
    private bool _rhythm;
    private double _blendStart=double.NaN;
    private (Matrix pose,double opacity)[]? _blendFrom;
    private void ReadStyle()
    {
        _style=_options?.MotionStyle??LyricMotion.Gentle;
        _rhythm=_style==LyricMotion.Smart || (_style!=LyricMotion.Dock && _options?.RhythmAssist==true);
    }
    private WidgetSettings? _options;
    private AccentPair _album;
    internal const string Dots="●  ●  ●";
    internal static string? Countdown(WidgetSettings s,LyricsDocument doc,int i,double seconds){
        if(!s.StudioGap||!IsInterlude(doc,i,seconds))return null;
        int remaining=(int)Math.Ceiling(doc.Lines[i+1].Time.TotalSeconds-seconds);
        return remaining>0?"♪  "+remaining+Ui.T(" 秒"):null;
    }
    private bool _dots, _lastMotion;
    private double _lastTime=double.NaN, _previousMs=double.NaN;
    internal static Color SweepColor(WidgetSettings? options, Color ink,double fraction)
    {
        if(options?.CustomLyricColor!=true)
            return ink.R>128 ? Color.FromRgb(146,233,255) : Color.FromRgb(0,55,122);
        static Color Rgb(int rgb)=>Color.FromRgb((byte)(rgb>>16),(byte)(rgb>>8),(byte)rgb);
        var first=Rgb(options.SweepStart);
        var last=Rgb(options.SweepEnd);
        if(options.SweepMode==LyricColorMode.Moon) return Rgb(ink.R>128?0xF3F7FF:0x475B76);
        if(options.SweepMode==LyricColorMode.Mist) return Rgb(ink.R>128?0xA8CDED:0x35638E);
        if(options.SweepMode==LyricColorMode.Gold) return Rgb(ink.R>128?0xFFDEAD:0x996227);
        if(options.SweepMode==LyricColorMode.Solid) return first;
        if(options.SweepMode==LyricColorMode.Album)
        {
            first=Palette.Readable(options.SongColors.Accent,ink);
            last=Palette.Readable(options.SongColors.Secondary,ink);
        }
        byte Mix(byte a,byte b)=>(byte)Math.Round(a+(b-a)*fraction);
        return Color.FromRgb(Mix(first.R,last.R),Mix(first.G,last.G),Mix(first.B,last.B));
    }

    private double _countTarget;
    internal static bool ShowDots(WidgetSettings s,LyricsDocument doc,int index,double seconds) =>
        (s.InterludeDots || s.CountIn) && IsInterlude(doc,index,seconds) &&
        (s.InterludeDots || doc.Lines[index+1].Time.TotalSeconds-seconds<=3);

    internal static bool IsInterlude(LyricsDocument doc,int index,double seconds)
    {
        if(!doc.IsSynced || doc.Instrumental || index+1>=doc.Lines.Count) return false;
        double next=doc.Lines[index+1].Time.TotalSeconds;
        if(index<0) return next>=5 && seconds<next;
        var line=doc.Lines[index];
        double end=line.Words is { Length:>0 } w
            ? (w[^1].StartMs+w[^1].DurationMs)/1000d+.65
            : line.Time.TotalSeconds+Math.Max(5.5,Math.Min(15,line.Text.Length*.68+1.65));
        return next-end>=3.5 && seconds>=end && seconds<next;
    }

    // Estimates live only in this view. Never write them to the source document or cache.
    internal static LyricWord[] EstimateWords(string text,int[] glyphs,double start,double end)
    {
        var result=new LyricWord[glyphs.Length];
        double Weight(int i)
        {
            int offset=glyphs[i];
            if(char.IsWhiteSpace(text,offset)) return .22;
            if(char.IsPunctuation(text,offset)) return .45;
            return text[offset]<128 ? .4 : 1;
        }
        double units=0;
        int last=0;
        for(int i=0;i<glyphs.Length;i++)
        {
            units+=Weight(i);
            if(!char.IsWhiteSpace(text,glyphs[i]) && !char.IsPunctuation(text,glyphs[i])) last=i;
        }
        // Limit the tail during instrumental breaks and leave room for a sustained final note.
        double duration=Math.Clamp((end-start)*1000,1,Math.Min(15000,units*680+1600));
        double sustain=Math.Clamp(duration-units*410,0,Math.Min(duration*.36,1800));
        double step=(duration-sustain)/Math.Max(.01,units);
        double cursor=start*1000;
        for(int i=0;i<glyphs.Length;i++)
        {
            int offset=glyphs[i];
            int finish=i+1<glyphs.Length ? glyphs[i+1] : text.Length;
            int at=(int)Math.Round(cursor);
            cursor+=Weight(i)*step+(i==last ? sustain : 0);
            result[i]=new LyricWord(at,Math.Max(1,(int)Math.Round(cursor)-at),offset,finish-offset);
        }
        return result;
    }

    public void Prepare(TextBlock label, LyricsDocument doc, int index, double viewport,
        double left, bool glow, double spacing = 0, WidgetSettings? options = null)
    {
        ResetLocalInk();
        _label=label;
        _options=options;
        ReadStyle();
        _blendFrom=null;
        _timedWords=false;
        _album=options?.SongColors??AccentPair.Default;
        _lastFocus=_lastTime=_previousMs=double.NaN;
        _dots=label.Text==Dots && (options?.InterludeDots==true || options?.CountIn==true);
        _countTarget=_dots && index+1<doc.Lines.Count?doc.Lines[index+1].Time.TotalSeconds:0;
        _parts.Clear();
        _boundaries.Clear();
        _scroll=null;
        _left=left;
        _spacing=spacing;
        _lift=false;_breathe=false;
        if(label.Parent is Canvas host) host.OpacityMask=null;
        _overflow=0;
        label.TextEffects=null;
        label.Width=viewport;
        Canvas.SetLeft(label,left);
        if(_dots)
        {
            var dots=new TextEffectCollection();
            for(int i=0;i<3;i++)
                dots.Add(new TextEffect(new TranslateTransform(),new SolidColorBrush(),null,i*3,1));
            label.TextEffects=dots;
            return;
        }
        if(index<0 || index>=doc.Lines.Count || label.Text.Length==0) return;
        var line=doc.Lines[index];
        _timedWords=line.Words is {Length:>1} actual && actual[^1].StartMs>actual[0].StartMs;
        bool sweep=options?.WordSweep==true;
        _lift=glow && !doc.TimingPending;
        _breathe=options?.LongBreath==true;
        _start=line.Time.TotalSeconds;
        _end=index+1<doc.Lines.Count ? doc.Lines[index+1].Time.TotalSeconds :
            line.Words is {Length:>0} w ? (w[^1].StartMs+w[^1].DurationMs)/1000d : _start+6;
        var text=label.Text;
        var glyphs=StringInfo.ParseCombiningCharacters(text);
        LyricWord[]? words=null;
        if ((glow || sweep || _breathe || options?.FocusLyrics==true || options?.FollowText==true) && !doc.Instrumental && !doc.TimingPending)
        {
            words=line.Words is {Length:>0} original ? original :
                EstimateWords(text,glyphs,_start,_end);
        }
        bool animated = words is { Length: > 0 };
        TextOptions.SetTextHintingMode(label, animated ? TextHintingMode.Animated : TextHintingMode.Auto);
        label.SnapsToDevicePixels = !animated;
        var face=new Typeface(label.FontFamily,label.FontStyle,label.FontWeight,label.FontStretch);
        var measure=new FormattedText(text,CultureInfo.CurrentUICulture,FlowDirection.LeftToRight,face,
            label.FontSize,Brushes.White,VisualTreeHelper.GetDpi(label).PixelsPerDip);
        _tracking=Tracking(text,glyphs,spacing,out double extra);
        double natural=Math.Ceiling(measure.WidthIncludingTrailingWhitespace+extra+3);
        _overflow=doc.TimingPending || options?.FollowText==false ? 0 : Math.Max(0,natural-viewport);
        if(_overflow>0)_scroll=new TranslateTransform();
        if(_overflow>0 && label.Parent is Canvas parent)
        {
            var fade=new LinearGradientBrush(new GradientStopCollection{
                new(Colors.Transparent,0),new(Colors.White,.06),new(Colors.White,.94),new(Colors.Transparent,1)},0);
            fade.Freeze();parent.OpacityMask=fade;
        }
        label.Width=viewport+_overflow;
        if(words==null && spacing==0 && _overflow==0 && options?.LocalLyricInk!=true) return;
        var effects=new TextEffectCollection();
        _color=((SolidColorBrush)label.Foreground).Color;
        double origin = label.TextAlignment == TextAlignment.Center
            ? (label.Width - measure.WidthIncludingTrailingWhitespace) / 2 : 0;
        double[]? centers=_lift?GlyphCenters(text,measure,face,glyphs,label.FontSize,VisualTreeHelper.GetDpi(label).PixelsPerDip):null;
        _cy=measure.Height*.55;
        int wi=0,priorIndex=-1;
        for(int i=0;i<glyphs.Length;i++)
        {
            int offset=glyphs[i];
            int count=(i+1<glyphs.Length?glyphs[i+1]:text.Length)-offset;
            while(words!=null && wi<words.Length && offset>=words[wi].Offset+words[wi].Count) wi++;
            var word=words!=null && wi<words.Length && offset>=words[wi].Offset ? words[wi] : new LyricWord(-1,1,offset,count);
            double cx=centers==null?0:origin+centers[i];
            var matrix=new MatrixTransform(1,0,0,1,_tracking[i],0);
            Transform transform=matrix;
            if(_scroll!=null)
            {
                var group=new TransformGroup();
                group.Children.Add(matrix);group.Children.Add(_scroll);
                transform=group;
            }
            // Each syllable boundary contributes a continuous step. Short steps overlap,
            // sustained vowels stay at their apex until the next syllable approaches.
            if(word.StartMs>=0)
            {
                if(priorIndex>=0)
                {
                    double at=word.StartMs+word.DurationMs*(offset-word.Offset)/(double)Math.Max(1,word.Count);
                    double radius=Math.Clamp(165+word.DurationMs*.18/Math.Max(1,word.Count),190,330);
                    _boundaries.Add((at,radius,i-priorIndex));
                }
                priorIndex=i;
            }
            Brush brush;
            if (sweep && word.StartMs>=0)
            {
                var gradient=new LinearGradientBrush { StartPoint=new Point(0,.5), EndPoint=new Point(1,.5) };
                gradient.GradientStops.Add(new GradientStop(SweepColor(options,_color,i/(double)Math.Max(1,glyphs.Length-1)),-.3));
                gradient.GradientStops.Add(new GradientStop(_color,0));
                brush=gradient;
            }
            else brush=new SolidColorBrush(_color);
            _parts.Add((word,brush,offset-word.Offset,count,matrix,cx));
            effects.Add(new TextEffect(transform,brush,null,offset,count));
        }
        label.TextEffects=effects;
    }

    public void Update(double seconds, bool motion)
    {
        if(_label is null) return;
        var previous=_color;
        _color=((SolidColorBrush)_label.Foreground).Color;
        var album=_options?.SongColors??AccentPair.Default;
        var previousStyle=_style;
        bool previousRhythm=_rhythm;
        ReadStyle();
        bool switched=previousStyle!=_style || previousRhythm!=_rhythm;
        if(switched && motion && _lift && double.IsFinite(_lastTime) && seconds>_lastTime)
        {
            _blendStart=seconds;
            _blendFrom=_parts.Select(p=>(p.transform.Matrix,p.brush.Opacity)).ToArray();
        }
        double blend=_blendFrom==null?1:Smooth((seconds-_blendStart)/.24);
        if(_blendFrom!=null && (blend>=1 || seconds<_blendStart || !motion))
        { _blendFrom=null;blend=1;switched=true; }
        double amount=(_options?.StyleZoom??10)*.01;
        bool changed=switched || amount!=_lastZoom || previous!=_color || album!=_album || motion!=_lastMotion;
        _lastZoom=amount;
        _lastMotion=motion;
        _album=album;
        if(!changed && _lastTime==seconds && _options?.LeanRendering==true) return;
        _lastTime=seconds;
        if(_dots && _label.TextEffects is { Count:3 } dots)
        {
            for(int i=0;i<3;i++)
            {
                var brush=(SolidColorBrush)dots[i].Foreground;
                double wave=motion ? .5-.5*Math.Cos(2*Math.PI*(seconds/1.82-i*.15)) : .6;
                double left=_countTarget-seconds;
                if(_options?.CountIn==true && left<=3.35)
                {
                    double lit=Smooth((3.18-i-left)/.32);
                    wave+=(lit-wave)*Smooth((3.35-left)/.35);
                }
                if(brush.Color!=_color) brush.Color=_color;
                brush.Opacity=.32+.68*wave;
                ((TranslateTransform)dots[i].Transform).Y=-wave*_label.FontSize*.085;
            }
            return;
        }
        double before=_previousMs;
        _previousMs=seconds*1000;
        double priorFocus=_lastFocus;
        bool focus=motion && _options?.FocusLyrics==true;
        bool dock=_style==LyricMotion.Dock;
        bool light=_style==LyricMotion.Light && motion && _lift;
        double center=0,scrollCenter=0,speed=0,density=0,waveCenter=0;
        if(focus || _lift || _overflow>0)
        {
            foreach(var b in _boundaries)
            {
                double dt=_previousMs-b.at;
                double t=Math.Clamp(.5+.5*dt/b.radius,0,1);
                center+=b.weight*Smooth(t);
                if(dock)speed+=b.weight*15000*t*t*(1-t)*(1-t)/b.radius;
                else
                {
                    // Estimate local syllable density over a wider window than the highlight.
                    // A single boundary in a held note must not look like a fast passage.
                    double u=Math.Clamp(.5+dt/1300,0,1);
                    density+=b.weight*15000*u*u*(1-u)*(1-u)/650;
                    if(_style is LyricMotion.Wave or LyricMotion.Smart)
                        waveCenter+=b.weight*Smooth(.5+dt/780);
                }
                if(_overflow>0)scrollCenter+=b.weight*Smooth(.5+dt/1550);
            }
        }
        double pace=_rhythm?Smooth((density-2.6)/4.9):0;
        if(_style==LyricMotion.Wave)center=waveCenter;
        else if(_style==LyricMotion.Smart)center+=(waveCenter-center)*pace;
        // Follow the moving crest with a time-based low pass. A seek resets it immediately.
        double frameMs=seconds*1000-before;
        if(_options?.TempoEase==true && motion && !switched && double.IsFinite(priorFocus)
            && frameMs>0 && frameMs<145 && Math.Abs(center-priorFocus)<3.5)
        {
            double tau=32+37*Smooth((density-2)/6);
            center=priorFocus+(center-priorFocus)*(1-Math.Exp(-frameMs/tau));
        }
        _lastFocus=center;
        // Dense passages move as one broad, shallower wave. Keep the colour clock exact.
        double fast=Smooth((speed-4)/7);
        double spanSeconds=Math.Max(.04,_end-_start);
        double edge=Smooth(Math.Min(seconds-_start,_end-seconds)/Math.Min(.21,spanSeconds*.25));
        double strength=motion && _lift ? amount*edge : 0;
        if(_rhythm)
        {
            if(!_timedWords && _options?.TimingConfidence!=true)strength*=.52;
            strength*=1-pace*(_style==LyricMotion.Smart?.97:.78);
        }
        bool estimated=!_timedWords && _options?.TimingConfidence==true;
        if(estimated)strength*=.32;
        if(light)strength=0;
        bool repaint=changed;
        changed|=_blendFrom!=null;
        changed|=_lastStrength!=strength || light || switched;
        _lastStrength=strength;
        for(int i=0;i<_parts.Count;i++)
        {
            var (word,brush,offset,count,transform,cx)=_parts[i];
            if(_options?.LeanRendering==true && !changed && double.IsFinite(before) &&
               (!focus && !_lift || (i<center-6 && i<priorFocus-6) || (i>center+6 && i>priorFocus+6)) &&
               ((before<word.StartMs-80 && _previousMs<word.StartMs-80) ||
                (before>word.StartMs+word.DurationMs+100 && _previousMs>word.StartMs+word.DurationMs+100))) continue;
            // Sustain a long note at full size. Only short notes compress the attack/release.
            double elapsed = seconds*1000 - word.StartMs;
            double span = word.DurationMs + 180d;
            double attack = Math.Min(240, span*.42);
            if(_options?.TempoEase==true) attack=Math.Clamp(span*.35,105,230);
            double release = Math.Min(300, span*.58);
            if(_options?.TempoEase==true) release=Math.Clamp(span*.48,128,320);
            double envelope = Math.Clamp(Math.Min((elapsed+80)/attack,
                (word.DurationMs+100-elapsed)/release), 0, 1);
            double lift = word.StartMs<0 ? 0 : envelope*envelope*(3-2*envelope);
            double distance=i-center;
            double swell=0,shift=0,up=0;
            if(strength>0)
            {
                double size=_label.FontSize;
                if(dock)
                {
                    swell=strength*(1-.27*fast)*Math.Exp(-distance*distance*(.32-.14*fast));
                    shift=strength*size*1.5*Math.Tanh(distance*(.64-.16*fast));
                    up=size*.32*swell;
                }
                else
                {
                    bool wave=_style==LyricMotion.Wave;
                    double width=wave?.24:(_style==LyricMotion.Smart?1.25-.98*pace:1.5-.6*pace);
                    double weight=Math.Abs(distance)>=6?0:Math.Exp(-distance*distance*width);
                    swell=strength*weight;
                    up=Math.Min(2,size*.058)*Math.Min(1,strength/.10)*weight;
                    // The measured glyph centre stays fixed. Only relieve actual crowding
                    // near the crest when the user's tracking provides too little space.
                    double crowd=Math.Max(0,size*strength*(wave?.86:.58)-_spacing);
                    if(crowd>0 && Math.Abs(distance)<4)
                        shift=Math.Clamp(crowd*.48,0,1.35)*distance*Math.Exp(-distance*distance*.45);
                }
            }
            double x=_tracking[i]+shift;
            var value=new Matrix(1+swell,0,0,1+swell,x-cx*swell,-_cy*swell-up);
            if(_blendFrom!=null)
            {
                var start=_blendFrom[i].pose;
                double z=start.M11+(value.M11-start.M11)*blend;
                value=new Matrix(z,0,0,z,start.OffsetX+(value.OffsetX-start.OffsetX)*blend,
                    start.OffsetY+(value.OffsetY-start.OffsetY)*blend);
            }
            // Compare against the last committed glyph pose so small movements accumulate.
            // Measure at the glyph, not the line origin (scale offsets can be very large).
            var prior=transform.Matrix;
            double zoomDelta=value.M11-prior.M11;
            if(prior!=value && (!motion || repaint || value.M11==1 && value.OffsetX==_tracking[i] && value.OffsetY==0 ||
                Math.Abs(zoomDelta)*_label.FontSize>.025 || Math.Abs(value.OffsetX-prior.OffsetX+cx*zoomDelta)>.025 ||
                Math.Abs(value.OffsetY-prior.OffsetY+_cy*zoomDelta)>.025))
                transform.Matrix=value;
            if(brush is LinearGradientBrush sweep)
            {
                var stops=sweep.GradientStops;
                if(repaint && !_localColors.ContainsKey(brush)) { stops[0].Color=SweepColor(_options,_color,i/(double)Math.Max(1,_parts.Count-1)); stops[1].Color=_color; }
                double progress=Math.Clamp((elapsed*word.Count/word.DurationMs-offset)/count,0,1);
                if(!motion) progress=Math.Floor(progress);
                bool blendLight=_options?.LightFlow==true && motion;
                if(blendLight){
                    double lead=Math.Min(95,word.DurationMs*.24);
                    progress=Math.Clamp(((elapsed+lead)*word.Count/(word.DurationMs+2*lead)-offset)/count,0,1);
                }
                double feather=estimated?.66:blendLight?.52:.32;
                double front=progress*(1+feather);
                if(stops[1].Offset!=front)
                {
                    stops[0].Offset=front-feather;
                    stops[1].Offset=front;
                }
            }
            else if(brush is SolidColorBrush solid && solid.Color!=_color && !_localColors.ContainsKey(brush)) solid.Color=_color;
            double ramp=Math.Clamp(elapsed/Math.Min(160,word.DurationMs/3d),0,1);
            double opacity=word.StartMs<0 ? 1 : 1-.08*(1-ramp*ramp*(3-2*ramp))-.06*(1-lift);
            if(_breathe && motion && word.DurationMs>=1100 && elapsed>0 && elapsed<word.DurationMs)
            {
                double pulse=Math.Sin(Math.PI*elapsed/1750);
                opacity-=.10*lift*pulse*pulse*Math.Clamp((word.DurationMs-elapsed)/240,0,1);
            }
            if(light && word.StartMs>=0)
            {
                double beam=Math.Exp(-distance*distance*(.44-.24*pace));
                opacity=1-edge*(1-beam)*(_rhythm && !_timedWords?.19:.32);
            }
            else if(focus && word.StartMs>=0)
            {
                double t=Math.Clamp((Math.Abs(i-center)-.45)/3.55,0,1);
                double near=1-t*t*(3-2*t);
                opacity=opacity*(.75+.25*near)+near*(1-opacity)*.8;
            }
            if(estimated)opacity=1-(1-opacity)*.48;
            opacity=1-(1-opacity)*.42;
            if(_blendFrom!=null)opacity=_blendFrom[i].opacity+(opacity-_blendFrom[i].opacity)*blend;
            if(brush.Opacity!=opacity && (!motion || repaint || opacity==1 || Math.Abs(brush.Opacity-opacity)>=.0015))
                brush.Opacity=opacity;

        }
        if(_overflow>0)
        {
            double fraction=_boundaries.Count>0 ? scrollCenter/(_parts.Count-1) : Math.Clamp((seconds-_start)/Math.Max(.6,_end-_start),0,1);
            double t=Math.Clamp((fraction*_label.Width-(_label.Width-_overflow)*.5)/_overflow,0,1);
            double x=-_overflow*(motion?t:Math.Round(t));
            if(_scroll!=null && Math.Abs(_scroll.X-x)>.005)_scroll.X=x;
        }
    }
}
