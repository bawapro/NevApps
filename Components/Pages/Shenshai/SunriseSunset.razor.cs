namespace NevApps.Components.Pages.Shenshai;

using Microsoft.AspNetCore.Components;
using System.Globalization;
using System.Text.Json;

public partial class SunriseSunset
{
    [Parameter] public string CurrentMoonEmoji { get; set; } = "";
    private bool _isLoading;
    private CancellationTokenSource? _cancellationToken;
    private string city = "", sunrise = "", sunset = "";

    public string Locality
    {
        get => city;
        set
        {
            if (city != value) city = value;
        }
    }

    public string Sunrise
    {
        get => sunrise;
        set
        {
            if (sunrise != value) sunrise = value;
        }
    }

    public string Sunset
    {
        get => sunset;
        set
        {
            if (sunset != value) sunset = value;
        }
    }

    protected override async Task OnInitializedAsync()
    {
        try
        {
            _isLoading = true;
            var isValid = await CheckPermission();
            if (isValid) (sunrise, sunset, city) = await GetSunriseSunset();

            _isLoading = false;
            StateHasChanged();
        }
        catch (Exception ex)
        {
            LoggerService.Log($"OnInitializedAsync - {GetType().FullName}", ex);
        }
    }

    private async Task<bool> CheckPermission()
    {
        var status = await Permissions.CheckStatusAsync<Permissions.LocationWhenInUse>();
        if (status != PermissionStatus.Granted)
        {
            status = await Permissions.RequestAsync<Permissions.LocationWhenInUse>();
            if (status != PermissionStatus.Granted)
                await DialogService.ShowMessageBoxAsync("Error",
                    "Location access is required for sunrise/sunset data.");
        }

        return status == PermissionStatus.Granted;
    }

    private async Task<(string sunrise, string sunset, string city)> GetSunriseSunset()
    {
        var cachedData = StateService.GetSunData();

        if (!cachedData.NeedsRefresh && !string.IsNullOrEmpty(cachedData.Sunrise))
            return (cachedData.Sunrise, cachedData.Sunset, cachedData.City);

        try
        {
            var (newSunrise, newSunset, newCity) = await CallSunriseSunsetApi();
            StateService.SetSunData(newSunrise, newSunset, newCity);
            return (newSunrise, newSunset, newCity);
        }
        catch (Exception)
        {
            return (cachedData.Sunrise, cachedData.Sunset, cachedData.City);
        }
    }

    private async Task<(string sunrise, string sunset, string city)> CallSunriseSunsetApi()
    {
        string sunrise = "", sunset = "", city = "";

        GeolocationRequest request = new(GeolocationAccuracy.Medium, TimeSpan.FromSeconds(10));
        using (_cancellationToken = new CancellationTokenSource())
        {
            if (request != null)
            {
                Location? myLocation = null;
                try
                {
                    myLocation = await Geolocation.GetLocationAsync(request, _cancellationToken.Token);
                }
                catch (PermissionException ex)
                {
                    await DialogService.ShowMessageBoxAsync("Error", ex.Message);
                }
                catch (FeatureNotEnabledException ex)
                {
                    await DialogService.ShowMessageBoxAsync("Error", "Feature not enabled - " + ex.Message);
                }
                catch (Exception ex)
                {
                    await DialogService.ShowMessageBoxAsync("Error", "Geolocation error - " + ex.Message);
                }

                using (var httpClient = new HttpClient())
                {
                    if (myLocation != null)
                    {
                        var placemarks =
                            await Geocoding.Default.GetPlacemarksAsync(myLocation.Latitude, myLocation.Longitude);

                        var placemark = placemarks?.FirstOrDefault();
                        city = placemark?.Locality ?? "";

                        var requestUri = "https://api.sunrise-sunset.org/json?lat=" + myLocation.Latitude +
                                         "&lng=" + myLocation.Longitude + "&tzid=" +
                                         TimeZoneInfo.Local.Id; //&tzid=America/Toronto
                        var response = await httpClient.GetAsync(requestUri);

                        if (response != null)
                        {
                            var json = await response.Content.ReadAsStringAsync();

                            if (!string.IsNullOrEmpty(json) && !json.Contains("Exception") &&
                                !json.Contains("error"))
                            {
                                var sunriseSunsetObj = JsonSerializer.Deserialize<Models.SunriseSunset>(json);

                                if (sunriseSunsetObj?.results != null)
                                {
                                    if (DateTime.TryParse(sunriseSunsetObj.results.sunrise,
                                            CultureInfo.InvariantCulture, DateTimeStyles.None,
                                            out var sunriseLocal))
                                        sunrise = sunriseLocal.ToShortTimeString();
                                    else
                                        sunrise = "N/A";

                                    if (DateTime.TryParse(sunriseSunsetObj.results.sunset,
                                            CultureInfo.InvariantCulture, DateTimeStyles.None, out var sunsetLocal))
                                        sunset = sunsetLocal.ToShortTimeString();
                                    else
                                        sunset = "N/A";
                                }
                            }
                        }
                    }
                }
            }
        }

        return (sunrise, sunset, city);
    }
}