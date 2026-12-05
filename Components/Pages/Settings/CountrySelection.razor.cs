namespace NevApps.Components.Pages.Settings;

using Microsoft.AspNetCore.Components;
using static Models.Settings;

public partial class CountrySelection
{
    private string? country = "", currency = "";
    private CurrencyOption? selectedExtraCurrency;
    private List<string> extraCurrencies = new();
    private string DefaultCurrencyCode => currency?.Split(' ').FirstOrDefault() ?? "";

    private IEnumerable<string> AdditionalCurrencyCodes =>
        SettingsService.AllCountries
            .Select(c => c.CurrencyCode)
            .Where(c => !string.IsNullOrWhiteSpace(c) &&
                        SettingsService.IsCurrencyIconSupported(c) &&
                        !string.Equals(c, currency?.Split(' ').FirstOrDefault(),
                            StringComparison.OrdinalIgnoreCase) &&
                        !extraCurrencies.Contains(c, StringComparer.OrdinalIgnoreCase))
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .OrderBy(c => c);

    [Parameter] public bool IsEditMode { get; set; }
    [Parameter] public Country? SelectedCountry { get; set; }
    [Parameter] public EventCallback<Country?> SelectedCountryChanged { get; set; }
    [Parameter] public EventCallback<List<string>> AdditionalCurrenciesChanged { get; set; }

    protected override async Task OnInitializedAsync()
    {
        var Settings = await SettingsService.GetSettingsAsync();
        country = Settings.Where(x => x.SettingKey == "country").FirstOrDefault()?.SettingValue;
        currency = Settings.Where(x => x.SettingKey == "currency").FirstOrDefault()?.SettingValue;
        extraCurrencies = await SettingsService.GetExtraCurrencyCodesAsync();

        if (country != null)
        {
            var obj = SettingsService.AllCountries.FirstOrDefault(c => c.Name == country)!;
            await SelectedCountryChanged.InvokeAsync(obj);
        }
    }

    private Task<IEnumerable<Country>> SearchCountries(string value, CancellationToken cancellationToken)
    {
        if (string.IsNullOrWhiteSpace(value))
            return Task.FromResult(SettingsService.AllCountries.Take(10));

        value = value.Trim().ToLowerInvariant();

        return Task.FromResult(SettingsService.AllCountries
            .Where(c => c.Name.ToLowerInvariant().Contains(value) ||
                        c.Code.ToLowerInvariant().Contains(value))
            .Take(10));
    }

    private async Task OnCountryChanged(Country? country)
    {
        SelectedCountry = country;

        if (country != null)
            currency = $"{country.CurrencyCode} ({country.CurrencySymbol})";
        else
            currency = "";

        await SelectedCountryChanged.InvokeAsync(country); // ← notify parent
    }

    private void OnExtraCurrencyChanged(CurrencyOption? value)
    {
        selectedExtraCurrency = value;
    }

    private void SelectExtraCurrency(string currencyCode)
    {
        selectedExtraCurrency = SettingsService.GetCurrencyOption(currencyCode);
    }

    private async Task AddExtraCurrency()
    {
        if (selectedExtraCurrency is null ||
            !AdditionalCurrencyCodes.Contains(selectedExtraCurrency.Code, StringComparer.OrdinalIgnoreCase))
            return;

        extraCurrencies.Add(selectedExtraCurrency.Code);
        selectedExtraCurrency = null;
        await AdditionalCurrenciesChanged.InvokeAsync(extraCurrencies);
    }

    private async Task RemoveExtraCurrency()
    {
        if (selectedExtraCurrency is null)
            return;

        extraCurrencies.RemoveAll(c =>
            string.Equals(c, selectedExtraCurrency.Code, StringComparison.OrdinalIgnoreCase));
        selectedExtraCurrency = extraCurrencies.Count > 0
            ? SettingsService.GetCurrencyOption(extraCurrencies[0])
            : null;
        await AdditionalCurrenciesChanged.InvokeAsync(extraCurrencies);
    }

    private async Task RemoveExtraCurrency(string currencyCode)
    {
        extraCurrencies.RemoveAll(c => string.Equals(c, currencyCode, StringComparison.OrdinalIgnoreCase));
        if (string.Equals(selectedExtraCurrency?.Code, currencyCode, StringComparison.OrdinalIgnoreCase))
            selectedExtraCurrency = extraCurrencies.Count > 0
                ? SettingsService.GetCurrencyOption(extraCurrencies[0])
                : null;

        await AdditionalCurrenciesChanged.InvokeAsync(extraCurrencies);
    }

    private Task<IEnumerable<CurrencyOption>> SearchCurrencies(string? value, CancellationToken cancellationToken)
    {
        var query = value?.Trim() ?? "";

        return Task.FromResult(AdditionalCurrencyCodes
            .Where(code => SettingsService.CurrencyMatchesQuery(code, query))
            .Select(SettingsService.GetCurrencyOption));
    }
}