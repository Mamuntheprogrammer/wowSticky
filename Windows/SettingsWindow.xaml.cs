using System.Diagnostics;
using System.Reflection;
using System.Windows;
using System.Windows.Input;
using WowSticky.Services;

namespace WowSticky.Windows;

public partial class SettingsWindow : Window
{
    private readonly AppSettings _settings;
    private bool _loading;

    public event Action<bool>? LaunchAtStartupChanged;
    public event Action? TutorialRequested;
    public event Action? ResetRequested;

    public SettingsWindow(AppSettings settings)
    {
        InitializeComponent();
        _settings = settings;

        _loading = true;
        LaunchCheck.IsChecked = settings.LaunchAtStartup;
        _loading = false;

        var version = Assembly.GetExecutingAssembly().GetName().Version;
        VersionText.Text = $"WowSticky {version?.ToString(3) ?? "2.2.0"}";
    }

    private void LaunchCheck_Changed(object sender, RoutedEventArgs e)
    {
        if (_loading) return;

        var enabled = LaunchCheck.IsChecked == true;
        _settings.LaunchAtStartup = enabled;

        if (!SettingsService.ApplyStartup(enabled))
        {
            System.Windows.MessageBox.Show(this,
                "Windows did not let WowSticky update the startup entry. " +
                "You can enable it from Settings > Apps > Startup.",
                "Startup", MessageBoxButton.OK, MessageBoxImage.Information);
        }

        LaunchAtStartupChanged?.Invoke(enabled);
    }

    private void OpenData_Click(object sender, RoutedEventArgs e)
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
        catch (Exception ex)
        {
            Log.Error("open-data", ex);
        }
    }

    private void Tutorial_Click(object sender, RoutedEventArgs e)
    {
        Close();
        TutorialRequested?.Invoke();
    }

    private void Reset_Click(object sender, RoutedEventArgs e)
    {
        if (System.Windows.MessageBox.Show(this,
                "Reset startup and tutorial settings? Your notes are not touched.",
                "Reset settings", MessageBoxButton.YesNo, MessageBoxImage.Question) != MessageBoxResult.Yes)
            return;

        _loading = true;
        _settings.LaunchAtStartup = true;
        _settings.TutorialCompleted = false;
        _settings.ShowStartupBalloon = true;
        LaunchCheck.IsChecked = true;
        _loading = false;
        SettingsService.ApplyStartup(true);

        ResetRequested?.Invoke();
    }

    private void Header_MouseDown(object sender, MouseButtonEventArgs e)
    {
        if (e.ChangedButton == MouseButton.Left) DragMove();
    }

    private void Close_Click(object sender, RoutedEventArgs e) => Close();

    private void Window_PreviewKeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key == Key.Escape)
        {
            Close();
            e.Handled = true;
        }
    }
}
