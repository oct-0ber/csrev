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

    private static void EnsureStationsLoaded()
    {
        if (_kmoniStations != null) return;
        _kmoniStations = new();
        if (!File.Exists("assets/kmoni_stations.json")) return;

        foreach (var s in JArray.Parse(File.ReadAllText("assets/kmoni_stations.json")))
        {
            if (s["is_suspended"]?.Value<bool>() == true) continue;

            string name = s["name"]?.ToString() ?? "";
            string pref = s["region"]?.ToString() ?? "";
            double lat = s["location"]?["latitude"]?.Value<double>() ?? 0;
            double lon = s["location"]?["longitude"]?.Value<double>() ?? 0;
            int cx = s["point"]?["center_point"]?["x"]?.Value<int>() ?? -1;
            int cy = s["point"]?["center_point"]?["y"]?.Value<int>() ?? -1;
            int ox = s["point"]?["offset"]?["x"]?.Value<int>() ?? 0;
            int oy = s["point"]?["offset"]?["y"]?.Value<int>() ?? 0;

            if (lat != 0 && lon != 0)
                _kmoniStations.Add((name, pref, lat, lon,
                    cx >= 0 && cy >= 0 ? cx + ox : -1,
                    cx >= 0 && cy >= 0 ? cy + oy : -1));
        }
    }

    public static async Task<(List<StationPoint> dots, List<string> shakingPrefs)> FetchRealtimeAsync()
    {
        EnsureStationsLoaded();

        var dots = new List<StationPoint>();
        var shakingPrefs = new HashSet<string>();

        if (_kmoniStations == null || _kmoniStations.Count == 0)
            return (dots, new List<string>());

        // Kyoshin Monitor uses JST (UTC+9) with a ~4-6 second publishing delay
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

        if (bytes == null || bytes.Length == 0)
            return (dots, new List<string>());

        using var bmp = SKBitmap.Decode(bytes);
        if (bmp == null)
        {
            Console.WriteLine($"[Kmoni] Failed to decode bitmap ({bytes.Length} bytes) from {lastUrl}");
            return (dots, new List<string>());
        }

        foreach (var st in _kmoniStations)
        {
            string shindo = st.x >= 0 && st.y >= 0 && st.x < bmp.Width && st.y < bmp.Height
                ? SampleStationShindo(bmp, st.x, st.y)
                : "0";

            SKColor c = st.x >= 0 && st.y >= 0 && st.x < bmp.Width && st.y < bmp.Height
                ? GetStationPixel(bmp, st.x, st.y)
                : SKColors.Transparent;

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

        return (dots, shakingPrefs.ToList());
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

    private static SKColor GetStationPixel(SKBitmap bmp, int x, int y)
    {
        int[] dx = { 0, 1, -1, 0, 0 };
        int[] dy = { 0, 0, 0, 1, -1 };
        for (int i = 0; i < 5; i++)
        {
            int px = x + dx[i], py = y + dy[i];
            if (px >= 0 && py >= 0 && px < bmp.Width && py < bmp.Height)
            {
                SKColor c = bmp.GetPixel(px, py);
                if (c.Alpha >= 200) return c;
            }
        }
        return SKColors.Transparent;
    }

    // Requires at least 2 nearby pixels to report >= 1 so 1px GIF noise doesn't cause false ghosts
    private static string SampleStationShindo(SKBitmap bmp, int x, int y)
    {
        int[] dx = { 0, 1, -1, 0, 0 };
        int[] dy = { 0, 0, 0, 1, -1 };
        var hits = new List<string>();

        for (int i = 0; i < 5; i++)
        {
            int px = x + dx[i], py = y + dy[i];
            if (px < 0 || py < 0 || px >= bmp.Width || py >= bmp.Height) continue;
            SKColor c = bmp.GetPixel(px, py);
            if (c.Alpha < 200) continue;

            string s = ColorToShindo(c);
            if (s != "0") hits.Add(s);
        }

        if (hits.Count < 2) return "0";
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
        // Calm blue / cyan
        if (c.Blue > 115 && c.Red < 95) return "0";
        // Shindo 1: green / lime with low blue
        if (c.Green >= 185 && c.Red >= 90 && c.Red < 185 && c.Blue < 70) return "1";
        // Shindo 2 - 3: yellow-green / yellow
        if (c.Red >= 185 && c.Green >= 170 && c.Blue < 70)
            return c.Green >= 215 ? "2" : "3";
        // Shindo 4: orange
        if (c.Red >= 205 && c.Green >= 90 && c.Green < 170 && c.Blue < 60)
            return "4";
        // Shindo 5- / 5+: red
        if (c.Red >= 180 && c.Green < 75 && c.Blue < 75)
            return c.Red >= 225 ? "5+" : "5-";
        // Shindo 6- / 6+ / 7: magenta / purple
        if (c.Red >= 135 && c.Blue >= 95)
            return c.Blue >= 175 ? "7" : "6-";

        return "0";
    }
}