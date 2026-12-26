# Gen 2 flashing and recovery

Gen 2 programming is available for **L3ECEA000** and **L3CGEE000** with
**Tactrix Openport 2.0** or wired **vLinker FS**. **OBDLink EX**,
**Mongoose-Plus ISO/CAN3** and other [compatible J2534 devices](ADAPTERS.md#j2534-passthru)
are experimental for both writing and recovery. Physical programming tests
with those devices are pending.
L3ECEA000 passed stock writes
and early/late interrupted recovery on an isolated bench. L3CGEE000 uses the
same analyzed resident loader but has not been tested physically. Physical cold
power-cycle recovery and in-vehicle Gen 2 programming remain untested.
[Bench results and limits](GEN2_BENCH_TESTS.md)

For Gen 1 use the main [Flash & Recovery](FLASHING.md) controls.

## Prepare

1. Switch ignition **ON**, engine **OFF**, and use a stable battery support
   supply. Programming requires 12–15 V. Keep power and USB connected.
2. Read an original backup from the same ECU using **ECU → Read backup**.
   Keep the complete verified backup folder. Two identical full reads are
   required; a bare ROM file does not establish its original ECU identity.
3. For tuning, edit a copy in **Editor → Save copy…**. Every export applies
   the native checksum policy. Keep the original verified backup unchanged.

## Write

1. Finish logging, reading or diagnostics. Open **Flash & Recovery → Gen 2
   flashing & recovery…**, or **Tools → Gen 2 flashing and recovery…**.
   An idle shared connection is released before the window opens.
2. Choose the ROM to write. Confirm the device in **Adapter**. The window
   inherits your shared selection when available. If the field is empty,
   choose your adapter explicitly. J2534 devices appear by name.
3. Leave **Original verified backup** empty to find a matching saved original
   by live VIN/chassis identity and calibration, or browse to its `rom.bin`.
   **Find backup or interrupted run folder…** remembers an older SpeedLink data
   folder or a complete verified backup folder. No JSON file selection is needed.
4. Choose **Check image & original backup** and review the calibration and
   changed-byte count. Confirm the ignition/power setup and choose **Write
   Gen 2 ROM**.
5. Wait through erase, transfer, reset and **two complete readbacks**. Each
   completed write must match the entire intended 1 MiB image. Gen 2 has no
   skip-readback or single-pass option in this release.

The writer compares both retained boot regions before erasing. It erases all
ten application regions first, then transfers them in order. Both boot regions
remain untouched. Every completed region's returned CRC16 must match; native
validity and application identity are checked before full verification.
The final validity marker is written in the last block.

Do not close the window or disconnect during programming. The window requests
that Windows remain awake. **Open run folder** retains the plan, original and
intended images, journal and complete readback captures.

**Stop when safe** is available before erase and during readback. It cannot
interrupt erase/programming. Stopping a readback retains partial captures and
leaves the write unverified.

## Recover an interrupted write

1. Keep the same ECU connected with stable power. Reopen the Gen 2 window.
2. Select **Recover an interrupted Gen 2 write** and choose the saved interrupted
   run. Use **Find backup or interrupted run folder…** if it is from an older
   data folder. Existing local-test journals are accepted.
3. Let SpeedLink find the exact original verified backup, or browse to its
   `rom.bin`. Choose **Check image & original backup**.
4. Confirm the setup and choose **Recover original stock**.

Recovery requires explicit unsupported replies for normal application identity
and RPM requests, plus the positive native boot-interface reply. Missing data
or a timeout alone is insufficient. A healthy normal application is refused
before any programming request.

Recovery uses a fresh session, security access and RAM driver. It erases all
ten application regions and rewrites the **entire original application from the
beginning**, then resets, identifies and requires two matching full readbacks.
It does not resume an uncertain transfer or apply an edited recovery image.

If reset was acknowledged but verification stopped, the application may already
be running normally. Preserve the run, reconnect and read a fresh verified
backup for comparison. Do not assume a failed readback requires boot recovery.

## Coverage

The Gen 2 RAM driver validates the supported MCU/flash geometry before erase.
Both boot regions must match the analyzed loader and original backup. ROM
identity, code layout, checksum, validity markers and definition-backed changes
are checked before programming. Other Gen 2 layouts remain unsupported.

L3ECEA000 now has a separate 26-channel logger verified against its native
diagnostic table and encoders. Logging adapter acceptance, physical sensor
accuracy and scan rates remain pending. See [Gen 2 logging](GEN2.md#logger).
