using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Media;

namespace SpeedLink.Desktop;

internal static class TracePalette
{
    // Keep the original six in place so existing saved choices and familiar defaults survive.
    internal static readonly string[] Colors = [
        "#0072B2", "#D55E00", "#009E73", "#CC79A7", "#9A6700", "#007FAD",
        "#E69F00", "#56B4E9", "#F0E442", "#E45A8D", "#7AC943", "#B08CEF",
        "#FF7F50", "#4DD0C8", "#C7D36F", "#FFB3C7", "#7DA7FF", "#D5A05D",
        "#B8E36A", "#FF6E73", "#6DD5FA", "#DDA6F2", "#F8C471", "#8DE0B6",
        "#FA9F89", "#A7C9FF", "#F5D76E", "#B3A2FF", "#F58EC8", "#94DBD0"
    ];

    internal static bool TryNormalize(string? value, out string color)
    {
        color = "";
        if (value is not { Length: 7 } || value[0] != '#') return false;
        for (int i = 1; i < value.Length; i++)
            if (!Uri.IsHexDigit(value[i])) return false;
        color = value.ToUpperInvariant();
        return true;
    }

    internal static SolidColorBrush Brush(string color)
    {
        var brush = new SolidColorBrush((Color)ColorConverter.ConvertFromString(color));
        brush.Freeze();
        return brush;
    }

    internal static Brush Foreground(string color)
    {
        var rgb = (Color)ColorConverter.ConvertFromString(color);
        return (rgb.R * 299 + rgb.G * 587 + rgb.B * 114) / 1000 >= 150 ? Brushes.Black : Brushes.White;
    }

    internal static Brush LegendForeground(string color, Brush? colorBrush = null)
    {
        var ink = (Color)ColorConverter.ConvertFromString(color);
        var background = UiTheme.Panel.Color;
        static double Luminance(Color rgb)
        {
            static double Linear(byte channel)
            {
                double value = channel / 255d;
                return value <= .04045 ? value / 12.92 : Math.Pow((value + .055) / 1.055, 2.4);
            }
            return .2126 * Linear(rgb.R) + .7152 * Linear(rgb.G) + .0722 * Linear(rgb.B);
        }
        double foreground = Luminance(ink), panel = Luminance(background);
        double contrast = (Math.Max(foreground, panel) + .05) / (Math.Min(foreground, panel) + .05);
        return contrast >= 4.5 ? colorBrush ?? Brush(color) : UiTheme.Text;
    }

    internal static string NextAvailableColor(HashSet<string> used, int index)
    {
        foreach (string color in Colors)
            if (!used.Contains(color)) return color;
        // Profiles may expose more than 30 channels. Keep automatic colors distinct
        // while the picker still offers the same palette and exact RGB entry.
        for (uint n = (uint)index; ; n++)
        {
            uint rgb = unchecked((0x146859u + n * 0x9E3779B9u) & 0xFFFFFFu);
            int red = (int)(rgb >> 16), green = (int)(rgb >> 8 & 0xFF), blue = (int)(rgb & 0xFF);
            int luminance = (red * 299 + green * 587 + blue * 114) / 1000;
            string color = $"#{rgb:X6}";
            if (luminance is >= 108 and <= 155 && !used.Contains(color)) return color;
        }
    }
}

internal sealed class TraceColorPicker : Window
{
    private readonly TextBox[] channels = new TextBox[3];
    private readonly Border preview;
    private readonly Button accept;
    private readonly Button cancel;
    internal string? ChosenColor { get; private set; }
    internal int SwatchCount => TracePalette.Colors.Length;
    internal bool CanAccept => accept.IsEnabled;

    internal TraceColorPicker(string current, string subject = "recorded channel")
    {
        Title = "Trace color";
        Width = 356; Height = 410; MinWidth = 340; MinHeight = 390;
        WindowStartupLocation = WindowStartupLocation.CenterOwner;
        ResizeMode = ResizeMode.NoResize;
        Background = UiTheme.Panel; Foreground = UiTheme.Text;
        var content = new DockPanel { Margin = new Thickness(12) };
        Content = content;
        var actions = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right };
        DockPanel.SetDock(actions, Dock.Bottom); content.Children.Add(actions);
        accept = new Button { Content = "Use color", MinWidth = 80, IsDefault = true, Margin = new Thickness(0, 0, 7, 0) };
        accept.Click += (_, _) => { if (!TryCurrentColor(out var color)) return; ChosenColor = color; DialogResult = true; };
        actions.Children.Add(accept);
        cancel = new Button { Content = "Cancel", MinWidth = 70, IsCancel = true };
        cancel.Click += (_, _) => DialogResult = false;
        actions.Children.Add(cancel);

        var body = new StackPanel(); content.Children.Add(body);
        body.Children.Add(new TextBlock { Text = "Palette", FontWeight = FontWeights.SemiBold });
        var swatches = new UniformGrid { Columns = 10, Rows = 3, Margin = new Thickness(0, 7, 0, 10) };
        body.Children.Add(swatches);
        foreach (var hex in TracePalette.Colors)
        {
            var swatch = new Button { Background = (Brush)new BrushConverter().ConvertFromString(hex)!, Height = 24,
                Margin = new Thickness(2), ToolTip = hex };
            System.Windows.Automation.AutomationProperties.SetName(swatch, $"Palette {hex}");
            swatch.Click += (_, _) => SelectColor(hex);
            swatches.Children.Add(swatch);
        }
        body.Children.Add(new TextBlock { Text = "Exact RGB (0–255)", FontWeight = FontWeights.SemiBold });
        var rgb = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 8, 0, 8) };
        body.Children.Add(rgb);
        for (int i = 0; i < 3; i++)
        {
            string label = new[] { "R", "G", "B" }[i];
            rgb.Children.Add(new TextBlock { Text = label, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(i == 0 ? 0 : 10, 0, 5, 0) });
            channels[i] = new TextBox { Width = 53, MaxLength = 3 };
            System.Windows.Automation.AutomationProperties.SetName(channels[i], $"{label} value 0 to 255");
            channels[i].TextChanged += (_, _) => UpdatePreview();
            rgb.Children.Add(channels[i]);
        }
        preview = new Border { Height = 40, BorderBrush = UiTheme.Line, BorderThickness = new Thickness(1), Margin = new Thickness(0, 0, 0, 8) };
        body.Children.Add(preview);
        body.Children.Add(new TextBlock { Text = $"The selected color is saved for this {subject}.", TextWrapping = TextWrapping.Wrap, Foreground = UiTheme.Muted });
        SelectColor(TracePalette.TryNormalize(current, out var valid) ? valid : TracePalette.Colors[0]);
    }

    internal void SelectColor(string color)
    {
        if (!TracePalette.TryNormalize(color, out var valid)) return;
        for (int i = 0; i < 3; i++) channels[i].Text = int.Parse(valid.AsSpan(1 + 2 * i, 2), NumberStyles.HexNumber, CultureInfo.InvariantCulture).ToString(CultureInfo.InvariantCulture);
        UpdatePreview();
    }

    internal void SetRgb(string red, string green, string blue)
    {
        channels[0].Text = red; channels[1].Text = green; channels[2].Text = blue;
    }

    private bool TryCurrentColor(out string color)
    {
        color = "";
        var values = new byte[3];
        for (int i = 0; i < 3; i++)
            if (!byte.TryParse(channels[i].Text, NumberStyles.None, CultureInfo.InvariantCulture, out values[i])) return false;
        color = $"#{values[0]:X2}{values[1]:X2}{values[2]:X2}";
        return true;
    }

    private void UpdatePreview()
    {
        if (preview is null || accept is null) return;
        accept.IsEnabled = TryCurrentColor(out var color);
        preview.Background = accept.IsEnabled ? (Brush)new BrushConverter().ConvertFromString(color)! : Brushes.Transparent;
    }

    internal bool AcceptForSmoke()
    {
        if (!TryCurrentColor(out var color)) return false;
        ChosenColor = color;
        return true;
    }

    internal void ClickAcceptForSmoke() => accept.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
    internal void ClickCancelForSmoke() => cancel.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
}
