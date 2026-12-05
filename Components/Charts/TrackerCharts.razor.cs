namespace NevApps.Components.Charts;

using System.Text.Json;
using Microsoft.AspNetCore.Components;
using Models;
using MudBlazor;

public partial class TrackerCharts
{
    [Parameter, EditorRequired] public ChartTracker Tracker { get; set; } = default!;

    [Parameter] public IEnumerable<ChartEntry> Entries { get; set; } = [];

    [Parameter] public (DashboardChartPeriod Period, DateOnly Month)? SummaryPeriod { get; set; }

    [Parameter] public Func<Task<IEnumerable<ChartEntry>>>? LoadEntries { get; set; }

    [Parameter] public string HomeCurrency { get; set; } = "";

    [Parameter] public string DistanceUnit { get; set; } = "km";

    [Parameter] public IReadOnlyList<string>? AvailableMeasures { get; set; }

    [Parameter] public bool ShowPeriodSelector { get; set; }

    [Parameter] public Func<string, IEnumerable<string>>? ExpectedVehicleGroups { get; set; }

    [Parameter] public RenderFragment<RenderFragment>? Header { get; set; }

    [Parameter]
    public RenderFragment<(RenderFragment ChartToggle, RenderFragment? PeriodPicker, bool ChartsExpanded)>? HeaderWithPeriodPicker
    {
        get;
        set;
    }

    private DashboardChartPeriod period = DashboardChartPeriod.All;
    private string groupedPlotField = DashboardCharts.Year;
    private DateOnly selectedMonth = MonthStart(DateOnly.FromDateTime(DateTime.Today));
    private List<DateOnly> availableMonths = [];
    private IReadOnlyList<int> availableYears = [];
    private int MonthIndex => availableMonths.IndexOf(selectedMonth);
    private ChartPreferences preferences = new(false, []);
    private IReadOnlyList<ChartEntry>? loadedEntries;
    private IEnumerable<ChartEntry>? previousEntries;
    private (DashboardChartPeriod Period, DateOnly Month)? previousSummaryPeriod;
    private IReadOnlyList<ChartEntry> currentEntries = [];
    private IReadOnlyList<string> vehicleColorOrder = [];
    private readonly Dictionary<string, IReadOnlyList<string>> chartCurrencies = [];
    private const string AllCurrencies = "all";
    private readonly Dictionary<string, List<CurrencyPlot>> groups = [];
    private readonly Dictionary<string, string> selectedCurrencies = [];
    private readonly Dictionary<string, string> selectedMeasures = [];
    private IReadOnlyList<string> periodMeasures = [];
    private string? configuredChart;
    private bool savingConfiguration;
    private IReadOnlyList<ChartGroupValues> configurationRecords = [];

    private sealed record CurrencyPlot(string Unit, IReadOnlyList<ChartGroup> Groups);

    private bool expanded, loading, failed;

    protected override async Task OnInitializedAsync()
    {
        try
        {
            var features = await SettingsService.GetFeaturesAsync();
            var trackerEnabled = Tracker == DashboardCharts.Expenses ? features.isExpenseEnabled :
                Tracker == DashboardCharts.Mileage ? features.isMileageEnabled :
                Tracker == DashboardCharts.Activity && features.isStepsEnabled;
            if (!trackerEnabled)
                return;

            preferences = await SettingsService.GetChartPreferencesAsync(Tracker);
            expanded = preferences.OpenByDefault;
        }
        catch (Exception ex)
        {
            LoggerService.Log("Load dashboard chart settings", ex);
            failed = true;
        }
    }

    protected override async Task OnParametersSetAsync()
    {
        if (!preferences.Enabled || failed || loading ||
            (ReferenceEquals(previousEntries, Entries) && previousSummaryPeriod == SummaryPeriod))
            return;

        previousEntries = Entries;
        if (previousSummaryPeriod != SummaryPeriod && SummaryPeriod is { } summary)
        {
            period = summary.Period;
            selectedMonth = MonthStart(summary.Month);
        }

        previousSummaryPeriod = SummaryPeriod;
        loading = true;
        try
        {
            if (LoadEntries != null && loadedEntries == null)
                loadedEntries = (await LoadEntries()).ToList();

            currentEntries = loadedEntries ?? Entries.ToList();
            if (Tracker == DashboardCharts.Mileage)
            {
                vehicleColorOrder = currentEntries
                    .Select(entry => DashboardCharts.GroupKey(entry.Date, entry.Fields, DashboardCharts.Vehicle))
                    .Distinct(StringComparer.OrdinalIgnoreCase).Order(StringComparer.OrdinalIgnoreCase).ToList();
            }

            if (ShowPeriodSelector)
            {
                availableMonths = currentEntries.Select(entry => MonthStart(entry.Date)).Distinct().Order().ToList();
                availableYears = availableMonths.Select(month => month.Year).Distinct().OrderDescending().ToList();
                if (MonthIndex < 0 && availableMonths.Count > 0)
                    selectedMonth = availableMonths.LastOrDefault(month => month <= selectedMonth, availableMonths[0]);
            }

            UpdateGroups();
            if (configuredChart != null)
                LoadConfigurationRecords();
        }
        catch (Exception ex)
        {
            LoggerService.Log("Load dashboard chart data", ex);
            failed = true;
        }
        finally
        {
            loading = false;
        }
    }

    private DashboardChartOptions CurrentOptions(ChartDefinition definition)
    {
        var selected = selectedMeasures.GetValueOrDefault(definition.Name);
        if (selected == null && !preferences.Charts.ContainsKey(definition.Name) &&
            AvailableMeasures is { Count: > 0 } && !AvailableMeasures.Contains(definition.Default.Measure))
            selected = AvailableMeasures[0];

        var options = DashboardCharts.OptionsFor(preferences, definition, selected);
        if (periodMeasures.Count > 0 && !periodMeasures.Contains(options.Measure))
            return DashboardCharts.OptionsFor(preferences, definition, periodMeasures[0]);

        return options;
    }

    private void ChangeMeasure(ChartDefinition definition, string measure)
    {
        selectedMeasures[definition.Name] = measure;
        UpdateGroups();
    }

    private void ToggleConfiguration(ChartDefinition definition)
    {
        configuredChart = configuredChart == definition.Name ? null : definition.Name;
        LoadConfigurationRecords();
    }

    private void LoadConfigurationRecords() =>
        configurationRecords = currentEntries
            .Where(entry => entry.Chart == configuredChart)
            .Select(entry => new ChartGroupValues(entry.Chart, entry.Date, entry.Fields))
            .ToList();

    private async Task SaveConfiguration(ChartDefinition definition, DashboardChartOptions options)
    {
        if (savingConfiguration)
            return;

        savingConfiguration = true;
        try
        {
            var normalized = DashboardCharts.Normalize(definition, options);
            var updated = await SettingsService.UpdateChartPreferencesAsync([Tracker], latest =>
            {
                var charts = new Dictionary<string, DashboardChartOptions>(latest.Charts)
                {
                    [definition.Name] = normalized
                };
                if (definition.MeasureSettings != null)
                    charts[definition.SettingsKey(normalized.Measure)] = normalized;

                return latest with { Charts = charts };
            });
            preferences = updated[Tracker.Key];
            selectedMeasures.Remove(definition.Name);
            UpdateGroups();
        }
        catch (Exception ex)
        {
            LoggerService.Log("Save chart settings", ex);
            Snackbar.Add("Could not save chart settings.", Severity.Error);
        }
        finally
        {
            savingConfiguration = false;
        }
    }

    private async Task SaveCustomChart(CustomChartOptions options)
    {
        if (savingConfiguration)
            return;

        savingConfiguration = true;
        try
        {
            var updated = await SettingsService.UpdateChartPreferencesAsync([Tracker],
                current => current with { CustomChart = options });
            preferences = updated[Tracker.Key];
        }
        catch (Exception ex)
        {
            LoggerService.Log("Save custom chart", ex);
            Snackbar.Add("Could not save the custom chart.", Severity.Error);
        }
        finally
        {
            savingConfiguration = false;
        }
    }

    private string SelectedCurrency(ChartDefinition definition)
    {
        var currencies = chartCurrencies[definition.Name];
        if (currencies.Count <= 1)
            return currencies.FirstOrDefault() ?? "";

        if (selectedCurrencies.TryGetValue(definition.Name, out var selected) &&
            (selected == AllCurrencies || currencies.Contains(selected, StringComparer.OrdinalIgnoreCase)))
            return selected;

        return definition.DefaultAllCurrencies ? AllCurrencies : currencies[0];
    }

    private void ChangeCurrency(ChartDefinition definition, string value)
    {
        selectedCurrencies[definition.Name] = value;
        UpdateGroups();
    }

    private bool IsCombinedCurrencyPlot(ChartDefinition definition, DashboardChartOptions options) =>
        DashboardCharts.IsMonetary(options.Measure) && options.GroupBy == DashboardCharts.Universal &&
        SelectedCurrency(definition) == AllCurrencies;

    private void ChangePeriod(DashboardChartPeriod value)
    {
        period = value;
        UpdateGroups();
    }

    private static DateOnly MonthStart(DateOnly date) => new(date.Year, date.Month, 1);

    private void MoveMonth(int offset)
    {
        var next = MonthIndex + offset;
        if (next >= 0 && next < availableMonths.Count)
        {
            selectedMonth = availableMonths[next];
            UpdateGroups();
        }
    }

    private void SelectYear(int year)
    {
        if (selectedMonth.Year != year)
            selectedMonth = availableMonths.Last(month => month.Year == year);

        ChangePeriod(DashboardChartPeriod.Year);
    }

    private IReadOnlyList<string> MissingVehicleLabels(DashboardChartOptions options, IReadOnlyList<ChartGroup> plotted)
    {
        if (ExpectedVehicleGroups == null || period != DashboardChartPeriod.Month ||
            options.Type == DashboardChartType.GroupedBar ||
            options.GroupBy != DashboardCharts.Vehicle)
            return [];

        return ExpectedVehicleGroups(options.Measure)
            .Except(plotted.Select(group => group.Label), StringComparer.OrdinalIgnoreCase)
            .OrderBy(name => name, StringComparer.CurrentCultureIgnoreCase)
            .ToList();
    }

    private void UpdateGroups()
    {
        var entries = DashboardCharts.ForPeriod(currentEntries, period, selectedMonth).ToList();
        if (AvailableMeasures != null || Tracker == DashboardCharts.Activity)
        {
            var measuresInPeriod = entries.SelectMany(entry => entry.Values.Keys).ToHashSet();
            periodMeasures = Tracker.Charts.SelectMany(chart => chart.Measures)
                .Where(measure => AvailableMeasures?.Contains(measure) == true || measuresInPeriod.Contains(measure))
                .Distinct()
                .ToList();
        }

        foreach (var definition in Tracker.Charts)
        {
            var options = CurrentOptions(definition);
            var currencies = DashboardCharts.CurrenciesFor(entries, definition, options, HomeCurrency);
            chartCurrencies[definition.Name] = currencies;
            var selected = SelectedCurrency(definition);
            if (options.Type == DashboardChartType.GroupedBar)
            {
                var clustered = DashboardCharts.BuildVehicleClusters(entries, definition, options, selected, period);
                groupedPlotField = clustered.Field;
                groups[definition.Name] =
                [
                    new CurrencyPlot(DashboardCharts.IsMonetary(options.Measure) ? selected : GetUnit(options),
                        clustered.Groups)
                ];
            }
            else if (DashboardCharts.IsMonetary(options.Measure) && selected == AllCurrencies)
            {
                var currencyPlots = currencies.Select(code => new CurrencyPlot(code,
                        DashboardCharts.BuildGroups(entries, definition, options, code)))
                    .Where(plot => plot.Groups.Count > 0)
                    .ToList();
                groups[definition.Name] = IsCombinedCurrencyPlot(definition, options) && currencyPlots.Count > 0
                    ?
                    [
                        new CurrencyPlot("",
                            currencyPlots.Select(plot => plot.Groups.Single() with { Label = plot.Unit }).ToList())
                    ]
                    : currencyPlots;
            }
            else
            {
                groups[definition.Name] =
                [
                    new CurrencyPlot(
                        DashboardCharts.IsMonetary(options.Measure) ? selected : GetUnit(options),
                        DashboardCharts.BuildGroups(entries, definition, options, selected))
                ];
            }
        }
    }

    private string PlotGroupField(DashboardChartOptions options) => options.Type == DashboardChartType.GroupedBar
        ? groupedPlotField
        : options.GroupBy;

    private string GetUnit(DashboardChartOptions options) => options.Measure switch
    {
        DashboardCharts.Distance => DistanceUnit,
        DashboardCharts.Steps => "steps",
        DashboardCharts.FuelEconomy => DistanceUnit == "mi" ? "MPG" : "L/100 km",
        DashboardCharts.EvEfficiency => DistanceUnit == "mi" ? "mi/kWh" : "kWh/100 km",
        _ => ""
    };

    private string ChartColorScope(ChartDefinition definition, DashboardChartOptions options, string unit) =>
        JsonSerializer.Serialize(new[]
        {
            Tracker.Key, definition.Name, options.Measure,
            options.Type == DashboardChartType.GroupedBar ? DashboardCharts.Vehicle : options.GroupBy, unit
        });

    private async Task OpenGroup(ChartDefinition definition, DashboardChartOptions options, ChartGroup group,
        string unit)
    {
        var grouped = options.Type == DashboardChartType.GroupedBar;
        var periodLabel =
            group.ClusterDate?.ToString(PlotGroupField(options) == DashboardCharts.Year ? "yyyy" : "MMM yyyy");
        var title = grouped ? $"{group.Label} · {periodLabel}" : $"{definition.Name} · {group.Label}";
        await DialogService.ShowAsync<ChartDrillDown>(title,
            new DialogParameters<ChartDrillDown>
            {
                { dialog => dialog.Group, group },
                { dialog => dialog.Options, grouped ? options.WithBreakdowns([]) : options },
                { dialog => dialog.RootColorScope, ChartColorScope(definition, options, unit) },
                { dialog => dialog.Unit, unit },
                { dialog => dialog.DistanceUnit, DistanceUnit }
            },
            new DialogOptions { FullWidth = true, MaxWidth = MaxWidth.Small, CloseOnEscapeKey = true });
    }
}
