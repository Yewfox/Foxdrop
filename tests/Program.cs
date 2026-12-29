using System;
using System.Windows;
using System.Windows.Controls;
using Lume;
using Lume.Services;

class Checks
{
    [STAThread]
    static void Main()
    {
        Environment.SetEnvironmentVariable("LUME_STATE_DIR",System.IO.Directory.CreateTempSubdirectory().FullName);
        Environment.SetEnvironmentVariable("LUME_DISABLE_MEDIA","1");
        var app=new Application { ShutdownMode=ShutdownMode.OnExplicitShutdown };
        foreach(var name in new[]{"Tokens","Controls"})
            app.Resources.MergedDictionaries.Add(new ResourceDictionary { Source=new Uri($"/Foxdrop;component/Themes/{name}.xaml",UriKind.Relative) });
        var model=new WidgetSettings();
        if(model.OnlineArtwork || model.LyricsOnline)throw new Exception("Online defaults");
        var shared=ConfigCode.Encode(new WidgetSettings { OnlineArtwork=true, LyricsOnline=true, WidgetWidth=483 });
        ConfigCode.Apply(model,ConfigCode.Decode(shared));
        if(model.OnlineArtwork || model.LyricsOnline || model.WidgetWidth!=483)throw new Exception("Config isolation");
        var sheet=new SettingsWindow(model,_=>{}){ShowActivated=false,WindowStartupLocation=WindowStartupLocation.Manual,Left=-8000};
        sheet.Show();
        foreach(int i in new[]{0,1,2,3,4,5,6,7,8,9,10,11,12,14,15,17}){
            ((RadioButton)sheet.FindName("Nav"+i)).IsChecked=true;
            sheet.UpdateLayout();
            if(!sheet.Pages.Children[i].IsVisible)throw new Exception("Navigation "+i);
        }
        sheet.Close();
        Console.WriteLine("PASS local config, permissions, settings pages");
    }
}
