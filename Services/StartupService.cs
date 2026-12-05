using Microsoft.EntityFrameworkCore;
using NevDBClass.Data;
using Plugin.Maui.OCR;

namespace NevApps.Services;

/// <summary>
///     Defers work that the first screen does not need.
///     Database migration starts on a background thread during <see cref="MauiProgram.CreateMauiApp"/>,
///     and OCR is created the first time a receipt scan asks for it.
/// </summary>
public static class StartupService
{
    private static readonly Lazy<IOcrService> Ocr = new(CreateOcr);
    private static Task _databaseReady = Task.CompletedTask;

    public static Exception? WarmupError { get; private set; }

    /// <summary>
    ///     Starts model compilation and migration without waiting.
    ///     Call this before MudBlazor and Blazor registration so that work overlaps them.
    /// </summary>
    public static void BeginDatabaseWarmup(string dbPath)
    {
        _databaseReady = Task.Run(() => Migrate(dbPath));
    }

    public static Task WhenDatabaseReady() => _databaseReady;

    public static void Configure(IServiceCollection services, string dbPath)
    {
        services.AddDbContextFactory<SqLiteDbContext>(options => UseSqlite(options, dbPath));
        // Last IDbContextFactory registration wins. Queries wait until warmup releases the file.
        services.AddSingleton<IDbContextFactory<SqLiteDbContext>>(sp =>
            new StartupDbContextFactory(sp.GetRequiredService<DbContextOptions<SqLiteDbContext>>()));

        // One instance for the process. These hold app-wide state or a native resource.
        services.AddSingleton<LoggerService>();
        services.AddSingleton<StateService>();
        services.AddSingleton<BackupRestoreService>();
        services.AddSingleton<IOcrService>(_ => Ocr.Value);

        // One instance per Blazor WebView. Stateless apart from their dependencies.
        services.AddScoped<SettingsService>();
        services.AddScoped<ExpenseTrackerService>();
        services.AddScoped<MileageTrackerService>();
        services.AddScoped<StepsTrackerService>();
        services.AddScoped<ReminderService>();
        services.AddScoped<NevAPIService>();
        services.AddScoped<ReceiptService>();
#if DEBUG
        services.AddSingleton<IReceiptScanService, ReceiptScanService>();
#endif
    }

    private static void Migrate(string dbPath)
    {
        try
        {
            var options = new DbContextOptionsBuilder<SqLiteDbContext>();
            UseSqlite(options, dbPath);
            using var db = new SqLiteDbContext(options.Options);
            db.Database.Migrate();
        }
        catch (Exception ex)
        {
            WarmupError = ex;
        }
    }

    private static void UseSqlite(DbContextOptionsBuilder options, string dbPath)
    {
        options.UseSqlite($"Filename={dbPath}", sqlite => sqlite.MigrationsAssembly("NevDBClass"));
    }

    private static IOcrService CreateOcr() => OcrPlugin.Default;

    private sealed class StartupDbContextFactory(DbContextOptions<SqLiteDbContext> options)
        : IDbContextFactory<SqLiteDbContext>
    {
        public SqLiteDbContext CreateDbContext()
        {
            WhenDatabaseReady().GetAwaiter().GetResult();
            return new SqLiteDbContext(options);
        }

        public async Task<SqLiteDbContext> CreateDbContextAsync(CancellationToken cancellationToken = default)
        {
            await WhenDatabaseReady().WaitAsync(cancellationToken);
            return new SqLiteDbContext(options);
        }
    }
}
