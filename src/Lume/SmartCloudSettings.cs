using System.Windows;
using Lume.Services;

namespace Lume;

public partial class SettingsWindow
{
    internal void RefreshSmart()
    {
        var media=(Owner as MainWindow)?.SmartMedia;
        bool enabled=!string.IsNullOrEmpty(media?.SmartPath);
        SmartCloudSwitch.IsChecked=enabled;
        SmartCloudNote.Text=enabled
            ?(media!.SmartNote.Length==0?Ui.T("已启用，等待网易云启动。"):Ui.Status(media.SmartNote))+(media.RepairNote==""?"":"\n"+Ui.Status(media.RepairNote))+Ui.T("\n已授权  ")+media.SmartPath
            :Ui.T("Foxdrop 运行时自动检查并修复启动入口。仅在网易云刚启动、确认空闲且缺少进度时尝试重启。");
    }

    internal static UpdateCard ConsentCard(string exe)
    {
        var card=new UpdateCard{Title=Ui.T("Foxdrop · 智能精确同步")};
        card.Heading.Text=Ui.T("启用智能精确同步？");
        card.Detail.Text=Ui.T("以后从任何入口打开下方程序，Foxdrop 运行时都会检查，自动修复当前用户的网易云快捷方式和已有自启项。仅在启动后 30 秒内、确认暂停或停止且缺少进度时，尝试正常重启一次。已经播放或状态不明时跳过。");
        card.VersionLine.Text=Ui.T("仅此电脑");
        card.Badge.Text=Ui.T("一次授权");
        card.Changes.Visibility=Visibility.Visible;
        card.Notes.Text=exe+Ui.T("\n重启将开启 127.0.0.1:9223 调试端口，其他本机程序也可能访问或控制网易云。关闭此开关将停止自动处理，已配置的快捷方式需另行还原。");
        card.Back.Content=Ui.T("暂不开启");
        card.Next.Content=Ui.T("同意并启用");
        return card;
    }

    internal static bool AskSmart(Window owner,string exe,MediaService media)
    {
        try
        {
            var dialog=ConsentCard(exe);
            dialog.Owner=owner;
            if(owner is SettingsWindow settings)settings.BindCard(dialog);
            var plan=ScanLinks(exe);
            if(plan.Edits.Count>0)
            {
                dialog.Notes.Text+=Ui.T("\n同时配置或修复以下入口，避免下次启动需要重启。");
                dialog.Notes.Text+="\n"+string.Join("\n",plan.Edits.Select(e=>e.Path==""?EntryName(""):e.Path));
                dialog.Next.Content=Ui.T("同意并配置");
                dialog.Changes.MaxHeight=192;
            }
            if(dialog.ShowDialog()!=true)return false;
            if(plan.Edits.Count>0)ApplyLinks(plan);
            media.SetSmart(exe);
            if(owner is SettingsWindow sheet)sheet.ShowEntries();
            return true;
        }
        catch(Exception ex)
        {
            MessageBox.Show(owner,Ui.T("授权未保存。")+Ui.Error(ex),Ui.T("智能精确同步"),MessageBoxButton.OK,MessageBoxImage.Information);
            return false;
        }
    }

    void SmartCloud_Click(object sender,RoutedEventArgs args)
    {
        try
        {
            if(Owner is not MainWindow main)return;
            var media=main.SmartMedia;
            if(SmartCloudSwitch.IsChecked!=true)
            {
                media.SetSmart("");
                CloudStatus.Text=Ui.T("已停止自动处理。已开启的调试端口将在网易云退出后关闭。");
                return;
            }
            var path=File.Exists(detectedCloud)?detectedCloud:_settings.CloudMusicPath;
            if(!ValidExe(path))path=ScanLinks("").Exe;
            if(!ValidExe(path))
            {
                var pick=new Microsoft.Win32.OpenFileDialog{Title=Ui.T("选择要授权的网易云音乐"),Filter=Ui.T("网易云音乐|cloudmusic.exe")};
                if(pick.ShowDialog(this)!=true)return;
                path=pick.FileName;
            }
            AskSmart(this,path,media);
        }
        catch(Exception ex){CloudStatus.Text=Ui.T("设置未更改。")+Ui.Error(ex);}
        finally{RefreshSmart();}
    }
}
