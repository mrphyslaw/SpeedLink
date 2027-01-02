using System.Globalization;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Media;
using SpeedLink.Core;

namespace SpeedLink.Desktop;

/// <summary>A retained plot view. A plot may contain one channel or several synchronized traces.</summary>
internal sealed class LiveLoggerChart : StackPanel
{
    private readonly TextBlock title = new() { TextTrimming = TextTrimming.CharacterEllipsis, FontWeight = FontWeights.SemiBold };
    private readonly StackPanel legends = new();
    private readonly TextBlock status = new() { Foreground = UiTheme.Muted, TextWrapping = TextWrapping.Wrap };
    private readonly LiveLoggerPlot plot = new() { Height = 128, ClipToBounds = true, Margin = new(0, 7, 0, 4) };
    private readonly Dictionary<string, (Button Button, TextBlock Label)> legendViews = new(StringComparer.Ordinal);
    private readonly Button fallbackSwatch = new();
    private readonly Action<string> chooseColor;
    internal int PointCount { get; private set; }
    internal int SegmentCount { get; private set; }
    internal int TraceCount => plot.TraceCount;
    internal Rect PlotBounds => plot.Bounds;
    internal string StrokeColor => plot.StrokeColor;
    internal Button ColorButton => legendViews.Values.FirstOrDefault().Button ?? fallbackSwatch;

    public LiveLoggerChart() : this(_ => { }) { }

    public LiveLoggerChart(Action<string> chooseColor)
    {
        this.chooseColor = chooseColor;
        Margin = new(8, 0, 8, 16);
        Children.Add(title);
        Children.Add(legends);
        Children.Add(plot);
        Children.Add(status);
    }

    // Keep the single-channel entry point for the offline gap and allocation checks.
    public void Update(LoggerRow row, DateTimeOffset start, DateTimeOffset end, double seconds, double width) =>
        Update(row.PlotGroup, [row], start, end, seconds, width);

    public void Update(string group, IReadOnlyList<LoggerRow> rows, DateTimeOffset start, DateTimeOffset end, double seconds, double width)
    {
        if (rows.Count == 0) return;
        if (legendViews.Count != rows.Count || rows.Any(row => !legendViews.ContainsKey(row.Id))) RebuildLegends(rows);
        bool sharedScale = rows.Select(row => row.Unit).Distinct(StringComparer.Ordinal).Count() == 1;
        title.Text = rows.Count == 1
            ? $"{rows[0].Name} · {rows[0].ValueText} {rows[0].Unit}"
            : sharedScale ? $"Plot {group} · {rows[0].Unit} · shared scale" : $"Plot {group} · mixed units · individual scales";
        title.ToolTip = rows.Count == 1 ? rows[0].Channel.Help : "Channels with the same plot group share this synchronized trace.";

        var ranges = new Dictionary<string, (double Min, double Max, int Count)>(StringComparer.Ordinal);
        double commonMin = double.PositiveInfinity, commonMax = double.NegativeInfinity;
        foreach (var row in rows)
        {
            double min = double.PositiveInfinity, max = double.NegativeInfinity;
            int count = 0;
            foreach (var point in row.Points)
            {
                if (point.Time < start || point.Time > end) continue;
                min = Math.Min(min, point.Value); max = Math.Max(max, point.Value); count++;
            }
            ranges[row.Id] = (min, max, count);
            if (count == 0) continue;
            commonMin = Math.Min(commonMin, min); commonMax = Math.Max(commonMax, max);
        }
        var common = Expand(commonMin, commonMax);
        var traces = new List<LiveTrace>(rows.Count);
        PointCount = SegmentCount = 0;
        double height = plot.Height - 16;
        foreach (var row in rows)
        {
            var (min, max, count) = ranges[row.Id];
            var range = sharedScale ? common : Expand(min, max);
            var legend = legendViews[row.Id];
            legend.Button.Background = row.ColorBrush;
            legend.Button.ToolTip = $"Choose color for {row.Name}. Palette and exact RGB values are in the picker.";
            AutomationProperties.SetName(legend.Button, $"Choose color for {row.Name}");
            string value = $"{row.Name} · {row.ValueText} {row.Unit} · {row.Status} · {row.RateText} Hz";
            if (!sharedScale) value += count == 0 ? " · no samples in window" :
                $" · range {Format(range.Min)}–{Format(range.Max)} {row.Unit}";
            legend.Label.Text = value;
            legend.Label.Foreground = TracePalette.LegendForeground(row.Color, row.ColorBrush);
            legend.Label.ToolTip = row.Channel.Help;
            if (count < 2) { traces.Add(new(row.Id, row.Color, row.ColorBrush, null)); continue; }
            var geometry = new StreamGeometry();
            using (var drawing = geometry.Open())
            {
                DateTimeOffset? previous = null;
                foreach (var point in row.Points)
                {
                    if (point.Time < start || point.Time > end) continue;
                    var position = new Point(8 + (point.Time - start).TotalSeconds / seconds * (width - 16),
                        8 + (range.Max - point.Value) / (range.Max - range.Min) * height);
                    if (point.BreakBefore || previous is null || point.Time - previous > LiveLogger.MaximumSampleAge)
                    { drawing.BeginFigure(position, isFilled: false, isClosed: false); SegmentCount++; }
                    else drawing.LineTo(position, isStroked: true, isSmoothJoin: false);
                    previous = point.Time;
                }
            }
            geometry.Freeze();
            traces.Add(new(row.Id, row.Color, row.ColorBrush, geometry));
            PointCount += count;
        }
        plot.Update(traces);
        status.Text = rows.Count == 1
            ? $"{rows[0].Status} · {rows[0].RateText} Hz · shared {seconds:0.#} s time axis"
            : sharedScale
                ? commonMin == double.PositiveInfinity ? $"No samples in the rolling window · shared {seconds:0.#} s time axis" :
                    $"Shared range {Format(common.Min)}–{Format(common.Max)} {rows[0].Unit} · shared {seconds:0.#} s time axis"
                : $"Colored ranges use individual scales · compare shape and timing · shared {seconds:0.#} s time axis";
    }

    private void RebuildLegends(IReadOnlyList<LoggerRow> rows)
    {
        legends.Children.Clear(); legendViews.Clear();
        foreach (var row in rows)
        {
            var line = new DockPanel();
            var swatch = new Button { Width = 28, Height = 20, MinHeight = 0, Padding = new(0), Margin = new(0, 1, 7, 1) };
            string id = row.Id;
            swatch.Click += (_, _) => chooseColor(id);
            DockPanel.SetDock(swatch, Dock.Left); line.Children.Add(swatch);
            var label = new TextBlock { TextTrimming = TextTrimming.CharacterEllipsis, VerticalAlignment = VerticalAlignment.Center };
            line.Children.Add(label); legends.Children.Add(line);
            legendViews.Add(id, (swatch, label));
        }
    }

    private static (double Min, double Max) Expand(double min, double max)
    {
        if (!double.IsFinite(min) || !double.IsFinite(max)) return (0, 1);
        if (max - min < 1e-9) { min -= .5; max += .5; }
        return (min, max);
    }

    private static string Format(double value) => value.ToString("0.###", CultureInfo.CurrentCulture);
}

internal sealed record LiveTrace(string Id, string Color, Brush Brush, StreamGeometry? Geometry);

internal sealed class LiveLoggerPlot : FrameworkElement
{
    private readonly Dictionary<string, (string Color, Pen Pen)> pens = new(StringComparer.Ordinal);
    private IReadOnlyList<LiveTrace> traces = [];
    internal Rect Bounds { get; private set; } = Rect.Empty;
    internal string StrokeColor => traces.Count == 0 ? "" : traces[0].Color;
    internal int TraceCount => traces.Count;

    internal void Update(IReadOnlyList<LiveTrace> value)
    {
        traces = value;
        Rect bounds = Rect.Empty;
        foreach (var trace in traces)
        {
            if (!pens.TryGetValue(trace.Id, out var pen) || pen.Color != trace.Color)
            {
                var stroke = new Pen(trace.Brush, 1.8); stroke.Freeze();
                pens[trace.Id] = (trace.Color, stroke);
            }
            if (trace.Geometry is not null) bounds.Union(trace.Geometry.Bounds);
        }
        foreach (string id in pens.Keys.Where(id => traces.All(trace => trace.Id != id)).ToArray()) pens.Remove(id);
        Bounds = bounds;
        InvalidateVisual();
    }

    protected override void OnRender(DrawingContext drawing)
    {
        base.OnRender(drawing);
        drawing.DrawRectangle(UiTheme.Panel, null, new Rect(RenderSize));
        foreach (var trace in traces)
            if (trace.Geometry is not null) drawing.DrawGeometry(null, pens[trace.Id].Pen, trace.Geometry);
    }
}
