using System.Text;

namespace Lume.Services;

internal static class AppLog
{
    private static readonly object Gate = new();
    private static string? _path;

    public static void Initialize()
    {
        try
        {
            _path = Path.Combine(AppPaths.StateDirectory, "lume.log");
            if (File.Exists(_path) && new FileInfo(_path).Length > 192 * 1024)
            {
                string old = _path + ".old";
                File.Move(_path, old, overwrite: true);
            }
            Info("── Lume session ──");
        }
        catch
        {
            _path = null;
        }
    }

    public static void Info(string message)
    {
        if (_path is null) return;
        try
        {
            lock (Gate)
            {
                File.AppendAllText(_path, $"{DateTime.Now:HH:mm:ss.fff}  {message}{Environment.NewLine}", Encoding.UTF8);
            }
        }
        catch
        {
            // Logging must never take the widget down.
        }
    }
}
