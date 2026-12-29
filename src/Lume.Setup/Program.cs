using System.Diagnostics;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Text;
using Microsoft.Win32;
using System.Drawing;
using System.Windows.Forms;

namespace Lume.Setup;

internal static class Program
{
    internal const string Product = "Foxdrop";
    internal const string DisplayName = "Foxdrop Open";
    internal static readonly string Version = typeof(Program).Assembly.GetName().Version!.ToString(3);
    internal const string Registration=@"Software\Microsoft\Windows\CurrentVersion\Uninstall\Foxdrop.Open";
    const string FolderName="Foxdrop Open";
    internal static string DefaultDir=>Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),"Programs","Foxdrop Open");
    internal static string? RegisteredDirectory()
    {
        using var key=Registry.CurrentUser.OpenSubKey(Registration);
        if(key?.GetValue("InstallLocation") is not string path || !Path.IsPathFullyQualified(path))return null;
        try{
            path=Path.TrimEndingDirectorySeparator(Path.GetFullPath(path));
            if(path.StartsWith(@"\\") || path==Path.GetPathRoot(path))return null;
            return path;
        }catch(ArgumentException){return null;}
    }
    internal static string InstallDir {get;private set;}=RegisteredDirectory()??DefaultDir;
    internal static string Destination(string parent)
    {
        var path=Path.TrimEndingDirectorySeparator(Path.GetFullPath(parent));
        if(path.StartsWith(@"\\") || !Path.IsPathFullyQualified(parent))throw new IOException(Ui.T("请选择本机目录。"));
        return Path.GetFileName(path).Equals(FolderName,StringComparison.OrdinalIgnoreCase)?path:Path.Combine(path,FolderName);
    }
    static void CheckDestination()
    {
        var current=RegisteredDirectory();
        if(current!=null && !string.Equals(current,InstallDir,StringComparison.OrdinalIgnoreCase))
            throw new IOException(Ui.T("安装位置已改变，请重新打开安装包。"));
        if(Directory.Exists(InstallDir) && current==null && Directory.EnumerateFileSystemEntries(InstallDir).Any())
            throw new IOException(Ui.T("请选择空目录，避免覆盖已有文件。"));
        if(Directory.Exists(InstallDir) && (File.GetAttributes(InstallDir)&FileAttributes.ReparsePoint)!=0)
            throw new IOException(Ui.T("请选择普通文件夹。"));
        Directory.CreateDirectory(InstallDir);
        using var probe=new FileStream(Path.Combine(InstallDir,Path.GetRandomFileName()),FileMode.CreateNew,FileAccess.Write,FileShare.None,1,FileOptions.DeleteOnClose);
    }
    private static readonly string[] PayloadNames = { "Foxdrop.exe", "LumeAcrylic.dll", "client_runtime.js" };

#if UNIFIED_SETUP
    internal static int Run(string[] args)
    {
#else
    [STAThread]
    static int Main(string[] args)
    {
        ApplicationConfiguration.Initialize();
#endif
        bool silent = args.Any(a => a.Equals("/S", StringComparison.OrdinalIgnoreCase) || a.Equals("--silent", StringComparison.OrdinalIgnoreCase));
        bool nolaunch = args.Any(a => a.Equals("/NOLAUNCH", StringComparison.OrdinalIgnoreCase));
        if (args.Any(a => a.Equals("--uninstall", StringComparison.OrdinalIgnoreCase) || a.Equals("/uninstall", StringComparison.OrdinalIgnoreCase)))
        {
            if (silent) { UninstallCore(); return 0; }
            using var confirm = new ConfirmForm();
            if (confirm.ShowDialog() != DialogResult.OK) return 0;
            UninstallCore();
            MessageBox.Show(Ui.T("Foxdrop 已卸载。个人播放器设置保留在用户目录中。"), Ui.T("Foxdrop 卸载"), MessageBoxButtons.OK, MessageBoxIcon.Information);
            return 0;
        }
#if UNIFIED_SETUP
        if(args.Contains("--verify-package"))
        {
            using var proof=System.Security.Cryptography.SHA256.Create();
            foreach(string item in new[]{"LumeAcrylic.dll","client_runtime.js","Cleanup.exe"})
            {
                using var payload=typeof(Program).Assembly.GetManifestResourceStream("Payload."+item);
                if(payload==null || payload.Length==0)return 3;
                proof.ComputeHash(payload);
            }
            var trial=Directory.CreateTempSubdirectory("Foxdrop-verify-");
            try
            {
                StagePackage(trial.FullName);
                var restore=Directory.CreateDirectory(Path.Combine(trial.FullName,"verify-rollback"));
                try{
                    foreach(var name in PayloadNames)File.WriteAllText(Path.Combine(restore.FullName,name),"invalid");
                    RestoreFiles(trial.FullName,restore.FullName,PayloadNames);
                    foreach(var name in PayloadNames){
                        using var a=File.OpenRead(Path.Combine(restore.FullName,name));
                        using var b=File.OpenRead(Path.Combine(trial.FullName,name));
                        if(!proof.ComputeHash(a).SequenceEqual(proof.ComputeHash(b)))return 6;
                    }
                }finally{
                    foreach(var name in PayloadNames){File.Delete(Path.Combine(restore.FullName,name));File.Delete(Path.Combine(restore.FullName,name+".restore"));}
                    restore.Delete();
                }
                using var installed=File.OpenRead(Path.Combine(trial.FullName,"Foxdrop.exe"));
                using var source=File.OpenRead(Environment.ProcessPath!);
                if(!proof.ComputeHash(installed).SequenceEqual(proof.ComputeHash(source)))return 4;
                if(PayloadNames.Any(name=>new FileInfo(Path.Combine(trial.FullName,name)).Length==0))return 5;
            }
            finally
            {
                foreach(string item in PayloadNames){
                    File.Delete(Path.Combine(trial.FullName,item));File.Delete(Path.Combine(trial.FullName,item+".new"));
                }
                trial.Delete();
            }
            return 0;
        }
#endif
        if (silent)
        {
            try { InstallCore(keepExistingShortcuts: true, launch: !nolaunch, startup: null, silent: true); return 0; }
            catch (Exception ex) { File.WriteAllText(Path.Combine(Path.GetTempPath(), "FoxdropSetupError.log"), ex.ToString()); return 1; }
        }
#if UNIFIED_SETUP
        CreateInstaller(args).ShowDialog();
#else
        var ui=new System.Windows.Application();
        ui.Run(CreateInstaller(args));
#endif
        return 0;
    }

    static IEnumerable<Process> InstalledProcesses()=>Process.GetProcessesByName("Foxdrop").Where(p=>{
        try{return p.Id!=Environment.ProcessId && string.Equals(p.MainModule?.FileName,Path.Combine(InstallDir,"Foxdrop.exe"),StringComparison.OrdinalIgnoreCase);}catch{return false;}
    });
    internal static bool IsRunning()=>InstalledProcesses().Any();
    private static void RestoreFiles(string source,string target,string[] files)
    {
        foreach(string name in files){
            var dest=Path.Combine(target,name);
            File.Copy(Path.Combine(source,name),dest+".restore",true);
            // Windows can briefly hold a fresh executable while inspecting it.
            for(int attempt=0;;attempt++){
                try{File.Move(dest+".restore",dest,true);break;}
                catch(Exception e) when(attempt<6 && (e is IOException or UnauthorizedAccessException)){
                    System.Threading.Thread.Sleep(40<<attempt);
                }
            }
        }
    }
    internal static void StopFoxdrop()
    {
        foreach (var p in InstalledProcesses())
        {
            try { p.CloseMainWindow(); } catch { }
        }
        Thread.Sleep(450);
        foreach (var p in InstalledProcesses())
        {
            try { if (!p.HasExited) p.Kill(); } catch { }
        }
        Thread.Sleep(250);
    }

    internal static void InstallCore(bool keepExistingShortcuts, bool launch, bool? startup, bool silent, bool? desktopOverride = null, bool? startMenuOverride = null)
    {
        using var mutex=new Mutex(false,@"Local\Foxdrop.Install");
        try { if(!mutex.WaitOne(0))throw new IOException(Ui.T("另一个安装正在进行。")); }
        catch(AbandonedMutexException){}
        try
        {
            CheckDestination();
            var exe=Path.Combine(InstallDir,"Foxdrop.exe");
            var files=PayloadNames.Append("Uninstall.exe").Where(n=>File.Exists(Path.Combine(InstallDir,n))).ToArray();
            bool upgrade=File.Exists(exe);
            void Outcome(string value) { }
            string? backup=null;
            const string uninstall=@"Software\Microsoft\Windows\CurrentVersion\Uninstall\Foxdrop.Open";
            using var old=Registry.CurrentUser.OpenSubKey(uninstall);
            var previous=old?.GetValue("DisplayVersion") as string;
            var restore=old?.GetValueNames().ToDictionary(name=>name,name=>old.GetValue(name));
            if(upgrade)
            {
                backup=Path.Combine(InstallDir,"rollback-"+Guid.NewGuid().ToString("N"));
                Directory.CreateDirectory(backup);
                foreach(string name in files)File.Copy(Path.Combine(InstallDir,name),Path.Combine(backup,name));
            }
            try
            {
                Apply(keepExistingShortcuts,startup,silent,desktopOverride,startMenuOverride);
                if(launch)
                {
                    string token=@"Local\FoxdropReady-"+Guid.NewGuid().ToString("N");
                    using var ready=new EventWaitHandle(false,EventResetMode.ManualReset,token);
                    var start=new ProcessStartInfo(exe){WorkingDirectory=InstallDir,UseShellExecute=false};
                    start.Environment["FOXDROP_READY"]=token;
                    using var app=Process.Start(start)??throw new IOException(Ui.T("启动失败"));
                    for(int i=0;i<180 && !app.HasExited;i++)
                    {
                        if(ready.WaitOne(250) && !app.HasExited){
                            // A process can signal readiness and still crash while starting services.
                            if(app.WaitForExit(4500)){
                                if(app.ExitCode!=0)throw new IOException(Ui.T("新版在启动阶段异常退出。"));
                            }else if(upgrade && System.Version.TryParse(previous,out var before) && before<System.Version.Parse(Version))Outcome("success");
                            goto Healthy;
                        }
                    }
                    if(!app.HasExited){app.Kill();app.WaitForExit(5000);}
                    throw new IOException(Ui.T("新版未能正常启动。"));
                }
                Healthy:;
#if UNIFIED_SETUP
                Lume.PreviousBuild.Record(InstallDir,Version,previous,backup);
#endif
            }
            catch(Exception error) when(backup!=null)
            {
                StopFoxdrop();
                RestoreFiles(backup,InstallDir,files);
                using var key=Registry.CurrentUser.CreateSubKey(uninstall);
                if(restore!=null)foreach(var (name,value) in restore)if(value!=null)key.SetValue(name,value);
                if(previous!=null)key.SetValue("DisplayVersion",previous);
                Outcome("rollback");
                if(launch)Process.Start(new ProcessStartInfo(exe){WorkingDirectory=InstallDir});
                try{foreach(var name in files)File.Delete(Path.Combine(backup,name));Directory.Delete(backup);}catch{}
                throw new IOException(Ui.T("已恢复上一版本。")+Ui.Error(error),error);
            }
            if(backup!=null)try{foreach(var file in files)File.Delete(Path.Combine(backup,file));Directory.Delete(backup);}catch{}
        }
        finally{mutex.ReleaseMutex();}
    }

    private static void StagePackage(string directory)
    {
        foreach (string name in PayloadNames)
        {
            string temp = Path.Combine(directory, name + ".new");
#if UNIFIED_SETUP
            if(name=="Foxdrop.exe"){File.Copy(Environment.ProcessPath!,temp,true);continue;}
#endif
            using (Stream input = typeof(Program).Assembly.GetManifestResourceStream("Payload." + name)!)
            using (FileStream output = new(temp, FileMode.Create, FileAccess.Write, FileShare.None))
                input.CopyTo(output);
        }
        foreach (string name in PayloadNames)
            File.Move(Path.Combine(directory, name + ".new"), Path.Combine(directory, name), overwrite: true);

    }

    private static void Apply(bool keepExistingShortcuts,bool? startup,bool silent,bool? desktopOverride,bool? startMenuOverride)
    {
        bool upgrade=File.Exists(Path.Combine(InstallDir,"Foxdrop.exe"));
        Directory.CreateDirectory(InstallDir);
        var asm = Assembly.GetExecutingAssembly();
        string[] resources = asm.GetManifestResourceNames();
        foreach (string name in PayloadNames)
        {
#if UNIFIED_SETUP
            if(name=="Foxdrop.exe")continue;
#endif
            if (!resources.Contains("Payload." + name, StringComparer.OrdinalIgnoreCase))
                throw new InvalidOperationException(Ui.T("安装包缺少组件：") + name);
        }
        if (!silent) StopFoxdrop();
        else if (IsRunning()) StopFoxdrop();

        StagePackage(InstallDir);

        string exe = Path.Combine(InstallDir, "Foxdrop.exe");
#if UNIFIED_SETUP
        string uninstaller=exe;
        File.Delete(Path.Combine(InstallDir,"Uninstall.exe"));
#else
        string uninstaller = Path.Combine(InstallDir, "Uninstall.exe");
        string self = Environment.ProcessPath ?? throw new InvalidOperationException(Ui.T("安装程序路径不可用"));
        if (!string.Equals(self, uninstaller, StringComparison.OrdinalIgnoreCase))
        {
            string tmp = uninstaller + ".tmp";
            File.Copy(self, tmp, true);
            File.Move(tmp, uninstaller, true);
        }

#endif
        bool desktop = desktopOverride ?? (keepExistingShortcuts ? File.Exists(DesktopShortcut()) : true);
        bool startMenu = startMenuOverride ?? (keepExistingShortcuts && upgrade ? File.Exists(StartMenuShortcut()) : true);
        if (desktop) CreateShortcut(DesktopShortcut(), exe, InstallDir, "Foxdrop");
        if (startMenu) CreateShortcut(StartMenuShortcut(), exe, InstallDir, "Foxdrop");

        using (RegistryKey run = Registry.CurrentUser.CreateSubKey(@"Software\Microsoft\Windows\CurrentVersion\Run"))
        {
            bool shouldStart = startup ?? (run.GetValue("Foxdrop.Open") is string);
            if (shouldStart) run.SetValue("Foxdrop.Open", $"\"{exe}\"", RegistryValueKind.String);
            else run.DeleteValue("Foxdrop.Open", false);
        }

        using (RegistryKey key = Registry.CurrentUser.CreateSubKey(@"Software\Microsoft\Windows\CurrentVersion\Uninstall\Foxdrop.Open"))
        {
            key.SetValue("DisplayName", DisplayName, RegistryValueKind.String);
            key.SetValue("DisplayVersion", Version, RegistryValueKind.String);
            key.SetValue("Publisher", "Yewfox", RegistryValueKind.String);
            key.SetValue("InstallLocation", InstallDir, RegistryValueKind.String);
            key.SetValue("DisplayIcon", exe + ",0", RegistryValueKind.String);
            key.SetValue("UninstallString", $"\"{uninstaller}\" --uninstall", RegistryValueKind.String);
            key.SetValue("QuietUninstallString", $"\"{uninstaller}\" --uninstall /S", RegistryValueKind.String);
            key.SetValue("NoModify", 1, RegistryValueKind.DWord);
            key.SetValue("NoRepair", 1, RegistryValueKind.DWord);
            long sizeKb = PayloadNames.Sum(n => new FileInfo(Path.Combine(InstallDir, n)).Length) / 1024;
            key.SetValue("EstimatedSize", (int)Math.Min(int.MaxValue, sizeKb), RegistryValueKind.DWord);
        }


    }

    internal static void UninstallCore()
    {
#if UNIFIED_SETUP
        if(RegisteredDirectory()==null || !string.Equals(Environment.ProcessPath,Path.Combine(InstallDir,"Foxdrop.exe"),StringComparison.OrdinalIgnoreCase))
#else
        if(RegisteredDirectory()==null || !string.Equals(Environment.ProcessPath,Path.Combine(InstallDir,"Uninstall.exe"),StringComparison.OrdinalIgnoreCase))
#endif
            throw new IOException(Ui.T("请从 Windows 已安装的应用卸载。"));
        StopFoxdrop();
        try { Registry.CurrentUser.DeleteSubKeyTree(@"Software\Microsoft\Windows\CurrentVersion\Uninstall\Foxdrop.Open", false); } catch { }
        try
        {
            using RegistryKey? run = Registry.CurrentUser.OpenSubKey(@"Software\Microsoft\Windows\CurrentVersion\Run", writable: true);
            run?.DeleteValue("Foxdrop.Open", false);
        }
        catch { }
        #if UNIFIED_SETUP
        Lume.PreviousBuild.Record(InstallDir,Version,null,null);
#endif
        foreach (string shortcut in new[] { DesktopShortcut(), StartMenuShortcut() })
            try { if (File.Exists(shortcut)) File.Delete(shortcut); } catch { }
        foreach (string name in PayloadNames)
        {
#if UNIFIED_SETUP
            if(name=="Foxdrop.exe")continue;
#endif
            try { File.Delete(Path.Combine(InstallDir, name)); } catch { }
        }
#if UNIFIED_SETUP
        string cleaner=Path.Combine(Directory.CreateTempSubdirectory("Foxdrop-clean-").FullName,"cleanup.exe");
        using(var src=typeof(Program).Assembly.GetManifestResourceStream("Payload.Cleanup.exe")!)
        using(var dst=new FileStream(cleaner,FileMode.CreateNew,FileAccess.Write))src.CopyTo(dst);
        var start=new ProcessStartInfo(cleaner){UseShellExecute=false};
        start.ArgumentList.Add(Environment.ProcessId.ToString());
        start.ArgumentList.Add(InstallDir);
        string signal="Foxdrop-clean-"+Guid.NewGuid().ToString("N");
        using var ready=new System.Threading.EventWaitHandle(false,System.Threading.EventResetMode.ManualReset,signal);
        start.ArgumentList.Add(signal);
        using var worker=Process.Start(start);
        if(worker==null || !ready.WaitOne(5000))throw new IOException("Foxdrop cleanup failed.");
#else
        // The uninstaller executable removes itself and the directory after this process exits.
        string cmd = $"choice /t 2 /d y >nul & del /f /q \"{Path.Combine(InstallDir, "Uninstall.exe")}\" & rmdir /q \"{InstallDir}\"";
        try
        {
            Process.Start(new ProcessStartInfo("cmd.exe", "/d /c " + cmd)
            { CreateNoWindow = true, UseShellExecute = false, WindowStyle = ProcessWindowStyle.Hidden });
        }
        catch { }
#endif
    }

    private static string DesktopShortcut() => Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory), "Foxdrop Open.lnk");
    private static string StartMenuShortcut() => Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Programs), "Foxdrop Open.lnk");
    private static bool RunAtStartup()
    {
        using RegistryKey? run = Registry.CurrentUser.OpenSubKey(@"Software\Microsoft\Windows\CurrentVersion\Run");
        return run?.GetValue("Foxdrop.Open") is string;
    }

    private static void CreateShortcut(string path, string target, string workingDir, string description)
    {
        Type? shellType = Type.GetTypeFromProgID("WScript.Shell");
        if (shellType is null) return;
        dynamic shell = Activator.CreateInstance(shellType)!;
        dynamic link = shell.CreateShortcut(path);
        link.TargetPath = target;
        link.WorkingDirectory = workingDir;
        link.IconLocation = target + ",0";
        link.Description = description;
        link.Save();
        Marshal.FinalReleaseComObject(link);
        Marshal.FinalReleaseComObject(shell);
    }

    private static UpdateCard CreateInstaller(string[] args)
    {
        var card=new UpdateCard{Width=536,Title=Ui.T("Foxdrop 安装器")};
        bool fromUpdate=(args.Length is 4 or 6) && args[0]=="--from-update";
        using var theme=Registry.CurrentUser.OpenSubKey(@"Software\Microsoft\Windows\CurrentVersion\Themes\Personalize");
        card.InstallerPalette(fromUpdate?args[3]=="1":theme?.GetValue("AppsUseLightTheme") is 0,
            fromUpdate && args.Length==6 ? args[4] : null,fromUpdate && args.Length==6 ? args[5] : null);
        var point=fromUpdate && int.TryParse(args[1],out int x) && int.TryParse(args[2],out int y)
            ? new Point(x,y):Cursor.Position;
        var work=Screen.FromPoint(point).WorkingArea;
        card.Loaded+=(_,_)=>{
            var dpi=System.Windows.Media.VisualTreeHelper.GetDpi(card);
            card.Left=(work.Left+work.Width/2d)/dpi.DpiScaleX-card.ActualWidth/2;
            card.Top=work.Top/dpi.DpiScaleY+Math.Max(0,(work.Height/dpi.DpiScaleY-card.ActualHeight)/2);
        };
        bool installed=File.Exists(Path.Combine(InstallDir,"Foxdrop.exe"));
        using var current=Registry.CurrentUser.OpenSubKey(@"Software\Microsoft\Windows\CurrentVersion\Uninstall\Foxdrop.Open");
        var old=current?.GetValue("DisplayVersion") as string;
        bool same=installed && old==Version;
        bool rollback=installed && System.Version.TryParse(old,out var prior) && prior>System.Version.Parse(Version);
        string action=!installed?Ui.T("安装"):same?Ui.T("重新安装"):rollback?Ui.T("回退"):Ui.T("更新");
        card.Heading.Text=action+(Ui.IsEnglish?" Foxdrop":"Foxdrop");
        card.Detail.Text=installed?Ui.T("安装时会暂时关闭 Foxdrop，保留你的歌词和主题设置。"):Ui.T("仅为当前 Windows 用户安装，已包含运行环境，无需管理员权限。");
        card.VersionLine.Text=installed&&!same&&!string.IsNullOrWhiteSpace(old)?old+"    →    "+Version:"Foxdrop  "+Version;
        card.Badge.Text="Windows · x64";
        if(RegisteredDirectory()==null)
        {
            card.ChooseFolder.Visibility=System.Windows.Visibility.Visible;
            card.ChooseFolder.Click+=(_,_)=>{
                var picker=new Microsoft.Win32.OpenFolderDialog{Title=Ui.T("选择安装位置"),Multiselect=false};
                if(picker.ShowDialog(card)!=true)return;
                try{
                    InstallDir=Destination(picker.FolderName);
                    card.Folder.Text=InstallDir;card.Folder.ToolTip=InstallDir;
                    card.Status.Visibility=System.Windows.Visibility.Collapsed;
                }catch(Exception ex){card.Status.Text=Ui.Error(ex);card.Status.Visibility=System.Windows.Visibility.Visible;}
            };
        }
        card.Folder.Text=InstallDir;
        card.Folder.ToolTip=InstallDir;
        card.Options.Visibility=System.Windows.Visibility.Visible;
        card.DesktopLink.IsChecked=!installed||File.Exists(DesktopShortcut());
        card.MenuLink.IsChecked=!installed||File.Exists(StartMenuShortcut());
        card.Startup.IsChecked=RunAtStartup();
        card.Next.Content=Ui.IsEnglish?action:"确认"+action;
        card.Back.Content=Ui.T("取消");
        card.Proceed=async ()=>
        {
            bool launch=card.Launch.IsChecked==true,startup=card.Startup.IsChecked==true;
            bool desktop=card.DesktopLink.IsChecked==true,menu=card.MenuLink.IsChecked==true;
            card.Working=true;
            card.Options.IsEnabled=card.Next.IsEnabled=card.Back.IsEnabled=card.Dismiss.IsEnabled=false;
            card.Busy.Visibility=System.Windows.Visibility.Visible;
            card.Status.Visibility=System.Windows.Visibility.Collapsed;
            card.Heading.Text=Ui.IsEnglish?"Installing Foxdrop…":"正在"+action+"Foxdrop";
            card.Detail.Text=Ui.T("正在写入程序文件，请稍候。");
            try
            {
                await Task.Run(()=>InstallCore(true,launch,startup,true,desktop,menu));
                card.Options.Visibility=card.Back.Visibility=System.Windows.Visibility.Collapsed;
                card.Heading.Text=Ui.IsEnglish?"Setup complete":action+"完成";
                card.Detail.Text=launch?Ui.T("Foxdrop 已启动，现在可以继续听歌了。"):Ui.T("可以从安装目录启动 Foxdrop。");
                card.VersionLine.Text="Foxdrop  "+Version;
                card.Next.Content=Ui.T("完成");
                card.Proceed=card.Close;
            }
            catch(Exception ex)
            {
                card.Heading.Text=action+Ui.T("未完成");
                card.Detail.Text=Ui.T("请检查以下信息后重试。");
                card.Status.Text=Ui.Error(ex);
                card.Status.Visibility=System.Windows.Visibility.Visible;
                card.Next.Content=Ui.T("重试");
            }
            finally
            {
                card.Working=false;
                card.Busy.Visibility=System.Windows.Visibility.Collapsed;
                card.Options.IsEnabled=card.Next.IsEnabled=card.Back.IsEnabled=card.Dismiss.IsEnabled=true;
            }
        };
        return card;
    }

    internal sealed class ConfirmForm : Form
    {
        public ConfirmForm()
        {
            Text = Ui.T("卸载 Foxdrop"); ClientSize = new Size(420, 170); FormBorderStyle = FormBorderStyle.FixedDialog;
            StartPosition = FormStartPosition.CenterScreen; MaximizeBox = false; MinimizeBox = false;
            BackColor = Color.FromArgb(24, 27, 34); ForeColor = Color.FromArgb(240, 244, 250); Font = new Font("Microsoft YaHei UI", 10);
            Controls.Add(new Label { Text = Ui.T("卸载 Foxdrop 桌面挂件？\n\n程序文件和快捷方式会被移除，你的设置会保留。"), Left = 24, Top = 24, Size = new Size(370, 66) });
            var ok = new Button { Text = Ui.T("卸载"), Left = 220, Top = 112, Width = 78, DialogResult = DialogResult.OK };
            var no = new Button { Text = Ui.T("取消"), Left = 312, Top = 112, Width = 78, DialogResult = DialogResult.Cancel };
            Controls.Add(ok); Controls.Add(no); AcceptButton = ok; CancelButton = no;
        }
    }
}
