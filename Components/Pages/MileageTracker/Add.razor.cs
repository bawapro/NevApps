namespace NevApps.Components.Pages.MileageTracker;

using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using System.Net.Http.Json;
using Classes;
using MudBlazor;
using NevDBClass.Models;
using System.Text.RegularExpressions;
using NevAPI.Models;
using Plugin.Maui.OCR;
using Dialogs;

public partial class Add
{
    private bool isDisabled,
        travelExpanded,
        gasExpanded,
        isImperial,
        isHome = true,
        isValid,
        isEV,
        isLoading,
        dateInvalid;

    private MudExpansionPanel? fuelPanel;
    private int odoStart, odoEnd, mileage, _distance;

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

    private DateTime? date;
    private string? vehicle, startLocation, endLocation, detail, gasStation, fuelType, currencyIcon;

    private string msg = "",
        errorMsg = "",
        odoStartLabel = "",
        odoEndLabel = "",
        endLocationLabel = "",
        ocrRawText = "";

    private decimal? fuelFilled, fuelRate, fuelMileage, economy;

    private decimal? fuelPrice
    {
        get => fuelRate * fuelFilled;
        set { }
    }

    public List<string>? vehicles { get; set; }
    private MudAutocomplete<string>? endRef, DetailRef, gasRef, fuelRef;
    private MudNumericField<decimal?>? priceRef, filledRef, rateRef;
    private MudForm? form;
    private MileageTracker? selectedMileageTracker = new();

    private MileageTracker? SelectedMileageTracker
    {
        get => selectedMileageTracker;
        set
        {
            selectedMileageTracker = value;
            startLocation = value?.Start ?? string.Empty;
            endLocation = value?.End ?? string.Empty;
            vehicle = value?.Vehicle ?? string.Empty;
            detail = value?.Detail ?? string.Empty;
            fuelPrice = value?.FuelPrice;
            fuelFilled = value?.FuelFilled;
            fuelRate = value?.FuelRate;
            fuelMileage = value?.FuelMileage;
            odoStart = value?.OdoStart ?? 0;
            odoEnd = value?.OdoEnd ?? 0;
            mileage = value?.Mileage ?? 0;
        }
    }

    protected override async Task OnInitializedAsync()
    {
        msg = "";
        date = DateTime.Today;
        await LoadPageDataAsync(true);
    }

    private Task OnPullRefresh()
    {
        return LoadPageDataAsync(false);
    }

    private async Task LoadPageDataAsync(bool resetDefaults)
    {
        try
        {
            var Settings = await SettingsService.GetSettingsAsync();
            currencyIcon = await SettingsService.GetCurrencyIcon();
            isImperial = Settings.Any(x =>
                x.SettingKey == "country" && x.SettingValue.ToLower() == "united states");
            vehicles = Settings.Where(x => x.SettingKey == "vehicle").Select(s => s.SettingValue).ToList();
            isHome = !string.IsNullOrEmpty(Settings.FirstOrDefault(x => x.SettingKey == "startlocation")
                ?.SettingValue);

            if (vehicles == null || vehicles.Count == 0 || vehicles[0] == "NA")
            {
                isDisabled = true;
            }
            else
            {
                isDisabled = false;
                if (resetDefaults && vehicles.Count == 1)
                    vehicle = vehicles[0];
            }

            isEV = StateService.GetVehicleIsEV(vehicle ?? "");

            if (resetDefaults || (isHome && string.IsNullOrEmpty(startLocation)))
                startLocation = isHome ? "Home" : startLocation;
            endLocationLabel = isHome ? "Destination" : "End Location";
            odoStartLabel = isImperial ? "(miles)" : "(km)";
            odoEndLabel = isImperial ? "(miles)" : "(km)";
        }
        catch (Exception ex)
        {
            LoggerService.Log($"LoadPageDataAsync - {GetType().FullName}", ex);
            Snackbar.Add(Constants.OnLoadErrorMessage, Severity.Error);
        }
    }

    protected override async Task OnAfterRenderAsync(bool firstRender)
    {
        if (firstRender)
        {
            if (vehicles == null || vehicles.Count == 0 || vehicles[0] == "NA")
            {
                isDisabled = true;
                await DialogService.ShowMessageBoxAsync("Getting Started",
                    "No vehicles are set up yet.\n\nGo to Settings - ⚙️ to add your vehicle(s) to begin.");
                StateHasChanged();
                return;
            }

            try
            {
                var Settings = await SettingsService.GetSettingsAsync();
                vehicles = Settings.Where(x => x.SettingKey == "vehicle").Select(s => s.SettingValue).ToList();

                (var latestRecord, mileage, fuelMileage, economy) =
                    await MileageTrackerService.GetLatestRecordAsync(vehicle);

                if (latestRecord != null && !string.IsNullOrEmpty(latestRecord!.Vehicle))
                {
                    startLocation = latestRecord.Start;
                    odoStart = latestRecord.OdoEnd;
                    vehicle = latestRecord.Vehicle;
                }
            }
            catch (Exception ex)
            {
                LoggerService.Log($"OnAfterRenderAsync - {GetType().FullName}", ex);
                Snackbar.Add(Constants.OnLoadErrorMessage, Severity.Error);
            }

            StateHasChanged();
        }
    }

    private void OnTravelExpanded(bool expanded)
    {
        if (expanded)
        {
            gasExpanded = false;
            travelExpanded = true;
        }
    }

    private void OnGasExpanded(bool expanded)
    {
        if (expanded)
        {
            gasExpanded = true;
            travelExpanded = false;
        }
    }

    private async Task<IEnumerable<MileageTracker>> Search(string value, CancellationToken token)
    {
        var obj = await MileageTrackerService.SearchMileageAsync(value);
        return obj.DistinctBy(d => d.End);
    }

    private async Task OnVehicleChanged(string value)
    {
        vehicle = value;
        isEV = StateService.GetVehicleIsEV(vehicle);

        (var latestRecord, mileage, fuelMileage, economy) =
            await MileageTrackerService.GetLatestRecordAsync(vehicle);

        if (latestRecord != null && !string.IsNullOrEmpty(latestRecord!.Vehicle))
        {
            startLocation = latestRecord.Start;
            odoStart = latestRecord.OdoEnd;
            odoEnd = odoStart;
            vehicle = latestRecord.Vehicle;
        }
        else
        {
            odoStart = 0;
            odoEnd = 0;
        }
    }

    private string? FormatEndAndDetail(MileageTracker? e)
    {
        if (e == null) return null;

        var parts = new List<string>();

        // 1. Split End on ^ and join those parts with arrow →
        if (!string.IsNullOrWhiteSpace(e.End))
        {
            var endParts = e.End.Split('*', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
            if (endParts.Length > 0) parts.Add(string.Join(" ➜ ", endParts));
        }

        // 2. Add Detail with bullet separator (only if there's already something before)
        if (!string.IsNullOrWhiteSpace(e.Detail))
        {
            if (parts.Count > 0)
                parts.Add(e.Detail.Trim());
            else
                // If there's only Detail and no End, just show Detail alone
                parts.Add(e.Detail.Trim());
        }

        return parts.Count > 0 ? string.Join(" • ", parts) : null;
    }

    private IEnumerable<string> ValidateEndLocation(string? value)
    {
        if (string.IsNullOrWhiteSpace(value))
        {
            yield return "Required";
        }

        else if (!value.Contains("*"))
        {
            yield return "Use * to separate Place and Address (e.g. Toronto * 1 Yonge St)";
        }

        else
        {
            var parts = value.Split('*', StringSplitOptions.TrimEntries);
            if (parts.Length < 2)
                yield return "Missing Address after *";
            else if (parts.Length > 2)
                yield return "Only one * allowed (Place * Address)";
            else if (string.IsNullOrWhiteSpace(parts[0]) || string.IsNullOrWhiteSpace(parts[1]))
                yield return "Both Place and Address are required.";
        }
    }

    private IEnumerable<string> ValidateGasStation(string? value)
    {
        if (string.IsNullOrWhiteSpace(value))
        {
            if (gasExpanded)
                yield return "Gas Station name is required.";
            yield break;
        }

        // Only letters (a-z A-Z), digits (0-9), hyphen, apostrophe
        if (!Regex.IsMatch(value.Trim(), @"^[a-zA-Z0-9'\- .&#+()]+$"))
            yield return "Only letters, numbers and some special characters allowed.";

        // Optional: add length checks or other rules like your fuel example
        if (value.Trim().Length < 2)
            yield return "Name must be at least 2 characters.";
    }

    private IEnumerable<string> ValidateFuelType(string? value)
    {
        if (string.IsNullOrWhiteSpace(value))
        {
            if (gasExpanded)
                yield return "Required";
            yield break;
        }

        if (isEV)
        {
            if (!new[] { "L1", "L2", "DC", "NA" }.Contains(value.Trim().ToUpper()))
                yield return "Invalid Charge Type for EV. Use L1,L2,DC or NA";
        }
        else
        {
            if (!new[] { "87", "89", "91", "93", "94", "D", "NA" }.Contains(value.Trim()))
                yield return "Invalid Fuel Type. Use 87,89,91,93,94, D or NA";
        }
    }

    private async Task<IEnumerable<string?>> GetFuelTypes(string value, CancellationToken token)
    {
        return await MileageTrackerService.GetFuelTypesAsync();
    }

    private async Task<IEnumerable<string?>> GetGasStations(string value, CancellationToken token)
    {
        return await MileageTrackerService.GetGasStationsAsync(value);
    }

    private void Select(MileageTracker? newValue)
    {
        if (newValue != null)
        {
            startLocation = newValue.Start;
            endLocation = newValue.End;
            travelExpanded = true;
        }
        else
        {
            travelExpanded = false;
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

    private void OnDateChanged(DateTime? value)
    {
        date = value == null ? DateTime.Now : value;
        dateInvalid = !IsPlausibleExpenseDate(date);
    }

    private static bool IsPlausibleExpenseDate(DateTime? value)
    {
        if (value == null)
            return true;

        var day = value.Value.Date;
        return day.Year >= 2000 && day <= DateTime.Today.AddDays(1);
    }

    private void ApplyScannedDate(DateTime? value)
    {
        date = value == null || value == DateTime.MinValue ? DateTime.Today : value.Value.Date;
        dateInvalid = !IsPlausibleExpenseDate(date);
        if (dateInvalid)
            Snackbar.Add("The date is not valid. Open Travel and choose the correct date.", Severity.Warning);
    }

    private async Task OpenFuelPanelAsync()
    {
        gasExpanded = true;
        travelExpanded = false;
        if (fuelPanel != null)
            await fuelPanel.ExpandAsync();
    }

    private async Task Submit()
    {
        await form!.Validate();

        if (!isValid)
        {
            Snackbar.Add("Please complete all required fields.", Severity.Error);
            return;
        }

        errorMsg = "";

        if (distance <= 0)
        {
            Snackbar.Add("End Odometer must be greater than Start Odometer.", Severity.Warning);
            return;
        }

        if (!IsPlausibleExpenseDate(date))
        {
            dateInvalid = true;
            Snackbar.Add(Constants.InvalidDateMessage, Severity.Warning);
            return;
        }

        if ((!string.IsNullOrEmpty(gasStation) &&
             (fuelType == null || fuelPrice == null || fuelFilled == null || fuelRate == null))
            || (string.IsNullOrEmpty(gasStation) &&
                (fuelType != null || fuelPrice != null || fuelFilled != null || fuelRate != null)))
        {
            Snackbar.Add("Please complete all Fuel Details.", Severity.Warning);
            return;
        }

        try
        {
            if (fuelFilled != null && fuelFilled > 0)
                fuelMileage = isImperial
                    ? (mileage + distance) / fuelFilled.Value
                    : fuelFilled.Value * 100m / (mileage + distance);

            var newMileage = new MileageTracker
            {
                Date = DateOnly.FromDateTime(date!.Value),
                Start = startLocation!.Trim(),
                End = endLocation!.Trim(),
                OdoStart = isImperial ? (int)Math.Round(Constants.Conversions.MilesToKm * odoStart) : odoStart,
                OdoEnd = isImperial ? (int)Math.Round(Constants.Conversions.MilesToKm * odoEnd) : odoEnd,
                Detail = detail,
                Distance = isImperial ? (int)Math.Round(Constants.Conversions.MilesToKm * distance) : distance,
                Mileage = string.IsNullOrEmpty(gasStation) ? 0 :
                    isImperial ? (int)Math.Round(Constants.Conversions.MilesToKm * (mileage + distance)) :
                    mileage + distance,
                GasStation = gasStation?.Trim() ?? null,
                FuelType = fuelType,
                FuelPrice = fuelPrice,
                FuelFilled = fuelFilled == null ? fuelFilled :
                    isImperial ? Math.Round(Constants.Conversions.UsGallonsToLitres * fuelFilled.Value, 3) :
                    fuelFilled.Value,
                FuelRate = fuelRate,
                Vehicle = vehicle!
            };

            if (!string.IsNullOrEmpty(gasStation))
            {
                newMileage.FuelMileage = Math.Round(fuelMileage!.Value, 2);

                var expense = new ExpenseTracker
                {
                    Date = newMileage.Date,
                    Category = "Travel",
                    Type = isEV ? "Charging" : "Gas",
                    Place = endLocation!.Split('*')[0],
                    Price = fuelPrice!.Value,
                    Detail = newMileage.Vehicle
                };

                var n = await MileageTrackerService.AddMileageAsync(newMileage);
                expense.TripId = newMileage.Id;
                n = await ExpenseTrackerService.AddExpenseAsync(expense);

                if (n > 0)
                {
                    Snackbar.Add(Constants.EntryAddedMessage, Severity.Success);
                    msg = "Adjust the Fuel Price in Expense Tracker if any discounts are applied.";
                    await ClearGasDetails();
                    travelExpanded = true;
                    gasExpanded = false;
                }
            }
            else
            {
                var n = await MileageTrackerService.AddMileageAsync(newMileage);

                if (n > 0)
                {
                    Snackbar.Add(Constants.EntryAddedMessage, Severity.Success);
                    travelExpanded = true;
                    gasExpanded = false;
                }
            }
        }
        catch (DbUpdateException ex)
        {
            if (ex.InnerException is SqliteException sqliteEx &&
                sqliteEx.SqliteErrorCode == 19) // 19 is SQLITE_CONSTRAINT
                errorMsg = "Duplicate entry entered.";
            else
                errorMsg = "An error occurred while saving.";
        }
        catch (Exception ex)
        {
            errorMsg = ex.Message;
            LoggerService.Log($"Submit - {GetType().FullName}", ex);
        }

        finally
        {
            (var latestRecord, mileage, fuelMileage, economy) =
                await MileageTrackerService.GetLatestRecordAsync(vehicle);
            StateHasChanged();
        }
    }

    private async Task Clear()
    {
        date = DateTime.Today;
        dateInvalid = false;

        await ClearTravelDetails();
        await ClearGasDetails();

        errorMsg = "";
        msg = "";
        ocrRawText = "";
    }

    private async Task ClearTravelDetails()
    {
        if (endRef != null)
        {
            await endRef.ClearAsync();
            await endRef.ResetValidationAsync();
        }

        if (DetailRef != null)
            await DetailRef.ClearAsync();

        if (!string.IsNullOrWhiteSpace(vehicle))
            odoStart = await MileageTrackerService.GetLatestOdometerAsync(vehicle);
    }

    private async Task ClearGasDetails()
    {
        gasStation = null;
        fuelType = null;
        fuelFilled = null;
        fuelRate = null;
        fuelMileage = null;

        if (gasRef != null)
            await gasRef.ClearAsync();
        if (fuelRef != null)
            await fuelRef.ClearAsync();
        if (priceRef != null)
            await priceRef.ResetAsync();
        if (filledRef != null)
            await filledRef.ResetAsync();
        if (rateRef != null)
            await rateRef.ResetAsync();
    }

    private void View()
    {
        NavigationManager.NavigateTo("/mileage-tracker/view");
    }

    private async Task OnScan()
    {
        try
        {
            var status = await Permissions.CheckStatusAsync<Permissions.Camera>();

            if (status != PermissionStatus.Granted)
            {
                status = await Permissions.RequestAsync<Permissions.Camera>();
                if (status != PermissionStatus.Granted) return;
            }

            var photo = await MediaPicker.Default.CapturePhotoAsync(new MediaPickerOptions
            {
                Title =
                    "Take a clear photo of the receipt. \nMake sure the header and the total are clearly visible."
            });

            if (photo == null) return;

            isLoading = true;
            StateHasChanged();
            await Task.Yield();

            if (Constants.IsAdmin)
            {
                try
                {
                    await ProcessLocal(photo);
                    //await ProcessCloud(photo);
                }
                catch
                {
                    await OcrService.InitAsync();
                    await ProcessLocal(photo);
                }
            }
            else
            {
                // WARM UP THE OCR ENGINE (Fixes the iPhone error)
                await OcrService.InitAsync();
                await ProcessLocal(photo);
            }
        }
        catch (Exception ex)
        {
            errorMsg = ex.Message;
            LoggerService.Log($"OnScan - {GetType().FullName}", ex);
        }
        finally
        {
            if (isLoading)
            {
                isLoading = false;
                await OpenFuelPanelAsync();
                StateHasChanged();
            }
        }
    }

    private async Task ProcessLocal(FileResult photo)
    {
        using var stream = await photo.OpenReadAsync();
        using var ms = new MemoryStream();
        await stream.CopyToAsync(ms);
        ms.Position = 0;
        var imageBytes = ms.ToArray();
        var optimizedBytes = await ReceiptService.PreprocessImageForOcrAsync(imageBytes);

        var options = new OcrOptions.Builder()
            .SetLanguage("en-US")
            .SetTryHard(true)
            .Build();

        var result = await Task.Run(() => OcrService.RecognizeTextAsync(optimizedBytes, options));
        if (result != null && result.Success)
        {
            var ocrText = result.Lines is { Count: > 0 }
                ? string.Join('\n', result.Lines)
                : result.AllText ?? "";
            ocrRawText = ocrText;
            List<string> GasStations = await MileageTrackerService.GetGasStationsAsync(string.Empty);
            DateTime scannedDate;
            string? scannedFuel;
            (scannedDate, gasStation, endLocation, fuelRate, fuelFilled, scannedFuel) =
                ReceiptService.ParseGasReceiptData(ocrText, GasStations);
            ApplyScannedDate(scannedDate);
            if (!string.IsNullOrWhiteSpace(scannedFuel))
                fuelType = scannedFuel;
            var savedEnds = await MileageTrackerService.GetSavedEndLocationsAsync();
            var matchedEnd = ReceiptService.MatchSavedEndLocation(endLocation, savedEnds);
            endLocation = matchedEnd ?? $"{gasStation}*{endLocation}";
            LoggerService.Log("Gas receipt fuel type",
                extraInfo: $"FuelType={scannedFuel ?? "(none)"} Text={ocrText}");
        }

        StateHasChanged();
    }

    private async Task ShowScannedText()
    {
        var parameters = new DialogParameters<ScannedText>
        {
            { x => x.Text, ocrRawText }
        };
        var options = new DialogOptions
        {
            CloseButton = true,
            MaxWidth = MaxWidth.Small,
            FullWidth = true
        };
        var dialog = await DialogService.ShowAsync<ScannedText>("Scanned text", parameters, options);
        var result = await dialog.Result;
        if (result is { Canceled: false })
            Snackbar.Add(Constants.ScannedTextCopiedMessage, Severity.Success);
    }

    private async Task ProcessCloud(FileResult photo)
    {
        errorMsg = "";
        var response = await NevAPIService.ParseReceiptImageAsync(photo, "Gas");

        if (response.IsSuccessStatusCode)
        {
            var result = await response.Content.ReadFromJsonAsync<ReceiptResult>();

            if (result != null && string.IsNullOrEmpty(result.Error))
            {
                date = result.TransactionDate?.Date;
                var output = result.MerchantDetails; // e.g., "Shell*123 Main St"
                var amount = result.AmountDetails; // e.g., "1.54^45.2"

                if (!string.IsNullOrEmpty(output) && output.Contains('*'))
                {
                    endLocation = output;
                    gasStation = output.Substring(0, output.IndexOf('*'));
                }

                if (!string.IsNullOrEmpty(amount) && amount.Contains('^'))
                {
                    fuelRate = Convert.ToDecimal(amount.Substring(0, amount.LastIndexOf('^')));
                    fuelFilled = Convert.ToDecimal(amount.Substring(amount.LastIndexOf('^') + 1));
                }
            }
            else
            {
                //errorMsg = result?.Error ?? "The API returned an empty tracking payload.";
                throw new InvalidDataException(errorMsg);
            }
        }
        else
        {
            //errorMsg = await response.Content.ReadAsStringAsync();
            throw new InvalidDataException(errorMsg);
        }

        StateHasChanged();
    }
}