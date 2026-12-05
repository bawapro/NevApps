namespace NevApps.Components.Charts;

using System.Text.Json;
using Microsoft.AspNetCore.Components;
using Models;
using MudBlazor;
using NevDBClass.Models;

public partial class AutoPayChart
{
    [CascadingParameter] private IMudDialogInstance Dialog { get; set; } = default!;

    [Parameter, EditorRequired] public ExpenseTracker Payment { get; set; } = default!;

    [Parameter, EditorRequired] public string HomeCurrency { get; set; } = "";

    private const string ChartName = "AutoPay";
    private DashboardChartPeriod period = DashboardChartPeriod.Year;
    private int selectedYear = DateTime.Today.Year;
    private IReadOnlyList<int> years = [];
    private IReadOnlyList<ChartEntry> entries = [];
    private IReadOnlyList<ChartGroup> groups = [];
    private IReadOnlyList<string> currencies = [];
    private string currency = "";
    private bool loading = true, failed;
    private bool hasMultipleHistoryYears;
    private string GroupField => period == DashboardChartPeriod.All ? DashboardCharts.Year : DashboardCharts.Month;

    private string Caption
    {
        get
        {
            var amount = string.IsNullOrEmpty(currency)
                ? DashboardCharts.Amount
                : $"{DashboardCharts.Amount} ({currency})";
            return $"{amount} by {GroupField.ToLowerInvariant()}";
        }
    }

    private string ColorScope => JsonSerializer.Serialize(new[]
    {
        ChartName, Payment.Category, Payment.Type, Payment.Place, Payment.Detail, GroupField, currency
    });

    protected override async Task OnInitializedAsync()
    {
        try
        {
            var records = await ExpenseTrackerService.GetAutoPayHistoryAsync(Payment);
            entries = records.Select(ToChartEntry).ToList();
            var historyYears = entries.Select(entry => entry.Date.Year).Distinct().ToList();
            hasMultipleHistoryYears = historyYears.Count > 1;
            years = historyYears.Append(selectedYear).Distinct().OrderDescending().ToList();
            UpdateGroups();
        }
        catch (Exception ex)
        {
            LoggerService.Log("Load AutoPay chart", ex);
            failed = true;
        }
        finally
        {
            loading = false;
        }
    }

    private ChartEntry ToChartEntry(ExpenseTracker expense) =>
        new(ChartName, expense.Date, expense.Detail,
            string.IsNullOrWhiteSpace(expense.CurrencyCode)
                ? HomeCurrency
                : expense.CurrencyCode.Trim().ToUpperInvariant(),
            new Dictionary<string, string?>(),
            new Dictionary<string, decimal> { [DashboardCharts.Amount] = expense.Price });

    private void SetPeriod(DashboardChartPeriod value)
    {
        period = value;
        UpdateGroups();
    }

    private void SelectYear(int year)
    {
        selectedYear = year;
        SetPeriod(DashboardChartPeriod.Year);
    }

    private void SelectCurrency(string value)
    {
        currency = value;
        UpdateGroups();
    }

    private void UpdateGroups()
    {
        var periodEntries = DashboardCharts.ForPeriod(entries, period, new DateOnly(selectedYear, 1, 1)).ToList();
        currencies = periodEntries.Select(entry => entry.Currency).OfType<string>()
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .OrderByDescending(code => string.Equals(code, HomeCurrency, StringComparison.OrdinalIgnoreCase))
            .ThenBy(code => code, StringComparer.OrdinalIgnoreCase).ToList();
        if (!currencies.Contains(currency, StringComparer.OrdinalIgnoreCase))
            currency = currencies.FirstOrDefault() ?? "";

        groups = DashboardCharts.Group(periodEntries.Where(entry => entry.Currency == currency),
            GroupField, DashboardCharts.Amount);
    }

    private Task OpenRecords(ChartGroup group) =>
        DialogService.ShowAsync<ChartDrillDown>(group.Label,
            new DialogParameters<ChartDrillDown>
            {
                { dialog => dialog.Group, group },
                {
                    dialog => dialog.Options,
                    new DashboardChartOptions(DashboardChartType.Bar, GroupField, null,
                        DashboardCharts.Amount)
                },
                { dialog => dialog.RootColorScope, ColorScope },
                { dialog => dialog.Unit, currency }
            },
            new DialogOptions { CloseButton = true, MaxWidth = MaxWidth.Small, FullWidth = true });
}
