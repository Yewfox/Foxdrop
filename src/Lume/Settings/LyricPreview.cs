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

public partial class SettingsWindow
{
    private readonly LyricFlow _sampleFlow=new();
    private readonly LyricsDocument SampleSong=new(new[]{
        new LyricLine(TimeSpan.Zero,Ui.T("微风吹过安静的夜晚"),new LyricWord[]{
            new(0,360,0,1),new(360,620,1,1),new(980,260,2,1),new(1240,270,3,1),
            new(1510,180,4,1),new(1690,170,5,1),new(1860,155,6,1),new(2015,410,7,1),new(2425,1180,8,1)})},
        true,false,Ui.T("预览"),"");

    private void StopSample()
    {
        if(LyricSample.Tag is CancellationTokenSource cancel)cancel.Cancel();
        LyricSample.Tag=null;
    }
    private void ReplayMotion(object sender,MouseButtonEventArgs e)=>UpdateLyricSample();

    private void UpdateLyricSample()
    {
        if(_page!=3 || _loading)return;
        StopSample();
        var ink=_darkSheet ? Colors.White : Color.FromRgb(29,43,64);
        LyricSample.Foreground=new SolidColorBrush(ink);
        LyricSample.Effect=LyricEdge.For(true,_settings.LyricEdgeStrength,_settings.LyricHalo);
        _sampleFlow.Prepare(LyricSample,SampleSong,0,284,0,_settings.WordGlow,4,_settings);
        if(!IsLoaded || !SystemParameters.ClientAreaAnimation || _settings.PowerLimited)
        {
            _sampleFlow.Update(1.52,true);
            return;
        }
        var cancel=new CancellationTokenSource();
        LyricSample.Tag=cancel;
        _sampleFlow.Update(0,true);
        _=FrameClock.RunAsync(LyricSample,cancel,3605,Math.Min(90,_settings.LyricFps),
            ms=>_sampleFlow.Update(ms*.001,true));
    }

    private void UpdateMotionControls()
    {
        var style=_settings.MotionStyle;
        bool loading=_loading;
        _loading=true;
        ZoomSlider.Value=_settings.StyleZoom;
        ZoomValue.Text=$"+{_settings.StyleZoom:0}%";
        _loading=loading;
        ZoomRow.Visibility=style==LyricMotion.Light?Visibility.Collapsed:Visibility.Visible;
        RhythmRow.Visibility=style is LyricMotion.Dock or LyricMotion.Smart?Visibility.Collapsed:Visibility.Visible;
        MotionHint.Text=style switch
        {
            LyricMotion.Wave=>Ui.T("相邻文字依次浮起，波峰沿着整句滑动。"),
            LyricMotion.Light=>Ui.T("保持字形和位置不变，光线跟随演唱移动。"),
            LyricMotion.Smart=>Ui.T("慢歌轻轻浮起，快歌逐渐收小，密集段落以染色为主。"),
            LyricMotion.Dock=>Ui.T("保留原来的放大和左右让位，独立记住放大幅度。"),
            _=>Ui.T("当前字轻轻浮起。开启自适应后，快歌和估算歌词会减弱放大。")
        };
    }

    private void MotionChanged(object sender,RoutedEventArgs e)
    {
        if(_loading)return;
        if(sender is RadioButton {Tag:string value})_settings.MotionStyle=Enum.Parse<LyricMotion>(value);
        _settings.RhythmAssist=RhythmSwitch.IsChecked==true;
        UpdateMotionControls();
        if(!WordGlowSwitch.IsChecked.GetValueOrDefault())
        {
            WordGlowSwitch.IsChecked=true;
            return;
        }
        UpdateLyricSample();
        if(ZoomPreview!=null)ZoomPreview.Invoke();
        else Notify();
    }

    internal void ShowTiming(LyricsDocument? doc,bool loading)
    {
        int timed=doc?.Lines.Count(line=>line.Words is { Length:>0 })??0;
        TimingSource.Text=loading?Ui.T("正在读取歌词时间信息…"):
            doc==null || !doc.HasContent?Ui.T("当前没有歌词"):
            doc.Instrumental?Ui.T("纯音乐"):
            !doc.IsSynced?(Ui.IsEnglish?$"{Ui.Provider(doc.Provider)} · Unsynced":$"{Ui.Provider(doc.Provider)} · 无同步时间"):
            timed==0?(Ui.IsEnglish?$"{Ui.Provider(doc.Provider)} · Line timing, estimated words":$"{Ui.Provider(doc.Provider)} · 只有逐行时间，逐字位置由程序估算"):
            timed==doc.Lines.Count?(Ui.IsEnglish?$"{Ui.Provider(doc.Provider)} · All {timed} lines timed by word":$"{Ui.Provider(doc.Provider)} · 全部 {timed} 行带有字词时间"):
            (Ui.IsEnglish?$"{Ui.Provider(doc.Provider)} · {timed} of {doc.Lines.Count} lines timed by word":$"{Ui.Provider(doc.Provider)} · {timed} / {doc.Lines.Count} 行带有字词时间，其余按行估算");
    }

    internal void UpdateColors()
    {
        UpdateLyricSample();
        SweepPanel.Visibility=_settings.CustomLyricColor ? Visibility.Visible : Visibility.Collapsed;
        ColorChoices.Visibility=_settings.SweepMode is LyricColorMode.Solid or LyricColorMode.Gradient ? Visibility.Visible : Visibility.Collapsed;
        EndColor.Visibility=_settings.SweepMode==LyricColorMode.Gradient ? Visibility.Visible : Visibility.Collapsed;
        StartColor.Content=(Ui.IsEnglish?$"Start #{_settings.SweepStart:X6}":$"起始色  #{_settings.SweepStart:X6}");
        EndColor.Content=(Ui.IsEnglish?$"End #{_settings.SweepEnd:X6}":$"结束色  #{_settings.SweepEnd:X6}");
        SweepSample.Background=new LinearGradientBrush(LyricFlow.SweepColor(_settings,Colors.White,0),
            LyricFlow.SweepColor(_settings,Colors.White,1),0d);
    }

    private void SweepChecked(object sender,RoutedEventArgs e)
    {
        if(_loading || sender is not RadioButton {Tag:string mode}) return;
        _settings.SweepMode=Enum.Parse<LyricColorMode>(mode);
        UpdateColors();
        Notify();
    }

    private sealed record PickerOwner(IntPtr Handle) : System.Windows.Forms.IWin32Window;

    private void PickColor(object sender,RoutedEventArgs e)
    {
        bool start=sender==StartColor;
        using var picker=new System.Windows.Forms.ColorDialog {FullOpen=true,
            Color=System.Drawing.Color.FromArgb(unchecked((int)0xff000000)|(start?_settings.SweepStart:_settings.SweepEnd))};
        var owner=new PickerOwner(new System.Windows.Interop.WindowInteropHelper(this).Handle);
        if(picker.ShowDialog(owner)!=System.Windows.Forms.DialogResult.OK) return;
        int rgb=picker.Color.ToArgb()&0xffffff;
        if(start) _settings.SweepStart=rgb; else _settings.SweepEnd=rgb;
        UpdateColors();
        Notify();
    }
}
