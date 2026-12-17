using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;

namespace csrev;

public class LocaleData
{
    private static readonly Dictionary<string, string[]> EnglishPrefectureAliases = new()
    {
        ["北海道"] = new[] { "Hokkaido Prefecture", "Hokkaido" },
        ["青森県"] = new[] { "Aomori Prefecture", "Aomori" },
        ["岩手県"] = new[] { "Iwate Prefecture", "Iwate" },
        ["宮城県"] = new[] { "Miyagi Prefecture", "Miyagi" },
        ["秋田県"] = new[] { "Akita Prefecture", "Akita" },
        ["山形県"] = new[] { "Yamagata Prefecture", "Yamagata" },
        ["福島県"] = new[] { "Fukushima Prefecture", "Fukushima" },
        ["茨城県"] = new[] { "Ibaraki Prefecture", "Ibaraki" },
        ["栃木県"] = new[] { "Tochigi Prefecture", "Tochigi" },
        ["群馬県"] = new[] { "Gunma Prefecture", "Gunma" },
        ["埼玉県"] = new[] { "Saitama Prefecture", "Saitama" },
        ["千葉県"] = new[] { "Chiba Prefecture", "Chiba" },
        ["東京都"] = new[] { "Tokyo Metropolis", "Tokyo Prefecture", "Tokyo" },
        ["神奈川県"] = new[] { "Kanagawa Prefecture", "Kanagawa" },
        ["新潟県"] = new[] { "Niigata Prefecture", "Niigata" },
        ["富山県"] = new[] { "Toyama Prefecture", "Toyama" },
        ["石川県"] = new[] { "Ishikawa Prefecture", "Ishikawa" },
        ["福井県"] = new[] { "Fukui Prefecture", "Fukui" },
        ["山梨県"] = new[] { "Yamanashi Prefecture", "Yamanashi" },
        ["長野県"] = new[] { "Nagano Prefecture", "Nagano" },
        ["岐阜県"] = new[] { "Gifu Prefecture", "Gifu" },
        ["静岡県"] = new[] { "Shizuoka Prefecture", "Shizuoka" },
        ["愛知県"] = new[] { "Aichi Prefecture", "Aichi" },
        ["三重県"] = new[] { "Mie Prefecture", "Mie" },
        ["滋賀県"] = new[] { "Shiga Prefecture", "Shiga" },
        ["京都府"] = new[] { "Kyoto Prefecture", "Kyoto" },
        ["大阪府"] = new[] { "Osaka Prefecture", "Osaka" },
        ["兵庫県"] = new[] { "Hyogo Prefecture", "Hyogo" },
        ["奈良県"] = new[] { "Nara Prefecture", "Nara" },
        ["和歌山県"] = new[] { "Wakayama Prefecture", "Wakayama" },
        ["鳥取県"] = new[] { "Tottori Prefecture", "Tottori" },
        ["島根県"] = new[] { "Shimane Prefecture", "Shimane" },
        ["岡山県"] = new[] { "Okayama Prefecture", "Okayama" },
        ["広島県"] = new[] { "Hiroshima Prefecture", "Hiroshima" },
        ["山口県"] = new[] { "Yamaguchi Prefecture", "Yamaguchi" },
        ["徳島県"] = new[] { "Tokushima Prefecture", "Tokushima" },
        ["香川県"] = new[] { "Kagawa Prefecture", "Kagawa" },
        ["愛媛県"] = new[] { "Ehime Prefecture", "Ehime" },
        ["高知県"] = new[] { "Kochi Prefecture", "Kochi" },
        ["福岡県"] = new[] { "Fukuoka Prefecture", "Fukuoka" },
        ["佐賀県"] = new[] { "Saga Prefecture", "Saga" },
        ["長崎県"] = new[] { "Nagasaki Prefecture", "Nagasaki" },
        ["熊本県"] = new[] { "Kumamoto Prefecture", "Kumamoto" },
        ["大分県"] = new[] { "Oita Prefecture", "Oita" },
        ["宮崎県"] = new[] { "Miyazaki Prefecture", "Miyazaki" },
        ["鹿児島県"] = new[] { "Kagoshima Prefecture", "Kagoshima" },
        ["沖縄県"] = new[] { "Okinawa Prefecture", "Okinawa" }
    };

    private static readonly Dictionary<string, string> EnglishBaseAreas = new()
    {
        ["北海道"] = "Hokkaido",
        ["青森県"] = "Aomori",
        ["岩手県"] = "Iwate",
        ["宮城県"] = "Miyagi",
        ["秋田県"] = "Akita",
        ["山形県"] = "Yamagata",
        ["福島県"] = "Fukushima",
        ["茨城県"] = "Ibaraki",
        ["栃木県"] = "Tochigi",
        ["群馬県"] = "Gunma",
        ["埼玉県"] = "Saitama",
        ["千葉県"] = "Chiba",
        ["東京都"] = "Tokyo",
        ["神奈川県"] = "Kanagawa",
        ["新潟県"] = "Niigata",
        ["富山県"] = "Toyama",
        ["石川県"] = "Ishikawa",
        ["福井県"] = "Fukui",
        ["山梨県"] = "Yamanashi",
        ["長野県"] = "Nagano",
        ["岐阜県"] = "Gifu",
        ["静岡県"] = "Shizuoka",
        ["愛知県"] = "Aichi",
        ["三重県"] = "Mie",
        ["滋賀県"] = "Shiga",
        ["京都府"] = "Kyoto",
        ["大阪府"] = "Osaka",
        ["兵庫県"] = "Hyogo",
        ["奈良県"] = "Nara",
        ["和歌山県"] = "Wakayama",
        ["鳥取県"] = "Tottori",
        ["島根県"] = "Shimane",
        ["岡山県"] = "Okayama",
        ["広島県"] = "Hiroshima",
        ["山口県"] = "Yamaguchi",
        ["徳島県"] = "Tokushima",
        ["香川県"] = "Kagawa",
        ["愛媛県"] = "Ehime",
        ["高知県"] = "Kochi",
        ["福岡県"] = "Fukuoka",
        ["佐賀県"] = "Saga",
        ["長崎県"] = "Nagasaki",
        ["熊本県"] = "Kumamoto",
        ["熊本"] = "Kumamoto",
        ["大分県"] = "Oita",
        ["宮崎県"] = "Miyazaki",
        ["鹿児島県"] = "Kagoshima",
        ["沖縄本島"] = "Okinawa Main Island",
        ["沖縄県"] = "Okinawa",
        ["新島・神津島"] = "Niijima and Kozushima",
        ["新島"] = "Niijima",
        ["神津島"] = "Kozushima",
        ["天草・芦北"] = "Amakusa and Ashikita",
        ["天草"] = "Amakusa",
        ["芦北"] = "Ashikita",
        ["八丈島"] = "Hachijojima",
        ["奄美大島"] = "Amami Oshima",
        ["伊豆大島"] = "Izu Oshima",
        ["父島"] = "Chichijima",
        ["硫黄島"] = "Iwo Jima",
        ["小笠原諸島"] = "Ogasawara Islands",
        ["トカラ列島"] = "Tokara Islands",
        ["宮古島"] = "Miyakojima",
        ["石垣島"] = "Ishigakijima",
        ["与那国島"] = "Yonagunijima",
        ["日向灘"] = "Hyuganada Sea",
        ["豊後水道"] = "Bungo Channel",
        ["紀伊水道"] = "Kii Channel",
        ["駿河湾"] = "Suruga Bay",
        ["相模湾"] = "Sagami Bay",
        ["東京湾"] = "Tokyo Bay",
        ["伊勢湾"] = "Ise Bay",
        ["大阪湾"] = "Osaka Bay",
        ["瀬戸内海"] = "Seto Inland Sea",
        ["日本海"] = "Sea of Japan",
        ["オホーツク海"] = "Sea of Okhotsk",
        ["東シナ海"] = "East China Sea",
        ["能登半島"] = "Noto Peninsula",
        ["房総半島"] = "Boso Peninsula",
        ["伊豆半島"] = "Izu Peninsula"
    };

    private static readonly (string Jp, string En)[] Directions =
    {
        ("北東", "Northeast"),
        ("北西", "Northwest"),
        ("南東", "Southeast"),
        ("南西", "Southwest"),
        ("北部", "Northern"),
        ("南部", "Southern"),
        ("東部", "Eastern"),
        ("西部", "Western"),
        ("中部", "Central"),
        ("東方", "East"),
        ("西方", "West"),
        ("南方", "South"),
        ("北方", "North"),
        ("東", "East"),
        ("西", "West"),
        ("南", "South"),
        ("北", "North")
    };

    public string Name { get; set; } = "English";
    public string Depth { get; set; } = "Depth";
    public string Mag { get; set; } = "Magnitude";
    public string Mshindo { get; set; } = "Max. Shindo";
    public string Eewfct { get; set; } = "EEW - Forecast";
    public string Eewwrn { get; set; } = "EEW - Warning";
    public string Notsu { get; set; } = "There is no tsunami threat";
    public string Tsufct { get; set; } = "Tsunami Forecast / Sea lvl change";
    public string Tsuadv { get; set; } = "Tsunami Advisory";
    public string Tsuwrn { get; set; } = "Tsunami Warning";
    public string Tsumwrn { get; set; } = "Major Tsunami Warning";
    public string Rnum { get; set; } = "Report";
    public string Rfinal { get; set; } = "Final Report";
    public string Stcon { get; set; } = "Connected to API";
    public string Stprog { get; set; } = "Connecting...";
    public string Stdcon { get; set; } = "Disconnected (No warnings/data)";
    public string NoQuakeData { get; set; } = "No recent earthquake data";
    public string Noshake { get; set; } = "No shaking detected";
    public string Dtctshake { get; set; } = "Shaking detected";
    public string Theme { get; set; } = "Theme";
    public string Lang { get; set; } = "Language";
    public string History { get; set; } = "Earthquake History";
    public string Uishake { get; set; } = "Shaking monitor";
    public string Uitsu { get; set; } = "Tsunami info";
    public string Font { get; set; } = "Font";
    public string Soundpack { get; set; } = "Sound Pack";
    public string Afolder { get; set; } = "Open assets folder";
    public string AutoPan { get; set; } = "Auto-Pan";
    public string Cooldown { get; set; } = "Cooldown";
    public string PsWaves { get; set; } = "P/S Waves";
    public string BlinkShindo { get; set; } = "Blink Shindo";
    public string MuteAudio { get; set; } = "Mute Audio";
    public string DebugTerminal { get; set; } = "Debug Terminal";
    public string CatAbout { get; set; } = "About";
    public string CatMap { get; set; } = "Map";
    public string CatTts { get; set; } = "Text-to-Speech";
    public string CatSounds { get; set; } = "Sounds";
    public string CatThemes { get; set; } = "Themes";
    public string CatAlgorithm { get; set; } = "In-App Algorithms";
    public string CatTerminal { get; set; } = "Debug Terminal";
    public string CatAdvanced { get; set; } = "Advanced";
    public string SetAutoPan { get; set; } = "Auto-Pan";
    public string SetCooldown { get; set; } = "Cooldown";
    public string SetWaves { get; set; } = "P/S Waves";
    public string SetBlinkShindo { get; set; } = "Blink Shindo";
    public string SetEnableTts { get; set; } = "Enable TTS";
    public string SetTtsRate { get; set; } = "Rate";
    public string SetTtsMode { get; set; } = "Mode";
    public string SetSoundPack { get; set; } = "Pack";
    public string SetMuteAudio { get; set; } = "Mute Audio";
    public string SetTheme { get; set; } = "Theme";
    public string SetLanguage { get; set; } = "Language";
    public string SetFont { get; set; } = "Font";
    public string SetSensitivity { get; set; } = "Sensitivity";
    public string SetCluster { get; set; } = "Cluster";
    public string SetAutoShakeTab { get; set; } = "Auto Shake Tab";
    public string SetOverlay { get; set; } = "Overlay";
    public string SetSimEew { get; set; } = "Sim EEW";
    public string SetSimShake { get; set; } = "Sim Shake";
    public string SetClearSim { get; set; } = "Clear Sim";
    public string SetQuakePoll { get; set; } = "Quake Poll";
    public string SetKyoshinPoll { get; set; } = "Kyoshin Poll";
    public string StateOn { get; set; } = "ON";
    public string StateOff { get; set; } = "OFF";
    public Dictionary<string, string> Prefectures { get; set; } = new();
    public Dictionary<string, string> LocationTerms { get; set; } = new();

    public string TranslatePrefecture(string text)
    {
        if (string.IsNullOrEmpty(text))
            return text;

        bool isEnglishTarget = string.Equals(Name, "English", StringComparison.OrdinalIgnoreCase)
            || Prefectures.TryGetValue("熊本県", out var kumamotoVal) && kumamotoVal.Contains("Kumamoto", StringComparison.OrdinalIgnoreCase);

        if (isEnglishTarget)
        {
            var withParensTranslated = Regex.Replace(text.Trim(), @"[\(（]([^\)）]+)[\)）]", match =>
            {
                string inner = match.Groups[1].Value.Trim();
                string translatedInner = TryTranslateSingleSegment(inner) ?? inner;
                return $" ({translatedInner})";
            }).Trim();

            var structured = TryTranslateSingleSegment(withParensTranslated);
            if (!string.IsNullOrEmpty(structured))
                return structured;

            text = withParensTranslated;
        }

        foreach (var pref in EnglishPrefectureAliases.OrderByDescending(p => p.Value.Max(a => a.Length)))
        {
            if (!Prefectures.TryGetValue(pref.Key, out var translated))
                continue;

            foreach (var alias in pref.Value.OrderByDescending(a => a.Length))
            {
                if (!text.Contains(alias, StringComparison.OrdinalIgnoreCase))
                    continue;

                text = text.Replace(alias, translated, StringComparison.OrdinalIgnoreCase);
                break;
            }
        }

        foreach (var pref in Prefectures.OrderByDescending(p => p.Key.Length))
            text = text.Replace(pref.Key, pref.Value, StringComparison.Ordinal);

        foreach (var term in LocationTerms.OrderByDescending(t => t.Key.Length))
            text = text.Replace(term.Key, term.Value, StringComparison.Ordinal);

        return text;
    }

    private static string? TryTranslateSingleSegment(string raw)
    {
        if (string.IsNullOrWhiteSpace(raw) || !raw.Any(c => c >= '\u3000'))
            return raw;

        string remaining = raw.Trim();
        bool isDistant = false;
        if (remaining.StartsWith("遠地地震"))
        {
            isDistant = true;
            remaining = remaining["遠地地震".Length..].Trim(' ', '・', '（', '）', '(' , ')');
        }

        var baseMatch = EnglishBaseAreas
            .OrderByDescending(k => k.Key.Length)
            .FirstOrDefault(k => remaining.StartsWith(k.Key, StringComparison.Ordinal));

        if (string.IsNullOrEmpty(baseMatch.Key))
            return null;

        string baseEn = baseMatch.Value;
        string suffix = remaining[baseMatch.Key.Length..];

        string? dirEn = null;
        foreach (var dir in Directions)
        {
            if (suffix.StartsWith(dir.Jp, StringComparison.Ordinal))
            {
                dirEn = dir.En;
                suffix = suffix[dir.Jp.Length..];
                break;
            }
        }

        string formatted = suffix switch
        {
            "地方" => dirEn != null ? $"{dirEn} {baseEn} Region" : $"{baseEn} Region",
            "沖" => dirEn != null ? $"{dirEn} off {baseEn}" : $"Off {baseEn}",
            "近海" => dirEn != null ? $"{dirEn} Sea near {baseEn}" : $"Near {baseEn}",
            "沿岸" => dirEn != null ? $"{dirEn} Coast of {baseEn}" : $"Coast of {baseEn}",
            "海峡" => $"{baseEn} Strait",
            "" => dirEn != null ? $"{dirEn} {baseEn}" : baseEn,
            _ => dirEn != null ? $"{dirEn} {baseEn} ({suffix})" : $"{baseEn} ({suffix})"
        };

        return isDistant ? $"Distant Quake: {formatted}" : formatted;
    }
}