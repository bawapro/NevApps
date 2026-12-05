namespace NevApps.Components.Dialogs;

using Microsoft.AspNetCore.Components;
using Classes;
using MudBlazor;

public partial class Issue
{
    [CascadingParameter] private IMudDialogInstance MudDialog { get; set; } = default!;
    [Parameter] public string Title { get; set; } = "";

    private bool isLoading;
    private string devFeedback { get; set; } = string.Empty;

    protected override async Task OnInitializedAsync()
    {
        isLoading = true;
        try
        {
            var obj = await SettingsService.GetDevIssueReplyAsync();

            if (obj != null)
            {
                devFeedback = obj.SettingValue;
                await SettingsService.UpdateIssueAsync();
            }
        }
        catch (Exception ex)
        {
            LoggerService.Log($"OnInitializedAsync - {GetType().FullName}", ex);
            Snackbar.Add(Constants.OnLoadErrorMessage, Severity.Error);
        }

        isLoading = false;
        StateHasChanged();
    }

    private void Cancel()
    {
        MudDialog.Cancel();
    }
}