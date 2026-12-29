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
    private void ClaritySlider_ValueChanged(object sender, RoutedPropertyChangedEventArgs<double> e)
    {
        if (ClarityValue is null) return;
        ClarityValue.Text = $"{Math.Round(e.NewValue):0}%";
        if (_loading) return;
        _settings.GlassClarity = Math.Round(e.NewValue) / 100.0;
        Notify();
    }

    private void Layout_Checked(object sender, RoutedEventArgs e)
    {
        if (_loading || sender is not RadioButton { Tag: string tag } || !Enum.TryParse(tag, out WidgetLayout layout)) return;
        _settings.Layout = layout;
        UpdateDependentOptionStates();
        Notify();
    }

    private void UpdatePlayerSize()
    {
        var (height,disc)=_settings.Layout switch
        {
            WidgetLayout.Capsule=>(68,48),WidgetLayout.Borderless=>(90,54),_=>(104,66)
        };
        double scale=_settings.WidgetScale/100d;
        ScaleValue.Text=$"{_settings.WidgetScale}%";
        SizeSummary.Text=$"{Ui.T("播放器 ")}{_settings.WidgetWidth*scale:0} × {height*scale:0}{Ui.T("   ·   唱片直径 ")}{disc*scale:0} px";
    }
    private void ResetScale(object sender,RoutedEventArgs e)=>PlayerScaleSlider.Value=100;
    private void PlayerScaleChanged(object sender,RoutedPropertyChangedEventArgs<double> e)
    {
        if(_loading)return;
        _settings.WidgetScale=(int)Math.Round(e.NewValue);
        UpdatePlayerSize();
        Notify();
    }

    private void WidgetWidthChanged(object sender, RoutedPropertyChangedEventArgs<double> e)
    {
        if (WidgetWidthValue is null) return;
        int width = (int)Math.Round(e.NewValue);
        WidgetWidthValue.Text = $"{width} px";
        if (_loading) return;
        _settings.WidgetWidth = width;
        UpdatePlayerSize();
        Notify();
    }

    private void RadiusSlider_ValueChanged(object sender, RoutedPropertyChangedEventArgs<double> e)
    {
        if (RadiusValue is null) return;
        RadiusValue.Text = $"{e.NewValue:0.#} px";
        if (_loading) return;
        _settings.CornerRadius = Math.Round(e.NewValue, 1);
        Notify();
    }

    private void BlurSlider_ValueChanged(object sender, RoutedPropertyChangedEventArgs<double> e)
    {
        if (BlurValue is null) return;
        BlurValue.Text = $"{e.NewValue:0.#} px";
        if (_loading) return;
        _settings.BlurRadius = Math.Round(e.NewValue, 1);
        Notify();
    }

    private void RefractionSlider_ValueChanged(object sender, RoutedPropertyChangedEventArgs<double> e)
    {
        if (RefractionValue is null) return;
        RefractionValue.Text = $"{Math.Round(e.NewValue):0}%";
        if (_loading) return;
        _settings.FrostStrength = Math.Round(e.NewValue) / 100.0;
        Notify();
    }

    private void HighlightSlider_ValueChanged(object sender, RoutedPropertyChangedEventArgs<double> e)
    {
        if (HighlightValue is null) return;
        HighlightValue.Text = $"{Math.Round(e.NewValue):0}%";
        if (_loading) return;
        _settings.FrostGrain = Math.Round(e.NewValue) / 100.0;
        Notify();
    }

    private void SaturationSlider_ValueChanged(object sender, RoutedPropertyChangedEventArgs<double> e)
    {
        if (SaturationValue is null) return;
        SaturationValue.Text = $"{Math.Round(e.NewValue):0}%";
        if (_loading) return;
        _settings.Saturation = Math.Round(e.NewValue) / 100.0;
        Notify();
    }

    private void UpdateOffsetLabel(int ms) =>
        LyricOffsetValue.Text = ms == 0 ? Ui.T("同步 · 0 秒") : $"{(ms > 0 ? Ui.T("提前") : Ui.T("延后"))} {Math.Abs(ms) / 1000.0:0.00}{Ui.T(" 秒")}";

    private void LyricOffsetChanged(object sender, RoutedPropertyChangedEventArgs<double> e)
    {
        if (LyricOffsetValue is null) return;
        int ms = (int)Math.Round(e.NewValue);
        UpdateOffsetLabel(ms);
        if (_loading) return;
        _settings.LyricAdvanceMs = ms;
        Notify();
    }

    private void RefreshRate_Checked(object sender, RoutedEventArgs e)
    {
        if (_loading || sender is not RadioButton { Tag: string tag } || !int.TryParse(tag, out int rate)) return;
        if (rate is not (30 or 60 or 120 or 180 or 220)) return;
        _settings.RefreshRate = rate;
        Notify();
    }

    private NativeAcrylicBackdrop? _glass;
    private IntPtr _sheetHwnd;
    private bool _darkSheet;
    private int _page=-1;
    internal bool HasGlass => _glass?.ReadyForTest==true;
    internal int SelectedPage => _page;
}
