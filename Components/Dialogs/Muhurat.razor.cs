namespace NevApps.Components.Dialogs;

using Microsoft.AspNetCore.Components;
using MudBlazor;

public partial class Muhurat
{
    [CascadingParameter] private IMudDialogInstance MudDialog { get; set; } = default!;
    [Parameter] public DateTime TargetDate { get; set; }
    [Parameter] public string CurrentMuharatName { get; set; } = string.Empty;

    private List<(string TimeRange, string Name)> MuhurtaData { get; set; } = new();

    protected override void OnInitialized()
    {
        MuhurtaData = Classes.Muhurat.GetFullDayMuhurat(TargetDate);
    }

    private Color GetMuhuratColor(string name)
    {
        return name switch
        {
            "Amrit" or "Shub" or "Labh" => Color.Success,
            "Chal" => Color.Warning,
            "Udveg" or "Rog" or "Kaal" => Color.Error,
            _ => Color.Default
        };
    }
}