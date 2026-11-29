using System.Text.Json.Nodes;

namespace SpeedLink.Core;

/// <summary>Full stock restore bound to an incomplete Gen 2 erase/write and its original backup.</summary>
public sealed class Gen2RecoveryPlan
{
    public Gen2FlashPlan Stock { get; }
    public string PriorJournalSha256 { get; }
    private Gen2RecoveryPlan(Gen2FlashPlan stock,string hash) { Stock=stock;PriorJournalSha256=hash; }
    public static Gen2RecoveryPlan Load(string journal,string backup,byte[] driver,string driverSha256)
        => LoadCore(journal,Gen2FlashPlan.Load(backup,backup,driver,driverSha256));
    internal static Gen2RecoveryPlan LoadCore(string path,Gen2FlashPlan stock)
    {
        if(stock.ImageSha256!=stock.BackupSha256)throw new InvalidDataException("Recovery writes only the original verified backup.");
        var store=new BackupStore();string before=RomInspector.Hash(File.ReadAllBytes(path));JsonObject? binding=null;bool erased=false,reset=false;
        var inspection=store.InspectJournal(path,rows=>
        {
            foreach(var row in rows)
            {
                var details=row["details"]!.AsObject();string name=row["event"]!.GetValue<string>();
                if(name=="recovery_binding")
                {
                    if(binding is not null||erased)throw new InvalidDataException("Invalid recovery binding order.");
                    binding=details;
                }
                if(name=="destructive_boundary")
                {
                    if(binding is null||!Gen2FlashProtocol.Regions.Contains((details["address"]!.GetValue<int>(),details["bytes"]!.GetValue<int>())))
                        throw new InvalidDataException("Invalid recorded Gen 2 erase range.");
                    erased=true;
                }
                if(name=="response_received"&&details["service"]?.GetValue<int>()==0x11&&details["responseHex"]?.GetValue<string>()=="5101")reset=true;
            }
        });
        if(!inspection.Valid||inspection.Complete||inspection.Mode!=stock.Mode||inspection.Operation is not ("gen2_flash" or "gen2_recovery" or "gen2_local_flash" or "gen2_local_recovery")||
            !erased||reset||binding is null||before!=RomInspector.Hash(File.ReadAllBytes(path)))
            throw new InvalidDataException("Recovery needs an intact incomplete Gen 2 erase/write journal.");
        string Field(string key)=>binding[key]?.GetValue<string>()??"";
        if(Field("calibration")!=stock.Profile.Identity||Field("backupSha256")!=stock.BackupSha256||Field("driverSha256")!=stock.DriverSha256||
            Field("vehicleIdentitySha256")!=BenchFlashPlan.HashVehicleIdentity(stock.Identity)||Field("bootSha256")!=RomInspector.Hash(stock.Baseline.AsSpan(0,0x4000))||
            Field("residentSha256")!=RomInspector.Hash(stock.Baseline.AsSpan(0x1C000,0x4000)))
            throw new InvalidDataException("Recovery does not match the interrupted run's original ECU backup and driver.");
        return new(stock,before);
    }
}
