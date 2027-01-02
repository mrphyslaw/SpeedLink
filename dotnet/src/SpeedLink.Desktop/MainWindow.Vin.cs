using SpeedLink.Core;

namespace SpeedLink.Desktop;

public partial class MainWindow
{
    private readonly object vinCatalogGate = new();
    private VinDecoder? vinDecoder;
    private bool vinCatalogUnavailable;
    private VinDecode? lastVinDecode;

    internal VinDecode? TryDecodeVin(string? vin)
    {
        if (string.IsNullOrWhiteSpace(vin) || vin.Length != 17) return null;
        lock (vinCatalogGate)
        {
            if (vinCatalogUnavailable) return null;
            try
            {
                if (vinDecoder is null)
                {
                    using var gzip = typeof(MainWindow).Assembly.GetManifestResourceStream(VinCatalog.ResourceName);
                    if (gzip is null)
                    {
                        vinCatalogUnavailable = true;
                        return null;
                    }
                    vinDecoder = VinDecoder.Open(VinCatalog.EnsureExtracted(gzip, VinCatalog.DefaultPath()));
                }
                return vinDecoder.Decode(vin);
            }
            catch (Exception error) when (vinDecoder is null)
            {
                Log("VIN catalog unavailable: " + error.Message);
                vinCatalogUnavailable = true;
                return null;
            }
            catch (Exception error)
            {
                Log("VIN decode unavailable: " + error.Message);
                return null;
            }
        }
    }

    private void DecodeConnectedVin()
    {
        lastVinDecode = identity?.Vin is { Length: 17 } vin ? TryDecodeVin(vin) : null;
    }
}
