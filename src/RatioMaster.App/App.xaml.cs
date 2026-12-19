using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using System.Reflection;
using Microsoft.UI.Dispatching;
using RatioMaster.Core.Clients;
using RatioMaster.Core.Updates;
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
        {
            CrashLog.Write("ui", e.Exception);
            Services.GetRequiredService<ILogger<App>>().LogCritical(e.Exception, "Unhandled exception");
        };
        AppDomain.CurrentDomain.UnhandledException += (_, e) =>
        {
            if (e.ExceptionObject is Exception exception)
            {
                CrashLog.Write("domain", exception);
            }
        };
        TaskScheduler.UnobservedTaskException += (_, e) => CrashLog.Write("task", e.Exception);
    }

    public static new App Current => (App)Application.Current;

    private SingleInstanceGuard? _instance;

    public static MainWindow MainWindow { get; private set; } = null!;

    public IServiceProvider Services { get; }

    public static T GetService<T>()
        where T : notnull => Current.Services.GetRequiredService<T>();

    protected override void OnLaunched(LaunchActivatedEventArgs args)
    {
        if (UpdateApplier.RunFromCommandLine(Environment.GetCommandLineArgs()))
        {
            Environment.Exit(0);
        }

        _instance = new SingleInstanceGuard("RatioMaster");
        if (!_instance.IsFirstInstance)
        {
            _instance.SignalFirstInstance();
            Environment.Exit(0);
        }

        MainWindow = new MainWindow(GetService<ISettingsService>());
        _instance.ActivationRequested += () => MainWindow.DispatcherQueue.TryEnqueue(MainWindow.Restore);
        MainWindow.Activate();
        if (StartupRegistration.StartedMinimized(Environment.GetCommandLineArgs()))
        {
            MainWindow.StartHidden();
        }

        UpdateApplier.ConfirmStarted();
        GetService<TorrentsViewModel>().ResumeRunning();
        _ = Task.Run(UpdateApplier.CleanUpAsync);
        _ = GetService<UpdateViewModel>().CheckOnStartupAsync();

        GetService<ILogger<App>>().LogInformation(
            "RatioMaster started with {Count} emulated clients", GetService<ClientCatalog>().Profiles.Count);
    }

    private static readonly HttpClient UpdateHttpClient = new() { Timeout = Timeout.InfiniteTimeSpan };

    private static UpdateOptions CreateUpdateOptions()
    {
        var informational = typeof(App).Assembly.GetCustomAttribute<AssemblyInformationalVersionAttribute>()?.InformationalVersion;
        var current = SemanticVersion.TryParse(informational, out var parsed) ? parsed : SemanticVersion.Parse("0.0.0");
        var options = new UpdateOptions("tbavard", "RatioMaster.NET", current, UpdateEnvironment.InstallDirectory, UpdateApplier.StagingRoot);

#if DEBUG
        // Test hooks, compiled in debug builds only: point the updater to a local server and pretend to run another version.
        if (Environment.GetEnvironmentVariable("RATIOMASTER_UPDATE_API") is { Length: > 0 } api && Uri.TryCreate(api, UriKind.Absolute, out var apiBase))
        {
            options = options with { ApiBase = apiBase, IsAllowedDownload = _ => true };
        }

        if (SemanticVersion.TryParse(Environment.GetEnvironmentVariable("RATIOMASTER_UPDATE_VERSION"), out var pretended))
        {
            options = options with { CurrentVersion = pretended };
        }
#endif

        return options;
    }

    private static ServiceProvider ConfigureServices()
    {
        var services = new ServiceCollection();

        var logStore = new InMemoryLogStore(DispatcherQueue.GetForCurrentThread());
        services.AddSingleton(logStore);
        services.AddLogging(builder => builder
            .SetMinimumLevel(LogLevel.Information)
            .AddProvider(new InMemoryLoggerProvider(logStore)));

        services.AddSingleton(provider => ClientCatalogLoader.Load(provider.GetRequiredService<ILogger<ClientCatalog>>()));
        services.AddSingleton<ISettingsService>(provider =>
            new SettingsService(provider.GetRequiredService<ILogger<SettingsService>>()));
        services.AddSingleton<IDialogService, DialogService>();
        services.AddSingleton<TorrentLibrary>();
        services.AddSingleton<ISessionFactory, SessionFactory>();
        services.AddSingleton<IClientMemoryReader, ClientMemoryReader>();

        services.AddSingleton(CreateUpdateOptions());
        services.AddSingleton(_ => new UpdateService(
            _.GetRequiredService<ISettingsService>(),
            UpdateHttpClient,
            _.GetRequiredService<UpdateOptions>(),
            _.GetRequiredService<ILogger<UpdateService>>()));
        services.AddSingleton<UpdateViewModel>();
        services.AddSingleton<TorrentsViewModel>();
        services.AddSingleton<LogViewModel>();
        services.AddSingleton<SettingsViewModel>();

        return services.BuildServiceProvider();
    }
}
