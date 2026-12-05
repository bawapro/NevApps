namespace NevApps.Components.Pages.ExpenseTracker;

using Microsoft.AspNetCore.Components;
using Classes;
using MudBlazor;
using NevDBClass.Models;

public partial class Edit
{
    [CascadingParameter] private IMudDialogInstance MudDialog { get; set; } = default!;
    [Parameter] public ExpenseTracker Expense { get; set; } = new();
    [Parameter] public Func<Task> OnSaved { get; set; } = () => Task.CompletedTask;

    private bool? autoPayEnabled = false, tripEnabled = false;
    private bool isValid = true;
    private DateTime? date, autoPayDate;
    private string category = "", type = "", place = "", detail = "", selectedCurrency = "CAD";
    private string? frequency = "", trip = "", currencyIcon;
    private List<string> expenseCurrencyCodes = new();

    private string AmountLabel =>
        currencyIcon == Icons.Material.Filled.AttachMoney &&
        !string.Equals(selectedCurrency, expenseCurrencyCodes.FirstOrDefault(), StringComparison.OrdinalIgnoreCase)
            ? $"Amount ({selectedCurrency})"
            : "Amount";

    private decimal price;
    private MudForm? form;

    protected override async Task OnInitializedAsync()
    {
        currencyIcon = await SettingsService.GetCurrencyIcon();
        expenseCurrencyCodes = await SettingsService.GetExpenseCurrencyCodesAsync();
        selectedCurrency = string.IsNullOrWhiteSpace(Expense.CurrencyCode)
            ? expenseCurrencyCodes.FirstOrDefault() ?? "CAD"
            : Expense.CurrencyCode;
        currencyIcon = SettingsService.GetCurrencyIconForCode(selectedCurrency);
        date = Expense.Date.ToDateTime(TimeOnly.MinValue);
        price = Expense.Price;
        category = Expense.Category;
        type = Expense.Type;
        place = Expense.Place;
        detail = Expense.Detail;
        frequency = Expense.Frequency;
        autoPayEnabled = Expense.AutoPay.HasValue ? Expense.AutoPay.Value == 1 ? true : false : null;
        autoPayDate = Expense.AutoPayDate?.ToDateTime(TimeOnly.MinValue);
        tripEnabled = Expense.TripFlag.HasValue ? Expense.TripFlag.Value == 1 ? true : false : null;
        trip = Expense.TripDestination;
    }

    private async Task<IEnumerable<string>> GetCategories(string value, CancellationToken token)
    {
        return await ExpenseTrackerService.GetCategoriesAsync(value, true);
    }

    private async Task<IEnumerable<string>> GetTypes(string value, CancellationToken token)
    {
        if (!string.IsNullOrEmpty(value))
        {
            var obj = await ExpenseTrackerService.GetTypesAsync(category);
            var types = obj.ToList();
            return types
                .Where(p => p.ToLowerInvariant().Contains(value, StringComparison.OrdinalIgnoreCase))
                .OrderBy(p => p.StartsWith(value, StringComparison.OrdinalIgnoreCase) ? 0 : 1)
                .ThenBy(p => p);
        }

        return await ExpenseTrackerService.GetTypesAsync(category);
    }

    private async Task<IEnumerable<string>> GetPlaces(string value, CancellationToken token)
    {
        if (!string.IsNullOrEmpty(value))
        {
            var obj = await ExpenseTrackerService.GetPlacesAsync(type);
            var places = obj.ToList();
            return places
                .Where(p => p.ToLowerInvariant().Contains(value, StringComparison.OrdinalIgnoreCase))
                .OrderBy(p => p.StartsWith(value, StringComparison.OrdinalIgnoreCase) ? 0 : 1)
                .ThenBy(p => p);
        }

        return await ExpenseTrackerService.GetPlacesAsync(type);
    }

    private async Task<IEnumerable<string>> GetDetails(string value, CancellationToken token)
    {
        if (!string.IsNullOrEmpty(value))
        {
            var obj = await ExpenseTrackerService.GetDetailsAsync(value);
            var details = obj.ToList();
            return details.Where(p => p.ToLowerInvariant().Contains(value, StringComparison.OrdinalIgnoreCase))
                .OrderBy(p => p.StartsWith(value, StringComparison.OrdinalIgnoreCase) ? 0 : 1)
                .ThenBy(p => p);
        }

        return await ExpenseTrackerService.GetDetailsAsync(Expense.Detail);
    }

    private async Task<IEnumerable<string?>> GetTrips(string value, CancellationToken token)
    {
        return await ExpenseTrackerService.GetTripsAsync(value);
    }

    private void OnDateChanged(DateTime? value)
    {
        date = value == null ? DateTime.Now : value;
        UpdateAutoPayDate();
    }

    private void OnAutoPayDateChanged(string? value)
    {
        frequency = value;
        UpdateAutoPayDate();
    }

    private void UpdateAutoPayDate()
    {
        if (!string.IsNullOrEmpty(frequency) && date.HasValue)
            autoPayDate = ExpenseTrackerService.GetNextDate(date.Value, frequency);
    }

    private void SelectCurrency(string currencyCode)
    {
        selectedCurrency = currencyCode;
        currencyIcon = SettingsService.GetCurrencyIconForCode(selectedCurrency);
    }

    private async Task OnSubmit()
    {
        await form!.Validate();

        if (!isValid || price < 1)
        {
            Snackbar.Add(Constants.RequiredFieldsMessage, Severity.Error);
            return;
        }

        if (date.HasValue)
        {
            Expense.Date = DateOnly.FromDateTime(date.Value);
            Expense.Price = price;
            Expense.CurrencyCode = selectedCurrency;
            Expense.Category = category;
            Expense.Type = type;
            Expense.Place = place;
            Expense.Detail = detail;
            Expense.AutoPay = autoPayEnabled == null ? null : autoPayEnabled.Value ? 1 : 0;
            Expense.Frequency = Expense.AutoPay == null ? null : frequency;
            Expense.AutoPayDate = Expense.AutoPay == null ? null : DateOnly.FromDateTime(autoPayDate.Value);
            Expense.TripFlag = tripEnabled == null ? null : tripEnabled.Value ? 1 : 0;
            Expense.TripDestination = trip;
        }

        try
        {
            await ExpenseTrackerService.UpdateExpenseAsync(Expense);
            if (!tripEnabled.HasValue && !string.IsNullOrEmpty(trip))
                StateService.ClearTripState();
        }
        catch (Exception ex)
        {
            await DialogService.ShowMessageBoxAsync("Error", ex.Message);
            LoggerService.Log($"Save - {GetType().FullName}", ex);
        }

        await OnSaved.Invoke();
        MudDialog.Close(DialogResult.Ok(true));
    }

    private void OnCancel()
    {
        MudDialog.Cancel();
    }
}