namespace NevApps.Components.Pages.Support;

using Microsoft.AspNetCore.Components;
using Classes;
using MudBlazor;

public partial class Feedback
{
    private bool isLoading = true, isSubmitting, replyDialogOpen;
    private string currentMessage = "", replyText = "";
    private Dictionary<string, object>? currentItem;
    private List<Dictionary<string, object>> feedbacks = new();
    [Parameter] public int ReloadToken { get; set; }
    [Parameter] public EventCallback<int> FeedbackCountChanged { get; set; }

    private int _loadedToken = -1;

    protected override async Task OnParametersSetAsync()
    {
        if (ReloadToken == _loadedToken)
            return;

        _loadedToken = ReloadToken;
        await LoadFeedbacks();
    }

    private async Task LoadFeedbacks()
    {
        isLoading = true;

        try
        {
            var response = await NevAPIService.LoadFeedbacksAsync();
            feedbacks = response?.Items ?? new List<Dictionary<string, object>>();
        }
        catch (Exception ex)
        {
            LoggerService.Log($"LoadFeedbacks - {GetType().FullName}", ex);
            Snackbar.Add($"Failed to load: {ex.Message}", Severity.Error);
        }

        isLoading = false;
        await FeedbackCountChanged.InvokeAsync(feedbacks.Count);
    }

    private void OpenViewDialog(Dictionary<string, object> item)
    {
        currentItem = item;
        currentMessage = item.TryGetValue("message", out var msgValue)
            ? msgValue?.ToString() ?? "No message content"
            : "No message content";
        replyText = "";
        replyDialogOpen = true;
    }

    private async Task OnSubmit()
    {
        if (currentItem == null || string.IsNullOrWhiteSpace(replyText))
            return;

        isSubmitting = true;

        try
        {
            var replyPayload = new
            {
                UserId = currentItem["userId"].ToString(),
                BlobType = "feedback",
                Message = replyText.Trim(),
                Status = "D"
            };

            var response = await NevAPIService.SendDevFeedbackAndIssueReplyAsync(replyPayload);

            if (response.IsSuccessStatusCode)
            {
                Snackbar.Add(Constants.ReplySentMessage, Severity.Success);
                replyDialogOpen = false;
                replyText = "";
                await LoadFeedbacks();
            }
            else
            {
                var error = await response.Content.ReadAsStringAsync();
                Snackbar.Add($"Reply failed: {error}", Severity.Error);
            }
        }
        catch (Exception ex)
        {
            Snackbar.Add($"Error: {ex.Message}", Severity.Error);
        }

        isSubmitting = false;
    }
}