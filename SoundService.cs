using System;
using System.IO;
using System.Threading.Tasks;
using NetCoreAudio;

namespace csrev;

public static class SoundService
{
    private static readonly Player _player = new();

    public static async Task<bool> PlayFileAsync(string packFolder, string? fileName)
    {
        if (string.IsNullOrWhiteSpace(fileName)) return false;

        string packCandidate = Path.GetFullPath(Path.Combine(packFolder, Path.GetFileName(fileName)));
        string fullPath = File.Exists(packCandidate) ? packCandidate : Path.GetFullPath(fileName);
        if (!File.Exists(fullPath))
        {
            Console.WriteLine($"Audio file not found: {fullPath}");
            return false;
        }

        try
        {
            if (_player.Playing)
                await _player.Stop();
            await _player.Play(fullPath);
            return true;
        }
        catch (Exception ex)
        {
            Console.WriteLine($"Audio error: {ex.Message}");
            return false;
        }
    }

    public static async Task PlayQuakeAlertAsync(string packFolder, SoundData pack, EarthquakeEvent q)
    {
        // 1. Pick report chime (EEW Warning vs VXSE51/52/53)
        string? chimeFile = q.IsActiveEew
            ? (q.IsWarning ? pack.Wrn : pack.Fct)
            : q.IssueType switch
            {
                "ScalePrompt" => pack.Vxse51,
                "Destination" => pack.Vxse52,
                _ => pack.Vxse53
            };

        if (!await PlayFileAsync(packFolder, chimeFile) &&
            !await PlayFileAsync(packFolder, pack.Koushin))
            await PlayFileAsync(packFolder, pack.Fct);

        // 2. Wait briefly for the chime, then play Shindo intensity voiceover
        await Task.Delay(1100);

        string? shindoFile = q.MaxShindo switch
        {
            "0" => pack.Si0,
            "1" => pack.Si1,
            "2" => pack.Si2,
            "3" => pack.Si3,
            "4" => pack.Si4,
            "5-" => pack.Si5,
            "5+" => pack.Si5,
            "6-" => pack.Si6,
            "6+" => pack.Si6,
            "7" => pack.Si7,
            _ => null
        };

        await PlayFileAsync(packFolder, shindoFile);
    }

    public static async Task PlayTsunamiAlertAsync(string packFolder, SoundData pack, TsunamiAlert alert)
    {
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
