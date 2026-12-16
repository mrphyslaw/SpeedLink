using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.Reflection;
using System.Text;
using System.Text.Json;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using Microsoft.Win32;
using SpeedLink.Core;
using SpeedLink.Hardware;
using SpeedLink.J2534;

namespace SpeedLink.Desktop;

public partial class MainWindow : Window
{
    public static readonly string Version = System.Reflection.CustomAttributeExtensions.GetCustomAttribute<System.Reflection.AssemblyInformationalVersionAttribute>(typeof(MainWindow).Assembly)?.InformationalVersion.Split('+')[0] ?? "unknown";
    private void Editor_Click(object sender, RoutedEventArgs e) => Navigate(1);
    private readonly string vault;
    private readonly RomInspector inspector = new();
    private readonly BackupStore store = new();
    private IReadTransport? transport;
    private FtdiSerialConnection? connection;
    private EcuIdentity? identity;
    private byte[]? image;
    private string? imagePath;
    private RomInspection? inspection;
    private bool busy, closing;
    private CancellationTokenSource? stop;
    private Task? activeWork;
    private readonly Dictionary<J2534AdapterKind, string> selectedDrivers = [];
    private J2534AdapterKind SelectedDriverKind => KindForAdapter(AdapterBox.SelectedIndex);
    public MainWindow() : this(null) { }
    internal MainWindow(string? testVault, RomInspector? editorInspector = null, TuningCodeGuard? editorGuard = null)
    {
        vault = testVault ?? Path.Combine(AppContext.BaseDirectory, "data");
        flashBackups = new(vault, testVault is null
            ? Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "SpeedLink", "BackupSources")
            : Path.Combine(testVault, "BackupSources"));
        definitionLibrary = new(Path.Combine(vault, "definitions")); definitionSnapshot = definitionLibrary.Load();
        UiTheme.Ensure();
        appearancePath = Path.Combine(vault, "appearance.txt");
        appearance = testVault is null || File.Exists(appearancePath) ? UiTheme.Load(appearancePath) : Appearance.Dark;
        greenForHighValues = UiTheme.LoadGreenForHighValues(MapColorDirectionPath);
        UiTheme.Apply(appearance, greenForHighValues);
        if (testVault is null)
        {
            SystemEvents.UserPreferenceChanged += WindowsAppearanceChanged;
            Closed += (_, _) => SystemEvents.UserPreferenceChanged -= WindowsAppearanceChanged;
        }
        InitializeComponent();
        if (editorInspector is not null && editorGuard is not null)
        {
            EditorPane = new(editorInspector, editorGuard); ((TabItem)Pages.Items[1]).Content = EditorPane;
        }
        EditorPane.Definitions = definitionSnapshot.Editors;
        ConfigureApplicationMenus();
        ConfigureWorkspaceLayout();
        ConfigureSharedConnection();
        Width = Math.Min(Width, Math.Max(MinWidth, SystemParameters.WorkArea.Width));
        Height = Math.Min(Height, Math.Max(MinHeight, SystemParameters.WorkArea.Height));
        Navigate(0);
        Closed += (_, _) => { RecordingsPane.CancelLoading(); readProgressTimer?.Stop(); };
        Title = $"SpeedLink · Alpha {Version}";
        BaudBox.ItemsSource = new[] { 115200, 38400, 57600, 230400, 500000, 1000000, 2000000 };
        BaudBox.SelectedItem = 115200;
        AdapterBox.ItemsSource = new[] { "Vgate vLinker FS", "Tactrix Openport 2.0", "Mongoose-Plus ISO/CAN3 (experimental)", "OBDLink EX (experimental)", "J2534" };
        LoadAdapterSelection();
        ReadFamilyBox.ItemsSource = new[] { "Gen 1 read protocol", "Gen 2 read protocol (experimental)" };
        ReadFamilyBox.SelectedIndex = 0;
        InitializeLogger();
        RefreshPorts();
        RefreshHistory();
        Controls();
        Navigate(ObdPage);
        if (definitionSnapshot.Entries.Any(e => e.Problem is not null)) StatusText.Text = "Some imported definitions were rejected · open Definitions for details";
    }
    private void Log(string message)
    {
        diagnosticSession?.Record("ui.message", new { message });
        LogBox.AppendText(DateTime.Now.ToString("HH:mm:ss") + "  " + message + Environment.NewLine);
        LogBox.ScrollToEnd();
    }
    private void Controls()
    {
        bool flashUsingAdapter = flashWorkspace?.HardwareInUse == true;
        bool flashWorking = flashWorkspace?.IsWorking == true;
        bool idle = !busy && !closing && !exportingReport && !flashWorking;
        ApplicationMenu.IsEnabled = Navigation.IsEnabled = !flashUsingAdapter;
        flashWorkspace?.SetConnectionUnavailable(busy || closing || exportingReport);
        FlashBackupButton.IsEnabled = idle && handoffBackup is not null;
        DefinitionsButton.IsEnabled = idle && transport is null;
        CrashReportsButton.IsEnabled = idle;
        SessionText.Text = transport is null ? "Offline" : identity?.Calibration ?? "Adapter connected";
        ConnectButton.IsEnabled = idle && transport is null;
        DisconnectButton.IsEnabled = idle && transport is not null;
        ReadButton.IsEnabled = idle && transport is not null && identity is not null && !transport.ReadAttempted && !loggerReadReconnectRequired;
        ReadButton.ToolTip = loggerReadReconnectRequired || transport?.ReadAttempted == true
            ? "Choose Reconnect for backup to start a new read session."
            : "Read and verify two matching copies of the ECU ROM.";
        RefreshReadConnection(idle);
        var readProfiles = RomInspector.KnownProfiles.Where(p => RomInspector.MatchesCalibrationId(p, identity?.Calibration)).ToArray();
        if (readProfiles.Length == 1) ReadFamilyBox.SelectedIndex = readProfiles[0].Family == "Gen2" ? 1 : 0;
        ReadFamilyBox.IsEnabled = idle && readProfiles.Length == 0;
        StopButton.IsEnabled = busy;
        OpenRomButton.IsEnabled = idle;
        CorrectButton.IsEnabled = idle && inspection?.CanCorrectChecksum == true;
        OpenBackupButton.IsEnabled = idle;
        PortBox.IsEnabled = idle && transport is null;
        BaudBox.IsEnabled = PortBox.IsEnabled;
        RefreshPortsButton.IsEnabled = PortBox.IsEnabled;
        RefreshHistoryButton.IsEnabled = idle;
        RefreshBackupActions(idle);
        AdapterBox.IsEnabled = idle && transport is null;
        DriverBox.IsEnabled = AdapterBox.IsEnabled;
        LoggerControls(idle);
        DiagnosticControls(idle);
        ObdControls(idle);
        RefreshSharedConnection();
    }
    private Task Run(Func<Task> action)
    {
        activeWork = RunCore(action);
        return activeWork;
    }
    private async Task RunCore(Func<Task> action)
    {
        if (busy || flashWorkspace?.IsWorking == true)
            return;
        busy = true;
        stop?.Dispose();
        stop = new();
        Controls();
        try
        {
            await action();
        }
        catch (OperationCanceledException) { StatusText.Text = "Stopped · partial files and journal retained"; Log(StatusText.Text); RefreshHistory(); }
        catch (Exception error) { diagnosticSession?.Error("operation.error", error); StatusText.Text = "Stopped · " + error.Message; Log(error.Message); RefreshHistory(); }
        finally
        {
            busy = false;
            Controls();
            if (closing)
                await FinishClose();
        }
    }
    private async void Connect_Click(object sender, RoutedEventArgs e) => await ConnectAdapter();
    private async Task ConnectAdapter(bool reconnect = false)
    {
        if (busy || closing || exportingReport || flashWorkspace?.IsWorking == true || (transport is not null && !reconnect))
            return;
        bool passThruAdapter = UsePassThru;
        var serialModel = SelectedSerialModel;
        var name = PortBox.Text.Trim();
        int baud = BaudBox.SelectedItem is int selectedBaud ? selectedBaud : 115200;
        var driver = DriverBox.SelectedItem as J2534Driver;
        if (MissingAdapterSetup() is string setup)
        {
            StatusText.Text = setup;
            OpenSharedConnection();
            return;
        }
        SharedConnectionPopup.IsOpen = false;
        StatusText.Text = reconnect ? "Reconnecting and identifying…" : "Connecting and identifying…";
        await Run(async () =>
        {
            var cancellation = stop!.Token;
            if (reconnect)
            {
                await Disconnect(updateStatus: false);
            }
            ClearReadProgress();
            await BeginDiagnostics();
            cancellation.ThrowIfCancellationRequested();
            diagnosticSession?.Record("connection.opening", new { adapter = AdapterBox.Text, port = passThruAdapter ? null : name, baud = passThruAdapter ? 0 : baud });
            var connected = await Task.Run(() =>
            {
                if (offlineConnectionFactory is { } testFactory) return testFactory();
                FtdiSerialConnection? serial = null;
                IReadTransport link;
                if (passThruAdapter)
                {
                    var passThru = new J2534ReadTransport(new NativeJ2534Channel(driver!, diagnosticSession), diagnostics: diagnosticSession);
                    link = passThru;
                    try { passThru.Initialize(); }
                    catch { passThru.Dispose(); throw; }
                }
                else
                {
                    serial = new FtdiSerialConnection(name, baud, serialModel);
                    diagnosticSession?.Record("serial.opened", new { backend = FtdiSerialConnection.Backend, originalLatencyMs = serial.OriginalLatency, latencyMs = 1, baud });
                    var elm = new StnReadTransport(serial, serialModel, diagnostics: diagnosticSession);
                    link = elm;
                    try { elm.Initialize(); }
                    catch { elm.Dispose(); throw; }
                }
                try
                {
                    if (diagnosticSession is not null) link = new DiagnosticTransport(link, diagnosticSession);
                    return (Link: link, Connection: serial, Identity: ReadWorkflow.Identify(link));
                }
                catch { link.Dispose(); throw; }
            });
            if (cancellation.IsCancellationRequested)
            {
                await Task.Run(connected.Link.Dispose);
                cancellation.ThrowIfCancellationRequested();
            }
            transport = connected.Link;
            connection = connected.Connection;
            identity = connected.Identity;
            obdWorkspace?.ResetForConnection();
            flashWorkspace?.ResetSharedConnectionState();
            diagnosticSession?.Record("connection.ready", new { identity.Adapter, identity.Calibration, identity.VinStatus, identity.CalibrationStatus });
            LoggerIdentityChanged();
            ShowEcuIdentity();
            StatusText.Text = "Connected · identification recorded";
            Log(IdentityText.Text);
            if (offlineConnectionFactory is null) SaveAdapterSelection();
        });
    }
    private void ShowEcuIdentity()
    {
        if (identity is not null)
            IdentityText.Text = $"{identity.Adapter}\n{identity.VehicleIdentifierLabel}: {identity.VehicleIdentifier ?? "unavailable"}    Calibration: {identity.Calibration ?? "unavailable"}";
    }
    private async void Disconnect_Click(object sender, RoutedEventArgs e) => await Run(() => Disconnect());
    private async Task Disconnect(bool updateStatus = true)
    {
        var link = transport;
        var serial = connection;
        transport = null;
        connection = null;
        identity = null;
        loggerReadReconnectRequired = false;
        if (link is not null)
        {
            await Task.Run(link.Dispose);
            var device = link is DiagnosticTransport traced ? traced.Inner : link;
            if (device is StnReadTransport elm)
            {
                BaudBox.SelectedItem = elm.Baud;
                if (elm.CloseWarning is not null)
                    Log("Adapter baud restore: " + elm.CloseWarning);
            }
            if (device is J2534ReadTransport passThru && passThru.CloseWarning is not null)
                Log("J2534 cleanup: " + passThru.CloseWarning);
            if (serial?.CleanupWarning is not null)
                Log("Adapter driver cleanup: " + serial.CleanupWarning);
        }
        IdentityText.Text = "Disconnected. No ECU has been identified.";
        obdWorkspace?.ShowDisconnected();
        if (updateStatus) StatusText.Text = "Disconnected";
        Log("Disconnected.");
    }
    private async void Read_Click(object sender, RoutedEventArgs e)
    {
        if (transport is null || identity is null || transport.ReadAttempted || loggerReadReconnectRequired)
            return;
        var link = transport;
        var expected = identity;
        var family = ReadFamilyBox.SelectedIndex == 1 ? ReadFamily.Gen2 : ReadFamily.Gen1;
        await Run(async () =>
        {
            BeginReadProgress();
            BackupResult result;
            try
            {
                var progress = readProgressCapture!;
                result = await Task.Run(() => new ReadWorkflow(store, inspector).ReadBackup(link, expected, vault, progress, stop!.Token, family));
                FinishReadProgress(true);
            }
            catch (OperationCanceledException) { FinishReadProgress(false, stopped: true); throw; }
            catch { FinishReadProgress(false); throw; }
            BackupText.Text = "Verified backup: " + result.Path;
            OfferBackupForFlash(result);
            Log("Verified backup saved: " + result.Path);
            if (!result.Inspection.ProfileRecognized)
                Log("Unknown ROM saved. The two reads match; checksum validation is unavailable for this layout.");
            else if (!result.Inspection.ProfileValid)
                Log("ROM saved. The two reads match, but one or more known-ROM checks did not pass.");
            StatusText.Text = "Backup verified · two matching reads";
            RefreshHistory();
            await VerifyPendingFlashRead(result.Path);
        });
    }
    private void Stop_Click(object sender, RoutedEventArgs e)
    {
        stop?.Cancel();
        if (readProgressActive) ReadProgressStage.Text = "Stopping after the current exchange…";
        StatusText.Text = "Stopping after the current exchange…";
    }
    private void RefreshPorts()
    {
        RefreshPortChoices(SerialConnection.GetPorts());
        RefreshDrivers();
        RefreshSharedConnection();
    }
    private void RefreshDrivers()
    {
        if (DriverBox.SelectedItem is J2534Driver selected)
            selectedDrivers[selected.Kind] = selected.LibraryPath;
        var kind = SelectedDriverKind;
        selectedDrivers.TryGetValue(kind, out var selectedDriver);
        var drivers = J2534Drivers.Discover(kind);
        DriverBox.ItemsSource = drivers;
        DriverBox.SelectedItem = selectedDriver is null
            ? kind == J2534AdapterKind.Tactrix
                ? drivers.FirstOrDefault(item => Path.GetFileName(item.LibraryPath).Equals("op20pt32.dll", StringComparison.OrdinalIgnoreCase)) ?? drivers.FirstOrDefault()
                : drivers.FirstOrDefault()
            : drivers.FirstOrDefault(item => item.LibraryPath.Equals(selectedDriver, StringComparison.OrdinalIgnoreCase));
    }
    private void Adapter_Changed(object sender, SelectionChangedEventArgs e)
    {
        if (SerialPanel is null || TactrixPanel is null)
            return;
        bool passThruAdapter = UsePassThru;
        bool mongoose = AdapterBox.SelectedIndex == MongooseIndex;
        bool obdLinkEx = AdapterBox.SelectedIndex == ObdLinkExIndex;
        bool installed = AdapterBox.SelectedIndex == J2534Index;
        SerialPanel.Visibility = passThruAdapter ? Visibility.Collapsed : Visibility.Visible;
        TactrixPanel.Visibility = passThruAdapter ? Visibility.Visible : Visibility.Collapsed;
        if (DriverCaption is not null)
            DriverCaption.Text = installed ? "Installed J2534 device" : "J2534 driver";
        AdapterNote.Visibility = mongoose || obdLinkEx ? Visibility.Visible : Visibility.Collapsed;
        AdapterNote.Text = obdLinkEx
            ? "OBDLink EX support is experimental. Diagnostics, logging, backups, flashing and recovery have offline coverage. Physical testing is pending."
            : "Mongoose supports experimental reading, logging and Gen 1 programming. Physical programming qualification is pending.";
        RefreshDrivers();
        bool noJ2534 = installed && DriverBox.Items.Count == 0;
        StatusText.Text = mongoose ? "Experimental · select the installed Mongoose-Plus ISO/CAN3 driver"
            : obdLinkEx ? "Experimental · select the OBDLink EX COM port"
            : noJ2534 ? J2534Drivers.NoneInstalledMessage
            : installed ? "Ready · select an installed J2534 device"
            : passThruAdapter ? "Ready · select the installed Tactrix driver" : "Ready · select your adapter COM port";
    }
    private void RefreshPorts_Click(object sender, RoutedEventArgs e) => RefreshPorts();
    private void LoadImage(string path)
    {
        if (new FileInfo(path).Length != RomInspector.RomSize)
            throw new InvalidDataException("Select a complete 1 MiB image.");
        var data = File.ReadAllBytes(path);
        var info = inspector.Inspect(data);
        image = data;
        imagePath = path;
        inspection = info;
        static string Show(bool? value) => value is null ? "Not available" : value.Value ? "PASS" : "FAIL";
        var text = new StringBuilder($"File: {path}\n\n{(info.ProfileRecognized ? "Known ROM: " + info.Calibration : "Unknown ROM — no known checksum layout")}\nSize: {info.Size:N0} bytes\n\nSHA-256:\n{info.Sha256}\n\n");
        if (info.ProfileRecognized)
        {
            text.AppendLine($"Software identity: {Show(info.IdentityValid)}\nRecognized boot code: {Show(info.BootRecognized)}\nChecksum layout: {Show(info.ChecksumLayoutRecognized)}");
            if (info.ChecksumLayoutRecognized)
            {
                text.AppendLine($"Checksum: {info.Checksum} / expected {info.ExpectedChecksum} [{Show(info.ChecksumValid)}]");
                if (info.IntegrityPolicy == "native_code_correction")
                    text.AppendLine($"Code sum: 0x004000–0x0BFFFF, excluding 0x01C000–0x01FFFF. Four application markers are also checked.\nCorrection word: 0x{info.CorrectionAddress:X6}. Correction requires the supported program layout. Additional calibration integrity is not established.\n");
                else text.AppendLine($"Checksum region: 0x{info.ChecksumStart:X6}–0x0FFFFF\nCorrection word: 0x{info.CorrectionAddress:X6}\n");
            }
            else
                text.AppendLine("Checksum validation: unavailable for this layout.\n");
        }
        else
            text.AppendLine("Checksum validation: unavailable for this layout. A definition is not required to read or save the ROM.\n");
        text.AppendLine("Vehicle match and factory provenance: unverified. Checksum correction saves a separate file.");
        RomText.Text = text.ToString();
        Controls();
    }
    private void OpenRom_Click(object sender, RoutedEventArgs e)
    {
        var dialog = new OpenFileDialog { Title = "Open full 1 MiB ROM", Filter = "ROM images|*.bin;*.rom|All files|*.*" };
        if (dialog.ShowDialog(this) == true)
            TryFile(() => LoadImage(dialog.FileName));
    }
    private void Correct_Click(object sender, RoutedEventArgs e)
    {
        if (image is null || imagePath is null || inspection?.CanCorrectChecksum != true)
            return;
        TryFile(() =>
        {
            var corrected = inspector.CorrectedCopy(image);
            var dialog = new SaveFileDialog { Title = "Save a new checksum-corrected copy", FileName = Path.GetFileNameWithoutExtension(imagePath) + "_checksum.bin", DefaultExt = ".bin", Filter = "ROM images|*.bin" };
            if (dialog.ShowDialog(this) == true)
            {
                DurableStorage.NewFile(store.FileSystem, dialog.FileName, corrected);
                Log("Saved corrected copy: " + dialog.FileName);
            }
        });
    }
    private void OpenBackup_Click(object sender, RoutedEventArgs e)
    {
        var dialog = new OpenFileDialog { Title = "Select rom.bin from a verified backup", Filter = "Backup ROM|rom.bin" };
        if (dialog.ShowDialog(this) == true)
            TryFile(() => LoadVerifiedBackup(dialog.FileName));
    }
    private void LoadVerifiedBackup(string path)
    {
        store.Load(path);
        LoadImage(path);
        BackupText.Text = "Verified backup: " + path;
    }
    private void TryFile(Action action)
    {
        try
        {
            action();
        }
        catch (Exception error) { MessageBox.Show(this, error.Message, "Cannot open or save file", MessageBoxButton.OK, MessageBoxImage.Error); }
    }
    private static string Resource(string name)
    {
        using var stream = Assembly.GetExecutingAssembly().GetManifestResourceStream(name) ?? throw new InvalidDataException("Missing resource: " + name);
        using var reader = new StreamReader(stream);
        return reader.ReadToEnd();
    }
    private void About_Click(object sender, RoutedEventArgs e) => MessageBox.Show(this,
        Resource("SpeedLink.About.txt").Replace("{version}", Version).Replace("{runtime}", Environment.Version.ToString()), "About SpeedLink");
    private Window HelpWindow(string document = "Getting started") => HelpWindow(document, null, this);
    internal static Window HelpWindow(string document, string? heading, Window? owner)
    {
        var documents = new Dictionary<string, string> { ["Getting started"] = "SpeedLink.Help.md", ["Adapters / testing"] = "SpeedLink.AdapterHelp.md", ["Report a problem"] = "SpeedLink.SupportHelp.md", ["Logger"] = "SpeedLink.LoggerHelp.md", ["Editor"] = "SpeedLink.EditorHelp.md", ["Gen 2 (experimental)"] = "SpeedLink.Gen2Help.md", ["GNU GPL license"] = "SpeedLink.LICENSE", ["Known-ROM checks"] = "SpeedLink.Profiles.md" };
        foreach (var name in Assembly.GetExecutingAssembly().GetManifestResourceNames().Where(x => x.StartsWith("SpeedLink.Notices.", StringComparison.Ordinal)))
            documents["Notices / " + name[18..]] = name;
        documents["Gen 1 flashing and recovery"] = "SpeedLink.FlashingHelp.md";
        documents["Gen 2 flashing and recovery"] = "SpeedLink.Gen2FlashingHelp.md";
        documents["Engine diagnostics"] = "SpeedLink.ObdHelp.md";
        documents["Navigation"] = "SpeedLink.NavigationHelp.md";
        documents["Tuning guide"] = "SpeedLink.TuningHelp.md";
        var panel = new DockPanel { Margin = new Thickness(16) };
        var chooser = new ComboBox { ItemsSource = documents.Keys, Margin = new Thickness(0, 0, 0, 12) };
        DockPanel.SetDock(chooser, Dock.Top);
        panel.Children.Add(chooser);
        var text = new TextBox { IsReadOnly = true, TextWrapping = TextWrapping.Wrap, VerticalScrollBarVisibility = ScrollBarVisibility.Auto, Padding = new Thickness(12) };
        panel.Children.Add(text);
        chooser.SelectionChanged += (_, _) => text.Text = Resource(documents[(string)chooser.SelectedItem]);
        chooser.SelectedItem = documents.ContainsKey(document) ? document : "Getting started";
        if (heading is not null)
            text.Loaded += (_, _) =>
            {
                int offset = text.Text.IndexOf("\n## " + heading, StringComparison.Ordinal);
                if (offset >= 0) text.ScrollToLine(text.GetLineIndexFromCharacterIndex(offset + 1));
            };
        return new Window { Owner = owner, Title = "SpeedLink — Help & licenses", Width = 860, Height = 650, Content = panel };
    }
    private void Help_Click(object sender, RoutedEventArgs e) => HelpWindow().Show();
    private bool closeApproved;
    private async void Window_Closing(object? sender, CancelEventArgs e)
    {
        if (flashWorkspace?.IsWorking == true)
        {
            e.Cancel = true;
            Navigate(FlashPage);
            flashWorkspace.ShowWorkingMessage();
            return;
        }
        if (!closeApproved && !EditorPane.MayClose()) { e.Cancel = true; return; }
        if (!closeApproved)
        {
            SaveLoggerSettings();
            if (offlineConnectionFactory is null) SaveAdapterSelection();
        }
        closeApproved = true;
        EditorPane.PrepareHostClose();
        if (transport is null && !busy && diagnosticSession is null)
            return;
        e.Cancel = true;
        closing = true;
        if (busy)
        {
            stop?.Cancel();
            StatusText.Text = "Stopping before closing…";
        }
        else
            await FinishClose();
    }
    private async Task FinishClose()
    {
        try
        {
            await Disconnect();
        }
        catch (Exception error) { Log(error.Message); }
        finally
        {
            if (diagnosticSession is not null) { await diagnosticSession.DisposeAsync(); diagnosticSession = null; }
            closing = false; stop?.Dispose(); Close();
        }
    }
    public void RunSmoke(string[] args)
    {
        Show();
        UpdateLayout();
        if (new System.Windows.Automation.Peers.TabControlAutomationPeer(Pages).GetChildren()?.Count != Pages.Items.Count)
            throw new InvalidOperationException("Workspace automation containers missing.");
        if (Navigation.Children.OfType<RadioButton>().Count() != 4 || Pages.Items.Count != ObdPage + 1 || !ReferenceEquals(Pages.Items[ObdPage], ObdTab) || !ReferenceEquals(Pages.Items[FlashPage], FlashTab) ||
            transport is not null || image is not null || !ConnectButton.IsEnabled || ReadButton.IsEnabled || CorrectButton.IsEnabled)
            throw new InvalidOperationException("Unexpected startup state.");
        if (AdapterBox.Items.Count != 5 || AdapterBox.SelectedIndex != 0 || typeof(ReadWorkflow).Assembly.GetType("SpeedLink.Core.Simulator") is not null ||
            AdapterBox.Items[0] is not "Vgate vLinker FS" || AdapterBox.Items[ObdLinkExIndex] is not "OBDLink EX (experimental)" || AdapterBox.Items[J2534Index] is not "J2534")
            throw new InvalidOperationException("Unexpected connection modes.");
        AdapterBox.SelectedIndex = 1;
        UpdateLayout();
        if (SerialPanel.Visibility != Visibility.Collapsed || TactrixPanel.Visibility != Visibility.Visible || ReadButton.IsEnabled)
            throw new InvalidOperationException("Unexpected Tactrix selection state.");
        if (DriverBox.Items.Count > 1)
        {
            var originalDriver = DriverBox.SelectedItem as J2534Driver;
            DriverBox.SelectedIndex = 0;
            var selected = ((J2534Driver)DriverBox.SelectedItem).LibraryPath;
            RefreshPorts();
            if ((DriverBox.SelectedItem as J2534Driver)?.LibraryPath != selected)
                throw new InvalidOperationException("Driver refresh lost the selected registered entry.");
            DriverBox.SelectedItem = DriverBox.Items.Cast<J2534Driver>().First(item => item.LibraryPath == originalDriver!.LibraryPath);
        }
        AdapterBox.SelectedIndex = MongooseIndex; UpdateLayout();
        if (SerialPanel.Visibility != Visibility.Collapsed || TactrixPanel.Visibility != Visibility.Visible || AdapterNote.Visibility != Visibility.Visible ||
            !StatusText.Text.Contains("Experimental", StringComparison.Ordinal) || ReadButton.IsEnabled ||
            DriverBox.Items.Cast<J2534Driver>().Any(d => d.Kind != J2534AdapterKind.MongoosePlusIsoCan3 || !d.Experimental))
            throw new InvalidOperationException("Unexpected experimental Mongoose selection state.");
        RefreshPorts();
        AdapterBox.SelectedIndex = 1; UpdateLayout();
        if (AdapterNote.Visibility != Visibility.Collapsed || DriverBox.Items.Cast<J2534Driver>().Any(d => d.Kind != J2534AdapterKind.Tactrix))
            throw new InvalidOperationException("Experimental driver selection leaked into the Tactrix path.");
        AdapterBox.SelectedIndex = ObdLinkExIndex;
        UpdateLayout();
        if (SerialPanel.Visibility != Visibility.Visible || TactrixPanel.Visibility != Visibility.Collapsed ||
            AdapterNote.Visibility != Visibility.Visible || SelectedSerialModel != SerialAdapterModel.ObdLinkEx || SharedDriver is not null || ReadButton.IsEnabled)
            throw new InvalidOperationException("Unexpected experimental OBDLink EX selection state.");
        AdapterBox.SelectedIndex = J2534Index;
        UpdateLayout();
        if (SerialPanel.Visibility != Visibility.Collapsed || TactrixPanel.Visibility != Visibility.Visible ||
            DriverCaption.Text != "Installed J2534 device" || !UsePassThru ||
            DriverBox.Items.Cast<J2534Driver>().Any(d => d.Kind != J2534AdapterKind.Installed))
            throw new InvalidOperationException("Unexpected J2534 selection state.");
        if (DriverBox.Items.Count == 0)
        {
            if (StatusText.Text != J2534Drivers.NoneInstalledMessage || MissingAdapterSetup() != J2534Drivers.NoneInstalledMessage)
                throw new InvalidOperationException("An empty J2534 list did not say that no PassThru devices are installed.");
        }
        else if (MissingAdapterSetup() is not null || DriverBox.SelectedItem is not J2534Driver)
            throw new InvalidOperationException("An installed J2534 device could not be selected.");
        AdapterBox.SelectedIndex = 0;
        UpdateLayout();
        if (SerialPanel.Visibility != Visibility.Visible || TactrixPanel.Visibility != Visibility.Collapsed || UsePassThru || SelectedSerialModel != SerialAdapterModel.VLinkerFs)
            throw new InvalidOperationException("J2534 selection left vLinker FS unavailable.");
        AdapterBox.SelectedIndex = ObdLinkExIndex;
        UpdateLayout();
        if (SelectedSerialModel != SerialAdapterModel.ObdLinkEx || UsePassThru || SharedDriver is not null || SerialPanel.Visibility != Visibility.Visible)
            throw new InvalidOperationException("J2534 selection left OBDLink EX unavailable.");
        AdapterBox.SelectedIndex = 0;
        VerifyLoggerSmoke(args);
        if (!Resource("SpeedLink.About.txt").Contains("{version}", StringComparison.Ordinal))
            throw new InvalidDataException("About resource missing.");
        if (!Resource("SpeedLink.AdapterHelp.md").Contains("Mongoose-Plus ISO/CAN3 (experimental)", StringComparison.Ordinal) ||
            !Resource("SpeedLink.AdapterHelp.md").Contains("J2534 PassThru", StringComparison.Ordinal))
            throw new InvalidDataException("Adapter testing guide missing.");
        var help = HelpWindow();
        help.Show();
        help.UpdateLayout();
        help.Close();
        int open = Array.IndexOf(args, "--open-backup");
        if (open >= 0 && open + 1 < args.Length)
        {
            LoadVerifiedBackup(args[open + 1]);
            Pages.SelectedIndex = 4;
        }
        open = Array.IndexOf(args, "--open-rom");
        if (open >= 0 && open + 1 < args.Length)
        {
            LoadImage(args[open + 1]);
            Pages.SelectedIndex = 4;
        }
        UpdateLayout();
        int at = Array.IndexOf(args, "--screenshot");
        if (at >= 0 && at + 1 < args.Length)
        {
            var bitmap = new RenderTargetBitmap((int)ActualWidth, (int)ActualHeight, 96, 96, PixelFormats.Pbgra32);
            bitmap.Render(this);
            var encoder = new PngBitmapEncoder();
            encoder.Frames.Add(BitmapFrame.Create(bitmap));
            using var file = File.Create(args[at + 1]);
            encoder.Save(file);
        }
        at = Array.IndexOf(args, "--smoke-report");
        if (at >= 0 && at + 1 < args.Length)
            File.WriteAllText(args[at + 1], JsonSerializer.Serialize(new
            {
                passed = true,
                version = Version,
                runtimeVersion = Environment.Version.ToString(),
                framework = "WPF / .NET 10",
                pages = Pages.Items.Count,
                mainSections = Navigation.Children.OfType<RadioButton>().Count(),
                loggerChannels = loggerRows.Count,
                loggerProfiles = LoggerDefinition.Known.Count,
                editorDefinitions = definitionSnapshot.Editors.Count,
                definitionImportAvailable = DefinitionsButton.IsEnabled,
                importedDefinitions = definitionSnapshot.Entries.Count(entry => entry.Imported),
                loggerCalibration = loggerDefinition.SoftwareIds.Single(),
                stockRomLogger = true,
                realEcuLoggerValidated = false,
                supportedHardware = new[] { "Vgate vLinker FS", "Tactrix Openport 2.0" },
                processBits = IntPtr.Size * 8,
                tactrixSelectionVerified = true,
                mongooseSelectionVerified = true,
                j2534SelectionVerified = true,
                experimentalHardware = new[] { "Mongoose-Plus ISO/CAN3", "OBDLink EX" },
                obdLinkExSelectionVerified = true,
                mongooseHardwareTested = false,
                registeredDriverNames = DriverBox.Items.Cast<J2534Driver>().Select(item => item.Name).ToArray(),
                simulatorAvailable = false,
                liveProgrammingEnabled = true,
                programmingFamily = "Gen1",
                programmingFamilies = new[] { "Gen1", "Gen2" },
                gen2ProgrammingTargets = new[] { "L3ECEA000", "L3CGEE000" },
                gen2BenchTestedTargets = new[] { "L3ECEA000" },
                experimentalProgrammingAdapters = new[] { "Mongoose-Plus ISO/CAN3", "OBDLink EX" },
                programmingTargets = RomInspector.KnownProfiles.Where(profile => BenchFlashWorkflow.IsNativeWriterVerified(profile.Calibration))
                    .Select(profile => profile.Calibration).ToArray(),
                noRomBundled = true,
                bundledHelpVerified = true,
                openedImageSha256 = image is null ? null : RomInspector.Hash(image),
                checksumCorrectionAvailable = CorrectButton.IsEnabled,
                backupReopened = args.Contains("--open-backup", StringComparer.Ordinal)
            }, new JsonSerializerOptions { WriteIndented = true }));
        Close();
    }
}
