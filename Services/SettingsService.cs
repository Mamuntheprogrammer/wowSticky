using System.Text.Json;
using Microsoft.Win32;

namespace WowSticky.Services;

public sealed class AppSettings
{
    public bool LaunchAtStartup { get; set; } = true;
    public bool TutorialCompleted { get; set; }
    public bool ShowStartupBalloon { get; set; } = true;

    /// <summary>True once the fresh-install starter note has been created.</summary>
    public bool FirstNoteCreated { get; set; }

    /// <summary>Last real folder shown, used to bring notes back on launch.</summary>
    public string? LastFolderPath { get; set; }
}

/// <summary>
/// Small JSON settings file next to the database. Kept deliberately boring:
/// a handful of booleans that survive upgrades and are trivial to edit.
/// </summary>
public sealed class SettingsService
{
    private const string RunKeyPath = @"Software\Microsoft\Windows\CurrentVersion\Run";
    private const string RunValueName = "WowSticky";

    private readonly string _path;
    private readonly JsonSerializerOptions _json = new() { WriteIndented = true };

    public AppSettings Settings { get; private set; }
    public bool IsFirstRun { get; }

    public SettingsService(string path)
    {
        _path = path;
        IsFirstRun = !File.Exists(path);
        Settings = Load(path);
    }

    private static AppSettings Load(string path)
    {
        try
        {
            if (File.Exists(path))
            {
                var json = File.ReadAllText(path);
                if (!string.IsNullOrWhiteSpace(json))
                    return JsonSerializer.Deserialize<AppSettings>(json) ?? new AppSettings();
            }
        }
        catch { /* a corrupt settings file should never stop the app */ }

        return new AppSettings();
    }

    public void Save()
    {
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(_path)!);
            var temp = _path + ".tmp";
            File.WriteAllText(temp, JsonSerializer.Serialize(Settings, _json));
            File.Move(temp, _path, overwrite: true);
        }
        catch { /* settings are a convenience, not a hard dependency */ }
    }

    /// <summary>Writes or removes the HKCU Run entry.</summary>
    public static bool ApplyStartup(bool enabled)
    {
        try
        {
            using var key = Registry.CurrentUser.CreateSubKey(RunKeyPath, writable: true);
            if (key == null) return false;

            if (!enabled)
            {
                key.DeleteValue(RunValueName, throwOnMissingValue: false);
                return true;
            }

            var exe = Environment.ProcessPath;
            if (string.IsNullOrWhiteSpace(exe) ||
                string.Equals(Path.GetFileNameWithoutExtension(exe), "dotnet", StringComparison.OrdinalIgnoreCase))
                return false;

            // The small installer keeps .NET in a private "runtime" folder.
            // Windows startup must go through the launcher so DOTNET_ROOT is
            // set before the apphost looks for a runtime.
            exe = AppPaths.LaunchTarget();

            key.SetValue(RunValueName, $"\"{exe}\"");
            return true;
        }
        catch
        {
            return false;
        }
    }

    public static bool IsStartupRegistered()
    {
        try
        {
            using var key = Registry.CurrentUser.OpenSubKey(RunKeyPath);
            return key?.GetValue(RunValueName) is string s && s.Length > 0;
        }
        catch
        {
            return false;
        }
    }
}
