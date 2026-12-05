using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using WowSticky.Models;
using WowSticky.Services;

namespace WowSticky.Windows;

public partial class TrashWindow : Window
{
    private readonly NoteService _notes;

    public event Action? Changed;
    public event Action<string>? Restored;

    public TrashWindow(NoteService notes)
    {
        InitializeComponent();
        _notes = notes;
        LoadTrash();
    }

    private void LoadTrash()
    {
        var items = _notes.GetTrashedWithFolders();
        ItemsList.ItemsSource = items;
        CountText.Text = items.Count == 1 ? "1 note" : $"{items.Count} notes";
        EmptyState.Visibility = items.Count == 0 ? Visibility.Visible : Visibility.Collapsed;
        UpdateButtons();
    }

    private NoteSearchResult? Selected => ItemsList.SelectedItem as NoteSearchResult;

    private void UpdateButtons()
    {
        var hasSelection = Selected != null;
        RestoreBtn.IsEnabled = hasSelection;
        DeleteBtn.IsEnabled = hasSelection;
        EmptyBtn.IsEnabled = ItemsList.Items.Count > 0;
    }

    private void ItemsList_SelectionChanged(object sender, SelectionChangedEventArgs e) => UpdateButtons();

    private void ItemsList_MouseDoubleClick(object sender, MouseButtonEventArgs e) => RestoreSelected();

    private void Restore_Click(object sender, RoutedEventArgs e) => RestoreSelected();

    private void RestoreSelected()
    {
        var selected = Selected;
        if (selected == null) return;

        try { _notes.Restore(selected.Note.Id); }
        catch (Exception ex) { Log.Error("restore", ex); }

        LoadTrash();
        Restored?.Invoke(selected.Note.Id);
        Changed?.Invoke();
    }

    private void Delete_Click(object sender, RoutedEventArgs e)
    {
        var selected = Selected;
        if (selected == null) return;

        if (System.Windows.MessageBox.Show(this,
                $"Delete \"{selected.Note.DisplayTitle}\" forever? This cannot be undone.",
                "Delete note", MessageBoxButton.YesNo, MessageBoxImage.Warning) != MessageBoxResult.Yes)
            return;

        try { _notes.DeletePermanently(selected.Note.Id); }
        catch (Exception ex) { Log.Error("delete-forever", ex); }

        LoadTrash();
        Changed?.Invoke();
    }

    private void Empty_Click(object sender, RoutedEventArgs e)
    {
        if (ItemsList.Items.Count == 0) return;

        if (System.Windows.MessageBox.Show(this,
                "Permanently delete every note in the trash? This cannot be undone.",
                "Empty trash", MessageBoxButton.YesNo, MessageBoxImage.Warning) != MessageBoxResult.Yes)
            return;

        try { _notes.EmptyTrash(); }
        catch (Exception ex) { Log.Error("empty-trash", ex); }

        LoadTrash();
        Changed?.Invoke();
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
