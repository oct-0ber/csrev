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

public class SeismicMapCanvas : Control {
    private float _waveRadius = 0f;
    private double _centerLon = 138.0;
    private double _centerLat = 36.5;
    private double _zoom = 38.0;
    private Point? _lastMousePos;
    public ThemeData _Theme {get; set;} = new ThemeData();
    public double EpicenterLon {get; set;} = 137.2;
    public double EpicenterLat {get; set;} = 37.5;
    public bool ShowWaves {get; set;} = false;
    public bool ShowKyoshin {get; set;} = false;
    public string? FontPath {get; set;} = "assets/fonts/GoogleSans-Regular.ttf";
    public List<StationPoint> ActiveStations {get; set;} = new();
    public List<StationPoint> KyoshinDots {get; set;} = new();
    private readonly Dictionary<string, SKPath> _prefecturePaths = new();

    private static readonly Dictionary<string, string> _prefToGeo =
        new() { ["北海道"] = "Hokkai Do",     ["青森県"] = "Aomori Ken",
                ["岩手県"] = "Iwate Ken",     ["宮城県"] = "Miyagi Ken",
                ["秋田県"] = "Akita Ken",     ["山形県"] = "Yamagata Ken",
                ["福島県"] = "Fukushima Ken", ["茨城県"] = "Ibaraki Ken",
                ["栃木県"] = "Tochigi Ken",   ["群馬県"] = "Gunma Ken",
                ["埼玉県"] = "Saitama Ken",   ["千葉県"] = "Chiba Ken",
                ["東京都"] = "Tokyo To",      ["神奈川県"] = "Kanagawa Ken",
                ["新潟県"] = "Niigata Ken",   ["富山県"] = "Toyama Ken",
                ["石川県"] = "Ishikawa Ken",  ["福井県"] = "Fukui Ken",
                ["山梨県"] = "Yamanashi Ken", ["長野県"] = "Nagano Ken",
                ["岐阜県"] = "Gifu Ken",      ["静岡県"] = "Shizuoka Ken",
                ["愛知県"] = "Aichi Ken",     ["三重県"] = "Mie Ken",
                ["滋賀県"] = "Shiga Ken",     ["京都府"] = "Kyoto Fu",
                ["大阪府"] = "Osaka Fu",      ["兵庫県"] = "Hyogo Ken",
                ["奈良県"] = "Nara Ken",      ["和歌山県"] = "Wakayama Ken",
                ["鳥取県"] = "Tottori Ken",   ["島根県"] = "Shimane Ken",
                ["岡山県"] = "Okayama Ken",   ["広島県"] = "Hiroshima Ken",
                ["山口県"] = "Yamaguchi Ken", ["徳島県"] = "Tokushima Ken",
                ["香川県"] = "Kagawa Ken",    ["愛媛県"] = "Ehime Ken",
                ["高知県"] = "Kochi Ken",     ["福岡県"] = "Fukuoka Ken",
                ["佐賀県"] = "Saga Ken",      ["長崎県"] = "Nagasaki Ken",
                ["熊本県"] = "Kumamoto Ken",  ["大分県"] = "Oita Ken",
                ["宮崎県"] = "Miyazaki Ken",  ["鹿児島県"] = "Kagoshima Ken",
                ["沖縄県"] = "Okinawa Ken" };

    public SeismicMapCanvas() {
        var timer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(16) };

        string text = File.ReadAllText("assets/japan.geojson");
        using JsonDocument doc = JsonDocument.Parse(text);
        foreach (var feature in doc.RootElement.GetProperty("features").EnumerateArray()) {
            string prefName =
                feature.GetProperty("properties").GetProperty("nam").GetString() ?? "";
            var geom = feature.GetProperty("geometry");
            string? type = geom.GetProperty("type").GetString();
            var coords = geom.GetProperty("coordinates");

            if (!_prefecturePaths.TryGetValue(prefName, out var path)) {
                path = new SKPath();
                _prefecturePaths[prefName] = path;
            }

            if (type == "Polygon")
                AddPolygon(path, coords);
            else if (type == "MultiPolygon") {
                foreach (var poly in coords.EnumerateArray()) AddPolygon(path, poly);
            }
        }

        timer.Tick += (_, _) => {
            if (ShowWaves) {
                _waveRadius += 1.5f;
                if (_waveRadius > 250f)
                    _waveRadius = 0f;
                InvalidateVisual();
            }
        };
        timer.Start();
    }

    private static void AddPolygon(SKPath targetPath, JsonElement polygon) {
        foreach (var ring in polygon.EnumerateArray()) {
            bool isFirst = true;
            foreach (var pt in ring.EnumerateArray()) {
                float lon = pt[0].GetSingle();
                float lat = -pt[1].GetSingle();

                if (isFirst) {
                    targetPath.MoveTo(lon, lat);
                    isFirst = false;
                } else {
                    targetPath.LineTo(lon, lat);
                }
            }
            targetPath.Close();
        }
    }

    protected override void OnPointerWheelChanged(PointerWheelEventArgs e) {
        _zoom *= e.Delta.Y > 0 ? 1.15 : 0.87;
        _zoom = Math.Clamp(_zoom, 10.0, 500.0);
        InvalidateVisual();
    }

    protected override void OnPointerPressed(PointerPressedEventArgs e) => _lastMousePos =
        e.GetPosition(this);
    protected override void OnPointerReleased(PointerReleasedEventArgs e) => _lastMousePos = null;

    protected override void OnPointerMoved(PointerEventArgs e) {
        if (_lastMousePos is not {} last)
            return;
        var current = e.GetPosition(this);
        _centerLon -= (current.X - last.X) / _zoom;
        _centerLat += (current.Y - last.Y) / (_zoom * 1.23);
        _lastMousePos = current;
        InvalidateVisual();
    }

    public void ZoomBy(double factor) {
        _zoom = Math.Clamp(_zoom * factor, 10.0, 750.0);
        InvalidateVisual();
    }

    public void ResetView() {
        _centerLon = 138.0;
        _centerLat = 36.5;
        _zoom = 38.0;
        InvalidateVisual();
    }

    public void FocusOn(double lon, double lat, double zoom = 180.0) {
        _centerLon = lon;
        _centerLat = lat;
        _zoom = zoom;
        InvalidateVisual();
    }

    public override void Render(DrawingContext context) {
        context.Custom(new MapDrawOperation(
            new Rect(0, 0, Bounds.Width, Bounds.Height), _waveRadius, _prefecturePaths, _centerLat,
            _centerLon, _zoom, _Theme, EpicenterLon, EpicenterLat, ShowWaves, ShowKyoshin, ActiveStations, KyoshinDots, FontPath));
    }

    private class MapDrawOperation : ICustomDrawOperation {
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
        private readonly bool _showKyoshin;
        private readonly string? _fontPath;
        private readonly List<StationPoint> _stations;
        private readonly List<StationPoint> _kyoshinDots;

        public MapDrawOperation(Rect bounds, float radius, Dictionary<string, SKPath> prefPaths,
                                double centerLat, double centerLon, double zoom, ThemeData theme,
                                double epiLon, double epiLat, bool showWaves, bool showKyoshin,
                                List<StationPoint> stations, List<StationPoint> kyoshinDots, string fontPath) {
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
            _showKyoshin = showKyoshin;
            _stations = stations;
            _kyoshinDots = kyoshinDots;
            _fontPath = fontPath;
        }

        public void Render(ImmediateDrawingContext context) {
            var leaseFeature = context.TryGetFeature<ISkiaSharpApiLeaseFeature>();
            if (leaseFeature == null)
                return;

            using var lease = leaseFeature.Lease();
            SKCanvas canvas = lease.SkCanvas;

            canvas.Clear(SKColor.Parse(_theme.Ocean));

            // Compute highest Shindo per GeoJSON prefecture name
            var prefMaxShindo = new Dictionary<string, string>();
            foreach (var st in _stations) {
                if (_prefToGeo.TryGetValue(st.Prefecture, out var geoName)) {
                if (!_prefPaths.ContainsKey(geoName))
                Console.WriteLine($"Missing GeoJSON key: {geoName}");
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

            using var landPaint = new SKPaint { Color = SKColor.Parse(_theme.Land),
                                                Style = SKPaintStyle.Fill, IsAntialias = true };
            using var borderPaint =
                new SKPaint { Color = SKColor.Parse(_theme.Border), Style = SKPaintStyle.Stroke,
                              StrokeWidth = 1f / (float)_zoom, IsAntialias = true };

            // 1. Base land fill for all prefectures
            foreach (var kv in _prefPaths) canvas.DrawPath(kv.Value, landPaint);

            // 2. Shindo zone fills (solid when zoomed out, subtle tint when zoomed in to stations)
            foreach (var kv in prefMaxShindo) {
                if (_prefPaths.TryGetValue(kv.Key, out var path)) {
                    var (fillHex, _) = GetShindoColors(_theme, kv.Value);
                    var color = SKColor.Parse(fillHex);
                    if (zoomedIn)
                        color = color.WithAlpha(75);

                    using var zonePaint = new SKPaint { Color = color, Style = SKPaintStyle.Fill,
                                                        IsAntialias = true };
                    canvas.DrawPath(path, zonePaint);
                }
            }

            // 3. Prefecture borders on top of fills
            foreach (var kv in _prefPaths) canvas.DrawPath(kv.Value, borderPaint);

            canvas.Restore();

            SKPoint LatLonToScreen(double lon, double lat) {
                float x = (float)(Bounds.Width / 2.0 + (lon - _centerLon) * _zoom);
                float y = (float)(Bounds.Height / 2.0 - (lat - _centerLat) * (_zoom * 1.23));
                return new SKPoint(x, y);
            }

            if (_showKyoshin)
            {
                using var kmoniPaint = new SKPaint { Style = SKPaintStyle.Fill, IsAntialias = true };
                foreach (var kd in _kyoshinDots)
                {
                    SKPoint pt = LatLonToScreen(kd.Longitude, kd.Latitude);
                    kmoniPaint.Color = kd.Shindo == "0"
                    ? SKColor.Parse(kd.RawHex)
                    : SKColor.Parse(GetShindoColors(_theme, kd.Shindo).fill);
                    canvas.DrawCircle(pt.X, pt.Y, kd.Shindo == "0" ? 4f : 8f, kmoniPaint);
                }
            }


            // 4. Numbered Station Circles when zoomed in (_zoom >= 200)
        if (zoomedIn)
        {
            using var textPaint = new SKPaint
            {
                Color = SKColor.Parse(_theme.Text),
                IsAntialias = true
            };

            using var typeface = (!string.IsNullOrEmpty(_fontPath) && File.Exists(_fontPath))
                ? SKTypeface.FromFile(_fontPath)
                : SKTypeface.FromFamilyName("Arial", SKFontStyle.Bold);
            using var skFont = new SKFont(typeface, 12f);

            foreach (var st in _stations.OrderBy(s => ShindoRank(s.Shindo)))
            {
                if (st.Latitude == 0 && st.Longitude == 0) continue;
                SKPoint pt = LatLonToScreen(st.Longitude, st.Latitude);
                var (fillHex, borderHex) = GetShindoColors(_theme, st.Shindo);

                using var stFill = new SKPaint { Color = SKColor.Parse(fillHex), Style = SKPaintStyle.Fill, IsAntialias = true };
                using var stBorder = new SKPaint { Color = SKColor.Parse(borderHex), Style = SKPaintStyle.Stroke, StrokeWidth = 1.5f, IsAntialias = true };

                canvas.DrawCircle(pt.X, pt.Y, 10f, stFill);
                canvas.DrawCircle(pt.X, pt.Y, 10f, stBorder);
                canvas.DrawText(st.Shindo, pt.X, pt.Y + 4.2f, SKTextAlign.Center, skFont, textPaint);
            }
        }

            // 5. Active EEW P/S Waves
            SKPoint epi = LatLonToScreen(_epiLon, _epiLat);
            float cx = epi.X;
            float cy = epi.Y;
            if (_showWaves) {
                float scaledRadius = _radius * (float)(_zoom / 38.0);
                using var pWavePaint =
                    new SKPaint { Color = SKColor.Parse(_theme.Pwave), IsAntialias = true,
                                  Style = SKPaintStyle.Stroke, StrokeWidth = 2f };
                canvas.DrawCircle(cx, cy, scaledRadius * 1.7f, pWavePaint);
                using var sWaveStroke =
                    new SKPaint { Color = SKColor.Parse(_theme.Swave), IsAntialias = true,
                                  Style = SKPaintStyle.Stroke, StrokeWidth = 3f };
                using var sWaveFill =
                    new SKPaint { Color = SKColor.Parse(_theme.Swave).WithAlpha(40),
                                  IsAntialias = true, Style = SKPaintStyle.Fill };
                canvas.DrawCircle(cx, cy, scaledRadius, sWaveFill);
                canvas.DrawCircle(cx, cy, scaledRadius, sWaveStroke);
            }
            // 6. Outlined 'X' Epicenter Marker
            if (!string.IsNullOrEmpty(_theme.EpicenterIcon) && File.Exists(_theme.EpicenterIcon)) {
                using var bmp = SKBitmap.Decode(_theme.EpicenterIcon);
                if (bmp != null)
                    canvas.DrawBitmap(bmp, cx - bmp.Width / 2f, cy - bmp.Height / 2f);
            } else {
                float s = 10f;
                using var xBorder =
                    new SKPaint { Color = SKColor.Parse(_theme.EpicenterBorder), IsAntialias = true,
                                  Style = SKPaintStyle.Stroke, StrokeWidth = 6.5f,
                                  StrokeCap = SKStrokeCap.Round };
                using var xFill = new SKPaint { Color = SKColor.Parse(_theme.EpicenterFill),
                                                IsAntialias = true, Style = SKPaintStyle.Stroke,
                                                StrokeWidth = 3.5f, StrokeCap = SKStrokeCap.Round };
                canvas.DrawLine(cx - s, cy - s, cx + s, cy + s, xBorder);
                canvas.DrawLine(cx + s, cy - s, cx - s, cy + s, xBorder);
                canvas.DrawLine(cx - s, cy - s, cx + s, cy + s, xFill);
                canvas.DrawLine(cx + s, cy - s, cx - s, cy + s, xFill);
            }
        }
        private static int ShindoRank(string s) => s switch { "1" => 1,  "2" => 2,  "3" => 3,
                                                              "4" => 4,  "5-" => 5, "5+" => 6,
                                                              "6-" => 7, "6+" => 8, "7" => 9,
                                                              _ => 0 };
        private static (string fill, string border)
            GetShindoColors(ThemeData t, string shindo) => shindo switch {
                "0" => (t.Si0, t.Bsi0),      "1" => (t.Si1, t.Bsi1),
                "2" => (t.Si2, t.Bsi2),      "3" => (t.Si3, t.Bsi3),
                "4" => (t.Si4, t.Bsi4),      "5-" => (t.Si5low, t.Bsi5low),
                "5+" => (t.Si5up, t.Bsi5up), "6-" => (t.Si6low, t.Bsi6low),
                "6+" => (t.Si6up, t.Bsi6up), "7" => (t.Si7, t.Bsi7),
                _ => (t.Si0, t.Bsi0)
            };
        public void Dispose() {}
        public bool HitTest(Point p) => true;
        public bool Equals(ICustomDrawOperation? other) => false;
    }
}