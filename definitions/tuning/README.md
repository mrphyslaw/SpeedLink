# Bundled tuning definitions

The 14 bundled XML files match [MazdaSpeedDefs at `7e83ab9`](https://github.com/mrphyslaw/MazdaSpeedDefs/commit/7e83ab909ea3eb55553eb998d7281c2e58df8c02)
byte for byte. SpeedLink includes the subset with supported inspection and
program profiles. The XML version field still reads `0.27 experimental`.
See the [upstream license](LICENSE). Reference ROMs are not distributed.

| Calibration | Tuning entries | Diagnostic controls | Total |
| --- | ---: | ---: | ---: |
| L33XEH000 | 339 | 592 | 931 |
| L35HEH000 | 339 | 592 | 931 |
| L37JEF000 | 343 | 594 | 937 |
| L38KEG000 | 354 | 592 | 946 |
| L38KEH000 | 354 | 592 | 946 |
| L39SED000 | 339 | 592 | 931 |
| L39SEE000 | 339 | 592 | 931 |
| L39SEF000 | 339 | 592 | 931 |
| L3CGEE000 | 336 | 155 | 491 |
| L3ECEA000 | 336 | 156 | 492 |
| L3M6EG000 | 321 | 600 | 921 |
| L3M7EF000 | 321 | 600 | 921 |
| L3M7EH000 | 342 | 600 | 942 |
| L3P4EM000 | 352 | 600 | 952 |

The editor lists 12,203 controls. This counts each table or switch once,
including switches with multiple named bits. See the [editor guide](../../docs/EDITOR.md#fuel-transition-maps-in-alpha28)
for corrected Gen 1 fuel-transition addresses and shared Gen 2 enrichment maps.

## How SpeedLink uses these files

- Each XML is embedded unchanged. **Tools → Manage definitions…** lists its
  source, version and control count. A compatible imported XML takes priority
  until you choose **Use bundled copy**.
- [DisplayHelp.json](DisplayHelp.json) supplies extra explanations and unit
  labels for specific bundled maps. SpeedLink also labels the two BCS modes
  and explains diagnostic bits in the editor. These presentation changes
  leave addresses, scaling, state values and axes intact. Imported definitions
  supply their own descriptions.
- Editing requires the matching ROM identity, boot and checksum layout, and
  recognized program area. The program fingerprint excludes the defined
  editable values, named bits and correction word. Each save checks the
  exported copy. See [supported ROMs](../../docs/SUPPORTED_ROMS.md) for
  integrity policies and [Gen 2 coverage](../../docs/GEN2.md) for limits.

## Updating snapshots

Compare all XML files with the [upstream SHA-256 manifest](https://github.com/mrphyslaw/MazdaSpeedDefs/blob/7e83ab909ea3eb55553eb998d7281c2e58df8c02/SHA256SUMS.txt).
Review changed addresses, dimensions, axes, scaling and labels, including
old saved layouts and imported definitions. Check the display overrides
against the updated descriptions. If editable ranges changed, reproduce the
old signatures from private reference ROMs before updating the affected
program fingerprints. Run the upstream save audit, local reference-ROM
editor audit and [SpeedLink validation checks](../../docs/VALIDATION.md).
Keep ROMs, temporary images and private reports outside this repository.
