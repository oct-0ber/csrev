using System;
using System.Net.WebSockets;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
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
                    var res = await ws.ReceiveAsync(buffer, ct);
                    if (res.MessageType == WebSocketMessageType.Close) break;

                    string msg = Encoding.UTF8.GetString(buffer, 0, res.Count);
                    var obj = JObject.Parse(msg);
                    if (obj["type"]?.ToString() != "jma_eew") continue;

                    double lat = obj["Latitude"]?.Value<double>() ?? 36.5;
                    double lon = obj["Longitude"]?.Value<double>() ?? 138.0;
                    double mag = obj["Magunitude"]?.Value<double>() ?? 0.0;
                    int depth = obj["Depth"]?.Value<int>() ?? 10;
                    string hypo = obj["Hypocenter"]?.ToString() ?? "Unknown";
                    string maxInt = obj["MaxIntensity"]?.ToString() ?? "1";
                    bool isWarn = obj["isWarn"]?.Value<bool>() ?? false;
                    bool isFinal = obj["isFinal"]?.Value<bool>() ?? false;
                    int serial = obj["Serial"]?.Value<int>() ?? 1;
                    DateTime.TryParse(obj["OriginTime"]?.ToString(), out var originTime);

                    OnEewReceived?.Invoke(new EarthquakeEvent
                    {
                        Id = obj["EventID"]?.ToString() ?? "",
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
            }
            catch
            {
                OnConnectionChanged?.Invoke(false);
                await Task.Delay(3000, ct);
            }
        }
    }
}
