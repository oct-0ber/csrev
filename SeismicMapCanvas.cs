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
    public bool ShowWaves { get; set; } = false;
    public bool ShowEpicenter { get; set; } = true;
    public bool ShowKyoshin { get; set; } = false;
    public bool ShowNumberedBadges { get; set; } = false;
    public bool BlinkShindo { get; set; } = true;
    public string BlinkThreshold { get; set; } = "3";
    public string? FontPath { get; set; } = "assets/fonts/GoogleSans-Regular.ttf";
    public List<StationPoint> ActiveStations { get; set; } = new();
    public List<StationPoint> KyoshinDots { get; set; } = new();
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
            string prefName =
                feature.GetProperty("properties").GetProperty("nam").GetString() ?? "";
            var geom = feature.GetProperty("geometry");
            string? type = geom.GetProperty("type").GetString();
            var coords = geom.GetProperty("coordinates");

            if (!_prefecturePaths.TryGetValue(prefName, out var path))
            {
                path = new SKPath();
                _prefecturePaths[prefName] = path;
            }

            if (type == "Polygon")
                AddPolygon(path, coords);
            else if (type == "MultiPolygon")
            {
                foreach (var poly in coords.EnumerateArray()) AddPolygon(path, poly);
            }
        }

        timer.Tick += (_, _) =>
        {
            _blinkPhase += 0.12f;
            if (_blinkPhase > MathF.Tau)
                _blinkPhase -= MathF.Tau;
            if (ShowWaves)
            {
                _waveRadius += 1.5f;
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

            if (cameraMoving || BlinkShindo || ShowWaves)
                InvalidateVisual();
        };
        timer.Start();
    }

    private static void AddPolygon(SKPath targetPath, JsonElement polygon)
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
                    targetPath.MoveTo(lon, lat);
                    isFirst = false;
                }
                else
                {
                    targetPath.LineTo(lon, lat);
                }
            }
            targetPath.Close();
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

    public void FocusOn(double lon, double lat, double zoom = 180.0)
    {
        _targetCenterLon = Math.Clamp(lon, MinLon, MaxLon);
        _targetCenterLat = Math.Clamp(lat, MinLat, MaxLat);
        _targetZoom = Math.Clamp(zoom, MinZoom, MaxZoom);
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
        double lonSpan = Math.Max(maxLon - minLon, 0.3);
        double latSpan = Math.Max(maxLat - minLat, 0.3);
        double availableWidth = Math.Max(Bounds.Width * 0.72, 150.0);
        double availableHeight = Math.Max(Bounds.Height * 0.72, 150.0);
        double fitZoom = Math.Min(availableWidth / lonSpan, availableHeight / (latSpan * 1.23));

        FocusOn(centerLon, centerLat, Math.Clamp(fitZoom, 30.0, 400.0));
    }

    public override void Render(DrawingContext context)
    {
        context.Custom(new MapDrawOperation(
            new Rect(0, 0, Bounds.Width, Bounds.Height), _waveRadius, _prefecturePaths, _centerLat,
            _centerLon, _zoom, _Theme, EpicenterLon, EpicenterLat, ShowWaves, ShowEpicenter, ShowKyoshin,
            ShowNumberedBadges, BlinkShindo, BlinkThreshold, _blinkPhase, ActiveStations, KyoshinDots, FontPath ?? ""));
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
        private readonly bool _showWaves;
        private readonly bool _showEpicenter;
        private readonly bool _showKyoshin;
        private readonly bool _showNumberedBadges;
        private readonly bool _blinkShindo;
        private readonly string _blinkThreshold;
        private readonly float _blinkPhase;
        private readonly string? _fontPath;
        private readonly List<StationPoint> _stations;
        private readonly List<StationPoint> _kyoshinDots;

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
                                double epiLon, double epiLat, bool showWaves, bool showEpicenter, bool showKyoshin,
                                bool showNumberedBadges, bool blinkShindo, string blinkThreshold, float blinkPhase,
                                List<StationPoint> stations, List<StationPoint> kyoshinDots, string fontPath)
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
            _showWaves = showWaves;
            _showEpicenter = showEpicenter;
            _showKyoshin = showKyoshin;
            _showNumberedBadges = showNumberedBadges;
            _blinkShindo = blinkShindo;
            _blinkThreshold = blinkThreshold;
            _blinkPhase = blinkPhase;
            _stations = stations;
            _kyoshinDots = kyoshinDots;
            _fontPath = fontPath;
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
                if (_prefToGeo.TryGetValue(st.Prefecture, out var geoName))
                {
                    if (!prefMaxShindo.TryGetValue(geoName, out var existing) ||
                        ShindoRank(st.Shindo) > ShindoRank(existing))
                        prefMaxShindo[geoName] = st.Shindo;
                }
            }

            bool zoomedIn = _zoom >= 200.0;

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

            if (!zoomedIn && prefMaxShindo.Count > 0 && _showNumberedBadges)
            {
                using var labelFont = new SKFont(typeface, 16f);
                using var labelTextPaint = new SKPaint
                {
                    Color = SKColor.Parse(_theme.Text),
                    IsAntialias = true
                };

                foreach (var kv in prefMaxShindo)
                {
                    if (!_prefPaths.TryGetValue(kv.Key, out var path))
                        continue;

                    SKRect pathBounds = path.Bounds;
                    SKPoint center = LatLonToScreen(pathBounds.MidX, -pathBounds.MidY);
                    if (!IsOnScreen(center, 32f))
                        continue;

                    var (fillHex, borderHex) = GetShindoColors(_theme, kv.Value);
                    var badge = new SKRoundRect(
                        new SKRect(center.X - 12f, center.Y - 12f, center.X + 12f, center.Y + 12f), 3f);

                    using var badgeFill = new SKPaint
                    {
                        Color = SKColor.Parse(fillHex),
                        Style = SKPaintStyle.Fill,
                        IsAntialias = true
                    };
                    using var badgeBorder = new SKPaint
                    {
                        Color = SKColor.Parse(borderHex),
                        Style = SKPaintStyle.Stroke,
                        StrokeWidth = 1.5f,
                        IsAntialias = true
                    };

                    canvas.DrawRoundRect(badge, badgeFill);
                    canvas.DrawRoundRect(badge, badgeBorder);
                    canvas.DrawText(kv.Value, center.X, center.Y + 5.5f,
                        SKTextAlign.Center, labelFont, labelTextPaint);
                }
            }

            if (_showKyoshin)
            {
                using var kmoniPaint = new SKPaint { Style = SKPaintStyle.Fill, IsAntialias = true };
                foreach (var kd in _kyoshinDots)
                {
                    SKPoint pt = LatLonToScreen(kd.Longitude, kd.Latitude);
                    if (!IsOnScreen(pt, 24f))
                        continue;

                    // Normal colors when calm (Shindo "0"); Shindo palette colors when active
                    kmoniPaint.Color = kd.Shindo == "0"
                        ? SKColor.Parse(kd.RawHex)
                        : SKColor.Parse(GetShindoColors(_theme, kd.Shindo).fill);
                    canvas.DrawCircle(pt.X, pt.Y, kd.Shindo == "0" ? 4f : 8f, kmoniPaint);

                    if (_blinkShindo && ShindoRank(kd.Shindo) >= ShindoRank(_blinkThreshold))
                    {
                        float pulse = 10f + (float)((Math.Sin(_blinkPhase) + 1f) * 5f);
                        using var ring = new SKPaint
                        {
                            Color = kmoniPaint.Color.WithAlpha((byte)(120 + (Math.Sin(_blinkPhase) + 1f) * 55)),
                            Style = SKPaintStyle.Stroke,
                            StrokeWidth = 2f,
                            IsAntialias = true
                        };
                        canvas.DrawCircle(pt.X, pt.Y, pulse, ring);
                    }
                }
            }

            // Show numbered badges when zoomed in OR when there is an active EEW / detection
            if (zoomedIn || _showNumberedBadges)
            {
                using var textPaint = new SKPaint
                {
                    Color = SKColor.Parse(_theme.Text),
                    IsAntialias = true
                };
                using var skFont = new SKFont(typeface, 12f);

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
                    canvas.DrawText(st.Shindo, pt.X, pt.Y + 4.2f, SKTextAlign.Center, skFont, textPaint);


                    if (_blinkShindo && ShindoRank(st.Shindo) >= ShindoRank(_blinkThreshold))
                    {
                        var blinkCol = GetBlinkColor(st.Shindo);
                        float pulse = 11f + (float)((Math.Sin(_blinkPhase) + 1f) * 5f);
                        using var ring = new SKPaint
                        {
                            Color = blinkCol.WithAlpha((byte)(130 + (Math.Sin(_blinkPhase) + 1f) * 65)),
                            Style = SKPaintStyle.Stroke,
                            StrokeWidth = 2.2f,
                            IsAntialias = true
                        };
                    canvas.DrawCircle(pt.X, pt.Y, pulse, ring);
                    }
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
                        canvas.DrawBitmap(bmp, cx - bmp.Width / 2f, cy - bmp.Height / 2f);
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

        private static SKColor GetBlinkColor(string shindo) => shindo switch
        {
            "6+" or "7" => SKColor.Parse("#A855F7"),              // Purple
            "5-" or "5+" or "6-" => SKColor.Parse("#EF4444"),     // Red
            "2" or "3" or "4" => SKColor.Parse("#EAB308"),        // Yellow
            _ => SKColor.Parse("#22C55E")                         // Green (0 - 1)
        };

        public void Dispose() { }
        public bool HitTest(Point p) => true;
        public bool Equals(ICustomDrawOperation? other) => false;
    }
}