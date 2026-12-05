namespace NevApps.Components.Dialogs;

using Microsoft.AspNetCore.Components;
using Classes;
using MudBlazor;

public partial class ErrorLog
{
    [CascadingParameter] private IMudDialogInstance MudDialog { get; set; } = default!;
    [Parameter] public string Title { get; set; } = "";
    [Parameter] public string Content { get; set; } = "";
    [Parameter] public bool CopyButton { get; set; } = true;

    private async Task CopyToClipboard()
    {
        await Clipboard.SetTextAsync(Content);
        Snackbar.Add(Constants.CopiedToClipboardMessage, Severity.Success);
    }
}