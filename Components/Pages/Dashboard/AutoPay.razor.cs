namespace NevApps.Components.Pages.Dashboard;

using System.Globalization;
using Classes;
using Charts;
using MudBlazor;
using NevDBClass.Models;
using ExpenseTracker;

public partial class AutoPay
{
    private bool showAll, isVisible, showPaymentCharts;
    private const int PageSize = 10;
    private int currentPage = 1;
    private int pageCount => (filteredPayments.Count + PageSize - 1) / PageSize;
    private string? paymentFilter;
    private string homeCurrency = "CAD";
    private IEnumerable<ExpenseTracker>? autoPayments, currentMonthPayments = Enumerable.Empty<ExpenseTracker>();
    private IReadOnlyList<ExpenseTracker> filteredPayments = [];
    private IEnumerable<ExpenseTracker> currentPageItems =>
        filteredPayments.Skip((currentPage - 1) * PageSize).Take(PageSize);

    private IEnumerable<CurrencyTotal> OutgoingTotals =>
        filteredPayments
        .Where(x => x.Category != "Income")
        .GroupBy(x =>
            string.IsNullOrWhiteSpace(x.CurrencyCode) ? homeCurrency : x.CurrencyCode.Trim().ToUpperInvariant())
        .Select(g => new CurrencyTotal(g.Key, Math.Round(g.Sum(x => x.Price), 2)));

    private sealed record CurrencyTotal(string CurrencyCode, decimal Amount);

    private string AmountValue(decimal amount)
    {
        return amount.ToString("N2", CultureInfo.InvariantCulture);
    }

    private string CurrencyLabel(string? currencyCode)
    {
        return string.IsNullOrWhiteSpace(currencyCode)
            ? homeCurrency
            : currencyCode.Trim().ToUpperInvariant();
    }

    private bool ShowBracketCurrency(string? currencyCode)
    {
        var currency = CurrencyLabel(currencyCode);
        return currency != homeCurrency &&
               SettingsService.GetCurrencyIconForCode(currency) == Icons.Material.Filled.AttachMoney;
    }

    protected override async Task OnInitializedAsync()
    {
        try
        {
            homeCurrency = await SettingsService.GetHomeCurrencyCodeAsync();
            showPaymentCharts = (await SettingsService.GetFeaturesAsync()).isExpenseEnabled;

            await LoadPayments();
        }
        catch (Exception ex)
        {
            LoggerService.Log($"OnInitializedAsync - {GetType().FullName}", ex);
            Snackbar.Add(Constants.OnLoadErrorMessage, Severity.Error);
        }
    }

    private void OnPaymentFilterChanged(string? value)
    {
        paymentFilter = value;
        currentPage = 1;
        ApplyPaymentFilter();
    }

    private void ApplyPaymentFilter()
    {
        var query = paymentFilter?.Trim();
        var payments = autoPayments ?? Enumerable.Empty<ExpenseTracker>();
        filteredPayments = string.IsNullOrEmpty(query)
            ? payments.ToList()
            : payments.Where(payment =>
                payment.Detail?.Contains(query, StringComparison.OrdinalIgnoreCase) == true ||
                payment.Category?.Contains(query, StringComparison.OrdinalIgnoreCase) == true ||
                payment.Type?.Contains(query, StringComparison.OrdinalIgnoreCase) == true ||
                Constants.AutoPay.Frequencies.GetValueOrDefault(payment.Frequency ?? "", "")
                    .Contains(query, StringComparison.OrdinalIgnoreCase)).ToList();
        currentPage = Math.Min(currentPage, Math.Max(1, pageCount));
    }

    private async Task LoadPayments()
    {
        autoPayments = await ExpenseTrackerService.GetAutoPayments();
        var today = DateOnly.FromDateTime(DateTime.Today);
        var start = new DateOnly(today.Year, today.Month, 1);
        var end = start.AddMonths(1).AddDays(-1);

        currentMonthPayments = autoPayments
            .Where(e => e.AutoPay.HasValue && e.AutoPay == 1 &&
                        ((e.AutoPayDate >= start && e.AutoPayDate <= end) || e.AutoPayDate <= today))
            .ToList();

        isVisible = autoPayments.Count() > 0;
        ApplyPaymentFilter();
    }

    private async Task OnToggle(ExpenseTracker obj)
    {
        try
        {
            obj.AutoPay = obj.AutoPay == 1 ? 0 : obj.AutoPay == 0 ? 1 : null;
            var n = await ExpenseTrackerService.UpdateAutoPaymentsAsync(obj);
            await LoadPayments();
        }
        catch
        {
        }
    }

    private async Task OpenEditDialogAsync(ExpenseTracker expense)
    {
        var parameters = new DialogParameters<Edit>
            { { x => x.Expense, expense }, { x => x.OnSaved, RefreshGrid } };

        var options = new DialogOptions
        {
            CloseButton = true,
            MaxWidth = MaxWidth.Medium,
            FullWidth = true,
            BackdropClick = false
        };

        await DialogService.ShowAsync<Edit>("Edit Expense", parameters, options);
    }

    private async Task RefreshGrid()
    {
        await LoadPayments();
        StateHasChanged();
    }

    private Task OpenPaymentChartAsync(ExpenseTracker payment)
    {
        var title = string.IsNullOrWhiteSpace(payment.Detail) ? payment.Type : payment.Detail;
        var parameters = new DialogParameters<AutoPayChart>
        {
            { chart => chart.Payment, payment },
            { chart => chart.HomeCurrency, homeCurrency }
        };
        return DialogService.ShowAsync<AutoPayChart>(title, parameters,
            new DialogOptions { CloseButton = true, MaxWidth = MaxWidth.Small, FullWidth = true });
    }
}
