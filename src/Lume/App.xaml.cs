using System.Threading;
using System.Windows;

namespace Lume;

public partial class App : Application
{
    private Mutex? _singleInstanceMutex;
    private EventWaitHandle? _showEvent;
    private CancellationTokenSource? _showListenerCts;

    protected override void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);
        if(e.Args.Any(a=>a is "--verify-package" or "--install" or "--uninstall" or "/uninstall" or "/S" or "--silent")
            || (Path.GetFileNameWithoutExtension(Environment.ProcessPath)??"").StartsWith("Foxdrop-Setup",StringComparison.OrdinalIgnoreCase))
        {
            Shutdown(WindowsEdition.AllowSetup(e.Args) ? Setup.Program.Run(e.Args) : 1150);
            return;
        }
        Services.AppLog.Initialize();

        bool createdNew;
        _singleInstanceMutex = new Mutex(initiallyOwned: true, @"Local\Foxdrop.Open.SingleInstance", out createdNew);
        if (!createdNew)
        {
            // Ask the already-running ornament to surface instead of silently doing nothing.
            try
            {
                using var showEvent = EventWaitHandle.OpenExisting(@"Local\Foxdrop.Open.ShowRequested");
                showEvent.Set();
            }
            catch
            {
                // The first instance may still be starting up; it will show itself anyway.
            }
            Services.AppLog.Info("Another Lume instance is already running; asked it to surface.");
            Shutdown(0);
            return;
        }

        DispatcherUnhandledException += (_, args) =>
        {
            Services.AppLog.Info($"Unhandled UI exception: {args.Exception.GetType().Name}: {args.Exception.Message}");
            args.Handled = true;
        };

        try
        {
            var window = new MainWindow();
            MainWindow = window;
            window.Show();
            StartShowListener();
            if(Environment.GetEnvironmentVariable("FOXDROP_READY") is string ready)
            {
                Environment.SetEnvironmentVariable("FOXDROP_READY",null);
                var timer=new System.Windows.Threading.DispatcherTimer{Interval=TimeSpan.FromSeconds(4)};
                timer.Tick+=(_,_)=>{
                    timer.Stop();
                    try{using var signal=EventWaitHandle.OpenExisting(ready);signal.Set();}catch{}
                };
                timer.Start();
            }
        }
        catch (Exception ex)
        {
            Services.AppLog.Info($"Fatal startup failure: {ex}");
            Shutdown(1);
        }
    }

    private void StartShowListener()
    {
        _showEvent = new EventWaitHandle(false, EventResetMode.AutoReset, @"Local\Foxdrop.Open.ShowRequested");
        _showListenerCts = new CancellationTokenSource();
        CancellationToken token = _showListenerCts.Token;
        _ = Task.Run(() =>
        {
            while (!token.IsCancellationRequested)
            {
                try
                {
                    if (_showEvent.WaitOne(350))
                    {
                        Dispatcher.BeginInvoke(() =>
                        {
                            if (MainWindow is MainWindow window) window.ShowFromTray();
                        });
                    }
                }
                catch
                {
                    break;
                }
            }
        }, token);
    }

    protected override void OnSessionEnding(SessionEndingCancelEventArgs e)
    {
        if (MainWindow is MainWindow window) window.PrepareForExit();
        base.OnSessionEnding(e);
    }

    protected override void OnExit(ExitEventArgs e)
    {
        try { _showListenerCts?.Cancel(); } catch { }
        _showListenerCts?.Dispose();
        _showEvent?.Dispose();
        try
        {
            _singleInstanceMutex?.ReleaseMutex();
        }
        catch
        {
            // Mutex was not owned (second instance or failed start).
        }
        _singleInstanceMutex?.Dispose();
        base.OnExit(e);
    }
}
