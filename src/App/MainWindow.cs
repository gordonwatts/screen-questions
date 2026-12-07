using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media.Imaging;
using ScreenQuestions.Core;
using Windows.Storage.Pickers;
using Windows.Storage.Streams;
using Forms = System.Windows.Forms;

namespace ScreenQuestions;

internal sealed class MainWindow : Window
{
    MeetingLog log = new();
    readonly LogIdleTimeout logIdle = new();
    readonly string idleTimeoutPath = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
        "Screen Questions", "idle-timeout-minutes.txt");
    int idleTimeoutMinutes = IdleTimeoutPreference.DefaultMinutes;
    readonly ListView entries = new();
    readonly InfoBar status = new() { IsClosable = true };
    readonly Button export = new() { Content = "Export Markdown", IsEnabled = false };
    readonly Button clear = new() { Content = "Clear log", IsEnabled = false };
    readonly TextBlock empty = new() { Text = "Press Ctrl+Alt+Q during a Zoom meeting to capture your first question.",
        TextWrapping = TextWrapping.Wrap, Margin = new Thickness(8, 24, 8, 0) };
    readonly Forms.NotifyIcon tray;
    readonly HotKey hotKey;
    bool capturing, confirmingClear, quitting;
    NoteWindow? draft;
    SettingsWindow? settingsWindow;
    ZoomWindow? remembered;

    public MainWindow()
    {
        Title = "Screen Questions";
        AppWindow.Resize(new Windows.Graphics.SizeInt32(680, 760));
        var grid = new Grid { Padding = new Thickness(16), RowSpacing = 8 };
        grid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        grid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        grid.RowDefinitions.Add(new RowDefinition());
        var buttons = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8 };
        var capture = new Button { Content = "Capture" };
        ToolTipService.SetToolTip(capture, "Capture Zoom (Ctrl+Alt+Q)");
        capture.Click += (_, _) => Capture();
        export.Click += async (_, _) => await ExportAsync();
        clear.Click += async (_, _) => await ConfirmClearAsync();
        buttons.Children.Add(capture);
        buttons.Children.Add(export);
        buttons.Children.Add(clear);
        var settings = new Button { Content = new SymbolIcon(Symbol.Setting) };
        AutomationProperties.SetName(settings, "Settings");
        ToolTipService.SetToolTip(settings, "Settings");
        settings.Click += (_, _) => ShowSettings();
        buttons.Children.Add(settings);
        grid.Children.Add(buttons);
        Grid.SetRow(status, 1);
        grid.Children.Add(status);
        entries.SelectionMode = ListViewSelectionMode.None;
        Grid.SetRow(entries, 2);
        grid.Children.Add(entries);
        Grid.SetRow(empty, 2);
        grid.Children.Add(empty);
        Content = grid;

        var menu = new Forms.ContextMenuStrip();
        menu.Items.Add("Show log", null, (_, _) => Reveal());
        menu.Items.Add("Capture", null, (_, _) => Capture());
        menu.Items.Add("Settings", null, (_, _) => ShowSettings());
        menu.Items.Add("Quit", null, (_, _) =>
        {
            quitting = true;
            settingsWindow?.Close();
            draft?.Close();
            Close();
        });
        tray = new Forms.NotifyIcon { Text = Title, Icon = System.Drawing.SystemIcons.Application,
            ContextMenuStrip = menu, Visible = true };
        tray.DoubleClick += (_, _) => Reveal();
        hotKey = new HotKey(WinRT.Interop.WindowNative.GetWindowHandle(this), Capture);
        try { idleTimeoutMinutes = IdleTimeoutPreference.Load(idleTimeoutPath); }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            Warn($"Could not load settings. Using {idleTimeoutMinutes} minutes. {ex.Message}");
        }
        if (!hotKey.Registered) Warn("Ctrl+Alt+Q is already in use. Use Capture to take a screenshot.");
        AppWindow.Closing += (_, e) =>
        {
            if (quitting) return;
            e.Cancel = true;
            logIdle.MarkHidden(DateTimeOffset.UtcNow);
            AppWindow.Hide();
        };
        Closed += (_, _) => { hotKey.Dispose(); tray.Dispose(); menu.Dispose(); };
    }

    public void Reveal()
    {
        ResetExpiredLog();
        ShowLog();
    }

    void ShowLog()
    {
        logIdle.MarkVisible();
        Desktop.Reveal(this);
    }

    void ShowSettings()
    {
        if (settingsWindow is null)
        {
            settingsWindow = new SettingsWindow(idleTimeoutMinutes, minutes =>
            {
                IdleTimeoutPreference.Save(idleTimeoutPath, minutes);
                idleTimeoutMinutes = minutes;
            });
            settingsWindow.Closed += (_, _) => settingsWindow = null;
        }
        Desktop.Reveal(settingsWindow);
    }

    void ResetExpiredLog()
    {
        if (logIdle.TryExpire(DateTimeOffset.UtcNow, idleTimeoutMinutes, draft != null || capturing || confirmingClear))
            ResetLog();
    }

    async Task ConfirmClearAsync()
    {
        if (confirmingClear || log.Entries.Count == 0) return;
        confirmingClear = true;
        var session = log;
        try
        {
            var confirmation = new ContentDialog
            {
                XamlRoot = Content.XamlRoot,
                Title = "Clear this log?",
                Content = "This discards all questions and screenshots in the current log.",
                PrimaryButtonText = "Clear log",
                CloseButtonText = "Cancel",
                DefaultButton = ContentDialogButton.Close
            };
            if (await confirmation.ShowAsync() == ContentDialogResult.Primary && session == log)
                ResetLog();
        }
        finally { confirmingClear = false; }
    }

    void ResetLog()
    {
        // Pending capture and picker callbacks retain the old session and can no longer act on this one.
        log = new MeetingLog();
        remembered = null;
        entries.Items.Clear();
        empty.Visibility = Visibility.Visible;
        export.IsEnabled = false;
        clear.IsEnabled = false;
        draft?.Close();
    }

    async void Capture()
    {
        if (confirmingClear) return;
        if (draft != null) { Desktop.Reveal(draft); return; }
        if (capturing) return;
        ResetExpiredLog();
        capturing = true;
        var session = log;
        try
        {
            var windows = WindowSelection.Candidates(Desktop.FindZoomWindows(), remembered);
            if (windows.Count == 0) throw new InvalidOperationException("Open a Zoom meeting or shared screen and try again.");
            var target = windows[0];
            if (windows.Count > 1)
            {
                Reveal();
                var list = new ListBox { ItemsSource = windows.Select(w => w.Title).ToArray(), SelectedIndex = 0 };
                var picker = new ContentDialog { XamlRoot = Content.XamlRoot, Title = "Choose a Zoom window",
                    Content = list, PrimaryButtonText = "Capture", CloseButtonText = "Cancel" };
                if (await picker.ShowAsync() != ContentDialogResult.Primary || session != log) return;
                remembered = target = windows[list.SelectedIndex];
            }
            if (target.Minimized) throw new InvalidOperationException("Restore the Zoom window and try again.");
            var snapshot = await WindowCapture.TakeAsync(target.Handle);
            if (session != log) return;
            var thumb = await ThumbnailAsync(snapshot.Png);
            if (session != log) return;
            draft = new NoteWindow(thumb);
            var editor = draft;
            draft.Closed += (_, _) =>
            {
                if (draft == editor) draft = null;
                if (session != log || session.Finish(snapshot, editor.Result) is not {} entry) return;
                var row = new StackPanel { Spacing = 6, Margin = new Thickness(0, 8, 0, 12) };
                row.Children.Add(new TextBlock { Text = entry.Image.Time.ToString("g") });
                row.Children.Add(new Image { Source = thumb, MaxWidth = 480, MaxHeight = 220,
                    HorizontalAlignment = HorizontalAlignment.Left });
                row.Children.Add(new TextBlock { Text = entry.Note, TextWrapping = TextWrapping.Wrap, IsTextSelectionEnabled = true });
                empty.Visibility = Visibility.Collapsed;
                entries.Items.Add(row);
                export.IsEnabled = true;
                clear.IsEnabled = true;
                ShowLog();
                entries.ScrollIntoView(row);
            };
            Desktop.Reveal(draft);
        }
        catch (Exception ex)
        {
            if (session != log) return;
            Reveal();
            Warn($"Capture failed. {ex.Message} Check the meeting window and retry.");
        }
        finally { capturing = false; }
    }

    static async Task<BitmapImage> ThumbnailAsync(byte[] png)
    {
        using var stream = new InMemoryRandomAccessStream();
        using (var writer = new DataWriter(stream))
        {
            writer.WriteBytes(png);
            await writer.StoreAsync();
            writer.DetachStream();
        }
        stream.Seek(0);
        var image = new BitmapImage { DecodePixelWidth = 480 };
        await image.SetSourceAsync(stream);
        return image;
    }

    async Task ExportAsync()
    {
        var session = log;
        try
        {
            var picker = new FileSavePicker { SuggestedFileName = $"Screen Questions {DateTime.Now:yyyy-MM-dd HH-mm}" };
            picker.FileTypeChoices.Add("Markdown", new List<string> { ".md" });
            WinRT.Interop.InitializeWithWindow.Initialize(picker, WinRT.Interop.WindowNative.GetWindowHandle(this));
            var file = await picker.PickSaveFileAsync();
            if (file != null && session == log)
                await Markdown.ExportAsync(file.Path, session.Entries.ToArray());
        }
        catch (Exception ex) { Warn($"Export failed. {ex.Message} Choose a writable location and retry."); }
    }

    void Warn(string message)
    {
        status.Severity = InfoBarSeverity.Warning;
        status.Message = message;
        status.IsOpen = true;
    }
}
