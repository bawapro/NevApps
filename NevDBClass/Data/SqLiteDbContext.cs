using System.Globalization;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Design;
using NevDBClass.Models;

namespace NevDBClass.Data;

public class SqLiteDbContext : DbContext
{
    public DbSet<ExpenseTracker> ExpenseTrackers { get; set; } = null!;
    public DbSet<MileageTracker> MileageTrackers { get; set; } = null!;
    public DbSet<Setting> Settings { get; set; } = null!;
    public DbSet<Reminder> Reminders { get; set; } = null!;
    public DbSet<StepsTracker> StepsTrackers { get; set; } = null!;

    // Constructor that accepts DbContextOptions and passes them to the base DbContext constructor.
    public SqLiteDbContext(DbContextOptions<SqLiteDbContext> options) : base(options)
    {
    }

    // This method is used to configure the model (entities) and their relationships.
    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        // Configure DateOnly properties to be stored as TEXT in SQLite
        modelBuilder.Entity<ExpenseTracker>()
            .Property(x => x.Date)
            .HasConversion(
                v => v.ToString("yyyy-MM-dd"),
                v => DateOnly.Parse(v)
            )
            .HasColumnType("TEXT");

        modelBuilder.Entity<MileageTracker>()
            .Property(x => x.Date)
            .HasConversion(
                v => v.ToString("yyyy-MM-dd"),
                v => DateOnly.Parse(v)
            )
            .HasColumnType("TEXT");

        modelBuilder.Entity<Reminder>()
            .Property(x => x.Date)
            .HasConversion(
                v => v.ToString("yyyy-MM-dd"),
                v => DateOnly.Parse(v)
            )
            .HasColumnType("TEXT");

        //Create Unique Indexes to prevent duplicate entries
        modelBuilder.Entity<ExpenseTracker>()
            .HasIndex(m => new { m.Date, m.Category, m.Type, m.Place, m.Detail, m.Price, m.CurrencyCode })
            .IsUnique();

        modelBuilder.Entity<MileageTracker>()
            .HasIndex(m => new { m.Date, m.Vehicle, m.OdoStart, m.OdoEnd, m.Start, m.End })
            .IsUnique();

        modelBuilder.Entity<Reminder>()
            .Property(r => r.Type)
            .HasConversion<int>();
        modelBuilder.Entity<Reminder>()
            .HasIndex(m => new { m.Name, m.Type, m.Date })
            .IsUnique();

        modelBuilder.Entity<StepsTracker>()
            .Property(x => x.StartDateTime)
            .HasConversion(
                v => v.ToString("yyyy-MM-dd HH:mm:ss"),
                v => DateTime.ParseExact(v, "yyyy-MM-dd HH:mm:ss", CultureInfo.InvariantCulture))
            .HasColumnType("TEXT");

        modelBuilder.Entity<StepsTracker>()
            .Property(x => x.EndDateTime)
            .HasConversion(
                v => v.ToString("yyyy-MM-dd HH:mm:ss"),
                v => DateTime.ParseExact(v, "yyyy-MM-dd HH:mm:ss", CultureInfo.InvariantCulture))
            .HasColumnType("TEXT");

        modelBuilder.Entity<StepsTracker>()
            .HasIndex(m => new { m.StartDateTime, m.EndDateTime, m.Start, m.End, m.Steps, m.Distance, m.Mode })
            .IsUnique();
    }
}

//This factory is used by EF Core tools to create an instance of the DbContext at design time (e.g., when adding migrations).

public class SqLiteDbContextFactory : IDesignTimeDbContextFactory<SqLiteDbContext>
{
    // This method creates a new instance of SqLiteDbContext with the necessary options for design-time operations.
    public SqLiteDbContext CreateDbContext(string[] args)
    {
        var optionsBuilder = new DbContextOptionsBuilder<SqLiteDbContext>();

        // Temporary DB path – only used for generating migrations (never in your app)
        var tempPath = Path.Combine(Path.GetTempPath(), "nev_migration_temp.db3");
        optionsBuilder.UseSqlite($"Filename={tempPath}");

        // Optional: Enable sensitive data logging for verbose output
        // optionsBuilder.EnableSensitiveDataLogging();

        return new SqLiteDbContext(optionsBuilder.Options);
    }
}
//run this command in the terminal window in the root folder > dotnet ef migrations add First --project NevDBClass
//to undo the above action > dotnet ef migrations remove --project NevDBClass
//for updating the db with new changes(run when no .Migrate() in app) > dotnet ef database update --project NevDBClass
//dotnet ef migrations add Reminder --project NevDBClass --framework net10.0
//dotnet ef migrations add ExpenseCurrencyCode --project NevDBClass --framework net10.0
//dotnet ef migrations add StepsTracker --project NevDBClass --framework net10.0