namespace Lume;

internal static class WindowsEdition
{
#if FOXDROP_WIN10
    internal const bool Package10 = true;
#else
    internal const bool Package10 = false;
#endif
    internal static bool Is10 => !OperatingSystem.IsWindowsVersionAtLeast(10,0,22000);
    internal static bool Matches(int build,bool ten) => build >= 19041 && (build < 22000) == ten;
    internal static bool AllowSetup(string[] args)
    {
        if(args.Any(a=>a is "--verify-package" or "--uninstall" or "/uninstall") ||
           Matches(Environment.OSVersion.Version.Build,Package10))return true;
        if(!args.Any(a=>a is "--silent" or "/S"))
            System.Windows.MessageBox.Show(System.Globalization.CultureInfo.CurrentUICulture.TwoLetterISOLanguageName=="zh"
              ? "请下载与系统匹配的安装包。支持 Windows 10 2004 及以上版本或 Windows 11，均为 x64。"
              : "Please download the matching installer for Windows 10 version 2004 or newer, or Windows 11 (x64).", "Foxdrop");
        return false;
    }
}
