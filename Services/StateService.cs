using NevApps.Classes;
using System.Text.Json;

namespace NevApps.Services;

public class StateService
{
    internal const string ThemePreferenceKey = "AppTheme";
    private readonly IPreferences _preferences;

    public StateService() : this(Preferences.Default)
    {
    }

    public StateService(IPreferences preferences)
    {
        _preferences = preferences;
    }


    #region DASHBOARD

    /// <summary>
    ///     Set when an expense or mileage record is added, edited, or deleted.
    ///     Dashboard consumes this on the next visit and reloads.
    /// </summary>
    public bool DashboardReload { get; set; }

    private const string ChartColorsKey = "chart-colors";
    private const string ChartColorChoicesKey = "chart-color-choices";
    private const string ChartSliceKeyPrefix = "chart-slice:";
    private const int ChartSliceHashLength = 64;
    private Dictionary<string, string>? chartColors;

    public string? GetChartSliceColor(string scope, string slice)
    {
        var key = ChartSliceColorKey(scope, slice);
        if (GetChartColors().TryGetValue(key, out var color))
            return color;

        color = _preferences.Get<string?>(key, null);
        if (IsChartColor(color))
            SetChartSliceColor(scope, slice, color);
        return color;
    }

    internal Dictionary<string, string> ExportChartColors() => new(GetChartColors());

    internal void ImportChartColors(Dictionary<string, string> colors)
    {
        var updated = new Dictionary<string, string>(GetChartColors());
        foreach (var (key, color) in colors)
            updated[key] = color;
        SaveChartColors(updated);
    }

    internal static bool IsChartColorAssignment(string key, string? color) =>
        key.Length == ChartSliceKeyPrefix.Length + ChartSliceHashLength &&
        key.StartsWith(ChartSliceKeyPrefix, StringComparison.Ordinal) &&
        key.Skip(ChartSliceKeyPrefix.Length).All(digit => Uri.IsHexDigit(digit) && !char.IsLower(digit)) &&
        IsChartColor(color);

    private static bool IsChartColor(string? color) =>
        color is { Length: 7 } && color[0] == '#' && color.Skip(1).All(Uri.IsHexDigit);

    private Dictionary<string, string> GetChartColors() =>
        chartColors ??= JsonSerializer.Deserialize<Dictionary<string, string>>(
            _preferences.Get(ChartColorsKey, "{}")) ?? [];

    private void SaveChartColors(Dictionary<string, string> colors)
    {
        _preferences.Set(ChartColorsKey, JsonSerializer.Serialize(colors));
        chartColors = colors;
    }

    public string[]? GetChartColorChoices() =>
        _preferences.Get<string?>(ChartColorChoicesKey, null)?.Split(',', StringSplitOptions.RemoveEmptyEntries);

    public void SetChartColorChoices(IEnumerable<string> colors) =>
        _preferences.Set(ChartColorChoicesKey, string.Join(",", colors));

    public void SetChartSliceColor(string scope, string slice, string? color)
    {
        var key = ChartSliceColorKey(scope, slice);
        var updated = new Dictionary<string, string>(GetChartColors());
        if (color == null)
            updated.Remove(key);
        else
            updated[key] = color;
        SaveChartColors(updated);
        _preferences.Remove(key);
    }

    private static string ChartSliceColorKey(string scope, string slice)
    {
        var bytes = System.Text.Encoding.UTF8.GetBytes($"{scope}\n{slice}".ToUpperInvariant());
        return ChartSliceKeyPrefix + Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(bytes));
    }

    #endregion

    #region TRIP STATE

    private const string TripFlagKey = "TripFlag",
        TripNameKey = "TripName",
        EVPrefix = "EV_",
        SunriseKey = "Sun_Sunrise",
        SunsetKey = "Sun_Sunset",
        CityKey = "Sun_City",
        LastUpdateDateKey = "Sun_LastUpdate",
        NavrozYearKey = "NavrozYear";

    public void SetTripState(bool tripFlagValue, string tripNameValue)
    {
        _preferences.Set(TripFlagKey, tripFlagValue);
        _preferences.Set(TripNameKey, tripNameValue);
    }

    public (bool IsTripActive, string TripName) GetTripState()
    {
        var isTripActive = _preferences.Get(TripFlagKey, false); // default false
        var tripName = _preferences.Get(TripNameKey, string.Empty);

        return (isTripActive, tripName);
    }

    public void ClearTripState()
    {
        _preferences.Remove(TripFlagKey);
        _preferences.Remove(TripNameKey);
    }

    #endregion

    #region EV VEHICLE STATE

    public void SetVehicleIsEV(string vehicleName, bool isEV)
    {
        if (string.IsNullOrWhiteSpace(vehicleName)) return;
        var key = EVPrefix + vehicleName.Trim().ToLowerInvariant();
        _preferences.Set(key, isEV);
    }

    public bool GetVehicleIsEV(string vehicleName)
    {
        if (string.IsNullOrWhiteSpace(vehicleName)) return false;
        var key = EVPrefix + vehicleName.Trim().ToLowerInvariant();
        return _preferences.Get(key, false);
    }

    public void ClearVehicleEVFlag(string vehicleName)
    {
        if (string.IsNullOrWhiteSpace(vehicleName)) return;
        var key = EVPrefix + vehicleName.Trim().ToLowerInvariant();
        _preferences.Remove(key);
    }

    #endregion

    #region NEVAPI STATE

    private const bool IsNevAPIOn = true;

    public void SetNevAPIState(bool isOn)
    {
        _preferences.Set(nameof(IsNevAPIOn), isOn);
    }

    public bool GetNevAPIState()
    {
        return _preferences.Get(nameof(IsNevAPIOn), IsNevAPIOn);
    }

    #endregion

    #region SUNRISE SUNSET STATE

    public void SetSunData(string sunrise, string sunset, string city)
    {
        _preferences.Set(SunriseKey, sunrise);
        _preferences.Set(SunsetKey, sunset);
        _preferences.Set(CityKey, city);
        _preferences.Set(LastUpdateDateKey, DateTime.Today.ToString("yyyy-MM-dd"));
    }

    public (string Sunrise, string Sunset, string City, bool NeedsRefresh) GetSunData()
    {
        var sunrise = _preferences.Get(SunriseKey, string.Empty);
        var sunset = _preferences.Get(SunsetKey, string.Empty);
        var city = _preferences.Get(CityKey, "Unknown");
        var lastDateStr = _preferences.Get(LastUpdateDateKey, string.Empty);

        // If the stored date is NOT today, we need a new API call
        var needsRefresh = lastDateStr != DateTime.Today.ToString("yyyy-MM-dd");

        return (sunrise, sunset, city, needsRefresh);
    }

    #endregion

    #region APPEARANCE

    public event Action? ThemeChanged,
    /// <summary>
    ///     Fired when a support reply is saved or marked read, so the settings badge can refresh.
    /// </summary>
        SupportNoticesChanged,
        AdminSupportChanged;

    public void NotifySupportNoticesChanged()
    {
        SupportNoticesChanged?.Invoke();
    }

    private bool _adminSupportHasEntries;
    public bool HasAdminSupportEntries => _adminSupportHasEntries;

    public void SetAdminSupportHasEntries(bool hasEntries)
    {
        if (_adminSupportHasEntries == hasEntries)
            return;

        _adminSupportHasEntries = hasEntries;
        AdminSupportChanged?.Invoke();
    }

    public AppThemeMode GetTheme()
    {
        var value = _preferences.Get(ThemePreferenceKey, nameof(AppThemeMode.System));
        return Enum.TryParse<AppThemeMode>(value, out var mode) ? mode : AppThemeMode.System;
    }

    public bool IsOsDark()
    {
        try
        {
            return Application.Current?.RequestedTheme == AppTheme.Dark;
        }
        catch
        {
            return false;
        }
    }

    public bool IsDark()
    {
        return GetTheme() switch
        {
            AppThemeMode.Dark => true,
            AppThemeMode.Light => false,
            _ => IsOsDark()
        };
    }

    public void SetTheme(AppThemeMode mode)
    {
        _preferences.Set(ThemePreferenceKey, mode.ToString());
        ApplyToApplication();
        ThemeChanged?.Invoke();
    }

    public void ApplyToApplication()
    {
        try
        {
            var app = Application.Current;
            if (app is null)
                return;

            app.UserAppTheme = GetTheme() switch
            {
                AppThemeMode.Light => AppTheme.Light,
                AppThemeMode.Dark => AppTheme.Dark,
                _ => AppTheme.Unspecified
            };
        }
        catch
        {
            // No MAUI window in unit tests
        }
    }

    #endregion

    #region NAVROZ GREETING

    public bool IsNavroz(int currentYear, int currentMonth, int currentDay)
    {
        var lastYear = _preferences.Get(NavrozYearKey, 0);

        if (currentYear > lastYear && currentMonth == 0 && currentDay >= 0)
        {
            _preferences.Set(NavrozYearKey, currentYear);
            return true;
        }

        return false;
    }

    #endregion
}
