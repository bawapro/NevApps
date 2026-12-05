namespace NevApps.Components.Charts;

using System.Text.Json;
using Microsoft.AspNetCore.Components;
using Models;
using MudBlazor;

public partial class ChartDrillDown
{
    [CascadingParameter] private IMudDialogInstance Dialog { get; set; } = default!;

    [Parameter, EditorRequired] public ChartGroup Group { get; set; } = default!;

    [Parameter, EditorRequired] public DashboardChartOptions Options { get; set; } = default!;

    [Parameter] public string Unit { get; set; } = "";

    [Parameter] public string DistanceUnit { get; set; } = "";

    [Parameter] public string RootColorScope { get; set; } = "";

    private readonly List<ChartGroup> path = [];
    private IReadOnlyList<ChartBreakdown> breakdowns = [];
    private IReadOnlyList<ChartGroup> groups = [];
    private ChartGroup Current => path[^1];
    private ChartBreakdown CurrentBreakdown => breakdowns[path.Count - 1];

    private string CurrentColorScope => JsonSerializer.Serialize(
        new[] { RootColorScope, CurrentBreakdown.Field }.Concat(path.Select(group => group.Key)));

    private DashboardChartType CurrentType => Options.BreakdownType(CurrentBreakdown,
        breakdowns.Take(path.Count - 1).Select(level => level.Field).Prepend(Options.GroupBy).ToArray(),
        path.Select(group => group.Key).ToArray());

    protected override void OnInitialized()
    {
        breakdowns = Options.Breakdowns.ToList();
        Select(Group);
    }

    private void Select(ChartGroup group)
    {
        path.Add(group);
        UpdateGroups();
    }

    private void Back()
    {
        path.RemoveAt(path.Count - 1);
        UpdateGroups();
    }

    private void UpdateGroups()
    {
        groups = path.Count <= breakdowns.Count
            ? DashboardCharts.Group(Current.Entries, CurrentBreakdown.Field, Options.Measure)
            : [];
    }
}