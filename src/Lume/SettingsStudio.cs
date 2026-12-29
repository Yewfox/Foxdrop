using System.Diagnostics;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Media.Effects;
using System.Windows.Threading;
using Lume.Services;

namespace Lume;

public partial class SettingsWindow
{
    private bool _studioReady,_observing;
    private int _frames;
    private long _lastReading;
    private TimeSpan _lastCpu;
    private readonly DispatcherTimer _readout=new(DispatcherPriority.Background){Interval=TimeSpan.FromSeconds(1)};
    private void InitStudio(){
        _studioReady=true;
        Loaded+=(_,_)=>RefreshStudio();
        IsVisibleChanged+=(_,_)=>RefreshStudio();
        _readout.Tick+=(_,_)=>ReadStudio();
        Closed+=(_,_)=>{Watch(false);_readout.Stop();};
    }
    private void RefreshStudio(){
        if(!_studioReady||_loading)return;
        bool active=IsVisible&&IsLoaded;
        Watch(active&&_page==11);
        _readout.IsEnabled=active&&(_page==11||_page==7||(_page==2&&_settings.ShowProvider));
        ProviderLabel.Visibility=_settings.ShowProvider?Visibility.Visible:Visibility.Collapsed;
        if(active&&_page!=11)ReadStudio();
    }
    private void OnRender(object? sender,EventArgs args)=>_frames++;
    private void Watch(bool on){
        if(_observing==on)return;
        _observing=on;
        (Owner as MainWindow)?.ObserveGpu(on);
        if(on){
            _lastReading=Environment.TickCount64;
            using var current=Process.GetCurrentProcess();_lastCpu=current.TotalProcessorTime;
            _frames=0;Metrics.Text=Ui.T("正在采样…");CompositionTarget.Rendering+=OnRender;
        }else CompositionTarget.Rendering-=OnRender;
    }
    private void ReadStudio(){
        if(Owner is not MainWindow player)return;
        if(_page==2){ProviderLabel.Text=player.LyricInfo();return;}
        if(_page==7){PassStatus.Text=player.PassInfo;return;}
        if(!_observing)return;
        using var p=Process.GetCurrentProcess();
        var now=Environment.TickCount64;
        double ms=Math.Max(1,now-_lastReading);
        double cpu=(p.TotalProcessorTime-_lastCpu).TotalMilliseconds*100/(ms*Environment.ProcessorCount);
        static string P(double value)=>value<0?Ui.T("暂无数据"):$"{value:0.00}%";
        Metrics.Text=$"CPU     {cpu:0.00}{Ui.T("%      ·      工作集   ")}{p.WorkingSet64/1048576d:0.0} MB\n"+
            $"Foxdrop GPU     {P(player.AppGpu)}{Ui.T("\n桌面合成器     ")}{P(player.DesktopGpu)}{Ui.T("\n系统 3D 引擎     ")}{P(player.SystemGpu)}\n"+
            $"{Ui.T("界面刷新     ")}{_frames*1000/ms:0}{Ui.T(" FPS      ·      动效上限   ")}{_settings.MotionRate} FPS\n"+
            $"{Ui.T("全屏省电     ")}{(_settings.PowerLimited?Ui.T("启用中"):Ui.T("未触发"))}";
        _lastReading=now;_lastCpu=p.TotalProcessorTime;_frames=0;
    }
}