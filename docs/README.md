# SpeedLink documentation

Start with [Getting started](USAGE.md), then check your [calibration ID](SUPPORTED_ROMS.md)
and [adapter](ADAPTERS.md). The four sections share one connection. You can
edit an existing file or review a recording offline.

## Using SpeedLink

| Guide | Contents |
| --- | --- |
| [Navigation and shared connection](NAVIGATION.md) | Four sections, shared adapter controls, operation status and existing shortcuts |
| [Engine diagnostics](DIAGNOSTICS.md) | Read/clear engine fault codes, readiness, freeze frame and retained before/after reports |
| [Dump a ROM / request support](DUMP_A_ROM.md) | Guided adapter setup, two-pass reading, verification and ROM contribution |
| [Gen 1 flashing and recovery](FLASHING.md) | Match a verified backup, choose a readback policy and check ECU state after an interruption |
| [Gen 2 flashing and recovery](GEN2_FLASHING.md) | Use the separate Gen 2 window, verify both readbacks and restore an interrupted write |
| [Gen 2 coverage](GEN2.md) | Read protocol, editing, logging, limitations and [bench results](GEN2_BENCH_TESTS.md) |
| [ROM editor overview](editor/README.md) | Screenshots, features and a short editing workflow |
| [ROM editor guide](EDITOR.md) | First edit, single values, small tables, MAF curves, layout, map help, comparison and saving |
| [Tuning guide](TUNING_HELP.md) | Map units, boost and wastegate control, protection thresholds, knock and injector calculations |
| [Logger overview](logger/README.md) | Live-data and recorded-log screenshots, features and a quick start |
| [Logger](LOGGER.md) | Adapter setup, ROM binding, parameters, units, charts, CSV recording and log viewing |
| [Logger performance](LOGGER_PERFORMANCE.md) | Max polling, measured adapter rates, reply completion and validation limits |
| [Report a problem](TROUBLESHOOTING.md) | Export a support ZIP, review its contents and open a guided issue |
| [General usage](USAGE.md) | Reading, backups, transport settings and file inspection |
| [Supported ROMs](SUPPORTED_ROMS.md) | Known inspection layouts and compatibility limits |
| [Adapter setup and testing](ADAPTERS.md) | COM ports, installed J2534 drivers and physical test coverage |
| [Definition import](DEFINITIONS.md) | Import editor/logger updates, persistence and bundled fallback |
| [Logger coverage](../definitions/logging/All_ROM_Coverage.md) | Included and excluded parameters across all thirteen profiles |

In SpeedLink, open **Help** for the editor, logger, diagnostics, adapters
and both flashing guides. Press **F1** for the selected map. Use
**Tools → Keyboard shortcuts…** to change shortcuts.

## Development and validation

- [Build the single Windows EXE](BUILD.md).
- [C# implementation and tests](../dotnet/README.md).
- [Validation scope](VALIDATION.md) and [C# test history](../dotnet/docs/Validation.md).
- [Release workflow and maintenance](MAINTENANCE.md).
- [Bundled tuning definitions](../definitions/tuning/README.md).
- [Contributing](../CONTRIBUTING.md) and [licenses/attributions](../ATTRIBUTIONS.md).

The reader can dump unknown compatible-family ROMs without a definition. Editing
and logging each have stricter profile requirements, described in their guides.

## Get help

Use the [problem-report workflow](TROUBLESHOOTING.md) to export a diagnostic ZIP
and open a guided GitHub report.
