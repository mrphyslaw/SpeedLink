using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Globalization;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Shapes;
using Microsoft.Win32;
using SpeedLink.Core;
using Path = System.IO.Path;

namespace SpeedLink.Desktop;

internal sealed class ReplayChannel(RecordedChannel channel) : INotifyPropertyChanged
{
    public IReadOnlyList<string> Groups => LogViewerWorkspace.TraceGroups;
    public RecordedChannel Data { get; } = channel;
    public string Name => Data.Name;
    public string Unit => Data.Unit;
    public string ColorTip => $"Choose color for {Name}. Palette and exact RGB values are in the picker.";
    public string ColorLabel => $"Choose color for {Name}";
    private bool selected;
    public bool Selected { get => selected; set { if (selected == value) return; selected = value; PropertyChanged?.Invoke(this, new(nameof(Selected))); } }
    private string color = TracePalette.Colors[0];
    public string Color
    {
        get => color;
        set
        {
            if (color == value || !TracePalette.TryNormalize(value, out var valid)) return;
            color = valid;
            ColorBrush = TracePalette.Brush(valid);
            PropertyChanged?.Invoke(this, new(nameof(Color)));
            PropertyChanged?.Invoke(this, new(nameof(ColorBrush)));
        }
    }
    public Brush ColorBrush { get; private set; } = TracePalette.Brush(TracePalette.Colors[0]);
    private string group = "1";
    public string Group { get => group; set { if (group == value || !Groups.Contains(value)) return; group = value; PropertyChanged?.Invoke(this, new(nameof(Group))); } }
    public event PropertyChangedEventHandler? PropertyChanged;
}

public partial class LogViewerWorkspace : UserControl
{
    private RecordedLog? log;
    private readonly ObservableCollection<ReplayChannel> rows = [];
    private CancellationTokenSource? loading;
    private CancellationTokenSource? loadingLibrary;
    private string? recordingsFolder;
    private Func<string?>? activeRecording;
    private bool showingLibrary;
    private bool drawing;
    private bool loadingRows;
    internal static readonly string[] TraceGroups = Enumerable.Range(1, TraceChoiceStore.MaximumGroup).Select(n => n.ToString(CultureInfo.InvariantCulture)).ToArray();
    private string traceChoicesPath = Path.Combine(AppContext.BaseDirectory, "data", "logger-traces.json");
    private Dictionary<string, TraceChoice> traceChoices = [];
    internal event Action<string, string>? TraceColorChanged;
    private static readonly string[] PreferredChannels = ["engine_rpm", "boost_pressure", "actual_lambda", "fuel_rail_pressure", "knock_retard", "relative_throttle_position"];
    internal int PlottedChannels => rows.Count(r => r.Selected);
    internal RecordedLog? Recording => log;
    internal string? OpenedPath => FileText.ToolTip as string;
    internal void RequestOpen() => Open_Click(this, new());
    public LogViewerWorkspace()
    {
        UiTheme.Ensure(); InitializeComponent(); Channels.ItemsSource = rows;
        traceChoices = LoadTraceChoices();
        IsVisibleChanged += async (_, args) =>
        {
            if (args.NewValue is true && showingLibrary) await RefreshLibraryAsync();
        };
    }

    internal void ConfigureLibrary(string folder, Func<string?> activeRecordingPath, string? choicesPath = null)
    {
        recordingsFolder = folder;
        activeRecording = activeRecordingPath;
        if (choicesPath is not null)
        {
            traceChoicesPath = choicesPath;
            traceChoices = LoadTraceChoices();
        }
        ShowLibrary(true);
    }

    internal async Task RefreshLibraryAsync()
    {
        if (!showingLibrary || recordingsFolder is not { } folder) return;
        loadingLibrary?.Cancel();
        var operation = new CancellationTokenSource();
        loadingLibrary = operation;
        var token = operation.Token;
        string? currentPath = (RecentRecordings.SelectedItem as RecordingLibraryEntry)?.CsvPath;
        RecordingLibraryStatus.Text = "Finding saved recordings…";
        RefreshRecordingsButton.IsEnabled = false;
        RefreshLibraryActions();
        try
        {
            var entries = await Task.Run(() => RecordingLibrary.Scan(folder, token), token);
            token.ThrowIfCancellationRequested();
            string? activePath = activeRecording?.Invoke();
            var saved = entries.Where(entry => !string.Equals(entry.CsvPath, activePath, StringComparison.OrdinalIgnoreCase)).ToArray();
            RecentRecordings.ItemsSource = saved;
            RecentRecordings.SelectedItem = saved.FirstOrDefault(entry => entry.CsvPath == currentPath) ?? saved.FirstOrDefault(entry => entry.HasSamples);
            RecordingLibraryStatus.Text = saved.Length == 0 ? "No saved recordings yet. Use Open CSV to review a file." : "";
        }
        catch (OperationCanceledException) when (token.IsCancellationRequested) { }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException)
        {
            RecordingLibraryStatus.Text = "Saved recordings could not be listed. Use Refresh or Open CSV.";
        }
        finally
        {
            if (ReferenceEquals(loadingLibrary, operation))
            {
                loadingLibrary = null;
                RefreshRecordingsButton.IsEnabled = true;
                RefreshLibraryActions();
            }
            operation.Dispose();
        }
    }

    private void ShowLibrary(bool visible)
    {
        showingLibrary = visible;
        ViewTitle.Text = visible ? "Recent recordings" : "Recorded log";
        LibrarySubtitle.Visibility = RecordingLibraryPanel.Visibility = visible ? Visibility.Visible : Visibility.Collapsed;
        FileText.Visibility = ReplayFooter.Visibility = visible ? Visibility.Collapsed : Visibility.Visible;
        ReplayControls.Visibility = ReplayBody.Visibility = visible || log is null ? Visibility.Collapsed : Visibility.Visible;
        RecordingViewButton.Content = visible ? "Show open recording" : "Recent recordings";
        RecordingViewButton.Visibility = recordingsFolder is not null && log is not null ? Visibility.Visible : Visibility.Collapsed;
        RefreshLibraryActions();
    }

    private void RefreshLibraryActions()
    {
        OpenRecentRecordingButton.IsEnabled = loading is null && loadingLibrary is null
            && RecentRecordings.SelectedItem is RecordingLibraryEntry { HasSamples: true } entry
            && !string.Equals(entry.CsvPath, activeRecording?.Invoke(), StringComparison.OrdinalIgnoreCase);
    }

    private async void RecordingView_Click(object sender, RoutedEventArgs e)
    {
        ShowLibrary(!showingLibrary);
        if (showingLibrary) await RefreshLibraryAsync();
        else Draw();
    }

    private async void RefreshRecordings_Click(object sender, RoutedEventArgs e) => await RefreshLibraryAsync();
    private void RecentRecordings_SelectionChanged(object sender, SelectionChangedEventArgs e) => RefreshLibraryActions();

    private async void OpenRecentRecording_Click(object sender, RoutedEventArgs e) => await OpenSelectedRecordingAsync();

    private async void RecentRecordings_DoubleClick(object sender, MouseButtonEventArgs e)
    {
        if (e.OriginalSource is DependencyObject source && ItemsControl.ContainerFromElement(RecentRecordings, source) is DataGridRow)
            await OpenSelectedRecordingAsync();
    }

    private async void RecentRecordings_KeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key != Key.Enter || !OpenRecentRecordingButton.IsEnabled) return;
        e.Handled = true;
        await OpenSelectedRecordingAsync();
    }

    private async Task OpenSelectedRecordingAsync()
    {
        if (OpenRecentRecordingButton.IsEnabled && RecentRecordings.SelectedItem is RecordingLibraryEntry entry)
            await OpenFromUiAsync(entry.CsvPath);
    }

    private async Task OpenFromUiAsync(string path)
    {
        try { await OpenAsync(path); }
        catch (Exception error) when (error is IOException or InvalidDataException or UnauthorizedAccessException or System.Text.DecoderFallbackException)
        { MessageBox.Show(Window.GetWindow(this), error.Message, "Recording could not be opened", MessageBoxButton.OK, MessageBoxImage.Information); }
        catch (OperationCanceledException) { }
    }
    private async void Open_Click(object sender, RoutedEventArgs e)
    {
        var dialog = new OpenFileDialog { Title = "Open a SpeedLink recording", Filter = "SpeedLink CSV recordings|*.csv" };
        if (dialog.ShowDialog(Window.GetWindow(this)) == true) await OpenFromUiAsync(dialog.FileName);
    }
    internal async Task OpenAsync(string path)
    {
        loading?.Cancel();
        var operation = new CancellationTokenSource(); loading = operation; var token = operation.Token;
        OpenButton.IsEnabled = RecordingViewButton.IsEnabled = false;
        RefreshLibraryActions();
        if (showingLibrary) RecordingLibraryStatus.Text = "Opening recording…";
        else Summary.Text = "Opening recording…";
        try
        {
            var loaded = await Task.Run(() => RecordedLog.Load(path, token), token);
            token.ThrowIfCancellationRequested(); log = loaded; loadingRows = true; rows.Clear();
            traceChoices = LoadTraceChoices();
            var usedColors = log.Channels.Select(channel => traceChoices.GetValueOrDefault(channel.Id)?.Color)
                .OfType<string>().ToHashSet(StringComparer.Ordinal);
            var usedGroups = log.Channels.Select(channel => traceChoices.GetValueOrDefault(channel.Id)?.Group)
                .OfType<string>().Where(group => TraceGroups.Contains(group)).ToHashSet(StringComparer.Ordinal);
            int index = 0;
            foreach (var channel in log.Channels)
            {
                var choice = traceChoices.GetValueOrDefault(channel.Id);
                string color = choice is not null && TracePalette.TryNormalize(choice.Color, out var savedColor)
                    ? savedColor : TracePalette.NextAvailableColor(usedColors, index);
                usedColors.Add(color);
                string group = choice?.Group is { } savedGroup && TraceGroups.Contains(savedGroup)
                    ? savedGroup : TraceGroups.First(candidate => !usedGroups.Contains(candidate));
                usedGroups.Add(group);
                var row = new ReplayChannel(channel)
                {
                    Selected = PreferredChannels.Contains(channel.Id, StringComparer.Ordinal),
                    Color = color,
                    Group = group
                };
                row.PropertyChanged += (_, args) =>
                {
                    if (loadingRows) return;
                    if (args.PropertyName == nameof(ReplayChannel.Selected) && rows.Count(r => r.Selected) > 6)
                    { row.Selected = false; return; }
                    bool saved = true;
                    if (args.PropertyName == nameof(ReplayChannel.Color))
                    {
                        saved = TraceChoiceStore.UpdateColor(traceChoicesPath, row.Data.Id, row.Color);
                        if (saved) TraceColorChanged?.Invoke(row.Data.Id, row.Color);
                    }
                    else if (args.PropertyName == nameof(ReplayChannel.Group))
                        saved = TraceChoiceStore.UpdateGroup(traceChoicesPath, row.Data.Id, row.Group, row.Color);
                    if (!saved) Summary.Text = "Trace choices could not be saved in the SpeedLink data folder.";
                    Draw();
                };
                rows.Add(row);
                index++;
            }
            if (!rows.Any(r => r.Selected)) rows[0].Selected = true;
            loadingRows = false;
            FileText.Text = System.IO.Path.GetFileName(System.IO.Path.GetDirectoryName(path)) + " · " + System.IO.Path.GetFileName(path);
            FileText.ToolTip = System.IO.Path.GetFullPath(path);
            TimeCursor.Maximum = Math.Max(.001, log.DurationSeconds); TimeCursor.Value = 0; Zoom.Value = 1;
            Warnings.Text = string.Join(" ", log.Warnings);
            ShowLibrary(false);
            Draw();
        }
        catch
        {
            if (ReferenceEquals(loading, operation))
            {
                if (showingLibrary)
                    RecordingLibraryStatus.Text = token.IsCancellationRequested ? "Opening cancelled." : "Choose another recording or use Open CSV.";
                else if (log is not null) Draw();
                else Summary.Text = token.IsCancellationRequested ? "Opening cancelled. Choose a recording." : "Recording could not be opened. Choose another file.";
            }
            throw;
        }
        finally
        {
            if (ReferenceEquals(loading, operation))
            {
                loading = null;
                OpenButton.IsEnabled = RecordingViewButton.IsEnabled = true;
                RefreshLibraryActions();
            }
            operation.Dispose();
        }
    }
    internal void CancelLoading()
    {
        loading?.Cancel();
        loadingLibrary?.Cancel();
    }
    private void ResetZoom_Click(object sender, RoutedEventArgs e) => Zoom.Value = 1;
    private void Position_Changed(object sender, RoutedPropertyChangedEventArgs<double> e) => Draw();
    private void Plots_SizeChanged(object sender, SizeChangedEventArgs e) { if (Math.Abs(e.NewSize.Width - e.PreviousSize.Width) > 1) Draw(); }
    private void TraceColor_Click(object sender, RoutedEventArgs e)
    {
        if (sender is not Button { DataContext: ReplayChannel row }) return;
        var picker = new TraceColorPicker(row.Color) { Owner = Window.GetWindow(this) };
        if (picker.ShowDialog() == true && picker.ChosenColor is { } color) row.Color = color;
    }
    internal void ApplyLiveTraceColor(string id, string color)
    {
        var row = rows.FirstOrDefault(row => row.Data.Id == id);
        if (row is null || row.Color == color) return;
        bool wasLoading = loadingRows;
        loadingRows = true;
        try { row.Color = color; }
        finally { loadingRows = wasLoading; }
        Draw();
    }
    private void OverlayPlotted_Click(object sender, RoutedEventArgs e)
    {
        var selected = rows.Where(r => r.Selected).ToArray();
        if (selected.Length < 2) return;
        string group = selected[0].Group;
        foreach (var row in selected) row.Group = group;
        Draw();
    }
    private void SeparatePlots_Click(object sender, RoutedEventArgs e)
    {
        foreach (var (row, index) in rows.Where(r => r.Selected).Select((row, index) => (row, index)))
            row.Group = TraceGroups[index];
        Draw();
    }
    private Dictionary<string, TraceChoice> LoadTraceChoices() => TraceChoiceStore.Load(traceChoicesPath);
    private void Draw()
    {
        if (log is null || showingLibrary || drawing || Plots is null) return;
        drawing = true;
        try
        {
            Plots.Children.Clear(); double duration = Math.Max(.001, log.DurationSeconds);
            double span = Math.Max(Math.Min(.1, duration), duration / Zoom.Value);
            double start = Math.Clamp(TimeCursor.Value - span / 2, 0, Math.Max(0, duration - span)), end = start + span;
            double width = Math.Max(100, Plots.ActualWidth);
            DrawElapsedRuler(start, end, width);
            ResetZoomButton.IsEnabled = Zoom.Value > 1;
            Summary.Text = $"{log.Rows:N0} scans · {log.Channels.Count} channels · {duration:0.###} s · cursor {TimeCursor.Value:0.###} s · view {start:0.###}–{end:0.###} s";
            var groups = rows.Where(r => r.Selected).GroupBy(r => r.Group)
                .OrderBy(group => int.Parse(group.Key, CultureInfo.InvariantCulture)).ToArray();
            OverlayButton.IsEnabled = PlottedChannels > 1 && groups.Length > 1;
            SeparateButton.IsEnabled = PlottedChannels > 1 && groups.Length < PlottedChannels;
            foreach (var group in groups)
            {
                var members = group.ToArray();
                bool sharedScale = members.Select(r => r.Unit).Distinct(StringComparer.Ordinal).Count() == 1;
                var panel = new StackPanel { Margin = new(0, 0, 0, 12) };
                panel.Children.Add(new TextBlock
                {
                    Text = members.Length == 1
                        ? members[0].Name
                        : sharedScale ? $"Plot {group.Key} · {members[0].Unit} · shared scale" : $"Plot {group.Key} · mixed units · shapes and timing",
                    Foreground = UiTheme.Muted
                });
                var visibleByRow = members.ToDictionary(row => row, row => row.Data.Samples.Where(p => p.SampleSeconds >= start && p.SampleSeconds <= end && p.Value.HasValue).ToArray());
                var allVisible = visibleByRow.Values.SelectMany(samples => samples).ToArray();
                (double Min, double Max) Range(RecordedSample[] samples)
                {
                    double minimum = samples.Length == 0 ? 0 : samples.Min(p => p.Value!.Value);
                    double maximum = samples.Length == 0 ? 1 : samples.Max(p => p.Value!.Value);
                    if (maximum - minimum < .001) { minimum -= .5; maximum += .5; }
                    return (minimum, maximum);
                }
                var sharedRange = Range(allVisible);
                foreach (var row in members)
                {
                    var channel = row.Data; var sample = channel.At(TimeCursor.Value);
                    string value = sample?.Value is double v ? v.ToString("0.###", CultureInfo.CurrentCulture) : "—";
                    string state = sample is null ? "No observation yet" : sample.Status;
                    string age = sample?.SampleSeconds is double a ? $" · sample age {(TimeCursor.Value - a) * 1000:0.#} ms" : "";
                    var range = sharedScale ? sharedRange : Range(visibleByRow[row]);
                    string rangeText = visibleByRow[row].Length == 0 ? " · no valid samples in view"
                        : $" · range {range.Min:0.###}–{range.Max:0.###} {channel.Unit}";
                    panel.Children.Add(new TextBlock
                    {
                        Text = $"{channel.Name} · {value} {channel.Unit} · {state}{age}{(sharedScale ? "" : rangeText)}",
                        TextTrimming = TextTrimming.CharacterEllipsis,
                        FontWeight = FontWeights.SemiBold,
                        Foreground = TracePalette.LegendForeground(row.Color, row.ColorBrush),
                        ToolTip = channel.Name
                    });
                }
                var canvas = new Canvas { Height = 105, Background = UiTheme.Panel, ClipToBounds = true, Margin = new(0, 6, 0, 3) };
                const double height = 89;
                double X(double time) => 8 + (time - start) / span * (width - 16);
                foreach (var row in members)
                {
                    var range = sharedScale ? sharedRange : Range(visibleByRow[row]);
                    // Keep each screen column's first/last points and extrema; never discard a narrow spike.
                    foreach (var segment in row.Data.Plot(start, end, Math.Min(10000, (int)width)))
                    {
                        var line = new Polyline { Stroke = row.ColorBrush, StrokeThickness = 1.7 };
                        foreach (var point in segment) line.Points.Add(new(X(point.SampleSeconds!.Value), 8 + height - (point.Value!.Value - range.Min) / (range.Max - range.Min) * height));
                        canvas.Children.Add(line);
                    }
                }
                var cursor = new Line { X1 = X(TimeCursor.Value), X2 = X(TimeCursor.Value), Y1 = 0, Y2 = 105, Stroke = UiTheme.Text, StrokeThickness = 1, StrokeDashArray = [3, 3] };
                canvas.Children.Add(cursor);
                canvas.MouseLeftButtonDown += (_, e) => TimeCursor.Value = Math.Clamp(start + (e.GetPosition(canvas).X - 8) / (width - 16) * span, 0, duration);
                panel.Children.Add(canvas);
                if (members.Length == 1)
                {
                    var channel = members[0].Data;
                    var visible = visibleByRow[members[0]];
                    string range = visible.Length == 0 ? "No valid samples in view" : $"{visible.Min(p => p.Value!.Value):0.###}–{visible.Max(p => p.Value!.Value):0.###} {channel.Unit}";
                    string maximumAge = channel.MaximumAgeSeconds is double maximum ? $"{maximum * 1000:0.#} ms" : "—";
                    panel.Children.Add(new TextBlock { Text = $"{range} · {channel.MeasuredHz:0.##} Hz recorded · {channel.Samples.Count - channel.AvailableCount:N0} unavailable · max recorded age {maximumAge}", Foreground = UiTheme.Muted, TextWrapping = TextWrapping.Wrap });
                }
                else if (sharedScale)
                    panel.Children.Add(new TextBlock { Text = allVisible.Length == 0 ? "No valid samples in view" : $"Shared range {sharedRange.Min:0.###}–{sharedRange.Max:0.###} {members[0].Unit}", Foreground = UiTheme.Muted, TextWrapping = TextWrapping.Wrap });
                else
                    panel.Children.Add(new TextBlock { Text = "Mixed-unit overlay compares shape and timing, not numeric magnitudes.", Foreground = UiTheme.Muted, TextWrapping = TextWrapping.Wrap });
                Plots.Children.Add(panel);
            }
        }
        finally { drawing = false; }
    }

    private void DrawElapsedRuler(double start, double end, double width)
    {
        ElapsedRuler.Children.Clear();
        ElapsedRuler.Children.Add(new Line { X1 = 8, X2 = width - 8, Y1 = 22, Y2 = 22, Stroke = UiTheme.Line });
        int intervals = width >= 420 ? 4 : 2;
        for (int i = 0; i <= intervals; ++i)
        {
            double fraction = (double)i / intervals;
            double x = 8 + fraction * (width - 16);
            var label = new TextBlock { Text = $"{start + fraction * (end - start):0.###} s", Foreground = UiTheme.Muted, FontSize = 11 };
            label.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));
            Canvas.SetLeft(label, Math.Clamp(x - label.DesiredSize.Width / 2, 0, Math.Max(0, width - label.DesiredSize.Width)));
            ElapsedRuler.Children.Add(label);
            ElapsedRuler.Children.Add(new Line { X1 = x, X2 = x, Y1 = 18, Y2 = 22, Stroke = UiTheme.Line });
        }
    }
    internal void SetView(double seconds, double zoom) { TimeCursor.Value = seconds; Zoom.Value = zoom; Draw(); }
    internal async Task<Dictionary<string, object?>> ExerciseOffline(string path, string screenshot)
    {
        string output = Path.GetDirectoryName(Path.GetFullPath(screenshot))!;
        traceChoicesPath = Path.Combine(output, "logger-traces-" + Guid.NewGuid().ToString("N") + ".json");
        traceChoices = [];
        await ExerciseRecordingLibraryOffline(path, output);
        await OpenAsync(path);
        await Dispatcher.InvokeAsync(() => { }, System.Windows.Threading.DispatcherPriority.ApplicationIdle);
        SetView(log!.DurationSeconds * .55, 2); UpdateLayout();
        await Dispatcher.InvokeAsync(() => { }, System.Windows.Threading.DispatcherPriority.ApplicationIdle);
        Draw(); UpdateLayout();
        if (ElapsedRuler.Children.OfType<TextBlock>().Count() < 3 || !ResetZoomButton.IsEnabled)
            throw new InvalidOperationException("Replay elapsed time labels or reset zoom are missing.");
        double cursor = TimeCursor.Value;
        ResetZoomButton.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        if (Zoom.Value != 1 || TimeCursor.Value != cursor || ResetZoomButton.IsEnabled ||
            ElapsedRuler.Children.OfType<TextBlock>().FirstOrDefault()?.Text != "0 s")
            throw new InvalidOperationException("Reset zoom did not restore the full elapsed-time ruler and retain the cursor.");
        SetView(cursor, 2);
        int expectedDefaults = Math.Max(1, log.Channels.Count(c => PreferredChannels.Contains(c.Id, StringComparer.Ordinal)));
        if (PlottedChannels != expectedDefaults || Plots.Children.Count != PlottedChannels) throw new InvalidOperationException("Replay channel selection or plots failed.");
        foreach (var row in rows) row.Selected = true;
        if (PlottedChannels != Math.Min(6, log.Channels.Count)) throw new InvalidOperationException("Replay selection failed its plot limit.");
        await Dispatcher.InvokeAsync(() => { }, System.Windows.Threading.DispatcherPriority.ApplicationIdle);
        UpdateLayout();
        if (Plots.Children.OfType<StackPanel>().Any(p => p.ActualHeight < 100 || p.ActualWidth < 100)) throw new InvalidOperationException("Replay plots were not laid out.");
        void Capture(string file)
        {
            var bitmap = new System.Windows.Media.Imaging.RenderTargetBitmap((int)ActualWidth, (int)ActualHeight, 96, 96, PixelFormats.Pbgra32);
            bitmap.Render(this); var encoder = new System.Windows.Media.Imaging.PngBitmapEncoder(); encoder.Frames.Add(System.Windows.Media.Imaging.BitmapFrame.Create(bitmap));
            using var output = File.Create(file); encoder.Save(output);
        }
        Capture(screenshot);
        var host = Window.GetWindow(this)!; host.Width = host.MinWidth; host.Height = host.MinHeight; UpdateLayout();
        await Dispatcher.InvokeAsync(() => { }, System.Windows.Threading.DispatcherPriority.ApplicationIdle);
        Draw(); UpdateLayout(); Capture(System.IO.Path.ChangeExtension(screenshot, ".minimum.png"));
        host.Width = 1180; host.Height = 850; UpdateLayout();
        await ExerciseTraceDisplayOffline(path, screenshot);
        var report = new Dictionary<string, object?> { ["passed"] = true, ["channels"] = log.Channels.Count, ["rows"] = log.Rows,
            ["plottedChannels"] = PlottedChannels, ["cursorSeconds"] = TimeCursor.Value, ["zoom"] = Zoom.Value,
            ["warnings"] = log.Warnings, ["hardwareAccessed"] = false, ["minimumLayout"] = new[] { ActualWidth, ActualHeight },
            ["recentRecordingsVerified"] = true, ["elapsedRulerAndResetVerified"] = true,
            ["traceColorsVerified"] = true, ["plotGroupsVerified"] = true, ["screenshot"] = screenshot };
        return report;
    }

    private async Task ExerciseTraceDisplayOffline(string path, string screenshot)
    {
        if (TracePalette.Colors.Length != 30 || TracePalette.Colors.Distinct().Count() != TracePalette.Colors.Length)
            throw new InvalidOperationException("Trace palette is missing or has duplicate colors.");
        var used = new HashSet<string>(StringComparer.Ordinal);
        for (int index = 0; index < 64; index++)
            if (!used.Add(TracePalette.NextAvailableColor(used, index)))
                throw new InvalidOperationException("Default trace colors repeated after the palette was exhausted.");
        await OpenAsync(path);
        if (rows.Where(r => r.Selected).Select(r => r.Color).Distinct().Count() != PlottedChannels)
            throw new InvalidOperationException("Default replay trace colors are not distinct.");
        var first = rows[0];
        string original = first.Color;
        var picker = new TraceColorPicker(original) { Owner = Window.GetWindow(this) };
        _ = Dispatcher.BeginInvoke(() =>
        {
            if (picker.SwatchCount != TracePalette.Colors.Length) throw new InvalidOperationException("Palette swatches are missing.");
            picker.SelectColor(TracePalette.Colors[^1]);
            if (!picker.CanAccept || !picker.AcceptForSmoke()) throw new InvalidOperationException("Palette swatch did not select a color.");
            picker.SetRgb("18", "52", "86");
            if (!picker.CanAccept || !picker.AcceptForSmoke() || picker.ChosenColor != "#123456")
                throw new InvalidOperationException("RGB input did not round trip exactly.");
            picker.ClickAcceptForSmoke();
        }, System.Windows.Threading.DispatcherPriority.Loaded);
        if (picker.ShowDialog() != true || picker.ChosenColor != "#123456")
            throw new InvalidOperationException("Trace color picker did not accept exact RGB values.");
        first.Color = picker.ChosenColor;
        if (LoadTraceChoices().GetValueOrDefault(first.Data.Id)?.Color != "#123456")
            throw new InvalidOperationException("Custom RGB value was not saved.");
        string firstId = first.Data.Id;
        await OpenAsync(path);
        if (rows.First(r => r.Data.Id == firstId).Color != "#123456")
            throw new InvalidOperationException("Custom RGB value was not restored on reopen.");
        var canceled = new TraceColorPicker("#123456") { Owner = Window.GetWindow(this) };
        _ = Dispatcher.BeginInvoke(() => { canceled.SetRgb("200", "10", "90"); canceled.ClickCancelForSmoke(); }, System.Windows.Threading.DispatcherPriority.Loaded);
        if (canceled.ShowDialog() != false || rows.First(r => r.Data.Id == firstId).Color != "#123456")
            throw new InvalidOperationException("Cancel changed the saved trace color.");
        foreach (var rgb in new[] { ("256", "0", "0"), ("-1", "0", "0"), ("1.5", "0", "0"), ("", "0", "0") })
        {
            var invalid = new TraceColorPicker("#123456");
            invalid.SetRgb(rgb.Item1, rgb.Item2, rgb.Item3);
            if (invalid.CanAccept || invalid.AcceptForSmoke()) throw new InvalidOperationException("Invalid RGB input was accepted.");
        }
        if (TracePalette.TryNormalize("#80123456", out _) || TracePalette.TryNormalize("#12GG56", out _))
            throw new InvalidOperationException("Nonopaque or malformed RGB color was accepted.");
        var lambda = rows.FirstOrDefault(r => r.Data.Id == "actual_lambda") ?? rows[0];
        var other = rows.FirstOrDefault(r => r.Data.Id == "desired_lambda") ?? rows.Skip(1).First();
        foreach (var row in rows) row.Selected = false;
        lambda.Selected = other.Selected = true;
        SeparateButton.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        if (Plots.Children.Count != 2) throw new InvalidOperationException("Separate plots were not restored.");
        other.Group = lambda.Group;
        SetView(1, 1); UpdateLayout(); Draw();
        if (Plots.Children.Count != 1 || Plots.Children.OfType<StackPanel>().Single().Children.OfType<Canvas>().Single().Children.OfType<Polyline>().Count() < 2)
            throw new InvalidOperationException("Matching plot groups did not overlay the selected traces.");
        var mixed = rows.FirstOrDefault(r => r.Data.Id == "engine_rpm" && r != lambda && r != other) ?? rows.First(r => r != lambda && r != other);
        mixed.Selected = true;
        if (mixed.Group == lambda.Group) mixed.Group = TraceGroups.First(group => group != lambda.Group);
        mixed.Group = lambda.Group;
        if (Plots.Children.Count != 1 || !Plots.Children.OfType<StackPanel>().Single().Children.OfType<TextBlock>().Any(t => t.Text.Contains("shape and timing", StringComparison.Ordinal)))
            throw new InvalidOperationException("Mixed-unit grouping was not accepted and explained.");
        string savedGroup = mixed.Group;
        await OpenAsync(path);
        if (rows.First(r => r.Data.Id == mixed.Data.Id).Group != savedGroup)
            throw new InvalidOperationException("Saved recording plot group was not restored.");
        foreach (var row in rows) row.Selected = PreferredChannels.Contains(row.Data.Id, StringComparer.Ordinal);
        if (!rows.Any(r => r.Selected)) rows[0].Selected = true;
        SeparateButton.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        CaptureTrace(screenshot, ".grouped.png");
        if (File.Exists(traceChoicesPath)) File.Delete(traceChoicesPath);

        void CaptureTrace(string file, string suffix)
        {
            UpdateLayout();
            var bitmap = new System.Windows.Media.Imaging.RenderTargetBitmap((int)Math.Max(1, ActualWidth), (int)Math.Max(1, ActualHeight), 96, 96, PixelFormats.Pbgra32);
            bitmap.Render(this);
            var encoder = new System.Windows.Media.Imaging.PngBitmapEncoder();
            encoder.Frames.Add(System.Windows.Media.Imaging.BitmapFrame.Create(bitmap));
            using var output = File.Create(Path.ChangeExtension(file, suffix));
            encoder.Save(output);
        }
    }

    private async Task ExerciseRecordingLibraryOffline(string csv, string output)
    {
        string fixtureRoot = Path.Combine(output, "replay-library-" + Guid.NewGuid().ToString("N"));
        string saved = MakeEntry("saved", """{"identity":{"calibration":"L3M6EG000"},"startedUtc":"2026-01-02T01:00:00Z","endedUtc":"2026-01-02T01:01:30Z","status":"Stopped","rows":1}""");
        string previous = MakeEntry("legacy", "damaged manifest");
        File.SetLastWriteTimeUtc(previous, new DateTime(2026, 1, 1, 1, 0, 0, DateTimeKind.Utc));
        string active = MakeEntry("active", """{"startedUtc":"2026-01-03T01:00:00Z","status":"Recording or interrupted"}""");
        string? priorFolder = recordingsFolder;
        var priorActive = activeRecording;
        try
        {
            ConfigureLibrary(fixtureRoot, () => active);
            await RefreshLibraryAsync();
            if (RecentRecordings.ItemsSource is not RecordingLibraryEntry[] { Length: 2 } entries
                || entries[0].CsvPath != saved || entries[0].Calibration != "L3M6EG000"
                || entries[0].Duration != TimeSpan.FromSeconds(90) || entries[0].Status != "Saved"
                || entries[1].CsvPath != previous || entries[1].Status != "Session details unavailable"
                || !OpenRecentRecordingButton.IsEnabled || !OpenButton.IsEnabled)
                throw new InvalidOperationException("Recent recording metadata, sort order or active-session exclusion was incorrect.");
            await OpenSelectedRecordingAsync();
            if (showingLibrary || OpenedPath != saved || log is null)
                throw new InvalidOperationException("Opening a recent recording did not return to its playback.");
        }
        finally
        {
            recordingsFolder = priorFolder;
            activeRecording = priorActive;
            ShowLibrary(false);
        }

        string MakeEntry(string name, string manifest)
        {
            string folder = Path.Combine(fixtureRoot, name);
            Directory.CreateDirectory(folder);
            string copy = Path.Combine(folder, "log.csv");
            File.Copy(csv, copy);
            File.WriteAllText(Path.Combine(folder, "session.json"), manifest);
            return copy;
        }
    }
}
