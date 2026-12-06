using System.IO;

namespace WowSticky.Services;

/// <summary>
/// Chooses the executable Windows should launch for this installation.
/// The small installer keeps .NET in a private runtime folder, so shortcuts,
/// startup entries and the Explorer menu must go through the launcher.
/// </summary>
public static class AppPaths
{
    public static string LaunchTarget()
    {
        var exe = Environment.ProcessPath;
        if (string.IsNullOrWhiteSpace(exe)) return exe ?? "";

        try
        {
            var launcher = Path.Combine(Path.GetDirectoryName(exe) ?? "", "WowStickyLauncher.exe");
            if (File.Exists(launcher)) return launcher;
        }
        catch { }

        return exe;
    }
}
