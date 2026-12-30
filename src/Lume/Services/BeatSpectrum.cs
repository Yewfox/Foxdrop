using NAudio.Dsp;
using System.Runtime.InteropServices;
using Microsoft.Win32.SafeHandles;

namespace Lume.Services;

internal sealed class BeatSpectrum : IDisposable
{
    const int N=1024;
    internal const int Bands=7;
    readonly float[] average=new float[Bands],previous=new float[Bands],reference=new float[Bands];
    // Band edges in 43 Hz bins at 44.1 kHz. Separate kicks from vocals and cymbals.
    static readonly int[] edges={1,3,6,12,24,49,105,320};
    float pulse,fluxFloor,lowPeak,lowEnvelope,highEnvelope,glintEnvelope;
    int hold;
    int observed,accents;
    float peakPulse,minPulse=1;
    readonly float[] samples=new float[N],window=new float[N],levels=new float[Bands];
    readonly Complex[] bins=new Complex[N];

    readonly ManualResetEvent stop=new(false);
    int cursor,count;
    long stamp;
    internal volatile bool Stopped;
    internal readonly string App;
    [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
    private delegate void Packet(IntPtr pcm,int frames);
    [DllImport("LumeAcrylic.dll",CallingConvention=CallingConvention.Cdecl,CharSet=CharSet.Unicode,ExactSpelling=true)]
    private static extern int LumeProcessAudio(string app,SafeWaitHandle stop,Packet receive);

    [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
    private delegate void Peak(float level);
    [DllImport("LumeAcrylic.dll",CallingConvention=CallingConvention.Cdecl,CharSet=CharSet.Unicode,ExactSpelling=true)]
    private static extern int LumePlayerMeter(string app,SafeWaitHandle stop,Peak receive);
    // Win10 has session meters, but no per-tree PCM. Animate the actual envelope only.
    private void Meter(float peak)
    {
        lock(levels)
        {
            var level=Math.Clamp(peak,0,1);
            float attack=Math.Max(0,level-lowEnvelope);
            lowEnvelope+=(level-lowEnvelope)*(level>lowEnvelope?.64f:.16f);
            pulse=Math.Max(pulse*.78f,Math.Min(1,attack*1.55f));
            highEnvelope=lowEnvelope;
            glintEnvelope=pulse;
            for(int i=0;i<Bands;i++)
                levels[i]+=(lowEnvelope-levels[i])*(.85f-.09f*i);
            stamp=Environment.TickCount64;
        }
    }
    private BeatSpectrum()
    {
        App="offline";
        for(int i=0;i<N;i++)window[i]=(float)(.5-.5*Math.Cos(2*Math.PI*i/(N-1)));
    }
    internal BeatSpectrum(string app):this()
    {
        App=app;
        new Thread(Run){IsBackground=true,Name="Lume player bands"}.Start();
    }
    private void Run()
    {
        try
        {
            int hr=WindowsEdition.Is10?LumePlayerMeter(App,stop.SafeWaitHandle,Meter):LumeProcessAudio(App,stop.SafeWaitHandle,Samples);
            if(hr<0)AppLog.Info($"Player audio unavailable: {App} 0x{hr:X8}");
        }
        catch(Exception e){AppLog.Info($"Audio capture: {e.GetType().Name}");}
        finally{Stopped=true;lock(stop)stop.Dispose();}
    }
    private unsafe void Samples(IntPtr data,int frames)
    {
        if(frames==0){AppLog.Info($"Player audio attached: {App}");return;}
        short* pcm=(short*)data;
        for(int i=0;i<frames;i++)
        {
            samples[cursor]=pcm==null?0:(pcm[2*i]+pcm[2*i+1])/65536f;
            cursor=(cursor+1)&(N-1);
            if(++count<441)continue;
            count=0;
            for(int k=0;k<N;k++){bins[k].X=samples[(k+cursor)&(N-1)]*window[k];bins[k].Y=0;}
            FastFourierTransform.FFT(true,10,bins);
            lock(levels)
            {
                float flux=0,bass=0,largest=0,lowPower=0,spark=0;
                for(int b=0;b<Bands;b++)
                {
                    float sum=0;
                    for(int k=edges[b];k<edges[b+1];k++)
                        sum+=bins[k].X*bins[k].X+bins[k].Y*bins[k].Y;
                    // Weight the kick fundamental more than the upper bass.
                    if(b<2)lowPower+=sum*(b==0?1f:.28f);
                    float rms=MathF.Sqrt(sum);
                    largest=Math.Max(largest,rms);
                    // A slowly decaying peak preserves the difference between hits.
                    float peak=reference[b]=Math.Max(.0008f,Math.Max(rms,reference[b]*.996f));
                    float relative=rms/peak;
                    float gate=Math.Clamp((rms-.00012f)/.00085f,0,1);
                    float attack=Math.Max(0,(rms-previous[b])/peak);
                    float rise=Math.Max(0,(rms-average[b])/peak);
                    average[b]+=(rms-average[b])*.075f;
                    previous[b]=rms;
                    float weight=b==0?.43f:b==1?.23f:b==2?.12f:.055f;
                    flux+=attack*gate*weight;
                    if(b>=5)spark+=GlintAttack(attack,rise,rms)*(b==5?.24f:.76f);
                    if(b<2)bass+=rise*gate*(b==0?.68f:.32f);
                    levels[b]=gate*(relative*.52f+rise*.48f+attack*.38f);
                }
                // Hold brief attacks across display frames. Keep cymbals out of the bass envelope.
                // Bound relative attacks by measured energy. A quiet passage cannot
                // normalize itself to full scale, even after a long silence.
                float energy=MathF.Sqrt(lowPower);
                lowPeak=Math.Max(energy,lowPeak*.998f);
                float amount=Math.Clamp((energy-.001f)/(Math.Max(.055f,lowPeak)-.001f),0f,1f);
                float low=amount*(.30f+.70f*Math.Min(1f,bass*1.7f));
                float high=MathF.Tanh(1.7f*(levels[5]*.44f+levels[6]*.56f));
                lowEnvelope=Math.Max(low,lowEnvelope*.89f);
                highEnvelope=Math.Max(high,highEnvelope*.85f);
                glintEnvelope=Math.Max(Math.Min(1,spark),glintEnvelope*.70f);
                // Trigger on changes in spectral energy, never on a free-running timer.
                float onset=Math.Max(0,flux-fluxFloor*1.55f-.018f);
                fluxFloor+=(flux-fluxFloor)*.045f;
                pulse*=.88f;
                if(--hold<=0 && onset>.019f && largest>.001f)
                {
                    pulse=Math.Max(pulse,MathF.Tanh(onset*3.8f+bass*.8f));
                    hold=9;
                    accents++;
                }
                if(largest<.00015f)pulse*=.6f;
                if(observed<300 && largest>.0008f)
                {
                    peakPulse=Math.Max(peakPulse,pulse);
                    minPulse=Math.Min(minPulse,pulse);
                    if(++observed==300)
                        AppLog.Info($"Player signal {App}: 300 active frames, accents={accents}, pulse={minPulse:F3}..{peakPulse:F3}");
                }
                stamp=Environment.TickCount64;
            }
        }
    }
    internal static float GlintAttack(float attack,float rise,float energy)=>
        Math.Clamp((energy-.00024f)/.005f,0,1)*(attack*1.48f+rise*.30f);
    internal float Read(float[] target,out float low,out float high,out float sparkle)
    {
        lock(levels)
        {
            if(Environment.TickCount64-stamp>110){Array.Clear(target);low=high=sparkle=0;return 0;}
            low=lowEnvelope;
            high=highEnvelope; sparkle=glintEnvelope;
            levels.CopyTo(target,0);
            return pulse;
        }
    }
    public void Dispose(){lock(stop)if(!Stopped)stop.Set();}
}
