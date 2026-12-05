namespace NevApps.Components.Layout;

using Microsoft.AspNetCore.Components;

public partial class KeepAlivePane
{
    [Parameter] public RenderFragment? ChildContent { get; set; }
    [Parameter] public bool IsActive { get; set; }

    private bool _render = true;

    protected override bool ShouldRender()
    {
        return _render;
    }

    protected override void OnParametersSet()
    {
        if (IsActive)
            _render = true;
    }

    protected override void OnAfterRender(bool firstRender)
    {
        if (!IsActive)
            _render = false;
    }
}