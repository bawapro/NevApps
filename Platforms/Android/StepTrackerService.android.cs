using Android.Content;
using Android.OS;
using NevApps.Classes;

namespace NevApps;

public class ActivityRecognitionPermission : Permissions.BasePlatformPermission
{
    public override (string androidPermission, bool isRuntime)[] RequiredPermissions =>
        new[] { (Android.Manifest.Permission.ActivityRecognition, true) };
}

public class StepTrackerService : StepTrackerHelper.IStepTrackerService
{
    private Timer? _backgroundTimer;
    private readonly StepTrackerHelper.ActiveClock _clock = new();
    private DateTime _lastGeocodeTime = DateTime.MinValue, _lastMovementTime = DateTime.Now;
    private Location? _lastLocation, _latestLocation;
    private int _stepsAccumulatedBeforePause, _uiRefreshQueued;

    public StepTrackerService()
    {
        Instance = this;
    }

    public bool IsTracking { get; private set; }
    public int CurrentSteps { get; private set; }
    public double TotalDistanceKm { get; private set; }
    public char StatusCode { get; private set; } = 'R';
    public string CurrentPlaceName { get; private set; } = "Locating...";
    public int TotalSeconds => _clock.Seconds;
    public string Mode { get; set; } = StepTrackerHelper.StepTrackerModes.Walk;
    public StepTrackerHelper.RouteFigure Route { get; } = new();

    public static StepTrackerService? Instance { get; private set; }

    // Bumps on every start and stop so a sensor callback from the previous
    // session cannot be added on top of the steps already kept for resume.
    internal int HardwareEpoch { get; private set; }

    public event Action<int>? OnStepCountChanged;
    public event Action<double>? OnDistanceChanged;
    public event Action<bool>? OnTrackingStateChanged;
    public event Action<char>? OnStatusUpdated;
    public event Action<string, double, double>? OnPlaceNameChanged;
    public event Action? OnTimerTicked, OnRouteChanged;

    private bool IsBike => StepTrackerHelper.StepTrackerModes.IsBike(Mode);

    public void StartTracking(bool isResuming = false)
    {
        if (IsTracking) return;

        if (!isResuming)
            ResetSessionData();
        else
            _stepsAccumulatedBeforePause = CurrentSteps;

        HardwareEpoch++;
        _lastMovementTime = DateTime.Now;
        IsTracking = true;
        StatusCode = 'M';
        _clock.StartSegment();

        var context = Android.App.Application.Context;
        var intent = new Intent(context, typeof(ForegroundService));
        intent.PutExtra(ForegroundService.ExtraMode, Mode);

        if (Build.VERSION.SdkInt >= BuildVersionCodes.O)
            context.StartForegroundService(intent);
        else
            context.StartService(intent);

        SetupTimer();
        NotifyUi();
    }

    public void ClearSession()
    {
        if (IsTracking) return;

        ResetSessionData();
        StatusCode = 'R';
        NotifyUi();
    }

    private void ResetSessionData()
    {
        CurrentSteps = 0;
        TotalDistanceKm = 0;
        _lastLocation = null;
        _latestLocation = null;
        _clock.Reset();
        _stepsAccumulatedBeforePause = 0;
        CurrentPlaceName = "Locating...";
        Route.Clear();
    }

    private void SetupTimer()
    {
        _backgroundTimer = new Timer(_ =>
        {
            if (!IsTracking) return;

            if (StatusCode == 'M')
                OnTimerTicked?.Invoke();

            CheckIdleState();
        }, null, 0, 1000);
    }

    public void PauseTracking() => StopService(true);
    public void StopTracking() => StopService(false);

    private void StopService(bool isPause)
    {
        if (!IsTracking)
        {
            if (!isPause && StatusCode != 'S')
            {
                StatusCode = 'S';
                NotifyUi();
            }

            return;
        }

        IsTracking = false;
        HardwareEpoch++;

        var context = Android.App.Application.Context;
        var intent = new Intent(context, typeof(ForegroundService));
        context.StopService(intent);

        _backgroundTimer?.Dispose();
        _backgroundTimer = null;

        if (StatusCode == 'M')
            _clock.CloseSegment();

        if (isPause)
        {
            Route.MarkPause();
            _lastLocation = null;
            _latestLocation = null;
        }

        StatusCode = isPause ? 'I' : 'S';
        NotifyUi();
    }

    public void UpdateStepsFromHardware(int hardwareSessionSteps)
    {
        if (IsBike || !IsTracking) return;

        var steps = hardwareSessionSteps + _stepsAccumulatedBeforePause;
        if (steps <= CurrentSteps)
            return;

        CurrentSteps = steps;
        _lastMovementTime = DateTime.Now;

        if (StatusCode != 'M')
        {
            StatusCode = 'M';
            _clock.StartSegment();
            OnStatusUpdated?.Invoke(StatusCode);
        }

        // The step batch often arrives after the GPS batch. Commit the hop that was held.
        TryCommitHeldDistance();
        QueueUiRefresh();
    }

    public void HandleLocationBatch(IReadOnlyList<Location> fixes)
    {
        if (!IsTracking || fixes.Count == 0)
            return;

        var newest = fixes.Max(fix => fix.Timestamp);
        var oldest = fixes.Min(fix => fix.Timestamp);
        var spanSeconds = (newest - oldest).TotalSeconds;
        var allowOld = _lastLocation != null
                       || fixes.Any(IsFresh)
                       || (fixes.Count > 1 && spanSeconds <= StepTrackerHelper.StepTrackerModes.MaxBatchSpanSeconds);

        foreach (var fix in fixes)
        {
            if (!IsTracking)
                return;
            if (fix.Accuracy > 15)
                continue;
            if (!allowOld && !IsFresh(fix))
                continue;
            if ((newest - fix.Timestamp).TotalSeconds > StepTrackerHelper.StepTrackerModes.MaxBatchSpanSeconds)
                continue;

            ApplyLocationFix(fix);
        }
    }

    private void ApplyLocationFix(Location newLocation)
    {
        _latestLocation = newLocation;

        var accepted = IsBike ? HandleBikeLocation(newLocation) : HandleStepLocation(newLocation);
        // false keeps the anchor so a short hop is included in the next accepted one.
        // true moves it. Idle does that without adding the gap.
        if (_lastLocation != null && !accepted)
            return;

        _lastLocation = newLocation;

        if (Route.Add(newLocation.Latitude, newLocation.Longitude))
        {
            if (!IsBike && StatusCode == 'M')
                Route.Recording.Add(newLocation.Latitude, newLocation.Longitude, newLocation.Timestamp.LocalDateTime,
                    TotalDistanceKm * 1000);
            QueueUiRefresh();
        }

        if ((DateTime.Now - _lastGeocodeTime).TotalSeconds > 25)
        {
            _lastGeocodeTime = DateTime.Now;
            _ = UpdatePlaceNameAsync(newLocation);
        }
    }

    private void TryCommitHeldDistance()
    {
        if (IsBike || _latestLocation == null || _lastLocation == null ||
            ReferenceEquals(_latestLocation, _lastLocation))
            return;

        ApplyLocationFix(_latestLocation);
    }

    private bool HandleBikeLocation(Location newLocation)
    {
        if (_lastLocation == null)
            return false;

        if (newLocation.Timestamp + TimeSpan.FromSeconds(1) < _lastLocation.Timestamp)
            return false;

        var elapsed = (newLocation.Timestamp - _lastLocation.Timestamp).TotalSeconds;
        var delta = Location.CalculateDistance(_lastLocation, newLocation, DistanceUnits.Kilometers);
        if (!StepTrackerHelper.StepTrackerModes.AcceptsBikeHop(delta, newLocation.Speed, elapsed))
            return StatusCode != 'M';

        _lastMovementTime = DateTime.Now;
        if (StatusCode != 'M')
        {
            StatusCode = 'M';
            _clock.StartSegment();
            OnStatusUpdated?.Invoke(StatusCode);
        }

        TotalDistanceKm += delta;
        QueueUiRefresh();
        return true;
    }

    private bool HandleStepLocation(Location newLocation)
    {
        // GPS keeps arriving while the phone is still. Idle follows the last step,
        // so a rest stops the clock instead of looking like continuous movement.
        CheckIdleState();

        if (_lastLocation == null)
            return false;

        if (newLocation.Timestamp + TimeSpan.FromSeconds(1) < _lastLocation.Timestamp)
            return false;

        // Idle slides the anchor so the standing gap is not added on the next step.
        if (StatusCode != 'M')
            return true;

        var delta = Location.CalculateDistance(_lastLocation, newLocation, DistanceUnits.Kilometers);
        if (delta < StepTrackerHelper.StepTrackerModes.MinHopKm)
            return false;

        // Step batches can be slower than this window. Holding the anchor keeps those meters
        // for the fix that arrives after the next step, instead of dropping them.
        if (!WasMovingRecently())
            return false;

        TotalDistanceKm += delta;
        QueueUiRefresh();
        return true;
    }

    private static bool IsFresh(Location location)
    {
        var age = DateTimeOffset.UtcNow - location.Timestamp;
        return age <= TimeSpan.FromSeconds(StepTrackerHelper.StepTrackerModes.MaxFixAgeSeconds);
    }

    private void QueueUiRefresh()
    {
        if (Interlocked.CompareExchange(ref _uiRefreshQueued, 1, 0) != 0)
            return;

        MainThread.BeginInvokeOnMainThread(() =>
        {
            Interlocked.Exchange(ref _uiRefreshQueued, 0);
            OnStepCountChanged?.Invoke(CurrentSteps);
            OnDistanceChanged?.Invoke(TotalDistanceKm);
            OnRouteChanged?.Invoke();
        });
    }

    private bool WasMovingRecently() => (DateTime.Now - _lastMovementTime).TotalSeconds < 15;

    private void CheckIdleState()
    {
        if ((DateTime.Now - _lastMovementTime).TotalMinutes >= 1 && StatusCode != 'I')
        {
            _clock.CloseSegment();
            StatusCode = 'I';
            OnStatusUpdated?.Invoke(StatusCode);
        }
    }

    private async Task UpdatePlaceNameAsync(Location location)
    {
        var capture = Route.Recording.LookupContext;
        var distanceMeters = TotalDistanceKm * 1000;
        var name = await StepTrackerHelper.PlaceNames.LookupAsync(location.Latitude, location.Longitude)
                   ?? StepTrackerHelper.PlaceNames.Format(location.Latitude, location.Longitude);

        if (Route.Recording.LookupContext.Generation != capture.Generation)
            return;
        Route.Recording.RecordPlaceLookup(name, distanceMeters, capture.Generation, capture.Segment);

        if (CurrentPlaceName == name)
            return;

        CurrentPlaceName = name;
        OnPlaceNameChanged?.Invoke(name, location.Latitude, location.Longitude);
    }

    private void NotifyUi()
    {
        OnTrackingStateChanged?.Invoke(IsTracking);
        OnStatusUpdated?.Invoke(StatusCode);
        OnStepCountChanged?.Invoke(CurrentSteps);
        OnDistanceChanged?.Invoke(TotalDistanceKm);
        var latitude = _lastLocation?.Latitude ?? double.NaN;
        var longitude = _lastLocation?.Longitude ?? double.NaN;
        OnPlaceNameChanged?.Invoke(CurrentPlaceName, latitude, longitude);
    }
}
