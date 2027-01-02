# Stock-ROM logger

For a visual tour, see the [logger overview and screenshots](logger/README.md).

The logger covers twelve Gen 1 ROMs with 36–40 parameters, plus experimental Gen 2
L3CGEE000 with 24 and L3ECEA000 with 26. It uses the factory application's read-identifier interface
with stock ROMs. The encoders and offline conversions have been checked.

Both vLinker FS and Tactrix logger paths have passed isolated bench tests across
the original seven Gen 1 profiles, including sustained requests, fault handling, desktop
recording and USB interruption/reconnect checks. These tests use simulated ECU
replies through real adapters. See the [validation results](../dotnet/docs/Validation.md).

Choose **Help → Logger guide** for this guide inside the app. **Logging → Live**
contains live data and recording. **Logging → Recordings** reviews saved files.
Use the shared top-bar adapter controls in either view. Recording continues when
you switch sections; the shared status strip and Stop action remain visible.

## Before you start

Download **SpeedLink.exe** from [Releases](https://github.com/mrphyslaw/SpeedLink/releases)
and keep it in a writable folder. Install your adapter manufacturer's driver,
select the adapter in SpeedLink, and select its COM port for vLinker FS or
experimental OBDLink EX. Select Openport, Mongoose-Plus ISO/CAN3 or another
compatible J2534 device directly by name. J2534 devices other than the native
Openport 2.0 are experimental.
See the [testing guide](ADAPTERS.md).

Have a full backup of the ROM currently installed in the ECU ready. If you need
to make one, use **Read & verify backup** with the engine stopped, then choose
**Logging → Live → Reconnect to log**. Use the verified `rom.bin` from that backup.

Read-only query acceptance and three consecutive Start/Stop sessions also passed
on one powered L3M6EG000 bench ECU through each of vLinker FS and Tactrix. This
checks the connection and recording workflow; physical sensor accuracy and
running-engine sampling behavior still require validation.

## Start logging

1. Select your adapter in the shared dropdown and choose **Connect**.
2. Open **Logging → Live**, then **Load current ECU ROM…**. Select a full backup of the
   image currently installed in the ECU. SpeedLink selects its profile and reads its MAP calibration.
3. Select parameters and display units. **Essentials** is a tuning preset;
   **All** includes every available parameter for that profile. More parameters reduce each parameter's rate.
4. For AFR display, enter your fuel's stoichiometric AFR, then choose AFR on the
   actual or desired mixture row. Leave it blank to log lambda.
5. Leave **Record CSV** checked to save a recording, then select **Start logging**.
   Use **Plot** to select up to six synchronized charts for logged parameters.
   Click a **Color** swatch to open the shared palette and exact RGB picker.
   The chosen color is remembered by channel and used again in Recordings.
   **Plot group** puts matching numbers on one synchronized plot. **Overlay plotted**
   stacks the current live traces; **Separate plots** gives each plotted channel
   its own chart. Matching units share a scale. Mixed-unit overlays compare
   shape and timing. Grouping and colors are display choices only; they do not
   change polling, CSV bytes or the recording format.
   Choose **Hide plots** to give the table the full width on a smaller screen.
   **Show plots** brings back your chart selection. This display choice is
   remembered and has no effect on the channels being recorded. **Stop** ends
   the recording and leaves a healthy connection ready for **Start logging** again. Your ROM,
   parameters, units and plot choices stay selected; each start creates a separate
   recording. Use **Reconnect for backup** in ECU before reading a ROM.
   **Open logs** opens the recording folder location.
6. After **Stop**, **View recording…** opens that session directly in Recordings.
   The shortcut is disabled during logging so you open the finalized file. A
   live-only session leaves the last saved recording available. Use
   **Logging → Recordings** for older saved sessions, including after restarting SpeedLink.

Logging can run with the engine running. **ROM backup reads require the engine
stopped**. They use a different diagnostic session. A connection used for a ROM
read must be disconnected before logging. ECU programming is a separate
[Gen 1 workflow](FLASHING.md).

The live calibration identifier must match the logger profile. SpeedLink accepts
the short calibration ID and its known complete ECU identity, such as
`L3P4EM000` and `L3P4EM000L3T6051`. The ROM filename does not affect matching.
Unknown ROMs can
still be read and saved; their logging layout is not guessed. Switching profiles
clears the previous ROM calibration. The loaded image's software marker and its
profile's code fingerprints are checked.
Matching a file and calibration ID does not prove the file is installed in the
vehicle; use the vehicle's current backup, especially with a changed MAP sensor.

## Rates and unavailable data

**Polling → Max** is the default: the next request starts as soon as the
previous reply is complete and the adapter is ready. Numeric limits are optional
when you want less bus traffic or smaller recordings; they limit complete rounds.
The table shows each channel's measured host sample rate and the footer shows
completed scans per second. These rates do not prove that the ECU refreshed its
underlying value at that rate. Screen redraws do not cap polling or recording.
See [measured bench performance](LOGGER_PERFORMANCE.md) and the
[protocol guide](LOGGER_PROTOCOL.md) for scheduling, completion and validation scope.

Only selected parameters and their dependencies are polled. Shared identifiers
are queried once per scan. Calculated boost and injector duty require fresh
inputs no more than 500 ms apart. Data older than five seconds is unavailable.
Direct-injection duty uses the open calibration: the crank span from Injection
Start Phase Maximum to Injection Capacity End Phase Minimum at the current RPM.
The meaning of Gen 1 identifier 1410 depends on the ROM. For the four
[Mazda 6 fuel logging profiles](#mazda-6-fuel-logging) below, it reports fuel
mass. On L38KEH000 and on Gen 2 with identifier 036C, the ECU converts grams
to milliseconds using the raw quantity scale × 0.5 divided by fuel specific
gravity before quantizing to 0.008 ms. The scale is 103 on L38KEH000 and
113 on L3ECEA000.
These initial limits are explicit draft settings, pending ECU validation.

A rejected channel shows its negative-response code instead of a number.
Unsupported identifiers are skipped for the rest of that logging session. Transient
condition rejections remain eligible on the next normal scan. Malformed replies,
timeouts and adapter failures stop the logger without resending the uncertain
request or automatically reconnecting. Stop waits for the bounded exchange in
progress; the window remains responsive.

## Recordings

Each recording creates a new folder under `data/logs` beside the EXE:

- `log.csv`: selected display values, a timestamp and status for each channel,
  plus the scan timestamp and monotonic elapsed time. Unavailable values are blank.
- `responses.jsonl`: raw diagnostic replies, requests, timing and rejection/error
  information, for troubleshooting and later verification.
- `session.json`: app/profile versions, selected units, ECU identity, loaded ROM
  hash, MAP calibration, AFR setting, timing limits and recording status.

The CSV is a sequential scan, **not an atomic ECU snapshot**. Use the per-channel
timestamps when comparing signals. Files flush after each scan. An interrupted
process can leave a partial final line; earlier flushed rows remain available.
A recording left marked `Recording or interrupted` did not close normally.
Keep the whole folder. ECU identity includes the VIN or chassis ID when available; review it
before sharing a log publicly.

Selections, units and plot choices are remembered separately for each profile in
`data/logger-settings.json`, including changes made before closing without logging.
Live plot groups are stored in the same file. Trace colors, and recording plot
groups, are stored by channel ID in `data/logger-traces.json` and shared by Live
and Recordings.
Rate, stoichiometric AFR and CSV choices are also restored on launch. Load the
current ECU ROM again to establish its calibration; preferences do not bind a ROM.
Invalid AFR input leaves the connection available so you can correct it and retry.
After a backup, the Logger explains the required reconnect and provides
**Reconnect to log** in the same view.

During a partial scan, a still-fresh last-known display value is marked **Pending**
with its age. Expired or rejected values are cleared. Recordings retain the actual
per-channel sample statuses and timestamps. Stopped charts show stopped status
immediately; their traces remain available as history.

SpeedLink ships without ROM files or adapter drivers. The logger uses the
supported stock interfaces. Use the [separate Gen 1 workflow](FLASHING.md)
for flashing and recovery.

See the [per-ROM coverage](../definitions/logging/All_ROM_Coverage.md) and
[ECU test checklist](../definitions/logging/All_ROM_ECU_Checklist.csv) for each
parameter's status and remaining checks.

## View a saved recording

Choose **Logging → Recordings** to see saved sessions with their start time, ECU
calibration, duration and status when available. Select a session and choose
**Open selected recording**, or double-click it. **Open CSV…** opens a SpeedLink
`log.csv` from another folder. Use **Recent recordings** to return to the list
and **Show open recording** to pick up where you left off. Reviewing a saved log
works without an adapter.

Select up to six parameters for plots with a shared elapsed-time ruler. Move
the cursor slider or click a plot to inspect the latest preceding observation.
Use **Zoom** to narrow the displayed time range and **Reset zoom** to show
the whole recording while keeping the cursor on the same sample time.
Each channel has the same **Color** picker as Live logging. **Group** overlays
checked channels that share a number. **Overlay plotted** and **Separate plots**
switch between one stacked view and one plot per channel.

Values keep their recorded units. Missing readings and long gaps break the
lines. Cursor readings become unavailable when their sample is too old. Plot
reduction retains narrow peaks and dips. Each channel shows its recorded host
sample rate, unavailable count and sample-age information; these do not establish
the ECU's internal update rate.

Opening a recording does not modify it. Complete earlier rows remain readable
if an interrupted recording ends with an incomplete CSV row; the viewer displays
a warning. The current viewer accepts SpeedLink's timestamp/status CSV format,
with a 128 MiB / one-million-observation limit.

See [protocol research](LOGGER_PROTOCOL.md) for the reviewed scheduling and
transport behavior and its remaining validation limits.

## Quick checks

- **Start logging is disabled:** connect a fresh session, load a supported current
  ECU ROM and select at least one parameter.
- **A ROM/profile mismatch appears:** check that the file is the current full
  backup from the connected ECU and that its calibration is listed in the coverage.
  The message shows the selected ROM profile and the ECU's reported calibration.
  Renaming the file will not change the match; include both IDs in a support report.
- **Updates are slow:** select fewer parameters and watch the measured **Hz**
  column. Use **Polling → Max**; selecting a higher numeric limit cannot make
  the ECU or adapter reply faster.
- **A timeout or USB disconnect stops logging:** reconnect manually, then start a
  new recording. The logger does not retry an uncertain request. Keep any partial
  recording for troubleshooting.
- **No recording was saved:** check **Record CSV** before starting and use
  **Open logs** to find the recording folders beside the EXE.

## Reporting a problem

Diagnostic capture starts automatically with **Connect** in the shared top bar, including
failed driver opens. Choose **Help → Export support report…**, select
the session with the problem and save its ZIP. This also works after restarting
without reconnecting. Follow the [reporting guide](TROUBLESHOOTING.md) and attach
the ZIP to the [problem-report form](https://github.com/mrphyslaw/SpeedLink/issues/new?template=bug-report.yml).
The report includes requests, timing, errors and factory security access; personal
information is redacted and ROM bytes remain in your backup files. Review the ZIP
before sharing.

## Mazda 6 fuel logging

L3M7EH000, L3M7EF000 and L3P4EM000 each offer 38 channels from 31 identifiers
or 27 requests with all five standard fields batched. L3M6EG000 offers 36
channels from 30 identifiers or 26 requests with batching. These profiles
offer actual rail pressure. Desired rail pressure and ambient air temperature
are unavailable.

**Upgrading from alpha.29 or earlier** · Disregard pulse width and injector
duty in old recordings for these four profiles. Older versions treated a fuel
mass as milliseconds. Replay retains the original values. Load the matching
current ROM and record a new log. No ECU reflash is needed.

Select **Fuel injection amount** in the logger to see the fuel requested for
the selected cylinder. The ECU returns it in 8 mg steps. A small request may
appear as zero. Pulse width and duty share this request, so selecting all
three adds no extra polling beyond the fuel request and RPM.

- **Fuel injection pulse width (estimate)** uses the loaded ROM's Injector
  Fuel Quantity Scale and Fuel Specific Gravity. At stock settings, a 40 mg
  request corresponds to about 2.78 ms. Each 8 mg increment changes the
  estimate by about 0.56 ms.
- **Injector duty cycle (estimate)** divides that time by the available
  injection window at the current RPM. With 10 ms available, 2.78 ms is
  about 27.8%. The estimate is especially coarse at small fuel requests.

Neither estimate measures electrical injector on-time. Rail pressure, injector
offsets, short-pulse corrections and limits can change the commanded pulse.
The conversions were tested offline. Physical signal correlation is pending.

## Mazda CX-7 L37JEF000 stock interface

L37JEF000 offers 38 parameters across 32 enhanced identifiers. When all five
verified standard aliases are batched, the all-channel plan uses 28 requests per
scan. Load the backup from the current ECU to use this profile's own MAP
calibration. Desired fuel rail pressure and ambient air temperature are
unavailable. Native decoding and calculations passed offline. Physical CX-7
adapter acceptance and logging rates are pending.
[Per-ROM coverage](../definitions/logging/All_ROM_Coverage.md)

## Experimental Gen 2 logger

L3CGEE000 offers 24 parameters and L3ECEA000 offers 26. Each profile has its own
identifier mapping, response buffers, code guards and complete identity binding.
L3ECEA000 additionally offers ambient-air and catalyst temperature. Load the
current matching ECU backup; a different Gen 2 profile is not substituted. Diagnostic MAP (F40B) has
1 kPa resolution. At its 255 kPa ceiling the direct MAP reading remains visible.
Boost is blank in live data, recordings and replay with a MAP saturation status.
It resumes with fresh readings below the ceiling. Negative boost indicates vacuum.
Other baseline channels remain unavailable until
established for this ROM. See [Gen 2 support](GEN2.md) for coverage and limits.
Real ECU sensor values and rates are pending.

## L3M6EG000 stock interface

This profile offers 36 parameters across 30 enhanced identifiers. Standard
batching can reduce the all-channel plan to 26 requests per scan. Native encoder,
identifier-copy and conversion checks use synthetic inputs. Read-only queries and
recording passed on one powered L3M6EG000 bench ECU. Physical sensor accuracy and
running-engine rates still need testing. Four baseline parameters remain unavailable,
including desired fuel rail pressure, ambient temperature, catalyst temperature
and neutral switch. The stock status encoder
does not populate the neutral bit, so it is unavailable instead of a false zero.
