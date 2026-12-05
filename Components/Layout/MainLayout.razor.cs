namespace NevApps.Components.Layout;

using Microsoft.AspNetCore.Components.Routing;
using Classes;
using MudBlazor;

public partial class MainLayout
{
    private static readonly MudTheme _theme = new()
    {
        Typography = new Typography
        {
            Default = new DefaultTypography
            {
                FontFamily = ["Helvetica Neue", "Helvetica", "Arial", "sans-serif"]
            }
        }
    };

    private MudThemeProvider? _themeProvider;
    private SectionShell? _shell;
    private CancellationTokenSource? _remoteCts;
    private bool _isDarkMode, _observeSystem = true,
        showFeedbackBadge,
        showIssueBadge,
        showSupportNavigation,
        isExpenseTrackerOn,
        isMileageTrackerOn,
        isShenshaiOn,
        isStepsTrackerOn;
    private readonly bool showBadge = false;

    private string? currencyIcon;
    private bool useViewRoutes;

    private bool IsNavCompact => VisibleNavIconCount >= 6;
    private string AppBarCssClass => IsNavCompact ? "app-topbar app-topbar-compact" : "app-topbar";

    /// <summary>
    /// Brand title from ApplicationId: nevappsa → NevApps A, nevappsb → NevApps B, else NevApps.
    /// </summary>
    private static string BrandTitle
    {
        get
        {
            var id = AppInfo.PackageName ?? string.Empty;
            if (id.Contains("nevappsb", StringComparison.OrdinalIgnoreCase))
                return "NevApps B";
            if (id.Contains("nevappsa", StringComparison.OrdinalIgnoreCase))
                return "NevApps A";
            return "NevApps";
        }
    }

    private bool IsShellRoute =>
        NavSections.IsShellRoute(NavigationManager.ToBaseRelativePath(NavigationManager.Uri));

    private string LayoutCss =>
        (_isDarkMode ? "app-dark " : string.Empty) + (IsShellRoute ? "app-shell-layout" : "app-detail-layout");

    private string MainContentCss => IsShellRoute ? "app-main-shell" : "app-main-detail";

    private int VisibleNavIconCount
    {
        get
        {
            var count = 1; // Settings is always visible
            if (isExpenseTrackerOn || isMileageTrackerOn || isShenshaiOn)
                count++;
            if (isExpenseTrackerOn)
                count++;
            if (isMileageTrackerOn)
                count++;
            if (isShenshaiOn)
                count++;
            if (isStepsTrackerOn)
                count++;
            if (Constants.IsAdmin && showSupportNavigation)
                count++;
            return count;
        }
    }

    protected override void OnInitialized()
    {
        useViewRoutes = NavSections.IsViewRoute(NavigationManager.ToBaseRelativePath(NavigationManager.Uri));
        ApplyThemeFromState();
        StateService.ThemeChanged += OnThemePreferenceChanged;
        StateService.SupportNoticesChanged += OnSupportNoticesChanged;
        StateService.AdminSupportChanged += OnAdminSupportChanged;
        NavigationManager.LocationChanged += OnLocationChanged;
    }

    protected override async Task OnAfterRenderAsync(bool firstRender)
    {
        if (!firstRender || _themeProvider is null)
            return;

        if (StateService.GetTheme() != AppThemeMode.System)
            return;

        var systemDark = await _themeProvider.GetSystemDarkModeAsync();
        if (systemDark == _isDarkMode)
            return;

        _isDarkMode = systemDark;
        StateHasChanged();
    }

    protected override async Task OnInitializedAsync()
    {
        try
        {
            (currencyIcon, isExpenseTrackerOn, isMileageTrackerOn, isShenshaiOn, isStepsTrackerOn) =
                await SettingsService.GetNavStateAsync();

            if (!isExpenseTrackerOn && !isMileageTrackerOn && isStepsTrackerOn && !isShenshaiOn)
                NavigationManager.NavigateTo("/steps-tracker/add");
            else if (!isExpenseTrackerOn && !isMileageTrackerOn && isStepsTrackerOn && isShenshaiOn)
                NavigationManager.NavigateTo("/shenshai/view");
        }
        catch (Exception ex)
        {
            LoggerService.Log($"OnInitializedAsync - {GetType().FullName}", ex);
            Snackbar.Add(Constants.OnLoadErrorMessage, Severity.Error);
        }

        _remoteCts = new CancellationTokenSource();
        _ = LoadRemoteStartupAsync(_remoteCts.Token);
    }

    private async Task LoadRemoteStartupAsync(CancellationToken cancellationToken)
    {
        try
        {
            var isNevAPIOn = await NevAPIService.IsNevAPIAvailableAsync();
            if (!isNevAPIOn || cancellationToken.IsCancellationRequested)
                return;

            if (Constants.IsAdmin)
            {
                var feedbackResponse = await NevAPIService.LoadFeedbacksAsync();
                var issueResponse = await NevAPIService.LoadIssuesAsync();
                var hasEntries = feedbackResponse.Items.Count > 0 || issueResponse.Items.Count > 0;
                showSupportNavigation = hasEntries;
                StateService.SetAdminSupportHasEntries(hasEntries);
            }

            var Settings = await SettingsService.GetSettingsAsync();
            var response = await NevAPIService.GetBroadcastsAsync();

            if (response.Count > 0)
            {
                var announcements = response.Items
                    .SelectMany(innerList => innerList)
                    .OrderByDescending(a => a.ContainsKey("Id"))
                    .Where(a => a.ContainsKey("Status"))
                    .ToList();

                var announcementIds = Settings
                    .Where(s => s.SettingKey == "announcement")
                    .Select(s => s.SettingValue)
                    .ToHashSet();

                foreach (var announcement in announcements)
                {
                    if (!announcement.TryGetValue("Id", out var idObj))
                        continue;

                    var idValue = idObj?.ToString();
                    if (string.IsNullOrEmpty(idValue) || !announcementIds.Add(idValue))
                        continue;

                    await SettingsService.SeenAnnouncementAsync(idValue, false);
                }
            }

            if (await SettingsService.IsFeedbackGiven())
            {
                await GetDevFeedback();
                showFeedbackBadge = await SettingsService.ShowBadge("dev_feedback");
                showFeedbackBadge = Constants.IsAdmin ? false : showFeedbackBadge;
            }

            if (await SettingsService.IsIssueReported())
            {
                if (File.Exists(LoggerService.GetLogFilePath()))
                    File.Delete(LoggerService.GetLogFilePath());

                await GetDevReply();
                showIssueBadge = await SettingsService.ShowBadge("dev_issuereply");
                showIssueBadge = Constants.IsAdmin ? false : showIssueBadge;
            }

            if (!cancellationToken.IsCancellationRequested)
                await InvokeAsync(StateHasChanged);
        }
        catch (Exception ex)
        {
            LoggerService.Log($"LoadRemoteStartupAsync - {GetType().FullName}", ex);
        }
    }

    private Color GetIconColor(string path)
    {
        return NavigationManager.Uri.EndsWith(path, StringComparison.OrdinalIgnoreCase)
            ? Color.Warning
            : Color.Inherit;
    }

    private async Task GetDevFeedback()
    {
        try
        {
            var userId = await SettingsService.GetFeedbackUserIdAsync();
            var response = await NevAPIService.GetDevFeedbackAsync(userId);
            var feedbacks = response?.Items ?? new List<Dictionary<string, object>>();

            if (feedbacks.Count > 0)
                await SettingsService.SaveDevFeedbackAsync(feedbacks[0]["message"]?.ToString() ?? string.Empty);
        }
        catch (Exception ex)
        {
            Snackbar.Add($"Failed to load: {ex.Message}", Severity.Error);
        }
    }

    private async Task GetDevReply()
    {
        try
        {
            var userId = await SettingsService.GetIssueUserIdAsync();
            var response = await NevAPIService.GetDevReplyAsync(userId);
            var replies = response?.Items ?? new List<Dictionary<string, object>>();

            if (replies.Count > 0)
                await SettingsService.SaveDevIssueReplyAsync(replies[0]["message"]?.ToString() ?? string.Empty);
        }
        catch (Exception ex)
        {
            Snackbar.Add($"Failed to load: {ex.Message}", Severity.Error);
        }
    }

    private void NavigateTo(string path)
    {
        useViewRoutes = false;
        NavigationManager.NavigateTo(path);
        _shell?.Show(path);
    }

    private void GoBackDetail()
    {
        var path = "/" + NavigationManager.ToBaseRelativePath(NavigationManager.Uri);
        string parent;
        if (path.StartsWith("/expense-tracker", StringComparison.OrdinalIgnoreCase))
            parent = NavSections.Expense;
        else if (path.StartsWith("/mileage-tracker", StringComparison.OrdinalIgnoreCase))
            parent = NavSections.Mileage;
        else if (path.StartsWith("/steps-tracker", StringComparison.OrdinalIgnoreCase))
            parent = NavSections.Steps;
        else if (path.StartsWith("/reminders", StringComparison.OrdinalIgnoreCase) ||
                 path.StartsWith("/sunrisesunset", StringComparison.OrdinalIgnoreCase) ||
                 path.StartsWith("/shenshai", StringComparison.OrdinalIgnoreCase))
            parent = NavSections.Shenshai;
        else
            parent = NavSections.Home;

        NavigateTo(parent);
    }

    private void ApplyThemeFromState()
    {
        var mode = StateService.GetTheme();
        _observeSystem = mode == AppThemeMode.System;
        _isDarkMode = StateService.IsDark();
        StateService.ApplyToApplication();
    }

    private async void OnThemePreferenceChanged()
    {
        ApplyThemeFromState();
        await InvokeAsync(StateHasChanged);
    }

    private void OnAdminSupportChanged()
    {
        showSupportNavigation = StateService.HasAdminSupportEntries;
        _ = InvokeAsync(StateHasChanged);
    }

    private async void OnSupportNoticesChanged()
    {
        try
        {
            showFeedbackBadge = !Constants.IsAdmin && await SettingsService.ShowBadge("dev_feedback");
            showIssueBadge = !Constants.IsAdmin && await SettingsService.ShowBadge("dev_issuereply");
            await InvokeAsync(StateHasChanged);
        }
        catch (Exception ex)
        {
            LoggerService.Log("OnSupportNoticesChanged", ex);
        }
    }

    private void OnLocationChanged(object? sender, LocationChangedEventArgs e)
    {
        var path = NavigationManager.ToBaseRelativePath(e.Location);
        if (NavSections.IsViewRoute(path))
            useViewRoutes = true;
        else if (!NavSections.IsShellRoute(path))
            useViewRoutes = false;
        _ = InvokeAsync(StateHasChanged);
    }

    public void Dispose()
    {
        StateService.ThemeChanged -= OnThemePreferenceChanged;
        StateService.SupportNoticesChanged -= OnSupportNoticesChanged;
        StateService.AdminSupportChanged -= OnAdminSupportChanged;
        NavigationManager.LocationChanged -= OnLocationChanged;
        _remoteCts?.Cancel();
        _remoteCts?.Dispose();
        _remoteCts = null;
    }
}
