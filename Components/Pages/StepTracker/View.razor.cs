namespace NevApps.Components.Pages.StepTracker;

using Classes;
using MudBlazor;
using NevDBClass.Models;
using Dialogs;

public partial class View
{
    private bool isImperial, _resolvingPlaces, _showFilterPopover;
    private string searchText = "", _editStart = "", _editEnd = "", _editMode = StepTrackerHelper.StepTrackerModes.Walk;
    private IEnumerable<StepsTracker>? sessions;
    private MudDataGrid<StepsTracker>? grid;

    private int? _editingId, _openSessionId;

    private readonly Dictionary<int, List<ListedStop>> _openedStops = [];
    private List<string> _dbStarts = [], _dbEnds = [];
    private IReadOnlyCollection<string> _selectedModes = new HashSet<string>(),
        _selectedStarts = new HashSet<string>(),
        _selectedEnds = new HashSet<string>();
    private DateRange _selectedDateRange = new(null, null);

    private string DistanceUnit => isImperial ? "mi" : "km";

    private int ActiveFilterCount =>
        (_selectedModes != null && _selectedModes.Any() ? 1 : 0) +
        (_selectedStarts != null && _selectedStarts.Any() ? 1 : 0) +
        (_selectedEnds != null && _selectedEnds.Any() ? 1 : 0) +
        (_selectedDateRange?.Start != null ? 1 : 0);

    protected override async Task OnInitializedAsync()
    {
        try
        {
            var settings = await SettingsService.GetSettingsAsync();
            isImperial = settings.Any(x =>
                x.SettingKey == "country" && x.SettingValue.ToLower() == "united states");
            _dbStarts = await StepsTrackerService.GetStartLocationsAsync();
            _dbEnds = await StepsTrackerService.GetEndLocationsAsync();
            await LoadSessions();
            Connectivity.ConnectivityChanged += OnConnectivityChanged;
            await ResolveSavedPlacesAsync();
        }
        catch (Exception ex)
        {
            LoggerService.Log($"OnInitializedAsync - {GetType().FullName}", ex);
            Snackbar.Add(Constants.OnLoadErrorMessage, Severity.Error);
        }
    }

    private void OnConnectivityChanged(object? sender, ConnectivityChangedEventArgs e)
    {
        if (e.NetworkAccess == NetworkAccess.Internet)
            _ = InvokeAsync(ResolveSavedPlacesAsync);
    }

    private async Task ResolveSavedPlacesAsync()
    {
        if (_resolvingPlaces || _editingId != null)
            return;

        _resolvingPlaces = true;
        try
        {
            var updated = await StepsTrackerService.ResolveSavedCoordinatesAsync();
            if (updated > 0)
            {
                _dbStarts = await StepsTrackerService.GetStartLocationsAsync();
                _dbEnds = await StepsTrackerService.GetEndLocationsAsync();
                await LoadSessions();
                StateHasChanged();
            }
        }
        catch (Exception ex)
        {
            LoggerService.Log($"ResolveSavedPlacesAsync - {GetType().FullName}", ex);
        }
        finally
        {
            _resolvingPlaces = false;
        }
    }

    public void Dispose()
    {
        Connectivity.ConnectivityChanged -= OnConnectivityChanged;
    }

    private async Task LoadSessions()
    {
        try
        {
            sessions = await StepsTrackerService.GetAllSessionsAsync();
        }
        catch (Exception ex)
        {
            await DialogService.ShowMessageBoxAsync("Error", ex.Message);
        }
    }

    private static string FormatDuration(DateTime start, DateTime end)
    {
        var span = end - start;
        if (span < TimeSpan.Zero)
            span = TimeSpan.Zero;

        var totalMinutes = (int)Math.Round(span.TotalMinutes);
        if (totalMinutes < 60)
            return $"{totalMinutes} min";

        var hours = totalMinutes / 60;
        var minutes = totalMinutes % 60;
        return $"{hours} hr {minutes} min";
    }

    private string FormatDistance(decimal km)
    {
        var value = isImperial ? km * Constants.Conversions.KmToMiles : km;
        return value.ToString("F2");
    }

    private static Color ModeColor(string mode)
    {
        return StepTrackerHelper.StepTrackerModes.IsBike(mode)
            ? Color.Info
            : string.Equals(mode, StepTrackerHelper.StepTrackerModes.Run, StringComparison.OrdinalIgnoreCase)
                ? Color.Secondary
                : Color.Primary;
    }

    private async Task OnSearchTextChanged()
    {
        if (grid == null) return;
        await grid.ClearFiltersAsync();
        await Task.Delay(50);
        await grid.RemoveSortAsync("StartDateTime");
        await grid.SetSortAsync("StartDateTime", SortDirection.Descending, x => x.StartDateTime);
        await grid.SetSortAsync("Id", SortDirection.Descending, x => x.Id);
    }

    private async Task OnPageSizeChanged(int newSize)
    {
        if (grid != null)
        {
            await grid.SetRowsPerPageAsync(newSize);
            grid.NavigateTo(Page.First);
            await InvokeAsync(StateHasChanged);
        }
    }

    private readonly record struct ListedStop(
        int Number,
        DateTime Timestamp,
        bool IsPause,
        double Latitude,
        double Longitude,
        string Name);

    private static string StreetOnly(string? name)
    {
        if (string.IsNullOrWhiteSpace(name))
            return "";

        var comma = name.IndexOf(',');
        return (comma >= 0 ? name[..comma] : name).Trim();
    }

    private static bool ShowStop(ListedStop stop)
    {
        return stop.IsPause || StreetOnly(stop.Name).Length > 0;
    }

    private static string PlaceSuffix(string? name)
    {
        var street = StreetOnly(name);
        return street.Length == 0 ? "" : $" – {street}";
    }

    private static List<ListedStop> MiddleStops(string? raw)
    {
        var stops = StepTrackerHelper.RouteRaw.Parse(raw).Where(stop => !stop.IsRoutePoint).ToList();
        var middle = new List<ListedStop>();
        for (var i = 1; i < stops.Count - 1; i++)
            middle.Add(new ListedStop(
                i + 1,
                stops[i].Timestamp,
                stops[i].IsPause,
                stops[i].Latitude,
                stops[i].Longitude,
                stops[i].Name));

        return middle;
    }

    private async Task ToggleStops(int id, string? raw, int middleCount)
    {
        if (middleCount == 0)
            return;

        if (_openSessionId == id)
        {
            _openSessionId = null;
            return;
        }

        _openSessionId = id;
        if (!_openedStops.TryGetValue(id, out var stops))
        {
            stops = MiddleStops(raw);
            _openedStops[id] = stops;
        }

        if (stops.All(stop => stop.IsPause || !string.IsNullOrWhiteSpace(stop.Name)) ||
            !StepTrackerHelper.PlaceNames.HasInternet())
            return;

        for (var i = 0; i < stops.Count; i++)
        {
            var stop = stops[i];
            if (stop.IsPause || !string.IsNullOrWhiteSpace(stop.Name))
                continue;

            var name = await StepTrackerHelper.PlaceNames.LookupStreetAsync(stop.Latitude, stop.Longitude);
            if (string.IsNullOrWhiteSpace(name))
                continue;

            stops[i] = stop with { Name = name };
        }

        if (_openSessionId == id)
            await InvokeAsync(StateHasChanged);
    }

    private async Task ShowSavedRoute(StepsTracker item)
    {
        var stops = StepTrackerHelper.RouteRaw.Parse(item.RawData);
        if (stops.Count == 0)
            return;

        var parameters = new DialogParameters<RouteMapDialog>
        {
            { x => x.ImageSrc, StepTrackerHelper.RouteRaw.ToImageSrc(stops) }
        };
        var options = new DialogOptions { CloseOnEscapeKey = true, MaxWidth = MaxWidth.Small, FullWidth = true };
        await DialogService.ShowAsync<RouteMapDialog>("Route", parameters, options);
    }

    private void BeginEdit(StepsTracker item)
    {
        _editingId = item.Id;
        _editStart = item.Start;
        _editEnd = item.End;
        _editMode = string.IsNullOrWhiteSpace(item.Mode) ? StepTrackerHelper.StepTrackerModes.Walk : item.Mode;
    }

    private void CancelEdit()
    {
        _editingId = null;
    }

    private async Task SaveEditAsync()
    {
        if (_editingId is not int id) return;

        if (string.IsNullOrWhiteSpace(_editStart) || string.IsNullOrWhiteSpace(_editEnd))
        {
            Snackbar.Add("Start and End places are required.", Severity.Warning);
            return;
        }

        try
        {
            var n = await StepsTrackerService.UpdatePlacesAndModeAsync(id, _editStart, _editEnd, _editMode);
            if (n > 0)
                Snackbar.Add("Entry updated.", Severity.Success);

            _editingId = null;
            _dbStarts = await StepsTrackerService.GetStartLocationsAsync();
            _dbEnds = await StepsTrackerService.GetEndLocationsAsync();
            await LoadSessions();
            StateHasChanged();
        }
        catch (Exception ex)
        {
            await DialogService.ShowMessageBoxAsync("Error", ex.Message);
        }
    }

    private async Task Delete(StepsTracker obj)
    {
        var result = await DialogService.ShowMessageBoxAsync("Confirm Delete",
            "Are you sure you want to delete this entry? This action cannot be undone.", "Yes",
            cancelText: "Cancel");

        if (result == true)
            try
            {
                var n = await StepsTrackerService.DeleteSessionAsync(obj.Id);

                if (n > 0)
                    Snackbar.Add(Constants.EntryDeletedMessage, Severity.Success);

                if (_editingId == obj.Id)
                    _editingId = null;

                _dbStarts = await StepsTrackerService.GetStartLocationsAsync();
                _dbEnds = await StepsTrackerService.GetEndLocationsAsync();
                await LoadSessions();
                StateHasChanged();
            }
            catch (Exception ex)
            {
                await DialogService.ShowMessageBoxAsync("Error", ex.Message);
            }
    }

    private void ToggleFilterPopover()
    {
        _showFilterPopover = !_showFilterPopover;
    }

    private async Task OnModesChanged(IReadOnlyCollection<string> values)
    {
        _selectedModes = values ?? new HashSet<string>();
        if (grid != null) await grid.ReloadServerData();
    }

    private async Task OnStartsChanged(IReadOnlyCollection<string> values)
    {
        _selectedStarts = values ?? new HashSet<string>();
        if (grid != null) await grid.ReloadServerData();
    }

    private async Task OnEndsChanged(IReadOnlyCollection<string> values)
    {
        _selectedEnds = values ?? new HashSet<string>();
        if (grid != null) await grid.ReloadServerData();
    }

    private async Task ClearAllFilters()
    {
        _selectedModes = new HashSet<string>();
        _selectedStarts = new HashSet<string>();
        _selectedEnds = new HashSet<string>();
        _selectedDateRange = new DateRange(null, null);
        searchText = "";
        _showFilterPopover = false;

        if (grid != null) await grid.ReloadServerData();
    }

    private bool QuickFilterFunc(StepsTracker e)
    {
        if (!string.IsNullOrWhiteSpace(searchText))
        {
            var term = searchText.Trim().ToLowerInvariant();
            var matchesText = (e.Start?.ToLowerInvariant().Contains(term) ?? false) ||
                              (e.End?.ToLowerInvariant().Contains(term) ?? false) ||
                              (e.Mode?.ToLowerInvariant().Contains(term) ?? false);

            if (!matchesText) return false;
        }

        if (_selectedModes != null && _selectedModes.Any() && !_selectedModes.Contains(e.Mode))
            return false;

        if (_selectedStarts != null && _selectedStarts.Any() && !_selectedStarts.Contains(e.Start))
            return false;

        if (_selectedEnds != null && _selectedEnds.Any() && !_selectedEnds.Contains(e.End))
            return false;

        if (_selectedDateRange?.Start != null && _selectedDateRange?.End != null)
        {
            var startDate = DateOnly.FromDateTime(_selectedDateRange.Start.Value);
            var endDate = DateOnly.FromDateTime(_selectedDateRange.End.Value);
            var rowDate = DateOnly.FromDateTime(e.StartDateTime);

            if (rowDate < startDate || rowDate > endDate)
                return false;
        }

        return true;
    }
}
