# Alpha validation scope

## OBDLink EX automatic baud — 0.8.0-alpha.31

- Offline tests cover startup probe order at 115200, 2000000 and 500000,
  recovery from an adapter left at 500000, a successful 2 Mbps switch,
  fallback to 500000 when the 2 Mbps switch fails, and restore to 115200
  on a clean close. Identity checks for `OBDLink EX rX.Y` / `rX.Y.Z` and
  STN2230/2231/2232 firmware are unchanged.
- Physical OBDLink EX testing is still unverified. Real EX logging rates,
  verified reads, and programming reliability have yet to be measured.

## Mazda 6 fuel logging — 0.8.0-alpha.30

- Tested L3M6EG000, L3M7EF000, L3M7EH000 and L3P4EM000 separately with
  synthetic inputs to their original cylinder selection, fuel conversion,
  diagnostic encoder and identifier lookup routines. Each profile returned
  five counts for 40 mg. Its duration routine produced 2.784 ms.
- Swept 0–200 mg in 1 mg steps on each cylinder of each ROM (3,216 cases).
  The largest observed difference between the estimate and the internal
  calculation was 0.281 ms rounded up. This describes quantization in the
  offline test only. It does not establish injector accuracy.
- Checked 78 additional cases per ROM with altered scale and specific gravity.
  Compared the separate mass and duration signals on L38KEH000 across 201
  inputs. The updated catalog has 513 channels across 14 profiles and
  3,641 decoder and calculation vectors.
- Physical fuel measurements remain unverified. The corrected estimates
  supersede earlier pulse width and injector duty results for these four ROMs.

## Mazda 6 MPS L3M7EH000 — 0.8.0-alpha.29

- The 14 bundled XML files match [MazdaSpeedDefs `7e83ab9`](https://github.com/mrphyslaw/MazdaSpeedDefs/commit/7e83ab909ea3eb55553eb998d7281c2e58df8c02) byte for byte.
  The SpeedLink editor audit compared 356,829 logical cells across 12,203
  controls against independently decoded private reference images. L3M7EH000
  accounted for 23,839 cells and 942 controls. The checks covered edit
  boundaries, undo, unchanged exports, checksum correction and preservation
  of the source files.
- The upstream RomRaider audit covered all 16 upstream definitions. It passed
  30,097 saves, 13,442 automatic corrections and 72 disk round trips. All 16
  validation-only replacements failed as expected. L3M7EH000 passed 2,034
  save cases, including 16 automatic corrections and four disk round trips.
- L3M7EH000 uses its own identity and program fingerprint. Its checksum
  starts at `0x048000`, which also holds the correction word. The retained
  loader matches the supported L3M6EG000 executable outside the build
  identifiers and vehicle record. Boot recognition excludes only the
  128-byte identification record at `0x7080`. Preflight still compares all
  32 KiB of retained bytes with the verified backup from the same ECU.
- With a private reference image and a simulated ECU, SpeedLink verified two
  backup passes, bound the logger, wrote an edited image, simulated a lost
  transfer reply, rejected an unrelated backup and recovered the original
  image. Both recovery readbacks matched all 1,048,576 bytes.
- The logger exposes 33 queried and four calculated channels. Checks covered
  217 independent numeric comparisons, all 325 permitted Mode 01 batch
  orders and subsets, and 279 test vectors. The standalone app recognized
  14 editor and logger profiles and included L3M7EH000 among 12 Gen 1 targets.
- Local checks passed all 792 .NET tests, including 93 baseline regressions
  and the mandatory save checks for all 14 layouts.
  All 40 Node.js automation tests passed. Desktop tests covered editing, definition import,
  navigation, layout, map windows, reliability, the workbench and three
  logger scenarios. The standalone diagnostic and Gen 1 programming checks
  used simulated replies.

**Offline only.** Live signal accuracy, adapter behavior, flashing and
recovery have yet to be tested on a physical L3M7EH000 ECU.

## MazdaSpeedDefs update — 0.8.0-alpha.28

- All 13 bundled XML files match MazdaSpeedDefs commit `909c769`. The
  independent SpeedLink reference-ROM audit compared 332,990 logical cells
  across 11,261 controls. It checked edit boundaries, exact undo, unchanged
  exports, checksum repair and original-file preservation.
- The RomRaider audit covered 24,053 saves, 10,092 automatic corrections
  and 60 disk round trips. All 13 validation-only replacements failed as
  expected. Both Gen 2 program fingerprints were recomputed for the expanded
  editable ranges after reproducing the earlier fingerprints.
- Regression coverage includes the six independent Gen 1 transition curves,
  legacy imports and saved layouts, and the two shared Gen 2 enrichment pairs.
  These were offline tests. No ECU was programmed for this release.

## J2534 adapter selection — 0.8.0-alpha.27

- Offline tests cover both registry views, 32-bit driver filtering, ISO 15765, duplicate entries, proxy labels and missing drivers before programming.
- Desktop checks exercise one shared device list, refresh and reselection, experimental indicators, serial controls and Gen 2 adapter handoff.
- These tests do not establish physical compatibility for Mongoose or other third-party J2534 interfaces.

## Shared maps and Gen 2 boost — 0.8.0-alpha.26

- Synthetic editor checks cover all 13 ROM layouts. Both views show the other name for shared numeric ranges. The four affected Mazdaspeed3 definitions cover ten pairs and 156 cells.
- With barometric pressure at 97 kPa, the offline logger recorded 157 kPa boost at 254 kPa MAP. At 255 kPa MAP the direct sample remained available, with a blank boost value, blank sample time and a saturation status. Tests cover recovery, vacuum and breaks in the live trace.
- Physical sensor accuracy and on-vehicle sample rates remain unverified.

## Logged pulse-width description — 0.8.0-alpha.25

- Logger help and coverage text now state the recovered mass-to-time formula and the calibration-byte scale.
- Decode scale remains unsigned 16-bit times 0.008 ms. No new physical ECU measurement is claimed.

## .NET runtime 10.0.16 — 0.8.0-alpha.24

- SDK 10.0.405 and bundled runtime 10.0.16 are pinned together. Dependency locks
  are refreshed with that SDK; locked restore stays enabled.
- The standalone startup report must show the pinned runtime in a 32-bit process.
  About also displays the actual running runtime.
- This is a self-contained runtime rebuild. Installing a system runtime does not
  patch an older SpeedLink EXE. Keep the existing data folder when replacing it.
- No new physical adapter or ECU result is claimed.

## Mazda CX-7 L37JEF000 · 0.8.0-alpha.19

- The supplied CX-7 image matched the full calibration identity, boot fingerprint,
  and native checksum layout. The editor audit checked 25,729 cells and switch
  bits across 892 controls, including both new idle target maps.
- The audit verified that no-edit exports reproduce the original bytes, edits
  stay within the selected control, and saves correct and verify the checksum.
  The original file stayed intact. This coverage is offline.
- Offline replay verified application identity and RPM replies. The original ROM
  read handler returned two byte-identical 1 MiB captures over 530 requests.
  Startup replay selected the application for a complete image and the retained
  boot server for an incomplete image.
- The programming handler matched the checked L35HEH000 handler byte for byte.
  The L37JEF000 replay returned its positive download acknowledgement
  `0x0FF9` and accepted 256 blocks of 3,968 bytes from `0x008000` through
  `0x0FFFFF`. Writing retained the original first 32 KiB.
- The original startup routine selected recovery after an interrupted write with
  one acknowledged block. The original loader reproduced the entire stock image
  and the next startup selected the application. Both SpeedLink readbacks matched
  in the simulated workflow. Physical CX-7 backup, write and recovery testing is pending.
- Offline logger validation checked the original ROM's 36 parameters across 32
  enhanced identifiers. The audit produced 284 native decode and calculation
  vectors, 224 independent numeric checks, and 325 legal Mode 01 alias orders and
  subsets. Batching the five verified aliases gives 28 requests per all-channel
  scan. The profile uses its own MAP calibration from the current ECU backup.
  Desired fuel rail pressure and ambient air temperature are unavailable.
  Physical CX-7 adapter acceptance, sensor accuracy, and rates are pending.
  [Logger coverage](../definitions/logging/All_ROM_Coverage.md)

## Workflow usability · 0.8.0-alpha.18

- Simulated desktop workflows cover adapter selection and reconnect, backup browsing and opening, per-map comparisons, and the Save copy, Discard, and Cancel paths. ROM-save integrity remains required for all eleven profiles.
- Logger checks exercise recording, restarting, connection failure, and ECU identity changes across the supported profiles. Replay checks cover the recording library, elapsed-time ruler, and zoom reset.
- Gen 1 standalone checks cover opening recovery from an interrupted result and selecting an earlier acknowledged write for verification. Verification still requires a matching backup captured after the selected write. These checks use simulated ECUs.

## Four-section navigation · 0.8.0-alpha.17

- Four top-level sections group the existing eight logical views. Existing shortcut identifiers and per-ROM map layouts are preserved. The obsolete sidebar-collapse preference no longer affects app navigation.
- Required UI checks exercise the shared Connect/Disconnect/settings controls, unchanged transport and identity across all views, section-view memory, both themes and the minimum window size.
- Synthetic programming handoff checks require one completed ordinary-session disposal before reuse, and reject handoff while another operation is active. The existing Gen 1 programming/recovery protocol checks remain unchanged. No new physical flashing claim is made.
- Actual synthetic logger requests continue while moving through Editor and Diagnostics. Shared status/Stop remain visible and competing diagnostic controls remain disabled.
- Full regression and all eleven mandatory save-integrity profiles remain required. Every-map opening/axis and editor acceptance gates are retained. The whole-job CI limit is 75 minutes to accommodate the full matrix; individual test timeouts are unchanged.

## Engine diagnostics · 0.8.0-alpha.16

- vLinker FS and Tactrix both read stored/pending codes, MIL/readiness and ten
  available frame-0 parameters from the L3M6EG000 isolated bench ECU.
- Both adapters received a positive Clear acknowledgement and completed a
  rescan. The U0121 missing ABS/DSC fault was still reported on the isolated
  bench. These checks establish acknowledged clearing, not resolution of that
  active communication fault. Durable before/after diagnostic reports were retained.
- The bench ECU rejects Mode 0A with NRC 11. Unsupported permanent-code service
  is displayed explicitly. Synthetic tests verify that permanent codes survive
  a normal clear, and that missing acknowledgements remain unknown without retry.
- Desktop checks cover no-ROM operation, operation locking, report export,
  minimum-window layout, Light/Dark rendering, the assignable shortcut and
  reconnect handling after an unknown clear outcome.
- The real Diagnostics Connect/read/disconnect buttons are exercised with an
  injected synthetic adapter. They share the existing adapter settings and
  connection workflow and keep Diagnostics selected throughout the operation.
- Gen 2 ECU diagnostics and Mongoose physical diagnostics remain unqualified.
  This feature addresses the engine ECU; it does not scan ABS, airbags or other modules.

## L38KEG000 support · 0.8.0-alpha.15

- The supplied 1 MiB image matches the complete L38KEG000 identity. Its native
  checksum and program region match the established L38KEH000 implementation.
- The full upstream definition contains 889 controls. The new profile participates
  in the mandatory checksum-save, logger, flash/recovery and desktop matrices.
- The editor audit against the supplied image decoded all 25,613 values and
  checked every control's storage, edit/undo behavior and checksum-corrected
  exports. The original file remained unchanged.
- All 660 core tests and 88 baseline regression cases passed locally, including
  mandatory ROM-save integrity checks for all eleven supported profiles.
- Offline replay against the supplied ROM passed 298 native logging vectors,
  238 independent scalar checks, five standard/enhanced alias cases and both
  retained-loader write/recovery scenarios. The physical ECU was not accessed.

## Map cell color direction · 0.8.0-alpha.14

- Desktop navigation checks verify the lowest and highest values in the map
  grid across all ten bundled editor profiles. They check the default
  green-to-red scale and matching 3D surface colors in Light and Dark mode,
  then reverse the palette, reload the setting and confirm the ROM bytes
  remain identical.

## Map browser, docking and keyboard shortcuts · 0.8.0-alpha.13

- Every bundled table with named rows is checked for fully visible labels on
  open. Desktop checks also widen the label divider, narrow and widen the pane,
  and reopen the ROM to verify the custom width is restored. Resizing preserves
  font size, row height and the width of the Value column.
- The desktop harness selects every bundled control across all ten editor
  profiles. It checks that opening a map preserves the browser's horizontal
  position and the pinned pane's bounds. The longest name on each profile
  is also checked with the browser scrolled horizontally.
- Docking checks compare the preview outline with the final pane at all four
  workspace edges, including near a corner.
- Navigation checks exercise duplicate shortcut detection, reassignment,
  clearing, saving and reloading. A remapped shortcut is checked in a docked
  map, a detached map and a search field.

## Map opening and docking · 0.8.0-alpha.12

- Open every bundled control beside a pinned map. Compare the actual grid viewport
  with its rows and columns and verify the pinned pane keeps its bounds. Oversized
  tables and long curve lists may scroll while keeping editable rows visible.
- Check all four dock targets, confirm the docked map remains editable, and verify
  the other pane's bounds stay fixed.

## Focused map controls · 0.8.0-alpha.11

- Desktop checks switch between two maps and exercise view, cell density, zoom,
  comparison and help on the focused pane. Workspace tests cover the trailing
  **+**, independent pins, and persistence. Layout checks cover compact curve
  columns and restore the previous graph divider when switching back.

## Map cell colors · 0.8.0-alpha.10

- Desktop navigation checks verify value and edit-outline contrast across
  the full color scale in Light and Dark mode. Layout checks verify that
  selection highlights follow the row and column headers while scrolling.

## Editor usability · 0.8.0-alpha.9

- Desktop checks cover table-first opening, F4 and the Graph button, the
  collapsible edit row, and keeping the active pane and ROM edits when
  closing other maps. Saved split views and detached windows are reopened.
- Navigation checks cover type icons, nested folders, search, a keyboard
  value edit and byte-exact undo, live theme switching, light grid contrast
  and restoring the chosen appearance on restart.

## vLinker FS reconnection · 0.8.0-alpha.8

- Startup tests cover the selected baud, a retained transfer rate, an adapter
  that stays silent, and malformed replies. The baud probe uses only adapter
  identification commands. ECU exchanges retain their existing no-retry rules.
- On a Gen 1 bench ECU, the previous build timed out with vLinker FS left at
  2,000,000 baud. The fixed build found it, read the ECU identity, and restored
  115,200 baud on disconnect. A second connection identified the ECU directly
  at the default startup rate.

## Map headers and fuel feedback definitions · 0.8.0-alpha.7

- Desktop checks cover pointer input across blank map header space and access to
  the Pin button on all ten ROM profiles. Existing pane movement, independent
  resizing, docking and saved workspace checks run alongside them.
- Definition checks cover all four fuel-feedback curves on each profile,
  including their separate addresses, units, edits and checksum-verified saves.
  Reference-ROM checks compare 1,120 cells across the 40 curves.
- Saved workspace checks retain the original address when the former generic
  fuel-feedback labels are replaced with the primary wideband or rear O2 names.

## Editor workspaces · 0.8.0-alpha.6

- Offline desktop scenarios exercise map browsing, pinning, independent pane
  bounds, tab switching and persistence on all ten bundled ROM layouts.
- Cases cover invalid scalar and grid entries, shared undo history, detached
  windows, and retaining applied ROM edits when a tab is deleted.
- Layout tests cover importing the previous single-workspace settings and
  keeping named workspace state separate by calibration.

## Editor, tuning guide and write verification · 0.8.0-alpha.5

- Automated checksum coverage includes all ten bundled profiles. Independent
  checks on reference images verify the saved bytes. L3CGEE000 checks include
  all six MAP scaling controls, repeat saves, exact restoration and rejection
  of unrelated code changes.
- Desktop editor checks open the embedded boost guide at the selected topic.
  Simulated Flash & Recovery checks accept a fresh matching backup and reject
  a backup captured before the write.
- An offline replay of L3M6EG000 follows one pressure target cell through the
  pressure error, correction curve, accumulator and final wastegate command.
  The same edit leaves the load-mode command unchanged. Separate cases
  exercise the native boost enable threshold, accumulator reset and output
  override. The 25 ms period is the nominal firmware schedule. Live timing
  and pressure response remain unmeasured.

## Tuning help · 0.8.0-alpha.3

- All 8,385 bundled editor entries have descriptions. This pass clarified 107
  descriptions on boost, protection and RPM controls. Definition content outside
  description elements matches the prior release.
- Synthetic editor workflows open BCS Correction Mode help on all ten layouts,
  check its guide link, and verify that switching to an unrelated map clears
  the link. The ten-profile ROM-save integrity matrix passed.

## Flash & Recovery workspace · 0.8.0-alpha.2

- The standalone desktop test opens the sidebar workspace and hands off a
  verified Gen 1 backup from Connection. It writes a moved target file using
  an original backup stored in a separate folder.
- Recovery tests distinguish normal, bootloader and unconfirmed replies,
  find the exact saved backup for an interrupted journal, and verify a
  two-pass stock restore in simulation.
- The skip-readback test confirms reset and reconnection, checks that no
  post-reset ROM reads were sent, and verifies that the result stays unverified.

## Gen 1 flashing and recovery · 0.8.0-alpha.1

- All nine bundled Gen 1 ROM layouts pass the simulated write and stock-recovery
  matrix. Native boot and programming handler replay independently covers all
  nine, with physical erase/program effects and reset modeled.
- The L3M6EG000 bench ECU passed repeated uninterrupted stock and edited writes
  on Tactrix Openport 2.0 and vLinker FS, with full readback comparison and a
  later cold-start stock check.
- The same ECU passed a controlled Tactrix interruption after one acknowledged
  application block, cold power cycle, boot-only detection, stock rewrite,
  normal reset and two exact 1 MiB readbacks. The retained first 32 KiB matched.
- vLinker FS physical interruption recovery, the other eight layouts on real
  ECUs, power loss during erase, and in-vehicle programming remain pending.
  Mongoose write and recovery have synthetic desktop and transport coverage.
  Its physical programming tests remain pending.
  Current Gen 2 results are recorded separately in the [Gen 2 bench scope](GEN2_BENCH_TESTS.md).

## Logging restart and performance — 0.7.0-alpha.8

- Required desktop tests cover all ten profiles: three consecutive recorded
  Start/Stop cycles on one connection, immediate cancellation followed by another
  live-only session, retained ROM/selection/unit/plot choices, separate replayable
  recordings, and explicit disconnect. Failure requires manual reconnect without
  retrying the uncertain request; a changed ECU identity is rejected before new
  logger traffic or recording.
- All 558 core tests passed, including ten-profile mandatory ROM-save integrity,
  exact-length reply completion, fragmented/pending/malformed/no-data cases,
  prompt races, adapter resynchronization, no duplicate ECU requests, completed
  batch rejection, all-profile conversions, preference migration and bounded
  concurrent display handoff. Native alias fixtures cover 45 cases across nine
  Gen 1 reference layouts; Gen 2 is not assigned these aliases.
- Each wired adapter completed eight uncapped ten-second workload phases with
  recording off/on and a three-minute all-33-parameter recording on one powered
  L3M6EG000 bench ECU. More than 25,000 requests combined completed without
  transport failures or stale/skew gaps in completed frames. Both achieved about
  50 single-parameter polls/s or 1.85 complete all-parameter scans/s.
- Actual desktop Max-polling sessions with plots, diagnostics and CSV passed
  three consecutive Start/Stop cycles per adapter for one, six and all 33
  parameters. Each released its device cleanly and all six recordings reopened.
  Traffic was limited to identification and known stock logger queries.
- These results establish query/session behavior on one bench ECU. Physical
  sensor accuracy, ECU-internal source update rates, running-engine behavior and
  the remaining profile/channel vehicle checks are pending. Missing or stale
  values remain explicit gaps. No ECU programming was performed.

See [measured performance](LOGGER_PERFORMANCE.md) for rates and their limits.

## L3M6EG000 integration — 0.7.0-alpha.7

- The finished definition supplies 263 tuning tables and 600 diagnostic controls.
  Its final bank-selection checks distinguish otherwise identical load-limit
  and injection-phase banks. SpeedLink retains those addresses, axes, scaling,
  bits and states; its help uses the established tuner-facing wording and units.
- The actual reference ROM passes editor opening and an independent 863-control
  audit: 21,389 decoded values, 1,683 bit edits, 259 numeric edits and four named
  switches. No-op edits and exports remain byte-identical; edits stay within
  their storage, undo restores bytes, and edited exports verify the native sum.
- The native program sum is independently checked over 0x3F000–0xFFFFF. Every
  save applies correction at 0xFFFF4 and verifies the durable result. Ten-profile
  save-integrity tests cover edited, repeated, no-edit and failed saves.
- Only the established 128-byte per-ECU identification record is normalized for
  the L3M6EG000 boot fingerprint. Synthetic alternate records remain compatible;
  adjacent boot mutations are rejected, and saves preserve the record exactly.
  Other profiles retain their existing boot policy. Short and complete known
  calibration IDs match; unknown builds and unsupported program changes do not.
- The logger executes bounded native encoders and identifier-copy paths with
  synthetic RAM: 33 parameters, 30 requests, 247 vectors and 203 independent
  scalar checks. Native status construction does not encode the neutral bit;
  that channel is unavailable. Actual-ROM logger binding and MAP calibration
  checks pass. Sensor generation, scheduler/peripheral behavior and actual
  vehicle values/rates are outside these checks.
- The core suite passes 522 cases and 75 required regressions. Local desktop
  checks cover the new profile's editor, import, navigation, small maps, map
  windows, projects, unsupported-file recovery, 1,726 every-table axis views,
  logger recording and connection failure. Protected checks run the expanded
  all-profile matrix before publication.
- The source capture has two matching hardware ROM reads through vLinker FS.
  This integration used offline tests only: no adapters were opened, no CAN
  traffic was sent, and no ECU was written. Real-ECU logger acceptance and
  physical readings/rates remain pending. ECU programming stays disabled.

## VIN and chassis identification — 0.7.0-alpha.6

- Standard 17-character VINs retain their validation. Recognized short chassis
  numbers accept trailing spaces/nulls, are displayed as Chassis ID, and remain
  separate from VINs in backup metadata. Arbitrary/malformed identifiers and
  malformed response headers remain rejected.
- Identification regressions cover both adapter response paths, normalization,
  pre-read identity changes, unknown-calibration two-pass backups, logger-profile
  binding and support-export redaction. Chassis numbers do not authorize another
  calibration's logging addresses or editor definition.
- Fifteen offline read-progress desktop cases include chassis-based Gen 1 and
  Gen 2 success cases, standard VINs, cancellation, malformed/short replies,
  mismatched passes, preflight failure and unknown Gen 2 protocol selection.
- The patched reader identified one real bench ECU and confirmed zero RPM
  through the vLinker FS and Tactrix, sending only Mode 09 identification and
  Mode 01 RPM queries. No ECU programming, security unlock, ROM download or
  live logger test was performed. Its ROM layout remains unestablished.

## Table-axis alignment — 0.7.0-alpha.5

- Every bundled map/control is opened at two window sizes: 7,522 entries across
  nine profiles, for 15,044 measured views. Numeric axis titles are checked
  against rendered headers and rows; curves retain their direct column labels,
  and single values and switches do not acquire irrelevant axis bands.
- Another 2,216 table-shape/view/zoom combinations check both scroll ends.
  Coverage includes all four table/graph layouts, graph-only restoration,
  fitting column resizing, independent map resizing, detached windows and
  100%, 125% and 150% layout scales. Empty space and clipped parts of edge
  cells are excluded from title positioning. Full titles remain available on hover.
- The axis matrix runs in the required C# workflow. It uses synthetic fixtures
  and verifies that layout, scrolling and moving windows leave ROM bytes intact.
  This is desktop presentation coverage; it makes no new hardware claim.
- All 465 unit cases (including 68 baseline cases), mandatory save-integrity
  checks for nine profiles, eight retained layout workflows, nine editor
  workflows and nine map-window workflows (1,611 assertions) pass locally.

## Application navigation — 0.7.0-alpha.4

- File, Edit, View, Tools and Help remain available in all six workspaces.
  Menus retain readable popup surfaces, disabled states, shortcuts and keyboard
  activation independently of Windows menu colors.
- Navigation starts with icons and labels. The sidebar button and View menu
  control the same setting; explicit compact and labeled preferences survive
  restart. Existing stored preferences remain respected.
- Nine synthetic navigation workflows verify loaded-ROM command states,
  Undo/Redo, edit preservation across workspaces and minimum window sizes.
  Nine embedded editor workflows and eight retained layout workflows pass.
- The wider sidebar exposed unnecessary scrolling in an eight-column compact
  table at 1,024 pixels. Compact auto-fit now uses measured readable minimums
  instead of requiring 64 pixels per column when space is tighter.
- All 465 unit cases, 68 baseline regressions and mandatory save-integrity
  checks for all nine editor profiles pass. These are offline desktop results;
  no new hardware or ECU acceptance is claimed. Programming remains disabled.

## .NET security maintenance — 0.6.0-alpha.2

- SDK 10.0.404 and bundled runtime 10.0.15 are pinned together. Dependency locks
  are refreshed with that SDK; locked restore stays enabled.
- Release checks cover all 426 unit cases and 62 baseline regressions, the full
  offline desktop suite, and standalone startup, menus, support export and replay.
- Mandatory ROM-save tests cover every supported definition using independent
  checksum sums: edits, repeated saves, no-edit correction and native rejection.
  CI fails if either required save test is missing for any bundled ROM. Private
  checks also exercise all nine actual ROM files without modifying their sources.
- The standalone startup report must show the pinned runtime in a 32-bit process.
  About also displays the actual running runtime. All nine ROM profiles remain
  bundled; definitions, protocol logic and integrity rules are unchanged.
- This is a self-contained runtime rebuild. Installing a system runtime does not
  patch an older SpeedLink EXE. Keep the existing data folder when replacing it.
- No new physical adapter or ECU result is claimed. Gen 2 real ECU acceptance,
  sensor values and rates remain pending. ECU programming remains disabled.

## Experimental Gen 2 support — 0.6.0-alpha.1

- Nine editor/logger profiles. L3CGEE000 adds 287 tuning entries and 155 DTC
  reporting controls, while 20 reviewed reference controls remain excluded.
- Reference-ROM verification checks all 24,028 table cells and 4,334 axis labels,
  568 numeric edit/save/restore operations and 626 switch-state operations.
  A no-edit save is identical and the source ROM remains unchanged.
- The Gen 2 reader uses its own session/security level and ALFID memory-read
  format. Native bounds limit blocks to 1,023 bytes in an exact 1 MiB range.
  Offline tests check both passes, tail bounds, response lengths, cancellation,
  mismatches, storage failures, native J2534 receive handling and support export.
- The 24-parameter logger uses 20 native identifiers. Original identifier lookup,
  payload callbacks and physical encoder slices pass 379 instruction checks;
  84 decoding/calculation vectors cover all offered channels. Ambient temperature
  is factory disabled in the checked lookup. Other unestablished baseline
  channels remain unavailable, without assuming their signals are absent.
- The suite passes 407 unit cases, including all 62 baseline regressions. Nine
  editor, nine Workbench, nine definition-import, 18 logger and 13 read-progress
  desktop cases cover the integrated catalog. Two extra logger desktop cases
  bind the actual Gen 2 reference ROM and test recording and failure handling.
- Every Gen 2 export validates native code and markers without guessed repair.
  Editable calibration bytes are outside the code sum. Additional calibration
  integrity rules and flashing compatibility are not established.
- This update has no new physical Gen 2 adapter or ECU test. Real ECU acceptance,
  measured sensor values and rates remain pending. Earlier adapter results below
  retain their original scope. ECU programming remains disabled.

## Complete ECU calibration identities — 0.5.5-alpha.5

- Regression cases reproduce the former rejection of complete ECU identities
  for all eight profiles, including `L3P4EM000L3T6051`.
- Known short and complete IDs now select the same logger. Unknown build
  suffixes, truncated IDs, different profiles and ambiguous IDs remain rejected.
- The complete suite passes 369 unit cases. Sixteen offline desktop workflows
  bind the actual profile ROM with its complete ECU identity and exercise
  recording/stop and connection-failure handling. Source ROMs remain unchanged.
- These checks use simulated live replies. Real ECU logger values and rates
  remain pending; no new physical adapter or ECU test is claimed.

## L3P4EM000 support — 0.5.5-alpha.4

- Eight bundled editor/logger profiles. L3P4EM000 adds 895 maps and controls,
  35 logger parameters, its identity/boot/program guards and checksum layout.
- Its original bounded logger encoders and response-copy routine passed
  277 vectors and 217 independent scalar checks with synthetic RAM.
- The complete suite has 361 unit cases; all eight profiles are included
  in editor, layout, Workbench, import and logger UI checks.
- Existing physical bench results below cover the original seven profiles.
  No new adapter traffic or ECU logging is claimed for L3P4EM000.

## C# logger and saved-log viewer — v0.3.0-alpha.2

Date: 2026-10-19. Live programming remains disabled. Real ECU logging has not
been tested; all 258 channel/profile combinations retain their ECU-pending status.

The local offline suite passed 165 C# tests, including all 52 original parity
cases. The unchanged seven logger profiles retain their 2,030 native-derived
vectors. Fourteen desktop recording/failure workflows cover all seven profiles.
Replay checks cover CSV quoting and incomplete tails, malformed data, sample
ages, gaps, extrema preservation and round trips from every profile's recorder.
The viewer was exercised and visually inspected at normal and minimum size.
Seven developer ECU-peer parser regression cases also passed.

Physical logger qualification used the vLinker FS and Tactrix Openport 2.0 on an
isolated, powered, terminated bench. Each adapter acted as the reader while the
other carried simulated ECU replies. This exercised all seven profiles in both
directions, unsupported identifiers, transient negative responses, delayed
replies, short replies and missing replies. Each direction completed a sustained
1,020-query run. The actual desktop connect/start/stop controls and saved recording
were also exercised with each adapter. Raw client/peer traces and recorded values
were checked independently. Exploratory fixture failures were retained and their
causes corrected before successful repeat runs.

Physical USB interruption/reconnect checks passed for both readers. Each stopped
without retrying and retained the partial recording, then completed 340 fresh
queries after reconnection with clean shutdown. The final independent audit
matched 5,402 queries and decoded 4,443 recorded values. Cleanup warnings caused
by USB removal remain recorded; the fresh connections closed without warnings.

The saved-log viewer opens existing SpeedLink wide CSV files without an adapter.
Its checks verify synchronized selection, cursor/zoom, six-plot limit, bounded
loading, visible gaps, stale-value handling and unchanged source files. The single
EXE receives separate startup/resource checks for all seven ROM bindings and a
saved-recording viewer check. CI repeats offline checks; physical bench tests
are local and cannot run on a GitHub-hosted runner.

Bench rates describe the adapters and test peer. They do not establish actual
ECU response times, variable refresh rates, vehicle compatibility or road-use
reliability. Native code evidence does not establish sensor accuracy on a vehicle.
See [logger protocol research](LOGGER_PROTOCOL.md) and
[per-ROM pending ECU checks](../definitions/logging/All_ROM_ECU_Checklist.csv).

For current editor and Workbench checks, see [C# validation](../dotnet/docs/Validation.md).
