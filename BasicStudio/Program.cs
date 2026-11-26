namespace Browser;

internal static class Program
{
    private static MdiMainForm? _main;

    [STAThread]
    private static void Main(string[] args)
    {
        string dataDirectory = GetApplicationDataDirectory(Environment.SpecialFolder.LocalApplicationData);
        string logDirectory = Path.Combine(dataDirectory, "Logs");
        Directory.CreateDirectory(logDirectory);
        string logFilePath = Path.Combine(logDirectory, $"katjecompiler-{DateTimeOffset.UtcNow:yyyyMMdd-HHmmssfff}.log");
        var logs = new ApplicationLogBuffer(200);
        Log.Logger = new LoggerConfiguration().MinimumLevel.Debug().WriteTo.Sink(logs)
            .WriteTo.File(logFilePath, shared: true)
            .CreateLogger();
        Log.Information("KatjeCompiler logging initialized; session log file is {LogFilePath}", logFilePath);
        ApplicationConfiguration.Initialize();
        Application.SetDefaultFont(new Font("Segoe UI", 9.5F));
        Application.SetUnhandledExceptionMode(UnhandledExceptionMode.CatchException);
        var services = new ServiceCollection();
        services.AddKatjeSharedDocuments();
        services.AddSingleton(logs);
        services.AddSingleton<AiProviderVaultService>();
        services.AddSingleton<AiTaskQueueService>();
        services.AddSingleton(provider => new BrowserSessionService(Path.Combine(dataDirectory, "Browser")));
        services.AddSingleton<HttpClient>(_ => new() { Timeout = TimeSpan.FromSeconds(45) });
        services.AddSingleton(provider => new AiModelCatalogService(provider.GetRequiredService<HttpClient>(),
            provider.GetRequiredService<AiProviderVaultService>()));
        services.AddSingleton(provider => new WindowLayoutService(Path.Combine(dataDirectory, "window-layout.json")));
        services.AddTransient<MdiMainForm>();
        using ServiceProvider provider = services.BuildServiceProvider();
        try
        {
            _main = provider.GetRequiredService<MdiMainForm>();
            Application.ThreadException += (_, eventArgs) => _main?.ReportUnhandledException("Unhandled user-interface action", eventArgs.Exception);
            AppDomain.CurrentDomain.UnhandledException += (_, eventArgs) =>
            {
                Exception exception = eventArgs.ExceptionObject as Exception ?? new InvalidOperationException("An unhandled background error occurred.");
                Log.Fatal(exception, "KatjeCompiler encountered an unhandled non-UI exception; terminating: {IsTerminating}", eventArgs.IsTerminating);
                _main?.ReportUnhandledException("Unhandled background operation", exception);
            };
            TaskScheduler.UnobservedTaskException += (_, eventArgs) =>
            {
                Log.Error(eventArgs.Exception, "KatjeCompiler encountered an unobserved task exception");
                eventArgs.SetObserved();
                _main?.ReportUnhandledException("Unobserved background task", eventArgs.Exception);
            };
            Log.Information("KatjeCompiler started; data directory is {DataDirectory}", dataDirectory);
            Application.Run(_main);
        }
        finally
        {
            Log.Information("KatjeCompiler stopped");
            provider.GetRequiredService<BrowserSessionService>().DisposeAsync().AsTask().GetAwaiter().GetResult();
            provider.GetRequiredService<AiTaskQueueService>().Dispose();
            Log.CloseAndFlush();
            _main = null;
        }
    }

    internal static string GetApplicationDataDirectory(Environment.SpecialFolder folder)
    {
        string parent = Environment.GetFolderPath(folder);
        string currentPath = Path.Combine(parent, "Katje", "KatjeCompiler");
        string legacyPath = Path.Combine(parent, "Katje", "RetroBASIC");
        if (!Directory.Exists(currentPath) && Directory.Exists(legacyPath))
        {
            try { Directory.Move(legacyPath, currentPath); }
            catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
            {
                Log.Warning(exception, "Could not migrate legacy application data directory; continuing to use it");
                return legacyPath;
            }
        }
        return currentPath;
    }
}
