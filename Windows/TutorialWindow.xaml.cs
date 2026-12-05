using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Shapes;

namespace WowSticky.Windows;

public partial class TutorialWindow : Window
{
    private readonly Step[] _steps =
    [
        new("📁", "Folder-Aware Notes",
            "Your notes are linked to folders. Switch to any folder in Explorer and your notes for that folder appear automatically. Switch away and they hide."),
        new("💻", "System Tray — The Control Center",
            "WowSticky runs in your system tray (notification area near the clock). You control everything from here. Look for the tray icon and right-click it to create notes, show/hide all notes, open the data folder, or quit the app."),
        new("📌", "Pin & Lock",
            "Pin keeps a note at a fixed screen position. Lock makes it read-only — perfect for temporary reference notes you don't want to accidentally edit. Right-click a note for duplicate, color and always-on-top controls."),
        new("🎨", "Colors & Transparency",
            "Click the palette button to open the color picker — one click per color, no cycling. Drag the transparency slider in the same panel to make the note body see-through. Use the + and − buttons in the footer to change text size."),
        new("↔️", "Drag & Resize",
            "Drag the empty strip at the top of the note, or the footer, to move it anywhere. Grab any edge or corner to resize it."),
        new("💾", "Auto-Save",
            "Everything saves automatically. Close a note and it will be right back when you revisit the folder — even if you close the app."),
        new("⌨️", "Keyboard Shortcut",
            "Press Ctrl+Shift+W anywhere to show or hide all notes instantly. The tray icon also responds to double-click."),
        new("🔎", "Search Everywhere",
            "Right-click the tray icon and choose Search notes to find text across every folder. Press Enter to jump straight to a note."),
        new("⏰", "Reminders",
            "Click the bell on a note to set a reminder. When it rings you can dismiss it, snooze it for 5 minutes, 10 minutes or an hour, or open the note."),
        new("🗑", "Trash & Restore",
            "The trash button moves a note to Trash instead of deleting it forever. Open Trash from the tray to restore a note or empty it permanently."),
    ];

    private int _current;

    public TutorialWindow()
    {
        InitializeComponent();
        ShowStep(0);
    }

    private void ShowStep(int i)
    {
        _current = i;
        var s = _steps[i];
        TitleText.Text = s.Title;
        IconText.Text = s.Icon;
        DescText.Text = s.Desc;
        CounterText.Text = $"{i + 1} / {_steps.Length}";
        PrevBtn.Visibility = i == 0 ? Visibility.Hidden : Visibility.Visible;
        NextBtn.Content = i == _steps.Length - 1 ? "Got it!  🚀" : "Next  →";
        UpdateDots(i);
    }

    private void UpdateDots(int active)
    {
        DotsBar.ItemsSource = null;
        var dots = new List<SolidColorBrush>();
        for (int i = 0; i < _steps.Length; i++)
            dots.Add(i == active
                ? new SolidColorBrush(System.Windows.Media.Color.FromRgb(0, 103, 192))
                : new SolidColorBrush(System.Windows.Media.Color.FromRgb(201, 201, 201)));
        DotsBar.ItemsSource = dots;
    }

    private void Next_Click(object sender, RoutedEventArgs e)
    {
        if (_current == _steps.Length - 1)
            Close();
        else
            ShowStep(_current + 1);
    }

    private void Prev_Click(object sender, RoutedEventArgs e)
    {
        if (_current > 0)
            ShowStep(_current - 1);
    }

    private void Skip_Click(object sender, RoutedEventArgs e) => Close();

    private record Step(string Icon, string Title, string Desc);
}
