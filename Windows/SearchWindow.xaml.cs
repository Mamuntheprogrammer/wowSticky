using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Threading;
using WowSticky.Models;
using WowSticky.Services;

namespace WowSticky.Windows;

public partial class SearchWindow : Window
{
    private readonly NoteService _notes;
    private readonly DispatcherTimer _debounce;
    private int _searchVersion;

    public event Action<Note>? OpenRequested;
    public event Action<string>? Deleted;

    public SearchWindow(NoteService notes)
    {
        InitializeComponent();
        _notes = notes;

        _debounce = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(180) };
        _debounce.Tick += Debounce_Tick;

        Loaded += (_, _) =>
        {
            QueryBox.Focus();
            _ = RunSearchAsync();
        };
    }

    private void QueryBox_TextChanged(object sender, TextChangedEventArgs e)
    {
        QueryPlaceholder.Visibility = string.IsNullOrEmpty(QueryBox.Text)
            ? Visibility.Visible
            : Visibility.Collapsed;

        _debounce.Stop();
        _debounce.Start();
    }

    private async void Debounce_Tick(object? sender, EventArgs e)
    {
        _debounce.Stop();
        await RunSearchAsync();
    }

    private async Task RunSearchAsync()
    {
        var version = ++_searchVersion;
        var query = QueryBox.Text;

        try
        {
            var results = await Task.Run(() => _notes.Search(query));

            if (version != _searchVersion) return; // a newer keystroke won

            ResultsList.ItemsSource = results;
            var hasResults = results.Count > 0;
            EmptyState.Visibility = hasResults ? Visibility.Collapsed : Visibility.Visible;
            StatusText.Text = results.Count == 1
                ? "1 note"
                : $"{results.Count} notes";
            UpdateButtons();
        }
        catch (Exception ex)
        {
            Log.Error("search", ex);
            if (version == _searchVersion)
            {
                StatusText.Text = "Search failed — see error.log";
                EmptyState.Visibility = Visibility.Visible;
            }
        }
    }

    private NoteSearchResult? Selected => ResultsList.SelectedItem as NoteSearchResult;

    private void UpdateButtons()
    {
        var hasSelection = Selected != null;
        OpenBtn.IsEnabled = hasSelection;
        DeleteBtn.IsEnabled = hasSelection;
    }

    private void ResultsList_SelectionChanged(object sender, SelectionChangedEventArgs e) => UpdateButtons();

    private void OpenSelected()
    {
        if (Selected is { } result)
            OpenRequested?.Invoke(result.Note);
    }

    private void Open_Click(object sender, RoutedEventArgs e)
    {
        if (Selected == null) return;
        OpenSelected();
        Close();
    }

    private async void Delete_Click(object sender, RoutedEventArgs e) =>
        await DeleteSelectedAsync();

    private async Task DeleteSelectedAsync()
    {
        var selected = Selected;
        if (selected == null) return;

        if (System.Windows.MessageBox.Show(this,
                $"Do you want to delete \"{selected.Note.DisplayTitle}\"?\n\n" +
                "It moves to Trash, where you can restore it.",
                "Delete note", MessageBoxButton.YesNo, MessageBoxImage.Warning,
                MessageBoxResult.No) != MessageBoxResult.Yes)
            return;

        try
        {
            _notes.Trash(selected.Note.Id);
        }
        catch (Exception ex)
        {
            Log.Error("search-delete", ex);
            return;
        }

        Deleted?.Invoke(selected.Note.Id);
        await RunSearchAsync();
    }

    private void ResultsList_MouseDoubleClick(object sender, MouseButtonEventArgs e)
    {
        if (Selected == null) return;
        OpenSelected();
        Close();
    }

    private void QueryBox_PreviewKeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key == Key.Enter)
        {
            if (Selected == null && ResultsList.Items.Count > 0)
                ResultsList.SelectedIndex = 0;
            if (Selected != null)
            {
                OpenSelected();
                Close();
            }
            e.Handled = true;
        }
        else if (e.Key == Key.Down && ResultsList.Items.Count > 0)
        {
            ResultsList.SelectedIndex = Math.Min(ResultsList.SelectedIndex + 1, ResultsList.Items.Count - 1);
            ResultsList.ScrollIntoView(ResultsList.SelectedItem);
            e.Handled = true;
        }
        else if (e.Key == Key.Up && ResultsList.Items.Count > 0)
        {
            ResultsList.SelectedIndex = Math.Max(ResultsList.SelectedIndex - 1, 0);
            ResultsList.ScrollIntoView(ResultsList.SelectedItem);
            e.Handled = true;
        }
    }

    private void Header_MouseDown(object sender, MouseButtonEventArgs e)
    {
        if (e.ChangedButton == MouseButton.Left) DragMove();
    }

    private void Close_Click(object sender, RoutedEventArgs e) => Close();

    private async void Window_PreviewKeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key == Key.Escape)
        {
            Close();
            e.Handled = true;
        }
        else if (e.Key == Key.Delete && !QueryBox.IsKeyboardFocusWithin && Selected != null)
        {
            e.Handled = true;
            await DeleteSelectedAsync();
        }
    }
}
