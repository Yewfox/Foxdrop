using System.Diagnostics;
using System.IO;
using System.Security.Cryptography;
using System.Windows;

namespace Lume;

internal static class PreviousBuild
{
    internal static string? Available(string directory,string current,bool verify=false)
    {
        try{
            string[] info=File.ReadAllLines(Path.Combine(directory,"Foxdrop.previous.info"));
            var package=Path.Combine(directory,"Foxdrop.previous.bin");
            if(info.Length!=3||info[0]!=current||!Version.TryParse(info[1],out var prior)||prior>=Version.Parse(current)
                ||!File.Exists(package)||FileBuild(package)!=info[1])return null;
            if(verify&&Hash(package)!=info[2])return null;
            return info[1];
        }catch{return null;}
    }
    static string FileBuild(string path){
        var info=FileVersionInfo.GetVersionInfo(path);
        return $"{info.FileMajorPart}.{info.FileMinorPart}.{info.FileBuildPart}";
    }
    static string Hash(string path){using var stream=File.OpenRead(path);return Convert.ToHexString(SHA256.HashData(stream));}
    internal static void Record(string directory,string current,string? previous,string? backup)
    {
        var meta=Path.Combine(directory,"Foxdrop.previous.info");
        var package=Path.Combine(directory,"Foxdrop.previous.bin");
        try{
            if(previous==current&&backup!=null&&Available(directory,current)!=null)return;
            File.Delete(meta);File.Delete(package);
            if(backup==null||!Version.TryParse(previous,out var prior)||prior>=Version.Parse(current))return;
            var path=Path.Combine(backup,"Foxdrop.exe");
            if(FileBuild(path)!=previous)return;
            string digest=Hash(path);
            File.Move(path,package);
            File.WriteAllLines(meta,new[]{current,previous,digest});
        }catch(IOException){}catch(UnauthorizedAccessException){}
    }
    internal static string Prepare(string folder,string current,string expected)
    {
        using var locked=File.OpenRead(Path.Combine(folder,"Foxdrop.previous.bin"));
        if(Available(folder,current,true)!=expected)throw new InvalidDataException();
        var file=Path.Combine(Directory.CreateTempSubdirectory("Foxdrop-").FullName,"Foxdrop-"+expected+".exe");
        using(var dest=new FileStream(file,FileMode.CreateNew,FileAccess.Write,FileShare.None))locked.CopyTo(dest);
        return file;
    }
}
public partial class SettingsWindow
{
    string? priorBuild;
    bool reverting;
    void ShowPreviousBuild(){
        priorBuild=PreviousBuild.Available(AppContext.BaseDirectory,Setup.Program.Version);
        RevertButton.Content=priorBuild==null?Ui.T("暂无可回退版本"):Ui.T("回退至 ")+priorBuild;
        RevertButton.IsEnabled=!reverting&&priorBuild!=null;
    }
    async System.Threading.Tasks.Task RevertOnce(){
        if(reverting||priorBuild is not string previous)return;
        if(MessageBox.Show(this,Ui.T("即将校验并打开上一次升级前的安装包。请先保存配置。")+"\n"+Setup.Program.Version+" → "+previous,
            Ui.T("回退正式版"),MessageBoxButton.OKCancel)!=MessageBoxResult.OK)return;
        reverting=true;RevertButton.IsEnabled=false;
        try{
            var path=await System.Threading.Tasks.Task.Run(()=>PreviousBuild.Prepare(AppContext.BaseDirectory,Setup.Program.Version,previous));
            if(!IsVisible)return;
            var center=PointToScreen(new Point(ActualWidth/2,ActualHeight/2));
            Process.Start(new ProcessStartInfo(path,$"--from-update {(int)center.X} {(int)center.Y} {(_darkSheet?1:0)}"){UseShellExecute=true});
        }catch{GuideNote.Text=Ui.T("上一个安装包不可用或校验失败。");}
        finally{reverting=false;ShowPreviousBuild();}
    }
}
