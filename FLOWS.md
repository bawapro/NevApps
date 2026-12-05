# Feature flows

## Dashboard charts

1. **Enable.** In **Settings → Charts**, turn on **Show charts on dashboard**. Turn on **Open charts by default**
   to start with charts expanded, or use the graph icon beside a summary title to open them. Enable **Show custom charts**
   to add a card below the main charts.
   The Charts panel appears when Expense, Mileage, or Steps is enabled. A dashboard chart requires its own tracker to be enabled.
   The Expenses dashboard shows **Expense Summary** while charts are open. Closing them restores the
   period-specific title and the spending summary buttons.
2. **Choose a period.** **All** includes records across all years. Select a year from the dropdown to see that
   year, or tap the month button to see one month. Expense, Mileage, and Steps place these controls to the right of their summary titles.
   The month arrows between the main and custom charts move both charts and skip months with no tracker records.
3. **Configure.** Use the gear on a main chart to choose its measure, grouping, chart type, and up to two breakdowns.
   Under a breakdown, choose a parent value such as Bank to assign it a chart type. Each change saves automatically.
   Use the **Measure** dropdown in the Mileage chart header to switch between available measures.
   For Mileage, **Grouped Bar** compares vehicles by month in **Year**. In **All**, it groups by month when only one year
   has positive totals for the selected measure and currency, and by year when multiple years qualify.
4. **Explore.** Tap a bar or chart item to see its breakdown or matching records. Use the palette to assign colors.
   Swipe across a wide bar chart or use its scroll arrows to see the remaining bars.
5. **Build a custom chart.** Choose a field, type in **Search values**, and check the values to combine. Choose a
   chart type and a measure where available. The clear icon removes the selection while keeping the field and chart type.
6. **Transfer.** Use **Export** in **Settings → Charts** to share a setup file. Choose **Import** on the destination
   device and confirm to apply the setup and assigned colors. Dashboard toggles and the swatch list stay on each device.

## AutoPay charts

1. In the **Auto Pay** summary, open **All Configured Auto-Payments** using the arrow beside **Your Upcoming Payments**.
2. Tap the graph icon beside a payment's pencil icon to see monthly totals for the current year.
3. Use the year dropdown to see monthly totals for another year. **All** shows annual totals and appears only when the
   payment has records in more than one year. Choose a currency when matching records use more than one.
4. Tap a bar to see the records behind its total. Earlier records are matched by category, type, place, and detail.

## Announcements

1. **Startup.** After the NevAPI health check succeeds, the app loads `/api/support/announcements`. If the host is down,
   nothing is stored.
2. **Filter.** The loaded list stays in memory. The app does not store that list. It stores only the id of the first
   announcement that matches.
    - **a. First time.** `Settings` has no rows. The match is `Status` `A`.
    - **b. Later launches.** `Settings` already has rows. The match is a `Status` other than `A`. Announcements that
      include an `Id` are placed first, and the first of those is the one stored.
3. **Local row.** A new id is stored in `Settings` as `announcement`, with `IsEnabled` 1 (unseen). An id already opened
   (`IsEnabled` 0) is left alone.
4. **Home.** The announce icon-button and red dot show while any `announcement` row is still unseen. Tapping it opens
   `/announce`. Coming back to Home checks that flag again.
5. **List.** The page loads seen ids from SQLite, then loads the announcements from NevAPI. An id that is not seen is
   shown as unread, with the NEW chip.
6. **Open.** Tapping a card stores that id as seen (`IsEnabled` 0) and shows the title, body, and date. Closing the card
   returns to the list.
7. **Badge clears.** When every announcement in the current list is seen, the remaining unseen rows are set to
   `IsEnabled` 0. The Home button disappears the next time Home refreshes.

```mermaid
flowchart LR
    Startup["Startup<br/>LoadRemoteStartupAsync<br/>IsNevAPIAvailableAsync<br/>GetSettingsAsync<br/>GetBroadcastsAsync"]
    Filter["Filter<br/>inline in LoadRemoteStartupAsync"]
    First["First time<br/>Status A"]
    Later["Later launches<br/>Status not A"]
    Row["Local row<br/>AnnouncementId<br/>SeenAnnouncementAsync false"]
    Home["Home<br/>LoadDashboardAsync<br/>CheckNewAnnouncement"]
    List["List<br/>OnInitializedAsync<br/>GetSettingsAsync<br/>GetBroadcastsAsync<br/>ClearBadgeIfAllReadAsync"]
    Open["Open<br/>ShowDetail<br/>SeenAnnouncementAsync true<br/>Back"]
    Clear["Badge clears<br/>ClearAnnouncementBadgeAsync<br/>RefreshAnnouncementBadgeAsync"]
    Startup --> Filter
    Filter --> First
    Filter --> Later
    First --> Row
    Later --> Row
    Row --> Home
    Home --> List
    List --> Open
    Open --> Clear
```

## Steps Tracker

1. **Section.** Saving Settings writes `stepstracker`. `IsEnabled` 1 puts `/steps-tracker/add` in the swipe bar. When
   Steps is the only feature on, startup opens that page.
2. **Open.** `OnInitialized` subscribes to the step, distance, status, place, and timer events. The first render calls
   `CheckPermissions`.
3. **Permissions.** Location while in use is requested. Always-location and background are checked. Motion is checked,
   and requested when it is off.
    - **a. Ready.** All three are on. `isActive` is true. The chip reads Ready.
    - **b. Pending.** Any one is off. The chip reads Permissions Pending. A dialog can open phone Settings. Tracking
      does not start.
4. **Start.** `StartSession` calls `StartTracking(false)` only when Ready. Counts reset to 0. Status becomes Moving
   (`M`).
    - **a. Android.** `OnStartCommand` starts the foreground service, then the pedometer and GPS.
    - **b. iOS.** `SetupLocationManager` and `SetupPedometer` start GPS and the pedometer.
5. **Live.** Steps, distance, place, and the clock update the page through events. The counts stay on the service. They
   are not written to SQLite until the session is saved. Swiping away does not stop the sensors.
   A step total is the hardware count since this start, plus steps held from a pause. Distance is added only while
   Moving, for a point within 15 m accuracy and a move over 0.002 km. On Android, a point older than 5 seconds is
   ignored. The place name is looked up at most every 25 seconds. After a minute with no movement, status becomes Idle
   (`I`) and the clock stops adding seconds.
6. **Pause.**
    - **a. Pause.** `PauseSession` calls `PauseTracking`. Sensors stop. Status becomes Idle. The counts stay.
    - **b. Resume.** `ResumeSession` calls `StartTracking(true)`. Counts are not reset. New steps add to the paused
      total, and the same Android or iOS sensors start again.
7. **Stop.** `StopSession` calls `StopTracking`. Sensors stop. Status becomes Stopped (`S`). The counts stay on screen
   until the next Start, which resets them.
8. **Save.** `SaveSession` writes one `StepsTrackers` row: start and end time, start and end place, steps, distance in
   kilometres, mode (`Walk`, `Run`, or `Bike`), and the route. Switching mode saves the current session the same way
   when it has places. `/steps-tracker/view` lists saved sessions. Home summarizes them by week when Steps is on and at
   least one session exists.

```mermaid
flowchart LR
    Section["Section<br/>OnSubmit<br/>GetFeaturesAsync"]
    Open["Open<br/>OnInitialized<br/>CheckPermissions<br/>IsMotionEnabled<br/>IsBackgroundActivityEnabled"]
    Perm["Permissions"]
    Ready["Ready<br/>isActive"]
    Pending["Pending<br/>ShowMessageBoxAsync<br/>ShowSettingsUI"]
    Start["Start<br/>StartSession<br/>StartTracking false<br/>ResetSessionData"]
    Android["Android<br/>OnStartCommand<br/>InitializeTracking<br/>UpdateStepsFromHardware<br/>HandleLocationUpdate"]
    iOS["iOS<br/>SetupLocationManager<br/>SetupPedometer<br/>OnPedometerReadingChanged<br/>OnLocationsUpdated"]
    Live["Live<br/>SetupTimer<br/>CheckIdleState<br/>UpdatePlaceNameAsync"]
    Pause["Pause<br/>PauseSession<br/>PauseTracking"]
    Resume["Resume<br/>ResumeSession<br/>StartTracking true"]
    Stop["Stop<br/>StopSession<br/>StopTracking"]
    Save["Save<br/>SaveSession<br/>AddSessionAsync"]
    Section --> Open
    Open --> Perm
    Perm --> Ready
    Perm --> Pending
    Ready --> Start
    Start --> Android
    Start --> iOS
    Android --> Live
    iOS --> Live
    Live --> Pause
    Live --> Stop
    Stop --> Save
    Pause --> Resume
```
