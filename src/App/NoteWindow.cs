using Microsoft.UI.Input;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Input;
using Microsoft.UI.Xaml.Media.Imaging;
using Windows.System;
using Windows.UI.Core;

namespace ScreenQuestions;

internal sealed class NoteWindow : Window
{
    public string? Result { get; private set; }
    public NoteWindow(BitmapImage preview, string? existingNote = null)
    {
        Title = existingNote is null ? "Add a question" : "Edit question";
        AppWindow.SetIcon(Desktop.IconPath);
        var note = new TextBox { Header = "Note", Text = existingNote ?? "", AcceptsReturn = true, TextWrapping = TextWrapping.Wrap,
            VerticalAlignment = VerticalAlignment.Stretch };
        var grid = new Grid { Padding = new Thickness(16), RowSpacing = 8 };
        grid.RowDefinitions.Add(new RowDefinition { Height = new GridLength(100) });
        grid.RowDefinitions.Add(new RowDefinition());
        grid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        grid.Children.Add(new Image { Source = preview });
        Grid.SetRow(note, 1);
        grid.Children.Add(note);
        var actions = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8, HorizontalAlignment = HorizontalAlignment.Right };
        var cancel = new Button { Content = "Cancel" };
        cancel.Click += (_, _) => Close();
        var ok = new Button { Content = "OK" };
        ok.Click += (_, _) => Save();
        actions.Children.Add(cancel);
        actions.Children.Add(ok);
        Grid.SetRow(actions, 2);
        grid.Children.Add(actions);
        grid.PreviewKeyDown += (_, e) =>
        {
            if (e.Key == VirtualKey.Escape) { e.Handled = true; Close(); }
            if (e.Key == VirtualKey.Enter && InputKeyboardSource.GetKeyStateForCurrentThread(VirtualKey.Control)
                .HasFlag(CoreVirtualKeyStates.Down)) { e.Handled = true; Save(); }
        };
        note.Loaded += (_, _) => note.Focus(FocusState.Programmatic);
        Content = grid;
        AppWindow.Resize(new Windows.Graphics.SizeInt32(490, 400));
        void Save() { Result = note.Text; Close(); }
    }
}
