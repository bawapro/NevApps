namespace NevApps.Components.Pages.Settings;

using System.Text.Json;
using Classes;
using Models;
using MudBlazor;

public partial class ChartSettings
{
    private Dictionary<string, ChartPreferences> preferences = [];
    private bool saving;
    private const int ExportVersion = 5;

    private sealed record ChartSettingsFile(int Version, Dictionary<string, ChartSetup> Trackers)
    {
        public Dictionary<string, string>? Colors { get; init; }
    }

    private sealed record ChartSetup(
        Dictionary<string, DashboardChartOptions> Charts,
        CustomChartOptions? CustomChart = null);

    protected override async Task OnInitializedAsync()
    {
        try
        {
            preferences = await ReadPreferences();
        }
        catch (Exception ex)
        {
            LoggerService.Log("Load chart settings", ex);
            Snackbar.Add(Constants.OnLoadErrorMessage, Severity.Error);
        }
    }

    private async Task<Dictionary<string, ChartPreferences>> ReadPreferences()
    {
        var settings = await SettingsService.GetSettingsAsync();
        return DashboardCharts.Trackers.ToDictionary(tracker => tracker.Key, tracker =>
            DashboardCharts.ReadForTracker(tracker,
                settings.FirstOrDefault(row => row.SettingKey == DashboardCharts.SettingKey(tracker))?.SettingValue));
    }

    private async Task ExportSettings()
    {
        if (saving)
            return;

        saving = true;
        try
        {
            var current = await ReadPreferences();
            var backup = new ChartSettingsFile(ExportVersion,
                current.ToDictionary(pair => pair.Key,
                    pair => new ChartSetup(pair.Value.Charts, pair.Value.CustomChart)))
            {
                Colors = StateService.ExportChartColors()
            };
            var path = Path.Combine(FileSystem.CacheDirectory,
                $"NevApps_ChartSettings_{DateTime.Now:yyyyMMdd_HHmmss}.json");
            await File.WriteAllTextAsync(path,
                JsonSerializer.Serialize(backup, new JsonSerializerOptions { WriteIndented = true }));
            await Share.Default.RequestAsync(new ShareFileRequest
            {
                Title = "Export Chart Settings",
                File = new ShareFile(path, "application/json")
            });
        }
        catch (Exception ex)
        {
            LoggerService.Log("Export chart settings", ex);
            Snackbar.Add("Could not export chart settings.", Severity.Error);
        }
        finally
        {
            saving = false;
        }
    }

    private async Task ImportSettings()
    {
        if (saving)
            return;

        saving = true;
        try
        {
            var file = await FilePicker.Default.PickAsync(new PickOptions { PickerTitle = "Import Chart Settings" });
            if (file == null)
                return;

            await using var stream = await file.OpenReadAsync();
            var backup = await JsonSerializer.DeserializeAsync<ChartSettingsFile>(stream);
            if (backup is not { Version: >= 1 and <= ExportVersion, Trackers: not null } ||
                backup.Trackers.Count != DashboardCharts.Trackers.Count ||
                (backup.Colors != null && !backup.Colors.All(pair =>
                    Services.StateService.IsChartColorAssignment(pair.Key, pair.Value))) ||
                !DashboardCharts.Trackers.All(tracker =>
                    IsValidTracker(tracker, backup.Trackers.GetValueOrDefault(tracker.Key))))
            {
                Snackbar.Add("Choose a supported NevApps chart settings export.", Severity.Error);
                return;
            }

            var confirm = await DialogService.ShowMessageBoxAsync("Import Chart Settings",
                "Replace the chart setup for all dashboards and apply any colors in the file? Dashboard toggles keep their current values.",
                "Import", cancelText: "Cancel");
            if (confirm != true)
                return;

            preferences = await SettingsService.UpdateChartPreferencesAsync(DashboardCharts.Trackers,
                (tracker, current) => current with
                {
                    Charts = backup.Trackers[tracker.Key].Charts,
                    CustomChart = backup.Version >= 4 ? backup.Trackers[tracker.Key].CustomChart : current.CustomChart,
                    HorizontalExpenseDefaultsApplied = tracker == DashboardCharts.Expenses ||
                                                       current.HorizontalExpenseDefaultsApplied
                });
            StateService.DashboardReload = true;
            if (backup.Colors is { Count: > 0 })
                StateService.ImportChartColors(backup.Colors);
            Snackbar.Add("Chart settings imported.", Severity.Success);
        }
        catch (JsonException)
        {
            Snackbar.Add("Choose a supported NevApps chart settings export.", Severity.Error);
        }
        catch (Exception ex)
        {
            LoggerService.Log("Import chart settings", ex);
            Snackbar.Add("Could not import chart settings.", Severity.Error);
        }
        finally
        {
            saving = false;
        }
    }

    private static bool IsValidTracker(ChartTracker tracker, ChartSetup? current) =>
        current?.Charts != null && IsValidCustomChart(tracker, current.CustomChart) && current.Charts.All(pair =>
            pair.Value is { BranchStyles: not null } options &&
            tracker.Charts.Any(definition => definition.Measures.Contains(options.Measure) &&
                                             (pair.Key == definition.Name ||
                                              pair.Key == definition.SettingsKey(options.Measure))) &&
            options.BranchStyles.All(style => style is { ParentFields: not null, ParentValues: not null } &&
                                              style.ParentFields.Length == style.ParentValues.Length));

    private static bool IsValidCustomChart(ChartTracker tracker, CustomChartOptions? setup) =>
        setup == null || (setup.Field != null && setup.Value != null && Enum.IsDefined(setup.Type) &&
                          setup.Type != DashboardChartType.GroupedBar &&
                          (setup.Field.Length == 0
                              ? setup.SelectedValues.Count == 0
                              : DashboardCharts.CustomFields(tracker).Contains(setup.Field)) &&
                          setup.SelectedValues.All(value => !string.IsNullOrWhiteSpace(value)) &&
                          (DashboardCharts.CustomMileageMeasures.Contains(setup.Measure) ||
                           (tracker == DashboardCharts.Activity && setup.Measure == DashboardCharts.Steps)));

    private async Task Save(Func<ChartPreferences, ChartPreferences> update)
    {
        if (saving)
            return;

        saving = true;
        try
        {
            preferences = await SettingsService.UpdateChartPreferencesAsync(DashboardCharts.Trackers, update);
            StateService.DashboardReload = true;
        }
        catch (Exception ex)
        {
            LoggerService.Log("Save chart settings", ex);
            Snackbar.Add("Could not save chart settings.", Severity.Error);
        }
        finally
        {
            saving = false;
        }
    }
}