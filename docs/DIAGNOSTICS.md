# Engine diagnostics

Open **ECU → Diagnostics**, or use **Ctrl+8** (assignable under
**Tools → Keyboard shortcuts**). In the shared adapter list, select your J2534
device by name or choose a serial adapter and its COM port. SpeedLink manages
the USB baud for vLinker FS and OBDLink EX. Use **Refresh devices** if needed.
Choose **Connect & read codes** to connect, identify and scan without leaving Diagnostics.
**Connect / Disconnect** stays available in the top bar in every section.
No ROM file or backup is required for standard OBD diagnostics.
If an older installation already assigned Ctrl+8 to another action, SpeedLink
preserves that binding. Assign a different Diagnostics shortcut in the settings.

## Read codes

After a ROM read, **Reconnect & read codes** opens a fresh connection and scans
from this page. Once connected, choose **Read codes** to refresh the engine ECU's stored, pending and permanent
emissions-related fault codes, check-engine light state and readiness monitors.
Unsupported services, rejected requests and communication failures are displayed
separately. A missing reply never means there are no faults.

The freeze-frame tab shows frame 0's trigger code and the supported basic
parameters captured by the ECU when that fault occurred. These are historical
values. Unsupported parameters are omitted or identified explicitly.

The fault-code list shows the code, description, stored/pending/permanent status,
and a **Range** of Generic or Manufacturer. For a known Mazdaspeed or CX-7
calibration, SpeedLink prefers the bundled Mazda manufacturer list, then the
generic OBD-II list, then a matching bundled definition name. Unknown codes stay
visible with their code number. A code description identifies the ECU's reported
condition; it does not establish which component needs repair.

When the ECU reports a 17-character VIN, SpeedLink can decode it offline against
the bundled NHTSA vPIC catalog to confirm Mazdaspeed3 / Mazda3 MPS, Mazdaspeed6 /
Mazda 6 MPS, or CX-7 2.3 DISI Turbo. Decode does not use the network after the
catalog is extracted. Calibration remains the authority for editor, logger, read
and flash. A decode never opens another vehicle family.

If the ECU reports a chassis ID instead of a VIN, SpeedLink keeps that chassis ID,
skips decode, and leaves diagnostics, backup, logging and flashing usable. A
failed check digit, catalog miss, or unavailable catalog also leaves the current
workflow unchanged.

## Clear codes

Keep ignition on and the engine stopped. Stop logging before clearing.
SpeedLink asks for confirmation, reads the current diagnostic information and
saves a before-clear report under `data/obd`. It checks that engine speed is zero,
sends the clear request once and waits for the ECU's acknowledgement. It then
reads the diagnostic information again and retains an after-report.

Clearing removes stored/pending emissions-related diagnostic information and
freeze-frame data and resets readiness monitors. An existing fault can return.
Permanent codes, where supported, remain until the ECU's own diagnostic monitors
confirm the fault has been repaired. They cannot be erased by this clear command.

If the acknowledgement is missing or malformed, SpeedLink reports an unknown
outcome. Reconnect and read codes to check current status. The clear command is
never automatically repeated. Cancellation after acknowledgement does not undo
clearing; read again if the following scan was stopped.

## Reports and operation limits

**Save report…** creates a new JSON report without overwriting an existing file.
**Export codes…** saves the fault codes from the last scan as CSV with Code,
Description, Status and Range. Reports may contain VIN/chassis ID and calibration
information; review them before sharing. **Open reports** opens the local folder
containing clear-operation reports.
Starting a new adapter connection clears the displayed scan so results from a
previous ECU are not attributed to the new connection. Saved reports remain intact.

Only one adapter operation runs at a time. Reading, logging, flashing and recovery
cannot run concurrently with diagnostics. Disconnect and reconnect after a ROM
read to return to normal diagnostic operation.

This page addresses the engine ECU at CAN 7E0/7E8, 500 kbit/s. ABS, airbag and
other module scans are outside this feature. Supported OBD services depend on
the ECU and market variant. OBDLink EX uses USB serial. OBDLink EX, Mongoose
and other third-party J2534 devices are [experimental](ADAPTERS.md).

## Protocol references

- [ELM Electronics ELM327 datasheet](https://www.elmelectronics.com/wp-content/uploads/2016/07/ELM327DS.pdf), OBD commands, trouble codes and CAN response formats.
- [OBD Solutions service modes](https://www.obdsol.com/knowledgebase/obd-software-development/obd-services-modes/).
- [Permanent diagnostic trouble codes](https://www.bar.ca.gov/obd-test-reference), California Bureau of Automotive Repair.
