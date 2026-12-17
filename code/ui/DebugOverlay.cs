using System;
using System.Collections.Generic;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.Media;

namespace csrev;

public sealed class DebugOverlay
{
    public Border Panel { get; }
    private readonly TextBlock _statusText;
    private readonly TextBlock _logText;
    private readonly TextBox _inputBox;
    private readonly List<string> _lines = new();

    public event Action<string>? OnCommandSubmitted;
    public event Action? OnSimulateEew;
    public event Action? OnSimulateShake;
    public event Action? OnClearSim;

    public DebugOverlay(FontFamily font)
    {
        _statusText = new TextBlock
        {
            FontSize = 11,
            FontFamily = font,
            Foreground = Brushes.LightGray,
            TextWrapping = TextWrapping.Wrap
        };

        _logText = new TextBlock
        {
            FontSize = 11,
            FontFamily = font,
            Foreground = Brushes.Gainsboro,
            TextWrapping = TextWrapping.Wrap
        };

        var logScroll = new ScrollViewer
        {
            MaxHeight = 150,
            Content = _logText
        };

        var btnEew = new Button { Content = "Sim EEW", FontSize = 11, Padding = new Thickness(8, 3) };
        var btnShake = new Button { Content = "Sim Shake", FontSize = 11, Padding = new Thickness(8, 3) };
        var btnClear = new Button { Content = "Clear Sim", FontSize = 11, Padding = new Thickness(8, 3) };

        btnEew.Click += (_, _) => OnSimulateEew?.Invoke();
        btnShake.Click += (_, _) => OnSimulateShake?.Invoke();
        btnClear.Click += (_, _) => OnClearSim?.Invoke();

        var actionBar = new StackPanel
        {
            Orientation = Orientation.Horizontal,
            Spacing = 6,
            Children = { btnEew, btnShake, btnClear }
        };

        _inputBox = new TextBox
        {
            Watermark = "Command: sim eew | sim shake | clear | resetcam",
            FontSize = 11,
            FontFamily = font
        };

        _inputBox.KeyDown += (_, e) =>
        {
            if (e.Key == Key.Enter && !string.IsNullOrWhiteSpace(_inputBox.Text))
            {
                string cmd = _inputBox.Text.Trim();
                _inputBox.Text = "";
                Log($"> {cmd}");
                OnCommandSubmitted?.Invoke(cmd);
            }
        };

        Panel = new Border
        {
            Width = 340,
            CornerRadius = new CornerRadius(10),
            BorderThickness = new Thickness(1),
            BorderBrush = new SolidColorBrush(Color.Parse("#444C56")),
            Background = new SolidColorBrush(Color.Parse("#E60B1017")),
            Padding = new Thickness(12),
            Margin = new Thickness(16),
            HorizontalAlignment = HorizontalAlignment.Right,
            VerticalAlignment = VerticalAlignment.Top,
            IsVisible = false,
            Child = new StackPanel
            {
                Spacing = 8,
                Children =
                {
                    new TextBlock
                    {
                        Text = "C#REV Debug Terminal",
                        FontSize = 13,
                        FontWeight = FontWeight.Bold,
                        Foreground = Brushes.White,
                        FontFamily = font
                    },
                    _statusText,
                    actionBar,
                    logScroll,
                    _inputBox
                }
            }
        };
    }

    public void SetStatus(string summary) => _statusText.Text = summary;

    public void Log(string message)
    {
        _lines.Add($"[{DateTime.Now:HH:mm:ss}] {message}");
        if (_lines.Count > 50)
            _lines.RemoveAt(0);
        _logText.Text = string.Join("\n", _lines);
    }
}