using System.Windows;
using System.Windows.Controls;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.Win32;
using Lume.Services;

namespace Lume;
public partial class SettingsWindow
{
    internal event Action? ExtrasEdited;
    private void ExtraOption(object sender,RoutedEventArgs e)
    {
        if(_loading || sender is not CheckBox {Tag:string key} box)return;
        typeof(WidgetSettings).GetProperty(key)!.SetValue(_settings,box.IsChecked==true);
        if(key is "GlideDrag" or "PassKey" or "TempoEase" or "PlayerOffsets" or "ShowProvider" or "GameLyrics" or "RecoverGraphics" or "MonitorPace" or "RecordMaterial" or "SeekLyrics" or "ShieldText" || key.StartsWith("Island"))Notify();
        else if(key is "InstrumentBars" or "DailyUpdates")ExtrasEdited?.Invoke();
        else PresenceEdited?.Invoke();
    }
    private void ExportConfig(object sender,RoutedEventArgs e)
    {
        var dialog=new SaveFileDialog{Filter=Ui.T("Foxdrop 配置|*.json"),FileName="Foxdrop.json"};
        if(dialog.ShowDialog(this)!=true)return;
        try{File.WriteAllText(dialog.FileName,SettingsStore.Export(_settings));}
        catch(Exception ex){MessageBox.Show(this,Ui.Error(ex));}
    }
    private void ImportConfig(object sender,RoutedEventArgs e)
    {
        var dialog=new OpenFileDialog{Filter=Ui.T("Foxdrop 配置|*.json")};
        if(dialog.ShowDialog(this)!=true)return;
        try
        {
            var s=SettingsStore.Import(dialog.FileName);
            if(MessageBox.Show(this,Ui.T("将覆盖当前样式、歌词设置与快捷键。继续吗？"),Ui.T("导入配置"),MessageBoxButton.YesNo)!=MessageBoxResult.Yes)return;
            ApplyConfig(s);
        }
        catch(Exception ex){MessageBox.Show(this,Ui.Error(ex));}
    }

    private void ApplyConfig(WidgetSettings s)
    {
            var backup=Path.Combine(AppPaths.StateDirectory,"before-import.json");
            File.WriteAllText(backup,SettingsStore.Export(_settings));
            var keys=s.TransportKeys.ToArray();
            foreach(var p in typeof(WidgetSettings).GetProperties())
                if(p.SetMethod?.IsPublic==true && p.Name is not ("InstallAtExit" or "BackgroundDownloads" or "PeriodicUpdates" or "ReconnectUpdates" or "UpdateHours" or "DailyUpdates" or "DeltaDownloads" or "UpdateHistory" or "UpdateGlow" or "LyricsOnline" or "OnlineArtwork" or "CrashReports" or "BetaChannel" or "CloudMusicPath" or "RunAtStartup" or "AnonymousStats" or "TransportKeys" or "GuideSeen" or "PreviousRelease" or "Screens" or "PresetSlots" or "CueEdits" or "SongOffsets"))
                    p.SetValue(_settings,p.GetValue(s));
            for(int i=0;i<3;i++)_setKey?.Invoke(i,0);
            for(int i=0;i<3;i++)_setKey?.Invoke(i,keys[i]);
            LoadFromSettings();Notify();ExtrasEdited?.Invoke();
            MessageBox.Show(this,Ui.T("已导入。原配置备份在 ")+backup+Ui.T("。部分位置设置重启后生效。"));
    }
    private const string RunKey=@"Software\Microsoft\Windows\CurrentVersion\Run";
    private const string Flags=CloudRestart.Flags;
    private static string Snapshot=>Path.Combine(AppPaths.StateDirectory,"cloud-links.json");
    internal record LinkEdit(string Path,string Exe,string Before,string After,bool Created);
    private static dynamic Shell()=>Activator.CreateInstance(Type.GetTypeFromProgID("WScript.Shell")!)!;
    private static string? CloudRun()=>Registry.CurrentUser.OpenSubKey(RunKey)?.GetValue("cloudmusic") as string;
    private void LinkCloud(object sender,RoutedEventArgs e)
    {
        try
        {
            var plan=ScanLinks(File.Exists(detectedCloud)?detectedCloud:_settings.CloudMusicPath);
            if(plan.Exe=="")
            {
                var pick=new OpenFileDialog{Title=Ui.T("选择网易云音乐"),Filter=Ui.T("网易云音乐|cloudmusic.exe")};
                if(pick.ShowDialog(this)!=true)return;
                plan=ScanLinks(pick.FileName);
            }
            var card=SyncCard(plan,false,OnLinked);
            card.Owner=this;
            BindCard(card);
            card.ShowDialog();
            ShowEntries();
        }
        catch(Exception ex){CloudStatus.Text=Ui.T("无法读取启动入口。")+Ui.Error(ex);}
    }
    private void OnLinked(string path)
    {
        _settings.CloudMusicPath=path;
        PresenceEdited?.Invoke();
        ShowEntries();
    }
    internal void UndoCloud(object sender,RoutedEventArgs e)
    {
        try
        {
            if(Owner is MainWindow player && player.SmartMedia.SmartPath!="")
            {
                player.SmartMedia.SetSmart("");
                CloudStatus.Text=Ui.T("已关闭智能同步，停止自动修复。");
                if(!File.Exists(Snapshot))return;
            }
            if(!File.Exists(Snapshot)){CloudStatus.Text=Ui.T("没有由此功能修改的入口。");return;}
            dynamic shell=Shell();
            foreach(var item in JsonSerializer.Deserialize<LinkEdit[]>(File.ReadAllText(Snapshot))!)
            {
                if(item.After!=(item.Before+" "+Flags).Trim() && item.After!=item.Before+" "+Flags)continue;
                if(item.Path=="")
                {
                    if(CloudRun()==item.After)Registry.CurrentUser.CreateSubKey(RunKey).SetValue("cloudmusic",item.Before);
                }
                else if(item.Path.EndsWith(".lnk",StringComparison.OrdinalIgnoreCase)&&File.Exists(item.Path))
                {
                    dynamic link=shell.CreateShortcut(item.Path);
                    if(link.TargetPath!=item.Exe || link.Arguments!=item.After)continue;
                    if(item.Created && AllowedMenuLink(item.Path))File.Delete(item.Path);
                    else {link.Arguments=item.Before;link.Save();}
                }
            }
            File.Delete(Snapshot);ShowEntries();CloudStatus.Text=Ui.T("已还原。之后被其他程序改过的入口保持不变。");
        }
        catch(Exception ex){CloudStatus.Text=Ui.Error(ex);}
    }
}
