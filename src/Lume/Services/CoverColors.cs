using System.Windows.Media;

namespace Lume.Services;

// OKLab hue is circular. Sum nearby hues before picking a winner, including across red at 0°.
internal static class CoverColors
{
    internal static readonly AccentPair Neutral=new(Colors.Silver,Colors.Silver);
    const int Count=36;
    static readonly double[] Linear=Enumerable.Range(0,256).Select(i=>{
        double s=i/255d;
        return s<=.04045?s/12.92:Math.Pow((s+.055)/1.055,2.4);
    }).ToArray();

    struct Bucket
    {
        public double Score,Area,R,G,B;
        public void Add(double area,double score,byte r,byte g,byte b)
        {
            Area+=area;Score+=score;R+=score*r;G+=score*g;B+=score*b;
        }
        public void Merge(Bucket other,double k)
        {
            Area+=other.Area*k;Score+=other.Score*k;R+=other.R*k;G+=other.G*k;B+=other.B*k;
        }
        public readonly Color Mean()=>Color.FromRgb((byte)Math.Round(R/Score),(byte)Math.Round(G/Score),(byte)Math.Round(B/Score));
    }

    internal static AccentPair Analyze(ReadOnlySpan<byte> bgra,int width,int height)
    {
        Span<Bucket> bins=stackalloc Bucket[Count];
        bins.Clear();
        double area=0,light=0;
        for(int y=0;y<height;y++)
        for(int x=0;x<width;x++){
            double dx=(2*x+1d)/width-1,dy=(2*y+1d)/height-1;
            if(dx*dx+dy*dy>1)continue;
            int i=(y*width+x)*4;
            byte red=bgra[i+2],green=bgra[i+1],blue=bgra[i],alpha=bgra[i+3];
            if(alpha<32)continue;
            double weight=alpha/255d;
            area+=weight;
            light+=weight*(.2126*red+.7152*green+.0722*blue);
            if(Math.Max(red,Math.Max(green,blue))-Math.Min(red,Math.Min(green,blue))<12)continue;
            double r=Linear[red],g=Linear[green],b=Linear[blue];
            double l=Math.Cbrt(.4122214708*r+.5363325363*g+.0514459929*b);
            double m=Math.Cbrt(.2119034982*r+.6806995451*g+.1073969566*b);
            double s=Math.Cbrt(.0883024619*r+.2817188376*g+.6299787005*b);
            double L=.2104542553*l+.793617785*m-.0040720468*s;
            double a=1.9779984951*l-2.428592205*m+.4505937099*s;
            double v=.0259040371*l+.7827717662*m-.808675766*s;
            double chroma=Math.Sqrt(a*a+v*v);
            if(chroma<.032)continue;
            double score=weight*Math.Clamp(chroma/.15,.25,1.15)*(.52+.48*Math.Clamp(1-Math.Abs(L-.63)*1.9,0,1));
            double hue=Count+Math.Atan2(v,a)*(Count/(2*Math.PI));
            int k=(int)hue;
            double t=hue-k;
            bins[k%Count].Add(weight*(1-t),score*(1-t),red,green,blue);
            bins[(k+1)%Count].Add(weight*t,score*t,red,green,blue);
        }
        if(area==0)return Neutral;
        // Two passes pick a primary family and an independent secondary, never a one-pixel logo.
        int winner=-1;
        Bucket best=default,second=default;
        for(int pass=0;pass<2;pass++)
        for(int i=0;i<Count;i++){
            if(bins[i].Area==0)continue;
            if(pass==1 && Distance(i,winner)<4)continue;
            Bucket group=default;
            for(int j=-4;j<=4;j++){
                int index=(i+j+Count)%Count;
                if(pass==1 && Distance(index,winner)<3)continue;
                group.Merge(bins[index],1-Math.Abs(j)*.2);
            }
            if(group.Area<area*.045)continue;
            if(pass==0 && group.Score>best.Score){winner=i;best=group;}
            if(pass==1 && group.Score>second.Score)second=group;
        }
        if(best.Score<area*.022){
            byte grey=(byte)Math.Clamp(Math.Round(light/area),148,240);
            var silver=Color.FromRgb(grey,grey,grey);
            return new(silver,silver);
        }
        var main=best.Mean();
        return new(main,second.Score>best.Score*.20?second.Mean():main);
    }
    static int Distance(int i,int j)=>Math.Min(Math.Abs(i-j),Count-Math.Abs(i-j));
}
