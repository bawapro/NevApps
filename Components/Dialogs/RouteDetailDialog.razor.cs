namespace NevApps.Components.Dialogs;

using Classes;
using Microsoft.AspNetCore.Components;
using MudBlazor;

public partial class RouteDetailDialog
{
    [CascadingParameter] private IMudDialogInstance MudDialog { get; set; } = default!;
    [Parameter] public string DetailedRaw { get; set; } = string.Empty;
    [Parameter] public string CompactRaw { get; set; } = string.Empty;
    private bool detailed;
    private string? compactPreview, detailedPreview;

    private string PreviewImage => detailed
        ? detailedPreview ??= StepTrackerHelper.RouteRaw.ToImageSrc(StepTrackerHelper.RouteRaw.Parse(DetailedRaw))
        : compactPreview ??= StepTrackerHelper.RouteRaw.ToImageSrc(StepTrackerHelper.RouteRaw.Parse(CompactRaw));

    private static string Size(string data)
    {
        var bytes = System.Text.Encoding.UTF8.GetByteCount(data);
        return bytes < 1000 ? $"{bytes} bytes" : $"{bytes / 1000.0:F1} KB";
    }

    private void Save() => MudDialog.Close(DialogResult.Ok(detailed ? DetailedRaw : CompactRaw));
    private void Cancel() => MudDialog.Cancel();
}
