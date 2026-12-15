using Microsoft.UI.Windowing;
using RatioMaster.Models;
using RatioMaster.Services;
using RatioMaster.ViewModels;
using RatioMaster.Views;
using Windows.Graphics;
using WinRT.Interop;

namespace RatioMaster;

public sealed partial class MainWindow : Window
{
    private readonly ISettingsService _settings;
    private readonly string _iconPath = Path.Combine(AppContext.BaseDirectory, "Assets", "Main.ico");
    private TrayIcon? _tray;
    private bool _closing;
    private bool _exiting;

    public MainWindow(ISettingsService settings)
    {
        _settings = settings;
        InitializeComponent();

        Title = "RatioMaster";
        ExtendsContentIntoTitleBar = true;
        SetTitleBar(AppTitleBar);
        AppWindow.SetIcon(_iconPath);
        AppWindow.Resize(new SizeInt32(1100, 720));

        ApplyTheme();
        UpdateTray();
        settings.Changed += OnSettingsChanged;
        Closed += OnClosed;

        Navigation.SelectedItem = TorrentsItem;
        AppWindow.Closing += OnClosing;
        AppWindow.Changed += OnAppWindowChanged;
    }

    private void OnSettingsChanged()
    {
        ApplyTheme();
        UpdateTray();
    }

    private void OnClosed(object sender, WindowEventArgs args)
    {
        _settings.Changed -= OnSettingsChanged;
        _tray?.Dispose();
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

    private void UpdateTray()
    {
        var wanted = _settings.Current.MinimizeToTray || _settings.Current.CloseToTray;
        if (wanted && _tray is null)
        {
            _tray = new TrayIcon(WindowNative.GetWindowHandle(this), _iconPath, "RatioMaster");
            _tray.OpenRequested += () => DispatcherQueue.TryEnqueue(Restore);
            _tray.ExitRequested += () => DispatcherQueue.TryEnqueue(ExitApplication);
        }

        if (wanted)
        {
            _tray!.Show();
            return;
        }

        if (!AppWindow.IsVisible)
        {
            Restore();
        }

        _tray?.Hide();
    }

    /// <summary>Brings the window back, whether it is minimized, hidden in the notification area or behind others.</summary>
    public void Restore()
    {
        AppWindow.Show();
        (AppWindow.Presenter as OverlappedPresenter)?.Restore();
        Activate();
    }

    private void ExitApplication()
    {
        _exiting = true;
        Close();
    }

    private void OnAppWindowChanged(AppWindow sender, AppWindowChangedEventArgs args)
    {
        if (args.DidPresenterChange
            && _settings.Current.MinimizeToTray
            && sender.Presenter is OverlappedPresenter { State: OverlappedPresenterState.Minimized })
        {
            sender.Hide();
        }
    }

    private async void OnClosing(AppWindow sender, AppWindowClosingEventArgs args)
    {
        if (_closing)
        {
            return;
        }

        args.Cancel = true;
        if (!_exiting && _settings.Current.CloseToTray)
        {
            sender.Hide();
            return;
        }

        _closing = true;
        _tray?.Hide();
        await App.GetService<TorrentsViewModel>().StopAllAsync();
        Close();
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
