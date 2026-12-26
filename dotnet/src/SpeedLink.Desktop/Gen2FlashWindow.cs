using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;
using System.Text.Json.Nodes;
using System.Windows;
using System.Windows.Controls;
using Microsoft.Win32;
using SpeedLink.Core;
using SpeedLink.J2534;
using SpeedLink.Hardware;

namespace SpeedLink.Desktop;

internal sealed class Gen2FlashWindow : Window
{
    [DllImport("kernel32.dll")] private static extern uint SetThreadExecutionState(uint flags);
    private readonly TextBox image = new(), backup = new();
    private readonly ComboBox adapter = new() { MinWidth = 280 };
    private readonly CheckBox recoveryMode = new() { Content = "Recover an interrupted Gen 2 write", Margin = new(0,8,0,8) };
    private readonly ComboBox interruptedRuns = new() { MinWidth = 300 };
    private readonly List<string> additionalRunRoots = [];
    private readonly FlashBackupLibrary backupLibrary;
    private FrameworkElement? imageRow;
    private sealed record AdapterChoice(string Caption, Func<IBenchFlashTransport> Open, SerialAdapterPort? Port = null, string? DriverPath = null) { public override string ToString()=>Caption; }
    private sealed record InterruptedChoice(string Journal,string Caption) { public override string ToString()=>Caption; }
    private readonly Button check = new() { Content = "Check image & original backup" }, write = new() { Content = "Write Gen 2 ROM", IsEnabled = false };
    private readonly Button stop=new() {Content="Stop when safe",IsEnabled=false,HorizontalAlignment=HorizontalAlignment.Left};
    private CancellationTokenSource? cancel;
    private readonly CheckBox ready = new() { Content = "Ignition on, engine off. Stable power and USB will stay connected.", Margin = new(0, 12, 0, 12) };
    private readonly TextBlock status = new() { TextWrapping = TextWrapping.Wrap, Margin = new(0, 8, 0, 8) };
    private readonly TextBox events = new() { IsReadOnly = true, MinHeight = 200, TextWrapping = TextWrapping.Wrap, VerticalScrollBarVisibility = ScrollBarVisibility.Auto };
    private readonly ProgressBar progress = new() { Minimum = 0, Maximum = 100, Height = 16, Margin = new(0, 12, 0, 10) };
    private readonly List<Control> inputs = [];
    private Gen2FlashPlan? plan;
    private Gen2RecoveryPlan? recovery;
    private Gen2FlashWorkflow? workflow;
    private bool active;
    private readonly string vault;
    internal Gen2FlashWindow(string vault, FlashBackupLibrary? backups = null)
    {
        UiTheme.Ensure();
        this.vault = vault; Title = "SpeedLink · Gen 2 flashing and recovery"; Width = 980; Height = 760; MinWidth = 720; MinHeight = 560;
        backupLibrary = backups ?? new(Path.GetDirectoryName(vault)!, Path.Combine(Path.GetDirectoryName(vault)!, "backup-sources"));
        Background = UiTheme.Panel; Foreground = UiTheme.Text;
        var panel = new StackPanel { Margin = new(20) };
        Content = new ScrollViewer { Content = panel, VerticalScrollBarVisibility = ScrollBarVisibility.Auto };
        panel.Children.Add(new TextBlock { Text = "Gen 2 flashing and recovery", FontSize = 25, FontWeight = FontWeights.SemiBold });
        panel.Children.Add(new TextBlock { Text = "Gen 2 · L3ECEA000 / L3CGEE000 · Openport 2.0 or vLinker FS · OBDLink EX and other J2534 devices are experimental", Foreground = UiTheme.Amber, Margin = new(0, 6, 0, 10), TextWrapping = TextWrapping.Wrap });
        panel.Children.Add(new TextBlock { Text = "Writes all ten application regions while retaining both boot regions. Completion requires two full readbacks matching the intended image.", TextWrapping = TextWrapping.Wrap });
        imageRow=Row(panel, "ROM to write", image); Row(panel, "Original verified backup", backup);
        var findFolder=new Button { Content="Find backup or interrupted run folder…",HorizontalAlignment=HorizontalAlignment.Left };
        findFolder.Click+=(_,_)=>{
            var dialog=new OpenFolderDialog {Title="Locate a SpeedLink backup, data folder or interrupted run"};
            if(dialog.ShowDialog(this)==true){
                backupLibrary.Remember(dialog.FolderName);additionalRunRoots.Add(dialog.FolderName);
                if(recoveryMode.IsChecked==true)RefreshInterruptedRuns();
                Invalidate();status.Text="Folder remembered. Check the image and backup again.";
            }
        };
        panel.Children.Add(findFolder);inputs.Add(findFolder);
        panel.Children.Add(recoveryMode);inputs.Add(recoveryMode);
        var interruptedRow=new DockPanel { Margin=new(0,0,0,8) };
        interruptedRow.Children.Add(new TextBlock{Text="Interrupted run",Width=180,VerticalAlignment=VerticalAlignment.Center});
        interruptedRow.Children.Add(interruptedRuns);panel.Children.Add(interruptedRow);inputs.Add(interruptedRuns);
        interruptedRow.Visibility=Visibility.Collapsed;
        recoveryMode.Checked+=(_,_)=>{interruptedRow.Visibility=Visibility.Visible;RefreshInterruptedRuns();Invalidate();};
        recoveryMode.Unchecked+=(_,_)=>{interruptedRow.Visibility=Visibility.Collapsed;Invalidate();};
        interruptedRuns.SelectionChanged+=(_,_)=>Invalidate();
        var adapters = new DockPanel { Margin = new(0, 8, 0, 8) };
        adapters.Children.Add(new TextBlock { Text = "Adapter", Width = 180, VerticalAlignment = VerticalAlignment.Center });
        var choices=J2534Drivers.Discover(J2534AdapterKind.Installed)
            .Select(PassThruChoice)
            .Concat(SerialAdapterPort.Available().Select(SerialChoice)).ToArray();
        adapter.ItemsSource = choices;
        // SelectAdapter restores the shared device. Never guess from registry order.
        adapter.SelectedIndex = -1;
        adapter.SelectionChanged+=(_,_)=>Invalidate();
        adapters.Children.Add(adapter); panel.Children.Add(adapters); inputs.Add(adapter);
        panel.Children.Add(check); inputs.Add(check); panel.Children.Add(ready); panel.Children.Add(write);
        stop.Click+=(_,_)=>{cancel?.Cancel();stop.IsEnabled=false;};panel.Children.Add(stop);
        var open = new Button { Content = "Open run folder", HorizontalAlignment = HorizontalAlignment.Left, Margin = new(0, 8, 0, 0) };
        open.Click += (_, _) => { if (workflow?.RunFolder is { } path) Process.Start(new ProcessStartInfo(path) { UseShellExecute = true }); };
        panel.Children.Add(open); panel.Children.Add(progress); panel.Children.Add(status); panel.Children.Add(events);
        check.Click += async (_, _) => await Check(); write.Click += async (_, _) => await Write();
        ready.Checked += (_, _) => Refresh(); ready.Unchecked += (_, _) => Refresh();
        foreach (var box in new[] { image, backup }) box.TextChanged += (_, _) => Invalidate();
        Closing += (_, e) => { if (active) { e.Cancel = true; status.Text = "Wait for the active operation to finish. Keep power and USB connected."; } };
        status.Text = "Choose the image and check its original verified backup. Backup files can be found automatically or selected with Browse.";
    }
    private void Invalidate(){plan=null;recovery=null;ready.IsChecked=false;Refresh();}
    private static AdapterChoice SerialChoice(SerialAdapterPort port) => new(port.ToString(), () => port.OpenProgramming(gen2: true), Port: port);
    private static AdapterChoice PassThruChoice(J2534Driver device) =>
        new(device.AdapterName, () => BenchFlashTransport.Create(device, gen2LocalTest: true), DriverPath: device.LibraryPath);

    internal void SelectAdapter(SerialAdapterPort? port, J2534Driver? driver)
    {
        var selected=adapter.Items.Cast<AdapterChoice>().FirstOrDefault(c=>driver is not null
            ? string.Equals(c.DriverPath,driver.LibraryPath,StringComparison.OrdinalIgnoreCase)
            : c.Port?.Matches(port) == true);
        adapter.SelectedItem=selected;
    }
    private static string[] SafeDirectories(string path)
    {try{return Directory.GetDirectories(path);}catch(Exception error)when(error is IOException or UnauthorizedAccessException){return [];}}
    private void RefreshInterruptedRuns()
    {
        var choices=new List<InterruptedChoice>();var store=new BackupStore();
        foreach(string root in new[]{vault}.Concat(additionalRunRoots).Concat(backupLibrary.KnownFolders).Distinct(StringComparer.OrdinalIgnoreCase))
        {
            if(!Directory.Exists(root))continue;
            var locations=new[]{root}.Concat(SafeDirectories(root).Take(256));
            foreach(string location in locations)
            {
                foreach(string folder in new[]{location}.Concat(SafeDirectories(Path.Combine(location,"hardware")).Take(256)))
                {
                    string journal=Path.Combine(folder,"journal.jsonl");if(!File.Exists(journal))continue;
                    bool erased=false,reset=false;
                    var info=store.InspectJournal(journal,rows=>{
                        foreach(var row in rows){
                            string? name=row["event"]?.GetValue<string>();var data=row["details"];
                            if(name=="destructive_boundary")erased=true;
                            if(name=="response_received"&&data?["service"]?.GetValue<int>()==0x11&&data?["responseHex"]?.GetValue<string>()=="5101")reset=true;
                        }
                    });
                    if(info.Valid&&!info.Complete&&erased&&!reset&&info.Operation is "gen2_flash" or "gen2_recovery" or "gen2_local_flash" or "gen2_local_recovery")
                        choices.Add(new(journal,Path.GetFileName(location)+" · "+Path.GetFileName(folder)));
                }
            }
        }
        interruptedRuns.ItemsSource=choices.DistinctBy(c=>c.Journal,StringComparer.OrdinalIgnoreCase).OrderByDescending(c=>File.GetLastWriteTimeUtc(c.Journal)).ToArray();
        interruptedRuns.SelectedIndex=choices.Count>0?0:-1;
    }
    private FrameworkElement Row(Panel parent, string label, TextBox field)
    {
        var row = new DockPanel { Margin = new(0, 8, 0, 0) };
        row.Children.Add(new TextBlock { Text = label, Width = 180, VerticalAlignment = VerticalAlignment.Center });
        var browse = new Button { Content = "Browse…", Margin = new(8, 0, 0, 0) }; DockPanel.SetDock(browse, Dock.Right); row.Children.Add(browse);
        browse.Click += (_, _) => { var dialog = new OpenFileDialog { Filter = "ROM files|*.bin;*.rom|All files|*.*" }; if (dialog.ShowDialog(this) == true) field.Text = dialog.FileName; };
        row.Children.Add(field); parent.Children.Add(row); inputs.AddRange([field, browse]);
        return row;
    }
    private void Refresh()
    {
        foreach (var input in inputs) input.IsEnabled = !active;
        if(imageRow is not null)imageRow.IsEnabled=!active&&recoveryMode.IsChecked!=true;
        ready.IsEnabled = !active;
        write.Content=recoveryMode.IsChecked==true?"Recover original stock":"Write Gen 2 ROM";
        write.IsEnabled = !active && plan is not null && ready.IsChecked == true && adapter.SelectedItem is AdapterChoice;
        if(!active)stop.IsEnabled=false;
    }
    private async Task Check()
    {
        active = true; Refresh();
        try
        {
            string imagePath = image.Text, backupPath = backup.Text;
            var assembly = typeof(Gen2FlashWindow).Assembly;
            using var resource = assembly.GetManifestResourceStream("SpeedLink.Gen2FlashDriver.bin") ?? throw new InvalidDataException("Gen 2 RAM driver is missing.");
            using var memory = new MemoryStream(); resource.CopyTo(memory); byte[] driver = memory.ToArray();
            const string expected = Gen2FlashDriver.Sha256;
            bool restoring=recoveryMode.IsChecked==true;string? journal=(interruptedRuns.SelectedItem as InterruptedChoice)?.Journal;
            if(string.IsNullOrWhiteSpace(backupPath))
            {
                if(!restoring&&File.Exists(imagePath))backupLibrary.Remember(Path.GetDirectoryName(Path.GetFullPath(imagePath))!);
                EcuIdentity? live=null;
                if(!restoring)
                {
                    if(adapter.SelectedItem is not AdapterChoice selected)throw new InvalidDataException("Choose an adapter or browse to the original verified backup.");
                    status.Text="Identifying the ECU to find its original verified backup…";
                    live=await Task.Run(()=>{using var link=selected.Open();link.Initialize();var identity=ReadWorkflow.Identify(link);ReadWorkflow.CheckEngineStopped(link);return identity;});
                }
                string? found=null;
                foreach(string candidate in backupLibrary.Candidates("hardware",live,null,imagePath))
                {
                    try
                    {
                        await Task.Run(()=>{
                            if(restoring){if(journal is null)throw new InvalidDataException("Choose the interrupted run.");Gen2RecoveryPlan.Load(journal,candidate,driver,expected);}
                            else Gen2FlashPlan.Load(imagePath,candidate,driver,expected);
                        });
                        found=candidate;break;
                    }
                    catch(Exception error)when(error is IOException or InvalidDataException or UnauthorizedAccessException or System.Text.Json.JsonException){ }
                }
                backupPath=found??throw new InvalidDataException("The matching verified original backup was not found. Use Find backup or Browse to its rom.bin.");
                backup.Text=backupPath;
            }
            if(restoring)
            {
                if(journal is null)throw new InvalidDataException("Choose the saved interrupted run.");
                recovery=await Task.Run(()=>Gen2RecoveryPlan.Load(journal,backupPath,driver,expected));plan=recovery.Stock;
            }
            else { recovery=null;plan = await Task.Run(() => Gen2FlashPlan.Load(imagePath, backupPath, driver, expected)); }
            status.Text = (restoring?"Recovery bound to the selected interrupted run. ":"")+$"{plan.Profile.Identity} · {plan.ChangedBytes:N0} changed bytes · Original backup verified · Both boot regions retained\n" +
                "Write includes RAM-driver initialization, ten application regions, transfer CRC checks, reset and two full readbacks.";
        }
        catch (Exception error) { plan = null; status.Text = "Image/backup rejected: " + error.Message; }
        finally { active = false; ready.IsChecked = false; Refresh(); }
    }
    internal async Task<object> Smoke(string original, string screenshot, string? recoveryJournal = null, bool autoFindBackup = false)
    {
        if(string.IsNullOrWhiteSpace(original))
        {
            var originalChoices = adapter.ItemsSource;
            var originalSelection = adapter.SelectedItem;
            var ex = new SerialAdapterPort("COM99", SerialAdapterModel.ObdLinkEx);
            adapter.ItemsSource = new[] { SerialChoice(new SerialAdapterPort(ex.Name)), SerialChoice(ex) };
            SelectAdapter(ex, null);
            if (adapter.SelectedItem is not AdapterChoice selected || !ex.Matches(selected.Port))
                throw new InvalidOperationException("The Gen 2 window did not inherit the selected OBDLink EX.");
            var other = new J2534Driver("Other PassThru", "other.dll", J2534AdapterKind.Installed);
            adapter.ItemsSource = new[] { PassThruChoice(new("Openport 2.0", "op20pt32.dll")), PassThruChoice(other) };
            SelectAdapter(null, other);
            if (adapter.SelectedItem is not AdapterChoice choice || choice.Caption != "Other PassThru (experimental)" || write.IsEnabled)
                throw new InvalidOperationException("Gen 2 did not inherit the experimental J2534 choice.");
            SelectAdapter(null, other with { LibraryPath = "missing.dll" });
            if (adapter.SelectedItem is not null || write.IsEnabled)
                throw new InvalidOperationException("Gen 2 silently substituted another J2534 device.");
            adapter.ItemsSource = originalChoices;
            adapter.SelectedItem = originalSelection;
            using var resource=typeof(Gen2FlashWindow).Assembly.GetManifestResourceStream("SpeedLink.Gen2FlashDriver.bin")??throw new InvalidDataException("Gen 2 RAM driver missing.");
            using var data=new MemoryStream();resource.CopyTo(data);
            string hash=RomInspector.Hash(data.ToArray());
            if(hash!=Gen2FlashDriver.Sha256||write.IsEnabled)throw new InvalidDataException("Gen 2 resource or idle write guard failed.");
            await Capture(screenshot);
            return new {passed=true,writeRequiresConfirmation=true,hardwareAccess=false,driverSha256=hash,readbackPasses=2,
                supportedProfiles=new[]{"L3ECEA000","L3CGEE000"}};
        }
        image.Text = backup.Text = original;
        if(autoFindBackup){backupLibrary.Remember(Path.GetDirectoryName(Path.GetFullPath(original))!);backup.Clear();}
        if(recoveryJournal is not null)
        {
            additionalRunRoots.Add(Path.GetDirectoryName(Path.GetFullPath(recoveryJournal))!);
            recoveryMode.IsChecked=true;
            interruptedRuns.SelectedItem=interruptedRuns.Items.Cast<InterruptedChoice>().SingleOrDefault(c=>
                Path.GetFullPath(c.Journal).Equals(Path.GetFullPath(recoveryJournal),StringComparison.OrdinalIgnoreCase))
                ?? throw new InvalidOperationException("The saved interrupted run was not discovered by the recovery window.");
        }
        await Check();
        if (plan is null || plan.ChangedBytes != 0) throw new InvalidOperationException("The actual original backup did not produce a stock-to-stock plan: " + status.Text);
        if(recoveryJournal is not null && recovery is null)throw new InvalidOperationException("The interrupted run did not produce a recovery plan.");
        if (write.IsEnabled) throw new InvalidOperationException("Write enabled without the ignition/power confirmation.");
        await Capture(screenshot);
        return new { passed = true, plan.Profile.Calibration, plan.ChangedBytes, controlsEnabled = check.IsEnabled, writeRequiresConfirmation = !write.IsEnabled,
            adapterCount = adapter.Items.Count, driverSha256 = plan.DriverSha256, recoveryPlan = recovery is not null, autoBackupFound=autoFindBackup&&!string.IsNullOrEmpty(backup.Text),hardwareAccess = false };
    }
    private async Task Capture(string screenshot)
    {
        ShowActivated = false; Show();
        await Dispatcher.InvokeAsync(() => { }, System.Windows.Threading.DispatcherPriority.ApplicationIdle);
        UpdateLayout();
        var bitmap = new System.Windows.Media.Imaging.RenderTargetBitmap((int)ActualWidth, (int)ActualHeight, 96, 96, System.Windows.Media.PixelFormats.Pbgra32);
        bitmap.Render(this); var png = new System.Windows.Media.Imaging.PngBitmapEncoder(); png.Frames.Add(System.Windows.Media.Imaging.BitmapFrame.Create(bitmap));
        using (var file = File.Create(screenshot)) png.Save(file);
    }
    private async Task Write()
    {
        if (plan is not { } selected || adapter.SelectedItem is not AdapterChoice selectedAdapter || ready.IsChecked != true) return;
        active = true; Refresh(); workflow = new(); events.Clear();cancel=new();var token=cancel.Token;
        try
        {
            if(SetThreadExecutionState(0x80000001)==0)throw new IOException("Windows could not keep the PC awake for programming.");
            Directory.CreateDirectory(vault);
            if(new DriveInfo(Path.GetPathRoot(Path.GetFullPath(vault))!).AvailableFreeSpace<64*1024*1024)throw new IOException("At least 64 MiB of free space is required for write and readback records.");
            var updates = new Progress<BenchFlashProgress>(p =>
            {
                progress.Value = p.Fraction * 100; status.Text = p.Message;
                stop.IsEnabled=active&&p.CanCancel;
                if (events.LineCount == 0 || !events.Text.EndsWith(p.Message + Environment.NewLine, StringComparison.Ordinal))
                    events.AppendText(DateTime.Now.ToString("HH:mm:ss") + "  " + p.Stage + " · " + p.Message + Environment.NewLine);
                events.ScrollToEnd();
            });
            var savedRecovery=recovery;
            var result = await Task.Run(() => savedRecovery is null?workflow.Run(selected,selectedAdapter.Open,vault,updates,token):workflow.Recover(savedRecovery,selectedAdapter.Open,vault,updates,token));
            status.Text = "Write verified against two complete readbacks. Test results: " + result.Folder;
        }
        catch (Exception error)
        {
            status.Text = workflow.DestructiveRequestIssued ?
                "Write did not complete verification. Keep ECU power connected and retain the test results. " + error.Message :
                "Stopped before erasing the ECU. " + error.Message;
        }
        finally {
            await Dispatcher.InvokeAsync(()=>{},System.Windows.Threading.DispatcherPriority.ApplicationIdle);
            SetThreadExecutionState(0x80000000);active=false;plan=null;ready.IsChecked=false;
            cancel?.Dispose();cancel=null;Refresh();
        }
    }
}

public partial class MainWindow
{
    private async void Gen2Flash_Click(object sender, RoutedEventArgs e)
    {
        if (flashWorkspace?.IsWorking == true) return;
        try
        {
            await PrepareSharedProgramming();
            var window=new Gen2FlashWindow(Path.Combine(vault, "gen2-flash"),flashBackups) { Owner = this };
            window.SelectAdapter(SharedSerialPort, SharedDriver);
            window.ShowDialog();
        }
        catch (Exception error) { StatusText.Text = error.Message; }
    }
}
