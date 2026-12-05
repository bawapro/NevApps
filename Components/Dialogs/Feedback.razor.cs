namespace NevApps.Components.Dialogs;

using Microsoft.AspNetCore.Components;
using Classes;
using MudBlazor;

public partial class Feedback
{
    [CascadingParameter] private IMudDialogInstance MudDialog { get; set; } = default!;
    [Parameter] public string Title { get; set; } = "";
    [Parameter] public bool isView { get; set; }

    private bool isFeedbackSent, isLoading, isSubmitting;
    private string devFeedback { get; set; } = string.Empty;
    private string feedback = "";

    protected override async Task OnInitializedAsync()
    {
        isLoading = true;
        try
        {
            var userFeedback = await SettingsService.GetUserFeedbackAsync();

            if (userFeedback.Length > 0)
            {
                isFeedbackSent = true;
                feedback = userFeedback;
            }

            var reply = await SettingsService.GetDevFeedbackAsync();
            if (!string.IsNullOrWhiteSpace(reply?.SettingValue))
            {
                devFeedback = reply.SettingValue;
                isView = true;
                isFeedbackSent = true;
                if (reply.IsEnabled == 1)
                    await SettingsService.UpdateFeedbackAsync();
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

    private async Task Submit()
    {
        isSubmitting = true;

        var payload = new
        {
            UserId = await SettingsService.GetUserIdAsync() + $"_{DateTime.Now:yyyyMMddHHmmss}",
            Message = feedback.Trim(),
            AppVersion = AppInfo.VersionString ?? "unknown",
            Platform = DeviceInfo.Platform.ToString(),
            Version = DeviceInfo.VersionString,
            DeviceInfo.Manufacturer,
            DeviceInfo.Model,
            Idiom = DeviceInfo.Idiom.ToString(),
            Density = DeviceDisplay.MainDisplayInfo.Density.ToString("F2"),
            ScreenWidth = DeviceDisplay.MainDisplayInfo.Width.ToString(),
            ScreenHeight = DeviceDisplay.MainDisplayInfo.Height.ToString()
        };

        try
        {
            var response = await NevAPIService.SendFeedbackAsync(payload);

            if (response.IsSuccessStatusCode)
            {
                Snackbar.Add("Feedback sent!", Severity.Success);
                await SettingsService.SaveFeedbackAsync(payload.UserId, feedback);
                feedback = "";
            }
            else
            {
                Snackbar.Add("Failed to send", Severity.Error);
            }
        }
        catch (Exception ex)
        {
            LoggerService.Log("Feedback", ex);
            Snackbar.Add("Failed to send", Severity.Error);
        }

        isSubmitting = false;
        MudDialog.Close(DialogResult.Ok(feedback));
    }

    private void Cancel()
    {
        MudDialog.Cancel();
    }
}