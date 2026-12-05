namespace NevApps.Components.Pages.Shenshai;

using System.Globalization;
using Classes;
using MudBlazor;
using NevDBClass.Models;
using System.Text.RegularExpressions;
using Microsoft.AspNetCore.Components;

public partial class Reminders
{
    [SupplyParameterFromQuery(Name = "view")]
    public bool ShowList { get; set; }

    private bool? previousShowList;

    protected override void OnParametersSet()
    {
        if (previousShowList == ShowList)
            return;
        previousShowList = ShowList;
        if (ShowList)
        {
            isFormExpanded = false;
            isTableExpanded = true;
        }
    }

    private async Task ShowObservances()
    {
        var options = new DialogOptions
        {
            CloseOnEscapeKey = true,
            MaxWidth = MaxWidth.Small,
            FullWidth = true
        };
        var dialog = await DialogService.ShowAsync<NevApps.Components.Dialogs.ZoroastrianObservances>(
            Constants.ObservancesListTitle, options);
        var result = await dialog.Result;
        if (result is { Canceled: false })
            await LoadReminders();
    }

    private bool isValid, isEditing, isFormExpanded = true, isTableExpanded;
    private string roj = "", mah = "", dateInputString = string.Empty;
    private Reminder newReminder = new();
    private MudForm form = default!;
    private List<Reminder> reminders = new();
    private readonly Dictionary<int, DateTime> nextById = new();
    private MudDataGrid<Reminder>? reminderGrid;
    private bool showReminderFilters;
    private string searchText = string.Empty;
    private IReadOnlyCollection<Reminder.ReminderType> selectedTypes = Array.Empty<Reminder.ReminderType>();
    private IReadOnlyCollection<string> selectedMahs = Array.Empty<string>(), selectedRojs = Array.Empty<string>();
    private DateRange reminderDateRange = new(null, null);
    private readonly ShenshahiCalendar filterCalendar = new();

    private int ActiveFilterCount => (string.IsNullOrWhiteSpace(searchText) ? 0 : 1)
                                     + selectedTypes.Count + selectedMahs.Count + selectedRojs.Count
                                     + (reminderDateRange.Start.HasValue || reminderDateRange.End.HasValue ? 1 : 0);

    private void ToggleReminderFilters()
    {
        showReminderFilters = !showReminderFilters;
        if (showReminderFilters)
            isTableExpanded = true;
    }

    private void OnReminderSearchChanged(string value)
    {
        searchText = value ?? string.Empty;
        reminderGrid?.NavigateTo(Page.First);
    }

    private void OnReminderTypesChanged(IReadOnlyCollection<Reminder.ReminderType> values)
    {
        selectedTypes = values ?? Array.Empty<Reminder.ReminderType>();
        reminderGrid?.NavigateTo(Page.First);
    }

    private void OnReminderMahsChanged(IReadOnlyCollection<string> values)
    {
        selectedMahs = values ?? Array.Empty<string>();
        reminderGrid?.NavigateTo(Page.First);
    }

    private void OnReminderRojsChanged(IReadOnlyCollection<string> values)
    {
        selectedRojs = values ?? Array.Empty<string>();
        reminderGrid?.NavigateTo(Page.First);
    }

    private void OnReminderDateRangeChanged(DateRange value)
    {
        reminderDateRange = value ?? new DateRange(null, null);
        reminderGrid?.NavigateTo(Page.First);
    }

    private void ClearReminderFilters()
    {
        searchText = string.Empty;
        selectedTypes = Array.Empty<Reminder.ReminderType>();
        selectedMahs = selectedRojs = Array.Empty<string>();
        reminderDateRange = new DateRange(null, null);
        reminderGrid?.NavigateTo(Page.First);
    }

    /// <summary>Combines text and calendar filters while retaining the upcoming-occurrence order.</summary>
    private bool MatchesReminderFilters(Reminder item)
    {
        var term = searchText.Trim();
        if (term.Length > 0 && !item.Name.Contains(term, StringComparison.OrdinalIgnoreCase)
                            && !(item.Notes?.Contains(term, StringComparison.OrdinalIgnoreCase) ?? false))
            return false;
        if (selectedTypes.Count > 0 && !selectedTypes.Contains(item.Type))
            return false;
        if (selectedMahs.Count > 0 && !selectedMahs.Contains(item.Mah ?? string.Empty, StringComparer.OrdinalIgnoreCase))
            return false;
        if (selectedRojs.Count > 0 && !selectedRojs.Contains(item.Roj ?? string.Empty, StringComparer.OrdinalIgnoreCase))
            return false;
        var next = NextOccurrence(item).Date;
        return (!reminderDateRange.Start.HasValue || next >= reminderDateRange.Start.Value.Date)
               && (!reminderDateRange.End.HasValue || next <= reminderDateRange.End.Value.Date);
    }

    private DateTime? selectedDate
    {
        get => newReminder.Date == default
            ? null
            : new DateTime(newReminder.Date.Year, newReminder.Date.Month, newReminder.Date.Day);
        set
        {
            if (value.HasValue)
            {
                newReminder.Date = DateOnly.FromDateTime(value.Value);
                var calendar = new ShenshahiCalendar();
                (roj, mah, _) = calendar.GetRojAndMah(selectedDate.Value);
                newReminder.Roj = roj;
                newReminder.Mah = mah;
            }
        }
    }

    private string? ValidateDateInput(string value)
    {
        if (string.IsNullOrWhiteSpace(value))
            return "Date is required";

        var isValidDate = DateTime.TryParseExact(value, "yyyy-MM-dd",
            CultureInfo.InvariantCulture, DateTimeStyles.None, out var parsed);

        if (isValidDate)
        {
            selectedDate = parsed;
            return null; // Valid! MudForm sets isValid = true
        }

        selectedDate = null;
        return "Invalid date format (YYYY-MM-DD)."; // Invalid! MudForm sets isValid = false
    }

    private async Task OnDateInputBlur()
    {
        if (!string.IsNullOrWhiteSpace(dateInputString) && ValidateDateInput(dateInputString) != null)
            await DialogService.ShowMessageBoxAsync("Error",
                "Please enter date in correct format (YYYY-MM-DD) Eg. 1999-01-01");

        if (string.IsNullOrWhiteSpace(dateInputString))
        {
            selectedDate = null;
            return;
        }

        // Clean the input
        var digits = Regex.Replace(dateInputString, @"[^\d]", "");

        if (digits.Length > 8)
            digits = digits.Substring(0, 8);

        // Auto-format to YYYY-MM-DD
        if (digits.Length >= 8)
            dateInputString = $"{digits.Substring(0, 4)}-{digits.Substring(4, 2)}-{digits.Substring(6, 2)}";
        else if (digits.Length >= 6)
            dateInputString = $"{digits.Substring(0, 4)}-{digits.Substring(4, 2)}-{digits.Substring(6)}";
        else if (digits.Length >= 4)
            dateInputString = $"{digits.Substring(0, 4)}-{digits.Substring(4)}";
        else
            dateInputString = digits;

        // Try to parse
        if (DateTime.TryParseExact(dateInputString, "yyyy-MM-dd",
                CultureInfo.InvariantCulture,
                DateTimeStyles.None,
                out var parsedDate))
        {
            selectedDate = parsedDate;
            newReminder.Date = DateOnly.FromDateTime(parsedDate);
        }
        else
        {
            selectedDate = null;
        }
    }

    protected override async Task OnInitializedAsync()
    {
        try
        {
            await LoadReminders();
        }
        catch (Exception ex)
        {
            LoggerService.Log($"OnInitializedAsync - {GetType().FullName}", ex);
            Snackbar.Add(ex.Message, Severity.Error);
        }
    }

    private async Task LoadReminders()
    {
        var all = await ReminderService.GetAllRemindersAsync();
        var calendar = new ShenshahiCalendar();
        var today = DateTime.Today;

        var ordered = all
            .Select(item => (Item: item, Next: NextShenshaiDate(calendar, item, today)))
            .OrderBy(x => x.Next)
            .ThenBy(x => x.Item.Name)
            .ToList();

        nextById.Clear();
        foreach (var row in ordered)
            nextById[row.Item.Id] = row.Next;

        reminders = ordered.Select(x => x.Item).ToList();
    }

    private DateTime NextOccurrence(Reminder item)
    {
        if (nextById.TryGetValue(item.Id, out var next))
            return next;

        return item.Date.ToDateTime(TimeOnly.MinValue);
    }

    // Next Roj-Mah on or after today. A date already passed this year moves to next year.
    private static DateTime NextShenshaiDate(ShenshahiCalendar calendar, Reminder item, DateTime today)
    {
        try
        {
            if (!string.IsNullOrWhiteSpace(item.Mah) && !string.IsNullOrWhiteSpace(item.Roj))
            {
                var next = calendar.GetDateFromRojMah(item.Mah, item.Roj, today.Year);
                if (next.Date < today)
                    next = calendar.GetDateFromRojMah(item.Mah, item.Roj, today.Year + 1);
                return next.Date;
            }
        }
        catch (ArgumentException)
        {
        }

        var recorded = item.Date.ToDateTime(TimeOnly.MinValue);
        var day = Math.Min(recorded.Day, DateTime.DaysInMonth(today.Year, recorded.Month));
        var thisYear = new DateTime(today.Year, recorded.Month, day);
        return thisYear < today ? thisYear.AddYears(1) : thisYear;
    }

    private async Task SaveReminder()
    {
        try
        {
            await form.Validate();
            if (!isValid) return;

            if (isEditing)
            {
                await ReminderService.UpdateReminderAsync(newReminder);
                Snackbar.Add("Entry updated successfully!", Severity.Success);
            }
            else
            {
                await ReminderService.AddReminderAsync(newReminder);
                Snackbar.Add(Constants.EntryAddedMessage, Severity.Success);
            }

            await ResetForm();
            await LoadReminders();
        }
        catch (Exception ex)
        {
            LoggerService.Log($"SaveReminder - {GetType().FullName}", ex);
            Snackbar.Add(ex.Message, Severity.Error);
        }
    }

    private void EditReminder(Reminder reminder)
    {
        isEditing = true;
        newReminder = new Reminder
        {
            Id = reminder.Id,
            Name = reminder.Name,
            Type = reminder.Type,
            Date = reminder.Date,
            Notes = reminder.Notes,
            Roj = reminder.Roj,
            Mah = reminder.Mah
        };
        dateInputString = reminder.Date == default ? string.Empty : reminder.Date.ToString("yyyy-MM-dd");
        isFormExpanded = true;
        isTableExpanded = false;
        StateHasChanged();
    }

    private async Task DeleteReminder(Reminder reminder)
    {
        var result = await DialogService.ShowMessageBoxAsync("Confirm Delete",
            "Are you sure you want to delete this record? This action cannot be undone.", "Yes",
            cancelText: "Cancel");

        if (result == true)
        {
            await ReminderService.DeleteReminderAsync(reminder.Id);
            Snackbar.Add("Entry deleted", Severity.Info);
            await LoadReminders();
        }
    }

    private async Task CancelEdit()
    {
        isFormExpanded = false;
        isTableExpanded = true;
        await ResetForm();
    }

    private async Task ResetForm()
    {
        isEditing = false;
        newReminder = new Reminder();
        selectedDate = null;
        if (form != null) await form.ResetAsync();
    }

    private Color GetChipColor(Reminder reminder)
    {
        if (reminder.Type == Reminder.ReminderType.Consecration) return Color.Warning;

        if (reminder.Type == Reminder.ReminderType.Birthday)
        {
            var isDeceased = reminders.Any(r =>
                r.Type == Reminder.ReminderType.Death &&
                string.Equals(r.Name?.Trim(), reminder.Name?.Trim(), StringComparison.OrdinalIgnoreCase));

            // Return Dark or Surface color if deceased, otherwise keep Success (Green)
            return isDeceased ? Color.Surface : Color.Success;
        }

        return reminder.Type switch
        {
            Reminder.ReminderType.Anniversary => Color.Secondary,
            Reminder.ReminderType.Death => Color.Default,
            _ => Color.Default
        };
    }

    private string GetReminderEmoji(Reminder reminder)
    {
        if (reminder.Type == Reminder.ReminderType.Consecration) return "🔥";

        if (reminder.Type == Reminder.ReminderType.Birthday)
        {
            // Check if there is a Death record for the same person
            var isDeceased = reminders.Any(r =>
                r.Type == Reminder.ReminderType.Death &&
                string.Equals(r.Name?.Trim(), reminder.Name?.Trim(), StringComparison.OrdinalIgnoreCase));

            return isDeceased ? "🕯" : "🎂";
        }

        return reminder.Type switch
        {
            Reminder.ReminderType.Anniversary => "❤️",
            Reminder.ReminderType.Death => "🕊️",
            _ => "📌"
        };
    }
}
