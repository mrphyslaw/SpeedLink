# SpeedLink

SpeedLink is a free, open-source Windows app for Mazdaspeed and Mazda MPS
ECUs. Read and back up a ROM, edit maps, log live data, diagnose engine codes,
and flash or recover a supported ECU.

**[Download SpeedLink v0.8.0-alpha.31 for Windows](https://github.com/mrphyslaw/SpeedLink/releases/download/v0.8.0-alpha.31/SpeedLink.exe)** · [Release notes and checksums](https://github.com/mrphyslaw/SpeedLink/releases/tag/v0.8.0-alpha.31) · [All releases](https://github.com/mrphyslaw/SpeedLink/releases)

Save the portable EXE in a writable folder. The .NET runtime is included.
**Updating an existing installation?** Replace the EXE and keep the `data`
folder beside it. This preserves your backups, settings, recordings and
imported definitions.

**New in alpha.31** · [OBDLink EX](docs/ADAPTERS.md) USB baud is automatic.
Select the COM port only. SpeedLink finds the adapter, tries 2 Mbps, and
falls back to 500000 if that switch fails. Physical EX testing is still
unverified.

If you use L3M6EG000, L3M7EF000, L3M7EH000 or L3P4EM000, disregard pulse
width and duty in older logs and record a fresh log with your current ROM.
See the [Mazda 6 fuel logging notes](docs/LOGGER.md#mazda-6-fuel-logging).

If you edited fuel transitions on L33XEH000,
L35HEH000 or L37JEF000, [review the corrected thresholds](docs/EDITOR.md#fuel-transition-maps-in-alpha28)
before reusing your tune.

## Start here

| I want to… | Where to start |
| --- | --- |
| Edit a ROM offline | **File → Open ROM…** opens a supported 1 MiB file. Use **Save copy…** to keep the original. [Editor guide](docs/EDITOR.md) |
| Read engine codes | Select the adapter in the top bar, then **ECU → Diagnostics → Connect & read codes**. No ROM is needed. [Diagnostics](docs/DIAGNOSTICS.md) |
| Make my first backup | With ignition on and engine off, select **Connect**, then **ECU → Read backup → Read & verify backup**. Keep the complete folder after both reads match. [Backup guide](docs/DUMP_A_ROM.md) |
| Log or replay data | In **Logging → Live**, load a backup of the ROM currently on the ECU. Use **Logging → Recordings** to open a CSV offline. [Logger guide](docs/LOGGER.md) |
| Write or recover a ROM | Keep the verified original backup from the same ECU. Open **Flash & Recovery** and follow the [Gen 1 guide](docs/FLASHING.md) or the [Gen 2 guide](docs/GEN2_FLASHING.md). |

## Check compatibility

SpeedLink includes **14 editor and logger profiles**. Check your exact
[calibration ID and supported operations](docs/SUPPORTED_ROMS.md) before writing.

| ECU family | Included layouts | Flashing and recovery |
| --- | --- | --- |
| Gen 1 Mazdaspeed3, Mazdaspeed6 and Mazda MPS | 11 | Gen 1 workflow. L3M6EG000 passed bench testing. L3M7EH000 has offline coverage only. |
| Mazda CX-7 2.3 DISI Turbo | L37JEF000 | Gen 1 workflow. Offline validation only. |
| Gen 2 Mazdaspeed3 / Mazda3 MPS | L3CGEE000 and L3ECEA000 | Separate Gen 2 window with two mandatory readbacks. L3ECEA000 passed bench writing and interrupted recovery. L3CGEE000 awaits physical testing. |

An unknown compatible ECU may still support a [two-pass backup](docs/DUMP_A_ROM.md).
Reading it successfully does not establish editing, logging or flashing support.

## Choose an adapter

Install the manufacturer's Windows driver. All four sections share the adapter
list in the top bar. Use **Refresh devices** after installing a driver.

| Adapter | What to select |
| --- | --- |
| Vgate vLinker FS USB | Select its COM port. SpeedLink handles baud automatically. |
| Tactrix Openport 2.0 | Choose the installed Openport entry by name. |
| OBDLink EX USB · experimental | Select its COM port. SpeedLink handles baud automatically. |
| Mongoose-Plus ISO/CAN3 and other compatible J2534 devices · experimental | Choose the device directly by name. A 32-bit J2534 04.04 driver advertising ISO 15765 is required. |

Each compatible PassThru driver has its own entry.
SpeedLink remembers the last device. If that driver disappears, restore it
and refresh or choose another device explicitly. See [adapter requirements and test coverage](docs/ADAPTERS.md)
before programming with an experimental adapter.

## Video walkthrough · 7:53

The captioned walkthrough covers backup, editing, logging, diagnostics and Gen 1
recovery using a stock Mazda ROM and simulated ECU sessions. It predates the
alpha.27 adapter list.

https://github.com/user-attachments/assets/220d0312-ad01-48b8-8138-2b1ac9145a07

## Editor and guides

Pin maps, save named layouts and compare changes with the original ROM.
Use **F1** for the active map, **Tools → Keyboard shortcuts…** to customize
keys, and **View → Map cell colors** to reverse the default green-low, red-high scale.
See the [editor guide](docs/EDITOR.md) for layout options.

[![SpeedLink editor with a shaded map grid and a named workspace](docs/editor/images/application-navigation.png)](docs/editor/README.md)

[Editor screenshots](docs/editor/README.md) · [Logger screenshots](docs/logger/README.md) · [Navigation and shortcuts](docs/NAVIGATION.md) · [All user guides](docs/README.md)

## Get help

- **Connection or app problem?** Choose **Help → Export support report…**.
  Review the ZIP before attaching it to the [problem-report form](https://github.com/mrphyslaw/SpeedLink/issues/new?template=bug-report.yml).
  [Troubleshooting guide](docs/TROUBLESHOOTING.md)
- **Missing ROM support?** Follow the [ROM-dump guide](docs/DUMP_A_ROM.md),
  then open a [ROM-support request](https://github.com/mrphyslaw/SpeedLink/issues/new?template=rom-support.yml).
- **Updating definitions?** See [definition import](docs/DEFINITIONS.md) and the
  related [MazdaSpeedDefs project](https://github.com/mrphyslaw/MazdaSpeedDefs).

## Development

[![C# checks](https://github.com/mrphyslaw/SpeedLink/actions/workflows/checks-dotnet.yml/badge.svg)](https://github.com/mrphyslaw/SpeedLink/actions/workflows/checks-dotnet.yml)

[Build from source](docs/BUILD.md) · [C# implementation](dotnet/README.md) · [Contributing](CONTRIBUTING.md) · [Changelog](CHANGELOG.md)

See the [validation guide](docs/VALIDATION.md) for physical bench and simulated
test coverage, and the [logger performance guide](docs/LOGGER_PERFORMANCE.md)
for measured rates and test conditions.

## License

[GPL-3.0-or-later](LICENSE) · [Attributions](ATTRIBUTIONS.md)

The separate [Gen 2 ECU RAM program](firmware/gen2/README.md) includes MIT-licensed
wrapper source and Freescale routines under their included vendor license.
