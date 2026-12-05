using Microsoft.Extensions.Logging;
using NevApps.Classes;
using NevApps.Services;
using MudBlazor;
using MudBlazor.Services;

namespace NevApps;

public static class MauiProgram
{
    public static MauiApp CreateMauiApp()
    {
        StartupTimer.Mark("Starting CreateMauiApp");
        var builder = MauiApp.CreateBuilder();
        builder
            .UseMauiApp<App>()
            .ConfigureFonts(fonts => { fonts.AddFont("OpenSans-Regular.ttf", "OpenSansRegular"); });
        // Overlap SQLite model compilation and migration with the rest of host setup.
        var dbPath = Path.Combine(FileSystem.AppDataDirectory, Constants.DbName);
        StartupService.BeginDatabaseWarmup(dbPath);

        builder.Services.AddHttpClient();
        builder.Services.AddMauiBlazorWebView();
        builder.Services.AddMudServices(config =>
        {
            config.SnackbarConfiguration.PositionClass = Defaults.Classes.Position.TopCenter;
            config.SnackbarConfiguration.VisibleStateDuration = 3000;
            config.SnackbarConfiguration.ShowCloseIcon = true;
            config.SnackbarConfiguration.NewestOnTop = true;
        });

        StartupService.Configure(builder.Services, dbPath);

#if ANDROID
            builder.Services.AddSingleton<StepTrackerHelper.IStepTrackerService, StepTrackerService>();
#elif IOS
            builder.Services.AddSingleton<StepTrackerHelper.IStepTrackerService, Platforms.iOS.StepTrackerService>();
#endif
#if DEBUG
        builder.Services.AddBlazorWebViewDeveloperTools();
        builder.Logging.AddDebug();
#endif

        var app = builder.Build();
        var logger = app.Services.GetRequiredService<LoggerService>();
        AppDomain.CurrentDomain.UnhandledException += (sender, args) =>
        {
            var ex = args.ExceptionObject as Exception;
            if (ex != null) logger.Log("UNHANDLED AppDomain", ex);
        };
        TaskScheduler.UnobservedTaskException += (sender, args) =>
        {
            logger.Log("UNHANDLED Task Exception", args.Exception);
            args.SetObserved(); // prevents crash on some platforms
        };

#if ANDROID
            Android.Runtime.AndroidEnvironment.UnhandledExceptionRaiser += (sender, args) =>
            {
                logger.Log("UNHANDLED Android", args.Exception);
                args.Handled = true; // prevents immediate crash (Android allows this)
            };
#endif

#if IOS
            ObjCRuntime.Runtime.MarshalManagedException += (_, args) =>
        {
                args.ExceptionMode = ObjCRuntime.MarshalManagedExceptionMode.UnwindNativeCode;
        };
#endif

        _ = StartupService.WhenDatabaseReady().ContinueWith(task =>
        {
            var error = task.Exception?.GetBaseException() ?? StartupService.WarmupError;
            if (error != null)
                logger.Log("DB Migration Error", error);
        }, TaskScheduler.Default);

        StartupTimer.Mark("Leaving CreateMauiApp");
        return app;
    }
}

public static class StartupTimer
{
    public static readonly System.Diagnostics.Stopwatch Sw = System.Diagnostics.Stopwatch.StartNew();

    public static void Mark(string what)
    {
        var line = $"{Sw.ElapsedMilliseconds,6} ms  {what}  (thread {Environment.CurrentManagedThreadId})";
        System.Diagnostics.Debug.WriteLine($"[STARTUP] {line}");
#if ANDROID
    Android.Util.Log.Info("STARTUP", line);
#endif
    }
}
