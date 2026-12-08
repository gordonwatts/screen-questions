using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Input;
using Windows.Graphics;
using Windows.System;

namespace ScreenQuestions;

internal sealed class SettingsWindow : Window
{
    public SettingsWindow(int timeoutMinutes, Action<int> save)
    {
        Title = "Screen Questions Settings";
        AppWindow.SetIcon(Desktop.IconPath);
        var timeout = new TextBox
        {
            Header = "Clear log after (minutes)",
            Text = timeoutMinutes.ToString(),
            InputScope = new InputScope { Names = { new InputScopeName(InputScopeNameValue.Number) } }
        };
        var error = new InfoBar { Severity = InfoBarSeverity.Error, IsClosable = false };
        var saveButton = new Button { Content = "Save" };
        var cancel = new Button { Content = "Cancel" };
        saveButton.Click += (_, _) => Save();
        cancel.Click += (_, _) => Close();
        timeout.TextChanged += (_, _) => error.IsOpen = false;
        timeout.Loaded += (_, _) =>
        {
            timeout.Focus(FocusState.Programmatic);
            timeout.SelectAll();
        };

        var actions = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8,
            HorizontalAlignment = HorizontalAlignment.Right };
        actions.Children.Add(cancel);
        actions.Children.Add(saveButton);
        var layout = new StackPanel { Spacing = 12, Margin = new Thickness(20) };
        layout.Children.Add(new TextBlock
        {
            Text = "After the log has been hidden this long, reopening it or taking a new capture starts a fresh log.",
            TextWrapping = TextWrapping.Wrap
        });
        layout.Children.Add(timeout);
        layout.Children.Add(error);
        layout.Children.Add(actions);
        layout.PreviewKeyDown += (_, e) =>
        {
            if (e.Key == VirtualKey.Escape)
            {
                e.Handled = true;
                Close();
            }
            else if (e.Key == VirtualKey.Enter && timeout.FocusState != FocusState.Unfocused)
            {
                e.Handled = true;
                Save();
            }
        };
        Content = new Page { Content = new ScrollViewer { Content = layout } };
        AppWindow.Resize(new SizeInt32(460, 360));

        void Save()
        {
            if (!int.TryParse(timeout.Text, out int minutes) || minutes < 1)
            {
                error.Message = "Enter a whole number of minutes, 1 or more.";
                error.IsOpen = true;
                timeout.Focus(FocusState.Programmatic);
                return;
            }

            try { save(minutes); }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                error.Message = $"Could not save settings. {ex.Message}";
                error.IsOpen = true;
                return;
            }
            Close();
        }
    }
}
