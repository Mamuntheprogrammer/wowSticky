namespace WowSticky.Services;

/// <summary>Best-effort crash/error log. Never throws into the caller.</summary>
public static class Log
{
    private static readonly object Gate = new();

    /// <summary>
    /// Data folder. WOWSTICKY_DATA_DIR lets a test run use its own database so
    /// UI checks never touch the notes a person is actually using.
    /// </summary>
    public static string AppDataDir { get; } = ResolveAppDataDir();

    private static string ResolveAppDataDir()
    {
        var overrideDir = Environment.GetEnvironmentVariable("WOWSTICKY_DATA_DIR");
        if (!string.IsNullOrWhiteSpace(overrideDir))
        {
            try { return Path.GetFullPath(overrideDir); }
            catch { return overrideDir; }
        }

        return Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "WowSticky");
    }

    public static string ErrorFile => Path.Combine(AppDataDir, "error.log");

    public static void Error(string scope, Exception ex)
    {
        try
        {
            lock (Gate)
            {
                Directory.CreateDirectory(AppDataDir);
                File.AppendAllText(ErrorFile,
                    $"[{DateTime.Now:yyyy-MM-dd HH:mm:ss}] {scope}: {ex}\n");
            }
        }
        catch { }
    }

    public static void Info(string message)
    {
        try
        {
            lock (Gate)
            {
                Directory.CreateDirectory(AppDataDir);
                var path = Path.Combine(AppDataDir, "app.log");
                var info = new FileInfo(path);
                if (info.Exists && info.Length > 512 * 1024)
                {
                    // Keep the most recent half of the log instead of growing forever.
                    var lines = File.ReadAllLines(path);
                    File.WriteAllLines(path, lines.Skip(lines.Length / 2));
                }

                File.AppendAllText(path,
                    $"[{DateTime.Now:yyyy-MM-dd HH:mm:ss}] {message}\n");
            }
        }
        catch { }
    }
}
