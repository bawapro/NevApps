namespace NevApps.Components.Dialogs;

using Microsoft.AspNetCore.Components;
using MudBlazor;

public partial class RouteMapDialog
{
    [CascadingParameter] private IMudDialogInstance MudDialog { get; set; } = default!;
    [Parameter] public string? ImageSrc { get; set; }

    private string imageSrc = "";
    private bool live;
    private int _refreshQueued;

    protected override void OnInitialized()
    {
        if (!string.IsNullOrEmpty(ImageSrc))
        {
            imageSrc = ImageSrc;
            return;
        }

        live = true;
        Tracker.OnRouteChanged += Refresh;
        Tracker.Route.OnMarkersChanged += Refresh;
        imageSrc = Tracker.Route.ToImageSrc();
    }

    private void Refresh()
    {
        if (Interlocked.Exchange(ref _refreshQueued, 1) == 1)
            return;

        _ = InvokeAsync(async () =>
        {
            await Task.Yield();
            Interlocked.Exchange(ref _refreshQueued, 0);
            imageSrc = Tracker.Route.ToImageSrc();
            StateHasChanged();
        });
    }

    private void Close()
    {
        MudDialog.Cancel();
    }

    public void Dispose()
    {
        if (!live)
            return;

        Tracker.OnRouteChanged -= Refresh;
        Tracker.Route.OnMarkersChanged -= Refresh;
    }
}