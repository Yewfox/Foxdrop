namespace Lume.Services;

internal static class AppPaths
{
    public static string StateDirectory
    {
        get
        {
            string? overridden = Environment.GetEnvironmentVariable("LUME_STATE_DIR");
            string dir = !string.IsNullOrWhiteSpace(overridden)
                ? Path.GetFullPath(overridden)
                : Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Foxdrop.Open");
            Directory.CreateDirectory(dir);
            return dir;
        }
    }
}
