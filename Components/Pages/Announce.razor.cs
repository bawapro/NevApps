namespace NevApps.Components.Pages;

using Classes;
using MudBlazor;

public partial class Announce
{
    private bool isLoading;
    private List<Dictionary<string, object>> broadcasts = new();
    private Dictionary<string, object>? selectedBroadcast;

    // Store seen IDs locally to drive instant UI updates
    private HashSet<string> readAnnouncementIds = new();

    protected override async Task OnInitializedAsync()
    {
        isLoading = true;

        try
        {
            // 1. Fetch read status settings from local DB
            var settings = await SettingsService.GetSettingsAsync();

            // Items with IsEnabled == 0 are marked as SEEN/READ
            readAnnouncementIds = settings
                .Where(s => s.SettingKey == "announcement" && s.IsEnabled == 0)
                .Select(s => s.SettingValue)
                .ToHashSet();

            // 2. Load announcements from API
            var response = await NevAPIService.GetBroadcastsAsync();
            if (response?.Items != null)
                broadcasts = response.Items.SelectMany(innerList => innerList).ToList();
        }
        catch (Exception ex)
        {
            LoggerService.Log($"OnInitializedAsync - {GetType().FullName}", ex);
            Snackbar.Add(Constants.OnLoadErrorMessage, Severity.Error);
        }

        isLoading = false;
    }

    private bool IsAnnouncementUnread(string id)
    {
        if (string.IsNullOrWhiteSpace(id)) return false;

        // If it's NOT in readAnnouncementIds, it's unread
        return !readAnnouncementIds.Contains(id);
    }

    private async Task ShowDetail(Dictionary<string, object> announcement)
    {
        selectedBroadcast = announcement;

        if (selectedBroadcast.TryGetValue("Id", out var idObj) && idObj != null)
        {
            var id = idObj.ToString() ?? string.Empty;
            if (!string.IsNullOrEmpty(id))
            {
                // Update local memory so returning to list immediately reflects read status
                readAnnouncementIds.Add(id);

                // Persist read status (IsEnabled = 0) in SQLite database
                await SettingsService.SeenAnnouncementAsync(id, true);
            }
        }
    }

    private async Task Back()
    {
        // When closing detail view, return to the announcements list
        selectedBroadcast = null;
    }
}