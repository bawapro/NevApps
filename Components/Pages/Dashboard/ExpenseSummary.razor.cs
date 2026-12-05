namespace NevApps.Components.Pages.Dashboard;

using System.Globalization;
using Classes;
using MudBlazor;
using Models;
using NevDBClass.Models;

public partial class ExpenseSummary
{
    private bool showAll, isVisible, _allExpanded;
    private string culture = "", noRecordsLabel = "", homeCurrency = "CAD";
    private List<ExpenseTracker> allExpenses = new();
    private IEnumerable<ChartEntry> chartEntries = [];
    private List<ExpenseSummaryItem> summaryItems = new(), incomeItems = new();
    private List<DateTime> expenseMonths = new();
    private readonly HashSet<ExpenseSummaryItem> _openItems = new();
    private DateTime selectedMonth = new(DateTime.Today.Year, DateTime.Today.Month, 1);
    private (DashboardChartPeriod Period, DateOnly Month) ChartPeriod => showAll
        ? (DashboardChartPeriod.Year, DateOnly.FromDateTime(DateTime.Today))
        : (DashboardChartPeriod.Month, DateOnly.FromDateTime(selectedMonth));

    private bool CanGoOlder =>
        !showAll && MonthIndex > 0;

    private bool CanGoNewer =>
        !showAll && MonthIndex >= 0 && MonthIndex < expenseMonths.Count - 1;

    private int MonthIndex =>
        expenseMonths.FindIndex(month => month.Year == selectedMonth.Year && month.Month == selectedMonth.Month);

    protected override async Task OnInitializedAsync()
    {
        try
        {
            var Settings = await SettingsService.GetSettingsAsync();
            var country = Settings.Where(x => x.SettingKey == "country").FirstOrDefault()?.SettingValue!;
            culture = SettingsService.GetCultureCode(country);
            homeCurrency = await SettingsService.GetHomeCurrencyCodeAsync();
            await LoadSummaryData();
        }
        catch (Exception ex)
        {
            LoggerService.Log($"OnInitializedAsync - {GetType().FullName}", ex);
            Snackbar.Add(Constants.OnLoadErrorMessage, Severity.Error);
        }
    }

    private bool IsOpen(ExpenseSummaryItem item)
    {
        return _openItems.Contains(item);
    }

    private void RowClicked(DataGridRowClickEventArgs<ExpenseSummaryItem> args)
    {
        if (!_openItems.Add(args.Item))
            _openItems.Remove(args.Item);

        StateHasChanged();
    }

    private async Task ShowOlderMonth()
    {
        var index = MonthIndex;
        if (index <= 0)
            return;

        selectedMonth = expenseMonths[index - 1];
        await LoadSummaryData();
    }

    private async Task ShowNewerMonth()
    {
        var index = MonthIndex;
        if (index < 0 || index >= expenseMonths.Count - 1)
            return;

        selectedMonth = expenseMonths[index + 1];
        await LoadSummaryData();
    }

    private void ToggleAllRows()
    {
        if (_allExpanded)
        {
            _openItems.Clear();
            _allExpanded = false;
            return;
        }

        foreach (var item in summaryItems)
            _openItems.Add(item);
        _allExpanded = true;
    }

    private async Task LoadSummaryData()
    {
        _openItems.Clear();
        _allExpanded = false;
        allExpenses = await ExpenseTrackerService.GetAllExpensesAsync();
        var today = DateTime.Today;
        var cultureObj = new CultureInfo(culture);
        expenseMonths = allExpenses
            .Select(x => new DateTime(x.Date.Year, x.Date.Month, 1))
            .Distinct()
            .OrderBy(month => month)
            .ToList();

        if (MonthIndex < 0 && expenseMonths.Count > 0)
            selectedMonth = expenseMonths.LastOrDefault(month => month <= selectedMonth, expenseMonths[0]);

        if (!showAll)
        {
            summaryItems = allExpenses
                .Where(x => x.Date.Month == selectedMonth.Month && x.Date.Year == selectedMonth.Year &&
                            x.Category != "Income")
                .GroupBy(x => x.Category)
                .Select(g => new ExpenseSummaryItem
                {
                    Category = g.Key,
                    TotalAmount = g.Sum(e => e.Price),
                    CurrencyTotals = g.GroupBy(e => CurrencyFor(e.CurrencyCode))
                        .Select(total => new CurrencyTotal
                        {
                            CurrencyCode = total.Key,
                            Amount = total.Sum(e => e.Price)
                        }).ToList(),
                    Details = g.GroupBy(sub => new { sub.Type, CurrencyCode = CurrencyFor(sub.CurrencyCode) })
                        .Select(d => new CategoryBreakup
                        {
                            Name = d.Key.Type ?? "Uncategorized",
                            CurrencyCode = d.Key.CurrencyCode,
                            Amount = d.Sum(s => s.Price)
                        })
                        .OrderBy(d => d.Amount)
                        .ToList()
                })
                .OrderByDescending(x => x.TotalAmount)
                .ToList();
            incomeItems = BuildIncomeItems(allExpenses.Where(x =>
                x.Date.Month == selectedMonth.Month &&
                x.Date.Year == selectedMonth.Year &&
                x.Category == "Income"), cultureObj);
        }
        else
        {
            summaryItems = allExpenses
                .Where(x => x.Date.Year == today.Year && x.Category != "Income")
                .GroupBy(x => x.Date.Month)
                .Select(g => new ExpenseSummaryItem
                {
                    // Use the user's culture for the month name
                    Month = cultureObj.DateTimeFormat.GetMonthName(g.Key),
                    TotalAmount = g.Sum(e => e.Price),
                    CurrencyTotals = g.GroupBy(e => CurrencyFor(e.CurrencyCode))
                        .Select(total => new CurrencyTotal
                        {
                            CurrencyCode = total.Key,
                            Amount = total.Sum(e => e.Price)
                        }).ToList(),
                    Details = g.GroupBy(c => new { c.Category, CurrencyCode = CurrencyFor(c.CurrencyCode) })
                        .Select(sub => new CategoryBreakup
                        {
                            Name = sub.Key.Category,
                            CurrencyCode = sub.Key.CurrencyCode,
                            Amount = sub.Sum(s => s.Price)
                        })
                        .OrderBy(sub => sub.Amount)
                        .ToList()
                })
                .OrderBy(x => DateTime.ParseExact(x.Month, "MMMM", cultureObj).Month)
                .ToList();
            incomeItems = BuildIncomeItems(allExpenses.Where(x =>
                x.Date.Year == today.Year &&
                x.Category == "Income"), cultureObj);
        }

        chartEntries = allExpenses.Select(ToChartEntry);

        isVisible = summaryItems.Any() || incomeItems.Count > 0 || allExpenses.Any();
        noRecordsLabel = summaryItems.Count == 0 && allExpenses.Count > 0
            ? incomeItems.Count > 0 ? "No expenses for this month." : "No records for this month."
            : "";
        StateHasChanged();
    }

    private ChartEntry ToChartEntry(ExpenseTracker entry) => new(
        entry.Category == "Income" ? "Income" : "Expenses",
        entry.Date,
        string.Join(" · ", new[] { entry.Detail, entry.Type, entry.Place }.Where(value => !string.IsNullOrWhiteSpace(value))),
        CurrencyFor(entry.CurrencyCode),
        new Dictionary<string, string?>
        {
            ["Category"] = entry.Category, ["Type"] = entry.Type,
            ["Place"] = entry.Place, ["Detail"] = entry.Detail
        },
        new Dictionary<string, decimal> { [DashboardCharts.Amount] = entry.Price });

    private List<ExpenseSummaryItem> BuildIncomeItems(IEnumerable<ExpenseTracker> rows, CultureInfo culture)
    {
        return rows
            .GroupBy(x => x.Date.Month)
            .OrderBy(g => g.Key)
            .Select(g => new ExpenseSummaryItem
            {
                Month = culture.DateTimeFormat.GetMonthName(g.Key),
                Category = "Income",
                TotalAmount = g.Sum(e => e.Price),
                CurrencyTotals = g.GroupBy(e => CurrencyFor(e.CurrencyCode))
                    .Select(total => new CurrencyTotal
                    {
                        CurrencyCode = total.Key,
                        Amount = total.Sum(e => e.Price)
                    }).ToList(),
                Details = g.GroupBy(e => new
                    {
                        Type = string.IsNullOrWhiteSpace(e.Type) ? "Uncategorized" : e.Type,
                        CurrencyCode = CurrencyFor(e.CurrencyCode)
                    })
                    .Select(d => new CategoryBreakup
                    {
                        Name = d.Key.Type,
                        CurrencyCode = d.Key.CurrencyCode,
                        Amount = d.Sum(s => s.Price)
                    })
                    .OrderBy(d => d.Amount)
                    .ToList()
            })
            .ToList();
    }

    private string CurrencyFor(string? currencyCode)
    {
        return string.IsNullOrWhiteSpace(currencyCode) ? homeCurrency : currencyCode.Trim().ToUpperInvariant();
    }

    private string AmountValue(decimal amount)
    {
        return amount.ToString("N2", CultureInfo.InvariantCulture);
    }

    private bool ShowBracketCurrency(string currencyCode)
    {
        var currency = CurrencyFor(currencyCode);
        return currency != homeCurrency &&
               SettingsService.GetCurrencyIconForCode(currency) == Icons.Material.Filled.AttachMoney;
    }

    public class ExpenseSummaryItem
    {
        public string Month { get; set; } = "";
        public string Category { get; set; } = "";
        public string CurrencyCode { get; set; } = "";
        public decimal TotalAmount { get; set; }
        public List<CurrencyTotal> CurrencyTotals { get; set; } = new();
        public List<CategoryBreakup> Details { get; set; } = new();
        public bool ShowDetails { get; set; }
    }

    public class CurrencyTotal
    {
        public string CurrencyCode { get; set; } = "";
        public decimal Amount { get; set; }
    }

    public class CategoryBreakup
    {
        public string Name { get; set; } = ""; // Can be Category OR Type
        public string CurrencyCode { get; set; } = "";
        public decimal Amount { get; set; }
    }
}
