
namespace Lume.Interop;

// Background brightness for the player and lyrics.
internal sealed class BackgroundInk
{
    // Query isolated points, never copy the desktop, a window or a scanline.
    [System.Runtime.InteropServices.DllImport("user32.dll")] static extern nint GetDC(nint window);
    [System.Runtime.InteropServices.DllImport("user32.dll")] static extern int ReleaseDC(nint window,nint dc);
    [System.Runtime.InteropServices.DllImport("gdi32.dll")] static extern uint GetPixel(nint dc,int x,int y);
    // GetPixel synchronizes with the compositor. Yield lyric probes to pointer movement,
    // including reads that were already queued when a drag started.
    static long resumeLyrics;
    internal static bool LyricProbesDeferred=>Environment.TickCount64<Volatile.Read(ref resumeLyrics);
    internal static void PrioritizeDrag()=>Volatile.Write(ref resumeLyrics,Environment.TickCount64+260);
    internal static Dictionary<int,double[]>? ReadMargins(int left,int width,int[] rows)
    {
        var values=new Dictionary<int,double[]>();
        nint dc=GetDC(0);
        if(dc==0)throw new System.ComponentModel.Win32Exception();
        try{
            int n=(width+3)/4;
            int step=Math.Max(3,(int)Math.Ceiling(n/32d));
            foreach(int y in rows){
                var row=values[y]=new double[n];
                for(int i=0;i<n;i+=step){
                    if(LyricProbesDeferred)return null;
                    int count=Math.Min(step,n-i);
                    uint rgb=GetPixel(dc,left+Math.Min(width-1,4*i+2*count),y);
                    double level=rgb==uint.MaxValue?(i>0?row[i-1]:.48):
                        ((rgb&255)*.2126+((rgb>>8)&255)*.7152+((rgb>>16)&255)*.0722)/255;
                    Array.Fill(row,level,i,count);
                }
            }
        }finally{ReleaseDC(0,dc);}
        return values;
    }

    private nint foreground;
    private long due = 0;
    public bool? DarkText { get; private set; }
    public bool Textured { get; private set; }
    public double Luma { get; private set; }
    private bool reading;
    private int revision;
    public void Invalidate() { revision++; refineAt=0; due=0; }

    internal static bool Choose(double brightness, bool? previous)
        => brightness >= 0.56 || (brightness > 0.42 && (previous ?? brightness >= 0.49));

    public bool Due(bool player=false)
    {
        var current = NativeMethods.GetForegroundWindow();
        if (current != foreground) { foreground = current; Invalidate(); if(player)due=0; }
        return !reading && Environment.TickCount64 >= due;
    }

    internal void EvaluateLyrics(Span<double> samples)
    {
        if (samples.Length < 6) return;
        samples.Sort();
        double low = samples[1], high = samples[^2];
        Luma = samples[samples.Length/2];
        // A minority stripe should strengthen the edge, not flip the whole line.
        Textured = high-low > (Textured ? .13 : .2) || (Luma > .38 && Luma < .72);
        DarkText = Luma > .65 || (Luma >= .53 && (DarkText ?? Luma > .59));
    }

    // Compare a handful of points on the same row as the last full sample.
    // Never collect a frame. Stable backgrounds keep their existing contrast map.
    private long refineAt;
    private double[]? previous;
    private int phase;
    private static double[]? Probe(int x,int width,int top,int bottom,double[]? baseline,int phase){
        nint dc=GetDC(0);
        if(dc==0)throw new System.ComponentModel.Win32Exception();
        try{
            double Read(int i){
                uint rgb=GetPixel(dc,x+(int)(width*((i+.5)/7)),i%2==0?top:bottom);
                return rgb==uint.MaxValue?.48:((rgb&255)*.2126+((rgb>>8)&255)*.7152+((rgb>>16)&255)*.0722)/255;
            }
            // Rotate the outer probes while keeping the middle anchor fixed.
            // A stable desktop needs only three point reads per tick.
            int left=phase%3,right=left+4;
            var a=Read(left);var b=Read(3);var c=Read(right);
            if(baseline!=null && Math.Abs(a-baseline[left])<.12 &&
               Math.Abs(b-baseline[3])<.12 && Math.Abs(c-baseline[right])<.12)return null;
            if(Math.Min(a,Math.Min(b,c))>.74 || Math.Max(a,Math.Max(b,c))<.24)
            {
                // Fast uniform result. Periodic full probes still handle narrow split backgrounds.
                if(baseline!=null && Math.Abs(b-baseline[3])>.4)
                    return new[]{a,a,b,b,b,c,c};
            }
            var levels=new double[7];
            for(int i=0;i<levels.Length;i++)levels[i]=i==left?a:i==3?b:i==right?c:Read(i);
            return levels;
        }finally{ReleaseDC(0,dc);}
    }
    private bool? pending;
    static double[]? TravelProbe(int left,int width,int top)
    {
        nint dc=GetDC(0);
        if(dc==0)return null;
        try
        {
            uint rgb=GetPixel(dc,left+width/2,top);
            if(rgb==uint.MaxValue)return null;
            double level=((rgb&255)*.2126+((rgb>>8)&255)*.7152+((rgb>>16)&255)*.0722)/255;
            return new[]{level};
        }
        finally{ReleaseDC(0,dc);}
    }

    private double[] columns=Array.Empty<double>();
    public double At(double fraction,double radius)
    {
        if(columns.Length==0 || !double.IsFinite(fraction))return Luma;
        int center=Math.Clamp((int)(fraction*columns.Length),0,columns.Length-1);
        int n=Math.Max(0,(int)Math.Round(radius*columns.Length));
        int l=Math.Max(0,center-n),r=Math.Min(columns.Length-1,center+n);
        double sum=0;
        for(int i=l;i<=r;i++)sum+=columns[i];
        return sum/(r-l+1);
    }
    internal async void ReadPlayer(int x,int y,int width,int height,int textStart,int textEnd,
        int interval,Action changed,bool moving=false)
    {
        if(reading || width<20 || height<12)return;
        int request=revision;
        reading=true;
        try
        {
            int top=y+Math.Max(2,height/12);

            int bottom=y+height-Math.Max(3,height/10);
            if(moving)
            {
                // Probe one isolated point during travel. Resolve local detail at rest.
                var quick=await Task.Run(()=>TravelProbe(x,width,top));
                if(quick==null || request!=revision)return;
                if(columns.Length==1 && Math.Abs(Luma-quick[0])<.025 && DarkText==Choose(quick[0],DarkText))return;
                Luma=quick[0];
                columns=quick;
                previous=null;
                pending=null;
                DarkText=Choose(Luma,DarkText);
                changed();
                return;
            }
            var baseline=pending==null&&Environment.TickCount64<refineAt?previous:null;
            phase=(phase+1)%3;
            var points=await Task.Run(()=>Probe(x,width,top,bottom,baseline,phase));
            if(points==null||request!=revision||foreground!=NativeMethods.GetForegroundWindow())return;
            if(points.Min()>.65||points.Max()<.30){
                Luma=points.Average();
                columns=points;
                Textured=false;
            }else{
                // Keep an isolated point probe bounded even when a window crosses the
                // player mid-read. A dense three-row scan could monopolize the reader.
                columns=points;
                var samples=new double[11];
                for(int i=0;i<samples.Length;i++)
                    samples[i]=At((textStart+(textEnd-textStart)*(i+.5)/11)/width,.012);
                Array.Sort(samples);
                Luma=samples[5];
                Textured=samples[9]-samples[1]>.35;
            }
            // If a compositor update crossed the sample, refine the mixed result early
            // rather than trusting the mixed result for an idle refinement interval.
            previous=points;
            bool next=Choose(Luma,DarkText);
            bool confirm=DarkText.HasValue && next!=DarkText && Luma>.31 && Luma<.68 && pending!=next;
            pending=confirm?next:null;
            refineAt=Environment.TickCount64+(points.Max()-points.Min()>.4?Math.Min(interval,340):interval);
            due=confirm?Environment.TickCount64+35:0;
            if(confirm)return;
            DarkText=next;
        }
        catch(System.ComponentModel.Win32Exception){due=Environment.TickCount64+600;return;}
        finally{reading=false;}
        changed();
    }

    public async void ReadLyrics(int x,int y,int width,int height,Action? changed=null)
    {
        if(reading || LyricProbesDeferred || width<10 || height<8)return;
        int request=revision;
        reading=true;
        try
        {
            int top=y+2,bottom=y+height-2;
            var rows=await Task.Run(()=>ReadMargins(x,width,new[]{top,bottom}));
            if(rows==null || request!=revision)return;
            var values=new double[14];
            for(int i=0;i<values.Length;i++)
            {
                int px=width*(14+(i%7)*12+(i/7)*3)/100;
                values[i]=rows[i<7?top:bottom][px/4];
            }
            EvaluateLyrics(values);
            due=Environment.TickCount64+2800;
        }
        catch(System.ComponentModel.Win32Exception){due=Environment.TickCount64+1500;return;}
        finally{reading=false;}
        changed?.Invoke();
    }
}
