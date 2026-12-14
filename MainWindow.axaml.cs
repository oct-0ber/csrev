using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Linq;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Threading;
using Newtonsoft.Json;

namespace csrev;

public partial class MainWindow : Window
{
    public MainWindow()
    {
        Title = "C#REV";
        Width = 1100;
        Height = 700;

        var themePaths = Directory.Exists("themes") ? Directory.GetFiles("themes", "*.json").ToList() : new List<string>();
        var localePaths = Directory.Exists("locales") ? Directory.GetFiles("locales", "*.json").ToList() : new List<string>();
        var soundDirs = Directory.Exists("assets/sounds")
            ? Directory.GetDirectories("assets/sounds")
                .Where(dir => Directory.GetFiles(dir)
                    .Any(file => new[] { ".mp3", ".wav", ".ogg" }
                        .Contains(Path.GetExtension(file), StringComparer.OrdinalIgnoreCase)))
                .ToList()
            : new List<string>();
        var fontFiles = Directory.Exists("assets/fonts")
            ? Directory.GetFiles("assets/fonts", "*.ttf")
                .Select(Path.GetFileName)
                .Where(f => f != null && !f.StartsWith("MaterialSymbols", StringComparison.OrdinalIgnoreCase))
                .Cast<string>().ToList()
            : new List<string>();

        int themeIdx = Math.Max(0, themePaths.FindIndex(p => p.Contains("csrev", StringComparison.OrdinalIgnoreCase)));
        int localeIdx = Math.Max(0, localePaths.FindIndex(p => p.Contains("en", StringComparison.OrdinalIgnoreCase)));
        int soundIdx = Math.Max(0, soundDirs.FindIndex(p => p.Contains("srev", StringComparison.OrdinalIgnoreCase)));
        int fontIdx = Math.Max(0, fontFiles.FindIndex(f => f.Contains("Regular", StringComparison.OrdinalIgnoreCase)));

        ThemeData currentTheme = themePaths.Count > 0
            ? JsonConvert.DeserializeObject<ThemeData>(File.ReadAllText(themePaths[themeIdx])) ?? new ThemeData()
            : new ThemeData();
        LocaleData currentLocale = localePaths.Count > 0
            ? JsonConvert.DeserializeObject<LocaleData>(File.ReadAllText(localePaths[localeIdx])) ?? new LocaleData()
            : new LocaleData();
        SoundData currentSound = (soundDirs.Count > 0 && File.Exists(Path.Combine(soundDirs[soundIdx], "pack.json")))
            ? JsonConvert.DeserializeObject<SoundData>(File.ReadAllText(Path.Combine(soundDirs[soundIdx], "pack.json"))) ?? new SoundData()
            : new SoundData();

        FontFamily activeFont = fontFiles.Count > 0
            ? new FontFamily($"avares://csrev/assets/fonts/{fontFiles[fontIdx]}#Google Sans")
            : FontFamily.Default;
        var iconFont = new FontFamily("avares://csrev/assets/fonts/MaterialSymbols.ttf#Material Symbols Rounded");

        var quakes = new List<EarthquakeEvent>();
        int activeQuakeIdx = 0;
        int activeTab = 0;
        bool settingsOpen = false;

        var rootGrid = new Grid();
        var map = new SeismicMapCanvas { _Theme = currentTheme };
        map.FontPath = fontFiles.Count > 0
            ? $"assets/fonts/{fontFiles[fontIdx]}"
            : map.FontPath;
        rootGrid.Children.Add(map);

        var clockText = new TextBlock { Text = DateTime.Now.ToString("HH:mm:ss", CultureInfo.InvariantCulture), FontSize = 16, FontWeight = FontWeight.Bold };
        var connText = new TextBlock { Text = currentLocale.Stprog, FontSize = 12, VerticalAlignment = VerticalAlignment.Center };
        var topPill = new Border
        {
            CornerRadius = new CornerRadius(10),
            BorderThickness = new Thickness(1),
            Padding = new Thickness(12, 8),
            Margin = new Thickness(16),
            HorizontalAlignment = HorizontalAlignment.Left,
            VerticalAlignment = VerticalAlignment.Top,
            Child = new StackPanel
            {
                Orientation = Orientation.Horizontal,
                Spacing = 10,
                Children = { clockText, connText }
            }
        };
        rootGrid.Children.Add(topPill);

        var tabContentHost = new ContentControl();
        var historyStack = new StackPanel { Spacing = 4 };

        Button MakeRailBtn(string iconName, string tip)
        {
            var b = new Button
            {
                Content = iconName,
                FontFamily = iconFont,
                FontSize = 18,
                Width = 32,
                Height = 30,
                Padding = new Thickness(0),
                HorizontalContentAlignment = HorizontalAlignment.Center,
                VerticalContentAlignment = VerticalAlignment.Center,
                CornerRadius = new CornerRadius(6)
            };
            ToolTip.SetTip(b, tip);
            return b;
        }

        var btnTabQuake = MakeRailBtn("public", "Latest Quake");
        var btnTabShake = MakeRailBtn("vital_signs", "Realtime Shaking");
        var btnTabTsunami = MakeRailBtn("tsunami", "Tsunami Info");
        var btnSettings = MakeRailBtn("settings", "Settings");

        var railStack = new StackPanel
        {
            Spacing = 4,
            Margin = new Thickness(8, 0, 0, 0),
            Children = { btnTabQuake, btnTabShake, btnTabTsunami, btnSettings }
        };

        var mainCardGrid = new Grid { ColumnDefinitions = new ColumnDefinitions("*,Auto") };
        Grid.SetColumn(tabContentHost, 0);
        Grid.SetColumn(railStack, 1);
        mainCardGrid.Children.Add(tabContentHost);
        mainCardGrid.Children.Add(railStack);

        var heroCard = new Border
        {
            CornerRadius = new CornerRadius(10),
            BorderThickness = new Thickness(1),
            Padding = new Thickness(12),
            Child = mainCardGrid
        };

        EarthquakeEvent? activeEew = null;
        List<string> shakingPrefs = new();
        var leftHudColumn = new StackPanel
        {
            Width = 390,
            Spacing = 6,
            VerticalAlignment = VerticalAlignment.Bottom,
            Children = { heroCard, historyStack }
        };

        var btnZoomIn = MakeRailBtn("add", "Zoom In");
        var btnZoomOut = MakeRailBtn("remove", "Zoom Out");
        var btnFocus = MakeRailBtn("fullscreen", "Focus Epicenter");
        btnZoomIn.Width = btnZoomOut.Width = btnFocus.Width = 36;
        btnZoomIn.Height = btnZoomOut.Height = btnFocus.Height = 36;

        btnZoomIn.Click += (_, _) => map.ZoomBy(1.25);
        btnZoomOut.Click += (_, _) => map.ZoomBy(0.8);
        btnFocus.Click += (_, _) =>
        {
            if (activeTab == 1 && activeEew != null)
                map.FocusOn(activeEew.Longitude, activeEew.Latitude, 110.0);
            else if (activeTab == 1 && shakingPrefs.Count > 0)
                map.FocusOnStations(map.KyoshinDots.Where(station => station.Shindo != "0"));
            else if (activeTab == 0 && quakes.Count > 0)
            {
                var q = quakes[Math.Clamp(activeQuakeIdx, 0, quakes.Count - 1)];
                map.FocusOn(q.Longitude, q.Latitude, 85.0);
            }
        };

        var zoomStack = new StackPanel
        {
            VerticalAlignment = VerticalAlignment.Bottom,
            Spacing = 4,
            Children = { btnZoomIn, btnZoomOut, btnFocus }
        };

        var settingsStack = new StackPanel { Spacing = 8 };
        var settingsCard = new Border
        {
            Width = 280,
            CornerRadius = new CornerRadius(10),
            BorderThickness = new Thickness(1),
            Padding = new Thickness(14),
            VerticalAlignment = VerticalAlignment.Bottom,
            IsVisible = false,
            Child = settingsStack
        };

        var bottomContainer = new StackPanel
        {
            Orientation = Orientation.Horizontal,
            HorizontalAlignment = HorizontalAlignment.Left,
            VerticalAlignment = VerticalAlignment.Bottom,
            Margin = new Thickness(16),
            Spacing = 8,
            Children = { leftHudColumn, zoomStack, settingsCard }
        };
        rootGrid.Children.Add(bottomContainer);

        bool p2pConnected = false;
        bool wolfxConnected = false;
        bool tsunamiConnected = false;
        string lastAnnouncedId = "";
        string lastTsunamiSignature = "";
        TsunamiAlert? tsunamiAlert = null;
        bool wasShaking = false;
        var announcedEewReports = new HashSet<string>();
        var noStations = new List<StationPoint>();

        string FormatLocation(string raw) => currentLocale.TranslatePrefecture(raw);
        string FormatMag(double mag) => $"M{mag.ToString("0.0", CultureInfo.InvariantCulture)}";

        void RefreshUI()
        {
            var bgBrush = SafeBrush(currentTheme.Bg, "#CC0D131A");
            var borderBrush = SafeBrush(currentTheme.Uiborder, "#30363D");
            var textBrush = SafeBrush(currentTheme.Text, "#FFFFFF");
            var subTextBrush = SafeBrush(currentTheme.Subtext, "#b9b9b9");
            var accentBrush = SafeBrush(currentTheme.Accent, "#7C3AED");

            topPill.Background = heroCard.Background = settingsCard.Background = bgBrush;
            topPill.BorderBrush = heroCard.BorderBrush = settingsCard.BorderBrush = borderBrush;

            clockText.Foreground = connText.Foreground = subTextBrush;
            clockText.FontFamily = connText.FontFamily = activeFont;
            connText.Text = p2pConnected || tsunamiConnected || wolfxConnected
                ? currentLocale.Stcon
                : currentLocale.Stprog;

            foreach (var b in new[] { btnTabQuake, btnTabShake, btnTabTsunami, btnSettings, btnZoomIn, btnZoomOut, btnFocus })
            {
                b.Background = bgBrush;
                b.BorderBrush = borderBrush;
                b.Foreground = textBrush;
                b.FontFamily = iconFont;
            }
            var activeRailBtn = activeTab switch { 0 => btnTabQuake, 1 => btnTabShake, _ => btnTabTsunami };
            activeRailBtn.BorderBrush = accentBrush;
            if (settingsOpen) btnSettings.BorderBrush = accentBrush;

            var q = activeTab == 0 && quakes.Count > 0
                ? quakes[Math.Clamp(activeQuakeIdx, 0, quakes.Count - 1)]
                : null;
            var visibleEew = activeTab == 1 ? activeEew : null;
            map.EpicenterLon = visibleEew?.Longitude ?? q?.Longitude ?? 138.0;
            map.EpicenterLat = visibleEew?.Latitude ?? q?.Latitude ?? 36.5;
            map.ShowKyoshin = (activeTab == 1);
            map.ShowEpicenter = (activeTab == 0 && q != null) || visibleEew != null;
            map.ShowWaves = visibleEew?.IsActiveEew == true;
            bool hasActiveDetectionOrEew = activeEew != null || shakingPrefs.Count > 0;
            map.ShowNumberedBadges = hasActiveDetectionOrEew;
            map.ActiveStations = activeTab == 0 && q != null ? q.Stations : noStations;
            map.InvalidateVisual();
            btnFocus.IsVisible = q != null || visibleEew != null || (activeTab == 1 && shakingPrefs.Count > 0);

            if (activeTab == 0 && q != null)
            {
                var (siFill, siBorder) = GetShindoColors(currentTheme, q.MaxShindo);
                var shindoBox = new Border
                {
                    Width = 78,
                    Height = 78,
                    CornerRadius = new CornerRadius(6),
                    Background = SafeBrush(siFill, "#3098BD"),
                    BorderBrush = SafeBrush(siBorder, "#FFFFFF"),
                    BorderThickness = new Thickness(1.5),
                    Child = new StackPanel
                    {
                        VerticalAlignment = VerticalAlignment.Center,
                        HorizontalAlignment = HorizontalAlignment.Center,
                        Children =
                        {
                            new TextBlock { Text = q.MaxShindo, FontSize = 36, FontWeight = FontWeight.Bold, Foreground = textBrush, FontFamily = activeFont, HorizontalAlignment = HorizontalAlignment.Center, Margin = new Thickness(0, -4, 0, -4) },
                            new TextBlock { Text = currentLocale.Mshindo, FontSize = 9, Foreground = textBrush, FontFamily = activeFont, HorizontalAlignment = HorizontalAlignment.Center }
                        }
                    }
                };
                string tsuText = q.TsunamiLevel switch
                {
                    "fct" => currentLocale.Tsufct,
                    "adv" => currentLocale.Tsuadv,
                    "wrn" => currentLocale.Tsuwrn,
                    "mwrn" => currentLocale.Tsumwrn,
                    _ => currentLocale.Notsu
                };
                var infoCol = new StackPanel
                {
                    Margin = new Thickness(12, 0, 0, 0),
                    VerticalAlignment = VerticalAlignment.Center,
                    Spacing = 4,
                    Children =
                    {
                        new TextBlock
                        {
                            Text = FormatLocation(q.Hypocenter),
                            FontSize = 18,
                            FontWeight = FontWeight.Bold,
                            Foreground = textBrush,
                            FontFamily = activeFont,
                            TextTrimming = TextTrimming.CharacterEllipsis,
                            MaxLines = 1
                        },
                        new StackPanel
                        {
                            Orientation = Orientation.Horizontal,
                            Spacing = 12,
                            Children =
                            {
                                MakeMetricPill(FormatMag(q.Magnitude), SafeBrush(currentTheme.Swave, "#FF2A55"), textBrush, activeFont),
                                MakeMetricPill(q.Depth, SafeBrush(currentTheme.Pwave, "#00E5FF"), textBrush, activeFont)
                            }
                        },
                        new TextBlock { Text = tsuText, FontSize = 12, Foreground = subTextBrush, Opacity = 0.85, FontFamily = activeFont, TextTrimming = TextTrimming.CharacterEllipsis },
                        new TextBlock { Text = q.Time.ToString("M/d/yyyy   HH:mm:ss", CultureInfo.InvariantCulture), FontSize = 12, Foreground = subTextBrush, Opacity = 0.75, FontFamily = activeFont }
                    }
                };
                var heroGrid = new Grid { ColumnDefinitions = new ColumnDefinitions("Auto,*") };
                Grid.SetColumn(shindoBox, 0);
                Grid.SetColumn(infoCol, 1);
                heroGrid.Children.Add(shindoBox);
                heroGrid.Children.Add(infoCol);
                tabContentHost.Content = heroGrid;
            }
            else if (activeTab == 0)
            {
                tabContentHost.Content = new TextBlock
                {
                    Text = currentLocale.NoQuakeData,
                    Foreground = subTextBrush,
                    FontFamily = activeFont,
                    VerticalAlignment = VerticalAlignment.Center
                };
            }
            else if (activeTab == 1)
            {
                var shakeStack = new StackPanel
                {
                    Spacing = 4,
                    VerticalAlignment = VerticalAlignment.Center
                };

                if (activeEew != null)
                {
                    shakeStack.Children.Add(new TextBlock
                    {
                        Text = activeEew.IsWarning ? currentLocale.Eewwrn : currentLocale.Eewfct,
                        FontSize = 18,
                        FontWeight = FontWeight.Bold,
                        Foreground = SafeBrush(currentTheme.Swave, "#FF2A55"),
                        FontFamily = activeFont
                    });
                    shakeStack.Children.Add(new TextBlock
                    {
                        Text = FormatLocation(activeEew.Hypocenter),
                        FontSize = 14,
                        Foreground = textBrush,
                        FontFamily = activeFont,
                        TextTrimming = TextTrimming.CharacterEllipsis
                    });
                    shakeStack.Children.Add(new TextBlock
                    {
                        Text = $"{FormatMag(activeEew.Magnitude)}  {activeEew.MaxShindo}  {currentLocale.Rnum} {activeEew.ReportNumber}",
                        FontSize = 12,
                        Foreground = subTextBrush,
                        FontFamily = activeFont
                    });
                }

                if (shakingPrefs.Count == 0)
                {
                    shakeStack.Children.Add(new TextBlock
                    {
                        Text = currentLocale.Uishake,
                        FontSize = 20,
                        FontWeight = FontWeight.Bold,
                        Foreground = textBrush,
                        FontFamily = activeFont
                    });
                    shakeStack.Children.Add(new TextBlock
                    {
                        Text = currentLocale.Noshake,
                        FontSize = 13,
                        Foreground = subTextBrush,
                        FontFamily = activeFont
                    });
                }
                else
                {
                    shakeStack.Children.Add(new TextBlock
                    {
                        Text = currentLocale.Dtctshake,
                        FontSize = 20,
                        FontWeight = FontWeight.Bold,
                        Foreground = SafeBrush(currentTheme.Swave, "#FF2A55"),
                        FontFamily = activeFont
                    });

                    foreach (var pref in shakingPrefs.Take(6))
                    {
                        shakeStack.Children.Add(new TextBlock
                        {
                            Text = $"• {FormatLocation(pref)}",
                            FontSize = 13,
                            Foreground = textBrush,
                            FontFamily = activeFont
                        });
                    }
                }

                tabContentHost.Content = shakeStack;
            }
            else
            {
                var tsunamiStack = new StackPanel
                {
                    Spacing = 6,
                    VerticalAlignment = VerticalAlignment.Center
                };
                tsunamiStack.Children.Add(new TextBlock
                {
                    Text = currentLocale.Uitsu,
                    FontSize = 20,
                    FontWeight = FontWeight.Bold,
                    Foreground = textBrush,
                    FontFamily = activeFont
                });

                if (tsunamiAlert?.HasThreat == true)
                {
                    string levelText = tsunamiAlert.Level switch
                    {
                        "fct" => currentLocale.Tsufct,
                        "adv" => currentLocale.Tsuadv,
                        "wrn" => currentLocale.Tsuwrn,
                        "mwrn" => currentLocale.Tsumwrn,
                        _ => currentLocale.Notsu
                    };
                    IBrush levelBrush = tsunamiAlert.Level is "wrn" or "mwrn"
                        ? SafeBrush(currentTheme.Swave, "#FF2A55")
                        : accentBrush;
                    tsunamiStack.Children.Add(new TextBlock
                    {
                        Text = levelText,
                        FontSize = 16,
                        FontWeight = FontWeight.Bold,
                        Foreground = levelBrush,
                        FontFamily = activeFont
                    });

                    if (tsunamiAlert.IssuedAt != default)
                    {
                        tsunamiStack.Children.Add(new TextBlock
                        {
                            Text = tsunamiAlert.IssuedAt.ToLocalTime().ToString("M/d/yyyy   HH:mm:ss", CultureInfo.InvariantCulture),
                            FontSize = 11,
                            Foreground = subTextBrush,
                            FontFamily = activeFont
                        });
                    }

                    foreach (var area in tsunamiAlert.Areas.Take(6))
                    {
                        string areaLevel = area.Grade switch
                        {
                            "MajorWarning" => currentLocale.Tsumwrn,
                            "Warning" => currentLocale.Tsuwrn,
                            "Watch" => currentLocale.Tsuadv,
                            _ => currentLocale.Tsufct
                        };
                        tsunamiStack.Children.Add(new TextBlock
                        {
                            Text = $"{(area.Immediate ? "! " : "")}{FormatLocation(area.Name)} — {areaLevel}",
                            FontSize = 12,
                            Foreground = textBrush,
                            FontFamily = activeFont,
                            TextTrimming = TextTrimming.CharacterEllipsis
                        });
                    }
                }
                else
                {
                    tsunamiStack.Children.Add(new TextBlock
                    {
                        Text = tsunamiConnected || tsunamiAlert?.Cancelled == true
                            ? currentLocale.Notsu
                            : currentLocale.Stdcon,
                        FontSize = 13,
                        Foreground = subTextBrush,
                        Opacity = 0.85,
                        FontFamily = activeFont
                    });
                }

                tabContentHost.Content = tsunamiStack;
            }

            historyStack.Children.Clear();
            historyStack.IsVisible = (activeTab == 0);
            for (int i = 0; i < quakes.Count; i++)
            {
                if (i == activeQuakeIdx) continue;
                int capturedIdx = i;
                var hq = quakes[i];
                var (hFill, _) = GetShindoColors(currentTheme, hq.MaxShindo);
                bool strong = hq.MaxShindo is "4" or "5-" or "5+" or "6-" or "6+" or "7";
                var rowGrid = new Grid { ColumnDefinitions = new ColumnDefinitions("36,*,62,68") };
                var shindoCell = new TextBlock { Text = hq.MaxShindo, FontSize = 18, FontWeight = FontWeight.Bold, Foreground = textBrush, FontFamily = activeFont, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center };
                var locCell = new TextBlock
                {
                    Text = FormatLocation(hq.Hypocenter),
                    FontSize = 14,
                    Foreground = textBrush,
                    FontFamily = activeFont,
                    VerticalAlignment = VerticalAlignment.Center,
                    Margin = new Thickness(6, 0),
                    TextTrimming = TextTrimming.CharacterEllipsis,
                    MaxLines = 1
                };
                var magCell = MakeMetricPill(FormatMag(hq.Magnitude), SafeBrush(currentTheme.Swave, "#FF2A55"), textBrush, activeFont, 12);
                var depCell = MakeMetricPill(hq.Depth, SafeBrush(currentTheme.Pwave, "#00E5FF"), textBrush, activeFont, 12);
                Grid.SetColumn(shindoCell, 0);
                Grid.SetColumn(locCell, 1);
                Grid.SetColumn(magCell, 2);
                Grid.SetColumn(depCell, 3);
                rowGrid.Children.Add(shindoCell);
                rowGrid.Children.Add(locCell);
                rowGrid.Children.Add(magCell);
                rowGrid.Children.Add(depCell);
                var rowBtn = new Button
                {
                    HorizontalAlignment = HorizontalAlignment.Stretch,
                    Padding = new Thickness(8, 6),
                    CornerRadius = new CornerRadius(8),
                    Background = strong ? new SolidColorBrush(SafeBrush(hFill, "#E67E22").Color, 0.35) : bgBrush,
                    BorderBrush = borderBrush,
                    BorderThickness = new Thickness(1),
                    Content = rowGrid
                };
                rowBtn.Click += (_, _) =>
                {
                    activeQuakeIdx = capturedIdx;
                    map.FocusOn(quakes[capturedIdx].Longitude, quakes[capturedIdx].Latitude, 85.0);
                    RefreshUI();
                };

                historyStack.Children.Add(rowBtn);
            }

            settingsStack.Children.Clear();
            settingsStack.Children.Add(MakePillRow(currentLocale.Theme, $"{currentTheme.Name}  ▶", accentBrush, subTextBrush, activeFont, () =>
            {
                if (themePaths.Count == 0) return;
                themeIdx = (themeIdx + 1) % themePaths.Count;
                currentTheme = JsonConvert.DeserializeObject<ThemeData>(File.ReadAllText(themePaths[themeIdx])) ?? new ThemeData();
                map._Theme = currentTheme;
                RefreshUI();
            }));
            settingsStack.Children.Add(MakePillRow(currentLocale.Lang, $"{currentLocale.Name}  ▶", accentBrush, subTextBrush, activeFont, () =>
            {
                if (localePaths.Count == 0) return;
                localeIdx = (localeIdx + 1) % localePaths.Count;
                currentLocale = JsonConvert.DeserializeObject<LocaleData>(File.ReadAllText(localePaths[localeIdx])) ?? new LocaleData();
                RefreshUI();
            }));
            settingsStack.Children.Add(MakePillRow(currentLocale.Soundpack, $"{currentSound.Name}  ▶", accentBrush, subTextBrush, activeFont, () =>
            {
                if (soundDirs.Count == 0) return;
                soundIdx = (soundIdx + 1) % soundDirs.Count;
                var packFile = Path.Combine(soundDirs[soundIdx], "pack.json");
                currentSound = File.Exists(packFile) ? JsonConvert.DeserializeObject<SoundData>(File.ReadAllText(packFile)) ?? new SoundData() : new SoundData();
                RefreshUI();
            }));
            if (fontFiles.Count > 1)
            {
                settingsStack.Children.Add(MakePillRow(currentLocale.Font, $"{Path.GetFileNameWithoutExtension(fontFiles[fontIdx])}  ▶", accentBrush, subTextBrush, activeFont, () =>
                {
                    fontIdx = (fontIdx + 1) % fontFiles.Count;
                    var fName = fontFiles[fontIdx];
                    activeFont = new FontFamily($"avares://csrev/assets/fonts/{fName}#Google Sans");
                    map.FontPath = $"assets/fonts/{fName}";
                    RefreshUI();
                }));
            };
            var folderBtn = new Button
            {
                Content = MakeIconLabel("folder_open", currentLocale.Afolder, iconFont, activeFont, textBrush),
                HorizontalAlignment = HorizontalAlignment.Stretch,
                HorizontalContentAlignment = HorizontalAlignment.Center,
                CornerRadius = new CornerRadius(8),
                Background = bgBrush,
                BorderBrush = borderBrush,
                BorderThickness = new Thickness(1),
                Padding = new Thickness(10, 6)
            };
            folderBtn.Click += (_, _) => Process.Start(new ProcessStartInfo("explorer.exe", Path.GetFullPath("assets")) { UseShellExecute = true });
            settingsStack.Children.Add(folderBtn);
        }

        btnTabQuake.Click += (_, _) => { activeTab = 0; RefreshUI(); };
        btnTabShake.Click += (_, _) => { activeTab = 1; RefreshUI(); };
        btnTabTsunami.Click += (_, _) => { activeTab = 2; RefreshUI(); };
        btnSettings.Click += (_, _) =>
        {
            settingsOpen = !settingsOpen;
            settingsCard.IsVisible = settingsOpen;
            RefreshUI();
        };

        var clockTimer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(1) };
        clockTimer.Tick += (_, _) => clockText.Text = DateTime.Now.ToString("HH:mm:ss", CultureInfo.InvariantCulture);
        clockTimer.Start();

        var cts = new System.Threading.CancellationTokenSource();
        Closed += (_, _) =>
        {
            clockTimer.Stop();
            cts.Cancel();
            cts.Dispose();
        };

        async void LoadLiveQuakes()
        {
            try
            {
                var live = await P2PQuakeService.FetchLatestQuakesAsync(5);
                p2pConnected = true;
                if (live.Count > 0)
                {
                    bool isNewQuake = !string.IsNullOrEmpty(lastAnnouncedId) && live[0].Id != lastAnnouncedId;
                    quakes.Clear();
                    quakes.AddRange(live);
                    if (activeEew != null)
                        quakes.RemoveAll(q => q.Id == activeEew.Id);
                    activeQuakeIdx = 0;

                    if (isNewQuake)
                    {
                        if (activeEew == null && tsunamiAlert?.HasThreat != true)
                        {
                            activeTab = live[0].TsunamiLevel == "none" ? 0 : 2;
                            map.FocusOn(live[0].Longitude, live[0].Latitude, 85.0);
                        }
                        if (soundDirs.Count > 0)
                            _ = SoundService.PlayQuakeAlertAsync(soundDirs[soundIdx], currentSound, live[0]);
                    }
                    lastAnnouncedId = live[0].Id;
                    RefreshUI();
                }
                else
                    RefreshUI();
            }
            catch (Exception ex)
            {
                p2pConnected = false;
                RefreshUI();
                Console.WriteLine($"P2PQuake error: {ex.Message}");
            }
        }

        WolfxService.OnConnectionChanged += connected =>
            Dispatcher.UIThread.Post(() => { wolfxConnected = connected; RefreshUI(); });

        WolfxService.OnEewReceived += eew =>
            Dispatcher.UIThread.Post(() =>
            {
                string reportKey = $"{eew.Id}:{eew.ReportNumber}";
                bool newReport = !string.IsNullOrEmpty(eew.Id) && announcedEewReports.Add(reportKey);
                bool newEvent = activeEew == null || activeEew.Id != eew.Id;

                if (eew.IsActiveEew)
                {
                    activeEew = eew;
                    int historyIdx = quakes.FindIndex(q => !string.IsNullOrEmpty(q.Id) && q.Id == eew.Id);
                    if (historyIdx >= 0)
                        quakes.RemoveAt(historyIdx);
                    activeQuakeIdx = quakes.Count == 0 ? 0 : Math.Clamp(activeQuakeIdx, 0, quakes.Count - 1);

                    if (newReport)
                    {
                        if (tsunamiAlert?.HasThreat != true)
                            activeTab = 1;
                        if (newEvent)
                            map.FocusOn(eew.Longitude, eew.Latitude, 110.0);
                    }
                }
                else
                {
                    if (activeEew != null && activeEew.Id == eew.Id)
                        activeEew = null;

                    int existingIdx = quakes.FindIndex(q => !string.IsNullOrEmpty(q.Id) && q.Id == eew.Id);
                    if (existingIdx >= 0)
                        quakes[existingIdx] = eew;
                    else
                        quakes.Insert(0, eew);

                    activeQuakeIdx = 0;
                    if (newReport && tsunamiAlert?.HasThreat != true)
                    {
                        activeTab = 0;
                        map.FocusOn(eew.Longitude, eew.Latitude, 85.0);
                    }
                }

                if (newReport && soundDirs.Count > 0)
                    _ = SoundService.PlayQuakeAlertAsync(soundDirs[soundIdx], currentSound, eew);
                RefreshUI();
            });

        _ = WolfxService.StartListeningAsync(cts.Token);

        LoadLiveQuakes();
        var apiTimer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(30) };
        apiTimer.Tick += (_, _) => LoadLiveQuakes();
        apiTimer.Start();

        bool kmoniFetchInProgress = false;
        var kmoniTimer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(2) };
        kmoniTimer.Tick += async (_, _) =>
        {
            if (kmoniFetchInProgress) return;
            kmoniFetchInProgress = true;
            try
            {
                var (dots, prefs) = await KyoshinService.FetchRealtimeAsync();
                if (dots.Count > 0)
                {
                    map.KyoshinDots = dots;
                    bool shakingStarted = !wasShaking && prefs.Count > 0;
                    wasShaking = prefs.Count > 0;
                    shakingPrefs = prefs;
                    if (shakingStarted && tsunamiAlert?.HasThreat != true)
                    {
                        activeTab = 1;
                        map.FocusOnStations(dots.Where(station => station.Shindo != "0"));
                    }
                    map.InvalidateVisual();
                    if (activeTab == 1 || shakingStarted) RefreshUI();
                }
            }
            catch (Exception ex)
            {
                Console.WriteLine($"Kyoshin error: {ex.Message}");
            }
            finally
            {
                kmoniFetchInProgress = false;
            }
        };
        kmoniTimer.Start();

        bool tsunamiFetchInProgress = false;
        async void LoadLatestTsunami()
        {
            if (tsunamiFetchInProgress)
                return;

            tsunamiFetchInProgress = true;
            try
            {
                bool previousThreat = tsunamiAlert?.HasThreat == true;
                var latest = await P2PQuakeService.FetchLatestTsunamiAsync();
                tsunamiConnected = true;
                if (latest != null)
                    tsunamiAlert = latest;

                string signature = tsunamiAlert?.Signature ?? "";
                if (!string.IsNullOrEmpty(signature) && signature != lastTsunamiSignature)
                {
                    if (tsunamiAlert?.HasThreat == true || (previousThreat && tsunamiAlert?.Cancelled == true))
                    {
                        activeTab = 2;
                        if (soundDirs.Count > 0 && tsunamiAlert != null)
                            _ = SoundService.PlayTsunamiAlertAsync(soundDirs[soundIdx], currentSound, tsunamiAlert);
                    }
                }
                lastTsunamiSignature = signature;
                RefreshUI();
            }
            catch (Exception ex)
            {
                tsunamiConnected = false;
                RefreshUI();
                Console.WriteLine($"P2PQuake tsunami error: {ex.Message}");
            }
            finally
            {
                tsunamiFetchInProgress = false;
            }
        }

        LoadLatestTsunami();
        var tsunamiTimer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(30) };
        tsunamiTimer.Tick += (_, _) => LoadLatestTsunami();
        tsunamiTimer.Start();

        RefreshUI();
        Content = rootGrid;
    }

    private static StackPanel MakeIconLabel(string iconName, string label, FontFamily iconFont, FontFamily textFont, IBrush textColor)
    {
        return new StackPanel
        {
            Orientation = Orientation.Horizontal,
            Spacing = 6,
            Children =
            {
                new TextBlock { Text = iconName, FontFamily = iconFont, FontSize = 16, Foreground = textColor, VerticalAlignment = VerticalAlignment.Center },
                new TextBlock { Text = label, FontFamily = textFont, FontSize = 13, Foreground = textColor, VerticalAlignment = VerticalAlignment.Center }
            }
        };
    }

    private static StackPanel MakeMetricPill(string label, IBrush barColor, IBrush textColor, FontFamily font, double fontSize = 15)
    {
        return new StackPanel
        {
            Orientation = Orientation.Horizontal,
            Spacing = 5,
            VerticalAlignment = VerticalAlignment.Center,
            Children =
            {
                new Border { Width = 3, Height = fontSize + 2, CornerRadius = new CornerRadius(1.5), Background = barColor },
                new TextBlock { Text = label, FontSize = fontSize, FontWeight = FontWeight.Medium, Foreground = textColor, FontFamily = font, VerticalAlignment = VerticalAlignment.Center }
            }
        };
    }

    private static Grid MakePillRow(string label, string pillText, IBrush accent, IBrush textColor, FontFamily font, Action onClick)
    {
        var grid = new Grid { ColumnDefinitions = new ColumnDefinitions("*,Auto") };
        var lbl = new TextBlock { Text = label, FontSize = 12, Foreground = textColor, FontFamily = font, VerticalAlignment = VerticalAlignment.Center };
        var pill = new Button
        {
            Content = pillText,
            FontSize = 12,
            FontFamily = font,
            Foreground = textColor,
            BorderBrush = accent,
            BorderThickness = new Thickness(1),
            CornerRadius = new CornerRadius(14),
            Padding = new Thickness(10, 4)
        };
        pill.Click += (_, _) => onClick();
        Grid.SetColumn(lbl, 0);
        Grid.SetColumn(pill, 1);
        grid.Children.Add(lbl);
        grid.Children.Add(pill);
        return grid;
    }

    private static ISolidColorBrush SafeBrush(string hex, string fallback)
    {
        try { return SolidColorBrush.Parse(hex); }
        catch { return SolidColorBrush.Parse(fallback); }
    }

    private static (string fill, string border) GetShindoColors(ThemeData t, string shindo) => shindo switch
    {
        "0" => (t.Si0, t.Bsi0),
        "1" => (t.Si1, t.Bsi1),
        "2" => (t.Si2, t.Bsi2),
        "3" => (t.Si3, t.Bsi3),
        "4" => (t.Si4, t.Bsi4),
        "5-" => (t.Si5low, t.Bsi5low),
        "5+" => (t.Si5up, t.Bsi5up),
        "6-" => (t.Si6low, t.Bsi6low),
        "6+" => (t.Si6up, t.Bsi6up),
        "7" => (t.Si7, t.Bsi7),
        _ => (t.Si0, t.Bsi0)
    };
}