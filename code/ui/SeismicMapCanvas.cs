using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Media;
using Avalonia.Platform;
using Avalonia.Rendering.SceneGraph;
using Avalonia.Skia;
using Avalonia.Threading;
using SkiaSharp;

namespace csrev;

public class SeismicMapCanvas : Control
{
    private const double MinLon = 122.0;
    private const double MaxLon = 155.0;
    private const double MinLat = 24.0;
    private const double MaxLat = 46.5;
    private const double MinZoom = 12.0;
    private const double MaxZoom = 650.0;

    private float _waveRadius = 0f;
    private float _blinkPhase;
    private double _centerLon = 138.0;
    private double _centerLat = 36.5;
    private double _zoom = 38.0;
    private double _targetCenterLon = 138.0;
    private double _targetCenterLat = 36.5;
    private double _targetZoom = 38.0;
    private Point? _lastMousePos;

    public ThemeData _Theme { get; set; } = new ThemeData();
    public double EpicenterLon { get; set; } = 137.2;
    public double EpicenterLat { get; set; } = 37.5;
    public double EpicenterMagnitude { get; set; } = 0.0;
    public double EpicenterDepthKm { get; set; } = 10.0;
    public double FocusZoom { get; set; } = 240.0;
    public bool ShowWaves { get; set; } = false;
    public bool ShowEstimatedIntensity { get; set; } = true;
    public bool ShowEpicenter { get; set; } = true;
    public bool ShowKyoshin { get; set; } = false;
    public bool ShowGridIndicators { get; set; } = true;
    public bool ShowNumberedBadges { get; set; } = false;
    public bool BlinkShindo { get; set; } = false;
    public string BlinkThreshold { get; set; } = "3";
    public string? FontPath { get; set; } = "assets/fonts/GoogleSans-Regular.ttf";
    public List<StationPoint> ActiveStations { get; set; } = new();
    public List<StationPoint> KyoshinDots { get; set; } = new();
    public List<StationPoint> ClusterStations { get; set; } = new();
    private readonly Dictionary<string, SKPath> _prefecturePaths = new();

    private static readonly Dictionary<string, string> _prefToGeo =
        new()
        {
            ["北海道"] = "Hokkai Do", ["青森県"] = "Aomori Ken",
            ["岩手県"] = "Iwate Ken", ["宮城県"] = "Miyagi Ken",
            ["秋田県"] = "Akita Ken", ["山形県"] = "Yamagata Ken",
            ["福島県"] = "Fukushima Ken", ["茨城県"] = "Ibaraki Ken",
            ["栃木県"] = "Tochigi Ken", ["群馬県"] = "Gunma Ken",
            ["埼玉県"] = "Saitama Ken", ["千葉県"] = "Chiba Ken",
            ["東京都"] = "Tokyo To", ["神奈川県"] = "Kanagawa Ken",
            ["新潟県"] = "Niigata Ken", ["富山県"] = "Toyama Ken",
            ["石川県"] = "Ishikawa Ken", ["福井県"] = "Fukui Ken",
            ["山梨県"] = "Yamanashi Ken", ["長野県"] = "Nagano Ken",
            ["岐阜県"] = "Gifu Ken", ["静岡県"] = "Shizuoka Ken",
            ["愛知県"] = "Aichi Ken", ["三重県"] = "Mie Ken",
            ["滋賀県"] = "Shiga Ken", ["京都府"] = "Kyoto Fu",
            ["大阪府"] = "Osaka Fu", ["兵庫県"] = "Hyogo Ken",
            ["奈良県"] = "Nara Ken", ["和歌山県"] = "Wakayama Ken",
            ["鳥取県"] = "Tottori Ken", ["島根県"] = "Shimane Ken",
            ["岡山県"] = "Okayama Ken", ["広島県"] = "Hiroshima Ken",
            ["山口県"] = "Yamaguchi Ken", ["徳島県"] = "Tokushima Ken",
            ["香川県"] = "Kagawa Ken", ["愛媛県"] = "Ehime Ken",
            ["高知県"] = "Kochi Ken", ["福岡県"] = "Fukuoka Ken",
            ["佐賀県"] = "Saga Ken", ["長崎県"] = "Nagasaki Ken",
            ["熊本県"] = "Kumamoto Ken", ["大分県"] = "Oita Ken",
            ["宮崎県"] = "Miyazaki Ken", ["鹿児島県"] = "Kagoshima Ken",
            ["沖縄県"] = "Okinawa Ken"
        };

    public SeismicMapCanvas()
    {
        var timer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(16) };

        string text = File.ReadAllText("assets/japan.geojson");
        using JsonDocument doc = JsonDocument.Parse(text);

        foreach (var feature in doc.RootElement.GetProperty("features").EnumerateArray())
        {
            if (!feature.TryGetProperty("properties", out var props))
                continue;

            string prefName = ReadRegionName(props);
            if (string.IsNullOrWhiteSpace(prefName))
                continue;

            if (!feature.TryGetProperty("geometry", out var geom) || geom.ValueKind != JsonValueKind.Object)
                continue;

            string? type = geom.TryGetProperty("type", out var typeProp) ? typeProp.GetString() : null;
            if (!geom.TryGetProperty("coordinates", out var coords))
                continue;

            var builder = new SKPathBuilder();
            if (type == "Polygon")
                AddPolygon(builder, coords);
            else if (type == "MultiPolygon")
            {
                foreach (var poly in coords.EnumerateArray())
                    AddPolygon(builder, poly);
            }

            SKPath builtPath = builder.Snapshot();
            if (_prefecturePaths.TryGetValue(prefName, out var existing))
                existing.AddPath(builtPath);
            else
                _prefecturePaths[prefName] = builtPath;
        }

        timer.Tick += (_, _) =>
        {
            _blinkPhase += 0.25f;
            if (_blinkPhase > MathF.Tau)
                _blinkPhase -= MathF.Tau;
            if (ShowWaves)
            {
                _waveRadius += 0.05f;
                if (_waveRadius > 250f)
                    _waveRadius = 0f;
            }

            _targetCenterLon = Math.Clamp(_targetCenterLon, MinLon, MaxLon);
            _targetCenterLat = Math.Clamp(_targetCenterLat, MinLat, MaxLat);
            _targetZoom = Math.Clamp(_targetZoom, MinZoom, MaxZoom);

            bool cameraMoving = false;
            if (Math.Abs(_targetCenterLon - _centerLon) > 0.0001)
            {
                _centerLon = Math.Clamp(_centerLon + (_targetCenterLon - _centerLon) * 0.18, MinLon, MaxLon);
                cameraMoving = true;
            }
            else
                _centerLon = _targetCenterLon;

            if (Math.Abs(_targetCenterLat - _centerLat) > 0.0001)
            {
                _centerLat = Math.Clamp(_centerLat + (_targetCenterLat - _centerLat) * 0.18, MinLat, MaxLat);
                cameraMoving = true;
            }
            else
                _centerLat = _targetCenterLat;

            if (Math.Abs(_targetZoom - _zoom) > 0.01)
            {
                _zoom = Math.Clamp(_zoom + (_targetZoom - _zoom) * 0.18, MinZoom, MaxZoom);
                cameraMoving = true;
            }
            else
                _zoom = _targetZoom;

            if (cameraMoving || ShowWaves || (BlinkShindo && ShowKyoshin))
                InvalidateVisual();
        };
        timer.Start();
    }

    private static string ReadRegionName(JsonElement props)
    {
        if (props.ValueKind != JsonValueKind.Object)
            return "";

        string[] candidates = { "nam", "name", "Name", "NAME", "areaname", "AREANAME", "pref", "prefecture" };
        foreach (var key in candidates)
        {
            if (props.TryGetProperty(key, out var val) && val.ValueKind == JsonValueKind.String)
            {
                var s = val.GetString();
                if (!string.IsNullOrWhiteSpace(s))
                    return s;
            }
        }

        foreach (var prop in props.EnumerateObject())
        {
            if (prop.Value.ValueKind == JsonValueKind.String)
            {
                var s = prop.Value.GetString();
                if (!string.IsNullOrWhiteSpace(s))
                    return s;
            }
        }

        return "";
    }

    private static void AddPolygon(SKPathBuilder builder, JsonElement polygon)
    {
        foreach (var ring in polygon.EnumerateArray())
        {
            bool isFirst = true;
            foreach (var pt in ring.EnumerateArray())
            {
                float lon = pt[0].GetSingle();
                float lat = -pt[1].GetSingle();

                if (isFirst)
                {
                    builder.MoveTo(lon, lat);
                    isFirst = false;
                }
                else
                {
                    builder.LineTo(lon, lat);
                }
            }
            builder.Close();
        }
    }

    protected override void OnPointerWheelChanged(PointerWheelEventArgs e)
    {
        if (e.Delta.Y == 0)
            return;

        Point pointer = e.GetPosition(this);
        double oldZoom = _targetZoom;
        double newZoom = Math.Clamp(oldZoom * (e.Delta.Y > 0 ? 1.15 : 0.87), MinZoom, MaxZoom);
        double offsetX = pointer.X - Bounds.Width / 2.0;
        double offsetY = pointer.Y - Bounds.Height / 2.0;
        double anchorLon = _targetCenterLon + offsetX / oldZoom;
        double anchorLat = _targetCenterLat - offsetY / (oldZoom * 1.23);

        _targetCenterLon = Math.Clamp(anchorLon - offsetX / newZoom, MinLon, MaxLon);
        _targetCenterLat = Math.Clamp(anchorLat + offsetY / (newZoom * 1.23), MinLat, MaxLat);
        _targetZoom = newZoom;
        InvalidateVisual();
    }

    protected override void OnPointerPressed(PointerPressedEventArgs e) => _lastMousePos =
        e.GetPosition(this);

    protected override void OnPointerReleased(PointerReleasedEventArgs e) => _lastMousePos = null;

    protected override void OnPointerMoved(PointerEventArgs e)
    {
        if (_lastMousePos is not { } last)
            return;
        var current = e.GetPosition(this);
        _targetCenterLon = Math.Clamp(_targetCenterLon - (current.X - last.X) / _targetZoom, MinLon, MaxLon);
        _targetCenterLat = Math.Clamp(_targetCenterLat + (current.Y - last.Y) / (_targetZoom * 1.23), MinLat, MaxLat);
        _lastMousePos = current;
        InvalidateVisual();
    }

    public void ZoomBy(double factor)
    {
        _targetZoom = Math.Clamp(_targetZoom * factor, MinZoom, MaxZoom);
        InvalidateVisual();
    }

    public void ResetView()
    {
        _targetCenterLon = 138.0;
        _targetCenterLat = 36.5;
        _targetZoom = 38.0;
        InvalidateVisual();
    }

    public void FocusOn(double lon, double lat, double? zoom = null)
    {
        double targetZoom = zoom ?? FocusZoom;
        _targetCenterLon = Math.Clamp(lon, MinLon, MaxLon);
        _targetCenterLat = Math.Clamp(lat, MinLat, MaxLat);
        _targetZoom = Math.Clamp(targetZoom, MinZoom, MaxZoom);
        InvalidateVisual();
    }

    public void FocusOnStations(IEnumerable<StationPoint> stations)
    {
        var points = stations
            .Where(s => s.Latitude != 0 && s.Longitude != 0)
            .ToList();
        if (points.Count == 0)
            return;

        double minLon = points.Min(s => s.Longitude);
        double maxLon = points.Max(s => s.Longitude);
        double minLat = points.Min(s => s.Latitude);
        double maxLat = points.Max(s => s.Latitude);
        double centerLon = (minLon + maxLon) / 2.0;
        double centerLat = (minLat + maxLat) / 2.0;
        double lonSpan = Math.Max(maxLon - minLon, 0.15);
        double latSpan = Math.Max(maxLat - minLat, 0.15);
        double availableWidth = Math.Max(Bounds.Width * 0.65, 150.0);
        double availableHeight = Math.Max(Bounds.Height * 0.65, 150.0);
        double fitZoom = Math.Min(availableWidth / lonSpan, availableHeight / (latSpan * 1.23));

        double maxFit = Math.Clamp(FocusZoom, 60.0, MaxZoom);
        FocusOn(centerLon, centerLat, Math.Clamp(fitZoom, 50.0, maxFit));
    }

    public override void Render(DrawingContext context)
    {
    context.Custom(new MapDrawOperation(
        new Rect(0, 0, Bounds.Width, Bounds.Height), _waveRadius, _prefecturePaths, _centerLat,
        _centerLon, _zoom, _Theme, EpicenterLon, EpicenterLat, EpicenterMagnitude, EpicenterDepthKm,
        ShowWaves, ShowEstimatedIntensity, ShowEpicenter, ShowKyoshin, ShowGridIndicators,
        ShowNumberedBadges, BlinkShindo, BlinkThreshold, _blinkPhase, ActiveStations, KyoshinDots,
        ClusterStations, FontPath ?? ""));
    }

    private class MapDrawOperation : ICustomDrawOperation
    {
        public Rect Bounds { get; }
        private readonly float _radius;
        private readonly Dictionary<string, SKPath> _prefPaths;
        private readonly double _centerLat;
        private readonly double _centerLon;
        private readonly double _zoom;
        private readonly ThemeData _theme;
        private readonly double _epiLon;
        private readonly double _epiLat;
        private readonly double _epiMag;
        private readonly double _epiDepthKm;
        private readonly bool _showWaves;
        private readonly bool _showEstimatedIntensity;
        private readonly bool _showEpicenter;
        private readonly bool _showKyoshin;
        private readonly bool _showGridIndicators;
        private readonly bool _showNumberedBadges;
        private readonly bool _blinkShindo;
        private readonly string _blinkThreshold;
        private readonly float _blinkPhase;
        private readonly string? _fontPath;
        private readonly List<StationPoint> _stations;
        private readonly List<StationPoint> _kyoshinDots;
        private readonly List<StationPoint> _clusterStations;

        private static SKTypeface? _cachedTypeface;
        private static string? _cachedFontPath;

        private static SKTypeface GetTypeface(string? fontPath)
        {
            if (_cachedTypeface != null && _cachedFontPath == fontPath)
                return _cachedTypeface;

            _cachedFontPath = fontPath;
            _cachedTypeface = (!string.IsNullOrEmpty(fontPath) && File.Exists(fontPath))
                ? SKTypeface.FromFile(fontPath)
                : SKTypeface.FromFamilyName("Arial", SKFontStyle.Bold);
            return _cachedTypeface;
        }

        public MapDrawOperation(Rect bounds, float radius, Dictionary<string, SKPath> prefPaths,
                                double centerLat, double centerLon, double zoom, ThemeData theme,
                                double epiLon, double epiLat, double epiMag, double epiDepthKm,
                                bool showWaves, bool showEstimatedIntensity, bool showEpicenter, bool showKyoshin,
                                bool showGridIndicators, bool showNumberedBadges,
                                bool blinkShindo, string blinkThreshold, float blinkPhase,
                                List<StationPoint> stations, List<StationPoint> kyoshinDots, List<StationPoint> clusterStations, string fontPath)
        {
            Bounds = bounds;
            _radius = radius;
            _prefPaths = prefPaths;
            _centerLat = centerLat;
            _centerLon = centerLon;
            _zoom = zoom;
            _theme = theme;
            _epiLon = epiLon;
            _epiLat = epiLat;
            _epiMag = epiMag;
            _epiDepthKm = epiDepthKm;
            _showWaves = showWaves;
            _showEstimatedIntensity = showEstimatedIntensity;
            _showEpicenter = showEpicenter;
            _showKyoshin = showKyoshin;
            _showGridIndicators = showGridIndicators;
            _showNumberedBadges = showNumberedBadges;
            _blinkShindo = blinkShindo;
            _blinkThreshold = blinkThreshold;
            _blinkPhase = blinkPhase;
            _stations = stations;
            _kyoshinDots = kyoshinDots;
            _clusterStations = clusterStations;
            _fontPath = fontPath;
        }

        private bool ShouldBlinkOutline(string shindo) =>
            _blinkShindo && ShindoRank(shindo) >= ShindoRank(_blinkThreshold);

        private bool IsBlinkOutlineVisible() => MathF.Sin(_blinkPhase) >= 0f;

        // si0-1 = green, 2-4 = yellow, 5- - 6- = red, 6+ - 7 = purple
        private static SKColor GetBlinkColor(string shindo) => shindo switch
        {
            "6+" or "7"          => SKColor.Parse("#A855F7"),
            "5-" or "5+" or "6-" => SKColor.Parse("#EF4444"),
            "2" or "3" or "4"    => SKColor.Parse("#EAB308"),
            _                    => SKColor.Parse("#22C55E")
        };

        private static double DistanceKm(double lat1, double lon1, double lat2, double lon2)
        {
            const double r = 6371.0;
            double dLat = (lat2 - lat1) * Math.PI / 180.0;
            double dLon = (lon2 - lon1) * Math.PI / 180.0;
            double a = Math.Sin(dLat / 2) * Math.Sin(dLat / 2) +
                       Math.Cos(lat1 * Math.PI / 180.0) * Math.Cos(lat2 * Math.PI / 180.0) *
                       Math.Sin(dLon / 2) * Math.Sin(dLon / 2);
            return r * 2 * Math.Atan2(Math.Sqrt(a), Math.Sqrt(1 - a));
        }

        private string EstimateRegionShindo(double targetLon, double targetLat)
        {
            if (_epiMag <= 0)
                return "0";

            double epiDistKm = DistanceKm(_epiLat, _epiLon, targetLat, targetLon);
            double hypoDistKm = Math.Sqrt(epiDistKm * epiDistKm + Math.Max(5.0, _epiDepthKm) * Math.Max(5.0, _epiDepthKm));

            double jmaVal = 1.45 * _epiMag - 2.35 * Math.Log10(Math.Max(10.0, hypoDistKm)) - 0.0025 * hypoDistKm + 1.85;
            if (jmaVal < 0.5) return "0";
            if (jmaVal < 1.5) return "1";
            if (jmaVal < 2.5) return "2";
            if (jmaVal < 3.5) return "3";
            if (jmaVal < 4.5) return "4";
            if (jmaVal < 5.0) return "5-";
            if (jmaVal < 5.5) return "5+";
            if (jmaVal < 6.0) return "6-";
            if (jmaVal < 6.5) return "6+";
            return "7";
        }

        public void Render(ImmediateDrawingContext context)
        {
            var leaseFeature = context.TryGetFeature<ISkiaSharpApiLeaseFeature>();
            if (leaseFeature == null)
                return;

            using var lease = leaseFeature.Lease();
            SKCanvas canvas = lease.SkCanvas;

            canvas.Clear(SKColor.Parse(_theme.Ocean));

            var prefMaxShindo = new Dictionary<string, string>();
            foreach (var st in _stations)
            {
                var areaKey = ResolvePolygonKey(st, _prefPaths, _prefToGeo);
                if (areaKey != null)
                {
                    if (!prefMaxShindo.TryGetValue(areaKey, out var existing) ||
                        ShindoRank(st.Shindo) > ShindoRank(existing))
                        prefMaxShindo[areaKey] = st.Shindo;
                }
            }

            var eewEstimatedPrefShindo = new Dictionary<string, string>();
            if (_showWaves && _showEstimatedIntensity && _epiMag > 0 &&
                Math.Abs(_epiLon) >= 1.0 && Math.Abs(_epiLat) >= 1.0)
            {
                foreach (var kv in _prefPaths)
                {
                    var b = kv.Value.Bounds;
                    if (b.IsEmpty)
                        continue;

                    string est = EstimateRegionShindo(b.MidX, -b.MidY);
                    if (ShindoRank(est) >= 1)
                    {
                        if (!prefMaxShindo.TryGetValue(kv.Key, out var obs) || ShindoRank(est) > ShindoRank(obs))
                            eewEstimatedPrefShindo[kv.Key] = est;
                    }
                }
            }

            bool zoomedIn = _zoom >= 250.0;

            canvas.Save();
            canvas.Translate((float)Bounds.Width / 2f, (float)Bounds.Height / 2f);
            canvas.Scale((float)_zoom, (float)(_zoom * 1.23));
            canvas.Translate((float)-_centerLon, (float)_centerLat);

            using var landPaint = new SKPaint
            {
                Color = SKColor.Parse(_theme.Land),
                Style = SKPaintStyle.Fill,
                IsAntialias = true
            };
            using var borderPaint = new SKPaint
            {
                Color = SKColor.Parse(_theme.Border),
                Style = SKPaintStyle.Stroke,
                StrokeWidth = 1f / (float)_zoom,
                IsAntialias = true
            };

            foreach (var kv in _prefPaths) canvas.DrawPath(kv.Value, landPaint);

            foreach (var kv in eewEstimatedPrefShindo)
            {
                if (_prefPaths.TryGetValue(kv.Key, out var path))
                {
                    var (fillHex, _) = GetShindoColors(_theme, kv.Value);
                    var estColor = SKColor.Parse(fillHex).WithAlpha(zoomedIn ? (byte)55 : (byte)95);

                    using var estPaint = new SKPaint
                    {
                        Color = estColor,
                        Style = SKPaintStyle.Fill,
                        IsAntialias = true
                    };
                    canvas.DrawPath(path, estPaint);
                }
            }

            foreach (var kv in prefMaxShindo)
            {
                if (_prefPaths.TryGetValue(kv.Key, out var path))
                {
                    var (fillHex, _) = GetShindoColors(_theme, kv.Value);
                    var color = SKColor.Parse(fillHex);
                    if (zoomedIn)
                        color = color.WithAlpha(75);

                    using var zonePaint = new SKPaint
                    {
                        Color = color,
                        Style = SKPaintStyle.Fill,
                        IsAntialias = true
                    };
                    canvas.DrawPath(path, zonePaint);
                }
            }

            foreach (var kv in _prefPaths) canvas.DrawPath(kv.Value, borderPaint);

            canvas.Restore();

            SKPoint LatLonToScreen(double lon, double lat)
            {
                float x = (float)(Bounds.Width / 2.0 + (lon - _centerLon) * _zoom);
                float y = (float)(Bounds.Height / 2.0 - (lat - _centerLat) * (_zoom * 1.23));
                return new SKPoint(x, y);
            }

            bool IsOnScreen(SKPoint pt, float margin = 24f) =>
                pt.X >= -margin && pt.X <= Bounds.Width + margin &&
                pt.Y >= -margin && pt.Y <= Bounds.Height + margin;

            var typeface = GetTypeface(_fontPath);
            bool outlineOn = IsBlinkOutlineVisible();

            // Grid shaking indicator cells (0.5° lat x 0.5° lon) with blinking outline matching station rules
            if (_showKyoshin && _showGridIndicators && _clusterStations.Count > 0)
            {
                var gridCells = new Dictionary<(int gx, int gy), string>();
                foreach (var kd in _clusterStations)
                {
                    if (string.IsNullOrWhiteSpace(kd.Shindo) || kd.Shindo == "0")
                        continue;
                    if (Math.Abs(kd.Longitude) < 1 || Math.Abs(kd.Latitude) < 1)
                        continue;

                    int gx = (int)Math.Floor(kd.Longitude * 2.0);
                    int gy = (int)Math.Floor(kd.Latitude * 2.0);
                    var cellKey = (gx, gy);
                    if (!gridCells.TryGetValue(cellKey, out var cur) || ShindoRank(kd.Shindo) > ShindoRank(cur))
                        gridCells[cellKey] = kd.Shindo;
                }

                if (gridCells.Count > 0)
                {
                    using var cellFill = new SKPaint { Style = SKPaintStyle.Fill, IsAntialias = true };
                    using var cellStroke = new SKPaint { Style = SKPaintStyle.Stroke, StrokeWidth = 1.8f, IsAntialias = true };

                    foreach (var ((gx, gy), shindo) in gridCells)
                    {
                        double lon0 = gx * 0.5;
                        double lon1 = (gx + 1) * 0.5;
                        double lat0 = gy * 0.5;
                        double lat1 = (gy + 1) * 0.5;

                        SKPoint pTopLeft = LatLonToScreen(lon0, lat1);
                        SKPoint pBotRight = LatLonToScreen(lon1, lat0);
                        var rect = new SKRect(pTopLeft.X, pTopLeft.Y, pBotRight.X, pBotRight.Y);
                        if (rect.Right < -32 || rect.Left > Bounds.Width + 32 || rect.Bottom < -32 || rect.Top > Bounds.Height + 32)
                            continue;

                        var blinkCol = GetBlinkColor(shindo);
                        cellFill.Color = blinkCol.WithAlpha(36);
                        canvas.DrawRect(rect, cellFill);

                        bool blinkThisCell = ShouldBlinkOutline(shindo);
                        if (!blinkThisCell || outlineOn)
                        {
                            cellStroke.Color = blinkCol.WithAlpha(blinkThisCell ? (byte)240 : (byte)160);
                            canvas.DrawRect(rect, cellStroke);
                        }
                    }
                }
            }

            if (_showKyoshin)
            {
                using var kmoniPaint = new SKPaint { Style = SKPaintStyle.Fill, IsAntialias = true };
                using var dotOutlinePaint = new SKPaint { Style = SKPaintStyle.Stroke, StrokeWidth = 2.0f, IsAntialias = true };

                foreach (var kd in _kyoshinDots)
                {
                    if (Math.Abs(kd.Longitude) < 1 && Math.Abs(kd.Latitude) < 1)
                        continue;

                    SKPoint pt = LatLonToScreen(kd.Longitude, kd.Latitude);
                    if (!IsOnScreen(pt, 24f))
                        continue;

                    bool isActive = !string.IsNullOrWhiteSpace(kd.Shindo) && kd.Shindo != "0";
                    kmoniPaint.Color = !isActive
                        ? SKColor.Parse(kd.RawHex)
                        : SKColor.Parse(GetShindoColors(_theme, kd.Shindo).fill);

                    float dotRadius = isActive ? 7.5f : 4f;
                    canvas.DrawCircle(pt.X, pt.Y, dotRadius, kmoniPaint);

                    if (isActive && ShouldBlinkOutline(kd.Shindo) && outlineOn)
                    {
                        dotOutlinePaint.Color = GetBlinkColor(kd.Shindo).WithAlpha(240);
                        canvas.DrawCircle(pt.X, pt.Y, dotRadius + 1.5f, dotOutlinePaint);
                    }
                }
            }

            if (prefMaxShindo.Count > 0)
            {
                using var badgeTextFont = new SKFont(typeface, 14f) { Embolden = true };

                foreach (var kv in prefMaxShindo.OrderBy(k => ShindoRank(k.Value)))
                {
                    if (!_prefPaths.TryGetValue(kv.Key, out var path))
                        continue;

                    var b = path.Bounds;
                    if (b.IsEmpty)
                        continue;

                    SKPoint pos = LatLonToScreen(b.MidX, -b.MidY);
                    if (!IsOnScreen(pos, 32f))
                        continue;

                    var (fillHex, _) = GetShindoColors(_theme, kv.Value);
                    var baseColor = SKColor.Parse(fillHex);

                    const float size = 24f;
                    var rect = new SKRect(pos.X - size / 2f, pos.Y - size / 2f, pos.X + size / 2f, pos.Y + size / 2f);

                    using var bgPaint = new SKPaint
                    {
                        Color = baseColor.WithAlpha(225),
                        Style = SKPaintStyle.Fill,
                        IsAntialias = true
                    };
                    using var borderBadgePaint = new SKPaint
                    {
                        Color = SKColors.White.WithAlpha(220),
                        Style = SKPaintStyle.Stroke,
                        StrokeWidth = 1.8f,
                        IsAntialias = true
                    };
                    using var txtPaint = new SKPaint
                    {
                        Color = kv.Value is "4" or "5-" ? SKColor.Parse("#111827") : SKColors.White,
                        IsAntialias = true
                    };

                    canvas.DrawRoundRect(rect, 5f, 5f, bgPaint);

                    bool blinkThisBox = ShouldBlinkOutline(kv.Value);
                    if (!blinkThisBox || outlineOn)
                    {
                        borderBadgePaint.Color = blinkThisBox
                            ? GetBlinkColor(kv.Value).WithAlpha(245)
                            : SKColors.White.WithAlpha(210);
                        canvas.DrawRoundRect(rect, 5f, 5f, borderBadgePaint);
                    }

                    badgeTextFont.MeasureText(kv.Value, out var textBounds);
                    float tx = pos.X - textBounds.MidX;
                    float ty = pos.Y - textBounds.MidY;
                    canvas.DrawText(kv.Value, tx, ty, SKTextAlign.Left, badgeTextFont, txtPaint);
                }
            }

            if (zoomedIn || _showNumberedBadges)
            {
                using var textPaint = new SKPaint
                {
                    Color = SKColor.Parse(_theme.Text),
                    IsAntialias = true
                };
                using var skFont = new SKFont(typeface, 12f);
                using var stationBlinkStroke = new SKPaint
                {
                    Color = SKColors.White.WithAlpha(240),
                    Style = SKPaintStyle.Stroke,
                    StrokeWidth = 2.0f,
                    IsAntialias = true
                };

                foreach (var st in _stations.OrderBy(s => ShindoRank(s.Shindo)))
                {
                    if (st.Latitude == 0 && st.Longitude == 0) continue;
                    if (!_showNumberedBadges && st.Shindo == "0") continue;

                    SKPoint pt = LatLonToScreen(st.Longitude, st.Latitude);
                    if (!IsOnScreen(pt, 24f))
                        continue;

                    var (fillHex, borderHex) = GetShindoColors(_theme, st.Shindo);

                    using var stFill = new SKPaint { Color = SKColor.Parse(fillHex), Style = SKPaintStyle.Fill, IsAntialias = true };
                    using var stBorder = new SKPaint { Color = SKColor.Parse(borderHex), Style = SKPaintStyle.Stroke, StrokeWidth = 1.5f, IsAntialias = true };

                    canvas.DrawCircle(pt.X, pt.Y, 10f, stFill);
                    canvas.DrawCircle(pt.X, pt.Y, 10f, stBorder);

                    if (ShouldBlinkOutline(st.Shindo) && outlineOn)
                    {
                        stationBlinkStroke.Color = GetBlinkColor(st.Shindo).WithAlpha(240);
                        canvas.DrawCircle(pt.X, pt.Y, 11.5f, stationBlinkStroke);
                    }

                    canvas.DrawText(st.Shindo, pt.X, pt.Y + 4.2f, SKTextAlign.Center, skFont, textPaint);
                }
            }

            SKPoint epi = LatLonToScreen(_epiLon, _epiLat);
            float cx = epi.X;
            float cy = epi.Y;
            if (_showWaves)
            {
                float scaledRadius = _radius * (float)(_zoom / 38.0);
                using var pWavePaint = new SKPaint
                {
                    Color = SKColor.Parse(_theme.Pwave),
                    IsAntialias = true,
                    Style = SKPaintStyle.Stroke,
                    StrokeWidth = 2f
                };
                canvas.DrawCircle(cx, cy, scaledRadius * 1.7f, pWavePaint);
                using var sWaveStroke = new SKPaint
                {
                    Color = SKColor.Parse(_theme.Swave),
                    IsAntialias = true,
                    Style = SKPaintStyle.Stroke,
                    StrokeWidth = 3f
                };
                using var sWaveFill = new SKPaint
                {
                    Color = SKColor.Parse(_theme.Swave).WithAlpha(40),
                    IsAntialias = true,
                    Style = SKPaintStyle.Fill
                };
                canvas.DrawCircle(cx, cy, scaledRadius, sWaveFill);
                canvas.DrawCircle(cx, cy, scaledRadius, sWaveStroke);
            }

            if (_showEpicenter)
            {
                if (!string.IsNullOrEmpty(_theme.EpicenterIcon) && File.Exists(_theme.EpicenterIcon))
                {
                    using var bmp = SKBitmap.Decode(_theme.EpicenterIcon);
                    if (bmp != null)
                        canvas.DrawBitmap(bmp, cx - bmp.Width / 2f, cy - bmp.Height / 2f, new SKSamplingOptions(SKFilterMode.Linear));
                }
                else
                {
                    float s = 10f;
                    using var xBorder = new SKPaint
                    {
                        Color = SKColor.Parse(_theme.EpicenterBorder),
                        IsAntialias = true,
                        Style = SKPaintStyle.Stroke,
                        StrokeWidth = 6.5f,
                        StrokeCap = SKStrokeCap.Round
                    };
                    using var xFill = new SKPaint
                    {
                        Color = SKColor.Parse(_theme.EpicenterFill),
                        IsAntialias = true,
                        Style = SKPaintStyle.Stroke,
                        StrokeWidth = 3.5f,
                        StrokeCap = SKStrokeCap.Round
                    };
                    canvas.DrawLine(cx - s, cy - s, cx + s, cy + s, xBorder);
                    canvas.DrawLine(cx + s, cy - s, cx - s, cy + s, xBorder);
                    canvas.DrawLine(cx - s, cy - s, cx + s, cy + s, xFill);
                    canvas.DrawLine(cx + s, cy - s, cx - s, cy + s, xFill);
                }
            }
        }

        private static int ShindoRank(string s) => s switch
        {
            "1" => 1, "2" => 2, "3" => 3,
            "4" => 4, "5-" => 5, "5+" => 6,
            "6-" => 7, "6+" => 8, "7" => 9,
            _ => 0
        };

        private static (string fill, string border) GetShindoColors(ThemeData t, string shindo) => shindo switch
        {
            "0" => (t.Si0, t.Bsi0), "1" => (t.Si1, t.Bsi1),
            "2" => (t.Si2, t.Bsi2), "3" => (t.Si3, t.Bsi3),
            "4" => (t.Si4, t.Bsi4), "5-" => (t.Si5low, t.Bsi5low),
            "5+" => (t.Si5up, t.Bsi5up), "6-" => (t.Si6low, t.Bsi6low),
            "6+" => (t.Si6up, t.Bsi6up), "7" => (t.Si7, t.Bsi7),
            _ => (t.Si0, t.Bsi0)
        };

        public void Dispose() { }
        public bool HitTest(Point p) => true;
        public bool Equals(ICustomDrawOperation? other) => false;

        private static string? ResolvePolygonKey(
            StationPoint st,
            IDictionary<string, SKPath> paths,
            IReadOnlyDictionary<string, string> prefToGeo)
        {
            if (!string.IsNullOrWhiteSpace(st.Name))
            {
                if (paths.ContainsKey(st.Name))
                    return st.Name;

                foreach (var key in paths.Keys)
                {
                    if (key.Contains(st.Name, StringComparison.OrdinalIgnoreCase) ||
                        st.Name.Contains(key, StringComparison.OrdinalIgnoreCase))
                        return key;
                }
            }

            if (Math.Abs(st.Longitude) > 0.01 || Math.Abs(st.Latitude) > 0.01)
            {
                float x = (float)st.Longitude;
                float y = (float)-st.Latitude;
                foreach (var kv in paths)
                {
                    if (kv.Value.Contains(x, y))
                        return kv.Key;
                }
            }

            if (!string.IsNullOrWhiteSpace(st.Prefecture) &&
                prefToGeo.TryGetValue(st.Prefecture, out var mappedPref) &&
                paths.ContainsKey(mappedPref))
            {
                return mappedPref;
            }

            return null;
        }
    }
}