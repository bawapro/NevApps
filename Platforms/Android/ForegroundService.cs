using Android.App;
using Android.Content;
using Android.Hardware;
using Android.OS;
using Android.Runtime;
using AndroidX.Core.App;
using Android.Locations;
using NevApps.Classes;

namespace NevApps;

[Service(ForegroundServiceType = global::Android.Content.PM.ForegroundService.TypeHealth |
                                 global::Android.Content.PM.ForegroundService.TypeLocation)]
public class ForegroundService : Service, ILocationListener, ISensorEventListener
{
    public const string ExtraMode = "mode";

    private const string ChannelId = "step_tracker_channel";
    private const int NotificationId = 9001;

    private readonly object _fixGate = new();
    private readonly Queue<Microsoft.Maui.Devices.Sensors.Location> _pendingFixes = new();
    private readonly StepTrackerHelper.StepCounterSession _counter = new();
    private SensorManager? _sensorManager;
    private LocationManager? _locationManager;
    private PowerManager.WakeLock? _wakeLock;
    private int _detectorSteps, _boundEpoch;
    private bool _useStepCounter, _stepSensorOn, _locationStarted, _isBike;

    public override IBinder? OnBind(Intent? intent) => null;

    public override StartCommandResult OnStartCommand(Intent? intent, StartCommandFlags flags, int startId)
    {
        _isBike = StepTrackerHelper.StepTrackerModes.IsBike(ResolveMode(intent));

        CreateNotificationChannel();

        var notification = new NotificationCompat.Builder(this, ChannelId)
            .SetContentTitle("NevApps Tracking Active")
            .SetContentText(_isBike
                ? "Tracking bike distance in the background..."
                : "Tracking steps and distance in the background...")
            .SetSmallIcon(global::Android.Resource.Drawable.IcMenuMyPlaces)
            .SetOngoing(true)
            .Build();

        if (Build.VERSION.SdkInt >= BuildVersionCodes.Q)
        {
            // Health type exists on Android 14 and is rejected unless activity
            // recognition is granted. Bike never asks for that permission.
            var type = global::Android.Content.PM.ForegroundService.TypeLocation;
            if (!_isBike && OperatingSystem.IsAndroidVersionAtLeast(34))
                type |= global::Android.Content.PM.ForegroundService.TypeHealth;

            StartForeground(NotificationId, notification, type);
        }
        else
        {
            StartForeground(NotificationId, notification);
        }

        InitializeTracking();

        var powerManager = (PowerManager)GetSystemService(PowerService);
        if (powerManager != null && (_wakeLock == null || !_wakeLock.IsHeld))
        {
            _wakeLock = powerManager.NewWakeLock(WakeLockFlags.Partial, "StepTracker:WakeLockTag");
            _wakeLock.Acquire();
        }

        return StartCommandResult.Sticky;
    }

    private static string ResolveMode(Intent? intent)
    {
        var fromIntent = intent?.GetStringExtra(ExtraMode);
        if (!string.IsNullOrWhiteSpace(fromIntent))
            return fromIntent;

        return StepTrackerService.Instance?.Mode ?? StepTrackerHelper.StepTrackerModes.Walk;
    }

    private void InitializeTracking()
    {
        SyncStepSensor();

        if (_locationStarted)
            return;

        _locationStarted = true;
        _locationManager = (LocationManager)GetSystemService(Context.LocationService)!;

        try
        {
            // minDistance 0 so a hop just under 5 m is still delivered. The tracker
            // holds the anchor and adds that gap on the next accepted hop.
            _locationManager.RequestLocationUpdates(
                LocationManager.GpsProvider,
                0,
                0f,
                this);
        }
        catch
        {
            /* Missing runtime permissions */
        }
    }

    private void SyncStepSensor()
    {
        if (_isBike)
        {
            _sensorManager?.UnregisterListener(this);
            _stepSensorOn = false;
            return;
        }

        var epoch = StepTrackerService.Instance?.HardwareEpoch ?? 0;
        if (_stepSensorOn && epoch == _boundEpoch)
            return;

        StartStepSensor();
    }

    private void StartStepSensor()
    {
        _sensorManager ??= (SensorManager)GetSystemService(SensorService)!;
        _sensorManager.UnregisterListener(this);
        _counter.Reset();
        _detectorSteps = 0;
        _stepSensorOn = false;
        _useStepCounter = false;
        // Set before RegisterListener. The first sample can arrive on this call.
        _boundEpoch = StepTrackerService.Instance?.HardwareEpoch ?? 0;

        // Same counter the pedometer plugin uses. The partial wake lock keeps it
        // delivering while the screen is off. A wake-up-only sensor can stay silent
        // on some phones until the processor sleeps, so it is only the fallback.
        var counter = _sensorManager.GetDefaultSensor(SensorType.StepCounter) ?? WakeSensor(SensorType.StepCounter);
        if (counter != null && _sensorManager.RegisterListener(this, counter, SensorDelay.Normal))
        {
            _useStepCounter = true;
            _stepSensorOn = true;
            return;
        }

        var detector = _sensorManager.GetDefaultSensor(SensorType.StepDetector) ?? WakeSensor(SensorType.StepDetector);
        if (detector != null && _sensorManager.RegisterListener(this, detector, SensorDelay.Normal))
            _stepSensorOn = true;
    }

    private Sensor? WakeSensor(SensorType type) =>
        OperatingSystem.IsAndroidVersionAtLeast(21)
            ? _sensorManager?.GetDefaultSensor(type, true)
            : null;

    public void OnLocationChanged(Android.Locations.Location location)
    {
        if (location == null) return;

        if (location.HasAccuracy && location.Accuracy > 15)
            return;

        var mauiLocation = new Microsoft.Maui.Devices.Sensors.Location
        {
            Latitude = location.Latitude,
            Longitude = location.Longitude,
            Altitude = location.HasAltitude ? location.Altitude : null,
            Accuracy = location.HasAccuracy ? location.Accuracy : null,
            Speed = location.HasSpeed ? (double?)location.Speed : null,
            Timestamp = DateTimeOffset.FromUnixTimeMilliseconds(location.Time)
        };

        if (StepTrackerService.Instance is not { IsTracking: true })
            return;

        lock (_fixGate)
        {
            _pendingFixes.Enqueue(mauiLocation);
        }

        if (MainThread.IsMainThread)
            FlushPendingFixes();
        else
            MainThread.BeginInvokeOnMainThread(FlushPendingFixes);
    }

    private void FlushPendingFixes()
    {
        List<Microsoft.Maui.Devices.Sensors.Location> batch;
        lock (_fixGate)
        {
            batch = _pendingFixes.ToList();
            _pendingFixes.Clear();
        }

        var tracker = StepTrackerService.Instance;
        if (batch.Count == 0 || tracker is not { IsTracking: true })
            return;

        batch.Sort((a, b) => a.Timestamp.CompareTo(b.Timestamp));
        tracker.HandleLocationBatch(batch);
    }

    public void OnAccuracyChanged(Sensor? sensor, [GeneratedEnum] SensorStatus accuracy)
    {
    }

    public void OnSensorChanged(SensorEvent? e)
    {
        if (_isBike || e?.Values == null || e.Values.Count == 0)
            return;

        if (StepTrackerService.Instance is not { IsTracking: true })
            return;

        var epoch = _boundEpoch;
        int? sessionSteps;
        if (_useStepCounter)
            sessionSteps = _counter.Observe((int)e.Values[0], DateTime.UtcNow);
        else
        {
            _detectorSteps++;
            sessionSteps = _detectorSteps;
        }

        if (sessionSteps == null)
            return;

        var reported = sessionSteps.Value;
        MainThread.BeginInvokeOnMainThread(() =>
        {
            var tracker = StepTrackerService.Instance;
            if (tracker == null || tracker.HardwareEpoch != epoch)
                return;

            tracker.UpdateStepsFromHardware(reported);
        });
    }

    public override void OnDestroy()
    {
        _sensorManager?.UnregisterListener(this);
        _stepSensorOn = false;
        _locationStarted = false;
        _counter.Reset();
        _detectorSteps = 0;

        if (_locationManager != null)
            _locationManager.RemoveUpdates(this);

        if (_wakeLock != null && _wakeLock.IsHeld)
        {
            _wakeLock.Release();
            _wakeLock = null;
        }

        base.OnDestroy();
    }

    public void OnProviderDisabled(string provider)
    {
    }

    public void OnProviderEnabled(string provider)
    {
    }

    public void OnStatusChanged(string? provider, Availability status, Bundle? extras)
    {
    }

    private void CreateNotificationChannel()
    {
        if (Build.VERSION.SdkInt >= BuildVersionCodes.O)
        {
            var channel = new NotificationChannel(ChannelId, "Activity Session Tracker", NotificationImportance.Low)
            {
                Description = "Required persistent notification for NevApps background processing."
            };
            var manager = (NotificationManager)GetSystemService(Context.NotificationService)!;
            manager.CreateNotificationChannel(channel);
        }
    }
}