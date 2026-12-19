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
    private readonly SessionEndWatcher _sessionEnd;
    private bool _closing;
    private bool _closed;
    private bool _active;
    private bool _exiting;

    public MainWindow(ISettingsService settings)
    {
        _settings = settings;
        Updates = App.GetService<UpdateViewModel>();
        TorrentList = App.GetService<TorrentsViewModel>();
        InitializeComponent();
        TorrentList.PropertyChanged += (_, e) =>
        {
            if (e.PropertyName == nameof(TorrentsViewModel.Filter))
            {
                ShowFilter(TorrentList.Filter);
            }
        };

        Title = "RatioMaster";
        ExtendsContentIntoTitleBar = true;
        SetTitleBar(AppTitleBar);
        AppWindow.SetIcon(_iconPath);
        SetInitialSize();

        ApplyTheme();
        UpdateTray();
        settings.Changed += OnSettingsChanged;
        Closed += OnClosed;

        _sessionEnd = new SessionEndWatcher(WindowNative.GetWindowHandle(this), TorrentList.SaveNow);
        Activated += (_, e) => _active = e.WindowActivationState != WindowActivationState.Deactivated;
        TorrentList.TorrentEnded += OnTorrentEnded;
        Updates.UpdateAvailable += release => Notify($"RatioMaster {release.Version} is available", "Open RatioMaster to install it.", warning: false);

        Navigation.SelectedItem = TorrentsItem;
        AppWindow.Closing += OnClosing;
        AppWindow.Changed += OnAppWindowChanged;
    }

    /// <summary>Opens at 1200x760 device-independent pixels, centered, and never larger than 90% of the screen; it cannot shrink below 800x560.</summary>
    private void SetInitialSize()
    {
        var scale = GetDpiForWindow(WindowNative.GetWindowHandle(this)) / 96.0;
        var area = DisplayArea.GetFromWindowId(AppWindow.Id, DisplayAreaFallback.Primary).WorkArea;
        var width = (int)Math.Min(1200 * scale, area.Width * 0.9);
        var height = (int)Math.Min(760 * scale, area.Height * 0.9);
        AppWindow.MoveAndResize(new RectInt32(
            area.X + ((area.Width - width) / 2),
            area.Y + ((area.Height - height) / 2),
            width,
            height));

        if (AppWindow.Presenter is OverlappedPresenter presenter)
        {
            presenter.PreferredMinimumWidth = (int)(800 * scale);
            presenter.PreferredMinimumHeight = (int)(560 * scale);
        }
    }

    [System.Runtime.InteropServices.DllImport("user32.dll")]
    private static extern uint GetDpiForWindow(IntPtr window);

    private void OnSettingsChanged()
    {
        ApplyTheme();
        UpdateTray();
    }

    private void OnClosed(object sender, WindowEventArgs args)
    {
        _settings.Changed -= OnSettingsChanged;
        _sessionEnd.Dispose();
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
        var wanted = _settings.Current.MinimizeToTray || _settings.Current.CloseToTray || _settings.Current.ShowNotifications;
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

    public UpdateViewModel Updates { get; }

    /// <summary>Started with Windows: straight to the notification area when it is used, otherwise minimized.</summary>
    public void StartHidden()
    {
        if (_tray is not null && (_settings.Current.MinimizeToTray || _settings.Current.CloseToTray))
        {
            AppWindow.Hide();
        }
        else
        {
            (AppWindow.Presenter as OverlappedPresenter)?.Minimize();
        }
    }

    private void OnTorrentEnded(TorrentItemViewModel item, Core.Engine.SessionSnapshot snapshot)
    {
        if (snapshot.State == Core.Engine.SessionState.Faulted)
        {
            Notify("Torrent refused", $"{item.Name}: {snapshot.LastError}", warning: true);
        }
        else
        {
            var ratio = item.AllTimeText;
            Notify("Torrent stopped", $"{item.Name} reached its stop condition. {ratio}", warning: false);
        }
    }

    /// <summary>A Windows notification, only when the user is not looking at the window already.</summary>
    private void Notify(string title, string text, bool warning)
    {
        if (!_settings.Current.ShowNotifications || (_active && AppWindow.IsVisible))
        {
            return;
        }

        _tray?.Notify(title, text, warning);
    }

    /// <summary>Closes the application for good (sessions are stopped first) so the update can replace its files.</summary>
    public void CloseForUpdate()
    {
        _exiting = true;
        Close();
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
        if (_closed)
        {
            return;
        }

        // While the torrents stop, closing again must not cut the "stopped" announces and the save short.
        args.Cancel = true;
        if (_closing)
        {
            return;
        }

        if (!_exiting && _settings.Current.CloseToTray)
        {
            sender.Hide();
            return;
        }

        _closing = true;
        _tray?.Hide();
        ClosingOverlay.Visibility = Visibility.Visible;
        try
        {
            await TorrentList.StopAllAsync();
        }
        catch (Exception ex) when (ex is not OutOfMemoryException)
        {
            CrashLog.Write("shutdown", ex);
        }
        finally
        {
            _closed = true;
            Close();
        }
    }

    public TorrentsViewModel TorrentList { get; }

    /// <summary>Keeps the pane in step when the list changes its own filter (a torrent added outside the current view).</summary>
    private void ShowFilter(TorrentFilter filter)
    {
        NavigationViewItem item = filter switch
        {
            TorrentFilter.Active => ActiveItem,
            TorrentFilter.Errors => ErrorsItem,
            TorrentFilter.Stopped => StoppedItem,
            _ => TorrentsItem,
        };

        if (!ReferenceEquals(Navigation.SelectedItem, item) && ContentFrame.CurrentSourcePageType == typeof(TorrentsPage))
        {
            Navigation.SelectedItem = item;
        }
    }

    private void OnSelectionChanged(NavigationView sender, NavigationViewSelectionChangedEventArgs args)
    {
        var tag = args.SelectedItemContainer?.Tag as string;
        TorrentFilter? filter = tag switch
        {
            "torrents" => TorrentFilter.All,
            "active" => TorrentFilter.Active,
            "errors" => TorrentFilter.Errors,
            "stopped" => TorrentFilter.Stopped,
            _ => null,
        };
        if (!args.IsSettingsSelected && filter is { } value)
        {
            TorrentList.Filter = value;
        }

        var page = args.IsSettingsSelected
            ? typeof(SettingsPage)
            : filter is not null ? typeof(TorrentsPage) : tag switch
            {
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
