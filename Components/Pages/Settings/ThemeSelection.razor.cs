namespace NevApps.Components.Pages.Settings;

using Classes;

public partial class ThemeSelection
{
    private AppThemeMode _selected = AppThemeMode.System;

    protected override void OnInitialized()
    {
        _selected = StateService.GetTheme();
    }

    private void Select(AppThemeMode mode)
    {
        if (_selected == mode)
            return;

        _selected = mode;
        StateService.SetTheme(mode);
    }
}