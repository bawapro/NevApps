namespace NevApps.Components.Pages.MileageTracker;

using Microsoft.AspNetCore.Components;
using Classes;
using MudBlazor;
using NevDBClass.Models;

public partial class Edit
{
    [CascadingParameter] private IMudDialogInstance MudDialog { get; set; } = default!;
    [Parameter] public MileageTracker MileageData { get; set; } = new();
    [Parameter] public Func<Task> OnSaved { get; set; } = () => Task.CompletedTask;
    [Parameter] public bool isImperial { get; set; }

    private bool isValid = true, isEV;
    private DateTime? date;
    private int odoStart, odoEnd, _distance, mileage;

    public int distance
    {
        get
        {
            if (odoEnd > 0 && odoStart >= 0)
                return odoEnd - odoStart;
            return _distance;
        }
        set => _distance = value;
    }

    private decimal? fuelFilled, fuelRate;

    private decimal? fuelPrice
    {
        get => fuelFilled * fuelRate;
        set { }
    }

    private string? vehicle, startLocation, endLocation, detail, gasStation, fuelType, currencyIcon;
    public List<string>? vehicles { get; set; }
    private MudForm form = default!;

    protected override async Task OnInitializedAsync()
    {
        var Settings = await SettingsService.GetSettingsAsync();
        currencyIcon = await SettingsService.GetCurrencyIcon();
        vehicles = Settings.Where(x => x.SettingKey == "vehicle").Select(s => s.SettingValue).ToList();
        date = MileageData.Date.ToDateTime(TimeOnly.MinValue);
        vehicle = MileageData.Vehicle;
        isEV = StateService.GetVehicleIsEV(vehicle ?? "");
        startLocation = MileageData.Start;
        endLocation = MileageData.End;
        odoStart = isImperial
            ? (int)Math.Round(Constants.Conversions.KmToMiles * MileageData.OdoStart)
            : MileageData.OdoStart;
        odoEnd = isImperial
            ? (int)Math.Round(Constants.Conversions.KmToMiles * MileageData.OdoEnd)
            : MileageData.OdoEnd;
        distance = isImperial
            ? (int)Math.Round(Constants.Conversions.KmToMiles * MileageData.Distance)
            : MileageData.Distance;
        mileage = isImperial
            ? (int)Math.Round(Constants.Conversions.KmToMiles * MileageData.Mileage)
            : MileageData.Mileage;
        detail = MileageData.Detail ?? string.Empty;
        gasStation = MileageData.GasStation ?? string.Empty;
        fuelType = MileageData.FuelType ?? string.Empty;
        fuelPrice = MileageData.FuelPrice;
        fuelRate = MileageData.FuelRate;
        fuelFilled = isImperial
            ? Constants.Conversions.LitresToUsGallons * MileageData.FuelFilled
            : MileageData.FuelFilled;
    }

    private async Task<IEnumerable<string?>> GetFuelTypes(string value, CancellationToken token)
    {
        return await MileageTrackerService.GetFuelTypesAsync();
    }

    private async Task<IEnumerable<string?>> GetGasStations(string value, CancellationToken token)
    {
        return await MileageTrackerService.GetGasStationsAsync(value);
    }

    private void OnDateChanged(DateTime? value)
    {
        date = value == null ? DateTime.Now : value;
    }

    private async Task OnVehicleChanged(IReadOnlyCollection<string> values)
    {
        var (latestRecord, Mileage, fuelMileage, economy) =
            await MileageTrackerService.GetLatestRecordAsync(vehicle);

        if (latestRecord != null && !string.IsNullOrEmpty(latestRecord!.Vehicle))
        {
            startLocation = latestRecord.Start;
            odoStart = latestRecord.OdoEnd;
        }
    }

    private async Task<IEnumerable<string>> GetStartLocations(string value, CancellationToken token)
    {
        return await MileageTrackerService.GetStartLocationsAsync(value);
    }

    private async Task<IEnumerable<string>> GetEndLocations(string value, CancellationToken token)
    {
        return await MileageTrackerService.GetEndLocationsAsync(value);
    }

    private async Task<IEnumerable<string?>> GetDetails(string value, CancellationToken token)
    {
        return await MileageTrackerService.GetDetailsAsync(value);
    }

    private async Task SubmitAsync()
    {
        await form!.Validate();

        if (!form.IsValid)
        {
            Snackbar.Add(Constants.RequiredFieldsMessage, Severity.Error);
            return;
        }

        if (date.HasValue && !string.IsNullOrEmpty(startLocation) && !string.IsNullOrEmpty(endLocation))
        {
            MileageData.Date = DateOnly.FromDateTime(date.Value);
            MileageData.Start = startLocation.Trim();
            MileageData.End = endLocation.Trim();
            MileageData.OdoStart =
                isImperial ? (int)Math.Round(Constants.Conversions.MilesToKm * odoStart) : odoStart;
            MileageData.OdoEnd = isImperial ? (int)Math.Round(Constants.Conversions.MilesToKm * odoEnd) : odoEnd;
            MileageData.Distance =
                isImperial ? (int)Math.Round(Constants.Conversions.MilesToKm * distance) : distance;
            MileageData.Mileage = string.IsNullOrEmpty(gasStation) ? 0 :
                isImperial ? (int)Math.Round(Constants.Conversions.MilesToKm * (mileage + distance)) :
                mileage + distance;
            MileageData.Detail = detail;
            MileageData.GasStation = gasStation;
            MileageData.FuelType = fuelType;
            MileageData.FuelPrice = fuelPrice;
            MileageData.FuelFilled = fuelFilled == null ? fuelFilled :
                isImperial ? Math.Round(Constants.Conversions.UsGallonsToLitres * fuelFilled.Value, 3) :
                fuelFilled.Value;
            MileageData.FuelRate = fuelRate;
            MileageData.Vehicle = vehicle!;

            if (fuelFilled > 0 && mileage + distance > 0)
                MileageData.FuelMileage = isImperial
                    ? Math.Round((mileage + distance) / fuelFilled!.Value, 2)
                    : Math.Round(fuelFilled!.Value * 100m / (mileage + distance), 2);
        }

        try
        {
            var n = await MileageTrackerService.UpdateMileageAsync(MileageData);
            if (n > 0 && MileageData.FuelPrice.HasValue)
            {
                Snackbar.Add(
                    "Entry updated successfully! Adjust the Fuel Price in Expense Tracker if any discounts are applied.",
                    Severity.Success);
            }
        }
        catch (Exception ex)
        {
            await DialogService.ShowMessageBoxAsync("Error", ex.Message);
            LoggerService.Log($"Save - {GetType().FullName}", ex);
            return;
        }

        await OnSaved.Invoke();
        MudDialog.Close(DialogResult.Ok(true));
    }

    private void Cancel()
    {
        MudDialog.Cancel();
    }
}
