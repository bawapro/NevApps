namespace NevApps.Components.Pages.Dashboard;

using Classes;
using MudBlazor;
using NevDBClass.Models;

public partial class Reminders
{
    private List<Reminder> reminders = new();
    private List<(Reminder Reminder, DateTime ShenshahiDate)> upcomingReminders = new();

    protected override async Task OnInitializedAsync()
    {
        reminders = await ReminderService.GetAllRemindersAsync();

        var calendar = new ShenshahiCalendar();
        var currentYear = DateTime.Now.Year;
        var today = DateTime.Today;
        var nextWeek = today.AddDays(7);

        upcomingReminders = reminders
            .Select(item =>
            {
                var targetDate = calendar.GetDateFromRojMah(item.Mah, item.Roj, currentYear);
                if (targetDate.Date < today)
                    targetDate = calendar.GetDateFromRojMah(item.Mah, item.Roj, currentYear + 1);
                return (Reminder: item, ShenshahiDate: targetDate);
            })
            .Where(x => x.ShenshahiDate.Date >= today && x.ShenshahiDate.Date <= nextWeek)
            .OrderBy(x => x.ShenshahiDate)
            .ToList();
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