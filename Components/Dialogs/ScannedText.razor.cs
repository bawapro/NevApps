namespace NevApps.Components.Dialogs;

using Microsoft.AspNetCore.Components;
using MudBlazor;

public partial class ScannedText
{
    [CascadingParameter] private IMudDialogInstance MudDialog { get; set; } = default!;

    [Parameter] public string Text { get; set; } = "";

    private async Task Copy()
    {
        await Clipboard.Default.SetTextAsync(Text ?? "");
        MudDialog.Close();
    }

    private void Close()
    {
        MudDialog.Cancel();
    }
}