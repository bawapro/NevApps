namespace NevApps.Components.Pages.Settings;

using System.Globalization;
using Microsoft.AspNetCore.Components;
using Models;

public partial class BreakdownChartType
{
    [Parameter, EditorRequired] public DashboardChartOptions Options { get; set; } = default!;

    [Parameter, EditorRequired] public ChartBreakdown Level { get; set; } = default!;

    [Parameter] public int Index { get; set; }

    [Parameter] public IReadOnlyList<ChartGroupValues> Records { get; set; } = [];

    [Parameter] public bool Disabled { get; set; }

    [Parameter] public EventCallback<DashboardChartOptions> OptionsChanged { get; set; }

    private string[] parentFields = [];
    private string[] values = [];
    private bool HasBranch => values.Length > 0 && values.All(value => value.Length > 0);
    private bool PartialSelection => values.Length > 0 && values[0].Length > 0 && !HasBranch;
    private ChartBranchStyle? Override => HasBranch ? Options.FindBranchStyle(Level, parentFields, values) : null;

    private string SelectedType =>
        HasBranch ? Override?.Type.ToString() ?? "" : Options.BreakdownType(Level).ToString();

    protected override void OnParametersSet()
    {
        var fields = Options.Breakdowns.Take(Index).Select(level => level.Field).Prepend(Options.GroupBy).ToArray();
        if (parentFields.SequenceEqual(fields))
            return;

        parentFields = fields;
        values = Enumerable.Repeat("", fields.Length).ToArray();
    }

    private IEnumerable<string> Choices(int index)
    {
        var records = Records.AsEnumerable();
        for (var i = 0; i < index; i++)
        {
            var field = parentFields[i];
            var selected = values[i];
            records = records.Where(record => string.Equals(DashboardCharts.GroupKey(record.Date, record.Fields, field),
                selected, StringComparison.OrdinalIgnoreCase));
        }

        return records.Select(record => DashboardCharts.GroupKey(record.Date, record.Fields, parentFields[index]))
            .Distinct(StringComparer.OrdinalIgnoreCase).OrderBy(value => value, StringComparer.OrdinalIgnoreCase);
    }

    private void SelectValue(int index, string value)
    {
        values[index] = value ?? "";
        Array.Fill(values, "", index + 1, values.Length - index - 1);
    }

    private Task SetType(string value)
    {
        DashboardChartType? type = Enum.TryParse<DashboardChartType>(value, out var parsed) ? parsed : null;
        if (PartialSelection)
            return Task.CompletedTask;

        if (!HasBranch)
        {
            var levels = Options.Breakdowns.ToList();
            levels[Index] = Level with { Type = type };
            return OptionsChanged.InvokeAsync(Options.WithBreakdowns(levels));
        }

        var styles = Options.BranchStyles.Where(style => !style.Matches(Level.Field, parentFields, values)).ToList();
        if (type.HasValue)
            styles.Add(new ChartBranchStyle(Level.Field, parentFields.ToArray(), values.ToArray(), type.Value));

        return OptionsChanged.InvokeAsync(Options with { BranchStyles = styles });
    }

    private static string TypeLabel(DashboardChartType type) => type switch
    {
        DashboardChartType.Bar => "Vertical bar",
        DashboardChartType.HorizontalBar => "Horizontal bar",
        _ => type.ToString()
    };

    private static string DisplayValue(string field, string value) =>
        field == DashboardCharts.Month && DateOnly.TryParseExact(value + "-01", "yyyy-MM-dd",
            CultureInfo.InvariantCulture, DateTimeStyles.None, out var month)
            ? month.ToString("MMM yyyy")
            : value;
}