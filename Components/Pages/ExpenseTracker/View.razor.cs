namespace NevApps.Components.Pages.ExpenseTracker;

using System.Globalization;
using Classes;
using MudBlazor;
using NevDBClass.Models;

public partial class View
{
    private bool categorySetting, _showFilterPopover;
    private readonly string errorMsg = "";
    private string searchText = "", homeCurrency = "CAD";
    private IEnumerable<ExpenseTracker>? expenses;
    private MudDataGrid<ExpenseTracker>? grid;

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
            var Settings = await SettingsService.GetSettingsAsync();
            homeCurrency = await SettingsService.GetHomeCurrencyCodeAsync();
            var CategorySetting = Settings.Where(x => x.SettingKey == "category");
            if (!string.IsNullOrEmpty(CategorySetting.FirstOrDefault()!.SettingValue))
                categorySetting = true;
            _dbCategories = await ExpenseTrackerService.GetCategoriesAsync(string.Empty, !categorySetting);
            await LoadExpenses();
        }
        catch (Exception ex)
        {
            LoggerService.Log($"OnInitializedAsync - {GetType().FullName}", ex);
            Snackbar.Add(Constants.OnLoadErrorMessage, Severity.Error);
        }
    }

    private async Task LoadExpenses()
    {
        expenses = await ExpenseTrackerService.GetAllExpensesAsync();
    }

    private async Task OnPageSizeChanged(int newSize)
    {
        if (grid != null)
        {
            await grid.SetRowsPerPageAsync(newSize);
            // Optional: go back to first page after size change (common UX)
            grid.NavigateTo(Page.First);
            await InvokeAsync(StateHasChanged);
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
        await LoadExpenses();
        StateHasChanged();
    }

    private async Task Delete(ExpenseTracker obj)
    {
        var result = await DialogService.ShowMessageBoxAsync("Confirm Delete",
            "Are you sure you want to delete this expense? This action cannot be undone.", "Yes",
            cancelText: "Cancel");

        try
        {
            if (result == true) // User clicked "Yes"
            {
                var n = await ExpenseTrackerService.DeleteExpenseAsync(obj.Id);

                if (n > 0)
                    Snackbar.Add(Constants.EntryDeletedMessage, Severity.Success);

                await RefreshGrid();
            }
        }
        catch (Exception ex)
        {
            await DialogService.ShowMessageBoxAsync("Error", ex.Message);
        }
    }

    //Filter Logic
    private decimal? _price;
    private List<string> _dbCategories = new(), _dbTypes = new(), _dbPlaces = new();
    private IReadOnlyCollection<string> _selectedCategories = new HashSet<string>();
    private IReadOnlyCollection<string>? _selectedTypes = new HashSet<string>(),
        _selectedPlaces = new HashSet<string>();
    private DateRange _selectedDateRange = new(null, null);

    private int ActiveFilterCount =>
        (_selectedCategories != null && _selectedCategories.Any() ? 1 : 0) +
        (_selectedTypes != null && _selectedTypes.Any() ? 1 : 0) +
        (_selectedPlaces != null && _selectedPlaces.Any() ? 1 : 0) +
        (_price != null ? 1 : 0) +
        (_selectedDateRange?.Start != null ? 1 : 0);

    private void ToggleFilterPopover()
    {
        _showFilterPopover = !_showFilterPopover;
    }

    private bool QuickFilterFunc(ExpenseTracker e)
    {
        if (!string.IsNullOrWhiteSpace(searchText))
        {
            var term = searchText.Trim().ToLowerInvariant();
            var matchesText = (e.Category?.ToLowerInvariant().Contains(term) ?? false) ||
                              (e.Type?.ToLowerInvariant().Contains(term) ?? false) ||
                              (e.Place?.ToLowerInvariant().Contains(term) ?? false) ||
                              (e.Detail?.ToLowerInvariant().Contains(term) ?? false);

            var matchesPrice = e.Price.ToString().Contains(term);

            if (!matchesText && !matchesPrice) return false;
        }

        if (_selectedCategories != null && _selectedCategories.Any())
            if (!_selectedCategories.Contains(e.Category))
                return false;

        if (_selectedTypes != null && _selectedTypes.Any())
            if (!_selectedTypes.Contains(e.Type))
                return false;

        if (_selectedPlaces != null && _selectedPlaces.Any())
            if (!_selectedPlaces.Contains(e.Place))
                return false;

        if (_selectedDateRange?.Start != null && _selectedDateRange?.End != null)
        {
            var startDate = DateOnly.FromDateTime(_selectedDateRange.Start.Value);
            var endDate = DateOnly.FromDateTime(_selectedDateRange.End.Value);

            if (e.Date < startDate || e.Date > endDate)
                return false; // The expense falls outside your chosen DateOnly window
        }

        if (_price.HasValue)
        {
            var filterTerm = _price.Value.ToString();
            var actualPrice = e.Price.ToString();

            if (!actualPrice.Contains(filterTerm))
                return false;
        }

        return true;
    }

    private async Task OnCategoriesChanged(IReadOnlyCollection<string> values)
    {
        _selectedCategories = values ?? new HashSet<string>();
        _dbTypes = await ExpenseTrackerService.GetTypesAsync(_selectedCategories);
        _selectedTypes = _selectedTypes?
            .Where(type => _dbTypes.Contains(type))
            .ToHashSet() ?? new HashSet<string>();
        _dbPlaces = await ExpenseTrackerService.GetPlacesAsync(_selectedCategories, _selectedTypes);
        _selectedPlaces = _selectedPlaces?
            .Where(place => _dbPlaces.Contains(place))
            .ToHashSet() ?? new HashSet<string>();

        if (grid != null) await grid.ReloadServerData();
    }

    private async Task OnTypesChanged(IReadOnlyCollection<string> values)
    {
        _selectedTypes = values ?? new HashSet<string>();
        _dbPlaces = await ExpenseTrackerService.GetPlacesAsync(_selectedCategories, _selectedTypes);
        _selectedPlaces = _selectedPlaces?
            .Where(place => _dbPlaces.Contains(place))
            .ToHashSet() ?? new HashSet<string>();

        if (grid != null) await grid.ReloadServerData();
    }

    private async Task OnPlacesChanged(IReadOnlyCollection<string> values)
    {
        _selectedPlaces = values ?? new HashSet<string>();
        if (grid != null) await grid.ReloadServerData();
    }

    private async Task OnDateRangeChanged(DateRange range)
    {
        _selectedDateRange = range;
        if (grid != null) await grid.ReloadServerData();
    }

    private async Task OnPriceFilterChanged(decimal? newValue)
    {
        _price = newValue;
        if (grid != null)
            await grid.ReloadServerData();
    }

    private async Task OnSearchTextChanged()
    {
        if (grid != null) await grid.ReloadServerData();
    }

    private async Task ClearAllFilters()
    {
        _selectedCategories = new HashSet<string>();
        _selectedTypes = new HashSet<string>();
        _selectedPlaces = new HashSet<string>();
        _selectedDateRange = new DateRange(null, null);
        _dbCategories = new List<string>();
        _dbTypes = new List<string>();
        _dbPlaces = new List<string>();
        _price = null;
        searchText = "";
        _showFilterPopover = false;

        if (grid != null) await grid.ReloadServerData();
    }
}