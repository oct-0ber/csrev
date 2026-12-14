using System;
using System.Net.WebSockets;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using System.IO;
using Newtonsoft.Json.Linq;

namespace csrev;

public static class WolfxService
{
    public static event Action<EarthquakeEvent>? OnEewReceived;
    public static event Action<bool>? OnConnectionChanged;

    public static async Task StartListeningAsync(CancellationToken ct)
    {
        while (!ct.IsCancellationRequested)
        {
            using var ws = new ClientWebSocket();
            try
            {
                await ws.ConnectAsync(new Uri("wss://ws-api.wolfx.jp/jma_eew"), ct);
                OnConnectionChanged?.Invoke(true);

                var buffer = new byte[8192];
                while (ws.State == WebSocketState.Open && !ct.IsCancellationRequested)
                {
                    using var stream = new MemoryStream();
                    WebSocketReceiveResult res;
                    do
                    {
                        res = await ws.ReceiveAsync(buffer, ct);
                        if (res.MessageType == WebSocketMessageType.Close)
                            break;
                        await stream.WriteAsync(buffer, 0, res.Count, ct);
                    } while (!res.EndOfMessage);
                    if (res.MessageType == WebSocketMessageType.Close) break;

                    string msg = Encoding.UTF8.GetString(stream.ToArray());
                    JObject obj;
                    try { obj = JObject.Parse(msg); }
                    catch { continue; }

                    string type = obj["type"]?.ToString()
                        ?? obj["Type"]?.ToString()
                        ?? "";
                    if (!type.Equals("jma_eew", StringComparison.OrdinalIgnoreCase)) continue;

                    double lat = GetDouble(obj, 36.5, "Latitude", "latitude");
                    double lon = GetDouble(obj, 138.0, "Longitude", "longitude");
                    double mag = GetDouble(obj, 0.0, "Magnitude", "Magunitude", "magnitude");
                    int depth = GetInt(obj, 10, "Depth", "depth");
                    string hypo = GetString(obj, "Unknown", "Hypocenter", "Region", "hypocenter");
                    string maxInt = NormalizeIntensity(GetString(obj, "1", "MaxIntensity", "MaxInt", "maxIntensity"));
                    bool isWarn = GetBool(obj, "isWarn", "IsWarn", "IsWarning");
                    bool isFinal = GetBool(obj, "isFinal", "IsFinal");
                    int serial = GetInt(obj, 1, "Serial", "serial", "ReportNumber");
                    DateTime.TryParse(GetString(obj, "", "OriginTime", "originTime"), out var originTime);

                    OnEewReceived?.Invoke(new EarthquakeEvent
                    {
                        Id = GetString(obj, "", "EventID", "EventId", "eventId"),
                        Hypocenter = hypo,
                        Latitude = lat,
                        Longitude = lon,
                        Magnitude = mag,
                        Depth = $"{depth}km",
                        MaxShindo = maxInt,
                        IsWarning = isWarn,
                        IsActiveEew = !isFinal,
                        ReportNumber = serial,
                        Time = originTime == default ? DateTime.Now : originTime
                    });
                }
                OnConnectionChanged?.Invoke(false);
            }
            catch (OperationCanceledException) when (ct.IsCancellationRequested)
            {
                OnConnectionChanged?.Invoke(false);
                break;
            }
            catch (Exception ex)
            {
                OnConnectionChanged?.Invoke(false);
                Console.WriteLine($"Wolfx WebSocket error: {ex.Message}");
                if (ct.IsCancellationRequested) break;
                try { await Task.Delay(3000, ct); }
                catch (OperationCanceledException) when (ct.IsCancellationRequested) { break; }
            }
        }
    }

    private static JToken? Find(JObject obj, params string[] names)
    {
        foreach (var name in names)
        {
            var value = obj[name];
            if (value != null) return value;
        }
        return null;
    }

    private static double GetDouble(JObject obj, double fallback, params string[] names)
    {
        var value = Find(obj, names);
        return value != null && double.TryParse(value.ToString(),
            System.Globalization.NumberStyles.Float,
            System.Globalization.CultureInfo.InvariantCulture, out var result) ? result : fallback;
    }

    private static int GetInt(JObject obj, int fallback, params string[] names)
    {
        var value = Find(obj, names);
        return value != null && int.TryParse(value.ToString(), out var result) ? result : fallback;
    }

    private static bool GetBool(JObject obj, params string[] names)
    {
        var value = Find(obj, names);
        return value?.Value<bool>() ?? false;
    }

    private static string GetString(JObject obj, string fallback, params string[] names)
    {
        var value = Find(obj, names);
        return value == null ? fallback : value.ToString();
    }

    private static string NormalizeIntensity(string value)
    {
        if (string.IsNullOrWhiteSpace(value)) return "1";
        return value.Trim() switch
        {
            "0" or "不明" => "0",
            "1" or "1弱" => "1",
            "2" or "2弱" => "2",
            "3" or "3弱" => "3",
            "4" or "4弱" => "4",
            "5弱" or "5-" => "5-",
            "5強" or "5+" => "5+",
            "6弱" or "6-" => "6-",
            "6強" or "6+" => "6+",
            "7" => "7",
            _ => value
        };
    }
}
