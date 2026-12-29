using Microsoft.Win32;

namespace Lume.Services;

public static class StartupService
{
#if DEBUG
    private static string RunKey => Environment.GetEnvironmentVariable("LUME_FIXTURE_ONLY")=="1"
        ? @"Software\FoxdropTest\Startup" : DefaultKey;
    private const string DefaultKey =
#else
    private const string RunKey =
#endif
 @"Software\Microsoft\Windows\CurrentVersion\Run";
    private const string ValueName = "Foxdrop.Open";

    public static bool IsEnabled()
    {
        try
        {
            using var key = Registry.CurrentUser.OpenSubKey(RunKey, false);
            return key?.GetValue(ValueName) is string value && !string.IsNullOrWhiteSpace(value);
        }
        catch
        {
            return false;
        }
    }

    public static bool SetEnabled(bool enabled)
    {
        try
        {
            using var key = Registry.CurrentUser.CreateSubKey(RunKey, true);
            if (key is null) return false;
            if (enabled)
            {
                string? exe = Environment.ProcessPath;
                if (string.IsNullOrWhiteSpace(exe)) return false;
                key.SetValue(ValueName, $"\"{exe}\"", RegistryValueKind.String);
            }
            else
            {
                key.DeleteValue(ValueName, throwOnMissingValue: false);
            }
            return true;
        }
        catch (Exception ex)
        {
            AppLog.Info($"Startup change failed: {ex.GetType().Name}: {ex.Message}");
            return false;
        }
    }

    /// <summary>If startup is already registered, refresh its command to the current executable path.</summary>
    public static bool RefreshIfEnabled()
    {
        if (!IsEnabled()) return false;
        return SetEnabled(true);
    }
}
