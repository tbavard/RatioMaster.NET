using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.UI.Dispatching;
using RatioMaster.Core.Clients;
using RatioMaster.Services;
using RatioMaster.ViewModels;

namespace RatioMaster;

public partial class App : Application
{
    public App()
    {
        InitializeComponent();
        Services = ConfigureServices();
        UnhandledException += (_, e) =>
            Services.GetRequiredService<ILogger<App>>().LogCritical(e.Exception, "Unhandled exception");
    }

    public static new App Current => (App)Application.Current;

    public static MainWindow MainWindow { get; private set; } = null!;

    public IServiceProvider Services { get; }

    public static T GetService<T>()
        where T : notnull => Current.Services.GetRequiredService<T>();

    protected override void OnLaunched(LaunchActivatedEventArgs args)
    {
        MainWindow = new MainWindow(GetService<ISettingsService>());
        MainWindow.Activate();

        GetService<ILogger<App>>().LogInformation(
            "RatioMaster started with {Count} emulated clients", GetService<ClientCatalog>().Profiles.Count);
    }

    private static ServiceProvider ConfigureServices()
    {
        var services = new ServiceCollection();

        var logStore = new InMemoryLogStore(DispatcherQueue.GetForCurrentThread());
        services.AddSingleton(logStore);
        services.AddLogging(builder => builder
            .SetMinimumLevel(LogLevel.Information)
            .AddProvider(new InMemoryLoggerProvider(logStore)));

        services.AddSingleton(_ => ClientCatalog.LoadDefault());
        services.AddSingleton<ISettingsService>(provider =>
            new SettingsService(provider.GetRequiredService<ILogger<SettingsService>>()));
        services.AddSingleton<IDialogService, DialogService>();
        services.AddSingleton<TorrentLibrary>();
        services.AddSingleton<ISessionFactory, SessionFactory>();
        services.AddSingleton<IClientMemoryReader, ClientMemoryReader>();

        services.AddSingleton<TorrentsViewModel>();
        services.AddSingleton<LogViewModel>();
        services.AddSingleton<SettingsViewModel>();

        return services.BuildServiceProvider();
    }
}
