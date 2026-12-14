using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Net.Http;
using System.Threading.Tasks;
using Newtonsoft.Json.Linq;

namespace csrev;

public static class P2PQuakeService
{
    private static readonly HttpClient _http = new() { Timeout = TimeSpan.FromSeconds(10) };
    private static Dictionary<string, (double lat, double lon)>? _stationCoords;

    static P2PQuakeService()
    {
        _http.DefaultRequestHeaders.UserAgent.ParseAdd("CSREV-EEW/1.0");
    }


    private static void EnsureStationLookup()
    {
        if (_stationCoords != null) return;
        _stationCoords = new Dictionary<string, (double, double)>(StringComparer.OrdinalIgnoreCase);
        if (!File.Exists("assets/stations.json")) return;

        foreach (var s in JArray.Parse(File.ReadAllText("assets/stations.json")))
        {
            string name = s["name"]?.ToString() ?? "";
            double lat = s["lat"]?.Value<double>() ?? 0;
            double lon = s["lon"]?.Value<double>() ?? 0;
            if (!string.IsNullOrEmpty(name))
                _stationCoords[name] = (lat, lon);
        }
    }

    public static async Task<List<EarthquakeEvent>> FetchLatestQuakesAsync(int limit = 5)
    {
        EnsureStationLookup();
        var results = new List<EarthquakeEvent>();
        string url = $"https://api.p2pquake.net/v2/history?codes=551&limit={limit}";
        string json = await _http.GetStringAsync(url);

        foreach (var item in JArray.Parse(json))
        {
            var eq = item["earthquake"];
            if (eq == null) continue;
            string issueType = item["issue"]?["type"]?.ToString() ?? "DetailScale";

            var hypo = eq["hypocenter"];
            string name = hypo?["name"]?.ToString() ?? "Unknown Epicenter";
            double lat = hypo?["latitude"]?.Value<double>() ?? 36.5;
            double lon = hypo?["longitude"]?.Value<double>() ?? 138.0;
            double mag = hypo?["magnitude"]?.Value<double>() ?? 0.0;
            int depthKm = hypo?["depth"]?.Value<int>() ?? -1;
            int maxScale = eq["maxScale"]?.Value<int>() ?? -1;
            string tsuRaw = eq["domesticTsunami"]?.ToString() ?? "None";
            DateTime.TryParse(eq["time"]?.ToString(), out var parsedTime);

            var stations = new List<StationPoint>();
            if (item["points"] is JArray pts)
            {
                foreach (var p in pts)
                {
                    string stName = p["addr"]?.ToString() ?? "";
                    string pref = p["pref"]?.ToString() ?? "";
                    string shindo = ConvertScale(p["scale"]?.Value<int>() ?? -1);

                    double sLat = 0, sLon = 0;
                    if (_stationCoords != null && _stationCoords.TryGetValue(stName, out var c))
                    {
                        sLat = c.lat;
                        sLon = c.lon;
                    }

                    stations.Add(new StationPoint
                    {
                        Name = stName,
                        Prefecture = pref,
                        Latitude = sLat,
                        Longitude = sLon,
                        Shindo = shindo
                    });
                }
            }

            results.Add(new EarthquakeEvent
            {
                Id = item["id"]?.ToString() ?? Guid.NewGuid().ToString(),
                Hypocenter = string.IsNullOrWhiteSpace(name) ? "Unknown Epicenter" : name,
                Latitude = lat == -200 ? 36.5 : lat,
                Longitude = lon == -200 ? 138.0 : lon,
                Magnitude = mag < 0 ? 0.0 : mag,
                Depth = depthKm < 0 ? "Unknown" : (depthKm == 0 ? "Shallow" : $"{depthKm}km"),
                MaxShindo = ConvertScale(maxScale),
                TsunamiLevel = ConvertTsunami(tsuRaw),
                Time = parsedTime == default ? DateTime.Now : parsedTime,
                Stations = stations,
                IssueType = issueType
            });
        }
        return results;
    }

    public static async Task<TsunamiAlert?> FetchLatestTsunamiAsync()
    {
        string json = await _http.GetStringAsync("https://api.p2pquake.net/v2/history?codes=552&limit=1");
        var item = JArray.Parse(json).FirstOrDefault();
        if (item == null)
            return null;

        string issuedAtText = item["issue"]?["time"]?.ToString() ?? item["time"]?.ToString() ?? "";
        DateTime.TryParse(issuedAtText, out var issuedAt);
        var alert = new TsunamiAlert
        {
            Id = item["id"]?.ToString() ?? "",
            IssuedAt = issuedAt,
            Cancelled = item["cancelled"]?.Value<bool>() ?? false
        };

        if (item["areas"] is JArray areas)
        {
            foreach (var area in areas)
            {
                alert.Areas.Add(new TsunamiArea
                {
                    Name = area["name"]?.ToString() ?? "",
                    Grade = area["grade"]?.ToString() ?? "Unknown",
                    Immediate = area["immediate"]?.Value<bool>() ?? false
                });
            }
        }

        return alert;
    }

    public static string ConvertScale(int scale) => scale switch
    {
        10 => "1", 20 => "2", 30 => "3", 40 => "4",
        45 => "5-", 50 => "5+", 55 => "6-", 60 => "6+", 70 => "7",
        _ => "0"
    };

    private static string ConvertTsunami(string raw) => raw switch
    {
        "Checking" => "fct",
        "NonEffective" => "none",
        "Watch" => "adv",
        "Warning" => "wrn",
        "MajorWarning" => "mwrn",
        _ => "none"
    };
}
