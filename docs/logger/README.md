# SpeedLink logger

Choose engine parameters, watch live values and record a CSV for later review.
The logger supports twelve Gen 1 profiles with 36–40 parameters each, plus the
experimental Gen 2 profiles L3CGEE000 with 24 and L3ECEA000 with 26. Reader/logger adapter paths include
Vgate vLinker FS USB and Tactrix Openport 2.0, with OBDLink EX and
Mongoose-Plus ISO/CAN3 and other compatible J2534 devices available for
experimental testing. Select the device by name in the shared list. The logger uses the
stock ROM interface.
See the [adapter matrix](../ADAPTERS.md) and [Gen 2 scope](../GEN2.md).

## Live data and recording

![SpeedLink logger with parameter selection, values, display units, measured sample rates and synchronized charts](images/live-logger.png)

Select the parameters you need, choose display units and leave **Record CSV**
checked to capture the session. Use **Plot** to select up to six synchronized
charts for logged parameters. Choose a channel color, or put matching plot
groups on one stacked trace. Separate plots remain available.
The **Hz** column reports each channel's measured rate.

This screenshot uses simulated values and rates. A separate powered L3M6EG000
bench ECU passed read-only queries and recording through vLinker FS and Tactrix.
[Measured performance and limits](../LOGGER_PERFORMANCE.md)

## Review a saved log

![SpeedLink recorded-log viewer with channel selection and synchronized engine speed, boost, lambda and fuel-pressure plots](images/recorded-log.png)

Choose **Logging → Recordings** to open a recording without an adapter. Select
up to six channels and move the shared cursor along the elapsed-time ruler.
Use **Zoom** to inspect part of the run and **Reset zoom** to show the full run.
Missing readings appear as gaps. Channel colors match Live logging. Matching
group numbers overlay traces; **Separate plots** restores one chart per channel.
This screenshot uses the bundled synthetic example log.

## First recording

1. Connect your adapter and select **Connect** in the shared top bar.
2. Open **Logging → Live → Load current ECU ROM…** and choose the full ROM backup
   currently installed in the ECU. Its calibration ID must match.
3. Choose **Essentials** or select individual parameters and display units.
4. Leave **Record CSV** checked, select **Start logging**, then **Stop** to finish.
5. Choose **View recording…** to open that session, or select it in
   **Logging → Recordings**. Use **Open CSV…** for a recording in another folder.

Recordings are stored under `data/logs` beside the EXE. Keep the entire recording
folder when sharing a session for troubleshooting. Fewer selected parameters
allow faster updates. Leave **Polling → Max** selected to avoid a scan-rate
wait. Optional numeric limits reduce bus traffic or recording volume; achieved
rates depend on the parameters, transport and ECU. See
[measured performance](../LOGGER_PERFORMANCE.md) for rates and validation limits.

Logging can run with the engine running. ROM backup reads require the engine
stopped. After a backup, choose **Reconnect to log** on the Live tab.

See the [full logger guide](../LOGGER.md) for adapter setup, units, rates,
recording files and troubleshooting. Check [profile coverage](../../definitions/logging/All_ROM_Coverage.md)
before connecting an ECU. Unknown ROMs can still be dumped, but logging requires
a supported profile.

The Mazda CX-7 L37JEF000 offers 38 parameters and uses the MAP calibration from
its current ECU backup. Physical CX-7 logger testing is pending.

[Documentation index](../README.md) · [ROM editor](../editor/README.md) · [Download SpeedLink](https://github.com/mrphyslaw/SpeedLink/releases)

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

[Fuel request resolution and worked example](../LOGGER.md#mazda-6-fuel-logging)
