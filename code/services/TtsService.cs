using System;
using System.Diagnostics;
using System.Globalization;
using System.Runtime.InteropServices;
using System.Threading.Tasks;

namespace csrev;

public static class TtsService
{
    public static bool Enabled { get; set; }
    public static string Mode { get; set; } = "EEW+Quakes"; // "EEWOnly", "EEW+Quakes", "All"
    public static int Rate { get; set; } // -10..10

    public static Task SpeakAsync(string text, bool isEew = false, bool isShake = false)
    {
        if (!Enabled || string.IsNullOrWhiteSpace(text))
            return Task.CompletedTask;

        bool allowed = Mode switch
        {
            "EEWOnly" => isEew,
            "EEW+Quakes" => isEew || !isShake,
            "All" => true,
            _ => isEew || !isShake
        };

        if (!allowed)
            return Task.CompletedTask;

        return Task.Run(() =>
        {
            try
            {
                if (RuntimeInformation.IsOSPlatform(OSPlatform.Windows))
                {
                    SpeakWindowsPowerShell(text, Rate);
                }
                else if (RuntimeInformation.IsOSPlatform(OSPlatform.Linux))
                {
                    SpeakCommand("spd-say", $"\"{EscapeArg(text)}\"");
                }
                else if (RuntimeInformation.IsOSPlatform(OSPlatform.OSX))
                {
                    SpeakCommand("say", $"\"{EscapeArg(text)}\"");
                }
            }
            catch (Exception ex)
            {
                Console.WriteLine($"TTS error: {ex.Message}");
            }
        });
    }

    public static string FormatQuakeAnnouncement(LocaleData locale, EarthquakeEvent q)
    {
        string loc = locale.TranslatePrefecture(q.Hypocenter);
        string mag = q.Magnitude.ToString("0.0", CultureInfo.InvariantCulture);

        if (q.IsActiveEew)
        {
            string kind = q.IsWarning ? "Earthquake Early Warning" : "Earthquake forecast";
            return $"{kind}. Epicenter {loc}. Magnitude {mag}. Maximum Shindo {q.MaxShindo}.";
        }

        return $"Earthquake in {loc}. Magnitude {mag}, maximum Shindo {q.MaxShindo}, depth {q.Depth}.";
    }

    public static string FormatShakeAnnouncement(LocaleData locale, string pref)
    {
        string loc = locale.TranslatePrefecture(pref);
        return $"Shaking detected in {loc}.";
    }

    private static void SpeakWindowsPowerShell(string text, int rate)
    {
        int clampedRate = Math.Clamp(rate, -10, 10);
        string escaped = text.Replace("'", "''");
        string script =
            $"Add-Type -AssemblyName System.Speech; " +
            $"$s = New-Object System.Speech.Synthesis.SpeechSynthesizer; " +
            $"$s.Rate = {clampedRate}; " +
            $"$s.Speak('{escaped}');";

        var psi = new ProcessStartInfo
        {
            FileName = "powershell",
            Arguments = $"-NoProfile -ExecutionPolicy Bypass -Command \"{script}\"",
            CreateNoWindow = true,
            UseShellExecute = false
        };
        using var proc = Process.Start(psi);
        proc?.WaitForExit(15000);
    }

    private static void SpeakCommand(string fileName, string args)
    {
        var psi = new ProcessStartInfo
        {
            FileName = fileName,
            Arguments = args,
            CreateNoWindow = true,
            UseShellExecute = false
        };
        using var proc = Process.Start(psi);
        proc?.WaitForExit(15000);
    }

    private static string EscapeArg(string input) => input.Replace("\"", "\\\"");
}