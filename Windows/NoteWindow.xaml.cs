using System.ComponentModel;
using System.Diagnostics;
using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using Microsoft.Win32;
using WowSticky.Models;
using WowSticky.Services;
using WinBrush = System.Windows.Media.Brush;
using WinColor = System.Windows.Media.Color;

namespace WowSticky.Windows;

public partial class NoteWindow : Window
{
    private const int MIN_WIDTH = 320;
    private const int MIN_HEIGHT = 300;
    private const int STORED_HEIGHT_OFFSET = 40; // legacy: height saved without chrome

    private static readonly Dictionary<string, (string name, string border, string fg)> NotePalette =
        new(StringComparer.OrdinalIgnoreCase)
        {
            ["#F5F0E8"] = ("offwhite", "#E0D8C8", "#1A1A1A"),
            ["#FFE066"] = ("yellow", "#E6C94D", "#1A1A1A"),
            ["#8CE99A"] = ("green", "#6DCF7A", "#1A1A1A"),
            ["#74C0FC"] = ("blue", "#5AA8E3", "#1A1A1A"),
            ["#FAA2C1"] = ("pink", "#E088A7", "#1A1A1A"),
            ["#B197FC"] = ("purple", "#977EE3", "#FFFFFF"),
            ["#FFA94D"] = ("orange", "#E69133", "#1A1A1A"),
            ["#66D9E8"] = ("teal", "#4DC0CF", "#1A1A1A"),
            ["#FF8787"] = ("red", "#E66E6E", "#FFFFFF"),
        };

    private static readonly string[] PaletteOrder =
        ["#F5F0E8", "#FFE066", "#8CE99A", "#74C0FC", "#FAA2C1", "#B197FC", "#FFA94D", "#66D9E8", "#FF8787"];

    private static readonly (string hex, string name)[] TextPalette =
    [
        ("#000000", "Black"), ("#4A4A4A", "Dark gray"),
        ("#FFFFFF", "White"), ("#C92A2A", "Red"),
        ("#1864AB", "Blue"), ("#2B8A3E", "Green"),
        ("#7C3AED", "Purple"), ("#8A5A00", "Brown")
    ];

    private readonly NoteService _noteService;
    private readonly Note _note;
    private readonly DispatcherTimer _saveTimer;
    private readonly DispatcherTimer _geometryTimer;
    private readonly object _writeGate = new();
    private readonly Dictionary<string, (System.Windows.Controls.Button Swatch, TextBlock Check)> _colorSwatches = new();
    private readonly Dictionary<string, (System.Windows.Controls.Button Swatch, TextBlock Check)> _textSwatches = new();
    private readonly DispatcherTimer _opacitySaveTimer;
    private bool _syncingOpacityUi;
    private bool _opacityUiReady;
    private double _pendingOpacity;

    private bool _saving;
    private bool _isAlwaysOnTop;
    private bool _titleDirty;
    private bool _contentDirty;
    private bool _loaded;
    private bool _closing;
    private bool _trashRequested;

    public NoteWindow(NoteService noteService, Note note)
    {
        InitializeComponent();
        _noteService = noteService;
        _note = note;

        Width = Math.Max(MIN_WIDTH, note.Width);
        Height = Math.Max(MIN_HEIGHT, note.Height + STORED_HEIGHT_OFFSET);
        Left = note.XPosition;
        Top = note.YPosition;
        _isAlwaysOnTop = note.AlwaysOnTop;
        Topmost = _isAlwaysOnTop;

        _saveTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(450) };
        _saveTimer.Tick += SaveTimer_Tick;

        _geometryTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(650) };
        _geometryTimer.Tick += GeometryTimer_Tick;

        // Persist slider changes once the user stops dragging.
        _opacitySaveTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(350) };
        _opacitySaveTimer.Tick += (_, _) =>
        {
            _opacitySaveTimer.Stop();
            var value = _pendingOpacity;
            RunDb(() => _noteService.SetOpacity(_note.Id, value));
        };

        LocationChanged += (_, _) => ScheduleGeometrySave();
        SizeChanged += (_, _) => ScheduleGeometrySave();

        NoteBorder.ContextMenu!.Opened += (_, _) =>
        {
            MenuAlwaysOnTop.IsChecked = _isAlwaysOnTop;
            SyncOpacityChecks();
        };

        ReminderDatePicker.DisplayDateStart = DateTime.Today;
        BuildColorFlyout();
        BuildTextColorFlyout();
        ColorPopup.Opened += (_, _) =>
        {
            RefreshColorFlyout();

            // A Slider inside a Popup is only templated on first open. Let that
            // layout settle, then sync the value once before accepting input.
            if (_opacityUiReady) return;
            Dispatcher.BeginInvoke(DispatcherPriority.Loaded, new Action(() =>
            {
                _syncingOpacityUi = true;
                OpacitySlider.Value = _note.Opacity * 100;
                _syncingOpacityUi = false;
                OpacityValueText.Text = $"{Math.Round(_note.Opacity * 100)}%";
                _opacityUiReady = true;
            }));
        };

        OpacitySlider.ValueChanged += OpacitySlider_ValueChanged;
        _syncingOpacityUi = true;
        OpacitySlider.Value = _note.Opacity * 100;
        _syncingOpacityUi = false;
        OpacityValueText.Text = $"{Math.Round(_note.Opacity * 100)}%";
    }

    public event Action<string>? Dismissed;
    public event Action<Note>? DuplicateRequested;
    public event Action? SettingsRequested;

    public string NoteId => _note.Id;
    public string FolderId => _note.FolderId;
    public bool IsTrashed { get; private set; }

    // ─── Resize via Thumb controls ──────────────────────────

    private bool CanResize() => !_note.Pinned && !_note.Locked;

    private void ResizeTop_DragDelta(object sender, DragDeltaEventArgs e)
    {
        if (!CanResize()) return;
        var newTop = Top + e.VerticalChange;
        var newHeight = Height - e.VerticalChange;
        if (newHeight >= MIN_HEIGHT) { Top = newTop; Height = newHeight; }
        else { Top = Top + Height - MIN_HEIGHT; Height = MIN_HEIGHT; }
    }

    private void ResizeBottom_DragDelta(object sender, DragDeltaEventArgs e)
    {
        if (!CanResize()) return;
        var newHeight = Height + e.VerticalChange;
        Height = newHeight >= MIN_HEIGHT ? newHeight : MIN_HEIGHT;
    }

    private void ResizeLeft_DragDelta(object sender, DragDeltaEventArgs e)
    {
        if (!CanResize()) return;
        var newLeft = Left + e.HorizontalChange;
        var newWidth = Width - e.HorizontalChange;
        if (newWidth >= MIN_WIDTH) { Left = newLeft; Width = newWidth; }
        else { Left = Left + Width - MIN_WIDTH; Width = MIN_WIDTH; }
    }

    private void ResizeRight_DragDelta(object sender, DragDeltaEventArgs e)
    {
        if (!CanResize()) return;
        var newWidth = Width + e.HorizontalChange;
        Width = newWidth >= MIN_WIDTH ? newWidth : MIN_WIDTH;
    }

    private void ResizeTopLeft_DragDelta(object sender, DragDeltaEventArgs e)
    {
        if (!CanResize()) return;
        var newTop = Top + e.VerticalChange;
        var newHeight = Height - e.VerticalChange;
        if (newHeight >= MIN_HEIGHT) { Top = newTop; Height = newHeight; }
        else { Top = Top + Height - MIN_HEIGHT; Height = MIN_HEIGHT; }

        var newLeft = Left + e.HorizontalChange;
        var newWidth = Width - e.HorizontalChange;
        if (newWidth >= MIN_WIDTH) { Left = newLeft; Width = newWidth; }
        else { Left = Left + Width - MIN_WIDTH; Width = MIN_WIDTH; }
    }

    private void ResizeTopRight_DragDelta(object sender, DragDeltaEventArgs e)
    {
        if (!CanResize()) return;
        var newTop = Top + e.VerticalChange;
        var newHeight = Height - e.VerticalChange;
        if (newHeight >= MIN_HEIGHT) { Top = newTop; Height = newHeight; }
        else { Top = Top + Height - MIN_HEIGHT; Height = MIN_HEIGHT; }

        var newWidth = Width + e.HorizontalChange;
        Width = newWidth >= MIN_WIDTH ? newWidth : MIN_WIDTH;
    }

    private void ResizeBottomLeft_DragDelta(object sender, DragDeltaEventArgs e)
    {
        if (!CanResize()) return;
        var newHeight = Height + e.VerticalChange;
        Height = newHeight >= MIN_HEIGHT ? newHeight : MIN_HEIGHT;

        var newLeft = Left + e.HorizontalChange;
        var newWidth = Width - e.HorizontalChange;
        if (newWidth >= MIN_WIDTH) { Left = newLeft; Width = newWidth; }
        else { Left = Left + Width - MIN_WIDTH; Width = MIN_WIDTH; }
    }

    private void ResizeBottomRight_DragDelta(object sender, DragDeltaEventArgs e)
    {
        if (!CanResize()) return;
        var newHeight = Height + e.VerticalChange;
        Height = newHeight >= MIN_HEIGHT ? newHeight : MIN_HEIGHT;

        var newWidth = Width + e.HorizontalChange;
        Width = newWidth >= MIN_WIDTH ? newWidth : MIN_WIDTH;
    }

    // ─── Load ────────────────────────────────────────────────

    private void Window_Loaded(object sender, RoutedEventArgs e)
    {
        EnsureOnScreen();
        ApplyAll();
        _loaded = true;
        _titleDirty = false;
        _contentDirty = false;
    }

    private void EnsureOnScreen()
    {
        var vx = SystemParameters.VirtualScreenLeft;
        var vy = SystemParameters.VirtualScreenTop;
        var vw = SystemParameters.VirtualScreenWidth;
        var vh = SystemParameters.VirtualScreenHeight;

        if (vw <= 0 || vh <= 0) return;

        if (Width > vw) Width = Math.Max(MIN_WIDTH, vw - 24);
        if (Height > vh) Height = Math.Max(MIN_HEIGHT, vh - 24);

        var minVisibleX = vx + 40;
        var minVisibleY = vy + 30;
        var maxLeft = vx + vw - Math.Min(Width, 160);
        var maxTop = vy + vh - Math.Min(Height, 100);

        if (Left < minVisibleX || Left > maxLeft || double.IsNaN(Left))
            Left = vx + 80;
        if (Top < minVisibleY || Top > maxTop || double.IsNaN(Top))
            Top = vy + 80;
    }

    private void ApplyAll()
    {
        ApplyTheme();

        TitleBox.Text = _note.Title;
        ContentBox.Text = _note.Content;
        ContentBox.FontSize = _note.FontSize;
        FontSizeLabel.Text = _note.FontSize.ToString();
        DateLabel.Text = FormatDate(_note.UpdatedAt);
        TitleLabel.Text = _note.DisplayTitle;
        UpdateTitlePlaceholder();
        ApplyButtonStates();
        UpdateReminderButtonState();
    }

    private static readonly bool DarkChrome = DetectDarkChrome();

    private static bool DetectDarkChrome()
    {
        try
        {
            using var key = Registry.CurrentUser.OpenSubKey(
                @"Software\Microsoft\Windows\CurrentVersion\Themes\Personalize");
            return key?.GetValue("AppsUseLightTheme") is int light && light == 0;
        }
        catch
        {
            return false;
        }
    }

    private void ApplyTheme()
    {
        var chrome = ParseColor(DarkChrome ? "#2B2B2B" : "#F7F7F7");
        var chromeFg = ParseColor(DarkChrome ? "#F2F2F2" : "#1F1F1F");

        HeaderBar.Background = chrome;
        FooterBar.Background = chrome;
        NoteBorder.BorderBrush = ParseColor(DarkChrome ? "#454545" : "#D8D8D8");
        BodyArea.Background = BodyBrush(_note.Color, _note.Opacity);

        TitleBox.Foreground = chromeFg;
        TitleBox.CaretBrush = chromeFg;
        TitlePlaceholder.Foreground = chromeFg;
        DateLabel.Foreground = chromeFg;
        TitleLabel.Foreground = chromeFg;
        FontSizeLabel.Foreground = chromeFg;

        var textColor = ParseColor(_note.TextColor);
        ContentBox.Foreground = textColor;
        ContentBox.CaretBrush = textColor;

        foreach (var button in new[]
                 {
                     PinBtn, LockBtn, ReminderBtn, ColorBtn, FontDownBtn, FontUpBtn,
                     TrashBtn, MinBtn, CloseBtn
                 })
        {
            button.Foreground = chromeFg;
        }
    }

    private void UpdateTitlePlaceholder()
    {
        TitlePlaceholder.Visibility = string.IsNullOrEmpty(TitleBox.Text)
            ? Visibility.Visible
            : Visibility.Collapsed;
    }

    private void ApplyButtonStates()
    {
        PinBtn.Opacity = _note.Pinned ? 1.0 : 0.45;
        PinBtn.ToolTip = _note.Pinned ? "Pinned — position locked" : "Pin to lock position";

        LockBtn.Opacity = _note.Locked ? 1.0 : 0.45;
        LockBtn.ToolTip = _note.Locked ? "Locked — click to edit" : "Lock note";

        ContentBox.IsReadOnly = _note.Locked;
        TitleBox.IsReadOnly = _note.Locked;
    }

    private static WinBrush ParseColor(string hex) =>
        new SolidColorBrush(ParseColorValue(hex));

    private static WinColor ParseColorValue(string hex)
    {
        try
        {
            hex = hex.Trim().TrimStart('#');
            if (hex.Length == 6) hex = "FF" + hex;
            if (hex.Length != 8) return System.Windows.Media.Colors.Gold;
            var b = Convert.FromHexString(hex);
            return WinColor.FromArgb(b[0], b[1], b[2], b[3]);
        }
        catch
        {
            return System.Windows.Media.Colors.Gold;
        }
    }

    private static WinBrush BodyBrush(string hex, double opacity)
    {
        var color = ParseColorValue(hex);
        var alpha = (byte)Math.Round(Math.Clamp(opacity, 0.4, 1.0) * 255);
        return new SolidColorBrush(WinColor.FromArgb(alpha, color.R, color.G, color.B));
    }

    private static string FormatDate(string iso)
    {
        if (DateTime.TryParse(iso, out var dt))
            return dt.ToLocalTime().ToString("M/d/yyyy h:mm tt");
        return iso;
    }

    // ─── Drag ─────────────────────────────────────────────────
    private bool CanDrag() => !_note.Pinned && !_note.Locked;

    private static bool IsInteractiveSource(object? source)
    {
        var current = source as DependencyObject;
        while (current != null)
        {
            if (current is ButtonBase or TextBoxBase or ComboBox or DatePicker) return true;
            current = current is Visual or System.Windows.Media.Media3D.Visual3D
                ? VisualTreeHelper.GetParent(current)
                : LogicalTreeHelper.GetParent(current);
        }
        return false;
    }

    private void TitleBar_MouseDown(object sender, MouseButtonEventArgs e)
    {
        if (e.ChangedButton != MouseButton.Left || !CanDrag()) return;
        if (IsInteractiveSource(e.OriginalSource)) return;
        TryDragMove();
    }

    private void Footer_MouseDown(object sender, MouseButtonEventArgs e)
    {
        if (e.ChangedButton != MouseButton.Left || !CanDrag()) return;
        TryDragMove();
    }

    /// <summary>
    /// DragMove throws when the button was already released (fast click,
    /// automation, or a synthetic event). That should never reach error.log.
    /// </summary>
    private void TryDragMove()
    {
        try { DragMove(); }
        catch (InvalidOperationException) { }
    }

    private void Window_PreviewKeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key != Key.Escape) return;
        if (ReminderPanel.Visibility == Visibility.Visible)
        {
            ReminderPanel.Visibility = Visibility.Collapsed;
            e.Handled = true;
        }
    }

    // ─── Auto-Save ────────────────────────────────────────────

    private void MarkDirty()
    {
        if (!_loaded) return;
        _saveTimer.Stop();
        _saveTimer.Start();
    }

    private void Title_Changed(object sender, TextChangedEventArgs e)
    {
        UpdateTitlePlaceholder();
        TitleLabel.Text = string.IsNullOrWhiteSpace(TitleBox.Text) ? "Untitled" : TitleBox.Text;
        if (!_loaded) return;
        _titleDirty = true;
        MarkDirty();
    }

    private void Content_Changed(object sender, TextChangedEventArgs e)
    {
        if (!_loaded) return;
        _contentDirty = true;
        MarkDirty();
    }

    private void SyncNoteFromUI()
    {
        _note.Title = TitleBox.Text;
        _note.Content = ContentBox.Text;
    }

    private async void SaveTimer_Tick(object? sender, EventArgs e)
    {
        _saveTimer.Stop();

        // A save is already in flight (slow disk): try again shortly instead of
        // dropping the edit on the floor.
        if (_saving)
        {
            _saveTimer.Start();
            return;
        }

        if (!_titleDirty && !_contentDirty) return;

        var titleDirty = _titleDirty;
        var contentDirty = _contentDirty;
        _titleDirty = false;
        _contentDirty = false;

        var title = titleDirty ? TitleBox.Text : null;
        var content = contentDirty ? ContentBox.Text : null;
        _saving = true;

        try
        {
            await Task.Run(() =>
            {
                lock (_writeGate) _noteService.Update(_note.Id, title, content);
            });
            SyncNoteFromUI();
            DateLabel.Text = FormatDate(DateTime.UtcNow.ToString("o"));
        }
        catch (Exception ex)
        {
            _titleDirty |= titleDirty;
            _contentDirty |= contentDirty;
            Log.Error("autosave " + _note.Id, ex);
        }
        finally
        {
            _saving = false;
            if (_titleDirty || _contentDirty) _saveTimer.Start();
        }
    }

    /// <summary>Call before hide/close so no keystroke is ever lost.</summary>
    public void Flush()
    {
        _saveTimer.Stop();
        _geometryTimer.Stop();

        if (!_trashRequested)
        {
            try
            {
                if (_titleDirty || _contentDirty || _saving)
                {
                    lock (_writeGate) _noteService.Update(_note.Id, TitleBox.Text, ContentBox.Text);
                }
            }
            catch (Exception ex)
            {
                Log.Error("flush " + _note.Id, ex);
            }

            _titleDirty = false;
            _contentDirty = false;
            SyncNoteFromUI();
            PersistGeometrySync();
        }
    }

    private void ScheduleGeometrySave()
    {
        if (!_loaded || _trashRequested) return;
        _geometryTimer.Stop();
        _geometryTimer.Start();
    }

    private void GeometryTimer_Tick(object? sender, EventArgs e)
    {
        _geometryTimer.Stop();
        if (!_loaded || _trashRequested) return;

        var x = Left;
        var y = Top;
        var w = Width;
        var h = Math.Max(MIN_HEIGHT - STORED_HEIGHT_OFFSET, Height - STORED_HEIGHT_OFFSET);
        _ = Task.Run(() =>
        {
            try
            {
                lock (_writeGate) _noteService.UpdateBounds(_note.Id, x, y, w, h);
            }
            catch (Exception ex) { Log.Error("geometry " + _note.Id, ex); }
        });
    }

    private void PersistGeometrySync()
    {
        try
        {
            lock (_writeGate)
            {
                _noteService.UpdateBounds(_note.Id, Left, Top, Width,
                    Math.Max(MIN_HEIGHT - STORED_HEIGHT_OFFSET, Height - STORED_HEIGHT_OFFSET));
            }
        }
        catch (Exception ex)
        {
            Log.Error("geometry-flush " + _note.Id, ex);
        }
    }

    // ─── Button Handlers ──────────────────────────────────────

    private void Pin_Click(object sender, RoutedEventArgs e)
    {
        _note.Pinned = !_note.Pinned;
        ApplyButtonStates();
        RunDb(() => _noteService.TogglePin(_note.Id));
    }

    private void Lock_Click(object sender, RoutedEventArgs e)
    {
        _note.Locked = !_note.Locked;
        ApplyButtonStates();
        RunDb(() => _noteService.ToggleLock(_note.Id));
    }

    /// <summary>Opens a palette so a color is one click away instead of cycling.</summary>
    private void Color_Click(object sender, RoutedEventArgs e)
    {
        if (ColorPopup.IsOpen)
        {
            ColorPopup.IsOpen = false;
            return;
        }

        RefreshColorFlyout();
        ColorPopup.IsOpen = true;
    }

    private void BuildColorFlyout()
    {
        foreach (var hex in PaletteOrder)
        {
            var name = NotePalette.TryGetValue(hex, out var palette) ? palette.name : hex;
            var displayName = char.ToUpperInvariant(name[0]) + name[1..];
            var check = new TextBlock
            {
                Text = "✓",
                FontSize = 13,
                FontWeight = FontWeights.Bold,
                Foreground = ParseColor(NotePalette.TryGetValue(hex, out var p) ? p.fg : "#000000"),
                HorizontalAlignment = System.Windows.HorizontalAlignment.Center,
                VerticalAlignment = System.Windows.VerticalAlignment.Center,
                Visibility = Visibility.Collapsed,
                IsHitTestVisible = false
            };

            var swatch = new System.Windows.Controls.Button
            {
                Style = (Style)FindResource("Swatch"),
                Background = ParseColor(hex),
                BorderBrush = ParseColor("#33000000"),
                BorderThickness = new Thickness(1),
                ToolTip = displayName,
                Content = check
            };
            System.Windows.Automation.AutomationProperties.SetName(swatch, displayName);
            swatch.Click += (_, _) =>
            {
                SetColor(hex);
                ColorPopup.IsOpen = false;
            };

            _colorSwatches[hex] = (swatch, check);
            ColorGrid.Children.Add(swatch);
        }
    }

    private void BuildTextColorFlyout()
    {
        foreach (var (hex, name) in TextPalette)
        {
            var check = new TextBlock
            {
                Text = "✓",
                FontSize = 13,
                FontWeight = FontWeights.Bold,
                Foreground = ParseColor(hex is "#FFFFFF" or "#F5F0E8" ? "#000000" : "#FFFFFF"),
                HorizontalAlignment = System.Windows.HorizontalAlignment.Center,
                VerticalAlignment = System.Windows.VerticalAlignment.Center,
                Visibility = Visibility.Collapsed,
                IsHitTestVisible = false
            };

            var swatch = new System.Windows.Controls.Button
            {
                Style = (Style)FindResource("Swatch"),
                Background = ParseColor(hex),
                BorderBrush = ParseColor("#33000000"),
                BorderThickness = new Thickness(1),
                ToolTip = name,
                Content = check
            };
            System.Windows.Automation.AutomationProperties.SetName(swatch, "Text color " + name);
            swatch.Click += (_, _) =>
            {
                SetTextColor(hex);
                ColorPopup.IsOpen = false;
            };

            _textSwatches[hex] = (swatch, check);
            TextColorGrid.Children.Add(swatch);
        }
    }

    private void OpacitySlider_ValueChanged(object sender,
        RoutedPropertyChangedEventArgs<double> e)
    {
        OpacityValueText.Text = $"{Math.Round(e.NewValue)}%";
        if (_syncingOpacityUi || !_opacityUiReady) return;
        SetOpacity(e.NewValue / 100.0);
    }

    private void RefreshColorFlyout()
    {
        foreach (var (hex, (swatch, check)) in _colorSwatches)
        {
            var selected = string.Equals(hex, _note.Color, StringComparison.OrdinalIgnoreCase);
            swatch.BorderThickness = new Thickness(selected ? 2 : 1);
            swatch.BorderBrush = ParseColor(selected ? "#0067C0" : "#33000000");
            check.Visibility = selected ? Visibility.Visible : Visibility.Collapsed;
        }

        foreach (var (hex, (swatch, check)) in _textSwatches)
        {
            var selected = string.Equals(hex, _note.TextColor, StringComparison.OrdinalIgnoreCase);
            swatch.BorderThickness = new Thickness(selected ? 3 : 1);
            swatch.BorderBrush = ParseColor(selected ? "#0067C0" : "#33000000");
            check.Visibility = selected ? Visibility.Visible : Visibility.Collapsed;
        }

        var percent = _note.Opacity * 100;
        OpacityValueText.Text = $"{Math.Round(percent)}%";
        if (Math.Abs(OpacitySlider.Value - percent) < 0.5) return;

        _syncingOpacityUi = true;
        OpacitySlider.Value = percent;
        _syncingOpacityUi = false;
    }

    private void MenuColor_Click(object sender, RoutedEventArgs e)
    {
        if (sender is MenuItem { Tag: string color }) SetColor(color);
    }

    private void MenuTextColor_Click(object sender, RoutedEventArgs e)
    {
        if (sender is MenuItem { Tag: string color }) SetTextColor(color);
    }

    private void MenuOpacity_Click(object sender, RoutedEventArgs e)
    {
        if (sender is not MenuItem { Tag: string tag } ||
            !double.TryParse(tag, System.Globalization.NumberStyles.Float,
                System.Globalization.CultureInfo.InvariantCulture, out var opacity))
            return;

        SetOpacity(opacity);
    }

    private void SetOpacity(double opacity)
    {
        _note.Opacity = Math.Clamp(opacity, 0.4, 1.0);
        ApplyTheme();
        SyncOpacityChecks();
        RefreshColorFlyout();

        _pendingOpacity = _note.Opacity;
        _opacitySaveTimer.Stop();
        _opacitySaveTimer.Start();
    }

    private void SyncOpacityChecks()
    {
        foreach (var item in MenuOpacity.Items.OfType<MenuItem>())
        {
            item.IsChecked = item.Tag is string tag &&
                double.TryParse(tag, System.Globalization.NumberStyles.Float,
                    System.Globalization.CultureInfo.InvariantCulture, out var value) &&
                Math.Abs(value - _note.Opacity) < 0.005;
        }
    }

    private void SetColor(string color)
    {
        _note.Color = color;
        ApplyTheme();
        RefreshColorFlyout();
        RunDb(() => _noteService.Update(_note.Id, color: color));
    }

    private void SetTextColor(string color)
    {
        _note.TextColor = color;
        ApplyTheme();
        RefreshColorFlyout();
        RunDb(() => _noteService.Update(_note.Id, textColor: color));
    }

    private void FontDown_Click(object sender, RoutedEventArgs e) => SetFontSize(_note.FontSize - 2);

    private void FontUp_Click(object sender, RoutedEventArgs e) => SetFontSize(_note.FontSize + 2);

    private void MenuFontDown_Click(object sender, RoutedEventArgs e) => SetFontSize(_note.FontSize - 2);

    private void MenuFontUp_Click(object sender, RoutedEventArgs e) => SetFontSize(_note.FontSize + 2);

    private void MenuFontReset_Click(object sender, RoutedEventArgs e) => SetFontSize(14);

    private void SetFontSize(int size)
    {
        _note.FontSize = Math.Clamp(size, 12, 24);
        ContentBox.FontSize = _note.FontSize;
        FontSizeLabel.Text = _note.FontSize.ToString();
        RunDb(() => _noteService.Update(_note.Id, fontSize: _note.FontSize));
    }

    private void AlwaysOnTop_Click(object sender, RoutedEventArgs e) => ToggleAlwaysOnTop();

    private void MenuAlwaysOnTop_Click(object sender, RoutedEventArgs e) => ToggleAlwaysOnTop();

    private void ToggleAlwaysOnTop()
    {
        _isAlwaysOnTop = !_isAlwaysOnTop;
        Topmost = _isAlwaysOnTop;
        _note.AlwaysOnTop = _isAlwaysOnTop;
        ApplyButtonStates();
        MenuAlwaysOnTop.IsChecked = _isAlwaysOnTop;
        RunDb(() => _noteService.SetAlwaysOnTop(_note.Id, _isAlwaysOnTop));
    }

    private void Minimize_Click(object sender, RoutedEventArgs e) => HideNote();

    private void Close_Click(object sender, RoutedEventArgs e) => HideNote();

    private void HideNote()
    {
        Flush();
        Dismissed?.Invoke(_note.Id);
        Hide();
    }

    private void Duplicate_Click(object sender, RoutedEventArgs e)
    {
        Flush();
        try
        {
            var copy = _noteService.Duplicate(_note.Id);
            DuplicateRequested?.Invoke(copy);
        }
        catch (Exception ex)
        {
            Log.Error("duplicate " + _note.Id, ex);
        }
    }

    private void CopyText_Click(object sender, RoutedEventArgs e)
    {
        try
        {
            if (!string.IsNullOrEmpty(ContentBox.Text))
                System.Windows.Clipboard.SetText(ContentBox.Text);
        }
        catch (Exception ex)
        {
            Log.Error("copy " + _note.Id, ex);
        }
    }

    // ─── Export ───────────────────────────────────────────────

    private void Export_Click(object sender, RoutedEventArgs e) => ExportImage();

    private void MenuExport_Click(object sender, RoutedEventArgs e) => ExportImage();

    private void Settings_Click(object sender, RoutedEventArgs e) => SettingsRequested?.Invoke();

    /// <summary>
    /// Saves just the colored body (no title/footer chrome) as a PNG. The image
    /// grows to fit the whole note, and carries a very small 50%-opacity stamp.
    /// </summary>
    private void ExportImage()
    {
        Flush();

        var dialog = new Microsoft.Win32.SaveFileDialog
        {
            Title = "Save note as image",
            Filter = "PNG image|*.png",
            DefaultExt = ".png",
            AddExtension = true,
            FileName = SuggestImageName()
        };

        if (dialog.ShowDialog(this) != true) return;

        try
        {
            var bitmap = RenderBodyImage();
            var encoder = new PngBitmapEncoder();
            encoder.Frames.Add(BitmapFrame.Create(bitmap));

            using var stream = File.Create(dialog.FileName);
            encoder.Save(stream);
        }
        catch (Exception ex)
        {
            Log.Error("export " + _note.Id, ex);
            System.Windows.MessageBox.Show(this,
                "Could not save the image.\n\n" + ex.Message,
                "WowSticky", MessageBoxButton.OK, MessageBoxImage.Warning);
        }
    }

    private string SuggestImageName()
    {
        var name = string.IsNullOrWhiteSpace(_note.Title) ? "WowSticky note" : _note.Title.Trim();
        foreach (var invalid in Path.GetInvalidFileNameChars())
            name = name.Replace(invalid, '-');
        name = name.Trim();
        if (name.Length == 0) name = "WowSticky note";
        if (name.Length > 60) name = name[..60];
        return $"{name} {DateTime.Now:yyyy-MM-dd HHmm}.png";
    }

    private BitmapSource RenderBodyImage()
    {
        const double dpi = 96;

        var pixelsPerDip = VisualTreeHelper.GetDpi(this).PixelsPerDip;
        var width = Math.Max(160, BodyArea.ActualWidth > 0 ? BodyArea.ActualWidth : Width);
        var typeface = new Typeface(new System.Windows.Media.FontFamily("Segoe UI"),
            FontStyles.Normal, FontWeights.Normal, FontStretches.Normal);
        var textColor = ParseColorValue(_note.TextColor);

        var text = new FormattedText(
            ContentBox.Text ?? string.Empty,
            CultureInfo.CurrentUICulture,
            System.Windows.FlowDirection.LeftToRight,
            typeface,
            _note.FontSize,
            new SolidColorBrush(textColor),
            pixelsPerDip)
        {
            MaxTextWidth = Math.Max(40, width - 32)
        };

        // Small, half-transparent stamp so shared images still credit the app
        // without getting in the way of the note itself.
        var stamp = new FormattedText(
            "Generated with WowSticky",
            CultureInfo.CurrentUICulture,
            System.Windows.FlowDirection.LeftToRight,
            typeface,
            8,
            new SolidColorBrush(WinColor.FromArgb(128, textColor.R, textColor.G, textColor.B)),
            pixelsPerDip);

        var bodyHeight = BodyArea.ActualHeight > 0 ? BodyArea.ActualHeight : Height - 80;
        var height = Math.Max(120, Math.Max(bodyHeight, text.Height + 24 + stamp.Height + 10));

        var visual = new DrawingVisual();
        using (var dc = visual.RenderOpen())
        {
            dc.DrawRectangle(ParseColor(_note.Color), null, new Rect(0, 0, width, height));
            dc.DrawText(text, new System.Windows.Point(16, 12));
            dc.DrawText(stamp, new System.Windows.Point(width - stamp.Width - 12, height - stamp.Height - 8));
        }

        var bitmap = new RenderTargetBitmap(
            Math.Max(1, (int)Math.Ceiling(width)),
            Math.Max(1, (int)Math.Ceiling(height)),
            dpi, dpi, PixelFormats.Pbgra32);
        bitmap.Render(visual);
        bitmap.Freeze();
        return bitmap;
    }

    // ─── Reminder ─────────────────────────────────────────────

    public void SyncReminderState(Note note)
    {
        _note.ReminderEnabled = note.ReminderEnabled;
        _note.ReminderNextAt = note.ReminderNextAt;
        _note.ReminderInterval = note.ReminderInterval;
        UpdateReminderButtonState();
    }

    private void Reminder_Click(object sender, RoutedEventArgs e)
    {
        ReminderPanel.Visibility = ReminderPanel.Visibility == Visibility.Visible
            ? Visibility.Collapsed
            : Visibility.Visible;

        if (ReminderPanel.Visibility == Visibility.Collapsed) return;

        if (_note.ReminderEnabled && !string.IsNullOrEmpty(_note.ReminderNextAt)
            && DateTime.TryParse(_note.ReminderNextAt, out var nextAt))
        {
            ReminderDatePicker.SelectedDate = nextAt.Date;
            ReminderHourBox.Text = nextAt.ToString("%h");
            ReminderMinuteBox.Text = nextAt.ToString("mm");
            ReminderAmPmCombo.SelectedIndex = nextAt.ToString("tt") == "PM" ? 1 : 0;
            SelectInterval(_note.ReminderInterval);
            RemoveReminderBtn.IsEnabled = true;
        }
        else
        {
            ReminderDatePicker.SelectedDate = DateTime.Today;
            var def = DateTime.Now.AddHours(1);
            ReminderHourBox.Text = def.ToString("%h");
            ReminderMinuteBox.Text = def.ToString("mm");
            ReminderAmPmCombo.SelectedIndex = def.ToString("tt") == "PM" ? 1 : 0;
            ReminderIntervalCombo.SelectedIndex = 0;
            RemoveReminderBtn.IsEnabled = false;
        }

        ReminderDatePicker.Focus();
    }

    private TimeOnly? ParseReminderTime()
    {
        if (!int.TryParse(ReminderHourBox.Text, out var hour) || hour < 1 || hour > 12)
        {
            System.Windows.MessageBox.Show(this, "Enter a valid hour (1-12).", "Reminder");
            return null;
        }
        if (!int.TryParse(ReminderMinuteBox.Text, out var min) || min < 0 || min > 59)
        {
            System.Windows.MessageBox.Show(this, "Enter a valid minute (0-59).", "Reminder");
            return null;
        }
        if (ReminderAmPmCombo.SelectedItem is ComboBoxItem ampm)
        {
            if (ampm.Content.ToString() == "PM" && hour != 12) hour += 12;
            else if (ampm.Content.ToString() == "AM" && hour == 12) hour = 0;
        }
        return new TimeOnly(hour, min);
    }

    private void SetReminder_Click(object sender, RoutedEventArgs e)
    {
        var date = ReminderDatePicker.SelectedDate;
        if (date == null) return;

        var time = ParseReminderTime();
        if (time == null) return;

        var interval = GetSelectedIntervalTag();
        var dateTime = date.Value.Date + time.Value.ToTimeSpan();

        if (interval == "firstday")
            dateTime = new DateTime(dateTime.Year, dateTime.Month, 1).Date + dateTime.TimeOfDay;
        else if (interval == "lastday")
            dateTime = new DateTime(dateTime.Year, dateTime.Month, 1).AddMonths(1).AddDays(-1).Date + dateTime.TimeOfDay;

        if (dateTime <= DateTime.Now)
        {
            var next = ReminderService.ComputeNextReminder(interval, dateTime);
            if (next.HasValue)
            {
                dateTime = next.Value;
            }
            else
            {
                System.Windows.MessageBox.Show(this,
                    "Choose a future date and time for a one-time reminder.",
                    "Reminder");
                return;
            }
        }

        _note.ReminderEnabled = true;
        _note.ReminderNextAt = dateTime.ToString("o");
        _note.ReminderInterval = interval;

        try { _noteService.UpdateReminder(_note.Id, true, dateTime.ToString("o"), interval); }
        catch (Exception ex) { Log.Error("set-reminder " + _note.Id, ex); }

        UpdateReminderButtonState();
        ReminderPanel.Visibility = Visibility.Collapsed;
    }

    private void RemoveReminder_Click(object sender, RoutedEventArgs e)
    {
        _note.ReminderEnabled = false;
        _note.ReminderNextAt = null;
        _note.ReminderInterval = "once";

        try { _noteService.RemoveReminder(_note.Id); }
        catch (Exception ex) { Log.Error("remove-reminder " + _note.Id, ex); }

        UpdateReminderButtonState();
        ReminderPanel.Visibility = Visibility.Collapsed;
    }

    private string GetSelectedIntervalTag()
    {
        if (ReminderIntervalCombo.SelectedItem is ComboBoxItem item && item.Tag is string tag)
            return tag;
        return "once";
    }

    private void SelectInterval(string interval)
    {
        foreach (ComboBoxItem item in ReminderIntervalCombo.Items)
        {
            if (item.Tag is string tag && tag == interval)
            {
                ReminderIntervalCombo.SelectedItem = item;
                return;
            }
        }
        ReminderIntervalCombo.SelectedIndex = 0;
    }

    private void UpdateReminderButtonState()
    {
        if (_note.ReminderEnabled && _note.ReminderNextAt != null
            && DateTime.TryParse(_note.ReminderNextAt, out var nextAt))
        {
            ReminderBtn.Content = "🔔";
            ReminderBtn.Opacity = 1.0;
            ReminderBtn.ToolTip = $"Reminder: {nextAt:g} ({_note.ReminderInterval})";
        }
        else
        {
            ReminderBtn.Content = "🔔";
            ReminderBtn.Opacity = 0.5;
            ReminderBtn.ToolTip = "Set reminder";
        }
    }

    private void Trash_Click(object sender, RoutedEventArgs e)
    {
        if (System.Windows.MessageBox.Show(this,
                "Do you want to delete this note?\n\nIt moves to Trash, where you can restore it.",
                "Delete note", MessageBoxButton.YesNo, MessageBoxImage.Warning,
                MessageBoxResult.No) != MessageBoxResult.Yes)
            return;

        _trashRequested = true;
        IsTrashed = true;
        _saveTimer.Stop();
        _geometryTimer.Stop();

        try { _noteService.Trash(_note.Id); }
        catch (Exception ex) { Log.Error("trash " + _note.Id, ex); }

        Dismissed?.Invoke(_note.Id);
        Close();
    }

    // ─── Helpers ──────────────────────────────────────────────

    private void RunDb(Action action)
    {
        _ = Task.Run(() =>
        {
            try
            {
                lock (_writeGate) action();
            }
            catch (Exception ex) { Log.Error("db", ex); }
        });
    }

    public void FocusContent()
    {
        try
        {
            Activate();
            ContentBox.Focus();
            ContentBox.CaretIndex = ContentBox.Text.Length;
        }
        catch { }
    }

    // ─── Position Persistence ─────────────────────────────────

    protected override void OnClosing(CancelEventArgs e)
    {
        if (!_closing)
        {
            _closing = true;
            if (!_trashRequested)
            {
                if (_opacitySaveTimer.IsEnabled)
                {
                    _opacitySaveTimer.Stop();
                    try { _noteService.SetOpacity(_note.Id, _note.Opacity); }
                    catch { }
                }
                Flush();
            }
            else
            {
                _saveTimer.Stop();
                _geometryTimer.Stop();
                _opacitySaveTimer.Stop();
            }
        }
        base.OnClosing(e);
    }
}
