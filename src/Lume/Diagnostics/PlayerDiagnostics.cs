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
    // ──────────────────────────────────────────────────────────────── diagnostics (CLI flags only)

    private void ParseArguments(string[] args)
    {
        for (int i = 0; i < args.Length; i++)
        {
            string arg = args[i];
            string? Next() => i + 1 < args.Length ? args[++i] : null;
            switch (arg)
            {
                case "--capture":
                    if (Next() is { } cap) _capturePath = Path.GetFullPath(cap);
                    break;
                case "--capture-delay":
                    if (Next() is { } cd && int.TryParse(cd, NumberStyles.Integer, CultureInfo.InvariantCulture, out int cdi)) _captureDelayMs = Math.Clamp(cdi, 200, 120000);
                    break;
                case "--dump-state":
                    if (Next() is { } dump) _dumpPath = Path.GetFullPath(dump);
                    break;
                case "--dump-delay":
                    if (Next() is { } dd && int.TryParse(dd, NumberStyles.Integer, CultureInfo.InvariantCulture, out int ddi)) _dumpDelayMs = Math.Clamp(ddi, 200, 120000);
                    break;
                case "--render-png":
                    if (Next() is { } render) _renderPath = Path.GetFullPath(render);
                    break;
                case "--render-scale":
                    if (Next() is { } scale && double.TryParse(scale, NumberStyles.Float, CultureInfo.InvariantCulture, out double sc)) _renderScale = Math.Clamp(sc, 1.0, 4.0);
                    break;
                case "--settings-shot":
                    if (Next() is { } shot) _settingsShotPath = Path.GetFullPath(shot);
                    break;
                case "--settings-shot-delay":
                    if (Next() is { } sd && int.TryParse(sd, NumberStyles.Integer, CultureInfo.InvariantCulture, out int sdi)) _settingsShotDelayMs = Math.Clamp(sdi, 500, 60000);
                    break;
                case "--drag-test-prefix":
                    if (Next() is { } dp) _dragTestPrefix = Path.GetFullPath(dp);
                    break;
                case "--drag-test-delay":
                    if (Next() is { } dtd && int.TryParse(dtd, NumberStyles.Integer, CultureInfo.InvariantCulture, out int dti)) _dragTestDelayMs = Math.Clamp(dti, 500, 60000);
                    break;
                case "--drag-test-steps":
                    if (Next() is { } dts && int.TryParse(dts, NumberStyles.Integer, CultureInfo.InvariantCulture, out int dtsi)) _dragTestSteps = Math.Clamp(dtsi, 1, 600);
                    break;
                case "--drag-test-step-ms":
                    if (Next() is { } dtm && int.TryParse(dtm, NumberStyles.Integer, CultureInfo.InvariantCulture, out int dtmi)) _dragTestStepMs = Math.Clamp(dtmi, 8, 200);
                    break;
                case "--dock-preview-prefix":
                    if (Next() is { } dpp) _dockPreviewPrefix = Path.GetFullPath(dpp);
                    break;
                case "--dock-preview-delay":
                    if (Next() is { } dpd && int.TryParse(dpd, NumberStyles.Integer, CultureInfo.InvariantCulture, out int dpdi)) _dockPreviewDelayMs = Math.Clamp(dpdi, 500, 60000);
                    break;
            }
        }
    }

    private void ScheduleDiagnostics()
    {
        if (_diagnosticsScheduled) return;
        if (_capturePath is null && _dumpPath is null && _renderPath is null && _settingsShotPath is null && _dragTestPrefix is null && _dockPreviewPrefix is null) return;
        _diagnosticsScheduled = true;
        _ = RunDiagnosticsAsync();
    }

    private async Task RunDiagnosticsAsync()
    {
        var tasks = new List<Task>();
        if (_dumpPath is not null)
        {
            string path = _dumpPath;
            tasks.Add(Task.Run(async () =>
            {
                await Task.Delay(_dumpDelayMs);
                await Dispatcher.InvokeAsync(() => DumpState(path));
            }));
        }
        if (_capturePath is not null)
        {
            string path = _capturePath;
            tasks.Add(Task.Run(async () =>
            {
                await Task.Delay(_captureDelayMs);
                await Dispatcher.InvokeAsync(() => CaptureOwnWindow(path));
            }));
        }
        if (_renderPath is not null)
        {
            string path = _renderPath;
            tasks.Add(Task.Run(async () =>
            {
                await Task.Delay(_captureDelayMs);
                await Dispatcher.InvokeAsync(() => RenderTransparent(path, _renderScale));
            }));
        }
        if (_settingsShotPath is not null)
        {
            string path = _settingsShotPath;
            tasks.Add(Task.Run(async () =>
            {
                await Task.Delay(_settingsShotDelayMs);
                await Dispatcher.InvokeAsync(() =>
                {
                    RenderSettingsPreview();
                    RenderSettingsBitmap(path, 2.0);
                });
            }));
        }
        if (_dragTestPrefix is not null)
        {
            string prefix = _dragTestPrefix;
            tasks.Add(Task.Run(async () =>
            {
                await Task.Delay(_dragTestDelayMs);
                await Dispatcher.InvokeAsync(() => RunDragDiagnosticAsync(prefix));
            }));
        }
        if (_dockPreviewPrefix is not null)
        {
            string prefix = _dockPreviewPrefix;
            tasks.Add(Task.Run(async () =>
            {
                await Task.Delay(_dockPreviewDelayMs);
                await RunDockPreviewAsync(prefix);
            }));
        }
        foreach (var task in tasks)
        {
            try { await task; }
            catch (Exception ex) { AppLog.Info($"Diagnostics failed: {ex.GetType().Name}: {ex.Message}"); }
        }
    }

    private async Task RunDockPreviewAsync(string prefix)
    {
        const string sample = "[00:00.00]把今天的光轻轻收进口袋\n[00:05.00]让路过的风也慢下来\n[00:10.00]此刻只听见心跳的节拍\n[00:15.00]把未说完的话留给明天\n";
        var doc = LrcParser.Parse(sample, TimeSpan.FromSeconds(200));
        await Dispatcher.InvokeAsync(() =>
        {
            SuspendDockClockForTest(true);
            _settings.LyricsEnabled = true;
            _settings.DockLyricsEnabled = true;
            _settings.DockLyricsLines = DockLyricsLines.Double;
            _settings.TaskbarLyricsInk = TaskbarInkMode.LightText;
            var dock = EnsureDockWindow();
            dock.Configure(_settings);
            dock.SetLyrics(doc, 200);
            dock.UpdatePlayback(true, true, 5.3, 200);
        });
        await Task.Delay(1400);
        await Dispatcher.InvokeAsync(() => _dockLyrics!.RenderTransparentDock(prefix + "-double.png", 2.0));
        await Dispatcher.InvokeAsync(() =>
        {
            _settings.DockLyricsLines = DockLyricsLines.Single;
            _dockLyrics!.Configure(_settings);
            _dockLyrics.SetLyrics(doc, 200);
            _dockLyrics.UpdatePlayback(true, true, 5.3, 200);
        });
        await Task.Delay(1300);
        await Dispatcher.InvokeAsync(() => _dockLyrics!.RenderTransparentDock(prefix + "-single.png", 2.0));
        AppLog.Info($"Dock preview renders → {prefix}-double.png / -single.png");
    }

    private SettingsWindow? _previewSettingsWindow;

    private async Task RunDragDiagnosticAsync(string prefix)
    {
        if (_dragging || _dragPending) return;
        Directory.CreateDirectory(Path.GetDirectoryName(prefix)!);
        Point start = GlassHost.PointToScreen(new Point(150, 62));
        BeginPointerDragForTest(start.X, start.Y);
        await Task.Delay(120);
        for (int i = 1; i <= _dragTestSteps; i++)
        {
            double phase = i * 0.065;
            UpdatePointerDragForTest(start.X + Math.Sin(phase) * 170.0, start.Y + Math.Cos(phase) * 90.0);
            await Task.Delay(_dragTestStepMs);
        }
        EndPointerDragForTest();
        AppLog.Info($"Native GPU acrylic drag diagnostic complete: steps={_dragTestSteps}, stepMs={_dragTestStepMs}, pos=({Left:0},{Top:0})");
        await Task.Delay(250);
        DumpState(prefix + "-after.json");
    }

    private void RenderSettingsPreview()
    {
        _previewSettingsWindow = new SettingsWindow(_settings.Clone(), _ => { }) { ShowActivated = false };
        _previewSettingsWindow.Show();
        _previewSettingsWindow.UpdateLayout();
    }

    private void RenderSettingsBitmap(string path, double scale)
    {
        if (_previewSettingsWindow is null) return;
        var root = (FrameworkElement)_previewSettingsWindow.Content;
        root.Measure(new Size(_previewSettingsWindow.ActualWidth,_previewSettingsWindow.ActualHeight));
        root.Arrange(new Rect(0,0,_previewSettingsWindow.ActualWidth,_previewSettingsWindow.ActualHeight));
        root.UpdateLayout();
        int w = (int)Math.Round(root.ActualWidth * scale), h = (int)Math.Round(root.ActualHeight * scale);
        var bitmap = new RenderTargetBitmap(w, h, 96 * scale, 96 * scale, PixelFormats.Pbgra32);
        bitmap.Render(root);
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        var encoder = new PngBitmapEncoder();
        encoder.Frames.Add(BitmapFrame.Create(bitmap));
        using (var fs = File.Create(path)) encoder.Save(fs);
        AppLog.Info($"Settings render ({w}x{h}) → {path}");
        _previewSettingsWindow.Close();
        _previewSettingsWindow = null;
    }

    private void DumpState(string path)
    {
        var state = new
        {
            timestamp = DateTimeOffset.Now.ToString("O", CultureInfo.InvariantCulture),
            window = new
            {
                hwnd = _hwnd.ToInt64(),
                left = Left,
                top = Top,
                width = ActualWidth,
                height = ActualHeight,
                layout = _settings.Layout.ToString(),
                glassWidth = GlassWidth,
                glassHeight = GlassHeight,
                visible = IsVisible,
                topmost = Topmost,
                locked = _settings.Locked,
                dpi = VisualTreeHelper.GetDpi(this).DpiScaleX,
                motion = _motionEnabled
            },
            material = new
            {
                engine = "windows-ui-composition-gpu-acrylic",
                lightInk = _resolvedLightInk,
                clarity = _settings.GlassClarity,
                cornerRadius = _settings.CornerRadius,
                blur = _settings.BlurRadius,
                lightX = _lightX,
                lightY = _lightY,
                interactive = _dragging,
                appearance = _settings.Appearance.ToString()
            },
            media = new
            {
                hasSession = _playback.HasSession,
                status = _playback.Status.ToString(),
                canPlayPause = _playback.CanPlayPause,
                canPrevious = _playback.CanPrevious,
                canNext = _playback.CanNext,
                canSeek = _playback.CanSeek,
                sourceApp = _playback.SourceApp,
                title = _track?.Title,
                artist = _track?.Artist,
                album = _track?.Album,
                hasArt = _track?.Art is not null,
                titleShown = TitleText.Text,
                artistShown = ArtistText.Text,
                playButtonName = AutomationProperties.GetName(PlayButton),
                elapsed = ElapsedText.Text,
                duration = DurationText.Text,
                progressFraction = ProgressBar.DurationSeconds > 0 ? ProgressBar.PositionSeconds / ProgressBar.DurationSeconds : 0
            },
        };
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        File.WriteAllText(path, JsonSerializer.Serialize(state, new JsonSerializerOptions { WriteIndented = true }));
        AppLog.Info($"State dump → {path}");
    }

    private void CaptureOwnWindow(string path) => RenderTransparent(path, 1);

    private void RenderTransparent(string path, double scale)
    {
        Root.Measure(new Size(ActualWidth, ActualHeight));
        Root.Arrange(new Rect(0, 0, ActualWidth, ActualHeight));
        Root.UpdateLayout();
        int width = (int)Math.Round(ActualWidth * scale);
        int height = (int)Math.Round(ActualHeight * scale);
        var bitmap = new RenderTargetBitmap(width, height, 96 * scale, 96 * scale, PixelFormats.Pbgra32);
        bitmap.Render(Root);
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        var encoder = new PngBitmapEncoder();
        encoder.Frames.Add(BitmapFrame.Create(bitmap));
        using var stream = File.Create(path);
        encoder.Save(stream);
        AppLog.Info($"Transparent render ({width}x{height}) → {path}");
    }
}
