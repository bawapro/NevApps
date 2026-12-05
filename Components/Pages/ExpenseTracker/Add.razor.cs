namespace NevApps.Components.Pages.ExpenseTracker;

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
    private bool isLoading,
        isValid,
        typeDisabled = true,
        placeDisabled = true,
        detailDisabled = true,
        isDisabled,
        categorySetting,
        expenseExpanded,
        isScan,
        streetAddressAdd,
        dateInvalid;

    private string ocrRawText = "", selectedCurrency = "CAD", homeCurrency = "CAD", typeHelperText = "Select Type Next";
    private bool? tripEnabled = false;
    private decimal? price;
    private string? category, type, place, detail, frequency, tripName, errorMsg, currencyIcon, streetAddress;
    private List<string> expenseCurrencyCodes = new();
    private Dictionary<string, decimal> expenseTotalsByCurrency = new(), incomeTotalsByCurrency = new();
    private decimal HomeExpenseTotal => expenseTotalsByCurrency.GetValueOrDefault(homeCurrency);
    private decimal HomeIncomeTotal => incomeTotalsByCurrency.GetValueOrDefault(homeCurrency);
    private const string AmountLabel = "Amount";

    private bool ShowCurrencyCodeBelowAmount =>
        currencyIcon == Icons.Material.Filled.AttachMoney &&
        !string.Equals(selectedCurrency, expenseCurrencyCodes.FirstOrDefault(), StringComparison.OrdinalIgnoreCase);

    private string tripMsg =>
        tripEnabled == true ? "Disable once your trip is over." : "Enable when starting a new trip.";

    private DateTime? date, autoPayDate;
    private MudAutocomplete<string>? categoryRef, typeRef, placeRef, detailRef;
    private MudExpansionPanel? expensePanel;
    private List<string>? types, places;
    private MudForm? form;

    protected override async Task OnInitializedAsync()
    {
        date = DateTime.Today;
        (tripEnabled, tripName) = StateService.GetTripState();
        await LoadPageDataAsync(true);
    }

    private async Task OnPullRefresh()
    {
        (tripEnabled, tripName) = StateService.GetTripState();
        await LoadPageDataAsync(false);
    }

    private async Task LoadPageDataAsync(bool pickDefaultCurrency)
    {
        try
        {
            currencyIcon = await SettingsService.GetCurrencyIcon();
            expenseCurrencyCodes = await SettingsService.GetExpenseCurrencyCodesAsync();
            if (pickDefaultCurrency ||
                !expenseCurrencyCodes.Contains(selectedCurrency, StringComparer.OrdinalIgnoreCase))
                selectedCurrency = expenseCurrencyCodes.FirstOrDefault() ?? "CAD";
            currencyIcon = SettingsService.GetCurrencyIconForCode(selectedCurrency);
            await LoadFooterTotals();
        }
        catch (Exception ex)
        {
            LoggerService.Log($"LoadPageDataAsync - {GetType().FullName}", ex);
            Snackbar.Add(Constants.OnLoadErrorMessage, Severity.Error);
        }
    }

    private async Task LoadFooterTotals()
    {
        homeCurrency = await SettingsService.GetHomeCurrencyCodeAsync();
        var expenses = await ExpenseTrackerService.GetAllExpensesAsync();
        var currentMonth = expenses.Where(e => e.Date.Year == DateTime.Today.Year &&
                                               e.Date.Month == DateTime.Today.Month);
        expenseTotalsByCurrency = currentMonth
            .Where(e => e.Category != "Income")
            .GroupBy(e =>
                string.IsNullOrWhiteSpace(e.CurrencyCode) ? homeCurrency : e.CurrencyCode.ToUpperInvariant())
            .ToDictionary(g => g.Key, g => Math.Round(g.Sum(e => e.Price), 2));
        incomeTotalsByCurrency = currentMonth
            .Where(e => e.Category == "Income")
            .GroupBy(e =>
                string.IsNullOrWhiteSpace(e.CurrencyCode) ? homeCurrency : e.CurrencyCode.ToUpperInvariant())
            .ToDictionary(g => g.Key, g => Math.Round(g.Sum(e => e.Price), 2));
    }

    private int FooterExtraLines =>
        Math.Max(
            expenseTotalsByCurrency.Count(x =>
                !string.Equals(x.Key, homeCurrency, StringComparison.OrdinalIgnoreCase)),
            incomeTotalsByCurrency.Count(x =>
                !string.Equals(x.Key, homeCurrency, StringComparison.OrdinalIgnoreCase)));

    private string FooterAmount(decimal amount, string currencyCode)
    {
        var value = amount.ToString("N2");
        return currencyCode != homeCurrency &&
               SettingsService.GetCurrencyIconForCode(currencyCode) == Icons.Material.Filled.AttachMoney
            ? $"{value} ({currencyCode})"
            : value;
    }

    protected override async Task OnAfterRenderAsync(bool firstRender)
    {
        //Message Box works here
        try
        {
            if (firstRender)
            {
                var Settings = await SettingsService.GetSettingsAsync();
                var country = Settings.Where(x => x.SettingKey == "country");
                var CategorySetting = Settings.Where(x => x.SettingKey == "category");

                if (!CategorySetting.Any())
                {
                    isDisabled = true;
                    await DialogService.ShowMessageBoxAsync("Getting Started",
                        "No categories found yet.\nSelect them in Settings - ⚙️ to begin.");
                    StateHasChanged();
                    return;
                }

                if (country != null &&
                    country.Where(x => x.SettingKey == "country").FirstOrDefault()!.SettingValue == "NA")
                {
                    isDisabled = true;
                    await DialogService.ShowMessageBoxAsync("Getting Started",
                        "No country selected yet.\nSelect your country in Settings - ⚙️ to begin.");
                    StateHasChanged();
                    return;
                }

                if (!string.IsNullOrEmpty(CategorySetting.FirstOrDefault()!.SettingValue))
                    categorySetting = true;
            }
        }
        catch (Exception ex)
        {
            LoggerService.Log($"OnAfterRenderAsync - {GetType().FullName}", ex);
        }
    }

    private async Task<IEnumerable<ExpenseTracker>> OnSearch(string value, CancellationToken token)
    {
        var obj = await ExpenseTrackerService.SearchExpenseAsync(value);
        return obj.DistinctBy(d => d.Detail);
    }

    private void OnSearchChanged(ExpenseTracker? newValue)
    {
        if (newValue != null)
        {
            category = newValue.Category;
            type = newValue.Type;
            place = newValue.Place;
            detail = newValue.Detail;
            price = newValue.Price;
            selectedCurrency = string.IsNullOrWhiteSpace(newValue.CurrencyCode)
                ? expenseCurrencyCodes.FirstOrDefault() ?? selectedCurrency
                : newValue.CurrencyCode;
            currencyIcon = SettingsService.GetCurrencyIconForCode(selectedCurrency);
            typeDisabled = false;
            placeDisabled = false;
            detailDisabled = false;
            expenseExpanded = true;
        }
        else
        {
            expenseExpanded = false;
        }
    }

    private async Task<IEnumerable<string>> GetCategories(string value, CancellationToken token)
    {
        var categories = await ExpenseTrackerService.GetCategoriesAsync(value, !categorySetting);

        if (!categories.Any(c => c.Equals("Income", StringComparison.OrdinalIgnoreCase)))
            categories.Insert(0, "Income");

        return categories;
    }

    private void OnCategoryChanged(string value)
    {
        category = value;

        if (!string.IsNullOrEmpty(category))
            typeDisabled = false;
        else
            typeDisabled = true;

        if (categorySetting)
        {
            if (category == "Bank")
                typeHelperText = "e.g. Cash, Cheque, Credit Card, Draft, Fee, Transfer";
            else if (category == "Car")
                typeHelperText = "e.g. Gas, Parking, Rental, Insurance, Toll, Service";
            else if (category == "Food")
                typeHelperText = "e.g. Dine-in, Takeout, Drinks, DoorDash, UberEats";
            else if (category == "Medical")
                typeHelperText = "e.g. Doctor, Pharmacy, Lab, Therapy";
            else if (category == "Income")
                typeHelperText = "e.g. Salary, Bonus, Investment, Refund";
            else if (category == "Travel")
                typeHelperText = "e.g. Hotel, Ticket, Ferry, Bus, Turo, Uber";
            else if (category == "Shopping")
                typeHelperText = "e.g. Online, Electronics, Groceries, Gifts, Store";
            else if (category == "Payment")
                typeHelperText = "e.g. Car, Rent, Utilities, Subscription, Insurance";
            else
                typeHelperText = "Select Type after Category";
        }
    }

    private void OnTypeChanged(string value)
    {
        type = value;

        if (!string.IsNullOrEmpty(type))
            placeDisabled = false;
        else
            placeDisabled = true;
    }

    private void OnPlaceChanged(string value)
    {
        place = value;
        if (!string.IsNullOrEmpty(place))
            detailDisabled = false;
        else
            detailDisabled = true;
    }

    private IEnumerable<string> ValidateCategoryType(string? value)
    {
        if (string.IsNullOrWhiteSpace(value))
        {
            yield return "This is required.";
            yield break;
        }

        if (!Regex.IsMatch(value.Trim(), @"^[a-zA-Z]+$")) yield return "Only letters allowed.";

        if (value.Trim().Length < 3 || value.Trim().Length > 20)
            yield return "Must be at least 3-20 characters.";
    }

    private IEnumerable<string> ValidatePlace(string? value)
    {
        if (string.IsNullOrWhiteSpace(value))
        {
            yield return "Place is required.";
            yield break;
        }

        if (!Regex.IsMatch(value.Trim(), @"^[a-zA-Z0-9'’\- &.,()/]+$"))
            yield return "Only letters, numbers and some special characters allowed.";

        if (value.Trim().Length < 2 || value.Trim().Length > 50)
            yield return "Name must be at least 3-50 characters.";
    }

    private async Task<IEnumerable<string>> GetTypes(string value, CancellationToken token)
    {
        if (!string.IsNullOrEmpty(value))
        {
            var obj = await ExpenseTrackerService.GetTypesAsync(category);
            types = obj.ToList();
            return types
                .Where(p => p.ToLowerInvariant().Contains(value, StringComparison.OrdinalIgnoreCase))
                .OrderBy(p => p.StartsWith(value, StringComparison.OrdinalIgnoreCase) ? 0 : 1)
                .ThenBy(p => p);
        }

        return await ExpenseTrackerService.GetTypesAsync(category);
    }

    private async Task<IEnumerable<string>> GetPlaces(string value, CancellationToken token)
    {
        if (!string.IsNullOrEmpty(value))
        {
            var obj = await ExpenseTrackerService.GetPlacesAsync(type);
            places = obj.ToList();
            return places
                .Where(p => p.ToLowerInvariant().Contains(value, StringComparison.OrdinalIgnoreCase))
                .OrderBy(p => p.StartsWith(value, StringComparison.OrdinalIgnoreCase) ? 0 : 1)
                .ThenBy(p => p);
        }

        return await ExpenseTrackerService.GetPlacesAsync(type);
    }

    private async Task<IEnumerable<string>> GetDetails(string value, CancellationToken token)
    {
        return await ExpenseTrackerService.GetDetailsAsync(value);
    }

    private async Task<IEnumerable<string?>> GetTrips(string value, CancellationToken token)
    {
        return await ExpenseTrackerService.GetTripsAsync(value);
    }

    private void OnDateChanged(DateTime? value)
    {
        date = value == null ? DateTime.Now : value;
        dateInvalid = !IsPlausibleExpenseDate(date);
        UpdateAutoPayDate();
    }

    private static bool IsPlausibleExpenseDate(DateTime? value)
    {
        if (value == null)
            return true;

        var day = value.Value.Date;
        return day.Year >= 2000 && day <= DateTime.Today.AddDays(1);
    }

    private void OnAutoPayDateChanged(string? value)
    {
        frequency = value;
        UpdateAutoPayDate();
    }

    private void UpdateAutoPayDate()
    {
        if (!string.IsNullOrEmpty(frequency) && date.HasValue)
            autoPayDate = ExpenseTrackerService.GetNextDate(date.Value, frequency);
    }

    private void OnTripChanged(bool? value)
    {
        tripEnabled = value;
        tripName = value == null || !value.Value ? string.Empty : tripName;
        StateService.SetTripState(tripEnabled!.Value, tripName!);
    }

    private void SelectCurrency(string currencyCode)
    {
        selectedCurrency = currencyCode;
        currencyIcon = SettingsService.GetCurrencyIconForCode(selectedCurrency);
    }

    private async Task OnSubmit()
    {
        await form!.Validate();

        if (!isValid)
        {
            Snackbar.Add(Constants.RequiredFieldsMessage, Severity.Error);
            return;
        }

        if (price == null || price < 1)
        {
            Snackbar.Add("Amount must be at least 1.", Severity.Warning);
            return;
        }

        if (date == null || string.IsNullOrEmpty(category) || string.IsNullOrEmpty(type) ||
            string.IsNullOrEmpty(place) || string.IsNullOrEmpty(detail))
        {
            Snackbar.Add("Please fill in all required fields maked with *", Severity.Warning);
            return;
        }

        if (!IsPlausibleExpenseDate(date))
        {
            dateInvalid = true;
            Snackbar.Add(Constants.InvalidDateMessage, Severity.Warning);
            return;
        }

        if (tripEnabled == true && string.IsNullOrEmpty(tripName))
        {
            Snackbar.Add("Please provide a trip destination or disable the trip option.", Severity.Warning);
            return;
        }

        try
        {
            var newExpense = new ExpenseTracker
            {
                Date = DateOnly.FromDateTime(date!.Value),
                Category = category!.Trim(),
                Type = type!.Trim(),
                Place = place!.Trim(),
                Price = price!.Value,
                CurrencyCode = selectedCurrency,
                Detail = detail!.Trim(),
                AutoPay = string.IsNullOrEmpty(frequency) ? null : 1,
                Frequency = frequency,
                AutoPayDate = autoPayDate != null ? DateOnly.FromDateTime(autoPayDate.Value) : null,
                TripFlag = tripEnabled == null ? null : tripEnabled.Value ? 1 : null,
                TripDestination = tripEnabled == null ? null : tripEnabled.Value ? tripName : null
            };

            var n = await ExpenseTrackerService.AddExpenseAsync(newExpense);

            if (n > 0)
            {
                Snackbar.Add(Constants.EntryAddedMessage, Severity.Success);
                await LoadFooterTotals();

                //Add entry in Mileage if Address is found on receipt scan.
                if (isScan && streetAddressAdd)
                {
                    var Settings = await SettingsService.GetSettingsAsync();
                    var vehicles = Settings.Where(x => x.SettingKey == "vehicle").Select(s => s.SettingValue)
                        .ToList();
                    var isHome = !string.IsNullOrEmpty(Settings.FirstOrDefault(x => x.SettingKey == "startlocation")
                        ?.SettingValue);
                    var vehicle = vehicles[0];
                    var (latestRecord, mileage, fuelMileage, economy) =
                        await MileageTrackerService.GetLatestRecordAsync(vehicle);

                    var addAddress = new MileageTracker
                    {
                        Vehicle = vehicle,
                        Date = DateOnly.FromDateTime(date!.Value),
                        OdoStart = latestRecord!.OdoEnd,
                        OdoEnd = 0,
                        Distance = 0,
                        Start = isHome ? "Home" : string.Empty,
                        End = place + "*" + streetAddress
                    };

                    await MileageTrackerService.AddMileageAsync(addAddress);
                }
            }

            if (!string.IsNullOrEmpty(tripName))
                StateService.SetTripState(tripEnabled!.Value, tripName);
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
    }

    private async Task OnClear()
    {
        date = DateTime.Today;
        dateInvalid = false;
        price = null;
        ocrRawText = "";

        await Task.WhenAll(categoryRef!.ClearAsync(), typeRef!.ClearAsync(), placeRef!.ClearAsync(),
            detailRef!.ClearAsync());

        await categoryRef.ResetValidationAsync();
        await typeRef.ResetValidationAsync();
        await placeRef.ResetValidationAsync();
        await detailRef.ResetValidationAsync();

        frequency = null;
        autoPayDate = null;
        isScan = false;
        streetAddressAdd = false;
        errorMsg = "";
    }

    private void OnView()
    {
        NavigationManager.NavigateTo("/expense-tracker/view");
    }

    private async Task OnScan()
    {
        try
        {
            isScan = true;
            var status = await Permissions.CheckStatusAsync<Permissions.Camera>();

            if (status != PermissionStatus.Granted)
            {
                status = await Permissions.RequestAsync<Permissions.Camera>();
                if (status != PermissionStatus.Granted) return;
            }

            var photo = await MediaPicker.Default.CapturePhotoAsync(new MediaPickerOptions());

            if (photo == null) return;

            isLoading = true;
            expenseExpanded = true;
            typeDisabled = false;
            placeDisabled = false;
            detailDisabled = false;
            StateHasChanged();
            await Task.Yield();

            // WARM UP THE OCR ENGINE (Fixes the iPhone error)
            await OcrService.InitAsync();

            if (Constants.IsAdmin)
                try
                {
                    await ProcessLocal(photo);
                    //await ProcessCloud(photo);
                }
                catch
                {
                    errorMsg += " Continuing with local scan.";
                    await ProcessLocal(photo);
                }
            else
                await ProcessLocal(photo);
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
                await OpenExpensePanelAsync();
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

        var placesFromDb = await ExpenseTrackerService.GetPlacesForReceiptScanAsync();
        var result = await Task.Run(() => OcrService.RecognizeTextAsync(optimizedBytes, options));
        var lineText = result?.Lines is { Count: > 0 } ? string.Join('\n', result.Lines) : "";
        var ocrText = result?.Lines is { Count: > 0 } ? lineText : result?.AllText;
        ocrRawText = ocrText;

        if (result != null && result.Success && !string.IsNullOrWhiteSpace(ocrText))
        {
            var read = await Task.Run(() =>
            {
                var parsed = ReceiptService.ParseReceiptData(ocrText);
                var found = ReceiptService.FindMatchingPlaces(ocrText, placesFromDb);
                return (parsed, found);
            });
            date = read.parsed.dateTime == DateTime.MinValue ? DateTime.Today : read.parsed.dateTime.Date;
            dateInvalid = !IsPlausibleExpenseDate(date);
            price = read.parsed.Price;

            var matches = read.found;
            if (matches.Count == 1)
                await ApplyScannedPlaceAsync(matches[0]);
            else if (matches.Count > 1)
                await ChooseScannedPlaceAsync(matches);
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

    private async Task ChooseScannedPlaceAsync(IReadOnlyList<string> matches)
    {
        var parameters = new DialogParameters<ReceiptPlaces>
        {
            { x => x.MatchingPlaces, matches }
        };
        var options = new DialogOptions
        {
            CloseButton = true,
            MaxWidth = MaxWidth.ExtraSmall,
            FullWidth = true,
            BackdropClick = false
        };

        var dialog = await DialogService.ShowAsync<ReceiptPlaces>("Select Place", parameters, options);
        var chosen = await dialog.Result;
        if (chosen is not { Canceled: false, Data: string selected } || string.IsNullOrWhiteSpace(selected))
            return;

        await ApplyScannedPlaceAsync(selected);
    }

    private async Task OpenExpensePanelAsync()
    {
        expenseExpanded = true;
        if (expensePanel != null)
            await expensePanel.ExpandAsync();
    }

    private async Task ApplyScannedPlaceAsync(string selected)
    {
        place = selected;
        (category, type, detail) = await ExpenseTrackerService.GetDataByPlaceAsync(selected);
        typeDisabled = false;
        placeDisabled = false;
        detailDisabled = false;
    }

    private async Task ProcessCloud(FileResult photo)
    {
        try
        {
            errorMsg = "";
            var stream = await photo.OpenReadAsync();
            var imageBytes = await ReceiptService.ResizeAndConvertToJpegAsync(stream);
            var optimizedPhoto = await ReceiptService.ConvertBytesToFileResult(imageBytes, photo.FileName);
            var response = await NevAPIService.ParseReceiptImageAsync(optimizedPhoto, "Retail");

            if (response.IsSuccessStatusCode)
            {
                var result = await response.Content.ReadFromJsonAsync<ReceiptResult>();

                if (result != null && string.IsNullOrEmpty(result.Error))
                {
                    date = result.TransactionDate?.Date ?? DateTime.Today;
                    dateInvalid = !IsPlausibleExpenseDate(date);
                    price = Convert.ToDecimal(result.AmountDetails ?? "0");

                    if (!string.IsNullOrEmpty(result.MerchantDetails) && result.MerchantDetails.Contains('*'))
                    {
                        var parts = result.MerchantDetails.Split('*');
                        place = parts[0];
                        streetAddress = parts.Length > 1 ? parts[1] : "";
                        (category, type, detail) = await ExpenseTrackerService.GetDataByPlaceAsync(place);
                    }
                }
                else
                {
                    //errorMsg = result?.Error ?? "The API completed but returned an empty structural payload.";
                    throw new InvalidDataException(errorMsg);
                }
            }
            else
            {
                //errorMsg = await response.Content.ReadAsStringAsync();
                throw new InvalidDataException(errorMsg);
            }
        }
        catch
        {
            //errorMsg = $"Error processing: {ex.Message}";
            throw new InvalidDataException(errorMsg);
        }

        StateHasChanged();
    }
}