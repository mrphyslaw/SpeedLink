using System.Globalization;

namespace SpeedLink.Core;

/// <summary>
/// Offline decode of one VIN from the NHTSA vPIC catalog.
/// Make is the catalog value, uppercase. A failed check digit or a catalog miss does not confirm a vehicle.
/// </summary>
public sealed record VinDecode(
    string Vin,
    bool CheckDigitValid,
    bool InCatalog,
    int? Year,
    string? Make,
    string? Model,
    string? Engine,
    string? Drive,
    string? DisplacementLiters,
    string? Turbo,
    string? Horsepower,
    string? OtherEngineInfo,
    string? Fuel,
    string? Cylinders,
    string? Configuration)
{
    public bool SelectsWorkflow => CheckDigitValid && InCatalog && !string.IsNullOrWhiteSpace(Make);

    public static VinDecode NotDecoded(string vin) => new(vin, false, false, null, null, null, null, null, null, null, null, null, null, null, null);
}

/// <summary>ISO 3779 check digit used by vPIC <c>fvincheckdigit2</c>.</summary>
public static class VinCheckDigit
{
    const string YearCharacters = "ABCDEFGHJKLMNPRSTVWXY123456789";
    const string AllowedCharacters = "ABCDEFGHJKLMNPRSTUVWXYZ0123456789";
    const string CheckCharacters = "0123456789X";
    static readonly int[] Weights = [8, 7, 6, 5, 4, 3, 2, 10, 0, 9, 8, 7, 6, 5, 4, 3, 2];
    static readonly Dictionary<char, int> Values = BuildValues();

    public static bool IsValid(string vin, bool carMpvLightTruck) =>
        vin.Length == 17 && Compute(vin, carMpvLightTruck) == vin[8].ToString();

    public static string Compute(string vin, bool carMpvLightTruck)
    {
        if (vin.Length != 17) return "";
        int total = 0;
        for (int index = 0; index < vin.Length; index++)
        {
            int position = index + 1;
            char ch = vin[index];
            bool ok = position switch
            {
                10 => YearCharacters.Contains(ch),
                13 when vin[2] != '9' && carMpvLightTruck => ch is >= '0' and <= '9',
                14 when vin[2] != '9' => ch is >= '0' and <= '9',
                >= 15 => ch is >= '0' and <= '9',
                _ => AllowedCharacters.Contains(ch),
            };
            bool weighted = Values.TryGetValue(ch, out int value);
            if (!ok || (!weighted && position != 9))
            {
                if (position == 9 && CheckCharacters.Contains(ch)) continue;
                return "?";
            }
            if (position == 9) continue;
            total += value * Weights[index];
        }
        int remainder = total % 11;
        return remainder == 10 ? "X" : remainder.ToString(CultureInfo.InvariantCulture);
    }

    static Dictionary<char, int> BuildValues()
    {
        var values = new Dictionary<char, int>();
        for (int digit = 0; digit <= 9; digit++) values[(char)('0' + digit)] = digit;
        for (int index = 0; index < 8; index++) values[(char)('A' + index)] = index + 1;
        values['J'] = 1;
        values['K'] = 2;
        values['L'] = 3;
        values['M'] = 4;
        values['N'] = 5;
        values['P'] = 7;
        values['R'] = 9;
        string tail = "STUVWXYZ";
        for (int index = 0; index < tail.Length; index++) values[tail[index]] = index + 2;
        return values;
    }
}

public enum ConfirmedVehicle { None, Mazdaspeed3, Mazdaspeed6, Cx7Turbo }

/// <summary>
/// Confirms Mazdaspeed3, Mazdaspeed6 / Mazda 6 MPS, or CX-7 2.3 turbo from a decode.
/// Calibration remains the authority for editor, logger, read, and flash. A VIN never opens another family.
/// </summary>
public static class VinConfirmation
{
    public static ConfirmedVehicle FromDecode(VinDecode? decoded)
    {
        if (decoded is not { SelectsWorkflow: true } || string.IsNullOrWhiteSpace(decoded.Make))
            return ConfirmedVehicle.None;
        if (!decoded.Make.Equals("MAZDA", StringComparison.OrdinalIgnoreCase))
            return ConfirmedVehicle.None;
        string model = Compact(decoded.Model);
        bool turbo = IsTurbo(decoded);
        bool twoThree = IsDisplacement(decoded, 2.3);
        if (IsMazdaspeed3(model) && turbo && twoThree) return ConfirmedVehicle.Mazdaspeed3;
        if (IsMazdaspeed6(model) && turbo && twoThree) return ConfirmedVehicle.Mazdaspeed6;
        if (IsCx7(model) && turbo && twoThree) return ConfirmedVehicle.Cx7Turbo;
        return ConfirmedVehicle.None;
    }

    public static string Label(ConfirmedVehicle vehicle) => vehicle switch
    {
        ConfirmedVehicle.Mazdaspeed3 => "Mazdaspeed3 / Mazda3 MPS",
        ConfirmedVehicle.Mazdaspeed6 => "Mazdaspeed6 / Mazda 6 MPS",
        ConfirmedVehicle.Cx7Turbo => "Mazda CX-7 2.3 DISI Turbo",
        _ => ""
    };

    /// <summary>Returns the calibration unchanged. Decode is confirmatory only.</summary>
    public static string? KeepCalibration(string? calibration, VinDecode? decoded)
    {
        _ = decoded;
        return calibration;
    }

    static bool IsMazdaspeed3(string model) =>
        model is "MAZDA3" or "MAZDASPEED3" or "MAZDA3MPS" or "AXELA" ||
        model.Contains("MAZDASPEED3", StringComparison.Ordinal) ||
        model.Contains("MAZDA3MPS", StringComparison.Ordinal);

    static bool IsMazdaspeed6(string model) =>
        model is "MAZDA6" or "MAZDASPEED6" or "MAZDA6MPS" or "ATENZA" ||
        model.Contains("MAZDASPEED6", StringComparison.Ordinal) ||
        model.Contains("MAZDA6MPS", StringComparison.Ordinal);

    static bool IsCx7(string model) =>
        model is "CX7" or "CX-7" || model.Contains("CX7", StringComparison.Ordinal);

    static bool IsTurbo(VinDecode decoded)
    {
        if (decoded.Turbo is not null && decoded.Turbo.Equals("yes", StringComparison.OrdinalIgnoreCase))
            return true;
        return Contains(decoded.Engine, "turbo") || Contains(decoded.OtherEngineInfo, "turbo") || Contains(decoded.Engine, "DISI");
    }

    static bool IsDisplacement(VinDecode decoded, double liters)
    {
        if (double.TryParse(decoded.DisplacementLiters, NumberStyles.Float, CultureInfo.InvariantCulture, out double value) &&
            Math.Abs(value - liters) < 0.05)
            return true;
        string token = liters.ToString("0.0", CultureInfo.InvariantCulture) + "L";
        return Contains(decoded.Engine, token);
    }

    static bool Contains(string? value, string token) =>
        !string.IsNullOrWhiteSpace(value) && value.Contains(token, StringComparison.OrdinalIgnoreCase);

    static string Compact(string? value) =>
        string.IsNullOrWhiteSpace(value) ? "" : new string(value.Where(char.IsLetterOrDigit).ToArray()).ToUpperInvariant();
}

/// <summary>Status lines shown with the ECU's own VIN or chassis ID and calibration.</summary>
public static class VinPresentation
{
    public static string VehicleLine(VinDecode decoded)
    {
        var parts = new List<string>();
        if (decoded.Year is int year) parts.Add(year.ToString(CultureInfo.InvariantCulture));
        if (!string.IsNullOrWhiteSpace(decoded.Make)) parts.Add(DisplayName(decoded.Make));
        if (!string.IsNullOrWhiteSpace(decoded.Model)) parts.Add(DisplayName(decoded.Model));
        string vehicle = string.Join(' ', parts);
        if (!string.IsNullOrWhiteSpace(decoded.Engine))
            vehicle = vehicle.Length == 0 ? decoded.Engine : vehicle + " · " + decoded.Engine;
        return vehicle;
    }

    public static string IdentityLine(EcuIdentity identity, VinDecode? decoded)
    {
        string id = $"{identity.VehicleIdentifierLabel}: {identity.VehicleIdentifier ?? "unavailable"}    Calibration: {identity.Calibration ?? "unavailable"}";
        if (identity.ChassisId is not null || string.IsNullOrWhiteSpace(identity.Vin))
            return id + (identity.ChassisId is not null ? "    VIN decode skipped" : "");
        if (decoded is not { SelectsWorkflow: true })
            return id + "    VIN not confirmed";
        var confirmed = VinConfirmation.FromDecode(decoded);
        string vehicle = VinPresentation.VehicleLine(decoded);
        if (confirmed == ConfirmedVehicle.None)
            return string.IsNullOrWhiteSpace(vehicle) ? id + "    VIN did not confirm a supported turbo model" : id + "    " + vehicle + "    VIN did not confirm a supported turbo model";
        return id + "    " + vehicle + "    Confirmed " + VinConfirmation.Label(confirmed);
    }

    public static string DisplayName(string value)
    {
        var words = value.Split(' ', StringSplitOptions.RemoveEmptyEntries);
        for (int index = 0; index < words.Length; index++)
        {
            string word = words[index];
            if (word.Length > 0 && word.All(char.IsLetter))
                words[index] = char.ToUpperInvariant(word[0]) + word[1..].ToLowerInvariant();
        }
        return string.Join(' ', words);
    }
}
