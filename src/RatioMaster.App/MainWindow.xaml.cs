using Microsoft.UI.Windowing;
using Microsoft.UI.Xaml.Input;
using Microsoft.UI.Xaml.Media;
using RatioMaster.Models;
using RatioMaster.Services;
using RatioMaster.ViewModels;
using RatioMaster.Views;
using Windows.Graphics;
using WinRT.Interop;

namespace RatioMaster;

public sealed partial class MainWindow : Window
{
    private static readonly TimeSpan FocusSinkGrace = TimeSpan.FromMilliseconds(600);

    private readonly ISettingsService _settings;
    private Windows.Foundation.Point _pointer;
    private long _focusSinkTakenAt;
    private readonly string _iconPath = Path.Combine(AppContext.BaseDirectory, "Assets", "Main.ico");
    private TrayIcon? _tray;
    private readonly SessionEndWatcher _sessionEnd;
    private bool _closing;
    private bool _closed;
    private bool _active;
    private RectInt32? _restoredBounds;
    private bool _exiting;

    public MainWindow(ISettingsService settings)
    {
        _settings = settings;
        Updates = App.GetService<UpdateViewModel>();
        TorrentList = App.GetService<TorrentsViewModel>();
        InitializeComponent();
        Root.AddHandler(UIElement.PointerPressedEvent, new PointerEventHandler(OnBackgroundPressed), handledEventsToo: true);
        Root.AddHandler(UIElement.PointerMovedEvent, new PointerEventHandler(OnPointerMoved), handledEventsToo: true);
        FocusSink.LostFocus += OnFocusSinkLostFocus;
        FocusSink.LosingFocus += OnFocusSinkLosingFocus;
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
        Root.ActualThemeChanged += (_, _) => ApplyCaptionButtonColors();
        UpdateTray();
        settings.Changed += OnSettingsChanged;
        Closed += OnClosed;

        _sessionEnd = new SessionEndWatcher(WindowNative.GetWindowHandle(this), () =>
        {
            App.GetService<SettingsViewModel>().Flush();
            TorrentList.SaveNow();
        });
        Activated += (_, e) => _active = e.WindowActivationState != WindowActivationState.Deactivated;
        TorrentList.TorrentEnded += OnTorrentEnded;
        Updates.UpdateAvailable += release => Notify($"RatioMaster {release.Version} is available", "Open RatioMaster to install it.", warning: false);

        Navigation.SelectedItem = TorrentsItem;
        AppWindow.Closing += OnClosing;
        AppWindow.Changed += OnAppWindowChanged;
    }

    /// <summary>
    /// Opens where it was closed when that place is still on a screen; otherwise at 1200x760 device-independent pixels,
    /// centered, and never larger than 90% of the screen. It cannot shrink below 800x560.
    /// </summary>
    private void SetInitialSize()
    {
        var scale = GetDpiForWindow(WindowNative.GetWindowHandle(this)) / 96.0;
        var presenter = AppWindow.Presenter as OverlappedPresenter;
        if (presenter is not null)
        {
            presenter.PreferredMinimumWidth = (int)(800 * scale);
            presenter.PreferredMinimumHeight = (int)(560 * scale);
        }

        if (_settings.Current.Window is { Width: > 0, Height: > 0 } saved && IsOnAScreen(saved))
        {
            AppWindow.MoveAndResize(new RectInt32(saved.X, saved.Y, saved.Width, saved.Height));
            _restoredBounds = new RectInt32(saved.X, saved.Y, saved.Width, saved.Height);
            if (saved.Maximized)
            {
                presenter?.Maximize();
            }

            return;
        }

        var area = DisplayArea.GetFromWindowId(AppWindow.Id, DisplayAreaFallback.Primary).WorkArea;
        var width = (int)Math.Min(1200 * scale, area.Width * 0.9);
        var height = (int)Math.Min(760 * scale, area.Height * 0.9);
        AppWindow.MoveAndResize(new RectInt32(
            area.X + ((area.Width - width) / 2),
            area.Y + ((area.Height - height) / 2),
            width,
            height));
    }

    /// <summary>At least a good part of the title bar must be visible on a connected screen, or the window could not be reached.</summary>
    private static bool IsOnAScreen(WindowPlacement placement)
    {
        var titleBar = new RectInt32(placement.X, placement.Y, placement.Width, 40);
        var area = DisplayArea.GetFromRect(titleBar, DisplayAreaFallback.None);
        if (area is null)
        {
            return false;
        }

        var work = area.WorkArea;
        var visibleWidth = Math.Min(placement.X + placement.Width, work.X + work.Width) - Math.Max(placement.X, work.X);
        var visibleTop = placement.Y >= work.Y && placement.Y < work.Y + work.Height - 40;
        return visibleWidth >= Math.Min(200, placement.Width) && visibleTop;
    }

    /// <summary>Kept in the settings when the window closes or goes to the notification area.</summary>
    private void RememberPlacement()
    {
        var maximized = AppWindow.Presenter is OverlappedPresenter { State: OverlappedPresenterState.Maximized };
        if (AppWindow.Presenter is OverlappedPresenter { State: OverlappedPresenterState.Restored })
        {
            _restoredBounds = new RectInt32(AppWindow.Position.X, AppWindow.Position.Y, AppWindow.Size.Width, AppWindow.Size.Height);
        }

        if (_restoredBounds is not { } bounds)
        {
            return;
        }

        _settings.Current.Window = new WindowPlacement
        {
            X = bounds.X,
            Y = bounds.Y,
            Width = bounds.Width,
            Height = bounds.Height,
            Maximized = maximized,
        };
    }

    [System.Runtime.InteropServices.LibraryImport("user32.dll")]
    private static partial uint GetDpiForWindow(IntPtr window);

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
        ApplyCaptionButtonColors();
    }

    /// <summary>The minimize, maximize and close buttons are drawn by Windows and follow the system theme unless told otherwise.</summary>
    private void ApplyCaptionButtonColors()
    {
        var dark = Root.ActualTheme == ElementTheme.Dark;
        var bar = AppWindow.TitleBar;
        bar.ButtonBackgroundColor = Microsoft.UI.Colors.Transparent;
        bar.ButtonInactiveBackgroundColor = Microsoft.UI.Colors.Transparent;
        bar.ButtonForegroundColor = dark ? Microsoft.UI.Colors.White : Microsoft.UI.Colors.Black;
        bar.ButtonInactiveForegroundColor = dark ? Windows.UI.Color.FromArgb(255, 0x9A, 0x9A, 0x9A) : Windows.UI.Color.FromArgb(255, 0x70, 0x70, 0x70);
        bar.ButtonHoverBackgroundColor = dark ? Windows.UI.Color.FromArgb(0x18, 0xFF, 0xFF, 0xFF) : Windows.UI.Color.FromArgb(0x10, 0, 0, 0);
        bar.ButtonHoverForegroundColor = bar.ButtonForegroundColor;
        bar.ButtonPressedBackgroundColor = dark ? Windows.UI.Color.FromArgb(0x10, 0xFF, 0xFF, 0xFF) : Windows.UI.Color.FromArgb(0x0A, 0, 0, 0);
        bar.ButtonPressedForegroundColor = bar.ButtonForegroundColor;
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
    public void CloseForUpdate() => ExitApplication();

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
        if ((args.DidPositionChange || args.DidSizeChange) && sender.Presenter is OverlappedPresenter { State: OverlappedPresenterState.Restored })
        {
            _restoredBounds = new RectInt32(sender.Position.X, sender.Position.Y, sender.Size.Width, sender.Size.Height);
        }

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
        RememberPlacement();
        App.GetService<SettingsViewModel>().Flush();
        _settings.Save();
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

    /// <summary>
    /// A click on an empty area takes the focus away from a text or number box (and so commits what was typed),
    /// as in most applications. An invisible button holds the focus, and is a tab stop only while it has it.
    /// </summary>
    private void OnPointerMoved(object sender, PointerRoutedEventArgs e) => _pointer = e.GetCurrentPoint(Root).Position;

    private void OnBackgroundPressed(object sender, PointerRoutedEventArgs e)
    {
        _pointer = e.GetCurrentPoint(Root).Position;
        if (FocusManager.GetFocusedElement(Root.XamlRoot) is not (TextBox or PasswordBox) || IsOnControl(e.OriginalSource as DependencyObject))
        {
            return;
        }

        FocusSink.IsTabStop = true;
        if (FocusSink.Focus(FocusState.Pointer))
        {
            _focusSinkTakenAt = Environment.TickCount64;
        }
    }

    /// <summary>
    /// Right after the click, the scroll viewer of the page hands the focus to its first control (the Theme box in
    /// Settings, for example). Refuse that move, unless it goes to what the pointer is on.
    /// </summary>
    private void OnFocusSinkLosingFocus(UIElement sender, LosingFocusEventArgs args)
    {
        var justTaken = Environment.TickCount64 - _focusSinkTakenAt < FocusSinkGrace.TotalMilliseconds;
        if (justTaken && args.FocusState == FocusState.Pointer && !IsUnderPointer(args.NewFocusedElement))
        {
            args.TryCancel();
        }
    }

    /// <summary>A control takes the focus from a click before the click reaches this window, so compare positions.</summary>
    private bool IsUnderPointer(DependencyObject? element)
    {
        if (element is not FrameworkElement { XamlRoot: not null } target)
        {
            return false;
        }

        var bounds = target.TransformToVisual(Root).TransformBounds(new Windows.Foundation.Rect(0, 0, target.ActualWidth, target.ActualHeight));
        return bounds.Contains(_pointer);
    }

    /// <summary>
    /// Whether the click landed on something the user can interact with. Scroll viewers and pages only hold the
    /// content (a scroll viewer even passes the focus to its first control when its empty area is clicked).
    /// </summary>
    private static bool IsOnControl(DependencyObject? element)
    {
        for (; element is not null; element = VisualTreeHelper.GetParent(element))
        {
            if (element is Control { IsTabStop: true } and not (ScrollViewer or Page or Frame or NavigationView) || element is ListViewItem)
            {
                return true;
            }
        }

        return false;
    }

    private void OnFocusSinkLostFocus(object sender, RoutedEventArgs e) => FocusSink.IsTabStop = false;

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
