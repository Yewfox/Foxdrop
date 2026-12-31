using System;
using System.Windows;
using System.Windows.Controls;
using Lume;
using Lume.Services;

class Checks
{
    static void Audit(DependencyObject root)
    {
        var seen=new System.Collections.Generic.HashSet<DependencyObject>();
        void Visit(DependencyObject node){
            if(!seen.Add(node))return;
            void Check(object value){
                if(value is string s && Ui.HasHan(s))throw new Exception($"HAN {node.GetType().Name} {(node as FrameworkElement)?.Name} {s}");
            }
            if(node is FrameworkElement e){
                Check(e.ToolTip);
                Check(System.Windows.Automation.AutomationProperties.GetName(e));
                Check(System.Windows.Automation.AutomationProperties.GetHelpText(e));
            }
            if(node is TextBlock t)Check(t.Text);
            if(node is ContentControl c)Check(c.Content);
            if(node is HeaderedContentControl h)Check(h.Header);
            if(node is ComboBox box)foreach(var item in box.Items)Check(item);
            if(node is Window w)Check(w.Title);
            foreach(var item in LogicalTreeHelper.GetChildren(node))if(item is DependencyObject child)Visit(child);
        }
        Visit(root);
    }
    [STAThread]
    static void Main()
    {
        Environment.SetEnvironmentVariable("LUME_STATE_DIR",System.IO.Directory.CreateTempSubdirectory().FullName);
        Environment.SetEnvironmentVariable("LUME_DISABLE_MEDIA","1");
        var app=new Application { ShutdownMode=ShutdownMode.OnExplicitShutdown };
        foreach(var name in new[]{"Tokens","Controls"})
            app.Resources.MergedDictionaries.Add(new ResourceDictionary { Source=new Uri($"/Foxdrop;component/Themes/{name}.xaml",UriKind.Relative) });
        var parent=Environment.GetEnvironmentVariable("LUME_STATE_DIR");
        var custom=Lume.Setup.Program.Destination(System.IO.Path.Combine(parent,"My Music 音乐"));
        if(!custom.EndsWith("Foxdrop Open") || custom!=Lume.Setup.Program.Destination(custom))
            throw new Exception("Custom install directory");
        var warm=System.Windows.Media.Color.FromRgb(217,95,44);
        var light=Lume.Controls.BeatVisual.ResolveColor(0,false,warm);
        var dark=Lume.Controls.BeatVisual.ResolveColor(0,true,warm);
        if(light.R<=light.B || light.B<195 || dark.R>80 || dark.R<=dark.B)
            throw new Exception("Local visualizer contrast");
        var model=new WidgetSettings();
        if(model.OnlineArtwork || model.LyricsOnline)throw new Exception("Online defaults");
        var shared=ConfigCode.Encode(new WidgetSettings { OnlineArtwork=true, LyricsOnline=true, WidgetWidth=483 });
        ConfigCode.Apply(model,ConfigCode.Decode(shared));
        if(model.OnlineArtwork || model.LyricsOnline || model.WidgetWidth!=483)throw new Exception("Config isolation");
        foreach(bool english in new[]{true,false}){
        Ui.Change(english);
        var sheet=new SettingsWindow(model,_=>{}){ShowActivated=false,WindowStartupLocation=WindowStartupLocation.Manual,Left=-8000};
        sheet.Show();
        foreach(int i in new[]{0,1,2,3,4,5,6,7,8,9,10,11,12,14,15,17}){
            ((RadioButton)sheet.FindName("Nav"+i)).IsChecked=true;
            sheet.UpdateLayout();
            if(!sheet.Pages.Children[i].IsVisible)throw new Exception("Navigation "+i);
        }
        if(sheet.Nav3.Content.ToString()!=(english?"Animation":"歌词动效"))throw new Exception("Translation");
        sheet.FindText.Text=english?"glow":"泛光";
        if(sheet.Found.Children.Count==0)throw new Exception("Search");
        if(english){
            Audit(sheet);
            Audit(new UpdateCard());
            if(Ui.HasHan(Ui.Error(new System.IO.IOException("读取失败"))) || Ui.HasHan(Ui.Provider("网易云本机 YRC")))throw new Exception("Dynamic labels");
        }
        sheet.Close();
        }
        Console.WriteLine("PASS local config, permissions, settings pages");
    }
}
