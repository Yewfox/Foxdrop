using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;

using System.Windows.Media.Effects;
using System.Windows.Threading;
using Lume.Interop;
using Lume.Controls;
using Lume.Services;
using Microsoft.Win32;

namespace Lume;

public partial class DockLyricsWindow
{
    // ─────────────────────────────────────────────── ink + text layout

    private static bool TaskbarUsesLightTheme()
    {
        try
        {
            using RegistryKey? key = Registry.CurrentUser.OpenSubKey(
                @"Software\Microsoft\Windows\CurrentVersion\Themes\Personalize");
            return key?.GetValue("SystemUsesLightTheme") is int value && value != 0;
        }
        catch { return false; }
    }

    private void RefreshInkIfDue(bool force = false)
    {
        long now = Environment.TickCount64;
        if (force) _backgroundInk.Invalidate();
        if (!force && (now < _nextInkCheckTick || _settings.TaskbarLyricsInk != TaskbarInkMode.Auto || !IsVisible || !_backgroundInk.Due())) return;
        _nextInkCheckTick = now + 280;
        ApplyInk();
    }

    private void ApplyInk()
    {
        bool light = _settings.TaskbarLyricsInk switch
        {
            TaskbarInkMode.LightText => true,
            TaskbarInkMode.DarkText => false,
            _ => AutomaticInkLight()
        };
        bool textured = _settings.TaskbarLyricsInk != TaskbarInkMode.Auto || _backgroundInk.Textured;
        if (_halo==_settings.LyricHalo && _edgeStrength == _settings.LyricEdgeStrength && light == _inkIsLight && textured == _textured) return;
        _inkIsLight = light;
        _textured = textured;
        _inkBrush.Color = light ? Colors.White : Color.FromRgb(29,43,64);
        _secondaryBrush.Color = light ? Color.FromRgb(241,246,255) : Color.FromRgb(36,51,71);
        RefreshEdge();
    }

    internal void RefreshEdge()
    {
        _halo=_settings.LyricHalo;
        _edgeStrength = _settings.LyricEdgeStrength;
        DockCurrentText.Effect = LyricEdge.For(_textured,_edgeStrength,_halo,_settings.LyricShade?_settings.ShadeLevel:0);
        DockNextText.Effect=_settings.FocusDepth&&!_settings.PowerLimited?new BlurEffect{Radius=1.2}:DockCurrentText.Effect;
    }

    private readonly BackgroundInk _backgroundInk = new();
    private bool AutomaticInkLight()
    {
        if (!_settings.DiscMoving && IsVisible && _taskbarAvailable && _backgroundInk.Due())
            _backgroundInk.ReadLyrics(_windowLeftPx, _windowTopPx, _windowWidthPx, _windowHeightPx,()=>{if(!_disposed && IsVisible)ApplyInk();});
        return !(_backgroundInk.DarkText ?? TaskbarUsesLightTheme());
    }

    private void ApplyTextLayout()
    {
        if (DockCurrentText is null || DockNextText is null) return;
        double h = Math.Max(24, _barHeight);
        double width = Math.Max(80, _barWidth);
        bool wasVisible = DockNextText.Visibility == Visibility.Visible;
        double cfg = Math.Clamp(_settings.DockLyricsFontSize, 11, 26);
        bool dualSlots = _settings.DockLyricsLines == DockLyricsLines.Double
            && (_document is not null || _messageSecondary.Length > 0);
        double f, nextF, currentHeight, nextHeight;
        double top;
        if (dualSlots)
        {
            // Fit both rows inside the real taskbar height: curH≈1.42f, nextH≈1.42(f−2.8), gap 1.
            double maxFont = (h - 2 + 2.8 * 1.42 - 1) / (2 * 1.42);
            f = Math.Clamp(Math.Min(cfg, maxFont), 8, 26);
            nextF = Math.Max(7.5, f - 2.8);
            currentHeight = Math.Ceiling(f * 1.42);
            nextHeight = Math.Ceiling(nextF * 1.42);
            double total = currentHeight + 1 + nextHeight;
            top = Math.Floor((h - total) / 2.0);
            Canvas.SetTop(DockCurrentText, top);
            Canvas.SetTop(DockNextText, top + currentHeight + 1);
            DockNextText.Visibility = Visibility.Visible;
        }
        else
        {
            f = Math.Clamp(Math.Min(cfg, (h - 2) / 1.45), 8, 29);
            nextF = Math.Max(7.5, f - 2.8);
            currentHeight = Math.Ceiling(f * 1.45);
            top = Math.Floor((h - currentHeight) / 2.0);
            Canvas.SetTop(DockCurrentText, top);
            DockNextText.Visibility = Visibility.Collapsed;
        }
        DockCurrentText.FontFamily=DockNextText.FontFamily=LyricFlow.Family(_settings.DockFamily);
        RefreshEdge();
        DockCurrentText.FontSize = Math.Round(f, 2);
        DockNextText.FontSize = Math.Round(nextF, 2);
        DockCurrentText.Width = DockNextText.Width = Math.Max(40, width - HorizontalTextPadding * 2);
        DockCurrentText.Height = currentHeight;
        DockNextText.Height = Math.Ceiling(nextF * 1.42);
        Canvas.SetLeft(DockCurrentText, HorizontalTextPadding);
        Canvas.SetLeft(DockNextText, HorizontalTextPadding);
        LyricFlow.PreviewSpacing(DockNextText,_settings.DockSpacing);
        if (_document is not null && _lastLineIndex >= 0 && _lastLineIndex < _document.Lines.Count && DockCurrentText.Text == _document.Lines[_lastLineIndex].Text) PrepareFlow();
        if (IsVisible && wasVisible != (DockNextText.Visibility == Visibility.Visible)) RaiseAboveTaskbar();
    }
}
