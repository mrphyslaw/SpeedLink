# Adapter status and testing candidates

Hardware support is separate from ROM/profile coverage. For programming, normal
write checks used one L3M6EG000 bench ECU with Tactrix and vLinker FS. Tactrix also passed
controlled interruption and recovery on that ECU. [Flashing guides](FLASHING.md)

Gen 2 L3ECEA000 additionally passed stock writes and interrupted stock recovery
through both Tactrix and vLinker FS. These used diagnostic resets; cold power-cycle
recovery is untested. L3CGEE000 physical qualification is pending.
[Gen 2 test scope](GEN2_BENCH_TESTS.md)

| Adapter | SpeedLink status |
| --- | --- |
| Vgate vLinker FS USB | Reader and logger available. Engine OBD reads and acknowledged clearing/rescan bench-tested. Gen 1 writing bench-tested. Recovery available with offline coverage and physical recovery pending. |
| Tactrix Openport 2.0 | Select Openport directly by name. Reader, logger, engine diagnostics, Gen 1 writing and controlled recovery bench-tested. |
| OBDLink EX USB | Experimental engine diagnostics, verified backups, logging, and Gen 1 and Gen 2 flashing and recovery. Offline validation only. |
| Mongoose-Plus ISO/CAN3 | Experimental diagnostics, logging, backups and Gen 1 and Gen 2 flashing and recovery. A user reported a successful dump. Physical programming tests are pending. |
| Other compatible J2534 PassThru devices | Experimental diagnostics, logging, backups and Gen 1 and Gen 2 flashing and recovery. Offline tests cover driver selection. Individual hardware compatibility remains unverified. |

## OBDLink EX USB

1. Install the [OBDLink Windows FTDI driver](https://www.obdlink.com/support/ex/)
   if Windows does not install it automatically. Close other apps using the adapter.
2. Open the shared connection settings, choose **OBDLink EX (experimental)**,
   and select its COM port. SpeedLink finds the adapter's current USB baud,
   including 115200, 500000 and 2000000, then tries 2 Mbps after identifying
   the adapter. If that switch fails, it continues at 500000 when the adapter
   still answers. A clean disconnect restores 115200. This USB rate is separate
   from the car's 500 kbit/s CAN link.
3. Turn the ignition on with the engine stopped and choose **Connect**. Use the
   existing [backup](DUMP_A_ROM.md), [logging](LOGGER.md), or
   [flashing and recovery](FLASHING.md) workflow.

SpeedLink recognizes EX firmware families STN2230, STN2231 and STN2232. If a
connection fails, include the hardware revision, firmware, and last successful
step in the support report. Offline tests cover the serial protocol and
app selection. Real EX logging rates, verified reads, and programming
reliability have yet to be measured in SpeedLink.

OBD Solutions reports intermittent CAN errors on some Rev 2.7.1 units
depending on the computer's USB port. If communication is unreliable, consult
the [manufacturer advisory](https://www.obdlink.com/support/ex/obdlink-ex-can-error-7-2-1/)
before attempting a write.

## Mongoose-Plus ISO/CAN3

**Mongoose-Plus ISO/CAN3 (experimental)** uses the J2534 reader/logger transport. Gen 1 and Gen 2
flashing and recovery use the dedicated J2534 programming path.

1. Install the manufacturer's Mongoose-Plus ISO/CAN3 Windows driver, including
   its 32-bit J2534-1 04.04 component. Close other diagnostic applications.
2. In the shared adapter list, choose the registered Mongoose-Plus ISO/CAN3
   device. Choose **Refresh devices** if it is missing. No COM port or serial
   baud selection is needed.
3. With ignition on and the engine stopped, select **Connect** in the shared top bar.
   Record the displayed adapter, firmware, driver/API versions and calibration.
4. If identification succeeds, follow the [ROM-dump workflow](DUMP_A_ROM.md)
   for **Read & verify backup**. Keep the complete operation folder privately.
   Success requires two matching full 1 MiB reads.
5. Disconnect and reconnect before testing the [logger](LOGGER.md). Load the
   matching current ROM, start with **Essentials**, record a short CSV and note
   the measured scan rate and any rejected channels or interruptions.
6. For programming, finish the current operation and open **Flash & Recovery**.
   Confirm the selected device and follow the [Gen 1](FLASHING.md) or
   [Gen 2](GEN2_FLASHING.md) guide.

SpeedLink recognizes Mongoose-Plus ISO/CAN3 and ISO3 names when the driver advertises
ISO 15765. Connection records retain the actual driver name, experimental
status, firmware, DLL version and API version. SpeedLink loads registered
manufacturer libraries, never a DLL supplied with a ROM file.

For the existing Windows x86 app, qualification requires a compatible 32-bit
J2534-1 04.04 driver exposing ISO 15765. A 05.00-only entry is not interchangeable
with the existing binding. Use the manufacturer's driver package; drivers are
not bundled with SpeedLink.

If no driver appears, confirm that the manufacturer's 32-bit 04.04 driver is
installed and registered, then refresh. If connection or reading fails, save
the exact error and stop that attempt. Reconnect for a fresh session; uncertain
requests are not automatically resent.

### Report a test result

Use **Help → Export support report…** and attach the ZIP to the
[problem-report form](https://github.com/mrphyslaw/SpeedLink/issues/new?template=bug-report.yml).
Include the SpeedLink version, Windows version, exact adapter
model/connection type, registered driver name, firmware and driver/API versions.
State which steps passed: identification, both full reads, backup verification,
then logging duration, channel count and measured scan rate. Include the exact
error and last successful step for failures. Remove VINs and personal paths;
keep raw captures and the full backup private unless a private route is agreed.

## Qualification checklist

1. Record the exact model, connection type, firmware, driver/API versions and
   registered driver name. Confirm DLL architecture and ISO 15765 capability.
2. Check library loading, version reporting, open/close and cleanup without
   connecting an ECU. Preserve existing driver selection behavior.
3. On the isolated bench, check 500 kbit/s, 11-bit CAN on the standard OBD pair,
   request/response IDs 0x7E0/0x7E8, flow-control filtering and frame padding.
4. Exercise identification and short reads, then full-size multi-frame replies
   and two matching 1 MiB ROM reads. Check cancellation, negative/pending replies,
   timeouts, USB removal/reconnection and fresh-session recovery.
5. Exercise sustained logger requests and recording through the same transport.
   Measure rates and response timing; do not assume another adapter's settings.
6. Obtain real-ECU reader/logger acceptance before describing that combination
   as vehicle validated. Adapter failures must not trigger automatic resends.

Physical Mongoose logging, programming and recovery still need qualification
for both generations.

Manufacturer references: [driver downloads](https://opusivs-au.com/support/downloads/)
and [J2534 driver discovery](https://opusivs-au.com/support/oem-customer-support/how-to-program-with-opus-ivss-passthru-sae-j2534-dll/discovery-of-the-dll/).

## J2534 PassThru

Select your device by name in the shared adapter list. SpeedLink uses the
manufacturer's installed driver. It does not supply or copy a vendor DLL.

1. Install the manufacturer's Windows driver and close other diagnostic applications.
2. Open the shared adapter list. Each compatible PassThru driver appears once,
   alongside vLinker FS and OBDLink EX.
3. Choose **Refresh devices** after installing a driver. SpeedLink reads `PassThruSupport.04.04` in the
   32-bit and 64-bit registry views. It checks for a 32-bit driver library
   and an ISO 15765 capability flag. The native Openport 2.0 registration
   using `op20pt32.dll` also works with older entries missing that flag.
4. Select the device. SpeedLink loads that vendor's DLL from the `FunctionLibrary`
   path the vendor registered. There is no second device dropdown.
5. If nothing is listed, no compatible J2534 interface is installed. The message
   says so. vLinker FS and OBDLink EX stay available. Install a driver and refresh.

SpeedLink remembers the selected driver by its path. If it disappears, select
a device explicitly or restore the driver and refresh. A listing means Windows
has a compatible registration. It cannot confirm that the hardware is attached
or has passed a flash test. Check the experimental label before programming.

## Reporting a problem

Diagnostic capture starts automatically with **Connect** in the shared top bar, including
failed driver opens. Choose **Help → Export support report…**, select
the session with the problem and save its ZIP. This also works after restarting
without reconnecting. Follow the [reporting guide](TROUBLESHOOTING.md) and attach
the ZIP to the [problem-report form](https://github.com/mrphyslaw/SpeedLink/issues/new?template=bug-report.yml).
The report includes requests, timing, errors and factory security access; personal
information is redacted and ROM bytes remain in your backup files. Review the ZIP
before sharing.
