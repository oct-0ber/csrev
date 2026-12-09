using System;
using System.IO;
using System.Threading.Tasks;
using NetCoreAudio;

namespace csrev;

public static class SoundService
{
    private static readonly Player _player = new();

    public static async Task PlayFileAsync(string packFolder, string? fileName)
    {
        if (string.IsNullOrWhiteSpace(fileName)) return;
        string fullPath = Path.GetFullPath(Path.Combine(packFolder, fileName));
        if (!File.Exists(fullPath)) return;

        try
        {
            if (_player.Playing)
                await _player.Stop();
            await _player.Play(fullPath);
        }
        catch (Exception ex)
        {
            Console.WriteLine($"Audio error: {ex.Message}");
        }
    }

    public static async Task PlayQuakeAlertAsync(string packFolder, SoundData pack, EarthquakeEvent q)
    {
        // 1. Pick report chime (EEW Warning vs VXSE51/52/53)
        string? chimeFile = q.IsActiveEew
            ? (q.IsWarning ? pack.Wrn : pack.Wrn)
            : q.IssueType switch
            {
                "ScalePrompt" => string.IsNullOrWhiteSpace(pack.Vxse51) ? pack.Vxse53 : pack.Vxse51,
                "Destination" => string.IsNullOrWhiteSpace(pack.Vxse52) ? pack.Vxse53 : pack.Vxse52,
                _ => pack.Vxse53
            };

        await PlayFileAsync(packFolder, chimeFile);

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
}
