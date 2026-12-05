namespace NevApps.Components.Pages.Dashboard;

using Classes;
using Models;
using Services;
using MudBlazor;

public partial class MileageSummary
{
    private bool isImperial, hasEv, hasGas, isVisible;

    private string culture = "",
        distanceLabel = "",
        filledLabel = "",
        mileageLabel = "",
        volumeUnit = "",
        economyUnit = "";

    private readonly List<VehicleSummary> summaries = new();
    private readonly Dictionary<string, bool> activeVehicles = new(StringComparer.OrdinalIgnoreCase);
    private IReadOnlyList<string> mileageMeasures = [];
    private string homeCurrency = "";
    private int _imageLoadVersion;

    protected override async Task OnInitializedAsync()
    {
        try
        {
            var settingsTask = SettingsService.GetSettingsAsync();
            var summariesTask = MileageTrackerService.GetDashboardSummariesAsync();
            await Task.WhenAll(settingsTask, summariesTask);

            var Settings = await settingsTask;
            var country = Settings.Where(x => x.SettingKey == "country").FirstOrDefault()?.SettingValue!;
            culture = SettingsService.GetCultureCode(country);
            isImperial = Settings.Any(x =>
                x.SettingKey == "country" && x.SettingValue.ToLower() == "united states");

            homeCurrency = Settings.FirstOrDefault(row => row.SettingKey == "currency")?.SettingValue
                .Trim().ToUpperInvariant() is { Length: 3 } code ? code : "CAD";
            foreach (var name in SettingsService.GetActiveVehicleNames(Settings))
                activeVehicles[name] = StateService.GetVehicleIsEV(name);

            mileageMeasures = DashboardCharts.GetMileageMeasures(
                activeVehicles.ContainsValue(false), activeVehicles.ContainsValue(true));

            await LoadVehicleSummaries(await summariesTask);
        }
        catch (Exception ex)
        {
            LoggerService.Log($"OnInitializedAsync - {GetType().FullName}", ex);
            Snackbar.Add(Constants.OnLoadErrorMessage, Severity.Error);
        }
    }

    private IEnumerable<string> VehicleNamesForMeasure(string measure) => activeVehicles
        .Where(vehicle => measure switch
        {
            DashboardCharts.FuelEconomy or DashboardCharts.FuelCost => !vehicle.Value,
            DashboardCharts.EvEfficiency or DashboardCharts.ChargingCost => vehicle.Value,
            _ => true
        })
        .Select(vehicle => vehicle.Key);

    private async Task<IEnumerable<ChartEntry>> LoadChartEntries()
    {
        var rows = await MileageTrackerService.GetAllMileagesAsync();
        if (rows.Count == 0)
            return [];

        var tripIds = rows.Select(row => row.Id).ToArray();
        var expenses = (await ExpenseTrackerService.GetFuelExpensesByTripIdsAsync(tripIds))
            .ToLookup(expense => expense.TripId!.Value);
        var historicalEvs = rows
            .Where(row => expenses[row.Id].Any(expense => expense.Type.Equals("Charging", StringComparison.OrdinalIgnoreCase)))
            .Select(row => row.Vehicle.Trim())
            .ToHashSet(StringComparer.OrdinalIgnoreCase);

        return rows.Select(row =>
        {
            var vehicle = row.Vehicle.Trim();
            var isEv = activeVehicles.TryGetValue(vehicle, out var activeIsEv)
                ? activeIsEv
                : historicalEvs.Contains(vehicle) || StateService.GetVehicleIsEV(vehicle);
            var expense = expenses[row.Id].FirstOrDefault();
            var fields = new Dictionary<string, string?>
            {
                [DashboardCharts.Vehicle] = vehicle,
                ["Start"] = row.Start,
                ["Destination"] = row.End,
                [isEv ? DashboardCharts.ChargingStation : DashboardCharts.GasStation] = row.GasStation,
                [isEv ? DashboardCharts.ChargeType : DashboardCharts.FuelType] = row.FuelType
            };
            var values = new Dictionary<string, decimal> { [DashboardCharts.Distance] = DistanceForChart(row.Distance) };
            string? currency = null;
            // Older fill records can have a recorded total without a linked expense.
            if ((expense?.Price ?? row.FuelPrice) is { } cost)
            {
                values[isEv ? DashboardCharts.ChargingCost : DashboardCharts.FuelCost] = cost;
                var recordedCurrency = expense?.CurrencyCode;
                currency = string.IsNullOrWhiteSpace(recordedCurrency)
                    ? homeCurrency : recordedCurrency.Trim().ToUpperInvariant();
            }

            if (row.FuelFilled is > 0)
                AddFillValues(row, isEv, values);

            var trip = $"{vehicle} · {row.Start} → {row.End}";
            var description = string.Join(" · ", new[] { trip, row.GasStation, row.FuelType }
                .Where(value => !string.IsNullOrWhiteSpace(value)));
            return new ChartEntry("Mileage", row.Date, description, currency, fields, values);
        });
    }

    private decimal DistanceForChart(int km) => isImperial ? km * Constants.Conversions.KmToMiles : km;

    private void AddFillValues(NevDBClass.Models.MileageTracker row, bool isEv,
        Dictionary<string, decimal> values)
    {
        var quantity = row.FuelFilled!.Value;
        if (isEv && row.Mileage > 0 && row.FuelMileage is > 0)
        {
            // Older imperial EV entries applied the gallons-to-litres conversion to kWh.
            // The recorded efficiency lets us identify which convention was used at entry.
            var metric = quantity * 100m / row.Mileage;
            var imperial = row.Mileage * Constants.Conversions.KmToMiles /
                (quantity * Constants.Conversions.LitresToUsGallons);
            if (Math.Abs(imperial - row.FuelMileage.Value) < Math.Abs(metric - row.FuelMileage.Value))
                quantity *= Constants.Conversions.LitresToUsGallons;
        }
        else if (!isEv && isImperial)
        {
            quantity *= Constants.Conversions.LitresToUsGallons;
        }

        values[isEv ? DashboardCharts.EnergyCharged : DashboardCharts.FuelFilled] = quantity;
        if (values.TryGetValue(isEv ? DashboardCharts.ChargingCost : DashboardCharts.FuelCost, out var cost))
            values[isEv ? DashboardCharts.ChargingPrice : DashboardCharts.FuelPrice] = cost / quantity;

        if (row.Mileage <= 0 || (isEv && row.FuelMileage is not > 0))
            return;

        var distance = DistanceForChart(row.Mileage);
        values[DashboardCharts.FillDistance] = distance;
        values[DashboardCharts.FillQuantity] = quantity;
        values[DashboardCharts.ImperialEfficiency] = isImperial ? 1 : 0;
        values[isEv ? DashboardCharts.EvEfficiency : DashboardCharts.FuelEconomy] =
            isImperial ? distance / quantity : quantity * 100m / distance;
    }

    private async Task LoadVehicleSummaries(List<VehicleMileageSummary> rows)
    {
        summaries.Clear(); // Clear to prevent duplicates on refresh

        foreach (var row in rows)
            summaries.Add(new VehicleSummary
            {
                Vehicle = row.Vehicle,
                ImageUrl = "",
                TotalMileage = row.TotalMileage.ToString("N0"),
                TotalFuelCost = row.TotalFuelCost,
                TotalFuelFilled = row.TotalFuelFilled.ToString(),
                FuelMileage = row.FuelMileage.ToString(),
                IsEv = StateService.GetVehicleIsEV(row.Vehicle)
            });

        hasEv = summaries.Any(x => x.IsEv);
        hasGas = summaries.Any(x => !x.IsEv);

        if (hasEv && !hasGas)
        {
            filledLabel = "Energy";
            mileageLabel = "Efficiency";
            volumeUnit = "(kWh)";
            economyUnit = isImperial ? "(mi/kWh)" : "(kWh/100km)";
        }
        else if (hasGas && !hasEv)
        {
            filledLabel = "Fuel Filled";
            mileageLabel = "Fuel Economy";
            volumeUnit = isImperial ? "(Gallons)" : "(Litres)";
            economyUnit = isImperial ? "(MPG)" : "(L/100km)";
        }
        else
        {
            filledLabel = "Volume";
            mileageLabel = "Economy";
            foreach (var summary in summaries)
            {
                summary.TotalFuelFilled += summary.IsEv ? "(kWh)" : isImperial ? "(G)" : "(L)";
                summary.FuelMileage += summary.IsEv ? isImperial ? "(mi/kWh)" : "(kWh/100km)" :
                    isImperial ? "(MPG)" : "(L/100km)";
            }
        }

        distanceLabel = isImperial ? "(miles)" : "(km)";
        isVisible = summaries.Count > 0;
        ShowCachedImagesAndLoadTheRest();
    }

    // Cached photos appear with the totals. A cache miss reads the database off the UI thread.
    private void ShowCachedImagesAndLoadTheRest()
    {
        var version = ++_imageLoadVersion;
        var pending = new List<VehicleSummary>();
        foreach (var summary in summaries)
            if (SettingsService.TryGetCachedVehicleImage(summary.Vehicle, out var cached))
            {
                summary.ImageUrl = cached;
                summary.IsLoading = false;
            }
            else
            {
                summary.ImageUrl = "";
                summary.IsLoading = true;
                pending.Add(summary);
            }

        if (pending.Count == 0)
            return;

        _ = Task.Run(() => LoadImagesAsync(pending, version));
    }

    private async Task LoadImagesAsync(List<VehicleSummary> pending, int version)
    {
        foreach (var summary in pending)
        {
            if (version != _imageLoadVersion)
                return;

            var url = "";
            try
            {
                url = await SettingsService.GetVehicleImageAsync(summary.Vehicle);
            }
            catch (Exception ex)
            {
                LoggerService.Log($"LoadImagesAsync - {GetType().FullName}", ex);
            }

            if (version != _imageLoadVersion)
                return;

            try
            {
                await InvokeAsync(() =>
                {
                    if (version != _imageLoadVersion)
                        return;
                    summary.ImageUrl = url;
                    summary.IsLoading = false;
                    StateHasChanged();
                });
            }
            catch (ObjectDisposedException)
            {
                return;
            }
        }
    }

    private const long MaxImageBytes = 10 * 1024 * 1024;

    private async Task TriggerImageUpload(VehicleSummary item)
    {
        try
        {
            var fileTypes = new FilePickerFileType(
                new Dictionary<DevicePlatform, IEnumerable<string>>
                {
                    { DevicePlatform.iOS, new[] { "public.image" } },
                    { DevicePlatform.Android, new[] { "image/*" } },
                    { DevicePlatform.WinUI, new[] { ".jpg", ".png", ".gif" } }
                });

            var result = await FilePicker.Default.PickAsync(new PickOptions
            {
                PickerTitle = "Select Vehicle Photo",
                FileTypes = fileTypes
            });
            if (result == null) return;

            using var stream = await result.OpenReadAsync();
            await ProcessAndSaveImageAsync(item, stream);
        }
        catch (Exception ex)
        {
            LoggerService.Log($"TriggerImageUpload - {GetType().FullName}", ex);
            Snackbar.Add("The image could not be selected.", Severity.Error);
        }
    }

    private async Task PasteImageFromClipboard(VehicleSummary item)
    {
        try
        {
            if (!await ClipboardImage.HasImageAsync())
            {
                await ShowAlertAsync("No Image Copied", "Copy an image first, then tap paste.");
                return;
            }

            var message = string.IsNullOrEmpty(item.ImageUrl)
                ? $"Use the copied image for {item.Vehicle}?"
                : $"Replace the current image for {item.Vehicle} with the copied image?";

            if (!await ConfirmAsync("Paste Image", message)) return;

            using var stream = await ClipboardImage.OpenImageStreamAsync();
            if (stream == null)
            {
                await ShowAlertAsync("Paste Failed", "The copied image could not be read.");
                return;
            }

            await ProcessAndSaveImageAsync(item, stream);
        }
        catch (Exception ex)
        {
            LoggerService.Log($"PasteImageFromClipboard - {GetType().FullName}", ex);
            Snackbar.Add("The copied image could not be pasted.", Severity.Error);
        }
    }

    private async Task ClearVehicleImage(VehicleSummary item)
    {
        if (!await ConfirmAsync("Remove Image", "This will remove the image from the database. Are you sure?"))
            return;

        item.ImageUrl = "";
        await SettingsService.UpdateVehicleImagePathAsync(item.Vehicle, "");
        Snackbar.Add("Image removed.", Severity.Info);
        StateHasChanged();
    }

    // ---------- Shared pipeline (upload + paste) ----------

    private async Task ProcessAndSaveImageAsync(VehicleSummary item, Stream source)
    {
        var original = await ReadWithLimitAsync(source, MaxImageBytes);
        if (original == null)
        {
            await ShowAlertAsync("File Too Large", "Please select an image under 10MB.");
            return;
        }

        item.IsLoading = true;
        StateHasChanged();

        try
        {
            // Decode, resize, encode and DB write all happen off the UI thread
            var dataUrl = await Task.Run(async () =>
            {
                var url = SettingsService.ToJpegDataUrl(original);
                await SettingsService.UpdateVehicleImagePathAsync(item.Vehicle, url);
                return url;
            });

            item.ImageUrl = dataUrl;
        }
        catch (Exception ex)
        {
            LoggerService.Log($"ProcessAndSaveImageAsync - {GetType().FullName}", ex);
            Snackbar.Add("The image could not be processed.", Severity.Error);
        }
        finally
        {
            item.IsLoading = false;
            StateHasChanged();
        }
    }

    // Returns null if the stream exceeds maxBytes. Works for non-seekable streams too.
    private static async Task<byte[]?> ReadWithLimitAsync(Stream source, long maxBytes)
    {
        using var ms = new MemoryStream();
        var buffer = new byte[81920];
        int read;
        while ((read = await source.ReadAsync(buffer)) > 0)
        {
            if (ms.Length + read > maxBytes) return null;
            ms.Write(buffer, 0, read);
        }

        return ms.ToArray();
    }

    // ---------- Dialog helpers ----------

    // Fully qualified because MudBlazor also has a type named Page
    private static Microsoft.Maui.Controls.Page? CurrentPage =>
        Application.Current?.Windows?.FirstOrDefault()?.Page;

    private async Task ShowAlertAsync(string title, string message)
    {
        var page = CurrentPage;
        if (page != null)
            await page.DisplayAlertAsync(title, message, "OK");
        else
            Snackbar.Add(message, Severity.Warning);
    }

    private async Task<bool> ConfirmAsync(string title, string message)
    {
        var page = CurrentPage;
        if (page == null)
        {
            Snackbar.Add("Unable to show confirmation dialog.", Severity.Warning);
            return false;
        }

        return await page.DisplayAlertAsync(title, message, "Yes", "No");
    }

    public class VehicleSummary
    {
        public string Vehicle { get; set; } = "";
        public string? ImageUrl { get; set; }
        public string TotalMileage { get; set; } = "";
        public decimal TotalFuelCost { get; set; }
        public string TotalFuelFilled { get; set; } = "";
        public string FuelMileage { get; set; } = "";
        public bool IsEv { get; set; }
        public bool IsLoading { get; set; }
    }
}
