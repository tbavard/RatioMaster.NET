using RatioMaster.Models;
using RatioMaster.Services;
using RatioMaster.ViewModels;
using RatioMaster.Views;
using Windows.Graphics;

namespace RatioMaster;

public sealed partial class MainWindow : Window
{
    private readonly ISettingsService _settings;
    private bool _closing;

    public MainWindow(ISettingsService settings)
    {
        _settings = settings;
        InitializeComponent();

        Title = "RatioMaster";
        ExtendsContentIntoTitleBar = true;
        SetTitleBar(AppTitleBar);
        AppWindow.SetIcon(Path.Combine(AppContext.BaseDirectory, "Assets", "Main.ico"));
        AppWindow.Resize(new SizeInt32(1100, 720));

        ApplyTheme();
        settings.Changed += ApplyTheme;
        Closed += (_, _) => settings.Changed -= ApplyTheme;

        Navigation.SelectedItem = TorrentsItem;
        AppWindow.Closing += OnClosing;
    }

    private async void OnClosing(Microsoft.UI.Windowing.AppWindow sender, Microsoft.UI.Windowing.AppWindowClosingEventArgs args)
    {
        if (_closing)
        {
            return;
        }

        args.Cancel = true;
        _closing = true;
        await App.GetService<TorrentsViewModel>().StopAllAsync();
        Close();
    }

    private void ApplyTheme()
    {
        Root.RequestedTheme = _settings.Current.Theme switch
        {
            AppTheme.Light => ElementTheme.Light,
            AppTheme.Dark => ElementTheme.Dark,
            _ => ElementTheme.Default,
        };
    }

    private void OnSelectionChanged(NavigationView sender, NavigationViewSelectionChangedEventArgs args)
    {
        var page = args.IsSettingsSelected
            ? typeof(SettingsPage)
            : (args.SelectedItemContainer?.Tag as string) switch
            {
                "torrents" => typeof(TorrentsPage),
                "log" => typeof(LogPage),
                "about" => typeof(AboutPage),
                _ => null,
            };

        if (page is not null && ContentFrame.CurrentSourcePageType != page)
        {
            ContentFrame.Navigate(page);
        }
    }
}
