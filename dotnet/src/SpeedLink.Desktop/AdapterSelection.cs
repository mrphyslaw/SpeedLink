using System.IO;
using System.Text.Json;
using System.Windows;
using SpeedLink.Core;
using SpeedLink.Hardware;
using SpeedLink.J2534;

namespace SpeedLink.Desktop;

internal sealed record SerialAdapterPort(string Name, SerialAdapterModel Model = SerialAdapterModel.VLinkerFs)
{
    public override string ToString() => Model == SerialAdapterModel.ObdLinkEx
        ? $"OBDLink EX ({Name}) · experimental"
        : $"vLinker FS ({Name})";

    public bool Matches(SerialAdapterPort? other) =>
        other is not null && Model == other.Model && Name.Equals(other.Name, StringComparison.OrdinalIgnoreCase);

    public static IEnumerable<SerialAdapterPort> Available() => SerialConnection.GetPorts().SelectMany(port =>
        new[] { new SerialAdapterPort(port), new SerialAdapterPort(port, SerialAdapterModel.ObdLinkEx) });

    public IBenchFlashTransport OpenProgramming(bool gen2 = false) =>
        new StnFlashTransport(new FtdiSerialConnection(Name, StnReadTransport.DefaultBaud, Model), Model, gen2LocalTest: gen2);
}

internal sealed record SerialAdapterChoice(SerialAdapterModel Model)
{
    public override string ToString() => Model == SerialAdapterModel.ObdLinkEx
        ? "OBDLink EX (experimental)" : "Vgate vLinker FS";
}

public partial class MainWindow
{
    private sealed record AdapterSelection(string Adapter, string? Port, int Baud, string? Driver);
    private string? preferredDriverPath;
    private SerialAdapterModel pendingSerial = SerialAdapterModel.VLinkerFs;
    private bool UsePassThru => AdapterBox.SelectedItem is J2534Driver;
    private SerialAdapterModel SelectedSerialModel => AdapterBox.SelectedItem is SerialAdapterChoice choice
        ? choice.Model : SerialAdapterModel.VLinkerFs;
    private SerialAdapterPort? SharedSerialPort =>
        AdapterBox.SelectedItem is SerialAdapterChoice && PortBox.Text.Trim() is { Length: > 0 } port ? new(port, SelectedSerialModel) : null;
    private J2534Driver? SharedDriver => AdapterBox.SelectedItem as J2534Driver;

    private AdapterSelection? rememberedAdapter;
    private string AdapterSettingsPath => Path.Combine(vault, "adapter-settings.json");

    private void RefreshPortChoices(string[] found)
    {
        string selected = PortBox.Text.Trim();
        if (selected.Length == 0) selected = rememberedAdapter?.Port ?? "";
        PortBox.ItemsSource = found;
        PortBox.Text = found.FirstOrDefault(port => port.Equals(selected, StringComparison.OrdinalIgnoreCase))
            ?? (selected.Length == 0 && found.Length == 1 ? found[0] : "");
        SharedAdapterChanged();
    }

    private void LoadAdapterSelection()
    {
        try
        {
            if (File.Exists(AdapterSettingsPath) && new FileInfo(AdapterSettingsPath).Length <= 16384)
                rememberedAdapter = JsonSerializer.Deserialize<AdapterSelection>(File.ReadAllText(AdapterSettingsPath));
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or JsonException)
        {
            Log("Adapter settings could not be read: " + error.Message);
        }

        pendingSerial = rememberedAdapter?.Adapter == "ObdLinkEx" ? SerialAdapterModel.ObdLinkEx : SerialAdapterModel.VLinkerFs;
        if (rememberedAdapter?.Adapter is "Tactrix" or "Mongoose" or "J2534")
            preferredDriverPath = rememberedAdapter.Driver;
        if (pendingSerial == SerialAdapterModel.ObdLinkEx && rememberedAdapter?.Baud is int baud && BaudBox.Items.Contains(baud))
            BaudBox.SelectedItem = baud;
    }

    private void RefreshAdapterList() => SetAdapterList(J2534Drivers.Discover(J2534AdapterKind.Installed));

    private void SetAdapterList(IReadOnlyList<J2534Driver> drivers)
    {
        if (SharedDriver is { } current)
            preferredDriverPath = current.LibraryPath;
        var keepSerial = AdapterBox.SelectedItem as SerialAdapterChoice;
        bool startup = AdapterBox.Items.Count == 0;
        AdapterBox.ItemsSource = new List<object>
        {
            new SerialAdapterChoice(SerialAdapterModel.VLinkerFs),
            new SerialAdapterChoice(SerialAdapterModel.ObdLinkEx)
        }.Concat(drivers.Cast<object>()).ToArray();
        J2534Driver? Match(string? path) => path is { Length: > 0 }
            ? drivers.FirstOrDefault(item => item.LibraryPath.Equals(path, StringComparison.OrdinalIgnoreCase)) : null;
        if (keepSerial is not null)
            AdapterBox.SelectedItem = AdapterBox.Items.OfType<SerialAdapterChoice>().First(choice => choice.Model == keepSerial.Model);
        else if (!string.IsNullOrWhiteSpace(preferredDriverPath))
            AdapterBox.SelectedItem = Match(preferredDriverPath);
        else if (startup && pendingSerial == SerialAdapterModel.ObdLinkEx)
            AdapterBox.SelectedItem = AdapterBox.Items.OfType<SerialAdapterChoice>().First(choice => choice.Model == SerialAdapterModel.ObdLinkEx);
        else if (AdapterBox.SelectedIndex < 0)
            AdapterBox.SelectedIndex = 0;
        RefreshAdapterNote();
    }

    private void SaveAdapterSelection()
    {
        int baud = SelectedSerialModel == SerialAdapterModel.VLinkerFs
            ? StnReadTransport.DefaultBaud
            : BaudBox.SelectedItem is int selectedBaud ? selectedBaud : StnReadTransport.DefaultBaud;
        string port = PortBox.Text.Trim();
        AdapterSelection? selection = AdapterBox.SelectedItem switch
        {
            SerialAdapterChoice when PortBox.Items.Cast<string>().Contains(port, StringComparer.OrdinalIgnoreCase) || transport is not null =>
                new(SelectedSerialModel == SerialAdapterModel.ObdLinkEx ? "ObdLinkEx" : "vLinker", port, baud, null),
            J2534Driver driver => new("J2534", null, baud, driver.LibraryPath),
            _ => null
        };
        if (selection is null || selection == rememberedAdapter) return;
        string temporary = AdapterSettingsPath + "." + Guid.NewGuid().ToString("N") + ".tmp";
        try
        {
            Directory.CreateDirectory(vault);
            File.WriteAllText(temporary, JsonSerializer.Serialize(selection));
            File.Move(temporary, AdapterSettingsPath, overwrite: true);
            rememberedAdapter = selection;
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException)
        {
            Log("Adapter settings could not be saved: " + error.Message);
        }
        finally
        {
            try { File.Delete(temporary); }
            catch (Exception error) when (error is IOException or UnauthorizedAccessException) { }
        }
    }

    private string? MissingAdapterSetup()
    {
        if (AdapterBox.SelectedItem is J2534Driver)
            return null;
        if (AdapterBox.SelectedItem is SerialAdapterChoice)
        {
            string model = SelectedSerialModel == SerialAdapterModel.ObdLinkEx ? "OBDLink EX" : "vLinker FS";
            return string.IsNullOrWhiteSpace(PortBox.Text) ? $"Select the {model} COM port. Plug in the adapter and refresh devices if it is missing." : null;
        }
        return preferredDriverPath is null ? "Select an adapter."
            : "The selected J2534 driver is unavailable. Refresh devices or select another adapter.";
    }

    private void RefreshReadConnection(bool idle)
    {
        bool reconnect = transport is not null && (transport.ReadAttempted || loggerReadReconnectRequired);
        ReadConnectionPanel.Visibility = reconnect ? Visibility.Visible : Visibility.Collapsed;
        ReadReconnectButton.IsEnabled = idle && reconnect;
        ReadConnectionHint.Text = loggerReadReconnectRequired
            ? "Reconnect before reading a backup after logging."
            : "Reconnect before reading another backup.";
    }

    private async void ReadReconnect_Click(object sender, RoutedEventArgs e)
    {
        if (ReadReconnectButton.IsEnabled) await ConnectAdapter(reconnect: true);
    }
}
