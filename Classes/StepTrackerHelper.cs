using System.Globalization;
using System.Text.RegularExpressions;
using SkiaSharp;

namespace NevApps.Classes;

public static partial class StepTrackerHelper
{
    public interface IStepTrackerService
    {
        bool IsTracking { get; }
        int CurrentSteps { get; }
        double TotalDistanceKm { get; }
        char StatusCode { get; }
        string CurrentPlaceName { get; }
        int TotalSeconds { get; }
        string Mode { get; set; }
        RouteFigure Route { get; }

        void StartTracking(bool isResuming);
        void PauseTracking();
        void StopTracking();
        void ClearSession();

        // Events to push real-time updates directly up to MudBlazor
        event Action<int> OnStepCountChanged;
        event Action<double> OnDistanceChanged;
        event Action<bool> OnTrackingStateChanged;
        event Action<char> OnStatusUpdated;
        event Action<string, double, double>? OnPlaceNameChanged;
        event Action? OnTimerTicked, OnRouteChanged;
    }

    public static int SessionSeconds(DateTime startedUtc, DateTime endedUtc)
    {
        var seconds = (int)Math.Round((endedUtc - startedUtc).TotalSeconds, MidpointRounding.AwayFromZero);
        return seconds < 0 ? 0 : seconds;
    }

    public static class StepTrackerModes
    {
        public const string Walk = "Walk", Run = "Run", Bike = "Bike";

        public static readonly string[] All = [Walk, Run, Bike];

        public static bool IsBike(string? mode)
        {
            return string.Equals(mode, Bike, StringComparison.OrdinalIgnoreCase);
        }

        public static bool IsPlaceholderPlace(string? name)
        {
            return string.IsNullOrWhiteSpace(name) ||
                   name is "Locating..." or "Location Locked" or "Unknown";
        }

        public const double MinHopKm = 0.005,
        // GPS drift while stopped is usually under this. Slow rolling still counts on the next accepted hop.
            MinBikeSpeedMps = 1.5;

        public const int MaxFixAgeSeconds = 15,
        // One delivery can hold a few minutes of walking. A lone fix older than MaxFixAgeSeconds is a cache.
            MaxBatchSpanSeconds = 180;

        // speedMps null or negative means the chip did not report speed, so the hop distance stands on its own.
        // elapsedSeconds lets a 0 reading through when the fixes themselves show bike speed. Chips often report 0 while moving.
        public static bool AcceptsBikeHop(double hopKm, double? speedMps, double elapsedSeconds = 0)
        {
            if (hopKm < MinHopKm)
                return false;

            if (speedMps is null or < 0)
                return true;

            if (speedMps >= MinBikeSpeedMps)
                return true;

            if (elapsedSeconds <= 0)
                return false;

            var implied = hopKm * 1000 / elapsedSeconds;
            return implied >= MinBikeSpeedMps;
        }
    }

    // Steps since the hardware baseline. The first sample, and one impossible jump after a 0 sample, are not session steps.
    public sealed class StepCounterSession
    {
        private int? _baseline;
        private DateTime _baselineAtUtc;
        private bool _locked;

        public void Reset()
        {
            _baseline = null;
            _locked = false;
        }

        public int? Observe(int raw, DateTime utcNow)
        {
            if (_baseline == null)
            {
                _baseline = raw;
                _baselineAtUtc = utcNow;
                return null;
            }

            var steps = raw - _baseline.Value;
            if (steps < 0)
            {
                _baseline = raw;
                _baselineAtUtc = utcNow;
                _locked = false;
                return null;
            }

            if (!_locked)
            {
                var elapsed = Math.Max((utcNow - _baselineAtUtc).TotalSeconds, 0.25);
                // A 0 baseline makes the next sample the boot total. A real walk or run batch stays under this.
                if (steps > 50 && steps > elapsed * 8)
                {
                    _baseline = raw;
                    _baselineAtUtc = utcNow;
                    return null;
                }

                _locked = true;
            }

            return steps;
        }
    }

    // Active moving time. Idle and pause close the open segment so that time is not counted.
    public sealed class ActiveClock
    {
        private readonly Lock _gate = new();
        private int _closedSeconds;
        private DateTime? _segmentStartUtc;

        public int Seconds
        {
            get
            {
                lock (_gate)
                {
                    if (_segmentStartUtc == null)
                        return _closedSeconds;

                    return _closedSeconds + SessionSeconds(_segmentStartUtc.Value, DateTime.UtcNow);
                }
            }
        }

        public void Reset()
        {
            lock (_gate)
            {
                _closedSeconds = 0;
                _segmentStartUtc = null;
            }
        }

        public void StartSegment()
        {
            lock (_gate)
            {
                _segmentStartUtc ??= DateTime.UtcNow;
            }
        }

        public void CloseSegment()
        {
            lock (_gate)
            {
                if (_segmentStartUtc == null)
                    return;

                _closedSeconds += SessionSeconds(_segmentStartUtc.Value, DateTime.UtcNow);
                _segmentStartUtc = null;
            }
        }
    }

    public static partial class PlaceNames
    {
        [GeneratedRegex(@"^\s*(-?\d+(?:\.\d+)?)\s*,\s*(-?\d+(?:\.\d+)?)\s*$", RegexOptions.CultureInvariant)]
        private static partial Regex CoordinatePattern();

        public static string Format(double latitude, double longitude)
        {
            return string.Create(CultureInfo.InvariantCulture, $"{latitude:0.00000}, {longitude:0.00000}");
        }

        public static bool TryParse(string? value, out double latitude, out double longitude)
        {
            latitude = 0;
            longitude = 0;
            if (string.IsNullOrWhiteSpace(value))
                return false;

            var match = CoordinatePattern().Match(value);
            if (!match.Success)
                return false;

            if (!double.TryParse(match.Groups[1].Value, NumberStyles.Float, CultureInfo.InvariantCulture, out latitude))
                return false;
            if (!double.TryParse(match.Groups[2].Value, NumberStyles.Float, CultureInfo.InvariantCulture,
                    out longitude))
                return false;

            return latitude is >= -90 and <= 90 && longitude is >= -180 and <= 180;
        }

        public static bool HasInternet()
        {
            return Connectivity.Current.NetworkAccess == NetworkAccess.Internet;
        }

        public static async Task<string?> LookupAsync(double latitude, double longitude)
        {
            try
            {
                var placemarks = await Geocoding.Default.GetPlacemarksAsync(latitude, longitude);
                var placemark = placemarks?.FirstOrDefault();
                if (placemark == null)
                    return null;

                var street = placemark.Thoroughfare?.Trim();
                var city = placemark.Locality?.Trim();
                if (string.IsNullOrWhiteSpace(street) && string.IsNullOrWhiteSpace(city))
                    return null;

                return string.IsNullOrWhiteSpace(street) ? city : $"{street}, {city}";
            }
            catch
            {
                return null;
            }
        }

        public static async Task<string?> LookupStreetAsync(double latitude, double longitude)
        {
            try
            {
                var placemarks = await Geocoding.Default.GetPlacemarksAsync(latitude, longitude);
                var street = placemarks?.FirstOrDefault()?.Thoroughfare?.Trim();
                return string.IsNullOrWhiteSpace(street) ? null : street;
            }
            catch
            {
                return null;
            }
        }
    }

    public sealed class RouteFigure
    {
        public RouteRecording Recording { get; } = new();
        private readonly Lock _gate = new();
        private readonly List<(double Lat, double Lon)> _points = [], _pauses = [];
        private readonly List<(int Number, double Lat, double Lon)> _markers = [];

        public event Action? OnMarkersChanged;

        public int Count
        {
            get
            {
                lock (_gate)
                {
                    return _points.Count;
                }
            }
        }

        public bool Add(double latitude, double longitude)
        {
            lock (_gate)
            {
                if (_points.Count > 0)
                {
                    var last = _points[^1];
                    if (Meters(last.Lat, last.Lon, latitude, longitude) < StepTrackerModes.MinHopKm * 1000)
                        return false;
                }

                _points.Add((latitude, longitude));
                return true;
            }
        }

        public void Clear()
        {
            Recording.Clear();
            lock (_gate)
            {
                _points.Clear();
                _markers.Clear();
                _pauses.Clear();
            }

            OnMarkersChanged?.Invoke();
        }

        public void SetMarkers(IReadOnlyList<(int Number, double Lat, double Lon)> markers)
        {
            lock (_gate)
            {
                _markers.Clear();
                _markers.AddRange(markers);
            }

            OnMarkersChanged?.Invoke();
        }

        public void Load(
            IReadOnlyList<(double Lat, double Lon)> points,
            IReadOnlyList<(int Number, double Lat, double Lon)> markers,
            IReadOnlyList<(double Lat, double Lon)> pauses)
        {
            lock (_gate)
            {
                _points.Clear();
                _points.AddRange(points);
                _markers.Clear();
                _markers.AddRange(markers);
                _pauses.Clear();
                _pauses.AddRange(pauses);
            }
        }

        public bool TryGetLastPoint(out double latitude, out double longitude)
        {
            lock (_gate)
            {
                if (_points.Count == 0)
                {
                    latitude = 0;
                    longitude = 0;
                    return false;
                }

                var last = _points[^1];
                latitude = last.Lat;
                longitude = last.Lon;
                return true;
            }
        }

        public void MarkPause()
        {
            Recording.BreakSegment();
            lock (_gate)
            {
                if (_points.Count == 0)
                    return;

                var last = _points[^1];
                if (_pauses.Count > 0 &&
                    _pauses[^1].Lat == last.Lat &&
                    _pauses[^1].Lon == last.Lon)
                    return;

                _pauses.Add(last);
            }

            OnMarkersChanged?.Invoke();
        }

        public string ToImageSrc()
        {
            (double Lat, double Lon)[] points;
            (int Number, double Lat, double Lon)[] markers;
            (double Lat, double Lon)[] pauses;
            lock (_gate)
            {
                points = _points.ToArray();
                markers = _markers.ToArray();
                pauses = _pauses.ToArray();
            }

            using var bitmap = Draw(points, markers, pauses, 900);
            using var image = SKImage.FromBitmap(bitmap);
            using var data = image.Encode(SKEncodedImageFormat.Png, 90);
            return "data:image/png;base64," + Convert.ToBase64String(data.ToArray());
        }

        private static SKBitmap Draw(
            (double Lat, double Lon)[] points,
            (int Number, double Lat, double Lon)[] markers,
            (double Lat, double Lon)[] pauses,
            int size)
        {
            var bitmap = new SKBitmap(size, size);
            using var canvas = new SKCanvas(bitmap);
            canvas.Clear(SKColor.Parse("#F4F6F8"));

            if (points.Length == 0)
            {
                using var empty = new SKPaint { Color = SKColor.Parse("#9AA0A6"), IsAntialias = true };
                using var font = new SKFont { Size = 36 };
                canvas.DrawText("Route appears as you move.", size / 2f, size / 2f, SKTextAlign.Center, font, empty);
                return bitmap;
            }

            var minLat = points.Min(p => p.Lat);
            var maxLat = points.Max(p => p.Lat);
            var minLon = points.Min(p => p.Lon);
            var maxLon = points.Max(p => p.Lon);
            if (markers.Length > 0)
            {
                minLat = Math.Min(minLat, markers.Min(p => p.Lat));
                maxLat = Math.Max(maxLat, markers.Max(p => p.Lat));
                minLon = Math.Min(minLon, markers.Min(p => p.Lon));
                maxLon = Math.Max(maxLon, markers.Max(p => p.Lon));
            }

            var latSpan = Math.Max(maxLat - minLat, 0.0004);
            var lonSpan = Math.Max(maxLon - minLon, 0.0004);
            var top = (minLat + maxLat) / 2 + latSpan / 2;
            var left = (minLon + maxLon) / 2 - lonSpan / 2;

            const float pad = 72f;
            var plot = size - pad * 2;

            SKPoint Project((double Lat, double Lon) point)
            {
                var x = pad + (float)((point.Lon - left) / lonSpan) * plot;
                var y = pad + (float)((top - point.Lat) / latSpan) * plot;
                return new SKPoint(x, y);
            }

            var projected = points.Select(Project).ToArray();

            if (projected.Length > 1)
            {
                using var path = new SKPath();
                path.MoveTo(projected[0]);
                for (var i = 1; i < projected.Length; i++)
                    path.LineTo(projected[i]);

                using var stroke = new SKPaint
                {
                    Color = SKColor.Parse("#7E57C2"),
                    IsAntialias = true,
                    Style = SKPaintStyle.Stroke,
                    StrokeWidth = 10,
                    StrokeCap = SKStrokeCap.Round,
                    StrokeJoin = SKStrokeJoin.Round
                };
                canvas.DrawPath(path, stroke);
            }

            foreach (var marker in markers)
                DrawNumber(canvas, Project((marker.Lat, marker.Lon)), marker.Number);

            if (projected.Length > 1)
                DrawPin(canvas, projected[^1], SKColor.Parse("#E53935"));
            DrawPin(canvas, projected[0], SKColor.Parse("#43A047"));

            foreach (var pause in pauses)
                DrawPin(canvas, Project(pause), SKColor.Parse("#FB8C00"));

            return bitmap;
        }

        private static void DrawNumber(SKCanvas canvas, SKPoint at, int number)
        {
            var label = number.ToString();
            using var font = new SKFont { Size = label.Length > 2 ? 22 : 28 };
            using var text = new SKPaint { Color = SKColors.White, IsAntialias = true };
            font.MeasureText(label, out var bounds);
            var radius = Math.Max(bounds.Width, bounds.Height) / 2f + 10f;

            using var fill = new SKPaint
            {
                Color = SKColor.Parse("#5E35B1"),
                IsAntialias = true,
                Style = SKPaintStyle.Fill
            };
            using var ring = new SKPaint
            {
                Color = SKColors.White,
                IsAntialias = true,
                Style = SKPaintStyle.Stroke,
                StrokeWidth = 4
            };
            canvas.DrawCircle(at, radius, fill);
            canvas.DrawCircle(at, radius, ring);
            canvas.DrawText(label, at.X - bounds.MidX, at.Y - bounds.MidY, SKTextAlign.Left, font, text);
        }

        private static void DrawPin(SKCanvas canvas, SKPoint tip, SKColor color)
        {
            const float radius = 16f;
            var head = new SKPoint(tip.X, tip.Y - radius * 1.7f);
            using var fill = new SKPaint { Color = color, IsAntialias = true, Style = SKPaintStyle.Fill };
            using var pin = new SKPath();
            pin.MoveTo(tip);
            pin.LineTo(head.X - radius * 0.72f, head.Y + radius * 0.15f);
            pin.LineTo(head.X + radius * 0.72f, head.Y + radius * 0.15f);
            pin.Close();
            canvas.DrawPath(pin, fill);
            canvas.DrawCircle(head, radius, fill);
            using var hole = new SKPaint { Color = SKColors.White, IsAntialias = true, Style = SKPaintStyle.Fill };
            canvas.DrawCircle(head, radius * 0.38f, hole);
        }

        private static double Meters(double lat1, double lon1, double lat2, double lon2)
        {
            const double radius = 6371000;
            var dLat = (lat2 - lat1) * Math.PI / 180;
            var dLon = (lon2 - lon1) * Math.PI / 180;
            var a = Math.Sin(dLat / 2) * Math.Sin(dLat / 2) +
                    Math.Cos(lat1 * Math.PI / 180) * Math.Cos(lat2 * Math.PI / 180) *
                    Math.Sin(dLon / 2) * Math.Sin(dLon / 2);
            return 2 * radius * Math.Asin(Math.Min(1, Math.Sqrt(a)));
        }
    }

    public readonly record struct RouteStop(
        double Latitude,
        double Longitude,
        DateTime Timestamp,
        bool IsPause,
        string Name = "")
    {
        /// <summary>Identifies an unlabelled drawing coordinate stored with the R flag in RawData.</summary>
        public bool IsRoutePoint { get; init; }
    }

    public static class RouteRaw
    {
        /// <summary>Writes legacy named stops and compact route-only coordinates into the existing separator format.</summary>
        public static string Format(IReadOnlyList<RouteStop> stops)
        {
            if (stops.Count == 0)
                return "";

            var parts = new string[stops.Count];
            for (var i = 0; i < stops.Count; i++)
            {
                var stop = stops[i];
                var points = string.Create(CultureInfo.InvariantCulture,
                    $"{stop.Latitude:0.00000},{stop.Longitude:0.00000}");
                var timestamp = stop.Timestamp.ToString("yyyy-MM-dd HH:mm:ss", CultureInfo.InvariantCulture);
                var flag = stop.IsPause ? "P" : "";
                var name = Uri.EscapeDataString(stop.Name ?? "");
                parts[i] = stop.IsRoutePoint ? $"{points}^^R^" : $"{points}^{timestamp}^{flag}^{name}";
            }

            return string.Join(';', parts);
        }

        /// <summary>Reads existing saved stops and optional R records without turning GPS points into labels.</summary>
        public static List<RouteStop> Parse(string? raw)
        {
            var stops = new List<RouteStop>();
            if (string.IsNullOrWhiteSpace(raw))
                return stops;

            foreach (var entry in raw.Split(';',
                         StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
            {
                var fields = entry.Split('^');
                if (fields.Length < 3)
                    continue;

                var coords = fields[0].Split(',');
                if (coords.Length != 2)
                    continue;
                if (!double.TryParse(coords[0], NumberStyles.Float, CultureInfo.InvariantCulture, out var latitude))
                    continue;
                if (!double.TryParse(coords[1], NumberStyles.Float, CultureInfo.InvariantCulture, out var longitude))
                    continue;
                if (fields[2] == "R")
                {
                    stops.Add(new RouteStop(latitude, longitude, default, false) { IsRoutePoint = true });
                    continue;
                }
                if (!DateTime.TryParseExact(fields[1], "yyyy-MM-dd HH:mm:ss", CultureInfo.InvariantCulture,
                        DateTimeStyles.None, out var timestamp))
                    continue;

                var name = fields.Length > 3 ? DecodeName(fields[3]) : "";
                stops.Add(new RouteStop(latitude, longitude, timestamp, fields[2] == "P", name));
            }

            return stops;
        }

        private static string DecodeName(string value)
        {
            try
            {
                return Uri.UnescapeDataString(value);
            }
            catch (UriFormatException)
            {
                return value;
            }
        }

        public static string ToImageSrc(IReadOnlyList<RouteStop> stops)
        {
            var points = new List<(double Lat, double Lon)>(stops.Count);
            var markers = new List<(int Number, double Lat, double Lon)>(stops.Count);
            var pauses = new List<(double Lat, double Lon)>();
            var markerNumber = 0;

            for (var i = 0; i < stops.Count; i++)
            {
                var stop = stops[i];
                points.Add((stop.Latitude, stop.Longitude));
                if (!stop.IsRoutePoint)
                    markers.Add((++markerNumber, stop.Latitude, stop.Longitude));
                if (stop.IsPause)
                    pauses.Add((stop.Latitude, stop.Longitude));
            }

            var figure = new RouteFigure();
            figure.Load(points, markers, pauses);
            return figure.ToImageSrc();
        }
    }

    /// <summary>
    ///     Retains accepted movement points in memory and measures consecutive repeated-place stretches.
    ///     Only qualifying stretches contribute extra coordinates to a saved session.
    /// </summary>
    public sealed class RouteRecording
    {
        private readonly record struct Sample(double Latitude, double Longitude, DateTime Timestamp, double DistanceMeters, int Segment);
        private readonly record struct Lookup(string Name, double DistanceMeters, int Segment);
        private readonly record struct RepeatedStretch(string Name, double Start, double End, int Segment);

        private readonly object gate = new();
        private readonly List<Sample> samples = new();
        private readonly List<Lookup> lookups = new();
        private int generation, segment;

        /// <summary>Identifies the session and uninterrupted movement segment that started a lookup.</summary>
        public (int Generation, int Segment) LookupContext
        {
            get { lock (gate) return (generation, segment); }
        }

        /// <summary>Clears in-memory evidence and invalidates outstanding lookups from the previous session.</summary>
        public void Clear()
        {
            lock (gate)
            {
                generation++;
                segment = 0;
                samples.Clear();
                lookups.Clear();
            }
        }

        /// <summary>Prevents repetition evidence and sampling intervals from spanning a manual pause.</summary>
        public void BreakSegment()
        {
            lock (gate) segment++;
        }

        /// <summary>Captures an accepted GPS point with the tracker's cumulative movement distance.</summary>
        public void Add(double latitude, double longitude, DateTime timestamp, double distanceMeters)
        {
            if (!double.IsFinite(latitude) || !double.IsFinite(longitude) || !double.IsFinite(distanceMeters))
                return;
            lock (gate)
                samples.Add(new Sample(latitude, longitude, timestamp, distanceMeters, segment));
        }

        /// <summary>Records every completed lookup, including unchanged names, without duplicating UI labels.</summary>
        public void RecordPlaceLookup(string name, double distanceMeters, int requestGeneration, int requestSegment)
        {
            lock (gate)
            {
                if (requestGeneration != generation)
                    return;
                // Unavailable names form their own consecutive run while valid GPS movement continues.
                var valid = !StepTrackerHelper.StepTrackerModes.IsPlaceholderPlace(name)
                            && !StepTrackerHelper.PlaceNames.TryParse(name, out _, out _);
                lookups.Add(new Lookup(valid ? name.Trim() : string.Empty, distanceMeters, requestSegment));
            }
        }

        /// <summary>Builds both serialized choices without changing labels, recorded distance, or the database.</summary>
        public (string Detailed, string Compact)? BuildChoices(IReadOnlyList<StepTrackerHelper.RouteStop> stops, double totalMeters)
        {
            Sample[] points;
            Lookup[] names;
            lock (gate)
            {
                points = samples.ToArray();
                names = lookups.OrderBy(x => x.Segment).ThenBy(x => x.DistanceMeters).ToArray();
            }
            if (points.Length < 2 || totalMeters <= 0)
                return null;

            var stretches = new List<RepeatedStretch>();
            var start = 0;
            while (start < names.Length)
            {
                var end = start + 1;
                while (end < names.Length && names[end].Segment == names[start].Segment
                       && string.Equals(names[end].Name, names[start].Name, StringComparison.OrdinalIgnoreCase))
                    end++;
                var length = names[end - 1].DistanceMeters - names[start].DistanceMeters;
                if (end - start >= Constants.RouteCapture.MinimumRepeatedLookups
                    && length >= Constants.RouteCapture.RepeatedPlaceTriggerMeters)
                    stretches.Add(new RepeatedStretch(names[start].Name, names[start].DistanceMeters, names[end - 1].DistanceMeters, names[start].Segment));
                start = end;
            }
            // Each stretch must qualify on its own; no whole-session percentage requirement.
            if (stretches.Count == 0)
                return null;

            string Encode(double spacing)
            {
                var retained = new HashSet<int>();
                foreach (var stretch in stretches)
                {
                    var indexes = Enumerable.Range(0, points.Length)
                        .Where(i => points[i].Segment == stretch.Segment && points[i].DistanceMeters >= stretch.Start
                                    && points[i].DistanceMeters <= stretch.End).ToArray();
                    if (indexes.Length == 0) continue;
                    retained.Add(indexes[0]);
                    var lastDistance = points[indexes[0]].DistanceMeters;
                    foreach (var i in indexes.Skip(1))
                        if (points[i].DistanceMeters - lastDistance >= spacing)
                        {
                            retained.Add(i);
                            lastDistance = points[i].DistanceMeters;
                        }
                    retained.Add(indexes[^1]);
                }
                // Retain endpoints around pauses and at the end even below the spacing threshold.
                foreach (var indexes in Enumerable.Range(0, points.Length).GroupBy(i => points[i].Segment))
                {
                    retained.Add(indexes.First());
                    retained.Add(indexes.Last());
                }
                var extras = retained.OrderBy(i => i).Select(i => new StepTrackerHelper.RouteStop(
                    points[i].Latitude, points[i].Longitude, points[i].Timestamp, false) { IsRoutePoint = true });
                return StepTrackerHelper.RouteRaw.Format(stops.Concat(extras).OrderBy(x => x.Timestamp).ToList());
            }
            return (Encode(Constants.RouteCapture.DetailedSpacingMeters), Encode(Constants.RouteCapture.CompactSpacingMeters));
        }
    }
}
