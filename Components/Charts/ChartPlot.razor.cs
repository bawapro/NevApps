namespace NevApps.Components.Charts;

using System.Globalization;
using Microsoft.AspNetCore.Components;
using Microsoft.JSInterop;
using Models;
using MudBlazor;
using MudBlazor.Utilities;

public partial class ChartPlot
{
    [Inject] private IJSRuntime JS { get; set; } = default!;

    [Parameter, EditorRequired] public IReadOnlyList<ChartGroup> Groups { get; set; } = [];

    [Parameter] public IReadOnlyList<string> MissingLabels { get; set; } = [];

    [Parameter] public DashboardChartType Type { get; set; }

    [Parameter] public string GroupField { get; set; } = "";

    [Parameter] public string ColorScope { get; set; } = "";

    [Parameter] public string Measure { get; set; } = "";

    [Parameter] public string Unit { get; set; } = "";

    [Parameter] public string DistanceUnit { get; set; } = "";

    [Parameter] public bool ShowUnitInLegend { get; set; } = true;

    [Parameter] public EventCallback<ChartGroup> OnSelect { get; set; }

    [Parameter] public RenderFragment? ChartActions { get; set; }

    [Parameter] public RenderFragment? HeaderContent { get; set; }

    [Parameter] public RenderFragment? HeaderCenter { get; set; }

    [Parameter] public RenderFragment? BeforePlot { get; set; }

    [Parameter] public bool ShowEmptyMessage { get; set; } = true;

    [Parameter] public IReadOnlyList<string> VehicleColorOrder { get; set; } = [];

    private const string BrightBlue = "#2878f5";
    private const string BrightRed = "#ef4056";
    private static readonly string[] Palette = [BrightBlue, "#00b7ad", "#ff8a18", "#a557ff", "#5bbb28", "#f344a0"];

    private static readonly (string Name, string Color)[] DefaultColorChoices =
    [
        ("Blue", Palette[0]), ("Teal", Palette[1]), ("Orange", Palette[2]), ("Purple", Palette[3]),
        ("Green", Palette[4]), ("Pink", Palette[5]), ("Red", BrightRed), ("Gold", "#edaf00"),
        ("Cyan", "#00add8"), ("Slate", "#64748b")
    ];

    private readonly List<(decimal Length, decimal Offset, string Dash)> slices = [];
    private readonly Dictionary<string, string> customColors = new(StringComparer.OrdinalIgnoreCase);
    private List<string> colorChoices = [];
    private bool editingColors;
    private bool useUsSpelling;
    private bool addingColor;
    private bool removingColors;
    private MudColor newColor = new(BrightBlue);
    private string NewColorHex => newColor.ToString(MudColorOutputFormats.Hex).ToLowerInvariant();
    private string selectedColorGroup = "";
    private const int PlotHeight = 140;
    private const int PointPlotWidth = 400;
    private const int PlotInset = 14;
    private const decimal PointPlotSpan = PointPlotWidth - 2 * PlotInset;
    private const int PeriodLabelHeight = 24;
    private const string BarLabelNumberFormat = "N0";
    private const int BarSlotWidth = 56;
    private ElementReference barScroller;
    private const int LeftScrollEdge = 1;
    private const int RightScrollEdge = 2;
    private int barScrollEdges;
    private const int BarWidth = 36;
    private const int VehicleBarWidth = 16;
    private const int VehicleSlotWidth = 24;

    private sealed record BarCluster(DateOnly Date, int Start, int Width);

    private List<BarCluster> barClusters = [];
    private IReadOnlyList<ChartGroup> vehicleSeries = [];
    private Dictionary<string, int> vehicleIndices = new(StringComparer.OrdinalIgnoreCase);
    private Dictionary<string, int> vehicleColorIndices = new(StringComparer.OrdinalIgnoreCase);
    private int[] groupedBarStarts = [];
    private int barLabelHeight;
    private int BarLabelOffset => IsGroupedBar ? Math.Max(0, barLabelHeight - PlotInset) : 0;
    private int groupedChartWidth;
    private bool IsGroupedBar => Type == DashboardChartType.GroupedBar;
    private int BarChartHeight => PlotHeight + (IsGroupedBar ? PeriodLabelHeight + BarLabelOffset : 0);
    private int BarChartWidth => IsGroupedBar ? groupedChartWidth : Groups.Count * BarSlotWidth;
    private decimal min, max;
    private decimal maxScatterX;
    private bool ScatterUsesDistance => DashboardCharts.IsEfficiency(Measure);
    private string ScatterHorizontalLabel => ScatterUsesDistance ? $"Distance ({DistanceUnit})" : "Records";
    private bool IsTrend => Type is DashboardChartType.Line or DashboardChartType.Area;
    private bool IsSliceChart => Type is DashboardChartType.Doughnut or DashboardChartType.Pie;
    private int SliceRadius => Type == DashboardChartType.Pie ? 27 : 44;
    private int SliceWidth => Type == DashboardChartType.Pie ? 54 : 18;
    private decimal ZeroY => Y(0);
    private string points = "";

    protected override Task OnAfterRenderAsync(bool firstRender) => UpdateBarScrollEdges();

    private async Task UpdateBarScrollEdges()
    {
        var edges = (Type == DashboardChartType.Bar || IsGroupedBar) && Groups.Count > 0
            ? await JS.InvokeAsync<int>("sectionSwipe.chartScrollEdges", barScroller)
            : 0;
        if (barScrollEdges != edges)
        {
            barScrollEdges = edges;
            StateHasChanged();
        }
    }

    private Task ScrollBars(int direction) =>
        JS.InvokeVoidAsync("sectionSwipe.scrollChart", barScroller, direction).AsTask();

    protected override void OnParametersSet()
    {
        slices.Clear();
        customColors.Clear();
        points = "";
        if (IsGroupedBar)
        {
            barLabelHeight = Groups.Count > 0
                ? Groups.Max(group => group.Total.ToString(BarLabelNumberFormat).Length) * 7 + 4
                : 0;
            var clusters = Groups.Select((group, index) => (Group: group, Index: index))
                .GroupBy(bar => BarPeriod(bar.Group)).OrderBy(cluster => cluster.Key);
            vehicleSeries = Groups.DistinctBy(group => group.Key, StringComparer.OrdinalIgnoreCase)
                .OrderBy(group => group.Label, StringComparer.OrdinalIgnoreCase).ToList();
            vehicleIndices = vehicleSeries.Select((group, index) => (group.Key, index))
                .ToDictionary(item => item.Key, item => item.index, StringComparer.OrdinalIgnoreCase);
            vehicleColorIndices = VehicleColorOrder.Select((vehicle, index) => (vehicle, index))
                .ToDictionary(item => item.vehicle, item => item.index, StringComparer.OrdinalIgnoreCase);

            groupedBarStarts = new int[Groups.Count];
            barClusters.Clear();
            groupedChartWidth = 0;
            var minimumClusterWidth = GroupField == DashboardCharts.Year ? 44 : 62;
            foreach (var cluster in clusters)
            {
                var barsWidth = cluster.Count() * VehicleSlotWidth;
                var clusterWidth = Math.Max(minimumClusterWidth, barsWidth + 12);
                barClusters.Add(new BarCluster(cluster.Key, groupedChartWidth, clusterWidth));
                var slot = groupedChartWidth + (clusterWidth - barsWidth) / 2;
                foreach (var bar in cluster.OrderBy(bar => vehicleIndices[bar.Group.Key]))
                {
                    groupedBarStarts[bar.Index] = slot;
                    slot += VehicleSlotWidth;
                }

                groupedChartWidth += clusterWidth;
            }
        }

        if (Groups.Count == 0)
            return;

        LoadColors();
        min = Math.Min(0, Groups.Min(group => group.Total));
        max = Math.Max(0, Groups.Max(group => group.Total));

        if (IsTrend)
            points = string.Join(" ", Groups.Select((group, index) => $"{Number(X(index))},{Number(Y(group.Total))}"));

        if (Type == DashboardChartType.Scatter)
            maxScatterX = Groups.Max(ScatterValue);

        if (IsSliceChart)
        {
            var total = Groups.Sum(group => Math.Abs(group.Total));
            var offset = 0m;
            foreach (var group in Groups)
            {
                var length = total == 0 ? 0 : Math.Abs(group.Total) / total * 100;
                slices.Add((length, offset, $"{Number(length)} {Number(100 - length)}"));
                offset += length;
            }
        }
    }

    private IEnumerable<ChartGroup> ColorGroups => IsGroupedBar ? vehicleSeries :
        IsSliceChart ? Groups.Where(group => group.Total != 0) : Groups;

    private string PreferenceScope => IsTrend ? ColorScope + "\ntrend" : ColorScope;
    private const string TrendKey = "series";
    private string TrendColor => customColors.GetValueOrDefault(TrendKey) ?? BrightBlue;

    private void LoadColors()
    {
        var keys = IsTrend ? new[] { TrendKey } : ColorGroups.Select(ColorKey).ToArray();
        foreach (var key in keys)
        {
            var color = StateService.GetChartSliceColor(PreferenceScope, key);
            if (IsHexColor(color))
                customColors[key] = color!;
        }

        if (!keys.Contains(selectedColorGroup, StringComparer.Ordinal))
            selectedColorGroup = keys.FirstOrDefault() ?? "";
    }

    private decimal X(int index)
    {
        if (Type == DashboardChartType.Scatter)
            return maxScatterX == 0
                ? 14
                : PlotInset + PointPlotSpan * ScatterValue(Groups[index]) / maxScatterX;

        if (GroupField is not (DashboardCharts.Month or DashboardCharts.Day))
            return Groups.Count == 1
                ? PointPlotWidth / 2m
                : PlotInset + PointPlotSpan * index / (Groups.Count - 1);

        var start = PeriodPosition(Groups[0].Entries[0].Date);
        var span = PeriodPosition(Groups[^1].Entries[0].Date) - start;
        return span == 0
            ? PointPlotWidth / 2m
            : PlotInset + PointPlotSpan * (PeriodPosition(Groups[index].Entries[0].Date) - start) / span;
    }

    private decimal ScatterValue(ChartGroup group) => ScatterUsesDistance
        ? group.SupportingDistance ?? 0
        : group.Entries.Count;

    private int PeriodPosition(DateOnly date) =>
        GroupField == DashboardCharts.Day ? date.DayNumber : date.Year * 12 + date.Month;

    private decimal HorizontalPosition(decimal value) => max == min ? 0 : (value - min) / (max - min) * 100;

    private decimal Y(decimal value) => max == min
        ? PlotHeight / 2m
        : PlotHeight - PlotInset - (value - min) / (max - min) * (PlotHeight - 2 * PlotInset);

    private static DateOnly BarPeriod(ChartGroup group) =>
        group.ClusterDate ?? throw new InvalidOperationException("A grouped bar requires a period.");

    private string VehicleColor(string key) =>
        customColors.TryGetValue(key, out var color)
            ? color
            : Palette[
                (vehicleColorIndices.TryGetValue(key, out var index) ? index : vehicleIndices[key]) % Palette.Length];

    private string GroupColor(int index) => IsGroupedBar ? VehicleColor(Groups[index].Key) :
        customColors.TryGetValue(ColorKey(Groups[index]), out var color) ? color : DefaultColor(index);

    private string DefaultColor(int index) => Groups[index].Total < 0
        ? BrightRed
        : Palette[index % Palette.Length];

    private string SelectedColor
    {
        get
        {
            if (IsTrend)
                return customColors.GetValueOrDefault(TrendKey) ?? "";

            for (var i = 0; i < Groups.Count; i++)
            {
                if (ColorKey(Groups[i]) == selectedColorGroup)
                {
                    return GroupColor(i);
                }
            }

            return Palette[0];
        }
    }

    private static string ColorKey(ChartGroup group) =>
        group.Key == DashboardCharts.Universal ? group.Label : group.Key;

    private static bool IsHexColor(string? value) =>
        value is { Length: 7 } && value[0] == '#' && value.Skip(1).All(Uri.IsHexDigit);

    private async Task ToggleColorEditor()
    {
        editingColors = !editingColors;
        addingColor = removingColors = false;
        if (editingColors)
        {
            var savedColors = StateService.GetChartColorChoices();
            colorChoices = (savedColors ?? DefaultColorChoices.Select(choice => choice.Color))
                .Where(IsHexColor).ToList();
            var settings = await SettingsService.GetSettingsAsync();
            useUsSpelling = settings.Any(setting => setting.SettingKey == "country" &&
                                                    string.Equals(setting.SettingValue, "United States",
                                                        StringComparison.OrdinalIgnoreCase));
        }
    }

    private void OpenAddColor()
    {
        removingColors = false;
        addingColor = true;
        newColor = new MudColor(IsHexColor(SelectedColor) ? SelectedColor : BrightBlue);
    }

    private void AddColor()
    {
        var color = NewColorHex;
        if (!colorChoices.Contains(color, StringComparer.OrdinalIgnoreCase))
        {
            colorChoices.Add(color);
            StateService.SetChartColorChoices(colorChoices);
        }

        ChangeColor(color);
        addingColor = false;
    }

    private void SelectSwatch(string color)
    {
        if (!removingColors)
        {
            ChangeColor(color);
            return;
        }

        colorChoices.Remove(color);
        StateService.SetChartColorChoices(colorChoices);
        removingColors = colorChoices.Count > 0;
    }

    private void ChangeColor(string color)
    {
        if (IsHexColor(color) && selectedColorGroup.Length > 0)
        {
            StateService.SetChartSliceColor(PreferenceScope, selectedColorGroup, color);
            customColors[selectedColorGroup] = color;
        }
    }

    private void ResetColor()
    {
        StateService.SetChartSliceColor(PreferenceScope, selectedColorGroup, null);
        customColors.Remove(selectedColorGroup);
    }

    private static string Number(decimal value) => value.ToString("0.####", CultureInfo.InvariantCulture);
}
