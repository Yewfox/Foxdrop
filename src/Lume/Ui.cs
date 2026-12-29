using System.Globalization;
using System.Text.Json;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Data;

namespace Lume;

internal static class Ui
{
    static readonly Lazy<Dictionary<string,string>> English = new(() =>
    {
        using var source = typeof(Ui).Assembly.GetManifestResourceStream("Foxdrop.English")!;
        return JsonSerializer.Deserialize<Dictionary<string,string>>(source)!;
    });
    static string FileName => Path.Combine(Services.AppPaths.StateDirectory,"language.txt");
    internal static bool IsEnglish { get; private set; } = ReadLanguage();

    static bool ReadLanguage()
    {
        try {
            if (File.Exists(FileName)) return File.ReadAllText(FileName).Trim() == "en";
        } catch (IOException) { }
        catch (UnauthorizedAccessException) { }
        return CultureInfo.CurrentUICulture.TwoLetterISOLanguageName != "zh";
    }

    internal static void Change(bool english)
    {
        File.WriteAllText(FileName,english ? "en" : "zh");
        IsEnglish = english;
    }

    internal static string T(string value)
    {
        if(!IsEnglish || string.IsNullOrEmpty(value))return value;
        if(English.Value.TryGetValue(value,out var text))return text;
        var key=value.Trim();
        return key.Length>0 && English.Value.TryGetValue(key,out text) ? value.Replace(key,text) : value;
    }

    internal static bool HasHan(string? text)
        => text != null && text.Any(c=>c is >= '\u3400' and <= '\u9fff' or >= '\uf900' and <= '\ufaff');

    internal static string Error(Exception error)
    {
        var message=T(error.Message);
        if(!IsEnglish || !HasHan(message))return message;
        var explanation=error switch {
            UnauthorizedAccessException=>"Access denied. Choose a writable folder or check permissions.",
            FileNotFoundException or DirectoryNotFoundException=>"File or folder not found.",
            InvalidDataException or FormatException or JsonException=>"The file or data is invalid.",
            OperationCanceledException=>"The operation was canceled.",
            System.Net.Http.HttpRequestException=>"Connection failed. Check your network and try again.",
            IOException=>"Cannot read or write the file. Check free space and whether the file is in use.",
            _=>"The operation could not be completed."
        };
        return $"{explanation} (0x{error.HResult:X8})";
    }

    internal static string Status(string text)
    {
        if(!IsEnglish || !HasHan(text))return text;
        var result=T(text);
        if(!HasHan(result))return result;
        // Only previously formatted application status strings go through this path.
        foreach(var pair in Phrases.Value)result=result.Replace(pair.Key,pair.Value);
        return result;
    }
    static readonly Lazy<KeyValuePair<string,string>[]> Phrases=new(() =>
        English.Value.Where(p=>p.Key.Length>=2 && HasHan(p.Key)).OrderByDescending(p=>p.Key.Length).ToArray());

    internal static string Provider(string value)
    {
        if(!IsEnglish || !HasHan(value))return value;
        return T(value).Replace("QQ 音乐本机","QQ Music local").Replace("本地 ","Local ")
            .Replace("网易云音乐","NetEase Music").Replace("网易云","NetEase").Replace("曲库"," catalog")
            .Replace("本机"," local").Replace("QQ 音乐","QQ Music");
    }

    // Keep the original labels on long-lived windows for either switch direction.
    static readonly System.Runtime.CompilerServices.ConditionalWeakTable<DependencyObject, Dictionary<DependencyProperty,string>> Originals=new();

    // Translate UI literals only. Leave bindings, editable values and media metadata alone.
    internal static void Apply(DependencyObject root)
    {
        bool persistent=root.GetType().Name is "MainWindow" or "DockLyricsWindow";
        if (!IsEnglish && !persistent) return;
        var seen=new HashSet<DependencyObject>();
        void Visit(DependencyObject node)
        {
            if(!seen.Add(node))return;
            void Translate(DependencyProperty property)
            {
                if(node.ReadLocalValue(property) is string raw && !BindingOperations.IsDataBound(node,property)){
                    var source=raw;
                    if(persistent && property!=TextBlock.TextProperty){
                        var originals=Originals.GetOrCreateValue(node);
                        if(HasHan(raw))originals[property]=raw;
                        else if(originals.TryGetValue(property,out var saved) &&
                            English.Value.TryGetValue(saved,out var en) && en==raw)source=saved;
                    }
                    var text=T(source);
                    if(text!=raw)node.SetCurrentValue(property,text);
                }
            }
            if(node is FrameworkElement element){
                Translate(FrameworkElement.ToolTipProperty);
                Translate(AutomationProperties.NameProperty);
                Translate(AutomationProperties.HelpTextProperty);
                if(!persistent && element is TextBlock t && t.Name is not ("TitleText" or "ArtistText" or "NowTitle" or "NowArtist")){
                    Translate(TextBlock.TextProperty);
                }
                if(element is ContentControl)Translate(ContentControl.ContentProperty);
                if(element is HeaderedContentControl)Translate(HeaderedContentControl.HeaderProperty);
                if(element is Window)Translate(Window.TitleProperty);
                if(element is Expander {Tag:string hint} exp)
                    exp.Tag=string.Join(" · ",hint.Split('·').Select(x=>T(x.Trim())));
                if(element is HeaderedContentControl {Header:DependencyObject header})Visit(header);
                if(element is TextBlock or TextBox or PasswordBox)return;
            }
            foreach(var child in LogicalTreeHelper.GetChildren(node).OfType<DependencyObject>().ToArray())Visit(child);
        }
        Visit(root);
    }
}
