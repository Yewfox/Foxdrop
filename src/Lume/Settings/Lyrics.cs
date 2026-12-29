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
    private void RateChanged(object sender,SelectionChangedEventArgs e)
    {
        if(_loading || LyricRateBox.SelectedIndex<0)return;
        _settings.LyricRate=LyricRates[LyricRateBox.SelectedIndex];
        Notify();
    }
    internal event Action? ZoomPreview;
    private void ZoomChanged(object sender,RoutedPropertyChangedEventArgs<double> e)
    {
        if(_loading)return;
        _settings.StyleZoom=e.NewValue;
        ZoomValue.Text=$"+{e.NewValue:0}%";
        StopSample();
        _sampleFlow.Update(1.36,true);
        ZoomPreview?.Invoke();
    }
    private void CenterDesktop(object sender,RoutedEventArgs e)
    {
        if(sender is not Button { Tag:string tag } || !int.TryParse(tag,out int mode)) return;
        _settings.DesktopPlacement=mode;
        if(mode!=0) _settings.DesktopY=null;
        PositionRequested?.Invoke(mode);
        Notify();
    }

    private void LyricsEnabled_Changed(object sender, RoutedEventArgs e)
    {
        if (_loading) return;
        _settings.LyricsEnabled = LyricsEnabledSwitch.IsChecked == true;
        UpdateDependentOptionStates();
        Notify();
    }

    private void ArtworkChanged(object sender, RoutedEventArgs e)
    {
        if (_loading) return;
        _settings.OnlineArtwork = ArtworkSwitch.IsChecked == true;
        Notify();
    }

    private void LyricsOnline_Changed(object sender, RoutedEventArgs e)
    {
        if (_loading) return;
        _settings.LyricsOnline = LyricsOnlineSwitch.IsChecked == true;
        Notify();
    }

    private void LyricsSource_Checked(object sender, RoutedEventArgs e)
    {
        if (_loading || sender is not RadioButton { Tag: string tag } || !Enum.TryParse(tag, out LyricsSourceMode value)) return;
        _settings.LyricsSource = value;
        UpdateDependentOptionStates();
        Notify();
    }

    private void DockLyricsEnabled_Changed(object sender, RoutedEventArgs e)
    {
        if (_loading) return;
        _settings.DockLyricsEnabled = DockLyricsEnabledSwitch.IsChecked == true;
        if(_settings.DockLyricsEnabled) LyricsEnabledSwitch.IsChecked=true;
        UpdateDependentOptionStates();
        Notify();
    }

    private void DockLines_Checked(object sender, RoutedEventArgs e)
    {
        if (_loading || sender is not RadioButton { Tag: string tag } || !Enum.TryParse(tag, out DockLyricsLines value)) return;
        _settings.DockLyricsLines = value;
        Notify();
    }

    private void DockWidthSlider_ValueChanged(object sender, RoutedPropertyChangedEventArgs<double> e)
    {
        if (DockWidthValue is null) return;
        DockWidthValue.Text = $"{e.NewValue:0.#} px";
        if (_loading) return;
        _settings.DockLyricsWidth = Math.Round(e.NewValue);
        Notify();
    }

    private void DockFontSlider_ValueChanged(object sender, RoutedPropertyChangedEventArgs<double> e)
    {
        if (DockFontValue is null) return;
        double value = Math.Round(e.NewValue * 2) / 2.0;
        DockFontValue.Text = $"{value:0.#} px";
        if (_loading) return;
        _settings.DockLyricsFontSize = value;
        Notify();
    }

    private void DockOpacitySlider_ValueChanged(object sender, RoutedPropertyChangedEventArgs<double> e)
    {
        if (DockOpacityValue is null) return;
        DockOpacityValue.Text = $"{Math.Round(e.NewValue):0}%";
        if (_loading) return;
        _settings.DockLyricsOpacity = Math.Round(e.NewValue) / 100.0;
        Notify();
    }

    private void DockInk_Checked(object sender, RoutedEventArgs e)
    {
        if (_loading || sender is not RadioButton { Tag: string tag } || !Enum.TryParse(tag, out TaskbarInkMode value)) return;
        _settings.TaskbarLyricsInk = value;
        Notify();
    }

    private void DockFullscreen_Changed(object sender, RoutedEventArgs e)
    {
        if (_loading) return;
        _settings.DockLyricsHideFullscreen = DockFullscreenSwitch.IsChecked == true;
        Notify();
    }
}
