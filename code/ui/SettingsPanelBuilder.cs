using System;
using System.Diagnostics;
using System.IO;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Layout;
using Avalonia.Media;

namespace csrev;

public enum SettingsCategory
{
    About,
    Map,
    Tts,
    Sounds,
    Themes,
    Algorithm,
    Terminal,
    Advanced
}

public sealed class SettingsPanelBuilder
{
    private SettingsCategory _activeCategory = SettingsCategory.About;

    public void Build(
        StackPanel container,
        AppSettings settings,
        LocaleData locale,
        FontFamily iconFont,
        FontFamily textFont,
        IBrush bgBrush,
        IBrush borderBrush,
        IBrush textBrush,
        IBrush subTextBrush,
        IBrush accentBrush,
        Action onCycleTheme,
        Action onCycleLocale,
        Action onCycleSound,
        Action? onCycleFont,
        string themeLabel,
        string localeLabel,
        string soundLabel,
        string fontLabel,
        string openAssetsLabel,
        Action onToggleDebug,
        Action onSimEew,
        Action onSimShake,
        Action onClearSim,
        Action onApplySettings)
    {
        container.Children.Clear();

        var categories = new[]
        {
            (SettingsCategory.About,     "info",     locale.CatAbout),
            (SettingsCategory.Map,       "map",      locale.CatMap),
            (SettingsCategory.Tts,       "campaign", locale.CatTts),
            (SettingsCategory.Sounds,    "speaker",  locale.CatSounds),
            (SettingsCategory.Themes,    "palette",  locale.CatThemes),
            (SettingsCategory.Algorithm, "memory",   locale.CatAlgorithm),
            (SettingsCategory.Terminal,  "terminal", locale.CatTerminal),
            (SettingsCategory.Advanced,  "tune",     locale.CatAdvanced)
        };

        var iconBar = new StackPanel
        {
            Orientation = Orientation.Horizontal,
            HorizontalAlignment = HorizontalAlignment.Center,
            Spacing = 3
        };

        foreach (var (cat, iconName, tip) in categories)
        {
            bool selected = cat == _activeCategory;
            var btn = new Button
            {
                Content = iconName,
                FontFamily = iconFont,
                FontSize = 16,
                Width = 28,
                Height = 28,
                Padding = new Thickness(0),
                HorizontalContentAlignment = HorizontalAlignment.Center,
                VerticalContentAlignment = VerticalAlignment.Center,
                CornerRadius = new CornerRadius(6),
                Background = bgBrush,
                BorderBrush = selected ? accentBrush : borderBrush,
                BorderThickness = new Thickness(selected ? 1.5 : 1),
                Foreground = selected ? textBrush : subTextBrush
            };
            ToolTip.SetTip(btn, tip);
            btn.Click += (_, _) =>
            {
                _activeCategory = cat;
                Build(
                    container, settings, locale, iconFont, textFont, bgBrush, borderBrush, textBrush, subTextBrush, accentBrush,
                    onCycleTheme, onCycleLocale, onCycleSound, onCycleFont,
                    themeLabel, localeLabel, soundLabel, fontLabel, openAssetsLabel,
                    onToggleDebug, onSimEew, onSimShake, onClearSim, onApplySettings);
            };
            iconBar.Children.Add(btn);
        }

        container.Children.Add(iconBar);
        container.Children.Add(new Border
        {
            Height = 1,
            Background = borderBrush,
            Margin = new Thickness(0, 2)
        });

        var body = new StackPanel { Spacing = 8 };

        switch (_activeCategory)
        {
            case SettingsCategory.About:
                body.Children.Add(MakeTitle("C#REV", textBrush, textFont));
                body.Children.Add(MakeNote("pre-0.3 • Realtime Earthquake Viewer", subTextBrush, textFont));
                body.Children.Add(MakeNote("Made by oct0ber, criscotto, stevendoescode, lucas119 & Gemini", subTextBrush, textFont));
                break;

            case SettingsCategory.Map:
                body.Children.Add(MakeSwitchRow(locale.SetAutoPan, settings.AutoPan, locale, bgBrush, borderBrush, accentBrush, textBrush, textFont, v =>
                {
                    settings.AutoPan = v;
                    settings.Save();
                    onApplySettings();
                }));
                body.Children.Add(MakeDropdownRow(
                    locale.SetCooldown,
                    $"{settings.AutoPanCooldownSeconds}s",
                    new[] { "10s", "20s", "30s", "60s" },
                    bgBrush, borderBrush, accentBrush, textBrush, textFont,
                    selected =>
                    {
                        if (int.TryParse(selected.TrimEnd('s'), out int secs))
                        {
                            settings.AutoPanCooldownSeconds = secs;
                            settings.Save();
                            onApplySettings();
                        }
                    }));
                body.Children.Add(MakeSwitchRow(locale.SetWaves, settings.ShowWaves, locale, bgBrush, borderBrush, accentBrush, textBrush, textFont, v =>
                {
                    settings.ShowWaves = v;
                    settings.Save();
                    onApplySettings();
                }));
                body.Children.Add(MakeSwitchRow(locale.SetBlinkShindo, settings.BlinkShindo, locale, bgBrush, borderBrush, accentBrush, textBrush, textFont, v =>
                {
                    settings.BlinkShindo = v;
                    settings.Save();
                    onApplySettings();
                }));
                body.Children.Add(MakeSliderRow(
                    "Focus Zoom",
                    settings.FocusZoom,
                    60,
                    550,
                    10,
                    v => $"{v:0}x",
                    accentBrush,
                    textBrush,
                    textFont,
                    v =>
                    {
                        settings.FocusZoom = v;
                        settings.Save();
                        onApplySettings();
                    }));
                break;

            case SettingsCategory.Tts:
                body.Children.Add(MakeSwitchRow(locale.SetEnableTts, settings.TtsEnabled, locale, bgBrush, borderBrush, accentBrush, textBrush, textFont, v =>
                {
                    settings.TtsEnabled = v;
                    settings.Save();
                    onApplySettings();
                }));
                body.Children.Add(MakeDropdownRow(
                    locale.SetTtsRate,
                    settings.TtsRate >= 0 ? $"+{settings.TtsRate}" : $"{settings.TtsRate}",
                    new[] { "-2", "-1", "0", "+1", "+2", "+3", "+4" },
                    bgBrush, borderBrush, accentBrush, textBrush, textFont,
                    selected =>
                    {
                        if (int.TryParse(selected, out int rate))
                        {
                            settings.TtsRate = rate;
                            settings.Save();
                            onApplySettings();
                        }
                    }));
                body.Children.Add(MakeDropdownRow(
                    locale.SetTtsMode,
                    settings.TtsMode,
                    new[] { "EEWOnly", "EEW+Quakes", "All" },
                    bgBrush, borderBrush, accentBrush, textBrush, textFont,
                    selected =>
                    {
                        settings.TtsMode = selected;
                        settings.Save();
                        onApplySettings();
                    }));
                break;

            case SettingsCategory.Sounds:
                body.Children.Add(MakeCycleRow(locale.SetSoundPack, $"{soundLabel}  ▶", accentBrush, textBrush, textFont, onCycleSound));
                body.Children.Add(MakeSwitchRow(locale.SetMuteAudio, settings.MuteSounds, locale, bgBrush, borderBrush, accentBrush, textBrush, textFont, v =>
                {
                    settings.MuteSounds = v;
                    SoundService.IsMuted = v || SoundService.Volume <= 0.001;
                    settings.Save();
                    onApplySettings();
                }));
                body.Children.Add(MakeSliderRow(
                    "Alert Volume",
                    SoundService.Volume * 100.0,
                    0,
                    100,
                    5,
                    v => $"{v:0}%",
                    accentBrush,
                    textBrush,
                    textFont,
                    v =>
                    {
                        double vol = Math.Clamp(v / 100.0, 0.0, 1.0);
                        SoundService.Volume = vol;
                        SoundService.IsMuted = settings.MuteSounds || vol <= 0.001;
                    }));
                break;

            case SettingsCategory.Themes:
                body.Children.Add(MakeCycleRow(locale.SetTheme, $"{themeLabel}  ▶", accentBrush, textBrush, textFont, onCycleTheme));
                body.Children.Add(MakeCycleRow(locale.SetLanguage, $"{localeLabel}  ▶", accentBrush, textBrush, textFont, onCycleLocale));
                if (onCycleFont != null)
                    body.Children.Add(MakeCycleRow(locale.SetFont, $"{fontLabel}  ▶", accentBrush, textBrush, textFont, onCycleFont));
                break;

            case SettingsCategory.Algorithm:
                body.Children.Add(MakeDropdownRow(
                    locale.SetSensitivity,
                    settings.ShakeSensitivity,
                    new[] { "Strict", "Normal", "Sensitive" },
                    bgBrush, borderBrush, accentBrush, textBrush, textFont,
                    selected =>
                    {
                        settings.ShakeSensitivity = selected;
                        settings.Save();
                        onApplySettings();
                    }));
                body.Children.Add(MakeDropdownRow(
                    locale.SetCluster,
                    $"{settings.ShakeClusterRadiusKm}km",
                    new[] { "40km", "60km", "80km", "100km" },
                    bgBrush, borderBrush, accentBrush, textBrush, textFont,
                    selected =>
                    {
                        string raw = selected.EndsWith("km", StringComparison.OrdinalIgnoreCase)
                            ? selected[..^2]
                            : selected;
                        if (int.TryParse(raw, out int km))
                        {
                            settings.ShakeClusterRadiusKm = km;
                            settings.Save();
                            onApplySettings();
                        }
                    }));
                body.Children.Add(MakeSwitchRow(locale.SetAutoShakeTab, settings.AutoSwitchToShakingTab, locale, bgBrush, borderBrush, accentBrush, textBrush, textFont, v =>
                {
                    settings.AutoSwitchToShakingTab = v;
                    settings.Save();
                    onApplySettings();
                }));
                break;

            case SettingsCategory.Terminal:
                body.Children.Add(MakeSwitchRow(locale.SetOverlay, settings.DebugOverlayVisible, locale, bgBrush, borderBrush, accentBrush, textBrush, textFont, v =>
                {
                    settings.DebugOverlayVisible = v;
                    settings.Save();
                    onToggleDebug();
                }));
                body.Children.Add(MakeActionButton(locale.SetSimEew, bgBrush, borderBrush, textBrush, textFont, onSimEew));
                body.Children.Add(MakeActionButton(locale.SetSimShake, bgBrush, borderBrush, textBrush, textFont, onSimShake));
                body.Children.Add(MakeActionButton(locale.SetClearSim, bgBrush, borderBrush, textBrush, textFont, onClearSim));
                break;

            case SettingsCategory.Advanced:
                body.Children.Add(MakeDropdownRow(
                    locale.SetQuakePoll,
                    $"{settings.QuakePollSeconds}s",
                    new[] { "15s", "30s", "60s" },
                    bgBrush, borderBrush, accentBrush, textBrush, textFont,
                    selected =>
                    {
                        if (int.TryParse(selected.TrimEnd('s'), out int secs))
                        {
                            settings.QuakePollSeconds = secs;
                            settings.Save();
                            onApplySettings();
                        }
                    }));
                body.Children.Add(MakeDropdownRow(
                    locale.SetKyoshinPoll,
                    $"{settings.KyoshinPollSeconds}s",
                    new[] { "1s", "2s", "3s", "5s" },
                    bgBrush, borderBrush, accentBrush, textBrush, textFont,
                    selected =>
                    {
                        if (int.TryParse(selected.TrimEnd('s'), out int secs))
                        {
                            settings.KyoshinPollSeconds = secs;
                            settings.Save();
                            onApplySettings();
                        }
                    }));
                var folderBtn = MakeActionButton(openAssetsLabel, bgBrush, borderBrush, textBrush, textFont, () =>
                {
                    if (Directory.Exists("assets"))
                        Process.Start(new ProcessStartInfo("explorer.exe", Path.GetFullPath("assets")) { UseShellExecute = true });
                });
                body.Children.Add(folderBtn);
                break;
        }

        container.Children.Add(body);
    }

    private static StackPanel MakeSliderRow(
        string label,
        double value,
        double min,
        double max,
        double tick,
        Func<double, string> formatValue,
        IBrush accentBrush,
        IBrush textColor,
        FontFamily font,
        Action<double> onChanged)
    {
        double clamped = Math.Clamp(value, min, max);
        var header = new Grid { ColumnDefinitions = new ColumnDefinitions("*,Auto") };
        var lbl = new TextBlock
        {
            Text = label,
            FontSize = 12,
            Foreground = textColor,
            FontFamily = font,
            VerticalAlignment = VerticalAlignment.Center
        };
        var valText = new TextBlock
        {
            Text = formatValue(clamped),
            FontSize = 11,
            FontWeight = FontWeight.SemiBold,
            Foreground = accentBrush,
            FontFamily = font,
            VerticalAlignment = VerticalAlignment.Center
        };
        Grid.SetColumn(lbl, 0);
        Grid.SetColumn(valText, 1);
        header.Children.Add(lbl);
        header.Children.Add(valText);

        var slider = new Slider
        {
            Minimum = min,
            Maximum = max,
            TickFrequency = tick,
            IsSnapToTickEnabled = true,
            Value = clamped
        };

        slider.PropertyChanged += (_, args) =>
        {
            if (args.Property == RangeBase.ValueProperty)
            {
                double next = slider.Value;
                valText.Text = formatValue(next);
                onChanged(next);
            }
        };

        return new StackPanel
        {
            Spacing = 2,
            Children = { header, slider }
        };
    }

    private static TextBlock MakeTitle(string text, IBrush color, FontFamily font) => new()
    {
        Text = text,
        FontSize = 15,
        FontWeight = FontWeight.Bold,
        Foreground = color,
        FontFamily = font
    };

    private static TextBlock MakeNote(string text, IBrush color, FontFamily font) => new()
    {
        Text = text,
        FontSize = 11,
        Foreground = color,
        FontFamily = font,
        TextWrapping = TextWrapping.Wrap
    };

    private static Grid MakeCycleRow(string label, string valueText, IBrush accent, IBrush textColor, FontFamily font, Action onClick)
    {
        var grid = new Grid { ColumnDefinitions = new ColumnDefinitions("*,Auto") };
        var lbl = new TextBlock { Text = label, FontSize = 12, Foreground = textColor, FontFamily = font, VerticalAlignment = VerticalAlignment.Center };
        var pill = new Button
        {
            Content = valueText,
            FontSize = 11,
            FontFamily = font,
            Foreground = textColor,
            BorderBrush = accent,
            BorderThickness = new Thickness(1),
            CornerRadius = new CornerRadius(14),
            Padding = new Thickness(9, 3)
        };
        pill.Click += (_, _) => onClick();
        Grid.SetColumn(lbl, 0);
        Grid.SetColumn(pill, 1);
        grid.Children.Add(lbl);
        grid.Children.Add(pill);
        return grid;
    }

    private static Grid MakeSwitchRow(
        string label,
        bool state,
        LocaleData locale,
        IBrush bgBrush,
        IBrush borderBrush,
        IBrush accentBrush,
        IBrush textColor,
        FontFamily font,
        Action<bool> onChanged)
    {
        var grid = new Grid { ColumnDefinitions = new ColumnDefinitions("*,Auto") };
        var lbl = new TextBlock
        {
            Text = label,
            FontSize = 12,
            Foreground = textColor,
            FontFamily = font,
            VerticalAlignment = VerticalAlignment.Center
        };

        var pill = new Button
        {
            Content = state ? locale.StateOn : locale.StateOff,
            FontSize = 11,
            FontWeight = FontWeight.SemiBold,
            FontFamily = font,
            Foreground = textColor,
            Background = state ? accentBrush : bgBrush,
            BorderBrush = state ? accentBrush : borderBrush,
            BorderThickness = new Thickness(1),
            CornerRadius = new CornerRadius(14),
            Padding = new Thickness(11, 3),
            MinWidth = 44,
            HorizontalContentAlignment = HorizontalAlignment.Center
        };

        bool next = !state;
        pill.Click += (_, _) => onChanged(next);

        Grid.SetColumn(lbl, 0);
        Grid.SetColumn(pill, 1);
        grid.Children.Add(lbl);
        grid.Children.Add(pill);
        return grid;
    }

    private static Grid MakeDropdownRow(
        string label,
        string currentValue,
        string[] options,
        IBrush bgBrush,
        IBrush borderBrush,
        IBrush accentBrush,
        IBrush textColor,
        FontFamily font,
        Action<string> onSelected)
    {
        var grid = new Grid { ColumnDefinitions = new ColumnDefinitions("*,Auto") };
        var lbl = new TextBlock
        {
            Text = label,
            FontSize = 12,
            Foreground = textColor,
            FontFamily = font,
            VerticalAlignment = VerticalAlignment.Center
        };

        var trigger = new Button
        {
            Content = $"{currentValue}  ▾",
            FontSize = 11,
            FontFamily = font,
            Foreground = textColor,
            Background = bgBrush,
            BorderBrush = accentBrush,
            BorderThickness = new Thickness(1),
            CornerRadius = new CornerRadius(14),
            Padding = new Thickness(10, 3)
        };

        var menuStack = new StackPanel { Spacing = 2, MinWidth = 110 };
        var popup = new Popup
        {
            PlacementTarget = trigger,
            Placement = PlacementMode.BottomEdgeAlignedRight,
            IsLightDismissEnabled = true,
            Child = new Border
            {
                Background = bgBrush,
                BorderBrush = borderBrush,
                BorderThickness = new Thickness(1),
                CornerRadius = new CornerRadius(8),
                Padding = new Thickness(4),
                Child = menuStack
            }
        };

        foreach (var opt in options)
        {
            bool isCurrent = string.Equals(opt, currentValue, StringComparison.OrdinalIgnoreCase);
            var itemBtn = new Button
            {
                Content = opt,
                FontSize = 11,
                FontWeight = isCurrent ? FontWeight.Bold : FontWeight.Normal,
                FontFamily = font,
                Foreground = textColor,
                Background = isCurrent ? accentBrush : Brushes.Transparent,
                BorderThickness = new Thickness(0),
                CornerRadius = new CornerRadius(6),
                HorizontalAlignment = HorizontalAlignment.Stretch,
                HorizontalContentAlignment = HorizontalAlignment.Left,
                Padding = new Thickness(8, 4)
            };
            itemBtn.Click += (_, _) =>
            {
                popup.IsOpen = false;
                onSelected(opt);
            };
            menuStack.Children.Add(itemBtn);
        }

        trigger.Click += (_, _) => popup.IsOpen = !popup.IsOpen;

        Grid.SetColumn(lbl, 0);
        Grid.SetColumn(trigger, 1);
        grid.Children.Add(lbl);
        grid.Children.Add(trigger);
        grid.Children.Add(popup);
        return grid;
    }

    private static Button MakeActionButton(string label, IBrush bg, IBrush border, IBrush fg, FontFamily font, Action onClick)
    {
        var btn = new Button
        {
            Content = label,
            FontSize = 12,
            FontFamily = font,
            Foreground = fg,
            Background = bg,
            BorderBrush = border,
            BorderThickness = new Thickness(1),
            CornerRadius = new CornerRadius(8),
            HorizontalAlignment = HorizontalAlignment.Stretch,
            HorizontalContentAlignment = HorizontalAlignment.Center,
            Padding = new Thickness(8, 5)
        };
        btn.Click += (_, _) => onClick();
        return btn;
    }
}