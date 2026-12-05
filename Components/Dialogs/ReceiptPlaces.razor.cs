namespace NevApps.Components.Dialogs;

using Microsoft.AspNetCore.Components;
using MudBlazor;

public partial class ReceiptPlaces
{
    [CascadingParameter] private IMudDialogInstance MudDialog { get; set; } = default!;

    [Parameter] public IReadOnlyList<string> MatchingPlaces { get; set; } = [];

    private void Choose(string name)
    {
        MudDialog.Close(DialogResult.Ok(name));
    }

    private void Cancel()
    {
        MudDialog.Cancel();
    }
}