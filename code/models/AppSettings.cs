using System;
using System.IO;
using Newtonsoft.Json;

namespace csrev;

public sealed class AppSettings
{
    public const string ConfigFileName = "config.json";

    // Appearance & Audio
    public string ThemeName { get; set; } = "C#REV";
    public string LocaleName { get; set; } = "English";
    public string SoundPackName { get; set; } = "SREV";
    public string FontName { get; set; } = "";
    public bool MuteSounds { get; set; } = false;

    // Map & Auto-Pan
    public bool AutoPan { get; set; } = true;
    public int AutoPanCooldownSeconds { get; set; } = 20;
    public double FocusZoom { get; set; } = 220.0;
    public bool ShowWaves { get; set; } = true;
    public bool BlinkShindo { get; set; } = false;
    public string BlinkThreshold { get; set; } = "3";

    // Text-to-Speech (TTS)
    public bool TtsEnabled { get; set; } = false;
    public string TtsMode { get; set; } = "EEW+Quakes"; // "EEWOnly", "EEW+Quakes", "All"
    public int TtsRate { get; set; } = 0; // -10..10 for System.Speech

    // In-App Algorithms (Kyoshin)
    public string ShakeSensitivity { get; set; } = "Normal"; // "Strict", "Normal", "Sensitive"
    public int ShakeClusterRadiusKm { get; set; } = 60;
    public bool AutoSwitchToShakingTab { get; set; } = true;

    // Polling & Debug
    public int QuakePollSeconds { get; set; } = 30;
    public int KyoshinPollSeconds { get; set; } = 2;
    public bool DebugOverlayVisible { get; set; } = false;

    public static AppSettings Load()
    {
        try
        {
            if (File.Exists(ConfigFileName))
            {
                string json = File.ReadAllText(ConfigFileName);
                var loaded = JsonConvert.DeserializeObject<AppSettings>(json);
                if (loaded != null)
                    return loaded;
            }
        }
        catch (Exception ex)
        {
            Console.WriteLine($"Failed to load {ConfigFileName}: {ex.Message}");
        }

        return new AppSettings();
    }

    public void Save()
    {
        try
        {
            string json = JsonConvert.SerializeObject(this, Formatting.Indented);
            File.WriteAllText(ConfigFileName, json);
        }
        catch (Exception ex)
        {
            Console.WriteLine($"Failed to save {ConfigFileName}: {ex.Message}");
        }
    }
}