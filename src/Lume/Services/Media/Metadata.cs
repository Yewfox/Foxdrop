using System.IO;
using System.Net.Http;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using Windows.Foundation;
using Windows.Media.Control;
using Windows.Storage.Streams;
using Status = Windows.Media.Control.GlobalSystemMediaTransportControlsSessionPlaybackStatus;

namespace Lume.Services;

public sealed partial class MediaService
{
    /// <summary>Fetches the current track's text + cover, coalescing competing refreshes via a version counter.</summary>
    public async Task<TrackInfo?> RefreshMetadataAsync()
    {
        if(packet is {} p)return CurrentTrack=new TrackInfo(p.Title,p.Artist,p.Album,null,AccentPair.Default,"Foxdrop.Local","local/"+p.Artist+"/"+p.Title);
        var session = _session;
        int version = Interlocked.Increment(ref _metadataVersion);
        if (session is null)
        {
            if(!AllowCloud)return null;
            if (!NetEaseCdpBridge.Shared.Ready && _preferNetEase &&
                CurrentTrack?.Identity.StartsWith("netease|", StringComparison.Ordinal) == true)
                return CurrentTrack;
            var store = NetEaseCdpBridge.Shared;
            if (store.Ready && !string.IsNullOrWhiteSpace(store.Title))
            {
                string titlePart = Clean(store.Title) ?? "未知曲目";
                string netArtist = Clean(store.Artist) ?? "网易云音乐";
                string netAlbum = Clean(store.Album) ?? "";
                string netKey = "netease|" + (string.IsNullOrEmpty(store.TrackId) ? titlePart + "|" + netArtist : store.TrackId);
                if (CurrentTrack is null || CurrentTrack.Identity != netKey)
                {
                    CurrentTrack = new TrackInfo(titlePart, netArtist, netAlbum, null, AccentPair.Default, "cloudmusic.exe", netKey);
                    _netEaseKey = netKey;
                    _netAnchorUtc = DateTimeOffset.UtcNow;
                    _netAnchorPos = TimeSpan.Zero;
                    _netDurationSeconds = store.DurationSeconds;
                    _netEasePlaying = store.Playing;
                    AppLog.Info($"Track (NetEase store): {titlePart} — {netArtist} | id={store.TrackId} | duration={store.DurationSeconds:0.000}s | album={netAlbum}");
                }
                if(CurrentTrack.Art==null && Reuse(netKey,out _) is {} fromCache)
                    CurrentTrack=CurrentTrack with {Art=fromCache,Palette=Palette.FromBitmap(fromCache)};
                if (_onlineArtwork && CurrentTrack.Art is null)
                {
                    try
                    {
                        byte[]? cover = null;
                        if (!string.IsNullOrWhiteSpace(store.CoverUrl))
                        {
                            byte[] fetched = await NetEaseHttp.GetByteArrayAsync(store.CoverUrl);
                            if (fetched.Length is > 0 and < 24 * 1024 * 1024) cover = fetched;
                        }
                        if (cover is null)
                        {
                            var lookup = await FetchNetEaseCoverAsync(titlePart, netArtist);
                            cover = lookup.Cover;
                        }
                        if (version == Volatile.Read(ref _metadataVersion) && _session is null && CurrentTrack?.Identity == netKey && cover is { Length: > 0 })
                        {
                            BitmapSource netArt = DecodeBitmap(cover);
                            RememberCover(netKey,netArt,store.DurationSeconds);
                            var netPalette = Palette.FromBitmap(netArt);
                            CurrentTrack = new TrackInfo(titlePart, netArtist, netAlbum, netArt, netPalette, "cloudmusic.exe", netKey);
                            AppLog.Info($"NetEase store cover: {netArt.PixelWidth}x{netArt.PixelHeight} | accent=#{netPalette.Accent.R:X2}{netPalette.Accent.G:X2}{netPalette.Accent.B:X2}");
                        }
                    }
                    catch (Exception ex) { AppLog.Info($"NetEase store cover decode failed: {ex.GetType().Name}: {ex.Message}"); }
                }
                return CurrentTrack;
            }
            if (HasNetEaseWindow())
            {
                string raw = _netEaseTitle;
                int split = raw.LastIndexOf(" - ", StringComparison.Ordinal);
                string titlePart = split > 0 ? raw.Substring(0, split).Trim() : raw;
                string netArtist = split > 0 ? raw.Substring(split + 3).Trim() : "网易云音乐";
                string netKey = "netease|" + raw;
                if (CurrentTrack is null || CurrentTrack.Identity != netKey)
                {
                    CurrentTrack = new TrackInfo(titlePart, netArtist, "网易云音乐", null, AccentPair.Default, "cloudmusic.exe", netKey);
                    _netEaseKey = netKey;
                    _netAnchorUtc = DateTimeOffset.UtcNow;
                    _netAnchorPos = TimeSpan.Zero;
                    _netDurationSeconds = 0;
                    _netEasePlaying = true;
                    AppLog.Info($"Track (NetEase fallback): {titlePart} — {netArtist}");
                    try
                    {
                        if(Reuse(netKey,out double seconds) is {} saved && seconds>0)
                        {
                            _netDurationSeconds=seconds;
                            return CurrentTrack=CurrentTrack with {Art=saved,Palette=Palette.FromBitmap(saved)};
                        }
                        if (!_onlineArtwork) return CurrentTrack;
                        var (cover, durationSeconds) = await FetchNetEaseCoverAsync(titlePart, netArtist);
                        if (_session is null && CurrentTrack?.Identity == netKey && CurrentTrack.Art is null)
                        {
                            if (durationSeconds > 0) _netDurationSeconds = durationSeconds;
                            if (cover is { Length: > 0 })
                            {
                                BitmapSource netArt = DecodeBitmap(cover);
                                RememberCover(netKey,netArt,durationSeconds);
                                var netPalette = Palette.FromBitmap(netArt);
                                CurrentTrack = new TrackInfo(titlePart, netArtist, "网易云音乐", netArt, netPalette, "cloudmusic.exe", netKey);
                                AppLog.Info($"NetEase fallback cover: {netArt.PixelWidth}x{netArt.PixelHeight} | duration={durationSeconds:0}s | accent=#{netPalette.Accent.R:X2}{netPalette.Accent.G:X2}{netPalette.Accent.B:X2}");
                            }
                        }
                    }
                    catch (Exception ex) { AppLog.Info($"NetEase cover lookup failed: {ex.GetType().Name}: {ex.Message}"); }
                }
                return CurrentTrack;
            }
            CurrentTrack = null;
            return null;
        }

        GlobalSystemMediaTransportControlsSessionMediaProperties? props=null;
        try
        {
            props = await session.TryGetMediaPropertiesAsync().AsTask().WaitAsync(TimeSpan.FromSeconds(2));
        }
        catch (Exception ex)
        {
            AppLog.Info($"GSMTC metadata read failed: {ex.GetType().Name}: {ex.Message}");
        }
        if(version!=Volatile.Read(ref _metadataVersion) || !ReferenceEquals(session,_session))return CurrentTrack;
        string title = Clean(props?.Title) ?? "未知曲目";
        string artist = Clean(props?.Artist) ?? Clean(props?.AlbumArtist) ?? "未知艺术家";
        string album = Clean(props?.AlbumTitle) ?? "";
        if(title=="未知曲目" && IsCloudMusic(_sourceApp))
        {
            var bridge=NetEaseCdpBridge.Shared;
            if(bridge.Ready && bridge.HasRecentPosition && !string.IsNullOrWhiteSpace(bridge.Title))
            {
                title=bridge.Title; artist=Clean(bridge.Artist)??artist;album=bridge.Album;
            }
            else if(HasNetEaseWindow())
            {
                int split=_netEaseTitle.LastIndexOf(" - ",StringComparison.Ordinal);
                if(split>0){title=_netEaseTitle[..split].Trim();artist=_netEaseTitle[(split+3)..].Trim();}
            }
        }
        if(props==null && title=="未知曲目")return CurrentTrack;
        // Browser sessions can advertise Music even when hosting a video.
        var type=props?.PlaybackType;
        if(type is null)
        {
            try { type=session.GetPlaybackInfo().PlaybackType; }
            catch (Exception) { /* Session closed while reading metadata. */ }
        }
        bool video=type==Windows.Media.MediaPlaybackType.Video ||
            title.Contains("抖音",StringComparison.OrdinalIgnoreCase) && (title.Contains("视频") || title.EndsWith(" - 抖音")) ||
            title.Contains("哔哩哔哩_bilibili",StringComparison.OrdinalIgnoreCase) ||
            title.EndsWith(" - YouTube",StringComparison.OrdinalIgnoreCase) ||
            title.EndsWith(" - 西瓜视频",StringComparison.OrdinalIgnoreCase) ||
            artist is "抖音" or "哔哩哔哩" or "西瓜视频" ||
            title.EndsWith(".mp4",StringComparison.OrdinalIgnoreCase) ||
            title.EndsWith(".mkv",StringComparison.OrdinalIgnoreCase);
        string key = $"{session.SourceAppUserModelId}|{title}|{artist}|{album}" + (video ? "|video" : "");

        bool refresh=CurrentTrack?.Identity==key && props?.Thumbnail!=null;
        BitmapSource? art = video || refresh?null:Reuse(key,out _);
        if (!video && art is null && props?.Thumbnail is not null)
        {
            try
            {
                byte[] bytes = await ReadBytesAsync(props.Thumbnail, 24 * 1024 * 1024).WaitAsync(TimeSpan.FromMilliseconds(1150));
                if (bytes.Length > 0) art = DecodeBitmap(bytes);
            }
            catch (Exception ex)
            {
                AppLog.Info($"GSMTC cover read failed: {ex.GetType().Name}: {ex.Message}");
            }
        }

        if (version != Volatile.Read(ref _metadataVersion) || !ReferenceEquals(session, _session))
        {
            return CurrentTrack;
        }

        if(!video && covers.Enabled)
        {
            if(art==null)art=Reuse(key,out _);
            else RememberCover(key,art);
        }

        if(IsCloudMusic(_sourceApp)) _cloudClock.Select(key,title,artist);
        if (CurrentTrack is not null && CurrentTrack.Identity == key && ReferenceEquals(CurrentTrack.Art, art))
        {
            return CurrentTrack;
        }

        var palette = Palette.FromBitmap(art);
        CurrentTrack = new TrackInfo(title, artist, album, art, palette, _sourceApp, key);
        AppLog.Info($"Track: {title} — {artist} / {album} | art={(art is null ? "placeholder" : $"{art.PixelWidth}x{art.PixelHeight}")} | accent=#{palette.Accent.R:X2}{palette.Accent.G:X2}{palette.Accent.B:X2}");
        return CurrentTrack;
    }
}
