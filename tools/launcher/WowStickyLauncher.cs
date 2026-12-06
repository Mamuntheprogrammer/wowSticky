using System;
using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;

// Tiny per-user launcher for the framework-dependent build.
//
// The installer keeps a private .NET runtime in a "runtime" folder next to
// WowSticky.exe. The apphost only looks there when DOTNET_ROOT points at it,
// so this launcher sets that variable and then starts the real app. Building
// this as a .NET Framework winexe keeps the launcher tiny and avoids a console
// window; Windows 10 1903+ and Windows 11 ship .NET Framework 4.8.
internal static class WowStickyLauncher
{
    [DllImport("user32.dll", CharSet = CharSet.Unicode)]
    private static extern int MessageBox(IntPtr hWnd, string text, string caption, uint type);

    private const uint MB_ICONERROR = 0x10;

    private static int Main()
    {
        var appDir = AppDomain.CurrentDomain.BaseDirectory;
        var app = Path.Combine(appDir, "WowSticky.exe");
        var runtime = Path.Combine(appDir, "runtime");
        var dotnet = Path.Combine(runtime, "dotnet.exe");

        if (!File.Exists(app))
        {
            ShowError("WowSticky.exe was not found next to the launcher.\n\nPlease reinstall WowSticky.");
            return 1;
        }

        // Only point the host at the private runtime when it is really there.
        // Otherwise let the apphost use a machine-wide .NET installation.
        if (File.Exists(dotnet))
        {
            Environment.SetEnvironmentVariable("DOTNET_ROOT", runtime);
            Environment.SetEnvironmentVariable("DOTNET_ROOT_X64", runtime);

            var core = Path.Combine(runtime, "shared", "Microsoft.NETCore.App");
            var desktop = Path.Combine(runtime, "shared", "Microsoft.WindowsDesktop.App");
            if (!Directory.Exists(core) || !Directory.Exists(desktop))
            {
                ShowError("The private .NET runtime is incomplete.\n\n" +
                          "Please reinstall WowSticky, or install the .NET 10 Desktop Runtime.");
                return 1;
            }
        }

        try
        {
            var start = new ProcessStartInfo(app)
            {
                UseShellExecute = false,
                WorkingDirectory = appDir,
                Arguments = BuildArguments()
            };
            Process.Start(start);
            return 0;
        }
        catch (Exception ex)
        {
            ShowError("WowSticky could not start.\n\n" + ex.Message);
            return 1;
        }
    }

    // Forward --new-note "path" and the other command-line switches used by
    // Explorer, shortcuts and tests.
    private static string BuildArguments()
    {
        var args = Environment.GetCommandLineArgs();
        if (args.Length <= 1) return "";

        var sb = new StringBuilder();
        for (var i = 1; i < args.Length; i++)
        {
            if (sb.Length > 0) sb.Append(' ');
            sb.Append(Quote(args[i]));
        }
        return sb.ToString();
    }

    private static string Quote(string value)
    {
        if (value.Length > 0 && value.IndexOfAny(new[] { ' ', '\t', '"' }) < 0)
            return value;

        var sb = new StringBuilder("\"");
        var backslashes = 0;
        foreach (var c in value)
        {
            if (c == '\\')
            {
                backslashes++;
                continue;
            }

            if (c == '"')
            {
                sb.Append('\\', backslashes * 2 + 1);
                sb.Append('"');
                backslashes = 0;
                continue;
            }

            sb.Append('\\', backslashes);
            backslashes = 0;
            sb.Append(c);
        }

        sb.Append('\\', backslashes * 2);
        sb.Append('"');
        return sb.ToString();
    }

    private static void ShowError(string message)
    {
        MessageBox(IntPtr.Zero, message, "WowSticky", MB_ICONERROR);
    }
}
