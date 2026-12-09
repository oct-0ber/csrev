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

            if (cx >= 0 && cy >= 0 && lat != 0)
            _kmoniStations.Add((name, pref, lat, lon, cx + ox, cy + oy));
}

    }

    public static async Task<(List<StationPoint> dots, List<string> shakingPrefs)> FetchRealtimeAsync()
    {
        EnsureStationsLoaded();
        
        var dots = new List<StationPoint>();
        var shakingPrefs = new HashSet<string>();

        if (_kmoniStations == null || _kmoniStations.Count == 0)
            return (dots, new List<string>());

        // Kyoshin Monitor uses JST (UTC+9) with a ~2 second publishing delay
        DateTime jst = DateTime.UtcNow.AddHours(9).AddSeconds(-2);
        string dateDir = jst.ToString("yyyyMMdd");
        string stamp = jst.ToString("yyyyMMddHHmmss");
        string url = $"http://www.kmoni.bosai.go.jp/data/map_img/RealTimeImg/jma_s/{dateDir}/{stamp}.jma_s.gif";

        byte[] bytes = await _http.GetByteArrayAsync(url);
        using var bmp = SKBitmap.Decode(bytes);
        // Console.WriteLine($"[Kmoni] Downloaded {bytes.Length} bytes, bmp={bmp?.Width}x{bmp?.Height}");
        if (bmp == null) return (dots, new List<string>());

        foreach (var st in _kmoniStations)
        {

            
            if (st.x >= bmp.Width || st.y >= bmp.Height) continue;
            SKColor c = GetStationPixel(bmp, st.x, st.y);
            if (c.Alpha < 200) continue;


            string shindo = ColorToShindo(c);
            dots.Add(new StationPoint
            {
                Name = st.name,
                Prefecture = st.pref,
                Latitude = st.lat,
                Longitude = st.lon,
                Shindo = shindo,
                RawHex = $"#{c.Red:X2}{c.Green:X2}{c.Blue:X2}"
            });

            // Flag prefectures with Shindo >= 1
            if (shindo != "0")
                shakingPrefs.Add(st.pref);
        }

        return (dots, shakingPrefs.ToList());}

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


    // Approximate JMA Kyoshin Monitor RGB palette classification
        private static string ColorToShindo(SKColor c)
        {
         // Calm blue through cyan-teal (Shindo < 1)
         if (c.Blue > 110 && c.Red < 90) return "0";
         // Bright lime/chartreuse green = Shindo 1
          if (c.Green > 170 && c.Red >= 80 && c.Red < 185 && c.Blue < 110) return "1";
         // Yellow-green / Yellow = Shindo 2-3
         if (c.Red >= 185 && c.Green > 165 && c.Blue < 80) return c.Green > 215 ? "2" : "3";
         // Orange = Shindo 4
         if (c.Red > 200 && c.Green >= 85 && c.Green <= 165 && c.Blue < 60) return "4";
          // Red = Shindo 5- / 5+
         if (c.Red > 170 && c.Green < 85 && c.Blue < 85) return "5-";
          // Magenta / Purple = Shindo 6- / 6+ / 7
         if (c.Red > 130 && c.Blue > 90) return "6-";
         return "0";
}

}

