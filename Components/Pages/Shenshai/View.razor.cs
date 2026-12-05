namespace NevApps.Components.Pages.Shenshai;

using Microsoft.AspNetCore.Components;
using Classes;
using MudBlazor;
using CoordinateSharp;
using Muhurat = Dialogs.Muhurat;

public partial class View : IDisposable
{
    private CancellationTokenSource? _cancellationToken, _moonPhaseCts;
    private bool isLoading, isNavroz;
    private string rojName = "", mahName = "", currentMuharat = "";
    private List<CalendarCell> lst = new();
    private List<string> rojNames = new(), days = new();
    private List<DateOnly> dates = new();
    private Dictionary<DateOnly, string> moonDates = new();
    private DateTime currentDate = DateTime.Now;
    private DateTime? selectedDate = DateTime.Today;
    private TimeSpan? selectedTime = new TimeSpan(DateTime.Now.Hour, DateTime.Now.Minute, DateTime.Now.Second);
    private ShenshahiCalendar shenshahi = new();
    private Location? myLocation;
    private bool calendarInitialized, hasShownReminderPrompt, isReminderPromptOpen;

    protected override void OnInitialized()
    {
        NavigationManager.LocationChanged += OnCalendarLocationChanged;
    }

    private bool IsCalendarVisible => NavigationManager.ToBaseRelativePath(NavigationManager.Uri)
        .Split('?', '#')[0].Trim('/').Equals("shenshai/view", StringComparison.OrdinalIgnoreCase);

    private void OnCalendarLocationChanged(object? sender, Microsoft.AspNetCore.Components.Routing.LocationChangedEventArgs e)
    {
        if (!IsCalendarVisible)
            hasShownReminderPrompt = false;
        else
            _ = InvokeAsync(StateHasChanged);
    }

    protected override async Task OnAfterRenderAsync(bool firstRender)
    {
        if (!calendarInitialized || !IsCalendarVisible || hasShownReminderPrompt || isReminderPromptOpen)
            return;

        hasShownReminderPrompt = true;
        isReminderPromptOpen = true;
        try
        {
            await ShowKhordadSalGreetingAsync();
            await ShowDisoMessageAsync();
            if (!await SettingsService.ShouldOfferObservancesAsync() || !IsCalendarVisible)
                return;
            var acknowledged = await DialogService.ShowMessageBoxAsync(
                Constants.ObservancesTitle,
                Constants.ObservancesIntroductionMessage,
                "OK",
                options: new DialogOptions
                {
                    MaxWidth = MaxWidth.Small,
                    FullWidth = true,
                    BackdropClick = false,
                    CloseOnEscapeKey = false
                });
            if (acknowledged != true || !IsCalendarVisible)
                return;
            var options = new DialogOptions
            {
                MaxWidth = MaxWidth.Small,
                FullWidth = true,
                CloseOnEscapeKey = true
            };
            var dialog = await DialogService.ShowAsync<Dialogs.ZoroastrianObservances>(
                Constants.AddObservancesTitle, options);
            await dialog.Result;
        }
        catch (Exception ex)
        {
            LoggerService.Log($"OfferObservances - {GetType().FullName}", ex);
        }
        finally
        {
            isReminderPromptOpen = false;
        }
    }

    public void Dispose()
    {
        NavigationManager.LocationChanged -= OnCalendarLocationChanged;
    }

    private async Task ShowKhordadSalGreetingAsync()
    {
        // Use today's date, independently of the date being browsed in the calendar.
        var today = DateTime.Today;
        var (roj, mah, _) = shenshahi.GetRojAndMah(today);
        if (mah != "Fravardin" || roj != "Khordad")
            return;

        var year = shenshahi.GetYazdegerdiYear(today);
        if (!await SettingsService.ShouldShowKhordadSalGreetingAsync(year) || !IsCalendarVisible)
            return;

        var acknowledged = await DialogService.ShowMessageBoxAsync(
            Constants.KhordadSalGreetingTitle,
            Constants.KhordadSalGreetingMessage,
            "OK",
            options: new DialogOptions
            {
                MaxWidth = MaxWidth.Small,
                FullWidth = true,
                BackdropClick = false,
                CloseOnEscapeKey = false
            });
        if (acknowledged == true)
            await SettingsService.MarkKhordadSalGreetingShownAsync(year);
    }

    private async Task ShowDisoMessageAsync()
    {
        var today = DateTime.Today;
        var (roj, mah, _) = shenshahi.GetRojAndMah(today);
        if (mah != "Dae" || roj != "Khurshed")
            return;

        var year = shenshahi.GetYazdegerdiYear(today);
        if (!await SettingsService.ShouldShowDisoMessageAsync(year) || !IsCalendarVisible)
            return;

        var acknowledged = await DialogService.ShowMessageBoxAsync(
            Constants.DisoMessageTitle,
            Constants.DisoMessage,
            "OK",
            options: new DialogOptions
            {
                MaxWidth = MaxWidth.Small,
                FullWidth = true,
                BackdropClick = false,
                CloseOnEscapeKey = false
            });
        if (acknowledged == true)
            await SettingsService.MarkDisoMessageShownAsync(year);
    }

    protected override async Task OnInitializedAsync()
    {
        try
        {
            isLoading = true;
            await GetLocation();
            await LoadCalendar(currentDate);
            isLoading = false;
            isNavroz = StateService.IsNavroz(DateTime.Now.Year, shenshahi.GetMonthFromMah(mahName),
                shenshahi.GetDayFromRoj(rojName));
            if (isNavroz)
            {
                var markupMessage =
                    (MarkupString)Constants.NavrozGreetingMessage;

                var options = new DialogOptions
                {
                    MaxWidth = MaxWidth.Small,
                    FullWidth = true
                };

                await DialogService.ShowMessageBoxAsync(
                    Constants.NavrozGreetingTitle,
                    markupMessage,
                    "Thank You 🙏",
                    options: options
                );
            }

        }
        catch (Exception ex)
        {
            LoggerService.Log($"OnInitializedAsync - {GetType().FullName}", ex);
            Snackbar.Add(Constants.OnLoadErrorMessage, Severity.Error);
        }
        finally
        {
            calendarInitialized = true;
        }
    }

    private async Task OnPullRefresh()
    {
        await GetLocation();
        selectedTime = DateTime.Now.TimeOfDay;
        selectedDate = DateTime.Today;
        await LoadCalendar(DateTime.Now);
    }

    private async Task GetLocation()
    {
        GeolocationRequest request = new(GeolocationAccuracy.Medium, TimeSpan.FromSeconds(10));
        using (_cancellationToken = new CancellationTokenSource())
        {
            if (request != null)
                try
                {
                    myLocation = await Geolocation.GetLocationAsync(request, _cancellationToken.Token);
                }
                catch (Exception)
                {
                }
        }
    }

    private string GetDayLabel(int i)
    {
        if (days != null && i < days.Count && !string.IsNullOrEmpty(days[i]))
            return days[i].Length >= 3 ? days[i].Substring(0, 3).ToUpper() : days[i].ToUpper();
        return "";
    }

    // Change this picker handler to use the safe check method instead of calling LoadCalendar directly
    private async Task OnDateChanged(DateTime? newDate)
    {
        if (newDate.HasValue)
        {
            selectedDate = newDate.Value;
            var selectedDateTime = selectedDate.Value.Date + selectedTime!.Value;

            // This handles running moon logic ONLY if they picked a day outside the current view bounds!
            await HandleDateSelectionChange(selectedDateTime);
        }
    }

    private void OnTimeChanged(TimeSpan? newTime)
    {
        if (newTime.HasValue)
        {
            selectedTime = newTime.Value;
            var selectedDateTime = selectedDate!.Value.Date + selectedTime.Value;
            currentDate = selectedDateTime;
            CalculateMuhuratAndColors(selectedDateTime);
            StateHasChanged();
        }
    }

    private async Task LoadCalendar(DateTime dateTime)
    {
        currentDate = dateTime;
        var localList = new List<CalendarCell>();
        var localDatesList = new List<DateOnly>();

        shenshahi = new ShenshahiCalendar();
        rojNames = shenshahi.SetRoj();
        days = shenshahi.SetDay();
        mahName = "";

        bool isGatha = false, isSpaceFilled = false;
        var Dates = shenshahi.CalculateNavroz(currentDate);
        var startMah = shenshahi.GetStartMah(Dates);
        var startDay = shenshahi.GetStartDay(currentDate, Dates, startMah, out isGatha, out mahName);

        try
        {
            for (var i = 0; i < 30; i++)
                if (!isSpaceFilled)
                {
                    for (var j = 0; j < 7; j++)
                    {
                        if (days[j] == startDay.DayOfWeek.ToString())
                        {
                            isSpaceFilled = true;
                            var cellDate = startDay.AddDays(i);
                            var cell = new CalendarCell
                            {
                                RojName = rojNames[i], Month = cellDate.Month, Day = cellDate.Day,
                                Year = cellDate.Year
                            };
                            localList.Add(cell);
                            localDatesList.Add(cell.Date);
                            break;
                        }

                        localList.Add(new CalendarCell()); // Clean empty cell replacement
                    }
                }
                else
                {
                    if (isGatha && i == 29)
                    {
                        var cellDate = startDay.AddDays(i);
                        var cell = new CalendarCell
                        {
                            RojName = rojNames[i], Month = cellDate.Month, Day = cellDate.Day, Year = cellDate.Year
                        };
                        localList.Add(cell);
                        localDatesList.Add(cell.Date);

                        for (var k = 1; k <= 5; k++)
                        {
                            var gathaDate = startDay.AddDays(i + k);
                            var gathaCell = new CalendarCell
                            {
                                RojName = rojNames[i + k], Month = gathaDate.Month, Day = gathaDate.Day,
                                Year = gathaDate.Year
                            };
                            localList.Add(gathaCell);
                            localDatesList.Add(gathaCell.Date);
                        }
                    }
                    else
                    {
                        var cellDate = startDay.AddDays(i);
                        var cell = new CalendarCell
                        {
                            RojName = rojNames[i], Month = cellDate.Month, Day = cellDate.Day, Year = cellDate.Year
                        };
                        localList.Add(cell);
                        localDatesList.Add(cell.Date);
                    }

                    if (!isGatha && i == 29)
                        while (localList.Count < 35)
                            localList.Add(new CalendarCell());
                }

            // Set the initial current view labels based on the selected day
            var activeCell = localList.FirstOrDefault(c =>
                !c.IsEmpty && c.Day == currentDate.Day && c.Month == currentDate.Month);
            if (activeCell != null) rojName = activeCell.RojName;

            // Apply our safe UI lists swap
            lst = localList;
            dates = localDatesList;

            // Moon calc is slow; do not block the calendar/spinner. Results paint when ready.
            StartMoonPhaseLoad();
        }
        catch (Exception ex)
        {
            await DialogService.ShowMessageBoxAsync("Error", ex.Message);
        }

        // Refresh display values for current selection
        CalculateMuhuratAndColors(currentDate);
    }

    private void CalculateMuhuratAndColors(DateTime targetTime)
    {
        currentMuharat = Classes.Muhurat.GetCurrentMuhurat(targetTime);
    }

    private void OpenFullDayMuhurat()
    {
        var parameters = new DialogParameters<Muhurat>
        {
            { x => x.TargetDate, selectedDate?.Date ?? DateTime.Today },
            { x => x.CurrentMuharatName, currentMuharat }
        };

        var options = new DialogOptions
        {
            CloseButton = true,
            MaxWidth = MaxWidth.Small,
            FullWidth = true
        };

        DialogService.ShowAsync<Muhurat>("Choghadiya Timeline", parameters, options);
    }

    private async Task HandleDateSelectionChange(DateTime nextDate)
    {
        selectedDate = nextDate.Date;
        var fullTargetDateTime = selectedDate.Value + selectedTime!.Value;

        var targetDateOnly = DateOnly.FromDateTime(nextDate);

        // If the date is already calculated inside our visual grid view, don't reload everything!
        if (dates.Contains(targetDateOnly))
        {
            currentDate = fullTargetDateTime;

            // Find matching cell layout state to adjust title indicators smoothly
            var cell = lst.FirstOrDefault(c => !c.IsEmpty && c.Date == targetDateOnly);
            if (cell != null) rojName = cell.RojName;

            CalculateMuhuratAndColors(fullTargetDateTime);
            StateHasChanged();
        }
        else
        {
            // Crossed the boundary line! We need to regenerate the layout grid
            await LoadCalendar(fullTargetDateTime);
        }
    }

    // Tap Event handler directly on individual layout cells
    private void OnCellClicked(CalendarCell cell)
    {
        if (cell == null || cell.IsEmpty) return;

        selectedDate = cell.Date.ToDateTime(TimeOnly.MinValue);
        var fullTargetDateTime = selectedDate.Value + selectedTime!.Value;
        currentDate = fullTargetDateTime;
        rojName = cell.RojName;

        CalculateMuhuratAndColors(fullTargetDateTime);
        StateHasChanged();
    }

    private async Task PreviousMonth()
    {
        if (selectedDate.HasValue)
        {
            // Keep the exact same day, but jump one month back
            selectedDate = selectedDate.Value.AddMonths(-1);
            var selectedDateTime = selectedDate.Value.Date + selectedTime!.Value;
            await LoadCalendar(selectedDateTime);
        }
    }

    private async Task NextMonth()
    {
        if (selectedDate.HasValue)
        {
            // Keep the exact same day, but jump one month forward
            selectedDate = selectedDate.Value.AddMonths(1);
            var selectedDateTime = selectedDate.Value.Date + selectedTime!.Value;
            await LoadCalendar(selectedDateTime);
        }
    }

    private async Task PreviousDay()
    {
        await HandleDateSelectionChange(currentDate.AddDays(-1));
    }

    private async Task NextDay()
    {
        await HandleDateSelectionChange(currentDate.AddDays(1));
    }

    private async Task Today()
    {
        selectedTime = DateTime.Now.TimeOfDay;
        await HandleDateSelectionChange(DateTime.Today);
    }

    private string GetMoonPhaseEmoji(PhaseEnum phase)
    {
        return phase switch
        {
            PhaseEnum.NewMoon => "🌑",
            PhaseEnum.WaxingCrescent => "🌒",
            PhaseEnum.FirstQuarter => "🌓",
            PhaseEnum.WaxingGibbous => "🌔",
            PhaseEnum.FullMoon => "🌕",
            PhaseEnum.WaningGibbous => "🌖",
            PhaseEnum.LastQuarter => "🌗",
            PhaseEnum.WaningCrescent => "🌘",
            _ => "🌕" // Default fallback
        };
    }

    private string CurrentMoonEmoji { get; set; } = "";

    private void StartMoonPhaseLoad()
    {
        _moonPhaseCts?.Cancel();
        _moonPhaseCts?.Dispose();
        _moonPhaseCts = new CancellationTokenSource();
        _ = GetMoonPhaseAsync(_moonPhaseCts.Token);
    }

    private async Task GetMoonPhaseAsync(CancellationToken cancellationToken)
    {
        try
        {
            if (myLocation == null) return;

            var datesSnapshot = dates.ToArray();
            var lat = myLocation.Latitude;
            var lng = myLocation.Longitude;

            var tempMap = new Dictionary<DateOnly, (PhaseEnum Phase, double Fraction)>();
            string? todayEmoji = null;

            foreach (var dateOnly in datesSnapshot)
            {
                cancellationToken.ThrowIfCancellationRequested();

                var targetDateTime = dateOnly.ToDateTime(TimeOnly.MinValue);

                var celestial = await Task.Run(() =>
                    Celestial.CalculateCelestialTimes(lat, lng, targetDateTime), cancellationToken);

                tempMap[dateOnly] = (celestial.MoonIllum.PhaseNameEnum, celestial.MoonIllum.Fraction);

                if (dateOnly == DateOnly.FromDateTime(DateTime.Today))
                    todayEmoji = GetMoonPhaseEmoji(celestial.MoonIllum.PhaseNameEnum);
            }

            var nextMoonDates = new Dictionary<DateOnly, string>();
            for (var i = 0; i < datesSnapshot.Length; i++)
            {
                var cellDate = datesSnapshot[i];
                var (currentPhase, currentFraction) = tempMap[cellDate];

                if (currentPhase == PhaseEnum.NewMoon)
                {
                    nextMoonDates[cellDate] = "N";
                }
                else if (currentPhase == PhaseEnum.FullMoon)
                {
                    var prevFraction = i > 0 && tempMap[datesSnapshot[i - 1]].Phase == PhaseEnum.FullMoon
                        ? tempMap[datesSnapshot[i - 1]].Fraction
                        : 0;

                    var nextFraction = i < datesSnapshot.Length - 1 &&
                                       tempMap[datesSnapshot[i + 1]].Phase == PhaseEnum.FullMoon
                        ? tempMap[datesSnapshot[i + 1]].Fraction
                        : 0;

                    if (currentFraction >= prevFraction && currentFraction >= nextFraction)
                        nextMoonDates[cellDate] = "F";
                }
            }

            cancellationToken.ThrowIfCancellationRequested();

            moonDates = nextMoonDates;
            if (todayEmoji != null)
                CurrentMoonEmoji = todayEmoji;

            await InvokeAsync(StateHasChanged);
        }
        catch (OperationCanceledException)
        {
        }
        catch (Exception ex)
        {
            LoggerService.Log($"GetMoonPhaseAsync - {GetType().FullName}", ex);
        }
    }

    public class CalendarCell
    {
        public string RojName { get; set; } = string.Empty;
        public int Month { get; set; }
        public int Day { get; set; }
        public int Year { get; set; }
        public DateOnly Date => new(Year, Month, Day);
        public bool IsEmpty => string.IsNullOrEmpty(RojName);
    }
}