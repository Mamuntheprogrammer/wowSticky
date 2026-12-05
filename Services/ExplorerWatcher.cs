using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Text;

namespace WowSticky.Services;

/// <summary>
/// Watches the foreground Explorer window and reports which folder is active.
///
/// This used to run on a DispatcherTimer and instantiate a Shell.Application
/// COM object every 500 ms on the UI thread. That made note dragging stutter
/// whenever Explorer was focused. The polling now lives on its own STA thread
/// with a cached COM object, so the UI thread never waits on Explorer.
/// </summary>
public sealed class ExplorerWatcher : IDisposable
{
    private static readonly Guid ShellAppClsid = new("13709620-C279-11CE-A49E-444553540000");
    private static readonly string CurrentProcessName =
        Process.GetCurrentProcess().ProcessName.ToLowerInvariant();
    private static readonly string DesktopPath =
        Environment.GetFolderPath(Environment.SpecialFolder.Desktop);

    private readonly Thread _thread;
    private readonly ManualResetEventSlim _stop = new(false);
    private readonly object _gate = new();

    private string? _currentPath;
    private IntPtr _activeHwnd;

    /// <summary>null means "no Explorer folder is active".</summary>
    public event Action<string?>? FolderChanged;

    public string? CurrentPath
    {
        get { lock (_gate) return _currentPath; }
    }

    public ExplorerWatcher()
    {
        _thread = new Thread(PollLoop)
        {
            IsBackground = true,
            Name = "WowSticky.ExplorerWatcher"
        };
        _thread.SetApartmentState(ApartmentState.STA);
    }

    private bool _started;

    public void Start()
    {
        if (_started) return;
        _started = true;
        _thread.Start();
    }

    public void Stop() => _stop.Set();

    private void PollLoop()
    {
        dynamic? shell = null;
        dynamic? windows = null;

        while (!_stop.IsSet)
        {
            try
            {
                shell ??= CreateShell();
                windows ??= shell.Windows();

                var state = Poll((object?)windows);
                if (state is { } s)
                    SetPath(s.deactivate ? null : s.path);
            }
            catch (Exception ex)
            {
                // Explorer recycled (log off, restart, permission change) or the
                // COM call failed. Throw the cached objects away and rebuild.
                Log.Error("explorer-watcher", ex);
                ReleaseCom(windows);
                ReleaseCom(shell);
                windows = null;
                shell = null;
            }

            _stop.Wait(350);
        }

        ReleaseCom(windows);
        ReleaseCom(shell);
    }

    private (bool deactivate, string? path)? Poll(object? windows)
    {
        var fg = GetForegroundWindow();
        if (fg == IntPtr.Zero) return (true, null);

        var className = GetClassName(fg);
        if (className.Length == 0) return null;

        GetWindowThreadProcessId(fg, out var pid);
        string proc;
        try { proc = Process.GetProcessById((int)pid).ProcessName.ToLowerInvariant(); }
        catch { return (true, null); }

        // Our own windows: keep whatever folder is showing, unless the Explorer
        // window we came from was closed while the note had focus.
        if (proc == CurrentProcessName)
        {
            var active = _activeHwnd;
            if (active != IntPtr.Zero && (IsIconic(active) || !IsWindowVisible(active)))
                return (true, null);
            return null;
        }

        // The taskbar, Start menu, overflow flyouts and Alt+Tab are owned by
        // explorer.exe too, but they are not folders. Ignore them instead of
        // incorrectly snapping notes to the Desktop.
        if (IsShellSurface(className))
            return null;

        if (className is "Progman" or "WorkerW")
        {
            _activeHwnd = fg;
            return (false, DesktopPath);
        }

        if (proc == "explorer" && className is ("CabinetWClass" or "ExploreWClass"))
        {
            if (IsIconic(fg) || !IsWindowVisible(fg)) return (true, null);

            var path = FindFolderPath(windows, fg);
            if (path is null) return (true, null);

            _activeHwnd = fg;
            return (false, path);
        }

        // Other explorer-owned windows (rename boxes, drag images, dialogs)
        // should not steal the current folder.
        if (proc == "explorer") return null;

        // A different application is in front: notes step aside.
        _activeHwnd = IntPtr.Zero;
        return (true, null);
    }

    private static bool IsShellSurface(string className) => className is
        "Shell_TrayWnd" or
        "Shell_SecondaryTrayWnd" or
        "NotifyIconOverflowWindow" or
        "TopLevelWindowForOverflowXamlIsland" or
        "Windows.UI.Core.CoreWindow" or
        "XamlExplorerHostIslandWindow" or
        "MultitaskingViewFrame" or
        "TaskSwitcherWnd" or
        "ForegroundStaging" or
        "OperationStatusWindow" or
        "DV2ControlHost";

    private static string? FindFolderPath(dynamic? windows, IntPtr hwnd)
    {
        if (windows is null) return null;

        int count;
        try { count = (int)windows.Count; }
        catch { return null; }

        for (var i = 0; i < count; i++)
        {
            dynamic? wnd = null;
            try
            {
                wnd = windows.Item(i);
                if (wnd is null) continue;

                IntPtr windowHandle;
                try { windowHandle = new IntPtr(Convert.ToInt64(wnd.HWND)); }
                catch { continue; }

                if (windowHandle != hwnd) continue;
                return ReadWindowPath(wnd);
            }
            catch { }
            finally
            {
                ReleaseCom(wnd);
            }
        }

        return null;
    }

    private static string? ReadWindowPath(dynamic wnd)
    {
        dynamic? doc = null;
        dynamic? folder = null;
        dynamic? self = null;
        dynamic? focused = null;

        try
        {
            // LocationURL is the fastest and also covers redirected desktops.
            try
            {
                var url = wnd.LocationURL as string;
                if (!string.IsNullOrWhiteSpace(url) &&
                    url.StartsWith("file:", StringComparison.OrdinalIgnoreCase))
                {
                    try
                    {
                        var uri = new Uri(url);
                        if (uri.IsFile && !string.IsNullOrEmpty(uri.LocalPath))
                            return NormalizePath(uri.LocalPath);
                    }
                    catch { }
                }
            }
            catch { }

            try { doc = wnd.Document; } catch { return null; }
            if (doc is null) return null;

            try { folder = ((dynamic)doc).Folder; } catch { }
            if (folder is not null)
            {
                try { self = ((dynamic)folder).Self; } catch { }
                if (self is not null)
                {
                    try
                    {
                        var p = ((dynamic)self).Path as string;
                        if (!string.IsNullOrWhiteSpace(p)) return NormalizeOrVirtual(p);
                    }
                    catch { }
                }
            }

            try { focused = ((dynamic)doc).FocusedItem; } catch { }
            if (focused is not null)
            {
                try
                {
                    var p = ((dynamic)focused).Path as string;
                    if (!string.IsNullOrWhiteSpace(p)) return NormalizeOrVirtual(p);
                }
                catch { }
            }

            return null;
        }
        finally
        {
            ReleaseCom(focused);
            ReleaseCom(self);
            ReleaseCom(folder);
            ReleaseCom(doc);
        }
    }

    private static object CreateShell()
    {
        var type = Type.GetTypeFromCLSID(ShellAppClsid, throwOnError: true);
        return Activator.CreateInstance(type!)!;
    }

    private static string NormalizeOrVirtual(string path)
    {
        path = path.Trim();
        if (path.StartsWith("::", StringComparison.Ordinal)) return path;
        return NormalizePath(path);
    }

    private static string NormalizePath(string path)
    {
        try { path = Path.GetFullPath(path); } catch { }
        path = path.TrimEnd('\\', '/');
        if (path.Length == 2 && path[1] == ':') path += "\\";
        return path;
    }

    private void SetPath(string? path)
    {
        lock (_gate)
        {
            if (string.Equals(_currentPath, path, StringComparison.OrdinalIgnoreCase))
                return;
            _currentPath = path;
        }

        Log.Info("explorer -> " + (path ?? "(none)"));
        FolderChanged?.Invoke(path);
    }

    private static void ReleaseCom(object? value)
    {
        if (value is null || !Marshal.IsComObject(value)) return;
        try { Marshal.ReleaseComObject(value); } catch { }
    }

    // ─── Win32 ────────────────────────────────────────────────

    private static string GetClassName(IntPtr hWnd)
    {
        var buffer = new StringBuilder(256);
        return GetClassNameW(hWnd, buffer, buffer.Capacity) > 0 ? buffer.ToString() : "";
    }

    [DllImport("user32.dll", CharSet = CharSet.Unicode, EntryPoint = "GetClassNameW")]
    private static extern int GetClassNameW(IntPtr hWnd, StringBuilder lpClassName, int nMaxCount);

    [DllImport("user32.dll")]
    private static extern IntPtr GetForegroundWindow();

    [DllImport("user32.dll")]
    private static extern uint GetWindowThreadProcessId(IntPtr hWnd, out uint lpdwProcessId);

    [DllImport("user32.dll")]
    private static extern bool IsIconic(IntPtr hWnd);

    [DllImport("user32.dll")]
    private static extern bool IsWindowVisible(IntPtr hWnd);

    public void Dispose()
    {
        Stop();
        if (_thread.IsAlive)
            _thread.Join(1500);
        _stop.Dispose();
    }
}
