namespace NevApps.Components.Charts;

using System.Text.Json;
using Microsoft.AspNetCore.Components;
using Models;
using MudBlazor;

public partial class CustomChart
{
    [Parameter, EditorRequired] public ChartTracker Tracker { get; set; } = default!;

    [Parameter, EditorRequired] public CustomChartOptions Options { get; set; } = default!;

    [Parameter] public IReadOnlyList<ChartEntry> Entries { get; set; } = [];

    [Parameter] public DashboardChartPeriod Period { get; set; }

    [Parameter] public DateOnly SelectedMonth { get; set; }

    [Parameter] public string HomeCurrency { get; set; } = "";

    [Parameter] public string DistanceUnit { get; set; } = "km";

    [Parameter] public bool Saving { get; set; }

    [Parameter] public EventCallback<CustomChartOptions> OptionsChanged { get; set; }

    private IReadOnlyList<string> fields = [];
    private IReadOnlyList<string> values = [];
    private HashSet<string> selectedValues = new(StringComparer.OrdinalIgnoreCase);
    private string valueSearch = "";
    private IReadOnlyList<string> measures = [];
    private IReadOnlyList<string> currencies = [];
    private IReadOnlyList<ChartEntry> plottedEntries = [];
    private IReadOnlyList<ChartGroup> groups = [];
    private string currency = "";
    private string? selectedCurrency;
    private string measure = "";
    private string unit = "";
    private string GroupField => Period == DashboardChartPeriod.Month ? DashboardCharts.Day : DashboardCharts.Month;

    private string ColorScope => selectedValues.Count == 1
        ? JsonSerializer.Serialize(new[]
            { Tracker.Key, "custom", Options.Field, selectedValues.Single(), measure, GroupField, currency })
        : JsonSerializer.Serialize(new[]
        {
            Tracker.Key, "custom-group", Options.Field,
            JsonSerializer.Serialize(selectedValues.Order(StringComparer.OrdinalIgnoreCase)), measure, GroupField,
            currency
        });

    protected override void OnParametersSet()
    {
        fields = DashboardCharts.CustomFields(Tracker).ToList();
        values = Entries.Select(entry => entry.Fields.GetValueOrDefault(Options.Field)?.Trim())
            .OfType<string>().Where(value => value.Length > 0)
            .Distinct(StringComparer.OrdinalIgnoreCase).Order(StringComparer.CurrentCultureIgnoreCase).ToList();

        selectedValues = Options.SelectedValues.ToHashSet(StringComparer.OrdinalIgnoreCase);
        var matching = selectedValues.Count == 0
            ? []
            : Entries.Where(entry =>
                    entry.Fields.GetValueOrDefault(Options.Field)?.Trim() is { } value &&
                    selectedValues.Contains(value))
                .ToList();
        if (Tracker == DashboardCharts.Mileage)
        {
            var recordedMeasures = matching.SelectMany(entry => entry.Values.Keys).ToHashSet();
            measures = DashboardCharts.CustomMileageMeasures
                .Where(choice => choice == DashboardCharts.Distance || recordedMeasures.Contains(choice)).ToList();
            measure = measures.Contains(Options.Measure) ? Options.Measure : DashboardCharts.Distance;
        }
        else if (Tracker == DashboardCharts.Expenses)
        {
            measure = DashboardCharts.Amount;
        }
        else
        {
            measures = matching.Any(entry => entry.Values.ContainsKey(DashboardCharts.Steps))
                ? [DashboardCharts.Distance, DashboardCharts.Steps]
                : [DashboardCharts.Distance];
            measure = measures.Contains(Options.Measure) ? Options.Measure : DashboardCharts.Distance;
        }

        plottedEntries = DashboardCharts.ForPeriod(matching, Period, SelectedMonth)
            .Where(entry => entry.Values.ContainsKey(measure)).ToList();
        currencies = DashboardCharts.IsMonetary(measure)
            ? plottedEntries.Select(entry => entry.Currency).OfType<string>().Where(code => code.Length > 0)
                .Distinct(StringComparer.OrdinalIgnoreCase)
                .OrderByDescending(code => string.Equals(code, HomeCurrency, StringComparison.OrdinalIgnoreCase))
                .ThenBy(code => code, StringComparer.OrdinalIgnoreCase).ToList()
            : [];
        UpdatePlot();
    }

    private Task ChangeField(string value)
    {
        valueSearch = "";
        return OptionsChanged.InvokeAsync(Options with { Field = value, Value = "", Values = [] });
    }

    private Task ClearSelection()
    {
        valueSearch = "";
        return OptionsChanged.InvokeAsync(Options with { Value = "", Values = [] });
    }

    private Task SelectValue(string value, bool selected)
    {
        var updated = selected
            ? Options.SelectedValues.Append(value).Distinct(StringComparer.OrdinalIgnoreCase).ToList()
            : Options.SelectedValues.Where(item => !item.Equals(value, StringComparison.OrdinalIgnoreCase)).ToList();
        return OptionsChanged.InvokeAsync(Options with { Value = "", Values = updated });
    }

    private void ChangeCurrency(string value)
    {
        selectedCurrency = value;
        UpdatePlot();
    }

    private void UpdatePlot()
    {
        currency = selectedCurrency != null && currencies.Contains(selectedCurrency)
            ? selectedCurrency
            : currencies.FirstOrDefault() ?? "";
        var entries = DashboardCharts.IsMonetary(measure)
            ? plottedEntries.Where(entry => string.Equals(entry.Currency, currency, StringComparison.OrdinalIgnoreCase))
            : plottedEntries;
        groups = DashboardCharts.Group(entries, GroupField, measure);
        var imperial = DistanceUnit.Equals("mi", StringComparison.OrdinalIgnoreCase);
        var fuelUnit = imperial ? "gal" : "L";
        unit = measure switch
        {
            DashboardCharts.Distance => DistanceUnit,
            DashboardCharts.Steps => "steps",
            DashboardCharts.FuelFilled => fuelUnit,
            DashboardCharts.EnergyCharged => "kWh",
            DashboardCharts.FuelPrice => $"{currency}/{fuelUnit}",
            DashboardCharts.ChargingPrice => $"{currency}/kWh",
            DashboardCharts.FuelEconomy => imperial ? "MPG" : "L/100 km",
            DashboardCharts.EvEfficiency => imperial ? "mi/kWh" : "kWh/100 km",
            _ => currency
        };
    }

    private Task OpenRecords(ChartGroup group) =>
        DialogService.ShowAsync<ChartDrillDown>(
            $"{(selectedValues.Count == 1 ? selectedValues.Single() : $"{selectedValues.Count} values")} · {group.Label}",
            new DialogParameters<ChartDrillDown>
            {
                { dialog => dialog.Group, group },
                { dialog => dialog.Options, new DashboardChartOptions(Options.Type, GroupField, null, measure) },
                { dialog => dialog.RootColorScope, ColorScope },
                { dialog => dialog.Unit, unit },
                { dialog => dialog.DistanceUnit, DistanceUnit }
            },
            new DialogOptions { FullWidth = true, MaxWidth = MaxWidth.Small, CloseOnEscapeKey = true });

    private static string TypeLabel(DashboardChartType type) => type switch
    {
        DashboardChartType.Bar => "Vertical bar",
        DashboardChartType.HorizontalBar => "Horizontal bar",
        _ => type.ToString()
    };
}