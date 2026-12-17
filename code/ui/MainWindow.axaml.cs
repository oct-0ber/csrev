using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading.Tasks;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Threading;
using Newtonsoft.Json;

namespace csrev;

public partial class MainWindow : Window
{
    private sealed class DebugConsoleWriter : TextWriter
    {
        private readonly TextWriter _original;
        private readonly Action<string> _onLine;
        private readonly string _prefix;
        private readonly StringBuilder _buffer = new();

        public DebugConsoleWriter(TextWriter original, Action<string> onLine, string prefix = "")
        {
            _original = original;
            _onLine = onLine;
            _prefix = prefix;
        }

        public override Encoding Encoding => _original.Encoding;

        public override void Write(char value)
        {
            _original.Write(value);
            if (value == '\n')
                FlushBuffer();
            else if (value != '\r')
                _buffer.Append(value);
        }

        public override void WriteLine(string? value)
        {
            _original.WriteLine(value);
            if (!string.IsNullOrWhiteSpace(value))
                _onLine($"{_prefix}{value}");
        }

        private void FlushBuffer()
        {
            string line = _buffer.ToString();
            _buffer.Clear();
            if (!string.IsNullOrWhiteSpace(line))
                _onLine($"{_prefix}{line}");
        }
    }

    public MainWindow()
    {
        Title = "C#REV";
        Width = 1100;
        Height = 700;

        var themePaths = Directory.Exists("assets/themes") ? Directory.GetFiles("assets/themes", "*.json").ToList() : new List<string>();
        var localePaths = Directory.Exists("assets/locales") ? Directory.GetFiles("assets/locales", "*.json").ToList() : new List<string>();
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
        DateTime lastManualPanUtc = DateTime.MinValue;

        var rootGrid = new Grid();
        var map = new SeismicMapCanvas { _Theme = currentTheme };
        map.FontPath = fontFiles.Count > 0
            ? $"assets/fonts/{fontFiles[fontIdx]}"
            : map.FontPath;
        map.PointerPressed += (_, _) => lastManualPanUtc = DateTime.UtcNow;
        map.PointerWheelChanged += (_, _) => lastManualPanUtc = DateTime.UtcNow;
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
        var historyScroll = new ScrollViewer
        {
            MaxHeight = 250,
            VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
            HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled,
            Content = historyStack
        };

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
        var btnTabShake = MakeRailBtn("earthquake", "Realtime Shaking");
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

        var revertLatestBtn = new Button
        {
            Content = "arrow_back",
            FontFamily = iconFont,
            FontSize = 14,
            Width = 32,
            Height = 24,
            Padding = new Thickness(4, 0),
            HorizontalAlignment = HorizontalAlignment.Left,
            HorizontalContentAlignment = HorizontalAlignment.Center,
            VerticalContentAlignment = VerticalAlignment.Center,
            CornerRadius = new CornerRadius(6),
            Margin = new Thickness(2, 0, 0, 2),
            IsVisible = false,
            Cursor = new Cursor(StandardCursorType.Hand)
        };
        ToolTip.SetTip(revertLatestBtn, "Back to latest");

        EarthquakeEvent? activeEew = null;
        List<string> shakingPrefs = new();
        List<StationPoint> detectedClusterStations = new();
        List<PlumZone> activePlumZones = new();
        double volumeLevel = 1.0;

        var leftHudColumn = new StackPanel
        {
            Width = 390,
            Spacing = 6,
            VerticalAlignment = VerticalAlignment.Bottom,
            Children = { revertLatestBtn, heroCard, historyScroll }
        };

        var settingsStack = new StackPanel { Spacing = 8 };
        var appSettings = AppSettings.Load();
        map.FocusZoom = appSettings.FocusZoom;

        var btnZoomIn = MakeRailBtn("add", "Zoom In");
        var btnZoomOut = MakeRailBtn("remove", "Zoom Out");
        var btnFocus = MakeRailBtn("fullscreen", "Focus Epicenter");
        btnZoomIn.Width = btnZoomOut.Width = btnFocus.Width = 36;
        btnZoomIn.Height = btnZoomOut.Height = btnFocus.Height = 36;

        btnZoomIn.Click += (_, _) => { lastManualPanUtc = DateTime.UtcNow; map.ZoomBy(1.25); };
        btnZoomOut.Click += (_, _) => { lastManualPanUtc = DateTime.UtcNow; map.ZoomBy(0.8); };
        btnFocus.Click += (_, _) =>
        {
            lastManualPanUtc = DateTime.UtcNow;
            if (activeTab == 1 && activeEew != null)
                map.FocusOn(activeEew.Longitude, activeEew.Latitude, appSettings.FocusZoom);
            else if (activeTab == 1 && detectedClusterStations.Count > 0)
                map.FocusOnStations(detectedClusterStations);
            else if (activeTab == 0 && quakes.Count > 0)
            {
                var q = quakes[Math.Clamp(activeQuakeIdx, 0, quakes.Count - 1)];
                map.FocusOn(q.Longitude, q.Latitude, appSettings.FocusZoom);
            }
        };

        var zoomStack = new StackPanel
        {
            VerticalAlignment = VerticalAlignment.Bottom,
            Spacing = 4,
            Children = { btnZoomIn, btnZoomOut, btnFocus }
        };

        bool CanAutoPan() =>
            appSettings.AutoPan &&
            (DateTime.UtcNow - lastManualPanUtc).TotalSeconds >= appSettings.AutoPanCooldownSeconds;

        var settingsBuilder = new SettingsPanelBuilder();
        var settingsCard = new Border
        {
            Width = 310,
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

        var debugOverlay = new DebugOverlay(activeFont)
        {
            Panel = { IsVisible = appSettings.DebugOverlayVisible }
        };
        rootGrid.Children.Add(debugOverlay.Panel);

        // Pipe Console.Out, Console.Error, SoundService logs, and unhandled exceptions into the in-app terminal
        void PostLog(string msg) => Dispatcher.UIThread.Post(() => debugOverlay.Log(msg));
        var origOut = Console.Out;
        var origErr = Console.Error;
        Console.SetOut(new DebugConsoleWriter(origOut, PostLog, ""));
        Console.SetError(new DebugConsoleWriter(origErr, PostLog, "[STDERR] "));
        SoundService.OnLog = PostLog;

        AppDomain.CurrentDomain.UnhandledException += (_, args) =>
        {
            var ex = args.ExceptionObject as Exception;
            PostLog($"[ERROR] Unhandled: {ex?.Message ?? args.ExceptionObject?.ToString()}");
        };
        TaskScheduler.UnobservedTaskException += (_, args) =>
        {
            PostLog($"[ERROR] Task: {args.Exception.GetBaseException().Message}");
            args.SetObserved();
        };

        bool p2pConnected = false;
        bool wolfxConnected = false;
        bool tsunamiConnected = false;
        string lastAnnouncedId = "";
        string lastTsunamiSignature = "";
        TsunamiAlert? tsunamiAlert = null;
        bool wasShaking = false;
        string lastDetectedMaxShindo = "0";
        var announcedEewReports = new HashSet<string>();
        var noStations = new List<StationPoint>();
        bool hasAutoPannedOnStart = false;

        bool isSimulating = false;
        DispatcherTimer? simTimer = null;
        int simStage = 0;

        string FormatLocation(string raw) => currentLocale.TranslatePrefecture(raw);
        string FormatMag(double mag) => $"M{mag.ToString("0.0", CultureInfo.InvariantCulture)}";

        List<StationPoint> BuildSimStations(string maxShindo, double centerLon = 130.75, double centerLat = 32.80, string primaryPref = "熊本県")
        {
            var pts = new List<StationPoint>
            {
                new() { Name = "Center-1", Prefecture = primaryPref, Longitude = centerLon + 0.05, Latitude = centerLat - 0.01, Shindo = maxShindo },
                new() { Name = "Center-2", Prefecture = primaryPref, Longitude = centerLon - 0.04, Latitude = centerLat + 0.02, Shindo = maxShindo },
                new() { Name = "Near-1",   Prefecture = primaryPref, Longitude = centerLon - 0.09, Latitude = centerLat - 0.11, Shindo = maxShindo is "5-" ? "4" : maxShindo },
                new() { Name = "Near-2",   Prefecture = primaryPref, Longitude = centerLon - 0.15, Latitude = centerLat - 0.25, Shindo = maxShindo is "5-" or "4" ? "3" : "2" }
            };

            if (maxShindo is "2" or "3" or "4" or "5-" or "5+" or "6-" or "6+" or "7")
            {
                pts.Add(new() { Name = "Outer-1", Prefecture = primaryPref, Longitude = centerLon + 0.22, Latitude = centerLat + 0.35, Shindo = maxShindo is "5-" ? "4" : "2" });
                pts.Add(new() { Name = "Outer-2", Prefecture = primaryPref, Longitude = centerLon - 0.38, Latitude = centerLat - 0.02, Shindo = maxShindo is "5-" or "4" ? "3" : "1" });
            }
            if (maxShindo is "3" or "4" or "5-" or "5+" or "6-" or "6+" or "7")
            {
                pts.Add(new() { Name = "Far-1", Prefecture = primaryPref, Longitude = centerLon + 0.52, Latitude = centerLat - 0.10, Shindo = maxShindo is "5-" ? "4" : "3" });
                pts.Add(new() { Name = "Far-2", Prefecture = primaryPref, Longitude = centerLon - 0.24, Latitude = centerLat + 0.50, Shindo = maxShindo is "5-" ? "3" : "2" });
                pts.Add(new() { Name = "Far-3", Prefecture = primaryPref, Longitude = centerLon + 0.78, Latitude = centerLat + 0.42, Shindo = maxShindo is "5-" ? "3" : "2" });
            }
            return pts;
        }

        void RefreshUI()
        {
            SoundService.Volume = volumeLevel;
            SoundService.IsMuted = appSettings.MuteSounds || volumeLevel <= 0.001;
            TtsService.Enabled = appSettings.TtsEnabled;
            TtsService.Mode = appSettings.TtsMode;
            TtsService.Rate = appSettings.TtsRate;
            map.FocusZoom = appSettings.FocusZoom;

            var bgBrush = SafeBrush(currentTheme.Bg, "#CC0D131A");
            var borderBrush = SafeBrush(currentTheme.Uiborder, "#30363D");
            var textBrush = SafeBrush(currentTheme.Text, "#FFFFFF");
            var subTextBrush = SafeBrush(currentTheme.Subtext, "#b9b9b9");
            var accentBrush = SafeBrush(currentTheme.Accent, "#7C3AED");

            topPill.Background = heroCard.Background = settingsCard.Background = bgBrush;
            topPill.BorderBrush = heroCard.BorderBrush = settingsCard.BorderBrush = borderBrush;

            revertLatestBtn.Background = bgBrush;
            revertLatestBtn.BorderBrush = borderBrush;
            revertLatestBtn.Foreground = textBrush;
            revertLatestBtn.FontFamily = iconFont;
            revertLatestBtn.IsVisible = activeTab == 0 && quakes.Count > 1 && activeQuakeIdx != 0;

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
            map.EpicenterMagnitude = visibleEew?.Magnitude ?? q?.Magnitude ?? 0.0;
            map.EpicenterDepthKm = double.TryParse(
                (visibleEew?.Depth ?? q?.Depth ?? "10").Replace("km", "", StringComparison.OrdinalIgnoreCase).Trim(),
                NumberStyles.Float,
                CultureInfo.InvariantCulture,
                out double parsedDepth) ? parsedDepth : 10.0;
            map.ShowKyoshin = (activeTab == 1);
            map.ShowEpicenter = (activeTab == 0 && q != null) || visibleEew != null;
            map.ShowWaves = appSettings.ShowWaves && visibleEew?.IsActiveEew == true;
            map.BlinkShindo = appSettings.BlinkShindo && activeTab == 1;
            map.BlinkThreshold = appSettings.BlinkThreshold;
            bool hasActiveDetectionOrEew = activeEew != null || shakingPrefs.Count > 0;
            map.ShowNumberedBadges = hasActiveDetectionOrEew;
            map.ActiveStations = activeTab == 0 && q != null ? q.Stations : noStations;
            map.ClusterStations = activeTab == 1 ? detectedClusterStations : noStations;
            map.InvalidateVisual();
            btnFocus.IsVisible = q != null || visibleEew != null || (activeTab == 1 && detectedClusterStations.Count > 0);
            debugOverlay.SetStatus($"Tab: {activeTab} | AutoPan: {(appSettings.AutoPan ? "ON" : "OFF")} | Vol: {(int)(volumeLevel * 100)}%");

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
                    Spacing = 6,
                    VerticalAlignment = VerticalAlignment.Center
                };

                if (activeEew != null)
                {
                    bool isWarn = activeEew.IsWarning;
                    var (eewFill, eewBorder) = GetShindoColors(currentTheme, activeEew.MaxShindo);
                    var headerColor = isWarn ? SafeBrush(currentTheme.Swave, "#FF2A55") : accentBrush;

                    var eewTile = new Border
                    {
                        Width = 62,
                        Height = 62,
                        CornerRadius = new CornerRadius(6),
                        Background = SafeBrush(eewFill, "#3098BD"),
                        BorderBrush = SafeBrush(eewBorder, "#FFFFFF"),
                        BorderThickness = new Thickness(1.5),
                        Child = new StackPanel
                        {
                            VerticalAlignment = VerticalAlignment.Center,
                            HorizontalAlignment = HorizontalAlignment.Center,
                            Children =
                            {
                                new TextBlock { Text = activeEew.MaxShindo, FontSize = 26, FontWeight = FontWeight.Bold, Foreground = textBrush, FontFamily = activeFont, HorizontalAlignment = HorizontalAlignment.Center, Margin = new Thickness(0, -3, 0, -3) },
                                new TextBlock { Text = currentLocale.Mshindo, FontSize = 8, Foreground = textBrush, FontFamily = activeFont, HorizontalAlignment = HorizontalAlignment.Center }
                            }
                        }
                    };

                    var eewDetails = new StackPanel
                    {
                        Margin = new Thickness(10, 0, 0, 0),
                        VerticalAlignment = VerticalAlignment.Center,
                        Spacing = 2,
                        Children =
                        {
                            new TextBlock
                            {
                                Text = $"{(isWarn ? currentLocale.Eewwrn : currentLocale.Eewfct)} · {currentLocale.Rnum} {activeEew.ReportNumber}",
                                FontSize = 11,
                                FontWeight = FontWeight.Bold,
                                Foreground = headerColor,
                                FontFamily = activeFont
                            },
                            new TextBlock
                            {
                                Text = FormatLocation(activeEew.Hypocenter),
                                FontSize = 15,
                                FontWeight = FontWeight.Bold,
                                Foreground = textBrush,
                                FontFamily = activeFont,
                                TextTrimming = TextTrimming.CharacterEllipsis,
                                MaxLines = 1
                            },
                            new StackPanel
                            {
                                Orientation = Orientation.Horizontal,
                                Spacing = 10,
                                Children =
                                {
                                    MakeMetricPill(FormatMag(activeEew.Magnitude), SafeBrush(currentTheme.Swave, "#FF2A55"), textBrush, activeFont, 12),
                                    MakeMetricPill(activeEew.Depth, SafeBrush(currentTheme.Pwave, "#00E5FF"), textBrush, activeFont, 12)
                                }
                            }
                        }
                    };

                    var eewRow = new Grid { ColumnDefinitions = new ColumnDefinitions("Auto,*") };
                    Grid.SetColumn(eewTile, 0);
                    Grid.SetColumn(eewDetails, 1);
                    eewRow.Children.Add(eewTile);
                    eewRow.Children.Add(eewDetails);

                    shakeStack.Children.Add(new Border
                    {
                        CornerRadius = new CornerRadius(8),
                        Padding = new Thickness(8),
                        Background = new SolidColorBrush(headerColor.Color, isWarn ? 0.22 : 0.12),
                        BorderBrush = new SolidColorBrush(headerColor.Color, isWarn ? 0.85 : 0.45),
                        BorderThickness = new Thickness(1),
                        Child = eewRow
                    });
                }

                var clusterList = detectedClusterStations
                    .OrderByDescending(s => ShindoRank(s.Shindo))
                    .Take(activeEew != null ? 4 : 6)
                    .ToList();

                if (shakingPrefs.Count == 0 && clusterList.Count == 0)
                {
                    if (activeEew == null)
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
                }
                else
                {
                    shakeStack.Children.Add(new TextBlock
                    {
                        Text = currentLocale.Dtctshake,
                        FontSize = activeEew != null ? 13 : 20,
                        FontWeight = FontWeight.Bold,
                        Foreground = SafeBrush(currentTheme.Swave, "#FF2A55"),
                        FontFamily = activeFont
                    });

                    if (clusterList.Count > 0)
                    {
                        foreach (var st in clusterList)
                        {
                            var (stFill, _) = GetShindoColors(currentTheme, st.Shindo);
                            var row = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8 };
                            row.Children.Add(new Border
                            {
                                Padding = new Thickness(6, 1),
                                CornerRadius = new CornerRadius(4),
                                Background = SafeBrush(stFill, "#3098BD"),
                                Child = new TextBlock
                                {
                                    Text = st.Shindo,
                                    FontSize = 11,
                                    FontWeight = FontWeight.Bold,
                                    Foreground = textBrush,
                                    FontFamily = activeFont
                                }
                            });
                            string stationTitle = string.IsNullOrWhiteSpace(st.Name)
                                ? FormatLocation(st.Prefecture)
                                : $"{st.Name} ({FormatLocation(st.Prefecture)})";
                            row.Children.Add(new TextBlock
                            {
                                Text = stationTitle,
                                FontSize = 12,
                                Foreground = textBrush,
                                FontFamily = activeFont,
                                VerticalAlignment = VerticalAlignment.Center,
                                TextTrimming = TextTrimming.CharacterEllipsis
                            });
                            shakeStack.Children.Add(row);
                        }
                    }
                    else
                    {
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
                }

                if (activePlumZones.Count > 0)
                {
                    var topPlum = activePlumZones.OrderByDescending(z => ShindoRank(z.EstimatedShindo)).First();
                    shakeStack.Children.Add(new TextBlock
                    {
                        Text = $"PLUM local zone: est. Shindo {topPlum.EstimatedShindo} (~{topPlum.RadiusKm:0}km)",
                        FontSize = 11,
                        Foreground = SafeBrush(currentTheme.Pwave, "#00E5FF"),
                        FontFamily = activeFont
                    });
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
            historyScroll.IsVisible = (activeTab == 0);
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
                    map.FocusOn(quakes[capturedIdx].Longitude, quakes[capturedIdx].Latitude, appSettings.FocusZoom);
                    RefreshUI();
                };

                historyStack.Children.Add(rowBtn);
            }

            string fontLabel = fontFiles.Count > 0
                ? Path.GetFileNameWithoutExtension(fontFiles[fontIdx]) ?? "Default"
                : "Default";

            settingsBuilder.Build(
                settingsStack,
                appSettings,
                currentLocale,
                iconFont,
                activeFont,
                bgBrush,
                borderBrush,
                textBrush,
                subTextBrush,
                accentBrush,
                onCycleTheme: () =>
                {
                    if (themePaths.Count == 0) return;
                    themeIdx = (themeIdx + 1) % themePaths.Count;
                    currentTheme = JsonConvert.DeserializeObject<ThemeData>(File.ReadAllText(themePaths[themeIdx])) ?? new ThemeData();
                    appSettings.ThemeName = currentTheme.Name;
                    appSettings.Save();
                    map._Theme = currentTheme;
                    RefreshUI();
                },
                onCycleLocale: () =>
                {
                    if (localePaths.Count == 0) return;
                    localeIdx = (localeIdx + 1) % localePaths.Count;
                    currentLocale = JsonConvert.DeserializeObject<LocaleData>(File.ReadAllText(localePaths[localeIdx])) ?? new LocaleData();
                    appSettings.LocaleName = currentLocale.Name;
                    appSettings.Save();
                    RefreshUI();
                },
                onCycleSound: () =>
                {
                    if (soundDirs.Count == 0) return;
                    soundIdx = (soundIdx + 1) % soundDirs.Count;
                    var packFile = Path.Combine(soundDirs[soundIdx], "pack.json");
                    currentSound = File.Exists(packFile) ? JsonConvert.DeserializeObject<SoundData>(File.ReadAllText(packFile)) ?? new SoundData() : new SoundData();
                    appSettings.SoundPackName = currentSound.Name;
                    appSettings.Save();
                    RefreshUI();
                },
                onCycleFont: fontFiles.Count > 1
                    ? () =>
                    {
                        fontIdx = (fontIdx + 1) % fontFiles.Count;
                        var fName = fontFiles[fontIdx];
                        activeFont = new FontFamily($"avares://csrev/assets/fonts/{fName}#Google Sans");
                        map.FontPath = $"assets/fonts/{fName}";
                        appSettings.FontName = fName;
                        appSettings.Save();
                        RefreshUI();
                    }
                    : null,
                themeLabel: currentTheme.Name,
                localeLabel: currentLocale.Name,
                soundLabel: currentSound.Name,
                fontLabel: fontLabel,
                openAssetsLabel: currentLocale.Afolder,
                onToggleDebug: () =>
                {
                    debugOverlay.Panel.IsVisible = appSettings.DebugOverlayVisible;
                    RefreshUI();
                },
                onSimEew: TriggerSimEew,
                onSimShake: TriggerSimShake,
                onClearSim: ClearSimulation,
                onApplySettings: RefreshUI);
        }

        revertLatestBtn.Click += (_, _) =>
        {
            if (quakes.Count == 0 || activeQuakeIdx == 0)
                return;

            activeQuakeIdx = 0;
            activeTab = 0;
            map.FocusOn(quakes[0].Longitude, quakes[0].Latitude, appSettings.FocusZoom);
            RefreshUI();
        };

        void RunSimStage(int stage)
        {
            switch (stage)
            {
                case 1:
                    var s1 = BuildSimStations("1");
                    detectedClusterStations = s1;
                    shakingPrefs = new List<string> { "熊本県" };
                    map.KyoshinDots = s1;
                    if (appSettings.AutoSwitchToShakingTab) activeTab = 1;
                    if (CanAutoPan()) map.FocusOn(130.75, 32.80, appSettings.FocusZoom);
                    if (!appSettings.MuteSounds && soundDirs.Count > 0)
                        _ = SoundService.PlayShakeAlertAsync(soundDirs[soundIdx], currentSound, "1");
                    _ = TtsService.SpeakAsync(TtsService.FormatShakeAnnouncement(currentLocale, "熊本県"), isShake: true);
                    debugOverlay.Log("[Sim 1/7] Initial tremor detected (Max Shindo 1)");
                    break;

                case 2:
                    var s2 = BuildSimStations("2");
                    detectedClusterStations = s2;
                    shakingPrefs = new List<string> { "熊本県", "大分県", "長崎県" };
                    map.KyoshinDots = s2;
                    if (!appSettings.MuteSounds && soundDirs.Count > 0)
                        _ = SoundService.PlayShakeAlertAsync(soundDirs[soundIdx], currentSound, "2");
                    debugOverlay.Log("[Sim 2/7] Shaking expanding across Kyushu (Max Shindo 2)");
                    break;

                case 3:
                    var s3 = BuildSimStations("3");
                    detectedClusterStations = s3;
                    activePlumZones = ShakeDetector.ComputePlumZones(s3);
                    shakingPrefs = new List<string> { "熊本県", "大分県", "長崎県", "宮崎県", "福岡県" };
                    map.KyoshinDots = s3;
                    activeEew = new EarthquakeEvent
                    {
                        Id = "sim-eew-001",
                        Hypocenter = "熊本県熊本地方",
                        Magnitude = 5.1,
                        MaxShindo = "3",
                        Depth = "10km",
                        Longitude = 130.75,
                        Latitude = 32.80,
                        IsActiveEew = true,
                        IsWarning = false,
                        ReportNumber = 1,
                        Time = DateTime.Now
                    };
                    if (!appSettings.MuteSounds && soundDirs.Count > 0)
                        _ = SoundService.PlayQuakeAlertAsync(soundDirs[soundIdx], currentSound, activeEew);
                    _ = TtsService.SpeakAsync(TtsService.FormatQuakeAnnouncement(currentLocale, activeEew), isEew: true);
                    debugOverlay.Log("[Sim 3/7] EEW Forecast Report #1 (M5.1, Max Shindo 3)");
                    break;

                case 4:
                    debugOverlay.Log("[Sim 4/7] 2s cooldown before Warning escalation...");
                    break;

                case 5:
                    var s5 = BuildSimStations("4");
                    detectedClusterStations = s5;
                    activePlumZones = ShakeDetector.ComputePlumZones(s5);
                    map.KyoshinDots = s5;
                    activeEew = new EarthquakeEvent
                    {
                        Id = "sim-eew-001",
                        Hypocenter = "熊本県熊本地方",
                        Magnitude = 5.8,
                        MaxShindo = "4",
                        Depth = "10km",
                        Longitude = 130.75,
                        Latitude = 32.80,
                        IsActiveEew = true,
                        IsWarning = true,
                        ReportNumber = 3,
                        Time = DateTime.Now
                    };
                    if (!appSettings.MuteSounds && soundDirs.Count > 0)
                        _ = SoundService.PlayQuakeAlertAsync(soundDirs[soundIdx], currentSound, activeEew);
                    _ = TtsService.SpeakAsync(TtsService.FormatQuakeAnnouncement(currentLocale, activeEew), isEew: true);
                    debugOverlay.Log("[Sim 5/7] EEW WARNING Report #3 (M5.8, Max Shindo 4)");
                    break;

                case 6:
                    var s6 = BuildSimStations("5-");
                    detectedClusterStations = s6;
                    activePlumZones = ShakeDetector.ComputePlumZones(s6);
                    map.KyoshinDots = s6;
                    activeEew = new EarthquakeEvent
                    {
                        Id = "sim-eew-001",
                        Hypocenter = "熊本県熊本地方",
                        Magnitude = 6.2,
                        MaxShindo = "5-",
                        Depth = "10km",
                        Longitude = 130.75,
                        Latitude = 32.80,
                        IsActiveEew = true,
                        IsWarning = true,
                        ReportNumber = 5,
                        Time = DateTime.Now
                    };
                    if (!appSettings.MuteSounds && soundDirs.Count > 0)
                        _ = SoundService.PlayQuakeAlertAsync(soundDirs[soundIdx], currentSound, activeEew);
                    _ = TtsService.SpeakAsync(TtsService.FormatQuakeAnnouncement(currentLocale, activeEew), isEew: true);
                    debugOverlay.Log("[Sim 6/7] EEW WARNING Report #5 (M6.2, Max Shindo 5-)");
                    break;

                case 7:
                    var finalQuake = new EarthquakeEvent
                    {
                        Id = "sim-eew-001",
                        Hypocenter = "熊本県熊本地方",
                        Magnitude = 6.2,
                        MaxShindo = "5-",
                        Depth = "10km",
                        Longitude = 130.75,
                        Latitude = 32.80,
                        IsActiveEew = false,
                        IsWarning = true,
                        ReportNumber = 7,
                        TsunamiLevel = "none",
                        Stations = BuildSimStations("5-"),
                        Time = DateTime.Now
                    };
                    activeEew = null;
                    shakingPrefs.Clear();
                    detectedClusterStations.Clear();
                    activePlumZones.Clear();
                    quakes.RemoveAll(item => item.Id == "sim-eew-001");
                    quakes.Insert(0, finalQuake);
                    activeQuakeIdx = 0;
                    activeTab = 0;
                    isSimulating = false;
                    simTimer?.Stop();
                    debugOverlay.Log("[Sim 7/7] Final Report #7 — logged to Quake History");
                    break;
            }

            RefreshUI();
        }

        TimeSpan GetStageInterval(int currentStage) => currentStage switch
        {
            1 => TimeSpan.FromSeconds(3),
            2 => TimeSpan.FromSeconds(4),
            3 => TimeSpan.FromSeconds(4),
            4 => TimeSpan.FromSeconds(2),
            5 => TimeSpan.FromSeconds(5),
            6 => TimeSpan.FromSeconds(5),
            _ => TimeSpan.FromSeconds(3)
        };

        void TriggerSimEew()
        {
            simTimer?.Stop();
            isSimulating = true;
            simStage = 1;
            RunSimStage(simStage);

            simTimer = new DispatcherTimer { Interval = GetStageInterval(simStage) };
            simTimer.Tick += (_, _) =>
            {
                simStage++;
                if (simStage <= 7)
                {
                    RunSimStage(simStage);
                    if (simTimer != null)
                        simTimer.Interval = GetStageInterval(simStage);
                }
                else
                {
                    simTimer?.Stop();
                    isSimulating = false;
                }
            };
            simTimer.Start();
        }

        void TriggerCustomSim(double mag, double depthKm, double lat, double lon, string label)
        {
            simTimer?.Stop();
            isSimulating = true;
            string estShindo = mag >= 7.0 ? "6+" : mag >= 6.2 ? "5+" : mag >= 5.5 ? "4" : mag >= 4.5 ? "3" : "2";
            var simDots = BuildSimStations(estShindo, lon, lat, label);
            detectedClusterStations = simDots;
            activePlumZones = ShakeDetector.ComputePlumZones(simDots);
            shakingPrefs = new List<string> { label };
            map.KyoshinDots = simDots;
            activeEew = new EarthquakeEvent
            {
                Id = "sim-custom-001",
                Hypocenter = label,
                Magnitude = mag,
                MaxShindo = estShindo,
                Depth = $"{depthKm:0}km",
                Longitude = lon,
                Latitude = lat,
                IsActiveEew = true,
                IsWarning = mag >= 5.5,
                ReportNumber = 1,
                Time = DateTime.Now
            };
            activeTab = 1;
            map.FocusOn(lon, lat, appSettings.FocusZoom);
            if (!appSettings.MuteSounds && soundDirs.Count > 0)
                _ = SoundService.PlayQuakeAlertAsync(soundDirs[soundIdx], currentSound, activeEew);
            _ = TtsService.SpeakAsync(TtsService.FormatQuakeAnnouncement(currentLocale, activeEew), isEew: true);
            debugOverlay.Log($"[Custom Sim] {label} M{mag:0.0} {depthKm:0}km @ ({lat:0.00}, {lon:0.00}) -> est. Shindo {estShindo}");
            RefreshUI();
        }

        void TriggerSimShake()
        {
            var s = BuildSimStations("2");
            detectedClusterStations = s;
            activePlumZones = ShakeDetector.ComputePlumZones(s);
            shakingPrefs = new List<string> { "熊本県", "大分県" };
            map.KyoshinDots = s;
            if (appSettings.AutoSwitchToShakingTab)
                activeTab = 1;
            if (CanAutoPan())
                map.FocusOn(130.9, 33.0, appSettings.FocusZoom);
            if (!appSettings.MuteSounds && soundDirs.Count > 0)
                _ = SoundService.PlayShakeAlertAsync(soundDirs[soundIdx], currentSound, "1");
            _ = TtsService.SpeakAsync(TtsService.FormatShakeAnnouncement(currentLocale, "熊本県"), isShake: true);
            debugOverlay.Log("Simulated Kyoshin shaking in Kumamoto & Oita");
            RefreshUI();
        }

        void ClearSimulation()
        {
            simTimer?.Stop();
            isSimulating = false;
            activeEew = null;
            shakingPrefs.Clear();
            detectedClusterStations.Clear();
            activePlumZones.Clear();
            quakes.RemoveAll(item => item.Id is "sim-eew-001" or "sim-custom-001");
            debugOverlay.Log("Cleared simulation");
            RefreshUI();
        }

        void PlaySoundByKey(string key)
        {
            if (soundDirs.Count == 0)
            {
                debugOverlay.Log("[Sound] No sound packs found in assets/sounds");
                return;
            }
            string packDir = soundDirs[soundIdx];
            string? targetFile = key.ToLowerInvariant() switch
            {
                "fct" or "eewfct" => currentSound.Fct,
                "wrn" or "eewwrn" => currentSound.Wrn,
                "cancel" => currentSound.Cancel,
                "found" => currentSound.Found,
                "koushin" => currentSound.Koushin,
                "final" or "finalkoushin" => currentSound.Finalkoushin,
                "vxse51" => currentSound.Vxse51,
                "vxse52" => currentSound.Vxse52,
                "vxse53" => currentSound.Vxse53,
                "si0" => currentSound.Si0,
                "si1" => currentSound.Si1,
                "si2" => currentSound.Si2,
                "si3" => currentSound.Si3,
                "si4" => currentSound.Si4,
                "si5" => currentSound.Si5,
                "si6" => currentSound.Si6,
                "si7" => currentSound.Si7,
                "tsufct" => currentSound.Tsufct,
                "tsuadv" => currentSound.Tsuadv,
                "tsuwrn" => currentSound.Tsuwrn,
                "tsumwrn" => currentSound.Tsumwrn,
                _ => key
            };
            debugOverlay.Log($"[Sound] Playing: {targetFile ?? "(null)"}");
            _ = SoundService.PlayFileAsync(packDir, targetFile);
        }

        debugOverlay.OnSimulateEew += TriggerSimEew;
        debugOverlay.OnSimulateShake += TriggerSimShake;
        debugOverlay.OnClearSim += ClearSimulation;
        debugOverlay.OnCommandSubmitted += cmd =>
        {
            var raw = (cmd ?? "").Trim();
            if (string.IsNullOrEmpty(raw)) return;
            var parts = raw.Split(' ', StringSplitOptions.RemoveEmptyEntries);
            string head = parts[0].ToLowerInvariant();

            if (raw.Equals("sim eew", StringComparison.OrdinalIgnoreCase))
            {
                TriggerSimEew();
            }
            else if (raw.Equals("sim shake", StringComparison.OrdinalIgnoreCase))
            {
                TriggerSimShake();
            }
            else if (head == "sim" && parts.Length >= 5 &&
                     double.TryParse(parts[1], NumberStyles.Float, CultureInfo.InvariantCulture, out double mag) &&
                     double.TryParse(parts[2], NumberStyles.Float, CultureInfo.InvariantCulture, out double depth) &&
                     double.TryParse(parts[3], NumberStyles.Float, CultureInfo.InvariantCulture, out double lat) &&
                     double.TryParse(parts[4], NumberStyles.Float, CultureInfo.InvariantCulture, out double lon))
            {
                string label = parts.Length > 5 ? string.Join(" ", parts.Skip(5)) : "Custom Simulation";
                TriggerCustomSim(mag, depth, lat, lon, label);
            }
            else if (head == "playsound" && parts.Length >= 2)
            {
                PlaySoundByKey(string.Join(" ", parts.Skip(1)));
            }
            else if (head == "vol" && parts.Length >= 2 &&
                     double.TryParse(parts[1], NumberStyles.Float, CultureInfo.InvariantCulture, out double v))
            {
                volumeLevel = Math.Clamp(v > 1.0 ? v / 100.0 : v, 0.0, 1.0);
                SoundService.Volume = volumeLevel;
                debugOverlay.Log($"Volume set to {(int)(volumeLevel * 100)}%");
                RefreshUI();
            }
            else if (head == "tab" && parts.Length >= 2)
            {
                activeTab = parts[1].ToLowerInvariant() switch
                {
                    "0" or "quake" => 0,
                    "1" or "shake" or "eew" => 1,
                    "2" or "tsunami" => 2,
                    _ => activeTab
                };
                RefreshUI();
            }
            else if (head == "pan" && parts.Length >= 3 &&
                     double.TryParse(parts[1], NumberStyles.Float, CultureInfo.InvariantCulture, out double pLat) &&
                     double.TryParse(parts[2], NumberStyles.Float, CultureInfo.InvariantCulture, out double pLon))
            {
                double zoom = (parts.Length >= 4 && double.TryParse(parts[3], NumberStyles.Float, CultureInfo.InvariantCulture, out double z))
                    ? z : appSettings.FocusZoom;
                lastManualPanUtc = DateTime.UtcNow;
                map.FocusOn(pLon, pLat, zoom);
                debugOverlay.Log($"Panned to ({pLat:0.00}, {pLon:0.00}) @ {zoom:0}x");
            }
            else if (head == "autopan" && parts.Length >= 2)
            {
                appSettings.AutoPan = parts[1].Equals("on", StringComparison.OrdinalIgnoreCase) || parts[1] == "1";
                appSettings.Save();
                debugOverlay.Log($"AutoPan set to {(appSettings.AutoPan ? "ON" : "OFF")}");
                RefreshUI();
            }
            else if (raw.Equals("shake status", StringComparison.OrdinalIgnoreCase))
            {
                debugOverlay.Log($"Shake: active={(wasShaking ? "YES" : "NO")}, max={lastDetectedMaxShindo}, cluster={detectedClusterStations.Count}, plum={activePlumZones.Count}, prefs=[{string.Join(", ", shakingPrefs)}]");
            }
            else if (raw.Equals("status", StringComparison.OrdinalIgnoreCase))
            {
                debugOverlay.Log($"API: p2p={p2pConnected}, wolfx={wolfxConnected}, tsunami={tsunamiConnected} | quakes={quakes.Count}, dots={map.KyoshinDots.Count}, vol={(int)(volumeLevel * 100)}%");
            }
            else if (raw.Equals("clear", StringComparison.OrdinalIgnoreCase))
            {
                ClearSimulation();
            }
            else if (raw.Equals("resetcam", StringComparison.OrdinalIgnoreCase))
            {
                map.ResetView();
                debugOverlay.Log("Camera reset");
            }
            else if (raw.Equals("exit", StringComparison.OrdinalIgnoreCase) || raw.Equals("quit", StringComparison.OrdinalIgnoreCase))
            {
                Close();
            }
            else if (raw.Equals("help", StringComparison.OrdinalIgnoreCase))
            {
                debugOverlay.Log("Commands: playsound <key|file> | vol <0-100> | tab <quake|shake|tsunami> | status | sim eew | sim shake | sim <mag> <depth> <lat> <lon> [name] | pan <lat> <lon> [zoom] | autopan on|off | shake status | clear | resetcam | exit");
            }
            else
            {
                debugOverlay.Log($"Unknown command: {raw} (type 'help')");
            }
        };

        KeyDown += (_, e) =>
        {
            if (e.Key == Key.F3)
            {
                appSettings.DebugOverlayVisible = !appSettings.DebugOverlayVisible;
                appSettings.Save();
                debugOverlay.Panel.IsVisible = appSettings.DebugOverlayVisible;
                RefreshUI();
            }
        };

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

        var blinkTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(500) };
        blinkTimer.Tick += (_, _) =>
        {
            if (appSettings.BlinkShindo && activeTab == 1)
                map.InvalidateVisual();
        };
        blinkTimer.Start();

        var cts = new System.Threading.CancellationTokenSource();
        Closed += (_, _) =>
        {
            Console.SetOut(origOut);
            Console.SetError(origErr);
            clockTimer.Stop();
            blinkTimer.Stop();
            simTimer?.Stop();
            cts.Cancel();
            cts.Dispose();
        };

        async void LoadLiveQuakes()
        {
            try
            {
                var live = await P2PQuakeService.FetchLatestQuakesAsync(25);
                p2pConnected = true;
                if (live.Count > 0)
                {
                    bool isNewQuake = !string.IsNullOrEmpty(lastAnnouncedId) && live[0].Id != lastAnnouncedId;
                    quakes.Clear();
                    quakes.AddRange(live);
                    if (activeEew != null)
                        quakes.RemoveAll(q => q.Id == activeEew.Id);
                    activeQuakeIdx = 0;

                    if (!hasAutoPannedOnStart && appSettings.AutoPan)
                    {
                        hasAutoPannedOnStart = true;
                        map.FocusOn(live[0].Longitude, live[0].Latitude, appSettings.FocusZoom);
                    }

                    if (isNewQuake)
                    {
                        if (activeEew == null && tsunamiAlert?.HasThreat != true)
                        {
                            activeTab = live[0].TsunamiLevel == "none" ? 0 : 2;
                            if (CanAutoPan())
                                map.FocusOn(live[0].Longitude, live[0].Latitude, appSettings.FocusZoom);
                        }
                        if (!appSettings.MuteSounds && soundDirs.Count > 0)
                            _ = SoundService.PlayQuakeAlertAsync(soundDirs[soundIdx], currentSound, live[0]);
                        _ = TtsService.SpeakAsync(TtsService.FormatQuakeAnnouncement(currentLocale, live[0]), isEew: false);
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
                PostLog($"[ERROR] P2PQuake: {ex.Message}");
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
                        if (newEvent && CanAutoPan())
                            map.FocusOn(eew.Longitude, eew.Latitude, appSettings.FocusZoom);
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
                        if (CanAutoPan())
                            map.FocusOn(eew.Longitude, eew.Latitude, appSettings.FocusZoom);
                    }
                }

                if (newReport && !appSettings.MuteSounds && soundDirs.Count > 0)
                    _ = SoundService.PlayQuakeAlertAsync(soundDirs[soundIdx], currentSound, eew);
                if (newReport)
                    _ = TtsService.SpeakAsync(TtsService.FormatQuakeAnnouncement(currentLocale, eew), isEew: true);
                RefreshUI();
            });

        _ = WolfxService.StartListeningAsync(cts.Token);

        LoadLiveQuakes();
        var apiTimer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(Math.Max(5, appSettings.QuakePollSeconds)) };
        apiTimer.Tick += (_, _) =>
        {
            apiTimer.Interval = TimeSpan.FromSeconds(Math.Max(5, appSettings.QuakePollSeconds));
            LoadLiveQuakes();
        };
        apiTimer.Start();

        bool kmoniFetchInProgress = false;
        var kmoniTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(Math.Max(500, appSettings.KyoshinPollSeconds * 1000)) };
        kmoniTimer.Tick += async (_, _) =>
        {
            kmoniTimer.Interval = TimeSpan.FromMilliseconds(Math.Max(500, appSettings.KyoshinPollSeconds * 1000));
            if (isSimulating || kmoniFetchInProgress) return;
            kmoniFetchInProgress = true;
            try
            {
                var (dots, _) = await KyoshinService.FetchRealtimeAsync();
                if (dots.Count > 0)
                {
                    map.KyoshinDots = dots;
                    var cluster = ShakeDetector.Analyze(
                        dots,
                        appSettings.ShakeSensitivity,
                        appSettings.ShakeClusterRadiusKm);

                    detectedClusterStations = cluster.IsShaking ? cluster.ClusterStations : new List<StationPoint>();
                    activePlumZones = ShakeDetector.ComputePlumZones(dots);

                    bool shakingStarted = !wasShaking && cluster.IsShaking;
                    bool shindoEscalated = cluster.IsShaking &&
                        ShindoRank(cluster.MaxShindo) > ShindoRank(lastDetectedMaxShindo);

                    wasShaking = cluster.IsShaking;
                    lastDetectedMaxShindo = cluster.IsShaking ? cluster.MaxShindo : "0";
                    shakingPrefs = cluster.IsShaking ? cluster.Prefectures : new List<string>();

                    if ((shakingStarted || shindoEscalated) && !appSettings.MuteSounds && soundDirs.Count > 0)
                    {
                        _ = SoundService.PlayShakeAlertAsync(soundDirs[soundIdx], currentSound, cluster.MaxShindo);
                    }

                    if (shakingStarted && tsunamiAlert?.HasThreat != true)
                    {
                        if (appSettings.AutoSwitchToShakingTab)
                            activeTab = 1;
                        if (CanAutoPan() && detectedClusterStations.Count > 0)
                            map.FocusOnStations(detectedClusterStations);
                        if (cluster.Prefectures.Count > 0)
                            _ = TtsService.SpeakAsync(TtsService.FormatShakeAnnouncement(currentLocale, cluster.Prefectures[0]), isShake: true);
                    }
                    map.InvalidateVisual();
                    if (activeTab == 1 || shakingStarted) RefreshUI();
                }
            }
            catch (Exception ex)
            {
                PostLog($"[ERROR] Kyoshin: {ex.Message}");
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
                        if (!appSettings.MuteSounds && soundDirs.Count > 0 && tsunamiAlert != null)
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
                PostLog($"[ERROR] Tsunami: {ex.Message}");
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

    private static int ShindoRank(string shindo) => shindo switch
    {
        "0" => 0,
        "1" => 1,
        "2" => 2,
        "3" => 3,
        "4" => 4,
        "5-" => 5,
        "5+" => 6,
        "6-" => 7,
        "6+" => 8,
        "7" => 9,
        _ => 0
    };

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