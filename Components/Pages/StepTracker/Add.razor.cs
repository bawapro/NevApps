namespace NevApps.Components.Pages.StepTracker;

using Microsoft.AspNetCore.Components;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Classes;
using MudBlazor;
using NevDBClass.Models;
using Dialogs;

public partial class Add
{
    private bool isActive, isPaused, isImperial, isSaving, isSwitchingMode, resolvingSessionPlaces;
    private string errorMsg = "", selectedMode = StepTrackerHelper.StepTrackerModes.Walk;
    private readonly List<SessionPlace> sessionPlaces = [];
    private DateTime? sessionEnded;

    private bool ShowSessionPanel =>
        sessionPlaces.Count > 0 || StepTrackerService.IsTracking || isPaused;

    private bool CanSave =>
        !StepTrackerService.IsTracking && !isPaused && sessionPlaces.Count > 0 && !isSaving;

    private bool CanCancel =>
        !StepTrackerService.IsTracking && !isPaused &&
        (sessionPlaces.Count > 0 || StepTrackerService.StatusCode == 'S');

    private string DistanceUnit => isImperial ? "MI" : "KM";
    private bool ShowBikeFooter => FormatDistance(footerBikeKm) != "0.00";
    private bool ShowDayFooter => footerSteps > 0 || ShowBikeFooter;
    private int footerSteps, _refreshQueued;
    private double footerBikeKm, footerDistanceKm;

    private sealed class SessionPlace
    {
        public string Name { get; set; } = "";
        public DateTime Timestamp { get; set; }
        public double Latitude { get; set; } = double.NaN;
        public double Longitude { get; set; } = double.NaN;
        public bool IsPause { get; set; }
        public bool HasPoint => !double.IsNaN(Latitude) && !double.IsNaN(Longitude);
    }

    protected override void OnInitialized()
    {
        try
        {
            StepTrackerService.OnStepCountChanged += RefreshUI;
            StepTrackerService.OnDistanceChanged += RefreshUI;
            StepTrackerService.OnTrackingStateChanged += RefreshUI;
            StepTrackerService.OnStatusUpdated += RefreshUI;
            StepTrackerService.OnPlaceNameChanged += OnPlaceChanged;
            StepTrackerService.OnTimerTicked += RefreshUI;
            Connectivity.ConnectivityChanged += OnConnectivityChanged;
        }
        catch (Exception)
        {
            Snackbar.Add(Constants.OnLoadErrorMessage, Severity.Error);
        }
    }

    protected override async Task OnInitializedAsync()
    {
        try
        {
            var settings = await SettingsService.GetSettingsAsync();
            isImperial = settings.Any(x =>
                x.SettingKey == "country" && x.SettingValue.ToLower() == "united states");
            if (!string.IsNullOrWhiteSpace(StepTrackerService.Mode))
                selectedMode = StepTrackerService.Mode;
            await LoadFooterTotals();
            await ResolveSavedPlacesAsync();
        }
        catch (Exception ex)
        {
            LoggerService.Log($"OnInitializedAsync - {GetType().FullName}", ex);
            Snackbar.Add(Constants.OnLoadErrorMessage, Severity.Error);
        }
    }

    protected override async Task OnAfterRenderAsync(bool firstRender)
    {
        if (firstRender)
            try
            {
                await RefreshTrackingReady();
            }
            catch (Exception ex)
            {
                Snackbar.Add($"Initialization failed: {ex.Message}", Severity.Error);
            }
    }

    private async Task RefreshTrackingReady()
    {
        var locationAlways = await Permissions.CheckStatusAsync<Permissions.LocationAlways>() ==
                             PermissionStatus.Granted;
        var motionEnabled = !RequiresMotion || await IsMotionGranted();
        isActive = locationAlways && motionEnabled && IsBackgroundActivityEnabled();
        StateHasChanged();
    }

    public bool IsBackgroundActivityEnabled()
    {
#if IOS
            var status = UIKit.UIApplication.SharedApplication.BackgroundRefreshStatus;
            return status == UIKit.UIBackgroundRefreshStatus.Available;
#elif ANDROID
            var context = Android.App.Application.Context;

            var activityManager =
 (Android.App.ActivityManager)context.GetSystemService(Android.Content.Context.ActivityService);
            if (activityManager != null && activityManager.IsBackgroundRestricted)
            {
            return false;
            }

            return true;
#else
        return true;
#endif
    }

    private bool RequiresMotion => !StepTrackerHelper.StepTrackerModes.IsBike(selectedMode);

    private static async Task<bool> IsMotionGranted()
    {
#if ANDROID
            return await Permissions.CheckStatusAsync<global::NevApps.ActivityRecognitionPermission>() == PermissionStatus.Granted;
#elif IOS
            await Task.CompletedTask;
            return CoreMotion.CMPedometer.AuthorizationStatus == CoreMotion.CMAuthorizationStatus.Authorized;
#else
        await Task.CompletedTask;
        return true;
#endif
    }

    private string GetDisplayTime()
    {
        return TimeSpan.FromSeconds(StepTrackerService.TotalSeconds).ToString(@"hh\:mm\:ss");
    }

    private async Task LoadFooterTotals()
    {
        var sessions = await StepsTrackerService.GetAllSessionsAsync();
        var month = sessions.Where(s => s.StartDateTime.Year == DateTime.Today.Year &&
                                        s.StartDateTime.Month == DateTime.Today.Month).ToList();
        footerSteps = month.Where(s => s.StartDateTime.Date == DateTime.Today &&
                                       string.Equals(s.Mode, StepTrackerHelper.StepTrackerModes.Walk,
                                           StringComparison.OrdinalIgnoreCase)).Sum(s => s.Steps);
        footerBikeKm = (double)month.Where(s => s.StartDateTime.Date == DateTime.Today &&
                                                StepTrackerHelper.StepTrackerModes.IsBike(s.Mode))
            .Sum(s => s.Distance);
        footerDistanceKm = (double)month.Where(s => s.StartDateTime.Date == DateTime.Today).Sum(s => s.Distance);
    }

    private string FormatDistance(double km)
    {
        var value = isImperial ? km * (double)Constants.Conversions.KmToMiles : km;
        return value.ToString("F2");
    }

    private async Task StartSession()
    {
        if (!await EnsureTrackingPermissionsAsync())
            return;

        isPaused = false;
        errorMsg = "";
        sessionEnded = null;
        sessionPlaces.Clear();
        StepTrackerService.Mode = selectedMode;
        StepTrackerService.StartTracking(false);
        TryAddPlace(StepTrackerService.CurrentPlaceName);
    }

    private async Task<bool> EnsureTrackingPermissionsAsync()
    {
        await RefreshTrackingReady();
        if (isActive)
        {
            errorMsg = "";
            return true;
        }

        var missing = await MissingPermissionLinesAsync();
        errorMsg = string.Join(" ", missing.Select(line => line.Plain));
        var details = string.Join("<br/>", missing.Select((line, index) =>
            missing.Count == 1 ? line.Html : $"{index + 1}. {line.Html}"));
        var openSettings = await DialogService.ShowMessageBoxAsync(
            "Permissions needed",
            new MarkupString(
                $"Step Tracker needs these permissions before a session can start:<br/><br/>{details}"),
            "Open Settings",
            cancelText: "Cancel");

        if (openSettings == true)
            AppInfo.Current.ShowSettingsUI();

        return false;
    }

    private async Task<List<(string Plain, string Html)>> MissingPermissionLinesAsync()
    {
        var lines = new List<(string Plain, string Html)>();
        var whenInUse = await Permissions.CheckStatusAsync<Permissions.LocationWhenInUse>() ==
                        PermissionStatus.Granted;
        var always = await Permissions.CheckStatusAsync<Permissions.LocationAlways>() == PermissionStatus.Granted;
        var android = DeviceInfo.Platform == DevicePlatform.Android;

        if (!always)
        {
            if (android)
                lines.Add(whenInUse
                    ? ("Change Location to Allow all the time.", "Change Location to <b>Allow all the time</b>.")
                    : ("Turn Location on and set it to Allow all the time.",
                        "Turn Location on and set it to <b>Allow all the time</b>."));
            else
                lines.Add(whenInUse
                    ? ("Change Location to Always.", "Change Location to <b>Always</b>.")
                    : ("Turn Location on and set it to Always.", "Turn Location on and set it to <b>Always</b>."));
        }

        if (RequiresMotion && !await IsMotionGranted())
            lines.Add(android
                ? ("Turn on Physical activity.", "Turn on <b>Physical activity</b>.")
                : ("Turn on Motion & Fitness.", "Turn on <b>Motion &amp; Fitness</b>."));

        if (!IsBackgroundActivityEnabled())
            lines.Add(android
                ? ("Enable Background Activity under Battery usage.",
                    "Enable <b>Background Activity</b> under Battery usage.")
                : ("Turn on Background App Refresh.", "Turn on <b>Background App Refresh</b>."));

        return lines;
    }

    private void StopSession()
    {
        var stoppingFromPause = isPaused;
        isPaused = false;
        StepTrackerService.StopTracking();
        if (stoppingFromPause)
        {
            KeepPausedEnd();
            return;
        }

        sessionEnded = DateTime.Now;
        TryAddPlace(StepTrackerService.CurrentPlaceName);
        if (sessionPlaces.Count > 1 &&
            string.Equals(sessionPlaces[^1].Name, StepTrackerService.CurrentPlaceName,
                StringComparison.OrdinalIgnoreCase) &&
            !StepTrackerHelper.StepTrackerModes.IsPlaceholderPlace(StepTrackerService.CurrentPlaceName))
            sessionPlaces[^1].Timestamp = sessionEnded.Value;
    }

    private void KeepPausedEnd()
    {
        var pause = sessionPlaces.LastOrDefault(p => p.IsPause);
        sessionEnded = pause?.Timestamp ?? DateTime.Now;
        if (pause == null)
            return;

        for (var i = sessionPlaces.Count - 1; i >= 1; i--)
        {
            if (sessionPlaces[i].IsPause)
                continue;

            sessionPlaces[i].Timestamp = pause.Timestamp;
            return;
        }
    }

    private void PauseSession()
    {
        isPaused = true;
        StepTrackerService.PauseTracking();
        if (!StepTrackerService.Route.TryGetLastPoint(out var latitude, out var longitude))
            return;

        sessionPlaces.Add(new SessionPlace
        {
            Name = "Pause",
            Timestamp = DateTime.Now,
            Latitude = latitude,
            Longitude = longitude,
            IsPause = true
        });
        SyncRouteMarkers();
    }

    private void ResumeSession()
    {
        isPaused = false;
        StepTrackerService.Mode = selectedMode;
        StepTrackerService.StartTracking(true);
    }

    private async Task OnModeChanged(string newMode)
    {
        if (string.IsNullOrWhiteSpace(newMode) ||
            string.Equals(newMode, selectedMode, StringComparison.OrdinalIgnoreCase))
            return;

        var sessionOpen = StepTrackerService.IsTracking || isPaused;
        if (!sessionOpen)
        {
            selectedMode = newMode;
            await RefreshTrackingReady();
            return;
        }

        var previous = selectedMode;
        var yes = await DialogService.ShowMessageBoxAsync(
            "Change mode",
            $"Stop this {previous} session and start {newMode}?",
            "Yes",
            cancelText: "No");

        if (yes != true)
        {
            selectedMode = previous;
            await InvokeAsync(StateHasChanged);
            return;
        }

        isSwitchingMode = true;
        try
        {
            await SwitchModeAsync(previous, newMode);
        }
        finally
        {
            isSwitchingMode = false;
        }
    }

    private async Task SwitchModeAsync(string previousMode, string newMode)
    {
        errorMsg = "";
        var stoppingFromPause = isPaused;
        if (StepTrackerService.IsTracking)
            StepTrackerService.StopTracking();

        isPaused = false;
        if (stoppingFromPause)
        {
            KeepPausedEnd();
        }
        else
        {
            sessionEnded = DateTime.Now;
            TryAddPlace(StepTrackerService.CurrentPlaceName);
            if (sessionPlaces.Count > 1 &&
                string.Equals(sessionPlaces[^1].Name, StepTrackerService.CurrentPlaceName,
                    StringComparison.OrdinalIgnoreCase) &&
                !StepTrackerHelper.StepTrackerModes.IsPlaceholderPlace(StepTrackerService.CurrentPlaceName))
                sessionPlaces[^1].Timestamp = sessionEnded.Value;
        }

        var hadPlaces = sessionPlaces.Count > 0;
        if (hadPlaces && !await PersistSessionAsync(previousMode))
        {
            selectedMode = previousMode;
            return;
        }

        sessionEnded = null;
        sessionPlaces.Clear();
        StepTrackerService.ClearSession();
        await LoadFooterTotals();
        selectedMode = newMode;
        StepTrackerService.Mode = newMode;
        if (!await EnsureTrackingPermissionsAsync())
            return;

        StepTrackerService.StartTracking(false);
        TryAddPlace(StepTrackerService.CurrentPlaceName);
        Snackbar.Add(
            hadPlaces ? $"{previousMode} saved. {newMode} started." : $"{previousMode} stopped. {newMode} started.",
            Severity.Success);
    }

    private async Task SaveSession()
    {
        if (!CanSave) return;

        isSaving = true;
        errorMsg = "";
        try
        {
            if (await PersistSessionAsync(selectedMode))
            {
                Snackbar.Add("Session saved.", Severity.Success);
                sessionEnded = null;
                sessionPlaces.Clear();
                StepTrackerService.ClearSession();
                await LoadFooterTotals();
            }
        }
        finally
        {
            isSaving = false;
        }
    }

    private async Task<bool> PersistSessionAsync(string mode)
    {
        try
        {
            var named = sessionPlaces.Where(p => !p.IsPause).ToList();
            var ends = named.Count > 0 ? named : sessionPlaces;
            var first = ends[0];
            var last = ends[^1];
            var end = sessionEnded ?? last.Timestamp;
            if (end < first.Timestamp)
                end = first.Timestamp;
            var stops = sessionPlaces.Where(p => p.HasPoint)
                .Select(p => new StepTrackerHelper.RouteStop(p.Latitude, p.Longitude, p.Timestamp, p.IsPause, p.Name))
                .ToList();
            var rawData = StepTrackerHelper.RouteRaw.Format(stops);
            if (!StepTrackerHelper.StepTrackerModes.IsBike(mode))
            {
                var choices = StepTrackerService.Route.Recording.BuildChoices(stops, StepTrackerService.TotalDistanceKm * 1000);
                if (choices.HasValue)
                {
                    var parameters = new DialogParameters<RouteDetailDialog>
                    {
                        { x => x.DetailedRaw, choices.Value.Detailed },
                        { x => x.CompactRaw, choices.Value.Compact }
                    };
                    var dialog = await DialogService.ShowAsync<RouteDetailDialog>(Constants.RouteDetailTitle, parameters,
                        new DialogOptions { MaxWidth = MaxWidth.Small, FullWidth = true, CloseOnEscapeKey = true });
                    var result = await dialog.Result;
                    if (result is null || result.Canceled || result.Data is not string chosenRaw)
                        return false;
                    rawData = chosenRaw;
                }
            }
            var row = new StepsTracker
            {
                StartDateTime = first.Timestamp,
                EndDateTime = end,
                Start = first.Name,
                End = last.Name,
                Steps = StepTrackerService.CurrentSteps,
                Distance = (decimal)Math.Round(StepTrackerService.TotalDistanceKm, 2),
                Mode = mode,
                RawData = rawData
            };

            await StepsTrackerService.AddSessionAsync(row);
            return true;
        }
        catch (DbUpdateException ex) when (ex.InnerException is SqliteException sqliteEx &&
                                           sqliteEx.SqliteErrorCode == 19)
        {
            errorMsg = "Duplicate entry entered.";
            return false;
        }
        catch (Exception ex)
        {
            errorMsg = "An error occurred while saving.";
            LoggerService.Log($"PersistSessionAsync - {GetType().FullName}", ex);
            return false;
        }
    }

    private void CancelSession()
    {
        if (!CanCancel) return;

        errorMsg = "";
        sessionEnded = null;
        sessionPlaces.Clear();
        StepTrackerService.ClearSession();
    }

    private void OnView()
    {
        NavigationManager.NavigateTo("/steps-tracker/view");
    }

    private async Task ShowRoute()
    {
        var options = new DialogOptions { CloseOnEscapeKey = true, MaxWidth = MaxWidth.Small, FullWidth = true };
        await DialogService.ShowAsync<RouteMapDialog>("Route", options);
    }

    private void TryAddPlace(string? placeName, double latitude = double.NaN, double longitude = double.NaN)
    {
        if (sessionPlaces.Count == 0 ||
            (sessionPlaces.Count == 1 &&
             !sessionPlaces[0].IsPause &&
             StepTrackerHelper.StepTrackerModes.IsPlaceholderPlace(sessionPlaces[0].Name)))
        {
            var start = sessionPlaces.Count == 0;
            if (start && StepTrackerHelper.StepTrackerModes.IsPlaceholderPlace(placeName))
            {
                sessionPlaces.Add(new SessionPlace
                {
                    Name = "Locating...",
                    Timestamp = DateTime.Now,
                    Latitude = latitude,
                    Longitude = longitude
                });
                SyncRouteMarkers();
                return;
            }

            if (start)
            {
                sessionPlaces.Add(new SessionPlace
                {
                    Name = placeName!,
                    Timestamp = DateTime.Now,
                    Latitude = latitude,
                    Longitude = longitude
                });
                SyncRouteMarkers();
                return;
            }

            if (StepTrackerHelper.StepTrackerModes.IsPlaceholderPlace(placeName))
                return;

            sessionPlaces[0].Name = placeName!;
            if (!double.IsNaN(latitude) && !double.IsNaN(longitude))
            {
                sessionPlaces[0].Latitude = latitude;
                sessionPlaces[0].Longitude = longitude;
            }

            SyncRouteMarkers();
            return;
        }

        if (StepTrackerHelper.StepTrackerModes.IsPlaceholderPlace(placeName)) return;

        if (sessionPlaces.Any(p => string.Equals(p.Name, placeName, StringComparison.OrdinalIgnoreCase)))
            return;

        sessionPlaces.Add(new SessionPlace
        {
            Name = placeName!,
            Timestamp = DateTime.Now,
            Latitude = latitude,
            Longitude = longitude
        });
        SyncRouteMarkers();
    }

    private void RemovePlace(SessionPlace place)
    {
        sessionPlaces.Remove(place);
        SyncRouteMarkers();
    }

    private void OnPlaceChanged(string placeName, double latitude, double longitude)
    {
        var noSession = !StepTrackerService.IsTracking && !isPaused && sessionPlaces.Count == 0;
        if (!noSession)
            TryAddPlace(placeName, latitude, longitude);
        if (!StepTrackerHelper.PlaceNames.TryParse(placeName, out _, out _))
            _ = InvokeAsync(ResolveSessionPlacesAsync);
        InvokeAsync(StateHasChanged);
    }

    private void SyncRouteMarkers()
    {
        var markers = new List<(int Number, double Lat, double Lon)>();
        for (var i = 0; i < sessionPlaces.Count; i++)
        {
            var place = sessionPlaces[i];
            if (!place.HasPoint)
                continue;

            markers.Add((i + 1, place.Latitude, place.Longitude));
        }

        StepTrackerService.Route.SetMarkers(markers);
    }

    private void OnConnectivityChanged(object? sender, ConnectivityChangedEventArgs e)
    {
        if (e.NetworkAccess == NetworkAccess.Internet)
            _ = InvokeAsync(ResolveAllPlacesAsync);
    }

    private async Task ResolveAllPlacesAsync()
    {
        await ResolveSessionPlacesAsync();
        await ResolveSavedPlacesAsync();
    }

    private async Task ResolveSessionPlacesAsync()
    {
        if (resolvingSessionPlaces || !StepTrackerHelper.PlaceNames.HasInternet())
            return;
        if (!sessionPlaces.Any(p => StepTrackerHelper.PlaceNames.TryParse(p.Name, out _, out _)))
            return;

        resolvingSessionPlaces = true;
        try
        {
            var cache = new Dictionary<string, string?>(StringComparer.Ordinal);
            foreach (var place in sessionPlaces.ToList())
            {
                if (place.IsPause ||
                    !StepTrackerHelper.PlaceNames.TryParse(place.Name, out var latitude, out var longitude))
                    continue;

                if (!cache.TryGetValue(place.Name, out var name))
                {
                    name = await StepTrackerHelper.PlaceNames.LookupAsync(latitude, longitude);
                    cache[place.Name] = name;
                }

                if (!string.IsNullOrWhiteSpace(name))
                    place.Name = name;
            }

            var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            sessionPlaces.RemoveAll(p => !p.IsPause && !seen.Add(p.Name));
            SyncRouteMarkers();
            await InvokeAsync(StateHasChanged);
        }
        catch (Exception ex)
        {
            LoggerService.Log($"ResolveSessionPlacesAsync - {GetType().FullName}", ex);
        }
        finally
        {
            resolvingSessionPlaces = false;
        }
    }

    private async Task ResolveSavedPlacesAsync()
    {
        try
        {
            await StepsTrackerService.ResolveSavedCoordinatesAsync();
        }
        catch (Exception ex)
        {
            LoggerService.Log($"ResolveSavedPlacesAsync - {GetType().FullName}", ex);
        }
    }


    private void RefreshUI(int steps)
    {
        RequestRefresh();
    }

    private void RefreshUI(double distance)
    {
        RequestRefresh();
    }

    private void RefreshUI(bool isTracking)
    {
        RequestRefresh();
    }

    private void RefreshUI(char status)
    {
        RequestRefresh();
    }

    private void RefreshUI()
    {
        RequestRefresh();
    }

    private void RequestRefresh()
    {
        if (Interlocked.Exchange(ref _refreshQueued, 1) == 1)
            return;

        _ = InvokeAsync(async () =>
        {
            await Task.Yield();
            Interlocked.Exchange(ref _refreshQueued, 0);
            StateHasChanged();
        });
    }

    public void Dispose()
    {
        StepTrackerService.OnStepCountChanged -= RefreshUI;
        StepTrackerService.OnDistanceChanged -= RefreshUI;
        StepTrackerService.OnTrackingStateChanged -= RefreshUI;
        StepTrackerService.OnStatusUpdated -= RefreshUI;
        StepTrackerService.OnPlaceNameChanged -= OnPlaceChanged;
        StepTrackerService.OnTimerTicked -= RefreshUI;
        Connectivity.ConnectivityChanged -= OnConnectivityChanged;
    }
}
