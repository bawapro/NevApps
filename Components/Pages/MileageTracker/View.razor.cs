namespace NevApps.Components.Pages.MileageTracker;

using Classes;
using MudBlazor;
using NevDBClass.Models;

public partial class View
{
    private bool isImperial, _showFilterPopover;
    private readonly string errorMsg = "";
    private string searchText = "", culture = "";
    private IEnumerable<MileageTracker>? mileages;
    private MudDataGrid<MileageTracker>? grid;

    protected override async Task OnInitializedAsync()
    {
        try
        {
            await LoadMileages();
            var Settings = await SettingsService.GetSettingsAsync();
            var country = Settings.Where(x => x.SettingKey == "country").FirstOrDefault()?.SettingValue!;
            culture = SettingsService.GetCultureCode(country);
            isImperial = Settings.Any(x =>
                x.SettingKey == "country" && x.SettingValue.ToLower() == "united states");
            _dbVehicles = await MileageTrackerService.GetAllVehiclesAsync();
        }
        catch (Exception ex)
        {
            LoggerService.Log($"OnInitializedAsync - {GetType().FullName}", ex);
            Snackbar.Add(Constants.OnLoadErrorMessage, Severity.Error);
        }
    }

    private async Task LoadMileages()
    {
        try
        {
            mileages = await MileageTrackerService.GetAllMileagesAsync();
        }
        catch (Exception ex)
        {
            await DialogService.ShowMessageBoxAsync("Error", ex.Message);
        }
    }

    private async Task OnSearchTextChanged()
    {
        if (grid == null) return;
        await grid.ClearFiltersAsync();
        await Task.Delay(50);
        await grid.RemoveSortAsync("Date");
        await grid.SetSortAsync("Date", SortDirection.Descending, x => x.Date);
        await grid.SetSortAsync("Id", SortDirection.Descending, x => x.Id);

        // Optional: grid.StateHasChanged(); but usually not needed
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

    private async Task OpenEditDialogAsync(MileageTracker mileage)
    {
        var parameters = new DialogParameters<Edit>
            { { x => x.MileageData, mileage }, { x => x.OnSaved, RefreshGrid }, { x => x.isImperial, isImperial } };

        var options = new DialogOptions
        {
            CloseButton = true,
            MaxWidth = MaxWidth.Medium,
            FullWidth = true,
            BackdropClick = false
        };

        await DialogService.ShowAsync<Edit>("Edit Mileage", parameters, options);
    }

    private async Task RefreshGrid()
    {
        await LoadMileages();
        StateHasChanged();
    }

    private async Task Delete(MileageTracker obj)
    {
        var result = await DialogService.ShowMessageBoxAsync("Confirm Delete",
            "Are you sure you want to delete this entry? This action cannot be undone.", "Yes",
            cancelText: "Cancel");

        if (result == true)
            try
            {
                var n = await MileageTrackerService.DeleteMileageAsync(obj.Id);

                if (n > 0)
                    Snackbar.Add(Constants.EntryDeletedMessage, Severity.Success);

                await LoadMileages();

                StateHasChanged();
            }
            catch (Exception ex)
            {
                await DialogService.ShowMessageBoxAsync("Error", ex.Message);
            }
    }


    private List<string> _dbVehicles = new(), _dbStarts = new(), _dbEnds = new(), _dbGasStations = new();
    private IReadOnlyCollection<string> _selectedVehicles = new HashSet<string>(),
        _selectedStarts = new HashSet<string>(),
        _selectedEnds = new HashSet<string>(),
        _selectedGasStations = new HashSet<string>();
    private DateRange _selectedDateRange = new(null, null);

    private int ActiveFilterCount =>
        (_selectedVehicles != null && _selectedVehicles.Any() ? 1 : 0) +
        (_selectedStarts != null && _selectedStarts.Any() ? 1 : 0) +
        (_selectedEnds != null && _selectedEnds.Any() ? 1 : 0) +
        (_selectedGasStations != null && _selectedGasStations.Any() ? 1 : 0) +
        (_selectedDateRange?.Start != null ? 1 : 0);

    private void ToggleFilterPopover()
    {
        _showFilterPopover = !_showFilterPopover;
    }

    private async Task OnVehiclesChanged(IReadOnlyCollection<string> values)
    {
        _selectedVehicles = values ?? new HashSet<string>();
        _dbStarts = await MileageTrackerService.GetStartLocationsAsync(_selectedVehicles);
        _selectedStarts = _selectedStarts.Where(s => _dbStarts.Contains(s)).ToHashSet();
        _dbEnds = await MileageTrackerService.GetEndLocationsAsync(_selectedVehicles, _selectedStarts);
        _selectedEnds = _selectedEnds.Where(e => _dbEnds.Contains(e)).ToHashSet();
        _dbGasStations = await MileageTrackerService.GetGasStationsAsync(_selectedVehicles);
        _selectedGasStations = _selectedGasStations.Where(g => _dbGasStations.Contains(g)).ToHashSet();

        if (grid != null) await grid.ReloadServerData();
    }

    private async Task OnStartsChanged(IReadOnlyCollection<string> values)
    {
        _selectedStarts = values ?? new HashSet<string>();
        _dbEnds = await MileageTrackerService.GetEndLocationsAsync(_selectedVehicles, _selectedStarts);
        _selectedEnds = _selectedEnds.Where(e => _dbEnds.Contains(e)).ToHashSet();
        _dbGasStations = await MileageTrackerService.GetGasStationsAsync(_selectedEnds);
        _selectedGasStations = _selectedGasStations.Where(g => _dbGasStations.Contains(g)).ToHashSet();

        if (grid != null) await grid.ReloadServerData();
    }

    private async Task OnEndsChanged(IReadOnlyCollection<string> values)
    {
        _selectedEnds = values ?? new HashSet<string>();
        _dbGasStations = await MileageTrackerService.GetGasStationsAsync(_selectedEnds);
        _selectedGasStations = _selectedGasStations.Where(g => _dbGasStations.Contains(g)).ToHashSet();

        if (grid != null) await grid.ReloadServerData();
    }

    private async Task OnGasStationsChanged(IReadOnlyCollection<string> values)
    {
        _selectedGasStations = values ?? new HashSet<string>();

        if (grid != null) await grid.ReloadServerData();
    }

    private async Task ClearAllFilters()
    {
        _selectedVehicles = new HashSet<string>();
        _selectedStarts = new HashSet<string>();
        _selectedEnds = new HashSet<string>();
        _selectedGasStations = new HashSet<string>();
        _selectedDateRange = new DateRange(null, null);
        searchText = "";
        _showFilterPopover = false;
        _dbStarts = new List<string>();
        _dbEnds = new List<string>();
        _dbGasStations = new List<string>();

        if (grid != null) await grid.ReloadServerData();
    }

    private bool QuickFilterFunc(MileageTracker e)
    {
        if (!string.IsNullOrWhiteSpace(searchText))
        {
            var term = searchText.Trim().ToLowerInvariant();
            var matchesText = (e.End?.ToLowerInvariant().Contains(term) ?? false) ||
                              (e.Detail?.ToLowerInvariant().Contains(term) ?? false) ||
                              (e.Vehicle?.ToLowerInvariant().Contains(term) ?? false) ||
                              (e.GasStation?.ToLowerInvariant().Contains(term) ?? false);

            if (!matchesText) return false;
        }

        if (_selectedVehicles != null && _selectedVehicles.Any() && !_selectedVehicles.Contains(e.Vehicle))
            return false;

        if (_selectedStarts != null && _selectedStarts.Any() && !_selectedStarts.Contains(e.Start))
            return false;

        if (_selectedEnds != null && _selectedEnds.Any() &&
            !_selectedEnds.Contains(e.End.Substring(0, e.End.IndexOf("*")).Trim()))
            return false;

        if (_selectedGasStations != null && _selectedGasStations.Any() &&
            !_selectedGasStations.Contains(e.GasStation))
            return false;

        if (_selectedDateRange?.Start != null && _selectedDateRange?.End != null)
        {
            var startDate = DateOnly.FromDateTime(_selectedDateRange.Start.Value);
            var endDate = DateOnly.FromDateTime(_selectedDateRange.End.Value);

            if (e.Date < startDate || e.Date > endDate)
                return false;
        }

        return true;
    }
}