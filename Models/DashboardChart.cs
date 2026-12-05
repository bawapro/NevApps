namespace NevApps.Models;

public enum DashboardChartType
{
    Bar,
    Doughnut,
    Line,
    HorizontalBar,
    Area,
    Scatter,
    Pie,
    GroupedBar
}

public enum DashboardChartPeriod
{
    All,
    Month,
    Year
}

public sealed record DashboardChartOptions(DashboardChartType Type, string GroupBy, string? DrillBy, string Measure)
{
    public string? ThenBy { get; init; }
    public DashboardChartType? DrillType { get; init; }
    public DashboardChartType? ThenType { get; init; }
    public IReadOnlyList<ChartBranchStyle> BranchStyles { get; init; } = [];

    [System.Text.Json.Serialization.JsonIgnore]
    public IEnumerable<ChartBreakdown> Breakdowns
    {
        get
        {
            if (DrillBy is { } first)
                yield return new(first, DrillType);
            if (ThenBy is { } second)
                yield return new(second, ThenType);
        }
    }

    public DashboardChartOptions WithBreakdowns(IReadOnlyList<ChartBreakdown> levels)
    {
        var first = levels.FirstOrDefault();
        var second = levels.Skip(1).FirstOrDefault();
        return this with { DrillBy = first?.Field, DrillType = first?.Type, ThenBy = second?.Field, ThenType = second?.Type };
    }

    public DashboardChartType BreakdownType(ChartBreakdown level) =>
        level.Type is { } type && Enum.IsDefined(type) && type != DashboardChartType.GroupedBar
            ? type
            : Type == DashboardChartType.HorizontalBar ? DashboardChartType.HorizontalBar : DashboardChartType.Bar;

    public DashboardChartType BreakdownType(ChartBreakdown level, string[] parentFields, string[] parentValues) =>
        FindBranchStyle(level, parentFields, parentValues)?.Type ?? BreakdownType(level);

    public ChartBranchStyle? FindBranchStyle(ChartBreakdown level, string[] parentFields, string[] parentValues) =>
        BranchStyles.LastOrDefault(style => style.Matches(level.Field, parentFields, parentValues) &&
            Enum.IsDefined(style.Type) && style.Type != DashboardChartType.GroupedBar);

    [System.Text.Json.Serialization.JsonIgnore]
    public IEnumerable<string> DrillFields => Breakdowns.Select(level => level.Field);
}

public sealed record ChartBreakdown(string Field, DashboardChartType? Type);

public sealed record ChartBranchStyle(string Field, string[] ParentFields, string[] ParentValues, DashboardChartType Type)
{
    public bool Matches(string field, string[] parentFields, string[] parentValues) =>
        Field == field && ParentFields.SequenceEqual(parentFields) &&
        ParentValues.SequenceEqual(parentValues, StringComparer.OrdinalIgnoreCase);
}

public sealed record ChartGroupValues(string Chart, DateOnly Date, IReadOnlyDictionary<string, string?> Fields);

public sealed record ChartPreferences(bool Enabled, Dictionary<string, DashboardChartOptions> Charts)
{
    public bool OpenByDefault { get; init; } = true;
    public bool HorizontalExpenseDefaultsApplied { get; init; }
    public bool CustomChartsEnabled { get; init; }
    public CustomChartOptions? CustomChart { get; init; }
}

public sealed record CustomChartOptions(string Field = "", string Value = "",
    DashboardChartType Type = DashboardChartType.Bar, string Measure = DashboardCharts.Distance)
{
    public IReadOnlyList<string>? Values { get; init; }

    [System.Text.Json.Serialization.JsonIgnore]
    public IReadOnlyList<string> SelectedValues => Values ?? (string.IsNullOrEmpty(Value) ? [] : [Value]);
}

public sealed record ChartDefinition(string Name, string[] Fields, string[] Measures, DashboardChartOptions Default,
    bool DefaultAllCurrencies = false)
{
    public IReadOnlyDictionary<string, MeasureOptions>? MeasureSettings { get; init; }

    public string[] FieldsFor(string measure) => MeasureSettings?.GetValueOrDefault(measure)?.Fields ?? Fields;
    public DashboardChartOptions DefaultFor(string measure) =>
        MeasureSettings?.GetValueOrDefault(measure)?.Default ?? Default with { Measure = measure };

    public string SettingsKey(string measure) => MeasureSettings == null ? Name : $"{Name}:{measure}";
}

public sealed record MeasureOptions(string[] Fields, DashboardChartOptions Default);

public sealed record ChartTracker(string Key, string Name, ChartDefinition[] Charts);

public sealed record ChartEntry(string Chart, DateOnly Date, string Description, string? Currency,
    IReadOnlyDictionary<string, string?> Fields, IReadOnlyDictionary<string, decimal> Values);

public sealed record ChartGroup(string Label, decimal Total, IReadOnlyList<ChartEntry> Entries)
{
    public string Key { get; init; } = Label;
    public decimal? SupportingDistance { get; init; }
    public DateOnly? ClusterDate { get; init; }
}

public static class DashboardCharts
{
    public const string Universal = "Universal";
    public const string Month = "Month";
    public const string Year = "Year";
    public const string Day = "Day";
    public const string Amount = "Amount";
    public const string Distance = "Distance";
    public const string Steps = "Steps";
    public const string FuelEconomy = "Fuel Economy";
    public const string EvEfficiency = "EV Efficiency";
    public const string FuelCost = "Fuel Cost";
    public const string ChargingCost = "Charging Cost";
    public const string FuelFilled = "Fuel Filled";
    public const string EnergyCharged = "Energy Charged";
    public const string FuelPrice = "Fuel Price";
    public const string ChargingPrice = "Price per kWh";
    public const string Vehicle = "Vehicle";
    public const string GasStation = "Gas Station";
    public const string FuelType = "Fuel Type";
    public const string ChargingStation = "Charging Station";
    public const string ChargeType = "Charge Type";
    internal const string FillDistance = "Fill Distance";

    public static readonly ChartTracker Expenses = new("expenses", "Expense Summary",
    [
        new("Expenses", ["Category", "Type", "Place", "Detail", Month], [Amount],
            new(DashboardChartType.HorizontalBar, "Category", "Type", Amount)),
        new("Income", [Universal, "Type", "Place", "Detail", Month], [Amount],
            new(DashboardChartType.HorizontalBar, Universal, null, Amount), DefaultAllCurrencies: true)
    ]);

    public static readonly ChartTracker Mileage = new("mileage", "Mileage Summary",
    [
        new("Mileage", [Vehicle, "Start", "Destination", Month],
            [FuelEconomy, FuelCost, Distance, EvEfficiency, ChargingCost],
            new(DashboardChartType.Bar, Vehicle, GasStation, FuelEconomy) { ThenBy = FuelType })
        {
            MeasureSettings = new Dictionary<string, MeasureOptions>
            {
                [FuelEconomy] = FillOptions(FuelEconomy, GasStation, FuelType),
                [FuelCost] = FillOptions(FuelCost, GasStation, FuelType),
                [Distance] = new([Vehicle, "Start", "Destination", Month],
                    new(DashboardChartType.Bar, Vehicle, Month, Distance)),
                [EvEfficiency] = FillOptions(EvEfficiency, ChargingStation, ChargeType),
                [ChargingCost] = FillOptions(ChargingCost, ChargingStation, ChargeType)
            }
        }
    ]);

    public static readonly ChartTracker Activity = new("steps", "Step Tracker",
    [
        new("Activity", ["Mode", "Start", "Destination", Month], [Steps, Distance],
            new(DashboardChartType.Bar, "Mode", null, Distance))
    ]);

    public static IReadOnlyList<ChartTracker> Trackers { get; } = [Expenses, Mileage, Activity];

    public static string SettingKey(ChartTracker tracker) => $"dashboard-charts:{tracker.Key}";

    public static ChartPreferences ReadForTracker(ChartTracker tracker, string? json)
    {
        var saved = Read(json);
        if (tracker != Expenses || saved.HorizontalExpenseDefaultsApplied)
            return saved;

        var charts = new Dictionary<string, DashboardChartOptions>(saved.Charts);
        foreach (var definition in Expenses.Charts)
        {
            var oldDefault = definition.DefaultAllCurrencies ? DashboardChartType.Doughnut : DashboardChartType.Bar;
            if (charts.TryGetValue(definition.Name, out var options) && options?.Type == oldDefault)
                charts[definition.Name] = options with { Type = DashboardChartType.HorizontalBar };
        }

        return saved with { Charts = charts, HorizontalExpenseDefaultsApplied = true };
    }

    public static ChartPreferences Read(string? json)
    {
        if (!string.IsNullOrEmpty(json))
        {
            try
            {
                if (System.Text.Json.JsonSerializer.Deserialize<ChartPreferences>(json) is { Charts: not null } saved)
                    return saved;
            }
            catch (System.Text.Json.JsonException)
            {
                // Old or malformed settings use the tracker defaults.
            }
        }

        return new(false, []);
    }

    private static MeasureOptions FillOptions(string measure, string station, string type) =>
        new([Vehicle, station, type, Month],
            new(DashboardChartType.Bar, Vehicle, station, measure) { ThenBy = type });

    public static bool IsMonetary(string measure) => measure is Amount or FuelCost or ChargingCost or FuelPrice or ChargingPrice;

    public static IReadOnlyList<string> CustomMileageMeasures { get; } =
        [Distance, FuelFilled, FuelCost, FuelPrice, FuelEconomy, EnergyCharged, ChargingCost, ChargingPrice, EvEfficiency];

    public static IEnumerable<string> CustomFields(ChartTracker tracker) => tracker.Charts
        .SelectMany(chart => chart.Measures.SelectMany(chart.FieldsFor))
        .Where(field => field is not (Universal or Month))
        .Distinct();

    public static IReadOnlyList<string> GetMileageMeasures(bool hasGas, bool hasEv)
    {
        var measures = new List<string>();
        if (hasGas)
            measures.AddRange([FuelEconomy, FuelCost]);
        if (hasEv)
            measures.AddRange([EvEfficiency, ChargingCost]);
        if (hasGas || hasEv)
            measures.Add(Distance);
        return measures;
    }

    public static bool IsEfficiency(string measure) => measure is FuelEconomy or EvEfficiency;

    public static DashboardChartOptions OptionsFor(ChartPreferences preferences, ChartDefinition definition,
        string? measure = null)
    {
        preferences.Charts.TryGetValue(definition.Name, out var selected);
        measure ??= selected?.Measure;
        if (measure == null || !definition.Measures.Contains(measure))
            measure = definition.Default.Measure;

        var defaults = definition.DefaultFor(measure);
        var saved = preferences.Charts.GetValueOrDefault(definition.SettingsKey(measure));
        if (saved == null && selected?.Measure == measure)
            saved = selected;
        if (selected?.Type == DashboardChartType.GroupedBar && Mileage.Charts.Contains(definition))
            return Normalize(definition, (saved ?? defaults) with { Measure = measure, Type = DashboardChartType.GroupedBar });
        return saved == null ? defaults : Normalize(definition, saved with { Measure = measure });
    }

    public static DashboardChartOptions Normalize(ChartDefinition definition, DashboardChartOptions options)
    {
        var fields = definition.FieldsFor(options.Measure);
        var group = fields.Contains(options.GroupBy) ? options.GroupBy : definition.DefaultFor(options.Measure).GroupBy;
        var drill = options.Breakdowns
            .Where(level => level.Field != group && level.Field != Universal && fields.Contains(level.Field))
            .DistinctBy(level => level.Field).Take(2)
            .Select(level => level.Type is { } type && !Enum.IsDefined(type)
                ? level with { Type = null }
                : level).ToList();
        return options.WithBreakdowns(drill) with
        {
            Type = Enum.IsDefined(options.Type) &&
                (options.Type != DashboardChartType.GroupedBar || Mileage.Charts.Contains(definition))
                ? options.Type : DashboardChartType.Bar,
            GroupBy = group
        };
    }

    public static IEnumerable<ChartEntry> ForPeriod(IEnumerable<ChartEntry> entries,
        DashboardChartPeriod period, DateOnly today) => period switch
    {
        DashboardChartPeriod.Month => entries.Where(entry => entry.Date.Year == today.Year &&
            entry.Date.Month == today.Month),
        DashboardChartPeriod.Year => entries.Where(entry => entry.Date.Year == today.Year),
        _ => entries
    };

    public static IReadOnlyList<string> CurrenciesFor(IEnumerable<ChartEntry> entries,
        ChartDefinition definition, DashboardChartOptions options, string homeCurrency)
    {
        if (!IsMonetary(options.Measure))
            return [];

        return entries.Where(entry => entry.Chart == definition.Name && entry.Values.ContainsKey(options.Measure))
            .Select(entry => entry.Currency)
            .OfType<string>()
            .Where(code => !string.IsNullOrWhiteSpace(code))
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .OrderByDescending(code => string.Equals(code, homeCurrency, StringComparison.OrdinalIgnoreCase))
            .ThenBy(code => code, StringComparer.OrdinalIgnoreCase)
            .ToList();
    }

    public static IReadOnlyList<ChartGroup> BuildGroups(IEnumerable<ChartEntry> entries,
        ChartDefinition definition, DashboardChartOptions options, string currency)
    {
        var matching = entries.Where(entry => entry.Chart == definition.Name && entry.Values.ContainsKey(options.Measure) &&
            (!IsMonetary(options.Measure) || string.Equals(entry.Currency, currency, StringComparison.OrdinalIgnoreCase)));
        if (options.Type != DashboardChartType.GroupedBar)
            return Group(matching, options.GroupBy, options.Measure);

        return matching.GroupBy(entry => new DateOnly(entry.Date.Year, options.GroupBy == Year ? 1 : entry.Date.Month, 1))
            .OrderBy(cluster => cluster.Key)
            .SelectMany(cluster => Group(cluster, Vehicle, options.Measure)
                .Select(group => group with { ClusterDate = cluster.Key }))
            .Where(group => group.Total > 0)
            .ToList();
    }

    public static (string Field, IReadOnlyList<ChartGroup> Groups) BuildVehicleClusters(
        IReadOnlyList<ChartEntry> entries, ChartDefinition definition, DashboardChartOptions options,
        string currency, DashboardChartPeriod period)
    {
        if (period != DashboardChartPeriod.All)
            return (Month, BuildGroups(entries, definition, options with { GroupBy = Month }, currency));

        var annual = BuildGroups(entries, definition, options with { GroupBy = Year }, currency);
        var years = annual.Select(group => group.ClusterDate!.Value.Year).Distinct().Take(2).ToList();
        if (years.Count != 1)
            return (Year, annual);

        var yearEntries = entries.Where(entry => entry.Date.Year == years[0]);
        return (Month, BuildGroups(yearEntries, definition, options with { GroupBy = Month }, currency));
    }

    public static IReadOnlyList<ChartGroup> Group(IEnumerable<ChartEntry> entries, string field, string measure)
    {
        var groups = entries.GroupBy(entry => GroupKey(entry.Date, entry.Fields, field), StringComparer.OrdinalIgnoreCase)
            .Select(group => new ChartGroup(
                field switch
                {
                    Month => group.First().Date.ToString("MMM yyyy"),
                    Day => group.First().Date.ToString("MMM d"),
                    Universal => measure,
                    _ => group.Key
                },
                TotalFor(group, measure),
                group.OrderByDescending(entry => entry.Date).ToList())
            {
                Key = group.Key,
                SupportingDistance = IsEfficiency(measure) ? group.Sum(entry => entry.Values[FillDistance]) : null
            });
        return (field is Year or Month or Day ? groups.OrderBy(group => group.Entries[0].Date) :
            groups.OrderByDescending(group => Math.Abs(group.Total)).ThenBy(group => group.Label)).ToList();
    }

    public static string GroupKey(DateOnly date, IReadOnlyDictionary<string, string?> fields, string field) => field switch
    {
        Universal => Universal,
        Year => date.ToString("yyyy", System.Globalization.CultureInfo.InvariantCulture),
        Month => date.ToString("yyyy-MM", System.Globalization.CultureInfo.InvariantCulture),
        Day => date.ToString("yyyy-MM-dd", System.Globalization.CultureInfo.InvariantCulture),
        _ => fields.GetValueOrDefault(field)?.Trim() is { Length: > 0 } value ? value : "Unspecified"
    };

    private static decimal TotalFor(IEnumerable<ChartEntry> entries, string measure)
    {
        if (measure is FuelPrice or ChargingPrice)
        {
            var quantityMeasure = measure == FuelPrice ? FuelFilled : EnergyCharged;
            return entries.Sum(entry => entry.Values[measure] * entry.Values[quantityMeasure]) /
                entries.Sum(entry => entry.Values[quantityMeasure]);
        }

        if (!IsEfficiency(measure))
            return entries.Sum(entry => entry.Values[measure]);

        var totalDistance = entries.Sum(entry => entry.Values[FillDistance]);
        var quantity = entries.Sum(entry => entry.Values[FillQuantity]);
        var imperial = entries.First().Values[ImperialEfficiency] == 1;
        return imperial ? totalDistance / quantity : quantity * 100m / totalDistance;
    }

    internal const string FillQuantity = "Fill Quantity";
    internal const string ImperialEfficiency = "Imperial Efficiency";

}
