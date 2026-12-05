using Microsoft.UI.Xaml;
using Microsoft.Windows.AppLifecycle;

namespace ScreenQuestions;

public partial class App : Application
{
    MainWindow? main;
    public App() => InitializeComponent();

    protected override async void OnLaunched(LaunchActivatedEventArgs args)
    {
        var instance = AppInstance.FindOrRegisterForKey("ScreenQuestions.Session");
        if (!instance.IsCurrent)
        {
            await instance.RedirectActivationToAsync(AppInstance.GetCurrent().GetActivatedEventArgs());
            Exit();
            return;
        }
        var dispatcher = Microsoft.UI.Dispatching.DispatcherQueue.GetForCurrentThread();
        instance.Activated += (_, _) => dispatcher.TryEnqueue(() => main?.Reveal());
        main = new MainWindow();
        main.Reveal();
    }
}
