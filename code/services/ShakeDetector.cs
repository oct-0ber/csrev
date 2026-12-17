using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;

namespace csrev;

public sealed record ShakeClusterResult(
    bool IsShaking,
    string MaxShindo,
    double CenterLon,
    double CenterLat,
    List<string> Prefectures,
    int StationCount,
    List<StationPoint> ClusterStations
);

public sealed record PlumZone(
    double CenterLat,
    double CenterLon,
    double RadiusKm,
    string EstimatedShindo,
    int SourceStationCount
);

public static class ShakeDetector
{
    private sealed record Sample(long TimeMs, int Rank);

    private sealed class StationState
    {
        public string Key { get; init; } = "";
        public string Prefecture { get; set; } = "";
        public double Lat { get; set; }
        public double Lon { get; set; }
        public Queue<Sample> History { get; } = new();
        public int LatestRank { get; set; }
        public int PreviousRank { get; set; }
        public int OldestRank { get; set; }
        public bool IsRising { get; set; }
        public StationPoint LastDot { get; set; } = new();
    }

    private const long WindowMs = 12_000;
    private static readonly object SyncLock = new();
    private static readonly Dictionary<string, StationState> Stations = new();

    public static ShakeClusterResult Analyze(
        IEnumerable<StationPoint> dots,
        string sensitivity,
        int clusterRadiusKm,
        DateTimeOffset? now = null)
    {
        long nowMs = (now ?? DateTimeOffset.UtcNow).ToUnixTimeMilliseconds();
        double radiusKm = Math.Clamp(clusterRadiusKm > 0 ? clusterRadiusKm : 60, 20, 250);

        (int minRank, int minClusterStations, int minRisingInCluster) = sensitivity switch
        {
            "Strict"    => (2, 3, 2),
            "Sensitive" => (1, 2, 0),
            _           => (1, 2, 0) // "Normal": catch persistent Shindo 1+ clusters without single-station noise
        };

        List<StationState> snapshot;
        lock (SyncLock)
        {
            foreach (var dot in dots)
            {
                if (Math.Abs(dot.Longitude) < 1.0 || Math.Abs(dot.Latitude) < 1.0)
                    continue;

                int rank = ParseShindoRank(dot.Shindo);
                string key = BuildStationKey(dot);

                if (!Stations.TryGetValue(key, out var st))
                {
                    st = new StationState
                    {
                        Key = key,
                        Prefecture = dot.Prefecture ?? "",
                        Lat = dot.Latitude,
                        Lon = dot.Longitude
                    };
                    Stations[key] = st;
                }

                st.Prefecture = string.IsNullOrWhiteSpace(dot.Prefecture) ? st.Prefecture : dot.Prefecture;
                st.Lat = dot.Latitude;
                st.Lon = dot.Longitude;
                st.LastDot = dot;

                st.PreviousRank = st.History.Count > 0 ? st.History.Last().Rank : 0;
                st.History.Enqueue(new Sample(nowMs, rank));
                st.LatestRank = rank;

                while (st.History.Count > 0 && nowMs - st.History.Peek().TimeMs > WindowMs)
                    st.History.Dequeue();

                st.OldestRank = st.History.Count > 0 ? st.History.Peek().Rank : rank;
                st.IsRising = rank >= minRank && (rank > st.PreviousRank || rank > st.OldestRank);
            }

            snapshot = Stations.Values
                .Where(s => s.History.Count > 0 && nowMs - s.History.Last().TimeMs <= WindowMs)
                .ToList();
        }

        var candidates = snapshot
            .Where(s => s.LatestRank >= minRank &&
                       (s.IsRising || s.History.Count(h => h.Rank >= minRank) >= 2))
            .ToList();

        if (candidates.Count < minClusterStations)
            return new ShakeClusterResult(false, "0", 138.0, 36.5, new List<string>(), 0, new List<StationPoint>());

        List<StationState>? bestGroup = null;
        int bestScore = -1;

        foreach (var seed in candidates)
        {
            var group = candidates
                .Where(other => DistanceKm(seed.Lat, seed.Lon, other.Lat, other.Lon) <= radiusKm)
                .ToList();

            if (group.Count < minClusterStations)
                continue;

            int risingCount = group.Count(s => s.IsRising);
            int maxRank = group.Max(s => s.LatestRank);

            if (risingCount < minRisingInCluster && maxRank < 2)
                continue;

            int score = group.Count * 100 + risingCount * 25 + maxRank * 10;
            if (score > bestScore)
            {
                bestScore = score;
                bestGroup = group;
            }
        }

        if (bestGroup == null || bestGroup.Count < minClusterStations)
            return new ShakeClusterResult(false, "0", 138.0, 36.5, new List<string>(), 0, new List<StationPoint>());

        var peakStation = bestGroup.OrderByDescending(s => s.LatestRank).First();
        var prefs = bestGroup
            .Select(s => s.Prefecture)
            .Where(p => !string.IsNullOrWhiteSpace(p))
            .Distinct()
            .ToList();

        var clusterDots = bestGroup
            .OrderByDescending(s => s.LatestRank)
            .Select(s => s.LastDot)
            .ToList();

        return new ShakeClusterResult(
            IsShaking: true,
            MaxShindo: RankToLabel(peakStation.LatestRank),
            CenterLon: bestGroup.Average(s => s.Lon),
            CenterLat: bestGroup.Average(s => s.Lat),
            Prefectures: prefs,
            StationCount: bestGroup.Count,
            ClusterStations: clusterDots);
    }

    // PLUM-inspired local propagation: stations at Shindo 3+ project a local warning ring (~35 km)
    public static List<PlumZone> ComputePlumZones(IEnumerable<StationPoint> dots, double warningRadiusKm = 35.0)
    {
        var strong = dots
            .Where(d => Math.Abs(d.Longitude) >= 1.0 && Math.Abs(d.Latitude) >= 1.0 && ParseShindoRank(d.Shindo) >= 3)
            .ToList();

        if (strong.Count == 0)
            return new List<PlumZone>();

        var zones = new List<PlumZone>();
        var used = new bool[strong.Count];

        for (int i = 0; i < strong.Count; i++)
        {
            if (used[i]) continue;
            used[i] = true;

            var members = new List<StationPoint> { strong[i] };
            for (int j = i + 1; j < strong.Count; j++)
            {
                if (used[j]) continue;
                if (DistanceKm(strong[i].Latitude, strong[i].Longitude, strong[j].Latitude, strong[j].Longitude) <= warningRadiusKm)
                {
                    used[j] = true;
                    members.Add(strong[j]);
                }
            }

            int peakRank = members.Max(m => ParseShindoRank(m.Shindo));
            int estRank = Math.Max(2, peakRank - 1);
            zones.Add(new PlumZone(
                CenterLat: members.Average(m => m.Latitude),
                CenterLon: members.Average(m => m.Longitude),
                RadiusKm: warningRadiusKm,
                EstimatedShindo: RankToLabel(estRank),
                SourceStationCount: members.Count));
        }

        return zones;
    }

    private static string BuildStationKey(StationPoint dot)
    {
        if (!string.IsNullOrWhiteSpace(dot.Name))
            return $"{dot.Name}|{Math.Round(dot.Latitude, 2)}|{Math.Round(dot.Longitude, 2)}";
        return $"{Math.Round(dot.Latitude, 3)}|{Math.Round(dot.Longitude, 3)}";
    }

    private static int ParseShindoRank(string? raw)
    {
        if (string.IsNullOrWhiteSpace(raw)) return 0;
        return raw.Trim() switch
        {
            "1"  => 1, "2"  => 2, "3"  => 3,
            "4"  => 4, "5-" => 5, "5+" => 6,
            "6-" => 7, "6+" => 8, "7"  => 9,
            _    => double.TryParse(raw.Trim(), NumberStyles.Float, CultureInfo.InvariantCulture, out double v) && v >= 0.5
                ? (int)Math.Floor(v + 0.5)
                : 0
        };
    }

    private static string RankToLabel(int rank) => rank switch
    {
        1 => "1", 2 => "2", 3 => "3", 4 => "4",
        5 => "5-", 6 => "5+", 7 => "6-", 8 => "6+",
        >= 9 => "7",
        _ => "0"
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
}