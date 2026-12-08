using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;
using Microsoft.UI.Xaml.Media.Imaging;
using ScreenQuestions.Core;
using Windows.ApplicationModel.DataTransfer;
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
    readonly System.Drawing.Icon trayIcon;
    readonly HotKey hotKey;
    bool capturing, confirmingClear, quitting, openingScreenshot;
    NoteWindow? draft;
    SettingsWindow? settingsWindow;
    ScreenshotWindow? screenshotWindow;
    Button? screenshotTrigger;
    ZoomWindow? remembered;

    public MainWindow()
    {
        Title = "Screen Questions";
        AppWindow.SetIcon(Desktop.IconPath);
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
        entries.ItemContainerStyle = new Style(typeof(ListViewItem))
        {
            Setters = { new Setter(Control.HorizontalContentAlignmentProperty, HorizontalAlignment.Stretch) }
        };
        ScrollViewer.SetHorizontalScrollBarVisibility(entries, ScrollBarVisibility.Disabled);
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
            screenshotWindow?.Close();
            Close();
        });
        trayIcon = new System.Drawing.Icon(Desktop.IconPath, Forms.SystemInformation.SmallIconSize);
        tray = new Forms.NotifyIcon { Text = Title, Icon = trayIcon,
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
        Closed += (_, _) =>
        {
            hotKey.Dispose();
            tray.Dispose();
            trayIcon.Dispose();
            menu.Dispose();
        };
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
        screenshotTrigger = null;
        screenshotWindow?.Close();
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
            var snapshot = await WindowCapture.TakeAsync(target);
            if (session != log) return;
            var thumb = await LoadImageAsync(snapshot.Png, 480);
            if (session != log) return;
            draft = new NoteWindow(thumb);
            var editor = draft;
            draft.Closed += (_, _) =>
            {
                if (draft == editor) draft = null;
                if (session != log || session.Finish(snapshot, editor.Result) is not {} entry) return;
                var row = new StackPanel { Spacing = 6, Margin = new Thickness(0, 8, 0, 12) };
                row.Children.Add(new TextBlock { Text = entry.Image.Time.ToString("g") });
                var preview = new Image { Source = thumb, Stretch = Stretch.Uniform };
                preview.Loaded += async (_, _) =>
                {
                    try
                    {
                        var fullSize = await LoadImageAsync(entry.Image.Png, 0);
                        if (preview.IsLoaded) preview.Source = fullSize;
                    }
                    catch (Exception ex)
                    {
                        if (preview.IsLoaded) Warn($"Could not load the full-resolution preview. {ex.Message}");
                    }
                };
                preview.Unloaded += (_, _) => preview.Source = thumb;
                var thumbnail = new Button
                {
                    Content = preview,
                    HorizontalAlignment = HorizontalAlignment.Stretch,
                    HorizontalContentAlignment = HorizontalAlignment.Stretch,
                    Padding = new Thickness(0)
                };
                AutomationProperties.SetName(thumbnail, $"Open screenshot captured {entry.Image.Time:g}");
                ToolTipService.SetToolTip(thumbnail, "Open full-size screenshot");
                thumbnail.Click += async (_, _) => await OpenScreenshotAsync(entry.Image, thumbnail, preview.Source as BitmapImage);
                row.Children.Add(thumbnail);
                var note = new TextBlock { Text = entry.Note, TextWrapping = TextWrapping.Wrap, IsTextSelectionEnabled = true };
                row.Children.Add(note);
                var edit = new Button { Content = "Edit note" };
                edit.Click += (_, _) => EditEntry(thumb, entry, updated =>
                {
                    entry = updated;
                    note.Text = updated.Note;
                });
                row.Children.Add(edit);
                var copy = new Button { Content = "Copy image" };
                copy.Click += async (_, _) => await CopyImageAsync(entry.Image.Png);
                row.Children.Add(copy);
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

    void EditEntry(BitmapImage preview, Entry entry, Action<Entry> apply)
    {
        if (draft != null) { Desktop.Reveal(draft); return; }
        if (capturing || quitting) return;

        var editor = new NoteWindow(preview, entry.Note);
        draft = editor;
        editor.Closed += (_, _) =>
        {
            if (draft != editor) return;
            draft = null;
            if (!quitting && log.UpdateNote(entry, editor.Result) is {} updated)
                apply(updated);
        };
        Desktop.Reveal(editor);
    }

    async Task OpenScreenshotAsync(Snapshot snapshot, Button trigger, BitmapImage? preview)
    {
        if (openingScreenshot) return;
        openingScreenshot = true;
        var session = log;
        try
        {
            var image = preview is { DecodePixelWidth: 0 } ? preview : await LoadImageAsync(snapshot.Png, 0);
            if (quitting || session != log) return;
            if (screenshotWindow is null)
            {
                screenshotWindow = new ScreenshotWindow(this);
                screenshotWindow.Closed += (_, _) =>
                {
                    screenshotWindow = null;
                    var previousTrigger = screenshotTrigger;
                    screenshotTrigger = null;
                    if (quitting || previousTrigger is null) return;
                    Reveal();
                    previousTrigger.Focus(FocusState.Programmatic);
                };
            }

            screenshotTrigger = trigger;
            screenshotWindow.SetImage(image, snapshot.Time);
            Desktop.Reveal(screenshotWindow);
        }
        catch (Exception ex) { Warn($"Could not open the screenshot. {ex.Message}"); }
        finally { openingScreenshot = false; }
    }

    static async Task<BitmapImage> LoadImageAsync(byte[] png, int decodeWidth)
    {
        using var stream = new InMemoryRandomAccessStream();
        using (var writer = new DataWriter(stream))
        {
            writer.WriteBytes(png);
            await writer.StoreAsync();
            writer.DetachStream();
        }
        stream.Seek(0);
        var image = new BitmapImage { DecodePixelWidth = decodeWidth };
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

    async Task CopyImageAsync(byte[] png)
    {
        try
        {
            using var stream = new InMemoryRandomAccessStream();
            using (var writer = new DataWriter(stream))
            {
                writer.WriteBytes(png);
                await writer.StoreAsync();
                writer.DetachStream();
            }
            stream.Seek(0);

            var package = new DataPackage { RequestedOperation = DataPackageOperation.Copy };
            package.SetBitmap(RandomAccessStreamReference.CreateFromStream(stream));
            if (!Clipboard.SetContentWithOptions(package, null))
            {
                Warn("Could not copy the image. Try again when the clipboard is available.");
                return;
            }

            Clipboard.Flush();
            status.Severity = InfoBarSeverity.Success;
            status.Message = "Image copied to the clipboard.";
            status.IsOpen = true;
        }
        catch (Exception ex)
        {
            Warn($"Could not copy the image. {ex.Message} Try again.");
        }
    }

    void Warn(string message)
    {
        status.Severity = InfoBarSeverity.Warning;
        status.Message = message;
        status.IsOpen = true;
    }
}
