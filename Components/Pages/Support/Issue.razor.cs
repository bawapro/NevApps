namespace NevApps.Components.Pages.Support;

using Microsoft.AspNetCore.Components;
using System.Text.Json;
using Classes;
using MudBlazor;

public partial class Issue
{
    private bool isLoading = true, replyDialogOpen;
    private string currentMessage = "", replyText = "";
    private Dictionary<string, object>? currentItem;
    private List<Dictionary<string, object>> issues = new();
    [Parameter] public int ReloadToken { get; set; }
    [Parameter] public EventCallback<int> IssueCountChanged { get; set; }

    private int _loadedToken = -1;

    protected override async Task OnParametersSetAsync()
    {
        if (ReloadToken == _loadedToken)
            return;

        _loadedToken = ReloadToken;
        await LoadIssues();
    }

    private async Task LoadIssues()
    {
        isLoading = true;

        try
        {
            var response = await NevAPIService.LoadIssuesAsync();
            issues = response?.Items ?? new List<Dictionary<string, object>>();
        }
        catch (Exception ex)
        {
            LoggerService.Log($"LoadIssues - {GetType().FullName}", ex);
            Snackbar.Add($"Failed to load: {ex.Message}", Severity.Error);
        }

        isLoading = false;
        await IssueCountChanged.InvokeAsync(issues.Count);
    }

    private void OpenViewDialog(Dictionary<string, object> item)
    {
        currentItem = item;
        currentMessage = ReadRaw(item);
        if (string.IsNullOrWhiteSpace(currentMessage))
            currentMessage = "No message content";
        replyText = "";
        replyDialogOpen = true;
    }

    private static string ExceptionPreview(Dictionary<string, object> item)
    {
        var text = ReadRaw(item);
        foreach (var line in text.Split('\n'))
        {
            var trimmed = line.Trim();
            if (trimmed.StartsWith("Exception:", StringComparison.Ordinal) ||
                trimmed.StartsWith("Issue:", StringComparison.Ordinal))
                return trimmed;
        }

        return string.IsNullOrWhiteSpace(text) ? "—" : "No exception text";
    }

    private static string ReadRaw(Dictionary<string, object> item)
    {
        if (!item.TryGetValue("rawContent", out var value) || value is null)
            return "";

        if (value is JsonElement element)
            return element.ValueKind == JsonValueKind.String
                ? element.GetString() ?? ""
                : element.GetRawText();

        return value.ToString() ?? "";
    }

    private async Task OnSubmit()
    {
        if (currentItem == null)
            return;

        try
        {
            var replyPayload = new
            {
                UserId = currentItem["blobName"].ToString()!.Replace(".txt", ""),
                BlobType = "issue",
                IsRead = true,
                Message = replyText.Trim(),
                Status = "D"
            };

            var response = await NevAPIService.SendDevFeedbackAndIssueReplyAsync(replyPayload);

            if (response.IsSuccessStatusCode)
            {
                Snackbar.Add(Constants.ReplySentMessage, Severity.Success);
                replyDialogOpen = false;
                replyText = "";
                await LoadIssues();
                StateHasChanged();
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
    }

    private async Task CopyToClipboard(Dictionary<string, object> item)
    {
        item.TryGetValue("rawContent", out var content);
        await Clipboard.SetTextAsync(content!.ToString());
        Snackbar.Add(Constants.CopiedToClipboardMessage, Severity.Success);
    }
}