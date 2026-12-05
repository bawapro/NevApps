using CoreLocation;
using Plugin.Maui.Pedometer;
using NevApps.Classes;

namespace NevApps.Platforms.iOS;

public class StepTrackerService : StepTrackerHelper.IStepTrackerService
{
    private Timer? _backgroundTimer;
    private readonly StepTrackerHelper.ActiveClock _clock = new();

    private DateTime _lastGeocodeTime = DateTime.MinValue, _lastMovementTime = DateTime.UtcNow;
    private CLLocation? _lastGpsLocation, _latestGpsLocation;
    private CLLocationManager? _locationManager;
    private int _stepsAccumulatedBeforePause, _pedometerGeneration;
    public bool IsTracking { get; private set; }
    public int CurrentSteps { get; private set; }
    public double TotalDistanceKm { get; private set; }
    public char StatusCode { get; private set; } = 'R';
    public string CurrentPlaceName { get; private set; } = "Locating...";
    public int TotalSeconds => _clock.Seconds;
    public string Mode { get; set; } = StepTrackerHelper.StepTrackerModes.Walk;
    public StepTrackerHelper.RouteFigure Route { get; } = new();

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

        _lastMovementTime = DateTime.UtcNow;
        IsTracking = true;
        StatusCode = 'M';
        _clock.StartSegment();

        SetupLocationManager();
        if (!IsBike)
            SetupPedometer();
        SetupTimer();

        NotifyUi();
    }

    public void PauseTracking()
    {
        StopHardware(true);
    }

    public void StopTracking()
    {
        StopHardware(false);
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
        _stepsAccumulatedBeforePause = 0;
        _lastGpsLocation = null;
        _latestGpsLocation = null;
        _clock.Reset();
        CurrentPlaceName = "Locating...";
        Route.Clear();
    }

    private void SetupLocationManager()
    {
        _locationManager ??= new CLLocationManager
        {
            DesiredAccuracy = CLLocation.AccuracyBestForNavigation,
            AllowsBackgroundLocationUpdates = true,
            PausesLocationUpdatesAutomatically = false,
            ShowsBackgroundLocationIndicator = true
        };

        _locationManager.ActivityType = IsBike ? CLActivityType.OtherNavigation : CLActivityType.Fitness;
        // -1 is kCLDistanceFilterNone. A 5 m filter was dropping hops that the anchor is meant to accumulate.
        _locationManager.DistanceFilter = -1;

        _locationManager.LocationsUpdated -= OnLocationsUpdated;
        _locationManager.LocationsUpdated += OnLocationsUpdated;
        _locationManager.StartUpdatingLocation();
    }

    private void SetupPedometer()
    {
        var generation = _pedometerGeneration;
        MainThread.BeginInvokeOnMainThread(() =>
        {
            if (generation != _pedometerGeneration || !IsTracking)
                return;

            Pedometer.Default.ReadingChanged -= OnPedometerReadingChanged;
            Pedometer.Default.ReadingChanged += OnPedometerReadingChanged;
            // Start() ignores the call while an older session is still monitoring,
            // and that count belongs to the old start time.
            Pedometer.Default.Stop();
            Pedometer.Default.Start();
        });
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

    private void StopHardware(bool isPause)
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

        _locationManager?.StopUpdatingLocation();
        if (_locationManager != null)
            _locationManager.LocationsUpdated -= OnLocationsUpdated;

        if (!IsBike)
        {
            Pedometer.Default.ReadingChanged -= OnPedometerReadingChanged;
            _pedometerGeneration++;
            Pedometer.Default.Stop();
        }

        _backgroundTimer?.Dispose();
        _backgroundTimer = null;

        if (StatusCode == 'M')
            _clock.CloseSegment();

        if (isPause)
        {
            Route.MarkPause();
            _lastGpsLocation = null;
            _latestGpsLocation = null;
        }

        StatusCode = isPause ? 'I' : 'S';
        NotifyUi();
    }

    private void OnPedometerReadingChanged(object? sender, PedometerData e)
    {
        var generation = _pedometerGeneration;
        var hardwareSteps = e.NumberOfSteps;
        MainThread.BeginInvokeOnMainThread(() =>
        {
            if (generation != _pedometerGeneration)
                return;

            ApplyHardwareSteps(hardwareSteps);
        });
    }

    private void ApplyHardwareSteps(int hardwareSteps)
    {
        if (IsBike || !IsTracking)
            return;

        // The pedometer plugin counts steps since Start(), so the first callback is the batch.
        if (hardwareSteps < 0)
            hardwareSteps = 0;

        var steps = hardwareSteps + _stepsAccumulatedBeforePause;
        if (steps <= CurrentSteps)
            return;

        CurrentSteps = steps;
        OnStepCountChanged?.Invoke(CurrentSteps);
        _lastMovementTime = DateTime.UtcNow;

        if (StatusCode != 'M')
        {
            StatusCode = 'M';
            _clock.StartSegment();
            OnStatusUpdated?.Invoke(StatusCode);
        }

        // The step batch often arrives after the GPS batch. Commit the hop that was held.
        TryCommitHeldDistance();
    }

    private void OnLocationsUpdated(object? sender, CLLocationsUpdatedEventArgs e)
    {
        if (!IsTracking || e.Locations == null || e.Locations.Length == 0)
            return;

        var fixes = new List<CLLocation>(e.Locations.Length);
        foreach (var loc in e.Locations)
        {
            if (loc != null)
                fixes.Add(loc);
        }

        if (fixes.Count == 0)
            return;

        var batch = fixes.ToArray();
        MainThread.BeginInvokeOnMainThread(() => ApplyLocationBatch(batch));
    }

    private void ApplyLocationBatch(CLLocation[] fixes)
    {
        if (!IsTracking || fixes.Length == 0)
            return;

        Array.Sort(fixes, (a, b) => a.Timestamp.SecondsSince1970.CompareTo(b.Timestamp.SecondsSince1970));

        var newest = fixes[^1].Timestamp.SecondsSince1970;
        var span = newest - fixes[0].Timestamp.SecondsSince1970;
        var allowOld = _lastGpsLocation != null
                       || fixes.Any(IsFreshFix)
                       || (fixes.Length > 1 && span <= StepTrackerHelper.StepTrackerModes.MaxBatchSpanSeconds);

        foreach (var fix in fixes)
        {
            if (!IsTracking)
                return;
            if (fix.HorizontalAccuracy < 0 || fix.HorizontalAccuracy > 15)
                continue;
            if (!allowOld && !IsFreshFix(fix))
                continue;
            if (newest - fix.Timestamp.SecondsSince1970 > StepTrackerHelper.StepTrackerModes.MaxBatchSpanSeconds)
                continue;

            ApplyLocationFix(fix);
        }
    }

    private static bool IsFreshFix(CLLocation loc)
    {
        var ageSeconds = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds() / 1000.0
                         - loc.Timestamp.SecondsSince1970;
        return ageSeconds <= StepTrackerHelper.StepTrackerModes.MaxFixAgeSeconds;
    }

    private void ApplyLocationFix(CLLocation currentGps)
    {
        _latestGpsLocation = currentGps;

        var accepted = IsBike ? HandleBikeLocation(currentGps) : HandleStepLocation(currentGps);
        if (_lastGpsLocation != null && !accepted)
            return;

        _lastGpsLocation = currentGps;

        if (Route.Add(currentGps.Coordinate.Latitude, currentGps.Coordinate.Longitude))
        {
            if (!IsBike && StatusCode == 'M')
                Route.Recording.Add(currentGps.Coordinate.Latitude, currentGps.Coordinate.Longitude,
                    DateTimeOffset.FromUnixTimeMilliseconds((long)(currentGps.Timestamp.SecondsSince1970 * 1000)).LocalDateTime,
                    TotalDistanceKm * 1000);
            OnRouteChanged?.Invoke();
        }

        if (DateTime.UtcNow - _lastGeocodeTime > TimeSpan.FromSeconds(25))
        {
            _lastGeocodeTime = DateTime.UtcNow;
            _ = UpdatePlaceNameAsync(new Location(currentGps.Coordinate.Latitude, currentGps.Coordinate.Longitude));
        }
    }

    private void TryCommitHeldDistance()
    {
        if (IsBike || _latestGpsLocation == null || _lastGpsLocation == null)
            return;
        if (_latestGpsLocation.Timestamp.SecondsSince1970 <= _lastGpsLocation.Timestamp.SecondsSince1970)
            return;

        ApplyLocationFix(_latestGpsLocation);
    }

    private bool HandleBikeLocation(CLLocation currentGps)
    {
        if (_lastGpsLocation == null)
            return false;

        if (currentGps.Timestamp.SecondsSince1970 + 1 < _lastGpsLocation.Timestamp.SecondsSince1970)
            return false;

        var elapsed = currentGps.Timestamp.SecondsSince1970 - _lastGpsLocation.Timestamp.SecondsSince1970;
        var distanceDelta = _lastGpsLocation.DistanceFrom(currentGps) / 1000.0;
        // Speed is negative when the chip has no reading. That is not a stopped bike.
        double? speedMps = currentGps.Speed >= 0 ? currentGps.Speed : null;
        if (!StepTrackerHelper.StepTrackerModes.AcceptsBikeHop(distanceDelta, speedMps, elapsed))
            return StatusCode != 'M';

        _lastMovementTime = DateTime.UtcNow;
        if (StatusCode != 'M')
        {
            StatusCode = 'M';
            _clock.StartSegment();
            OnStatusUpdated?.Invoke(StatusCode);
        }

        TotalDistanceKm += distanceDelta;
        OnDistanceChanged?.Invoke(TotalDistanceKm);
        return true;
    }

    private bool HandleStepLocation(CLLocation currentGps)
    {
        // GPS keeps arriving while the phone is still. Idle follows the last step,
        // so a rest stops the clock instead of looking like continuous movement.
        CheckIdleState();

        if (_lastGpsLocation == null)
            return false;

        if (currentGps.Timestamp.SecondsSince1970 + 1 < _lastGpsLocation.Timestamp.SecondsSince1970)
            return false;

        if (StatusCode != 'M')
            return true;

        var distanceDelta = _lastGpsLocation.DistanceFrom(currentGps) / 1000.0;
        if (distanceDelta < StepTrackerHelper.StepTrackerModes.MinHopKm)
            return false;

        if (!WasMovingRecently())
            return false;

        TotalDistanceKm += distanceDelta;
        OnDistanceChanged?.Invoke(TotalDistanceKm);
        return true;
    }

    private bool WasMovingRecently()
    {
        return (DateTime.UtcNow - _lastMovementTime).TotalSeconds < 15;
    }

    private void CheckIdleState()
    {
        if (DateTime.UtcNow - _lastMovementTime >= TimeSpan.FromMinutes(1))
            if (StatusCode != 'I')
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
        var latitude = _lastGpsLocation?.Coordinate.Latitude ?? double.NaN;
        var longitude = _lastGpsLocation?.Coordinate.Longitude ?? double.NaN;
        OnPlaceNameChanged?.Invoke(CurrentPlaceName, latitude, longitude);
    }
}
