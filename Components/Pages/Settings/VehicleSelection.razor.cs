namespace NevApps.Components.Pages.Settings;

using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Web;
using Classes;
using MudBlazor;
using NevDBClass.Models;

public partial class VehicleSelection
{
    public bool isEmpty, isHome = true, currentVehicleIsEV;
    private string? selectedVehicle, msg = "";
    private List<string> vehicles = new();
    private List<Setting> Settings = new();
    [Parameter] public bool IsEditMode { get; set; }
    [Parameter] public bool IsHome { get; set; }
    [Parameter] public string? ImagePath { get; set; }
    [Parameter] public List<string>? ImageBase64s { get; set; }
    [Parameter] public List<string>? Vehicles { get; set; }
    [Parameter] public EventCallback<List<string>> VehicleAdded { get; set; }
    [Parameter] public EventCallback<List<string>> VehicleImageUpload { get; set; }
    [Parameter] public EventCallback<bool> VehicleStartLocation { get; set; }

    protected override async Task OnInitializedAsync()
    {
        try
        {
            Settings = await SettingsService.GetSettingsAsync();
            vehicles = Settings.Where(x => x.SettingKey == "vehicle").Select(s => s.SettingValue).ToList();
            ImageBase64s = Settings.Where(x => x.SettingKey == "vehicleimage").Select(s => s.SettingValue).ToList();
            isHome = !string.IsNullOrEmpty(Settings.FirstOrDefault(x => x.SettingKey == "startlocation")
                ?.SettingValue);
            selectedVehicle = vehicles.FirstOrDefault();
            isEmpty = Settings.Count == 0;

            CheckEV();
            await VehicleAdded.InvokeAsync(vehicles);
            await VehicleStartLocation.InvokeAsync(isHome);
        }
        catch (Exception ex)
        {
            LoggerService.Log($"OnInitializedAsync - {GetType().FullName}", ex);
            Snackbar.Add(Constants.OnLoadErrorMessage, Severity.Error);
        }
    }

    private void OnVehicleChanged(string? value)
    {
        if (!string.IsNullOrEmpty(value))
        {
            selectedVehicle = value;
            CheckEV();
        }
    }

    private async Task AddVehicle()
    {
        if (selectedVehicle != null && selectedVehicle.Count() > 0 && !vehicles.Contains(selectedVehicle))
        {
            vehicles.Add(selectedVehicle.Trim());
            await VehicleAdded.InvokeAsync(vehicles);

            if (currentVehicleIsEV)
                StateService.SetVehicleIsEV(selectedVehicle.Trim(), currentVehicleIsEV);

            StateHasChanged();
            Snackbar.Add(selectedVehicle + " added.");
        }
    }

    private async Task RemoveVehicle()
    {
        if (!string.IsNullOrEmpty(selectedVehicle) && vehicles.Contains(selectedVehicle))
        {
            var str = selectedVehicle;
            StateService.ClearVehicleEVFlag(selectedVehicle.Trim());
            vehicles.Remove(selectedVehicle);
            await VehicleAdded.InvokeAsync(vehicles);
            selectedVehicle = vehicles.FirstOrDefault();
            CheckEV();
            StateHasChanged();
            Snackbar.Add(str + " removed.", Severity.Warning);
        }
    }

    private Task<IEnumerable<string>> SearchSavedVehicles(string? value,
        CancellationToken cancellationToken = default)
    {
        if (!string.IsNullOrEmpty(value))
            selectedVehicle = value;

        return Task.FromResult(vehicles.AsEnumerable());
    }

    private async Task OnStartLocationChanged(bool value)
    {
        isHome = value;
        msg = isHome
            ? "Turn off to choose any starting point."
            : "Turn on to always start from Home. (Only for round-trip journeys)";
        await VehicleStartLocation.InvokeAsync(isHome);
    }

    private void OnEVChanged(bool value)
    {
        currentVehicleIsEV = value;
    }

    private void OnVehicleBlur(FocusEventArgs args)
    {
        CheckEV();
    }

    private void CheckEV()
    {
        if (string.IsNullOrWhiteSpace(selectedVehicle)) return;

        var lower = selectedVehicle.ToLowerInvariant().Trim();

        // 1. Check for an exact match of the FULL name (Catches "Mustang Mach-E")
        var fullMatch = Constants.EvIndicators.Any(kw => lower == kw);

        // 2. Check if any standalone word matches (Fixes "Civic Hybrid")
        var words = lower.Split(new[] { ' ', '-', '.' }, StringSplitOptions.RemoveEmptyEntries);
        var wordMatch = words.Any(word => Constants.EvIndicators.Contains(word));

        currentVehicleIsEV = fullMatch || wordMatch;

        StateHasChanged();
    }
}