using System.Media;
using System.Windows;
using System.Windows.Input;
using System.Windows.Threading;
using WowSticky.Models;
using WMedia = System.Windows.Media;

namespace WowSticky.Windows;

public partial class ReminderWindow : Window
{
    private readonly Note _note;
    private readonly string _folderName;
    private readonly DispatcherTimer _ringTimer;
    private int _ringCount;
    private bool _finished;

    public event Action<string>? Dismissed;
    public event Action<string, int>? Snoozed;
    public event Action<string>? OpenRequested;

    public string NoteId => _note.Id;

    public ReminderWindow(Note note, string folderName)
    {
        InitializeComponent();
        _note = note;
        _folderName = folderName;

        _ringTimer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(2.5) };
        _ringTimer.Tick += (_, _) => PlayRing();
    }

    private void Window_Loaded(object sender, RoutedEventArgs e)
    {
        TitleText.Text = _note.DisplayTitle;

        var intervalLabel = _note.ReminderInterval switch
        {
            "daily" => "Daily",
            "monthly" => "Same day monthly",
            "firstday" => "First day of month",
            "lastday" => "Last day of month",
            _ => "Once"
        };
        MetaText.Text = $"From: {_folderName}  ·  {intervalLabel}";

        ContentText.Text = string.IsNullOrEmpty(_note.Content) ? "(empty)" : _note.Content;

        ApplyNoteColor();

        PlayRing();
        _ringTimer.Start();
    }

    private void ApplyNoteColor()
    {
        try
        {
            if (WMedia.ColorConverter.ConvertFromString(_note.Color) is WMedia.Color bg)
            {
                HeaderBorder.Background = new WMedia.SolidColorBrush(bg);

                var fg = GetContrastBrush(bg);
                TitleText.Foreground = fg;
                MetaText.Foreground = fg;
            }
        }
        catch { }
    }

    private static WMedia.Brush GetContrastBrush(WMedia.Color bg)
    {
        var brightness = (0.299 * bg.R + 0.587 * bg.G + 0.114 * bg.B) / 255.0;
        return brightness > 0.6
            ? new WMedia.SolidColorBrush(WMedia.Colors.Black)
            : new WMedia.SolidColorBrush(WMedia.Colors.White);
    }

    private void PlayRing()
    {
        try
        {
            if (_ringCount % 2 == 0)
                SystemSounds.Asterisk.Play();
            else
                SystemSounds.Hand.Play();
            _ringCount++;
        }
        catch { }
    }

    private void Finish(Action? before)
    {
        if (_finished) return;
        _finished = true;
        _ringTimer.Stop();
        before?.Invoke();
        Dismissed?.Invoke(_note.Id);
        Close();
    }

    private void Dismiss_Click(object sender, RoutedEventArgs e) => Finish(null);

    private void Close_Click(object sender, RoutedEventArgs e) => Finish(null);

    private void Snooze_Click(object sender, RoutedEventArgs e)
    {
        if (sender is not FrameworkElement { Tag: string tag } ||
            !int.TryParse(tag, out var minutes))
            return;

        Finish(() => Snoozed?.Invoke(_note.Id, minutes));
    }

    private void OpenNote_Click(object sender, RoutedEventArgs e)
    {
        Finish(() => OpenRequested?.Invoke(_note.Id));
    }

    private void Window_PreviewKeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key == Key.Escape)
        {
            Finish(null);
            e.Handled = true;
        }
    }

    private void Window_Closing(object? sender, System.ComponentModel.CancelEventArgs e)
    {
        _ringTimer.Stop();

        // Alt+F4 or the taskbar close must still tell the app to release the note.
        if (!_finished)
        {
            _finished = true;
            Dismissed?.Invoke(_note.Id);
        }
    }
}
