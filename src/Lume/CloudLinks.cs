using System.Diagnostics;
using System.Text.Json;
using System.Text.RegularExpressions;
using System.Windows;
using Lume.Services;
using Microsoft.Win32;

namespace Lume;

public partial class SettingsWindow
{
    internal record Plan(string Exe,List<LinkEdit> Edits,List<string> Active,bool Backup);
    static string Menu=>Environment.GetFolderPath(Environment.SpecialFolder.Programs);
    static string EntryName(string file)=>file==""?Ui.T("已有开机启动项"):
        (file.StartsWith(Menu+@"\",StringComparison.OrdinalIgnoreCase)||
        file.StartsWith(Environment.GetFolderPath(Environment.SpecialFolder.CommonPrograms)+@"\",StringComparison.OrdinalIgnoreCase)
        ?Ui.T("开始菜单"):Ui.T("桌面"))+"  ›  "+Ui.T(Path.GetFileNameWithoutExtension(file));
    static string EntryDisplay(string file)=>file=="" || Ui.IsEnglish && Ui.HasHan(file)?EntryName(file):file;
    static bool ValidExe(string? path)=>!string.IsNullOrWhiteSpace(path)&&!path.StartsWith(@"\\") &&
        Path.IsPathFullyQualified(path)&&MediaService.IsCloudMusic(path)&&File.Exists(path);
    internal static bool Configured(string args)
    {
        var parts=args.Split(' ',StringSplitOptions.RemoveEmptyEntries);
        return parts.Contains("--remote-debugging-port=9223") && parts.Contains("--remote-debugging-address=127.0.0.1")
            && parts.Count(x=>x.StartsWith("--remote-debugging-",StringComparison.OrdinalIgnoreCase))==2;
    }
    internal static Plan ScanLinks(string? preferred)
    {
        dynamic shell=Shell();
        var ready=new List<string>();
        var edits=new List<LinkEdit>();
        var shared=new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        string exe=ValidExe(preferred)?preferred!:"";
        bool saved=File.Exists(Snapshot),hasMenu=false;
        foreach(var folder in new[]{Environment.SpecialFolder.Programs,Environment.SpecialFolder.CommonPrograms,Environment.SpecialFolder.DesktopDirectory,Environment.SpecialFolder.CommonDesktopDirectory})
        {
            var root=Environment.GetFolderPath(folder);
            if(string.IsNullOrEmpty(root))continue;
            bool menu=folder is Environment.SpecialFolder.Programs or Environment.SpecialFolder.CommonPrograms;
            foreach(var dir in new[]{root,Path.Combine(root,"网易云音乐")})
            {
                if(!Directory.Exists(dir))continue;
                foreach(var file in Directory.EnumerateFiles(dir,"*.lnk"))
                {
                    string name=Path.GetFileNameWithoutExtension(file);
                    if(!name.Contains("网易云音乐")&&!name.Equals("cloudmusic",StringComparison.OrdinalIgnoreCase))continue;
                    dynamic link=shell.CreateShortcut(file);
                    string target=link.TargetPath,args=link.Arguments;
                    if(!ValidExe(target) || (exe!="" && !exe.Equals(target,StringComparison.OrdinalIgnoreCase)))continue;
                    exe=target;
                    if(Configured(args)){ready.Add(file);hasMenu|=menu;continue;}
                    if(args.Contains("--remote-debugging"))continue;
                    if(folder==Environment.SpecialFolder.CommonPrograms)
                    {
                        if(name=="网易云音乐" || name.Equals("cloudmusic",StringComparison.OrdinalIgnoreCase))
                            shared.Add(Path.GetRelativePath(root,file));
                        continue;
                    }
                    if(folder==Environment.SpecialFolder.CommonDesktopDirectory)continue;
                    edits.Add(new(file,exe,args,(args+" "+Flags).Trim(),false));
                    hasMenu|=menu;
                }
            }
        }
        if(CloudRun() is {} run)
        {
            var match=Regex.Match(run,@"^\s*""?([A-Za-z]:\\[^""]*?\\cloudmusic\.exe)""?(?:\s|$)",RegexOptions.IgnoreCase);
            var target=match.Groups[1].Value;
            if(match.Success && ValidExe(target) && (exe==""||exe.Equals(target,StringComparison.OrdinalIgnoreCase)))
            {
                exe=target;
                if(Configured(run))ready.Add("");
                else if(!run.Contains("--remote-debugging"))edits.Add(new("",exe,run,run+" "+Flags,false));
            }
        }
        // Mirror the same Start menu folder for this user. Never change other accounts' links.
        if(Menu!="" && exe!="")
        foreach(var relative in shared)
        {
            var local=Path.Combine(Menu,relative);
            if(!AllowedMenuLink(local)||File.Exists(local))continue;
            edits.Add(new(local,exe,"",Flags,true));hasMenu=true;
        }
        string path=Path.Combine(Menu,"网易云音乐.lnk");
        if(!hasMenu && exe!="" && Menu!="" && !File.Exists(path))
            edits.Add(new(path,exe,"",Flags,true));
        return new(exe,edits,ready,saved);
    }

    internal static bool AllowedMenuLink(string path)
    {
        if(Menu=="")return false;
        var relative=Path.GetRelativePath(Menu,path);
        return new[]{"网易云音乐.lnk","cloudmusic.lnk",Path.Combine("网易云音乐","网易云音乐.lnk"),
            Path.Combine("网易云音乐","cloudmusic.lnk")}.Contains(relative,StringComparer.OrdinalIgnoreCase);
    }
    internal static int RepairLinks(Plan plan,string granted)
    {
        if(!ValidExe(granted) || !string.Equals(granted,plan.Exe,StringComparison.OrdinalIgnoreCase) ||
            !string.Equals(granted,SmartCloud.Read(),StringComparison.OrdinalIgnoreCase))return 0;
        // ScanLinks only proposes current-user shortcuts and an existing Run entry.
        // Never replace custom ports, unrelated arguments, or an unrelated target.
        var safe=plan.Edits.Where(e=>e.Exe.Equals(granted,StringComparison.OrdinalIgnoreCase) &&
            !e.Before.Contains("--remote-debugging",StringComparison.OrdinalIgnoreCase) &&
            (e.After==(e.Before+" "+Flags).Trim() || e.After==e.Before+" "+Flags) &&
            (!e.Created || AllowedMenuLink(e.Path))).ToList();
        if(safe.Count>0)ApplyLinks(plan with {Edits=safe});
        return safe.Count;
    }
    internal static void ApplyLinks(Plan plan)
    {
        if(plan.Edits.Count==0 || !ValidExe(plan.Exe))throw new IOException(Ui.T("无可用入口"));
        dynamic shell=Shell();
        var history=File.Exists(Snapshot)?JsonSerializer.Deserialize<List<LinkEdit>>(File.ReadAllText(Snapshot))??new():new List<LinkEdit>();
        foreach(var change in plan.Edits)
        {
            history.RemoveAll(x=>x.Path.Equals(change.Path,StringComparison.OrdinalIgnoreCase));
            history.Add(change);
        }
        var pending=Snapshot+".tmp";
        File.WriteAllText(pending,JsonSerializer.Serialize(history));
        File.Move(pending,Snapshot,true);
        foreach(var edit in plan.Edits)
        {
            if(edit.Path=="")
            {
                if(CloudRun()!=edit.Before)throw new IOException(Ui.T("开机启动项已变化"));
                using var key=Registry.CurrentUser.CreateSubKey(RunKey);
                key.SetValue("cloudmusic",edit.After);
                if(CloudRun()!=edit.After)throw new IOException(Ui.T("未能保存开机启动项"));
                continue;
            }
            if(edit.Created)
            {
                if(!AllowedMenuLink(edit.Path))throw new IOException(Ui.T("启动入口位置无效"));
                Directory.CreateDirectory(Path.GetDirectoryName(edit.Path)!);
            }
            dynamic link=shell.CreateShortcut(edit.Path);
            if(edit.Created)
            {
                if(File.Exists(edit.Path))throw new IOException(Ui.T("同名入口已存在"));
                link.TargetPath=edit.Exe;link.WorkingDirectory=Path.GetDirectoryName(edit.Exe);
            }
            else if(link.TargetPath!=edit.Exe || link.Arguments!=edit.Before)
                throw new IOException(Ui.T("快捷方式已变化"));
            link.Arguments=edit.After;
            link.Save();
            dynamic check=shell.CreateShortcut(edit.Path);
            if(check.TargetPath!=edit.Exe || check.Arguments!=edit.After)throw new IOException(Ui.T("未能保存快捷方式"));
        }
    }

    string? visibleLink;
    internal void ShowEntries()
    {
        try
        {
            var plan=ScanLinks(File.Exists(detectedCloud)?detectedCloud:_settings.CloudMusicPath);
            visibleLink=plan.Active.FirstOrDefault(x=>x!="");
            CloudEntries.Text=plan.Active.Count>0?Ui.T("精确同步入口\n")+string.Join("\n",plan.Active.Select(p=>p=="" || Ui.IsEnglish && Ui.HasHan(p)?EntryName(p):EntryName(p)+"\n"+p))+
                Ui.T("\n完全退出网易云后，从上面的入口重新启动。"):Ui.T("未找到已配置的启动入口。");
            if(plan.Edits.Count>0 && (Owner as MainWindow)?.SmartMedia.SmartPath.Length is not >0)CloudEntries.Text+=Ui.T("\n检测到未配置或被覆盖的入口，请点击「配置 / 修复启动入口」。");
            LocateCloud.Visibility=visibleLink!=null?Visibility.Visible:Visibility.Collapsed;
        }
        catch{CloudEntries.Text=Ui.T("无法读取快捷方式，请检查文件权限。");LocateCloud.Visibility=Visibility.Collapsed;}
    }
    static void Locate(string path)
    {
        if(!File.Exists(path))throw new FileNotFoundException();
        Process.Start(new ProcessStartInfo(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Windows),"explorer.exe"),"/select,\""+path+"\""){UseShellExecute=false});
    }
    void LocateCloud_Click(object sender,RoutedEventArgs args)
    {
        try{if(visibleLink!=null)Locate(visibleLink);}
        catch{CloudStatus.Text=Ui.T("无法定位快捷方式，请重新检测。");}
    }

    internal static UpdateCard SyncCard(Plan plan,bool automatic,Action<string> changed)
    {
        var card=new UpdateCard{Title=Ui.T("网易云音乐 · 精确同步"),ShowActivated=!automatic};
        card.Back.Content=Ui.T("稍后再说");
        card.Changes.Visibility=Visibility.Visible;
        void Result(IEnumerable<string> paths,bool saved)
        {
            var link=paths.FirstOrDefault(p=>p!="");
            card.Next.Tag=automatic && !saved;
            card.Heading.Text=saved?Ui.T("配置完成，现在重启网易云？"):Ui.T("重新启动并检测精确同步？");
            card.Detail.Text=Ui.T("已打开的网易云不会自动应用启动参数。重启会中断播放，并开启本机调试端口 127.0.0.1:9223，其他本机程序也可能访问或控制网易云。");
            card.VersionLine.Text=Ui.T("网易云音乐");
            card.Badge.Text=saved?Ui.T("已配置"):Ui.T("已有入口");
            card.Notes.Text=string.Join("\n",paths.Select(EntryDisplay));
            card.Next.Content=Ui.T("立即重启并检测");
            card.Back.Content=Ui.T("稍后再说");
            if(link!=null)
            {
                card.EntryButton.Visibility=Visibility.Visible;
                card.EntryButton.Click+=(_,_)=>{
                    try{Locate(link);}
                    catch{card.Status.Visibility=Visibility.Visible;card.Status.Text=Ui.T("入口已变更，请重新检测。");}
                };
            }
            card.Proceed=async ()=>{
                card.Next.Tag=false;
                card.Working=true;
                card.Next.IsEnabled=card.Back.IsEnabled=card.Dismiss.IsEnabled=false;
                card.Busy.Visibility=Visibility.Visible;
                card.Status.Visibility=Visibility.Visible;
                card.Heading.Text=Ui.T("正在检测精确同步");
                card.Detail.Text=Ui.T("Foxdrop 会等待网易云重新启动，再检查当前歌曲和播放位置。");
                var result=await CloudRestart.Run(plan.Exe,text=>card.Status.Text=text);
                card.Status.Text=result.Message;
                card.Heading.Text=result.Live?Ui.T("精确同步已生效"):result.Connected?Ui.T("已获取暂停位置"):Ui.T("尚未确认精确同步");
                card.Detail.Text=Ui.T("以后从已配置的入口启动网易云即可。若从其他入口打开时缺少进度，Foxdrop 会再次提醒。");
                card.Badge.Text=result.Live?Ui.T("实时进度"):result.Connected?Ui.T("已暂停"):Ui.T("待检测");
                card.Working=false;
                card.Busy.Visibility=card.Back.Visibility=Visibility.Collapsed;
                card.Next.IsEnabled=card.Dismiss.IsEnabled=true;
                card.Next.Content=Ui.T("完成");card.Proceed=card.Close;
            };
        }
        if(plan.Edits.Count==0 && plan.Active.Count>0){Result(plan.Active,false);return card;}
        if(plan.Edits.Count==0)
        {
            card.Heading.Text=Ui.T("未找到可配置的启动入口");
            card.Detail.Text=plan.Backup?Ui.T("原入口可能已被替换，请先还原启动入口，再重新配置。"):Ui.T("请检查网易云安装路径或快捷方式是否使用了其他调试参数。");
            card.VersionLine.Text=Ui.T("网易云音乐");card.Badge.Text=Ui.T("未更改");
            card.Next.Content=Ui.T("知道了");card.Proceed=card.Close;return card;
        }
        card.Next.Tag=true;
        card.Heading.Text=automatic?Ui.T("网易云没有返回实时进度"):Ui.T("配置网易云精确同步");
        card.Detail.Text=Ui.T("精确同步可让歌词跟随拖动。确认后，下列入口会开启本机调试端口 127.0.0.1:9223，其他本机程序也可能访问或控制网易云。可在 Foxdrop 设置中还原。");
        card.VersionLine.Text=Ui.T("网易云音乐");card.Badge.Text=Ui.T("重启网易云后生效");
        card.Notes.Text=string.Join("\n",plan.Edits.Select(x=>(x.Created?Ui.T("新增  "):Ui.T("修改  "))+EntryDisplay(x.Path)));
        card.Next.Content=Ui.T("一键配置精确同步");
        card.Proceed=()=>{
            try
            {
                ApplyLinks(plan);
                Result(plan.Edits.Select(e=>e.Path).Concat(plan.Active).ToArray(),true);
                changed(plan.Exe);
            }
            catch(Exception ex)
            {
                card.Next.IsEnabled=false;card.Status.Visibility=Visibility.Visible;
                card.Status.Text=Ui.T("未能完成全部配置，请在音源与唱片中检查或还原。")+Ui.Error(ex);
            }
        };
        return card;
    }
}

public partial class MainWindow
{
    UpdateCard? _syncPrompt;
    void WarnCloud(CloudReport report)
    {
        if(_exiting)return;
        if(report.Issue!=CloudIssue.EmptyClock && (report.Issue!=CloudIssue.CheckSwitch ||
            NetEaseCdpBridge.Shared.Ready || !string.Equals(report.Path,_settings.CloudMusicPath,StringComparison.OrdinalIgnoreCase) ||
            string.IsNullOrEmpty(report.Path))){_tray?.ShowCloud(report);return;}
        if(_syncPrompt!=null)return;
        try
        {
            var plan=SettingsWindow.ScanLinks(report.Path);
            var card=SettingsWindow.SyncCard(plan,true,path=>{
                _settings.CloudMusicPath=path;ScheduleSave();_settingsWindow?.ShowEntries();
            });
            if(plan.Exe!="")
            {
                card.SmartButton.Visibility=Visibility.Visible;
                card.SmartButton.Click+=(_,_)=>{
                    if(SettingsWindow.AskSmart(card,plan.Exe,_media))card.Close();
                };
                card.Next.Click+=(_,_)=>card.SmartButton.Visibility=Visibility.Collapsed;
            }
            card.Closed+=(_,_)=>_syncPrompt=null;
            _syncPrompt=card;
            card.Show();
        }
        catch{_syncPrompt=null;_tray?.ShowCloud(report);}
    }
}
