using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Media;
using SpeedLink.Core;

namespace SpeedLink.Desktop;

public partial class MainWindow
{
    private static IEnumerable<T> TraceControls<T>(DependencyObject parent) where T : DependencyObject
    {
        for (int i = 0; i < VisualTreeHelper.GetChildrenCount(parent); i++)
        {
            var child = VisualTreeHelper.GetChild(parent, i);
            if (child is T match) yield return match;
            foreach (var nested in TraceControls<T>(child)) yield return nested;
        }
    }

    private static void CheckTraceSwatches(DataGrid grid)
    {
        grid.UpdateLayout();
        var column = grid.Columns.Single(c => Equals(c.Header, "Color"));
        var buttons = grid.Items.Cast<object>().Select(item => column.GetCellContent(item)).Where(cell => cell is not null)
            .SelectMany(cell => TraceControls<Button>(cell!)).Where(button => button.IsVisible).ToArray();
        if (buttons.Length == 0)
            throw new InvalidOperationException($"No swatches found in {grid.Name}, visible={grid.IsVisible}, rows={grid.Items.Count}.");
        foreach (var button in buttons)
        {
            if (!string.IsNullOrEmpty(button.Content?.ToString()) || button.Background is not SolidColorBrush
                || !button.IsEnabled || button.ActualWidth < 15 || string.IsNullOrWhiteSpace(AutomationProperties.GetName(button)))
                throw new InvalidOperationException($"Invalid {grid.Name} swatch '{AutomationProperties.GetName(button)}', content='{button.Content}', width={button.ActualWidth}, enabled={button.IsEnabled}, brush={button.Background}.");
        }
    }

    private void PickLiveGroup(LoggerRow row, string group)
    {
        var column = LoggerGrid.Columns.Single(c => Equals(c.Header, "Plot group"));
        LoggerGrid.ScrollIntoView(row, column);
        LoggerGrid.UpdateLayout();
        var cell = column.GetCellContent(row) ?? throw new InvalidOperationException("Missing plot group cell.");
        var picker = TraceControls<ComboBox>(cell).Single();
        if (!picker.IsEnabled || !picker.IsVisible || !picker.Items.Cast<string>().SequenceEqual(LogViewerWorkspace.TraceGroups))
            throw new InvalidOperationException("Live and Recordings need the same available plot groups.");
        picker.SetCurrentValue(ComboBox.SelectedItemProperty, group);
        UpdateLayout();
        if (row.PlotGroup != group) throw new InvalidOperationException("Live plot group selection did not take effect.");
    }

    private void ClickLivePlotAction(Button action, int expectedPlots)
    {
        var caption = action.Content;
        if (!action.IsVisible || !action.IsEnabled)
            throw new InvalidOperationException($"Live action '{caption}' is unavailable.");
        action.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        UpdateLayout();
        if (LoggerPlots.Children.Count != expectedPlots)
            throw new InvalidOperationException($"'{caption}' produced {LoggerPlots.Children.Count} plots, expected {expectedPlots}.");
    }

    internal void ExerciseLiveOverlay(string screenshot)
    {
        var previous = (Width, Height);
        Width = 1440; Height = 880;
        string[] ids = ["boost_pressure", "engine_rpm", "actual_lambda"];
        if (ids.Any(id => loggerRows.All(row => row.Id != id)))
            throw new InvalidOperationException("Overlay check needs boost, engine speed and lambda.");
        foreach (var row in loggerRows) { row.Selected = true; row.Plotted = ids.Contains(row.Id); }
        string firstGroup = loggerRows.Single(r => r.Id == ids[0]).PlotGroup;
        PickLiveGroup(loggerRows.Single(r => r.Id == ids[1]), firstGroup);
        LoadLoggerSettings();
        DrawLoggerChart(); UpdateLayout();
        if (LoggerPlots.Children.Count != ids.Length - 1 || !loggerRows.Where(r => r.PlotGroup == firstGroup)
            .Select(r => r.Id).ToHashSet().SetEquals(ids.Take(2)))
            throw new InvalidOperationException("The original channel lost its group when a second joined it.");
        var traces = ids.Select(id => loggerRows.Single(r => r.Id == id)).ToArray();
        var origin = DateTimeOffset.UtcNow.AddSeconds(-20);
        for (int i = 0; i <= 80; i++)
        {
            double t = i * .1;
            double[] values = [125 * Math.Sin(t) - 10, 1500 + 800 * Math.Sin(t + .4), 1 - .1 * Math.Sin(t)];
            var at = origin.AddMilliseconds(i * 100);
            for (int j = 0; j < traces.Length; j++)
                traces[j].Observe(new(traces[j].Id, values[j], at, "OK"), loggerDefinition, null, at);
        }
        UpdateLayout(); DrawLoggerChart(); UpdateLayout();
        var before = traces.Select(r => r.Points.ToArray()).ToArray();
        CheckTraceSwatches(LoggerGrid);
        ClickLivePlotAction(LoggerOverlayButton, 1);
        var view = (LiveLoggerChart)LoggerPlots.Children[0];
        DrawLoggerChart(); UpdateLayout();
        if (!ReferenceEquals(view, LoggerPlots.Children[0]) || view.TraceCount != traces.Length)
            throw new InvalidOperationException("Redrawing a live overlay rebuilt the chart or dropped a channel.");
        ClickLivePlotAction(LoggerSeparateButton, traces.Length);
        PickLiveGroup(traces[0], "1"); PickLiveGroup(traces[1], "1"); PickLiveGroup(traces[2], "2");
        DrawLoggerChart(); UpdateLayout();
        var charts = LoggerPlots.Children.Cast<LiveLoggerChart>().ToArray();
        if (charts.Length != 2 || charts[0].TraceCount != 2 || charts[1].TraceCount != 1
            || traces.Where((row, i) => !row.Points.SequenceEqual(before[i])).Any())
            throw new InvalidOperationException("Regrouping changed the samples or failed to produce independent plot groups.");
        UpdateLayout(); DrawLoggerChart(); UpdateLayout();
        var bitmap = new System.Windows.Media.Imaging.RenderTargetBitmap((int)ActualWidth, (int)ActualHeight, 96, 96, System.Windows.Media.PixelFormats.Pbgra32);
        bitmap.Render(this);
        var encoder = new System.Windows.Media.Imaging.PngBitmapEncoder();
        encoder.Frames.Add(System.Windows.Media.Imaging.BitmapFrame.Create(bitmap));
        using (var file = System.IO.File.Create(System.IO.Path.ChangeExtension(screenshot, ".overlay.png"))) encoder.Save(file);
        SaveLoggerSettings();
        LoadLoggerSettings();
        DrawLoggerChart(); UpdateLayout();
        if (LoggerPlots.Children.Count != 2
            || loggerRows.Single(row => row.Id == ids[0]).PlotGroup != "1"
            || loggerRows.Single(row => row.Id == ids[1]).PlotGroup != "1"
            || loggerRows.Single(row => row.Id == ids[2]).PlotGroup != "2")
            throw new InvalidOperationException("The partial overlay did not survive a fresh preferences load.");
        ClickLivePlotAction(LoggerSeparateButton, traces.Length);
        foreach (var row in loggerRows) row.Plotted = new[] { "engine_rpm", "boost_pressure", "actual_lambda" }.Contains(row.Id);
        SeparateLivePlots();
        Width = previous.Width; Height = previous.Height; UpdateLayout();
    }
}
