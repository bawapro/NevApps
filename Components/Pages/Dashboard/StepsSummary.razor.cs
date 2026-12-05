namespace NevApps.Components.Pages.Dashboard;

using System.Globalization;
using Classes;
using Models;
using MudBlazor;
using NevDBClass.Models;

public partial class StepsSummary
{
    private bool isImperial;
    private List<WeekRow> weeks = [];
    private IEnumerable<ChartEntry> chartEntries = [];
    private readonly HashSet<DateTime> _openWeeks = [];

    private string DistanceUnit => isImperial ? "MI" : "KM";

    protected override async Task OnInitializedAsync()
    {
        try
        {
            var settings = await SettingsService.GetSettingsAsync();
            var country = settings.FirstOrDefault(x => x.SettingKey == "country")?.SettingValue ?? "";
            isImperial = country.Equals("united states", StringComparison.OrdinalIgnoreCase);
            var cultureCode = SettingsService.GetCultureCode(country);
            var firstDay = string.IsNullOrWhiteSpace(cultureCode)
                ? DayOfWeek.Monday
                : new CultureInfo(cultureCode).DateTimeFormat.FirstDayOfWeek;
            var sessions = await StepsTrackerService.GetAllSessionsAsync();
            weeks = BuildWeeks(sessions, firstDay);
            chartEntries = sessions.Select(session =>
            {
                var values = new Dictionary<string, decimal>
                {
                    [DashboardCharts.Distance] = isImperial ? session.Distance * Constants.Conversions.KmToMiles
                        : session.Distance
                };
                if (IsWalk(session.Mode))
                    values[DashboardCharts.Steps] = session.Steps;

                return new ChartEntry("Activity", DateOnly.FromDateTime(session.StartDateTime),
                    $"{session.Mode} · {session.Start} → {session.End}", null,
                    new Dictionary<string, string?>
                    {
                        ["Mode"] = session.Mode, ["Start"] = session.Start, ["Destination"] = session.End
                    }, values);
            });
        }
        catch (Exception ex)
        {
            LoggerService.Log($"OnInitializedAsync - {GetType().FullName}", ex);
            Snackbar.Add(Constants.OnLoadErrorMessage, Severity.Error);
        }
    }

    private bool IsOpen(WeekRow week)
    {
        return _openWeeks.Contains(week.Start);
    }

    private void Toggle(WeekRow week)
    {
        if (!_openWeeks.Add(week.Start))
            _openWeeks.Remove(week.Start);
    }

    private static string WeekCaption(WeekRow week)
    {
        return week.Steps > 0 ? $"{week.Steps:N0} steps" : string.Empty;
    }

    private static bool IsBikeOnly(DayRow day) =>
        day.HasBike && day.Steps == 0 && Math.Abs(day.DistanceKm - day.BikeKm) < 0.000001;

    private List<WeekRow> BuildWeeks(IEnumerable<StepsTracker> sessions, DayOfWeek firstDay)
    {
        return sessions
            .GroupBy(session => StartOfWeek(session.StartDateTime, firstDay))
            .Select(group =>
            {
                var start = group.Key;
                var end = start.AddDays(6);
                var days = Enumerable.Range(0, 7)
                    .Select(offset => BuildDay(start.AddDays(offset), group))
                    .Where(day => day.Steps > 0 || day.HasBike || day.HasDistance)
                    .ToList();
                var steps = days.Sum(day => day.Steps);
                var bikeKm = days.Sum(day => day.BikeKm);
                var runKm = days.Sum(day => day.RunKm);
                var distanceKm = days.Sum(day => day.DistanceKm);
                return new WeekRow(
                    start,
                    FormatWeek(start, end),
                    steps,
                    FormatDistance(bikeKm),
                    FormatDistance(distanceKm),
                    bikeKm > 0 && FormatDistance(bikeKm) != "0.00",
                    distanceKm > 0 && FormatDistance(distanceKm) != "0.00",
                    days)
                {
                    Run = FormatDistance(runKm),
                    HasRun = runKm > 0 && FormatDistance(runKm) != "0.00"
                };
            })
            .Where(week => week.Steps > 0 || week.HasBike || week.HasDistance)
            .OrderByDescending(week => week.Start)
            .ToList();
    }

    private DayRow BuildDay(DateTime date, IEnumerable<StepsTracker> sessions)
    {
        var rows = sessions.Where(session => session.StartDateTime.Date == date.Date).ToList();
        var steps = rows.Where(session => IsWalk(session.Mode)).Sum(session => session.Steps);
        var bikeKm = (double)rows.Where(session => StepTrackerHelper.StepTrackerModes.IsBike(session.Mode))
            .Sum(session => session.Distance);
        var runKm = (double)rows.Where(session => string.Equals(session.Mode, StepTrackerHelper.StepTrackerModes.Run,
                StringComparison.OrdinalIgnoreCase)).Sum(session => session.Distance);
        var distanceKm = (double)rows.Sum(session => session.Distance);
        return new DayRow(
            date.ToString("ddd, MMM d"),
            steps,
            FormatDistance(bikeKm),
            FormatDistance(distanceKm),
            bikeKm,
            distanceKm,
            bikeKm > 0 && FormatDistance(bikeKm) != "0.00",
            distanceKm > 0 && FormatDistance(distanceKm) != "0.00")
        {
            RunKm = runKm,
            Run = FormatDistance(runKm),
            HasRun = runKm > 0 && FormatDistance(runKm) != "0.00",
            IsRunOnly = rows.Count > 0 && rows.All(session =>
                string.Equals(session.Mode, StepTrackerHelper.StepTrackerModes.Run, StringComparison.OrdinalIgnoreCase))
        };
    }

    private static bool IsWalk(string? mode) =>
        string.Equals(mode, StepTrackerHelper.StepTrackerModes.Walk, StringComparison.OrdinalIgnoreCase);

    private string FormatDistance(double km)
    {
        var value = isImperial ? km * (double)Constants.Conversions.KmToMiles : km;
        return value.ToString("F2");
    }

    private static DateTime StartOfWeek(DateTime date, DayOfWeek firstDay)
    {
        var diff = (7 + (date.DayOfWeek - firstDay)) % 7;
        return date.Date.AddDays(-diff);
    }

    private static string FormatWeek(DateTime start, DateTime end)
    {
        if (start.Year != end.Year)
            return $"{start:MMM d, yyyy} – {end:MMM d, yyyy}";
        if (start.Month != end.Month)
            return $"{start:MMM d} – {end:MMM d}";
        return $"{start:MMM d} – {end:%d}";
    }

    private sealed record WeekRow(
        DateTime Start,
        string Range,
        int Steps,
        string Bike,
        string Distance,
        bool HasBike,
        bool HasDistance,
        List<DayRow> Days)
    {
        public string Run { get; init; } = "";
        public bool HasRun { get; init; }
    }

    private sealed record DayRow(
        string Label,
        int Steps,
        string Bike,
        string Distance,
        double BikeKm,
        double DistanceKm,
        bool HasBike,
        bool HasDistance)
    {
        public double RunKm { get; init; }
        public string Run { get; init; } = "";
        public bool HasRun { get; init; }
        public bool IsRunOnly { get; init; }
    }
}
