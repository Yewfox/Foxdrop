using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using Lume.Services;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Interop;
using System.Windows.Data;
using Lume.Interop;
using Lume.Controls;

namespace Lume;

public partial class SettingsWindow : Window
{
    private readonly WidgetSettings _settings;
    private readonly Action<WidgetSettings> _onChanged;
    private bool _loading = true;

    public SettingsWindow(WidgetSettings settings, Action<WidgetSettings> onChanged)
    {
        _settings = settings;
        _onChanged = onChanged;
        InitializeComponent();
        Resources["LayoutGlass"]=Ui.T("玻璃卡片");
        Resources["LayoutBorderless"]=Ui.T("无边界");
        Resources["LayoutCapsule"]=Ui.T("轻量胶囊");
        OverviewCover.Fill=AlbumImage;
        RefreshCloud();
        Nav8.Checked+=(_,_)=>RefreshCloud();
        AboutVersion.Text=typeof(SettingsWindow).Assembly.GetName().Version!.ToString(3);
        _sheenDelay.Tick+=(_,_)=>{
            _sheenDelay.Stop();
            if(IsVisible && _settings.GlassSheen)GlassSheenPreview?.Invoke();
        };
        PreviewMouseDown+=(_,_)=>{
            if(FindText.Text.Length>0&&!FindHost.IsMouseOver&&!SearchLayer.IsMouseOver)FindText.Clear();
        };
        InitializeSheet();
        InitStudio();
        BuildHub();
        BuildV2();
        OrganizeSections();
        InitSheetMotion();
        Activated+=(_,_)=>SyncQuick();
        LoadFromSettings();
        _loading = false;
        SyncTools();RefreshSlots();
        LanguageButton.Content=Ui.IsEnglish?"Chinese":"English";
        NowTitle.Text=Ui.T("未在播放");
        Ui.Apply(this);
    }

    private void ChangeLanguage(object sender,RoutedEventArgs e)
    {
        try{ Ui.Change(!Ui.IsEnglish); }
        catch(Exception error){MessageBox.Show(this,Ui.Error(error),"Foxdrop");return;}
        if(Owner is MainWindow player){
            var page=_page;
            Close();
            player.Dispatcher.InvokeAsync(()=>player.ReopenLanguage(page));
        }
    }

    private readonly Lazy<string[]> Families=new(()=>Fonts.SystemFontFamilies
        .Select(f=>f.FamilyNames.TryGetValue(System.Windows.Markup.XmlLanguage.GetLanguage(Ui.IsEnglish?"en-us":"zh-cn"),out var name)?name:f.Source)
        .Distinct().OrderBy(v=>v).Prepend(Ui.T("系统默认")).ToArray());
    private void FamilyChanged(object sender, SelectionChangedEventArgs e)
    {
        if(_loading || sender is not ComboBox {SelectedItem:string name}) return;
        if(name==Ui.T("系统默认")) name="系统默认";
        if(sender==DockFamilyBox) _settings.DockFamily=name;
        else _settings.DesktopFamily=name;
        Notify();
    }

    private void Notify()
    {
        if (_loading) return;
        SyncTools();
        UpdateLyricSample();
        _onChanged(_settings);
        RefreshStudio();
    }

    private void InitializeSheet()
    {
        var work=SystemParameters.WorkArea;
        double fit=Math.Min(1,Math.Min((work.Width-24)/Width,(work.Height-24)/Height));
        if(fit<1 && fit>0){
            Width*=fit;Height*=fit;Sheet.LayoutTransform=new ScaleTransform(fit,fit);
        }
        MaxHeight=Math.Max(340,SystemParameters.WorkArea.Height-24);
        MaxWidth=Math.Max(540,SystemParameters.WorkArea.Width-24);
        Nav15.IsChecked=true;
        SourceInitialized+=(_,_)=>{
            _sheetHwnd=new WindowInteropHelper(this).Handle;
            _glass=new NativeAcrylicBackdrop();
            bool dark=Microsoft.Win32.Registry.GetValue(
                @"HKEY_CURRENT_USER\Software\Microsoft\Windows\CurrentVersion\Themes\Personalize",
                "AppsUseLightTheme",1) is int mode && mode==0;
            SetSheetTheme(dark);
            if(Owner is MainWindow player)
            {
                NowTitle.SetBinding(TextBlock.TextProperty,new Binding("Text"){Source=player.TitleText});
                NowArtist.SetBinding(TextBlock.TextProperty,new Binding("Text"){Source=player.ArtistText});
                BindingOperations.SetBinding(AlbumImage,ImageBrush.ImageSourceProperty,new Binding("Source"){Source=player.CoverImage});
            }
        };
        Loaded+=(_,_)=>UpdateGlass(true);
        LocationChanged+=(_,_)=>UpdateGlass();
        SizeChanged+=(_,_)=>UpdateGlass();
        DpiChanged+=(_,_)=>Dispatcher.BeginInvoke(()=>UpdateGlass(true));
        IsVisibleChanged+=(_,_)=>UpdateGlass();
        Activated+=(_,_)=>UpdateGlass(true);
        Deactivated+=(_,_)=>_glass?.Hide();
        StateChanged+=(_,_)=>UpdateGlass(true);
        Closed+=(_,_)=>{ _sheenDelay.Stop(); StopSample(); _glass?.Dispose(); _glass=null; };
    }

    private void UpdateGlass(bool refresh=false)
    {
        if(_glass==null || !HasGlass) return;
        if(!IsActive || !IsVisible || WindowState==WindowState.Minimized){ _glass.Hide(); return; }
        if(!NativeMethods.GetWindowRect(_sheetHwnd,out var bounds)) return;
        double dpi=VisualTreeHelper.GetDpi(this).DpiScaleX;
        if(refresh || !_glass.IsOrderedFor(_sheetHwnd))
            _glass.SetMaterial(32,1,0,!_darkSheet,dpi,true,1.08,.8);
        _glass.Place(bounds.Left,bounds.Top,bounds.Right-bounds.Left,bounds.Bottom-bounds.Top,30,dpi);
        _glass.PlaceBelow(_sheetHwnd);
    }

    internal void SetSheetTheme(bool dark)
    {
        _darkSheet=dark;
        UpdateLyricSample();
        void Tone(string name,string light,string night)
            => Resources[name]=new SolidColorBrush((Color)ColorConverter.ConvertFromString(dark?night:light));
        Tone("Body",HasGlass?"#F4F5F6FA":"#F5F6FA",HasGlass?"#F2191B21":"#191B21");
        Tone("Side","#AFE6F2EE","#80102020");
        Tone("Ink","#1E2230","#F3F4FA");
        Tone("Muted","#60677B","#BBC0D2");
        Tone("DropPanel","#FCFFFE","#223132");
        Tone("Accent","#087766","#71DCC2");
        Tone("OnAccent","#FFFFFF","#0F332C");
        Tone("Plate","#F8FFFFFF","#12FFFFFF");
        Tone("LineInk","#19225349","#16FFFFFF");
        Tone("TrackInk","#10232B4A","#15FFFFFF");
        Tone("SelectInk","#D1CDEDE4","#253DDBAF");
        Tone("ControlTrack","#38255247","#43FFFFFF");
        Tone("HoverInk","#10247866","#10FFFFFF");
        ApplyAlbumTheme(false);
    }

    internal void ShowAbout()=>Nav9.IsChecked=true;

    private void Navigate(object sender,RoutedEventArgs e)
    {
        if(sender is not RadioButton selected || !int.TryParse(selected.Name.AsSpan(3),out int index) || _page==index) return;

        FindText.Clear();
        if(_recording>=0)EndRecording();
        if(_page==3) StopSample();
        if(_page>=0) Pages.Children[_page].Visibility=Visibility.Collapsed;
        _page=index;
        var page=(FrameworkElement)Pages.Children[index];
        ShowSection(index);
        page.Visibility=Visibility.Visible;
        SheetScroll.ScrollToTop();
        if(index==14)SyncHub();
        if(index==2 && _settings.EditLines)LoadCues();
        if(index==3) UpdateLyricSample();
        RefreshStudio();
        EnterPage(page);
    }

    private void UpdateDelay()
    {
        SleepPanel.Visibility=_settings.PauseSleep ? Visibility.Visible : Visibility.Collapsed;
        SleepLabel.Text=$"{_settings.SleepDelay}{Ui.T(" 秒")}";
        DelayPanel.Visibility = _settings.AutoFold ? Visibility.Visible : Visibility.Collapsed;
        DelayLabel.Text = $"{_settings.AutoFoldSeconds}{Ui.T(" 秒")}";
    }

    private void DelayChanged(object sender, RoutedPropertyChangedEventArgs<double> e)
    {
        if (_loading) return;
        if(sender==SleepSlider) _settings.SleepDelay=(int)Math.Round(e.NewValue);
        else _settings.AutoFoldSeconds = (int)Math.Round(e.NewValue);
        UpdateDelay();
        Notify();
    }

    private void Appearance_Checked(object sender, RoutedEventArgs e)
    {
        if (_loading || sender is not RadioButton { Tag: string tag } || !Enum.TryParse(tag, out GlassAppearance value)) return;
        _settings.Appearance = value;
        UpdateDependentOptionStates();
        Notify();
    }

    private void Ink_Checked(object sender, RoutedEventArgs e)
    {
        if (_loading || sender is not RadioButton { Tag: string tag } || !Enum.TryParse(tag, out TaskbarInkMode ink)) return;
        _settings.TransparentInk = ink;
        Notify();
    }

    private void PointerGlow_Changed(object sender, RoutedEventArgs e)
    {
        if (_loading) return;
        _settings.PointerGlow = PointerGlowSwitch.IsChecked == true;
        Notify();
    }

    private void ResetButton_Click(object sender, RoutedEventArgs e)
    {
        var defaults = new WidgetSettings();
        _settings.ResetPreferences(defaults);
        for(int i=0;i<3;i++)_setKey?.Invoke(i,0);
        for(int i=0;i<3;i++)_setKey?.Invoke(i,defaults.TransportKeys[i]);
        EndRecording();
        SyncHub();
        LoadFromSettings();
        Notify();ExtrasEdited?.Invoke();
    }

    private void DoneButton_Click(object sender, RoutedEventArgs e) => Close();
    private void CloseButton_Click(object sender, RoutedEventArgs e) => Close();

    private void Header_MouseLeftButtonDown(object sender, MouseButtonEventArgs e)
    {
        if (e.ChangedButton != MouseButton.Left) return;
        if(FindHost.IsMouseOver)return;
        try { DragMove(); } catch (InvalidOperationException) { }
    }

    private void Window_PreviewKeyDown(object sender, KeyEventArgs e)
    {
        if(HandleRecording(e))return;
        if(FindHost.IsVisible && e.Key==Key.F && Keyboard.Modifiers==ModifierKeys.Control){
            FindText.Focus();FindText.SelectAll();e.Handled=true;return;
        }
        if(e.Key==Key.Escape&&FindText.Text.Length!=0){
            FindText.Clear();FindText.Focus();e.Handled=true;return;
        }
        if(e.Key==Key.Enter&&FindText.IsKeyboardFocused&&Found.Children.Count>0&&Found.Children[0] is Button hit){
            hit.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));e.Handled=true;return;
        }
        if (e.Key == Key.Escape)
        {
            Close();
            e.Handled = true;
        }
    }
}
