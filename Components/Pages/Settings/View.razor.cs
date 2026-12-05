namespace NevApps.Components.Pages.Settings;

using Classes;
using MudBlazor;
using NevDBClass.Models;
using System.Reflection;
using static Models.Settings;

public partial class View
{
    private bool isExpense, isMileage, isShenshai, isStep, isEmpty, isHome, showSupportIcon, isFeedback, isReply;
    private readonly bool isEditMode = false;
    private string? appVersion, releaseDate;
    private List<string>? vehicles, categories, additionalCurrencies;
    private Country? selectedCountry;
    private int refreshKey;

    protected override async Task OnInitializedAsync()
    {
        await LoadSettingsAsync();
    }

    private async Task OnPullRefresh()
    {
        await LoadSettingsAsync();
        refreshKey++;
    }

    private async Task LoadSettingsAsync()
    {
        try
        {
            var Settings = await SettingsService.GetSettingsAsync();
            additionalCurrencies = await SettingsService.GetExtraCurrencyCodesAsync();
            isEmpty = Settings.Count == 0;
            if (!isEmpty)
            {
                isExpense = Convert.ToBoolean(Settings
                    .FirstOrDefault(x => x.SettingKey == "expensetracker")?.IsEnabled ?? 0);
                isMileage = Convert.ToBoolean(Settings
                    .FirstOrDefault(x => x.SettingKey == "mileagetracker")?.IsEnabled ?? 0);
                isShenshai = Convert.ToBoolean(Settings
                    .FirstOrDefault(x => x.SettingKey == "shenshaicalendar")?.IsEnabled ?? 0);
                isStep = Convert.ToBoolean(Settings
                    .FirstOrDefault(x => x.SettingKey == "stepstracker")?.IsEnabled ?? 0);
            }

            var assembly = Assembly.GetExecutingAssembly();
            var version = assembly.GetName().Version;

            if (version != null)
            {
                appVersion = $"{version.Major}.{version.Minor}.{version.Build}";
                releaseDate = GetReleaseDate();
            }
        }
        catch (Exception ex)
        {
            LoggerService.Log($"OnInitializedAsync - {GetType().FullName}", ex);
            Snackbar.Add(Constants.OnLoadErrorMessage, Severity.Error);
        }
    }

    private void OnExpenseChanged(bool value)
    {
        isExpense = value;
        StateHasChanged();
    }

    private void OnMileageChanged(bool value)
    {
        isMileage = value;
        StateHasChanged();
    }

    private void OnShenshaiChanged(bool value)
    {
        isShenshai = value;
        StateHasChanged();
    }

    private void OnStepChanged(bool value)
    {
        isStep = value;
        StateHasChanged();
    }

    private void OnCountryChanged(Country? newCountry)
    {
        selectedCountry = newCountry;
        StateHasChanged();
    }

    private void OnAdditionalCurrenciesChanged(List<string> currencies)
    {
        additionalCurrencies = currencies;
        StateHasChanged();
    }

    private void OnVehicleAdded(List<string>? lst)
    {
        vehicles = lst;
        StateHasChanged();
    }

    private void OnCategoryChanged(List<string>? lst)
    {
        categories = lst;
        StateHasChanged();
    }

    private void OnStartLocationChanged(bool value)
    {
        isHome = value;
        StateHasChanged();
    }

    private void OnFeedbackReceived(bool value)
    {
        showSupportIcon = value;
        isFeedback = value;
        StateHasChanged();
    }

    private void OnReplyReceived(bool value)
    {
        showSupportIcon = value;
        isReply = value;
        StateHasChanged();
    }

    private async Task OnSubmit()
    {
        //Always add a new setting at three places below, because before inserting deletion takes place.
        try
        {
            var n = 0;

            //Expense Tracker will be visible if all are set to false by default
            if (!isExpense && !isMileage && !isShenshai && !isStep) isExpense = true;

            if (isExpense && categories == null)
                categories = new List<string> { "" };

            if ((isExpense || isMileage) && (selectedCountry == null || selectedCountry.Code == ""))
            {
                var confirm = await DialogService.ShowMessageBoxAsync("Confirm",
                    "No country entered. You will not be able to use the selected tracker feature. Continue?",
                    "Yes", cancelText: "No");

                if (confirm != true) return;

                selectedCountry = new Country
                {
                    Code = "",
                    Continent = "",
                    CurrencyCode = "",
                    CurrencySymbol = "",
                    Name = "NA"
                };
            }

            if (isMileage && (vehicles == null || vehicles.Count == 0))
            {
                var confirm = await DialogService.ShowMessageBoxAsync("Confirm",
                    "No vehicle entered. You will not be able to use the Mileage-Tracker feature. Continue?", "Yes",
                    cancelText: "No");

                if (confirm != true) return;

                vehicles = new List<string> { "NA" };
            }

            if ((!isMileage || (vehicles != null && vehicles.Count > 0)) &&
                ((!isExpense && !isMileage) || selectedCountry != null))
            {
                var settings = new List<Setting>();
                settings.Add(new Setting
                    { SettingKey = "expensetracker", SettingValue = "", IsEnabled = isExpense ? 1 : 0 });
                settings.Add(new Setting
                    { SettingKey = "mileagetracker", SettingValue = "", IsEnabled = isMileage ? 1 : 0 });
                settings.Add(new Setting
                    { SettingKey = "shenshaicalendar", SettingValue = "", IsEnabled = isShenshai ? 1 : 0 });
                settings.Add(new Setting
                    { SettingKey = "stepstracker", SettingValue = "", IsEnabled = isStep ? 1 : 0 });
                if (isExpense || isMileage)
                {
                    settings.Add(new Setting
                        { SettingKey = "country", SettingValue = selectedCountry!.Name, IsEnabled = 1 });
                    settings.Add(new Setting
                        { SettingKey = "currency", SettingValue = selectedCountry.CurrencyCode, IsEnabled = 1 });
                }

                if (isExpense)
                    settings.Add(new Setting
                        { SettingKey = "category", SettingValue = string.Join(',', categories!), IsEnabled = 1 });

                if (isMileage)
                    foreach (var v in vehicles!)
                        if (v != "NA")
                            settings.Add(new Setting { SettingKey = "vehicle", SettingValue = v, IsEnabled = 1 });

                settings.Add(new Setting
                    { SettingKey = "startlocation", SettingValue = isHome ? "Home" : "", IsEnabled = 1 });
                settings.Add(new Setting { SettingKey = "nevapi", SettingValue = "", IsEnabled = 1 });

                var clearVehicles = isMileage && !settings.Any(setting => setting.SettingKey == "vehicle");
                n = await SettingsService.SaveSettingsAsync(clearVehicles, settings.ToArray());
                await SettingsService.SaveExtraCurrencyCodesAsync(additionalCurrencies ?? new List<string>());
            }

            if (n > 0)
            {
                Snackbar.Add("Settings updated.", Severity.Success);
                NavigationManager.NavigateTo(NavigationManager.Uri, true);
            }
            else
            {
                Snackbar.Add("Failed to save.", Severity.Error);
            }
        }
        catch (Exception ex)
        {
            LoggerService.Log($"OnSubmit - {GetType().FullName}", ex);
            Snackbar.Add(Constants.OnLoadErrorMessage, Severity.Error);
        }
    }

    public static string GetReleaseDate()
    {
#if ANDROID
            try
            {
            // Get context safely (works in MAUI pages/activities)
            var context = Platform.CurrentActivity ?? global::Android.App.Application.Context;
            if (context == null) return "Unknown";

            var packageManager = context.PackageManager;
            if (packageManager == null) return "Unknown";

            var packageName = context.PackageName;
            if (string.IsNullOrEmpty(packageName)) return "Unknown";

            var packageInfo = packageManager.GetPackageInfo(packageName!, 0);

            if (packageInfo != null)
            {
            // LastUpdateTime is milliseconds since Unix epoch
            // This is updated on install/update from Play or sideload
            long timestampMs = packageInfo.LastUpdateTime;

            var buildDateUtc = DateTimeOffset.FromUnixTimeMilliseconds(timestampMs).UtcDateTime;

            // Convert to local time if you prefer Toronto/EST view
            var localDate = buildDateUtc.ToLocalTime();

            return localDate.ToString("yyyy-MM-dd"); // or "yyyy-MM-dd HH:mm" for time
            }
            }
            catch
            {
            // Fallback on error (permissions rare for own package, but safe)
            }
#elif IOS
            try
            {
                // On iOS, find the path to the app's main Info.plist configuration file
                var bundlePath = Foundation.NSBundle.MainBundle.BundlePath;
                var plistPath = Path.Combine(bundlePath, "Info.plist");

                if (File.Exists(plistPath))
                {
                    // Fetch the physical file creation/modification time set during installation
                    var modificationDate = File.GetLastWriteTime(plistPath);
                    return modificationDate.ToString("yyyy-MM-dd");
                }
            }
            catch
            {
                // Fallback to generic handling on failure
            }
#endif

        // Non-Android platforms or fallback
        return "Unknown";
    }
}
