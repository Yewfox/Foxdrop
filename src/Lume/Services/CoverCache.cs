using System.Security.Cryptography;
using System.Windows.Media.Imaging;

namespace Lume.Services;

// Owned by one media session dispatcher. Repeated metadata may deliver the same cover
// in a different stream, or a corrected cover for the same song.
internal sealed class CoverCache
{
    const long Budget=4*1024*1024;
    private readonly Dictionary<string,(BitmapSource Art,double Duration,long Age)> items=new();
    private long bytes,sequence;
    private byte[]? digest;
    private BitmapSource? latest;
    private int decodeWidth;
    private bool enabled=true;
    // Preserve compressed sources for full-screen decoding without inflating widget thumbnails.
    readonly Queue<(WeakReference<BitmapSource> Thumbnail,byte[] Bytes)> originals=new();
    long sourceBytes;
    internal byte[]? Original(BitmapSource thumbnail)
    {
        foreach(var entry in originals)
            if(entry.Thumbnail.TryGetTarget(out var target) && ReferenceEquals(target,thumbnail))
                return entry.Bytes;
        return null;
    }
    void KeepSource(BitmapSource thumbnail,byte[] data)
    {
        if(!enabled){originals.Clear();sourceBytes=0;}
        originals.Enqueue((new(thumbnail),data));
        sourceBytes+=data.Length;
        while(originals.Count>1 && (sourceBytes>8*1024*1024 || originals.Count>16))
            sourceBytes-=originals.Dequeue().Bytes.Length;
    }


    internal bool Enabled
    {
        get=>enabled;
        set{
            if(enabled==value)return;
            enabled=value;
            if(!value){originals.Clear();sourceBytes=0;items.Clear();bytes=0;digest=null;latest=null;}
        }
    }
    static long Size(BitmapSource art)=>(long)art.PixelWidth*art.PixelHeight*4;
    internal BitmapSource? Find(string key,out double duration)
    {
        duration=0;
        if(!items.TryGetValue(key,out var item))return null;
        duration=item.Duration;
        items[key]=(item.Art,duration,++sequence);
        return item.Art;
    }
    internal void Store(string key,BitmapSource art,double duration)
    {
        if(!enabled || art.PixelWidth>512 || art.PixelHeight>512)return;
        if(items.Remove(key,out var prior))bytes-=Size(prior.Art);
        items[key]=(art,duration,++sequence);
        bytes+=Size(art);
        while(bytes>Budget || items.Count>16){
            var oldest=items.MinBy(x=>x.Value.Age);
            items.Remove(oldest.Key);
            bytes-=Size(oldest.Value.Art);
        }
    }
    internal BitmapSource Decode(byte[] data,int width)
    {
        Span<byte> hash=stackalloc byte[32];
        if(enabled){
            SHA256.HashData(data,hash);
            if(latest!=null && width==decodeWidth && hash.SequenceEqual(digest))return latest;
        }
        using var stream=new MemoryStream(data,false);
        var image=new BitmapImage();
        image.BeginInit();
        image.CacheOption=BitmapCacheOption.OnLoad;
        image.CreateOptions=BitmapCreateOptions.IgnoreColorProfile;
        image.DecodePixelWidth=width;
        image.StreamSource=stream;
        image.EndInit();
        // Do not retain the compressed stream or its decoder in the UI or cache.
        var art=new WriteableBitmap(image);
        art.Freeze();
        KeepSource(art,data);
        if(enabled && art.PixelHeight<=512){
            digest=hash.ToArray();latest=art;decodeWidth=width;
        }
        return art;
    }
}
