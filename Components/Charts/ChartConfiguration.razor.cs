namespace NevApps.Components.Charts;

using Microsoft.AspNetCore.Components;
using Models;

public partial class ChartConfiguration
{
    [Parameter, EditorRequired] public ChartDefinition Definition { get; set; } = default!;

    [Parameter, EditorRequired] public DashboardChartOptions Options { get; set; } = default!;

    [Parameter] public IReadOnlyList<string> Measures { get; set; } = [];

    [Parameter] public IReadOnlyList<ChartGroupValues> Records { get; set; } = [];

    [Parameter] public bool Saving { get; set; }

    [Parameter] public EventCallback<DashboardChartOptions> OptionsChanged { get; set; }

    [Parameter] public EventCallback<string> MeasureChanged { get; set; }

    private Task ChangeBreakdown(int index, string? field)
    {
        var path = Options.Breakdowns.ToList();
        if (field == null)
            path.RemoveAt(index);
        else if (index == path.Count)
            path.Add(new(field, null));
        else
            path[index] = path[index] with { Field = field };

        return OptionsChanged.InvokeAsync(Options.WithBreakdowns(path));
    }

    private static string ChartTypeLabel(DashboardChartType type) => type switch
    {
        DashboardChartType.Bar => "Vertical bar",
        DashboardChartType.HorizontalBar => "Horizontal bar",
        DashboardChartType.GroupedBar => "Grouped bar",
        _ => type.ToString()
    };
}