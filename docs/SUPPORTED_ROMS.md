# ROM checks and compatibility

Definitions are optional for ECU reading. The reader can dump unknown calibration
IDs using the selected compatible Gen 1 or Gen 2 application read protocol and the current 1 MiB range.
Editor exports always apply the profile's mandatory checksum/integrity policy;
checksum correction and verification cannot be disabled when saving an edited ROM.
See the [editor save requirement](EDITOR.md).

All fourteen layouts below have bundled editor definitions. File inspection uses the
same list to select a known integrity policy. Unknown images can be backed up and
reopened for file inspection with size and SHA-256 checks.

## Known inspection layouts

| Calibration | Vehicle family | Checksum start | Correction word |
| --- | --- | --- | --- |
| L3P4EM000 | Mazda 6 MPS (2006 Australia) | 0x048000 | 0x048000 |
| L38KEG000 | Mazdaspeed6 (2007 Canada, reported) | 0x048000 | 0x048000 |
| L38KEH000 | Mazdaspeed6 / Mazda 6 MPS | 0x048000 | 0x048000 |
| L39SED000 | Mazdaspeed3 | 0x048000 | 0x048000 |
| L39SEE000 | Mazdaspeed3 | 0x048000 | 0x048000 |
| L39SEF000 | Mazdaspeed3 | 0x048000 | 0x048000 |
| L3M6EG000 | Mazdaspeed6 / Mazda 6 MPS / Mazdaspeed Atenza | 0x03F000 | 0x0FFFF4 |
| L3M7EF000 | Mazdaspeed6 / Mazda 6 MPS | 0x03F000 | 0x0FFFF4 |
| L3M7EH000 | Mazda 6 MPS (2007 Netherlands) | 0x048000 | 0x048000 |
| L35HEH000 | Mazda3 MPS | 0x048000 | 0x048000 |
| L33XEH000 | Mazdaspeed3 / Axela | 0x048000 | 0x048000 |
| L37JEF000 | Mazda CX-7 2.3 DISI Turbo (2007 automatic, reported) | 0x048000 | 0x048000 |
| L3CGEE000 | Mazdaspeed3 / Mazda3 MPS (Gen 2) | Native code sum with split ranges | 0x03FFC0 |
| L3ECEA000 | Mazdaspeed3 / Mazda3 MPS (2012 Gen 2) | Native code sum with split ranges | 0x03FFC0 |

**2007 Mazda 6 MPS** · Match the complete ID `L3M7EH000L3T6061`. The similarly
named L3M7EF000 uses a different program and checksum layout. L3M7EH000 has
offline coverage for editing, backup, logging, writing and stock recovery.
Physical ECU testing is pending.

These layouts correspond to published MazdaSpeedDefs definitions.
File checks use each ROM's identity, boot fingerprint and checksum
layout. A different or modified layout can still be captured as a raw dump; its
checksum is not guessed. Read success does not require a passing known-ROM check.

## Stock-ROM logging

All fourteen layouts have logger profiles. L3ECEA000 offers 26 channels across
22 native read-identifier queries, including calculated boost, ambient-air and
catalyst temperature, and calibration-window injector duty. It has independent native ROM checks and its own MAP
calibration binding; physical query acceptance, sensor values and rates remain
pending. L38KEG000, L38KEH000 and the three
L39S variants have 40 parameters. L33XEH000 has 37. L35HEH000, the CX-7
L37JEF000 and the Mazda 6 profiles L3M7EF000, L3M7EH000 and L3P4EM000 have 38.
See [Mazda 6 fuel logging](LOGGER.md#mazda-6-fuel-logging) for the four
profiles with estimated pulse width and injector duty.
L37JEF000 uses its own MAP calibration from the current ECU backup. Desired fuel
rail pressure and ambient air temperature are unavailable for this profile.
L3M6EG000 offers 36 parameters across 30 enhanced identifiers, with four baseline
parameters unavailable. Standard batching can reduce all-channel polling to 26 requests per scan.
L3CGEE000 offers 24 parameters, including calibration-window injector duty; see [Gen 2 coverage and integrity limits](GEN2.md).
Its native sum covers the six MAP coefficients. The editor corrects the sum for
the guarded layout. Ordinary calibration tables above 0x0C0000 are outside it.
Each profile has independent ROM evidence and its own MAP calibration bindings.
Some older ROMs do not expose every baseline identifier through the checked path.
See [coverage and exclusions](../definitions/logging/All_ROM_Coverage.md).
Query acceptance and recording passed on one L3M6EG000 bench ECU with vLinker FS
and Tactrix. Physical sensor accuracy, running-engine rates and broader coverage
remain to be checked. [Logger performance](LOGGER_PERFORMANCE.md)

## Flashing and recovery

Twelve **Gen 1** layouts in the table support writing and stock recovery with the
bundled definition and a verified original backup from the same ECU. They include
eleven Mazdaspeed/MPS layouts and the Mazda CX-7 L37JEF000. CX-7 backup, write, and
recovery paths have offline coverage. Physical CX-7 testing is pending.
L3CGEE000 and L3ECEA000 support the [Gen 2 flashing and stock recovery workflow](GEN2_FLASHING.md)
with two mandatory readbacks. L3ECEA000 passed stock writing and early/late
interrupted recovery on an isolated bench with Tactrix and vLinker FS. L3CGEE000 physical qualification,
physical cold power-cycle recovery and in-vehicle Gen 2 testing are pending.
The [Gen 1 workflow](FLASHING.md) and the [Gen 2 window](GEN2_FLASHING.md)
both offer experimental OBDLink EX, Mongoose-Plus ISO/CAN3 and compatible
third-party J2534 devices. Check [adapter test coverage](ADAPTERS.md).

## Validation limits

File-layout checks can be tested against reference images and synthetic data.
The shared reader has been tested through real adapters against a simulated ECU.
L3M6EG000 has a hardware backup with two matching 1 MiB passes through vLinker FS.
A user has also reported a successful Mongoose ECU dump; formal adapter and
vehicle qualification remains incomplete. The physical programming results
cover L3M6EG000 (Gen 1) and L3ECEA000 (Gen 2) bench ECUs. [Validation scope](VALIDATION.md)
