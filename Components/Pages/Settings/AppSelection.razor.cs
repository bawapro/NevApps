namespace NevApps.Components.Pages.Settings;

using Microsoft.AspNetCore.Components;
using Classes;
using MudBlazor;

public partial class AppSelection
{
    private bool IsExpenseEnabled, IsMileageEnabled, IsShenshaiEnabled, showShenshai, IsStepsEnabled;
    private Window? _window;
    private List<(string Label, string Value, bool On)> accessStatuses = [], switchStatuses = [];

    private Color ToggleExpenseColor = Color.Surface,
        ToggleMileageColor = Color.Surface,
        ToggleShenshaiColor = Color.Surface,
        ToggleStepsColor = Color.Surface;

    [Parameter] public EventCallback<bool> ExpenseEnabled { get; set; }
    [Parameter] public EventCallback<bool> MileageEnabled { get; set; }
    [Parameter] public EventCallback<bool> ShenshaiEnabled { get; set; }
    [Parameter] public EventCallback<bool> StepsEnabled { get; set; }

    protected override async Task OnInitializedAsync()
    {
        try
        {
            (IsExpenseEnabled, IsMileageEnabled, IsShenshaiEnabled, IsStepsEnabled) =
                await SettingsService.GetFeaturesAsync();

            if ((!IsExpenseEnabled && !IsMileageEnabled && !IsStepsEnabled) || IsShenshaiEnabled)
                showShenshai = true;

            await ExpenseEnabled.InvokeAsync(IsExpenseEnabled);
            await MileageEnabled.InvokeAsync(IsMileageEnabled);
            await ShenshaiEnabled.InvokeAsync(IsShenshaiEnabled);
            await StepsEnabled.InvokeAsync(IsStepsEnabled);

            ToggleExpenseColor = IsExpenseEnabled ? Color.Success : Color.Surface;
            ToggleMileageColor = IsMileageEnabled ? Color.Success : Color.Surface;
            ToggleShenshaiColor = IsShenshaiEnabled ? Color.Success : Color.Surface;
            ToggleStepsColor = IsStepsEnabled ? Color.Success : Color.Surface;
            await RefreshPermissionStatuses();
            _window = Application.Current?.Windows.FirstOrDefault();
            if (_window != null)
            {
                _window.Resumed -= OnAppResumed;
                _window.Resumed += OnAppResumed;
            }
        }
        catch (Exception ex)
        {
            LoggerService.Log($"OnInitializedAsync - {GetType().FullName}", ex);
            Snackbar.Add(Constants.OnLoadErrorMessage, Severity.Error);
        }
    }

    private async Task OnExpenseChanged(bool value)
    {
        IsExpenseEnabled = value;
        ToggleExpenseColor = value ? Color.Success : Color.Surface;
        await ExpenseEnabled.InvokeAsync(value);
    }

    private async Task OnMileageChanged(bool value)
    {
        IsMileageEnabled = value;
        ToggleMileageColor = value ? Color.Success : Color.Surface;
        await MileageEnabled.InvokeAsync(value);
    }

    private async Task OnStepsChanged(bool value)
    {
        if (value)
        {
            // 1. Prominent Disclosure required by Google before triggering system permission
            var result = await DialogService.ShowMessageBoxAsync(
                "Location & Motion Permission Notice",
                "NevApps collects location data only while a Step Tracker session is ON, including in the background, to enable distance, route recording, and place names.",
                "Agree");

            if (result != true)
            {
                // User declined the disclosure: force switch to OFF
                IsStepsEnabled = false;
                ToggleStepsColor = Color.Surface;
                StateHasChanged();
                await StepsEnabled.InvokeAsync(false);
                return;
            }

            await CheckPermissions();
        }

        IsStepsEnabled = value;
        ToggleStepsColor = value ? Color.Success : Color.Surface;
        StateHasChanged();
        await StepsEnabled.InvokeAsync(value);
    }

    private async Task CheckPermissions()
    {
        var locationStatus = await Permissions.CheckStatusAsync<Permissions.LocationWhenInUse>();
        if (locationStatus != PermissionStatus.Granted)
            await Permissions.RequestAsync<Permissions.LocationWhenInUse>();

        await Permissions.CheckStatusAsync<Permissions.LocationAlways>();
        await IsMotionEnabled();
        await RefreshPermissionStatuses();
        StateHasChanged();

        var instructions = DeviceInfo.Platform == DevicePlatform.Android
            ? "1. Change Location permission to <b>'Allow all the time'</b>.<br/>2. Enable <b>Background Activity</b> under Battery usage."
            : "1. Change Location permission to <b>'Always'</b>.<br/>2. Turn on <b>Background App Refresh</b>.<br/>" +
              "3. Ensure <b>Motion & Fitness</b> is turned ON.";

        var runSettingsSetup = await DialogService.ShowMessageBoxAsync(
            "Enable Background Services",
            new MarkupString(
                "To ensure seamless tracking, please complete these manual adjustments inside phone Settings:<br/><br/>" +
                $"{instructions}<br/><br/>"
            ),
            "Open Settings",
            cancelText: "Cancel"
        );

        if (runSettingsSetup == true)
            AppInfo.Current.ShowSettingsUI();
    }

    private async Task<bool> IsMotionEnabled()
    {
        // 1. Initialize a fallback status for iOS so the final 'if' statement doesn't break
        var motionStatus = PermissionStatus.Granted;

#if ANDROID
            // 2. This code ONLY executes and looks for the custom class when building for Android
            motionStatus = await Permissions.CheckStatusAsync<global::NevApps.ActivityRecognitionPermission>();

            if (motionStatus != PermissionStatus.Granted)
            motionStatus = await Permissions.RequestAsync<global::NevApps.ActivityRecognitionPermission>();
#elif IOS
            // 3. This code ONLY executes when building for iOS
            // We query Apple's native CoreMotion permission engine directly
            var motionAuthorization = CoreMotion.CMPedometer.AuthorizationStatus;

            if (motionAuthorization == CoreMotion.CMAuthorizationStatus.Authorized)
            {
                motionStatus = PermissionStatus.Granted;
            }
            else if (motionAuthorization == CoreMotion.CMAuthorizationStatus.Denied ||
                     motionAuthorization == CoreMotion.CMAuthorizationStatus.Restricted)
            {
                motionStatus = PermissionStatus.Denied;
            }
            else
            {
                try
                {
                    using var pedometer = new CoreMotion.CMPedometer();
                    var tcs = new TaskCompletionSource<PermissionStatus>();

                    // Querying a tiny window of time forces iOS to trigger the native prompt
                    pedometer.QueryPedometerData(Foundation.NSDate.Now.AddSeconds(-1), Foundation.NSDate.Now, (data, error) =>
                    {
                        // The moment the user acts on the pop-up, this callback fires
                        var updatedStatus = CoreMotion.CMPedometer.AuthorizationStatus;
                        tcs.SetResult(updatedStatus == CoreMotion.CMAuthorizationStatus.Authorized
                            ? PermissionStatus.Granted
                            : PermissionStatus.Denied);
                    });

                    // Wait for the user to click "Allow" or "Don't Allow" on the pop-up
                    motionStatus = await tcs.Task;
                }
                catch
                {
                    // Fallback safety
                    motionStatus = PermissionStatus.Denied;
                }
            }

#endif
        return motionStatus == PermissionStatus.Granted;
    }

    private void OpenAppSettings()
    {
        AppInfo.Current.ShowSettingsUI();
    }

    private void OnAppResumed(object? sender, EventArgs e)
    {
        _ = InvokeAsync(async () =>
        {
            await RefreshPermissionStatuses();
            StateHasChanged();
        });
    }

    public void Dispose()
    {
        if (_window != null)
            _window.Resumed -= OnAppResumed;
    }

    private async Task RefreshPermissionStatuses()
    {
        var whenInUse = await Permissions.CheckStatusAsync<Permissions.LocationWhenInUse>() ==
                        PermissionStatus.Granted;
        var always = await Permissions.CheckStatusAsync<Permissions.LocationAlways>() == PermissionStatus.Granted;
        var locationValue = always ? "ALWAYS" : whenInUse ? "WHILE USING" : "OFF";
        var motion = await IsMotionGranted();
        var background = IsBackgroundActivityEnabled();
        var camera = await Permissions.CheckStatusAsync<Permissions.Camera>() == PermissionStatus.Granted;

        accessStatuses =
        [
            ("Location", locationValue, always),
            ("Background", background ? "ACTIVE" : "DISABLED", background)
        ];

        var switches = new List<(string Label, string Value, bool On)>
        {
            ("Motion", motion ? "ON" : "OFF", motion),
            ("Camera", camera ? "ON" : "OFF", camera)
        };

#if ANDROID
            var storage = await Permissions.CheckStatusAsync<Permissions.StorageRead>() == PermissionStatus.Granted;
            switches.Add(("Storage", storage ? "ON" : "OFF", storage));
#endif

        switchStatuses = switches;
    }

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

    private static bool IsBackgroundActivityEnabled()
    {
#if IOS
            return UIKit.UIApplication.SharedApplication.BackgroundRefreshStatus == UIKit.UIBackgroundRefreshStatus.Available;
#elif ANDROID
            var context = Android.App.Application.Context;
            var activityManager =
 (Android.App.ActivityManager)context.GetSystemService(Android.Content.Context.ActivityService);
            return activityManager == null || !activityManager.IsBackgroundRestricted;
#else
        return true;
#endif
    }

    private async Task OnShenshaiChanged(bool value)
    {
        if (value)
        {
            // 1. Prominent Disclosure required by Google before requesting Location for Sunrise calculations
            var result = await DialogService.ShowMessageBoxAsync(
                "Location Access Notice",
                "NevApps accesses your location to calculate accurate Sunrise and Sunset times for the Shahenshahi Calendar. Your location is processed in real-time and is never stored, retained, or shared.",
                "Agree");

            if (result != true)
            {
                // User declined the disclosure: force switch to OFF
                IsShenshaiEnabled = false;
                ToggleShenshaiColor = Color.Surface;
                StateHasChanged();
                await ShenshaiEnabled.InvokeAsync(false);
                return;
            }

            // 2. Check & Request Native System Permissions
            var locationStatus = await Permissions.CheckStatusAsync<Permissions.LocationWhenInUse>();
            if (locationStatus != PermissionStatus.Granted)
            {
                locationStatus = await Permissions.RequestAsync<Permissions.LocationWhenInUse>();
                if (locationStatus != PermissionStatus.Granted)
                {
                    IsShenshaiEnabled = false;
                    ToggleShenshaiColor = Color.Surface;
                    StateHasChanged();
                    await ShenshaiEnabled.InvokeAsync(false);
                    return;
                }
            }
        }

        IsShenshaiEnabled = value;
        ToggleShenshaiColor = value ? Color.Success : Color.Surface;
        StateHasChanged();
        await ShenshaiEnabled.InvokeAsync(value);
    }
}