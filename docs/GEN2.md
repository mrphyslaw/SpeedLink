# Experimental Gen 2 support

Both supported Gen 2 layouts use their own read protocol and a separate
[Gen 2 flashing and recovery window](GEN2_FLASHING.md).

| Calibration | Tuning entries | DTC controls | Logger channels | Physical write and recovery tests |
| --- | ---: | ---: | ---: | --- |
| L3CGEE000 | 336 | 155 | 24 | Pending |
| L3ECEA000 | 336 | 156 | 26 | Passed on a bench ECU with Tactrix and vLinker FS |

Select **Flash & Recovery → Gen 2 flashing & recovery…**. Both layouts
require a verified original backup from the same ECU and two full readbacks
after programming. OBDLink EX, Mongoose-Plus ISO/CAN3 and other compatible
third-party J2534 interfaces are experimental. See the [adapter guide](ADAPTERS.md)
and [bench results](GEN2_BENCH_TESTS.md). Physical logger sensor accuracy
and update rates are still unverified.

## Standard engine diagnostics

The **Diagnostics** page uses normal OBD services independently of the Gen 2
ROM reader and programming workflows. No ROM file is needed.
Service support depends on the ECU. Physical Gen 2 diagnostics tests are pending.
The app reports unsupported services and communication errors separately.
[Engine diagnostics guide](DIAGNOSTICS.md)

## Read a ROM

1. Connect and identify with the ignition on and engine stopped.
2. Known short or complete calibration IDs select their reader automatically.
   For an unknown Gen 2 calibration, select **Gen 2 read protocol (experimental)**
   from **Read protocol** on **ECU → Read backup**. This selects a compatible protocol; it does
   not establish support for every Gen 2 ECU.
3. Start the read and leave the adapter connected through both complete passes.
   The progress panel shows each pass, bytes and elapsed time.
4. A verified backup requires two identical 1 MiB captures and durable save
   verification. Partial captures and the journal remain available after failure
   or cancellation. Reconnect before another attempt; requests are not retried.
5. Use **Export support report…** for diagnostics. The report includes session,
   security and read-address context while omitting ROM payload bytes.

The Gen 2 reader requests extended session `10 03`, read security `27 03/04`
and bounded memory reads using `23 24`, a four-byte address and a two-byte
length. Each block is at most 1,023 bytes and stays within `0x000000–0x0FFFFF`.
It does not upload a driver, enter programming session, erase or write memory.
An editor definition is optional for dumping. Unknown variants do not acquire
logging addresses or checksum rules from L3CGEE000.

## Editor and integrity

The L3CGEE000 definition has 336 tuning entries and 155 DTC reporting controls.
Both profiles now include **APP Mapping Alternate** and **APP Mapping Priority**.
The priority request overrides alternate and gear maps. Under **Idle**, four
coolant-based spark curves and two RPM multipliers cover factory-selected modes.
The normal and alternate hot-start enrichment tables are separate.

Six MAP scaling controls cover the shared control and diagnostic conversion and
the separate logging conversion. Both use sensor voltage times two multipliers,
then subtract the offset in kPa. Keep the corresponding values matched. The
diagnostic MAP value still has a 255 kPa ceiling.
DTC reporting options do not guarantee that fault detection or failsafes stop,
and they do not force readiness complete. Year, market and factory provenance
of the reference image have not been established.

Every export validates the native code sum, four application markers and the
recognized stock program layout. The wrapping big-endian 32-bit sum covers
`[0x004000, 0x0C0000)`, excluding `[0x01C000, 0x020000)`, and must equal
`0x5AA55AA5`. The six MAP coefficients are inside this sum. SpeedLink
automatically updates the existing correction word at `0x03FFC0` when needed.
The guarded program layout, checksum routines and four markers must match.
Calibration tables above `0x0C0000` lie outside the native sum. Additional
calibration integrity rules remain unestablished.

## Logger

Load the matching current ECU backup, then select parameters and start logging.
Short and complete identities select only their matching logger:

| ROM | Complete identity | Channels | ECU queries per all-channel scan |
| --- | --- | ---: | ---: |
| L3CGEE000 | L3CGEE000L3T6060 | 24 | 20 |
| L3ECEA000 | L3ECEA000L3T6020 | 26 | 22 |

Other build suffixes do not match automatically.

Both profiles offer RPM, speed, timing, coolant and intake
temperature, airflow, absolute and relative throttle position, pedal position,
fuel trims, manifold and barometric pressure, calculated boost, rail pressure,
measured and requested lambda, absolute and calculated load, module voltage,
calculated injection pulse width, the calibration injection window, the available
injection pulse, and injector duty. Pulse width is identifier 036C, unsigned
16-bit times 0.008 ms. The ECU computes `pulse_ms = (calibration_byte x Q x 0.5) / Fuel Specific Gravity`, then quantizes at 0.008 ms. The calibration byte is a volume-to-time scale: byte x 0.0005 ms/mm3. Stock value is 113 on L3ECEA000. The factory name is unknown. This logged value is the mass-to-time conversion. The commanded DI pulse still uses the pressure-dependent base pulse, short-pulse correction, offset, and limits. Duty is that pulse divided by the crank time from
Injection Start Phase Maximum to Injection Capacity End Phase Minimum in the
open backup. The percent stays unavailable unless that backup supplies the window.
L3ECEA000 additionally offers ambient-air and catalyst temperature. Its
native lookup enables those identifiers; L3CGEE000 retains its existing
exclusions. Only independently checked native identifiers are polled. Other
unestablished baseline channels remain unavailable, including knock retard,
wastegate duty cycle and actual cam timing.

L3ECEA000 passed 519 native checks, including identifier lookup, support flags,
exact callback payloads and 59 physical encoder cases. Its 92 decoder and
calculated-channel vectors cover every offered channel. The current backup
binds its own MAP gain and offset; the L3CGEE000 calibration is not substituted.
Physical query acceptance, sensor accuracy and rates remain pending.

Manifold pressure uses a stock diagnostic byte with 1 kPa resolution.
Boost is manifold pressure minus barometric pressure. At the 255 kPa MAP
ceiling the direct reading stays visible. Live data, CSV recordings and replay
leave boost blank and report saturation until fresh inputs return below the ceiling. Unsupported, missing, stale or malformed responses never become zero
measurements. Requested polling rates are targets, not verified ECU rates.
Logging uses normal application identifiers without security or session changes.

## Verification limits

Native instruction checks establish identifier lookup, payload packing,
physical conversion arithmetic and read bounds. Offline tests cover two-pass
backups, cancellation/failure, identity matching, editor saves, logger decoding
and recording. Reference-ROM checks compare every included cell and axis.
Desktop checks exercise the application controls. These do not establish
vehicle acceptance, sensor accuracy, ignition timing, drivability or flashing
compatibility. Keep the original backup and report actual ECU results separately.
