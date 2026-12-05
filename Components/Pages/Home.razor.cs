namespace NevApps.Components.Pages;

using Microsoft.AspNetCore.Components.Routing;
using Classes;
using MudBlazor;

public partial class Home
{
    private int activeTab = 1, _paneKey;
    private bool _mileageMounted,
        _ready,
        _reloading,
        firstLaunch,
        isExpense,
        isAutoPay,
        isMileage,
        isShenshai,
        isSteps,
        showAnnouncement,
        isEmpty,
        showDashboard;

    private bool UseDashboardIcons =>
        (isExpense ? 1 : 0) + (isAutoPay ? 1 : 0) + (isMileage ? 1 : 0) + (isShenshai ? 1 : 0) +
        (isSteps ? 1 : 0) >= 4;

    protected override void OnInitialized()
    {
        NavigationManager.LocationChanged += OnLocationChanged;
    }

    protected override async Task OnInitializedAsync()
    {
        try
        {
            await LoadDashboardAsync(true);
        }
        catch (Exception ex)
        {
            LoggerService.Log($"OnInitializedAsync - {GetType().FullName}", ex);
            Snackbar.Add(Constants.OnLoadErrorMessage, Severity.Error);
        }
        finally
        {
            _ready = true;
        }
    }

    private async Task LoadDashboardAsync(bool setDefaultTab)
    {
        var Settings = await SettingsService.GetSettingsAsync();
        firstLaunch = Settings.Count <= 1;
        if (firstLaunch)
            return;

        var autoPayments = await ExpenseTrackerService.GetAutoPayments(true);
        if (autoPayments != null && autoPayments.Count() > 0)
            await UpdateAutoPay(autoPayments);

        showDashboard = await SettingsService.CheckDashboardAsync();
        (isExpense, isAutoPay, isMileage, isShenshai) = await SettingsService.CheckDashboardCountsAsync();
        var features = await SettingsService.GetFeaturesAsync();
        isSteps = features.isStepsEnabled && (await StepsTrackerService.GetAllSessionsAsync()).Count > 0;

        if (setDefaultTab || !IsTabAvailable(activeTab))
        {
            if (isExpense)
                activeTab = 1;
            else if (isAutoPay)
                activeTab = 2;
            else if (isMileage)
                activeTab = 3;
            else if (isShenshai)
                activeTab = 4;
            else if (isSteps)
                activeTab = 5;
            else
                activeTab = 0;
        }

        showAnnouncement = await SettingsService.CheckNewAnnouncement();

        isEmpty = !isExpense && !isMileage && !isAutoPay && !isShenshai && !isSteps;
        if (isMileage)
        {
            if (activeTab == 3)
                _mileageMounted = true;
            MileageTrackerService.WarmDashboard();
        }
    }

    private async Task OnPullRefresh()
    {
        if (_reloading)
            return;

        _reloading = true;
        try
        {
            await LoadDashboardAsync(false);
            _paneKey++;
        }
        catch (Exception ex)
        {
            LoggerService.Log($"OnPullRefresh - {GetType().FullName}", ex);
            Snackbar.Add(Constants.OnLoadErrorMessage, Severity.Error);
        }
        finally
        {
            _reloading = false;
        }
    }

    private void TrackDashboardTab()
    {
        if (activeTab == 3)
            _mileageMounted = true;
    }

    private bool IsTabAvailable(int tab)
    {
        return tab switch
        {
            1 => isExpense,
            2 => isAutoPay,
            3 => isMileage,
            4 => isShenshai,
            5 => isSteps,
            _ => false
        };
    }

    private void OnLocationChanged(object? sender, LocationChangedEventArgs e)
    {
        if (!_ready || !IsDashboardPath())
            return;

        _ = InvokeAsync(TryReloadDashboardAsync);
    }

    private bool IsDashboardPath()
    {
        var path = "/" + NavigationManager.ToBaseRelativePath(NavigationManager.Uri);
        if (path.Length > 1)
            path = path.TrimEnd('/');
        return string.Equals(path, NavSections.Home, StringComparison.OrdinalIgnoreCase);
    }

    private async Task TryReloadDashboardAsync()
    {
        if (_reloading || !StateService.DashboardReload)
            return;

        StateService.DashboardReload = false;
        _reloading = true;
        try
        {
            await LoadDashboardAsync(false);
            _paneKey++;
            StateHasChanged();
        }
        catch (Exception ex)
        {
            LoggerService.Log($"TryReloadDashboardAsync - {GetType().FullName}", ex);
            Snackbar.Add(Constants.OnLoadErrorMessage, Severity.Error);
        }
        finally
        {
            _reloading = false;
        }
    }

    public void Dispose()
    {
        NavigationManager.LocationChanged -= OnLocationChanged;
    }

    private async Task UpdateAutoPay(List<NevDBClass.Models.ExpenseTracker> autoPayments)
    {
        var today = DateOnly.FromDateTime(DateTime.Now);
        foreach (var payment in autoPayments!)
            if (payment.AutoPayDate.HasValue && payment.AutoPayDate.Value <= today &&
                !string.IsNullOrEmpty(payment.Frequency))
                try
                {
                    var id = payment.Id;
                    var oldDate = payment.Date;

                    //Insert new entry
                    payment.Id = 0;
                    payment.Date = payment.AutoPayDate.Value;
                    payment.AutoPayDate =
                        ExpenseTrackerService.GetNextDate(payment.AutoPayDate.Value, payment.Frequency);
                    var n = await ExpenseTrackerService.UpdateAutoPaymentsAsync(payment);

                    //Update previous entry
                    payment.Id = id;
                    payment.Date = oldDate;
                    payment.AutoPayDate = null;
                    payment.AutoPay = null;
                    payment.Frequency = null;
                    n = await ExpenseTrackerService.UpdateAutoPaymentsAsync(payment);

                    if (n > 0)
                        Snackbar.Add($"Auto payment for {payment.Detail} updated.", Severity.Info);
                }
                catch (Exception ex)
                {
                    Snackbar.Add(ex.ToString(), Severity.Error);
                }
    }
}
