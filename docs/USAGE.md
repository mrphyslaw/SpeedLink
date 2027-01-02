# Getting started with SpeedLink

Download **SpeedLink.exe** from [Releases](https://github.com/mrphyslaw/SpeedLink/releases)
and put it in a writable folder. Double-click it to start; no installer or
separate .NET installation is needed. Keep the `data` folder beside the EXE
when updating the app: it holds backups, recordings, imported definitions and
settings. ROM files and adapter drivers are not included.

The permanent top menu contains **File**, **Edit**, **View**, **Map**, **Tools** and **Help**.
Use **File → Open ROM…** from any workspace; **File → Save ROM copy…** exports
the current editor document with its mandatory integrity checks. Editor commands
are disabled when their required ROM or map is unavailable. Open a saved log with
**File → Open recording…**. Find definition management in **Tools** and guides,
problem reporting, support export, crash reports and About in **Help**.

Choose **ECU**, **Editor**, **Logging**, or **Flash & Recovery** across the top.
The adapter dropdown and **Connect / Disconnect** are shared by all four sections.
Changing sections keeps the connection, ROM edits, map layouts and recordings.
Running read/log/diagnostic operations keep a status strip and Stop action visible.

- **ECU:** Diagnostics, Read backup and Saved backups.
- **Editor:** Maps and **ROM information…** for the saved file's identity/integrity.
- **Logging:** Live data and Recordings.
- **Flash & Recovery:** Gen 1 writing and interrupted-write recovery, plus the separate Gen 2 entry for L3ECEA000/L3CGEE000.

The shared adapter list shows serial adapters and compatible J2534 devices.
Choose **Refresh devices** after installing a driver. A programming operation releases an idle ordinary connection
before opening its exclusive programming transport. Active logging or reading
blocks that handoff. Merely opening the section does not disconnect the adapter.
After the programming transport closes, the shared controls show Disconnected;
connect again when normal ECU communication is needed.
See [navigation](NAVIGATION.md), [Gen 1 flashing](FLASHING.md) and [Gen 2 flashing](GEN2_FLASHING.md).

## Read or clear engine fault codes

Open **ECU → Diagnostics** (Ctrl+8), select the shared adapter above, and choose
**Connect & read codes**. Connect/Disconnect stays available in the top bar.
Once connected, **Read codes** refreshes
stored/pending codes, supported permanent codes, readiness and available freeze
frame. Fault codes show generic OBD-II and Mazda descriptions plus a Range
column. **Save report…** exports the results. **Export codes…** saves the last
scan as CSV. **Clear codes…** confirms the action,
retains current information, checks zero RPM, sends Clear once and rescans.
Clearing resets readiness and removes freeze-frame information; faults can return.
See the [engine diagnostics guide](DIAGNOSTICS.md). Stop logging first; reconnect
after a ROM read before using diagnostics.

## Edit a ROM without an adapter

1. Choose **File → Open ROM…** and select a complete supported ROM.
2. Find a map in the browser. **Map → Map information…** or F1 explains its units and purpose.
3. For a single value, type in the field and choose **Apply** or Enter;
   **Cancel** or Escape discards typing. For a table, double-click a cell, enter
   a value and press Enter. Switches use named choices.
4. Compare with the original or last save and use Undo/Redo as needed.
5. Choose **Save copy…** and pick a new filename. Every export applies its mandatory
   ROM-specific checksum/integrity checks. The original and existing files are preserved.

Drag the table/preview divider to resize it. **Map → Fit entire map** restores automatic
sizing. Ctrl+B hides or restores the browser. Editing requires one of the fourteen
[supported stock program layouts](SUPPORTED_ROMS.md). Static axes are read-only
and extended or patched layouts are unsupported.

Use **Help → Editor guide** for the complete included guide, or see the
[editor guide](EDITOR.md) and [screenshots](editor/README.md) on GitHub.

## Read and back up an ECU

1. Install your adapter manufacturer's Windows driver. Close other diagnostic
   applications so they release the adapter.
2. Connect the adapter to the PC and vehicle. Turn the ignition on with the
   engine stopped, then open **ECU → Read backup**.
3. Select a serial adapter and its COM port or choose your J2534 device by name.
   See the adapter notes below.
4. Choose **Connect** in the top bar. Known ROMs select their read protocol automatically.
   The Mazda CX-7 L37JEF000 uses the Gen 1 read protocol.
   For an unknown Gen 2 calibration, select **Gen 2 read protocol (experimental)**
   under **ECU → Read backup**. Choose **Read & verify backup** and leave the ignition
   on and adapter connected through both passes.
5. Wait for **Backup verified · two matching reads**. Find the operation under
   **ECU → Saved backups**, select the read, and choose **Open folder**. Keep the entire folder.

An ECU may report a short chassis number instead of a conventional VIN.
SpeedLink labels recognized replies as **Chassis ID**, removes trailing space/null
padding, and still reads the calibration. It keeps that ID separate from VINs in
backup metadata and checks it again before reading. A chassis number does not
identify a ROM layout: unknown calibrations can be dumped using the compatible
read protocol, while editing and logging require their own matching definitions.
VIN decode is skipped for a chassis ID; diagnostics and the rest of the workflow
stay usable. A 17-character VIN may be decoded offline only to confirm
Mazdaspeed3, Mazdaspeed6 or CX-7 turbo. Calibration remains the authority.

During the backup, **ECU → Read backup** shows the current pass, bytes read, overall
progress across both reads and elapsed time. Remaining time is estimated from
the measured transfer speed and can change during a read. Verification stays
below 100% until the backup and its completion records have been saved. Stop
or a failure leaves the last progress visible and marked **not verified**.

The reader covers the compatible Mazda MZR DISI 1 MiB family. A definition,
recognized calibration or valid checksum is not required to dump an unknown
ROM. Engine RPM must be confirmed as zero. Two complete reads must match before
`rom.bin` and `backup.json` are sealed. This proves repeatability, not factory
provenance or compatibility with another vehicle.

**Stop** finishes the current exchange and keeps the partial capture and journal.
A rejected/malformed response or transport error stops the operation without
automatic retries. An incomplete capture is not a verified backup. Reconnect
and identify before starting a new read. The [ROM-dump guide](DUMP_A_ROM.md)
walks through verification and contributing a file for support.

## Log live data and review recordings

Connect and identify, then choose **Logging → Live → Load current ECU ROM…**. Use the
full backup currently installed in the ECU; its calibration must match. Choose
**Essentials** or individual parameters and units, leave **Record CSV** checked,
then choose **Start logging**. **Stop** finishes the recording and keeps a healthy
connection ready for another Start. The current ROM, selections, units and plots
stay selected. Disconnect and reconnect when switching between ROM reading and
logging, or after a connection error.

The logger supports twelve Gen 1 profiles with 36–40 parameters each, plus the
experimental Gen 2 profiles L3CGEE000 with 24 and L3ECEA000 with 26. Logging can run with the engine
running; ROM reads require it stopped. The **Hz** column
shows measured host sample rates. Leave **Polling** on **Max** for the fastest
completed-reply polling; numeric limits are optional. Physical readings and
achievable running-engine rates still require vehicle validation. Read-only start/stop and query acceptance
on one L3M6EG000 bench ECU passed through vLinker FS and Tactrix. See the [logger guide](LOGGER.md) for units, plots and
unavailable data, plus [measured bench performance](LOGGER_PERFORMANCE.md).

For the CX-7 L37JEF000, load the current ECU backup to use its profile-specific
MAP calibration. This profile offers 38 parameters. Desired fuel rail pressure
and ambient air temperature are unavailable. Physical CX-7 logging and rate
tests are pending.

Choose **Logging → Recordings → Open recording…** to review a SpeedLink `log.csv` without
an adapter. Logs live under `data/logs` beside the EXE. Keep the complete folder,
including raw replies and session details, for troubleshooting.

## Inspect a ROM or backup

**Editor → ROM information → Open verified backup…** revalidates a backup's captures, manifest
and journal. **Inspect ROM…** accepts any complete 1 MiB image. Known layouts
get identification, boot, checksum-layout and checksum checks; unknown layouts
show their size and SHA-256 without a guessed checksum.

**Save checksum-corrected copy…** is available only for a recognized guarded
layout. It creates a new local file and never programs an ECU. Preserve exact
unedited dumps when contributing a ROM. Backups and logs can contain a VIN or
local paths; review reports before sharing them.

## Adapter notes

- **vLinker FS:** select its COM port. SpeedLink connects at **115200** baud, the
  rate used in testing. The adapter temporarily uses 2,000,000 baud during reads
  and normally returns to 115200 on disconnect. After a transport error, click
  **Connect** in the shared top bar again. SpeedLink checks whether the adapter
  stayed at its transfer rate. If the adapter still does not answer, check USB,
  OBD power and the selected COM port.
  The app uses the installed FTDI driver with 1 ms latency and restores the prior
  latency setting when closing the connection.
- **OBDLink EX (experimental):** select its COM port. SpeedLink finds the
  adapter's current USB baud and normally uses a temporary 2 Mbps serial link.
  If that switch fails, it continues at 500000 when the adapter still answers.
  A clean disconnect restores 115200. See the [adapter guide](ADAPTERS.md) for
  setup and hardware validation status.
- **J2534 devices** appear by name in the same adapter list. Install the manufacturer's
  32-bit 04.04 driver with ISO 15765 support. Mongoose-Plus ISO/CAN3 and other
  third-party interfaces are experimental. The native Openport 2.0 remains
  the primary J2534 option. A missing driver leaves the selection empty until
  you choose another device or restore the driver and refresh.

## Find help and definition updates

Choose **Help**, then select Getting started, Editor or Logger. In the editor,
**Map → Map information…** or F1 explains the active map; **Help → Editor guide** opens the full
editing instructions.

**Tools → Manage definitions… → Import…** installs editor XML or logger JSON updates for
supported layouts. Save open work, then reopen the ROM to use an editor update;
reload the current ECU ROM for a logger update. Imported copies live under
`data/definitions`; bundled copies remain available. See
[definition import](DEFINITIONS.md) for accepted files and restoring a bundled copy.

## Reporting a problem

Diagnostic capture starts automatically with **Connect** in the shared top bar, including
failed driver opens. Choose **Help → Export support report…**, select
the session with the problem and save its ZIP. This also works after restarting
without reconnecting. Follow the [reporting guide](TROUBLESHOOTING.md) and attach
the ZIP to the [problem-report form](https://github.com/mrphyslaw/SpeedLink/issues/new?template=bug-report.yml).
The report includes requests, timing, errors and factory security access; personal
information is redacted and ROM bytes remain in your backup files. Review the ZIP
before sharing.

## Experimental Gen 2

L3CGEE000 has a 491-control editor and 24-parameter stock logger. L3ECEA000
has a 492-control editor and 26-channel stock logger, with independent native
identifier and encoder checks. Physical Gen 2 logger validation is pending. Known ROMs
choose their reader automatically. For an unknown compatible Gen 2 ECU, select
**Gen 2 read protocol (experimental)** under **ECU → Read backup**. Both read passes must match.
Gen 2 saves validate the supported code layout and markers and correct the
native code checksum when needed. Choose **Help → Gen 2 flashing guide**
for the programming workflow or see [Gen 2 coverage](GEN2.md) for limitations.

## L3M6EG000

L3M6EG000 / L3M6EG000L3T60A1 includes 921 editor controls and a 36-parameter
stock-ROM logger. Open your complete 1 MiB backup; its filename does not select
the definition. Every editor save corrects and verifies the native program sum.
The vehicle-specific identification record remains unchanged.

The 36 channels use 30 enhanced identifiers. Batching the five supported
standard aliases reduces a complete scan to 26 requests. Desired fuel rail
pressure, ambient temperature, catalyst temperature and
neutral switch are unavailable through this checked stock interface. They are
not substituted with zeros. Load the current matching backup for MAP calibration and
[estimated pulse width and duty](LOGGER.md#mazda-6-fuel-logging).
Queries and recording passed on one bench ECU. Physical sensor accuracy and
running-engine rates are still unverified. See [measured results](LOGGER_PERFORMANCE.md).
