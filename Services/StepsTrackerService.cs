using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using NevDBClass.Data;
using NevDBClass.Models;
using NevApps.Classes;

namespace NevApps.Services;

/// <summary>
///     CRUD and search for saved step/run/bike sessions.
/// </summary>
internal class StepsTrackerService
{
    private readonly IDbContextFactory<SqLiteDbContext> _db;
    private readonly LoggerService _loggerService;
    private readonly StateService? _state;

    public StepsTrackerService(IDbContextFactory<SqLiteDbContext> dbFactory, LoggerService loggerService,
        StateService? stateService = null)
    {
        _db = dbFactory;
        _loggerService = loggerService;
        _state = stateService;
    }

    private void MarkDashboardDirty()
    {
        if (_state is not null)
            _state.DashboardReload = true;
    }

    public async Task<List<StepsTracker>> SearchSessionsAsync(string searchString)
    {
        try
        {
            using var db = await _db.CreateDbContextAsync();

            if (string.IsNullOrWhiteSpace(searchString))
                return await db.StepsTrackers
                    .AsNoTracking()
                    .OrderByDescending(e => e.StartDateTime)
                    .ThenByDescending(e => e.Id)
                    .Take(50)
                    .ToListAsync();

            var searchPattern = $"%{searchString}%";
            return await db.StepsTrackers
                .AsNoTracking()
                .Where(e => EF.Functions.Like(e.Start, searchPattern) ||
                            EF.Functions.Like(e.End, searchPattern) ||
                            EF.Functions.Like(e.Mode, searchPattern))
                .OrderByDescending(e => e.StartDateTime)
                .ThenByDescending(e => e.Id)
                .Take(50)
                .ToListAsync();
        }
        catch (Exception ex)
        {
            _loggerService.Log("Error in SearchSessionsAsync", ex, $"SearchString: {searchString}");
            throw;
        }
    }

    public async Task<List<StepsTracker>> GetAllSessionsAsync()
    {
        try
        {
            using var db = await _db.CreateDbContextAsync();
            return await db.StepsTrackers
                .AsNoTracking()
                .OrderByDescending(e => e.StartDateTime)
                .ThenByDescending(e => e.Id)
                .ToListAsync();
        }
        catch (Exception ex)
        {
            _loggerService.Log("Error in GetAllSessionsAsync", ex);
            throw;
        }
    }

    public async Task<int> AddSessionAsync(StepsTracker obj)
    {
        try
        {
            using var db = await _db.CreateDbContextAsync();
            db.StepsTrackers.Add(obj);
            await db.SaveChangesAsync();
            MarkDashboardDirty();
            return obj.Id;
        }
        catch (Exception ex)
        {
            _loggerService.Log("Error in AddSessionAsync", ex, JsonSerializer.Serialize(obj));
            throw;
        }
    }

    public async Task<int> UpdatePlacesAndModeAsync(int id, string start, string end, string mode)
    {
        try
        {
            using var db = await _db.CreateDbContextAsync();
            var row = await db.StepsTrackers.FindAsync(id);
            if (row == null)
                return 0;

            row.Start = start.Trim();
            row.End = end.Trim();
            row.Mode = string.IsNullOrWhiteSpace(mode) ? StepTrackerHelper.StepTrackerModes.Walk : mode.Trim();
            var n = await db.SaveChangesAsync();
            if (n > 0)
                MarkDashboardDirty();
            return n;
        }
        catch (Exception ex)
        {
            _loggerService.Log("Error in UpdatePlacesAndModeAsync", ex, $"Id: {id}");
            throw;
        }
    }

    public async Task<int> DeleteSessionAsync(int id)
    {
        try
        {
            using var db = await _db.CreateDbContextAsync();
            var row = await db.StepsTrackers.FindAsync(id);
            if (row == null)
                return 0;

            db.StepsTrackers.Remove(row);
            var n = await db.SaveChangesAsync();
            if (n > 0)
                MarkDashboardDirty();
            return n;
        }
        catch (Exception ex)
        {
            _loggerService.Log("Error in DeleteSessionAsync", ex, $"Id: {id}");
            throw;
        }
    }

    private static readonly SemaphoreSlim ResolveGate = new(1, 1);

    public async Task<int> ResolveSavedCoordinatesAsync()
    {
        if (!StepTrackerHelper.PlaceNames.HasInternet())
            return 0;

        if (!await ResolveGate.WaitAsync(0))
            return 0;

        try
        {
            using var db = await _db.CreateDbContextAsync();
            var rows = await db.StepsTrackers.ToListAsync();
            var pending = rows
                .Where(r => StepTrackerHelper.PlaceNames.TryParse(r.Start, out _, out _) ||
                            StepTrackerHelper.PlaceNames.TryParse(r.End, out _, out _))
                .ToList();
            if (pending.Count == 0)
                return 0;

            var cache = new Dictionary<string, string?>(StringComparer.Ordinal);
            var updated = 0;

            foreach (var row in pending)
            {
                var start = await ResolveFieldAsync(row.Start, cache);
                var end = await ResolveFieldAsync(row.End, cache);
                if (start == row.Start && end == row.End)
                    continue;

                var originalStart = row.Start;
                var originalEnd = row.End;
                row.Start = start;
                row.End = end;

                try
                {
                    updated += await db.SaveChangesAsync();
                }
                catch (DbUpdateException ex)
                {
                    row.Start = originalStart;
                    row.End = originalEnd;
                    db.Entry(row).State = EntityState.Unchanged;
                    _loggerService.Log("Error in ResolveSavedCoordinatesAsync", ex, $"Id: {row.Id}");
                }
            }

            return updated;
        }
        catch (Exception ex)
        {
            _loggerService.Log("Error in ResolveSavedCoordinatesAsync", ex);
            return 0;
        }
        finally
        {
            ResolveGate.Release();
        }
    }

    private static async Task<string> ResolveFieldAsync(string value, Dictionary<string, string?> cache)
    {
        if (!StepTrackerHelper.PlaceNames.TryParse(value, out var latitude, out var longitude))
            return value;

        if (!cache.TryGetValue(value, out var name))
        {
            name = await StepTrackerHelper.PlaceNames.LookupAsync(latitude, longitude);
            cache[value] = name;
        }

        return string.IsNullOrWhiteSpace(name) ? value : name;
    }

    public async Task<List<string>> GetStartLocationsAsync()
    {
        using var db = await _db.CreateDbContextAsync();
        return await db.StepsTrackers
            .AsNoTracking()
            .Select(e => e.Start)
            .Where(s => s != "")
            .Distinct()
            .OrderBy(s => s)
            .ToListAsync();
    }

    public async Task<List<string>> GetEndLocationsAsync()
    {
        using var db = await _db.CreateDbContextAsync();
        return await db.StepsTrackers
            .AsNoTracking()
            .Select(e => e.End)
            .Where(s => s != "")
            .Distinct()
            .OrderBy(s => s)
            .ToListAsync();
    }
}