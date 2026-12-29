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

    // Translate UI literals only. Leave bindings, editable values and media metadata alone.
    internal static void Apply(DependencyObject root)
    {
        if (!IsEnglish) return;
        var seen=new HashSet<DependencyObject>();
        void Visit(DependencyObject node)
        {
            if(!seen.Add(node))return;
            void Translate(DependencyProperty property)
            {
                if(node.ReadLocalValue(property) is string raw && !BindingOperations.IsDataBound(node,property)){
                    var text=T(raw);
                    if(text!=raw)node.SetCurrentValue(property,text);
                }
            }
            if(node is FrameworkElement element){
                Translate(FrameworkElement.ToolTipProperty);
                Translate(AutomationProperties.NameProperty);
                if(element is TextBlock t && t.Name is not ("TitleText" or "ArtistText" or "NowTitle" or "NowArtist")){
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
