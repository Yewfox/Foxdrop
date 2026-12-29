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
    // ─────────────────────────────────────────────── content + playback

    internal void RefreshLanguage()
    {
        Ui.Apply(this);
        if(_document!=null || string.IsNullOrEmpty(_message))return;
        var message=Ui.T(_message);
        if(message!=_message){
            _message=_currentLine=message;
            SetText(_currentLine,_nextLine,animate:false);
        }
    }

    public void ShowMessage(string message, string secondary = "", double autoHideSeconds = 0)
    {
        if (_disposed) return;
        _document = null;
        _message = message ?? "";
        _messageSecondary = secondary ?? "";
        _messageExpiresAtMs = autoHideSeconds > 0 ? Environment.TickCount64 + (long)(autoHideSeconds * 1000) : 0;
        Bars(false);
        _currentLine = _message;
        _nextLine = _messageSecondary;
        _hasContent = _currentLine.Length > 0;
        ApplyTextLayout();
        SetText(_currentLine, _nextLine, animate: false);
        UpdateVisibility();
    }

    internal void Bars(bool show,float[]? bands=null,double pulse=0,double dt=0)
    {
        NoLyricBars.Visibility=show?Visibility.Visible:Visibility.Collapsed;
        DockRoot.Visibility=show?Visibility.Hidden:Visibility.Visible;
        if(show && bands!=null && DockCurrentText.Foreground is SolidColorBrush ink)
            NoLyricBars.Update(bands,pulse,2,ink.Color,ink.Color,dt,1,0);
    }
    internal bool HasDocument=>_document!=null && _hasContent;
    public void SetLyrics(LyricsDocument document, double durationSeconds)
    {
        if (_disposed) return;
        bool fromMessage=IsVisible && _document==null && _message.Length>0;
        Bars(false);
        _document = _settings.DockLyricsLines==DockLyricsLines.Single?document.InlineVersion??document:document;
        _durationSeconds = Math.Max(0, durationSeconds);
        _message = "";
        _messageSecondary = "";
        _messageExpiresAtMs = 0;
        _hasContent = document.HasContent;
        ApplyTextLayout();
        UpdateSnapshot(force: true);
        UpdateVisibility();
        if(fromMessage && IsVisible && !Presence.IsLeaving)Presence.Enter();
    }

    public void ClearLyrics()
    {
        if (_disposed) return;
        _document = null;
        _message = "";
        _messageSecondary = "";
        _messageExpiresAtMs = 0;
        _currentLine = "";
        _nextLine = "";
        _hasContent = false;
        SetText("", "", animate: false);
        UpdateVisibility();
    }

    public void UpdatePlayback(bool hasSession, bool isPlaying, double positionSeconds, double durationSeconds)
    {
        _hasSession = hasSession;
        _isPlaying = isPlaying;
        _positionSeconds = double.IsFinite(positionSeconds) ? Math.Max(0, positionSeconds) : 0;
        if (durationSeconds > 0) _durationSeconds = durationSeconds;
        if (_document is not null)
        {
            UpdateSnapshot(force: false);
            if(IsVisible)
            {
                _flow.Update(_positionSeconds,_motionEnabled);
                _flow.SampleInk(_settings.TaskbarLyricsInk==TaskbarInkMode.Auto,DockNextText);
            }
        }
        UpdateHover();
    }

    private void UpdateSnapshot(bool force)
    {
        if (_document is null) return;
        LyricSnapshot snap = _document.SnapshotAt(_positionSeconds);
        string current, next;
        if (_document.Instrumental)
        {
            current = Ui.T("纯音乐，请欣赏");
            next = "";
        }
        else
        {
            current = LyricFlow.Countdown(_settings,_document,snap.Index,_positionSeconds)??(LyricFlow.ShowDots(_settings,_document,snap.Index,_positionSeconds)
                ? LyricFlow.Dots : snap.Current.Length > 0 ? snap.Current : "♪");
            next = current==LyricFlow.Dots?snap.Next:_document.Secondary(snap.Index,snap.Next);
        }
        if (!force && snap.Index == _lastLineIndex && current == _currentLine && next == _nextLine) return;
        bool advance = !force && (snap.Index == _lastLineIndex + 1 || (current==LyricFlow.Dots && snap.Index==_lastLineIndex)) && current != _currentLine;
        _lastLineIndex = snap.Index;
        _currentLine = current;
        _nextLine = next;
        SetText(current, next, animate: advance && _isPlaying && IsVisible);
        PrepareFlow();
    }

    private void PrepareFlow()
    {
        if (_document is null) return;
        _flow.Prepare(DockCurrentText,_document,_lastLineIndex,DockNextText.Width,HorizontalTextPadding,_settings.WordGlow,_settings.DockSpacing,_settings);
        _flow.Update(_positionSeconds,_motionEnabled);
    }
    private void SetText(string current, string next, bool animate)
    {
        TransitionLines(DockOutgoingText,DockCurrentText,DockNextText,current,next,animate && _motionEnabled,_settings.LyricFps,_settings.LineDepth,
            LyricFlow.LineDuration(_document,_lastLineIndex));
        LyricFlow.PreviewSpacing(DockNextText,_settings.DockSpacing);
        LyricFlow.StyleLanguage(DockNextText,_document,_lastLineIndex,_settings,DockNextText.FontSize);
        if(_document is null) { _flyout?.Dismiss(); _hoverSince=0; }
    }

    internal static void TransitionLines(TextBlock outgoing, TextBlock active, TextBlock preview,
        string current, string next, bool animate, int fps = 60, bool depth=true,double availableMs=double.PositiveInfinity)
    {
        bool dual = preview.Visibility == Visibility.Visible && preview.Text == current;
        bool run = animate && active.Text.Length > 0 && active.Text != current;
        string previous = active.Text;
        // Cancel unfinished frames before reusing the three text layers.
        if (active.Tag is CancellationTokenSource pending) pending.Cancel();
        // Hand off the exact rendered word colours and spacing before preparing the next line.
        outgoing.TextEffects=run ? active.TextEffects : null;
        active.TextEffects=null;
        outgoing.Effect=run ? active.Effect : null;
        outgoing.FontFamily=active.FontFamily;
        outgoing.FontWeight=active.FontWeight;
        outgoing.FontStyle=active.FontStyle;
        outgoing.FontStretch=active.FontStretch;
        TextOptions.SetTextHintingMode(outgoing,TextOptions.GetTextHintingMode(active));
        outgoing.SnapsToDevicePixels=active.SnapsToDevicePixels;
        active.Tag = null;
        foreach (var layer in new[] { outgoing, active, preview }) layer.RenderTransform = Transform.Identity;
        outgoing.Opacity = 0;
        active.Opacity = 1;
        double secondary=depth?.88:.95;
        preview.Opacity = secondary;
        outgoing.Text = run ? previous : "";
        active.Text = current;
        preview.Text = next;
        if (!run) return;

        outgoing.Foreground = active.Foreground;
        var blur = new BlurEffect { Radius=0, RenderingBias=RenderingBias.Performance };
        // The incoming line keeps its live stroke and halo for the entire lift.
        outgoing.FontSize = active.FontSize;
        outgoing.Width = active.Width;
        outgoing.Height = active.Height;
        Canvas.SetLeft(outgoing, Canvas.GetLeft(active));
        Canvas.SetTop(outgoing, Canvas.GetTop(active));
        double travel = dual ? Canvas.GetTop(preview) - Canvas.GetTop(active) : active.FontSize * .72;
        int ms=(int)Math.Clamp(availableMs*.36,95,dual?320:260);
        var exit = new TranslateTransform();
        var lift = new TranslateTransform();
        var rise = new TranslateTransform();
        var scale = new ScaleTransform();
        var group = new TransformGroup();
        group.Children.Add(scale);
        group.Children.Add(lift);
        outgoing.RenderTransform = exit;
        active.RenderTransformOrigin = new Point(.5, .5);
        active.RenderTransform = group;
        if (dual) preview.RenderTransform = rise;
        double start = dual ? travel + (preview.Height - active.Height) / 2 : travel;
        double ratio = dual ? preview.FontSize / active.FontSize : 1;
        var cancel = new CancellationTokenSource();
        active.Tag = cancel;
        void Frame(double elapsed)
        {
            double t = Math.Clamp(elapsed / ms, 0, 1);
            double remaining = 1-t*t*(3-2*t);
            double fade=Math.Max(0,1-t/(dual?.66:.56));
            outgoing.Opacity = fade * fade;
            if(depth && fade>0 && fade<.68)
            {
                if(!ReferenceEquals(outgoing.Effect,blur)) outgoing.Effect=blur;
                blur.Radius=2.4*(1-fade/.68);
            }
            if(t>=1)
            {
                outgoing.TextEffects=null;
                outgoing.Effect=null;
            }
            exit.Y = -travel * (1 - remaining);
            lift.Y = start * remaining;
            active.Opacity = 1 - (dual ? 1-secondary : 1) * remaining;
            if (dual)
            {
                scale.ScaleX = scale.ScaleY = 1 - (1 - ratio) * remaining;
                rise.Y = travel * remaining;
                preview.Opacity = secondary * (1 - remaining);
            }
        }
        Frame(0);
        _ = FrameClock.RunAsync(active, cancel, ms, fps, Frame);
    }
}
