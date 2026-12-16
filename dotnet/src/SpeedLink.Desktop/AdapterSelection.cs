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

public partial class MainWindow
{
    private sealed record AdapterSelection(string Adapter, string? Port, int Baud, string? Driver);
    private const int TactrixIndex = 1;
    private const int MongooseIndex = 2;
    private const int ObdLinkExIndex = 3;
    private const int J2534Index = 4;
    private bool UsePassThru => AdapterBox.SelectedIndex is TactrixIndex or MongooseIndex or J2534Index;
    private SerialAdapterModel SelectedSerialModel => AdapterBox.SelectedIndex == ObdLinkExIndex
        ? SerialAdapterModel.ObdLinkEx : SerialAdapterModel.VLinkerFs;
    private static J2534AdapterKind KindForAdapter(int index) => index switch
    {
        MongooseIndex => J2534AdapterKind.MongoosePlusIsoCan3,
        J2534Index => J2534AdapterKind.Installed,
        _ => J2534AdapterKind.Tactrix
    };
    private SerialAdapterPort? SharedSerialPort =>
        !UsePassThru && PortBox.Text.Trim() is { Length: > 0 } port ? new(port, SelectedSerialModel) : null;
    private J2534Driver? SharedDriver => UsePassThru ? DriverBox.SelectedItem as J2534Driver : null;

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

        int index = rememberedAdapter?.Adapter switch
        {
            "Tactrix" => TactrixIndex,
            "Mongoose" => MongooseIndex,
            "ObdLinkEx" => ObdLinkExIndex,
            "J2534" => J2534Index,
            _ => 0
        };
        if (rememberedAdapter?.Baud is int baud && BaudBox.Items.Contains(baud))
            BaudBox.SelectedItem = baud;
        if (index is TactrixIndex or MongooseIndex or J2534Index && rememberedAdapter?.Driver is { Length: > 0 } driver)
            selectedDrivers[KindForAdapter(index)] = driver;
        AdapterBox.SelectedIndex = index;
    }

    private void SaveAdapterSelection()
    {
        if (BaudBox.SelectedItem is not int baud) return;
        string port = PortBox.Text.Trim();
        AdapterSelection? selection = AdapterBox.SelectedIndex switch
        {
            0 or ObdLinkExIndex when PortBox.Items.Cast<string>().Contains(port, StringComparer.OrdinalIgnoreCase) || transport is not null =>
                new(SelectedSerialModel == SerialAdapterModel.ObdLinkEx ? "ObdLinkEx" : "vLinker", port, baud, null),
            J2534Index when DriverBox.SelectedItem is J2534Driver installed && installed.Kind == J2534AdapterKind.Installed =>
                new("J2534", null, baud, installed.LibraryPath),
            TactrixIndex or MongooseIndex when DriverBox.SelectedItem is J2534Driver driver =>
                new(driver.Experimental ? "Mongoose" : "Tactrix", null, baud, driver.LibraryPath),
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
        if (!UsePassThru)
        {
            string model = SelectedSerialModel == SerialAdapterModel.ObdLinkEx ? "OBDLink EX" : "vLinker FS";
            return string.IsNullOrWhiteSpace(PortBox.Text) ? $"Select the {model} COM port. Plug in the adapter and refresh devices if it is missing." : null;
        }
        if (DriverBox.SelectedItem is J2534Driver driver && driver.Kind == SelectedDriverKind)
            return null;
        if (SelectedDriverKind == J2534AdapterKind.Installed)
            return DriverBox.Items.Count == 0 ? J2534Drivers.NoneInstalledMessage : "Select an installed J2534 device.";
        string adapter = SelectedDriverKind == J2534AdapterKind.Tactrix ? "Tactrix Openport" : "Mongoose-Plus ISO/CAN3";
        return $"Select the {adapter} driver. Install the manufacturer’s driver and refresh devices if it is missing.";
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
