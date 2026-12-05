namespace NevApps.Components.Test;

using Microsoft.AspNetCore.Components;
using Services;
using MudBlazor;

public partial class Test
{
    [Inject] private IReceiptScanService ScanService { get; set; } = default!;

    private bool busy, hasExpense, hasGas, isEv, isImperial;
    private string? error, rawText, imageSrc, imageSizeMb, expensePlace, gasStation, gasAddress, fuelType;
    private List<string> savedPlaceNames = [], savedGasStations = [];

    private DateTime? expenseDate, gasDate;
    private decimal expenseAmount, fuelFilled, fuelRate;
    private ReceiptParseResult? lastReceipt;

    private decimal? fuelPrice, fuelMileage;

    private string rateUnit => isEv ? "(Price/kWh)" : isImperial ? "(Price/Gallon)" : "(Price/Litre)";
    private string filledUnit => isEv ? "(kWh)" : isImperial ? "(Gallons)" : "(Litres)";

    private string economyUnit => isEv
        ? isImperial ? "(mi/kWh)" : "(kWh/100km)"
        : isImperial
            ? "(MPG)"
            : "(L/100km)";

    protected override async Task OnInitializedAsync()
    {
        try
        {
            savedPlaceNames = (await ExpenseTrackerService.GetPlacesForReceiptScanAsync())
                .Where(place => !string.IsNullOrWhiteSpace(place))
                .Select(place => place.Trim())
                .ToList();
            savedGasStations = (await MileageTrackerService.GetGasStationsAsync(string.Empty))
                .Where(name => !string.IsNullOrWhiteSpace(name))
                .Select(name => name!.Trim())
                .ToList();
            var settings = await SettingsService.GetSettingsAsync();
            isImperial = settings.Any(x => x.SettingKey == "country" &&
                                           x.SettingValue?.ToLower() == "united states");
        }
        catch (Exception ex)
        {
            error = ex.Message;
            LoggerService.Log("Receipt scan test load", ex);
            Snackbar.Add(ex.Message, Severity.Error);
        }
    }

    private async Task ScanExpenseReceipt()
    {
        if (busy)
            return;

        busy = true;
        error = null;
        try
        {
            var result = await ScanService.ScanAsync(
                new ReceiptScanOptions(ReceiptScan.Expense, savedPlaceNames));
            ApplyCapture(result);
            if (!result.Success || result.Receipt == null)
            {
                error = result.ErrorMessage ?? "Scan failed";
                Snackbar.Add(error, Severity.Warning);
                return;
            }

            expenseDate = result.Receipt.Date ?? DateTime.Now;
            expenseAmount = result.Receipt.Total ?? 0m;
            expensePlace = result.Receipt.Place ?? "Unknown";
            lastReceipt = result.Receipt;
            hasExpense = true;
            Snackbar.Add("Expense receipt scanned.", Severity.Success);
        }
        catch (Exception ex)
        {
            error = ex.Message;
            LoggerService.Log("ScanExpenseReceipt", ex);
            Snackbar.Add(ex.Message, Severity.Error);
        }
        finally
        {
            busy = false;
        }
    }

    private Task ScanMileageReceipt()
    {
        return ScanMileage(ReceiptScan.Fuel, "Fuel receipt scanned.");
    }

    private Task ScanEvReceipt()
    {
        return ScanMileage(ReceiptScan.Ev, "EV receipt scanned.");
    }

    private async Task ScanMileage(ReceiptScan scan, string success)
    {
        if (busy)
            return;

        busy = true;
        error = null;
        try
        {
            var result = await ScanService.ScanAsync(
                new ReceiptScanOptions(scan, KnownStations: savedGasStations));
            ApplyCapture(result);
            if (!result.Success || result.Mileage == null)
            {
                error = result.ErrorMessage ?? "Scan failed";
                Snackbar.Add(error, Severity.Warning);
                return;
            }

            var mileage = result.Mileage;
            isEv = mileage.Scan == ReceiptScan.Ev;
            gasDate = mileage.Date;
            gasStation = mileage.Station;
            gasAddress = mileage.Address;
            fuelRate = mileage.Rate;
            fuelFilled = mileage.Filled;
            fuelPrice = mileage.Price;
            fuelType = mileage.Type;
            fuelMileage = mileage.Mileage;
            hasGas = true;
            Snackbar.Add(success, Severity.Success);
        }
        catch (Exception ex)
        {
            error = ex.Message;
            LoggerService.Log(scan == ReceiptScan.Ev ? "ScanEvReceipt" : "ScanMileageReceipt", ex);
            Snackbar.Add(ex.Message, Severity.Error);
        }
        finally
        {
            busy = false;
        }
    }

    private void ApplyCapture(ScanReceiptResult result)
    {
        rawText = result.RawOcrText;
        imageSrc = ToImageSrc(result.ProcessedImageBytes);
        imageSizeMb = imageSrc == null
            ? null
            : (result.ProcessedImageBytes!.Length / (1024d * 1024d)).ToString("0.00");
    }

    private static string? ToImageSrc(byte[]? bytes)
    {
        if (bytes is not { Length: > 3 })
            return null;

        var mime = bytes[0] == 0x89 && bytes[1] == 0x50 ? "image/png" : "image/jpeg";
        return $"data:{mime};base64,{Convert.ToBase64String(bytes)}";
    }
}