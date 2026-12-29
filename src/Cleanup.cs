using System;
using System.IO;
using System.Diagnostics;
class Cleanup {
    static int Main(string[] args) {
        int pid;
        if(args.Length!=3 || !int.TryParse(args[0],out pid))return 2;
        string dir=Path.GetFullPath(args[1]);
        if(dir==Path.GetPathRoot(dir) || dir.StartsWith(@"\\") || !Directory.Exists(dir))return 2;
        string file=Path.Combine(dir,"Foxdrop.exe");
        try {
            using(var player=Process.GetProcessById(pid)) {
                if(!string.Equals(player.MainModule.FileName,file,StringComparison.OrdinalIgnoreCase))return 3;
                using(var ready=System.Threading.EventWaitHandle.OpenExisting(args[2]))ready.Set();
                if(!player.WaitForExit(30000))return 4;
            }
        } catch(ArgumentException) {return 3;}
        if(Microsoft.Win32.Registry.CurrentUser.OpenSubKey(@"Software\Microsoft\Windows\CurrentVersion\Uninstall\Foxdrop.Open")!=null)return 5;
        for(int i=0;i<25;i++){
            try{File.Delete(file);break;}catch(IOException){System.Threading.Thread.Sleep(100);}
        }
        try{Directory.Delete(dir,false);}catch(IOException){}
        return File.Exists(file)?1:0;
    }
}
