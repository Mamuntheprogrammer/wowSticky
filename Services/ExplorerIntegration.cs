using Microsoft.Win32;

namespace WowSticky.Services;

/// <summary>
/// Adds "Create WowSticky note" to the Explorer right-click menu while the app
/// is running, and removes it on exit. Registering in HKCU needs no elevation.
/// </summary>
public static class ExplorerIntegration
{
    private const string MenuKey = "WowStickyNote";
    private const string MenuText = "Create WowSticky note";

    private static readonly (string Root, string Placeholder)[] Locations =
    [
        (@"Software\Classes\Directory\shell\" + MenuKey, "%1"),
        (@"Software\Classes\Directory\Background\shell\" + MenuKey, "%V"),
        (@"Software\Classes\DesktopBackground\Shell\" + MenuKey, "%V"),
    ];

    public static void Register()
    {
        var exe = Environment.ProcessPath;
        if (string.IsNullOrEmpty(exe)) return;

        foreach (var (root, placeholder) in Locations)
        {
            try
            {
                using var key = Registry.CurrentUser.CreateSubKey(root);
                if (key is null) continue;

                key.SetValue(null, MenuText);
                key.SetValue("Icon", $"\"{exe}\",0");

                using var command = key.CreateSubKey("command");
                command?.SetValue(null, $"\"{exe}\" --new-note \"{placeholder}\"");
            }
            catch (Exception ex)
            {
                Log.Error("explorer-menu", ex);
            }
        }
    }

    public static void Unregister()
    {
        foreach (var (root, _) in Locations)
        {
            try { Registry.CurrentUser.DeleteSubKeyTree(root, throwOnMissingSubKey: false); }
            catch (Exception ex) { Log.Error("explorer-menu-remove", ex); }
        }
    }
}
