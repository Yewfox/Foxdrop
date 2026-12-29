using System.Text.Json;
using System.Text.Json.Serialization;

namespace Lume.Services;

public static class SettingsStore
{
    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        WriteIndented = true,
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
        Converters = { new JsonStringEnumConverter() }
    };

    private static string FilePath => Path.Combine(AppPaths.StateDirectory, "settings.json");

    public static WidgetSettings Load()
    {
        try
        {
            if (!File.Exists(FilePath))
            {
                var fresh = new WidgetSettings();
                fresh.Normalize();
                return fresh;
            }
            string json = File.ReadAllText(FilePath);
            var loaded = JsonSerializer.Deserialize<WidgetSettings>(json, JsonOptions) ?? new WidgetSettings();
            using var document = JsonDocument.Parse(json);
            if(!document.RootElement.TryGetProperty("GuideSeen",out _))loaded.GuideSeen=true;
            if (!document.RootElement.TryGetProperty(nameof(WidgetSettings.TransparentInk), out _))
                loaded.Appearance = GlassAppearance.Transparent;
            if(!document.RootElement.TryGetProperty(nameof(WidgetSettings.BassBreath),out _))
                loaded.BassBreath=loaded.BeatRing;
            if(!document.RootElement.TryGetProperty(nameof(WidgetSettings.TrebleGlint),out _))
                loaded.TrebleGlint=loaded.BeatRing;
            if(!document.RootElement.TryGetProperty(nameof(WidgetSettings.RevealDurationMs),out _))
                loaded.RevealDurationMs=10*(int)Math.Round(Math.Clamp(loaded.SheenDurationMs*.77,300,900)/10);
            if(!document.RootElement.TryGetProperty(nameof(WidgetSettings.DesktopRetractDurationMs),out _))
                loaded.DesktopRetractDurationMs=loaded.RetractOnEmpty?loaded.RetractDurationMs:0;
            if(!document.RootElement.TryGetProperty(nameof(WidgetSettings.DesktopRevealDurationMs),out _))
                loaded.DesktopRevealDurationMs=loaded.RevealOnSong?loaded.RevealDurationMs:0;
            if(!document.RootElement.TryGetProperty(nameof(WidgetSettings.DockRetractDurationMs),out _))
                loaded.DockRetractDurationMs=loaded.RetractOnEmpty?loaded.RetractDurationMs:0;
            if(!document.RootElement.TryGetProperty(nameof(WidgetSettings.DockRevealDurationMs),out _))
                loaded.DockRevealDurationMs=loaded.RevealOnSong?loaded.RevealDurationMs:0;
            loaded.Normalize();
            return loaded;
        }
        catch (Exception ex)
        {
            AppLog.Info($"Settings load failed: {ex.GetType().Name}: {ex.Message}");
            var fallback = new WidgetSettings();
            fallback.Normalize();
            return fallback;
        }
    }

    internal static string Export(WidgetSettings s)
    {
        var copy=s.Clone();
        copy.PresetSlots=new();copy.CueEdits=new();copy.Screens=new();copy.SongOffsets=new();
        copy.GuideSeen=false;copy.PreviousRelease=false;
        copy.LyricsOnline=false;copy.OnlineArtwork=false;copy.CrashReports=false;copy.BetaChannel=false;copy.CloudMusicPath="";copy.AnonymousStats=false;copy.RunAtStartup=false;
        return JsonSerializer.Serialize(copy,JsonOptions);
    }
    internal static WidgetSettings Import(string path)
    {
        if(new FileInfo(path).Length>2097152)throw new InvalidDataException(Ui.T("配置文件过大"));
        return Parse(File.ReadAllText(path));
    }
    internal static WidgetSettings Parse(string json)
    {
        using var doc=JsonDocument.Parse(json);
        if(!doc.RootElement.TryGetProperty("WidgetWidth",out _) || !doc.RootElement.TryGetProperty("LyricsEnabled",out _))
            throw new InvalidDataException(Ui.T("请选择 Foxdrop 配置文件"));
        var s=JsonSerializer.Deserialize<WidgetSettings>(json,JsonOptions)!;
        s.SongOffsets??=new();s.DockFamily??="系统默认";s.DesktopFamily??="系统默认";
        s.Normalize();
        return s;
    }
    public static void Save(WidgetSettings settings)
    {
        try
        {
            settings.Normalize();
            string path = FilePath;
            string temp = path + ".tmp";
            File.WriteAllText(temp, JsonSerializer.Serialize(settings, JsonOptions));
            File.Move(temp, path, overwrite: true);
        }
        catch (Exception ex)
        {
            AppLog.Info($"Settings save failed: {ex.GetType().Name}: {ex.Message}");
        }
    }
}
