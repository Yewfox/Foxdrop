using System.ComponentModel;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Text.Json;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using Lume.Controls;
using Lume.Interop;
using Lume.Services;
using Drawing = System.Drawing;
using Imaging = System.Drawing.Imaging;
using Status = Windows.Media.Control.GlobalSystemMediaTransportControlsSessionPlaybackStatus;

namespace Lume;

public partial class MainWindow
{
    private void BuildContextMenu()
    {
        var menu = new ContextMenu { Style = (Style)FindResource("LumeContextMenu") };
        var itemStyle = (Style)FindResource("LumeMenuItem");
        var sepStyle = (Style)FindResource("LumeMenuSeparator");

        MenuItem Item(string header, Action action, bool checkedState = false)
        {
            var item = new MenuItem { Header = Ui.T(header), Style = itemStyle, IsCheckable = false, IsChecked = checkedState };
            item.Click += (_, _) => action();
            return item;
        }

        var customize = Item(Ui.T("自定义挂件…"), OpenSettings);
        customize.FontWeight = FontWeights.SemiBold;
        _menuDockLyrics = Item(Ui.T("显示任务栏歌词"), ToggleDockLyrics, _settings.DockLyricsEnabled && _settings.LyricsEnabled);
        _menuRefreshLyrics = Item(Ui.T("重新获取歌词"), () => { if (_track is not null) _ = LoadLyricsForTrackAsync(_track, true); });
        _menuHide = Item(Ui.T("收起到托盘"), HideToTray);
        _menuTopmost = Item(Ui.T("始终置顶"), ToggleTopmost, _settings.Topmost);
        _menuDesktopLayer = Item(Ui.T("显示在桌面层"), () => ApplyWindowLayer(false), !_settings.Topmost);
        _menuLocked = Item(Ui.T("锁定位置"), ToggleLocked, _settings.Locked);
        _menuStartup = Item(Ui.T("开机自启"), ToggleStartup, _settings.RunAtStartup);
        var exit = Item(Ui.T("退出 Foxdrop"), ExitApplication);
        menu.Items.Add(customize);
        menu.Items.Add(Item(StageLabel,OpenStage));
        menu.Items.Add(Item(Ui.T("功能中心"),()=>{OpenSettings();if(_settingsWindow!=null)_settingsWindow.Nav14.IsChecked=true;}));
        void QuickAction(string caption,string code,Func<bool> enabled){
            var item=Item(caption,()=>{try{HubAction(code,Toast,(_,_)=>{});}catch(Exception ex){AppLog.Info("Action "+ex.GetType().Name);}});
            item.Visibility=enabled()?Visibility.Visible:Visibility.Collapsed;
            menu.Items.Add(item);menu.Opened+=(_,_)=>item.Visibility=enabled()?Visibility.Visible:Visibility.Collapsed;
        }
        QuickAction(Ui.T("添加时间书签"),"mark",()=>_settings.StudioMark);
        QuickAction(Ui.T("收藏当前歌词"),"star",()=>_settings.StudioFavorite);
        QuickAction(Ui.T("保存歌词分享卡"),"card",()=>_settings.StudioCard);
        QuickAction(Ui.T("循环 · 设为起点 A"),"a",()=>_settings.StudioLoop);
        QuickAction(Ui.T("循环 · 设为终点 B"),"b",()=>_settings.StudioLoop&&loopA>=0);
        QuickAction(Ui.T("结束循环"),"end",()=>loopB>0);
        QuickAction(Ui.T("启动渐弱计时"),"timer",()=>_settings.StudioTimer&&sleepEnd==0);
        QuickAction(Ui.T("取消计时"),"cancel",()=>sleepEnd!=0);
        menu.Items.Add(Item(Ui.T("关于 Foxdrop"),OpenAbout));
        _discMenu=Item(Ui.T("收起为唱片"),()=>SetDiscMode(!_discMode));
        menu.Items.Add(_discMenu);
        menu.Items.Add(_menuDockLyrics);
        menu.Items.Add(_menuRefreshLyrics);
        menu.Items.Add(new Separator { Style = sepStyle });
        menu.Items.Add(_menuHide);
        menu.Items.Add(new Separator { Style = sepStyle });
        menu.Items.Add(_menuTopmost);
        menu.Items.Add(_menuDesktopLayer);
        menu.Items.Add(_menuLocked);
        menu.Items.Add(_menuStartup);
        menu.Items.Add(new Separator { Style = sepStyle });
        menu.Items.Add(exit);
        menu.Opened += (_, _) => UpdateChromeState();
        menu.Closed += (_,_) => { if(_discMode && !GlassHost.IsMouseOver) _discLeave.Start(); };
        _contextMenu = menu;
        GlassHost.ContextMenu = menu;
    }

    private void BuildTray()
    {
        _tray = new TrayService();
        _tray.ToggleVisibilityRequested += ToggleVisibilityFromTray;
        _tray.ConfigRequested += ()=>{OpenSettings();if(_settingsWindow!=null)_settingsWindow.Nav17.IsChecked=true;};
        _tray.LeftClickRequested += ()=>{if(_settings.TrayPanel)QuickPanel(false,true);else ToggleVisibilityFromTray();};
        _tray.OpenSettingsRequested += OpenSettings;
        _tray.CloudRequested+=()=>{OpenSettings();_settingsWindow?.ShowCloudOptions();};
        _tray.AboutRequested += OpenAbout;
        _tray.TopmostToggleRequested += ToggleTopmost;
        _tray.LockedToggleRequested += ToggleLocked;
        _tray.StartupToggleRequested += ToggleStartup;
        _tray.ExitRequested += ExitApplication;
    }

    private void ToggleVisibilityFromTray()
    {
        if (IsVisible && !_hiddenToTray) HideToTray();
        else ShowFromTray();
    }

    internal void HideToTray()
    {
        _hiddenToTray = true;
        ReleasePreview();
        SyncMonitoring();
        _acrylicBackdrop?.Hide();
        Hide();
        _dockLyrics?.SetHostAvailable(false);
        _floating?.Hide();
        UpdateChromeState();
    }

    internal void ShowFromTray()
    {
        _hiddenToTray = false;
        SyncMonitoring();
        if (!IsVisible) Show();
        Opacity = 1;
        if (WindowState == WindowState.Minimized) WindowState = WindowState.Normal;
        Activate();
        UpdateAcrylicHost();
        UpdateChromeState();
        _dockLyrics?.SetHostAvailable(_stage==null && !_songHidden && !_resting);
    }

    private bool AutoInkEnabled => (!Bare && _settings.Appearance == GlassAppearance.Auto) ||
            ((Bare || _settings.Appearance == GlassAppearance.Transparent) && _settings.TransparentInk == TaskbarInkMode.Auto);
    private void SyncMonitoring()
    {
        bool auto=AutoInkEnabled;
        if(!auto)UpdateLocalControls(false);
        _inkTimer.IsEnabled = !_songHidden && (auto||_settings.RoomLight||_settings.AutoFrost) && !_resting && !_hiddenToTray && _initialized && (!_discMode || _discPreview);
        _backgroundInk.Invalidate();
    }

    internal void ToggleTopmost()
    {
        ApplyWindowLayer(!Topmost);
    }

    private void ApplyWindowLayer(bool topmost)
    {
        Topmost = topmost;
        _settings.Topmost = topmost;
        if (_acrylicBackdrop is not null) _acrylicBackdrop.DesktopLayer = !topmost;
        if (_hwnd != IntPtr.Zero)
            NativeMethods.SetWindowPos(_hwnd, topmost ? new IntPtr(-1) : new IntPtr(1), 0, 0, 0, 0, 0x10 | 0x1 | 0x2);
        UpdateAcrylicHost();
        UpdateChromeState();
        PersistSettings();
        AppLog.Info($"Window layer -> {(topmost ? "always topmost" : "desktop layer")}");
    }

    internal void ToggleLocked()
    {
        _settings.Locked = !_settings.Locked;
        UpdateChromeState();
        PersistSettings();
        AppLog.Info($"Locked -> {_settings.Locked}");
    }

    internal void ToggleStartup()
    {
        bool target = !_settings.RunAtStartup;
        if (StartupService.SetEnabled(target))
        {
            _settings.RunAtStartup = target;
        }
        else
        {
            _settings.RunAtStartup = StartupService.IsEnabled();
        }
        UpdateChromeState();
        PersistSettings();
        AppLog.Info($"Startup -> {_settings.RunAtStartup}");
    }

    private void ExitApplication()
    {
        if (_exiting) return;
        PrepareForExit();
        
        _tray?.Dispose();
        _tray = null;
        Application.Current.Shutdown();
    }

    internal void PrepareForExit()
    {
        _exiting = true;
        PersistSettings();
    }

    internal void CloseForTest()
    {
        _exiting = true;
        Close();
    }

    private void UpdateChromeState()
    {
        GlassHost.Cursor = _discMode ? Cursors.Hand : _settings.Locked ? Cursors.Arrow : Cursors.SizeAll;
        if(_discMenu!=null) _discMenu.Header=_discMode?Ui.T("固定展开"):Ui.T("收起为唱片");
        if (_menuTopmost is not null) _menuTopmost.IsChecked = Topmost;
        if (_menuDesktopLayer is not null) _menuDesktopLayer.IsChecked = !Topmost;
        if (_menuLocked is not null) _menuLocked.IsChecked = _settings.Locked;
        if (_menuStartup is not null) _menuStartup.IsChecked = _settings.RunAtStartup;
        if (_menuDockLyrics is not null) _menuDockLyrics.IsChecked = _settings.DockLyricsEnabled && _settings.LyricsEnabled;
        if (_menuRefreshLyrics is not null) _menuRefreshLyrics.IsEnabled = _track is not null && _playback.HasSession && _settings.LyricsEnabled;
        _tray?.UpdateState(IsVisible && !_hiddenToTray, Topmost, _settings.Locked, _settings.RunAtStartup);
    }

    internal void ToggleDockLyrics()
    {
        if (_settings.DockLyricsEnabled && _settings.LyricsEnabled)
        {
            _settings.DockLyricsEnabled = false;
        }
        else
        {
            _settings.LyricsEnabled = true;
            _settings.DockLyricsEnabled = true;
        }
        _appliedLyricsEnabled = _settings.LyricsEnabled;
        _appliedDockLyricsEnabled = _settings.DockLyricsEnabled;
        RefreshDockConfiguration(reloadLyrics: _settings.DockLyricsEnabled);
        UpdateChromeState();
        ScheduleSave();
        AppLog.Info($"Taskbar lyrics -> {_settings.DockLyricsEnabled}");
    }
}
