using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Net.Http;
using System.Threading.Tasks;
using Newtonsoft.Json.Linq;
using SkiaSharp;

namespace csrev;

public static class KyoshinService
{
    private static readonly HttpClient _http = new() { Timeout = TimeSpan.FromSeconds(5) };
    private static List<(string name, string pref, double lat, double lon, int x, int y)>? _kmoniStations;

    static KyoshinService()
    {
        _http.DefaultRequestHeaders.UserAgent.ParseAdd("CSREV-EEW/1.0");
    }

    private static string? ResolveStationsPath()
    {
        string rel = "assets/kmoni_stations.json";
        if (File.Exists(rel))
            return rel;

        string baseCandidate = Path.Combine(AppContext.BaseDirectory, rel);
        return File.Exists(baseCandidate) ? baseCandidate : null;
    }

    private static JObject? AsObject(JToken? token, string key) =>
        token is JObject parent && parent[key] is JObject child ? child : null;

    private static void EnsureStationsLoaded()
    {
        if (_kmoniStations != null) return;
        _kmoniStations = new List<(string name, string pref, double lat, double lon, int x, int y)>();

        string? path = ResolveStationsPath();
        if (path == null) return;

        try
        {
            var root = JToken.Parse(File.ReadAllText(path));
            if (root is not JArray arr) return;

            foreach (var s in arr)
            {
                if (s is not JObject obj) continue;
                if (obj["is_suspended"]?.Type == JTokenType.Boolean && obj["is_suspended"]!.Value<bool>()) continue;

                string name = obj["name"]?.Type == JTokenType.Null ? "" : (obj["name"]?.ToString() ?? "");
                string pref = obj["region"]?.Type == JTokenType.Null ? "" : (obj["region"]?.ToString() ?? "");

                var locObj = AsObject(obj, "location");
                double lat = locObj?["latitude"]?.Type is JTokenType.Float or JTokenType.Integer ? locObj["latitude"]!.Value<double>() : 0;
                double lon = locObj?["longitude"]?.Type is JTokenType.Float or JTokenType.Integer ? locObj["longitude"]!.Value<double>() : 0;

                if (double.IsNaN(lat) || double.IsInfinity(lat) ||
                    double.IsNaN(lon) || double.IsInfinity(lon) ||
                    lat == 0 || lon == 0)
                    continue;

                var pointObj = AsObject(obj, "point");
                var centerObj = AsObject(pointObj, "center_point");
                var offsetObj = AsObject(pointObj, "offset");

                int? cx = centerObj?["x"]?.Type == JTokenType.Integer ? centerObj["x"]!.Value<int>() : null;
                int? cy = centerObj?["y"]?.Type == JTokenType.Integer ? centerObj["y"]!.Value<int>() : null;
                int ox = offsetObj?["x"]?.Type == JTokenType.Integer ? offsetObj["x"]!.Value<int>() : 0;
                int oy = offsetObj?["y"]?.Type == JTokenType.Integer ? offsetObj["y"]!.Value<int>() : 0;

                int px = cx is >= 0 && cy is >= 0 ? cx.Value + ox : -1;
                int py = cx is >= 0 && cy is >= 0 ? cy.Value + oy : -1;

                _kmoniStations.Add((name, pref, lat, lon, px, py));
            }
        }
        catch (Exception ex)
        {
            Console.WriteLine($"[Kmoni] Failed to load stations: {ex.Message}");
        }
    }

    public static async Task<(List<StationPoint> dots, List<string> shakingPrefs)> FetchRealtimeAsync()
    {
        EnsureStationsLoaded();

        var dots = new List<StationPoint>();
        var shakingPrefs = new HashSet<string>();

        if (_kmoniStations == null || _kmoniStations.Count == 0)
            return (dots, new List<string>());

        byte[]? bytes = null;
        string lastUrl = "";
        for (int lagSeconds = 2; lagSeconds <= 5; lagSeconds++)
        {
            DateTime jst = DateTime.UtcNow.AddHours(9).AddSeconds(-lagSeconds);
            string dateDir = jst.ToString("yyyyMMdd");
            string stamp = jst.ToString("yyyyMMddHHmmss");
            lastUrl = $"http://www.kmoni.bosai.go.jp/data/map_img/RealTimeImg/jma_s/{dateDir}/{stamp}.jma_s.gif";

            try
            {
                bytes = await _http.GetByteArrayAsync(lastUrl);
                if (bytes.Length > 100) break;
            }
            catch (Exception ex)
            {
                if (lagSeconds == 5)
                    Console.WriteLine($"[Kmoni] Fetch failed ({lastUrl}): {ex.Message}");
            }
        }

        if (bytes == null || bytes.Length <= 100)
            return (dots, new List<string>());

        SKBitmap? bmp = null;
        try
        {
            bmp = SKBitmap.Decode(bytes);
        }
        catch (Exception ex)
        {
            Console.WriteLine($"[Kmoni] Bitmap decode threw ({lastUrl}): {ex.Message}");
            return (dots, new List<string>());
        }

        if (bmp == null || bmp.Width <= 0 || bmp.Height <= 0)
        {
            bmp?.Dispose();
            Console.WriteLine($"[Kmoni] Invalid bitmap ({bytes.Length} bytes) from {lastUrl}");
            return (dots, new List<string>());
        }

        using (bmp)
        {
            foreach (var st in _kmoniStations)
            {
                try
                {
                    bool inBounds = st.x >= 0 && st.y >= 0 && st.x < bmp.Width && st.y < bmp.Height;
                    string shindo = inBounds ? SampleStationShindo(bmp, st.x, st.y) : "0";
                    SKColor c = inBounds ? GetStationPixel(bmp, st.x, st.y) : SKColors.Transparent;
                    string normPref = NormalizePrefecture(st.pref);

                    dots.Add(new StationPoint
                    {
                        Name = st.name,
                        Prefecture = normPref,
                        Latitude = st.lat,
                        Longitude = st.lon,
                        Shindo = shindo,
                        RawHex = c.Alpha >= 200 ? $"#{c.Red:X2}{c.Green:X2}{c.Blue:X2}" : "#2563EB"
                    });

                    if (shindo != "0" && !string.IsNullOrWhiteSpace(normPref))
                        shakingPrefs.Add(normPref);
                }
                catch (Exception ex)
                {
                    Console.WriteLine($"[Kmoni] Skipped station '{st.name}' ({st.x},{st.y}): {ex.Message}");
                }
            }

            return (dots, shakingPrefs.ToList());
        }
    }

    private static string NormalizePrefecture(string pref)
    {
        pref = pref.Trim();
        if (string.IsNullOrEmpty(pref)) return "";
        if (pref is "北海道" or "東京都" or "大阪府" or "京都府") return pref;
        if (pref.EndsWith("県") || pref.EndsWith("都") || pref.EndsWith("府") || pref.EndsWith("道"))
            return pref;
        return pref + "県";
    }

    private static SKColor SafeGetPixel(SKBitmap bmp, int px, int py)
    {
        if (px < 0 || py < 0 || px >= bmp.Width || py >= bmp.Height)
            return SKColors.Transparent;

        try
        {
            return bmp.GetPixel(px, py);
        }
        catch
        {
            return SKColors.Transparent;
        }
    }

    private static SKColor GetStationPixel(SKBitmap bmp, int x, int y)
    {
        int[] dx = { 0, 1, -1, 0, 0 };
        int[] dy = { 0, 0, 0, 1, -1 };
        for (int i = 0; i < 5; i++)
        {
            SKColor c = SafeGetPixel(bmp, x + dx[i], y + dy[i]);
            if (c.Alpha >= 200) return c;
        }
        return SKColors.Transparent;
    }

    private static string SampleStationShindo(SKBitmap bmp, int x, int y)
    {
        int[] dx = { 0, 1, -1, 0, 0 };
        int[] dy = { 0, 0, 0, 1, -1 };
        var hits = new List<string>();

        for (int i = 0; i < 5; i++)
        {
            SKColor c = SafeGetPixel(bmp, x + dx[i], y + dy[i]);
            if (c.Alpha < 200) continue;

            string s = ColorToShindo(c);
            if (s != "0") hits.Add(s);
        }

        // Accept 1+ matching pixel on the 5-point cross so narrow 1-2px Shindo 1 markers aren't dropped
        if (hits.Count < 1) return "0";
        return hits.OrderByDescending(ShindoRank).First();
    }

    private static int ShindoRank(string s) => s switch
    {
        "1" => 1, "2" => 2, "3" => 3,
        "4" => 4, "5-" => 5, "5+" => 6,
        "6-" => 7, "6+" => 8, "7" => 9,
        _ => 0
    };

    private static string ColorToShindo(SKColor c)
    {
        if (c.Blue >= 95 && c.Red < 110) return "0";
        if (c.Green >= 195 && (c.Green - c.Red) >= 55 && c.Blue <= 60) return "1";
        if (c.Red >= 190 && c.Green >= 175 && c.Blue <= 65)
            return c.Green >= 215 ? "2" : "3";
        if (c.Red >= 210 && c.Green >= 90 && c.Green < 165 && c.Blue <= 65)
            return "4";
        if (c.Red >= 190 && c.Green <= 65 && c.Blue <= 65)
            return c.Red >= 225 ? "5+" : "5-";
        if (c.Red >= 140 && c.Blue >= 100)
            return c.Blue >= 175 ? "7" : "6-";

        return "0";
    }
}