using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Threading;
using WowSticky.Models;
using WowSticky.Services;
using WowSticky.Windows;
using WinForms = System.Windows.Forms;
using Drawing = System.Drawing;

namespace WowSticky;

public partial class App
{
    private static Mutex _singleInstanceMutex = null!;
    private static Drawing.Icon? _trayIconImage;

    private DatabaseService _db = null!;
    private FolderService _folderService = null!;
    private NoteService _noteService = null!;
    private ReminderService? _reminderService;
    private ExplorerWatcher? _explorerWatcher;
    private SettingsService _settingsService = null!;

    private WinForms.NotifyIcon _trayIcon = null!;
    private WinForms.ContextMenuStrip _trayMenu = null!;
    private WinForms.ToolStripMenuItem _folderItem = null!;
    private WinForms.ToolStripMenuItem _newNoteItem = null!;
    private WinForms.ToolStripMenuItem _hideItem = null!;
    private WinForms.ToolStripMenuItem _trashItem = null!;

    private readonly Dictionary<string, NoteWindow> _noteWindows = new();
    private readonly Dictionary<string, ReminderWindow> _reminderWindows = new();
    private readonly HashSet<string> _dismissedNoteIds = new();
    private readonly HashSet<string> _reminderActiveNoteIds = new();

    private Folder? _currentFolder;
    private EventWaitHandle? _showEvent;
    private HotkeyMessageWindow? _hotkeyWnd;
    private SearchWindow? _searchWindow;
    private TrashWindow? _trashWindow;
    private SettingsWindow? _settingsWindow;

    private volatile bool _stopping;
    private bool _cleanedUp;
    private bool _ownsInstance;
    private bool _hotkeyRegistered;

    private const int WM_HOTKEY = 0x0312;
    private const uint MOD_CONTROL = 0x0002;
    private const uint MOD_SHIFT = 0x0004;
    private const uint MOD_ALT = 0x0001;

    protected override void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);

        if (e.Args.Any(a => string.Equals(a, "--selftest", StringComparison.OrdinalIgnoreCase)))
        {
            var passed = SelfTest.Run();
            Shutdown(passed ? 0 : 1);
            return;
        }

        if (e.Args.Any(a => string.Equals(a, "--dump", StringComparison.OrdinalIgnoreCase)))
        {
            SelfTest.DumpLiveData();
            Shutdown(0);
            return;
        }

        Directory.CreateDirectory(Log.AppDataDir);
        HookGlobalExceptions();

        var newNotePath = GetNewNotePath(e.Args);

        _singleInstanceMutex = new Mutex(true, "WowSticky-SingleInstance", out var firstInstance);
        _ownsInstance = firstInstance;
        if (!firstInstance)
        {
            SignalExistingInstance(newNotePath);
            Shutdown(0);
            return;
        }

        // Create the wake-up handle before any slow work, so a second launch
        // can always reach us.
        _showEvent = new EventWaitHandle(false, EventResetMode.AutoReset, "WowSticky-ShowEvent");

        // A request left behind by a killed instance must not fire later.
        try { if (File.Exists(RequestFile)) File.Delete(RequestFile); } catch { }

        Task.Run(ListenForShowSignal);

        try
        {
            var dbPath = Path.Combine(Log.AppDataDir, "sticky-notes.db");
            var hadData = File.Exists(dbPath);

            _settingsService = new SettingsService(Path.Combine(Log.AppDataDir, "settings.json"));
            if (_settingsService.IsFirstRun)
            {
                // Upgrades from 1.x have notes but no settings file: don't show
                // the tutorial again just because settings are new.
                if (hadData)
                {
                    _settingsService.Settings.TutorialCompleted = true;
                    _settingsService.Settings.ShowStartupBalloon = false;
                }

                // The installer's startup task writes the Run entry before the
                // first launch (and removes it when unchecked), so take the
                // first-run choice from there instead of always enabling it.
                _settingsService.Settings.LaunchAtStartup = SettingsService.IsStartupRegistered();
                SettingsService.ApplyStartup(_settingsService.Settings.LaunchAtStartup);
                _settingsService.Save();
            }

            _db = new DatabaseService(dbPath);
            _folderService = new FolderService(_db);
            _noteService = new NoteService(_db);

            // Upgrades have notes but no FirstNoteCreated flag yet. Mark those
            // as done so they never get an unexpected extra note. A fresh
            // install (or a launch killed before the note was made) gets one.
            var needsFirstNote = false;
            if (!_settingsService.Settings.FirstNoteCreated)
            {
                if (_noteService.HasAnyNote())
                {
                    _settingsService.Settings.FirstNoteCreated = true;
                    _settingsService.Save();
                }
                else
                {
                    needsFirstNote = true;
                }
            }

            CreateTrayIcon();
            ExplorerIntegration.Register();

            _reminderService = new ReminderService(_noteService, Dispatcher);
            _reminderService.Start(OnReminderTriggered);

            // WOWSTICKY_NO_FOLDER_WATCH is a test hook: UI checks need a note to
            // stay on screen while the test drives its buttons.
            if (!string.Equals(Environment.GetEnvironmentVariable("WOWSTICKY_NO_FOLDER_WATCH"),
                    "1", StringComparison.Ordinal))
            {
                _explorerWatcher = new ExplorerWatcher();
                _explorerWatcher.FolderChanged += OnExplorerFolderChanged;
                _explorerWatcher.Start();
            }

            RegisterHotkey();

            // First note window is expensive to build (BAML, WPF init, shadow
            // shader). Warm it up once the app is idle instead of delaying the
            // tray icon, and only if no real note has opened in the meantime.
            Dispatcher.BeginInvoke(DispatcherPriority.ApplicationIdle, new Action(() =>
            {
                if (_noteWindows.Count == 0 && !_stopping) WarmUpNoteWindow();
            }));

            // If no Explorer folder is in front at launch (for example when
            // Windows signs in), bring back the last folder's notes instead of
            // looking like the app did nothing.
            ScheduleStartupFolder();

            if (_settingsService.Settings.ShowStartupBalloon)
            {
                ShowBalloon("WowSticky",
                    "Running in the system tray. Right-click the icon or press Ctrl+Shift+W for quick access.",
                    3000);
                _settingsService.Settings.ShowStartupBalloon = false;
                _settingsService.Save();
            }

            ShowTutorialIfNeeded();

            // A fresh install starts with one empty note in the folder the
            // person is looking at, so the app does not look like it only
            // lives in the tray. On upgrades, existing notes stay untouched.
            if (needsFirstNote && string.IsNullOrEmpty(newNotePath))
                ScheduleFirstNote();

            if (!string.IsNullOrEmpty(newNotePath))
                HandleNewNoteRequest(newNotePath);

            if (HasArg(e.Args, "--open-search")) OpenSearch();
            if (HasArg(e.Args, "--open-trash")) OpenTrash();
            if (HasArg(e.Args, "--open-settings")) OpenSettings();
            if (HasArg(e.Args, "--open-about")) ShowAboutDialog();
            if (HasArg(e.Args, "--open-tutorial")) RunTutorial();

            Log.Info($"started in {Process.GetCurrentProcess().StartTime:O}");
        }
        catch (Exception ex)
        {
            Log.Error("startup", ex);
            System.Windows.MessageBox.Show($"Startup error: {ex.Message}", "WowSticky",
                MessageBoxButton.OK, MessageBoxImage.Error);
            ShutdownApp();
        }
    }

    private void HookGlobalExceptions()
    {
        DispatcherUnhandledException += (_, args) =>
        {
            Log.Error("UI", args.Exception);
            args.Handled = true;
        };

        AppDomain.CurrentDomain.UnhandledException += (_, args) =>
        {
            if (args.ExceptionObject is Exception ex)
                Log.Error("FATAL", ex);
        };

        TaskScheduler.UnobservedTaskException += (_, args) =>
        {
            Log.Error("task", args.Exception);
            args.SetObserved();
        };
    }

    private static bool HasArg(string[] args, string name) =>
        args.Any(a => string.Equals(a, name, StringComparison.OrdinalIgnoreCase));

    /// <summary>Reads "--new-note &lt;path&gt;" from the Explorer context menu.</summary>
    private static string? GetNewNotePath(string[] args)
    {
        for (var i = 0; i < args.Length - 1; i++)
        {
            if (!string.Equals(args[i], "--new-note", StringComparison.OrdinalIgnoreCase))
                continue;

            var path = args[i + 1].Trim().Trim('"');
            if (string.IsNullOrWhiteSpace(path) || path is "%1" or "%V")
                return null;

            try
            {
                if (Directory.Exists(path)) return path;
                if (File.Exists(path)) return Path.GetDirectoryName(path);
            }
            catch { }

            return path;
        }
        return null;
    }

    // ─── Single Instance ──────────────────────────────────────

    private static string RequestFile => Path.Combine(Log.AppDataDir, "request.txt");
    private const string SearchRequest = "__search__";

    private static void SignalExistingInstance(string? newNotePath)
    {
        try
        {
            Directory.CreateDirectory(Log.AppDataDir);
            File.WriteAllText(RequestFile,
                string.IsNullOrWhiteSpace(newNotePath) ? SearchRequest : newNotePath);
        }
        catch (Exception ex)
        {
            Log.Error("instance-request", ex);
        }

        // The first instance may still be starting; retry briefly.
        for (var i = 0; i < 20; i++)
        {
            try
            {
                using var evt = EventWaitHandle.OpenExisting("WowSticky-ShowEvent");
                evt.Set();
                return;
            }
            catch
            {
                Thread.Sleep(100);
            }
        }
    }

    private void ListenForShowSignal()
    {
        while (!_stopping)
        {
            try
            {
                _showEvent?.WaitOne();
                if (_stopping) return;

                string? request = null;
                try
                {
                    if (File.Exists(RequestFile))
                    {
                        request = File.ReadAllText(RequestFile).Trim();
                        File.Delete(RequestFile);
                    }
                }
                catch { }

                Dispatcher.BeginInvoke(new Action(() =>
                {
                    if (!string.IsNullOrEmpty(request) && request != SearchRequest)
                    {
                        HandleNewNoteRequest(request);
                        return;
                    }

                    // Launching WowSticky again (shortcut or desktop icon) is a
                    // request to find a note, not to start a second copy.
                    OpenSearch();
                }));
            }
            catch
            {
                break;
            }
        }
    }

    // ─── Global Hotkey ───────────────────────────────────────

    private void RegisterHotkey()
    {
        _hotkeyWnd = new HotkeyMessageWindow();
        _hotkeyWnd.CreateHandle(new WinForms.CreateParams { Caption = "WowStickyHotkey" });
        _hotkeyWnd.HotkeyPressed += () =>
            Dispatcher.BeginInvoke(new Action(ToggleAllNotes));

        _hotkeyRegistered =
            RegisterHotKey(_hotkeyWnd.Handle, 1, MOD_CONTROL | MOD_SHIFT, (uint)WinForms.Keys.W) ||
            RegisterHotKey(_hotkeyWnd.Handle, 1, MOD_CONTROL | MOD_ALT, (uint)WinForms.Keys.W);

        if (!_hotkeyRegistered)
        {
            ShowBalloon("Hotkey unavailable",
                "Ctrl+Shift+W is already used by another app. Use the tray icon instead.", 3500);
        }
    }

    private class HotkeyMessageWindow : WinForms.NativeWindow
    {
        public event Action? HotkeyPressed;

        protected override void WndProc(ref WinForms.Message m)
        {
            if (m.Msg == WM_HOTKEY) HotkeyPressed?.Invoke();
            base.WndProc(ref m);
        }
    }

    private void ToggleAllNotes()
    {
        if (_noteWindows.Values.Any(w => w.IsVisible))
            HideAllNotes();
        else
            ShowAllNotes();
    }

    [DllImport("user32.dll")]
    private static extern bool RegisterHotKey(IntPtr hWnd, int id, uint fsModifiers, uint vk);

    [DllImport("user32.dll")]
    private static extern bool UnregisterHotKey(IntPtr hWnd, int id);

    // ─── Tray Icon ────────────────────────────────────────────

    /// <summary>Desktop folder path in the same normalized form Explorer reports.</summary>
    private static string DesktopPath()
    {
        try
        {
            var path = Environment.GetFolderPath(Environment.SpecialFolder.Desktop);
            if (!string.IsNullOrWhiteSpace(path)) return NormalizeFolderPath(path);
        }
        catch { }
        return "";
    }

    private static string NormalizeFolderPath(string path)
    {
        try { path = Path.GetFullPath(path); } catch { }
        path = path.TrimEnd('\\', '/');
        if (path.Length == 2 && path[1] == ':') path += "\\";
        return path;
    }

    /// <summary>The Desktop folder row, if any notes have ever been made there.</summary>
    private string? DesktopFolderId()
    {
        var path = DesktopPath();
        if (string.IsNullOrWhiteSpace(path)) return null;
        try { return _folderService.GetByPath(path)?.Id; } catch { return null; }
    }

    private static bool IsDesktopNote(NoteWindow window, string? desktopFolderId) =>
        desktopFolderId is not null &&
        string.Equals(window.FolderId, desktopFolderId, StringComparison.Ordinal);

    /// <summary>Last folder shown, else the Desktop. Null when neither exists.</summary>
    private string? GetFallbackFolder()
    {
        try
        {
            var last = _settingsService.Settings.LastFolderPath;
            if (!string.IsNullOrWhiteSpace(last) && Directory.Exists(last))
                return last;

            var desktop = Environment.GetFolderPath(Environment.SpecialFolder.Desktop);
            if (!string.IsNullOrWhiteSpace(desktop) && Directory.Exists(desktop))
                return desktop;
        }
        catch { }

        return null;
    }

    private void ScheduleStartupFolder()
    {
        var fallback = GetFallbackFolder();
        if (fallback is null) return;

        var timer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(900) };
        timer.Tick += (_, _) =>
        {
            timer.Stop();
            if (!_stopping && _currentFolder == null)
                ApplyFolder(fallback);
        };
        timer.Start();
    }

    /// <summary>
    /// First note window costs a few hundred ms (BAML load, WPF init, shadow
    /// shader compile). Build one invisible window at startup so the first
    /// Explorer folder switch feels instant instead of stalling.
    /// </summary>
    private void WarmUpNoteWindow()
    {
        var watch = Stopwatch.StartNew();
        try
        {
            var probe = new Note
            {
                Id = "warmup-" + Guid.NewGuid().ToString("N"),
                FolderId = "",
                Color = "#FFE066",
                Opacity = 1.0,
                Width = 320,
                Height = 340,
                FontSize = 14
            };

            var window = new NoteWindow(_noteService, probe)
            {
                Left = -20000,
                Top = -20000,
                Opacity = 0,
                ShowInTaskbar = false
            };
            window.Show();
            window.UpdateLayout();
            window.Hide();
            window.Close();
            Log.Info($"note window warm-up {watch.ElapsedMilliseconds} ms");
        }
        catch (Exception ex)
        {
            Log.Error("warmup", ex);
        }
    }

    private void CreateTrayIcon()
    {
        _trayMenu = new WinForms.ContextMenuStrip { ShowImageMargin = false };
        _trayMenu.Opening += (_, _) => UpdateTrayState();

        _folderItem = new WinForms.ToolStripMenuItem("No folder active") { Enabled = false };
        _trayMenu.Items.Add(_folderItem);
        _trayMenu.Items.Add(new WinForms.ToolStripSeparator());

        _newNoteItem = new WinForms.ToolStripMenuItem(
            "New Note Here", null, (_, _) => CreateNewNote());
        _trayMenu.Items.Add(_newNoteItem);

        // Works without any Explorer window open: the note belongs to the
        // Desktop folder, so it does not hide when other notes do.
        _trayMenu.Items.Add(new WinForms.ToolStripMenuItem(
            "New Desktop Note", null, (_, _) => CreateDesktopNote()));

        _hideItem = new WinForms.ToolStripMenuItem(
            "Hide Notes", null, (_, _) => HideAllNotes());
        _trayMenu.Items.Add(_hideItem);

        _trayMenu.Items.Add(new WinForms.ToolStripMenuItem(
            "Search Notes…", null, (_, _) => OpenSearch()));

        _trashItem = new WinForms.ToolStripMenuItem(
            "Trash…", null, (_, _) => OpenTrash());
        _trayMenu.Items.Add(_trashItem);

        _trayMenu.Items.Add(new WinForms.ToolStripSeparator());
        _trayMenu.Items.Add(new WinForms.ToolStripMenuItem(
            "Settings…", null, (_, _) => OpenSettings()));
        _trayMenu.Items.Add(new WinForms.ToolStripMenuItem(
            "Open Data Folder", null, (_, _) => OpenDataFolder()));
        _trayMenu.Items.Add(new WinForms.ToolStripMenuItem(
            "About WowSticky", null, (_, _) => ShowAboutDialog()));
        _trayMenu.Items.Add(new WinForms.ToolStripMenuItem(
            "Quit", null, (_, _) => ShutdownApp()));

        _trayIcon = new WinForms.NotifyIcon
        {
            Icon = CreateAppIcon(),
            Text = "WowSticky  (Ctrl+Shift+W)",
            Visible = true,
            ContextMenuStrip = _trayMenu
        };

        _trayIcon.MouseClick += (_, args) =>
        {
            if (args.Button == WinForms.MouseButtons.Left) ShowAllNotes();
        };
        _trayIcon.DoubleClick += (_, _) => OpenSearch();
    }

    private static Drawing.Icon CreateAppIcon()
    {
        try
        {
            var exe = Environment.ProcessPath;
            if (!string.IsNullOrEmpty(exe))
            {
                var icon = Drawing.Icon.ExtractAssociatedIcon(exe);
                if (icon != null)
                {
                    _trayIconImage = icon;
                    return icon;
                }
            }
        }
        catch { }

        return Drawing.SystemIcons.Application;
    }

    private void UpdateTrayState()
    {
        if (_trayMenu == null) return;

        _folderItem.Text = _currentFolder != null
            ? "📁 " + ShortenPath(_currentFolder.Name)
            : "No folder active";

        // "New Note Here" follows the active Explorer folder. With no folder
        // open, use the dedicated Desktop item instead.
        _newNoteItem.Enabled = _currentFolder != null;
        _hideItem.Enabled = _noteWindows.Values.Any(w => w.IsVisible);

        var trashCount = 0;
        try { trashCount = _noteService?.GetTrashCount() ?? 0; } catch { }
        _trashItem.Text = trashCount > 0 ? $"🗑 Trash ({trashCount})…" : "🗑 Trash…";
    }

    private static string ShortenPath(string path)
    {
        if (path.Length <= 68) return path;
        return "…" + path[^65..];
    }

    private void ShowBalloon(string title, string text, int milliseconds)
    {
        try
        {
            if (_trayIcon is { Visible: true })
                _trayIcon.ShowBalloonTip(milliseconds, title, text, WinForms.ToolTipIcon.Info);
        }
        catch { }
    }

    private void ShowAboutDialog()
    {
        try { new AboutWindow().ShowDialog(); }
        catch (Exception ex) { Log.Error("about", ex); }
    }

    private void OpenDataFolder()
    {
        try
        {
            Process.Start(new ProcessStartInfo
            {
                FileName = "explorer.exe",
                Arguments = Log.AppDataDir,
                UseShellExecute = true
            });
        }
        catch (Exception ex) { Log.Error("open-data", ex); }
    }

    // ─── Folder Events ────────────────────────────────────────

    private void OnExplorerFolderChanged(string? path)
    {
        if (_stopping) return;
        Dispatcher.BeginInvoke(new Action(() => ApplyFolder(path)));
    }

    private void ApplyFolder(string? path)
    {
        if (_stopping) return;

        try
        {
            if (path == null)
            {
                // Desktop notes are exempt: they stay visible when another
                // app is in front, like ordinary desktop sticky notes.
                _currentFolder = null;
                HideAllNotesExceptDesktop();
                UpdateTrayState();
                return;
            }

            var sw = Stopwatch.StartNew();
            var folder = _folderService.GetOrCreate(path);
            _currentFolder = folder;

            if (!path.StartsWith("::", StringComparison.Ordinal))
                _settingsService.Settings.LastFolderPath = path;
            var count = OpenFolderNotes(folder);
            UpdateTrayState();
            Log.Info($"folder -> {path} ({count} notes, {sw.ElapsedMilliseconds} ms)");
        }
        catch (Exception ex)
        {
            Log.Error("folder-switch", ex);
        }
    }

    private int OpenFolderNotes(Folder folder)
    {
        var notes = _noteService.GetByFolder(folder.Id);
        var ids = notes.Select(n => n.Id).ToHashSet(StringComparer.Ordinal);

        // Hide notes from other folders, but leave Desktop notes alone. They
        // are the one exception to folder-aware hiding.
        var desktopFolderId = DesktopFolderId();
        foreach (var window in _noteWindows.Values)
        {
            if (ids.Contains(window.NoteId)) continue;
            if (_reminderActiveNoteIds.Contains(window.NoteId)) continue;
            if (IsDesktopNote(window, desktopFolderId)) continue;
            window.Hide();
        }

        var shown = 0;
        foreach (var note in notes)
        {
            if (_dismissedNoteIds.Contains(note.Id)) continue;

            if (_noteWindows.TryGetValue(note.Id, out var existing))
                ShowNote(existing);
            else
                CreateNoteWindow(note, activate: false);
            shown++;
        }
        return shown;
    }

    private static void ShowNote(NoteWindow window)
    {
        if (window.WindowState == WindowState.Minimized)
            window.WindowState = WindowState.Normal;
        window.Show();
    }

    private void ShowAllNotes()
    {
        _dismissedNoteIds.Clear();

        if (_currentFolder == null)
        {
            var path = _explorerWatcher?.CurrentPath ?? GetFallbackFolder();
            if (!string.IsNullOrEmpty(path))
            {
                ApplyFolder(path);
                ShowDesktopNotes();
                return;
            }

            ShowDesktopNotes();
            ShowBalloon("No folder active",
                "Open a folder in File Explorer and WowSticky will follow it.", 2500);
            return;
        }

        OpenFolderNotes(_currentFolder);
        ShowDesktopNotes();
    }

    /// <summary>
    /// Brings Desktop notes back after Hide Notes or an individual dismiss.
    /// They are not tied to the active Explorer folder, so they always return.
    /// </summary>
    private void ShowDesktopNotes()
    {
        var folderId = DesktopFolderId();
        if (folderId == null) return;

        List<Note> notes;
        try { notes = _noteService.GetByFolder(folderId); }
        catch { return; }

        foreach (var note in notes)
        {
            if (_dismissedNoteIds.Contains(note.Id)) continue;

            if (_noteWindows.TryGetValue(note.Id, out var existing))
                ShowNote(existing);
            else
                CreateNoteWindow(note, activate: false);
        }
    }

    private void HideAllNotes()
    {
        foreach (var window in _noteWindows.Values)
        {
            if (!_reminderActiveNoteIds.Contains(window.NoteId))
                window.Hide();
        }
    }

    /// <summary>Hides folder notes but keeps Desktop notes on screen.</summary>
    private void HideAllNotesExceptDesktop()
    {
        var desktopFolderId = DesktopFolderId();
        foreach (var window in _noteWindows.Values)
        {
            if (_reminderActiveNoteIds.Contains(window.NoteId)) continue;
            if (IsDesktopNote(window, desktopFolderId)) continue;
            window.Hide();
        }
    }

    private void OnNoteDismissed(string id)
    {
        _dismissedNoteIds.Add(id);
        _reminderActiveNoteIds.Remove(id);

        if (_reminderWindows.TryGetValue(id, out var reminder))
            reminder.Close();
    }

    private void OnNoteDuplicateRequested(Note copy)
    {
        CreateNoteWindow(copy, activate: true);
    }

    private NoteWindow CreateNoteWindow(Note note, bool activate)
    {
        if (_noteWindows.TryGetValue(note.Id, out var existing))
        {
            ShowNote(existing);
            if (activate) existing.FocusContent();
            return existing;
        }

        var watch = Stopwatch.StartNew();
        var window = new NoteWindow(_noteService, note);
        window.Dismissed += OnNoteDismissed;
        window.DuplicateRequested += OnNoteDuplicateRequested;
        window.SettingsRequested += OpenSettings;

        _noteWindows[note.Id] = window;
        window.Closed += (_, _) => _noteWindows.Remove(note.Id);

        window.Show();
        if (activate) window.FocusContent();
        Log.Info($"note window open {watch.ElapsedMilliseconds} ms");
        return window;
    }

    private void ShowNoteById(string id, bool activate)
    {
        try
        {
            if (_noteWindows.TryGetValue(id, out var existing))
            {
                ShowNote(existing);
                if (activate) existing.FocusContent();
                return;
            }

            var note = _noteService.GetById(id);
            if (note == null || note.Trashed) return;
            CreateNoteWindow(note, activate);
        }
        catch (Exception ex)
        {
            Log.Error("show-note " + id, ex);
        }
    }

    private void CreateNewNote()
    {
        try
        {
            var folder = EnsureFolder();
            var (x, y) = NextNotePosition();
            var note = _noteService.Create(folder.Id, x, y);
            var window = CreateNoteWindow(note, activate: true);
            _dismissedNoteIds.Remove(note.Id);
            window.FocusContent();
        }
        catch (Exception ex)
        {
            Log.Error("new-note", ex);
        }
    }

    /// <summary>
    /// Creates a note on the Desktop without needing an Explorer window. It
    /// uses the same Desktop folder as the Explorer menu, so both notes behave
    /// the same way: they stay visible when folder notes hide.
    /// </summary>
    private void CreateDesktopNote()
    {
        try
        {
            var path = DesktopPath();
            if (string.IsNullOrWhiteSpace(path)) path = "C:\\";

            var folder = _folderService.GetOrCreate(path);
            var (x, y) = NextNotePosition();
            var note = _noteService.Create(folder.Id, x, y);
            _dismissedNoteIds.Remove(note.Id);

            var window = CreateNoteWindow(note, activate: true);
            window.FocusContent();
            UpdateTrayState();
        }
        catch (Exception ex)
        {
            Log.Error("new-desktop-note", ex);
        }
    }

    /// <summary>Creates a note for a folder supplied by the Explorer context menu.</summary>
    private bool HandleNewNoteRequest(string? path)
    {
        try
        {
            if (string.IsNullOrWhiteSpace(path) || !Directory.Exists(path))
                path = Environment.GetFolderPath(Environment.SpecialFolder.Desktop);
            if (string.IsNullOrWhiteSpace(path))
                path = "C:\\";

            var folder = _folderService.GetOrCreate(path);
            _currentFolder = folder;

            var (x, y) = NextNotePosition();
            var note = _noteService.Create(folder.Id, x, y);
            _dismissedNoteIds.Remove(note.Id);

            OpenFolderNotes(folder);
            ShowNoteById(note.Id, activate: true);
            UpdateTrayState();
            return true;
        }
        catch (Exception ex)
        {
            Log.Error("new-note-request", ex);
            return false;
        }
    }

    private Folder EnsureFolder()
    {
        if (_currentFolder != null) return _currentFolder;

        var path = _explorerWatcher?.CurrentPath;
        if (string.IsNullOrWhiteSpace(path))
            path = Environment.GetFolderPath(Environment.SpecialFolder.Desktop);
        if (string.IsNullOrWhiteSpace(path))
            path = "C:\\";

        var folder = _folderService.GetOrCreate(path);
        _currentFolder = folder;
        UpdateTrayState();
        return folder;
    }

    private (double x, double y) NextNotePosition()
    {
        var work = SystemParameters.WorkArea;
        var step = _noteWindows.Count % 10;
        var width = 340.0;
        var height = 380.0;

        var x = work.Left + 100 + step * 28;
        var y = work.Top + 90 + step * 28;

        x = Math.Clamp(x, work.Left + 8, Math.Max(work.Left + 8, work.Right - width - 8));
        y = Math.Clamp(y, work.Top + 8, Math.Max(work.Top + 8, work.Bottom - height - 8));
        return (x, y);
    }

    // ─── Reminders ────────────────────────────────────────────

    private void OnReminderTriggered(Note note)
    {
        _dismissedNoteIds.Remove(note.Id);
        _reminderActiveNoteIds.Add(note.Id);

        if (_noteWindows.TryGetValue(note.Id, out var noteWindow))
            noteWindow.SyncReminderState(note);

        if (_reminderWindows.TryGetValue(note.Id, out var existing))
        {
            existing.Topmost = true;
            existing.Show();
            existing.Activate();
            return;
        }

        var folderName = _folderService.GetById(note.FolderId)?.Name ?? "Unknown folder";
        var popup = new ReminderWindow(note, folderName);
        popup.Dismissed += OnReminderDismissed;
        popup.Snoozed += OnReminderSnoozed;
        popup.OpenRequested += OnReminderOpenRequested;

        _reminderWindows[note.Id] = popup;
        popup.Closed += (_, _) => _reminderWindows.Remove(note.Id);
        popup.Show();
        popup.Activate();
    }

    private void OnReminderDismissed(string noteId)
    {
        _reminderActiveNoteIds.Remove(noteId);
    }

    private void OnReminderSnoozed(string noteId, int minutes)
    {
        _reminderActiveNoteIds.Remove(noteId);

        try
        {
            _noteService.SnoozeReminder(noteId, DateTime.Now.AddMinutes(minutes));
            var updated = _noteService.GetById(noteId);
            if (updated != null && _noteWindows.TryGetValue(noteId, out var window))
                window.SyncReminderState(updated);
        }
        catch (Exception ex)
        {
            Log.Error("snooze", ex);
        }

        var label = minutes >= 60 ? $"{minutes / 60} hour" : $"{minutes} minutes";
        ShowBalloon("Reminder snoozed", $"We'll remind you again in {label}.", 2200);
    }

    private void OnReminderOpenRequested(string noteId)
    {
        _reminderActiveNoteIds.Remove(noteId);
        ShowNoteById(noteId, activate: true);
    }

    // ─── Utility Windows ──────────────────────────────────────

    private void OpenSearch()
    {
        if (_searchWindow is { IsVisible: true })
        {
            _searchWindow.Activate();
            return;
        }

        var window = new SearchWindow(_noteService);
        window.OpenRequested += note => ShowNoteById(note.Id, activate: true);
        window.Deleted += id =>
        {
            OnNoteDismissed(id);
            if (_noteWindows.TryGetValue(id, out var noteWindow))
                noteWindow.Close();
            UpdateTrayState();
        };
        window.Closed += (_, _) => _searchWindow = null;
        _searchWindow = window;
        window.Show();
        window.Activate();

        // Make the overview win the foreground race when it is opened from a
        // second launch or the tray, without leaving the window topmost.
        try
        {
            window.Topmost = true;
            window.Topmost = false;
        }
        catch { }
    }

    private void OpenTrash()
    {
        if (_trashWindow is { IsVisible: true })
        {
            _trashWindow.Activate();
            return;
        }

        var window = new TrashWindow(_noteService);
        window.Restored += id =>
        {
            _dismissedNoteIds.Remove(id);
            if (_currentFolder != null)
                OpenFolderNotes(_currentFolder);
        };
        window.Changed += () => UpdateTrayState();
        window.Closed += (_, _) => { _trashWindow = null; UpdateTrayState(); };
        _trashWindow = window;
        window.Show();
        window.Activate();
    }

    private void OpenSettings()
    {
        if (_settingsWindow is { IsVisible: true })
        {
            _settingsWindow.Activate();
            return;
        }

        var window = new SettingsWindow(_settingsService.Settings);
        window.LaunchAtStartupChanged += _ => _settingsService.Save();
        window.TutorialRequested += RunTutorial;
        window.ResetRequested += () =>
        {
            _settingsService.Save();
            UpdateTrayState();
        };
        window.Closed += (_, _) => { _settingsWindow = null; _settingsService.Save(); UpdateTrayState(); };
        _settingsWindow = window;
        window.Show();
        window.Activate();
    }

    // ─── Tutorial ─────────────────────────────────────────────

    private void ShowTutorialIfNeeded()
    {
        if (_settingsService.Settings.TutorialCompleted) return;
        RunTutorial();
    }

    private void RunTutorial()
    {
        try { new TutorialWindow().ShowDialog(); }
        catch (Exception ex) { Log.Error("tutorial", ex); }

        _settingsService.Settings.TutorialCompleted = true;
        _settingsService.Settings.ShowStartupBalloon = false;
        _settingsService.Save();
    }

    /// <summary>
    /// Waits briefly for the Explorer watcher to report the active folder, then
    /// creates one empty note there. Used only on a fresh install.
    /// </summary>
    private void ScheduleFirstNote()
    {
        var timer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(800) };
        timer.Tick += (_, _) =>
        {
            timer.Stop();
            if (_stopping || _noteWindows.Count > 0) return;

            var path = _explorerWatcher?.CurrentPath ?? GetFallbackFolder();
            if (string.IsNullOrWhiteSpace(path)) path = "C:\\";
            if (HandleNewNoteRequest(path))
            {
                _settingsService.Settings.FirstNoteCreated = true;
                _settingsService.Save();
            }
        };
        timer.Start();
    }

    // ─── Shutdown ─────────────────────────────────────────────

    private void ShutdownApp()
    {
        _stopping = true;
        _settingsService?.Save();
        Shutdown(0);
    }

    private void Cleanup()
    {
        if (_cleanedUp) return;
        _cleanedUp = true;
        _stopping = true;

        try { _settingsService?.Save(); } catch { }
        try { _reminderService?.Stop(); } catch { }
        try { _explorerWatcher?.Stop(); } catch { }

        // A second launch only forwards its request and exits. It must not
        // remove the running instance's Explorer menu or release its mutex.
        if (_ownsInstance)
        {
            try { ExplorerIntegration.Unregister(); } catch { }
        }

        try { _showEvent?.Set(); } catch { }

        foreach (var window in _noteWindows.Values.ToList())
        {
            try { window.Close(); } catch { }
        }
        _noteWindows.Clear();

        foreach (var window in _reminderWindows.Values.ToList())
        {
            try { window.Close(); } catch { }
        }
        _reminderWindows.Clear();

        try { _searchWindow?.Close(); } catch { }
        try { _trashWindow?.Close(); } catch { }
        try { _settingsWindow?.Close(); } catch { }

        if (_hotkeyWnd != null)
        {
            try
            {
                if (_hotkeyRegistered) UnregisterHotKey(_hotkeyWnd.Handle, 1);
                _hotkeyWnd.DestroyHandle();
            }
            catch { }
        }

        try { _reminderService?.Dispose(); } catch { }
        try { _explorerWatcher?.Dispose(); } catch { }

        if (_trayIcon != null)
        {
            try { _trayIcon.Visible = false; } catch { }
            try { _trayIcon.Dispose(); } catch { }
        }

        try { _trayMenu?.Dispose(); } catch { }
        try { _trayIconImage?.Dispose(); } catch { }
        try { _showEvent?.Dispose(); } catch { }

        if (_ownsInstance)
        {
            try { _singleInstanceMutex?.ReleaseMutex(); } catch { }
        }
    }

    protected override void OnExit(ExitEventArgs e)
    {
        Cleanup();
        base.OnExit(e);
    }
}
