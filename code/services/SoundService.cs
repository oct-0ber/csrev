using System;
using System.IO;
using System.Threading.Tasks;
using NetCoreAudio;

namespace csrev;

public static class SoundService
{
    public static bool IsMuted { get; set; }
    public static double Volume { get; set; } = 1.0;
    public static Action<string>? OnLog { get; set; }

    private static void Log(string message)
    {
        Console.WriteLine(message);
        OnLog?.Invoke(message);
    }

    public static void PlayAsync(string packFolder, string? fileName)
    {
        if (IsMuted || Volume <= 0.001 || string.IsNullOrWhiteSpace(fileName))
            return;

        _ = PlayFileAsync(packFolder, fileName);
    }

    public static async Task<bool> PlayFileAsync(string packFolder, string? fileName)
    {
        if (IsMuted || Volume <= 0.001 || string.IsNullOrWhiteSpace(fileName))
            return false;

        string subPathCandidate = Path.GetFullPath(Path.Combine(packFolder, fileName));
        string nameCandidate = Path.GetFullPath(Path.Combine(packFolder, Path.GetFileName(fileName)));
        string fullPath = File.Exists(subPathCandidate)
            ? subPathCandidate
            : (File.Exists(nameCandidate) ? nameCandidate : Path.GetFullPath(fileName));

        if (!File.Exists(fullPath))
        {
            Log($"[Sound] Audio file not found: {fullPath}");
            return false;
        }

        try
        {
            var player = new Player();
            byte volPercent = (byte)Math.Clamp(Volume * 100.0, 0.0, 100.0);
            await player.SetVolume(volPercent);
            await player.Play(fullPath);

            int waited = 0;
            while (player.Playing && waited < 15000)
            {
                await Task.Delay(100);
                waited += 100;
            }

            return true;
        }
        catch (Exception ex)
        {
            Log($"[Sound] Audio error ({Path.GetFileName(fullPath)}): {ex.Message}");
            return false;
        }
    }

    public static async Task PlayQuakeAlertAsync(string packFolder, SoundData pack, EarthquakeEvent q)
    {
        if (IsMuted || Volume <= 0.001)
            return;

        string? chimeFile;
        string? fallbackChime = null;

        if (!q.IsActiveEew && q.ReportNumber > 1)
        {
            chimeFile = pack.Finalkoushin;
            fallbackChime = pack.Koushin ?? pack.Vxse53;
        }
        else if (q.IsActiveEew && q.ReportNumber > 1)
        {
            chimeFile = pack.Koushin;
            fallbackChime = q.IsWarning ? pack.Wrn : pack.Fct;
        }
        else if (q.IsActiveEew)
        {
            chimeFile = q.IsWarning ? pack.Wrn : pack.Fct;
            fallbackChime = pack.Fct;
        }
        else if (q.ReportNumber <= 1 && !string.IsNullOrWhiteSpace(pack.Found))
        {
            chimeFile = pack.Found;
            fallbackChime = q.IssueType switch
            {
                "ScalePrompt" => pack.Vxse51,
                "Destination" => pack.Vxse52,
                _ => pack.Vxse53
            };
        }
        else
        {
            chimeFile = q.IssueType switch
            {
                "ScalePrompt" => pack.Vxse51,
                "Destination" => pack.Vxse52,
                _ => pack.Vxse53
            };
            fallbackChime = pack.Found;
        }

        bool playedChime = await PlayFileAsync(packFolder, chimeFile);
        if (!playedChime && !string.IsNullOrWhiteSpace(fallbackChime))
            playedChime = await PlayFileAsync(packFolder, fallbackChime);

        if (playedChime)
            await Task.Delay(650);

        string? shindoFile = q.MaxShindo switch
        {
            "0" => pack.Si0,
            "1" => pack.Si1,
            "2" => pack.Si2,
            "3" => pack.Si3,
            "4" => pack.Si4,
            "5-" or "5+" => pack.Si5,
            "6-" or "6+" => pack.Si6,
            "7" => pack.Si7,
            _ => pack.Si0
        };

        await PlayFileAsync(packFolder, shindoFile);
    }

    public static async Task PlayShakeAlertAsync(string packFolder, SoundData pack, string shindo = "1")
    {
        if (IsMuted || Volume <= 0.001)
            return;

        string? shindoFile = shindo switch
        {
            "0" => pack.Si0,
            "1" => pack.Si1,
            "2" => pack.Si2,
            "3" => pack.Si3,
            "4" => pack.Si4,
            "5-" or "5+" => pack.Si5,
            "6-" or "6+" => pack.Si6,
            "7" => pack.Si7,
            _ => pack.Si1 ?? pack.Si0
        };

        if (!await PlayFileAsync(packFolder, shindoFile))
            await PlayFileAsync(packFolder, pack.Koushin);
    }

    public static async Task PlayTsunamiAlertAsync(string packFolder, SoundData pack, TsunamiAlert alert)
    {
        if (IsMuted || Volume <= 0.001)
            return;

        string? alertFile = alert.Cancelled
            ? pack.Cancel
            : alert.Level switch
            {
                "fct" => pack.Tsufct,
                "adv" => pack.Tsuadv,
                "wrn" => pack.Tsuwrn,
                "mwrn" => pack.Tsumwrn,
                _ => null
            };

        if (!await PlayFileAsync(packFolder, alertFile))
            await PlayFileAsync(packFolder, pack.Koushin);
    }
}