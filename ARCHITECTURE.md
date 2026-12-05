# NevApps Architecture

NevApps is a .NET MAUI Blazor Hybrid mobile application. The UI is rendered with
Blazor and MudBlazor inside the native MAUI WebView. Local application data is
stored in SQLite through Entity Framework Core.

| Area               | Technology                                          |
|--------------------|-----------------------------------------------------|
| Application        | .NET 10, .NET MAUI                                  |
| UI                 | Blazor Hybrid, Razor components, MudBlazor          |
| Local database     | SQLite 3, EF Core, migrations                       |
| Native integration | MAUI Essentials, platform-specific Android/iOS code |
| Remote services    | `NevAPIService` over `HttpClient`                   |
| OCR                | `Plugin.Maui.OCR`                                   |

## Runtime composition

`MauiProgram.CreateMauiApp` registers the database factory, UI services, domain
services, native platform services, OCR, and HTTP clients. The SQLite database
is created under `FileSystem.AppDataDirectory` and pending migrations from the
`NevDBClass` project are applied during startup.

```mermaid
flowchart TD
    MAUI[.NET MAUI host] --> WEBVIEW[BlazorWebView]
    WEBVIEW --> LAYOUT[MainLayout]
    LAYOUT --> SHELL[SectionShell]
    SHELL --> PAGES[Razor pages and feature sections]
    PAGES --> SERVICES[Application services]
    SERVICES --> DBFACTORY[IDbContextFactory]
    DBFACTORY --> SQLITE[(SQLite database)]
    SERVICES --> API[NevAPIService]
    API --> CLOUD[NevApps API / Azure-backed support endpoints]
    SERVICES --> NATIVE[MAUI and platform APIs]
```

## UI and navigation

`MainLayout.razor` provides the MudBlazor theme, app bar, settings/navigation
actions, detail-page back action, and the fixed bottom back strip for
non-shell routes.

`SectionShell.razor` keeps the main feature sections mounted and supports
horizontal swipe navigation. `Classes/NavSections.cs` defines the canonical
section order and filters it using the enabled feature flags:

| Route                  | Section                                    |
|------------------------|--------------------------------------------|
| `/`                    | Dashboard/Home                             |
| `/expense-tracker/add` | Expense Tracker                            |
| `/mileage-tracker/add` | Mileage Tracker                            |
| `/shenshai/view`       | Shenshai Calendar                          |
| `/steps-tracker/add`   | Steps Tracker                              |
| `/view-settings`       | Settings                                   |
| `/view-support`        | Admin support entries, only when available |

Expense, Mileage, Shenshai, and Steps routes are included according to the
saved feature settings. Settings is always available. The Support route is
available only to administrators when feedback or issue entries exist.

Detail routes, such as tracker View/Edit pages, are not part of the swipe
section list. They use `MainLayout`'s detail navigation and scroll container.
`/steps-tracker/view` lists saved step sessions and is one of those detail
routes.

`RouteMapDialog` shows the session path as an image. Live tracking refreshes
from `StepTrackerHelper` route markers; View passes a still from saved
`RawData` via `RouteRaw.ToImageSrc`. The legend marks Start, Stop, and Pause.

## WebView and mobile keyboard behavior

The application intentionally keeps scrolling inside the CSS detail-page
container rather than nesting native MAUI scrolling controls inside Razor
components.

- `wwwroot/app.css` defines `.app-main-detail` as the detail-route scroller.
- iOS WebView scrolling is configured in `MainPage.xaml.cs`.
- Android uses `WindowSoftInputMode.AdjustResize` in
  `Platforms/Android/MainActivity.cs`.
- `wwwroot/index.html` shows the CSS loading screen inside `#app` until Blazor
  replaces it, and contains iOS focus handling that scrolls the active input
  inside `.app-main-detail` without resizing the whole layout.
- Add-page content includes extra bottom scroll space while the keyboard is
  visible so lower panels and action buttons can be reached manually.

This arrangement avoids the blank-space behavior caused by combining a
keyboard-resized WebView with nested native `ScrollView` or forced global
`scrollIntoView` behavior.

## Database schema

The EF Core model is defined in `NevDBClass.Data.SqLiteDbContext`. Migrations
are stored in `NevDBClass/Migrations`.

```mermaid
erDiagram
    EXPENSE_TRACKERS {
        int Id PK
        TEXT Date
        TEXT Category
        TEXT Type
        TEXT Place
        decimal Price
        TEXT CurrencyCode
        TEXT Detail
        int AutoPay
        TEXT AutoPayDate
        TEXT Frequency
        int TripFlag
        TEXT TripDestination
        int TripId
    }

    MILEAGE_TRACKERS {
        int Id PK
        TEXT Date
        TEXT Vehicle
        TEXT Start
        TEXT End
        int OdoStart
        int OdoEnd
        int Distance
        int Mileage
        TEXT Detail
        TEXT GasStation
        TEXT FuelType
        decimal FuelPrice
        decimal FuelFilled
        decimal FuelRate
        decimal FuelMileage
        int TripFlag
    }

    SETTINGS {
        int Id PK
        TEXT SettingKey
        TEXT SettingValue
        int IsEnabled
    }

    REMINDERS {
        int Id PK
        TEXT Name
        int Type
        TEXT Date
        TEXT Notes
        TEXT Mah
        TEXT Roj
    }

    STEPS_TRACKERS {
        int Id PK
        TEXT StartDateTime
        TEXT EndDateTime
        TEXT Start
        TEXT End
        int Steps
        decimal Distance
        TEXT Mode
        TEXT RawData
    }

    EXPENSE_TRACKERS ||--o| EXPENSE_UNIQUE_INDEX : "Date+Category+Type+Place+Detail+Price+CurrencyCode"
    MILEAGE_TRACKERS ||--o| MILEAGE_UNIQUE_INDEX : "Date+Vehicle+OdoStart+OdoEnd+Start+End"
    REMINDERS ||--o| REMINDER_UNIQUE_INDEX : "Name+Type+Date"
    STEPS_TRACKERS ||--o| STEPS_UNIQUE_INDEX : "StartDateTime+EndDateTime+Start+End+Steps+Distance+Mode"
```

Dates are stored as text using `yyyy-MM-dd`. Step session start and end use
`yyyy-MM-dd HH:mm:ss`. Expense, Mileage, Reminder, and Steps records have
unique indexes configured in `SqLiteDbContext`. Distance on a step session is
kilometres. `Mode` is `Walk`, `Run`, or `Bike`. `RawData` is the route.

Reminder rows keep the original Gregorian date plus Roj and Mah. The dashboard
and the View grid project the next occurrence on or after today from that Roj
and Mah. The View grid orders by that next date. The saved date is shown next
to the reminder type.

When Shenshai is on and `shenshai_observances_import` is unset, the calendar
can offer ZoroastrianObservances. Dialog loads via
`NevAPIService.GetRemindersAsync`. Accept runs
`ReminderService.ImportReminders` (dedupe Name+Type+Mah+Roj) and stores
saved; decline stores declined. Reminders on `/reminders`. Grid filters by
text, type, Mah, Roj, next-date range.

The `Settings` table stores feature flags, country/currency values, category
values, vehicle values, support state, announcements, and other app settings.
A vehicle picture is stored on that vehicle's `Settings` row as a JPEG data
URL, not as a file under `FileSystem.AppDataDirectory`.

## Service layer

Services are registered through dependency injection in `MauiProgram.cs`.
They are independent services; there is no inheritance relationship between
the tracker services.

| Service                 | Responsibility                                                                                 |
|-------------------------|------------------------------------------------------------------------------------------------|
| `ExpenseTrackerService` | Expense/income CRUD, search, totals, autocomplete data                                         |
| `MileageTrackerService` | Mileage CRUD, search, vehicle data, fuel summaries, autocomplete data                          |
| `StepsTrackerService`   | Saved walk, run, and bike sessions                                                             |
| `ReminderService`       | Reminder data and calendar-related operations                                                  |
| `SettingsService`       | Settings persistence, feature flags, country/currency data, support state, vehicle images      |
| `BackupRestoreService`  | SQLite backup creation, restore, deletion, and full data clearing                              |
| `NevAPIService`         | Health checks, announcements, feedback, issues, and developer replies                          |
| `ReceiptService`        | Receipt image processing and OCR preparation                                                   |
| `StateService`          | In-memory and preferences-backed application state                                             |
| `LoggerService`         | Local diagnostic logging, including exception message and stack for issue reports              |

The autocomplete controls use service search methods and MudAutocomplete's
visible-item limit. Main tracker lists use MudDataGrid pagination where
appropriate.

## Settings feature dependencies

The Settings page uses `AppSelection` to control which dependent panels are
shown:

| Enabled feature             | Visible settings                          |
|-----------------------------|-------------------------------------------|
| Expense Tracker             | Country Selection and Category Selection  |
| Mileage Tracker             | Country Selection and Vehicle Selection   |
| Both Expense and Mileage    | Country, Category, and Vehicle Selection  |
| Neither Expense nor Mileage | Country, Category, and Vehicle are hidden |

Theme selection is always shown. Shenshai and Steps can be enabled
independently of Expense and Mileage.

Saving Settings does not keep a separate mileage-unit choice. United States
turns imperial on. Any other country turns it off.

The Save operation validates and persists only the data required by the
selected features.

## Dashboard charts

The Expense, Mileage, and Steps summaries project tracker records into `ChartEntry` values. `TrackerCharts` owns the
shared period selection, chart configuration, and currency filtering. `DashboardCharts` defines tracker measures,
grouping fields, and aggregation. `ChartPlot` renders SVG charts and palettes. `ChartDrillDown` renders a breakdown
or the records behind a selected value. `CustomChart` filters the same entries by one field and one or more values.

Non-Income rows map to the Expenses measure; Category Income maps to the Income
measure (`DashboardCharts.Expenses`), each with its own groupings and
default-all-currencies.

Mileage grouped bars show monthly clusters in **Year**. **All** uses annual clusters when multiple years have positive
vehicle totals for the selected measure and currency, and monthly clusters when only one year qualifies.
Each cluster includes only positive vehicle totals. Fuel economy uses the total eligible distance and fill quantity.
Fuel cost uses the linked expense amount when available and the trip's saved fuel total otherwise. Amounts stay
separate by currency. Activity distance charts use kilometres for Walk, Run, and Bike. The Steps measure uses Walk.

`SettingsService` persists chart preferences in SQLite by tracker. Only enabled trackers show chart controls, and
the shared period picker derives its available months from saved tracker records. `StateService` stores color assignments and
palette swatches in device preferences. Chart setup files transfer saved chart options, custom selections, and
assigned colors. The destination keeps its current dashboard toggles and palette swatches.

The AutoPay summary opens a per-payment chart through `AutoPayChart`, which reuses `ChartPlot` and `ChartDrillDown`.
The expense service retrieves the configured entry and earlier records with matching category, type, place,
and detail. Older records have no separate recurring-payment ID, so matching records can include manual expenses.

The section swipe handler gives horizontal drags to an overflowing bar chart when the gesture starts inside it.
The inline color picker and Backup & Restore content opt out of section swipes.

## Dashboard vehicle images

The Mileage Dashboard displays one summary card per vehicle. Vehicles are
ordered by the most recent record with `FuelFilled > 0`; vehicles without a
fuel/energy fill are placed afterward.

Image behavior:

1. The user selects or pastes an image.
2. The app resizes it to a width of at most 800 pixels and encodes it as a JPEG.
3. SQLite stores that data URL (`data:image/jpeg;base64,...`) on the vehicle's
   `Settings` row.
4. An older file path, or a PNG, GIF, or WebP data URL, is converted to that
   JPEG the next time the image is read. A leftover file is deleted after the
   row holds the JPEG.
5. Removing an image clears the stored value and refreshes the dashboard.

Built-in vehicle icons remain the fallback when no image is available.

## Backup and restore

`BackupRestoreService` manages local SQLite backup files. The Settings page
lists available backups, shows the selected backup name in delete
confirmation, and supports:

- Named local backups
- Restore of a selected local backup
- Admin restore from a picked external database file
- Deletion of an individual backup
- Clearing all application data

Admin database export uses the platform share flow and writes a temporary
export file to the app cache directory.

## Remote support and announcements

`NevAPIService` communicates with the NevApps API for:

- API health checks
- Broadcast/announcement retrieval
- User feedback submission
- Issue/log submission
- Developer feedback and issue replies

Each install stores its own id in SQLite. Feedback is uploaded under
`{id}_{timestamp}`, and the admin reply is stored in the cloud under that same
id. This phone asks only for replies that begin with its id. Another install
does not load that message or reply. Restoring this phone’s backup onto
another phone copies the id, so that phone is treated as this device.

After a reply is saved, the Support button reads **View Feedback** and opens
the message and the reply. Marking the reply read clears only the unread flag
on `dev_feedback`. The posted feedback and the reply text stay. The Settings
badge counts unread replies.

An issue report uploads the device details plus the exception type, message,
and stack trace. NevAPI accepts the file unless a blob with that exact name
already exists.

The admin Support page shows Feedback and Issues tabs. Opening it reloads both
lists. Tab badges show the current counts and disappear at zero. The app bar
and swipe shell expose the admin Support route only while at least one
feedback or issue entry is waiting.

## Platform-specific behavior

Platform-specific files are isolated under `Platforms` and in the MAUI host:

- Android configures keyboard resize behavior and Android step tracking.
- iOS configures safe-area behavior, WebView scrolling, and iOS step tracking.
- MAUI Essentials provides file picking, sharing, permissions, and device
  services.

The shared Razor layer remains the primary UI and business-flow layer, while
native code is used only where WebView or platform APIs require it.
