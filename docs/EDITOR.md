# SpeedLink ROM editor guide

Edit a supported ROM without an adapter. SpeedLink keeps the original file and
exports each revision as a new file with mandatory ROM-specific checksum/integrity checks.
To write an export, keep the original verified backup from the same ECU and
follow the [Gen 1](FLASHING.md) or [Gen 2](GEN2_FLASHING.md) guide.

**Checksum correction is automatic and mandatory on every ROM export, including
saves without table edits. There is no setting to disable it.** Gen 1 saves always
recalculate the established correction word. Gen 2 saves verify the native
code checksum and markers and correct the sum when needed, including after
edits to MAP scaling controls. The program signature guards
the surrounding code. SpeedLink verifies each saved file and preserves the original.

This guide is also included in the app: choose **Help → Editor guide**.
The top **File**, **Edit**, **View**, **Map**, **Tools** and **Help** menus remain visible
in every workspace. **Map → Map information…** and **F1** open help for the focused map.
Where available, the help links to the corresponding section of the offline **Tuning guide**.

## Make your first edit

1. Choose **Editor** across the top, then **File → Open ROM…**.
   Opening a ROM shows the map browser, even if it was hidden in your saved layout.
2. Find a map in the category folders or search by name, description or category. Each entry's icon identifies it as a setting, curve or surface.
   Choose **Map → Map information…** to check its units, purpose and correction direction.
3. Edit the control using the instructions below for its shape. Compare with
   the baseline and use Undo/Redo to review or reverse an operation.
4. Choose **Save copy…** or press Ctrl+S. Pick a new filename. Every export
   applies its mandatory checksum/integrity policy and verifies the written bytes.

An unsupported, unknown, incomplete or invalid ROM shows an error and leaves the
current workspace intact. Dismiss the message and choose another file. A matching
calibration name alone does not establish support for a changed program layout.

### Single values, such as rev limits

Single values use small cards, normally about 300 pixels wide, with standard-sized
number fields. Before manual placement, cards wrap across the available width; opening the browser can
reduce the number of columns. Drag a card's own edges or corners to resize it independently. The name appears
once, with its value, units, baseline and change.
Use the **ⓘ** button beside the pane title, or F1, for its full explanation.
Click the numeric field, type the value in the displayed units, then choose
**Apply** or press Enter. Apply/Cancel buttons appear only while typing.
**Cancel** or Escape discards the typed value. The **↶** button beside the
baseline restores that reference value.

Focusing the field shows full stored precision. Accepting the value unchanged
preserves its bytes. A valid pending value is applied when saving or switching
maps. Invalid or unencodable input stays visible and prevents saving, switching
maps or changing the baseline until corrected or canceled.

Single-state controls use a named selector in the same compact layout. Choosing a state
applies it immediately. These controls do not need a grid or graph.

### Tables and short curves

Double-click a numeric cell, enter a value using a decimal point, and press
Enter. Drag or Shift-click to select a rectangle. Axis names label the column
and row breakpoints directly; their distinct header bands stay visible while
scrolling. The selected cells highlight their row and column headers.
Static breakpoints are read-only. **Edit → Copy axes** copies the open map’s
X and Y breakpoints so you can paste them into a new Excel sheet.

Cell colors show values relative to the open map. In both themes, the default
scale runs from green for low values through amber at the midpoint to red for
high values. The 3D surface uses the same scale. **View → Map cell colors**
reverses the scale and remembers your choice. Blue highlights the selected
cells and their headers.
An amber outline marks a cell that differs from the selected comparison baseline.

Small maps use a grid proportional to their contents. A short curve has a curve
preview; a small surface has a 3D preview beside the grid. Multi-state controls
keep labeled rows and a named selector without an unused graph. Select the row
or cell you want to change, then choose its state. Bit controls preserve the
other bits sharing the byte.

### Long curves, including MAF calibrations

Long curves use a vertical breakpoint/value list beside a 2D graph. Only the
value column is editable. Click a graph point to select its list value; selecting
a list value also brings the point into view. Use the wheel to zoom and
Shift+drag to pan. The first and last points remain reachable in a 129-point curve.
Choose **Table only** for a compact breakpoint/value list. Its width follows
the text size and it scrolls when the available height cannot show every row.
Returning to **Table beside graph** restores the previous divider position.

Copy includes both columns at full precision. **Copy for Excel** adds the axis
name and value-unit headers. Paste accepts a value column, matching
breakpoint/value rows, or one horizontal row of three or more values.
Supplied breakpoints must match, and the whole paste must fit. Interpolate and
Smooth use the physical X-axis values between the first and last selected points.

## Work on a selection

| Operation | Result |
| --- | --- |
| Set | Replace selected values with the amount in the box. |
| Add | Add the amount to each selected value. Use a negative amount to subtract. |
| × | Multiply each selected value by the amount. For example, 1.1 applies 110%. |
| Copy / Paste | Copy uses tab-separated values without headers. Paste starts at the upper-left selected cell and must fit completely. |
| Copy axes | Copy the open map’s X and Y breakpoints, tab-separated, for a new Excel sheet. Axes stay read-only. |
| Copy for Excel | Copy the selected values with axis headers, tab-separated, so one paste builds a usable sheet. Paste still expects values without headers. |
| Interpolate | Fill the selected cells between their endpoints using physical axis values: Horizontal along X, Vertical along Y, or 2D between four corners. |
| Smooth | Fill the selected cells with a smooth curve through those same endpoints, weighted by the physical axis values. Cells outside the selection stay unchanged. |
| Reset selection to baseline | Restore selected cells from the chosen comparison baseline. |

Undo/Redo restores complete operations and exact prior bytes. The latest 200
operations are retained for the open ROM. Shared-storage controls update together.

Cells display compact numbers. Double-click a cell to see its full stored value;
accepting it unchanged preserves the original bytes. Copy and tooltips retain
full precision. Entered values are quantized to the ROM's storage resolution.
Nonfinite and out-of-storage-range values are rejected; existing invalid values
display as **Invalid**. Storage limits do not establish a suitable tuning range.

## Compare revisions

Use **Edit → Compare ROM…** to load a comparison file with the same calibration.
Choose **Original ROM**, **Last save**, or the comparison filename under
**Map → Comparison baseline**. Each open map shows its own comparison beside
the cell difference or reference value. Reset commands name the source they use.

Orange cell borders and browser dots identify differences from that baseline.
Cell tooltips show the current value, reference value, and difference.
The **Changed vs. …** filter and **Map → Changes** list name the comparison they
use for the map browser. Select a map in the list to open it. The editor's
**Unsaved changes** status tracks edits since the last save.

## Arrange the workspace

Click a map in the browser to open it in a reusable pane. Turn on **Pin** in
the pane title to keep the map visible while you browse other maps. Picking an
already open map brings it forward. **Pin** changes only the pane you click.
A reused pane grows to fit the next map when there is room. Auto fit can use
compact rows to show more of a large table. Tables that exceed the available
space scroll at a readable text size.
When several unpinned maps are open, opening a new map reuses the most
recently active unpinned pane.

Drag a map by its header toward a workspace edge. For a detached map, use its
Windows title bar. The outline shows the pane's landing position and size.
Release inside the snap area to place it there. Other panes keep their positions.
The map browser keeps its horizontal position as you select maps. Use its
horizontal scrollbar to read a long name.

Tables with named rows, such as Monitor Requests, size their label column to
the text when they open. Drag the divider before **Value** to change the label
width. Double-click it to fit the text again. Row height and text size stay
fixed as you drag. Hover over a shortened label to read the full text.

Use **Map → Close other maps**, or right-click the
map header, to keep just the active map in this workspace. Closing a view
keeps applied ROM edits. Correct or cancel invalid pending input before closing.

Click the **+** after the last tab to open a blank workspace. Right-click a tab
to rename it or delete its layout. Applied ROM edits remain in the open document. Each tab remembers its own maps
and arrangement, and every tab shares the open ROM, Undo/Redo and **Save copy**.
Valid pending input is applied before replacing its pane or switching tabs.
Correct or cancel invalid input before continuing.

Drag any pane's edge or corner to resize that map. Drag the pane header,
including the space between its title and buttons, to move that map.
Panes can overlap. Click a map or select it in the
browser to bring it to the front, even if another pane covers it.

**Map → Tile maps side by side** and **Stack maps vertically** reset manual
placement and restore automatic arrangement. Independently sized panes stay
where you placed them when the window gets smaller; scroll the workspace to
reach them. **Map → Expand map** gives one map the workspace. **Restore map layout**
returns to the previous arrangement without closing the other maps.

**Map → Cell display → Auto fit cells** is enabled by default. It adjusts cell spacing, never text size.
Cell minimums include the measured displayed numbers and column headings plus
padding. At the minimum, the grid scrolls instead of truncating numbers or
reducing precision. Axis headings stay visible. **Larger text** and **Smaller text** change
that map's text size between 85% and 150%, with matching cell minimums. Turning
Auto fit off uses fixed spacing. **Compact rows** reduces row height and cell padding for the focused map. Right-click the map title for these commands in a detached window.

Axis titles are centered on the visible table data: the top title sits over the
populated columns, and the vertical title sits beside the populated rows. Empty
space, row headers and scrollbars are excluded. They stay alongside the visible
cells while scrolling and resizing. Long titles can be trimmed in very small
panes; hover over an axis title to read its full name and units.

**Map → Undock map** moves a map and its editing controls into a separate resizable Windows
window, which can move to another monitor. Undocking also pins the map.
**Dock map** returns it. Dragging a map's
header outside the workspace also detaches it; dropping that window over the editor docks it. Closing
a detached window or a pane's **×** closes that view and retains the ROM edits.
Invalid pending input blocks closing that view and blocks saving the ROM until
corrected or canceled. Opening another pane does not discard a pending entry.

Detached map windows are visible only on their own tab while Editor is active.
Opening the same calibration restores its workspace tabs, the selected tab, open
maps, pins, independent pane bounds, window bounds, text sizes, selections,
scrolling and graph views. Each calibration has its own layouts. On upgrade,
maps from the previous layout are kept pinned in the Workspace tab. Layout files
store display settings. Use **Save copy** to save ROM edits.

The four top-level sections leave the full window width for the editor.
**ROM information…** beside Save copy inspects the current document's most recent
saved file; unsaved edits remain in Maps. **Map → Hide map browser** (Ctrl+B)
hides or restores the map list. Drag its edge to change its
width, or pop it into a separate window.

The **Maps** button in the editor toolbar always brings the map browser back.
When no map is selected, **Browse maps** opens the list instead of leaving an
empty grid. Closing the last map pane keeps the ROM and its edits loaded.

**Map → Fit entire map** (Ctrl+0) restores automatic sizing and hides the browser, Changes
drawer and map-information window. With several maps open, it expands the active
map. Full tables fit when the measured cell minimums and selected text size allow;
otherwise they scroll. Long curves retain their list/graph layout. Windows display
scaling affects available logical space. Small panes temporarily omit the compact
preview to give the table priority; the selected preview view returns with room.

| View option | Use it for |
| --- | --- |
| Table with 3D preview / Table with curve preview | A compact graph at the right while keeping the full table height. The label follows the selected map. |
| Table above graph | A larger graph beneath the table, separated by a draggable horizontal divider. |
| Table beside graph | Side-by-side panes with a draggable vertical divider. Long MAF curves use this layout. |
| Table only / Graph only | Show just the grid or graph. Long curve lists stay compact in Table only. |

New maps open in **Table only**. Long MAF curves open with the breakpoint
list and graph together. Use **Map → Toggle table and graph** or F4 to switch views. Existing workspace tabs restore their saved views.

Drag the divider at the table's right edge to resize the preview. Its width is
remembered across launches and graph docking. **Map → Fit entire map** resets that custom
width to automatic sizing. Small-map previews stay directly beside their grids.
Graph options are disabled for controls without a curve or surface.

Use the graph's **↗** button or **Map → Pop out graph** for a larger floating
view. **Dock graph** or closing the floating window returns it to the workspace.
The map browser has equivalent pop-out/dock commands. Floating panels can move
to another monitor. Navigation, browser visibility/width, curve-list width,
preview width, view, split, Fit map sizing and floating-panel bounds are saved
beside the EXE in `data/editor-layout.json`.

### Read the graph

Drag a 3D surface to rotate it in the direction of the mouse; use the wheel to
zoom. The on-map rulers identify the column axis in blue, the row axis in green
and value/height in amber. Labels and tick values stay aligned while rotating.
Compact previews show fewer ticks than larger graphs.

Click a curve point or surface vertex to select its table value. Graph dragging
changes the view, not the ROM value. **Fit view** restores the camera; compact
previews use a **↺** button with the same function. Fit view changes the camera;
Fit map changes the workspace layout.

## Understand the active map

Choose **Map → Map information…** or press F1. The same
window comes forward for that map without reducing table height.
It is unavailable until a map is selected.

Value units and input axes appear above the tuning explanation. Descriptions
distinguish targets, limits, multipliers and signed corrections, with examples
where established. Unconfirmed physical units are identified explicitly. Expand
**Storage details** for the address, type and dimensions. When a control has a
guide topic, the popup links directly to it. Imported definitions supply their
own descriptions and units. See the [tuning guide](TUNING_HELP.md) for examples
of interpreting corrections and coefficients.

### Fuel transition maps in alpha.28

**Review prior edits to L33XEH000, L35HEH000 and L37JEF000 before writing.**
Older definitions pointed three names at the wrong curves. MazdaSpeedDefs
0.26 combined the pairs. The updated definitions expose all six independently.

| Earlier selection | Curve whose bytes were edited | Newly separate curve |
| --- | --- | --- |
| APP thresholds 2 and 4 | APP threshold 4 | APP threshold 2 |
| APP thresholds 3 and 5 | APP threshold 5 | APP threshold 3 |
| Closed Loop Load Limit 2 / Open Loop Load Threshold 3 | Open Loop Load Threshold 3 | Closed Loop Load Limit 2 |

1. Open the older tune and compare these six curves against your original
   backup from the same ECU. A saved pane follows the address it previously
   displayed, so the name can change.
2. Review which bank you intended to change. If necessary, restore unintended
   changes from the backup and edit the intended curve separately.
3. Save a new copy and review the comparison again. SpeedLink never transfers
   edits between banks automatically.

An imported XML with the known obsolete mappings triggers a warning and a
fallback to the bundled copy. The imported file stays on disk. For other
imports, see [managing definitions](DEFINITIONS.md).

### Maps that share ROM bytes

On L3CGEE000 and L3ECEA000, two pairs of enrichment names still refer to
shared curves. Cold-start/warmup and supplemental enrichment use one curve.
Alternate load multiplier 1 and load multiplier 2 use another. Search by
either former name. The notice above the values and F1 help identify both.
One edit affects both uses and one Undo restores the previous value.

When two imported numeric maps cover the same range with different layouts,
SpeedLink keeps them separate and shows a warning. Independent switch bits
stay separate.

## Save a revision

**Save copy…** writes a new binary, flushes it and verifies its bytes. It refuses
to overwrite the original or any existing file. Pick a new filename for every
revision. Every export applies mandatory ROM-specific checksum/integrity checks; there is no opt-out.
Checksum correction is undoable if it changes bytes. The Original ROM baseline
always remains the image first opened in this session.

Use a descriptive filename and keep the current ECU backup separately. Closing
SpeedLink or opening another ROM with unsaved edits offers **Save copy…**,
**Discard**, and **Cancel**. SpeedLink validates a replacement ROM before
asking. If saving fails or you cancel the save dialog, the current ROM stays
open with its edits.

## Keyboard shortcuts

Open **Tools → Keyboard shortcuts…** (Ctrl+Shift+K by default). Select an
action, focus the shortcut field, and press the new keys. Use **Clear** to
unassign an action, **Use default** to reset one, or **Restore all defaults**
to reset the list. **Save shortcuts** applies the changes and remembers them
for the next launch. Menus show the assigned keys.

Right-click selected grid cells for copy, copy axes, copy for Excel, paste,
reset, adjustments, interpolation and smoothing. **Map → Edit tools** opens
the row for entering an amount and applying bulk operations. Choose the
baseline from **Map → Comparison baseline**.

Use **View → Appearance** for System, Light, or Dark. System uses the Windows
app theme. SpeedLink remembers the choice.

| Shortcut | Action |
| --- | --- |
| Ctrl+O | Open ROM. |
| Ctrl+S | Save a new copy. |
| Ctrl+0 | Fit the active map. |
| Ctrl+B | Hide/restore the map browser. |
| Ctrl+F | Show and focus map search. |
| Ctrl+T | Create an empty workspace tab. |
| Ctrl+Tab / Ctrl+Shift+Tab | Next / previous workspace tab. |
| Ctrl+Shift+O | Open a recording. |
| Ctrl+1 through Ctrl+8 | Switch application workspaces; Ctrl+8 opens Diagnostics. |
| F1 | Open/restore help for the active map. |
| F4 | Switch the active map between the table and graph. |
| F6 | Expand the active map or restore its size. |
| F7 | Dock or undock the active map. |
| F8 | Show or hide the active map's edit tools. |
| Ctrl+Shift+P | Pin or unpin the active map. |
| Ctrl+W | Close the active map view. |
| Ctrl+Shift+Backspace | Reset selected cells to the comparison baseline. |
| Q / A | Increase / decrease selected values by one step while the grid has focus. |
| Shift+Q / Shift+A | Increase / decrease selected values by ten steps. |
| Shift+H / Shift+V | Interpolate the selected rectangle horizontally / vertically. |
| Ctrl+Z / Ctrl+Y | Undo/Redo ROM operations when a text field is not being edited. |
| Ctrl+C / Ctrl+V | Copy/paste selected table values; in a focused text field, edit its text. Use **Copy axes** or **Copy for Excel** when the sheet also needs breakpoints. |
| Enter / Escape in a single-value field | Apply / cancel typing. |

While a text field or drop-down has focus, SpeedLink leaves keyboard input to that control.
Adjustment steps use the map's display precision and are at least as large
as one storage step. A shortcut applies to the selected value cells and can
be undone as one edit.

## Compatible files and definition updates

The bundled profiles cover **L33XEH000, L35HEH000, L37JEF000, L38KEH000, L38KEG000,
L39SED000, L39SEE000, L39SEF000, L3M6EG000, L3M7EF000, L3M7EH000, L3P4EM000, L3CGEE000 and L3ECEA000**.
Opening requires a complete 1 MiB image with matching calibration, boot, checksum
layout and program-area signature.
The program check allows defined tuning controls and checksum changes while
rejecting other program changes. Patched/extended layouts are unsupported.
Recognizing a calibration does not prove factory provenance or vehicle fit.
Unknown images can still be dumped with the reader and inspected in **Editor → ROM information**.

**L37JEF000** matches the reported 2007 Mazda CX-7 2.3 DISI Turbo automatic.
SpeedLink checks the full calibration, boot fingerprint and
guarded program layout, then automatically corrects the checksum word at
`0x048000` and verifies the saved copy. Use the same ECU's verified original
backup if you intend to flash a modified copy. [Flashing guide](FLASHING.md)
Under **Idle**, the **Idle RPM Target - In Gear** and **Idle RPM Target - Neutral**
maps use current coolant temperature and coolant temperature at startup.

Use **Tools → Manage definitions… → Import…** to install an editor XML update for a supported
layout. Save open work before reopening the ROM to use it; importing does not
change existing edits or their definition. [Definition import](DEFINITIONS.md)
explains supported files and restoring a bundled copy.

Axis editing, patch installation, tune-project history and log-to-map
overlays are not included. Offline checks do not validate engine behavior.

[Editor screenshots](editor/README.md) · [Documentation index](README.md)

## Gen 2 integrity checks

L3CGEE000 and L3ECEA000 exports validate the recognized program layout,
application markers and native code sum. SpeedLink corrects the sum when
needed and verifies the saved copy. The MAP scaling coefficients are inside
the native sum. Calibration tables above `0x0C0000` are outside it. See
[Gen 2 integrity checks](GEN2.md#editor-and-integrity).

## L3M6EG000 integrity checks

For L3M6EG000, every save corrects the native big-endian program sum over
0x3F000–0xFFFFF using reserved padding at 0xFFFF4. The range start contains live
instructions and is preserved. A known per-ECU identification record is excluded
only from the boot fingerprint; exports preserve that record exactly. No setting
or imported definition can disable checksum verification or change this policy.
