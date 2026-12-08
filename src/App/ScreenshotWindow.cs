using Microsoft.UI.Windowing;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Controls.Primitives;
using Microsoft.UI.Xaml.Media;
using Microsoft.UI.Xaml.Media.Imaging;
using Windows.Graphics;
using Windows.System;

namespace ScreenQuestions;

internal sealed class ScreenshotWindow : Window
{
    readonly ToggleButton actualSize = new() { Content = "Actual size", HorizontalAlignment = HorizontalAlignment.Left };
    readonly Image fittedImage = new() { Stretch = Stretch.Uniform };
    readonly Image nativeImage = new() { Stretch = Stretch.Uniform };
    readonly ScrollViewer scroller;
    readonly Grid layout = new() { Padding = new Thickness(12), RowSpacing = 8 };

    public ScreenshotWindow(Window owner)
    {
        AppWindow.SetIcon(Desktop.IconPath);
        scroller = new ScrollViewer
        {
            Content = nativeImage,
            HorizontalContentAlignment = HorizontalAlignment.Center,
            VerticalContentAlignment = VerticalAlignment.Center,
            HorizontalScrollBarVisibility = ScrollBarVisibility.Auto,
            VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
            ZoomMode = ZoomMode.Disabled,
            IsTabStop = true,
            Visibility = Visibility.Collapsed
        };
        AutomationProperties.SetName(scroller, "Scroll screenshot");
        AutomationProperties.SetName(fittedImage, "Captured screenshot");
        AutomationProperties.SetName(nativeImage, "Captured screenshot");
        ToolTipService.SetToolTip(actualSize, "Show one display pixel per screenshot pixel. Toggle off to fit the window.");
        actualSize.Checked += (_, _) => UpdateImageSize();
        actualSize.Unchecked += (_, _) => UpdateImageSize();

        layout.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        layout.RowDefinitions.Add(new RowDefinition());
        layout.Children.Add(actualSize);
        Grid.SetRow(fittedImage, 1);
        layout.Children.Add(fittedImage);
        Grid.SetRow(scroller, 1);
        layout.Children.Add(scroller);
        layout.Loaded += (_, _) =>
        {
            layout.XamlRoot.Changed += OnXamlRootChanged;
            UpdateImageSize();
            actualSize.Focus(FocusState.Programmatic);
        };
        layout.PreviewKeyDown += (_, e) =>
        {
            if (e.Key != VirtualKey.Escape) return;
            e.Handled = true;
            Close();
        };
        Closed += (_, _) =>
        {
            if (layout.XamlRoot is { } root) root.Changed -= OnXamlRootChanged;
        };
        Content = layout;

        var workArea = DisplayArea.GetFromWindowId(owner.AppWindow.Id, DisplayAreaFallback.Primary).WorkArea;
        double scale = owner.Content.XamlRoot.RasterizationScale;
        int width = Math.Min((int)(1120 * scale), workArea.Width * 9 / 10);
        int height = Math.Min((int)(800 * scale), workArea.Height * 9 / 10);
        AppWindow.MoveAndResize(new RectInt32(
            workArea.X + (workArea.Width - width) / 2,
            workArea.Y + (workArea.Height - height) / 2, width, height));
    }

    public void SetImage(BitmapImage image, DateTimeOffset time)
    {
        Title = $"Screenshot — {time:g}";
        fittedImage.Source = nativeImage.Source = image;
        actualSize.IsChecked = false;
    }

    void OnXamlRootChanged(XamlRoot sender, XamlRootChangedEventArgs args) => UpdateImageSize();

    void UpdateImageSize()
    {
        bool useActualSize = actualSize.IsChecked == true;
        fittedImage.Visibility = useActualSize ? Visibility.Collapsed : Visibility.Visible;
        scroller.Visibility = useActualSize ? Visibility.Visible : Visibility.Collapsed;
        if (useActualSize && nativeImage.Source is BitmapImage bitmap && layout.XamlRoot is { } root)
        {
            nativeImage.Width = bitmap.PixelWidth / root.RasterizationScale;
            nativeImage.Height = bitmap.PixelHeight / root.RasterizationScale;
        }
    }
}
