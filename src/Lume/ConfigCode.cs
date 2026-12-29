using System.Reflection;
using System.Text;
using System.Security.Cryptography;
using System.Text.Json;
using System.Windows;
using System.Windows.Controls;
using Lume.Services;

namespace Lume;

// FD1 is a frozen list of numeric and boolean preferences. Never serialize the settings object.
internal static class ConfigCode
{
    record Field(PropertyInfo Property,int Min,int Max,int Factor,int Bytes);
    static readonly Field[] Legacy=ReadSchema("Foxdrop.ConfigSchema"),Fields=ReadSchema("Foxdrop.ConfigV2"),All=ReadSchema("Foxdrop.ConfigV3"),Reflections=ReadSchema("Foxdrop.ConfigV4");
    static readonly UTF8Encoding Utf8=new(false,true);
    static Field[] ReadSchema(string name)
    {
        using var stream=typeof(ConfigCode).Assembly.GetManifestResourceStream(name)!;
        using var doc=JsonDocument.Parse(stream);
        return doc.RootElement.EnumerateArray().Select(r=>new Field(
            typeof(WidgetSettings).GetProperty(r[0].GetString()!)??throw new InvalidDataException(r[0].GetString()),
            r[1].GetInt32(),r[2].GetInt32(),r[3].GetInt32(),r[4].GetInt32())).ToArray();
    }
    static byte[] Font(string name)
    {
        if(string.IsNullOrWhiteSpace(name)||name.Any(c=>char.IsControl(c)||"\\/:#<>|".Contains(c))||Utf8.GetByteCount(name)>160)
            throw new InvalidDataException(Ui.T("字体名称无效"));
        return Utf8.GetBytes(name);
    }
    static byte[] Hex(string color){
        if(color.Length!=7||color[0]!='#')throw new InvalidDataException();
        return Convert.FromHexString(color[1..]);
    }
    static byte[] Clock(string time){
        if(!TimeOnly.TryParseExact(time,["HH:mm","H:mm"],System.Globalization.CultureInfo.InvariantCulture,System.Globalization.DateTimeStyles.None,out var t))
            throw new InvalidDataException(Ui.T("请检查昼夜切换时间"));
        return [(byte)t.Hour,(byte)t.Minute];
    }
    static byte[] Keys(int[] keys){
        if(keys.Length!=3 || keys.Where(x=>x!=0).Distinct().Count()!=keys.Count(x=>x!=0))throw new InvalidDataException();
        foreach(int k in keys){
            int vk=k&255;
            if(k!=0&&(k<0||k>4095||vk==0||((k>>8&11)==0 && vk is not (>=112 and <=135 or 176 or 177 or 179))))throw new InvalidDataException();
        }
        return keys.SelectMany(k=>BitConverter.GetBytes((ushort)k)).ToArray();
    }
    internal static string Encode(WidgetSettings s,bool legacy=false,bool full=true,bool lighting=true)
    {
        var fields=legacy?Legacy:full?(lighting?Reflections:All):Fields;
        byte[][] fonts=legacy?[]:!full?[Font(s.DockFamily),Font(s.DesktopFamily)]:
            [Font(s.DockFamily),Font(s.DesktopFamily),Font(s.TranslationFace),Font(s.RomanFace),
             Hex(s.TranslationInk),Hex(s.RomanInk),Clock(s.LightAt),Clock(s.DarkAt),Keys(s.TransportKeys)];
        var bytes=new byte[fields.Sum(f=>f.Bytes)+fonts.Sum(b=>1+b.Length)+4];
        int i=0;
        foreach(var f in fields)
        {
            int n=checked((int)Math.Round(Convert.ToDouble(f.Property.GetValue(s))*f.Factor));
            if(n<f.Min || n>f.Max)throw new InvalidDataException(f.Property.Name);
            n-=f.Min;
            for(int j=0;j<f.Bytes;j++){bytes[i++]=(byte)n;n>>=8;}
        }
        foreach(var font in fonts){bytes[i++]=(byte)font.Length;font.CopyTo(bytes,i);i+=font.Length;}
        SHA256.HashData(bytes.AsSpan(0,i)).AsSpan(0,4).CopyTo(bytes.AsSpan(i));
        return (legacy?"FD1.":full?(lighting?"FD4.":"FD3."):"FD2.")+Convert.ToBase64String(bytes).TrimEnd('=').Replace('+','-').Replace('/','_');
    }
    internal static WidgetSettings Decode(string code)
    {
        bool legacy=code.StartsWith("FD1.",StringComparison.Ordinal);
        bool lighting=code.StartsWith("FD4.",StringComparison.Ordinal);
        bool full=lighting||code.StartsWith("FD3.",StringComparison.Ordinal);
        if(code.Length>2048 || (!legacy && !full && !code.StartsWith("FD2.",StringComparison.Ordinal)))throw new InvalidDataException();
        var fields=legacy?Legacy:full?(lighting?Reflections:All):Fields;
        var text=code[4..].Replace('-','+').Replace('_','/');
        var bytes=Convert.FromBase64String(text.PadRight((text.Length+3)/4*4,'='));
        int length=bytes.Length-4;
        if(length<fields.Sum(f=>f.Bytes) || !SHA256.HashData(bytes.AsSpan(0,length)).AsSpan(0,4).SequenceEqual(bytes.AsSpan(length)))throw new InvalidDataException();
        int i=0;
        var copy=new WidgetSettings();
        foreach(var f in fields)
        {
            long n=0;
            for(int j=0;j<f.Bytes;j++)n|=(long)bytes[i++]<<(8*j);
            n+=f.Min;
            if(n<f.Min || n>f.Max)throw new InvalidDataException();
            Type type=f.Property.PropertyType;
            object value=type.IsEnum?Enum.ToObject(type,(int)n):Convert.ChangeType((double)n/f.Factor,type);
            if(type.IsEnum && !Enum.IsDefined(type,value))throw new InvalidDataException();
            f.Property.SetValue(copy,value);
        }
        if(!legacy)
        {
            if(full && length-i<26)throw new InvalidDataException();
            byte[] ReadBytes(int lengthOfField){
                if(i>=length || bytes[i++]!=lengthOfField || i+lengthOfField>length)throw new InvalidDataException();
                i+=lengthOfField;return bytes[(i-lengthOfField)..i];
            }
            string ReadTime(){var b=ReadBytes(2);return $"{b[0]:00}:{b[1]:00}";}
            string ReadName(){
                if(i>=length)throw new InvalidDataException();
                int n=bytes[i++];
                if(n>160 || i+n>length)throw new InvalidDataException();
                var name=Utf8.GetString(bytes,i,n);i+=n;return name;
            }
            copy.DockFamily=ReadName();copy.DesktopFamily=ReadName();
            if(full){
                copy.TranslationFace=ReadName();copy.RomanFace=ReadName();
                copy.TranslationInk="#"+Convert.ToHexString(ReadBytes(3));copy.RomanInk="#"+Convert.ToHexString(ReadBytes(3));
                copy.LightAt=ReadTime();copy.DarkAt=ReadTime();
                var keys=ReadBytes(6);copy.TransportKeys=Enumerable.Range(0,3).Select(n=>(int)BitConverter.ToUInt16(keys,2*n)).ToArray();
            }
            copy.Normalize();
        }
        if(i!=length || Encode(copy,legacy,full,lighting)!=code)throw new InvalidDataException();
        return copy;
    }
    internal static void Apply(WidgetSettings target,WidgetSettings source,bool legacy=false,bool full=true,bool lighting=true)
    {
        if(!legacy){target.DockFamily=source.DockFamily;target.DesktopFamily=source.DesktopFamily;}
        if(full&&!legacy){
            target.TranslationFace=source.TranslationFace;target.RomanFace=source.RomanFace;
            target.TranslationInk=source.TranslationInk;target.RomanInk=source.RomanInk;
            target.LightAt=source.LightAt;target.DarkAt=source.DarkAt;target.TransportKeys=source.TransportKeys.ToArray();
        }
        foreach(var field in legacy?Legacy:full?(lighting?Reflections:All):Fields)field.Property.SetValue(target,field.Property.GetValue(source));
    }
}

public partial class SettingsWindow
{
    bool legacyPreview,legacyUndo,fullPreview,fullUndo,lightingPreview,lightingUndo;
    WidgetSettings? codePreview,previousCode;
    internal Action<string> WriteCode {get;set;} = text =>
        System.Windows.Forms.Clipboard.SetDataObject(text,true,0,0);

    async void CopyConfig(object sender,RoutedEventArgs args)
    {
        CopyCodeButton.IsEnabled=false;
        ExportedCode.Visibility=Visibility.Collapsed;
        CopyHint.Text="";
        try
        {
            var code=ConfigCode.Encode(_settings);
            ExportedCode.Text=code;
            ExportedCode.Visibility=Visibility.Visible;
            for(int attempt=0;attempt<5;attempt++)
            {
                try
                {
                    WriteCode(code);
                    CopyHint.Text=Ui.T("配置码已复制，可直接发给朋友。");
                    return;
                }
                catch(System.Runtime.InteropServices.ExternalException)
                {
                    if(attempt==4)break;
                    await Task.Delay(65*(attempt+1));
                    if(!IsVisible || !Page17.IsVisible)return;
                }
            }
            ExportedCode.Focus();ExportedCode.SelectAll();
            CopyHint.Text=Ui.T("剪贴板忙，已选中配置码，请按 Ctrl+C 复制。");
        }
        catch(Exception ex)
        {
            AppLog.Info($"Config export {ex.GetType().Name} {ex.HResult:X8}");
            CopyHint.Text=ExportedCode.IsVisible?Ui.T("自动复制失败，请选中上方配置码并按 Ctrl+C。"):Ui.T("配置码生成失败，请检查设置。")+Ui.Error(ex);
        }
        finally{CopyCodeButton.IsEnabled=true;}
    }
    void ReadConfig(object sender,TextChangedEventArgs args)
    {
        if(ApplyCode==null)return;
        var text=ConfigInput.Text.Trim();
        try
        {
            var cfg=ConfigCode.Decode(text);
            codePreview=cfg;lightingPreview=text.StartsWith("FD4.",StringComparison.Ordinal);fullPreview=lightingPreview||text.StartsWith("FD3.",StringComparison.Ordinal);legacyPreview=text.StartsWith("FD1.",StringComparison.Ordinal);
            ConfigSummary.Text=$"{new[]{Ui.T("玻璃卡片"),Ui.T("无边界"),Ui.T("轻量胶囊")}[(int)cfg.Layout]}   ·   {cfg.WidgetWidth}{Ui.T(" px   ·   缩放 ")}{cfg.WidgetScale}{Ui.T("%   ·   桌面歌词")}{(cfg.DesktopLyrics?Ui.T("开启"):Ui.T("关闭"))}";
        }
        catch{codePreview=null;ConfigSummary.Text=text.Length==0?Ui.T("在上方粘贴 FD1 至 FD4 配置码。"):Ui.T("配置码不完整或版本不支持，请重新复制。");}
        if(codePreview!=null)ConfigSummary.Text+=fullPreview?Ui.T("\n将覆盖外观、歌词样式、快捷键及性能偏好。可撤销，保留隐私与授权。"):legacyPreview?Ui.T("\n旧版配置码，仅更新原有 133 项。"):Ui.T("\n包含字体、播放交互和性能设置。缺少的字体会使用系统默认。");
        ApplyCode.IsEnabled=codePreview!=null;
        ConfigStatus.Text="";
    }
    void ApplyConfig(object sender,RoutedEventArgs e)
    {
        if(codePreview==null)return;
        previousCode=_settings.Clone();
        lightingUndo=lightingPreview;fullUndo=fullPreview;legacyUndo=legacyPreview;UseCode(codePreview,legacyUndo);
        UndoCode.IsEnabled=true;ConfigStatus.Text=Ui.T("已应用，在关闭设置前可撤销。");
    }
    void UndoConfig(object sender,RoutedEventArgs e)
    {
        if(previousCode==null)return;
        UseCode(previousCode,legacyUndo);previousCode=null;UndoCode.IsEnabled=false;ConfigStatus.Text=Ui.T("已恢复上次导入前的设置。");
    }
    void UseCode(WidgetSettings value,bool legacy)
    {
        ConfigCode.Apply(_settings,value,legacy,fullUndo,lightingUndo);
        if(fullUndo && Owner is MainWindow player)player.RefreshImportedKeys();
        LoadFromSettings();_loading=true;try{RefreshV2?.Invoke();}finally{_loading=false;}EndRecording();SyncHub();SyncQuick();Notify();ExtrasEdited?.Invoke();
    }
}
