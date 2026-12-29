using System.Diagnostics;
using System.Net.Http;
using System.Security.Cryptography;
using System.Text.Json;
using System.Windows;
using Lume.Services;

namespace Lume;

public partial class SettingsWindow
{
    string detectedCloud="";
    internal void ShowCloudReport(CloudReport report)
    {
        if(report.Path.Length>0)detectedCloud=report.Path;
        CloudHealthText.Text=Ui.Status(report.Caption);
        if(report.Issue!=CloudIssue.None && Nav8.IsChecked==true)RevealSetting(CloudHealthText);
    }
    internal void ShowCloudOptions()
    {
        Nav8.IsChecked=true;
        RevealSetting(CloudHealthText);
        Dispatcher.InvokeAsync(()=>CloudHealthText.BringIntoView(),System.Windows.Threading.DispatcherPriority.Loaded);
    }
    private void RefreshCloud()
    {
        if(Owner is MainWindow main)ShowCloudReport(main.CheckCloud());
        RefreshSmart();
        if(Nav8.IsChecked==true)ShowEntries();
        CloudStatus.Text=NetEaseCdpBridge.Shared.Ready?Ui.T("精确同步通道已连接，进度以实际读数为准。"):Ui.T("精确同步通道未连接。");
    }
    private void CloudDownload_Click(object sender,RoutedEventArgs e)
    {
        try{Process.Start(new ProcessStartInfo("https://music.163.com/#/download"){UseShellExecute=true});}
        catch{CloudStatus.Text=Ui.T("请访问 music.163.com 下载 Windows 版。");}
    }
    private void CloudStatus_Click(object sender,RoutedEventArgs e)=>RefreshCloud();
    private async void LaunchCloud_Click(object sender,RoutedEventArgs e)
    {
        RefreshCloud();
        var path=File.Exists(detectedCloud)?detectedCloud:_settings.CloudMusicPath;
        if(!File.Exists(path) || !string.Equals(Path.GetFileName(path),"cloudmusic.exe",StringComparison.OrdinalIgnoreCase))
        {
            var pick=new Microsoft.Win32.OpenFileDialog{Title=Ui.T("选择网易云音乐客户端"),Filter=Ui.T("网易云音乐|cloudmusic.exe")};
            if(pick.ShowDialog(this)!=true)return;
            path=pick.FileName;
        }
        if(!Path.GetFileName(path).Equals("cloudmusic.exe",StringComparison.OrdinalIgnoreCase) || path.StartsWith(@"\\"))
        { CloudStatus.Text=Ui.T("请选择本机的 cloudmusic.exe。");return; }
        if(MessageBox.Show(this,$"{Ui.T("启动或重启 ")}{path}{Ui.T("？\n会中断播放并开启本机调试端口 127.0.0.1:9223，其他本机程序也可能访问或控制网易云。本次操作不改快捷方式和自启。")}",Ui.T("精确同步"),MessageBoxButton.OKCancel,MessageBoxImage.Warning,MessageBoxResult.Cancel)!=MessageBoxResult.OK)return;
        var result=await CloudRestart.Run(path,text=>CloudStatus.Text=text);
        if(result.Connected){_settings.CloudMusicPath=path;PresenceEdited?.Invoke();}
        RefreshCloud();CloudStatus.Text=result.Message;
    }

}
