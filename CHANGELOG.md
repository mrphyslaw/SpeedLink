# Changelog

## 0.8.0-alpha.31

- SpeedLink now handles OBDLink EX USB baud automatically. Select the COM port only. On connect it probes 115200, 2000000 and 500000, including an adapter left at 500000 by another app.
- After the existing STDI identity check and STN2230/2231/2232 firmware check, SpeedLink tries 2 Mbps. If that switch fails, it continues at 500000 when the adapter still answers. A clean disconnect restores 115200.
- The OBDLink EX baud control is removed. Offline tests cover probe order, 500000 recovery, 2 Mbps success, fallback to 500000, and restore on close. Physical EX testing is still unverified.

## 0.8.0-alpha.30

- **Disregard pulse width and injector duty in older logs for L3M6EG000, L3M7EF000, L3M7EH000 and L3P4EM000.** SpeedLink previously displayed the fuel mass signal as milliseconds. Existing recordings keep their original numbers. Load the matching current ROM and record a new log.
- **Fuel injection amount** now shows the selected cylinder's request in 8 mg steps. Pulse width and duty are labeled estimates and use the loaded injector calibration. All three share one request. [How to read these channels](https://github.com/mrphyslaw/SpeedLink/blob/v0.8.0-alpha.30/docs/LOGGER.md#mazda-6-fuel-logging)
- L3M7EH000, L3M7EF000 and L3P4EM000 now offer 38 channels each. L3M6EG000 offers 36. The stock logging interface provides no verified desired rail pressure or ambient temperature reading for these four profiles. Actual rail pressure remains available.
- Validated the corrections offline against all four reference ROMs. Running-engine correlation is pending. The update changes logging only. No ECU reflash is needed.

## 0.8.0-alpha.29

- Added Gen 1 support for the 2007 Mazda 6 MPS from the Netherlands, calibration **L3M7EH000** (full ID `L3M7EH000L3T6061`). The bundled definition includes 342 tuning entries and 600 diagnostic controls. Saving an edited copy applies this ROM's checksum correction automatically.
- Read and verify a complete backup, use engine diagnostics, log or replay 37 parameters, and use Gen 1 flashing and stock recovery. The logger reads sensor scaling and injection timing from the matching ROM. Desired fuel rail pressure, fuel injection amount and ambient air temperature are unavailable on this profile.
- **Offline validation only for L3M7EH000.** A verified original backup from the same ECU is required to write or recover. Do not substitute L3M7EF000 or another Mazda6 calibration. Physical logging, writing and recovery on L3M7EH000 remain untested.

## 0.8.0-alpha.28

- **Review previous fuel-transition edits on L33XEH000, L35HEH000 and L37JEF000.** Older definitions placed APP thresholds 2 and 3 at the addresses of 4 and 5, and Closed Loop Load Limit 2 at Open Loop Load Threshold 3. These are six independent curves. Compare older tunes with your original backup before reuse. SpeedLink does not move existing values. [Upgrade notes](https://github.com/mrphyslaw/SpeedLink/blob/v0.8.0-alpha.28/docs/EDITOR.md#fuel-transition-maps-in-alpha28)
- Bundle all 13 [MazdaSpeedDefs XML files](https://github.com/mrphyslaw/MazdaSpeedDefs/commit/909c769b13b55d142acd9d181c8aa24df1abe9ef) with 11,261 controls, up 631. New coverage includes coil dwell, per-cylinder ignition offsets, engine displacement, injector fuel quantity scaling, trim hysteresis, hot-start fueling, wastegate correction reset, load compensation and additional fan and idle controls. Gen 2 gains alternate and priority pedal maps and idle spark controls.
- Preserve SpeedLink help and unit labels separately from the original XML. Saved threshold panes reopen the same ROM addresses. Known obsolete fuel-transition imports fall back to the bundled copy. Other compatible imports remain active. Choose **Tools → Manage definitions… → Use bundled copy** to switch back.
- Validate all 13 profiles offline against reference ROMs. ECU communication, flashing and recovery procedures are unchanged.

## 0.8.0-alpha.27

- Choose a compatible installed J2534 PassThru device directly in the shared adapter list. SpeedLink remembers the driver and asks you to select a device if it disappears.
- Mongoose-Plus ISO/CAN3 and other third-party J2534 interfaces are experimental for engine diagnostics, backups, logging, and Gen 1 and Gen 2 flashing and recovery. They need a 32-bit J2534 04.04 driver advertising ISO 15765. Physical programming tests remain pending. Openport 2.0 retains its existing support.
- Select just the COM port for vLinker FS. SpeedLink manages its baud rate automatically. OBDLink EX retains its baud setting.
- Update the test SDK and Visual Studio test runner.

## 0.8.0-alpha.26

- The editor shows one table for each confirmed pair of shared thresholds and enrichment curves. Search by either old name or reopen an older workspace. The notice above the values and F1 help explain which entries change together. Numeric axes, scaling and editable ROM bytes are unchanged.
- Gen 2 L3CGEE000 and L3ECEA000 retain direct MAP at the 255 kPa diagnostic ceiling. Derived boost shows a gap and a reason in live logs, recordings and replay until fresh readings return below the ceiling. The same guard covers older one-byte F40B profiles.
- Correct the L3ECEA000 boost source metadata. The Gen 1 MAP calculation and programming behavior are unchanged. These changes were tested offline with synthetic inputs.

## 0.8.0-alpha.25

- Document the logged pulse-width formula for Gen 1 identifier 1410, request 22 14 10, and Gen 2 identifier 036C: pulse_ms = (calibration_byte x Q x 0.5) / Fuel Specific Gravity, then quantized at 0.008 ms.
- Describe the calibration byte as a volume-to-time scale, byte x 0.0005 ms/mm3. Stock values are 103 on L38KEH000 and 113 on L3ECEA000. The factory name is unknown.
- Note that this logged value is the mass-to-time conversion. The commanded DI pulse still uses the pressure-dependent base pulse, short-pulse correction, offset, and limits.

## 0.8.0-alpha.24

- Bundle .NET 10.0.16 and pin SDK 10.0.405. Refresh dependency locks with that coupled SDK and runtime.

## 0.8.0-alpha.23

- Calculate injector duty from the open calibration. The percent is pulse width divided by the crank time, at the current RPM, from Injection Start Phase Maximum to Injection Capacity End Phase Minimum.
- Use that window on the eleven Gen 1 profiles and on Gen 2 L3CGEE000 and L3ECEA000. Pulse width stays its own channel. Gen 2 pulse width is identifier 036C, unsigned 16-bit times 0.008 ms.
- Leave the percent unavailable unless the loaded ROM supplies the window. Logging still requires the current ECU backup.

## 0.8.0-alpha.22

- Add **OBDLink EX (experimental)** to the shared adapter picker for diagnostics, logging, verified backups, and Gen 1 and Gen 2 flashing and recovery.
- Recognize the EX model, hardware revision and firmware through its documented serial commands. Use the installed FTDI driver and reuse SpeedLink's segmented CAN transport, with a temporary 2 Mbps host link.
- Exercise EX initialization, large transfers, logger completion and programming reply handling offline. Physical reliability, logging speed, flashing and recovery on the EX remain pending.
- Document setup and the manufacturer's advisory for some EX Rev 2.7.1 units.

## 0.8.0-alpha.21

- Add the L3ECEA000 stock-ROM logger with 22 channels across 21 native read-only identifiers. Include calculated boost, ambient-air and catalyst temperature.
- Bind the complete ECU identity and matching ROM, with L3ECEA000-specific response buffers, MAP gain/offset and native code guards. No ROM modification or programming session is required for logging.
- Validate identifier lookup, support flags, callback payloads and numeric encoding through 519 checks of the original ROM routines, plus 85 decoder/calculated-channel vectors. Physical ECU query acceptance, sensor accuracy and polling rates remain pending.
- Extend recording, replay, reconnect/error handling and definition-import checks to the new logger. All thirteen editor layouts now have matching logging profiles.
- Apply the existing Gen 2 fuel-feedback workspace migration to L3ECEA000, preserving the original rear-loop controls when restoring older layouts.

## 0.8.0-alpha.20

- Add the complete L3ECEA000 Gen 2 definition: 295 tuning controls, 156 DTC controls, verified backups and mandatory checksum correction on save. Enhanced logging for this ROM remains unavailable.
- Add Gen 2 writing and stock recovery for L3ECEA000/L3CGEE000 through Tactrix and vLinker FS, accessible from Flash & Recovery and Tools. Preserve both boot regions, erase all ten application regions before transfer, check every region CRC and require two complete post-reset readbacks.
- Find verified Gen 2 originals from remembered backup folders and discover interrupted runs without a JSON file picker. Retain support for journals created by the local test builds.
- Validate L3ECEA000 stock writes and cross-adapter recovery after early and late host interruptions. All eight full readbacks matched the original. Physical cold power-cycle recovery, in-vehicle Gen 2 programming and L3CGEE000 hardware qualification remain untested.
- Use the existing FTDI backend for Gen 2 vLinker programming. Measured application transfer was about 96 seconds with vLinker and 75 seconds with Tactrix, excluding full readback time.

## 0.8.0-alpha.19

- Add offline editing and checksum-verified exports for the Mazda CX-7 L37JEF000 ROM. The 892 bundled controls include the new in-gear and neutral idle targets indexed by coolant temperature.
- Add two-pass ROM backup, flashing, and stock recovery for L37JEF000 using a verified original backup from the same ECU. Write and interrupted recovery passed offline with the reference image. Physical CX-7 testing is pending.
- Add 36 stock logger parameters for L37JEF000 with its own MAP calibration from the current ECU backup. Offline checks cover 32 enhanced identifiers and a 28-request all-channel plan when the five verified standard aliases are batched. Physical adapter and logging rate tests are pending.

## 0.8.0-alpha.18

- Show the selected COM port or driver in the shared connection bar. Remember and recheck the adapter selection. Reconnect from Live logging, Read backup, or Diagnostics without switching sections.
- List saved backups and recordings with session details. Open a verified backup directly in the Editor, open its folder, or replay a saved recording.
- Name the comparison source in each map and in change and reset controls. Offer Save copy, Discard, or Cancel when opening another ROM or exiting with unsaved edits.
- Review an interrupted Gen 1 write directly from its result. Verify a saved write with a fresh or existing verified backup, including eligible older writes.
- Wrap logger parameter names, remember whether plots are shown, and add an elapsed-time ruler and Reset zoom to recording playback.
- Replace the README walkthrough with a seven-chapter tour of the current workflow.

## 0.8.0-alpha.17

- Replace eight sidebar destinations with ECU, Editor, Logging and Flash & Recovery across the top. Group diagnostics, reading and saved backups under ECU; live and recorded data under Logging; saved-file integrity information under Editor.
- Share one adapter dropdown and Connect/Disconnect across sections. Preserve connection and document state while navigating, and show active-operation status and Stop outside its original view.
- Hand an idle ordinary session to the existing exclusive programming transport before a flash-related hardware operation. Active operations block the handoff; Gen 1 programming checks and recovery verification remain mandatory.
- Preserve existing navigation shortcuts, custom bindings and map layouts. Update the guides and navigation screenshots. Give the full CI matrix a 75-minute job budget while retaining every individual gate and timeout.

## 0.8.0-alpha.16

- Add the Diagnostics workspace for engine fault-code reading and clearing, MIL/readiness status and available freeze-frame data. Select an adapter and connect/read/disconnect on the same page. Standard diagnostics require no ROM file.
- Retain a durable before-clear report, require explicit confirmation and zero engine speed, send Clear once and automatically rescan. Unknown acknowledgements require reconnecting; permanent codes remain under ECU control.
- Add JSON report export, the assignable Ctrl+8 navigation shortcut and a bundled diagnostics guide. Keep diagnostic clearing separate from the reader/logger command filters and Gen 1 programming workflow.
- Validate reading and acknowledged clearing/rescan with vLinker FS and Tactrix on the L3M6EG000 bench ECU. The missing ABS/DSC module fault remains present on the isolated bench. Gen 2 ECU and Mongoose hardware qualification remain pending.

## 0.8.0-alpha.15

- Add the full L38KEG000 definition for the reported 2007 Canadian Mazdaspeed6, including 889 controls, automatic checksum correction, 38 logging parameters, and Gen 1 writing and recovery with a verified backup from the same ECU.

## 0.8.0-alpha.14

- Default to green for low map values, amber at the midpoint and red for high values in Light and Dark mode. **View → Map cell colors** can reverse the scale and remembers your choice.

## 0.8.0-alpha.13

- Keep the map browser's horizontal position when selecting a map. Long names remain accessible with the scrollbar.
- Show where a map will land when dragging it to a workspace edge. Docked and detached maps snap without shifting other panes.
- Add assignable keyboard shortcuts for map actions, workspace tabs and navigation under **Tools → Keyboard shortcuts**.
- Fit named row labels when a table opens. Drag the divider beside **Value** to resize the labels while keeping text and cells the same size.

## 0.8.0-alpha.12

- Open maps at a readable size that shows the whole table when the workspace has room. Preserve pinned pane positions while browsing and keep the value row visible in short curves.
- Dock a detached map by dragging its title bar to any highlighted editor edge.
- Bundle .NET 10.0.15 and pin SDK 10.0.404. Update the SDK setup action and xUnit test adapter.

## 0.8.0-alpha.11

- Use a compact menu bar and a single-row map header. The **Map** menu follows the focused pane for view, zoom, comparison, help and editing tools. Right-click a map title for the same controls, including in detached windows.
- Create a workspace with the **+** after the last tab. Right-click a tab to rename or delete its layout. Pin and unpin each pane independently.
- Blend the map palette with finer gradients in both themes. Choose **Map → Cell display → Compact rows** for denser tables, or **Table only** for a compact breakpoint and value list on long curves.

## 0.8.0-alpha.10

- Shade map cells from rose through gold to mint in Light mode and from plum through amber to green in Dark mode.
- Highlight the selection and its axis headers in blue. An amber outline marks values that differ from the comparison baseline.

## 0.8.0-alpha.9

- Open new maps in Table only and use **Graph** or F4 to switch views. Saved layouts and long MAF curve layouts are preserved.
- Free up grid space with a collapsible **Edit tools** row and a right-click menu for value adjustments and interpolation. Use **Pinned** and **Close other maps** to manage open panes.
- Choose System, Light, or Dark from **View → Appearance**. The map grid, axes, and plot labels adapt to the chosen theme.
- Browse nested definition categories with icons for settings, curves, and surfaces.

## 0.8.0-alpha.8

- Reconnect to a vLinker FS that stayed at its faster USB serial speed after a failed session. SpeedLink tries the selected baud first and checks its known adapter rates before sending any ECU request.

## 0.8.0-alpha.7

- Drag a map using its full header area, including the empty space before the buttons. Header buttons keep their individual actions.
- Update all ten bundled Mazda definitions with separate primary wideband and rear O2 fuel-feedback gain and response-period curves. Include the new primary wideband curves for L3CGEE000 and retain SpeedLink's map help, units and BCS labels.
- Restore saved fuel-feedback panes at their original ROM addresses after the map renames. Gen 2 layouts that used the former generic names reopen the rear O2 controls.

## 0.8.0-alpha.6

- Browse maps in one reusable pane. Pin the maps you want to keep beside it or undock them into separate windows.
- Create, rename and switch between workspace tabs. Each calibration remembers its tabs, pins, pane sizes and positions. Tabs share the open ROM, edits, undo history and Save copy.
- Keep invalid pending input visible when changing maps or tabs. Existing saved panes are pinned on upgrade so they stay open.

## 0.8.0-alpha.5

- Add a boost-pressure mode walkthrough to the tuning guide. It covers the mode switch, absolute-pressure targets, base wastegate duty, the correction curve and a worked timing example for L3M6EG000. Open it from **Map info** or **Help → Tuning guide**, including offline.
- Add **Verify last write…** to Flash & Recover. Compare a fresh verified backup from the same ECU with the intended image after an acknowledged reset.
- Label the three Gen 2 L3CGEE000 part-throttle fuel targets in lambda. Add six MAP scaling controls with automatic native checksum correction and a program signature guard on export.

## 0.8.0-alpha.4

- Use **Engine load** and **Boost pressure** for BCS Correction Mode across all ten bundled ROMs. Update L3M6EG000 Map info and the tuning guide to match. Both choices retain their existing ECU mode values.

## 0.8.0-alpha.3

- Clarify boost-solenoid correction, protective fuel cut and rev-limiter help across all ten bundled ROM definitions.
- Link selected Map info popups to the relevant tuning guide sections. The guide explains how base duty and both correction stages fit together, with signed duty and pressure examples.
- Refresh editor, logger, adapter, crash recovery and validation documentation to match the current app and bench coverage.

## 0.8.0-alpha.2

- Add **Flash & Recover** below Connection and a shortcut after a verified Gen 1 backup.
- Find the original backup by VIN or chassis ID and calibration for a normal write. Remember backup locations across versions and match recovery backups to the exact interrupted journal.
- Show saved interrupted runs by date and calibration and accept older run folders. **Check ECU state** distinguishes normal, recovery and unconfirmed replies and finds the matching backup when recovery mode is confirmed. Recheck boot mode before erase.
- Offer two, one or zero full readbacks for normal writes. Skipped readbacks produce an explicitly unverified result. Recovery still requires two.

## 0.8.0-alpha.1

- Add **Tools → Gen 1 flashing and recovery…** for every bundled Gen 1 ROM layout. Verify the original backup, target image, connected ECU identity, supply and retained boot before a normal write.
- Restore the original stock image after an interrupted write using the same ECU's verified backup and the failed run journal. Check the retained boot server and require two full readbacks after reset.
- Add built-in and repository flashing and recovery guides. Gen 2 flashing is planned for an upcoming release. Gen 2 reading, editing and logging retain their existing scope.
- Add experimental Gen 1 flashing and recovery for Mongoose-Plus ISO/CAN3 through its installed J2534 04.04 driver. Physical programming qualification is pending.

## 0.7.0-alpha.9

- Make **View recording…** open the session just saved. Keep the last saved recording available after live-only logging, recover cleanly if a file was moved, and disable the shortcut while a recording is still being written.
- Include the final durably saved block in stopped-read progress, even when its display callback is still queued. Ignore callbacks from previous operations and keep partial reads clearly unverified.
- Reuse live chart views and draw frozen vector paths instead of rebuilding their controls on every update. Avoid repeated grid notifications for unchanged values. The same 33-channel, six-chart stress workload allocated about 67% fewer bytes per update on the test host; polling and recording remain independent of redraws.
- Add required regressions for recording shortcuts across all ten profiles, cancellation/display races, bounded chart histories and selection changes, flat values and missing-data gaps. All 559 core tests and the ten-profile ROM-save integrity matrix passed, alongside desktop and read-only bench checks through both supported adapters.
- Keep ECU programming disabled. Physical sensor accuracy and running-engine sampling behavior remain pending validation.

## 0.7.0-alpha.8

- Default to **Polling → Max**, with no artificial scan-rate wait. Optional numeric limits remain available for lower bus traffic or recording volume; older settings migrate to Max while retaining channel, unit, plot and recording choices.
- Finish vLinker logger receives after a complete, exact-length, matching reply, then consume the prompt and verify adapter synchronization. Preserve response timeouts and never repeat an uncertain ECU request. Verified standard read batches reduce requests on nine Gen 1 layouts without changing payload precision; Gen 2 retains its independent identifier path.
- Separate display updates from polling and recording. Expire stale screen values during stalled receives and capture each frame's UTC/elapsed timestamps together so recorded clocks stay consistent.
- Validate both wired adapters on one L3M6EG000 bench ECU with more than 25,000 read-only requests combined, mixed workloads, recording off/on, sustained all-parameter recording and repeated desktop sessions. Both achieved about 50 single-parameter polls/s or 1.85 complete all-33-parameter scans/s. Physical sensor accuracy and running-engine rates remain pending; see the logger performance guide.
- Fix Start logging staying disabled after Stop. Normal Stop completes the current exchange and recording, preserves a healthy connection and ROM/parameter choices, and allows another Start without reconnecting. Each start uses fresh polling state and a separate recording.
- Recheck ECU identity before each logging session. Keep explicit reconnect requirements after transport errors, identity changes and before switching between ROM-reading and logging sessions. Failed or uncertain requests are never retried automatically.
- Exercise three consecutive Start/Stop cycles, immediate cancellation, distinct replayable recordings, retained choices and failure cleanup across every supported logger profile. Add a separately gated read-only real-ECU logger test path; ECU programming remains disabled.

## 0.7.0-alpha.7

- Add the verified L3M6EG000 / L3M6EG000L3T60A1 stock layout: 263 tuning tables and 600 diagnostic controls. Include tuner-focused help, units and named code states. Unknown compatible ROMs remain readable without a definition.
- Apply mandatory checksum correction and verification on every L3M6EG000 editor export. The native program sum covers 0x3F000 through 0xFFFFF; correction uses reserved padding at 0xFFFF4 and preserves live instructions at the range start.
- Exclude only the established per-ECU identification record from this profile's boot fingerprint. Exports preserve that record byte-for-byte; the remaining boot bytes, calibration identity, program signature and checksum-layout checks remain enforced. Existing calibration-ID matching is unchanged.
- Add a 33-parameter stock logger using 30 sequential requests, with native encoder and identifier-copy checks plus 247 synthetic conversion vectors. Five unverified/unoffered baseline parameters remain unavailable, including a neutral bit that this stock status encoder does not populate. Real-ECU logging acceptance, physical values and rates remain pending.
- Extend the editor, import, layout, navigation, map-window, recovery and save-integrity checks to the tenth ROM. A reference-ROM audit covers all 863 controls, 21,389 logical cells, localized edits, undo and checksum-verified exports. ECU programming remains disabled.

## 0.7.0-alpha.6

- Recognize supported short chassis-number replies, including space/null padding, instead of rejecting them as invalid 17-character VINs. Show **Chassis ID** in Connection and retain the chassis number separately in local backup metadata.
- Preserve standard VIN validation and reject malformed identifiers. Recheck VIN/chassis identity and calibration before starting a backup; changing any of them still stops before read-session access. Unknown compatible ROMs remain dumpable without borrowing another profile's logger or editor definitions.
- Redact chassis identifiers from support exports, including logged text and hexadecimal forms. Keep factory security diagnostics and omit ROM payloads.
- Add offline identification, adapter-response, backup, logger-binding and privacy regressions, plus chassis-based Gen 1/Gen 2 desktop backup checks. A real bench ECU successfully identified and reported stopped-engine RPM through both supported adapters using the patched reader. This does not establish ROM-dump, logging or flashing compatibility for its calibration. ECU programming remains disabled.

## 0.7.0-alpha.5

- Center vertical axis titles beside the visible data rows, including short tables with empty space below them. Center horizontal titles over the visible data columns, excluding row headers, scrollbars and unused space.
- Keep titles aligned after switching maps, scrolling, zooming, resizing and detaching windows. Use the arranged cell geometry so pixel rounding and partially visible edge cells are handled correctly. Full titles remain available on hover.
- Add required alignment checks for all 7,522 bundled maps and controls across nine ROM profiles at two window sizes, plus 2,216 table-shape/view/zoom combinations and independent pane checks. Retain editing, map-window and mandatory save-integrity regressions.
- Update the editor guide, About and screenshot gallery. ECU programming remains disabled.

## 0.7.0-alpha.4

- Keep File, Edit, View, Tools and Help available in every workspace. Open a ROM or recording from File, find definition management in Tools, and use Help for guides, support export, crash reports and About.
- Show sidebar icons with workspace names by default. The sidebar button and View menu toggle the same compact mode, with descriptive tooltips and saved preferences. Existing navigation choices remain respected.
- Reuse the editor's commands and mandatory integrity checks from the application menus. Preserve ROM edits while changing workspaces, and disable commands whose required ROM or map is unavailable.
- Keep compact tables readable at narrow window sizes by using their measured cell minimums instead of requiring unnecessary horizontal scrolling.
- Add required nine-profile application-navigation checks for menu visibility, keyboard use, command states, Undo/Redo, saved preferences and edit preservation. Refresh the guides and screenshots. ECU programming remains disabled.

## 0.7.0-alpha.3

- Resize any map from its own edges or corners without moving or resizing the other maps. A lone map can fill unused space beside it. Manual resizing and title dragging allow overlapping panes; the active map comes to the front, and choosing a covered map in the browser reveals it.
- Preserve each pane's position and size when opening or closing other maps, docking back, resizing the workspace and reopening the same calibration. Scroll to reach panes in a smaller workspace. Tile and stack commands restore automatic arrangement. Native detachable windows remain available by dragging a title outside the workspace or choosing Undock.
- Add required nine-profile desktop checks for independent resizing, overlap, movement, pointer hit testing, cancellation, mixed scalar/table layouts and saved geometry. Keep readable text minimums, shared edits and mandatory ROM-save integrity unchanged.

## 0.7.0-alpha.2

- Handle unsupported, unknown, incomplete and invalid ROM files as recoverable editor errors. Keep the current ROM, unsaved edits, undo history and docked/detached maps intact after rejection; supported files can still be opened afterward. Program-layout and checksum protections remain enforced.
- Show single values and named states in small cards that wrap across the workspace, normally about 300 pixels wide. Use standard-size text and number fields, one baseline row, compact window commands, and Apply/Cancel only while typing. Keep full help behind the information button. Card widths, heights and popout sizes remain resizable and restorable.
- Label boost correction modes as Engine load and Boost pressure, with help explaining the target-versus-actual difference. Stored mode values are unchanged.
- Require nine-profile desktop regressions for file rejection and recovery, five simultaneous cards at two window sizes, browser-driven wrapping, width/height resizing, saved-size restoration, full help access, invalid input and shared edits. Retain all-profile save-integrity and existing editor regression checks.

## 0.7.0-alpha.1

- Open several maps together in resizable panes, with independent native Windows popouts. Expand and restore a map without closing other views. Each pane keeps its own graph, baseline, selection and text zoom over one shared ROM and undo history.
- Auto fit changes cell spacing without shrinking text. Measured displayed values set the minimum width; small windows scroll instead of clipping values. Deliberate text zoom is bounded to 85–150%. Compact maps and long MAF curves retain their specialized editors.
- Restore map layouts, split proportions, window bounds, selections, scrolling and graph views separately for each calibration when its ROM is opened. Pending invalid input blocks saving and closing its view; another pane cannot erase it.
- Add required nine-profile map-window desktop checks and Core readability/persistence cases. Retain all existing editor, logger, backup, integrity and standalone release checks. Update the editor guide and screenshots. ECU programming remains disabled.

## 0.6.0-alpha.6

- Keep floating map panels inside the Editor workspace and hide an empty floating graph until a graphable map is selected. Handle file permission errors without terminating the editor.
- Remember logger channels, units and plots separately for each ROM profile, including Gen 2 choices and changes made without starting a recording. Restore choices on launch without trusting an old ECU/ROM binding.
- Validate display settings before logging starts so invalid AFR input leaves the connection available. Explain the reconnect required after a ROM read with a direct Connection action.
- Refresh stopped chart statuses immediately. During a partial scan, retain fresh last-known values with an explicit pending age; clear expired or rejected data without changing recording or calculation freshness rules.
- Restore the prior recording and usable status if a replacement cannot be opened. Correct Gen 2 replay default-selection checks while retaining the six-plot limit.
- Correct diagnostic rotation byte accounting so full-size Windows logs export reliably. Developer reports use the current build identity and preserve primary results if support export fails.
- Add synthetic desktop lifecycle regressions for all nine profiles and full-size diagnostic export/failure checks to the required release workflow. ECU programming remains disabled; real ECU acceptance remains pending.

## 0.6.0-alpha.5

- Show the map browser whenever a ROM opens, including after restoring a hidden layout. Keep a visible Maps button and a clear map-selection prompt when no table is selected.
- Cover saved hidden layouts, closing the final map tab, and restoring minimized floating browsers in desktop regression checks for every supported ROM.

## 0.6.0-alpha.4

- Correct release source packaging to archive the complete repository from its root, including definitions, documentation and build resources.
- Verify every archive path and file against the exact source commit's Git blob hashes before release packaging can complete.
- Includes all alpha.3 crash reporting, CI evidence, automated releases and reviewed-maintenance improvements. Its source archive supersedes the incomplete dotnet-only archive in alpha.3.

## 0.6.0-alpha.3

- Capture unexpected application errors locally, offer reports on restart and export a crash support ZIP. Keep existing drafts and backups intact; no automatic uploads or memory/ROM dumps.
- Retain synthetic CI reports and screenshots for 14 days, bound check duration and cancel superseded branch runs.
- Build, test and publish the same standalone EXE through GitHub, with matching source, SHA-256 checksums, release identity and build provenance. Windows code signing remains pending.
- Propose weekly NuGet and pinned-action PRs, plus tested coupled SDK/runtime patches for review. No automatic merge or release.
- ECU programming remains disabled. No new physical adapter or real ECU acceptance is claimed.

## 0.6.0-alpha.2

- Rebuild the standalone EXE with the .NET 10.0.14 security update and SDK
  10.0.403. Refresh dependency locks with the pinned SDK.
- Pin the bundled runtime explicitly and require its exact version in the
  standalone startup check. Keep the Windows x86 build and installed-driver paths.
- Show the running .NET version in About. Replace the EXE to receive this update;
  preserve the existing `data` folder.
- Require automatic checksum correction and verification on every editor export,
  with no opt-out. Enforce prepared-byte and durable-readback integrity checks.
  Gen 2 native code validation rejects invalid code without guessed repair.
- Document the checksum requirements for contributors and require save tests for
  every supported ROM, including repeated edits, no-edit saves, and invalid input.
- ROM definitions, read/logging protocols and integrity policies are unchanged.
  ECU programming remains disabled; real ECU validation remains pending.

## 0.6.0-alpha.1

- Add experimental Gen 2 application reading, automatic known-family selection
  and an explicit protocol choice for compatible unknown Gen 2 ROMs.
- Add L3CGEE000 editing with 442 controls and mandatory native code/marker
  validation on save, without arbitrary code repair.
- Add a 20-parameter L3CGEE000 stock-ROM logger with exact reply checks,
  calibration binding and explicit unavailable channels.
- Record the read protocol in verified backup manifests and support diagnostics.
- Publish diagnostic storage failure state before flush callers resume.
- Update bundled Help, README, About and the Gen 2 validation guide.
- Native/offline and desktop checked; real ECU acceptance and logging values/rates
  remain pending. Production ECU programming stays disabled.

## v0.5.5-alpha.5 — logger calibration matching

- Recognize known complete ECU calibration identities as well as short software
  IDs, including L3P4EM000L3T6051. Fix the false ROM mismatch when loading a
  matching ECU backup for logging. The ROM filename does not affect matching.
- Keep unknown build suffixes, different profiles and ambiguous IDs rejected.
  Show the selected ROM profile and reported ECU calibration when they differ.
- Add full-identity regression checks across all eight profiles and exercise
  complete IDs in the desktop logger checks. Logger parameters and ROM editing
  definitions are unchanged; live ECU logging validation remains pending.

## v0.5.5-alpha.4 — L3P4EM000 editor and logger

- Add the 2006 Australian Mazda 6 MPS L3P4EM000 stock-ROM definition: 895 maps
  and controls, ROM identity/boot/program checks and mandatory checksum correction
  on export. Existing definitions remain available.
- Add 35 stock logger parameters with matching ROM code guards, MAP calibration
  bindings and 277 native-derived vectors. Three unavailable baseline parameters
  are excluded. Live ECU logging and rate validation remain pending.
- Extend the editor/logger/import checks and coverage checklist to eight profiles.

## v0.5.5-alpha.3 — backup progress

- Show prominent backup progress on Connection, including the current pass,
  bytes read, overall percentage, elapsed time and estimated time remaining.
- Estimate from measured transfer speed across both passes. Keep verification
  below 100% until the backup and its completion records have been saved.
- Retain the last progress on Stop or failure, clearly marked not verified.

## v0.5.5-alpha.2 — J2534 receive compatibility

- Preserve validated messages returned with timeout-like J2534 statuses instead
  of treating every such return as empty. Keep fatal errors and malformed replies
  fatal, bounded response waits and no automatic request resends.
- Use the complete reported ISO15765 message length and record inconsistent
  extra-data indexes rather than truncating the diagnostic reply.
- Include returned-message counts, timeout-with-data counts and native-call
  timings in support diagnostics. Mongoose hardware validation remains pending.

## v0.5.5-alpha.1 — diagnostic reports

- Capture persistent, bounded diagnostics before the adapter opens: setup,
  requests, timing, errors, J2534 receive statistics and factory seed/key access.
- Export a support ZIP with a readable preview and session picker, including
  failed sessions after restarting. Personal information is redacted; ROM bytes
  stay in backups. Keep backup journals unchanged and export a sanitized copy.
- Add a reporting guide in Help and a guided GitHub problem-report form.
- Retain read-only ECU access, existing deadlines and no automatic resends.

## v0.5.4-alpha.10 — updated user guides

- Reorganize the editor guide around first edits, single values, small tables,
  long MAF curves, selections, comparisons, layout and checksum-verified exports.
- Explain preview resizing, Fit map versus Fit view, Map info and shortcuts.
- Align the included Getting started and Logger help with workspace navigation.
- Refresh the documentation index, editor overview, About text and release status.
- Retain the existing editor, definitions and ECU-access behavior.

## v0.5.4-alpha.9 — single values and resizable previews

- Replace the one-cell grid with a dedicated value editor: units, explanation,
  baseline and change together, with Apply/Enter, Cancel/Escape, reset and Undo/Redo.
- Preserve full stored precision, reject invalid or unencodable values inline,
  retain invalid drafts, and commit valid drafts before saving or switching maps.
- Use the same focused layout for single-state selectors. Size small grids and
  multi-state controls to their contents, and improve short-curve preview labels.
- Make the right-hand table/preview divider draggable. Remember its width across
  launches and docking; Fit map restores the automatic compact preview.
- Retain complete 16×16 fitting, long MAF editing and mandatory checksum correction.
- Update the editor guide and screenshots. Definitions and ECU access are unchanged.

## v0.5.3-alpha.1 — table preview

- Keep a compact 3D preview at the upper-right of the map grid, using the same
  right-hand graph position and controls as the MAF editor.
- Retain the full table height and fit a complete 16×16 grid at both tested
  logical window sizes while the preview remains visible.
- Add Table with 3D preview to View and make it the Fit map view for surfaces.
  Popping the graph out and docking it restores the compact preview.
- Use an intake-cam VVT map with clear changes in height for 3D screenshots.
- Prevent scrollbars from keeping one another visible when fitting a table
  after opening or resizing on a narrow desktop.

## v0.5.2-alpha.1 — compact editor

- Collapse app navigation to icons and reduce the editor's top and bottom bars.
- Add Fit map, a resizable/hideable/floating map browser, floating graph and
  separate map-information window. Remember panel sizes, views and positions.
- Fit a full 16×16 table and both axes without scrolling at 1024×700 and
  1280×720 logical window sizes using Fit map with compact navigation.
- Display long MAF curves as breakpoint/value rows beside a curve with zoom,
  pan and linked point selection. Keep static breakpoints read-only.
- Keep full precision during cell editing and clipboard operations; support
  long-curve value-column paste and validated breakpoint/value paste.
- Fit the 3D surface to wide and tall panes. Preserve mandatory checksum saves.

## v0.5.1-alpha.1 — definition import

- Import editor XML and logger JSON updates through the Definitions window.
- Keep imported copies in `data/definitions`, with explicit replacement review,
  version/source details, bundled fallback and retained previous imports.
- Preserve open ROM edits during imports; apply updates when a ROM is next loaded.
- Reject unsupported layouts, protected storage, unrecognized logger requests
  and invalid files while retaining mandatory checksum verification on exports.

## v0.5.0-alpha.1 — Workbench UI

- Added a single-window workspace with vertical navigation and graphite/amber styling.
- Embedded the ROM editor and recording viewer; switching workspaces retains edits.
- Added Focused mode, four grid/graph layouts, collapsible map details and a changed-maps drawer.
- Added up to six live logger plots sharing a 30-second time axis and remembered plot selections.
- Editor saves always correct and verify the checksum; removed the checksum opt-out from the UI and save API.
- Added seven-profile Workbench UI checks and checksum-repair regression tests.
- ECU access remains read-only; real Mazda ECU validation remains pending.

## v0.4.0-alpha.1 — offline ROM editor

- Added definition-driven editing for all seven existing tuning ROM profiles.
- Added searchable categories, naturally ordered related maps, map tabs, resizable
  panes, tuner help, a heat-map grid, 2D curves and rotatable/zoomable 3D surfaces.
- Added named switches and individual DTC bits with preservation of shared bytes.
- Added original/last-save/compatible-ROM comparison, changed-map filtering,
  selection arithmetic, spreadsheet clipboard, physical-axis interpolation,
  byte-exact undo/redo and reset to baseline.
- Saves create a new verified file, with checksum correction and original
  preservation. ECU programming remains disabled. No ROMs are bundled.
- Reject other program modifications with masked program-area signatures; retain
  unknown-ROM reading. Added synthetic editor desktop checks to CI.

## v0.3.0-alpha.2 — 2026-10-19

- Add a saved-log viewer with up to six synchronized plots, cursor inspection and zoom.
- Preserve recorded units, missing-data gaps and narrow peaks/dips during plot reduction.
- Show sample ages and unavailable counts; refuse stale cursor values.
- Read complete rows from an interrupted CSV tail without modifying the recording.
- Retain partial logger frames on cancellation even without a progress callback.
- Add replay parsing, malformed-data, timestamp, gap/spike and seven-profile round-trip tests.
- Document stock logger request scheduling and timing limits.
- Add developer-only physical logger fixtures; real-ECU logging validation remains pending.

## v0.3.0-alpha.1 — 2026-10-19

- Add stock-ROM logging for all seven defined Mazdaspeed/MPS ROMs: 35–38 channels over 31–34 identifiers per profile.
- Check each ROM's native encoder paths, calibration locations and available identifiers; exclude unverified channels rather than copying addresses.
- Select profiles automatically from a matching current ECU backup and calibration identity; clear calibration when switching profiles.
- Add parameter selection, display units, measured host sample rates and a rolling chart.
- Save CSV with per-channel timestamps/status, raw replies and recording metadata.
- Bind MAP calibration from a matching ECU backup and check live calibration identity.
- Keep unsupported readings unavailable and stop on transport failures without retries.
- Add 2,030 native-derived vectors, 146 offline C# tests and recording/fault desktop workflows for all seven profiles.
- Real-ECU logger readings and performance remain pending validation.

## v0.2.0-alpha.2 — 2026-10-19

- Add Tactrix Openport 2.0 ROM reading through J2534 alongside vLinker FS.
- Publish a self-contained Windows x86 EXE with 95 offline tests and isolated adapter qualification.
